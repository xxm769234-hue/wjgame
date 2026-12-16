import hashlib,json,shutil
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2]
BASE=ROOT/'Builds/PC/20261209-PC-NavigationSoundOnly'
RELEASE=ROOT/'Builds/PC/20261209-PC-PageTurnSoundOnly'
STAGE=ROOT/'Builds/PC/20261202-PC-Server/Staging'
def main():
    checks=RELEASE/'Checks';checks.mkdir(parents=True,exist_ok=True)
    previous={row['path']:row['sha256'] for row in json.loads((BASE/'source-snapshot.json').read_text(encoding='utf8'))}
    current=[dict(path=p.relative_to(ROOT).as_posix(),sha256=hashlib.sha256(p.read_bytes()).hexdigest()) for p in sorted((ROOT/'Assets').rglob('*.cs'))]
    changed=[row['path'] for row in current if previous.get(row['path'])!=row['sha256']]
    assert set(changed)=={'Assets/_Project/Scripts/Audio/UiButtonAudio.cs','Assets/_Project/Scripts/Content/PageTurnTransition.cs'},changed
    for relative in changed:
        shutil.copy2(ROOT/relative,STAGE/relative)
        shutil.copy2(ROOT/(relative+'.meta'),STAGE/(relative+'.meta'))
    for name in ('ValidateButtonAudio.cs','ValidateButtonAudioRouting.cs','WindowsServerBuild.cs'):
        shutil.copy2(ROOT/'Tools/pc'/name,STAGE/'Assets/Editor'/name)
    shutil.copy2(ROOT/'Tools/pc/WindowsReleaseProbe.cs',STAGE/'Assets/_Project/Scripts/WindowsReleaseProbe.cs')
    (RELEASE/'source-snapshot.json').write_text(json.dumps(current,indent=2),encoding='utf8')
    profile=json.loads((BASE/'release-profile.json').read_text(encoding='utf8'))
    profile.update(outputDirectory=str(RELEASE/'Player'),sourceBaseline=BASE.name,softWaterDropSound=False,navigationOnlySound=True,pageTurnSoundOnly=True,panelButtonAudioChecks=False)
    for p in (RELEASE/'release-profile.json',STAGE/'ProjectSettings/WindowsRelease.json'):p.write_text(json.dumps(profile,indent=2),encoding='utf8')
    reports=[];rerun={'runtime-check.json','button-audio-check.json','button-audio-routing.json','panel-button-audio-signal.json','validation-provenance.json','build.log','button-audio.log','player.log','ValidateButtonAudio.log'}
    for source in (BASE/'Checks').iterdir():
        if source.suffix not in ('.json','.log') or source.name in rerun:continue
        shutil.copy2(source,checks/source.name)
        reports.append(dict(name=source.name,source=source.relative_to(ROOT).as_posix(),reused=True))
    shutil.copy2(BASE/'audio-polish.json',RELEASE/'audio-polish.json')
    (checks/'validation-provenance.json').write_text(json.dumps(dict(baseline=BASE.relative_to(ROOT).as_posix(),changedRuntimeSources=changed,deletedAssets=['Assets/_Project/Resources/Audio/UI/ButtonClickPanel.wav','Assets/_Project/Resources/Audio/UI/ButtonClickPanel.wav.meta'],reports=reports,reason='Only an actual page-curl animation starts page audio. Rerun plain-click silence, panel curls, scene-reveal timing, cancel/disabled/no-snapshot paths, duplicate reveal, mute, pause, music and packaged startup.'),indent=2),encoding='utf8')
    print('Prepared',RELEASE.name,changed)
if __name__=='__main__':main()
