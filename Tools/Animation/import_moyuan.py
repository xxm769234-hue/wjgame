"""Import the supplied Moyuan videos using the game's existing sequence format."""
import copy
import hashlib
import json
from pathlib import Path

import cv2
import numpy as np
from PIL import Image
import yaml

import import_boss_portraits as packing
from import_scene_guard import key_green
from import_minor_enemies import ROOT, write_asset, asset_reference, write_yaml, ensure_asset_directory

OUT = ROOT / 'outputs/moyuan-import-20261209'
ART = ROOT / 'Assets/_Project/Art/AnimationLibrary/Moyuan20261209'
RES = ROOT / 'Assets/_Project/Resources/BattleAnimations/Characters/Moyuan'
packing.ART = ART


def geometry(picture):
    a = np.asarray(picture)[:, :, 3]
    count, labels, stats, _ = cv2.connectedComponentsWithStats((a > 160).astype(np.uint8), 8)
    if count < 2:
        return None
    x, y, w, h, area = stats[1 + np.argmax(stats[1:, cv2.CC_STAT_AREA])]
    if area < 800:
        return None
    return [int(x), int(y), int(w), int(h)]


def decode(name):
    source = OUT / (name + '.mp4')
    cap = cv2.VideoCapture(str(source))
    assert cap.isOpened(), source
    count = int(cap.get(cv2.CAP_PROP_FRAME_COUNT))
    fps = cap.get(cv2.CAP_PROP_FPS)
    assert abs(fps - 24) < .01
    for index in range(count):
        ok, frame = cap.read()
        assert ok, (source, index)
        picture = key_green(cv2.cvtColor(frame, cv2.COLOR_BGR2RGB))
        if '特效' not in name:
            rgba = np.array(picture)
            alpha = rgba[:, :, 3]
            alpha[alpha < 18] = 0
            components, labels, stats, _ = cv2.connectedComponentsWithStats((alpha > 0).astype(np.uint8), 8)
            keep = np.zeros(components, dtype=bool)
            keep[1:] = stats[1:, cv2.CC_STAT_AREA] >= 20
            alpha[~keep[labels]] = 0
            core = cv2.erode((alpha > 242).astype(np.uint8), np.ones((3, 3), dtype=np.uint8)) > 0
            if np.any(core):
                _, nearest = cv2.distanceTransformWithLabels((~core).astype(np.uint8), cv2.DIST_L2, 5, labelType=cv2.DIST_LABEL_PIXEL)
                edge = (alpha > 0) & ~core
                rgba[:, :, :3][edge] = rgba[:, :, :3][core][nearest[edge] - 1]
            rgba[:, :, :3][alpha == 0] = 0
            picture = Image.fromarray(rgba)
        yield index, count, picture
    cap.release()


def main():
    OUT.mkdir(parents=True, exist_ok=True)
    first = next(decode('待机'))[2]
    box = geometry(first)
    body_height = box[3]
    pivot = (box[0] + box[2] * .5, box[1] + box[3])
    ratio = 420 / body_height
    report = {'sourceFps': 24, 'referenceBodyHeight': 3, 'bodyPixels': 420,
              'sourceBody': box, 'sourcePivot': pivot, 'clips': [], 'assets': []}
    refs_by_key = {}
    for source, key, action, duration in [('待机', 'Idle', 0, 107/24), ('受击', 'Hit', 5, .46),
        ('死亡', 'Death', 6, 1.25), ('普攻动作层', 'NormalAttack', 2, 1.7), ('技能2动作层', 'HeavyStrike', 3, 2.5)]:
        pictures, pivots, contacts = [], [], []
        for index, count, picture in decode(source):
            body = geometry(picture)
            foot = body[1] + body[3] if body and action not in (0, 6) else pivot[1]
            resized = picture.resize((round(picture.width * ratio), round(picture.height * ratio)), Image.Resampling.LANCZOS)
            crop = resized.getbbox() or (0, 0, 1, 1)
            pictures.append(resized.crop(crop))
            pivots.append((pivot[0] * ratio - crop[0], foot * ratio - crop[1]))
            contacts.append(dict(frame=index, left=dict(x=-.25,y=0), right=dict(x=.25,y=0)))
        sequence_key = 'Moyuan_' + key
        references, pages = packing.pack(sequence_key, pictures, pivots, 140)
        refs_by_key[key] = references
        fields = dict(sequenceId=sequence_key, sourceFolder='男主.zip/男主/' + source + '.mp4',
            action=action, frameRate=24, playbackDuration=duration, loop=int(action==0), targetsEnemy=int(action in (2,3)),
            frames=references, restartTargetHitOnImpact=0, footContacts=contacts if action != 6 else contacts[:1],
            defenseFrame=5 if action==5 else 0, releaseFrame=25 if action==5 else 0,
            hitPlaybackDuration=.46 if action==5 else 0)
        if action in (2,3):
            contact = 22 if action==2 else 72
            fields.update(impactFrames=[contact], impactFeedback=[dict(fileID=11400000,
                guid='e1926749406b5c3382b74beaf592f9c9',type=2)], lockGroundContact=1)
        write_asset(RES/(sequence_key+'.asset'), sequence_key, packing.SEQUENCE, fields)
        report['clips'].append(dict(key=key,frames=len(references),sourceFrames=count,pages=pages,duration=duration))
        print(sequence_key, count, 'frames', pages, 'pages', flush=True)

    for source, key, actor_key, contact, width in [('普攻特效层','InkProjectile','NormalAttack',22,2.4),
                                                  ('技能2特效层','TwinDragons','HeavyStrike',72,4.6)]:
        pictures, pivots, anchors = [], [], []
        fx_ratio = .5 if key == 'InkProjectile' else .4
        for index, count, picture in decode(source):
            resized = picture.resize((round(picture.width*fx_ratio),round(picture.height*fx_ratio)), Image.Resampling.LANCZOS)
            box = resized.getbbox() or (0,0,1,1)
            pictures.append(resized.crop(box))
            pivots.append((resized.width*.5-box[0],resized.height*.5-box[1]))
            if key == 'InkProjectile':
                a = np.asarray(resized)[:,:,3].astype(float)
                yy,xx = np.indices(a.shape)
                x = float(np.sum(xx*a)/max(1,np.sum(a))) if index < contact and np.sum(a)>0 else 1700*fx_ratio
                y = float(np.sum(yy*a)/max(1,np.sum(a))) if index < contact and np.sum(a)>0 else 400*fx_ratio
            else:
                x,y = resized.width*.5,resized.height*.5
            anchors.append(dict(x=(x-resized.width*.5)/100,y=(resized.height*.5-y)/100))
        refs,pages = packing.pack('Moyuan_'+key,pictures,pivots)
        frame_path=RES/('Moyuan_'+key+'_Frames.asset')
        write_asset(frame_path,'Moyuan_'+key+'_Frames',packing.SEQUENCE,dict(sequenceId='Moyuan_'+key,
            action=7,frameRate=24,playbackDuration=count/24,frames=refs,loop=0))
        effect_path=RES/('Moyuan_'+key+'.asset')
        write_asset(effect_path,'Moyuan_'+key,'4a8092a433058a04a8391eccf58aae8e',dict(sequence=asset_reference(frame_path),
            frameAnchors=anchors,referenceWidth=(1312 if key=='InkProjectile' else 2144)*fx_ratio/100,
            referenceHeight=1216*fx_ratio/100,projectileForward=dict(x=1,y=0)))
        path=RES/('Moyuan_'+actor_key+'.asset')
        document=yaml.safe_load('\n'.join(path.read_text(encoding='utf-8').splitlines()[3:]))
        binding=dict(effect=asset_reference(effect_path),placement=1 if key=='InkProjectile' else 0,
            startFrame=10 if key=='InkProjectile' else 2,launchFrame=10 if key=='InkProjectile' else 2,
            contactFrame=contact,endFrame=68 if key=='InkProjectile' else 104,
            firstEffectFrame=10 if key=='InkProjectile' else 2,launchEffectFrame=10 if key=='InkProjectile' else 2,
            contactEffectFrame=contact,impactIndex=0,width=width,opacity=1,
            sourceOffset=dict(x=.35,y=.72),targetBodyOffset=dict(x=0,y=.55),arcHeight=0)
        document['MonoBehaviour']['effects']=[binding]
        write_yaml(path,document,unity=True)
        report['clips'].append(dict(key=key,frames=len(refs),sourceFrames=count,pages=pages,contactFrame=contact,width=width))
        print('Moyuan_'+key,count,'frames',pages,'pages',flush=True)

    normal=yaml.safe_load('\n'.join((RES/'Moyuan_NormalAttack.asset').read_text(encoding='utf-8').splitlines()[3:]))['MonoBehaviour']
    normal={k:v for k,v in normal.items() if not k.startswith('m_')}
    normal.update(sequenceId='Moyuan_PowerStrike',action=3)
    power_path=RES/'Moyuan_PowerStrike.asset'
    if not power_path.exists() or '技能1动作层' not in power_path.read_text(encoding='utf-8'):
        write_asset(power_path,'Moyuan_PowerStrike',packing.SEQUENCE,normal)
    catalog=ROOT/'Assets/_Project/Resources/BattleAnimationCatalog.asset'
    data=yaml.safe_load('\n'.join(catalog.read_text(encoding='utf-8-sig').splitlines()[3:]))
    animations=[]
    for key,action,skills in [('Idle',0,[]),('Hit',5,[]),('Death',6,[]),('NormalAttack',2,[]),
        ('PowerStrike',3,['moyuan_power_strike','强力一击·墨渊']),('HeavyStrike',3,['moyuan_heavy_strike','重击·墨渊'])]:
        animations.append(dict(id='Moyuan_'+key,action=action,resource='BattleAnimations/Characters/Moyuan/Moyuan_'+key,skillKeys=skills,archived=0))
    entries=data['MonoBehaviour']['entries']
    entries[:]=[entry for entry in entries if entry['key']!='Npc_8']
    entries.insert(6,dict(key='Npc_8',keys=['Npc_8','8','400004','moyuan','墨渊'],sourceFacingRight=1,
        referenceBodyHeight=3,visualScale=1,battleScale=1,offset=dict(x=0,y=0),animations=animations))
    write_yaml(catalog,data,unity=True)

    # The presentation sequence follows the same 960x1024 / 840px body / 24fps
    # convention used by all eight existing character previews.
    pictures=[]
    ui_ratio=840/body_height
    for index,count,picture in decode('待机'):
        resized=picture.resize((round(picture.width*ui_ratio),round(picture.height*ui_ratio)),Image.Resampling.LANCZOS)
        canvas=Image.new('RGBA',(960,1024))
        canvas.paste(resized,(round(480-pivot[0]*ui_ratio),round(960-pivot[1]*ui_ratio)))
        pictures.append(canvas)
    refs,pages=packing.pack('MoyuanPortrait',pictures,[(480,960)]*len(pictures))
    ui=ROOT/'Assets/_Project/Resources/UI/RolePortraitAnimations/Npc_1_Male.asset'
    write_asset(ui,'Npc_1_Male',packing.script_meta(packing.PORTRAIT_SCRIPT),dict(frames=refs,duration=len(pictures)/24))
    preview=ROOT/'Assets/_Project/Resources/UI/RolePortraitPreviews/Npc_1_Male.png'
    pictures[0].save(preview)
    report['portrait']=dict(frames=len(refs),pages=pages,canvas=[960,1024],bodyHeight=840,pivot=[480,64])
    for i in (0,26,53,80,106):
        pictures[i].resize((480,512)).save(OUT/('portrait-'+str(i)+'.png'))
    for p in sorted(ART.rglob('*')):
        if p.is_file(): report['assets'].append(p.relative_to(ROOT).as_posix())
    report['assets'] += [p.relative_to(ROOT).as_posix() for p in sorted(RES.glob('*')) if p.is_file()]
    report['assets'] += [ui.relative_to(ROOT).as_posix(),ui.relative_to(ROOT).as_posix()+'.meta',preview.relative_to(ROOT).as_posix(),preview.relative_to(ROOT).as_posix()+'.meta',catalog.relative_to(ROOT).as_posix()]
    report['sources']=[dict(name=p.name,sha256=hashlib.sha256(p.read_bytes()).hexdigest(),hasAudioHandler=b'soun' in p.read_bytes()) for p in OUT.glob('*.mp4')]
    (OUT/'import-report.json').write_text(json.dumps(report,ensure_ascii=False,indent=2),encoding='utf-8')
    from correct_protagonist_presentation import main as correct_presentation
    correct_presentation()
    if (ROOT/'outputs/moyuan-skill1-20261210/技能1动作层.mp4').is_file():
        from import_moyuan_skill1 import main as import_skill1
        import_skill1()
        skill_report=json.loads((ROOT/'outputs/moyuan-skill1-20261210/import-report.json').read_text(encoding='utf-8'))
        report['assets']=sorted(set(report['assets']) | set(skill_report['assets']))
        report['skill1']=skill_report
        (ROOT/'outputs/moyuan-import-20261209/import-report.json').write_text(json.dumps(report,ensure_ascii=False,indent=2),encoding='utf-8')
    print('Moyuan import complete',flush=True)


if __name__=='__main__':
    main()
