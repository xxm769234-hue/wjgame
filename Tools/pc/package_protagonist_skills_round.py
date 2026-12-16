import hashlib
import json
from pathlib import Path
import shutil
import zipfile
from prepare_protagonist_skills_round_release import ROOT, BASE, RELEASE, AUDIT, RERUN

DELIVERY=Path('D:/ShuYuMengXing/Updates/20261214-PC-ProtagonistSkillsRound')
DOCUMENT='双主角技能图标与回合展示-20261214.md'


def main():
    manifest=json.loads((AUDIT/'change-manifest.json').read_text(encoding='utf8'))
    for row in manifest:
        assert hashlib.sha256((ROOT/row['path']).read_bytes()).hexdigest()==row['sha256'],row['path']
    summaries={}
    for name in ('role-skills-check','battle-round-check','battle-speed-check','onboarding-battle-check','runtime-check'):
        report=json.loads((RELEASE/'Checks'/(name+'.json')).read_text(encoding='utf8'))
        assert report['passed'] and not report.get('liveAccountActions'),name
        count=report.get('checks',[])
        summaries[name]=len(count) if isinstance(count,list) else count
    provenance_file=RELEASE/'Checks/validation-provenance.json'
    provenance=json.loads(provenance_file.read_text(encoding='utf8'))
    reports=[]
    for path in sorted((RELEASE/'Checks').iterdir()):
        if path.suffix not in ('.json','.log') or path==provenance_file:continue
        baseline=BASE/'Checks'/path.name
        digest=hashlib.sha256(path.read_bytes()).hexdigest()
        reused=path.name not in RERUN and baseline.exists() and hashlib.sha256(baseline.read_bytes()).hexdigest()==digest
        reports.append(dict(name=path.name,reused=reused,sha256=digest,source=(baseline if reused else path).relative_to(ROOT).as_posix()))
    provenance['reports']=reports
    provenance_file.write_text(json.dumps(provenance,indent=2),encoding='utf8')
    summary=dict(baseline=BASE.name,offlineChecks=summaries,liveBattleTested=False,liveAccountActions=False,
        currentServerConfigurationQueried=True,images=18,runtimeSources=4)
    (AUDIT/'verification-summary.json').write_text(json.dumps(summary,indent=2),encoding='utf8')
    DELIVERY.mkdir(parents=True,exist_ok=True)
    destination=DELIVERY/'Unity源码资源补充-20261214-技能与回合展示.zip'
    with zipfile.ZipFile(destination,'w',zipfile.ZIP_DEFLATED,compresslevel=9) as archive:
        for row in manifest:archive.write(ROOT/row['path'],row['path'])
        for name in ('ValidateRoleSkills.cs','ValidateBattleRound.cs','ValidateBattleSpeed.cs','WindowsServerBuild.cs','WindowsReleaseProbe.cs',
                     'prepare_protagonist_skills_round_release.py','package_protagonist_skills_round.py','package_windows_release.py'):
            archive.write(ROOT/'Tools/pc'/name,'Tools/pc/'+name)
        archive.write(ROOT/'Tools/Art/import_protagonist_skills_round.py','Tools/Art/import_protagonist_skills_round.py')
        archive.write(ROOT/'Docs'/DOCUMENT,'Docs/'+DOCUMENT)
        archive.write(STAGE_FIXTURE:=(ROOT/'Builds/PC/20261202-PC-Server/Staging/Assets/Editor/RoleSkillsFixture.json'),'Tools/pc/fixtures/ProtagonistRoleSkills.json')
        for path in (AUDIT/'source-art').iterdir():archive.write(path,path.relative_to(ROOT).as_posix())
        for name in ('art-import.json','change-manifest.json','verification-summary.json'):archive.write(AUDIT/name,name)
    with zipfile.ZipFile(destination) as archive:
        assert archive.testzip() is None
        for row in manifest:assert hashlib.sha256(archive.read(row['path'])).hexdigest()==row['sha256']
    for name in ('round-overview.jpg','skill-icons.jpg'):shutil.copy2(AUDIT/name,DELIVERY/name)
    shutil.copy2(ROOT/'Docs'/DOCUMENT,DELIVERY/DOCUMENT)
    (DELIVERY/'validation').mkdir(exist_ok=True)
    shutil.copy2(provenance_file,DELIVERY/'validation')
    shutil.copy2(AUDIT/'verification-summary.json',DELIVERY/'validation')
    print(json.dumps(dict(archive=str(destination),bytes=destination.stat().st_size,sha256=hashlib.sha256(destination.read_bytes()).hexdigest(),checks=summaries),ensure_ascii=True))


if __name__=='__main__':main()
