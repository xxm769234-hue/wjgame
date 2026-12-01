import argparse
import json
from pathlib import Path


ROOT = Path(__file__).resolve().parents[2]
parser = argparse.ArgumentParser()
parser.add_argument("staging", type=Path)
args = parser.parse_args()
stage = args.staging.resolve()
mismatches = []
count = 0
for source in (ROOT / "Assets").rglob("*"):
    if not source.is_file() or source.suffix not in (".cs", ".jslib"):
        continue
    target = stage / source.relative_to(ROOT)
    expected = source.read_bytes()
    actual = target.read_bytes() if target.exists() else b"MISSING"
    if source.name in ("BackendApiClient.cs", "ApiRuntimeConfig.cs"):
        expected = expected.decode("utf-8-sig").replace("\r\n", "\n").replace("http://192.168.1.186:8080/api", "https://api.shuyumengxing.com/api")
        actual = actual.decode("utf-8-sig").replace("\r\n", "\n")
    if expected != actual:
        mismatches.append(source.relative_to(ROOT).as_posix())
    count += 1
result = {"sourceFilesCompared": count, "unexpectedDifferences": mismatches,
          "allowedDifferences": ["Two release API fallback URLs"]}
(stage.parent / "source-code-validation.json").write_text(json.dumps(result, indent=2) + "\n", encoding="utf-8")
print(json.dumps(result, indent=2))
raise SystemExit(1 if mismatches else 0)
