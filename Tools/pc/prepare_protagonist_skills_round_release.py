import hashlib
import json
from pathlib import Path
import shutil
import uuid

ROOT = Path(__file__).resolve().parents[2]
BASE = ROOT / 'Builds/PC/20261214-PC-OnboardingPacing'
RELEASE = ROOT / 'Builds/PC/20261214-PC-ProtagonistSkillsRound'
STAGE = ROOT / 'Builds/PC/20261202-PC-Server/Staging'
AUDIT = ROOT / 'outputs/protagonist-skills-round-20261214'
RERUN = {'role-skills-check.json','battle-round-check.json','battle-speed-check.json','onboarding-battle-check.json',
         'runtime-check.json','validation-provenance.json','build.log','player.log'}


def main():
    checks=RELEASE/'Checks'; checks.mkdir(parents=True,exist_ok=True)
    previous={r['path']:r['sha256'] for r in json.loads((BASE/'source-snapshot.json').read_text(encoding='utf8'))}
    current=[dict(path=p.relative_to(ROOT).as_posix(),sha256=hashlib.sha256(p.read_bytes()).hexdigest()) for p in sorted((ROOT/'Assets').rglob('*.cs'))]
    changed=[r['path'] for r in current if previous.get(r['path'])!=r['sha256']]
    assert {Path(p).name for p in changed} == {'RoleSkillPresentation.cs','HomePageUIRoleSkills.cs','BattleRoundAnnouncement.cs','IdleAdventureModeController.cs'},changed
    resources=[r['path'] for r in json.loads((AUDIT/'art-import.json').read_text())]
    files=[]
    for relative in changed+resources:
        source=ROOT/relative; meta=Path(str(source)+'.meta')
        if not meta.exists():meta.write_text(f'fileFormatVersion: 2\nguid: {uuid.uuid4().hex}\n',encoding='utf8')
        for path in (source,meta):
            dest=STAGE/path.relative_to(ROOT);dest.parent.mkdir(parents=True,exist_ok=True);shutil.copy2(path,dest)
            files.append(path.relative_to(ROOT).as_posix())
    folder='Assets/_Project/Resources/UI/BattleRound.meta'
    shutil.copy2(ROOT/folder,STAGE/folder);files.append(folder)
    for name in ('ValidateRoleSkills.cs','ValidateBattleRound.cs','ValidateBattleSpeed.cs','ValidateOnboardingBattle.cs','WindowsServerBuild.cs'):
        shutil.copy2(ROOT/'Tools/pc'/name,STAGE/'Assets/Editor'/name)
    shutil.copy2(ROOT/'Tools/pc/WindowsReleaseProbe.cs',STAGE/'Assets/_Project/Scripts/WindowsReleaseProbe.cs')
    # Keep established role fixtures, refreshing both protagonists from today's
    # GET responses. Moyuan isn't owned by the saved account; its preview uses
    # catalogue identity plus the matching server skill definitions.
    old=json.loads((ROOT/'outputs/role-skills-audit/role-skill-slots.json').read_text(encoding='utf8'))
    live=json.loads((AUDIT/'live-config.json').read_text(encoding='utf8'))
    profiles=[p for p in old if p['definition_id'] not in (3001,400004)]
    profiles += [p for p in live['profiles']['data'] if p['definition_id'] == 3001]
    skills={s['skill_key']:s for s in live['skills']['data']}
    catalog=live['catalog']['data']
    moyuan=next(c for c in catalog if c['npcId']==400004)
    profiles.append(dict(definition_id=400004,attribute_type=moyuan['combatAttribute'],skill_slots=[
        dict(slot_index=i,skill=skills[k]) for i,k in enumerate(['moyuan_power_strike','moyuan_heavy_strike'])]))
    original=json.loads((ROOT/'outputs/role-skills-audit/server-config.json').read_text(encoding='utf8'))
    fixture=dict(profiles=profiles,catalog=catalog,buffs=original['/idle-adventure/buff-presets']['body']['data'],skills=live['skills']['data'])
    (STAGE/'Assets/Editor/RoleSkillsFixture.json').write_text(json.dumps(fixture,ensure_ascii=False),encoding='utf8')
    profile=json.loads((BASE/'release-profile.json').read_text(encoding='utf8'))
    profile.update(outputDirectory=str(RELEASE/'Player'),sourceBaseline=BASE.name,battleRoundChecks=True)
    for p in (RELEASE/'release-profile.json',STAGE/'ProjectSettings/WindowsRelease.json'):p.write_text(json.dumps(profile,indent=2),encoding='utf8')
    (RELEASE/'source-snapshot.json').write_text(json.dumps(current,indent=2),encoding='utf8')
    shutil.copy2(BASE/'audio-polish.json',RELEASE/'audio-polish.json')
    reports=[]
    for p in (BASE/'Checks').iterdir():
        if p.suffix not in ('.json','.log') or p.name in RERUN:continue
        shutil.copy2(p,checks/p.name)
        reports.append(dict(name=p.name,source=p.relative_to(ROOT).as_posix(),reused=True))
    (checks/'validation-provenance.json').write_text(json.dumps(dict(baseline=BASE.name,changedRuntimeSources=changed,reports=reports,
        reason='Rerun role skill windows, new round lifecycle, battle speed and onboarding battle regression. Unchanged subsystem reports retain baseline provenance.',
        roleFixture='Existing other-role fixture; current GET-derived protagonist definitions/catalogue. No live battle or account progression.'),indent=2),encoding='utf8')
    manifest=[dict(path=p,sha256=hashlib.sha256((ROOT/p).read_bytes()).hexdigest(),beforeSha256=previous.get(p)) for p in files]
    (AUDIT/'change-manifest.json').write_text(json.dumps(manifest,indent=2),encoding='utf8')
    print('Prepared',RELEASE.name,'runtime files',len(changed),'sprites',len(resources))


if __name__=='__main__':main()
