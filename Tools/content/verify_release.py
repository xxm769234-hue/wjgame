import argparse
import hashlib
import json
import zipfile
from pathlib import Path


def digest(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def verify_remote(release):
    catalog_path = release / "cdn/catalog.json"
    catalog = json.loads(catalog_path.read_text(encoding="utf-8-sig"))
    expected = (release / "cdn/catalog.sha256").read_text(encoding="utf-8").strip()
    if digest(catalog_path) != expected:
        raise ValueError("Catalog SHA-256 mismatch")
    bundles = {bundle["name"]: bundle for bundle in catalog["bundles"]}
    if len(bundles) != len(catalog["bundles"]):
        raise ValueError("Duplicate bundle names")
    remote_bytes = 0
    for bundle in bundles.values():
        path = (release / "cdn" / bundle["file"]).resolve()
        if not path.is_relative_to((release / "cdn").resolve()):
            raise ValueError("Unsafe bundle path")
        if path.stat().st_size != bundle["size"] or digest(path) != bundle["sha256"]:
            raise ValueError("Bundle integrity mismatch: " + bundle["name"])
        if any(dependency not in bundles for dependency in bundle["dependencies"]):
            raise ValueError("Missing bundle dependency")
        remote_bytes += path.stat().st_size
    for asset in catalog["assets"]:
        if asset["bundle"] not in bundles:
            raise ValueError("Unresolved asset: " + asset["key"])
    for scene in catalog["scenes"]:
        if scene["bundle"] not in bundles:
            raise ValueError("Unresolved scene: " + scene["name"])
    return catalog, remote_bytes


def verify(release):
    report = json.loads((release / "release-report.json").read_text(encoding="utf-8-sig"))
    catalog, remote_bytes = verify_remote(release)
    player = release / "player"
    if not (player / "index.html").exists() or not (player / "content-config.js").exists():
        raise ValueError("WebGL player was not generated")
    files = sorted(path for path in player.rglob("*") if path.is_file())
    player_bytes = sum(path.stat().st_size for path in files)
    if player_bytes > report["limitBytes"]:
        raise ValueError(f"Player exceeds 30 MB limit: {player_bytes}")
    archive = release / "WebGL-main-awaiting-WeChat-conversion.zip"
    with zipfile.ZipFile(archive, "w", compression=zipfile.ZIP_DEFLATED, compresslevel=9) as output:
        for path in files:
            output.write(path, path.relative_to(player).as_posix())
    result = {
        "contentVersion": catalog["contentVersion"],
        "webglPlayerBytes": player_bytes,
        "webglZipBytes": archive.stat().st_size,
        "objectStorageBytes": remote_bytes,
        "remoteBundleCount": len(catalog["bundles"]),
        "resourceCount": len(catalog["assets"]),
        "allRemoteHashesVerified": True,
        "remoteBundleSizeLimit": None,
        "wechatConverted": False,
        "wechatUploadReady": False,
        "note": "WebGL intermediate build. Convert using the official WeChat Unity SDK and validate the actual minigame package separately."
    }
    (release / "verified-split.json").write_text(json.dumps(result, indent=2), encoding="utf-8")
    return result


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("release", type=Path)
    args = parser.parse_args()
    print(json.dumps(verify(args.release), indent=2))


if __name__ == "__main__":
    main()
