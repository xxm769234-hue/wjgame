"""Prepare the eight role-page portraits without changing any combat assets."""
import argparse
import hashlib
import json
from pathlib import Path
import re
import uuid

import numpy as np
from PIL import Image, ImageDraw, ImageFont

ROOT = Path(__file__).resolve().parents[2]
OUTPUT = ROOT / 'Assets/_Project/Resources/UI/RoleDetailPortraits'
DOCS = ROOT / 'Docs/角色展示图'
CANVAS = (1080, 1536)
BASELINE = 1408
ENTRIES = [
    ('2.png', 'Npc_2', '澄言', 10, 1338, 547),
    ('主角女1.png', 'Npc_1_Female', '女主角', 0, 1510, 549),
    ('主角男1.png', 'Npc_1_Male', '男主角', 5, 1484, 543),
    ('3.png', 'Npc_3', '岑岳', 9, 1357, 547),
    ('5.png', 'Npc_5', '砚衡', 24, 1395, 575),
    ('7.png', 'Npc_7', '铃珂', 3, 1398, 548),
    ('4.png', 'Npc_4', '绮萝', 80, 1400, 550),
    ('6.png', 'Npc_6', '朔影', 4, 1437, 575),
]


def guid(name):
    return uuid.uuid5(uuid.NAMESPACE_URL, 'weijun/role-detail/' + name).hex


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument('--source', type=Path, default=Path('D:/unity相关/角色后期正面图'))
    args = parser.parse_args()
    OUTPUT.mkdir(parents=True, exist_ok=True)
    DOCS.mkdir(parents=True, exist_ok=True)
    folder_meta = OUTPUT.with_suffix('.meta')
    if not folder_meta.exists():
        folder_meta.write_text(f'fileFormatVersion: 2\nguid: {guid("folder")}\nfolderAsset: yes\nDefaultImporter:\n  externalObjects: {{}}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n', encoding='utf-8')
    template = (ROOT / 'Assets/_Project/Resources/UI/SummonBook/Standing/workshop_foreman.png.meta').read_text(encoding='utf-8')
    records = []
    montage = Image.new('RGB', (360 * 4, 570 * 2), '#eae3d6')
    font = ImageFont.truetype('C:/Windows/Fonts/msyh.ttc', 21)
    background = Image.open(ROOT / 'Assets/_Project/Art/UI/二级界面/背景.png').convert('RGBA').resize((340, 513), Image.Resampling.LANCZOS)
    for index, (filename, key, name, crown, feet, foot_center) in enumerate(ENTRIES):
        source = args.source / filename
        pixels = np.array(Image.open(source).convert('RGBA'))
        pixels[pixels[:, :, 3] < 8] = 0
        artwork = Image.fromarray(pixels)
        bounds = artwork.getbbox()
        left, top, right, bottom = bounds
        scale = min(1280 / (feet - crown), 524 / max(foot_center - left, right - foot_center),
                    (BASELINE - 40) / (feet - top))
        crop = artwork.crop(bounds)
        resized = crop.resize((round(crop.width * scale), round(crop.height * scale)), Image.Resampling.LANCZOS)
        offset_x = round(CANVAS[0] / 2 + (left - foot_center) * scale)
        offset_y = round(BASELINE + (top - feet) * scale)
        assert offset_x >= 0 and offset_y >= 0 and offset_x + resized.width <= CANVAS[0] and offset_y + resized.height <= CANVAS[1], key
        prepared = Image.new('RGBA', CANVAS)
        prepared.alpha_composite(resized, (offset_x, offset_y))
        target = OUTPUT / (key + '.png')
        prepared.save(target, optimize=True)
        meta = target.with_suffix('.png.meta')
        if not meta.exists():
            text = re.sub(r'(?m)^guid: .*$', 'guid: ' + guid(key), template)
            text = re.sub(r'(?m)^    spriteID: .*$', '    spriteID: ' + guid(key + '/sprite'), text)
            text = text.replace('spriteMeshType: 0', 'spriteMeshType: 1')
            text = text.replace('spriteGenerateFallbackPhysicsShape: 1', 'spriteGenerateFallbackPhysicsShape: 0')
            meta.write_text(text, encoding='utf-8')
        records.append(dict(source=filename, sourceSha256=hashlib.sha256(source.read_bytes()).hexdigest(),
                            key=key, name=name, sourceBounds=bounds, sourceFootCenter=foot_center,
                            sourceFeetY=feet, scale=round(scale, 6), normalizedFootBaseline=BASELINE,
                            output=str(target.relative_to(ROOT)).replace('\\', '/')))
        tile = background.copy()
        portrait = prepared.resize((329, 467), Image.Resampling.LANCZOS)
        tile.alpha_composite(portrait, (7, 23))
        tile_x, tile_y = index % 4 * 360 + 10, index // 4 * 570 + 43
        montage.paste(tile.convert('RGB'), (tile_x, tile_y))
        ImageDraw.Draw(montage).text((tile_x + 8, tile_y - 31), name + ' · ' + key, font=font, fill='#443627')
    manifest = dict(sourceDirectory=str(args.source), canvas=CANVAS, footBaseline=BASELINE, entries=records)
    (DOCS / '导入记录.json').write_text(json.dumps(manifest, ensure_ascii=False, indent=2) + '\n', encoding='utf-8')
    montage.save(DOCS / '八角色站位预览.jpg', quality=94)
    print('Prepared 8 role-page portraits; canvas 1080 x 1536; shared foot baseline 1408.')


if __name__ == '__main__':
    main()
