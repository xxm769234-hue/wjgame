import hashlib
import json
import shutil
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
BASE = ROOT / 'Builds/PC/20261214-PC-OnboardingFlowComplete'
RELEASE = ROOT / 'Builds/PC/20261214-PC-OnboardingPacing'
STAGE = ROOT / 'Builds/PC/20261202-PC-Server/Staging'
AUDIT = ROOT / 'outputs/onboarding-pacing-20261214'
RERUN = {'guide-target-access-check.json', 'onboarding-flow-check.json', 'onboarding-pacing-check.json',
         'supply-guide-check.json', 'onboarding-battle-check.json', 'battle-guide-polish-check.json',
         'runtime-check.json', 'validation-provenance.json', 'build.log', 'player.log'}


def main():
    checks = RELEASE / 'Checks'
    checks.mkdir(parents=True, exist_ok=True)
    previous = {row['path']: row['sha256'] for row in json.loads((BASE / 'source-snapshot.json').read_text(encoding='utf8'))}
    current = [dict(path=p.relative_to(ROOT).as_posix(), sha256=hashlib.sha256(p.read_bytes()).hexdigest())
               for p in sorted((ROOT / 'Assets').rglob('*.cs'))]
    changed = [row['path'] for row in current if previous.get(row['path']) != row['sha256']]
    assert set(changed) == set(json.loads((AUDIT / 'changed-sources.json').read_text(encoding='utf8'))), changed
    manifest = []
    for relative in changed:
        shutil.copy2(ROOT / relative, STAGE / relative)
        shutil.copy2(ROOT / (relative + '.meta'), STAGE / (relative + '.meta'))
        manifest.append(dict(path=relative, beforeSha256=previous[relative],
                             afterSha256=hashlib.sha256((ROOT / relative).read_bytes()).hexdigest()))
    (AUDIT / 'change-manifest.json').write_text(json.dumps(manifest, indent=2), encoding='utf8')
    for name in ('ValidateGuideTargetAccess.cs', 'ValidateOnboardingFlow.cs', 'ValidateOnboardingFeatureFlow.cs',
                 'ValidatePublishedOnboarding.cs', 'ValidateOnboardingPacing.cs', 'ValidateSupplyGuide.cs',
                 'ValidateOnboardingBattle.cs', 'ValidateBattleGuidePolish.cs', 'WindowsServerBuild.cs'):
        shutil.copy2(ROOT / 'Tools/pc' / name, STAGE / 'Assets/Editor' / name)
    (RELEASE / 'source-snapshot.json').write_text(json.dumps(current, indent=2), encoding='utf8')
    profile = json.loads((BASE / 'release-profile.json').read_text(encoding='utf8'))
    profile.update(outputDirectory=str(RELEASE / 'Player'), sourceBaseline=BASE.name, onboardingPacingChecks=True)
    for path in (RELEASE / 'release-profile.json', STAGE / 'ProjectSettings/WindowsRelease.json'):
        path.write_text(json.dumps(profile, indent=2), encoding='utf8')
    reports = []
    for path in (BASE / 'Checks').iterdir():
        if path.suffix not in ('.json', '.log') or path.name in RERUN: continue
        shutil.copy2(path, checks / path.name)
        reports.append(dict(name=path.name, source=path.relative_to(ROOT).as_posix(), reused=True))
    shutil.copy2(BASE / 'audio-polish.json', RELEASE / 'audio-polish.json')
    (checks / 'validation-provenance.json').write_text(json.dumps(dict(
        baseline=BASE.relative_to(ROOT).as_posix(), changedRuntimeSources=changed, reports=reports,
        reason='Rerun onboarding pointer flow, supply, query scheduling and business safety checks. Unchanged visual/audio reports retain baseline provenance.'), indent=2), encoding='utf8')
    print('Prepared', RELEASE.name, 'with', len(changed), 'changed runtime sources')


if __name__ == '__main__':
    main()
