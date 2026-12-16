import argparse
import hashlib
import json
from pathlib import Path
import shutil


ROOT = Path(__file__).resolve().parents[2]
LABEL = '20261208-PC-PanelButtonAudio'
BASELINE = ROOT / 'Builds/PC/20261208-PC-ProductionPolish'
STAGE = ROOT / 'Builds/PC/20261202-PC-Server/Staging'


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument('--softer', action='store_true')
    args = parser.parse_args()
    label = '20261208-PC-PanelButtonSoft' if args.softer else LABEL
    baseline = ROOT / 'Builds/PC' / LABEL if args.softer else BASELINE
    release = ROOT / 'Builds/PC' / label
    checks = release / 'Checks'
    checks.mkdir(parents=True, exist_ok=True)
    previous = {record['path']: record['sha256'] for record in json.loads((baseline / 'source-snapshot.json').read_text(encoding='utf-8'))}
    snapshots = [{'path': path.relative_to(ROOT).as_posix(), 'sha256': hashlib.sha256(path.read_bytes()).hexdigest()}
                 for path in sorted((ROOT / 'Assets').rglob('*.cs'))]
    changed = [record['path'] for record in snapshots if previous.get(record['path']) != record['sha256']]
    expected = {'GameContentBuild.cs', 'UiButtonSoundScope.cs', 'UiButtonAudio.cs', 'UiButtonAudioTarget.cs', 'SceneBackgroundMusic.cs',
                'HomePageBookView.cs', 'HomeModeEntryClickTarget.cs', 'BuildSceneHomeNavigation.cs',
                'ReturnToHomeButton.cs', 'ProductionWorkTimePanel.cs', 'SimulationResourceBar.cs', 'IdleAdventureStartPanel.cs'}
    if args.softer:
        expected = set()
    if {Path(path).name for path in changed} != expected:
        raise RuntimeError('Unexpected source changes: ' + str(changed))
    for relative in [*changed, 'Assets/_Project/Resources/Audio/UI/ButtonClickPanel.wav']:
        shutil.copy2(ROOT / relative, STAGE / relative)
        shutil.copy2(ROOT / (relative + '.meta'), STAGE / (relative + '.meta'))
    for name in ('ValidateButtonAudio.cs', 'ValidateButtonAudioRouting.cs', 'WindowsServerBuild.cs'):
        shutil.copy2(ROOT / 'Tools/pc' / name, STAGE / 'Assets/Editor' / name)
    shutil.copy2(ROOT / 'Tools/pc/WindowsReleaseProbe.cs', STAGE / 'Assets/_Project/Scripts/WindowsReleaseProbe.cs')
    profile = json.loads((baseline / 'release-profile.json').read_text(encoding='utf-8'))
    profile['outputDirectory'] = str(release / 'Player')
    profile['panelButtonAudioChecks'] = True
    profile['panelClickGainDb'] = -3.0 if args.softer else 0.0
    for path in (release / 'release-profile.json', STAGE / 'ProjectSettings/WindowsRelease.json'):
        path.write_text(json.dumps(profile, indent=2), encoding='utf-8')
    (release / 'source-snapshot.json').write_text(json.dumps(snapshots, indent=2), encoding='utf-8')
    shutil.copy2(baseline / 'audio-polish.json', release / 'audio-polish.json')
    rerun = {'runtime-check.json', 'button-audio-check.json', 'button-audio-routing.json', 'validation-provenance.json'}
    if args.softer:
        rerun = {'runtime-check.json', 'panel-button-audio-signal.json', 'validation-provenance.json'}
    reports = []
    for source in (baseline / 'Checks').iterdir():
        if source.suffix not in ('.json', '.log') or source.name in rerun:
            continue
        shutil.copy2(source, checks / source.name)
        reports.append({'name': source.name, 'source': source.relative_to(ROOT).as_posix(),
                        'sha256': hashlib.sha256(source.read_bytes()).hexdigest(), 'reused': True})
    shutil.copy2(ROOT / 'outputs/panel-button-audio/audio-match.json', checks / 'panel-button-audio-signal.json')
    (checks / 'validation-provenance.json').write_text(json.dumps({
        'baseline': baseline.relative_to(ROOT).as_posix(), 'changedRuntimeSources': changed,
        'reason': 'Only panel WAV gain changed by -3 dB; runtime code and sound routing unchanged. Remeasured signal and rerun packaged startup.' if args.softer else 'Only button sound selection, explicit navigation markers and local sound bootstrap changed; rerun actual click/submit/drag/block/mute/crossfade/duck tests, scene routing and packaged startup. Production, combat and tutorial logic unchanged.',
        'reports': reports}, indent=2), encoding='utf-8')
    print('Prepared', label, 'with', len(changed), 'changed scripts and calibrated ink-drop audio.')


if __name__ == '__main__':
    main()
