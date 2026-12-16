import json
import re
from pathlib import Path

from PIL import Image, ImageDraw

from prepare_windows_release import ROOT


def guid_index():
    index = {}
    for path in (ROOT / "Assets").rglob("*.meta"):
        source = path.read_text(encoding="utf-8-sig")
        match = re.search(r"^guid: ([0-9a-f]+)$", source, re.M)
        if match:
            index[match.group(1)] = Path(str(path)[:-5])
    return index


def frame_paths(asset, index):
    source = asset.read_text(encoding="utf-8-sig")
    frames = re.search(r"^  frames:\n(.*?)(?=^  [A-Za-z]|\Z)", source, re.M | re.S)
    return [index[guid] for guid in re.findall(r"guid: ([0-9a-f]+)", frames.group(1))] if frames else []


def main():
    index = guid_index()
    output = ROOT / "outputs/battle-polish-audit"
    output.mkdir(parents=True, exist_ok=True)
    root = ROOT / "Assets/_Project/Resources/BattleAnimations"
    enemy = sorted(set(path for asset in (root / "Enemies").rglob("*.asset") for path in frame_paths(asset, index)))
    report = {"enemyTextures": [{"path": path.relative_to(ROOT).as_posix(), "size": Image.open(path).size} for path in enemy]}
    for name in ("Cangqi_MeteorShower_01", "F06", "F07"):
        frames = frame_paths(root / "Effects" / (name + ".asset"), index)
        sheet = Image.new("RGB", (1000, 600), "#34303b")
        drawer = ImageDraw.Draw(sheet)
        sizes = []
        for position, frame in enumerate(frames):
            with Image.open(frame) as original:
                original = original.convert("RGBA")
                bbox = original.getchannel("A").point(lambda alpha: 255 if alpha >= 24 else 0).getbbox()
                sizes.append({"frame": position, "size": original.size, "bbox": bbox})
                if position in [round((len(frames) - 1) * step / 7) for step in range(8)]:
                    cell = [round((len(frames) - 1) * step / 7) for step in range(8)].index(position)
                    original.thumbnail((248, 270))
                    corner = ((cell % 4) * 250, (cell // 4) * 300 + 24)
                    sheet.paste(original, corner, original)
                    drawer.text((corner[0] + 5, corner[1] - 20), str(position), fill="white")
        sheet.save(output / (name + ".png"))
        report[name] = sizes
    (output / "audit.json").write_text(json.dumps(report, ensure_ascii=False, indent=2), encoding="utf-8")
    print(json.dumps({"enemyTextures": len(enemy), "enemySizes": sorted(set(tuple(item["size"]) for item in report["enemyTextures"])),
                      "output": str(output)}, ensure_ascii=False))


if __name__ == "__main__":
    main()
