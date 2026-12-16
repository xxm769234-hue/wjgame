import hashlib
import json
import shutil
import uuid
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
BASE = ROOT / 'Builds/PC/20261215-PC-SettlementGuidePolish'
RELEASE = ROOT / 'Builds/PC/20261215-PC-OnboardingV198'
STAGE = ROOT / 'Builds/PC/20261202-PC-Server/Staging'
BACKUP = Path('D:/ShuYuMengXing/Backups/20261215-Before-OnboardingV198')
RERUN = {'guide-target-access-check.json', 'onboarding-flow-check.json', 'onboarding-pacing-check.json',
         'supply-guide-check.json', 'onboarding-battle-check.json', 'battle-guide-polish-check.json',
         'settlement-guide-polish-check.json', 'reward-contract-check.json', 'runtime-check.json',
         'guide-target-access.log', 'supply-guide.log', 'onboarding-battle.log', 'settlement-guide-polish.log',
         'reward-contract.log', 'build.log', 'player.log', 'validation-provenance.json'}


def main():
    backup = json.loads((BACKUP / 'backup-manifest.json').read_text(encoding='utf8'))
    assert backup['verified'] and len(backup['files']) > 26000 and backup['sourceBytes'] > 6000000000
    checks = RELEASE / 'Checks'
    checks.mkdir(parents=True, exist_ok=True)
    previous = {row['path']: row['sha256'] for row in json.loads((BASE / 'source-snapshot.json').read_text(encoding='utf8'))}
    current = [dict(path=path.relative_to(ROOT).as_posix(), sha256=hashlib.sha256(path.read_bytes()).hexdigest())
               for path in sorted((ROOT / 'Assets').rglob('*.cs'))]
    changed = [row for row in current if previous.get(row['path']) != row['sha256']]
    for row in changed:
        source = ROOT / row['path']
        meta = Path(str(source) + '.meta')
        if not meta.exists():
            meta.write_text('fileFormatVersion: 2\nguid: ' + uuid.uuid4().hex + '\n', encoding='utf8')
        for path in (source, meta):
            destination = STAGE / path.relative_to(ROOT)
            destination.parent.mkdir(parents=True, exist_ok=True)
            shutil.copy2(path, destination)
    (RELEASE / 'source-snapshot.json').write_text(json.dumps(current, indent=2), encoding='utf8')
    (RELEASE / 'change-manifest.json').write_text(json.dumps(changed, indent=2), encoding='utf8')
    profile = json.loads((BASE / 'release-profile.json').read_text(encoding='utf8'))
    profile.update(outputDirectory=str(RELEASE / 'Player'), sourceBaseline=BASE.name, onboardingV198Checks=True)
    for path in (RELEASE / 'release-profile.json', STAGE / 'ProjectSettings/WindowsRelease.json'):
        path.write_text(json.dumps(profile, indent=2), encoding='utf8')
    for path in (ROOT / 'Tools/pc').glob('*.cs'):
        if path.name.startswith('Validate') or path.name == 'WindowsServerBuild.cs':
            shutil.copy2(path, STAGE / 'Assets/Editor' / path.name)
    reports = []
    for source in (BASE / 'Checks').iterdir():
        if source.suffix not in ('.json', '.log') or source.name in RERUN:
            continue
        destination = checks / source.name
        if not destination.exists():
            shutil.copy2(source, destination)
        if destination.read_bytes() == source.read_bytes():
            reports.append(dict(name=source.name, source=source.relative_to(ROOT).as_posix(), reused=True))
    (checks / 'validation-provenance.json').write_text(json.dumps(dict(baseline=BASE.name,
        changedRuntimeSources=[row['path'] for row in changed], reports=reports,
        reason='Rerun tutorial flows, protocol, dialogs, supply and battle integration. Unchanged subsystem evidence is inherited explicitly.'), indent=2), encoding='utf8')
    shutil.copy2(BASE / 'audio-polish.json', RELEASE / 'audio-polish.json')
    print('Prepared', RELEASE.name, 'changed runtime files', len(changed), flush=True)


if __name__ == '__main__':
    main()
