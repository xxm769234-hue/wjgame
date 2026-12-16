import argparse
import io
import json
import zipfile
from pathlib import Path

import cv2
import numpy as np
from PIL import Image, ImageDraw, ImageFont


parser = argparse.ArgumentParser()
parser.add_argument('--portraits', type=Path, required=True)
args = parser.parse_args()
output = Path('outputs/portrait-boss-refinement')
output.mkdir(parents=True, exist_ok=True)
sheet = Image.new('RGB', (1600, 1100), '#56616d')
font = ImageFont.truetype('C:/Windows/Fonts/msyh.ttc', 20)
records = []
with zipfile.ZipFile(args.portraits) as archive:
    groups = sorted({name.rsplit('/', 1)[0] for name in archive.namelist() if name.endswith('.png')})
    for index, group in enumerate(groups):
        names = sorted(name for name in archive.namelist() if name.startswith(group + '/') and name.endswith('.png'))
        picture = Image.open(io.BytesIO(archive.read(names[len(names)//2]))).convert('RGBA')
        mask = (np.array(picture)[:, :, 3] > 220).astype(np.uint8)
        count, labels, stats, centers = cv2.connectedComponentsWithStats(mask, 8)
        biggest = 1 + np.argmax(stats[1:, cv2.CC_STAT_AREA])
        left, top, width, height, area = (int(value) for value in stats[biggest])
        records.append(dict(group=group, body=[left,top,width,height], alpha=picture.getchannel('A').getbbox()))
        draw = ImageDraw.Draw(picture)
        draw.rectangle((left,top,left+width,top+height), outline='#00ff00', width=4)
        picture.thumbnail((390,500), Image.Resampling.LANCZOS)
        origin=(index%4*400,index//4*550)
        sheet.paste(picture,(origin[0]+(400-picture.width)//2,origin[1]+35),picture)
        ImageDraw.Draw(sheet).text((origin[0]+8,origin[1]+5),group.split('/')[-1]+' '+str(height),font=font,fill='white')
sheet.save(output/'portrait-body-bounds.png')
(output/'portrait-body-bounds.json').write_text(json.dumps(records,ensure_ascii=False,indent=2),encoding='utf-8')
print(json.dumps(records,ensure_ascii=False))
