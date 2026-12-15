from pathlib import Path
import argparse
import copy
import json
import math
import re
import uuid
import zipfile

import numpy as np
from PIL import Image, ImageDraw
import yaml


ROOT = Path(__file__).resolve().parents[2]
CONFIG = Path(__file__).with_name("minor_enemy_import.json")
CACHE = ROOT / "Temp/minor_enemy_import/frames"
BODY_PIXELS = 320
ART_ROOT = ROOT / "Assets/_Project/Art/AnimationLibrary/MinorEnemies"
RESOURCE_ROOT = ROOT / "Assets/_Project/Resources/BattleAnimations/Enemies/MinorEnemies"
SEQUENCE_SCRIPT = "f2f55ee33e8e3374b901744e6748bcf7"
MEDIUM_FEEDBACK = "4ca690a3749d511c85307105ac5c4389"
HEAVY_FEEDBACK = "eea0bf56c83e52759783cc6c39250bb2"
ACTION_IDS = dict(Idle=0, Walk=1, Move=1, NormalAttack=2, Hit=5, Death=6, Effect=7)


class UnityDumper(yaml.SafeDumper):
    pass


def represent_mapping(dumper, value):
    return dumper.represent_mapping("tag:yaml.org,2002:map", value, flow_style="fileID" in value)


UnityDumper.add_representer(dict, represent_mapping)


def load_config():
    return json.loads(CONFIG.read_text(encoding="utf-8"))


def remove_background(pixels, green=False):
    import cv2

    colors = pixels.astype(np.float32)
    if green:
        background = np.median(colors[:10].reshape(-1, 3), axis=0)
        green_excess = colors[:, :, 1] - np.maximum(colors[:, :, 0], colors[:, :, 2])
        alpha = 1 - np.clip((green_excess - 12) / 75, 0, 1)
    else:
        background = np.median(colors[:10].reshape(-1, 3), axis=0)
        distance = np.linalg.norm(colors - background, axis=2)
        candidate = (distance < 18).astype(np.uint8)
        count, labels, stats, _ = cv2.connectedComponentsWithStats(candidate, 8)
        border_labels = np.unique(np.concatenate((labels[0], labels[-1], labels[:, 0], labels[:, -1])))
        border_labels = border_labels[border_labels != 0]
        clear_counts = np.bincount(labels[distance < 5].ravel(), minlength=count)
        background_labels = np.flatnonzero((clear_counts >= 8) & (np.arange(count) != 0))
        exterior = np.isin(labels, np.union1d(border_labels, background_labels))
        foreground = (~exterior).astype(np.uint8)
        count, labels, stats, _ = cv2.connectedComponentsWithStats(foreground, 8)
        keep = np.zeros(count, dtype=bool)
        keep[1:] = stats[1:, cv2.CC_STAT_AREA] >= 5
        foreground = keep[labels]
        alpha = foreground.astype(np.float32)
        core = cv2.erode(foreground.astype(np.uint8), np.ones((5, 5), dtype=np.uint8)) > 0
        if np.any(core):
            _, nearest_labels = cv2.distanceTransformWithLabels((~core).astype(np.uint8), cv2.DIST_L2, 5,
                                                               labelType=cv2.DIST_LABEL_PIXEL)
            nearest_colors = colors[core][nearest_labels - 1]
            direction = nearest_colors - background
            estimated = np.sum((colors - background) * direction, axis=2) / np.maximum(1, np.sum(direction ** 2, axis=2))
            edge = foreground & ~core
            alpha[edge] = np.clip(estimated[edge], 0, 1)
    safe_alpha = np.maximum(alpha[:, :, None], 0.001)
    clean = np.clip((colors - background * (1 - safe_alpha)) / safe_alpha, 0, 255)
    clean[alpha < 0.015] = 0
    alpha[alpha < 0.015] = 0
    return Image.fromarray(np.dstack((clean, alpha * 255)).astype(np.uint8))


def body_geometry(picture):
    import cv2

    pixels = np.asarray(picture)
    mask = ((pixels[:, :, 3] > 180) & (pixels[:, :, :3].mean(axis=2) < 180)).astype(np.uint8)
    count, labels, stats, _ = cv2.connectedComponentsWithStats(mask, 8)
    if count < 2:
        return None
    largest = 1 + np.argmax(stats[1:, cv2.CC_STAT_AREA])
    left, top, width, height, area = stats[largest]
    if area < 16:
        return None
    sole_rows, sole_columns = np.where((labels == largest) & (np.indices(mask.shape)[0] >= top + height * 0.90))
    if len(sole_columns) == 0:
        return None
    sole_left, sole_right = np.percentile(sole_columns, [8, 92])
    return dict(bounds=[int(left), int(top), int(width), int(height)],
                pivot=[float((sole_left + sole_right) / 2), float(top + height)],
                left=float(sole_left), right=float(sole_right), bottom=float(top + height))


def prepare():
    import cv2

    config = load_config()
    records = []
    for clip in config["clips"]:
        source = ROOT / config["source_directory"] / clip["video"]
        capture = cv2.VideoCapture(str(source))
        if not capture.isOpened():
            raise RuntimeError(f"Cannot decode {source}")
        rate = capture.get(cv2.CAP_PROP_FPS)
        total = int(capture.get(cv2.CAP_PROP_FRAME_COUNT))
        if total % clip["cycles"]:
            raise ValueError(f"Incomplete preview cycles: {source}")
        count = total // clip["cycles"]
        actors = [[] for _ in config["monsters"]]
        for frame_index in range(count):
            success, frame = capture.read()
            if not success:
                raise RuntimeError(f"Missing frame {frame_index}: {source}")
            frame = cv2.cvtColor(frame, cv2.COLOR_BGR2RGB)
            for actor_index, pictures in enumerate(actors):
                first, last = clip["splits"][actor_index:actor_index + 2]
                pictures.append(remove_background(frame[:, first:last]))
        capture.release()
        for monster, pictures in zip(config["monsters"], actors):
            key = monster["key"] + "_" + clip["action"]
            directory = CACHE / key
            directory.mkdir(parents=True, exist_ok=True)
            base = body_geometry(pictures[0])
            if base is None:
                raise ValueError(f"Missing reference body: {key}")
            scale = BODY_PIXELS / base["bounds"][3]
            size = tuple(round(value * scale) for value in pictures[0].size)
            pivot = [base["pivot"][0] * size[0] / pictures[0].width,
                     base["pivot"][1] * size[1] / pictures[0].height]
            foot_contacts = []
            for frame_index, picture in enumerate(pictures):
                picture = picture.resize(size, Image.Resampling.LANCZOS)
                picture.save(directory / f"frame_{frame_index:04d}.png")
                if frame_index % 4 == 0 or frame_index == count - 1:
                    geometry = body_geometry(picture)
                    if geometry is not None:
                        foot_contacts.append(dict(frame=frame_index,
                            left=dict(x=(geometry["left"] - pivot[0]) / BODY_PIXELS,
                                      y=(pivot[1] - geometry["bottom"]) / BODY_PIXELS),
                            right=dict(x=(geometry["right"] - pivot[0]) / BODY_PIXELS,
                                       y=(pivot[1] - geometry["bottom"]) / BODY_PIXELS)))
            record = dict(key=key, monster=monster["key"], action=clip["action"], source=str(source.relative_to(ROOT)),
                          frame_count=count, source_fps=rate, size=size, pivot=pivot, duration=clip["duration"],
                          foot_contacts=foot_contacts)
            records.append(record)
            (directory / "source.json").write_text(json.dumps(record, indent=2), encoding="utf-8")
            print(f"{key}: {count} frames", flush=True)
    CACHE.parent.joinpath("extracted.json").write_text(json.dumps(records, indent=2), encoding="utf-8")
    make_contact_sheets(records)


def make_contact_sheets(records):
    for record in records:
        if record["action"] not in ("NormalAttack", "Move", "Hit", "Death"):
            continue
        first = 0
        indices = sorted(set(round(value) for value in np.linspace(first, record["frame_count"] - 1, 16)))
        sheet = Image.new("RGB", (1200, 840), "#253047")
        draw = ImageDraw.Draw(sheet)
        draw.text((10, 8), record["key"], fill="white")
        for slot, frame in enumerate(indices):
            picture = Image.open(CACHE / record["key"] / f"frame_{frame:04d}.png")
            bounds = picture.getbbox()
            if bounds:
                picture = picture.crop(bounds)
            picture.thumbnail((286, 172))
            column, row = slot % 4, slot // 4
            sheet.paste(picture, (column * 300 + (300 - picture.width) // 2, row * 200 + 28), picture)
            draw.text((column * 300 + 8, row * 200 + 204), str(frame), fill="white")
        sheet.save(CACHE.parent / (record["key"] + ".jpg"))


def stable_guid(value):
    return uuid.uuid5(uuid.NAMESPACE_URL, "book-island-minor-enemies:" + value).hex


def relative_path(path):
    return path.relative_to(ROOT).as_posix()


def write_yaml(path, data, unity=False):
    path.parent.mkdir(parents=True, exist_ok=True)
    header = "%YAML 1.1\n%TAG !u! tag:unity3d.com,2011:\n--- !u!114 &11400000\n" if unity else ""
    contents = yaml.dump(data, Dumper=UnityDumper, allow_unicode=True, sort_keys=False, width=140)
    path.write_text(header + contents.replace("folderAsset: 'yes'", "folderAsset: yes"), encoding="utf-8")


def ensure_asset_directory(path):
    path.mkdir(parents=True, exist_ok=True)
    while path != ROOT / "Assets":
        metadata = Path(str(path) + ".meta")
        if not metadata.exists():
            write_yaml(metadata, dict(fileFormatVersion=2, guid=stable_guid(relative_path(path)), folderAsset="yes",
                       DefaultImporter=dict(externalObjects={}, userData="", assetBundleName="", assetBundleVariant="")))
        path = path.parent


def asset_reference(path, file_id=11400000):
    return dict(fileID=file_id, guid=stable_guid(relative_path(path)), type=2 if file_id == 11400000 else 3)


def write_asset(path, name, script, fields):
    ensure_asset_directory(path.parent)
    metadata = dict(m_ObjectHideFlags=0, m_CorrespondingSourceObject=dict(fileID=0), m_PrefabInstance=dict(fileID=0),
                    m_PrefabAsset=dict(fileID=0), m_GameObject=dict(fileID=0), m_Enabled=1, m_EditorHideFlags=0,
                    m_Script=dict(fileID=11500000, guid=script, type=3), m_Name=name, m_EditorClassIdentifier="")
    metadata.update(fields)
    write_yaml(path, dict(MonoBehaviour=metadata), unity=True)
    write_yaml(Path(str(path) + ".meta"), dict(fileFormatVersion=2, guid=stable_guid(relative_path(path)),
               NativeFormatImporter=dict(externalObjects={}, mainObjectFileID=11400000, userData="", assetBundleName="", assetBundleVariant="")))


def pack_frames(record):
    template_path = ROOT / "Assets/_Project/Art/AnimationLibrary/EliteEnemies/Elite02/Elite02_Idle_1.png.meta"
    template = yaml.safe_load(template_path.read_text(encoding="utf-8"))
    output = ART_ROOT / record["monster"]
    ensure_asset_directory(output)
    pages = []
    page = dict(pictures=[], sprites=[], cursor_x=2, cursor_y=2, row_height=0)
    pages.append(page)
    references = []
    for frame in range(record["frame_count"]):
        picture = Image.open(CACHE / record["key"] / f"frame_{frame:04d}.png").convert("RGBA")
        bounds = picture.getbbox() or (0, 0, 1, 1)
        picture = picture.crop(bounds)
        width, height = picture.size
        if page["cursor_x"] + width + 2 > 2048:
            page["cursor_x"] = 2
            page["cursor_y"] += page["row_height"] + 4
            page["row_height"] = 0
        if page["cursor_y"] + height + 2 > 2048:
            page = dict(pictures=[], sprites=[], cursor_x=2, cursor_y=2, row_height=0)
            pages.append(page)
        position_x, position_y = page["cursor_x"], page["cursor_y"]
        page["pictures"].append((picture, position_x, position_y))
        path = output / f"{record['key']}_{len(pages):02d}.png"
        name = f"{record['key']}_{frame:04d}"
        internal_id = 21300000 + frame * 2
        sprite = copy.deepcopy(template["TextureImporter"]["spriteSheet"]["sprites"][0])
        sprite.update(name=name, rect=dict(serializedVersion=2, x=position_x, y=position_y, width=width, height=height),
                      pivot=dict(x=(record["pivot"][0] - bounds[0]) / width,
                                 y=1 - (record["pivot"][1] - bounds[1]) / height),
                      spriteID=stable_guid(name), internalID=internal_id, alignment=9)
        page["sprites"].append(sprite)
        references.append(asset_reference(path, internal_id))
        page["cursor_x"] += width + 4
        page["row_height"] = max(page["row_height"], height)
    for page_index, page in enumerate(pages):
        width = math.ceil(max(position_x + picture.width + 2 for picture, position_x, _ in page["pictures"]) / 4) * 4
        height = math.ceil(max(position_y + picture.height + 2 for picture, _, position_y in page["pictures"]) / 4) * 4
        atlas = Image.new("RGBA", (width, height))
        for picture, position_x, position_y in page["pictures"]:
            atlas.paste(picture, (position_x, position_y))
        path = output / f"{record['key']}_{page_index + 1:02d}.png"
        atlas.save(path)
        metadata = copy.deepcopy(template)
        metadata["guid"] = stable_guid(relative_path(path))
        importer = metadata["TextureImporter"]
        importer.update(spritePixelsToUnits=100, maxTextureSize=2048, spriteGenerateFallbackPhysicsShape=0, spriteMeshType=0)
        importer["mipmaps"]["enableMipMap"] = 0
        importer["textureSettings"]["filterMode"] = 1
        for platform in importer["platformSettings"]:
            platform.update(maxTextureSize=2048, textureCompression=2, overridden=0)
        sheet = importer["spriteSheet"]
        for sprite in page["sprites"]:
            sprite["rect"]["y"] = height - sprite["rect"]["y"] - sprite["rect"]["height"]
        sheet.update(sprites=page["sprites"], spriteID=stable_guid(relative_path(path) + ":sheet"),
                     nameFileIdTable={sprite["name"]: sprite["internalID"] for sprite in page["sprites"]})
        write_yaml(Path(str(path) + ".meta"), metadata)
    return references


def make_sequence(record, references):
    count, duration = record["frame_count"], record["duration"]
    action = record["action"]
    fields = dict(sequenceId=record["key"], sourceFolder=record["source"], action=ACTION_IDS[action],
                  frameRate=record["source_fps"], playbackDuration=duration, loop=int(action in ("Idle", "Walk")),
                  targetsEnemy=int(action == "NormalAttack"), frames=references,
                  footContacts=record["foot_contacts"] if action != "Death" else record["foot_contacts"][:1])
    if action == "NormalAttack":
        moth = record["monster"] == "MinorMoth"
        impact = 10 if moth else 26 if record["monster"] == "MinorSpider" else 28
        knots = [(0, 0), (4, 0.16), (8, 0.30), (10, 0.40), (16, 0.50), (28, 0.70), (38, 0.90), (count, duration)] if moth else [
            (0, 0), (12, 0.14), (20, 0.32), (impact, 0.48), (impact + 6, 0.58), (54, 0.79), (62, 0.96), (count, duration)]
        fields.update(frameTimes=np.interp(np.arange(count), *zip(*knots)).tolist(), impactFrames=[impact],
                      impactFeedback=[dict(fileID=11400000, guid=HEAVY_FEEDBACK if record["monster"] == "MinorStone" else MEDIUM_FEEDBACK, type=2)],
                      approachDistance=2.0, releaseFrame=28 if moth else 54)
        if record["monster"] == "MinorSpider":
            fields["drawInFrontOfTarget"] = 1
        if moth:
            fields["effects"] = [dict(effect=asset_reference(RESOURCE_ROOT / "MinorMoth/MinorMoth_ContactEffect.asset"),
                placement=0, startFrame=10, launchFrame=10, contactFrame=10, endFrame=45,
                firstEffectFrame=0, launchEffectFrame=0, contactEffectFrame=0, impactIndex=0,
                width=3.2, opacity=1, sourceOffset=dict(x=0, y=0), targetBodyOffset=dict(x=0, y=0))]
    elif action == "Move":
        fields.update(movementPreparationFrames=[0, 6, 12, 18, 24], movementTravelFirstFrame=26, movementTravelLastFrame=74,
                      movementRecoveryFrames=[78, 84, 90, 96, 102, 106])
    elif action == "Hit":
        fields.update(defenseFrame=6, releaseFrame=32)
        if record["monster"] == "MinorStone":
            recovery_start = fields["releaseFrame"] / record["source_fps"]
            recovery_duration = 0.30
            blend_duration = 0.12
            source_recovery = count / record["source_fps"] - recovery_start
            factor = (recovery_duration - blend_duration * 0.5) / (source_recovery - blend_duration * 0.5)
            source_times = np.arange(count) / record["source_fps"]
            tail = np.maximum(0, source_times - recovery_start)
            ramp = np.minimum(tail, blend_duration)
            recovery_times = ramp + (factor - 1) * ramp ** 2 / (2 * blend_duration)
            recovery_times += np.maximum(0, tail - blend_duration) * factor
            fields.update(playbackDuration=recovery_start + recovery_duration,
                          frameTimes=(np.minimum(source_times, recovery_start) + recovery_times).tolist())
    path = RESOURCE_ROOT / record["monster"] / (record["key"] + ".asset")
    write_asset(path, record["key"], SEQUENCE_SCRIPT, fields)
    return dict(id=record["key"], action=ACTION_IDS[action], resource=path.relative_to(ROOT / "Assets/_Project/Resources").with_suffix("").as_posix(),
                skillKeys=[], archived=int(action in ("Walk", "Move")))


def prepare_moth():
    import cv2

    records = []
    reference = None
    for clip in load_config()["moth_clips"]:
        source = Path(clip["video"])
        capture = cv2.VideoCapture(str(source))
        if not capture.isOpened():
            raise RuntimeError(f"Cannot decode {source}")
        count = int(capture.get(cv2.CAP_PROP_FRAME_COUNT))
        rate = capture.get(cv2.CAP_PROP_FPS)
        action = clip["action"]
        key = "MinorMoth_" + action
        directory = CACHE / key
        directory.mkdir(parents=True, exist_ok=True)
        for frame in range(count):
            success, pixels = capture.read()
            if not success:
                raise RuntimeError(f"Missing frame {frame}: {source}")
            picture = remove_background(cv2.cvtColor(pixels, cv2.COLOR_BGR2RGB), green=True)
            if reference is None:
                base = body_geometry(picture)
                scale = BODY_PIXELS / base["bounds"][3]
                size = tuple(round(value * scale) for value in picture.size)
                pivot = [base["pivot"][0] * size[0] / picture.width, base["pivot"][1] * size[1] / picture.height + 32]
                reference = dict(size=size, pivot=pivot, source_size=picture.size)
            if picture.size != reference["source_size"]:
                raise ValueError(f"Moth source canvas changed: {source}")
            picture.resize(reference["size"], Image.Resampling.LANCZOS).save(directory / f"frame_{frame:04d}.png")
        capture.release()
        record = dict(key=key, monster="MinorMoth", action=action, source=str(source), frame_count=count,
                      source_fps=rate, size=reference["size"], pivot=reference["pivot"], duration=clip["duration"], foot_contacts=[])
        (directory / "source.json").write_text(json.dumps(record, indent=2), encoding="utf-8")
        records.append(record)
        print(f"MinorMoth_{action}: {count} frames", flush=True)
    return records


def make_moth_effect(record):
    source = CACHE / record["key"]
    anchors = []
    widths = []
    heights = []
    for path in sorted(source.glob("frame_*.png")):
        picture = Image.open(path).convert("RGBA")
        bounds = picture.getbbox() or (0, 0, 1, 1)
        pivot = record["pivot"]
        anchors.append(dict(x=((bounds[0] + bounds[2]) * 0.5 - pivot[0]) / 100,
                            y=(pivot[1] - (bounds[1] + bounds[3]) * 0.5) / 100))
        widths.append((bounds[2] - bounds[0]) / 100)
        heights.append((bounds[3] - bounds[1]) / 100)
    fields = dict(sequence=asset_reference(RESOURCE_ROOT / "MinorMoth/MinorMoth_Effect.asset"),
                  frameAnchors=anchors, referenceWidth=max(widths), referenceHeight=max(heights))
    write_asset(RESOURCE_ROOT / "MinorMoth/MinorMoth_ContactEffect.asset", "MinorMoth_ContactEffect",
                "4a8092a433058a04a8391eccf58aae8e", fields)


def build():
    records = json.loads(CACHE.parent.joinpath("extracted.json").read_text(encoding="utf-8"))
    durations = {clip["action"]: clip["duration"] for clip in load_config()["clips"]}
    for record in records:
        record["duration"] = durations[record["action"]]
        (CACHE / record["key"] / "source.json").write_text(json.dumps(record, indent=2), encoding="utf-8")
    records.extend(prepare_moth())
    make_moth_effect(next(record for record in records if record["action"] == "Effect"))
    entries = []
    monsters = load_config()["monsters"] + [dict(key="MinorMoth", label="四翼飞蛾", visual_scale=1.08)]
    for monster in monsters:
        animations = []
        for record in records:
            if record["monster"] != monster["key"]:
                continue
            animations.append(make_sequence(record, pack_frames(record)))
            print("Built " + record["key"], flush=True)
        entries.append(dict(key=monster["key"], keys=[monster["label"]], sourceFacingRight=0, referenceBodyHeight=3.2,
                            visualScale=monster["visual_scale"], groundShadowSize=dict(x=0.68, y=0.14),
                            groundShadowOffset=dict(x=0, y=0), groundShadowOpacity=0.38, offset=dict(x=0, y=0), animations=animations))
    CACHE.parent.joinpath("catalog_entries.yaml").write_text(yaml.safe_dump(entries, allow_unicode=True, sort_keys=False), encoding="utf-8")
    archive_path = ROOT / "Builds/MinorEnemyImport/小怪透明帧序列.zip"
    archive_path.parent.mkdir(parents=True, exist_ok=True)
    with zipfile.ZipFile(archive_path, "w", compression=zipfile.ZIP_DEFLATED) as archive:
        for record in records:
            for path in sorted((CACHE / record["key"]).glob("*.png")):
                archive.write(path, record["key"] + "/" + path.name)
            archive.write(CACHE / record["key"] / "source.json", record["key"] + "/source.json")
    CACHE.parent.joinpath("built.json").write_text(json.dumps(records, indent=2), encoding="utf-8")
    print("Saved " + str(archive_path), flush=True)


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("command", choices=["prepare", "build"])
    arguments = parser.parse_args()
    if arguments.command == "prepare":
        prepare()
    elif arguments.command == "build":
        build()
