import pathlib
import re
import subprocess

ROOT = pathlib.Path(__file__).resolve().parents[3]
OUTPUT = ROOT / 'Builds/Content/20261127-01/DownloadOptimization/checks'
OUTPUT.mkdir(parents=True, exist_ok=True)
source = (ROOT / 'Assets/_Project/Scripts/Content/GameContent.cs').read_text(encoding='utf-8-sig')

def member(name):
    match = re.search(r'^    private (?:static )?(?:sealed class|IEnumerator|void|int) ' + name + r'\b', source, re.M)
    assert match, name
    end = source.index('\n    }', match.end()) + len('\n    }')
    return source[match.start():end]

members = '\n'.join(member(name) for name in ['BundleState', 'BundleBatch', 'EnsureBundles', 'GetBundleCacheStatus', 'UpdateBatchProgress', 'DownloadBatchWorker', 'EnsureBundle'])
template = pathlib.Path(__file__).with_name('ContentDownloadHarness.cs').read_text(encoding='utf-8')
harness = OUTPUT / 'content-downloads.cs'
limits = '\n'.join(re.findall(r'^    private const (?:int|long) MaxConcurrent\w+ = \d+;', source, re.M))
harness.write_text(template.replace('/* CONTENT_METHODS */', members).replace('/* CONTENT_LIMITS */', limits), encoding='utf-8')
editor = pathlib.Path(r'D:/unity work space/2022.3.62f3c1/Editor/Data')
executable = OUTPUT / 'content-downloads.exe'
result = subprocess.run([str(editor/'NetCoreRuntime/dotnet.exe'), 'exec', str(editor/'DotNetSdkRoslyn/csc.dll'),
    '/noconfig', '/nologo', '/nostdlib', '/nowarn:0649',
    '/r:C:/Windows/Microsoft.NET/Framework64/v4.0.30319/mscorlib.dll',
    '/r:C:/Windows/Microsoft.NET/Framework64/v4.0.30319/System.dll',
    '/r:C:/Windows/Microsoft.NET/Framework64/v4.0.30319/System.Core.dll',
    '/out:' + str(executable), str(harness)], capture_output=True, text=True, encoding='utf-8', errors='replace')
assert result.returncode == 0, result.stdout + result.stderr
result = subprocess.run([str(executable)], capture_output=True, text=True, encoding='utf-8', errors='replace')
(OUTPUT / 'content-downloads.log').write_text(result.stdout + result.stderr, encoding='utf-8')
print(result.stdout)
assert result.returncode == 0, result.stderr
