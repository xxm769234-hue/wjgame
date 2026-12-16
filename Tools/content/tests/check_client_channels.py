import argparse
import re
import subprocess
from pathlib import Path


ROOT = Path(__file__).resolve().parents[3]
parser = argparse.ArgumentParser()
parser.add_argument("--output", type=Path, required=True)
args = parser.parse_args()
args.output.mkdir(parents=True, exist_ok=True)
scripts = ROOT / "Assets/_Imported/weijun-game-project/Assets/Scripts"
source = (scripts / "GameBootSteam.cs").read_text(encoding="utf-8-sig")
members = []
for name in ("InitializeLoginChannels", "ApplyChannelAvailability", "CanUseLegacyLogin"):
    match = re.search(r"^    private (?:IEnumerator|void|bool) " + name + r"\b", source, re.M)
    assert match, name
    end = source.index("\n    }", match.end()) + len("\n    }")
    members.append(source[match.start():end])
template = Path(__file__).with_name("ClientChannelHarness.cs").read_text(encoding="utf-8")
harness = args.output.resolve() / "client-channel-harness.cs"
harness.write_text(template.replace("/* GAMEBOOT_CHANNEL_METHODS */", "\n".join(members)), encoding="utf-8")
editor = Path("D:/unity work space/2022.3.62f3c1/Editor/Data")
framework = Path("C:/Windows/Microsoft.NET/Framework64/v4.0.30319")
for platform, defines in (("UNITY_WEBGL", "UNITY_WEBGL"),
                          ("UNITY_STANDALONE_WIN", "UNITY_STANDALONE_WIN"),
                          ("DIRECT_PC", "UNITY_STANDALONE_WIN;BOOKDREAM_DIRECT_PC;DISABLESTEAMWORKS")):
    executable = args.output.resolve() / (platform + ".exe")
    command = [str(editor / "NetCoreRuntime/dotnet.exe"), "exec", str(editor / "DotNetSdkRoslyn/csc.dll"),
               "/noconfig", "/nologo", "/nostdlib", "/nowarn:0649", "/define:" + defines, "/out:" + str(executable)]
    command += ["/r:" + str(framework / name) for name in ("mscorlib.dll", "System.dll", "System.Core.dll", "System.Web.Extensions.dll")]
    command += [str(scripts / "Net/ClientChannelAccess.cs"), str(harness)]
    result = subprocess.run(command, capture_output=True, text=True, encoding="utf-8", errors="replace")
    assert result.returncode == 0, result.stdout + result.stderr
    result = subprocess.run([str(executable)], capture_output=True, text=True, encoding="utf-8", errors="replace")
    (args.output / (platform + ".log")).write_text(result.stdout + result.stderr, encoding="utf-8")
    print(platform + "\n" + result.stdout)
    assert result.returncode == 0, result.stderr
