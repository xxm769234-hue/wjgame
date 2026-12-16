import json
import sys
from pathlib import Path

import numpy as np
import yaml
from PIL import Image

from import_minor_enemies import ROOT, write_yaml


BASE=ROOT/'Assets/_Project/Resources/BattleAnimations/Enemies/Bosses'


def read(path):
    return yaml.safe_load('\n'.join(path.read_text(encoding='utf-8').splitlines()[3:]))


def edit_sequence(key, changes, binding):
    path=BASE/key.split('_')[0]/(key+'.asset')
    data=read(path)
    data['MonoBehaviour'].update(changes)
    data['MonoBehaviour']['effects'][0].update(binding)
    write_yaml(path,data,unity=True)


def main():
    edit_sequence('BossStaffMage_Normal',dict(impactFrames=[36]),dict(placement=1,startFrame=6,launchFrame=12,
        contactFrame=36,endFrame=54,firstEffectFrame=6,launchEffectFrame=10,contactEffectFrame=34,width=7.2,
        sourceOffset=dict(x=-.52,y=.75),targetBodyOffset=dict(x=0,y=0),targetGrounded=0))
    path=BASE/'BossStaffMage/BossStaffMage_Normal_Effect_Binding.asset'
    data=read(path);body=data['MonoBehaviour']
    sequence=read(BASE/'BossStaffMage/BossStaffMage_Normal_Effect.asset')['MonoBehaviour']
    metadata={}
    for meta in (ROOT/'Assets/_Project/Art/AnimationLibrary/BossPortrait20261204/BossStaffMage_Normal_Effect').glob('*.png.meta'):
        item=yaml.safe_load(meta.read_text())
        metadata[item['guid']]=(meta,item)
    anchors=[]
    for index,reference in enumerate(sequence['frames']):
        meta,item=metadata[reference['guid']]
        importer=item['TextureImporter']
        sprite=next(sprite for sprite in importer['spriteSheet']['sprites'] if sprite['internalID']==reference['fileID'])
        rect=sprite['rect'];pivot=sprite['pivot'];ppu=importer['spritePixelsToUnits']
        with Image.open(str(meta)[:-5]) as atlas:
            pixels=np.array(atlas.crop((rect['x'],atlas.height-rect['y']-rect['height'],rect['x']+rect['width'],atlas.height-rect['y'])))
        weight=pixels[:,:,3].astype(float)*(pixels[:,:,:3].min(axis=2)/255)**3
        if index<=32 and weight.sum()>1:
            grid_y,grid_x=np.indices(weight.shape)
            center_x=float((grid_x*weight).sum()/weight.sum())
            center_y=float((grid_y*weight).sum()/weight.sum())
            anchor=dict(x=(center_x-pivot['x']*rect['width'])/ppu,y=((1-pivot['y'])*rect['height']-center_y)/ppu)
        else:
            anchor=dict(x=0,y=body['referenceHeight']/2)
        anchors.append(anchor)
    body['frameAnchors']=anchors
    write_yaml(path,data,unity=True)
    edit_sequence('BossWhale_StarPressure',dict(action=2,targetsAllEnemies=0,playbackDuration=1.9),
        dict(placement=2,useFullFormation=0,width=4.8,targetBodyOffset=dict(x=0,y=0),targetGrounded=1))
    path=BASE/'BossWhale/BossWhale_StarPressure_Effect_Binding.asset'
    data=read(path);body=data['MonoBehaviour']
    body['frameAnchors']=[dict(x=0,y=0) for _ in body['frameAnchors']]
    write_yaml(path,data,unity=True)
    edit_sequence('BossWhale_AtomicBreath',dict(action=3,targetsAllEnemies=1,playbackDuration=2.6),
        dict(placement=7,useFullFormation=1,beamFromCaster=1,width=.85,sourceOffset=dict(x=-.20,y=.53),
            startFrame=12,firstEffectFrame=12,endFrame=49,targetBodyOffset=dict(x=0,y=0)))
    path=BASE/'BossWhale/BossWhale_AtomicBreath_Effect_Binding.asset'
    data=read(path);body=data['MonoBehaviour']
    if not body.get('beamTips'):
        raise ValueError('Measured whale beam anchors are required; run audit_whale_beam.py --patch and apply the patch first')
    path=ROOT/'Assets/_Project/Resources/BattleAnimationCatalog.asset'
    data=read(path)
    for entry in data['MonoBehaviour']['entries']:
        if entry['key'] in ('BossStaffMage','BossWhale','BossDragon'):
            entry['battleScale']=2
    whale=next(entry for entry in data['MonoBehaviour']['entries'] if entry['key']=='BossWhale')
    for clip in whale['animations']:
        if clip['id']=='BossWhale_AtomicBreath':
            clip['action']=3
            clip['skillKeys']=['rift_whale_song','裂隙·鲸歌','whale_atomic_breath','原子吐息']
        elif clip['id']=='BossWhale_StarPressure':
            clip['action']=2
            clip['skillKeys']=['whale_star_pressure','星渊重压']
    write_yaml(path,data,unity=True)
    print('Refined staff projectile and swapped paired whale actions/effects')


if __name__=='__main__':main()
