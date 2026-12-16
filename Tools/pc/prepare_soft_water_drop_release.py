"""Prepare a WAV-only update against the immediately preceding validated PC release."""
import hashlib,json,shutil
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2]
BASE=ROOT/'Builds/PC/20261209-PC-ProtagonistCorrections'
RELEASE=ROOT/'Builds/PC/20261209-PC-SoftWaterDrop'
STAGE=ROOT/'Builds/PC/20261202-PC-Server/Staging'

def main():
    checks=RELEASE/'Checks';checks.mkdir(parents=True,exist_ok=True)
    previous=json.loads((BASE/'source-snapshot.json').read_text(encoding='utf8'))
    current=[dict(path=p.relative_to(ROOT).as_posix(),sha256=hashlib.sha256(p.read_bytes()).hexdigest()) for p in sorted((ROOT/'Assets').rglob('*.cs'))]
    assert previous==current,'Runtime sources changed outside this audio update'
    (RELEASE/'source-snapshot.json').write_text(json.dumps(current,indent=2),encoding='utf8')
    signal=json.loads((ROOT/'outputs/soft-water-drop/audio-report.json').read_text(encoding='utf8'))
    assert signal['passed'] and signal['soundKind']=='soft-water-drop'
    relative='Assets/_Project/Resources/Audio/UI/ButtonClickPanel.wav'
    for r in (relative,relative+'.meta'):shutil.copy2(ROOT/r,STAGE/r)
    profile=json.loads((BASE/'release-profile.json').read_text(encoding='utf8'))
    profile.update(outputDirectory=str(RELEASE/'Player'),sourceBaseline=BASE.name,softWaterDropSound=True,panelClickGainDb=signal['panelGainDb'])
    for p in (RELEASE/'release-profile.json',STAGE/'ProjectSettings/WindowsRelease.json'):p.write_text(json.dumps(profile,indent=2),encoding='utf8')
    reports=[];rerun={'runtime-check.json','button-audio-check.json','panel-button-audio-signal.json','validation-provenance.json'}
    for source in (BASE/'Checks').iterdir():
        if source.suffix not in ('.json','.log') or source.name in ('build.log','button-audio.log','player.log'):continue
        if source.name in rerun:continue
        shutil.copy2(source,checks/source.name)
        reports.append(dict(name=source.name,source=source.relative_to(ROOT).as_posix(),reused=True,sha256=hashlib.sha256(source.read_bytes()).hexdigest()))
    shutil.copy2(BASE/'audio-polish.json',RELEASE/'audio-polish.json')
    shutil.copy2(ROOT/'outputs/soft-water-drop/audio-report.json',checks/'panel-button-audio-signal.json')
    (checks/'validation-provenance.json').write_text(json.dumps(dict(baseline=BASE.relative_to(ROOT).as_posix(),changedRuntimeSources=[],changedAssets=[relative],reports=reports,reason='Only replace the panel-click waveform with a newly synthesized mellow water drop. Rerun signal measurements, real button playback and packaged startup; reuse named unchanged feature checks.'),indent=2),encoding='utf8')
    print('Prepared WAV-only release',RELEASE.name)
if __name__=='__main__':main()
