import argparse
import json
import re
import shutil
import subprocess
from pathlib import Path


ROOT = Path(__file__).resolve().parents[2]


def prepare(staging, sdk_assets):
    staging = staging.resolve()
    if not staging.is_relative_to((ROOT / "Builds/Content").resolve()):
        raise ValueError("Expected isolated content staging project")
    marker = staging / "ProjectSettings/ContentStaging.json"
    profile = json.loads(marker.read_text(encoding="utf-8-sig"))
    output = staging.parent / "Release-WeChat"
    if output.exists():
        raise ValueError("WeChat output already exists; preserve it and use a new content version")
    restored = 0
    for metadata in (ROOT / "Assets").rglob("*.meta"):
        relative = metadata.relative_to(ROOT)
        if "Resources" not in relative.parts or metadata.name.endswith(".meta.meta"):
            continue
        match = re.search(r"^guid: ([a-f0-9]{32})$", metadata.read_text(encoding="utf-8-sig"), re.M)
        if not match:
            continue
        source = staging / "Assets/RemoteContent" / match[1] / metadata.name[:-5]
        if not source.is_file():
            continue
        target = staging / relative.with_suffix("")
        if target.exists():
            raise ValueError("Refusing to overwrite staged asset: " + str(target))
        target.parent.mkdir(parents=True, exist_ok=True)
        source.replace(target)
        Path(str(source) + ".meta").replace(Path(str(target) + ".meta"))
        restored += 1
    for directory in ("WX-WASM-SDK-V2", "WebGLTemplates"):
        shutil.copytree(sdk_assets / directory, staging / "Assets" / directory, dirs_exist_ok=True)
    sdk_root = staging / "Assets/WX-WASM-SDK-V2"
    for relative, optional in (("Editor/WxWasmSDKEditor.asmdef", "Unity.InstantGame.Editor"),
                               ("Runtime/WxWasmSDKRuntime.asmdef", "GUID:39e0a8d734341a748a11d45f50641371")):
        path = sdk_root / relative
        assembly = json.loads(path.read_text(encoding="utf-8-sig"))
        assembly["references"] = [reference for reference in assembly["references"] if reference != optional]
        path.write_text(json.dumps(assembly, indent=2), encoding="utf-8")
    for filename in ("GameContentBuild.cs", "GameContentBuild.cs.meta"):
        shutil.copy2(ROOT / "Assets/Editor" / filename, staging / "Assets/Editor" / filename)
    shutil.copy2(ROOT / "Tools/content/GameContentWeChatBuild.cs", staging / "Assets/Editor/GameContentWeChatBuild.cs")
    (staging / "Assets/ContentBootstrap").mkdir(exist_ok=True)
    shutil.copy2(ROOT / "Tools/content/GameContentWeChatRuntime.cs", staging / "Assets/ContentBootstrap/GameContentWeChatRuntime.cs")
    output.mkdir()
    if (staging.parent / "Release/bundle-build").is_dir():
        shutil.copytree(staging.parent / "Release/bundle-build", output / "bundle-build")
    if (sdk_assets.parent / "sdk-source.json").is_file():
        shutil.copy2(sdk_assets.parent / "sdk-source.json", output / "sdk-source.json")
    source_profile = json.loads((ROOT / "Tools/content/release-profile.json").read_text(encoding="utf-8-sig"))
    profile.update({"buildPlayer": False, "outputDirectory": output.as_posix(),
                    "wechatAppId": source_profile["wechatAppId"], "nodePath": shutil.which("node") or "node"})
    marker.write_text(json.dumps(profile, indent=2), encoding="utf-8")
    print(json.dumps({"staging": str(staging), "output": str(output), "restoredResourceFiles": restored}, indent=2))
    return staging


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("staging", type=Path)
    parser.add_argument("sdk_assets", type=Path)
    parser.add_argument("--build", action="store_true")
    parser.add_argument("--unity", type=Path)
    args = parser.parse_args()
    staging = prepare(args.staging, args.sdk_assets)
    if args.build:
        editor = args.unity
        if editor is None:
            instance = json.loads((ROOT / "Library/EditorInstance.json").read_text(encoding="utf-8-sig"))
            editor = Path(instance["app_path"])
        command = [str(editor), "-batchmode", "-nographics", "-quit", "-projectPath", str(staging),
                   "-buildTarget", "WebGL", "-executeMethod", "GameContentWeChatBuild.Build", "-logFile", str(staging.parent / "unity-wechat.log")]
        raise SystemExit(subprocess.run(command, cwd=ROOT).returncode)


if __name__ == "__main__":
    main()
