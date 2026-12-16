import argparse
import hashlib
import json
import shutil
import zipfile
from pathlib import Path

from prepare_windows_release import ROOT, enemy_texture_metadata


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--label", default="20261203-PC-VisualFix")
    parser.add_argument("--work-time", action="store_true")
    parser.add_argument("--broadcast", action="store_true")
    parser.add_argument("--text-edges", action="store_true")
    parser.add_argument("--backgrounds", action="store_true")
    parser.add_argument("--bubble-placement", action="store_true")
    parser.add_argument("--onboarding-battle", action="store_true")
    parser.add_argument("--stage-end-reward", action="store_true")
    parser.add_argument("--ui-frame-cleanup", action="store_true")
    parser.add_argument("--land-drag", action="store_true")
    parser.add_argument("--construction-focus", action="store_true")
    parser.add_argument("--supply-guide", action="store_true")
    parser.add_argument("--guide-targets", action="store_true")
    parser.add_argument("--button-audio", action="store_true")
    args = parser.parse_args()
    if Path(args.label).name != args.label or args.label in (".", ".."):
        raise SystemExit("Delivery label must be a single folder name")
    delivery = Path("D:/ShuYuMengXing/Updates") / args.label
    if not (delivery / "package-manifest.json").is_file():
        raise SystemExit("Validated PC delivery must exist first")
    review_enabled = json.loads((ROOT / "Builds/PC" / args.label / "release-profile.json").read_text(encoding="utf-8")).get("guideMusicReviewChecks", False)
    boss_enabled = json.loads((ROOT / "Builds/PC" / args.label / "release-profile.json").read_text(encoding="utf-8")).get("summonBossChecks", False)
    speed_enabled = json.loads((ROOT / "Builds/PC" / args.label / "release-profile.json").read_text(encoding="utf-8")).get("battleSpeedChecks", False)
    release_profile = json.loads((ROOT / "Builds/PC" / args.label / "release-profile.json").read_text(encoding="utf-8"))
    reward_contracts_enabled = release_profile.get("rewardContractChecks", False)
    reward_text_enabled = args.label == "20261209-PC-RewardText"
    stage_preview_enabled = release_profile.get("stageRewardPreviewChecks", False)
    reward_layout_enabled = args.label in ("20261209-PC-RewardLayout", "20261209-PC-RewardLayoutPaper", "20261209-PC-RewardProbabilityCorner", "20261209-PC-RewardTaskMoyuan", "20261209-PC-SummonRewardPolish")
    role_equipment_enabled = args.label == "20261209-PC-RoleEquipmentPolish" or reward_contracts_enabled
    pity_enabled = args.label == "20261209-PC-SummonPity" or role_equipment_enabled
    panel_audio_enabled = args.label in ("20261208-PC-PanelButtonAudio", "20261208-PC-PanelButtonSoft") or pity_enabled
    polish_enabled = args.label == "20261208-PC-ProductionPolish" or panel_audio_enabled
    summary_enabled = args.label == "20261208-PC-ProductionSummary" or polish_enabled
    progress_enabled = args.label == "20261208-PC-ProductionProgress" or summary_enabled
    land_layout_enabled = args.label == "20261208-PC-LandPanelLayout" or progress_enabled
    production_enabled = args.label == "20261207-PC-BuildingProduction" or land_layout_enabled
    skills_enabled = args.label == "20261207-PC-RoleSkills" or production_enabled
    skip_enabled = args.label == "20261207-PC-SummonSkip" or skills_enabled
    role_enabled = args.label == "20261207-PC-RolePortraitPlatform" or skip_enabled
    whale_enabled = args.label == "20261207-PC-WhaleBeamBackstab" or role_enabled
    role_files = [
        "Assets/_Imported/weijun-game-project/Assets/Scripts/UI/" + name + ".cs" for name in
        ("HomePageUIRolePanel", "RolePortraitAnimation", "RoleDetailPortraitArt")
    ] + [
        "Assets/_Project/Resources/UI/RolePortraitPreviews.meta",
        "Assets/_Project/Resources/IdleAdventureUI/FormationBook/Decor.png",
        "Tools/Art/remove_enemy_preview_emblem.py", "outputs/role-portrait-audit/enemy-decor-original.png",
        "outputs/role-portrait-audit/enemy-emblem-check.json",
        "Tools/Animation/export_portrait_previews.py", "Tools/pc/ValidateRolePortraitPlacement.cs",
        "Tools/pc/prepare_role_portrait_release.py", "Tools/pc/prepare_visual_fix.py",
        "Tools/pc/WindowsReleaseProbe.cs", "Tools/pc/package_windows_release.py", "Tools/pc/package_visual_fix_source.py",
        "Docs/角色平台与切换修复-20261207.md",
    ]
    if role_enabled:
        role_files += [path.relative_to(ROOT).as_posix() for path in (ROOT / "Assets/_Project/Resources/UI/RolePortraitPreviews").glob("*.png")]
    whale_files = [
        "Assets/_Project/Scripts/Animation/BattleActionEffects.cs",
        "Assets/_Project/Scripts/Animation/BattleActorAnimation.cs",
        "Assets/_Project/Scripts/Animation/BattleEffectDefinition.cs",
        "Assets/_Project/Scripts/IdleAdventure/UI/IdleAdventureActorView.cs",
        "Assets/_Project/Resources/BattleAnimations/Enemies/Bosses/BossWhale/BossWhale_AtomicBreath.asset",
        "Assets/_Project/Resources/BattleAnimations/Enemies/Bosses/BossWhale/BossWhale_AtomicBreath_Effect_Binding.asset",
        "Tools/Animation/audit_whale_beam.py", "Tools/Animation/refine_boss_bindings.py",
        "Tools/pc/ValidateSummonBoss.cs", "Tools/pc/ValidateWhaleAssassin.cs",
        "Tools/pc/WindowsReleaseProbe.cs", "Tools/pc/prepare_visual_fix.py", "Tools/pc/package_visual_fix_source.py",
        "Tools/pc/WindowsServerBuild.cs",
        "Docs/鲸鱼光束与刺客背刺血条-20261207.md",
    ]
    speed_files = [
        "Assets/_Project/Scripts/BattlePresentation/" + name + ".cs" for name in
        ("BattlePlaybackClock", "BattleAnimationAudio", "BattleActorHitVisual", "BattleDamageNumbers", "BattleHealthBar", "BattleImpactShake", "BattleSceneAnimation")
    ] + [
        "Assets/_Project/Scripts/Animation/BattleActorAnimation.cs",
        "Assets/_Project/Scripts/IdleAdventure/Core/IdleAdventureModeController.cs",
        "Assets/_Project/Scripts/UI/CharacterIdleImage.cs",
        "Tools/pc/ValidateBattleSpeed.cs", "Tools/pc/ValidateBattleAudio.cs", "Tools/pc/WindowsReleaseProbe.cs",
        "Tools/pc/WindowsServerBuild.cs",
        "Tools/pc/prepare_visual_fix.py", "Tools/pc/package_windows_release.py", "Tools/pc/package_visual_fix_source.py",
        "Docs/闯关二倍速-20261207.md",
    ]
    files = [
        "Assets/_Project/Scripts/BattlePresentation/BattleDamageNumbers.cs",
        "Assets/_Project/Scripts/Land/LandSceneAnimation.cs",
        "Assets/_Imported/weijun-game-project/Assets/Scripts/UI/RoleFragmentArt.cs",
        "Assets/_Imported/weijun-game-project/Assets/Scripts/UI/HomePageScenePanel.cs",
        "Assets/_Imported/weijun-game-project/Assets/Scripts/UI/HomePageUISummonBook.cs",
        "Assets/_Imported/weijun-game-project/Assets/Scripts/UI/SummonRevealPlayer.cs",
        "Docs/PC显示修复-20261203.md",
        "Docs/PC服务器版打包.md",
    ]
    skip_files = [
        "Assets/_Imported/weijun-game-project/Assets/Scripts/UI/SummonRevealPlayer.cs",
        "Tools/pc/ValidateSummonSkip.cs", "Tools/pc/prepare_summon_skip_release.py",
        "Tools/pc/WindowsServerBuild.cs", "Tools/pc/package_windows_release.py", "Tools/pc/package_visual_fix_source.py",
        "Docs/抽奖动画跳过-20261207.md",
    ]
    if skip_enabled:
        files += skip_files
    skill_files = [
        "Assets/_Imported/weijun-game-project/Assets/Scripts/UI/" + name + ".cs" for name in
        ("HomePageUIRolePanel", "HomePageUIRoleSkills", "RoleSkillView", "RoleSkillPresentation")
    ] + [
        "Assets/_Project/Resources/UI/RoleSkillIcons.meta", "Tools/Art/import_role_skill_icons.py",
        "Tools/pc/ValidateRoleSkills.cs", "Tools/pc/prepare_role_skill_release.py", "Tools/pc/WindowsServerBuild.cs",
        "Tools/pc/package_windows_release.py", "Tools/pc/package_visual_fix_source.py", "Docs/角色技能图标与说明-20261207.md",
        "outputs/role-skills-audit/icon-import.json", "outputs/role-skills-audit/server-config.json",
        "outputs/role-skills-audit/role-skill-slots.json", "outputs/role-skills-audit/skill-icons-overview.jpg",
    ]
    if skills_enabled:
        skill_files += [path.relative_to(ROOT).as_posix() for path in (ROOT / "Assets/_Project/Resources/UI/RoleSkillIcons").glob("*.png")]
        files += skill_files
    production_files = [
        "Assets/_Project/Scripts/Map/MapManager.cs", "Assets/_Project/Scripts/Land/LandSlotController.cs",
        "Assets/_Project/Scripts/NPCs/NpcConfig.cs", "Assets/_Project/Scripts/NPCs/NpcManager.cs",
        "Assets/_Project/Scripts/UI/LandInfoPanel.cs", "Assets/_Project/Scripts/Networking/BackendGameService.cs",
        "Tools/pc/ValidateBuildingProduction.cs", "Tools/pc/prepare_building_production_release.py",
        "Tools/pc/WindowsServerBuild.cs", "Tools/pc/package_windows_release.py", "Tools/pc/package_visual_fix_source.py",
        "Docs/建筑产出浮标与入驻头像修复-20261207.md",
    ]
    if production_enabled:
        files += production_files
    land_layout_files = [
        "Assets/_Project/Scripts/UI/LandInfoPanel.cs", "Assets/_Project/Scripts/UI/LandPanelPlacement.cs",
        "Assets/Resources/UI/LandInfoPanelCompact.png", "Tools/Art/simplify_land_panel.py",
        "Tools/pc/ValidateLandPanelLayout.cs", "Tools/pc/prepare_land_panel_release.py",
        "Tools/pc/WindowsServerBuild.cs", "Tools/pc/package_windows_release.py", "Tools/pc/package_visual_fix_source.py",
        "outputs/land-panel-layout/asset-check.json", "Docs/地块面板精简与按钮避让-20261208.md",
    ]
    if land_layout_enabled:
        files += land_layout_files
    progress_files = [
        "Assets/_Project/Scripts/UI/LandInfoPanel.cs", "Assets/_Project/Scripts/UI/LandInfoPanelProduction.cs",
        "Assets/_Project/Scripts/UI/LandProductionProgress.cs", "Assets/_Project/Scripts/Land/LandSlotController.cs",
        "Assets/Resources/UI/LandInfoPanelProduction.png", "Tools/Art/merge_land_panel.py",
        "Tools/pc/ValidateProductionProgress.cs", "Tools/pc/ValidateLandPanelLayout.cs",
        "Tools/pc/prepare_production_progress_release.py", "Tools/pc/WindowsServerBuild.cs",
        "Tools/pc/package_windows_release.py", "Tools/pc/package_visual_fix_source.py",
        "outputs/land-production-progress/asset-check.json", "Docs/地块生产合并与进度条-20261208.md",
    ]
    if progress_enabled:
        files += progress_files
    summary_files = [
        "Assets/_Project/Scripts/UI/LandInfoPanel.cs", "Assets/_Project/Scripts/UI/LandInfoPanelProduction.cs",
        "Tools/pc/ValidateProductionProgress.cs", "Tools/pc/prepare_production_progress_release.py",
        "Tools/pc/package_windows_release.py", "Tools/pc/package_visual_fix_source.py",
        "Docs/生产信息整合-20261208.md",
    ]
    if summary_enabled:
        files += summary_files
    polish_files = [
        "Assets/_Project/Scripts/UI/LandInfoPanel.cs", "Assets/_Project/Scripts/UI/LandInfoPanelProduction.cs",
        "Tools/pc/ValidateProductionProgress.cs", "Tools/pc/prepare_production_progress_release.py",
        "Tools/pc/package_windows_release.py", "Tools/pc/package_visual_fix_source.py", "Tools/pc/prune_pc_releases.ps1",
        "Docs/生产面板美术优化-20261208.md",
    ]
    if polish_enabled:
        files += polish_files
    panel_audio_files = [
        "Assets/Editor/GameContentBuild.cs", "Assets/_Project/Scripts/Content/UiButtonSoundScope.cs",
        "Assets/_Project/Scripts/Audio/UiButtonAudio.cs", "Assets/_Project/Scripts/Audio/UiButtonAudioTarget.cs",
        "Assets/_Project/Scripts/Audio/SceneBackgroundMusic.cs", "Assets/_Project/Scripts/UI/ReturnToHomeButton.cs",
        "Assets/_Project/Scripts/UI/ProductionWorkTimePanel.cs", "Assets/_Project/Scripts/Resources/SimulationResourceBar.cs",
        "Assets/_Project/Scripts/IdleAdventure/UI/IdleAdventureStartPanel.cs",
        "Assets/_Imported/weijun-game-project/Assets/Scripts/UI/HomePageBookView.cs",
        "Assets/_Imported/weijun-game-project/Assets/Scripts/UI/HomeModeEntryClickTarget.cs",
        "Assets/_Imported/weijun-game-project/Assets/Scripts/UI/BuildSceneHomeNavigation.cs",
        "Assets/_Project/Resources/Audio/UI/ButtonClickPanel.wav",
        "Tools/pc/prepare_panel_button_audio.py", "Tools/pc/prepare_panel_audio_release.py",
        "Tools/pc/ValidateButtonAudio.cs", "Tools/pc/ValidateButtonAudioRouting.cs",
        "Tools/pc/WindowsServerBuild.cs", "Tools/pc/WindowsReleaseProbe.cs",
        "Tools/pc/package_windows_release.py", "Tools/pc/package_visual_fix_source.py",
        "outputs/panel-button-audio/audio-match.json", "Docs/双按钮音效与响度匹配-20261208.md",
    ]
    if panel_audio_enabled:
        files += panel_audio_files
    pity_files = [
        "Assets/_Imported/weijun-game-project/Assets/Scripts/UI/HomePageUIPlayerApi.cs",
        "Assets/_Imported/weijun-game-project/Assets/Scripts/UI/HomePageUISummonBook.cs",
        "Assets/_Imported/weijun-game-project/Assets/Scripts/UI/HomePageUISummonPity.cs",
        "Tools/pc/ValidateSummonPity.cs", "Tools/pc/prepare_summon_pity_release.py", "Tools/pc/inspect_summon_pity.py",
        "Tools/pc/WindowsServerBuild.cs", "Tools/pc/package_windows_release.py", "Tools/pc/package_visual_fix_source.py",
        "Tools/content/tests/CardDrawRecoveryHarness.cs", "Tools/content/tests/check_card_draw_recovery.py",
        "Docs/召唤保底剩余次数-20261209.md",
    ]
    if pity_enabled:
        files += pity_files
    role_equipment_files = [
        "Assets/_Imported/weijun-game-project/Assets/Scripts/UI/" + name + ".cs" for name in
        ("RolePortraitAnimation", "HomePageUIRolePanel", "HomePageUIEquipmentPanel", "HomePageUIPresentation")
    ] + [
        "Tools/pc/ValidateRoleEquipment.cs", "Tools/pc/ValidateRolePortraitPlacement.cs",
        "Tools/pc/prepare_role_equipment_release.py", "Tools/pc/WindowsServerBuild.cs",
        "Tools/pc/package_windows_release.py", "Tools/pc/package_visual_fix_source.py",
        "Docs/角色待机大小与装备信息精简-20261209.md",
    ]
    if role_equipment_enabled:
        files += role_equipment_files
    contract_files = []
    polish_notes = "Docs/抽奖跳过奖励标题与墨滴音效-20261209.md"
    baseline_paths = set()
    if reward_contracts_enabled:
        release = ROOT / "Builds/PC" / args.label
        contract_files = json.loads((release / "Checks/validation-provenance.json").read_text(encoding="utf-8"))["changedRuntimeSources"]
        contract_files += ["Assets/_Project/Resources/UI/EquipmentAssetIcons.asset",
                           "Tools/pc/ValidateRewardContracts.cs", "Tools/pc/prepare_reward_contract_release.py",
                           "Tools/pc/prepare_equipment_icons.py", "Tools/content/tests/check_card_draw_recovery.py",
                           "Docs/奖励接口与面板接入-20261209.md"]
        contract_files += [p.relative_to(ROOT).as_posix() for p in (ROOT / "Tools/pc").glob("*") if p.is_file()]
        if release_profile.get('summonRewardPolishChecks'):
            contract_files += ['Assets/_Project/Resources/Audio/UI/ButtonClickPanel.wav', polish_notes]
        if args.label == '20261209-PC-RewardTaskMoyuan':
            contract_files += ['Assets/_Project/Resources/UI/SummonBook/MoyuanFragmentIcons.png',
                              'Tools/Art/build_moyuan_fragment.py', 'Tools/content/ValidateTaskPanelInteraction.cs',
                              'Docs/奖励归属与任务滚动墨渊修复-20261209.md']
        if reward_text_enabled:
            contract_files += ["Docs/奖励详情文案调整-20261209.md"]
        if stage_preview_enabled:
            contract_files += ["Assets/_Imported/weijun-game-project/link.xml", "Assets/_Project/Resources/CharacterAppearanceCatalog.asset",
                               "Assets/_Project/Art/UI/角色/头像/男主.png", "Docs/备战关卡奖励图标与概率-20261209.md"]
        if reward_layout_enabled:
            contract_files += ["Docs/奖励双行与角标重排-20261209.md"]
        baseline_zip = delivery.parent / release_profile.get("sourceBaseline", "20261209-PC-RoleEquipmentPolish") / "Unity源码修复补充-20261209.zip"
        with zipfile.ZipFile(baseline_zip) as archive:
            baseline_paths = {record["path"] for record in json.loads(archive.read("源码文件清单.json"))}
        if release_profile.get('profileEquipmentMoyuanChecks'):
            provenance = json.loads((release / 'Checks/validation-provenance.json').read_text(encoding='utf8'))
            contract_files += provenance['changedAssets'] + [
                'Tools/Animation/import_moyuan.py', 'Tools/Animation/import_xiazhi.py', 'Tools/Animation/refine_protagonist_effects.py',
                'Tools/Animation/import_boss_portraits.py', 'Tools/Animation/import_scene_guard.py', 'Tools/Animation/import_minor_enemies.py',
                'Docs/角色布局双主角动画音效与背景-20261209.md',
                'outputs/audio-separation/protagonist-audio-check.json', 'outputs/audio-separation/separation-report.json',
                'outputs/moyuan-import-20261209/import-report.json', 'outputs/xiazhi-import-20261209/import-report.json',
                'outputs/background-compression-report.json']
        baseline_paths = {Path(relative).as_posix() for relative in baseline_paths}
        contract_files = sorted({Path(relative).as_posix() for relative in contract_files})
        files += sorted(baseline_paths) + contract_files
    if args.supply_guide:
        files += ["Assets/_Project/Scripts/UI/ProductionWorkTimePanel.cs",
                  "Assets/_Project/Scripts/UI/PlayerOnboardingGameplayBridge.cs",
                  "Assets/_Imported/weijun-game-project/Assets/Scripts/UI/PlayerOnboardingManager.cs",
                  "Docs/补充工时引导衔接修复-20261204.md"]
        supply_server_report = ROOT / "Builds/PC" / args.label / "Checks/supply-guide-server-check.json"
        if supply_server_report.is_file():
            files.append(supply_server_report.relative_to(ROOT).as_posix())
    if args.button_audio:
        files += ["Assets/_Project/Scripts/Audio/UiButtonAudio.cs",
                  "Assets/_Imported/weijun-game-project/Assets/Scripts/UI/HomeModeEntryClickTarget.cs",
                  "Assets/_Project/Scripts/Audio/UiButtonAudioTarget.cs",
                  "Assets/_Project/Scripts/Audio/SceneBackgroundMusic.cs",
                  "Assets/_Project/Resources/Audio/UI.meta",
                  "Assets/_Project/Resources/Audio/UI/ButtonClick.wav",
                  "Assets/Editor/GameContentBuild.cs",
                  "outputs/button-audio-audit/audio-check.json",
                  "Docs/按钮点击音效与音乐避让-20261204.md"]
    if args.guide_targets:
        files += ["Assets/_Imported/weijun-game-project/Assets/Scripts/UI/PlayerOnboardingTargetAccess.cs",
                  "Assets/_Imported/weijun-game-project/Assets/Scripts/UI/HomePageUIOnboardingNavigation.cs",
                  "Assets/_Imported/weijun-game-project/Assets/Scripts/UI/PlayerOnboardingManager.cs",
                  "Assets/_Project/Scripts/UI/ProductionWorkTimePanel.cs",
                  "Assets/_Project/Scripts/UI/LandInfoPanel.cs",
                  "Assets/_Project/Scripts/UI/LandSlotPurchasePanel.cs",
                  "Docs/引导弹窗遮挡与返回排查-20261204.md"]
    if args.construction_focus:
        files += ["Assets/_Project/Scripts/Map/MapCameraController.cs",
                  "Assets/_Project/Scripts/Map/MapManager.cs",
                  "Assets/_Project/Scripts/UI/PlayerOnboardingGameplayBridge.cs",
                  "Assets/_Project/Scripts/UI/LandInfoPanel.cs",
                  "Assets/_Project/Scripts/Networking/BackendGameService.cs",
                  "Assets/_Project/Scripts/Buildings/BuildingManager.cs",
                  "Assets/_Imported/weijun-game-project/Assets/Scripts/UI/PlayerOnboardingManager.cs",
                  "Docs/加速建造引导与经营镜头聚焦-20261204.md"]
    if args.land_drag:
        files += ["Assets/_Project/Scripts/Land/LandDragItem.cs",
                  "Assets/_Project/Scripts/Land/LandTypeIconCatalog.cs",
                  "Assets/_Project/Scripts/Land/LandPreview.cs",
                  "Assets/_Project/Scripts/UI/BuildPanelController.cs",
                  "Assets/_Project/Scripts/Buildings/BuildManager.cs",
                  "Assets/_Project/Scripts/UI/PlayerOnboardingGameplayBridge.cs",
                  "Assets/_Imported/weijun-game-project/Assets/Scripts/UI/PlayerOnboardingManager.cs",
                  "Docs/新手引导颜料罐拖拽修复-20261204.md"]
    if args.stage_end_reward:
        files += ["Assets/_Project/Scripts/IdleAdventure/UI/IdleAdventureStageEndPanel.cs",
                  "Assets/_Project/Scripts/IdleAdventure/UI/IdleAdventureDialogLayout.cs",
                  "Docs/闯关结算奖励界面修复-20261203.md"]
    if args.ui_frame_cleanup:
        files += [
            "Assets/_Imported/weijun-game-project/Assets/Scripts/UI/HomePageUI.cs",
            "Assets/_Imported/weijun-game-project/Assets/Scripts/UI/HomePageUIPresentation.cs",
            "Assets/_Imported/weijun-game-project/Assets/Scripts/UI/AnnouncementPanelView.cs",
            "Assets/_Project/Scripts/IdleAdventure/UI/IdleAdventureStartPreviewLayout.cs",
            "Tools/pc/ValidateUiBackplates.cs",
            "Tools/pc/audit_ui_backplates.py",
            "Docs/多余半透明框清理-20261204.md",
        ]
    if args.work_time:
        files += [
            "Assets/_Project/Scripts/UI/ProductionWorkTimePanel.cs",
            "Assets/_Project/Scripts/UI/GameplayPointerGuard.cs",
            "Assets/_Project/Scripts/Land/LandSlotController.cs",
            "Assets/_Project/Scripts/Map/MapCameraController.cs",
            "Assets/_Project/Scripts/Resources/ResourceBubbleController.cs",
            "Tools/content/tests/WorkTimeHarness.cs",
            "Tools/content/tests/check_work_time.py",
            "Tools/content/tests/ClientChannelHarness.cs",
            "Tools/content/tests/check_client_channels.py",
            "Docs/PC工时交互修复-20261203.md",
        ]
    if args.broadcast:
        files += [
            "Assets/_Imported/weijun-game-project/Assets/Scripts/UI/HomePageUIRealtime.cs",
            "Assets/_Imported/weijun-game-project/Assets/Scripts/UI/HomePageUIPlayerApi.cs",
            "Assets/_Imported/weijun-game-project/Assets/Scripts/UI/SummonBroadcastViewport.cs",
            "Docs/PC弹幕裁剪修复-20261203.md",
        ]
    if args.text_edges:
        files += [
            "Assets/_Imported/weijun-game-project/Assets/Scripts/UI/HomePageBookView.cs",
            "Docs/PC主页文字白边修复-20261203.md",
        ]
    if args.backgrounds:
        files.append("Docs/PC关卡背景清晰度修复-20261203.md")
    if args.bubble_placement:
        files += ["Assets/_Project/Scripts/Resources/ResourceBubbleController.cs",
                  "Assets/_Project/Scripts/Resources/ResourceBubblePlacement.cs",
                  "Docs/产出提示地块内定位修复-20261203.md"]
    if args.onboarding_battle:
        files += [
            "Assets/_Imported/weijun-game-project/Assets/Scripts/UI/PlayerOnboardingManager.cs",
            "Assets/_Imported/weijun-game-project/Assets/Scripts/UI/PlayerOnboardingPresentationFx.cs",
            "Assets/_Imported/weijun-game-project/Assets/Scripts/UI/HomePageUIOnboardingNavigation.cs",
            "Assets/_Imported/weijun-game-project/Assets/Scripts/UI/HomePageUIRolePanel.cs",
            "Assets/_Imported/weijun-game-project/Assets/Scripts/UI/HomePageUIPlayerApi.cs",
            "Assets/_Project/Scripts/UI/PlayerOnboardingGameplayBridge.cs",
            "Assets/_Project/Scripts/UI/LandInfoPanel.cs",
            "Assets/_Project/Scripts/UI/LandSlotPurchasePanel.cs",
            "Assets/_Project/Scripts/Animation/BattleActionEffects.cs",
            "Assets/_Project/Scripts/Animation/BattleActorAnimation.cs",
            "Assets/_Project/Scripts/Animation/BattleAnimationSequence.cs",
            "Assets/_Project/Scripts/BattlePresentation/BattleAnimationAudio.cs",
            "Assets/_Project/Scripts/Animation/BattleEffectDefinition.cs",
            "Assets/_Project/Scripts/Audio/SceneBackgroundMusic.cs",
            "Assets/_Project/Scripts/IdleAdventure/Core/IdleAdventureModeController.cs",
            "Assets/_Project/Scripts/IdleAdventure/UI/IdleAdventureActorView.cs",
            "Assets/_Project/Scripts/IdleAdventure/Combat/IdleAdventureBattleBuff.cs",
            "Assets/_Project/Scripts/Networking/BackendModels.cs",
            "Docs/引导重复与战斗表现修复-20261204.md",
            "Assets/_Project/Scripts/IdleAdventure/UI/IdleAdventureAfkRewardPanel.cs",
            "Assets/_Project/Scripts/IdleAdventure/Rewards/IdleAdventureAfkRewardSource.cs",
            "Docs/新手教程与战斗表现修复-20261203.md",
            "outputs/battle-polish-audit/audio-polish.json",
        ]
        server_report = ROOT / "Builds/PC" / args.label / "Checks/guard-server-check.json"
        if server_report.is_file():
            files.append(server_report.relative_to(ROOT).as_posix())
        effect_notes = ROOT / "Docs/紫袍法师与流星雨大小修复-20261203.md"
        if effect_notes.is_file():
            files.append(effect_notes.relative_to(ROOT).as_posix())
        files += [path.relative_to(ROOT).as_posix() for path in enemy_texture_metadata(ROOT)]
        animations = ROOT / "Assets/_Project/Resources/BattleAnimations"
        files += [path.relative_to(ROOT).as_posix() for folder in ("Characters", "Enemies", "Feedback")
                  for path in (animations / folder).rglob("*.asset")]
        files += [path.relative_to(ROOT).as_posix() for path in (animations / "Audio/Polished20261203").glob("*") if path.is_file()]
        for relative in ("Docs/战斗音效响度与降噪修复-20261203.md", "outputs/battle-polish-audit/audio-balance-sources.json",
                         "outputs/battle-polish-audit/audio-signal-check.json",
                         "outputs/battle-polish-audit/audio-polish-before-balance.json"):
            if (ROOT / relative).is_file():
                files.append(relative)
    review_notes = ROOT / "Docs/新手引导全流程复核与战斗音乐-20261204.md"
    if speed_enabled:
        files += speed_files
        files.append("Docs/Boss体型与阵型居中-20261207.md")
    if whale_enabled:
        files += whale_files
    if role_enabled:
        files += role_files
    if boss_enabled:
        for relative in ("Assets/_Project/Art/AnimationLibrary/BossPortrait20261204", "Assets/_Project/Resources/UI/RolePortraitAnimations",
                         "Assets/_Project/Resources/BattleAnimations/Enemies/Bosses", "Tools/Animation"):
            files += [item.relative_to(ROOT).as_posix() for item in (ROOT / relative).rglob("*") if item.is_file() and "__pycache__" not in item.parts]
            if (ROOT / (relative + ".meta")).is_file(): files.append(relative + ".meta")
        files += ["Assets/_Imported/weijun-game-project/Assets/Scripts/UI/" + name + ".cs" for name in
                  ("RolePortraitSequence", "RolePortraitAnimation", "HomePageUIRolePanel", "HomePageUIPlayerApi", "HomePageUICardDrawRecovery", "HomePageUIOnboardingNavigation")]
        files += ["Assets/_Project/Resources/BattleAnimationCatalog.asset", "Assets/_Project/Scripts/Animation/BattleAnimationCatalog.cs",
                  "Assets/_Project/Scripts/BattlePresentation/BattleDamagePlan.cs", "Assets/_Project/Scripts/Networking/BackendBattleActionJson.cs",
                  "Tools/content/tests/CardDrawRecoveryHarness.cs", "Tools/content/tests/check_card_draw_recovery.py",
                  "Docs/抽奖恢复与角色Boss动画-20261204.md", "outputs/boss-portrait-import/import-report.json", "outputs/boss-portrait-import/server-boss-mapping.json"]
        refinement_notes=ROOT / "Docs/角色展示与Boss技能属性修复-20261204.md"
        if refinement_notes.is_file():
            files.append(refinement_notes.relative_to(ROOT).as_posix())
            files += [item.relative_to(ROOT).as_posix() for item in (ROOT / "outputs/portrait-boss-refinement").glob("*") if item.suffix in (".json", ".png")]
    if review_enabled:
        files.append(review_notes.relative_to(ROOT).as_posix())
    files += [path.relative_to(ROOT).as_posix() for path in (ROOT / "Tools/pc").glob("*") if path.is_file()]
    boss_layout_notes=ROOT / "Docs/Boss体型与阵型居中-20261207.md"
    if args.label=="20261207-PC-BossScaleCenter":
        files.append(boss_layout_notes.relative_to(ROOT).as_posix())
    files = sorted({Path(relative).as_posix() for relative in files})
    files += [path + ".meta" for path in files if path.startswith("Assets/") and (ROOT / (path + ".meta")).is_file()]
    release_date = args.label.split("-", 1)[0]
    if len(release_date) != 8 or not release_date.isdigit():
        release_date = "20261203"
    archive_path = delivery / ("Unity源码修复补充-" + release_date + ".zip")
    missing = [relative for relative in sorted(set(files)) if not (ROOT / relative).is_file()]
    if missing:
        raise FileNotFoundError("Source supplement files are missing: " + ", ".join(missing))
    records = []
    with zipfile.ZipFile(archive_path, "x", zipfile.ZIP_DEFLATED, compresslevel=9) as archive:
        for relative in sorted(set(files)):
            source = ROOT / relative
            archive.write(source, relative)
            records.append({"path": relative, "sha256": hashlib.sha256(source.read_bytes()).hexdigest()})
        archive.writestr("源码文件清单.json", json.dumps(records, ensure_ascii=False, indent=2))
        archive.writestr("使用说明.txt", "这是 Unity 项目源码补充包，不是 PC 运行补丁。\n已直接修改当前 Unity 项目；此 ZIP 用于备份或同步另一份相同项目。请先备份再按相对路径合并。\n运行游戏请完整解压 ShuYuMengXing-PC-Server.zip，不要将源码复制进 PC 文件夹。\n")
    with zipfile.ZipFile(archive_path) as archive:
        if archive.testzip() is not None:
            raise SystemExit("Source ZIP integrity failure")
    if speed_enabled and not whale_enabled:
        shutil.copy2(ROOT / "Docs/闯关二倍速-20261207.md", delivery)
        speed_files += [relative + ".meta" for relative in speed_files if relative.startswith("Assets/") and (ROOT / (relative + ".meta")).is_file()]
        delta_path = delivery / "闯关二倍速本次修改补充-20261207.zip"
        with zipfile.ZipFile(delta_path, "x", zipfile.ZIP_DEFLATED, compresslevel=9) as archive:
            for relative in speed_files:
                archive.write(ROOT / relative, relative)
            archive.writestr("源码文件清单.json", json.dumps([record for record in records if record["path"] in speed_files], ensure_ascii=False, indent=2))
            archive.writestr("使用说明.txt", "闯关二倍速 Unity 源码补充，基于 20261207-PC-BossScaleCenter。当前 Unity 项目已修改，此包用于备份或同步相同基线项目。此包不是 PC 运行补丁；PC 请完整解压新版 PC 包。\n")
        with zipfile.ZipFile(delta_path) as archive:
            if archive.testzip() is not None:
                raise SystemExit("Battle speed supplement ZIP integrity failure")
    if whale_enabled and not role_enabled:
        shutil.copy2(ROOT / "Docs/鲸鱼光束与刺客背刺血条-20261207.md", delivery)
        whale_files += [relative + ".meta" for relative in whale_files if relative.startswith("Assets/") and (ROOT / (relative + ".meta")).is_file()]
        with zipfile.ZipFile(delivery / "鲸鱼光束与刺客血条本次修改补充-20261207.zip", "x", zipfile.ZIP_DEFLATED, compresslevel=9) as archive:
            for relative in whale_files:
                archive.write(ROOT / relative, relative)
            archive.writestr("源码文件清单.json", json.dumps([record for record in records if record["path"] in whale_files], ensure_ascii=False, indent=2))
            archive.writestr("使用说明.txt", "基于 20261207-PC-BattleDoubleSpeed 的 Unity 源码和资源补充。当前工作项目已修改，无需再次导入。此包不是 PC 运行补丁；运行请完整解压新版 PC 包。\n")
    if role_enabled and not skip_enabled:
        shutil.copy2(ROOT / "Docs/角色平台与切换修复-20261207.md", delivery)
        role_files += [relative + ".meta" for relative in role_files if relative.startswith("Assets/") and (ROOT / (relative + ".meta")).is_file()]
        with zipfile.ZipFile(delivery / "角色平台与切换本次修改补充-20261207.zip", "x", zipfile.ZIP_DEFLATED, compresslevel=9) as archive:
            for relative in sorted(set(role_files)):
                archive.write(ROOT / relative, relative)
            archive.writestr("源码文件清单.json", json.dumps([record for record in records if record["path"] in role_files], ensure_ascii=False, indent=2))
            archive.writestr("使用说明.txt", "基于 20261207-PC-WhaleBeamBackstab 的 Unity 源码及角色预览资源补充。当前工作项目已修改，无需再次导入。此包不是 PC 运行补丁；运行请完整解压新版 PC 包。\n")
    if skip_enabled and not skills_enabled:
        shutil.copy2(ROOT / "Docs/抽奖动画跳过-20261207.md", delivery)
        skip_files += [relative + ".meta" for relative in skip_files if relative.startswith("Assets/") and (ROOT / (relative + ".meta")).is_file()]
        delta_path = delivery / "抽奖跳过本次修改补充-20261207.zip"
        with zipfile.ZipFile(delta_path, "x", zipfile.ZIP_DEFLATED, compresslevel=9) as archive:
            for relative in sorted(set(skip_files)):
                archive.write(ROOT / relative, relative)
            archive.writestr("源码文件清单.json", json.dumps([record for record in records if record["path"] in skip_files], ensure_ascii=False, indent=2))
            archive.writestr("使用说明.txt", "基于 20261207-PC-RolePortraitPlatform 的 Unity 源码补充。当前工作项目已修改，无需再次导入。此包不是 PC 运行补丁；运行请完整解压新版 PC 包。\n")
        with zipfile.ZipFile(delta_path) as archive:
            if archive.testzip() is not None:
                raise SystemExit("Summon skip supplement ZIP integrity failure")
    if skills_enabled and not production_enabled:
        shutil.copy2(ROOT / "Docs/角色技能图标与说明-20261207.md", delivery)
        skill_files += [relative + ".meta" for relative in skill_files if relative.startswith("Assets/") and (ROOT / (relative + ".meta")).is_file()]
        delta_path = delivery / "角色技能本次修改补充-20261207.zip"
        with zipfile.ZipFile(delta_path, "x", zipfile.ZIP_DEFLATED, compresslevel=9) as archive:
            for relative in sorted(set(skill_files)):
                archive.write(ROOT / relative, relative)
            archive.writestr("源码文件清单.json", json.dumps([record for record in records if record["path"] in skill_files], ensure_ascii=False, indent=2))
            archive.writestr("使用说明.txt", "基于 20261207-PC-SummonSkip 的 Unity 源码与技能图标补充。当前工作项目已修改，无需再次导入。此包不是 PC 运行补丁；运行请完整解压新版 PC 包。\n")
        with zipfile.ZipFile(delta_path) as archive:
            if archive.testzip() is not None:
                raise SystemExit("Role skill supplement ZIP integrity failure")
    if production_enabled and not land_layout_enabled:
        shutil.copy2(ROOT / "Docs/建筑产出浮标与入驻头像修复-20261207.md", delivery)
        production_files += [relative + ".meta" for relative in production_files if relative.startswith("Assets/") and (ROOT / (relative + ".meta")).is_file()]
        with zipfile.ZipFile(delivery / "建筑产出与入驻本次修改补充-20261207.zip", "x", zipfile.ZIP_DEFLATED, compresslevel=9) as archive:
            for relative in sorted(set(production_files)):
                archive.write(ROOT / relative, relative)
            archive.writestr("源码文件清单.json", json.dumps([record for record in records if record["path"] in production_files], ensure_ascii=False, indent=2))
            archive.writestr("使用说明.txt", "基于 20261207-PC-RoleSkills 的 Unity 源码补充。当前 Unity 项目已直接修改，此包供备份或同步同基线项目，不需要重复导入。此包不是 PC 运行补丁；运行请完整解压新版 PC 包。\n")
    if land_layout_enabled and not progress_enabled:
        shutil.copy2(ROOT / "Docs/地块面板精简与按钮避让-20261208.md", delivery)
        shutil.copy2(ROOT / "Docs/建筑产出浮标与入驻头像修复-20261207.md", delivery)
        land_layout_files += [relative + ".meta" for relative in land_layout_files if relative.startswith("Assets/") and (ROOT / (relative + ".meta")).is_file()]
        with zipfile.ZipFile(delivery / "地块面板本次修改补充-20261208.zip", "x", zipfile.ZIP_DEFLATED, compresslevel=9) as archive:
            for relative in sorted(set(land_layout_files)):
                archive.write(ROOT / relative, relative)
            archive.writestr("源码文件清单.json", json.dumps([record for record in records if record["path"] in land_layout_files], ensure_ascii=False, indent=2))
            archive.writestr("使用说明.txt", "基于 20261207-PC-BuildingProduction 的 Unity 源码和界面素材补充。当前项目已修改，无需重复导入。此包不是 PC 运行补丁；PC 请使用完整新版包。\n")
    if progress_enabled and not summary_enabled:
        shutil.copy2(ROOT / "Docs/地块生产合并与进度条-20261208.md", delivery)
        shutil.copy2(ROOT / "Docs/建筑产出浮标与入驻头像修复-20261207.md", delivery)
        progress_files += [relative + ".meta" for relative in progress_files if relative.startswith("Assets/") and (ROOT / (relative + ".meta")).is_file()]
        with zipfile.ZipFile(delivery / "生产进度条本次修改补充-20261208.zip", "x", zipfile.ZIP_DEFLATED, compresslevel=9) as archive:
            for relative in sorted(set(progress_files)):
                archive.write(ROOT / relative, relative)
            archive.writestr("源码文件清单.json", json.dumps([record for record in records if record["path"] in progress_files], ensure_ascii=False, indent=2))
            archive.writestr("使用说明.txt", "基于 20261208-PC-LandPanelLayout 的 Unity 源码和界面素材补充。当前 Unity 项目已直接修改，无需重复导入；此包用于备份或同步同基线项目。运行 PC 请完整解压新版 PC 包。\n")
    if summary_enabled and not polish_enabled:
        shutil.copy2(ROOT / "Docs/生产信息整合-20261208.md", delivery)
        shutil.copy2(ROOT / "Docs/建筑产出浮标与入驻头像修复-20261207.md", delivery)
        summary_files += [relative + ".meta" for relative in summary_files if relative.startswith("Assets/") and (ROOT / (relative + ".meta")).is_file()]
        with zipfile.ZipFile(delivery / "生产信息整合本次修改补充-20261208.zip", "x", zipfile.ZIP_DEFLATED, compresslevel=9) as archive:
            for relative in sorted(set(summary_files)):
                archive.write(ROOT / relative, relative)
            archive.writestr("源码文件清单.json", json.dumps([record for record in records if record["path"] in summary_files], ensure_ascii=False, indent=2))
            archive.writestr("使用说明.txt", "基于 20261208-PC-ProductionProgress 的 Unity 源码补充。当前 Unity 项目已直接修改，无需重复导入；此包用于备份或同步同基线项目。运行 PC 请完整解压新版 PC 包。\n")
    if polish_enabled and not panel_audio_enabled:
        shutil.copy2(ROOT / "Docs/生产面板美术优化-20261208.md", delivery)
        shutil.copy2(ROOT / "Docs/建筑产出浮标与入驻头像修复-20261207.md", delivery)
        polish_files += [relative + ".meta" for relative in polish_files if relative.startswith("Assets/") and (ROOT / (relative + ".meta")).is_file()]
        with zipfile.ZipFile(delivery / "生产面板美术本次修改补充-20261208.zip", "x", zipfile.ZIP_DEFLATED, compresslevel=9) as archive:
            for relative in sorted(set(polish_files)):
                archive.write(ROOT / relative, relative)
            archive.writestr("源码文件清单.json", json.dumps([record for record in records if record["path"] in polish_files], ensure_ascii=False, indent=2))
            archive.writestr("使用说明.txt", "基于 20261208-PC-ProductionSummary 的 Unity 源码补充。当前 Unity 项目已修改，无需重复导入；此包用于备份或同步相同基线项目。运行 PC 请完整解压新版 PC 包。清理工具仅清理旧 PC 交付与 Player 目录，默认仅预览；-Apply 会实际删除，跳过运行中的版本。\n")
    if panel_audio_enabled and not pity_enabled:
        for name in ("双按钮音效与响度匹配-20261208.md", "生产面板美术优化-20261208.md", "建筑产出浮标与入驻头像修复-20261207.md"):
            shutil.copy2(ROOT / "Docs" / name, delivery)
        panel_audio_files += [relative + ".meta" for relative in panel_audio_files if relative.startswith("Assets/") and (ROOT / (relative + ".meta")).is_file()]
        delta_path = delivery / "双按钮音效本次修改补充-20261208.zip"
        with zipfile.ZipFile(delta_path, "x", zipfile.ZIP_DEFLATED, compresslevel=9) as archive:
            for relative in sorted(set(panel_audio_files)):
                archive.write(ROOT / relative, relative)
            archive.writestr("源码文件清单.json", json.dumps([record for record in records if record["path"] in panel_audio_files], ensure_ascii=False, indent=2))
            archive.writestr("使用说明.txt", "基于 20261208-PC-ProductionPolish 的双按钮音效 Unity 源码与资源补充。当前 Unity 项目已直接修改，无需重复导入。此包用于备份或同步相同基线项目；PC 运行请完整解压新版 PC 包。页面入口使用原声，面板内按钮使用调整后的墨滴声，一次点击只播放一种。具体响度见随包说明与测量报告。\n")
        with zipfile.ZipFile(delta_path) as archive:
            if archive.testzip() is not None:
                raise SystemExit("Panel audio supplement ZIP integrity failure")
    if pity_enabled and not role_equipment_enabled:
        for name in ("召唤保底剩余次数-20261209.md", "双按钮音效与响度匹配-20261208.md", "生产面板美术优化-20261208.md", "建筑产出浮标与入驻头像修复-20261207.md"):
            shutil.copy2(ROOT / "Docs" / name, delivery)
        pity_files += [relative + ".meta" for relative in pity_files if relative.startswith("Assets/") and (ROOT / (relative + ".meta")).is_file()]
        delta_path = delivery / "召唤保底本次修改补充-20261209.zip"
        with zipfile.ZipFile(delta_path, "x", zipfile.ZIP_DEFLATED, compresslevel=9) as archive:
            for relative in sorted(set(pity_files)):
                archive.write(ROOT / relative, relative)
            archive.writestr("源码文件清单.json", json.dumps([record for record in records if record["path"] in pity_files], ensure_ascii=False, indent=2))
            archive.writestr("使用说明.txt", "基于 20261208-PC-PanelButtonSoft 的召唤保底次数 Unity 源码补充。当前 Unity 项目已直接修改，无需重复导入。此包用于备份或同步相同基线项目，PC 运行请完整解压新版 PC 包。\n")
        with zipfile.ZipFile(delta_path) as archive:
            if archive.testzip() is not None:
                raise SystemExit("Summon pity supplement ZIP integrity failure")
    if role_equipment_enabled and not reward_contracts_enabled:
        for name in ("角色待机大小与装备信息精简-20261209.md", "召唤保底剩余次数-20261209.md", "双按钮音效与响度匹配-20261208.md", "生产面板美术优化-20261208.md", "建筑产出浮标与入驻头像修复-20261207.md"):
            shutil.copy2(ROOT / "Docs" / name, delivery)
        role_equipment_files += [relative + ".meta" for relative in role_equipment_files if relative.startswith("Assets/") and (ROOT / (relative + ".meta")).is_file()]
        delta_path = delivery / "角色待机与装备界面本次修改补充-20261209.zip"
        with zipfile.ZipFile(delta_path, "x", zipfile.ZIP_DEFLATED, compresslevel=9) as archive:
            for relative in sorted(set(role_equipment_files)):
                archive.write(ROOT / relative, relative)
            archive.writestr("源码文件清单.json", json.dumps([record for record in records if record["path"] in role_equipment_files], ensure_ascii=False, indent=2))
            archive.writestr("使用说明.txt", "基于 20261209-PC-SummonPity 的角色待机与装备界面 Unity 源码补充。当前 Unity 项目已直接修改，无需重复导入。此包用于备份或同步相同基线项目，PC 运行请完整解压新版 PC 包。\n")
        with zipfile.ZipFile(delta_path) as archive:
            if archive.testzip() is not None:
                raise SystemExit("Role equipment supplement ZIP integrity failure")
    if reward_contracts_enabled:
        for name in ("奖励接口与面板接入-20261209.md", "角色待机大小与装备信息精简-20261209.md", "召唤保底剩余次数-20261209.md", "双按钮音效与响度匹配-20261208.md", "生产面板美术优化-20261208.md", "建筑产出浮标与入驻头像修复-20261207.md"):
            shutil.copy2(ROOT / "Docs" / name, delivery)
        contract_files += [relative + ".meta" for relative in contract_files if relative.startswith("Assets/") and (ROOT / (relative + ".meta")).is_file()]
        delta_name = "奖励概率任务滚动墨渊本次修改补充-20261209.zip" if args.label == '20261209-PC-RewardTaskMoyuan' else "奖励双行与角标本次修改补充-20261209.zip" if reward_layout_enabled else "备战奖励图标与概率本次修改补充-20261209.zip" if stage_preview_enabled else "奖励详情文案本次修改补充-20261209.zip" if reward_text_enabled else "奖励接口与面板本次修改补充-20261209.zip"
        if release_profile.get('summonRewardPolishChecks'):
            delta_name = "抽奖跳过奖励标题墨滴音效本次修改补充-20261209.zip"
            shutil.copy2(ROOT / polish_notes, delivery)
        if release_profile.get('profileEquipmentMoyuanChecks'):
            delta_name = '角色布局双主角动画音效背景本次修改补充-20261209.zip'
            shutil.copy2(ROOT / 'Docs/角色布局双主角动画音效与背景-20261209.md',delivery)
        with zipfile.ZipFile(delivery / delta_name, "x", zipfile.ZIP_DEFLATED, compresslevel=9) as archive:
            for relative in sorted(set(contract_files)):
                archive.write(ROOT / relative, relative)
            archive.writestr("源码文件清单.json", json.dumps([record for record in records if record["path"] in contract_files], ensure_ascii=False, indent=2))
            archive.writestr("使用说明.txt", "基于 " + release_profile.get("sourceBaseline", "20261209-PC-RoleEquipmentPolish") + " 的 Unity 源码补充。当前项目已修改；备用工程按相对路径合并。运行游戏请完整解压 PC 包，此源码包不是 PC 运行补丁。\n")
        shipped_paths = {record["path"] for record in records}
        if not baseline_paths.issubset(shipped_paths):
            raise SystemExit("Source package dropped baseline entries")
        (delivery / "validation/source-coverage.json").write_text(json.dumps({"passed": True, "baselineFiles": len(baseline_paths), "currentFiles": len(shipped_paths), "addedFiles": len(shipped_paths - baseline_paths), "missingFiles": []}, indent=2), encoding="utf-8")
    if reward_text_enabled:
        shutil.copy2(ROOT / "Docs/奖励详情文案调整-20261209.md", delivery)
    if stage_preview_enabled:
        shutil.copy2(ROOT / "Docs/备战关卡奖励图标与概率-20261209.md", delivery)
    if reward_layout_enabled:
        shutil.copy2(ROOT / "Docs/奖励双行与角标重排-20261209.md", delivery)
    if args.label == '20261209-PC-RewardTaskMoyuan':
        shutil.copy2(ROOT / "Docs/奖励归属与任务滚动墨渊修复-20261209.md", delivery)
    shutil.copy2(ROOT / "Docs/PC显示修复-20261203.md", delivery)
    if args.label=="20261207-PC-BossScaleCenter":
        shutil.copy2(boss_layout_notes, delivery)
        changed_files=[
            "Assets/_Project/Scripts/Animation/BattleActionEffects.cs",
            "Assets/_Project/Scripts/Animation/BattleActorAnimation.cs",
            "Assets/_Project/Scripts/Animation/BattleAnimationCatalog.cs",
            "Assets/_Project/Scripts/IdleAdventure/Core/IdleAdventureModeController.cs",
            "Assets/_Project/Scripts/IdleAdventure/UI/IdleAdventureActorView.cs",
            "Assets/_Project/Resources/BattleAnimationCatalog.asset",
            "Tools/Animation/import_boss_portraits.py", "Tools/Animation/refine_boss_bindings.py",
            "Tools/pc/ValidateSummonBoss.cs", boss_layout_notes.relative_to(ROOT).as_posix(),
        ]
        changed_files += [relative+".meta" for relative in changed_files if relative.startswith("Assets/") and (ROOT/(relative+".meta")).is_file()]
        delta_path=delivery/"Boss本次修改补充-20261207.zip"
        with zipfile.ZipFile(delta_path,"x",zipfile.ZIP_DEFLATED,compresslevel=9) as archive:
            for relative in changed_files:
                archive.write(ROOT/relative,relative)
            archive.writestr("使用说明.txt","本次 Boss 体型、居中与特效同步的 Unity 源码补充；适用于已有 20261204-PC-PortraitBossRefinement 对应源码及资源的项目。当前工作项目已直接修改，无需再次导入。用于同步另一份项目时，先备份，再按相对路径合并。此包不是 PC 运行补丁，PC 请使用完整新版包。\n")
            archive.writestr("源码文件清单.json",json.dumps([record for record in records if record["path"] in changed_files],ensure_ascii=False,indent=2))
        with zipfile.ZipFile(delta_path) as archive:
            if archive.testzip() is not None:
                raise SystemExit("Boss supplement ZIP integrity failure")
    if review_enabled:
        shutil.copy2(review_notes, delivery)
    if boss_enabled:
        shutil.copy2(ROOT / "Docs/抽奖恢复与角色Boss动画-20261204.md", delivery)
        if refinement_notes.is_file():
            shutil.copy2(refinement_notes, delivery)
    if args.button_audio:
        shutil.copy2(ROOT / "Docs/按钮点击音效与音乐避让-20261204.md", delivery)
    if args.supply_guide:
        shutil.copy2(ROOT / "Docs/补充工时引导衔接修复-20261204.md", delivery)
    if args.guide_targets:
        shutil.copy2(ROOT / "Docs/引导弹窗遮挡与返回排查-20261204.md", delivery)
    if args.construction_focus:
        shutil.copy2(ROOT / "Docs/加速建造引导与经营镜头聚焦-20261204.md", delivery)
    if args.land_drag:
        shutil.copy2(ROOT / "Docs/新手引导颜料罐拖拽修复-20261204.md", delivery)
    if args.ui_frame_cleanup:
        shutil.copy2(ROOT / "Docs/多余半透明框清理-20261204.md", delivery)
    if args.stage_end_reward:
        shutil.copy2(ROOT / "Docs/闯关结算奖励界面修复-20261203.md", delivery)
    if args.work_time:
        shutil.copy2(ROOT / "Docs/PC工时交互修复-20261203.md", delivery)
    if args.broadcast:
        shutil.copy2(ROOT / "Docs/PC弹幕裁剪修复-20261203.md", delivery)
    if args.text_edges:
        shutil.copy2(ROOT / "Docs/PC主页文字白边修复-20261203.md", delivery)
    if args.backgrounds:
        shutil.copy2(ROOT / "Docs/PC关卡背景清晰度修复-20261203.md", delivery)
    if args.bubble_placement:
        shutil.copy2(ROOT / "Docs/产出提示地块内定位修复-20261203.md", delivery)
    if args.onboarding_battle:
        shutil.copy2(ROOT / "Docs/新手教程与战斗表现修复-20261203.md", delivery)
        shutil.copy2(ROOT / "Docs/引导重复与战斗表现修复-20261204.md", delivery)
        audio_notes = ROOT / "Docs/战斗音效响度与降噪修复-20261203.md"
        if audio_notes.is_file():
            shutil.copy2(audio_notes, delivery)
        if effect_notes.is_file():
            shutil.copy2(effect_notes, delivery)
    print(json.dumps({"files": len(records), "bytes": archive_path.stat().st_size, "path": str(archive_path)}, ensure_ascii=False))


if __name__ == "__main__":
    main()
