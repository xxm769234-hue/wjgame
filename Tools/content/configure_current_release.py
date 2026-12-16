import argparse
import hashlib
import json
import shutil
from pathlib import Path


ROOT = Path(__file__).resolve().parents[2]


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("staging", type=Path)
    args = parser.parse_args()
    staging = args.staging.resolve()
    if not staging.is_relative_to((ROOT / "Builds/Content").resolve()):
        raise SystemExit("Configuration requires an isolated content project")
    marker = staging / "ProjectSettings/ContentStaging.json"
    if not marker.is_file():
        raise SystemExit("Missing staging marker")
    for path in (ROOT / "Assets").rglob("*"):
        if path.is_file() and path.suffix in (".cs", ".jslib"):
            destination = staging / path.relative_to(ROOT)
            destination.parent.mkdir(parents=True, exist_ok=True)
            shutil.copy2(path, destination)
            metadata = Path(str(path) + ".meta")
            if metadata.is_file():
                shutil.copy2(metadata, Path(str(destination) + ".meta"))
    for relative in ("Assets/_Project/Resources/ContentLoadingTheme.asset", "Assets/_Project/Resources/ContentLoadingTheme.asset.meta"):
        destination = staging / relative
        destination.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(ROOT / relative, destination)
    for name in ("ValidateLandPurchaseContract", "ValidateCurrentRelease", "ValidateApiEndpoints",
                 "ValidateWeChatLoginPayload", "ValidateHomeBookLayout", "ValidateHomeResponsiveLayout", "ValidateScreenSpaceText", "ValidateLoadingOverlay"):
        shutil.copy2(ROOT / "Tools/content" / (name + ".cs"), staging / "Assets/Editor" / (name + ".cs"))
    config_path = staging / "Assets/_Imported/weijun-game-project/Assets/Resources/ApiConfig.json"
    config = json.loads(config_path.read_text(encoding="utf-8-sig"))
    config.update(developmentBaseUrl="https://api.shuyumengxing.com/api", productionBaseUrl="https://api.shuyumengxing.com/api")
    if config.get("clientVersionCode", 0) < 10003:
        raise SystemExit("Current source does not declare the required client version")
    config_path.write_text(json.dumps(config, indent=2) + "\n", encoding="utf-8")
    for relative in (
        "Assets/_Project/Scripts/Networking/BackendApiClient.cs",
        "Assets/_Imported/weijun-game-project/Assets/Scripts/Net/ApiRuntimeConfig.cs",
    ):
        path = staging / relative
        source = path.read_text(encoding="utf-8-sig")
        source = source.replace("http://192.168.1.186:8080/api", "https://api.shuyumengxing.com/api")
        path.write_text(source, encoding="utf-8")
    entries = []
    for directory in ("Assets", "Packages", "ProjectSettings"):
        for path in sorted((ROOT / directory).rglob("*")):
            if path.is_file():
                with path.open("rb") as stream:
                    checksum = hashlib.file_digest(stream, "sha256").hexdigest()
                entries.append({"path": path.relative_to(ROOT).as_posix(), "size": path.stat().st_size,
                                "sha256": checksum})
    (staging.parent / "source-snapshot.json").write_text(json.dumps(entries, indent=2), encoding="utf-8")
    print(json.dumps({"staging": str(staging), "clientVersionCode": config["clientVersionCode"], "sourceFiles": len(entries)}))


if __name__ == "__main__":
    main()
