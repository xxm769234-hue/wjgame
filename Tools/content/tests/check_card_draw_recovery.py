import argparse
import re
import subprocess
from pathlib import Path


ROOT = Path(__file__).resolve().parents[3]
parser = argparse.ArgumentParser()
parser.add_argument("--output", type=Path, required=True)
args = parser.parse_args()
args.output.mkdir(parents=True, exist_ok=True)
ui = ROOT / "Assets/_Imported/weijun-game-project/Assets/Scripts/UI"
source = (ui / "HomePageUIPlayerApi.cs").read_text(encoding="utf-8-sig")
members = []
for name in ("BeginServerCardDraw", "DrawServerCards"):
    match = re.search(r"^    private (?:void|IEnumerator) " + name + r"\b", source, re.M)
    assert match, name
    end = source.index("\n    }", match.end()) + len("\n    }")
    members.append(source[match.start():end])
pity = (ui / "HomePageUISummonPity.cs").read_text(encoding="utf-8")
for name in ("ResetSummonPityState", "HasValidSummonPity", "ApplySummonPity", "ReadSummonPity", "SummonPityCaption"):
    match = re.search(r"^    private (?:static )?(?:void|bool|string|IEnumerator) " + name + r"\b", pity, re.M)
    assert match, name
    end = pity.index("\n    }", match.end()) + len("\n    }")
    members.append(pity[match.start():end])
models = []
for name in ("CardDrawData", "CardDrawResultResponse", "CardDrawPoolData", "CardDrawCardResponse", "CardDrawOptionResponse", "CardDrawQualityProbability"):
    start = source.index("    private class " + name)
    end = source.index("\n    }", start) + len("\n    }")
    models.append(source[start:end])
template = Path(__file__).with_name("CardDrawRecoveryHarness.cs").read_text(encoding="utf-8")
harness = args.output.resolve() / "card-draw-recovery-harness.cs"
harness.write_text(template.replace("__METHODS__", "\n".join(members)).replace("__MODELS__", "\n".join(models)), encoding="utf-8")
editor = Path("D:/unity work space/2022.3.62f3c1/Editor/Data")
framework = Path("C:/Windows/Microsoft.NET/Framework64/v4.0.30319")
executable = args.output.resolve() / "card-draw-recovery-harness.exe"
command = [str(editor / "NetCoreRuntime/dotnet.exe"), "exec", str(editor / "DotNetSdkRoslyn/csc.dll"),
           "/noconfig", "/nologo", "/nostdlib", "/nowarn:0649,0414", "/out:" + str(executable)]
command += ["/r:" + str(framework / name) for name in ("mscorlib.dll", "System.dll", "System.Core.dll", "System.Web.Extensions.dll")]
result = subprocess.run(command + [str(harness), str(ui / "HomePageUICardDrawRecovery.cs")], capture_output=True, text=True, encoding="utf-8", errors="replace")
assert result.returncode == 0, result.stdout + result.stderr
result = subprocess.run([str(executable)], capture_output=True, text=True, encoding="utf-8", errors="replace")
(args.output / "card-draw-recovery.log").write_text(result.stdout + result.stderr, encoding="utf-8")
print(result.stdout)
assert result.returncode == 0, result.stderr
