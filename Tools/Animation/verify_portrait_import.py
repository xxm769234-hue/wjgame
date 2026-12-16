import json
from pathlib import Path

import cv2
import numpy as np
import yaml
from PIL import Image, ImageDraw, ImageFont


root=Path(__file__).resolve().parents[2]
folder=root/'Assets/_Project/Art/AnimationLibrary/BossPortrait20261204'
output=root/'outputs/portrait-boss-refinement'
records=[]
sheet=Image.new('RGB',(1920,1200),'#56616d')
font=ImageFont.truetype('C:/Windows/Fonts/msyh.ttc',22)
for index,key in enumerate(['Npc_1_Female','Npc_1_Male','Npc_2','Npc_3','Npc_4','Npc_5','Npc_6','Npc_7']):
    sequence=root/'Assets/_Project/Resources/UI/RolePortraitAnimations'/(key+'.asset')
    data=yaml.safe_load('\n'.join(sequence.read_text(encoding='utf-8').splitlines()[3:]))['MonoBehaviour']
    reference=data['frames'][53]
    metadata=[(path,yaml.safe_load(path.read_text())) for path in (folder/key).glob('*.png.meta')]
    edge_frames=[]
    frame_count=0
    for atlas_path,item in metadata:
        with Image.open(str(atlas_path)[:-5]) as atlas:
            for atlas_sprite in item['TextureImporter']['spriteSheet']['sprites']:
                frame_rect=atlas_sprite['rect']
                frame=atlas.crop((frame_rect['x'],atlas.height-frame_rect['y']-frame_rect['height'],frame_rect['x']+frame_rect['width'],atlas.height-frame_rect['y']))
                alpha=np.array(frame.getchannel('A'))
                if max(alpha[0].max(),alpha[-1].max(),alpha[:,0].max(),alpha[:,-1].max())>32:
                    edge_frames.append(atlas_sprite['name'])
                assert frame.size==(960,1024)
                frame_count+=1
    assert frame_count==107
    assert not edge_frames,(key,edge_frames)
    meta,importer=next((path,item['TextureImporter']) for path,item in metadata if item['guid']==reference['guid'])
    sprite=next(sprite for sprite in importer['spriteSheet']['sprites'] if sprite['internalID']==reference['fileID'])
    rect=sprite['rect']
    with Image.open(str(meta)[:-5]) as atlas:
        picture=atlas.crop((rect['x'],atlas.height-rect['y']-rect['height'],rect['x']+rect['width'],atlas.height-rect['y']))
    count,_,stats,_=cv2.connectedComponentsWithStats((np.array(picture)[:,:,3]>220).astype(np.uint8),8)
    largest=1+np.argmax(stats[1:,cv2.CC_STAT_AREA])
    left,top,width,height,area=(int(value) for value in stats[largest])
    picture.thumbnail((450,560),Image.Resampling.LANCZOS)
    origin=(index%4*480,index//4*600)
    sheet.paste(picture,(origin[0]+(480-picture.width)//2,origin[1]+35),picture)
    ImageDraw.Draw(sheet).text((origin[0]+8,origin[1]+5),key,font=font,fill='white')
    records.append(dict(key=key,frames=len(data['frames']),fps=len(data['frames'])/data['duration'],bodyPixels=height,frameSize=[rect['width'],rect['height']],edgeFrames=edge_frames))
    assert len(data['frames'])==107 and (rect['width'],rect['height'])==(960,1024)
sheet.save(output/'portraits-refined.png')
(output/'portrait-quality-check.json').write_text(json.dumps(dict(passed=True,roles=records),indent=2),encoding='utf-8')
print(json.dumps(records,indent=2))
