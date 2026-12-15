"""Rebuild the Boss sprite sequences from the supplied frames and video layers."""
import argparse
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
import re
import subprocess
from tempfile import TemporaryDirectory

import numpy as np
from PIL import Image
import yaml

import import_minor_enemies as unity


ROOT = unity.ROOT
SOURCE = ROOT / "Assets/_Project/Art/Characters/boss"
RESOURCES = ROOT / "Assets/_Project/Resources"
ART = ROOT / "Assets/_Project/Art/AnimationLibrary/Bosses"
OUTPUT = RESOURCES / "BattleAnimations/Enemies/Bosses"
CATALOG = RESOURCES / "BattleAnimationCatalog.asset"
CACHE = ROOT / "Temp/boss_import"
EFFECT_SCRIPT = "4a8092a433058a04a8391eccf58aae8e"
FPS = 12
BODY_HEIGHT = 280
BOSSES = (
    ("enemy_boss_staff_mage", "BOOS法杖（定）", "持杖法师", ("BossStaffMage", "boss_staff_mage", "staff_mage", "enemy_staff_mage", "staff_mage_boss", "enemy_palace_warden", "暗影殿主"),
     "待机", "受击", "死亡动画", 1.35,
     (("ArcBolt", "持杖法师｜动作层", "技能特效层1", "奥术弹", 2, 9, 2),
      ("ArcWave", "动作层2", "技能特效层2", "紫弧波", 3, 17, 3.8),
      ("DarkStar", "动作层3", "技能特效层3", "暗星", 3, 28, 3.6),
      ("ArcRing", "动作层4", "技能特效层4", "奥术环", 3, 16, 3.8))),
    ("enemy_boss_whale", "BOOS鲸鱼（定）", "鲸鱼", ("BossWhale", "Whale", "boss_whale", "whale_boss", "boss鲸", "巨鲸", "enemy_whale"),
     "待机动画", "受击动画1", "死亡动画 2", 1.50,
     (("AtomicBreath", "原子吐息动作层", "原子吐息特效层", "原子吐息", 2, 19, 4.8),
      ("StarCoreBlast", "星核核爆动作层", "星核核爆特效层", "星核核爆", 3, 36, 5.0),
      ("AbyssPressure", "星渊重压动作层", "星渊重压特效层", "星渊重压", 3, 28, 5.0))),
    ("enemy_boss_dragon", "BOOS龙（定）", "龙", ("BossDragon", "Dragon", "boss_dragon", "dragon_boss", "enemy_dragon"),
     "待机动画", "受击动画", "死亡动画", 1.50,
     (("Slash", "斩击动作层", "斩击特效层", "斩击", 2, 12, 3.5),
      ("FireBreath", "吐息动作层", "吐息特效层", "吐息", 3, 18, 5.0),
      ("Thunder", "雷电动作层", "雷电特效层", "雷电", 3, 19, 4.2))),
)


def read_frames(folder, ffmpeg):
    pngs = sorted(folder.glob("*.png"))
    if pngs:
        numbers = [int(re.search(r"(\d+)\.png$", path.name)[1]) for path in pngs]
        if numbers != list(range(numbers[0], numbers[0] + len(pngs))):
            raise ValueError(f"Frame numbering has a gap in {folder}")
        return pngs[::2], False
    raise ValueError(f"No PNG frames found in {folder}")


def clean(path, video, body):
    image = np.array(Image.open(path).convert("RGBA"))
    rgb, alpha = image[:, :, :3], image[:, :, 3]
    if video:
        signal = rgb.max(axis=2).astype(np.float32)
        matte = np.clip((signal - 12) / (65 if body else 95), 0, 1)
        alpha[:] = np.rint(matte * 255).astype(np.uint8)
        rgb[:] = np.minimum(255, rgb / np.maximum(matte[:, :, None], .15)).astype(np.uint8)
    else:
        alpha[alpha < 24] = 0
    if body:
        margin = image.shape[0] // 30
        alpha[:margin] = 0
        alpha[-margin:] = 0
    return Image.fromarray(image)


def prepare_frames(paths, is_video, name, body):
    output = CACHE / name
    output.mkdir(parents=True, exist_ok=True)
    boxes = []
    for path in paths:
        image = clean(path, is_video, body)
        boxes.append(image.getbbox(alpha_only=True))
    occupied = [box for box in boxes if box]
    if not occupied or (body and not boxes[0]):
        raise ValueError(f"No visible frames in {paths[0].parent}")
    left = min(box[0] for box in occupied)
    top = min(box[1] for box in occupied)
    right = max(box[2] for box in occupied)
    bottom = max(box[3] for box in occupied)
    if body:
        rest = boxes[0]
        pivot_x, pivot_y = (rest[0] + rest[2]) / 2, rest[3]
        scale = BODY_HEIGHT / (rest[3] - rest[1])
    else:
        pivot_x, pivot_y = (left + right) / 2, (top + bottom) / 2
        scale = 480 / max(right - left, bottom - top)
    size = (max(1, round((right - left) * scale)), max(1, round((bottom - top) * scale)))
    pivot = ((pivot_x - left) * size[0] / (right - left) + 2,
             (pivot_y - top) * size[1] / (bottom - top) + 2)
    for index, path in enumerate(paths):
        picture = clean(path, is_video, body).crop((left, top, right, bottom)).resize(size, Image.Resampling.LANCZOS)
        frame = Image.new("RGBA", (size[0] + 4, size[1] + 4))
        frame.paste(picture, (2, 2))
        for pixel_x in (int(pivot[0]) - 1, int(pivot[0]) + 1):
            for pixel_y in (int(pivot[1]) - 1, int(pivot[1]) + 1):
                if frame.getpixel((pixel_x, pixel_y))[3] == 0:
                    frame.putpixel((pixel_x, pixel_y), (0, 0, 0, 1))
        frame.save(output / f"frame_{index:04d}.png")
    return len(paths), pivot, size


def prepare(folder, name, ffmpeg, body):
    if folder.is_dir() and any(folder.glob("*.png")):
        paths, is_video = read_frames(folder, ffmpeg)
        return prepare_frames(paths, is_video, name, body)
    videos = [folder] if folder.is_file() else list(folder.glob("*.mp4"))
    if len(videos) != 1:
        raise ValueError(f"Expected PNG frames or one MP4 in {folder}")
    with TemporaryDirectory(prefix=f"{name}_", dir=CACHE) as decoded:
        subprocess.run([
            str(ffmpeg), "-loglevel", "error", "-y", "-i", str(videos[0]),
            "-vf", f"fps={FPS}", str(Path(decoded) / "frame_%04d.png"),
        ], check=True)
        return prepare_frames(sorted(Path(decoded).glob("frame_*.png")), True, name, body)


def sequence(key, name, folder, action, ffmpeg, duration=None, **fields):
    count, pivot, size = prepare(folder, name, ffmpeg, action != 7)
    frames = unity.pack_frames(dict(monster=key, key=name, frame_count=count, pivot=pivot))
    path = OUTPUT / key / f"{name}.asset"
    base = dict(sequenceId=name, sourceFolder=folder.relative_to(ROOT).as_posix(), action=action,
                frameRate=FPS, playbackDuration=duration or count / FPS, loop=int(action == 0), frames=frames)
    base.update(fields)
    unity.write_asset(path, name, unity.SEQUENCE_SCRIPT, base)
    variant = dict(id=name, action=action, resource=path.relative_to(RESOURCES).with_suffix("").as_posix(),
                   skillKeys=[], archived=0)
    return variant, path, count, size


def import_boss(boss, ffmpeg, staff_wave_video=None):
    key, folder, label, aliases, idle, hit, death, scale, attacks = boss
    source = SOURCE / folder
    animations = [
        sequence(key, f"{key}_Idle", source / idle, 0, ffmpeg)[0],
        sequence(key, f"{key}_Hit", source / hit, 5, ffmpeg, .76, defenseFrame=3, releaseFrame=14)[0],
        sequence(key, f"{key}_Death", source / death, 6, ffmpeg, 2.7)[0],
    ]
    for suffix, body, vfx, skill, action, contact, width in attacks:
        name = f"{key}_{suffix}"
        _, frames_path, effect_count, extent = sequence(key, name + "Effect", source / vfx, 7, ffmpeg)
        definition = OUTPUT / key / f"{name}EffectDefinition.asset"
        unity.write_asset(definition, definition.stem, EFFECT_SCRIPT, dict(
            sequence=unity.asset_reference(frames_path), frameAnchors=[dict(x=0, y=0) for _ in range(effect_count)],
            projectileForward=dict(x=-1, y=0), referenceWidth=extent[0] / 100, referenceHeight=extent[1] / 100,
        ))
        duration = 1.40 if action == 2 else 2.45
        launch = 0
        if suffix in ("ArcBolt", "ArcWave", "AtomicBreath", "FireBreath"):
            placement = 1
            launch = 4 if suffix == "ArcBolt" else 8
        elif suffix in ("StarCoreBlast", "Thunder"):
            placement = 7
        elif suffix == "AbyssPressure":
            placement = 2
        else:
            placement = 0
        effect = dict(effect=unity.asset_reference(definition), placement=placement, sortWithCombatants=1,
                      startFrame=0, launchFrame=launch, contactFrame=contact,
                      endFrame=effect_count, firstEffectFrame=0, launchEffectFrame=launch,
                      contactEffectFrame=contact, impactIndex=0, width=width, opacity=1,
                      sourceOffset=dict(x=-.45 if placement in (1, 2) else .45, y=.66),
                      formationCoverage=dict(x=1, y=1))
        body_source = source / body
        if suffix == "ArcWave" and not body_source.exists() and staff_wave_video is not None:
            body_source = staff_wave_video
        animation, _, body_count, _ = sequence(
            key, name, body_source, action, ffmpeg, duration, targetsEnemy=1,
            impactFrames=[contact], impactFeedback=[dict(fileID=11400000, guid=unity.HEAVY_FEEDBACK, type=2)],
            effects=[effect],
        )
        if not 0 < contact < min(body_count, effect_count) or effect_count > body_count:
            raise ValueError(f"Invalid contact frame for {name}")
        animation["skillKeys"] = [skill, skill + "·" + label, re.sub(r"(?<!^)(?=[A-Z])", "_", suffix).lower()]
        if suffix == "ArcWave":
            animation["skillKeys"].extend(("暗影波", "殿主·暗影波", "shadow_wave", "palace_warden_shadow_wave"))
        animations.append(animation)
    print(f"{key}: {len(animations)} actions", flush=True)
    return dict(key=key, keys=[label, *aliases], sourceFacingRight=0, referenceBodyHeight=2.8, visualScale=scale,
                groundShadowSize=dict(x=.85, y=.16), groundShadowOffset=dict(x=0, y=0),
                groundShadowOpacity=.35, offset=dict(x=0, y=0), animations=animations)


def update_catalog(entries):
    source = CATALOG.read_text(encoding="utf-8")
    original_entries = re.split(r"(?m)(?=^  - key: )", source)
    replaced_keys = {entry["key"] for entry in entries} | {boss[3][0] for boss in BOSSES}
    cleaned = []
    for block in original_entries:
        key = re.match(r"  - key: (\w+)", block)
        if key and key[1] in replaced_keys:
            continue
        if key and key[1] == "Elite04":
            for alias in (BOSSES[1][2], *BOSSES[1][3]):
                block = block.replace(f"    - {alias}\n", "")
        cleaned.append(block)
    appended = "".join("  " + line + "\n" for line in yaml.safe_dump(entries, allow_unicode=True, sort_keys=False).splitlines())
    CATALOG.write_text("".join(cleaned).rstrip() + "\n" + appended, encoding="utf-8")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--ffmpeg", type=Path, required=True)
    parser.add_argument("--staff-wave-video", type=Path, help="Original staff wave MP4 when 动作层2 is absent")
    options = parser.parse_args()
    CACHE.mkdir(parents=True, exist_ok=True)
    unity.ART_ROOT, unity.CACHE = ART, CACHE
    unity.ensure_asset_directory(ART)
    unity.ensure_asset_directory(OUTPUT)
    for boss in BOSSES:
        unity.ensure_asset_directory(ART / boss[0])
        unity.ensure_asset_directory(OUTPUT / boss[0])
    with ThreadPoolExecutor(max_workers=3) as pool:
        entries = list(pool.map(lambda boss: import_boss(boss, options.ffmpeg, options.staff_wave_video), BOSSES))
    update_catalog(entries)
