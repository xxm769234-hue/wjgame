import hashlib
import json
from pathlib import Path
import re
import shutil
import uuid

ROOT = Path(__file__).resolve().parents[2]
LABEL = '20261207-PC-RoleSkills'
BASELINE = ROOT / 'Builds/PC/20261207-PC-SummonSkip'
STAGE = ROOT / 'Builds/PC/20261202-PC-Server/Staging'


def main():
    release = ROOT / 'Builds/PC' / LABEL
    checks = release / 'Checks'
    checks.mkdir(parents=True, exist_ok=True)
    previous = {record['path']: record['sha256'] for record in json.loads((BASELINE / 'source-snapshot.json').read_text())}
    snapshots = [{'path': path.relative_to(ROOT).as_posix(), 'sha256': hashlib.sha256(path.read_bytes()).hexdigest()}
                 for path in sorted((ROOT / 'Assets').rglob('*.cs'))]
    changed = [record['path'] for record in snapshots if previous.get(record['path']) != record['sha256']]
    expected = {'HomePageUIRolePanel.cs', 'HomePageUIRoleSkills.cs', 'RoleSkillView.cs', 'RoleSkillPresentation.cs'}
    if {Path(path).name for path in changed} != expected:
        raise RuntimeError('Unexpected source changes: ' + str(changed))
    for relative in changed:
        source = ROOT / relative
        meta = source.with_suffix('.cs.meta')
        if not meta.exists():
            meta.write_text(f'fileFormatVersion: 2\nguid: {uuid.uuid4().hex}\n', encoding='utf-8')
        shutil.copy2(source, STAGE / relative)
        shutil.copy2(meta, (STAGE / relative).with_suffix('.cs.meta'))
    icons = ROOT / 'Assets/_Project/Resources/UI/RoleSkillIcons'
    for source in [icons.with_suffix('.meta'), *icons.glob('*')]:
        destination = STAGE / source.relative_to(ROOT)
        destination.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(source, destination)
    for name in ('ValidateRoleSkills.cs', 'WindowsServerBuild.cs'):
        shutil.copy2(ROOT / 'Tools/pc' / name, STAGE / 'Assets/Editor' / name)
    server = json.loads((ROOT / 'outputs/role-skills-audit/server-config.json').read_text(encoding='utf-8'))
    profiles = json.loads((ROOT / 'outputs/role-skills-audit/role-skill-slots.json').read_text(encoding='utf-8'))
    fixture = {'profiles': profiles, 'catalog': server['/npc/config/list']['body']['data'],
               'buffs': server['/idle-adventure/buff-presets']['body']['data']}
    (STAGE / 'Assets/Editor/RoleSkillsFixture.json').write_text(json.dumps(fixture, ensure_ascii=False), encoding='utf-8')
    profile = json.loads((BASELINE / 'release-profile.json').read_text())
    profile['outputDirectory'] = str(release / 'Player')
    profile['roleSkillChecks'] = True
    for path in (release / 'release-profile.json', STAGE / 'ProjectSettings/WindowsRelease.json'):
        path.write_text(json.dumps(profile, indent=2), encoding='utf-8')
    (release / 'source-snapshot.json').write_text(json.dumps(snapshots, indent=2), encoding='utf-8')
    shutil.copy2(BASELINE / 'audio-polish.json', release / 'audio-polish.json')
    rerun = {'runtime-check.json', 'role-skills-check.json', 'role-portrait-placement-check.json', 'validation-provenance.json'}
    reports = []
    for source in (BASELINE / 'Checks').iterdir():
        if source.suffix not in ('.json', '.log') or source.name in rerun:
            continue
        shutil.copy2(source, checks / source.name)
        reports.append({'name': source.name, 'source': source.relative_to(ROOT).as_posix(),
                        'sha256': hashlib.sha256(source.read_bytes()).hexdigest(), 'reused': True})
    (checks / 'validation-provenance.json').write_text(json.dumps({
        'baseline': BASELINE.relative_to(ROOT).as_posix(), 'changedRuntimeSources': changed,
        'reason': 'Role skill UI, descriptions and new icons only. Re-run actual role panel, modal raycasts, live-config-derived descriptions and role platform regression; retain unchanged subsystem evidence.',
        'reports': reports}, indent=2), encoding='utf-8')
    print('Prepared', LABEL, 'with', len(changed), 'runtime scripts and 12 skill icons.')


if __name__ == '__main__':
    main()
