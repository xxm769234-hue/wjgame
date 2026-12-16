"""Import user-authored transparent frames with stable pivots and explicit boss mappings."""
import argparse
import copy
import io
import json
import math
import re
import zipfile
from pathlib import Path

import cv2
import numpy as np
from PIL import Image
import yaml

from import_minor_enemies import ROOT, ensure_asset_directory, stable_guid, write_asset, write_yaml, asset_reference

ART = ROOT / "Assets/_Project/Art/AnimationLibrary/BossPortrait20261204"
RES = ROOT / "Assets/_Project/Resources/BattleAnimations/Enemies/Bosses"
UI = ROOT / "Assets/_Project/Resources/UI/RolePortraitAnimations"
OUT = ROOT / "outputs/boss-portrait-import"
SEQUENCE = "f2f55ee33e8e3374b901744e6748bcf7"
PORTRAIT_SCRIPT = "Assets/_Imported/weijun-game-project/Assets/Scripts/UI/RolePortraitSequence.cs"
BOSSES = {
    "BossStaffMage": dict(folder="BOOS法杖（定）", idle="待机", hit="受击", death="死亡动画",
        attacks=[("Normal", "持杖法师｜动作层", "技能特效层1", []),
                 ("ShadowWave", "动作层2", "技能特效层2", ["palace_shadow_wave", "殿主·暗影波"]),
                 ("StarCore", "动作层3", "技能特效层3", ["staff_star_core"]),
                 ("ArcaneRing", "动作层4", "技能特效层4", ["staff_arcane_ring"])],
        keys=["enemy_boss_staff_mage", "boss_staff_mage", "暗影殿主（持杖法师）", "持杖法师"], scale=2.4),
    "BossWhale": dict(folder="BOOS鲸鱼（定）", idle="待机动画", hit="受击动画1", death="死亡动画 2",
        attacks=[("AtomicBreath", "原子吐息动作层", "原子吐息特效层", ["whale_atomic_breath", "原子吐息"]),
                 ("StarPressure", "星渊重压动作层", "星渊重压特效层", ["rift_whale_song", "裂隙·鲸歌", "星渊重压"]),
                 ("StarNova", "星核核爆动作层", "星核核爆特效层", ["whale_star_nova", "星核核爆"])],
        keys=["enemy_boss_whale", "boss_whale", "whale_boss", "Whale", "boss鲸", "鲸鱼", "巨鲸", "裂隙领主（鲸鱼）"], scale=2.8),
    "BossDragon": dict(folder="BOOS龙（定）", idle="待机动画", hit="受击动画", death="死亡动画",
        attacks=[("Slash", "斩击动作层", "斩击特效层", ["dragon_slash", "斩击"]),
                 ("Breath", "吐息动作层", "吐息特效层", ["dragon_breath", "吐息"]),
                 ("Lightning", "雷电动作层", "雷电特效层", ["dragon_lightning", "雷电"])],
        keys=["enemy_boss_dragon", "boss_dragon", "dragon_boss", "BossDragon", "巨龙", "魔龙"], scale=2.8),
}


def script_meta(path):
    path = ROOT / path
    meta = Path(str(path) + ".meta")
    if not meta.exists():
        write_yaml(meta, dict(fileFormatVersion=2, guid=stable_guid(path.relative_to(ROOT).as_posix()),
                   MonoImporter=dict(externalObjects={}, serializedVersion=2, defaultReferences=[], executionOrder=0,
                                     icon=dict(instanceID=0), userData="", assetBundleName="", assetBundleVariant="")))
    return re.search(r"^guid: (\w+)", meta.read_text(), re.M)[1]


def clean(picture):
    pixels = np.array(picture.convert("RGBA"))
    alpha = pixels[:, :, 3]
    alpha[alpha <= 8] = 0
    mask = (alpha > 12).astype(np.uint8)
    count, labels, stats, _ = cv2.connectedComponentsWithStats(mask, 8)
    for label in range(1, count):
        x, y, width, height, area = stats[label]
        if width > pixels.shape[1] * .8 and height < pixels.shape[0] * .035 and (y < pixels.shape[0] * .08 or y + height > pixels.shape[0] * .92):
            alpha[labels == label] = 0
    pixels[:, :, 3] = alpha
    return Image.fromarray(pixels)


def pack(key, pictures, pivots, ppu=100):
    template = yaml.safe_load((ROOT / "Assets/_Project/Art/AnimationLibrary/EliteEnemies/Elite02/Elite02_Idle_1.png.meta").read_text())
    pages, references = [], []
    page = None
    for index, (picture, pivot) in enumerate(zip(pictures, pivots)):
        width, height = picture.size
        if page is None or page['y'] + height + 4 > 2048:
            page = dict(items=[], x=2, y=2, row=0)
            pages.append(page)
        if page['x'] + width + 4 > 2048:
            page['x'] = 2
            page['y'] += page['row'] + 4
            page['row'] = 0
        if page['y'] + height + 4 > 2048:
            page = dict(items=[], x=2, y=2, row=0)
            pages.append(page)
        assert width < 2044 and height < 2044
        path = ART / key / f"{key}_{len(pages):02}.png"
        internal = 21300000 + index * 2
        page['items'].append((picture, pivot, page['x'], page['y'], internal, f'{key}_{index:04}'))
        references.append(asset_reference(path, internal))
        page['x'] += width + 4
        page['row'] = max(page['row'], height)
    for index, page in enumerate(pages):
        width = math.ceil(max(x + pic.width + 2 for pic, _, x, _, _, _ in page['items']) / 4) * 4
        height = math.ceil(max(y + pic.height + 2 for pic, _, _, y, _, _ in page['items']) / 4) * 4
        atlas = Image.new('RGBA', (width, height))
        metadata = copy.deepcopy(template)
        path = ART / key / f'{key}_{index + 1:02}.png'
        ensure_asset_directory(path.parent)
        metadata['guid'] = stable_guid(path.relative_to(ROOT).as_posix())
        importer = metadata['TextureImporter']
        importer.update(spritePixelsToUnits=ppu, maxTextureSize=2048, spriteGenerateFallbackPhysicsShape=0, spriteMeshType=0, isReadable=0)
        importer['mipmaps']['enableMipMap'] = 0
        importer['textureSettings']['filterMode'] = 1
        importer['textureSettings']['aniso'] = 0
        for platform in importer['platformSettings']:
            platform.update(maxTextureSize=2048, textureCompression=2, overridden=0)
            if platform['buildTarget']=='Standalone':
                platform.update(textureFormat=25,textureCompression=1,compressionQuality=100,crunchedCompression=0,overridden=1)
        sprites = []
        for pic, pivot, x, y, internal, name in page['items']:
            atlas.paste(pic, (x, y))
            sprite = copy.deepcopy(template['TextureImporter']['spriteSheet']['sprites'][0])
            sprite.update(name=name, rect=dict(serializedVersion=2, x=x, y=height-y-pic.height, width=pic.width, height=pic.height),
                pivot=dict(x=pivot[0]/pic.width, y=1-pivot[1]/pic.height), alignment=9,
                spriteID=stable_guid(name), internalID=internal)
            sprites.append(sprite)
        importer['spriteSheet'].update(sprites=sprites, spriteID=stable_guid(str(path)+':sheet'),
            nameFileIdTable={sprite['name']:sprite['internalID'] for sprite in sprites})
        atlas.save(path, compress_level=3)
        write_yaml(Path(str(path)+'.meta'), metadata)
    return references, len(pages)


def load_folder(folder):
    files = sorted(folder.glob('*.png'))
    if files:
        indices = sorted(set(range(0,len(files),2)) | {len(files)-1})
        return [clean(Image.open(files[i])) for i in indices], len(files)
    videos = list(folder.glob('*.mp4'))
    if not videos:
        raise RuntimeError('No source frames: '+str(folder))
    capture = cv2.VideoCapture(str(videos[0]))
    frames = []
    while True:
        ok, bgr = capture.read()
        if not ok: break
        rgb = cv2.cvtColor(bgr,cv2.COLOR_BGR2RGB)
        alpha = rgb.max(axis=2).astype(np.float32)/255
        straight = np.clip(rgb.astype(np.float32)/np.maximum(alpha[:,:,None],1/255),0,255).astype(np.uint8)
        frames.append(Image.fromarray(np.dstack((straight,(alpha*255).astype(np.uint8)))))
    capture.release()
    indices=sorted(set(range(0,len(frames),2)) | {len(frames)-1})
    return [clean(frames[i]) for i in indices],len(frames)


def bounds(pictures):
    boxes=[picture.getchannel('A').point(lambda x:255 if x>32 else 0).getbbox() for picture in pictures]
    boxes=[box for box in boxes if box]
    return (min(box[0] for box in boxes),min(box[1] for box in boxes),max(box[2] for box in boxes),max(box[3] for box in boxes))


def portrait_frame(picture):
    pixels=np.array(clean(picture))
    count,labels,stats,_=cv2.connectedComponentsWithStats((pixels[:,:,3]>8).astype(np.uint8),8)
    keep=np.zeros(count,dtype=bool)
    keep[1:]=stats[1:,cv2.CC_STAT_AREA]>=48
    pixels[:,:,3][~keep[labels]]=0
    return Image.fromarray(pixels)


def portrait_body(pictures,key):
    boxes=[]
    for picture in pictures[::12]:
        count,_,stats,_=cv2.connectedComponentsWithStats((np.array(picture)[:,:,3]>220).astype(np.uint8),8)
        biggest=1+np.argmax(stats[1:,cv2.CC_STAT_AREA])
        left,top,width,height,_=stats[biggest]
        if key=='Npc_4':
            top+=82
            height-=82
        boxes.append((left+width/2,top,top+height))
    return np.median(boxes,axis=0)


def main():
    parser=argparse.ArgumentParser()
    parser.add_argument('--source',type=Path,required=True)
    parser.add_argument('--portraits',type=Path,required=True)
    parser.add_argument('--portraits-only',action='store_true')
    args=parser.parse_args()
    OUT.mkdir(parents=True,exist_ok=True)
    reports=[]
    for script in ('RolePortraitSequence','RolePortraitAnimation'):
        script_meta(f'Assets/_Imported/weijun-game-project/Assets/Scripts/UI/{script}.cs')
    with zipfile.ZipFile(args.portraits) as archive:
        for group, key in [('3','Npc_3'),('4','Npc_4'),('5','Npc_5'),('6','Npc_6'),('7','Npc_7'),('女主','Npc_1_Female'),('男主','Npc_1_Male'),('沧祈','Npc_2')]:
            names=sorted(name for name in archive.namelist() if name.startswith('待机无背景/'+group+'/') and name.endswith('.png'))
            pictures=[portrait_frame(Image.open(io.BytesIO(archive.read(name)))) for name in names]
            center,head,feet=portrait_body(pictures,key)
            ratio=840/(feet-head)
            processed=[]
            for picture in pictures:
                content=picture.resize((round(picture.width*ratio),round(picture.height*ratio)),Image.Resampling.LANCZOS)
                canvas=Image.new('RGBA',(960,1024))
                canvas.paste(content,(round(480-center*ratio),round(960-feet*ratio)))
                processed.append(canvas)
            references,pages=pack(key,processed,[(480,960)]*len(processed))
            write_asset(UI/(key+'.asset'),key,script_meta(PORTRAIT_SCRIPT),dict(frames=references,duration=len(names)/24))
            reports.append(dict(key=key,frames=len(references),sourceFrames=len(names),pages=pages,duration=len(names)/24,
                canvas=[960,1024],bodyHeight=840,sourceBody=[float(center),float(head),float(feet)]))
            print(key,len(references),pages,flush=True)
    if args.portraits_only:
        previous=json.loads((OUT/'import-report.json').read_text(encoding='utf-8'))
        reports += [item for item in previous if item['key'].startswith('Boss')]
        (OUT/'import-report.json').write_text(json.dumps(reports,ensure_ascii=False,indent=2),encoding='utf-8')
        return
    for key,config in BOSSES.items():
        base=args.source/config['folder']
        idle,source_count=load_folder(base/config['idle'])
        idle_box=bounds(idle)
        reference_width=idle[0].width
        body_height=idle_box[3]-idle_box[1]
        pivot=((idle_box[0]+idle_box[2])/2,idle_box[3])
        animations=[]
        for suffix,folder,action,duration,effect,skills in (
            [('Idle',config['idle'],0,source_count/24,None,[]),('Hit',config['hit'],5,.46,None,[]),('Death',config['death'],6,1.5,None,[])]
            +[(suffix,folder,2 if i==0 else 3,1.9 if i==0 else 2.6,effect,skills) for i,(suffix,folder,effect,skills) in enumerate(config['attacks'])]):
            pictures,count=load_folder(base/folder)
            processed,pivots=[],[]
            for picture in pictures:
                ratio=400/body_height*reference_width/picture.width
                resized=picture.resize((round(picture.width*ratio),round(picture.height*ratio)),Image.Resampling.LANCZOS)
                box=resized.getbbox() or (0,0,1,1)
                processed.append(resized.crop(box))
                pivots.append((pivot[0]*400/body_height-box[0],pivot[1]*400/body_height-box[1]))
            sequence_key=key+'_'+suffix
            references,pages=pack(sequence_key,processed,pivots,400/3)
            fields=dict(sequenceId=sequence_key,sourceFolder=str(base/folder),action=action,frameRate=12,
                playbackDuration=duration,loop=int(action==0),targetsEnemy=int(action in (2,3)),frames=references,
                defenseFrame=min(5,len(references)-1),releaseFrame=max(6,len(references)-5),hitPlaybackDuration=.46 if action==5 else 0,
                restartTargetHitOnImpact=0)
            if effect:
                effects,original_effect_count=load_folder(base/effect)
                ebox=bounds(effects)
                eratio=720/max(ebox[2]-ebox[0],ebox[3]-ebox[1])
                epics,epivots=[],[]
                for picture in effects:
                    picture=picture.resize((round(picture.width*eratio),round(picture.height*eratio)),Image.Resampling.LANCZOS)
                    box=picture.getbbox() or (0,0,1,1)
                    epics.append(picture.crop(box))
                    epivots.append((((ebox[0]+ebox[2])/2)*eratio-box[0],ebox[3]*eratio-box[1]))
                effect_key=sequence_key+'_Effect'
                erefs,epages=pack(effect_key,epics,epivots)
                effect_sequence=RES/key/(effect_key+'.asset')
                write_asset(effect_sequence,effect_key,SEQUENCE,dict(sequenceId=effect_key,action=7,frames=erefs,playbackDuration=duration,frameRate=12,loop=0))
                definition=RES/key/(effect_key+'_Binding.asset')
                effect_script=re.search(r'guid: (\w+)',(ROOT/'Assets/_Project/Scripts/Animation/BattleEffectDefinition.cs.meta').read_text())[1]
                effect_width=(ebox[2]-ebox[0])*eratio/100
                effect_height=(ebox[3]-ebox[1])*eratio/100
                write_asset(definition,effect_key+'_Binding',effect_script,dict(sequence=asset_reference(effect_sequence),
                    referenceWidth=effect_width,referenceHeight=effect_height,
                    frameAnchors=[dict(x=0,y=effect_height/2) for _ in erefs],projectileForward=dict(x=-1,y=0)))
                impact=round(len(references)*.62)
                fields.update(impactFrames=[impact],targetsAllEnemies=int(action==3),effects=[dict(effect=asset_reference(definition),
                    placement=7 if action==3 else 0,useFullFormation=int(action==3),startFrame=0,launchFrame=0,
                    contactFrame=impact,endFrame=len(references)-1,firstEffectFrame=0,launchEffectFrame=0,
                    contactEffectFrame=round(len(erefs)*.62),width=4.0,opacity=1,impactIndex=-1,
                    targetBodyOffset=dict(x=0,y=-.2),formationCoverage=dict(x=effect_width*1.25,y=effect_height*1.25),formationOffset=dict(x=0,y=0))])
                reports.append(dict(key=effect_key,frames=len(erefs),sourceFrames=original_effect_count,pages=epages))
            path=RES/key/(sequence_key+'.asset')
            write_asset(path,sequence_key,SEQUENCE,fields)
            animations.append(dict(id=sequence_key,action=action,resource=path.relative_to(ROOT/'Assets/_Project/Resources').with_suffix('').as_posix(),skillKeys=skills,archived=0))
            reports.append(dict(key=sequence_key,frames=len(references),sourceFrames=count,pages=pages))
            print(sequence_key,len(references),pages,flush=True)
        config['animations']=animations
    catalog_path=ROOT/'Assets/_Project/Resources/BattleAnimationCatalog.asset'
    catalog=yaml.safe_load('\n'.join(catalog_path.read_text(encoding='utf-8').splitlines()[3:]))
    entries=catalog['MonoBehaviour']['entries']
    entries[:]=[entry for entry in entries if entry['key'] not in BOSSES]
    for entry in entries:
        if entry['key']=='Elite04':entry['keys']=[alias for alias in entry['keys'] if alias not in BOSSES['BossWhale']['keys']]
    for key,config in BOSSES.items():
        entries.append(dict(key=key,keys=config['keys'],sourceFacingRight=0,referenceBodyHeight=3,visualScale=config['scale'],battleScale=2,
            offset=dict(x=0,y=0),animations=config['animations']))
    write_yaml(catalog_path,catalog,unity=True)
    from refine_boss_bindings import main as refine_bindings
    refine_bindings()
    (OUT/'import-report.json').write_text(json.dumps(reports,ensure_ascii=False,indent=2),encoding='utf-8')
    print('Imported',len(reports),'sequences',flush=True)


if __name__=='__main__':main()
