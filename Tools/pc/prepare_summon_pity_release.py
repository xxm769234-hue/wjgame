import hashlib
import json
from pathlib import Path
import shutil


ROOT = Path(__file__).resolve().parents[2]
LABEL = '20261209-PC-SummonPity'
BASELINE = ROOT / 'Builds/PC/20261208-PC-PanelButtonSoft'
STAGE = ROOT / 'Builds/PC/20261202-PC-Server/Staging'


def main():
    release = ROOT / 'Builds/PC' / LABEL
    checks = release / 'Checks'
    checks.mkdir(parents=True, exist_ok=True)
    previous = {record['path']: record['sha256'] for record in json.loads((BASELINE / 'source-snapshot.json').read_text(encoding='utf-8'))}
    snapshots = [{'path': path.relative_to(ROOT).as_posix(), 'sha256': hashlib.sha256(path.read_bytes()).hexdigest()}
                 for path in sorted((ROOT / 'Assets').rglob('*.cs'))]
    changed = [record['path'] for record in snapshots if previous.get(record['path']) != record['sha256']]
    if {Path(path).name for path in changed} != {'HomePageUISummonPity.cs', 'HomePageUISummonBook.cs', 'HomePageUIPlayerApi.cs'}:
        raise RuntimeError('Unexpected source changes: ' + str(changed))
    for relative in changed:
        shutil.copy2(ROOT / relative, STAGE / relative)
        shutil.copy2(ROOT / (relative + '.meta'), STAGE / (relative + '.meta'))
    for name in ('ValidateSummonPity.cs', 'WindowsServerBuild.cs'):
        shutil.copy2(ROOT / 'Tools/pc' / name, STAGE / 'Assets/Editor' / name)
    profile = json.loads((BASELINE / 'release-profile.json').read_text(encoding='utf-8'))
    profile['outputDirectory'] = str(release / 'Player')
    profile['summonPityChecks'] = True
    for path in (release / 'release-profile.json', STAGE / 'ProjectSettings/WindowsRelease.json'):
        path.write_text(json.dumps(profile, indent=2), encoding='utf-8')
    (release / 'source-snapshot.json').write_text(json.dumps(snapshots, indent=2), encoding='utf-8')
    shutil.copy2(BASELINE / 'audio-polish.json', release / 'audio-polish.json')
    rerun = {'runtime-check.json', 'summon-pity-check.json', 'card-draw-recovery.log', 'validation-provenance.json'}
    reports = []
    for source in (BASELINE / 'Checks').iterdir():
        if source.suffix not in ('.json', '.log') or source.name in rerun:
            continue
        shutil.copy2(source, checks / source.name)
        reports.append({'name': source.name, 'source': source.relative_to(ROOT).as_posix(),
                        'sha256': hashlib.sha256(source.read_bytes()).hexdigest(), 'reused': True})
    contract = ROOT / 'outputs/summon-pity/server-contract.json'
    server = json.loads(contract.read_text(encoding='utf-8'))
    if not server['authenticated'] or not server['readOnly'] or not server['pool']['pityEnabled']:
        raise RuntimeError('Expected verified server pity fields')
    (STAGE / 'Assets/Editor/SummonPityFixture.json').write_text(json.dumps({'code': 200, 'data': server['pool']}, ensure_ascii=False), encoding='utf-8')
    shutil.copy2(contract, checks / 'summon-pity-server.json')
    (checks / 'validation-provenance.json').write_text(json.dumps({
        'baseline': BASELINE.relative_to(ROOT).as_posix(), 'changedRuntimeSources': changed,
        'reason': 'Add server pity DTO fields, apply confirmed draw snapshots with read-only refresh fallback, and add noninteractive countdown above draw buttons. Rerun request recovery/countdown and actual panel layout checks plus packaged startup. Other gameplay evidence retained.',
        'reports': reports}, indent=2), encoding='utf-8')
    print('Prepared', LABEL, 'with', len(changed), 'changed scripts.')


if __name__ == '__main__':
    main()
