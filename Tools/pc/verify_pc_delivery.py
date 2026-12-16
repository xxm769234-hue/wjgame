import argparse
import hashlib
import json
import zipfile
from pathlib import Path

from prepare_windows_release import ROOT


def digest(path):
    with path.open("rb") as source:
        return hashlib.file_digest(source, "sha256").hexdigest()


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--label", required=True)
    args = parser.parse_args()
    if Path(args.label).name != args.label or args.label in (".", ".."):
        raise SystemExit("Label must be a single folder name")
    build = ROOT / "Builds/PC" / args.label
    delivery = Path("D:/ShuYuMengXing/Updates") / args.label
    manifest = json.loads((delivery / "package-manifest.json").read_text(encoding="utf-8"))
    archive = delivery / "ShuYuMengXing-PC-Server.zip"
    assert digest(archive) == manifest["zipSha256"]
    for record in manifest["files"]:
        shipped = delivery / "PC" / record["path"]
        assert shipped.stat().st_size == record["bytes"]
        assert digest(shipped) == record["sha256"] == digest(build / "Player" / record["path"]), record["path"]
    snapshots = json.loads((build / "source-snapshot.json").read_text(encoding="utf-8"))
    for record in snapshots:
        assert digest(ROOT / record["path"]) == record["sha256"], record["path"]
    sources = list(delivery.glob("Unity源码修复补充-*.zip"))
    assert len(sources) == 1
    with zipfile.ZipFile(sources[0]) as source_archive:
        assert len(source_archive.namelist()) == len(set(source_archive.namelist())), "Duplicate source archive entries"
        assert source_archive.testzip() is None
        records = json.loads(source_archive.read("源码文件清单.json"))
        for record in records:
            assert hashlib.sha256(source_archive.read(record["path"])).hexdigest() == record["sha256"]
            assert digest(ROOT / record["path"]) == record["sha256"], record["path"]
    report = {"passed": True, "pcFiles": len(manifest["files"]), "sourceFiles": len(records),
              "runtimeSourceFiles": len(snapshots), "pcZipBytes": archive.stat().st_size,
              "pcZipSha256": manifest["zipSha256"], "sourceZipBytes": sources[0].stat().st_size,
              "sourceZipSha256": digest(sources[0]), "buildSourceAndDeliveryMatch": True}
    (delivery / "validation/delivery-check.json").write_text(json.dumps(report, indent=2), encoding="utf-8")
    print(json.dumps(report, indent=2))


if __name__ == "__main__":
    main()
