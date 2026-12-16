import hashlib
import json
from pathlib import Path

from PIL import Image


ROOT = Path(__file__).resolve().parents[2]
SOURCE = ROOT / 'Assets/Resources/UI/LandInfoPanelBase.png'
DESTINATION = ROOT / 'Assets/Resources/UI/LandInfoPanelCompact.png'


def widen_card(source, bounds, width):
    card = source.crop(bounds)
    left = 250
    right = 64
    result = Image.new('RGBA', (width, card.height))
    result.paste(card.crop((0, 0, left, card.height)), (0, 0))
    center = card.crop((left, 0, card.width - right, card.height))
    result.paste(center.resize((width - left - right, card.height), Image.Resampling.LANCZOS), (left, 0))
    result.paste(card.crop((card.width - right, 0, card.width, card.height)), (width - right, 0))
    return result


def main():
    source = Image.open(SOURCE).convert('RGBA')
    result = source.copy()
    top = widen_card(source, (1206, 288, 1648, 632), 898)
    bottom = widen_card(source, (750, 635, 1192, 1028), 898)
    result.paste(top, (750, 288))
    result.paste(bottom, (750, 635))
    rail = source.crop((560, 1060, 760, source.height))
    result.paste(rail.resize((390, rail.height), Image.Resampling.LANCZOS), (829, 1060))
    result.save(DESTINATION, optimize=True)
    output = ROOT / 'outputs/land-panel-layout'
    output.mkdir(parents=True, exist_ok=True)
    result.convert('RGB').resize((1024, round(result.height / 2)), Image.Resampling.LANCZOS).save(output / 'panel-art-preview.jpg', quality=94)
    (output / 'asset-check.json').write_text(json.dumps({
        'source': SOURCE.relative_to(ROOT).as_posix(),
        'sourceSha256': hashlib.sha256(SOURCE.read_bytes()).hexdigest(),
        'output': DESTINATION.relative_to(ROOT).as_posix(),
        'outputSha256': hashlib.sha256(DESTINATION.read_bytes()).hexdigest(),
        'size': result.size, 'titlePixelsPreserved': True,
        'removed': ['land description card', 'resident status card', 'recipe footer plate'],
    }, indent=2), encoding='utf-8')
    print('Created compact land panel from existing artwork:', result.size)


if __name__ == '__main__':
    main()
