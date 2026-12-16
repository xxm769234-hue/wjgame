import argparse
import hashlib
import json
from pathlib import Path
import shutil
import uuid

ROOT = Path(__file__).resolve().parents[2]
LABEL = '20261209-PC-RewardContracts'
BASELINE = ROOT / 'Builds/PC/20261209-PC-RoleEquipmentPolish'
STAGE = ROOT / 'Builds/PC/20261202-PC-Server/Staging'


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument('--label', default=LABEL)
    parser.add_argument('--baseline', default=BASELINE.name)
    args = parser.parse_args()
    for value in (args.label, args.baseline):
        if Path(value).name != value or value in ('.', '..'):
            raise SystemExit('Release labels must be single folder names')
    baseline = ROOT / 'Builds/PC' / args.baseline
    release = ROOT / 'Builds/PC' / args.label
    if release == baseline:
        raise SystemExit('New release must differ from baseline')
    checks = release / 'Checks'
    checks.mkdir(parents=True, exist_ok=True)
    old = {row['path']: row['sha256'] for row in json.loads((baseline / 'source-snapshot.json').read_text(encoding='utf-8'))}
    records = [{'path': source.relative_to(ROOT).as_posix(), 'sha256': hashlib.sha256(source.read_bytes()).hexdigest()}
               for source in sorted((ROOT / 'Assets').rglob('*.cs'))]
    changed = [row['path'] for row in records if old.get(row['path']) != row['sha256']]
    polish = args.label == '20261209-PC-SummonRewardPolish'
    stage_preview = polish or args.label in ('20261209-PC-StageRewardPreview', '20261209-PC-RewardLayout', '20261209-PC-RewardLayoutPaper', '20261209-PC-RewardProbabilityCorner', '20261209-PC-RewardTaskMoyuan')
    resources = ['Assets/_Project/Resources/UI/EquipmentAssetIcons.asset']
    if polish:
        resources += ['Assets/_Project/Resources/Audio/UI/ButtonClickPanel.wav']
        for name in ('ValidateSummonSkip.cs', 'ValidateButtonAudio.cs', 'ValidateButtonAudioRouting.cs'):
            shutil.copy2(ROOT / 'Tools/pc' / name, STAGE / 'Assets/Editor' / name)
    if stage_preview:
        resources += ['Assets/_Imported/weijun-game-project/link.xml', 'Assets/_Project/Resources/CharacterAppearanceCatalog.asset',
                      'Assets/_Project/Art/UI/角色/头像/男主.png']
    if args.label == '20261209-PC-RewardTaskMoyuan':
        resources += ['Assets/_Project/Resources/UI/SummonBook/MoyuanFragmentIcons.png']
        shutil.copy2(ROOT / 'Tools/content/ValidateTaskPanelInteraction.cs', STAGE / 'Assets/Editor/ValidateTaskPanelInteraction.cs')
        shutil.copy2(ROOT / 'Tools/pc/ValidateRolePortraitPlacement.cs', STAGE / 'Assets/Editor/ValidateRolePortraitPlacement.cs')
    for relative in changed + resources:
        source = ROOT / relative
        metadata = Path(str(source) + '.meta')
        if not metadata.exists():
            metadata.write_text('fileFormatVersion: 2\nguid: ' + uuid.uuid4().hex + '\n', encoding='utf-8')
        target = STAGE / relative
        target.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(source, target)
        shutil.copy2(metadata, Path(str(target) + '.meta'))
    for name in ('ValidateRewardContracts.cs', 'ValidateStageRewardPreview.cs', 'ValidateSummonPity.cs', 'WindowsServerBuild.cs'):
        source = ROOT / 'Tools/pc' / name
        if source.exists():
            shutil.copy2(source, STAGE / 'Assets/Editor' / name)
    shutil.copy2(ROOT / 'Tools/pc/WindowsReleaseProbe.cs', STAGE / 'Assets/_Project/Scripts/WindowsReleaseProbe.cs')
    profile = json.loads((baseline / 'release-profile.json').read_text(encoding='utf-8'))
    profile['outputDirectory'] = str(release / 'Player')
    profile['rewardContractChecks'] = True
    profile['stageRewardPreviewChecks'] = stage_preview
    profile['sourceBaseline'] = baseline.name
    if polish:
        profile['summonRewardPolishChecks'] = True
        profile['panelClickGainDb'] = -4.5
    for target in (release / 'release-profile.json', STAGE / 'ProjectSettings/WindowsRelease.json'):
        target.write_text(json.dumps(profile, indent=2), encoding='utf-8')
    (release / 'source-snapshot.json').write_text(json.dumps(records, indent=2), encoding='utf-8')
    shutil.copy2(baseline / 'audio-polish.json', release / 'audio-polish.json')
    reports = []
    rerun = {'runtime-check.json', 'reward-contract-check.json', 'stage-reward-preview-check.json', 'validation-provenance.json'}
    if polish:
        rerun.update({'summon-skip-check.json', 'button-audio-check.json', 'button-audio-routing.json', 'panel-button-audio-signal.json'})
    for source in (baseline / 'Checks').iterdir():
        if source.suffix not in ('.json', '.log') or source.name in rerun:
            continue
        shutil.copy2(source, checks / source.name)
        reports.append({'name': source.name, 'source': source.relative_to(ROOT).as_posix(), 'reused': True})
    if polish:
        shutil.copy2(ROOT / 'outputs/panel-button-audio/audio-match.json', checks / 'panel-button-audio-signal.json')
    (checks / 'validation-provenance.json').write_text(json.dumps({'baseline': baseline.relative_to(ROOT).as_posix(),
        'changedRuntimeSources': changed, 'reports': reports,
        'reason': ('Summon skip art, reward headings/subtitles, generic stage footer and panel-click EQ/envelope changed. Rerun reward preview/contracts, real skip films, button audio/routing, signal measurements and packaged startup. Other inherited checks are explicitly marked reused.' if polish else 'Contract 75-78 client presentation; offline DTO, exact probabilities, asset bindings, deduplication, and responsive panel checks, request recovery checks and packaged startup rerun. Server deployment is independent.')}, indent=2), encoding='utf-8')
    print('Prepared', args.label, 'scripts', len(changed))


if __name__ == '__main__':
    main()
