import argparse
import hashlib
import json
import shutil
from pathlib import Path

from prepare_windows_release import API, ROOT, background_texture_metadata, enemy_texture_metadata, optimize_texture_metadata


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--label", default="20261203-PC-VisualFix")
    parser.add_argument("--work-time-checks", action="store_true")
    parser.add_argument("--broadcast-checks", action="store_true")
    parser.add_argument("--text-edge-checks", action="store_true")
    parser.add_argument("--bubble-placement-checks", action="store_true")
    parser.add_argument("--onboarding-battle-checks", action="store_true")
    parser.add_argument("--audio-balance-checks", action="store_true")
    parser.add_argument("--stage-end-reward-checks", action="store_true")
    parser.add_argument("--ui-frame-checks", action="store_true")
    parser.add_argument("--land-drag-checks", action="store_true")
    parser.add_argument("--construction-focus-checks", action="store_true")
    parser.add_argument("--supply-guide-checks", action="store_true")
    parser.add_argument("--guide-target-checks", action="store_true")
    parser.add_argument("--button-audio-checks", action="store_true")
    parser.add_argument("--guide-music-review-checks", action="store_true")
    parser.add_argument("--summon-boss-checks", action="store_true")
    parser.add_argument("--battle-speed-checks", action="store_true")
    parser.add_argument("--role-portrait-checks", action="store_true")
    args = parser.parse_args()
    if Path(args.label).name != args.label or args.label in (".", ".."):
        raise SystemExit("Build label must be a single folder name")
    output = ROOT / "Builds/PC" / args.label
    stage = ROOT / "Builds/PC/20261202-PC-Server/Staging"
    if not (stage / "ProjectSettings/WindowsRelease.json").is_file():
        raise SystemExit("Existing isolated PC staging project required")
    output.mkdir(parents=True, exist_ok=True)
    if args.role_portrait_checks:
        shutil.copy2(ROOT / "Tools/pc/ValidateRolePortraitPlacement.cs", stage / "Assets/Editor/ValidateRolePortraitPlacement.cs")
    if args.battle_speed_checks:
        shutil.copy2(ROOT / "Tools/pc/ValidateBattleSpeed.cs", stage / "Assets/Editor/ValidateBattleSpeed.cs")
    if args.summon_boss_checks:
        for relative in ("Assets/_Project/Art/AnimationLibrary/BossPortrait20261204", "Assets/_Project/Resources/UI/RolePortraitAnimations", "Assets/_Project/Resources/UI/RolePortraitPreviews"):
            directory = ROOT / relative
            for source in [Path(str(directory) + ".meta")] + list(directory.rglob("*")):
                if not source.is_file():
                    continue
                target = stage / source.relative_to(ROOT)
                target.parent.mkdir(parents=True, exist_ok=True)
                shutil.copy2(source, target)
                if target.name.endswith(".png.meta"):
                    optimize_texture_metadata(target, enemy_frame=True)
        for relative in ("Assets/_Project/Resources/BattleAnimationCatalog.asset", "Assets/_Project/Resources/BattleAnimationCatalog.asset.meta"):
            shutil.copy2(ROOT / relative, stage / relative)
        shutil.copy2(ROOT / "Tools/pc/ValidateSummonBoss.cs", stage / "Assets/Editor/ValidateSummonBoss.cs")
        shutil.copy2(ROOT / "Tools/pc/ValidateWhaleAssassin.cs", stage / "Assets/Editor/ValidateWhaleAssassin.cs")
    for path in (ROOT / "Assets").rglob("*.cs"):
        target = stage / path.relative_to(ROOT)
        source = path.read_bytes()
        if path.name in ("BackendApiClient.cs", "ApiRuntimeConfig.cs"):
            source = source.decode("utf-8-sig").replace("http://192.168.1.186:8080/api", API).encode("utf-8")
        if not target.exists() or target.read_bytes() != source:
            target.parent.mkdir(parents=True, exist_ok=True)
            target.write_bytes(source)
            if Path(str(path) + ".meta").exists():
                shutil.copy2(str(path) + ".meta", str(target) + ".meta")
    metadata = []
    for relative in ("Assets/Resources/LandMotion/Clips", "Assets/_Project/Resources/BattleUI/DamageNumbers"):
        metadata.extend(path for path in (ROOT / relative).glob("*.meta") if path.name.endswith((".png.meta", ".jpg.meta")))
    metadata.append(ROOT / "Assets/_Project/Resources/UI/SummonBook/RoleFragmentIcons.png.meta")
    for path in metadata:
        target = stage / path.relative_to(ROOT)
        shutil.copy2(path, target)
        optimize_texture_metadata(target)
    backgrounds = background_texture_metadata(ROOT)
    for path in sorted(backgrounds):
        target = stage / path.relative_to(ROOT)
        shutil.copy2(path, target)
        optimize_texture_metadata(target, background_frame=True)
    for name in ("WindowsServerBuild.cs", "ValidatePcVisuals.cs", "ValidatePcBackgrounds.cs"):
        shutil.copy2(ROOT / "Tools/pc" / name, stage / "Assets/Editor" / name)
    if args.onboarding_battle_checks:
        animation_root = ROOT / "Assets/_Project/Resources/BattleAnimations"
        for source in animation_root.rglob("*"):
            if not source.is_file() or not (source.name.endswith((".asset", ".asset.meta")) or "Polished20261203" in source.parts):
                continue
            target = stage / source.relative_to(ROOT)
            if not target.exists() or target.read_bytes() != source.read_bytes():
                target.parent.mkdir(parents=True, exist_ok=True)
                shutil.copy2(source, target)
        for source in sorted(enemy_texture_metadata(ROOT)):
            optimize_texture_metadata(source, enemy_frame=True)
            target = stage / source.relative_to(ROOT)
            if not target.exists() or target.read_bytes() != source.read_bytes():
                target.parent.mkdir(parents=True, exist_ok=True)
                shutil.copy2(source, target)
        for name in ("ValidateOnboardingBattle.cs", "ValidateBattleGuidePolish.cs"):
            shutil.copy2(ROOT / "Tools/pc" / name, stage / "Assets/Editor" / name)
        shutil.copy2(ROOT / "outputs/battle-polish-audit/audio-polish.json", output / "audio-polish.json")
    if args.work_time_checks:
        shutil.copy2(ROOT / "Tools/pc/ValidateWorkTimeInteraction.cs", stage / "Assets/Editor/ValidateWorkTimeInteraction.cs")
    if args.audio_balance_checks:
        if not args.onboarding_battle_checks:
            raise SystemExit("Audio balance requires the battle asset synchronization flag")
        shutil.copy2(ROOT / "Tools/pc/ValidateBattleAudio.cs", stage / "Assets/Editor/ValidateBattleAudio.cs")
        signal_report = ROOT / "outputs/battle-polish-audit/audio-signal-check.json"
        if signal_report.is_file():
            (output / "Checks").mkdir(exist_ok=True)
            shutil.copy2(signal_report, output / "Checks/audio-signal-check.json")
    if args.text_edge_checks:
        shutil.copy2(ROOT / "Tools/pc/ValidateHomeTextEdges.cs", stage / "Assets/Editor/ValidateHomeTextEdges.cs")
    if args.stage_end_reward_checks:
        shutil.copy2(ROOT / "Tools/pc/ValidateStageEndRewardPanel.cs", stage / "Assets/Editor/ValidateStageEndRewardPanel.cs")
    if args.ui_frame_checks:
        shutil.copy2(ROOT / "Tools/pc/ValidateUiBackplates.cs", stage / "Assets/Editor/ValidateUiBackplates.cs")
    if args.land_drag_checks:
        shutil.copy2(ROOT / "Tools/pc/ValidateOnboardingLandDrag.cs", stage / "Assets/Editor/ValidateOnboardingLandDrag.cs")
    if args.construction_focus_checks:
        shutil.copy2(ROOT / "Tools/pc/ValidateConstructionGuideFocus.cs", stage / "Assets/Editor/ValidateConstructionGuideFocus.cs")
    if args.supply_guide_checks:
        shutil.copy2(ROOT / "Tools/pc/ValidateSupplyGuide.cs", stage / "Assets/Editor/ValidateSupplyGuide.cs")
    if args.guide_target_checks:
        shutil.copy2(ROOT / "Tools/pc/ValidateGuideTargetAccess.cs", stage / "Assets/Editor/ValidateGuideTargetAccess.cs")
        shutil.copy2(ROOT / "Tools/pc/ValidateOnboardingFlow.cs", stage / "Assets/Editor/ValidateOnboardingFlow.cs")
    if args.button_audio_checks:
        audio_root = ROOT / "Assets/_Project/Resources/Audio/UI"
        for source in [audio_root.with_suffix(".meta"), *audio_root.glob("*")]:
            target = stage / source.relative_to(ROOT)
            target.parent.mkdir(parents=True, exist_ok=True)
            shutil.copy2(source, target)
        shutil.copy2(ROOT / "Tools/pc/ValidateButtonAudio.cs", stage / "Assets/Editor/ValidateButtonAudio.cs")
        shutil.copy2(ROOT / "outputs/button-audio-audit/audio-check.json", output / "Checks/button-audio-signal.json")
    if args.bubble_placement_checks:
        shutil.copy2(ROOT / "Tools/pc/ValidateResourceBubblePlacement.cs", stage / "Assets/Editor/ValidateResourceBubblePlacement.cs")
    shutil.copy2(ROOT / "Tools/pc/WindowsReleaseProbe.cs", stage / "Assets/_Project/Scripts/WindowsReleaseProbe.cs")
    profile = json.loads((stage / "ProjectSettings/WindowsRelease.json").read_text())
    profile["outputDirectory"] = (output / "Player").as_posix()
    profile["preservedRuntimeAtlases"] = len(metadata)
    profile["preservedBackgroundFrames"] = len(backgrounds)
    profile["reusedStagingProject"] = str(stage)
    profile["workTimeInteractionChecks"] = args.work_time_checks
    profile["broadcastChecks"] = args.broadcast_checks
    profile["textEdgeChecks"] = args.text_edge_checks
    profile["bubblePlacementChecks"] = args.bubble_placement_checks
    profile["onboardingBattleChecks"] = args.onboarding_battle_checks
    profile["audioBalanceChecks"] = args.audio_balance_checks
    profile["stageEndRewardChecks"] = args.stage_end_reward_checks
    profile["uiFrameChecks"] = args.ui_frame_checks
    profile["landDragChecks"] = args.land_drag_checks
    profile["constructionFocusChecks"] = args.construction_focus_checks
    profile["supplyGuideChecks"] = args.supply_guide_checks
    profile["guideTargetChecks"] = args.guide_target_checks
    profile["buttonAudioChecks"] = args.button_audio_checks
    profile["guideMusicReviewChecks"] = args.guide_music_review_checks
    profile["summonBossChecks"] = args.summon_boss_checks
    profile["battleSpeedChecks"] = args.battle_speed_checks
    profile["rolePortraitPlacementChecks"] = args.role_portrait_checks
    for path in (stage / "ProjectSettings/WindowsRelease.json", output / "release-profile.json"):
        path.write_text(json.dumps(profile, indent=2), encoding="utf-8")
    snapshot = [{"path": path.relative_to(ROOT).as_posix(), "sha256": hashlib.sha256(path.read_bytes()).hexdigest()}
                for path in sorted((ROOT / "Assets").rglob("*.cs"))]
    (output / "source-snapshot.json").write_text(json.dumps(snapshot, indent=2), encoding="utf-8")
    (output / "Checks").mkdir(exist_ok=True)
    print("Prepared", len(metadata), "runtime atlases;", len(backgrounds), "background frames; source files", len(snapshot))


if __name__ == "__main__":
    main()
