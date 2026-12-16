import hashlib
import json
from pathlib import Path
import shutil

ROOT = Path(__file__).resolve().parents[2]
LABEL = '20261207-PC-RolePortraitPlatform'
BASELINE = ROOT / 'Builds/PC/20261207-PC-WhaleBeamBackstab'
STAGE = ROOT / 'Builds/PC/20261202-PC-Server/Staging'


def main():
    release = ROOT / 'Builds/PC' / LABEL
    checks = release / 'Checks'
    checks.mkdir(parents=True, exist_ok=True)
    previous = {record['path']: record['sha256'] for record in json.loads((BASELINE/'source-snapshot.json').read_text())}
    snapshots = [{'path':path.relative_to(ROOT).as_posix(),'sha256':hashlib.sha256(path.read_bytes()).hexdigest()} for path in sorted((ROOT/'Assets').rglob('*.cs'))]
    changed = [record['path'] for record in snapshots if previous.get(record['path']) != record['sha256']]
    expected = {'HomePageUIRolePanel.cs','RolePortraitAnimation.cs','RoleDetailPortraitArt.cs'}
    if {Path(path).name for path in changed} != expected:
        raise RuntimeError('Unexpected source changes: '+str(changed))
    for relative in changed:
        shutil.copy2(ROOT/relative,STAGE/relative)
    for relative in ('Assets/_Imported/weijun-game-project/Assets/Scripts/UI/HomePageBookView.cs',
                     'Assets/_Project/Resources/IdleAdventureUI/FormationBook/Decor.png'):
        shutil.copy2(ROOT/relative,STAGE/relative)
    preview_root = ROOT/'Assets/_Project/Resources/UI/RolePortraitPreviews'
    for source in [preview_root.with_suffix('.meta'),*preview_root.glob('*')]:
        target = STAGE/source.relative_to(ROOT)
        target.parent.mkdir(parents=True,exist_ok=True)
        shutil.copy2(source,target)
    for name in ('ValidateRolePortraitPlacement.cs','WindowsServerBuild.cs'):
        shutil.copy2(ROOT/'Tools/pc'/name,STAGE/'Assets/Editor'/name)
    shutil.copy2(ROOT/'Tools/pc/WindowsReleaseProbe.cs',STAGE/'Assets/_Project/Scripts/WindowsReleaseProbe.cs')
    profile = json.loads((BASELINE/'release-profile.json').read_text())
    profile['outputDirectory'] = str(release/'Player')
    profile['rolePortraitPlacementChecks'] = True
    for path in (release/'release-profile.json',STAGE/'ProjectSettings/WindowsRelease.json'):
        path.write_text(json.dumps(profile,indent=2),encoding='utf-8')
    (release/'source-snapshot.json').write_text(json.dumps(snapshots,indent=2),encoding='utf-8')
    shutil.copy2(BASELINE/'audio-polish.json',release/'audio-polish.json')
    rerun = {'runtime-check.json','role-portrait-placement-check.json','home-text-edge-check.json','summon-boss-check.json','validation-provenance.json'}
    reports = []
    for source in (BASELINE/'Checks').iterdir():
        if source.suffix not in ('.json','.log') or source.name in rerun: continue
        shutil.copy2(source,checks/source.name)
        reports.append({'name':source.name,'source':source.relative_to(ROOT).as_posix(),'sha256':hashlib.sha256(source.read_bytes()).hexdigest(),'reused':True})
    provenance = {'baseline':BASELINE.relative_to(ROOT).as_posix(),'reason':'Only role presentation and the enemy-preview decorative texture change. Homepage entry icon is preserved. Re-run actual role placement/switching, portraits/bosses and homepage text. Other unchanged modules retain baseline evidence.','changedRuntimeSources':changed,'reports':reports}
    (checks/'validation-provenance.json').write_text(json.dumps(provenance,indent=2),encoding='utf-8')
    print('Prepared',LABEL,'with',len(changed),'changed runtime scripts and 8 matching previews.')


if __name__ == '__main__':
    main()
