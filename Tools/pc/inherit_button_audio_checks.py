import hashlib
import json
import shutil
import zipfile
from pathlib import Path

from prepare_windows_release import ROOT


def main():
    previous = ROOT / "Builds/PC/20261204-PC-BattleGuidePolish"
    current = ROOT / "Builds/PC/20261204-PC-ButtonAudio"
    before = {record["path"]: record["sha256"] for record in json.loads((previous / "source-snapshot.json").read_text())}
    after = {record["path"]: record["sha256"] for record in json.loads((current / "source-snapshot.json").read_text())}
    changed = {path for path in before.keys() | after.keys() if before.get(path) != after.get(path)}
    expected = {"Assets/Editor/GameContentBuild.cs", "Assets/_Project/Scripts/Audio/SceneBackgroundMusic.cs",
                "Assets/_Imported/weijun-game-project/Assets/Scripts/UI/HomeModeEntryClickTarget.cs",
                "Assets/_Project/Scripts/Audio/UiButtonAudio.cs", "Assets/_Project/Scripts/Audio/UiButtonAudioTarget.cs"}
    assert changed == expected, sorted(changed)
    source = Path("D:/ShuYuMengXing/Updates/20261204-PC-BattleGuidePolish/Unity源码修复补充-20261204.zip")
    with zipfile.ZipFile(source) as archive:
        records = json.loads(archive.read("源码文件清单.json"))
        for record in records:
            if record["path"].startswith("Assets/") and record["path"] not in expected:
                assert hashlib.sha256((ROOT / record["path"]).read_bytes()).hexdigest() == record["sha256"], record["path"]
    rerun = {"runtime-check.json", "work-time-interaction.json", "battle-audio-runtime.json",
             "guide-target-access-check.json", "onboarding-land-drag-check.json"}
    earlier_report = current / "Checks/checks-inheritance.json"
    inherited = json.loads(earlier_report.read_text())["inheritedArtifacts"] if earlier_report.exists() else []
    for artifact in (previous / "Checks").iterdir():
        if artifact.suffix not in (".json", ".png", ".log") or artifact.name in rerun:
            continue
        destination = current / "Checks" / artifact.name
        if destination.exists():
            continue
        shutil.copy2(artifact, destination)
        inherited.append(artifact.name)
    report = {"baseline": previous.name, "changedRuntimeSources": sorted(changed),
              "unchangedSourceAndAssetHashesVerified": True, "inheritedArtifacts": sorted(inherited),
              "rerunReports": sorted(rerun | {"button-audio-check.json"})}
    (current / "Checks/checks-inheritance.json").write_text(json.dumps(report, indent=2), encoding="utf-8")
    print("Verified unchanged gameplay/assets; inherited", len(inherited), "artifacts. UI input, audio and player checks run again.")


if __name__ == "__main__":
    main()
