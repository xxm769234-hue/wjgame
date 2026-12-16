import hashlib
import json
import shutil
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
BASE = ROOT / 'Builds/PC/20261214-PC-OnboardingStability'
RELEASE = ROOT / 'Builds/PC/20261214-PC-OnboardingFlowComplete'
STAGE = ROOT / 'Builds/PC/20261202-PC-Server/Staging'


def main():
    checks = RELEASE / 'Checks'
    checks.mkdir(parents=True, exist_ok=True)
    previous = {row['path']: row['sha256'] for row in json.loads((BASE / 'source-snapshot.json').read_text(encoding='utf8'))}
    current = [dict(path=path.relative_to(ROOT).as_posix(), sha256=hashlib.sha256(path.read_bytes()).hexdigest())
               for path in sorted((ROOT / 'Assets').rglob('*.cs'))]
    changed = [row['path'] for row in current if previous.get(row['path']) != row['sha256']]
    expected = json.loads((ROOT / 'outputs/onboarding-flow-complete-20261214/changed-sources.json').read_text(encoding='utf8'))
    assert set(changed) == set(expected), changed
    for relative in changed:
        shutil.copy2(ROOT / relative, STAGE / relative)
        shutil.copy2(ROOT / (relative + '.meta'), STAGE / (relative + '.meta'))
    for name in ('ValidateRolePortraitPlacement.cs', 'ValidateGuideTargetAccess.cs', 'ValidateOnboardingFlow.cs', 'ValidateOnboardingFeatureFlow.cs', 'ValidatePublishedOnboarding.cs', 'ValidateRoleEquipment.cs', 'ValidateSupplyGuide.cs', 'ValidateOnboardingBattle.cs', 'ValidateBattleGuidePolish.cs', 'ValidateLandPanelLayout.cs', 'WindowsServerBuild.cs'):
        shutil.copy2(ROOT / 'Tools/pc' / name, STAGE / 'Assets/Editor' / name)
    shutil.copy2(ROOT / 'Tools/pc/WindowsReleaseProbe.cs', STAGE / 'Assets/_Project/Scripts/WindowsReleaseProbe.cs')
    (RELEASE / 'source-snapshot.json').write_text(json.dumps(current, indent=2), encoding='utf8')
    profile = json.loads((BASE / 'release-profile.json').read_text(encoding='utf8'))
    profile.update(outputDirectory=str(RELEASE / 'Player'), sourceBaseline=BASE.name, onboardingStabilityChecks=True, onboardingFeatureFlowChecks=True)
    for path in (RELEASE / 'release-profile.json', STAGE / 'ProjectSettings/WindowsRelease.json'):
        path.write_text(json.dumps(profile, indent=2), encoding='utf8')
    reports = []
    rerun = {'runtime-check.json','role-portrait-placement-check.json','guide-target-access-check.json','onboarding-flow-check.json',
             'role-equipment-check.json','land-panel-layout-check.json','supply-guide-check.json','onboarding-battle-check.json','battle-guide-polish-check.json','validation-provenance.json','build.log','player.log'}
    for source in (BASE / 'Checks').iterdir():
        if source.suffix not in ('.json', '.log') or source.name in rerun:
            continue
        shutil.copy2(source, checks / source.name)
        reports.append(dict(name=source.name, source=source.relative_to(ROOT).as_posix(), reused=True))
    shutil.copy2(BASE / 'audio-polish.json', RELEASE / 'audio-polish.json')
    provenance = dict(baseline=BASE.relative_to(ROOT).as_posix(), changedRuntimeSources=changed, reports=reports,
        reason='Follow open supply panels, route action introductions, reject same-version step regressions, suppress battle overlays, remove disabled supply control, and teach purification/gold/diamond unlocks with actual costs. Rerun connected construction/supply/settlement/expansion pointer paths, snapshot ordering, portrait placement, battle and panel layout. Other unaffected reports retain their baseline provenance.')
    (checks / 'validation-provenance.json').write_text(json.dumps(provenance, indent=2), encoding='utf8')
    print('Prepared', RELEASE.name, changed)


if __name__ == '__main__':
    main()
