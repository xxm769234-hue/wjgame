"""Refine imported effect anchors against each frame's visible shape, preserving runtime effect handling."""
import sys
from pathlib import Path
import numpy as np
from PIL import Image
import yaml
import import_moyuan as shared
from import_minor_enemies import ROOT,write_yaml

def main():
 shared.OUT=ROOT/'outputs/moyuan-import-20261209'
 for source,key,ratio in [('普攻特效层','InkProjectile',.5),('技能2特效层','TwinDragons',.4)]:
  anchors=[];widths=[]
  for i,count,picture in shared.decode(source):
   im=picture.resize((round(picture.width*ratio),round(picture.height*ratio)),Image.Resampling.LANCZOS);a=np.asarray(im)[:,:,3].astype(float);yy,xx=np.indices(a.shape);total=a.sum()
   x=float((xx*a).sum()/total) if total else im.width*.5;y=float((yy*a).sum()/total) if total else im.height*.5
   anchors.append(dict(x=(x-im.width*.5)/100,y=(im.height*.5-y)/100));box=im.getbbox();widths.append(box[2]-box[0] if box else 1)
  p=ROOT/f'Assets/_Project/Resources/BattleAnimations/Characters/Moyuan/Moyuan_{key}.asset';d=yaml.safe_load('\n'.join(p.read_text(encoding='utf8').splitlines()[3:]));d['MonoBehaviour'].update(frameAnchors=anchors,referenceWidth=max(widths)/100);write_yaml(p,d,unity=True)
 for character in ('Moyuan','Xiazhi'):
  for p in (ROOT/f'Assets/_Project/Resources/BattleAnimations/Characters/{character}').glob('*.asset'):
   d=yaml.safe_load('\n'.join(p.read_text(encoding='utf8').splitlines()[3:]));bindings=d['MonoBehaviour'].get('effects',[])
   if not bindings:continue
   for binding in bindings:
    binding['targetBodyOffset']=dict(x=0,y=0)
    if character=='Moyuan' and p.stem.endswith(('NormalAttack','PowerStrike')):binding['width']=1.35
   write_yaml(p,d,unity=True)
 from correct_protagonist_presentation import main as correct_presentation
 correct_presentation()
 print('All five effect shapes use measured anchors and the target defense contact without extra height.')
if __name__=='__main__':main()
