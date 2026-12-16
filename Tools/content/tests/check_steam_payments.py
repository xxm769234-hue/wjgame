import argparse
from pathlib import Path
import subprocess


ROOT = Path(__file__).resolve().parents[3]
parser = argparse.ArgumentParser()
parser.add_argument('--output', type=Path, default=ROOT / 'Library/SteamIntegration/Checks')
parser.add_argument('--editor-data', type=Path, default=Path('D:/unity work space/2022.3.62f3c1/Editor/Data'))
args = parser.parse_args()
args.output.mkdir(parents=True, exist_ok=True)
framework = Path('C:/Windows/Microsoft.NET/Framework64/v4.0.30319')
executable = args.output.resolve() / 'steam-payments.exe'
command = [str(args.editor_data / 'NetCoreRuntime/dotnet.exe'), 'exec',
           str(args.editor_data / 'DotNetSdkRoslyn/csc.dll'), '/noconfig', '/nologo',
           '/nostdlib', '/nowarn:0649', '/define:UNITY_STANDALONE_WIN', '/out:' + str(executable)]
command += ['/r:' + str(framework / name) for name in ['mscorlib.dll', 'System.dll', 'System.Core.dll', 'System.Web.Extensions.dll']]
source = ROOT / 'Assets/_Imported/weijun-game-project/Assets/Scripts/Net'
command += [str(source / name) for name in ['SteamPaymentContracts.cs', 'SteamPaymentService.cs', 'SteamPlatformBridge.cs']]
command += [str(Path(__file__).with_name('SteamPaymentHarness.cs'))]
compile_result = subprocess.run(command, capture_output=True, text=True, encoding='utf-8', errors='replace')
assert compile_result.returncode == 0, compile_result.stdout + compile_result.stderr
result = subprocess.run([str(executable)], capture_output=True, text=True, encoding='utf-8', errors='replace')
(args.output / 'steam-payments.log').write_text(result.stdout + result.stderr, encoding='utf-8')
print(result.stdout)
assert result.returncode == 0, result.stderr
