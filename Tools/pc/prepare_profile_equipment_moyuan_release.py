import json
from pathlib import Path
import shutil
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[2]
LABEL = '20261209-PC-ProfileEquipmentMoyuan'
BASELINE = '20261209-PC-SummonRewardPolish'
STAGE = ROOT / 'Builds/PC/20261202-PC-Server/Staging'


def main():
    subprocess.run([sys.executable, str(ROOT/'Tools/pc/prepare_reward_contract_release.py'), '--label', LABEL, '--baseline', BASELINE], check=True)
    release = ROOT/'Builds/PC'/LABEL
    report = json.loads((ROOT/'outputs/moyuan-import-20261209/import-report.json').read_text(encoding='utf-8'))
    paths = set(report['assets']) | {'Assets/_Project/Art/AnimationLibrary/Moyuan20261209.meta',
        'Assets/_Project/Resources/BattleAnimations/Characters/Moyuan.meta', 'Assets/_Project/Resources/BattleAnimationCatalog.asset.meta'}
    for character in ('xiazhi',):
        more = json.loads((ROOT/f'outputs/{character}-import-20261209/import-report.json').read_text(encoding='utf8'))
        paths.update(more['assets'])
        paths.update({'Assets/_Project/Art/AnimationLibrary/Xiazhi20261209.meta','Assets/_Project/Resources/BattleAnimations/Characters/Xiazhi.meta'})
    paths.update(json.loads((ROOT/'outputs/background-compression-report.json').read_text(encoding='utf8'))['assets'])
    audio = ROOT/'outputs/audio-separation/protagonist-audio-check.json'
    if audio.exists(): paths.update(json.loads(audio.read_text(encoding='utf8'))['assets'])
    for relative in sorted(paths):
        destination = STAGE/relative
        destination.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(ROOT/relative, destination)
    for name in ('ValidateProfileEquipmentMoyuan.cs', 'ValidateSelectedUiMerge.cs', 'ValidateRoleEquipment.cs', 'ValidateRolePortraitPlacement.cs', 'WindowsServerBuild.cs', 'ValidateBattleSpeed.cs', 'ValidatePcBackgrounds.cs', 'ValidateBattleAudio.cs', 'ValidateProtagonistAnimations.cs'):
        if not (ROOT/'Tools/pc'/name).exists(): continue
        shutil.copy2(ROOT/'Tools/pc'/name, STAGE/'Assets/Editor'/name)
    profile = json.loads((release/'release-profile.json').read_text())
    profile.update(profileEquipmentMoyuanChecks=True, stageRewardPreviewChecks=True)
    for p in (release/'release-profile.json', STAGE/'ProjectSettings/WindowsRelease.json'):
        p.write_text(json.dumps(profile,indent=2),encoding='utf-8')
    provenance = json.loads((release/'Checks/validation-provenance.json').read_text())
    rerun = {'profile-equipment-moyuan-check.json','role-equipment-check.json','role-portrait-placement-check.json','runtime-check.json','battle-speed-check.json','background-check.json','battle-audio-runtime.json','protagonist-animation-check.json','protagonist-audio-check.json'}
    provenance['reports'] = [row for row in provenance['reports'] if row['name'] not in rerun]
    provenance['reason'] = 'Profile experience and hidden metadata, peer panel sizes, equipment arc/carousel, and Moyuan/Xiazhi animation and original-audio imports; full-resolution BC7 background compression. Rerun layout/interaction, role-equipment/portrait, actual combat animation, and packaged startup; unrelated checks reused.'
    provenance['changedAssets'] = sorted(paths)
    (release/'Checks/validation-provenance.json').write_text(json.dumps(provenance,indent=2),encoding='utf-8')
    shutil.copy2(ROOT/'outputs/moyuan-import-20261209/import-report.json', release/'Checks/moyuan-import-report.json')
    for character in ('xiazhi',): shutil.copy2(ROOT/f'outputs/{character}-import-20261209/import-report.json',release/f'Checks/{character}-import-report.json')
    shutil.copy2(ROOT/'outputs/background-compression-report.json',release/'Checks/background-compression-report.json')
    if audio.exists(): shutil.copy2(audio,release/'Checks/protagonist-audio-check.json')
    print('Prepared', LABEL, len(paths), 'animation and background assets')


if __name__ == '__main__':
    main()
