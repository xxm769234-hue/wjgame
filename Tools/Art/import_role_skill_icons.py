"""Normalize the user's transparent skill artwork without stretching it."""
import hashlib
import json
from pathlib import Path
import re
import uuid
from PIL import Image, ImageDraw

ROOT = Path(__file__).resolve().parents[2]
ICONS = {
    'SingleHeal': 'fec19e7231ab49269a22852fc615e69d',
    'GroupHeal': '529a10a60df042fc8387f8047d9b4d94',
    'StarShards': '9ca367347562411d9b8867a3259b07cc',
    'MeteorRain': 'b772b71a2c0542a4939d775f3c8a5156',
    'TeamPotion': 'ff4ea3a2dc314c9b918dcc152299abc2',
    'SingleSlash': '3465b9a1a9904004ac3be2b6eb358732',
    'GroupSlash': 'be1ef478ed7b4a039b7adba326f5964f',
    'Backstab': 'ead8138d109f40d5937bede67e47e640',
    'ShadowFocus': '0b6a329f107a45348d053f5389bad985',
    'HammerStrike': 'abf8d3479bac42c9ad2c0b05199784b0',
    'RockFocus': 'fb850ea1121048eabc560f78f21bc504',
    'ArmorPotion': '78e3a84018194930b06205992beb8b51',
}


def main():
    target = ROOT / 'Assets/_Project/Resources/UI/RoleSkillIcons'
    target.mkdir(parents=True, exist_ok=True)
    folder_meta = target.with_suffix('.meta')
    if not folder_meta.exists():
        folder_meta.write_text(f'fileFormatVersion: 2\nguid: {uuid.uuid4().hex}\nfolderAsset: yes\nDefaultImporter:\n  externalObjects: {{}}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n', encoding='utf-8')
    template = (ROOT / 'Assets/_Project/Resources/UI/ApprovedUi/Panels/CloseButton.png.meta').read_text()
    records = []
    sheet = Image.new('RGB', (1024, 800), '#d0c3ad')
    draw = ImageDraw.Draw(sheet)
    for index, (name, source_name) in enumerate(ICONS.items()):
        source = Path('C:/Users/KMYF/Downloads') / (source_name + '.png')
        image = Image.open(source).convert('RGBA')
        bounds = image.getchannel('A').point(lambda alpha: 255 if alpha >= 128 else 0).getbbox()
        # Include the antialiased outline while excluding stray transparent edge speckles.
        left, top, right, bottom = bounds
        crop = image.crop((left - 5, top - 5, right + 5, bottom + 5))
        crop.thumbnail((488, 488), Image.Resampling.LANCZOS)
        normalized = Image.new('RGBA', (512, 512))
        normalized.alpha_composite(crop, ((512 - crop.width) // 2, (512 - crop.height) // 2))
        output = target / (name + '.png')
        normalized.save(output, optimize=True)
        meta = output.with_suffix('.png.meta')
        if not meta.exists():
            settings = re.sub(r'^guid: .*$', 'guid: ' + uuid.uuid4().hex, template, flags=re.M)
            settings = settings.replace('maxTextureSize: 2048', 'maxTextureSize: 512').replace('maxTextureSize: 1024', 'maxTextureSize: 512')
            settings = re.sub(r'spriteBorder: \{.*\}', 'spriteBorder: {x: 0, y: 0, z: 0, w: 0}', settings)
            meta.write_text(settings, encoding='utf-8')
        records.append({'icon': name, 'source': str(source), 'sourceSha256': hashlib.sha256(source.read_bytes()).hexdigest(),
                        'sourceBounds': bounds, 'output': output.relative_to(ROOT).as_posix(), 'sha256': hashlib.sha256(output.read_bytes()).hexdigest()})
        preview = normalized.resize((224, 224), Image.Resampling.LANCZOS)
        x, y = index % 4 * 256 + 16, index // 4 * 264 + 8
        sheet.paste(preview, (x, y), preview)
        draw.text((x + 20, y + 228), name, fill='#30251b')
    audit = ROOT / 'outputs/role-skills-audit'
    audit.mkdir(parents=True, exist_ok=True)
    (audit / 'icon-import.json').write_text(json.dumps(records, indent=2), encoding='utf-8')
    sheet.save(audit / 'skill-icons-overview.jpg', quality=94)
    print('Imported 12 normalized 512px skill sprites.')


if __name__ == '__main__':
    main()
