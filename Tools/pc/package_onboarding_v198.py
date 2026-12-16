import hashlib
import json
import shutil
import zipfile
from pathlib import Path

from prepare_onboarding_v198_release import BACKUP, BASE, RELEASE, ROOT


DELIVERY = Path('D:/ShuYuMengXing/Updates/20261215-PC-OnboardingV198')
REPORTS = (
    'guide-target-access', 'onboarding-v198', 'onboarding-flow',
    'onboarding-pacing', 'supply-guide', 'supply-guide-ack',
    'onboarding-battle', 'settlement-guide-polish', 'reward-contract', 'runtime',
)


def digest(path):
    with path.open('rb') as source:
        return hashlib.file_digest(source, 'sha256').hexdigest()


def main():
    manifest = json.loads((RELEASE / 'change-manifest.json').read_text(encoding='utf8'))
    snapshot = json.loads((RELEASE / 'source-snapshot.json').read_text(encoding='utf8'))
    for entry in snapshot:
        if digest(ROOT / entry['path']) != entry['sha256']:
            raise SystemExit('Source changed after validation: ' + entry['path'])
    package = json.loads((DELIVERY / 'package-manifest.json').read_text(encoding='utf8'))
    if not (DELIVERY / 'PC/ShuYuMengXing.exe').is_file():
        raise SystemExit('Validated PC delivery is required')
    counts = {}
    for name in REPORTS:
        report = json.loads((RELEASE / 'Checks' / (name + '-check.json')).read_text(encoding='utf8'))
        unavailable = (name == 'runtime' and package.get('serverUnavailableAtValidation')
                       and report.get('localPassed') is True and report.get('policyHttpStatus') in (502, 503, 504))
        if not (report['passed'] or unavailable) or report.get('liveAccountActions'):
            raise SystemExit('Validation did not pass: ' + name)
        checks = report.get('checks', [])
        counts[name] = len(checks) if isinstance(checks, list) else checks
    provenance_path = RELEASE / 'Checks/validation-provenance.json'
    provenance = json.loads(provenance_path.read_text(encoding='utf8'))
    inherited = {entry['name']: entry for entry in provenance['reports'] if entry.get('reused')}
    reports = []
    for source in sorted((RELEASE / 'Checks').iterdir()):
        if source == provenance_path or source.suffix not in ('.json', '.log'):
            continue
        checksum = digest(source)
        baseline = BASE / 'Checks' / source.name
        reused = source.name in inherited and baseline.is_file() and digest(baseline) == checksum
        reports.append(dict(name=source.name, sha256=checksum, reused=reused,
                            source=(baseline if reused else source).relative_to(ROOT).as_posix()))
    provenance['reports'] = reports
    provenance_path.write_text(json.dumps(provenance, indent=2), encoding='utf8')
    summary = dict(baseline=BASE.name, runtimeSources=len(manifest), checks=counts,
                   countsOverlap=True, liveAccountActions=False, liveFullGuideTested=False,
                   serverUnavailableAtValidation=package.get('serverUnavailableAtValidation', False),
                   backup=str(BACKUP), sourceSnapshotSha256=digest(RELEASE / 'source-snapshot.json'))
    summary_path = RELEASE / 'verification-summary.json'
    summary_path.write_text(json.dumps(summary, indent=2), encoding='utf8')
    archive_path = DELIVERY / 'Unity源码补充-20261215-新版新手教程V198.zip'
    if archive_path.exists():
        raise SystemExit('Source archive already exists: ' + str(archive_path))
    source_paths = set()
    for entry in manifest:
        source_paths.update((ROOT / entry['path'], ROOT / (entry['path'] + '.meta')))
    source_paths.update((ROOT / 'Tools/pc').glob('Validate*.cs'))
    for name in ('WindowsServerBuild.cs', 'WindowsReleaseProbe.cs', 'prepare_onboarding_v198_release.py',
                 'run_onboarding_v198_checks.ps1', 'package_windows_release.py', 'package_onboarding_v198.py'):
        source_paths.add(ROOT / 'Tools/pc' / name)
    source_paths.add(ROOT / 'Docs/unity-onboarding-checklist.md')
    with zipfile.ZipFile(archive_path, 'w', zipfile.ZIP_DEFLATED, compresslevel=9) as archive:
        for source in sorted(source_paths):
            archive.write(source, source.relative_to(ROOT).as_posix())
        for name in ('change-manifest.json', 'source-snapshot.json', 'verification-summary.json'):
            archive.write(RELEASE / name, name)
        archive.write(provenance_path, 'validation-provenance.json')
        archive.writestr('使用说明.txt', '本包仅含本轮修改的 Unity 脚本、meta、验证工具和说明，不是完整工程。\n'
                         '当前主工程已应用这些修改，无需再次覆盖。向其他工程补充时，应先备份并确认基于同一旧版本。\n'
                         '完整改造前备份位于 D:/ShuYuMengXing/Backups/20261215-Before-OnboardingV198。\n'
                         '客户端恢复不会重置服务端账号进度。具体回滚步骤见 Docs/unity-onboarding-checklist.md。\n')
    with zipfile.ZipFile(archive_path) as archive:
        bad = archive.testzip()
        if bad:
            raise SystemExit('Archive CRC failed: ' + bad)
        for source in source_paths:
            relative = source.relative_to(ROOT).as_posix()
            if hashlib.sha256(archive.read(relative)).hexdigest() != digest(source):
                raise SystemExit('Archive hash mismatch: ' + relative)
    shutil.copy2(ROOT / 'Docs/unity-onboarding-checklist.md', DELIVERY / '新手教程V198-接入与回滚.md')
    shutil.copy2(provenance_path, DELIVERY / 'validation')
    shutil.copy2(summary_path, DELIVERY / 'validation')
    for name in ('change-manifest.json', 'release-profile.json'):
        shutil.copy2(RELEASE / name, DELIVERY / 'validation')
    result = dict(archive=str(archive_path), bytes=archive_path.stat().st_size,
                  sha256=digest(archive_path), checks=counts)
    (DELIVERY / 'source-package-manifest.json').write_text(json.dumps(result, indent=2), encoding='utf8')
    print(json.dumps(result, ensure_ascii=True), flush=True)


if __name__ == '__main__':
    main()
