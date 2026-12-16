import hashlib
import json
import shutil
import zipfile
from pathlib import Path

from prepare_onboarding_pacing_release import ROOT, BASE, RELEASE, AUDIT, RERUN

DELIVERY = Path('D:/ShuYuMengXing/Updates/20261214-PC-OnboardingPacing')
DOCUMENT = '新手引导等待与重复步骤审查-20261214.md'


def main():
    changed = json.loads((AUDIT / 'changed-sources.json').read_text(encoding='utf8'))
    snapshot = {row['path']: row['sha256'] for row in json.loads((RELEASE / 'source-snapshot.json').read_text(encoding='utf8'))}
    for relative in changed:
        assert hashlib.sha256((ROOT / relative).read_bytes()).hexdigest() == snapshot[relative], relative
    summaries = {}
    for name in ('guide-target-access-check', 'onboarding-flow-check', 'onboarding-pacing-check',
                 'supply-guide-check', 'onboarding-battle-check'):
        report = json.loads((RELEASE / 'Checks' / (name + '.json')).read_text(encoding='utf8'))
        assert report['passed'] and not report.get('liveAccountActions'), name
        count = report.get('checks', [])
        summaries[name] = len(count) if isinstance(count, list) else count
    provenance_file = RELEASE / 'Checks/validation-provenance.json'
    provenance = json.loads(provenance_file.read_text(encoding='utf8'))
    reports = []
    for path in sorted((RELEASE / 'Checks').iterdir()):
        if path.suffix not in ('.json', '.log') or path == provenance_file: continue
        baseline_path = BASE / 'Checks' / path.name
        checksum = hashlib.sha256(path.read_bytes()).hexdigest()
        reused = path.name not in RERUN and baseline_path.exists() and hashlib.sha256(baseline_path.read_bytes()).hexdigest() == checksum
        reports.append(dict(name=path.name, reused=reused, sha256=checksum,
                            source=(baseline_path if reused else path).relative_to(ROOT).as_posix()))
    provenance['reports'] = reports
    provenance_file.write_text(json.dumps(provenance, indent=2), encoding='utf8')
    summary = dict(baseline=BASE.name, runtimeSourceFiles=changed, offlineChecks=summaries,
                   flowChecksIncludedInGuideCheck=True, liveAccountProgressionTested=False)
    (AUDIT / 'verification-summary.json').write_text(json.dumps(summary, indent=2), encoding='utf8')
    destination = DELIVERY if DELIVERY.exists() else AUDIT
    target = destination / 'Unity源码补充-20261214-引导等待与重复步骤.zip'
    with zipfile.ZipFile(target, 'w', zipfile.ZIP_DEFLATED, compresslevel=9) as archive:
        for relative in changed:
            archive.write(ROOT / relative, relative)
            archive.write(ROOT / (relative + '.meta'), relative + '.meta')
        for name in ('ValidateGuideTargetAccess.cs', 'ValidateOnboardingFlow.cs', 'ValidateOnboardingFeatureFlow.cs',
                     'ValidateOnboardingPacing.cs', 'ValidatePublishedOnboarding.cs', 'ValidateSupplyGuide.cs',
                     'WindowsServerBuild.cs', 'package_windows_release.py', 'prepare_onboarding_pacing_release.py',
                     'package_onboarding_pacing_supplement.py'):
            archive.write(ROOT / 'Tools/pc' / name, 'Tools/pc/' + name)
        archive.write(ROOT / 'Docs' / DOCUMENT, 'Docs/' + DOCUMENT)
        for name in ('change-manifest.json', 'verification-summary.json'):
            archive.write(AUDIT / name, name)
    with zipfile.ZipFile(target) as archive:
        assert archive.testzip() is None
        for relative in changed: assert archive.read(relative) == (ROOT / relative).read_bytes()
    if DELIVERY.exists():
        shutil.copy2(ROOT / 'Docs' / DOCUMENT, DELIVERY / DOCUMENT)
        shutil.copy2(provenance_file, DELIVERY / 'validation')
        shutil.copy2(AUDIT / 'verification-summary.json', DELIVERY / 'validation')
    print(json.dumps(dict(archive=str(target), bytes=target.stat().st_size, sourceFiles=len(changed)), ensure_ascii=False))


if __name__ == '__main__':
    main()
