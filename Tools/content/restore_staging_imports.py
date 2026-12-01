import argparse
import shutil
from pathlib import Path


ROOT = Path(__file__).resolve().parents[2]


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("staging", type=Path)
    args = parser.parse_args()
    staging = args.staging.resolve()
    if not staging.is_relative_to((ROOT / "Builds/Content").resolve()) or not (staging / "ProjectSettings/ContentStaging.json").exists():
        raise SystemExit("Expected an isolated Content staging project.")
    count = 0
    for source in (ROOT / "Assets").rglob("*.meta"):
        if source.with_suffix("").suffix.lower() not in {".png", ".jpg", ".jpeg", ".psd", ".tga", ".wav", ".mp3", ".ogg"}:
            continue
        destination = staging / source.relative_to(ROOT)
        if destination.exists() and destination.read_bytes() != source.read_bytes():
            shutil.copy2(source, destination)
            count += 1
    print(f"Restored original import settings for {count} staged assets.")


if __name__ == "__main__":
    main()
