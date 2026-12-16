import argparse
import re
import subprocess
from pathlib import Path


ROOT = Path(__file__).resolve().parents[3]
parser = argparse.ArgumentParser()
parser.add_argument("--output", type=Path, required=True)
args = parser.parse_args()
args.output.mkdir(parents=True, exist_ok=True)
source = (ROOT / "Assets/_Project/Scripts/UI/ProductionWorkTimePanel.cs").read_text(encoding="utf-8-sig")
members = []
for name in ("PreviewWorkTime", "RequestWorkTimePreview", "ConfirmWorkTime", "ClosePopup",
             "RebindSelectedFuel", "ClearPreviewAfterSelectionChange", "RefreshStateAfterServerConflict"):
    match = re.search(r"^    private void " + name + r"\b", source, re.M)
    assert match, name
    end = source.index("\n    }", match.end()) + len("\n    }")
    members.append(source[match.start():end])
models = (ROOT / "Assets/_Project/Scripts/Networking/BackendModels.cs").read_text(encoding="utf-8-sig")
definitions = []
for name in ("BackendResult<T>", "ProductionFuelResponse", "ProductionWorkStateResponse",
             "ProductionWorkTimeRequest", "ProductionWorkTimePreviewResponse", "ProductionWorkTimeConsumeResponse"):
    start = models.index("public sealed class " + name)
    end = models.index("\n}", start) + 2
    definitions.append(models[start:end])
template = Path(__file__).with_name("WorkTimeHarness.cs").read_text(encoding="utf-8")
harness = args.output.resolve() / "work-time-harness.cs"
harness.write_text(template.replace("/* WORK_TIME_METHODS */", "\n".join(members))
                   .replace("/* WORK_TIME_MODELS */", "\n".join(definitions)), encoding="utf-8")
editor = Path("D:/unity work space/2022.3.62f3c1/Editor/Data")
framework = Path("C:/Windows/Microsoft.NET/Framework64/v4.0.30319")
executable = args.output.resolve() / "work-time-harness.exe"
command = [str(editor / "NetCoreRuntime/dotnet.exe"), "exec", str(editor / "DotNetSdkRoslyn/csc.dll"),
           "/noconfig", "/nologo", "/nostdlib", "/nowarn:0649,0414", "/out:" + str(executable)]
command += ["/r:" + str(framework / name) for name in ("mscorlib.dll", "System.dll", "System.Core.dll")]
result = subprocess.run(command + [str(harness)], capture_output=True, text=True, encoding="utf-8", errors="replace")
assert result.returncode == 0, result.stdout + result.stderr
result = subprocess.run([str(executable)], capture_output=True, text=True, encoding="utf-8", errors="replace")
(args.output / "work-time-flow.log").write_text(result.stdout + result.stderr, encoding="utf-8")
print(result.stdout)
assert result.returncode == 0, result.stderr
