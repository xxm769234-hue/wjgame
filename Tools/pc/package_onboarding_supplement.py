import hashlib
import json
import shutil
import zipfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
RELEASE = ROOT / 'Builds/PC/20261214-PC-OnboardingFlowComplete'
AUDIT = ROOT / 'outputs/onboarding-flow-complete-20261214'
DELIVERY = Path('D:/ShuYuMengXing/Updates/20261214-PC-OnboardingFlowComplete')


def main():
    changed = json.loads((AUDIT / 'changed-sources.json').read_text(encoding='utf8'))
    snapshot = {entry['path']: entry['sha256'] for entry in json.loads((RELEASE / 'source-snapshot.json').read_text(encoding='utf8'))}
    for relative in changed:
        assert hashlib.sha256((ROOT / relative).read_bytes()).hexdigest() == snapshot[relative], relative
    reports = {}
    for name in ('guide-target-access-check', 'onboarding-flow-check', 'supply-guide-check', 'role-equipment-check',
                 'land-panel-layout-check', 'role-portrait-placement-check', 'onboarding-battle-check'):
        report = json.loads((RELEASE / 'Checks' / (name + '.json')).read_text(encoding='utf8'))
        assert report['passed'], name
        checks = report.get('checks', [])
        reports[name] = len(checks) if isinstance(checks, list) else checks
    summary = dict(runtimeSourceFiles=changed, offlineChecks=reports, liveAccountActions=False,
                   baseline='20261214-PC-OnboardingStability', sourceDocument='新建 DOCX 文档.docx')
    (AUDIT / 'verification-summary.json').write_text(json.dumps(summary, indent=2, ensure_ascii=False), encoding='utf8')
    provenance_path = RELEASE / 'Checks/validation-provenance.json'
    provenance = json.loads(provenance_path.read_text(encoding='utf8'))
    previous_reports = {entry['name']: entry for entry in provenance['reports']}
    regenerated = set(reports) | {'battle-guide-polish-check', 'runtime-check', 'build', 'player'}
    current_reports = []
    for report_path in sorted((RELEASE / 'Checks').iterdir()):
        if report_path.suffix not in ('.json', '.log') or report_path == provenance_path:
            continue
        checksum = hashlib.sha256(report_path.read_bytes()).hexdigest()
        previous = previous_reports.get(report_path.name)
        reused = bool(report_path.stem not in regenerated and previous and previous.get('reused')
                      and hashlib.sha256((ROOT / previous['source']).read_bytes()).hexdigest() == checksum)
        source = previous['source'] if reused else report_path.relative_to(ROOT).as_posix()
        current_reports.append(dict(name=report_path.name, source=source, reused=reused, sha256=checksum))
    provenance['reports'] = current_reports
    provenance['scope'] = 'Published 12-step main flow and 7 feature tutorials reviewed; offline UI and protocol checks only. No live account progression or spending.'
    provenance_path.write_text(json.dumps(provenance, indent=2, ensure_ascii=False), encoding='utf8')
    destination = DELIVERY if DELIVERY.is_dir() else AUDIT
    archive_path = destination / 'Unity源码补充-20261214-引导完整流程.zip'
    with zipfile.ZipFile(archive_path, 'w', zipfile.ZIP_DEFLATED, compresslevel=9) as archive:
        for relative in changed:
            archive.write(ROOT / relative, relative)
            archive.write(ROOT / (relative + '.meta'), relative + '.meta')
        for name in ('ValidateGuideTargetAccess.cs', 'ValidateOnboardingFlow.cs', 'ValidateOnboardingFeatureFlow.cs',
                     'ValidatePublishedOnboarding.cs', 'ValidateSupplyGuide.cs', 'ValidateRoleEquipment.cs',
                     'prepare_onboarding_flow_release.py', 'WindowsServerBuild.cs', 'package_windows_release.py',
                     'package_onboarding_supplement.py'):
            archive.write(ROOT / 'Tools/pc' / name, 'Tools/pc/' + name)
        archive.write(ROOT / 'Docs/经营功能教程衔接修复-20261214.md', 'Docs/经营功能教程衔接修复-20261214.md')
        for name in ('change-manifest.json', 'verification-summary.json'):
            archive.write(AUDIT / name, name)
    with zipfile.ZipFile(archive_path) as archive:
        assert archive.testzip() is None
    if DELIVERY.is_dir():
        shutil.copy2(ROOT / 'Docs/经营功能教程衔接修复-20261214.md', DELIVERY)
        shutil.copy2(AUDIT / 'verification-summary.json', DELIVERY / 'validation')
        shutil.copy2(provenance_path, DELIVERY / 'validation')
    print(json.dumps(dict(sourceFiles=len(changed), bytes=archive_path.stat().st_size, archive=str(archive_path)), ensure_ascii=False))


if __name__ == '__main__':
    main()
