"""Import the approved terrain loops and sword guard VFX, without external executables.

python Tools/Animation/import_scene_guard.py scenes|guard|audio|all
Requires numpy, pillow, opencv-python, pyyaml and PyAV (FFmpeg libraries).
"""
import argparse
import json
import math
import wave
import zipfile
from pathlib import Path

import av
import cv2
import numpy as np
from PIL import Image, ImageDraw
import yaml

import import_minor_enemies as unity

ROOT = unity.ROOT
OUTPUT = ROOT / "Builds/SceneGuardImport"
SOURCE = ROOT / "Docs/场景动画"
GUARD_VIDEO = Path("C:/Users/KMYF/Downloads/MiniMax_H3_CombatV2_FL2V_00419_.mp4")
LAND = ROOT / "Assets/Resources/LandMotion"
GUARD = ROOT / "Assets/_Project/Resources/BattleAnimations/Enemies/EliteEnemies/Elite02"
FRAME_ROOT = OUTPUT / "SwordGuardTransparent"
SCENES = {
    "Grassland": "草原_2MP_循环预览x3.mp4",
    "Forest": "森林_2MP_循环预览x3.mp4",
    "Ocean": "海洋_2MP_循环预览x3.mp4",
    "Mountain": "山地_v3_首尾过渡_循环预览x3.mp4",
    "Volcano": "火山_2MP_循环预览x3.mp4",
    "Snowfield": "雪原_2MP_循环预览x3.mp4",
}
KEY = "SwordGuard_RangedEffect"


def guid(path):
    return unity.stable_guid(unity.relative_path(path))


def script_meta(path):
    unity.write_yaml(Path(str(path) + ".meta"), dict(fileFormatVersion=2, guid=guid(path),
        MonoImporter=dict(externalObjects={}, serializedVersion=2, defaultReferences=[], executionOrder=0,
                          icon=dict(fileID=0), userData="", assetBundleName="", assetBundleVariant="")))


def load_asset(path):
    text = path.read_text(encoding="utf-8")
    return yaml.safe_load(text[text.index("MonoBehaviour:"):])["MonoBehaviour"]


def texture_meta(path):
    template = ROOT / "Assets/Resources/LandTerrains/Grassland.png.meta"
    data = yaml.safe_load(template.read_text(encoding="utf-8"))
    data["guid"] = guid(path)
    importer = data["TextureImporter"]
    importer.update(textureType=0, spriteMode=0, maxTextureSize=4096, alphaUsage=0, alphaIsTransparency=0,
                    isReadable=0, nPOTScale=0, spriteGenerateFallbackPhysicsShape=0)
    importer["spriteSheet"].update(sprites=[], nameFileIdTable={})
    for platform in importer["platformSettings"]:
        platform.update(maxTextureSize=4096, textureFormat=-1, textureCompression=1, overridden=0)
    unity.write_yaml(Path(str(path) + ".meta"), data)


def scenes():
    script = ROOT / "Assets/_Project/Scripts/Land/LandSceneAnimation.cs"
    script_meta(script)
    unity.ensure_asset_directory(LAND / "Clips")
    report = []
    previews = []
    for key, filename in SCENES.items():
        source = SOURCE / filename
        video = cv2.VideoCapture(str(source))
        total = int(video.get(cv2.CAP_PROP_FRAME_COUNT))
        fps = video.get(cv2.CAP_PROP_FPS)
        assert video.isOpened() and total > 0 and total % 3 == 0, filename
        loop_frames = total // 3
        duration = loop_frames / fps
        count = round(duration * 12)
        indices = [min(loop_frames - 1, round(index * loop_frames / count)) for index in range(count)]
        columns = 7
        rows = math.ceil(count / columns)
        frame_size, cell_size = (512, 382), (516, 388)
        atlas = Image.new("RGB", (columns * cell_size[0], rows * cell_size[1]))
        selected = []
        small_all = []
        for index in range(loop_frames):
            ok, bgr = video.read()
            assert ok, (filename, index)
            rgb = cv2.cvtColor(bgr, cv2.COLOR_BGR2RGB)
            small_all.append(cv2.resize(rgb, (256, 191)).astype(np.float32))
            if index not in indices:
                continue
            picture = Image.fromarray(rgb).resize(frame_size, Image.Resampling.LANCZOS)
            selected.append(picture)
            cell = Image.fromarray(np.pad(np.asarray(picture), ((3, 3), (2, 2), (0, 0)), mode="edge"))
            slot = indices.index(index)
            atlas.paste(cell, (slot % columns * cell_size[0], slot // columns * cell_size[1]))
        video.release()
        path = LAND / "Clips" / (key + "_Atlas.jpg")
        atlas.save(path, quality=88, optimize=True)
        texture_meta(path)
        unity.write_asset(LAND / "Clips" / (key + ".asset"), key, guid(script), dict(
            atlas=unity.asset_reference(path, 2800000), columns=columns, rows=rows, frameCount=count,
            duration=duration, cellSize=dict(x=cell_size[0], y=cell_size[1]),
            frameSize=dict(x=frame_size[0], y=frame_size[1])))
        record = dict(key=key, source=source.relative_to(ROOT).as_posix(), source_fps=fps,
            source_loop_frames=loop_frames, duration=duration, frames=count, sample_indices=indices,
            frame_size=frame_size, atlas_size=atlas.size, seam_mae=float(np.mean(abs(small_all[-1]-small_all[0]))),
            typical_frame_mae=float(np.median([np.mean(abs(after - before))
                for before, after in zip(small_all, small_all[1:])])))
        report.append(record)
        previews.append((key, selected))
        print(f"{key}: {count} frames / {duration:.3f}s / {atlas.size}", flush=True)
    OUTPUT.mkdir(parents=True, exist_ok=True)
    (OUTPUT / "terrain_import.json").write_text(json.dumps(report, indent=2, ensure_ascii=False), encoding="utf-8")
    review = []
    for step in range(90):
        sheet = Image.new("RGB", (960, 520), "#253047")
        draw = ImageDraw.Draw(sheet)
        for slot, ((key, frames), record) in enumerate(zip(previews, report)):
            index = int((step / 15 % record["duration"]) / record["duration"] * len(frames))
            picture = frames[index].resize((312, 233), Image.Resampling.LANCZOS)
            position_x, position_y = slot % 3 * 320 + 4, slot // 3 * 260 + 22
            sheet.paste(picture, (position_x, position_y))
            draw.text((position_x, position_y - 17), key, fill="white")
        review.append(sheet)
    review[0].save(OUTPUT / "terrain_preview.webp", save_all=True, append_images=review[1:], duration=67, loop=0, quality=80)


def key_green(rgb):
    colors = rgb.astype(np.float32)
    background = np.median(colors[:20].reshape(-1, 3), axis=0)
    excess = colors[:,:,1] - np.maximum(colors[:,:,0], colors[:,:,2])
    screen_excess = background[1] - max(background[0], background[2])
    alpha = 1 - np.clip(excess / max(1, screen_excess - 3), 0, 1)
    alpha[alpha < .025] = 0
    safe = np.maximum(alpha[:,:,None], .001)
    clean = np.clip((colors-background*(1-safe))/safe, 0, 255)
    clean[:,:,1] = np.minimum(clean[:,:,1], np.maximum(clean[:,:,0], clean[:,:,2]))
    clean[alpha == 0] = 0
    return Image.fromarray(np.dstack((clean, alpha*255)).astype(np.uint8))


def guard():
    FRAME_ROOT.mkdir(parents=True, exist_ok=True)
    cache = OUTPUT / "RuntimeFrames"
    (cache / KEY).mkdir(parents=True, exist_ok=True)
    video = cv2.VideoCapture(str(GUARD_VIDEO))
    fps = video.get(cv2.CAP_PROP_FPS)
    count = int(video.get(cv2.CAP_PROP_FRAME_COUNT))
    anchors, pictures = [], []
    for index in range(count):
        ok, bgr = video.read()
        assert ok, (GUARD_VIDEO, index)
        picture = key_green(cv2.cvtColor(bgr, cv2.COLOR_BGR2RGB))
        picture.save(FRAME_ROOT / f"frame_{index:04d}.png")
        runtime = picture.resize((1072,608), Image.Resampling.LANCZOS)
        runtime.save(cache / KEY / f"frame_{index:04d}.png")
        if index < 10:
            pixels = np.asarray(picture)
            rows, columns = np.where(pixels[:,:,3] > 220)
            bottom = rows.max()
            position_x = float(np.median(columns[rows >= bottom - 3])) * .5
            position_y = float(bottom) * .5
        else:
            position_x, position_y = 704 * .5, 1048 * .5
        anchors.append(dict(x=float((position_x - 536) / 100), y=float((304 - position_y) / 100)))
        if index in (0, 4, 8, 13, 18, 26, 38, 50, 62, 72):
            pictures.append((index, runtime))
    video.release()
    record = dict(key=KEY, monster="SwordGuard", action="Effect", source=str(GUARD_VIDEO),
        frame_count=count, source_fps=fps, size=[1072,608], pivot=[536,304], duration=count/fps, foot_contacts=[])
    unity.CACHE = cache
    unity.ART_ROOT = ROOT / "Assets/_Project/Art/AnimationLibrary/SkillEffects"
    refs = unity.pack_frames(record)
    sequence = GUARD / (KEY + "_Frames.asset")
    unity.write_asset(sequence, KEY + "_Frames", unity.SEQUENCE_SCRIPT, dict(
        sequenceId=KEY, sourceFolder=str(GUARD_VIDEO), action=7, frameRate=fps,
        playbackDuration=count/fps, frames=refs, loop=0, targetsEnemy=0))
    effect = GUARD / (KEY + ".asset")
    unity.write_asset(effect, KEY, "4a8092a433058a04a8391eccf58aae8e", dict(
        sequence=unity.asset_reference(sequence), referenceWidth=10.72, referenceHeight=6.08,
        projectileForward=dict(x=-.63,y=-.78), frameAnchors=anchors))
    record["contact_effect_frame"] = 10
    (FRAME_ROOT / "source.json").write_text(json.dumps(record, indent=2), encoding="utf-8")
    with zipfile.ZipFile(OUTPUT / "SwordGuard_TransparentFrames.zip", "w", zipfile.ZIP_DEFLATED) as archive:
        for path in sorted(FRAME_ROOT.glob("*")):
            archive.write(path, path.name)
    sheet = Image.new("RGB", (1280, 840), "#253047")
    draw = ImageDraw.Draw(sheet)
    for slot, (index, picture) in enumerate(pictures):
        thumb = picture.resize((420, 238), Image.Resampling.LANCZOS)
        position_x, position_y = (slot % 3) * 426, (slot // 3) * 210
        thumb.thumbnail((420, 188))
        sheet.paste(thumb, (position_x, position_y), thumb)
        draw.text((position_x + 4, position_y + 190), str(index), fill="white")
    sheet.save(OUTPUT / "guard_keyed.jpg")
    print("Guard: exported all 73 transparent source frames and runtime atlases", flush=True)


def write_wav(path, samples, rate):
    path.parent.mkdir(parents=True, exist_ok=True)
    with wave.open(str(path), "wb") as stream:
        stream.setnchannels(samples.shape[0])
        stream.setsampwidth(2)
        stream.setframerate(rate)
        stream.writeframes((np.clip(samples.T, -1, 1) * 32767).astype("<i2").tobytes())


def decode_audio():
    container = av.open(str(GUARD_VIDEO))
    stream = container.streams.audio[0]
    resampler = av.AudioResampler(format="fltp", layout="mono", rate=32000)
    samples = []
    for frame in container.decode(stream):
        samples.extend(resampled.to_ndarray() for resampled in resampler.resample(frame))
    samples.extend(resampled.to_ndarray() for resampled in resampler.resample(None))
    container.close()
    return np.concatenate(samples,axis=1)


def tempo(samples, length, rate=32000):
    speed = samples.shape[1] / (length * rate)
    graph = av.filter.Graph()
    source = graph.add_abuffer(sample_rate=rate, format="fltp", layout="mono", time_base=f"1/{rate}")
    current = source
    while speed > 2:
        node = graph.add("atempo", "2")
        current.link_to(node)
        current = node
        speed /= 2
    node = graph.add("atempo", str(speed))
    current.link_to(node)
    sink = graph.add("abuffersink")
    node.link_to(sink)
    graph.configure()
    frame = av.AudioFrame.from_ndarray(np.ascontiguousarray(samples), format="fltp", layout="mono")
    frame.sample_rate = rate
    frame.pts = 0
    source.push(frame)
    source.push(None)
    result = []
    while True:
        try:
            result.append(sink.pull().to_ndarray())
        except av.error.EOFError:
            break
    output = np.concatenate(result, axis=1)
    count = round(length * rate)
    output = np.pad(output, ((0, 0), (0, max(0, count - output.shape[1]))))[:, :count]
    fade = min(160, count // 2)
    output[:, :fade] *= np.linspace(0, 1, fade)
    output[:, -fade:] *= np.linspace(1, 0, fade)
    return output


def audio():
    samples = decode_audio()
    write_wav(OUTPUT / "SwordGuard_OriginalAudio.wav", samples, 32000)
    runtime_audio = ROOT / "Assets/_Project/Resources/BattleAnimations/Audio/VideoSkills/SwordGuard_RangedEffect.wav"
    sequence = load_asset(GUARD / "Elite02_Normal.asset")
    launch_time = sequence["frameTimes"][17]
    contact_time = sequence["frameTimes"][29]
    contact_sample = round(10 / 30 * 32000)
    flight = tempo(samples[:,:contact_sample], contact_time - launch_time)
    impact = tempo(samples[:,contact_sample:round(73/30*32000)], sequence["playbackDuration"] - contact_time)
    write_wav(runtime_audio, np.concatenate((flight, impact), axis=1), 32000)
    template = ROOT / "Assets/_Project/Resources/BattleAnimations/Audio/Approved20261103/Originals/技能攻击/刺客.wav.meta"
    metadata = yaml.safe_load(template.read_text(encoding="utf-8"))
    metadata["guid"] = guid(runtime_audio)
    unity.write_yaml(Path(str(runtime_audio) + ".meta"), metadata)
    bins=[float(np.sqrt(np.mean(chunk**2))) for chunk in np.array_split(samples,73,axis=1)]
    (OUTPUT / "audio_rms.json").write_text(json.dumps(bins),encoding="utf-8")
    print("Audio: decoded original mono track", samples.shape[1]/32000, flush=True)


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("command", choices=["scenes", "guard", "audio", "all"])
    command = parser.parse_args().command
    OUTPUT.mkdir(parents=True, exist_ok=True)
    if command in ("scenes", "all"):
        scenes()
    if command in ("guard", "all"):
        guard()
    if command in ("audio", "all"):
        audio()
