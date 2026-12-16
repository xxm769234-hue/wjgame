"""Import the newly supplied skill 1 without replacing existing portraits or attacks.

Usage: python Tools/Animation/import_moyuan_skill1.py [path/to/男主(1).zip]
The two source videos may also be placed in outputs/moyuan-skill1-20261210.
"""
import copy
import hashlib
import json
import sys
import zipfile
from pathlib import Path

import numpy as np
from PIL import Image
import yaml

import import_moyuan as base
import import_boss_portraits as packing
from import_minor_enemies import ROOT, write_asset, write_yaml, asset_reference

OUT = ROOT / 'outputs/moyuan-skill1-20261210'
ART = ROOT / 'Assets/_Project/Art/AnimationLibrary/MoyuanSkill1_20261210'
RES = ROOT / 'Assets/_Project/Resources/BattleAnimations/Characters/Moyuan'
SOURCE_NAMES = ('技能1动作层', '技能1特效层')
WIDTH = 6.4


def document(path):
    return yaml.safe_load('\n'.join(path.read_text(encoding='utf-8-sig').splitlines()[3:]))


def extract(archive):
    # Read only the two expected files; never extract arbitrary archive paths.
    with zipfile.ZipFile(archive) as source:
        for label in SOURCE_NAMES:
            candidates = []
            for info in source.infolist():
                name = info.filename
                if not info.flag_bits & 0x800:
                    try:
                        name = name.encode('cp437').decode('gbk')
                    except (UnicodeError, LookupError):
                        pass
                if name.replace('\\', '/').split('/')[-1] == label + '.mp4':
                    candidates.append(info)
            assert len(candidates) == 1, (label, len(candidates))
            (OUT / (label + '.mp4')).write_bytes(source.read(candidates[0]))


def main(archive=None):
    OUT.mkdir(parents=True, exist_ok=True)
    if archive:
        extract(archive)
    for label in SOURCE_NAMES:
        assert (OUT / (label + '.mp4')).is_file(), 'Missing supplied video: ' + label
    base.OUT = OUT
    packing.ART = ART
    old_path = RES / 'Moyuan_PowerStrike.asset'
    previous = document(old_path)
    old_guid = Path(str(old_path) + '.meta').read_bytes()
    # Match the original combat idle's body height and feet, not each action's
    # changing silhouette. This avoids size pumping when the coat/arms move.
    pivot, ratio = (563, 1052), 420 / 830
    pictures, pivots, contacts = [], [], []
    for index, count, picture in base.decode(SOURCE_NAMES[0]):
        body = base.geometry(picture)
        foot = body[1] + body[3] if body else pivot[1]
        resized = picture.resize((round(picture.width * ratio), round(picture.height * ratio)), Image.Resampling.LANCZOS)
        box = resized.getbbox() or (0, 0, 1, 1)
        pictures.append(resized.crop(box))
        pivots.append((pivot[0] * ratio - box[0], foot * ratio - box[1]))
        contacts.append(dict(frame=index, left=dict(x=-.25, y=0), right=dict(x=.25, y=0)))
    assert count == len(pictures) == 120
    actor_refs, actor_pages = packing.pack('Moyuan_PowerStrike', pictures, pivots, 140)
    del pictures, pivots

    pictures, pivots, anchors, widths, heights = [], [], [], [], []
    impact_anchor = None
    for index, count, picture in base.decode(SOURCE_NAMES[1]):
        resized = picture.resize((1072, 608), Image.Resampling.LANCZOS)
        box = resized.getbbox() or (0, 0, 1, 1)
        pictures.append(resized.crop(box))
        pivots.append((536 - box[0], 304 - box[1]))
        a = np.asarray(resized)[:, :, 3].astype(float)
        yy, xx = np.indices(a.shape)
        total = np.sum(a)
        center = (float(np.sum(xx * a) / total), float(np.sum(yy * a) / total)) if total else (536, 304)
        if index == 72:
            impact_anchor = center
        # Keep the burst fixed after contact: its authored downward dispersion
        # should not be cancelled by a centroid that follows falling particles.
        x, y = impact_anchor if impact_anchor is not None else center
        anchors.append(dict(x=(x - 536) / 100, y=(304 - y) / 100))
        widths.append(box[2] - box[0]); heights.append(box[3] - box[1])
    assert count == len(pictures) == 120
    effect_refs, effect_pages = packing.pack('Moyuan_InkBlades', pictures, pivots)
    frames_path = RES / 'Moyuan_InkBlades_Frames.asset'
    write_asset(frames_path, 'Moyuan_InkBlades_Frames', packing.SEQUENCE,
        dict(sequenceId='Moyuan_InkBlades', sourceFolder='男主(1).zip/男主/技能1特效层.mp4',
             action=7, frameRate=24, playbackDuration=5, frames=effect_refs, loop=0))
    effect_path = RES / 'Moyuan_InkBlades.asset'
    write_asset(effect_path, 'Moyuan_InkBlades', '4a8092a433058a04a8391eccf58aae8e',
        dict(sequence=asset_reference(frames_path), frameAnchors=anchors,
             referenceWidth=max(widths) / 100, referenceHeight=max(heights) / 100,
             projectileForward=dict(x=1, y=0)))
    shared = document(ROOT / 'Assets/_Project/Resources/BattleAnimations/Characters/Cangqi/Cangqi_NormalAttack_01/Cangqi_NormalAttack_01.asset')['MonoBehaviour']
    audio = copy.deepcopy(shared['audioCues'])
    audio[0].update(startFrame=0, endFrame=120, preservePitch=1)
    fields = dict(sequenceId='Moyuan_PowerStrike', sourceFolder='男主(1).zip/男主/技能1动作层.mp4',
        action=3, frameRate=24, playbackDuration=2.5, loop=0, targetsEnemy=1, frames=actor_refs,
        restartTargetHitOnImpact=0, footContacts=contacts, lockGroundContact=1, impactFrames=[72],
        impactFeedback=[dict(fileID=11400000, guid='e1926749406b5c3382b74beaf592f9c9', type=2)],
        audioCues=audio, audioCuesIncludeImpacts=1, audioMasterGain=shared.get('audioMasterGain', 1), audioReferenceDuration=0,
        effects=[dict(effect=asset_reference(effect_path), placement=1, startFrame=38, launchFrame=48,
            contactFrame=72, endFrame=120, firstEffectFrame=38, launchEffectFrame=48,
            contactEffectFrame=72, impactIndex=0, width=WIDTH, opacity=1,
            sourceOffset=dict(x=.35, y=.72), targetBodyOffset=dict(x=0, y=0), arcHeight=0)])
    # Keep the existing asset identity and catalog/server mappings intact.
    previous['MonoBehaviour'] = {k:v for k,v in previous['MonoBehaviour'].items() if k.startswith('m_')}
    previous['MonoBehaviour'].update(fields)
    write_yaml(old_path, previous, unity=True)
    assert Path(str(old_path) + '.meta').read_bytes() == old_guid
    assets = {p.relative_to(ROOT).as_posix() for p in ART.rglob('*') if p.is_file()}
    assets.add(ART.relative_to(ROOT).as_posix() + '.meta')
    for path in (old_path, frames_path, effect_path):
        assets.update([path.relative_to(ROOT).as_posix(), path.relative_to(ROOT).as_posix() + '.meta'])
    report = dict(passed=True, sourceArchive='男主(1).zip', sourceFps=24, actorFrames=120,
        effectFrames=120, actorAtlasPages=actor_pages, effectAtlasPages=effect_pages,
        referenceBodyHeight=3, bodyPixels=420, combatDuration=2.5, startFrame=38, launchFrame=48,
        impactFrame=72, effectWidth=WIDTH, endFrame=120, sharedAudioGuid=audio[0]['clip']['guid'],
        sharedAudioMasterGain=fields['audioMasterGain'], sourceVideoAudioImported=False,
        standaloneTextureFormat='BC7', textureMaxSize=2048, allSourceFramesPreserved=True,
        sources=[dict(name=label+'.mp4', sha256=hashlib.sha256((OUT/(label+'.mp4')).read_bytes()).hexdigest()) for label in SOURCE_NAMES],
        assets=sorted(assets))
    (OUT / 'import-report.json').write_text(json.dumps(report, ensure_ascii=False, indent=2), encoding='utf-8')
    print(json.dumps({k:v for k,v in report.items() if k not in ('assets','sources')}, ensure_ascii=False), flush=True)


if __name__ == '__main__':
    main(sys.argv[1] if len(sys.argv) > 1 else None)
