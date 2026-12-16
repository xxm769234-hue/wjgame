import hashlib
import json
from pathlib import Path

import numpy as np
from PIL import Image

ROOT = Path(__file__).resolve().parents[2]
RELATIVE = 'Assets/_Project/Resources/IdleAdventureUI/FormationBook/Decor.png'


def main():
    output = ROOT / 'outputs/role-portrait-audit'
    output.mkdir(parents=True, exist_ok=True)
    backup = output / 'enemy-decor-original.png'
    if not backup.exists():
        raise FileNotFoundError('Restore the original Decor.png to ' + str(backup) + ' before regenerating this repair.')
    source = Image.open(backup).convert('RGBA')
    result = source.copy()
    box = (1616, 556, 1725, 674)
    replacement = source.transform((box[2]-box[0], box[3]-box[1]), Image.Transform.AFFINE,
        (-1, .108, 1160.0, 0, 1, box[1]), resample=Image.Resampling.BICUBIC)
    pixels = np.array(replacement)
    pixels[102:] = 0
    result.paste(Image.fromarray(pixels), box[:2])
    before, after = np.array(source), np.array(result)
    changed = np.any(before != after, axis=2)
    allowed = np.zeros(changed.shape, dtype=bool)
    allowed[box[1]:box[3],box[0]:box[2]] = True
    assert not np.any(changed & ~allowed)
    result.save(ROOT / RELATIVE, optimize=True)
    result.crop((1575,520,1740,690)).resize((660,680)).save(output/'enemy-corner-after.png')
    report = dict(passed=True,asset=RELATIVE,editedRectangle=list(box),changedPixels=int(changed.sum()),outsideRectangleUnchanged=True,
                  sourceSha256=hashlib.sha256(backup.read_bytes()).hexdigest(),resultSha256=hashlib.sha256((ROOT/RELATIVE).read_bytes()).hexdigest())
    (output/'enemy-emblem-check.json').write_text(json.dumps(report,indent=2),encoding='utf-8')
    print(json.dumps(report,indent=2))


if __name__ == '__main__':
    main()
