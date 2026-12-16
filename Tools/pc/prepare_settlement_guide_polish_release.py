import hashlib
import json
import shutil
import uuid
from pathlib import Path

ROOT=Path(__file__).resolve().parents[2]
BASE=ROOT/'Builds/PC/20261214-PC-ProtagonistSkillsRound'
RELEASE=ROOT/'Builds/PC/20261215-PC-SettlementGuidePolish'
STAGE=ROOT/'Builds/PC/20261202-PC-Server/Staging'
AUDIT=ROOT/'outputs/settlement-guide-polish-20261215'
RERUN={'guide-target-access-check.json','onboarding-flow-check.json','onboarding-pacing-check.json','supply-guide-check.json',
       'onboarding-battle-check.json','battle-guide-polish-check.json','reward-contract-check.json','runtime-check.json',
       'validation-provenance.json','build.log','player.log','settlement-guide-polish-check.json'}
TESTS=['ValidateGuideTargetAccess.cs','ValidateOnboardingFlow.cs','ValidateOnboardingFeatureFlow.cs','ValidatePublishedOnboarding.cs',
       'ValidateOnboardingPacing.cs','ValidateSupplyGuide.cs','ValidateOnboardingBattle.cs','ValidateBattleGuidePolish.cs',
       'ValidateSettlementGuidePolish.cs','ValidateRewardContracts.cs','WindowsServerBuild.cs']


def main():
    checks=RELEASE/'Checks';checks.mkdir(parents=True,exist_ok=True)
    old={r['path']:r['sha256'] for r in json.loads((BASE/'source-snapshot.json').read_text(encoding='utf8'))}
    current=[dict(path=p.relative_to(ROOT).as_posix(),sha256=hashlib.sha256(p.read_bytes()).hexdigest()) for p in sorted((ROOT/'Assets').rglob('*.cs'))]
    changed=[r['path'] for r in current if old.get(r['path'])!=r['sha256']]
    assert {Path(p).name for p in changed}=={'HomePageUI.cs','HomePageUIPlatformApi.cs','HomePageUIPlayerApi.cs','HomePageUIScenePanels.cs',
        'NotificationBadgeStyle.cs','PlayerOnboardingManager.cs','RewardDetailSheet.cs','LandInfoPanel.cs','PlayerOnboardingGameplayBridge.cs'},changed
    manifest=[]
    for rel in changed:
        source=ROOT/rel;meta=Path(str(source)+'.meta')
        if not meta.exists():meta.write_text(f'fileFormatVersion: 2\nguid: {uuid.uuid4().hex}\n',encoding='utf8')
        for path in (source,meta):
            dest=STAGE/path.relative_to(ROOT);dest.parent.mkdir(parents=True,exist_ok=True);shutil.copy2(path,dest)
        manifest.append(dict(path=rel,beforeSha256=old.get(rel),sha256=hashlib.sha256(source.read_bytes()).hexdigest()))
    (AUDIT/'change-manifest.json').write_text(json.dumps(manifest,indent=2),encoding='utf8')
    (RELEASE/'source-snapshot.json').write_text(json.dumps(current,indent=2),encoding='utf8')
    profile=json.loads((BASE/'release-profile.json').read_text(encoding='utf8'))
    profile.update(outputDirectory=str(RELEASE/'Player'),sourceBaseline=BASE.name,settlementGuidePolishChecks=True)
    for path in (RELEASE/'release-profile.json',STAGE/'ProjectSettings/WindowsRelease.json'):
        path.write_text(json.dumps(profile,indent=2),encoding='utf8')
    for name in TESTS:shutil.copy2(ROOT/'Tools/pc'/name,STAGE/'Assets/Editor'/name)
    reports=[]
    for path in (BASE/'Checks').iterdir():
        if path.suffix not in ('.json','.log') or path.name in RERUN:continue
        shutil.copy2(path,checks/path.name);reports.append(dict(name=path.name,source=path.relative_to(ROOT).as_posix(),reused=True))
    (checks/'validation-provenance.json').write_text(json.dumps(dict(baseline=BASE.name,changedRuntimeSources=changed,reports=reports,
        reason='Rerun actual guide flow, modal closing, supply, reward windows and notifications. Other unchanged subsystem reports are inherited explicitly.'),indent=2),encoding='utf8')
    shutil.copy2(BASE/'audio-polish.json',RELEASE/'audio-polish.json')
    print('Prepared',RELEASE.name,'runtime files',len(changed))


if __name__=='__main__':main()
