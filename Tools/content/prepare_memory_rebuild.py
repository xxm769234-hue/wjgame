import argparse
import json
import re
import shutil
import subprocess
from pathlib import Path


ROOT = Path(__file__).resolve().parents[2]


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("staging", type=Path)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    staging = args.staging.resolve()
    output = args.output.resolve()
    builds = (ROOT / "Builds/Content").resolve()
    if not staging.is_relative_to(builds) or not output.is_relative_to(builds):
        raise SystemExit("An isolated content build is required")
    marker = staging / "ProjectSettings/ContentStaging.json"
    if not marker.is_file() or output.exists():
        raise SystemExit("A reusable staging project and a fresh output directory are required")
    profile = json.loads((ROOT / "Tools/content/release-profile.json").read_text(encoding="utf-8-sig"))
    output.mkdir(parents=True)
    shutil.copy2(marker, output / "previous-staging-profile.json")
    restored = 0
    for metadata in (ROOT / "Assets").rglob("*.meta"):
        if "Resources" not in metadata.relative_to(ROOT).parts:
            continue
        match = re.search(r"^guid: ([a-f0-9]{32})$", metadata.read_text(encoding="utf-8-sig"), re.M)
        if not match:
            continue
        source = staging / "Assets/RemoteContent" / match[1] / metadata.name[:-5]
        if not source.is_file():
            continue
        target = staging / metadata.relative_to(ROOT).with_suffix("")
        if target.exists():
            raise SystemExit("Conflicting staged resource: " + str(target))
        target.parent.mkdir(parents=True, exist_ok=True)
        source.replace(target)
        Path(str(source) + ".meta").replace(Path(str(target) + ".meta"))
        restored += 1
    for directory in ("Assets", "Packages", "ProjectSettings"):
        print("Synchronizing current " + directory, flush=True)
        shutil.copytree(ROOT / directory, staging / directory, dirs_exist_ok=True)
    profile.update(buildPlayer=False, mobileSpriteMaxSize=1024, mobileBackgroundMaxSize=2048,
                   resourceIconMaxSize=512, outputDirectory=(output / "Release-WeChat").as_posix(),
                   nodePath=shutil.which("node") or "node")
    marker.write_text(json.dumps(profile, indent=2), encoding="utf-8")
    (output / "release-profile.json").write_text(json.dumps(profile, indent=2), encoding="utf-8")
    for name in ("GameContentWeChatBuild", "AuditMobileMemory", "ValidateMobileMemory"):
        shutil.copy2(ROOT / "Tools/content" / (name + ".cs"), staging / "Assets/Editor" / (name + ".cs"))
    shutil.copy2(ROOT / "Tools/content/GameContentWeChatRuntime.cs", staging / "Assets/ContentBootstrap/GameContentWeChatRuntime.cs")
    subprocess.run(["python", str(ROOT / "Tools/content/configure_current_release.py"), str(staging)], check=True)
    shutil.copy2(staging.parent / "source-snapshot.json", output / "source-snapshot.json")
    print(json.dumps({"staging": str(staging), "output": str(output), "restoredResources": restored}))


if __name__ == "__main__":
    main()
