import argparse
from pathlib import Path

import cv2
from PIL import Image, ImageDraw


parser=argparse.ArgumentParser()
parser.add_argument('--source',type=Path,required=True)
args=parser.parse_args()
video=next((args.source/'BOOS法杖（定）'/'技能特效层1').glob('*.mp4'))
capture=cv2.VideoCapture(str(video))
count=int(capture.get(cv2.CAP_PROP_FRAME_COUNT))
print('frames',count,'fps',capture.get(cv2.CAP_PROP_FPS),'size',capture.get(cv2.CAP_PROP_FRAME_WIDTH),capture.get(cv2.CAP_PROP_FRAME_HEIGHT))
sheet=Image.new('RGB',(1600,1000),'#444b55')
for tile,index in enumerate([0,8,16,24,32,40,48,56,64,72,84,96]):
    capture.set(cv2.CAP_PROP_POS_FRAMES,index)
    ok,frame=capture.read()
    if not ok:continue
    picture=Image.fromarray(cv2.cvtColor(frame,cv2.COLOR_BGR2RGB))
    picture.thumbnail((400,300))
    origin=(tile%4*400,tile//4*333)
    sheet.paste(picture,(origin[0],origin[1]+25))
    ImageDraw.Draw(sheet).text((origin[0]+5,origin[1]+3),str(index),fill='white')
capture.release()
sheet.save('outputs/portrait-boss-refinement/staff-missile-source.png')
