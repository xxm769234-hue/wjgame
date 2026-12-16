import hashlib
import json
from pathlib import Path

from PIL import Image

from simplify_land_panel import widen_card


ROOT = Path(__file__).resolve().parents[2]


def main():
    source_path = ROOT / 'Assets/Resources/UI/LandInfoPanelBase.png'
    source = Image.open(source_path).convert('RGBA')
    result = source.copy()
    card = widen_card(source, (750, 635, 1192, 1028), 898)
    merged = Image.new('RGBA', (898, 740))
    merged.paste(card.crop((0, 0, 898, 110)), (0, 0))
    merged.paste(card.crop((0, 110, 898, card.height - 70)).resize((898, 560), Image.Resampling.LANCZOS), (0, 110))
    merged.paste(card.crop((0, card.height - 70, 898, card.height)), (0, 670))
    result.paste(merged, (750, 288))
    rail = source.crop((560, 1060, 760, source.height))
    result.paste(rail.resize((390, rail.height), Image.Resampling.LANCZOS), (829, 1060))
    destination = ROOT / 'Assets/Resources/UI/LandInfoPanelProduction.png'
    result.save(destination, optimize=True)
    output = ROOT / 'outputs/land-production-progress'
    output.mkdir(parents=True, exist_ok=True)
    result.convert('RGB').resize((1024, round(result.height / 2)), Image.Resampling.LANCZOS).save(output / 'panel-art-preview.jpg', quality=94)
    (output / 'asset-check.json').write_text(json.dumps({
        'source': source_path.relative_to(ROOT).as_posix(), 'sourceSha256': hashlib.sha256(source_path.read_bytes()).hexdigest(),
        'output': destination.relative_to(ROOT).as_posix(), 'outputSha256': hashlib.sha256(destination.read_bytes()).hexdigest(),
        'size': result.size, 'cards': 1, 'titlePixelsPreserved': True,
    }, indent=2), encoding='utf-8')
    print('Created merged production card:', result.size)


if __name__ == '__main__':
    main()
