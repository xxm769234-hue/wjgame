import argparse
import json
import shutil
from pathlib import Path


ROOT = Path(__file__).resolve().parents[2]
parser = argparse.ArgumentParser()
parser.add_argument("previous", type=Path)
parser.add_argument("target", type=Path)
args = parser.parse_args()
previous = args.previous.resolve()
target = args.target.resolve()
builds = (ROOT / "Builds/Content").resolve()
assert previous.is_relative_to(builds) and target.is_relative_to(builds) and previous != target
assert (previous / "build-complete.txt").exists()
assert (target / "Staging/ProjectSettings/ContentStaging.json").exists()
snapshot = target / "SourceSnapshotAssets"
assert not snapshot.exists()
staged_assets = (target / "Staging/Assets").resolve()
assert staged_assets.is_relative_to(target) and snapshot.resolve().is_relative_to(target)
shutil.move(str(staged_assets), str(snapshot))
shutil.copytree(previous / "Staging/Assets", staged_assets)
shutil.copytree(previous / "Release-WeChat/cdn", target / "Release-WeChat/cdn")
shutil.copy2(previous / "Release-WeChat/release-report.json", target / "Release-WeChat/release-report.json")
for name in ("GameContentRunner.cs", "GameContentRunner.cs.meta"):
    shutil.copy2(ROOT / "Assets/_Project/Scripts/Content" / name, staged_assets / "_Project/Scripts/Content" / name)
for name in ("ValidateLoadingOverlay", "ValidateCurrentRelease"):
    shutil.copy2(ROOT / "Tools/content" / (name + ".cs"), staged_assets / "Editor" / (name + ".cs"))
report = {"verifiedResourceSource": str(previous), "target": str(target), "change": "Loading canvas sorting order and validation tools only"}
(target / "reexport-source.json").write_text(json.dumps(report, indent=2), encoding="utf-8")
print(json.dumps(report, indent=2))
