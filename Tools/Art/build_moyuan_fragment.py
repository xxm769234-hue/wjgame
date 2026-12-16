"""Reuse the existing puzzle artwork and orange-haired male portrait."""
from collections import deque
from pathlib import Path
import re
import uuid
from PIL import Image, ImageChops, ImageFilter, ImageOps

ROOT = Path(__file__).resolve().parents[2]


def main():
    source = ROOT / 'Assets/_Project/Resources/UI/SummonBook/RoleFragmentIcons.png'
    target = source.with_name('MoyuanFragmentIcons.png')
    sheet = Image.open(source).convert('RGBA')
    width, height = sheet.width // 8, sheet.height // 5
    avatar = Image.open(ROOT / 'Assets/_Project/Art/UI/角色/头像/男主.png').convert('RGBA')
    avatar = avatar.crop(avatar.getbbox())
    result = Image.new('RGBA', (width, height * 5))
    common_mask = None
    for tier in range(5):
        cell = sheet.crop((0, tier * height, width, (tier + 1) * height))
        pixels = cell.load()
        seed = (width // 2, height // 2)
        base = pixels[seed]
        mask = Image.new('L', cell.size)
        visited, queue = {seed}, deque([seed])
        while queue:
            x, y = queue.popleft()
            color = pixels[x, y]
            if color[3] < 240 or max(abs(color[c] - base[c]) for c in range(3)) > 32:
                continue
            mask.putpixel((x, y), 255)
            for point in ((x - 1, y), (x + 1, y), (x, y - 1), (x, y + 1)):
                if 0 <= point[0] < width and 0 <= point[1] < height and point not in visited:
                    visited.add(point)
                    queue.append(point)
        mask = mask.filter(ImageFilter.MinFilter(3))
        if common_mask is None:
            common_mask = mask
        mask = common_mask
        portrait = ImageOps.contain(avatar, (int(width * .70), int(height * .77)), Image.Resampling.LANCZOS)
        layer = Image.new('RGBA', cell.size)
        layer.alpha_composite(portrait, ((width - portrait.width) // 2, height - portrait.height - int(height * .06)))
        layer.putalpha(ImageChops.multiply(layer.getchannel('A'), mask))
        cell.alpha_composite(layer)
        result.alpha_composite(cell, (0, tier * height))
    result.save(target)
    metadata = Path(str(target) + '.meta')
    if not metadata.exists():
        text = Path(str(source) + '.meta').read_text(encoding='utf-8')
        metadata.write_text(re.sub(r'(?m)^guid: .*$', 'guid: ' + uuid.uuid4().hex, text), encoding='utf-8')
    print(target.relative_to(ROOT))


if __name__ == '__main__':
    main()
