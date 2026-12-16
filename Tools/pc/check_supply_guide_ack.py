import argparse
import json
import re
import subprocess
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
parser = argparse.ArgumentParser()
parser.add_argument("--output", type=Path, required=True)
args = parser.parse_args()
output = args.output.resolve()
output.mkdir(parents=True, exist_ok=True)
manager = (ROOT / "Assets/_Imported/weijun-game-project/Assets/Scripts/UI/PlayerOnboardingManager.cs").read_text(encoding="utf-8-sig")
panel = (ROOT / "Assets/_Project/Scripts/UI/ProductionWorkTimePanel.cs").read_text(encoding="utf-8-sig")
models = (ROOT / "Assets/_Project/Scripts/Networking/BackendModels.cs").read_text(encoding="utf-8-sig")


def member(source, pattern):
    match = re.search(pattern, source, re.M)
    assert match, pattern
    end = source.index("\n    }", match.end()) + len("\n    }")
    return source[match.start():end]


methods = [member(manager, r"^    (?:public|private) (?:static )?\w+ " + name + r"\(")
           for name in ("NotifyActionSucceeded", "RecordSupplyAcknowledgement", "IsSupplyAcknowledgementPending",
                        "RecordBusinessSuccess", "BusinessStepIdentity", "BeginMutation", "PendingStorageKey",
                        "SavePendingMutation", "RestorePendingIntent", "CanDisplayStep", "IsExplanationStep",
                        "IsSessionCurrent", "IsKnownGuide")]
definitions = [member(manager, r"^    private sealed class " + name + r"\b") for name in
               ("OnboardingCurrentData", "OnboardingStepData", "OnboardingPresentationParamsData",
                "OnboardingBusinessContextData", "OnboardingMutationRequest", "PendingIntent")]
server = json.loads((output / "supply-guide-server-check.json").read_text(encoding="utf-8"))
fixture = next(guide for guide in server["guides"] if guide["guideCode"] == "MAIN_FLOW")
assert fixture["currentStep"]["stepCode"] == "LEARN_FOOD_SUPPLY"
assert fixture["currentStep"]["completionType"] == "CLIENT_ACK"
template = Path(__file__).with_name("SupplyGuideAckHarness.cs").read_text(encoding="utf-8")
source = template.replace("/* SUPPLY_GUIDE_METHODS */", "\n".join(methods)).replace("/* SUPPLY_GUIDE_MODELS */", "\n".join(definitions))
source = source.replace("/* LIVE_FIXTURE */", json.dumps(json.dumps(fixture, ensure_ascii=True)))
ack_file = output / "supply-guide-ack-harness.cs"
ack_file.write_text(source, encoding="utf-8")
panel_methods = [member(panel, r"^    private void " + name + r"\b") for name in
                 ("PreviewWorkTime", "RequestWorkTimePreview", "ConfirmWorkTime", "ClosePopup", "RebindSelectedFuel",
                  "ClearPreviewAfterSelectionChange", "RefreshStateAfterServerConflict")]
panel_models = []
for name in ("BackendResult<T>", "ProductionFuelResponse", "ProductionWorkStateResponse", "ProductionWorkTimeRequest",
             "ProductionWorkTimePreviewResponse", "ProductionWorkTimeConsumeResponse"):
    start = models.index("public sealed class " + name)
    panel_models.append(models[start:models.index("\n}", start) + 2])
work_template = (ROOT / "Tools/content/tests/WorkTimeHarness.cs").read_text(encoding="utf-8")
work_source = work_template.replace("/* WORK_TIME_METHODS */", "\n".join(panel_methods)).replace("/* WORK_TIME_MODELS */", "\n".join(panel_models))
work_source = work_source.replace('if (actionKey == "OPEN_SUPPLY") notifications++;', 'if (actionKey == "OPEN_SUPPLY") notifications++; PlayerOnboardingManager.NotifyActionSucceeded(actionKey);')
work_source = work_source.replace("BackendGameService.Instance = new BackendGameService();", "PlayerOnboardingManager.ResetFixture(); BackendGameService.Instance = new BackendGameService();")
work_source = work_source.replace('panel = Ready(); service = BackendGameService.Instance;\n        panel.PreviewWorkTime(); service.AcceptPreview();',
                                'PlayerOnboardingManager.VerifyConfirmedSuccess(service.consumes);\n        panel = Ready(); service = BackendGameService.Instance;\n        panel.PreviewWorkTime(); service.AcceptPreview();', 1)
work_source = work_source.replace('string originalKey = service.key;', 'PlayerOnboardingManager.VerifyNoAck("Preview and pending consumption cannot ACK");\n        string originalKey = service.key;')
work_source = work_source.replace('Check(panel.popupObject.activeInHierarchy && panel.status == "timeout",', 'PlayerOnboardingManager.VerifyNoAck("Unconfirmed timeout cannot ACK");\n        Check(panel.popupObject.activeInHierarchy && panel.status == "timeout",')
work_source = work_source.replace('Console.WriteLine("Work time checks passed: " + checks);', '''
        panel = Ready(); service = BackendGameService.Instance;
        panel.ConfirmWorkTime(); service.AcceptPreview();
        service.consumeCallback(new BackendResult<ProductionWorkTimeConsumeResponse>(true, 200, "", new ProductionWorkTimeConsumeResponse { grantedWorkSeconds = 0 }));
        PlayerOnboardingManager.VerifyNoAck("Zero granted work time cannot auto-acknowledge");
        panel = Ready(); service = BackendGameService.Instance;
        panel.ConfirmWorkTime(); service.AcceptPreview(); service.Token = "changed-after-submit";
        service.consumeCallback(new BackendResult<ProductionWorkTimeConsumeResponse>(true, 200, "", new ProductionWorkTimeConsumeResponse { grantedWorkSeconds = 900 }));
        PlayerOnboardingManager.VerifyNoAck("Stale consume response cannot acknowledge after account switch");
        Console.WriteLine("Work time checks passed: " + checks);
        Console.WriteLine("Supply ACK checks passed: " + PlayerOnboardingManager.CheckCount);
''')
work_file = output / "supply-work-time-harness.cs"
work_file.write_text(work_source, encoding="utf-8")
editor = Path("D:/unity work space/2022.3.62f3c1/Editor/Data")
framework = Path("C:/Windows/Microsoft.NET/Framework64/v4.0.30319")
executable = output / "supply-guide-ack-harness.exe"
command = [str(editor / "NetCoreRuntime/dotnet.exe"), "exec", str(editor / "DotNetSdkRoslyn/csc.dll"),
           "/noconfig", "/nologo", "/nostdlib", "/nowarn:0649,0414", "/out:" + str(executable)]
command += ["/r:" + str(framework / name) for name in ("mscorlib.dll", "System.dll", "System.Core.dll", "System.Web.Extensions.dll")]
compiled = subprocess.run(command + [str(work_file), str(ack_file)], capture_output=True, text=True, encoding="utf-8", errors="replace")
assert compiled.returncode == 0, compiled.stdout + compiled.stderr
result = subprocess.run([str(executable)], capture_output=True, text=True, encoding="utf-8", errors="replace")
(output / "supply-guide-ack.log").write_text(result.stdout + result.stderr, encoding="utf-8")
report = {"passed": result.returncode == 0, "checks": result.stdout.count("PASS "), "liveAccountActions": False,
          "fixture": "MAIN_FLOW/LEARN_FOOD_SUPPLY/CLIENT_ACK", "scope": "Real panel and manager methods; stubbed transport boundary"}
(output / "supply-guide-ack-check.json").write_text(json.dumps(report, indent=2), encoding="utf-8")
print(result.stdout)
assert result.returncode == 0, result.stderr
