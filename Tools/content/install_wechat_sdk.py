import argparse
import hashlib
import json
import tarfile
import zipfile
from pathlib import Path, PurePosixPath


ROOT = Path(__file__).resolve().parents[2]


def install(package, destination):
    destination = destination.resolve()
    if not destination.is_relative_to((ROOT / "Builds/Content").resolve()):
        raise ValueError("SDK installation is restricted to the isolated Builds/Content directory")
    if destination.exists():
        raise ValueError("SDK extraction destination already exists")
    if zipfile.is_zipfile(package):
        archive = zipfile.ZipFile(package)
        names = archive.namelist()
        read = archive.read
    else:
        archive = tarfile.open(package)
        names = archive.getnames()
        read = lambda name: archive.extractfile(name).read()
    assets = 0
    with archive:
        for name in names:
            if not name.endswith("/pathname"):
                continue
            relative = PurePosixPath(read(name).decode("utf-8").strip())
            if relative.is_absolute() or ".." in relative.parts or relative.parts[0] != "Assets":
                raise ValueError("Unexpected SDK asset path: " + str(relative))
            path = destination.joinpath(*relative.parts)
            if not path.resolve().is_relative_to(destination):
                raise ValueError("SDK asset escapes destination")
            prefix = name.rsplit("/", 1)[0]
            if prefix + "/asset" in names:
                path.parent.mkdir(parents=True, exist_ok=True)
                path.write_bytes(read(prefix + "/asset"))
                assets += 1
            else:
                path.mkdir(parents=True, exist_ok=True)
            if prefix + "/asset.meta" in names:
                Path(str(path) + ".meta").write_bytes(read(prefix + "/asset.meta"))
    with package.open("rb") as stream:
        checksum = hashlib.file_digest(stream, "sha256").hexdigest()
    record = {"package": package.name, "sha256": checksum, "assetFiles": assets}
    (destination / "sdk-source.json").write_text(json.dumps(record, indent=2), encoding="utf-8")
    return record


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("package", type=Path)
    parser.add_argument("destination", type=Path)
    args = parser.parse_args()
    print(json.dumps(install(args.package, args.destination), indent=2))


if __name__ == "__main__":
    main()
