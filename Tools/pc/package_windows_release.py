import argparse
import hashlib
import json
import shutil
import zipfile
from pathlib import Path


ROOT = Path(__file__).resolve().parents[2]


def digest(path):
    with path.open("rb") as source:
        return hashlib.file_digest(source, "sha256").hexdigest()


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("build", type=Path)
    parser.add_argument("delivery", type=Path)
    parser.add_argument("--allow-server-unavailable", action="store_true")
    args = parser.parse_args()
    build, delivery = args.build.resolve(), args.delivery.resolve()
    report = json.loads((build / "build-report.json").read_text(encoding="utf-8"))
    runtime = json.loads((build / "Checks/runtime-check.json").read_text(encoding="utf-8"))
    server_unavailable = (args.allow_server_unavailable and runtime.get("localPassed") is True
                          and runtime.get("policyHttpStatus") in (502, 503, 504) and not runtime["passed"])
    if report["result"] != "Succeeded" or not (runtime["passed"] or server_unavailable):
        raise SystemExit("Build and runtime checks must pass before packaging")
    profile = json.loads((build / "release-profile.json").read_text(encoding="utf-8"))
    if profile.get('onboardingV198Checks'):
        onboarding = json.loads((build / 'Checks/onboarding-v198-check.json').read_text(encoding='utf8'))
        if not onboarding['passed'] or onboarding.get('liveAccountActions'):
            raise SystemExit('V198 onboarding protocol and safe navigation checks must pass')
    if profile.get('settlementGuidePolishChecks'):
        polish = json.loads((build / 'Checks/settlement-guide-polish-check.json').read_text(encoding='utf8'))
        if not polish['passed'] or polish.get('liveAccountActions'):
            raise SystemExit('Settlement size and notification badges must pass')
    if profile.get('battleRoundChecks'):
        rounds = json.loads((build / 'Checks/battle-round-check.json').read_text(encoding='utf8'))
        if not rounds['passed'] or rounds.get('liveAccountActions') or not runtime.get('battleRoundReady') or runtime.get('protagonistSkillIconsChecked') != 4:
            raise SystemExit('Packaged turn title and protagonist skill sprites must pass')
    if profile.get('onboardingPacingChecks'):
        pacing = json.loads((build / 'Checks/onboarding-pacing-check.json').read_text(encoding='utf8'))
        if not pacing['passed'] or pacing.get('liveAccountActions'):
            raise SystemExit('Onboarding pacing checks must pass')
    if profile.get('onboardingFeatureFlowChecks'):
        for name in ('guide-target-access-check', 'onboarding-flow-check', 'supply-guide-check', 'land-panel-layout-check', 'onboarding-battle-check'):
            check = json.loads((build / 'Checks' / (name + '.json')).read_text(encoding='utf8'))
            if not check['passed'] or check.get('liveAccountActions'):
                raise SystemExit('Onboarding feature-flow validation failed: ' + name)
    if build.name == '20261209-PC-RewardTaskMoyuan':
        task_check = json.loads((build / 'Checks/task-scroll-check.json').read_text(encoding='utf-8'))
        if not task_check['passed'] or not runtime.get('moyuanAssetsReady'):
            raise SystemExit('Task scrollbar and packaged Moyuan assets must pass')
    if profile.get('profileEquipmentMoyuanChecks'):
        for name in ('profile-equipment-moyuan-check','protagonist-animation-check','protagonist-audio-check','background-check','battle-speed-check'):
            if not json.loads((build / ('Checks/'+name+'.json')).read_text(encoding='utf8'))['passed']:
                raise SystemExit('Protagonist release check failed: '+name)
        if not runtime.get('protagonistAnimationsReady'):
            raise SystemExit('Packaged protagonist assets must pass')
    if profile.get('moyuanSkill1Checks') and not runtime.get('moyuanSkill1Ready'):
        raise SystemExit('Packaged independent Moyuan skill 1 must pass')
    skip = None
    role_skills = None
    summon_pity = None
    reward_contracts = None
    stage_reward_preview = None
    if profile.get("stageRewardPreviewChecks"):
        stage_reward_preview = json.loads((build / "Checks/stage-reward-preview-check.json").read_text(encoding="utf-8"))
        if not stage_reward_preview["passed"] or stage_reward_preview["liveAccountActions"] or not runtime.get("stageRewardIconsReady"):
            raise SystemExit("Stage reward preview and scroll interaction checks must pass")
    if profile.get("rewardContractChecks"):
        reward_contracts = json.loads((build / "Checks/reward-contract-check.json").read_text(encoding="utf-8"))
        if not reward_contracts["passed"] or reward_contracts["liveAccountActions"] or runtime.get("equipmentIconsChecked") != 30:
            raise SystemExit("Offline reward contracts, panel layout and packaged equipment bindings must pass")
    role_equipment = None
    if profile.get("roleEquipmentChecks"):
        role_equipment = json.loads((build / "Checks/role-equipment-check.json").read_text(encoding="utf-8"))
        if not role_equipment["passed"] or role_equipment["liveAccountActions"]:
            raise SystemExit("Offline role/equipment presentation checks must pass")
    if profile.get("summonPityChecks"):
        summon_pity = json.loads((build / "Checks/summon-pity-check.json").read_text(encoding="utf-8"))
        if not summon_pity["passed"] or summon_pity["liveAccountActions"]:
            raise SystemExit("Summon pity layout and safe offline checks must pass")
    if profile.get("productionProgressChecks"):
        progress = json.loads((build / "Checks/production-progress-check.json").read_text(encoding="utf-8"))
        if not progress.get("passed"):
            raise SystemExit("Production progress checks must pass before packaging")
    if profile.get("landPanelLayoutChecks"):
        layout = json.loads((build / "Checks/land-panel-layout-check.json").read_text(encoding="utf-8"))
        if not layout.get("passed"):
            raise SystemExit("Land panel layout checks must pass before packaging")
    if profile.get("buildingProductionChecks"):
        production = json.loads((build / "Checks/building-production-check.json").read_text(encoding="utf-8"))
        if not production.get("passed"):
            raise SystemExit("Building production checks must pass before packaging")
    if profile.get("roleSkillChecks"):
        role_skills = json.loads((build / "Checks/role-skills-check.json").read_text(encoding="utf-8"))
        if not role_skills["passed"] or role_skills["liveAccountActions"]:
            raise SystemExit("Role skill layout, descriptions and modal interaction must pass")
    if profile.get("summonSkipChecks"):
        skip = json.loads((build / "Checks/summon-skip-check.json").read_text(encoding="utf-8"))
        if not skip["passed"] or skip["liveAccountActions"]:
            raise SystemExit("Offline summon skip playback and pointer checks must pass")
    if profile.get("rolePortraitPlacementChecks"):
        placement = json.loads((build / "Checks/role-portrait-placement-check.json").read_text(encoding="utf-8"))
        if not placement["passed"] or runtime.get("rolePreviewsChecked") != 8:
            raise SystemExit("Role previews, platform placement and enemy preview decoration checks must pass")
    speed = None
    if profile.get("battleSpeedChecks"):
        speed = json.loads((build / "Checks/battle-speed-check.json").read_text(encoding="utf-8"))
        if not speed["passed"] or not runtime.get("battleSpeedReady"):
            raise SystemExit("Battle speed animation and packaged runtime checks must pass")
    if profile.get("summonBossChecks"):
        if not json.loads((build / "Checks/summon-boss-check.json").read_text(encoding="utf-8"))["passed"]:
            raise SystemExit("Summon recovery and animation checks must pass")
        if runtime.get("rolePortraitsChecked") != 8 or runtime.get("bossAnimationsChecked") != 19 or runtime.get("bossEffectsChecked") != 10:
            raise SystemExit("Packaged portraits and boss effects must pass runtime checks")
        if "Card draw recovery checks passed:" not in (build / "Checks/card-draw-recovery.log").read_text(encoding="utf-8"):
            raise SystemExit("Offline card draw recovery workflow checks must pass")
    interaction = None
    broadcast = None
    text_edges = None
    backgrounds = None
    bubbles = None
    onboarding_battle = None
    audio = None
    audio_runtime = None
    settlement = None
    ui_frames = None
    drag = None
    construction_focus = None
    supply_guide = None
    guide_targets = None
    button_audio = None
    panel_button_audio = None
    if profile.get("guideMusicReviewChecks"):
        for name in ("music-balance-check.json", "onboarding-flow-check.json"):
            review = json.loads((build / "Checks" / name).read_text(encoding="utf-8"))
            if not review["passed"]:
                raise SystemExit("Music calibration and connected onboarding flow checks must pass")
    if profile.get("buttonAudioChecks"):
        button_audio = json.loads((build / "Checks/button-audio-check.json").read_text(encoding="utf-8"))
        button_signal = json.loads((build / "Checks/button-audio-signal.json").read_text(encoding="utf-8"))
        if not button_audio["passed"] or not button_signal["passed"] or not runtime.get("buttonAudioReady"):
            raise SystemExit("Button sound, UI input, music ducking and packaged clip checks must pass")
    if profile.get("pageTurnSoundOnly") and not runtime.get("plainNavigationSilent"):
        raise SystemExit("Plain navigation must remain silent without a page animation")
    if profile.get("navigationOnlySound") and not runtime.get("panelClicksDisabled"):
        raise SystemExit("Packaged panel clicks must be silent and removed")
    if profile.get("panelButtonAudioChecks"):
        routing = json.loads((build / "Checks/button-audio-routing.json").read_text(encoding="utf-8"))
        signal = json.loads((build / "Checks/panel-button-audio-signal.json").read_text(encoding="utf-8"))
        if not routing["passed"] or not signal["passed"] or abs(signal["differenceLu"] - profile.get("panelClickGainDb", 0)) >= .2 or not runtime.get("panelButtonAudioReady"):
            raise SystemExit("Panel sound routing, loudness matching and packaged clip checks must pass")
        if digest(ROOT / "Assets/_Project/Resources/Audio/UI/ButtonClickPanel.wav") != signal["outputSha256"] or digest(ROOT / "Assets/_Project/Resources/Audio/UI/ButtonClick.wav") != signal["referenceSha256"]:
            raise SystemExit("Matched button audio changed after signal validation")
        panel_button_audio = {"routing": routing, "signal": signal}
    if profile.get("guideTargetChecks"):
        guide_targets = json.loads((build / "Checks/guide-target-access-check.json").read_text(encoding="utf-8"))
        if not guide_targets["passed"] or guide_targets["actions"] != 22 or guide_targets["pointerTypes"] != 2 or guide_targets["resolutions"] != 4:
            raise SystemExit("Tutorial target raycast and modal navigation checks must pass")
    if profile.get("supplyGuideChecks"):
        supply_guide = {name: json.loads((build / "Checks" / name).read_text(encoding="utf-8"))
                        for name in ("supply-guide-check.json", "supply-guide-ack-check.json")}
        if not all(item["passed"] and not item["liveAccountActions"] for item in supply_guide.values()):
            raise SystemExit("Supply overview and acknowledgement checks must pass")
    if profile.get("constructionFocusChecks"):
        construction_focus = json.loads((build / "Checks/construction-guide-focus-check.json").read_text(encoding="utf-8"))
        if not construction_focus["passed"] or construction_focus["resolutions"] != 4:
            raise SystemExit("Construction guide and unlocked-land focus checks must pass")
    if profile.get("landDragChecks"):
        drag = json.loads((build / "Checks/onboarding-land-drag-check.json").read_text(encoding="utf-8"))
        if not drag["passed"] or drag["pointerTypes"] != 2 or drag["resolutions"] != 4:
            raise SystemExit("Tutorial paint-can raycast and captured drag checks must pass")
    if profile.get("stageEndRewardChecks"):
        settlement = json.loads((build / "Checks/stage-end-reward-check.json").read_text(encoding="utf-8"))
        if not settlement["passed"] or settlement["rewardCounts"] != [0, 1, 4, 6, 12] or settlement["renderedFrames"] != 5:
            raise SystemExit("Settlement layout, reward frames and scrolling checks must pass")
    if profile.get("uiFrameChecks"):
        ui_frames = json.loads((build / "Checks/ui-backplate-check.json").read_text(encoding="utf-8"))
        if not ui_frames["passed"] or ui_frames["decorativeFramesChecked"] < 12 or ui_frames["functionalOverlaysPreserved"] < 9:
            raise SystemExit("UI backplate cleanup checks must pass")
    if profile.get("audioBalanceChecks"):
        audio_runtime = json.loads((build / "Checks/battle-audio-runtime.json").read_text(encoding="utf-8"))
        signal = json.loads((build / "Checks/audio-signal-check.json").read_text(encoding="utf-8"))
        if (not audio_runtime["passed"] or audio_runtime["clips"] != 62 or audio_runtime["attacks"] != 29
                or not signal["passed"] or signal["clips"] != 62
                or runtime.get("battleAudioClipsChecked") != 62 or runtime.get("battleAttackGainsChecked") != 3):
            raise SystemExit("Battle audio import and playback checks must pass")
    if profile.get("onboardingBattleChecks"):
        onboarding_battle = json.loads((build / "Checks/onboarding-battle-check.json").read_text(encoding="utf-8"))
        audio = json.loads((build / "audio-polish.json").read_text(encoding="utf-8"))
        if not onboarding_battle["passed"] or onboarding_battle["enemyTextures"] < 575 or not audio["passed"]:
            raise SystemExit("Onboarding, battle, texture and audio checks must pass")
    if profile.get("bubblePlacementChecks"):
        bubbles = json.loads((build / "Checks/resource-bubble-placement.json").read_text(encoding="utf-8"))
        if not bubbles["passed"] or bubbles["shapes"] != 32 or bubbles["cases"] != 768:
            raise SystemExit("Resource bubble placement checks must pass for every land shape")
    if profile.get("preservedBackgroundFrames"):
        backgrounds = json.loads((build / "Checks/background-check.json").read_text(encoding="utf-8"))
        if (not backgrounds["passed"] or backgrounds["frames"] != profile["preservedBackgroundFrames"]
                or backgrounds["renderedFrames"] != 4 or runtime.get("backgroundSequencesChecked") != 2
                or runtime.get("backgroundFramesChecked") != 163):
            raise SystemExit("Full-resolution background import, rendering and packaged resource checks must pass")
    if profile.get("textEdgeChecks"):
        text_edges = json.loads((build / "Checks/home-text-edge-check.json").read_text(encoding="utf-8"))
        if not text_edges["passed"] or text_edges["labels"] != 12 or text_edges["windowSizes"] != 6:
            raise SystemExit("Homepage text edge checks must pass")
    if profile.get("broadcastChecks"):
        broadcast = json.loads((build / "Checks/broadcast-check.json").read_text(encoding="utf-8"))
        if not broadcast["passed"] or broadcast["outsidePixels"] != 0 or broadcast["renderedFrames"] != 16:
            raise SystemExit("Broadcast clipping checks must pass")
    if profile.get("workTimeInteractionChecks"):
        interaction = json.loads((build / "Checks/work-time-interaction.json").read_text(encoding="utf-8"))
        flow = (build / "Checks/work-time-flow.log").read_text(encoding="utf-8")
        if not interaction["passed"] or "Work time checks passed: 23" not in flow:
            raise SystemExit("Work time flow and Unity interaction checks must pass")
    visual = None
    if profile.get("preservedRuntimeAtlases"):
        visual = json.loads((build / "Checks/visual-check.json").read_text(encoding="utf-8"))
        if not visual["passed"] or runtime.get("damageStylesChecked") != 14 or runtime.get("fragmentSpritesChecked") != 40 or runtime.get("landAnimationsChecked") != 6:
            raise SystemExit("Visual regression and packaged asset checks must pass")
    for platform, count in (("UNITY_WEBGL", 11), ("UNITY_STANDALONE_WIN", 14), ("DIRECT_PC", 11)):
        if "Channel checks passed: " + str(count) not in (build / "Checks" / (platform + ".log")).read_text(encoding="utf-8"):
            raise SystemExit("Channel regression tests missing: " + platform)
    delivery.mkdir(parents=True, exist_ok=False)
    player = delivery / "PC"
    player.mkdir()
    files = []
    for source in sorted((build / "Player").rglob("*")):
        if not source.is_file():
            continue
        relative = source.relative_to(build / "Player")
        if any("DoNotShip" in part or part == "BackUpThisFolder_ButDontShipItWithYourGame" for part in relative.parts):
            continue
        if source.suffix.lower() in (".pdb", ".mdb"):
            continue
        if source.name.lower().startswith("steam_api") or source.name == "steam_appid.txt":
            continue
        target = player / relative
        target.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(source, target)
        checksum = digest(target)
        if checksum != digest(source):
            raise SystemExit("Copy verification failed: " + str(relative))
        files.append({"path": relative.as_posix(), "bytes": target.stat().st_size, "sha256": checksum})
    for required in ("ShuYuMengXing.exe", "UnityPlayer.dll",
                     "MonoBleedingEdge/EmbedRuntime/mono-2.0-bdwgc.dll"):
        if not (player / required).is_file():
            raise SystemExit("Missing Windows runtime file: " + required)
    if not any((player / "ShuYuMengXing_Data" / name).is_file() for name in ("globalgamemanagers", "data.unity3d")):
        raise SystemExit("Missing Unity game data")
    for path in player.rglob("*"):
        if path.name.lower().startswith("steam_api") or path.name == "steam_appid.txt":
            raise SystemExit("Unexpected Steam runtime in direct PC package")
    archive_path = delivery / "ShuYuMengXing-PC-Server.zip"
    with zipfile.ZipFile(archive_path, "w", zipfile.ZIP_DEFLATED, compresslevel=9) as archive:
        for source in sorted(player.rglob("*")):
            if source.is_file():
                archive.write(source, source.relative_to(delivery).as_posix())
    with zipfile.ZipFile(archive_path) as archive:
        bad = archive.testzip()
        if bad:
            raise SystemExit("Archive CRC check failed: " + bad)
    checks = delivery / "validation"
    checks.mkdir()
    shutil.copy2(build / "build-report.json", checks)
    shutil.copy2(build / "source-snapshot.json", checks)
    if audio is not None:
        shutil.copy2(build / "audio-polish.json", checks)
    for source in (build / "Checks").iterdir():
        if source.suffix in (".json", ".png", ".log"):
            shutil.copy2(source, checks)
    baseline = ROOT / "Builds/Windows64"
    baseline_bytes = sum(path.stat().st_size for path in baseline.rglob("*") if path.is_file())
    package_bytes = sum(item["bytes"] for item in files)
    manifest = {"platform": "Windows x64", "apiBaseUrl": runtime["apiBaseUrl"],
                "webSocketUrl": runtime["webSocketUrl"], "localResources": True,
                "extractedBytes": package_bytes, "zipBytes": archive_path.stat().st_size,
                "zipSha256": digest(archive_path), "baselineBytes": baseline_bytes,
                "reductionPercent": round((1 - package_bytes / baseline_bytes) * 100, 2),
                "loginAccountTested": False, "serverUnavailableAtValidation": server_unavailable, "runtimeCheck": runtime, "visualCheck": visual,
                "workTimeInteractionCheck": interaction, "broadcastCheck": broadcast,
                "homeTextEdgeCheck": text_edges, "backgroundCheck": backgrounds, "resourceBubbleCheck": bubbles,
                "onboardingBattleCheck": onboarding_battle, "audioPolishCheck": audio, "audioRuntimeCheck": audio_runtime,
                "stageEndRewardCheck": settlement, "uiBackplateCheck": ui_frames, "landDragCheck": drag,
                "constructionFocusCheck": construction_focus, "supplyGuideCheck": supply_guide,
                "guideTargetCheck": guide_targets, "buttonAudioCheck": button_audio, "battleSpeedCheck": speed,
                "summonSkipCheck": skip, "roleSkillCheck": role_skills, "panelButtonAudioCheck": panel_button_audio,
                "summonPityCheck": summon_pity, "roleEquipmentCheck": role_equipment, "rewardContractCheck": reward_contracts,
                "stageRewardPreviewCheck": stage_reward_preview, "files": files}
    (delivery / "package-manifest.json").write_text(json.dumps(manifest, indent=2, ensure_ascii=False), encoding="utf-8")
    if audio_runtime is not None:
        preview = delivery / "audio-preview"
        preview.mkdir()
        preview_files = []
        for name in ("attacks-before.wav", "attacks-after.wav"):
            source = ROOT / "outputs/battle-polish-audit" / name
            target = preview / name
            shutil.copy2(source, target)
            preview_files.append({"path": name, "sha256": digest(target), "bytes": target.stat().st_size})
        if button_audio is not None:
            click_preview = preview / "button-click.wav"
            shutil.copy2(ROOT / "Assets/_Project/Resources/Audio/UI/ButtonClick.wav", click_preview)
            preview_files.append({"path": click_preview.name, "sha256": digest(click_preview), "bytes": click_preview.stat().st_size})
        if panel_button_audio is not None:
            for source, name in ((ROOT / "Assets/_Project/Resources/Audio/UI/ButtonClickPanel.wav", "button-click-panel.wav"),
                                 (ROOT / "outputs/panel-button-audio/navigation-panel-comparison.wav", "navigation-panel-comparison.wav")):
                target = preview / name
                shutil.copy2(source, target)
                preview_files.append({"path": name, "sha256": digest(target), "bytes": target.stat().st_size})
        if profile.get('summonRewardPolishChecks') and not profile.get('navigationOnlySound'):
            target = preview / 'panel-before-after.wav'
            shutil.copy2(ROOT / 'outputs/panel-button-audio/panel-before-after.wav', target)
            preview_files.append({'path': target.name, 'sha256': digest(target), 'bytes': target.stat().st_size, 'order': ['before', 'after', 'before', 'after']})
        (preview / "playback-order.json").write_text(json.dumps({"note": "Offline modeled attacks at normal speed; same order in both WAV files. Not a live game recording.",
            "attacks": audio["attacks"], "files": preview_files}, indent=2), encoding="utf-8")
    instructions = f"""# 书屿梦行 PC 服务器版

适用：Windows 10/11 64 位，DirectX 11。

## 运行

1. 直接进入 PC 文件夹，双击 ShuYuMengXing.exe。
2. 发给其他人时发送 ShuYuMengXing-PC-Server.zip，对方完整解压后运行 PC/ShuYuMengXing.exe。
3. 必须保留同目录的 ShuYuMengXing_Data、MonoBleedingEdge、UnityPlayer.dll 等文件，不能只复制 exe，也不要在 ZIP 内直接运行。
4. 使用正式服务器账号密码登录；此包不需要安装 Steam。微信小游戏登录入口不适用于 PC。
{('当前联网验证未通过：正式 API 的版本策略接口返回 HTTP ' + str(runtime['policyHttpStatus']) + '。本地启动、界面与资源检查已通过；服务端恢复后再测试登录和奖励到账。' if server_unavailable else '')}
{('5. 闯关战斗右上角点击 1× / 2× 切换播放速度，按钮位于暂停左侧；暂停后继续保留倍率，背景音乐保持原速。' if speed is not None else '')}

{('本次新增：抽奖动画右上角点击“跳过”可直接进入本次奖励展示；加载期间也能跳过，连续点击不会重新抽奖。' if skip is not None else '')}
{('召唤按钮上方新增“召唤 X 次后必定获得金色角色或装备”。X 使用当前账号、当前奖池的服务端保底剩余次数；成功单抽和连抽后同步更新，出金后按服务端规则重置。失败、取消或重试不会重复扣次数。详见《召唤保底剩余次数-20261209.md》。' if summon_pity else '')}
{('角色界面已将描述区替换为技能图标；点击图标查看服务端配置对应的效果说明，点击关闭按钮或外部遮罩返回。' if role_skills is not None else '')}
{('本次调整：角色正面待机统一放大 12%，脚部仍落在平台上；装备大厅删除两处重复角色名称，装备详情只显示下一级属性；移除角色升级后的常驻成功文字。详见《角色待机大小与装备信息精简-20261209.md》。' if role_equipment else '')}
{('本次修复：建筑升级取消后保留其他地块的产出浮标与居民头像；入驻列表加入角色头像，增产显示使用服务器实际产量与基础产量。详见《建筑产出浮标与入驻头像修复-20261207.md》。' if profile.get('buildingProductionChecks') else '')}
{('本次地块面板已删除地块说明、居民状态、解锁等级和读取配方入口，建筑与生产信息改为宽卡片；根据可见导航按钮与安全区自动避让。详见《地块面板精简与按钮避让-20261208.md》。' if profile.get('landPanelLayoutChecks') and not profile.get('productionProgressChecks') else '')}
{('建筑状态与生产状态合并成一块卡片：顶部一行建筑摘要，下方显示产物、库存、当前轮进度条、倒计时及居民增产；继续避让设置、邮件、公告等外部按钮。详见《地块生产合并与进度条-20261208.md》。' if profile.get('productionProgressChecks') and not profile.get('productionSummaryChecks') else '')}
{('本次进一步整合生产信息：进度条内显示产物、每周期产量、生产百分比及剩余时间；条下保留已产出库存和一行居民增产说明。详见《生产信息整合-20261208.md》。' if profile.get('productionSummaryChecks') and not profile.get('productionPolishChecks') else '')}
{('生产区改为纸张上的紧凑排版：产物图标、周期与大号产量构成一组，细金色圆角进度条配合状态和倒计时，库存与居民增产放在下方。去除粗灰框，单项产物隐藏无用滚动条。详见《生产面板美术优化-20261208.md》。' if profile.get('productionPolishChecks') else '')}

{('本版新增：招募五档概率、30 件装备图标绑定、等级建造提醒、按关卡奖励详情、累计掉落和实际到账，以及已领取任务的实际奖励明细。按钮和纸张面板使用现有素材，支持滚动与窗口缩放。操作入口和后端部署验收清单见《奖励接口与面板接入-20261209.md》。新增接口尚待服务器部署，本地使用契约样例验证，没有通过真实抽奖或领奖来测试。' if reward_contracts else '')}

{('本次调整：奖励详情精简为名称、数量、获得条件和单次概率。首通已完成与已领取区分显示；必得奖项按总数量展示；详情见《奖励详情文案调整-20261209.md》。' if build.name == '20261209-PC-RewardText' else '')}

{('本次调整：备战奖励按首通和重复上下两行排列，固定奖励在前、概率奖励在后，两组按稀有度降序。数量角标和底条已删除；概率固定在图标内部左上角，下面使用四周渐隐的黑色小底。保留加大后的间距和纸张底网格。截图为离线布局样例，详情见《奖励双行与角标重排-20261209.md》。' if build.name in ('20261209-PC-RewardLayout', '20261209-PC-RewardLayoutPaper', '20261209-PC-RewardProbabilityCorner') else '本次调整：备战页敌人下方奖励分栏，复用仓库品质框与对应图标。详情见《备战关卡奖励图标与概率-20261209.md》。' if stage_reward_preview else '')}

API：{runtime['apiBaseUrl']}
{('本次修复：核对第 10 关首通和重复随机奖池；概率显示两位小数，加深渐隐黑底；修正任务滑块置顶；墨渊 Npc_8 对应橙发男角色、统一展示动画、头像和碎片。详见《奖励归属与任务滚动墨渊修复-20261209.md》。' if build.name == '20261209-PC-RewardTaskMoyuan' else '本次优化：跳过按钮使用现有召唤浅纸色金边素材；奖励标题改为暖棕常规字重，删除仅首次／含首次和底部下一关小字；柔化墨滴点击音效。详见《抽奖跳过奖励标题与墨滴音效-20261209.md》。' if profile.get('summonRewardPolishChecks') else '')}
WebSocket：{runtime['webSocketUrl']}
资源：全部随 PC 包提供，不需要上传 COS/CDN，也不下载微信专用 WebGL bundle。

## 包体

解压后：{package_bytes / 1048576:.2f} MiB（{package_bytes:,} 字节）。
ZIP：{archive_path.stat().st_size / 1048576:.2f} MiB（{archive_path.stat().st_size:,} 字节）。
相对旧 PC 构建 {baseline_bytes / 1048576:.2f} MiB，解压体积减少 {manifest['reductionPercent']}%。

采用 PC 纹理压缩、常规图 1024/图标与角色特效动画帧 512/主要背景 2048 上限、Vorbis 音频和 LZ4HC 发布构建压缩。全屏动态背景按资源引用识别并保留原始尺寸，排除在 512 缩图规则之外。
{('敌人动画贴图保留导入尺寸，采用 BC7 高质量压缩；战斗音效使用降噪副本。' if onboarding_battle else '')}
{('角色展示动画保留完整 24 帧/秒、每组 107 帧和 960×1024 画布，使用 BC7；不受角色特效 512 缩图规则影响。本轮修改见同目录《角色展示与Boss技能属性修复-20261204.md》。' if (build / 'Checks/portrait-quality-check.json').is_file() else '')}
{('本轮将三种 Boss 的宽高放大到上一版的 2 倍，居中站在敌方阵型，特效同步放大。细节见《Boss体型与阵型居中-20261207.md》。' if build.name == '20261207-PC-BossScaleCenter' else '')}
{('已处理 62 条战斗音频，并对 29 个完整攻击动作统一响度；包含淡入淡出及通用命中声叠加校准。' if audio_runtime else '')}
{('页面入口和返回主页保留原按钮声；面板内的页签、选择、确认、领取等使用墨滴落纸声。' + ('本轮进一步柔化墨滴声：削减 2.4 kHz 尖锐频段，4 kHz 低通，5 ms 淡入、18 ms 淡出；整体约 −20.5 LUFS，比上版再低 1.5 dB。' if profile.get('summonRewardPolishChecks') else '本轮按反馈将墨滴声降低 3 dB，约 −19 LUFS；原按钮声保持约 −16 LUFS。' if profile.get('panelClickGainDb') == -3 else '两段声音均校准至约 −16 LUFS。') + '一次点击只播放对应的一种，背景音乐按音效时长短暂避让。旧、新交替试听：audio-preview/navigation-panel-comparison.wav。详见《双按钮音效与响度匹配-20261208.md》。' if panel_button_audio else '按钮使用提供的点击声，点击时背景音乐短暂避让；试听文件位于 audio-preview/button-click.wav。' if button_audio else '')}
{('本轮修复空地观察步骤与编队区域的误判，提示框避开加速和工时窗口；战斗音乐统一校准并减轻连续攻击时的压低。完整复核清单与验证边界见同目录《新手引导全流程复核与战斗音乐-20261204.md》。' if profile.get('guideMusicReviewChecks') else '')}
多切片图集保持原有尺寸上限；伤害数字、地块动画与角色碎片图集保留原尺寸。可读的透明点击检测贴图保留 RGBA32，文字字体不作为普通图片缩小。
原始 Unity 素材和此前微信包没有覆盖；没有重新应用上一轮已取消的文字/触控修改。

## 验证与日志

已完成正式 Windows 构建、本地程序启动与资源/场景入口检查、渠道回归测试和 ZIP 完整性检查。
{('HTTPS 版本策略检查未通过，HTTP ' + str(runtime['policyHttpStatus']) + '；runtime-check.json 保留 passed=false，不代表联网验收通过。' if server_unavailable else 'HTTPS 版本策略检查通过。')}
尚未使用你的账号完成登录和所有玩法验收。WebSocket 地址已校验，登录后的实时连接仍需账号验收。
程序日志：%USERPROFILE%/AppData/LocalLow/ShuYuMengXing/书屿梦行/Player.log。
如果电脑设置了 WEIJUN_API_BASE_URL 环境变量或游戏内 API 地址覆盖项，它仍可能覆盖随包地址。
validation 中保存本次检查结果；package-manifest.json 列出每个文件的大小与 SHA-256。
"""
    if profile.get('profileEquipmentMoyuanChecks') and not profile.get('protagonistCorrectionChecks'):
        audio_folder=delivery/'audio-preview';audio_folder.mkdir(exist_ok=True)
        shutil.copy2(ROOT/'outputs/audio-separation/protagonist-attacks-audition.wav',audio_folder)
        instructions = "本版改动：个人资料精简和横向经验条、仓库尺寸对齐、装备槽拱形与横向角色选择、墨渊和夏织动作/特效及原视频分离音效、关卡背景 BC7 压缩。完整说明见《角色布局双主角动画音效与背景-20261209.md》。\n\n" + instructions
    if profile.get('protagonistCorrectionChecks'):
        instructions = f"""书屿梦行 PC 服务器版 · 双主角展示与特效修正

运行：打开 PC/ShuYuMengXing.exe；也可完整解压 ShuYuMengXing-PC-Server.zip 后运行。
保持 exe、Data、UnityPlayer.dll 等同目录文件完整。

本版：夏织和墨渊的备战编队使用后提供压缩包中的全身待机；角色平台恢复正面 107 帧动画。
水平魔法弹绑定普攻，技能按压缩包动作层和特效层配对，特效放大 2 倍。
两名角色普攻和技能复用沧祈魔法弹音频及相同音量参数。
墨滴点击声保留原素材 0.22 秒、10560 个采样点和原速；保留柔化与较低响度，连续点击保留前一声尾音。
墨渊压缩包只提供技能2，两项服务端技能共用这组技能素材；普攻不再兼任技能。

API：{runtime['apiBaseUrl']}
WebSocket：{runtime['webSocketUrl']}
本 PC 包资源随包提供，无需上传 COS/CDN。

ZIP：{archive_path.stat().st_size / 1048576:.2f} MiB；解压后：{package_bytes / 1048576:.2f} MiB。
本轮重新验证：六个攻击动作及音效、正面角色显示、四种窗口比例、备战编队、按钮音效和程序启动。
未改动功能沿用上一版检查，来源记录在 validation-provenance.json。
服务器账号登录与完整战斗流程仍需实际账号验收。
详细说明见《双主角展示特效与音效修正-20261209.md》。
"""
    if profile.get('softWaterDropSound'):
        instructions = f"""书屿梦行 PC 服务器版 · 柔和水滴按钮声

运行 PC/ShuYuMengXing.exe；压缩包需完整解压后再运行。

本版已直接将面板内的墨滴点击声替换为柔和水滴声：较低的水泡共鸣、圆润起音、自然尾音，无纸面噪声。
保留 0.22 秒完整时长、原速播放、连续点击尾音和音量设置。页面入口仍使用原来的导航按钮声。
本版包含上一版双主角展示和特效修正。

API：{runtime['apiBaseUrl']}
WebSocket：{runtime['webSocketUrl']}
ZIP：{archive_path.stat().st_size / 1048576:.2f} MiB；解压后：{package_bytes / 1048576:.2f} MiB。

本轮重新检查：声音波形与响度、按钮点击／静音／连续播放、正式 PC 构建和成品启动。
其他未修改功能的检查沿用上一版，来源见 validation-provenance.json。
试听文件：柔和水滴声.wav、柔和水滴声-连续试听.wav。
"""
    if profile.get('navigationOnlySound'):
        instructions = f"""书屿梦行 PC 服务器版 · 仅保留页面翻页声

运行 PC/ShuYuMengXing.exe；压缩包需完整解压后再运行。

本版已移除面板内的墨滴／水滴点击声，只保留页面切换和返回主页时原有的翻页声。
面板内确认、领取、选择、页签等操作静音，原来的按钮功能保持正常。
面板点击也不再触发背景音乐避让；静音、音量和导航防重复触发均已验证。
ButtonClickPanel.wav 已从游戏资源删除。本版包含上一版的角色与特效修正。

API：{runtime['apiBaseUrl']}
WebSocket：{runtime['webSocketUrl']}
ZIP：{archive_path.stat().st_size / 1048576:.2f} MiB；解压后：{package_bytes / 1048576:.2f} MiB。

本轮重新检查：鼠标／触屏／键盘的面板静音与页面翻页声、实际页面按钮分类、静音／音量、禁止重复触发、背景音乐、正式构建和成品启动。
其他未修改功能沿用上一版检查，来源见 validation-provenance.json。
"""
    if profile.get('pageTurnSoundOnly'):
        instructions = f"""书屿梦行 PC 服务器版 · 翻页动画与声音同步

运行 PC/ShuYuMengXing.exe；压缩包完整解压后运行。

仅在翻页动画真正开始卷动时播放原有翻页声。
普通点击、面板内操作、没有翻页动画的页面切换保持静音。
加载等待、缺失截图、取消、禁用或零时长转场均不播放；重复 Reveal 不会重复触发。
保留用户音量／静音设置和翻页声自然尾音。

API：{runtime['apiBaseUrl']}
WebSocket：{runtime['webSocketUrl']}
ZIP：{archive_path.stat().st_size / 1048576:.2f} MiB；解压后：{package_bytes / 1048576:.2f} MiB。

本轮重新验证真实翻页动画与声画触发时机、面板与场景两种入口、取消／禁用／暂停、普通按钮静音和成品启动。
其他未改动功能沿用上一版检查，来源见 validation-provenance.json。
"""
    if profile.get('moyuanSkill1Checks'):
        instructions = f"""书屿梦行 PC 服务器版 · 墨渊动画补全

运行 PC/ShuYuMengXing.exe；压缩包完整解压后运行，保留同目录全部文件。

本版将新《男主(1).zip》的技能1动作层和特效层配成独立技能。
技能1为三道墨刃飞行及命中消散；技能2继续使用双龙，水平魔法弹仍为普通攻击。
新增动作和特效各保留 120 帧，源帧率 24 fps；角色沿用统一体型、脚底锚点与 BC7 图集。
技能1按现有战斗节奏播放 2.5 秒，支持战斗 2 倍速；命中时只通知一次战斗逻辑。
音效沿用沧祈魔法弹及相同音量参数，不导入素材中的背景音乐。
角色界面继续使用正面待机；编队预览保留原全身待机。
按钮仍仅在实际翻页动画开始时播放翻页声。

API：{runtime['apiBaseUrl']}
WebSocket：{runtime['webSocketUrl']}
PC 包资源随包提供，无需上传 COS/CDN。
ZIP：{archive_path.stat().st_size / 1048576:.2f} MiB；解压后：{package_bytes / 1048576:.2f} MiB。

本轮重新验证：双主角六个攻击动作、独立技能绑定、实际渲染、音效与体型、1×/2×播放、正式构建和成品启动。
未修改功能沿用上一版检查，来源见 validation/validation-provenance.json。
未使用实际账号进行服务器战斗结算；请在账号战斗中验收完整玩法。
"""
    if profile.get('onboardingStabilityChecks'):
        instructions = f"""书屿梦行 PC 服务器版 · 角色切换与建造引导修复

运行 PC/ShuYuMengXing.exe；压缩包需完整解压，保留同目录全部文件。

本版修复：
1. 角色切换的静态预览按原画布透明边缘计算尺寸，与正面动画保持相同体型和脚底位置。
2. 初始角色选择删除“稍后再选”，选择/预览/确认按钮文字居中放在按钮内。
3. 进入经营场景即收起“打开经营地图”旧提示，HOME数据就绪后自动确认该步骤。
4. 免费地块高亮可见约1秒后自动进入下一步，无需手动点继续；实际拖拽、建造、加速仍由玩家操作。
5. 建筑面板避让固定导航按钮，引导跟随建筑面板，消除两者相互避让引起的闪烁跳动。
保留上一版墨渊独立技能1、双主角动画，以及仅实际翻页时播放翻页声。

API：{runtime['apiBaseUrl']}
WebSocket：{runtime['webSocketUrl']}
ZIP：{archive_path.stat().st_size / 1048576:.2f} MiB；解压后：{package_bytes / 1048576:.2f} MiB。
PC资源随包提供，不需要上传COS/CDN。

重新验证：角色切换与静态/动画体型、选角按钮、完整建造引导与真实指针操作、六种窗口尺寸的面板位置，以及成品启动。
其他未修改功能沿用上一版验证，来源见 validation/validation-provenance.json。
未使用真实账号推进或重置新手教程；正式服务器下的完整流程请用测试账号验收。
"""
    if profile.get('onboardingFeatureFlowChecks'):
        instructions = f"""书屿梦行 PC 服务器版 · 经营功能教程衔接修复（2026-12-14）

运行 PC/ShuYuMengXing.exe；压缩包需完整解压，保留同目录全部文件。

本次修复：
1. 补充工时打开后，引导跟随实际面板；读取数据时保留面板内锚点，显示当前提示。删除“关闭供给”按钮，保留右上角关闭按钮。
2. 功能教程介绍先引导返回主页、进入正确页面，再教学具体操作。居民入驻依次指向建筑、分配居民、居民头像卡片。
3. 解锁支持净化材料、金币和钻石三类：先点具体地块，再看真实费用/余额，最后由玩家确认。材料不足会说明条件并提供关闭入口；不自动消费或伪造完成。
4. 战斗播放期间隐藏所有引导，拒绝同版本不同步骤的迟到快照，下一步出现时立即清理旧提示残影。
5. 保留上一版角色切换、选角按钮、经营地图自动观察、建造拖拽/加速及建筑面板闪烁修复。
6. 对照用户提供的12步主线与7条独立教程复核：装备定位具体卡片、穿戴按钮及角色头像；编队保存与非空奖励结算后立即收起已完成的旧提示。完整逐步清单见《经营功能教程衔接修复-20261214.md》。

API：{runtime['apiBaseUrl']}
WebSocket：{runtime['webSocketUrl']}
ZIP：{archive_path.stat().st_size / 1048576:.2f} MiB；解压后：{package_bytes / 1048576:.2f} MiB。
PC资源随包提供，不需要上传COS/CDN。

验证：离线场景中的真实鼠标/触屏射线、供给数据加载与完成确认、居民导航、净化/金币/钻石解锁、余额不足、迟到快照及旧提示残影；另检查角色展示、建筑面板布局、战斗表现和成品启动。
报告在 validation；未修改功能复用报告的来源见 validation-provenance.json。
没有使用真实账号消费、重置或推进教程；服务器真实账号下的完整业务流程仍需验收。
"""
    if profile.get('onboardingPacingChecks'):
        instructions = f"""书屿梦行 PC 服务器版 · 新手引导衔接精简（2026-12-14）

运行 PC/ShuYuMengXing.exe；压缩包需完整解压，保留同目录全部文件。

本次基于 OnboardingFlowComplete 修复：
1. 实际操作成功优先查询当前教程；ACK 成功直接使用返回的下一步，不再额外全量查询。
2. 普通业务轮询由8秒改为3秒，已成功操作等待对账时为1秒；正常队列续接不再固定等待5秒。网络错误与服务器重试限流仍保留。
3. 打开按钮、关闭窗口等本地操作只更新锚点；不再每次点击都查询全部教程。
4. 独立补给、驻守教程：进入正确页面和面板后自动确认介绍，实际操作成功后的结束确认自动提交，不再连续要求点继续。
5. 驻守介绍切到实际操作保留已找到的建筑和居民目标，避免重新扫描；实际居民列表和入驻仍以服务器为准。
6. 主线食品认知保留一次“知道了”，无需消耗食物。解锁费用、实际补给、居民入驻、建造与加速仍由玩家确认。

API：{runtime['apiBaseUrl']}
WebSocket：{runtime['webSocketUrl']}
资源随包提供，无需上传COS/CDN。
ZIP：{archive_path.stat().st_size / 1048576:.2f} MiB；解压后：{package_bytes / 1048576:.2f} MiB。

本轮重新执行引导真实控件/射线、供给、业务步骤、查询队列与服务端退避规则回归，以及构建和成品启动检查。
未使用真实账号推进教程或消耗资源。此优化减少客户端冗余等待，不承诺服务器响应时间。
完整审查记录见《新手引导等待与重复步骤审查-20261214.md》。
"""
    if profile.get('battleRoundChecks'):
        instructions = f"""书屿梦行 PC 服务器版 · 双主角技能与回合展示（2026-12-14）

运行 PC/ShuYuMengXing.exe；压缩包需完整解压，保留同目录全部文件。

本次基于 OnboardingPacing 增量更新：
1. 夏织的双鸟、弧形墨刃；墨渊的三道墨刃、双龙，四枚图标统一尺寸与边框占比。
2. 点击技能使用现有纸张说明窗口；目标、伤害倍率、属性与冷却从服务器读取。未拥有主角的预览也读取服务器技能定义。
3. 战斗中央在每回合行动前短暂显示“第 N 回合”，使用提供的纹饰与字体形状，数字随真实回合变化。
4. 回合展示支持 2 倍速、暂停恢复、切关与退出清理，图案和文字等比缩放，不阻挡按钮。

API：{runtime['apiBaseUrl']}
WebSocket：{runtime['webSocketUrl']}
PC资源随包提供，无需另行上传 COS/CDN。本目录不是微信小游戏导出包。
ZIP：{archive_path.stat().st_size / 1048576:.2f} MiB；解压后：{package_bytes / 1048576:.2f} MiB。

本轮重新验证技能图标、介绍窗口、未拥有主角预览、回合展示生命周期、战斗倍速与引导战斗回归，并检查正式构建及成品启动。
其他未修改功能的历史检查来源见 validation-provenance.json。
未使用真实账号消费或推进战斗。技能数据为当前只读接口结果，线上完整对战仍请自行验收。
"""
    if profile.get('settlementGuidePolishChecks'):
        instructions = f"""书屿梦行 PC 服务器版 · 结算与教程衔接优化（2026-12-15）

运行 PC/ShuYuMengXing.exe。压缩包需完整解压，保留同目录全部文件。

本次基于 ProtagonistSkillsRound 更新：
1. 冒险奖励到账窗口改为随内容收紧的中型纸张窗口；无奖励或少量奖励减少留白，长列表滚动查看。
2. 居民入驻后进入地块解锁教程，先指向当前建筑窗口的关闭按钮；关闭后再指向未解锁地块。
3. 工时认知步骤在实际打开并加载后展示片刻自动衔接，删除多余的“知道了”。实际选择食物、确认补充仍由玩家操作；服务端成功记录按教程实例保留，避免临时切换教程后再次要求同一操作。
4. 签到可领取红点改为 36×36；邮件和站内提醒标记改为 20×20，使用更鲜艳的红色与浅色细边。已读/可领取条件保持原业务逻辑。

API：{runtime['apiBaseUrl']}
WebSocket：{runtime['webSocketUrl']}
PC资源随包提供，无需另外上传 COS/CDN。
ZIP：{archive_path.stat().st_size / 1048576:.2f} MiB；解压后：{package_bytes / 1048576:.2f} MiB。

检查报告在 validation，截图来自离线真实控件验证；未使用真实账号消费或重置、推进教程。
服务器当前读取到补给/驻守教程已完成、解锁处于实际体验步骤，因此线上从头衔接仍需自行验收。
"""
    if profile.get('onboardingV198Checks'):
        instructions = f"""# 书屿梦行 PC 服务器版 · 新手教程 V198（2026-12-15）

运行 PC/ShuYuMengXing.exe。压缩包需完整解压，保留同目录全部文件。

本版按《接口文档(4)》第 56 节接入新版教程，从必选初始角色开始。客户端识别 18 条主线/通用教程与 46 条页内教程，按服务器下发的条件和冻结版本展示，不会让玩家一次性依次完成全部教程。

建造拖拽、建造加速、首次收取、补充工时、居民入驻和地块解锁按实际控件衔接。入驻后先关闭窗口再解锁；业务操作成功后读取服务器进度，不用动画或本地确认冒充业务完成。“退出引导”暂时收起；永久跳过需要二次确认并遵循服务器权限。

API：{runtime['apiBaseUrl']}
WebSocket：{runtime['webSocketUrl']}
PC资源随包提供，无需另外上传 COS/CDN。本目录不是微信小游戏导出包。
ZIP：{archive_path.stat().st_size / 1048576:.2f} MiB；解压后：{package_bytes / 1048576:.2f} MiB。

## 备份与回滚

完整改造前备份：D:/ShuYuMengXing/Backups/20261215-Before-OnboardingV198。
源码与资源、旧 PC 成品均已备份并验证。回滚工具恢复到独立空目录；恢复客户端不会重置服务端账号进度。具体命令见同目录的新手教程V198-接入与回滚.md。

## 测试边界

本次完成离线流程、实际 UI 射线、协议与成品启动检查；没有消费或重置正式账号。报告和历史验证来源在 validation。
实施期间服务器仍返回旧版通用列表，页内索引返回 404。新版需要服务器发布后联调。已有账号保留首次冻结版本，不会强制从选角重播；全流程请使用新测试账号或由服务端提供明确的测试重置流程。
原先隐藏的“读取配方”按钮不恢复；对应教程只在实际入口可用时出现。建筑升级确认不虚构下一等级报价，准确费用及耗时仍需后端提供正式预览字段。
{('当前版本策略联网检查返回 HTTP ' + str(runtime['policyHttpStatus']) + '，本地成品检查已通过；服务端恢复后需重新验证登录。' if server_unavailable else '')}
"""
    (delivery / "先读我-PC服务器版.md").write_text(instructions, encoding="utf-8")
    print(json.dumps({key: manifest[key] for key in ("platform", "apiBaseUrl", "extractedBytes", "zipBytes", "zipSha256")}, indent=2, ensure_ascii=False))


if __name__ == "__main__":
    main()
