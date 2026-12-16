import json
import difflib
import sys
from pathlib import Path

import yaml
import numpy as np
from PIL import Image, ImageDraw
from import_minor_enemies import UnityDumper

ROOT = Path(__file__).resolve().parents[2]
BASE = ROOT / "Assets/_Project/Resources/BattleAnimations/Enemies/Bosses/BossWhale"


def read_asset(path):
    return yaml.safe_load("\n".join(path.read_text(encoding="utf-8").splitlines()[3:]))["MonoBehaviour"]


def frames(key):
    sequence = read_asset(BASE / (key + ".asset"))
    metadata = {}
    for path in (ROOT / "Assets/_Project/Art/AnimationLibrary/BossPortrait20261204" / key).glob("*.png.meta"):
        data = yaml.safe_load(path.read_text(encoding="utf-8"))
        metadata[data["guid"]] = (path, data["TextureImporter"])
    result = []
    for reference in sequence["frames"]:
        path, importer = metadata[reference["guid"]]
        sprite = next(item for item in importer["spriteSheet"]["sprites"] if item["internalID"] == reference["fileID"])
        rect = sprite["rect"]
        with Image.open(str(path)[:-5]) as atlas:
            picture = atlas.crop((rect["x"], atlas.height - rect["y"] - rect["height"], rect["x"] + rect["width"], atlas.height - rect["y"]))
        result.append((picture, sprite["pivot"], importer["spritePixelsToUnits"]))
    return result


def main():
    output = ROOT / "outputs/whale-beam-audit"
    output.mkdir(parents=True, exist_ok=True)
    sheet = Image.new("RGB", (1800, 1200), "#303640")
    draw = ImageDraw.Draw(sheet)
    records = []
    for column, key in enumerate(("BossWhale_AtomicBreath", "BossWhale_AtomicBreath_Effect")):
        source = frames(key)
        for row, index in enumerate((12, 24, 36, 48)):
            picture, pivot, ppu = source[index]
            picture.save(output / (key + "-" + str(index) + ".png"))
            records.append(dict(key=key, frame=index, size=picture.size, pivot=pivot, ppu=ppu, alphaBounds=picture.getbbox()))
            preview = picture.copy()
            preview.thumbnail((880, 265))
            sheet.paste(preview, (column * 900 + 10, row * 300 + 30), preview)
            draw.text((column * 900 + 10, row * 300 + 8), key + " frame " + str(index), fill="white")
    sheet.save(output / "action-effect-frames.png")
    (output / "frames.json").write_text(json.dumps(records, indent=2), encoding="utf-8")
    print(json.dumps(records, indent=2))


def calibration_patch():
    # Mouth points reviewed on the action layer. Early charge and late recovery
    # have no cyan core, so color detection would incorrectly select the antlers.
    mouth_points = {0:(35,100),6:(32,98),9:(35,103),12:(122,119),18:(128,119),24:(80,112),
                    30:(66,119),36:(67,122),42:(67,118),45:(65,118),48:(65,110),53:(35,100)}
    action_frames = frames("BossWhale_AtomicBreath")
    measured = []
    for index, (x,y) in mouth_points.items():
        picture, pivot, ppu = action_frames[index]
        measured.append((index, (x-pivot['x']*picture.width)/ppu, ((1-pivot['y'])*picture.height-y)/ppu))
    keys = []
    for index in range(len(action_frames)):
        keys.append(dict(frame=index, localPosition=dict(
            x=float(np.interp(index,[key[0] for key in measured],[key[1] for key in measured])),
            y=float(np.interp(index,[key[0] for key in measured],[key[2] for key in measured])))))
    anchors, tips = [], []
    for index, (picture, pivot, ppu) in enumerate(frames("BossWhale_AtomicBreath_Effect")):
        pixels = np.array(picture)
        mask = (pixels[:, :, :3].min(axis=2) > 180) & (pixels[:, :, 3] > 160)
        yy, xx = np.where(mask)
        if len(xx) < 3:
            # Faded end poses retain a blue line after the white core disappears.
            mask = (pixels[:, :, 2] > 180) & (pixels[:, :, 3] > 120)
            yy, xx = np.where(mask)
        if len(xx) < 3:
            # Unity's asset reader does not support YAML aliases for Vector2 data.
            anchors.append(dict(anchors[-1]) if anchors else dict(x=3.6, y=1.48))
            tips.append(dict(tips[-1]) if tips else dict(x=-3.6, y=1.48))
            continue
        first, last = float(np.quantile(xx, .01)), float(np.quantile(xx, .995))
        center = float(np.median(yy[xx >= last - max(3, picture.width * .015)]))
        end_y = float(np.median(yy[xx <= first + max(3, picture.width * .015)]))
        def local(x, y):
            return dict(x=(x - pivot["x"] * picture.width) / ppu, y=((1-pivot["y"]) * picture.height-y)/ppu)
        anchors.append(local(last, center)); tips.append(local(first, end_y))
    paths = {
        BASE / "BossWhale_AtomicBreath.asset": lambda body: body["effects"][0].update(width=.85, startFrame=12, firstEffectFrame=12, endFrame=49, sourceKeys=keys),
        BASE / "BossWhale_AtomicBreath_Effect_Binding.asset": lambda body: body.update(frameAnchors=anchors, beamTips=tips),
    }
    patch = ["*** Begin Patch"]
    for path, update in paths.items():
        old = path.read_text(encoding="utf-8")
        body = read_asset(path)
        update(body)
        new = "\n".join(old.splitlines()[:3]) + "\n" + yaml.dump(dict(MonoBehaviour=body), Dumper=UnityDumper, allow_unicode=True, sort_keys=False, width=120)
        delta = list(difflib.unified_diff(old.splitlines(), new.splitlines(), n=3))[2:]
        if not delta:
            continue
        patch += ["*** Update File: " + path.relative_to(ROOT).as_posix()]
        patch += ["@@" if line.startswith("@@") else line for line in delta]
    patch.append("*** End Patch")
    return "\n".join(patch)


if __name__ == "__main__":
    if "--patch" in sys.argv:
        print(calibration_patch())
    else:
        main()
