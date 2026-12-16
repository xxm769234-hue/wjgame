"""Import Xiazhi using the same body, atlas, pivot and playback pipeline as Moyuan."""
import json,hashlib
import numpy as np
import yaml
from PIL import Image
import import_moyuan as shared
from import_minor_enemies import ROOT,write_asset,write_yaml,asset_reference
packing=shared.packing
OUT=ROOT/'outputs/xiazhi-import-20261209'
ART=ROOT/'Assets/_Project/Art/AnimationLibrary/Xiazhi20261209'
RES=ROOT/'Assets/_Project/Resources/BattleAnimations/Characters/Xiazhi'

def main():
 shared.OUT=OUT;packing.ART=ART
 first=next(shared.decode('待机'))[2];box=shared.geometry(first)
 height=box[3];pivot=(box[0]+box[2]*.5,box[1]+height);ratio=420/height
 report=dict(sourceFps=24,referenceBodyHeight=3,bodyPixels=420,sourceBody=box,clips=[],assets=[])
 actions=[('待机','Idle',0,107/24,0),('受击','Hit',5,.46,0),('死亡','Death',6,1.25,0),('普攻动作层','NormalAttack',2,1.7,42),('技能3动作层','PowerStrike',3,2.5,78),('技能4动作层','HeavyStrike',3,2.5,62)]
 for source,key,action,duration,contact in actions:
  pictures=[];pivots=[]
  for i,count,picture in shared.decode(source):
   body=shared.geometry(picture);foot=body[1]+body[3] if body and action not in (0,6) else pivot[1]
   resized=picture.resize((round(picture.width*ratio),round(picture.height*ratio)),Image.Resampling.LANCZOS)
   crop=resized.getbbox() or (0,0,1,1);pictures.append(resized.crop(crop));pivots.append((pivot[0]*ratio-crop[0],foot*ratio-crop[1]))
  name='Xiazhi_'+key;refs,pages=packing.pack(name,pictures,pivots,140)
  fields=dict(sequenceId=name,sourceFolder='女主(1).zip/'+source+'.mp4',action=action,frameRate=24,playbackDuration=duration,loop=int(action==0),targetsEnemy=int(action in (2,3)),frames=refs,restartTargetHitOnImpact=0,footContacts=[dict(frame=0,left=dict(x=-.25,y=0),right=dict(x=.25,y=0))])
  if action==5:fields.update(defenseFrame=5,releaseFrame=44,hitPlaybackDuration=.46)
  if contact:fields.update(impactFrames=[contact],impactFeedback=[dict(fileID=11400000,guid='e1926749406b5c3382b74beaf592f9c9',type=2)],lockGroundContact=1)
  write_asset(RES/(name+'.asset'),name,packing.SEQUENCE,fields)
  report['clips'].append(dict(key=key,frames=count,pages=pages,duration=duration));print(name,count,pages,flush=True)
 for source,key,actor,start,contact,end,width in [('普攻特效层','InkArrow','NormalAttack',13,42,69,1.25),('技能3特效层','TwinBirds','PowerStrike',22,78,103,2.7),('技能4特效层','InkBlades','HeavyStrike',38,62,102,3.2)]:
  pictures=[];pivots=[];anchors=[];extents=[];fx_ratio=.5
  for i,count,picture in shared.decode(source):
   resized=picture.resize((round(picture.width*fx_ratio),round(picture.height*fx_ratio)),Image.Resampling.LANCZOS)
   crop=resized.getbbox() or (0,0,1,1);pictures.append(resized.crop(crop));pivots.append((resized.width*.5-crop[0],resized.height*.5-crop[1]))
   a=np.asarray(resized)[:,:,3].astype(float);yy,xx=np.indices(a.shape);total=a.sum()
   x=float((xx*a).sum()/total) if total else resized.width*.5;y=float((yy*a).sum()/total) if total else resized.height*.5
   anchors.append(dict(x=(x-resized.width*.5)/100,y=(resized.height*.5-y)/100));extents.append(crop[2]-crop[0])
  name='Xiazhi_'+key;refs,pages=packing.pack(name,pictures,pivots)
  fp=RES/(name+'_Frames.asset');write_asset(fp,name+'_Frames',packing.SEQUENCE,dict(sequenceId=name,action=7,frameRate=24,playbackDuration=count/24,frames=refs,loop=0))
  ep=RES/(name+'.asset');write_asset(ep,name,'4a8092a433058a04a8391eccf58aae8e',dict(sequence=asset_reference(fp),frameAnchors=anchors,referenceWidth=max(extents)/100,referenceHeight=1216*fx_ratio/100,projectileForward=dict(x=1,y=0)))
  path=RES/('Xiazhi_'+actor+'.asset');doc=yaml.safe_load('\n'.join(path.read_text(encoding='utf8').splitlines()[3:]))
  doc['MonoBehaviour']['effects']=[dict(effect=asset_reference(ep),placement=1,startFrame=start,launchFrame=start,contactFrame=contact,endFrame=end,firstEffectFrame=start,launchEffectFrame=start,contactEffectFrame=contact,impactIndex=0,width=width,opacity=1,sourceOffset=dict(x=.3,y=.7),targetBodyOffset=dict(x=0,y=.55),arcHeight=0)]
  write_yaml(path,doc,unity=True);report['clips'].append(dict(key=key,frames=count,pages=pages,contactFrame=contact,width=width));print(name,count,pages,flush=True)
 catalog=ROOT/'Assets/_Project/Resources/BattleAnimationCatalog.asset';doc=yaml.safe_load('\n'.join(catalog.read_text(encoding='utf8').splitlines()[3:]));entries=doc['MonoBehaviour']['entries']
 entries[:]=[e for e in entries if e['key']!='Npc_1']
 skills={'PowerStrike':['power_strike_3001','强力一击·夏织'],'HeavyStrike':['xiazhi_heavy_strike','重击·夏织']}
 entries.insert(6,dict(key='Npc_1',keys=['Npc_1','1','3001','field_steward','npc_field_steward','Xiazhi','xiazhi','夏织','Npc_1_Female'],sourceFacingRight=1,referenceBodyHeight=3,visualScale=1,battleScale=1,offset=dict(x=0,y=0),animations=[dict(id='Xiazhi_'+key,action=action,resource='BattleAnimations/Characters/Xiazhi/Xiazhi_'+key,skillKeys=skills.get(key,[]),archived=0) for _,key,action,_,_ in actions]))
 write_yaml(catalog,doc,unity=True)
 pictures=[];ui_ratio=840/height
 for i,count,picture in shared.decode('待机'):
  resized=picture.resize((round(picture.width*ui_ratio),round(picture.height*ui_ratio)),Image.Resampling.LANCZOS);canvas=Image.new('RGBA',(960,1024));canvas.paste(resized,(round(480-pivot[0]*ui_ratio),round(960-pivot[1]*ui_ratio)));pictures.append(canvas)
 refs,pages=packing.pack('XiazhiPortrait',pictures,[(480,960)]*len(pictures));ui=ROOT/'Assets/_Project/Resources/UI/RolePortraitAnimations/Npc_1_Female.asset';write_asset(ui,'Npc_1_Female',packing.script_meta(packing.PORTRAIT_SCRIPT),dict(frames=refs,duration=len(pictures)/24))
 preview=ROOT/'Assets/_Project/Resources/UI/RolePortraitPreviews/Npc_1_Female.png';pictures[0].save(preview)
 for i in (0,26,53,80,106):pictures[i].resize((480,512)).save(OUT/f'portrait-{i}.png')
 report['portrait']=dict(frames=len(refs),pages=pages,canvas=[960,1024],bodyHeight=840,pivot=[480,64])
 report['assets']=[p.relative_to(ROOT).as_posix() for folder in (ART,RES) for p in sorted(folder.rglob('*')) if p.is_file()]+[p.relative_to(ROOT).as_posix() for p in (ui,preview,catalog)]+[p.relative_to(ROOT).as_posix()+'.meta' for p in (ui,preview)]
 report['sources']=[dict(name=p.name,sha256=hashlib.sha256(p.read_bytes()).hexdigest()) for p in OUT.glob('*.mp4')]
 (OUT/'import-report.json').write_text(json.dumps(report,ensure_ascii=False,indent=2),encoding='utf8')
 from correct_protagonist_presentation import main as correct_presentation
 correct_presentation()
 print('Xiazhi import complete',flush=True)
if __name__=='__main__':main()
