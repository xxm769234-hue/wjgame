import argparse
import hashlib
import json
from pathlib import Path
import shutil


ROOT = Path(__file__).resolve().parents[2]
LABEL = '20261208-PC-ProductionProgress'
BASELINE = ROOT / 'Builds/PC/20261208-PC-LandPanelLayout'
STAGE = ROOT / 'Builds/PC/20261202-PC-Server/Staging'


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument('--summary', action='store_true')
    parser.add_argument('--polish', action='store_true')
    args = parser.parse_args()
    label = '20261208-PC-ProductionSummary' if args.summary else LABEL
    baseline = ROOT / 'Builds/PC' / LABEL if args.summary else BASELINE
    if args.polish:
        label = '20261208-PC-ProductionPolish'
        baseline = ROOT / 'Builds/PC/20261208-PC-ProductionSummary'
    release = ROOT / 'Builds/PC' / label
    checks = release / 'Checks'
    checks.mkdir(parents=True, exist_ok=True)
    previous = {record['path']: record['sha256'] for record in json.loads((baseline / 'source-snapshot.json').read_text(encoding='utf-8'))}
    snapshots = [{'path': path.relative_to(ROOT).as_posix(), 'sha256': hashlib.sha256(path.read_bytes()).hexdigest()}
                 for path in sorted((ROOT / 'Assets').rglob('*.cs'))]
    changed = [record['path'] for record in snapshots if previous.get(record['path']) != record['sha256']]
    expected = {'LandInfoPanel.cs', 'LandInfoPanelProduction.cs'} if args.summary or args.polish else {'LandInfoPanel.cs', 'LandSlotController.cs', 'LandProductionProgress.cs', 'LandInfoPanelProduction.cs'}
    if {Path(path).name for path in changed} != expected:
        raise RuntimeError('Unexpected runtime changes: ' + str(changed))
    for relative in [*changed, 'Assets/Resources/UI/LandInfoPanelProduction.png']:
        shutil.copy2(ROOT / relative, STAGE / relative)
        shutil.copy2(ROOT / (relative + '.meta'), STAGE / (relative + '.meta'))
    for name in ('ValidateProductionProgress.cs', 'ValidateLandPanelLayout.cs', 'WindowsServerBuild.cs'):
        shutil.copy2(ROOT / 'Tools/pc' / name, STAGE / 'Assets/Editor' / name)
    profile = json.loads((baseline / 'release-profile.json').read_text(encoding='utf-8'))
    profile['outputDirectory'] = str(release / 'Player')
    profile['productionProgressChecks'] = True
    if args.summary:
        profile['productionSummaryChecks'] = True
    if args.polish:
        profile['productionPolishChecks'] = True
    for path in (release / 'release-profile.json', STAGE / 'ProjectSettings/WindowsRelease.json'):
        path.write_text(json.dumps(profile, indent=2), encoding='utf-8')
    (release / 'source-snapshot.json').write_text(json.dumps(snapshots, indent=2), encoding='utf-8')
    shutil.copy2(baseline / 'audio-polish.json', release / 'audio-polish.json')
    rerun = {'runtime-check.json', 'land-panel-layout-check.json', 'building-production-check.json',
             'construction-guide-focus-check.json', 'production-progress-check.json', 'validation-provenance.json'}
    reports = []
    for source in (baseline / 'Checks').iterdir():
        if source.suffix not in ('.json', '.log') or source.name in rerun:
            continue
        shutil.copy2(source, checks / source.name)
        reports.append({'name': source.name, 'source': source.relative_to(ROOT).as_posix(),
                        'sha256': hashlib.sha256(source.read_bytes()).hexdigest(), 'reused': True})
    (checks / 'validation-provenance.json').write_text(json.dumps({
        'baseline': baseline.relative_to(ROOT).as_posix(), 'changedRuntimeSources': changed,
        'reason': 'Re-run work-clock-driven production progress, pause/full/upgrade/sync states, merged UI and multi-output rows; rerun button avoidance, building production/resident regression and construction guide. Other reports retained from baseline.',
        'reports': reports}, indent=2), encoding='utf-8')
    print('Prepared', label, 'with', len(changed), 'runtime scripts and merged panel artwork.')


if __name__ == '__main__':
    main()
