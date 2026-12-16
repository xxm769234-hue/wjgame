import argparse
import collections
import json
import zipfile
from pathlib import Path

from PIL import Image, ImageDraw, ImageFont


ROOT = Path(__file__).resolve().parents[2]


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--source", type=Path, required=True)
    parser.add_argument("--portraits", type=Path, required=True)
    args = parser.parse_args()
    output = ROOT / "outputs/boss-portrait-import"
    output.mkdir(parents=True, exist_ok=True)
    font = ImageFont.truetype("C:/Windows/Fonts/msyh.ttc", 16)
    records = []
    with zipfile.ZipFile(args.portraits) as archive:
        groups = collections.defaultdict(list)
        for entry in archive.infolist():
            if entry.filename.lower().endswith(".png"):
                groups[entry.filename.rsplit("/", 1)[0]].append(entry.filename)
        previews = []
        for group, names in sorted(groups.items()):
            names.sort()
            picture = Image.open(archive.open(names[len(names) // 2])).convert("RGBA")
            previews.append((group.split("/")[-1], picture))
            records.append(dict(group=group, frames=len(names), size=picture.size))
        sheet(previews, output / "portraits.png", font, 4)
    for boss in sorted(args.source.glob("BOOS*")):
        if not boss.is_dir():
            continue
        previews = []
        for folder in sorted(boss.iterdir()):
            if not folder.is_dir():
                continue
            frames = sorted(folder.glob("*.png"))
            if not frames:
                records.append(dict(boss=boss.name, group=folder.name, files=[item.name for item in folder.iterdir()]))
                continue
            for fraction in (0.2, 0.5, 0.8):
                index = int((len(frames) - 1) * fraction)
                picture = Image.open(frames[index]).convert("RGBA")
                previews.append((folder.name + " / " + str(index), picture))
            records.append(dict(boss=boss.name, group=folder.name, frames=len(frames), size=picture.size))
        sheet(previews, output / (boss.name + ".png"), font, 3)
    (output / "source-audit.json").write_text(json.dumps(records, ensure_ascii=False, indent=2), encoding="utf-8")
    print(json.dumps(dict(groups=len(records), output=str(output)), ensure_ascii=False))


def sheet(previews, path, font, columns):
    canvas = Image.new("RGB", (columns * 330, ((len(previews) + columns - 1) // columns) * 260), "#677080")
    draw = ImageDraw.Draw(canvas)
    for index, (label, picture) in enumerate(previews):
        picture.thumbnail((320, 230), Image.Resampling.LANCZOS)
        left, top = index % columns * 330, index // columns * 260
        canvas.paste(picture, (left + (330 - picture.width) // 2, top + 25 + (230 - picture.height) // 2), picture)
        draw.text((left + 5, top + 2), label, font=font, fill="white")
    canvas.save(path)


if __name__ == "__main__":
    main()
