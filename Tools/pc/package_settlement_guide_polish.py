import hashlib
import json
import shutil
import zipfile
from pathlib import Path
from prepare_settlement_guide_polish_release import ROOT, BASE, RELEASE, AUDIT, RERUN, TESTS

DELIVERY=Path('D:/ShuYuMengXing/Updates/20261215-PC-SettlementGuidePolish')
DOCUMENT='结算窗口与工时驻守引导优化-20261215.md'


def main():
    manifest=json.loads((AUDIT/'change-manifest.json').read_text(encoding='utf8'))
    for row in manifest:
        assert hashlib.sha256((ROOT/row['path']).read_bytes()).hexdigest()==row['sha256'],row['path']
    counts={}
    for name in ('guide-target-access','onboarding-flow','onboarding-pacing','supply-guide','onboarding-battle','settlement-guide-polish','reward-contract','runtime'):
        report=json.loads((RELEASE/'Checks'/(name+'-check.json')).read_text(encoding='utf8'))
        assert report['passed'] and not report.get('liveAccountActions'),name
        count=report.get('checks',[]); counts[name]=len(count) if isinstance(count,list) else count
    provenance_file=RELEASE/'Checks/validation-provenance.json'
    provenance=json.loads(provenance_file.read_text(encoding='utf8'));reports=[]
    for p in sorted((RELEASE/'Checks').iterdir()):
        if p.suffix not in ('.json','.log') or p==provenance_file:continue
        digest=hashlib.sha256(p.read_bytes()).hexdigest();old=BASE/'Checks'/p.name
        reused=p.name not in RERUN and old.exists() and hashlib.sha256(old.read_bytes()).hexdigest()==digest
        reports.append(dict(name=p.name,sha256=digest,reused=reused,source=(old if reused else p).relative_to(ROOT).as_posix()))
    provenance['reports']=reports;provenance_file.write_text(json.dumps(provenance,indent=2),encoding='utf8')
    summary=dict(baseline=BASE.name,checks=counts,liveAccountActions=False,liveFullGuideTested=False,runtimeSources=len(manifest))
    (AUDIT/'verification-summary.json').write_text(json.dumps(summary,indent=2),encoding='utf8')
    assert (DELIVERY/'PC/ShuYuMengXing.exe').is_file()
    archive_path=DELIVERY/'Unity源码补充-20261215-结算与引导优化.zip'
    with zipfile.ZipFile(archive_path,'w',zipfile.ZIP_DEFLATED,compresslevel=9) as archive:
        for row in manifest:
            for suffix in ('','.meta'):archive.write(ROOT/(row['path']+suffix),row['path']+suffix)
        for name in TESTS+['prepare_settlement_guide_polish_release.py','package_settlement_guide_polish.py','package_windows_release.py']:
            archive.write(ROOT/'Tools/pc'/name,'Tools/pc/'+name)
        archive.write(ROOT/'Docs'/DOCUMENT,'Docs/'+DOCUMENT)
        for name in ('change-manifest.json','verification-summary.json'):archive.write(AUDIT/name,name)
    with zipfile.ZipFile(archive_path) as archive:
        assert archive.testzip() is None
        for row in manifest:assert hashlib.sha256(archive.read(row['path'])).hexdigest()==row['sha256']
    shutil.copy2(ROOT/'Docs'/DOCUMENT,DELIVERY/DOCUMENT)
    shutil.copy2(provenance_file,DELIVERY/'validation')
    shutil.copy2(AUDIT/'verification-summary.json',DELIVERY/'validation')
    for name in ('settlement-0.png','settlement-3.png','notification-badges.png','resident-close-before-expansion.png'):
        source=RELEASE/'Checks'/name
        if source.exists():shutil.copy2(source,DELIVERY/name)
    print(json.dumps(dict(archive=str(archive_path),bytes=archive_path.stat().st_size,checks=counts),ensure_ascii=True))


if __name__=='__main__':main()
