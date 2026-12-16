"""Import the supplied four skills and split the turn title into reusable artwork.

Glyphs are raster artwork: no operating-system font file is redistributed.
"""
from pathlib import Path
import hashlib
import json
import re
import shutil
import uuid
import cv2
import numpy as np
from PIL import Image, ImageDraw, ImageFont, ImageFilter

ROOT = Path(__file__).resolve().parents[2]
AUDIT = ROOT / 'outputs/protagonist-skills-round-20261214'
TEMP = Path('C:/Users/KMYF/AppData/Local/Temp')
TARGET = ROOT / 'Assets/_Project/Resources/UI'
SOURCES = {
    'Xiazhi': 'codex-clipboard-85ddfc9d-c4e1-4702-b070-27b86e55f0f9.png',
    'Moyuan': 'codex-clipboard-97368f87-c993-49c2-adf3-57ce67be3977.png',
    'Round': 'codex-clipboard-c37db5b4-ab72-4847-a0b3-be81e6f7a3e5.png',
}
RECORDS = []


def source_path(name):
    source = TEMP / SOURCES[name]
    return source if source.exists() else AUDIT / 'source-art' / SOURCES[name]


def save(image, path):
    path.parent.mkdir(parents=True, exist_ok=True)
    image.save(path, optimize=True)
    meta = path.with_suffix('.png.meta')
    if not meta.exists():
        template = (TARGET / 'RoleSkillIcons/SingleSlash.png.meta').read_text()
        template = re.sub(r'^guid: .*$', 'guid: ' + uuid.uuid4().hex, template, flags=re.M)
        template = re.sub(r'spriteID: .*', 'spriteID: ' + uuid.uuid4().hex, template)
        template = re.sub(r'maxTextureSize: \d+', 'maxTextureSize: ' + ('2048' if image.width > 512 else '512'), template)
        meta.write_text(template, encoding='utf8')
    RECORDS.append(dict(path=path.relative_to(ROOT).as_posix(), sha256=hashlib.sha256(path.read_bytes()).hexdigest(), size=image.size))


def icon_sheet():
    sheet = Image.new('RGB', (1024, 280), '#c3b89e')
    index = 0
    for role in ('Xiazhi', 'Moyuan'):
        source = Image.open(source_path(role)).convert('RGB')
        for side, suffix in enumerate(('PowerStrike', 'HeavyStrike')):
            crop = source.crop((side * 887, 0, (side + 1) * 887, 887))
            rgb = np.array(crop)
            dark = (rgb.max(axis=2) < 64).astype(np.uint8)
            _, labels = cv2.connectedComponents(dark, connectivity=4)
            edge = np.unique(np.concatenate([labels[0], labels[-1], labels[:, 0], labels[:, -1]]))
            outside = np.isin(labels, edge[edge != 0])
            alpha = np.where(outside, 0, 255).astype(np.uint8)
            image = Image.fromarray(np.dstack([rgb, alpha]))
            bounds = image.getbbox()
            image = image.crop(bounds)
            image.thumbnail((488, 488), Image.Resampling.LANCZOS)
            normalized = Image.new('RGBA', (512, 512))
            normalized.alpha_composite(image, ((512 - image.width) // 2, (512 - image.height) // 2))
            save(normalized, TARGET / 'RoleSkillIcons' / (role + suffix + '.png'))
            small = normalized.resize((244, 244), Image.Resampling.LANCZOS)
            sheet.paste(small, (index * 256 + 6, 0), small)
            ImageDraw.Draw(sheet).text((index * 256 + 12, 252), role + suffix, fill='#302920')
            index += 1
    sheet.save(AUDIT / 'skill-icons.jpg', quality=95)


def colored_glyph(mask):
    mask = mask.crop(mask.getbbox())
    h, w = mask.height, mask.width
    pixels = np.zeros((h, w, 4), np.uint8)
    for y in range(h):
        t = y / max(1, h - 1)
        pixels[y, :, :3] = (249 - 12*t, 244 - 17*t, 224 - 21*t)
    pixels[:, :, 3] = np.array(mask)
    result = Image.new('RGBA', (w + 14, h + 14))
    border = Image.new('RGBA', mask.size, (87, 75, 51, 255))
    border.putalpha(mask.filter(ImageFilter.MaxFilter(5)).filter(ImageFilter.GaussianBlur(1)))
    result.alpha_composite(border, (9, 10))
    result.alpha_composite(Image.fromarray(pixels), (6, 5))
    return result


def round_art():
    source = Image.open(source_path('Round')).convert('RGBA')
    arr = np.array(source)
    target = TARGET / 'BattleRound'
    target.mkdir(parents=True, exist_ok=True)
    folder_meta = target.with_suffix('.meta')
    if not folder_meta.exists():
        folder_meta.write_text(f'fileFormatVersion: 2\nguid: {uuid.uuid4().hex}\nfolderAsset: yes\nDefaultImporter:\n  externalObjects: {{}}\n', encoding='utf8')
    # Isolate the original Chinese letterforms; remove only the bright glyphs,
    # including their old number, from the ornamental base.
    glyphs = []
    for name, box in [('Prefix', (615, 268, 829, 475)), ('Suffix1', (1060, 274, 1253, 472)), ('Suffix2', (1255, 267, 1457, 474))]:
        crop = np.array(source.crop(box))[:, :, :3]
        level = crop.min(axis=2).astype(np.float32)
        mask = np.clip((level - 119) / 37 * 255, 0, 255).astype(np.uint8)
        glyph = colored_glyph(Image.fromarray(mask))
        save(glyph, target / (name + '.png'))
        glyphs.append(glyph)
    # Keep the original wings/rules on a separate layer. Replace the text-shaped
    # centre with a soft ink wash, so there is no old numeral or rectangular cut.
    y, x = np.indices(arr.shape[:2])
    left = np.clip((620-x)/32, 0, 1)
    right = np.clip((x-1450)/32, 0, 1)
    top = np.clip((258-y)/8, 0, 1)
    bottom = np.clip((y-476)/8, 0, 1)
    keep = np.maximum(np.maximum(left, right), np.maximum(top, bottom))
    arr[:, :, 3] = (arr[:, :, 3] * keep).astype(np.uint8)
    ink_mask = Image.new('L', source.size)
    ImageDraw.Draw(ink_mask).rounded_rectangle((540, 260, 1532, 482), radius=85, fill=228)
    ink_mask = ink_mask.filter(ImageFilter.GaussianBlur(16))
    base = Image.new('RGBA', source.size, (48, 48, 43, 0))
    base.putalpha(ink_mask)
    base.alpha_composite(Image.fromarray(arr))
    base = base.crop((16, 205, 2056, 535))
    save(base, target / 'Ornament.png')
    digits = []
    font = ImageFont.truetype('C:/Windows/Fonts/georgiab.ttf', 280)
    for n in range(10):
        mask = Image.new('L', (400, 420))
        ImageDraw.Draw(mask).text((20, 0), str(n), font=font, fill=255, stroke_width=1)
        glyph = colored_glyph(mask)
        save(glyph, target / ('Digit' + str(n) + '.png'))
        digits.append(glyph)
    sheet = Image.new('RGB', (1020, 495), '#525c61')
    for row, n in enumerate((1, 12, 128)):
        preview = base.copy()
        parts = [glyphs[0]] + [digits[int(c)] for c in str(n)] + glyphs[1:]
        widths = [part.width * 214 / part.height for part in parts]
        scale = min(1, 880 / (sum(widths) + 16*(len(parts)-1)))
        width = (sum(widths) + 16*(len(parts)-1)) * scale
        x = (2040 - width)/2
        for part, w in zip(parts, widths):
            part = part.resize((round(w*scale), round(214*scale)), Image.Resampling.LANCZOS)
            preview.alpha_composite(part, (round(x), round(162-part.height/2)))
            x += w*scale + 16*scale
        preview = preview.resize((1020, 165), Image.Resampling.LANCZOS)
        sheet.paste(preview, (0, row*165), preview)
    sheet.save(AUDIT / 'round-overview.jpg', quality=95)


def main():
    AUDIT.mkdir(parents=True, exist_ok=True)
    for name, source in SOURCES.items():
        (AUDIT / 'source-art').mkdir(exist_ok=True)
        if source_path(name).resolve() != (AUDIT/'source-art'/source).resolve():
            shutil.copy2(source_path(name), AUDIT/'source-art'/source)
    icon_sheet()
    round_art()
    (AUDIT/'art-import.json').write_text(json.dumps(RECORDS, indent=2), encoding='utf8')
    print('Imported', len(RECORDS), 'sprites')


if __name__ == '__main__':
    main()
