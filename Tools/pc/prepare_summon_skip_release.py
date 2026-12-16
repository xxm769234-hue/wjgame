import hashlib
import json
from pathlib import Path
import shutil

ROOT = Path(__file__).resolve().parents[2]
LABEL = '20261207-PC-SummonSkip'
BASELINE = ROOT / 'Builds/PC/20261207-PC-RolePortraitPlatform'
STAGE = ROOT / 'Builds/PC/20261202-PC-Server/Staging'


def main():
    release = ROOT / 'Builds/PC' / LABEL
    checks = release / 'Checks'
    checks.mkdir(parents=True, exist_ok=True)
    previous = {record['path']: record['sha256'] for record in json.loads((BASELINE / 'source-snapshot.json').read_text())}
    snapshots = [{'path': path.relative_to(ROOT).as_posix(), 'sha256': hashlib.sha256(path.read_bytes()).hexdigest()}
                 for path in sorted((ROOT / 'Assets').rglob('*.cs'))]
    changed = [record['path'] for record in snapshots if previous.get(record['path']) != record['sha256']]
    if changed != ['Assets/_Imported/weijun-game-project/Assets/Scripts/UI/SummonRevealPlayer.cs']:
        raise RuntimeError('Unexpected source changes: ' + str(changed))
    for relative in changed:
        shutil.copy2(ROOT / relative, STAGE / relative)
    for name in ('ValidateSummonSkip.cs', 'WindowsServerBuild.cs'):
        shutil.copy2(ROOT / 'Tools/pc' / name, STAGE / 'Assets/Editor' / name)
    profile = json.loads((BASELINE / 'release-profile.json').read_text())
    profile['outputDirectory'] = str(release / 'Player')
    profile['summonSkipChecks'] = True
    for path in (release / 'release-profile.json', STAGE / 'ProjectSettings/WindowsRelease.json'):
        path.write_text(json.dumps(profile, indent=2), encoding='utf-8')
    (release / 'source-snapshot.json').write_text(json.dumps(snapshots, indent=2), encoding='utf-8')
    shutil.copy2(BASELINE / 'audio-polish.json', release / 'audio-polish.json')
    rerun = {'runtime-check.json', 'summon-skip-check.json', 'visual-check.json', 'broadcast-check.json',
             'card-draw-recovery.log', 'validation-provenance.json'}
    reports = []
    for source in (BASELINE / 'Checks').iterdir():
        if source.suffix not in ('.json', '.log') or source.name in rerun:
            continue
        shutil.copy2(source, checks / source.name)
        reports.append({'name': source.name, 'source': source.relative_to(ROOT).as_posix(),
                        'sha256': hashlib.sha256(source.read_bytes()).hexdigest(), 'reused': True})
    provenance = {'baseline': BASELINE.relative_to(ROOT).as_posix(),
                  'reason': 'Only SummonRevealPlayer changes. Re-run skip, real clips, pointer blocking, completion, tutorial presentation state, full-screen reveal, and packaged runtime. Other unchanged modules retain baseline evidence.',
                  'changedRuntimeSources': changed, 'reports': reports}
    (checks / 'validation-provenance.json').write_text(json.dumps(provenance, indent=2), encoding='utf-8')
    print('Prepared', LABEL, 'with one changed runtime script.')


if __name__ == '__main__':
    main()
