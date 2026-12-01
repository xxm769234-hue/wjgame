import argparse
import json
import re
import shutil
import subprocess
from pathlib import Path


ROOT = Path(__file__).resolve().parents[2]


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--profile", type=Path, default=ROOT / "Tools/content/release-profile.json")
    parser.add_argument("--unity", type=Path)
    parser.add_argument("--build", action="store_true")
    parser.add_argument("--build-label")
    args = parser.parse_args()
    profile = json.loads(args.profile.read_text(encoding="utf-8-sig"))
    version = profile["contentVersion"]
    if not re.fullmatch(r"[A-Za-z0-9][A-Za-z0-9._-]{0,63}", version):
        raise SystemExit("Invalid contentVersion")
    label = args.build_label or version
    if not re.fullmatch(r"[A-Za-z0-9][A-Za-z0-9._-]{0,63}", label):
        raise SystemExit("Invalid build label")
    output = ROOT / "Builds/Content" / label
    staging = output / "Staging"
    if staging.exists():
        raise SystemExit(f"Staging already exists: {staging}. Choose a new version; existing files are never overwritten.")
    output.mkdir(parents=True, exist_ok=True)
    for directory in ("Assets", "Packages", "ProjectSettings"):
        print(f"Copying {directory} into isolated build project...", flush=True)
        shutil.copytree(ROOT / directory, staging / directory, ignore=shutil.ignore_patterns(".DS_Store", "Thumbs.db"))
    profile["outputDirectory"] = (output / "Release").as_posix()
    (staging / "ProjectSettings/ContentStaging.json").write_text(json.dumps(profile, indent=2), encoding="utf-8")
    (output / "release-profile.json").write_text(json.dumps(profile, indent=2), encoding="utf-8")
    editor = args.unity
    if editor is None:
        instance = json.loads((ROOT / "Library/EditorInstance.json").read_text(encoding="utf-8-sig"))
        editor = Path(instance["app_path"])
    command = [str(editor), "-batchmode", "-nographics", "-quit", "-projectPath", str(staging),
               "-buildTarget", "WebGL", "-executeMethod", "GameContentBuild.BuildRelease", "-logFile", str(output / "unity.log")]
    print(json.dumps({"command": command, "endpointConfigured": bool(profile.get("cdnBaseUrl"))}, indent=2), flush=True)
    if args.build:
        result = subprocess.run(command, cwd=ROOT)
        raise SystemExit(result.returncode)


if __name__ == "__main__":
    main()
