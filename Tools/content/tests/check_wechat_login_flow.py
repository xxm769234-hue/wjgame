"""Run the actual GameBoot handoff methods with stubbed external boundaries."""
import argparse
from pathlib import Path
import re
import subprocess

ROOT = Path(__file__).resolve().parents[3]
parser = argparse.ArgumentParser()
parser.add_argument('--output', type=Path, default=ROOT / 'Builds/Content/20261127-01/LoginFix/checks')
args = parser.parse_args()
args.output.mkdir(parents=True, exist_ok=True)
source = (ROOT / 'Assets/_Imported/weijun-game-project/Assets/Scripts/GameBoot.cs').read_text(encoding='utf-8-sig')

def member(name):
    pattern = r'^    (?:private|public) (?:void|IEnumerator|class) ' + re.escape(name) + r'(?:\(|\s)'
    match = re.search(pattern, source, re.M)
    assert match, name
    end = source.index('\n    }', match.end()) + len('\n    }')
    return source[match.start():end]

methods = '\n\n'.join(member(name) for name in [
    'TryWeChatLogin', 'BeginWeChatLogin', 'OnWeChatPrivacyAuthorized',
    'OnWeChatPrivacyAuthorizationFailed', 'OnWeChatLoginCodeReceived',
    'OnWeChatLoginFailed', 'SendAuthRequest', 'SetBusyState', 'WeChatLoginRequest',
    'WeChatRecoveryLoginRequest'])
template = Path(__file__).with_name('WeChatLoginFlowHarness.cs').read_text(encoding='utf-8')
editor = Path(r'D:/unity work space/2022.3.62f3c1/Editor/Data')
for regression in (True, False):
    name = 'old-busy-guard' if regression else 'fixed-login-flow'
    body = methods.replace('if (authRequestRunning)', 'if (requestRunning)') if regression else methods
    harness = args.output / (name + '.cs')
    harness.write_text(template.replace('/* GAMEBOOT_METHODS */', body), encoding='utf-8')
    exe = args.output / (name + '.exe')
    result = subprocess.run([
        str(editor / 'NetCoreRuntime/dotnet.exe'), 'exec', str(editor / 'DotNetSdkRoslyn/csc.dll'),
        '/noconfig', '/nologo', '/nostdlib', '/nowarn:0169,0649',
        '/r:C:/Windows/Microsoft.NET/Framework64/v4.0.30319/mscorlib.dll',
        '/r:C:/Windows/Microsoft.NET/Framework64/v4.0.30319/System.dll',
        '/out:' + str(exe.resolve()), str(harness.resolve())], capture_output=True, text=True, encoding='utf-8', errors='replace')
    assert result.returncode == 0, result.stdout + result.stderr
    run = subprocess.run([str(exe.resolve())], capture_output=True, text=True, encoding='utf-8', errors='replace')
    (args.output / (name + '.log')).write_text(run.stdout + run.stderr, encoding='utf-8')
    if regression:
        assert run.returncode != 0 and 'busy UI hands code to backend exactly once' in run.stderr, run.stdout + run.stderr
        print('PASS regression reproduced: old busy guard blocks backend handoff')
    else:
        print(run.stdout)
        assert run.returncode == 0, run.stderr
