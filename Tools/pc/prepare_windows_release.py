import argparse
import hashlib
import json
import re
import shutil
from pathlib import Path

from PIL import Image


ROOT = Path(__file__).resolve().parents[2]
API = "https://api.shuyumengxing.com/api"
BACKGROUND_FOLDERS = (
    "Assets/_Project/Resources/BattleAnimations/Environment",
    "Assets/_Project/Resources/IdleAdventure/Backgrounds",
)


def sequence_texture_metadata(project, folders, recursive=False):
    frame_guids = set()
    for folder in folders:
        for asset in (project / folder).glob("**/*.asset" if recursive else "*.asset"):
            source = asset.read_text(encoding="utf-8-sig")
            frames = re.search(r"^  frames:\n(.*?)(?=^  [A-Za-z]|\Z)", source, re.M | re.S)
            if frames:
                frame_guids.update(re.findall(r"guid: ([0-9a-f]+)", frames.group(1)))
    if not frame_guids:
        raise RuntimeError("Full-screen background sequences are missing")
    remaining = set(frame_guids)
    metadata = set()
    for path in (project / "Assets").rglob("*.meta"):
        if path.name.lower().endswith((".png.meta", ".jpg.meta", ".jpeg.meta")):
            source = path.read_text(encoding="utf-8-sig")
            match = re.search(r"^guid: ([0-9a-f]+)$", source, re.M)
            if match and match.group(1) in frame_guids:
                metadata.add(path)
                remaining.discard(match.group(1))
    if remaining:
        raise RuntimeError("Background frame metadata missing: " + ", ".join(sorted(remaining)))
    return metadata


def background_texture_metadata(project):
    return sequence_texture_metadata(project, BACKGROUND_FOLDERS)


def enemy_texture_metadata(project):
    return sequence_texture_metadata(project, ("Assets/_Project/Resources/BattleAnimations/Enemies",), True)


def optimize_texture_metadata(path, background_frame=False, enemy_frame=False):
    source = path.read_text(encoding="utf-8-sig")
    if not re.search(r"^TextureImporter:", source, re.M):
        return False
    name = path.as_posix().lower()
    size_match = re.search(r"^  maxTextureSize: (\d+)$", source, re.M)
    maximum = int(size_match.group(1)) if size_match else 2048
    multiple = re.search(r"^  spriteMode: 2$", source, re.M) is not None
    readable = re.search(r"^  isReadable: 1$", source, re.M) is not None
    type_match = re.search(r"^  textureType: (\d+)$", source, re.M)
    texture_type = int(type_match.group(1)) if type_match else 0
    if texture_type not in (0, 8):
        return False
    runtime_atlas = any(part in name for part in (
        "/landmotion/clips/", "/battleui/damagenumbers/", "/summonbook/rolefragmenticons."))
    if enemy_frame or (background_frame and Path(str(path)[:-5]).is_file()):
        with Image.open(str(path)[:-5]) as image:
            maximum = 2 ** (max(image.size) - 1).bit_length()
    if not multiple and not runtime_atlas and not background_frame and not enemy_frame:
        background = any(part in name for part in ("背景", "/background", "mainbook", "bookbackground"))
        atlas = any(part in name for part in ("atlas", "cloud", "sheet", "landinfopanel", "controls"))
        cap = 2048 if background or atlas else 1024
        if "animationlibrary/" in name:
            cap = 512
        if any(part in name for part in ("/资源图标/", "/装备图标/", "/图标/", "/好友头像/", "/avatars/", "/icons/", "/smallicons/")):
            cap = 512
        maximum = min(maximum, cap)
    block = ("  - serializedVersion: 3\n"
             "    buildTarget: Standalone\n"
             f"    maxTextureSize: {maximum}\n"
             "    resizeAlgorithm: 0\n"
             f"    textureFormat: {4 if readable else 25 if enemy_frame or background_frame else 29}\n"
             f"    textureCompression: {0 if readable else 1}\n"
             f"    compressionQuality: {100 if enemy_frame or background_frame else 70}\n"
             f"    crunchedCompression: {0 if readable or enemy_frame or background_frame else 1}\n"
             "    allowsAlphaSplitting: 0\n"
             "    overridden: 1\n"
             "    ignorePlatformSupport: 0\n"
             "    androidETC2FallbackOverride: 0\n"
             "    forceMaximumCompressionQuality_BC6H_BC7: 0\n")
    match = re.search(r"^  platformSettings:\s*\n(?P<settings>(?:  - [\s\S]*?))(?=^  [A-Za-z])", source, re.M)
    if match is None:
        empty_match = re.search(r"^  platformSettings: \[\]\s*$", source, re.M)
        if empty_match:
            source = source[:empty_match.start()] + "  platformSettings:\n" + block + source[empty_match.end():]
        elif "  platformSettings:" not in source:
            source = source.rstrip() + "\n  platformSettings:\n" + block
        else:
            raise RuntimeError("Texture platform settings not recognized: " + str(path))
    else:
        settings = match.group("settings")
        settings = re.sub(r"^  - serializedVersion: \d+\n    buildTarget: Standalone\n[\s\S]*?(?=^  - serializedVersion:|\Z)", "", settings, flags=re.M)
        source = source[:match.start("settings")] + settings + block + source[match.end("settings"):]
    path.write_text(source, encoding="utf-8")
    return True


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--label", default="20261202-PC-Server")
    parser.add_argument("--resume", action="store_true")
    args = parser.parse_args()
    if not re.fullmatch(r"[A-Za-z0-9._-]+", args.label):
        raise SystemExit("Invalid label")
    output = ROOT / "Builds/PC" / args.label
    stage = output / "Staging"
    if stage.exists() and not args.resume:
        raise SystemExit("Staging already exists; choose another label")
    output.mkdir(parents=True, exist_ok=True)
    for folder in ("Assets", "Packages", "ProjectSettings"):
        print("Copying " + folder, flush=True)
        if not (stage / folder).exists():
            shutil.copytree(ROOT / folder, stage / folder)
    backgrounds = background_texture_metadata(stage)
    enemies = enemy_texture_metadata(stage)
    optimized = 0
    for metadata in (stage / "Assets").rglob("*.meta"):
        optimized += optimize_texture_metadata(metadata, background_frame=metadata in backgrounds, enemy_frame=metadata in enemies)
    print("Prepared Standalone texture compression: " + str(optimized), flush=True)
    config_path = stage / "Assets/_Imported/weijun-game-project/Assets/Resources/ApiConfig.json"
    config = json.loads(config_path.read_text(encoding="utf-8-sig"))
    config.update(developmentBaseUrl=API, productionBaseUrl=API)
    config_path.write_text(json.dumps(config, indent=2) + "\n", encoding="utf-8")
    for relative in ("Assets/_Project/Scripts/Networking/BackendApiClient.cs",
                     "Assets/_Imported/weijun-game-project/Assets/Scripts/Net/ApiRuntimeConfig.cs"):
        path = stage / relative
        path.write_text(path.read_text(encoding="utf-8-sig").replace("http://192.168.1.186:8080/api", API), encoding="utf-8")
    settings = stage / "ProjectSettings/ProjectSettings.asset"
    source = settings.read_text(encoding="utf-8-sig")
    source = source.replace("    Standalone: STEAMWORKS_NET", "    Standalone: BOOKDREAM_DIRECT_PC;DISABLESTEAMWORKS")
    settings.write_text(source, encoding="utf-8")
    definition = stage / "Assets/_Project/Scripts/SteamWindows/BookDream.SteamWindows.asmdef"
    data = json.loads(definition.read_text(encoding="utf-8-sig"))
    data["defineConstraints"].append("!DISABLESTEAMWORKS")
    definition.write_text(json.dumps(data, indent=2), encoding="utf-8")
    editor = stage / "Assets/Editor/WindowsServerBuild.cs"
    shutil.copy2(ROOT / "Tools/pc/WindowsServerBuild.cs", editor)
    shutil.copy2(ROOT / "Tools/pc/ValidatePcBackgrounds.cs", stage / "Assets/Editor/ValidatePcBackgrounds.cs")
    runtime = stage / "Assets/_Project/Scripts/WindowsReleaseProbe.cs"
    shutil.copy2(ROOT / "Tools/pc/WindowsReleaseProbe.cs", runtime)
    for cache in ("PackageCache", "ShaderCache"):
        source_cache = ROOT / "Library" / cache
        if source_cache.exists():
            shutil.copytree(source_cache, stage / "Library" / cache)
    profile = {"outputDirectory": (output / "Player").as_posix(), "apiBaseUrl": API,
               "webSocketUrl": "wss://api.shuyumengxing.com/api/ws/realtime", "optimizedTextureMetadata": optimized,
               "directAccountLogin": True, "localAssets": True, "preservedBackgroundFrames": len(backgrounds)}
    (stage / "ProjectSettings/WindowsRelease.json").write_text(json.dumps(profile, indent=2), encoding="utf-8")
    snapshot = []
    for path in sorted((ROOT / "Assets").rglob("*.cs")):
        snapshot.append({"path": path.relative_to(ROOT).as_posix(), "sha256": hashlib.sha256(path.read_bytes()).hexdigest()})
    (output / "source-snapshot.json").write_text(json.dumps(snapshot, indent=2), encoding="utf-8")
    (output / "release-profile.json").write_text(json.dumps(profile, indent=2), encoding="utf-8")
    print(json.dumps({"stage": str(stage), "output": str(output), "sourceFiles": len(snapshot)}), flush=True)


if __name__ == "__main__":
    main()
