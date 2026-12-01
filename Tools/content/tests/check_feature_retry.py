import pathlib
import subprocess

ROOT = pathlib.Path(__file__).resolve().parents[3]
OUTPUT = ROOT / 'Builds/Content/20261127-01/DownloadOptimization/checks'
OUTPUT.mkdir(parents=True, exist_ok=True)
editor = pathlib.Path(r'D:/unity work space/2022.3.62f3c1/Editor/Data')
executable = OUTPUT / 'feature-retry.exe'
framework = pathlib.Path('C:/Windows/Microsoft.NET/Framework64/v4.0.30319')
command = [str(editor/'NetCoreRuntime/dotnet.exe'), 'exec', str(editor/'DotNetSdkRoslyn/csc.dll'),
    '/noconfig', '/nologo', '/nostdlib', '/nowarn:0649', '/out:' + str(executable)]
command += ['/r:' + str(framework/name) for name in ['mscorlib.dll','System.dll','System.Web.Extensions.dll']]
command += [str(ROOT/'Assets/_Imported/weijun-game-project/Assets/Scripts/Net/PlayerFeatureAccess.cs'),
    str(pathlib.Path(__file__).with_name('FeatureRetryHarness.cs'))]
result = subprocess.run(command, capture_output=True, text=True, encoding='utf-8', errors='replace')
assert result.returncode == 0, result.stdout + result.stderr
result = subprocess.run([str(executable)], capture_output=True, text=True, encoding='utf-8', errors='replace')
(OUTPUT/'feature-retry.log').write_text(result.stdout + result.stderr, encoding='utf-8')
print(result.stdout)
assert result.returncode == 0, result.stderr
