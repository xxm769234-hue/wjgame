"""Stage the independent Moyuan skill; inherit only unaffected baseline checks."""
import hashlib,json,shutil
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2]
BASE=ROOT/'Builds/PC/20261209-PC-PageTurnSoundOnly'
RELEASE=ROOT/'Builds/PC/20261210-PC-MoyuanAnimationComplete'
STAGE=ROOT/'Builds/PC/20261202-PC-Server/Staging'
def main():
 checks=RELEASE/'Checks';checks.mkdir(parents=True,exist_ok=True)
 previous={r['path']:r['sha256'] for r in json.loads((BASE/'source-snapshot.json').read_text(encoding='utf8'))}
 current=[dict(path=p.relative_to(ROOT).as_posix(),sha256=hashlib.sha256(p.read_bytes()).hexdigest()) for p in sorted((ROOT/'Assets').rglob('*.cs'))]
 changed=[r['path'] for r in current if previous.get(r['path'])!=r['sha256']]
 assert not changed,('Unexpected runtime source edits since baseline',changed)
 report_path=ROOT/'outputs/moyuan-skill1-20261210/import-report.json'
 assets=json.loads(report_path.read_text(encoding='utf8'))['assets']
 for relative in assets:
  path=ROOT/relative;destination=STAGE/relative;destination.parent.mkdir(parents=True,exist_ok=True);shutil.copy2(path,destination)
  if path.suffix in ('.asset','.png'):current.append(dict(path=relative,sha256=hashlib.sha256(path.read_bytes()).hexdigest()))
 for name in ('ValidateProtagonistAnimations.cs','ValidateBattleSpeed.cs','WindowsServerBuild.cs'):
  shutil.copy2(ROOT/'Tools/pc'/name,STAGE/'Assets/Editor'/name)
 shutil.copy2(ROOT/'Tools/pc/WindowsReleaseProbe.cs',STAGE/'Assets/_Project/Scripts/WindowsReleaseProbe.cs')
 (RELEASE/'source-snapshot.json').write_text(json.dumps(current,indent=2),encoding='utf8')
 profile=json.loads((BASE/'release-profile.json').read_text(encoding='utf8'))
 profile.update(outputDirectory=str(RELEASE/'Player'),sourceBaseline=BASE.name,moyuanSkill1Checks=True)
 for path in (RELEASE/'release-profile.json',STAGE/'ProjectSettings/WindowsRelease.json'):path.write_text(json.dumps(profile,indent=2),encoding='utf8')
 reports=[]
 rerun={'runtime-check.json','protagonist-animation-check.json','battle-speed-check.json','validation-provenance.json','build.log','player.log','protagonist.log','battle-speed.log'}
 for source in (BASE/'Checks').iterdir():
  if source.suffix not in ('.json','.log') or source.name in rerun:continue
  shutil.copy2(source,checks/source.name);reports.append(dict(name=source.name,source=source.relative_to(ROOT).as_posix(),reused=True))
 shutil.copy2(BASE/'audio-polish.json',RELEASE/'audio-polish.json')
 shutil.copy2(report_path,checks/'moyuan-skill1-import.json')
 provenance=dict(baseline=BASE.relative_to(ROOT).as_posix(),changedRuntimeSources=changed,changedAssets=assets,deletedAssets=[],reports=reports,rerunReports=sorted(n for n in rerun if n.endswith('.json') and n!='validation-provenance.json'),reason='Independent Moyuan skill 1 actor/effect import only. Rerun six protagonist attacks, exact audio/scale/layer bindings, rendered projectile and impact, 1x/2x playback and packaged startup. Other unmodified UI/audio source reports are inherited, not rerun.')
 (checks/'validation-provenance.json').write_text(json.dumps(provenance,indent=2),encoding='utf8')
 print('Prepared',RELEASE.name,len(assets),'changed/new asset files')
if __name__=='__main__':main()
