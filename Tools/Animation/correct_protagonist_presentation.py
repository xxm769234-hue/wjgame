"""Restore authored front portraits; bind combat previews, labeled actions and shared audio."""
import copy,json,sys
from pathlib import Path
import yaml
from PIL import Image
import import_boss_portraits as packing
from import_minor_enemies import ROOT,write_yaml,write_asset,asset_reference

def document(p):return yaml.safe_load('\n'.join(p.read_text(encoding='utf-8-sig').splitlines()[3:]))
def save(p,d):write_yaml(p,d,unity=True)

def main():
 changed=set()
 def record(p):
  changed.add(p.relative_to(ROOT).as_posix())
  if Path(str(p)+'.meta').exists():changed.add(p.relative_to(ROOT).as_posix()+'.meta')
 for key,char in [('Npc_1_Male','Moyuan'),('Npc_1_Female','Xiazhi')]:
  refs=[];first=None
  for p in sorted((ROOT/'Assets/_Project/Art/AnimationLibrary/BossPortrait20261204'/key).glob('*.png')):
   meta=yaml.safe_load(Path(str(p)+'.meta').read_text());record(p)
   for sp in meta['TextureImporter']['spriteSheet']['sprites']:
    refs.append((sp['name'],dict(fileID=sp['internalID'],guid=meta['guid'],type=3)))
    if first is None:
     r=sp['rect'];im=Image.open(p);first=im.crop((r['x'],im.height-r['y']-r['height'],r['x']+r['width'],im.height-r['y']))
  refs=[ref for name,ref in sorted(refs)];assert len(refs)==107
  p=ROOT/f'Assets/_Project/Resources/UI/RolePortraitAnimations/{key}.asset';d=document(p);d['MonoBehaviour'].update(frames=refs,duration=len(refs)/24);save(p,d);record(p)
  p=ROOT/f'Assets/_Project/Resources/UI/RolePortraitPreviews/{key}.png';first.save(p);record(p)
  idle=ROOT/f'Assets/_Project/Resources/BattleAnimations/Characters/{char}/{char}_Idle.asset';frames=document(idle)['MonoBehaviour']['frames']
  identity='Npc_8' if char=='Moyuan' else 'Npc_1'
  p=ROOT/f'Assets/_Project/Resources/CharacterIdle/{identity}.asset';write_asset(p,identity+'_Idle',packing.script_meta('Assets/_Project/Scripts/UI/CharacterIdleSequence.cs'),dict(frameRate=24,frames=frames));record(p)
  p=ROOT/'Assets/_Project/Resources/CharacterAppearanceCatalog.asset';d=document(p)
  entry=next(e for e in d['MonoBehaviour']['entries'] if identity in e['keys']);entry['idleResource']='CharacterIdle/'+identity;entry['portrait']=frames[0]
  for alias in ([char,'moyuan','墨渊','Npc_1_Male','field_steward_male'] if char=='Moyuan' else [char,'xiazhi','夏织','Npc_1_Female','field_steward_female']):
   if alias not in entry['keys']:entry['keys'].append(alias)
  save(p,d);record(p)
 # Keep the independent skill 1 from the updated archive on every reimport.
 folder=ROOT/'Assets/_Project/Resources/BattleAnimations/Characters/Moyuan'
 p=folder/'Moyuan_PowerStrike.asset';d=document(p)
 has_skill1='技能1动作层' in d['MonoBehaviour'].get('sourceFolder','')
 if not has_skill1:
  heavy=document(folder/'Moyuan_HeavyStrike.asset')['MonoBehaviour'];d['MonoBehaviour'].update({k:copy.deepcopy(v) for k,v in heavy.items() if not k.startswith('m_')});d['MonoBehaviour']['sequenceId']='Moyuan_PowerStrike';save(p,d);record(p)
 cangqi=document(ROOT/'Assets/_Project/Resources/BattleAnimations/Characters/Cangqi/Cangqi_NormalAttack_01/Cangqi_NormalAttack_01.asset')['MonoBehaviour']
 rows=[]
 for char,widths in [('Moyuan',{'NormalAttack':2.7,'PowerStrike':6.4 if has_skill1 else 9.2,'HeavyStrike':9.2}),('Xiazhi',{'NormalAttack':2.5,'PowerStrike':5.4,'HeavyStrike':6.4})]:
  for key,width in widths.items():
   p=ROOT/f'Assets/_Project/Resources/BattleAnimations/Characters/{char}/{char}_{key}.asset';d=document(p);s=d['MonoBehaviour'];s['effects'][0]['width']=width
   s['audioCues']=copy.deepcopy(cangqi['audioCues']);s['audioCues'][0].update(startFrame=0,endFrame=len(s['frames']),preservePitch=1)
   s['audioCuesIncludeImpacts']=1;s['audioMasterGain']=cangqi.get('audioMasterGain',1);s['audioReferenceDuration']=0
   save(p,d);record(p);rows.append(dict(sequence=p.relative_to(ROOT).as_posix(),width=width,source=s['sourceFolder'],audioGuid=s['audioCues'][0]['clip']['guid'],audioMasterGain=s['audioMasterGain']))
 # Both presentation records are independent of the user's selected starter gender.
 p=ROOT/'Assets/_Project/Resources/BattleAnimationCatalog.asset';d=document(p)
 for identity,aliases in [('Npc_1',['field_steward_female','npc_field_steward_female']),('Npc_8',['Npc_1_Male','field_steward_male','npc_field_steward_male','Moyuan'])]:
  entry=next(e for e in d['MonoBehaviour']['entries'] if e['key']==identity)
  for alias in aliases:
   if alias not in entry['keys']:entry['keys'].append(alias)
 save(p,d);record(p)
 report=dict(passed=True,frontPortraitSource='待机无背景.zip',formationSource='男主.zip and 女主(1).zip / 待机.mp4',attacks=rows,assets=sorted(changed))
 output=ROOT/'outputs/protagonist-corrections';output.mkdir(exist_ok=True);(output/'asset-report.json').write_text(json.dumps(report,ensure_ascii=False,indent=2),encoding='utf-8')
 print('Updated',len(changed),'assets')
if __name__=='__main__':main()
