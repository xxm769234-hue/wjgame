using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using TMPro;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

public static partial class ValidateOnboardingBattle
{
    private const BindingFlags Members = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    private static int checks;
    private static int enemyTextures;
    private static string output;
    private static Canvas canvas;
    private static Camera camera;
    private static RectTransform field;
    [Serializable] private sealed class Profile { public string outputDirectory; }

    public static void RunAll()
    {
        Run();
        ValidateWorkTimeInteraction.Run();
        ValidateResourceBubblePlacement.Run();
        ValidatePcVisuals.Run();
        ValidateHomeTextEdges.Run();
        ValidatePcBackgrounds.Run();
    }

    public static void Run()
    {
        Profile profile = JsonUtility.FromJson<Profile>(File.ReadAllText("ProjectSettings/WindowsRelease.json"));
        output = Path.Combine(Path.GetDirectoryName(profile.outputDirectory), "Checks");
        Directory.CreateDirectory(output);
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        VerifyOnboarding();
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        VerifyBattle();
        VerifyFormationPersistence();
        VerifyBuffPresentation();
        VerifyBattleGuidePolish();
        VerifyEnemyTextures();
        File.WriteAllText(Path.Combine(output, "onboarding-battle-check.json"), "{\"passed\":true,\"checks\":" + checks
            + ",\"liveAccountActions\":false,\"enemyTextures\":" + enemyTextures + "}");
        Debug.Log("[OnboardingBattle] PASS " + checks + " checks; no account mutation.");
    }

    private static void VerifyOnboarding()
    {
        Type type = Type.GetType("PlayerOnboardingManager, WeijunGameProject", true);
        GameObject owner = new GameObject("Onboarding Validation");
        owner.SetActive(false);
        Component manager = owner.AddComponent(type);
        Invoke(manager, "EnsureOverlay");
        ((Behaviour)manager).enabled = false;
        owner.SetActive(true);
        Type snapshotType = type.GetNestedType("OnboardingCurrentData", BindingFlags.NonPublic);
        Type stepType = type.GetNestedType("OnboardingStepData", BindingFlags.NonPublic);
        object snapshot = JsonUtility.FromJson("{\"available\":true,\"contractVersion\":2,\"guideCode\":\"SUPPLY_FLOW\",\"instanceId\":10,\"guideVersion\":1,\"stateVersion\":3,\"status\":\"IN_PROGRESS\",\"currentStep\":{\"stepCode\":\"SUPPLY_ONCE\",\"actionKey\":\"OPEN_SUPPLY\",\"completionType\":\"BUSINESS_EVENT\"}}", snapshotType);
        Set(manager, "currentSnapshot", snapshot);
        Check(!(bool)Invoke(manager, "RecordBusinessSuccess", "OPEN_PRODUCTION"), "Unrelated success cannot complete supply step.");
        Check((bool)Invoke(manager, "RecordBusinessSuccess", "OPEN_SUPPLY"), "Confirmed supply success releases its guide.");
        string identity = Get<string>(manager, "completedBusinessStep");
        Set(snapshot, "stateVersion", 4L);
        Check(identity == (string)type.GetMethod("BusinessStepIdentity", Members).Invoke(null, new[] { snapshot }), "Same step refresh cannot reopen consumed supply.");
        Set(snapshot, "instanceId", 11L);
        Check(identity != (string)type.GetMethod("BusinessStepIdentity", Members).Invoke(null, new[] { snapshot }), "New guide instance does not inherit completion.");
        Check((bool)Invoke(manager, "ShouldPreserveCurrentStep", 8004, null), "Progress sync conflict preserves valid active step.");
        Set(snapshot, "available", false);
        Check(!(bool)Invoke(manager, "ShouldPreserveCurrentStep", 8004, null), "Unavailable server step is not retained.");
        Set(snapshot, "available", true);
        Check(!(bool)Invoke(manager, "ShouldPreserveCurrentStep", 8001, null), "Invalid guide configuration remains visible as recovery.");
        foreach (string action in new[] { "OPEN_HOME_MAP", "OPEN_LAND_PLACEMENT", "OPEN_BUILDING_PANEL", "FOCUS_BUILDING",
            "OPEN_CARD_DRAW", "OPEN_NPC_UPGRADE", "OPEN_FORMATION", "OPEN_ADVENTURE", "OPEN_PRODUCTION",
            "OPEN_SUPPLY", "OPEN_NPC_SETTLEMENT", "OPEN_EQUIPMENT", "OPEN_EXPANSION", "OPEN_TASKS",
            "OPEN_SIGN_IN", "OPEN_AFK", "OPEN_SHOP", "OPEN_MAIL", "OPEN_FRIENDS" })
        {
            object supported = JsonUtility.FromJson("{\"stepCode\":\"INTRO\",\"actionKey\":\"" + action
                + "\",\"completionType\":\"CLIENT_ACK\",\"presentationType\":\"SPOTLIGHT\",\"inputMode\":\"ALLOW_TARGET_ONLY\"}", stepType);
            Check((bool)type.GetMethod("IsSupportedStep", Members).Invoke(null, new[] { supported }), "Tutorial action contract supported: " + action);
        }

        object step = JsonUtility.FromJson("{\"stepCode\":\"UPGRADE_NPC\",\"actionKey\":\"OPEN_NPC_UPGRADE\",\"completionType\":\"BUSINESS_EVENT\",\"presentationType\":\"SPOTLIGHT\"}", stepType);
        string content = (string)type.GetMethod("StepContent", Members).Invoke(null, new[] { step });
        Check(content.Contains("所需资源") && !content.Contains("2 级"), "Upgrade instructions do not invent a target level.");
        GameObject overlay = Get<GameObject>(manager, "overlayObject");
        Canvas guideCanvas = overlay.GetComponentInParent<Canvas>(true);
        guideCanvas.GetComponent<CanvasScaler>().enabled = false;
        guideCanvas.renderMode = RenderMode.WorldSpace;
        RectTransform root = (RectTransform)guideCanvas.transform;
        root.position = Vector3.zero;
        root.localScale = Vector3.one;
        root.sizeDelta = new Vector2(1920, 1080);
        Button button = MakeButton("SummonEntry", root, new Vector2(350, 0), new Vector2(400, 140));
        Image icon = new GameObject("IconPatch", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        icon.transform.SetParent(button.transform, false);
        icon.rectTransform.sizeDelta = new Vector2(300, 100);
        icon.sprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 2, 2), Vector2.one * .5f);
        icon.preserveAspect = true;
        object[] targetArgs = { icon.rectTransform, null };
        Invoke(manager, "TryGetTargetRect", targetArgs);
        Rect targetRect = (Rect)targetArgs[1];
        Check(Mathf.Abs(targetRect.width - targetRect.height) < 1f, "Summon spotlight fits drawn icon, not wide button.");
        Invoke(manager, "BindTargetButton", step, icon.rectTransform);
        Check(Get<Button>(manager, "boundTargetButton") == button, "Icon spotlight retains actual parent button action.");
        Invoke(manager, "UnbindTargetButton");
        PlayerOnboardingGameplayBridge bridge = new GameObject("Drag Bridge Validation").AddComponent<PlayerOnboardingGameplayBridge>();
        typeof(PlayerOnboardingGameplayBridge).GetField("_instance", Members).SetValue(null, bridge);
        Set(bridge, "_step", JsonUtility.FromJson("{\"stepCode\":\"PLACE_FARM_LAND\"}", typeof(PlayerOnboardingGameplayBridge).GetNestedType("Step", BindingFlags.NonPublic)));
        RectTransform destination = new GameObject("Drag Destination", typeof(RectTransform)).GetComponent<RectTransform>();
        destination.SetParent(root, false);
        destination.anchoredPosition = new Vector2(-300, -150);
        destination.sizeDelta = new Vector2(100, 100);
        Set(bridge, "_worldTarget", destination);
        Set(bridge, "_worldTargetClickable", false);
        Check(PlayerOnboardingGameplayBridge.DragDestination == destination, "Placement exposes a nonblocking destination for drag guidance.");
        Set(manager, "resolvedTarget", icon.rectTransform);
        Set(step, "stepCode", "PLACE_FARM_LAND");
        Check((bool)Invoke(manager, "ApplyTargetPresentation", step, true), "Drag spotlight resolves source and destination.");
        bool gapShaded = false;
        foreach (Image blocker in Get<Image[]>(manager, "inputBlockers"))
        {
            Rect blocked = new Rect(blocker.rectTransform.anchoredPosition - blocker.rectTransform.sizeDelta * .5f, blocker.rectTransform.sizeDelta);
            Check(!blocker.gameObject.activeSelf || !blocked.Contains(new Vector2(350, 0)) && !blocked.Contains(new Vector2(-300, -150)), "Drag source and destination stay open.");
            gapShaded |= blocker.gameObject.activeSelf && blocked.Contains(new Vector2(0, -75));
        }
        Check(gapShaded, "Space between drag targets remains shaded instead of forming a large empty frame.");
        UnityEngine.Object.DestroyImmediate(bridge.gameObject);
        Set(step, "stepCode", "UPGRADE_NPC");
        Get<TMP_Text>(manager, "titleText").text = "伙伴升级";
        Invoke(manager, "SetContentText", content);
        Invoke(manager, "UseCompactPanelLayout", new Vector2(520, 220));
        object presentation = type.GetField("presentationFx", Members).GetValue(manager);
        Set(presentation, "showT", 1f);
        overlay.SetActive(true);
        canvas = guideCanvas;
        camera = new GameObject("Onboarding Render Camera", typeof(Camera)).GetComponent<Camera>();
        camera.transform.position = new Vector3(0, 0, -10);
        camera.orthographic = true;
        camera.orthographicSize = 540;
        camera.enabled = false;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(.65f, .7f, .75f);
        canvas.worldCamera = camera;
        foreach (Vector2 size in new[] { new Vector2(1280, 720), new Vector2(1920, 1080), new Vector2(2560, 1080), new Vector2(1440, 1080) })
        {
            root.sizeDelta = size;
            Canvas.ForceUpdateCanvases();
            Rect hole = new Rect(100, -50, 140, 90);
            Invoke(manager, "SetInputBlockerRects", hole);
            float area = 0f;
            foreach (Image blocker in Get<Image[]>(manager, "inputBlockers"))
                if (blocker.gameObject.activeSelf) area += blocker.rectTransform.rect.width * blocker.rectTransform.rect.height;
            Check(Mathf.Abs(area + hole.width * hole.height - size.x * size.y) < 2f, "Mask surrounds target across viewport " + size);
            Invoke(manager, "ApplyTargetPresentation", step, true);
            foreach (Image blocker in Get<Image[]>(manager, "inputBlockers"))
                if (blocker.gameObject.activeSelf) Check(blocker.color.a >= .6f, "Tutorial surrounding mask stays dark and translucent.");
        }
        root.sizeDelta = new Vector2(1920, 1080);
        Canvas.ForceUpdateCanvases();
        Invoke(manager, "ApplyTargetPresentation", step, true);
        Get<Image>(manager, "overlayImage").color = Color.clear;
        Capture("tutorial-upgrade-mask");
        Type homeType = Type.GetType("HomePageUI, WeijunGameProject", true);
        GameObject homeObject = new GameObject("Summon Owner");
        homeObject.SetActive(false);
        Component home = homeObject.AddComponent(homeType);
        Type revealType = Type.GetType("SummonRevealPlayer, WeijunGameProject", true);
        Component reveal = new GameObject("Summon Reveal").AddComponent(revealType);
        Set(home, "summonReveal", reveal);
        Check((bool)homeType.GetProperty("IsOnboardingSummonPresentationActive").GetValue(home), "Active summon reveal suspends tutorial.");
        reveal.gameObject.SetActive(false);
        Check(!(bool)homeType.GetProperty("IsOnboardingSummonPresentationActive").GetValue(home), "Tutorial resumes after summon reveal.");

        ProductionWorkTimePanel supply = new GameObject("Supply Validation").AddComponent<ProductionWorkTimePanel>();
        GameObject popup = new GameObject("Popup", typeof(RectTransform));
        popup.SetActive(false);
        Set(supply, "popupObject", popup);
        Set(supply, "popupRect", (RectTransform)popup.transform);
        Set(supply, "openButton", button);
        Check(supply.ResolveOnboardingTarget() == button.transform && !popup.activeSelf, "Supply guide never opens closed popup on resolve.");
        popup.SetActive(true);
        Set(supply, "continuousMode", true);
        Set(supply, "manualTab", button);
        Check(supply.ResolveOnboardingTarget() == button.transform && supply.OnboardingHint.Contains("手动"), "Supply points to manual tab.");
        Set(supply, "continuousMode", false);
        Get<List<Button>>(supply, "fuelButtons").Add(button);
        Check(supply.ResolveOnboardingTarget() == button.transform && supply.OnboardingHint.Contains("食物"), "Supply selects usable food.");
        Set(supply, "selectedFuel", new ProductionFuelResponse { itemId = 1, maxConsumableQuantity = 5 });
        Set(supply, "selectedQuantity", 1L);
        Set(supply, "confirmButton", button);
        Check(supply.ResolveOnboardingTarget() == button.transform && supply.OnboardingHint.Contains("确认补充"), "Supply points to final confirmation.");
        Set(supply, "workTimeRequestRunning", true);
        Check(supply.ResolveOnboardingTarget() == null, "In-flight request cannot be submitted again by tutorial.");
        Set(supply, "workTimeRequestRunning", false);
        popup.SetActive(false);
        for (int repeat = 0; repeat < 10; repeat++)
        {
            supply.ResolveOnboardingTarget();
            Check(!popup.activeSelf, "Polling cannot reopen completed supply popup.");
        }

        LandInfoPanel landPanel = new GameObject("Farm Panel Validation").AddComponent<LandInfoPanel>();
        LandSlotController slot = new GameObject("Tutorial Farm").AddComponent<LandSlotController>();
        Set(slot, "runtimePlayerLandId", 1);
        Set(slot, "currentLand", ScriptableObject.CreateInstance<LandConfig>());
        Set(slot, "currentBuilding", ScriptableObject.CreateInstance<BuildingConfig>());
        Set(slot, "playerBuildingId", 1);
        Set(slot, "buildingEndsAt", Time.realtimeSinceStartup + 600f);
        FieldInfo status = slot.GetType().GetField("buildingStatus", Members);
        status.SetValue(slot, Enum.Parse(status.FieldType, "BUILDING"));
        Set(landPanel, "current", slot);
        Set(landPanel, "panel", popup);
        popup.SetActive(true);
        Set(landPanel, "instantFinishButton", button);
        Check(landPanel.ResolveOnboardingTarget(slot, 1, true, out string hint) == button.transform && hint.Contains("万能彩墨"), "Farm guide targets accelerate button.");
        RectTransform quote = new GameObject("Quote", typeof(RectTransform)).GetComponent<RectTransform>();
        Set(landPanel, "instantFinishPopup", quote);
        Set(landPanel, "instantFinishConfirmButton", button);
        Set(landPanel, "instantFinishQuote", new BuildingInstantFinishQuoteResponse { enabled = true, affordable = true });
        Check(landPanel.ResolveOnboardingTarget(slot, 1, true, out hint) == button.transform && hint.Contains("确认加速"), "Farm guide requests explicit quoted confirmation.");
        Set(landPanel, "instantFinishBusy", true);
        Check(landPanel.ResolveOnboardingTarget(slot, 1, true, out hint) == null, "Farm quote busy state has no repeat click target.");
        UnityEngine.Object.DestroyImmediate(owner);
        UnityEngine.Object.DestroyImmediate(homeObject);
    }

    private static void VerifyBattle()
    {
        CreateBattleScene();
        BattleActorAnimation mage = Actor("Elite04", false, new Vector2(570, -100));
        BattleActorAnimation guard = Actor("Elite02", false, new Vector2(570, 150));
        BattleActorAnimation alchemist = Actor("Alchemist", true, new Vector2(-630, -60));
        BattleActorAnimation cangqi = Actor("Cangqi", true, new Vector2(-630, 200));
        BattleActorAnimation[] friends = { alchemist, cangqi, Actor("Swordsman", true, new Vector2(-400, -160)) };
        BattleActorAnimation[] enemies = { mage, guard, Actor("Elite01", false, new Vector2(370, -230)), Actor("Elite03", false, new Vector2(370, 80)) };
        BattleAnimationSequence mageSkill = Load("Enemies/EliteEnemies/Elite04/Elite04_Skill");
        Check(mageSkill.effects[0].placement == BattleEffectPlacement.EnemyGround && Mathf.Approximately(mageSkill.effects[0].width, 3.6f), "Mage debuff preserves enlarged per-recipient effects.");
        BattleActionEffects effects = mage.GetComponent<BattleActionEffects>();
        effects.Begin(mage, mageSkill, friends[0], enemies, friends, 0, friends);
        effects.Sample(51);
        Check(Instances(effects).Count == friends.Length, "Mage spawns one effect per affected hero.");
        foreach (object instance in Instances(effects))
        {
            BattleActorAnimation recipient = Get<BattleActorAnimation>(instance, "recipient");
            Vector2 destination = (Vector2)Invoke(effects, "Destination", instance);
            Vector2 feet = field.InverseTransformPoint((Vector3)Invoke(recipient, "GroundShadowCenter"));
            Check(Mathf.Abs(destination.x - feet.x) < .01f && Mathf.Abs(destination.y - feet.y - recipient.BodyHeight * .5f) < .01f,
                "Mage debuff follows each recipient's torso at half body height.");
        }
        Capture("battle-mage-per-target");
        effects.Clear();
        BattleAnimationSequence guardSkill = Load("Enemies/EliteEnemies/Elite02/Elite02_Normal");
        effects = guard.GetComponent<BattleActionEffects>();
        effects.Begin(guard, guardSkill, friends[0], enemies, friends, 0, friends);
        effects.Sample(17);
        foreach (object instance in Instances(effects))
        {
            Vector2 origin = Get<Vector2>(instance, "launchPosition");
            Vector2 destination = (Vector2)Invoke(effects, "Destination", instance);
            Check(origin.y > destination.y + 60f && Mathf.Abs(origin.x - destination.x) > 35f, "Guard sword starts diagonally above its own recipient.");
        }
        Capture("battle-guard-overhead");
        effects.Sample(25);
        Capture("battle-guard-descending");
        effects.Clear();
        BattleAnimationSequence meteor = Load("Characters/Cangqi/Cangqi_SkillAttack_02/Cangqi_SkillAttack_02");
        effects = cangqi.GetComponent<BattleActionEffects>();
        effects.Begin(cangqi, meteor, enemies[0], friends, enemies, 0, enemies);
        float fullScale = Get<float>(Instances(effects)[0], "formationScale");
        foreach (float frame in new[] { 15f, 40f, 65f, 90f })
        {
            effects.Sample(frame);
            Check(Mathf.Approximately(fullScale, Get<float>(Instances(effects)[0], "formationScale")), "Meteor formation scale stays constant throughout cast.");
        }
        Capture("battle-meteor-full-formation");
        effects.Clear();
        effects.Begin(cangqi, meteor, enemies[0], friends, enemies, 0, new[] { enemies[0] });
        Check(Mathf.Approximately(fullScale, Get<float>(Instances(effects)[0], "formationScale")), "Meteor coverage does not shrink to remaining hit recipients.");
        effects.Clear();
        foreach (string name in new[] { "Alchemist_Buff_01", "Alchemist_Buff_02" })
        {
            BattleAnimationSequence buff = Load("Characters/Alchemist/" + name + "/" + name);
            BattleActorAnimation[] recipients = buff.targetsEnemy ? enemies : friends;
            effects = alchemist.GetComponent<BattleActionEffects>();
            effects.Begin(alchemist, buff, recipients[0], friends, enemies, 0, recipients);
            effects.Sample(38);
            Check(Instances(effects).Count == recipients.Length && buff.effects[0].opacity == 1f, "Alchemist status effects cover every actual recipient at full opacity.");
            Capture("battle-" + name);
            effects.Clear();
        }
        BattleAnimationSequence backstab = Load("Characters/Assassin/Assassin_SkillAttack_01/Assassin_SkillAttack_01");
        Check(backstab.impactFrames.Length == 1 && backstab.followUpTargetReactionFrame == 0, "Backstab has exactly one hit reaction.");
        guard.ReceiveImpact(0, null, Vector2.left, true, 0);
        float elapsed = Get<float>(guard, "elapsed") + .12f;
        Set(guard, "elapsed", elapsed);
        for (int hit = 0; hit < 8; hit++) guard.ReceiveImpact(hit, null, Vector2.left, true, .1f);
        Check(Mathf.Approximately(Get<float>(guard, "elapsed"), elapsed), "Repeated damage preserves ongoing reaction progress.");
        Check(!guard.HitStopped, "Repeated damage cannot freeze the hurt pose indefinitely.");
        Check(guard.Resolve(BattleAnimationAction.Hit, null, 0) != null, "Real enemy reaction clip remains available.");
        IdleAdventureBattleBuff damage = IdleAdventureBattleBuff.StatBuff("focus", "战意", IdleAdventureBuffCategory.Benefit, IdleAdventureBuffSource.Other, 2, 0, 0, 0);
        damage.ApplyRule2("ALL_DAMAGE", .15f, "ACTION", 2, "buff_battle_focus");
        MethodInfo icon = typeof(IdleAdventureActorView).GetMethod("ResolveBuffIconKey", Members);
        Check((string)icon.Invoke(null, new object[] { damage, "↑" }) == "StatUp", "All-damage increase is not labeled attack increase.");
        damage.ApplyRule2("DEFENSE_RATE", -.15f, "ACTION", 2, "buff_battle_focus");
        Check((string)icon.Invoke(null, new object[] { damage, "↓" }) == "DefenseDown", "Actual server effect overrides stale icon hints.");
    }

    private static void CreateBattleScene()
    {
        canvas = new GameObject("Battle Test Canvas", typeof(RectTransform), typeof(Canvas)).GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        ((RectTransform)canvas.transform).sizeDelta = new Vector2(1920, 1080);
        camera = new GameObject("Battle Test Camera", typeof(Camera)).GetComponent<Camera>();
        camera.transform.position = new Vector3(0, 0, -10);
        camera.orthographic = true;
        camera.orthographicSize = 540;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(.12f, .15f, .2f);
        camera.enabled = false;
        canvas.worldCamera = camera;
        field = new GameObject("Battlefield", typeof(RectTransform)).GetComponent<RectTransform>();
        field.SetParent(canvas.transform, false);
        field.sizeDelta = new Vector2(1920, 1080);
    }

    private static void VerifyFormationPersistence()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        CreateBattleScene();
        IdleAdventureActorView slot = new GameObject("Formation Slot", typeof(RectTransform)).AddComponent<IdleAdventureActorView>();
        slot.transform.SetParent(field, false);
        MethodInfo resolvePositions = typeof(IdleAdventureModeController).GetMethod("FullFormationPositions", Members);
        Vector3[] positions = (Vector3[])resolvePositions.Invoke(null, new object[] { new[] { slot }, false });
        Check(positions.Length == 6, "Full formation contains every slot even when views are unbound.");
        BattleActorAnimation cangqi = Actor("Cangqi", true, new Vector2(-630, -100));
        string[] appearances = { "Elite02", "Elite04", "Elite03", "Elite01", "MinorStone", "MinorWolf" };
        BattleActorAnimation[] enemies = new BattleActorAnimation[appearances.Length];
        for (int index = 0; index < enemies.Length; index++) enemies[index] = Actor(appearances[index], false, field.InverseTransformPoint(positions[index]));
        BattleAnimationSequence meteor = Load("Characters/Cangqi/Cangqi_SkillAttack_02/Cangqi_SkillAttack_02");
        BattleActionEffects effects = cangqi.GetComponent<BattleActionEffects>();
        effects.Begin(cangqi, meteor, enemies[0], new[] { cangqi }, enemies, 0, enemies, positions);
        effects.Sample(65);
        object original = Instances(effects)[0];
        float scale = Get<float>(original, "formationScale");
        Vector2 center = Get<Vector2?>(original, "formationPosition").Value;
        Vector2 size = Get<Image>(original, "image").rectTransform.sizeDelta;
        Capture("meteor-six-enemies");
        effects.Clear();
        for (int index = 1; index < enemies.Length; index++)
        {
            enemies[index].Cancel();
            enemies[index].gameObject.SetActive(false);
            Check(!enemies[index].IsBound, "Defeated enemy loses its animation binding.");
        }
        slot.gameObject.SetActive(false);
        positions = (Vector3[])resolvePositions.Invoke(null, new object[] { new[] { slot }, false });
        effects.Begin(cangqi, meteor, enemies[0], new[] { cangqi }, new[] { enemies[0] }, 1, new[] { enemies[0] }, positions);
        effects.Sample(65);
        object surviving = Instances(effects)[0];
        Check(Mathf.Approximately(scale, Get<float>(surviving, "formationScale")), "Meteor scale survives removal of five enemy bindings.");
        Check(Vector2.Distance(center, Get<Vector2?>(surviving, "formationPosition").Value) < .01f, "Meteor center stays fixed after enemies disappear.");
        Check(Vector2.Distance(size, Get<Image>(surviving, "image").rectTransform.sizeDelta) < .01f, "Rendered meteor dimensions match with six enemies and one survivor.");
        foreach (object instance in Instances(effects))
            Check(Get<BattleActorAnimation>(instance, "recipient") == enemies[0], "Dead actors are not added as impact recipients by full-field presentation.");
        Capture("meteor-one-enemy");
        effects.Clear();
    }

    private static void VerifyBuffPresentation()
    {
        GameObject owner = new GameObject("Buff Playback Validation");
        owner.SetActive(false);
        IdleAdventureModeController controller = owner.AddComponent<IdleAdventureModeController>();
        List<IdleAdventureCombatant> party = Get<List<IdleAdventureCombatant>>(controller, "friendlies");
        for (int slot = 0; slot < 3; slot++)
        {
            GameObject target = new GameObject("Buff Recipient " + slot);
            target.transform.SetParent(owner.transform);
            IdleAdventureCombatant combatant = target.AddComponent<IdleAdventureCombatant>();
            combatant.ApplyBackendState("F" + slot, "Target", 100, slot == 2 ? 0 : 100, 20, 10, 5, true, slot,
                IdleAdventureDamageAttribute.Physical, null);
            party.Add(combatant);
        }
        Invoke(controller, "RegisterBackendRuntimeCombatants", party);
        IdleAdventureActiveBuffResponse focus = new IdleAdventureActiveBuffResponse
        {
            buff_key = "battle_focus", display_name = "战意集中", source = "CHARACTER_SKILL", category = "BENEFIT",
            effect_type = "ALL_DAMAGE", effect_value = .15f, duration_unit = "TARGET_ACTION", remaining_actions = 3
        };
        IdleAdventureBattleActionResponse action = new IdleAdventureBattleActionResponse
        {
            effect_type = "BUFF", action_type = "BUFF", applied_buffs = new[] { focus },
            targets = new[]
            {
                new IdleAdventureBattleTargetResponse { runtime_id = "F0", has_health_after = false, has_defeated = false },
                new IdleAdventureBattleTargetResponse { runtime_id = "F1", has_health_after = false, has_defeated = false },
                new IdleAdventureBattleTargetResponse { runtime_id = "F2", has_health_after = false, has_defeated = false }
            }
        };
        Invoke(controller, "ApplyBackendActionResults", action);
        Check(party[0].ActiveBuffs.Count == 1 && party[1].ActiveBuffs.Count == 1, "Group buff appears at its own action before round reconciliation.");
        Check(party[2].ActiveBuffs.Count == 0, "Buff action cannot add icons to defeated recipients.");
        Check(party[0].CurrentHealth == 100 && party[0].Attack == 20, "Buff presentation preserves authoritative health and base attack.");
        Check(party[0].ActiveBuffs[0].RateEffect == "ALL_DAMAGE" && party[0].ActiveBuffs[0].DisplayCount == 3, "Displayed buff uses returned effect and duration.");
        focus.remaining_actions = 2;
        Invoke(controller, "ApplyBackendActionResults", action);
        Check(party[0].ActiveBuffs.Count == 1 && party[0].ActiveBuffs[0].DisplayCount == 2, "Repeated buff response replaces returned duration without duplicate stacking.");
        action.applied_buffs = new[] { new IdleAdventureActiveBuffResponse
        {
            buff_key = "armor_break", source = "CHARACTER_SKILL", category = "DETRIMENT",
            effect_type = "DEFENSE_RATE", effect_value = -.2f, duration_unit = "TARGET_ACTION", remaining_actions = 2
        } };
        action.targets = new[] { action.targets[1] };
        Invoke(controller, "ApplyBackendActionResults", action);
        Check(party[1].ActiveBuffs.Count == 2 && party[0].ActiveBuffs.Count == 1, "Debuff appears only on the server-listed recipient and preserves earlier buffs.");
        action.effect_type = "DAMAGE";
        action.action_type = "SKILL";
        action.targets = new[] { new IdleAdventureBattleTargetResponse { runtime_id = "F0", health_after = 75, has_defeated = false } };
        Invoke(controller, "ApplyBackendActionResults", action);
        Check(party[0].CurrentHealth == 75 && party[0].ActiveBuffs.Count == 1, "Guard damage does not invent or transfer buffs from other actions.");
        action.effect_type = "BUFF";
        action.targets = Array.Empty<IdleAdventureBattleTargetResponse>();
        action.target_runtime_id = "F0";
        Invoke(controller, "ApplyBackendActionResults", action);
        Check(party[0].ActiveBuffs.Count == 1, "Explicit empty target list cannot apply buffs via legacy target fallback.");
        VerifyRecipientBuffs(controller, party);
        UnityEngine.Object.DestroyImmediate(owner);
    }

    private static void VerifyEnemyTextures()
    {
        var textures = new HashSet<string>();
        foreach (string guid in AssetDatabase.FindAssets("t:BattleAnimationSequence", new[] { "Assets/_Project/Resources/BattleAnimations/Enemies" }))
        {
            BattleAnimationSequence sequence = AssetDatabase.LoadAssetAtPath<BattleAnimationSequence>(AssetDatabase.GUIDToAssetPath(guid));
            foreach (Sprite frame in sequence.frames ?? Array.Empty<Sprite>())
            {
                Check(frame != null, "Enemy animation frame is present.");
                string path = AssetDatabase.GetAssetPath(frame);
                if (!textures.Add(path)) continue;
                TextureImporter importer = (TextureImporter)AssetImporter.GetAtPath(path);
                importer.GetSourceTextureWidthAndHeight(out int width, out int height);
                Check(frame.texture.width == width && frame.texture.height == height, "Enemy texture preserves original dimensions: " + path);
                Check(importer.GetPlatformTextureSettings("Standalone").format == TextureImporterFormat.BC7, "Enemy texture uses high-quality BC7.");
            }
        }
        Check(textures.Count >= 575, "Existing enemy texture dependencies are preserved alongside added animations.");
        enemyTextures = textures.Count;
    }

    private static BattleAnimationSequence Load(string path) => Resources.Load<BattleAnimationSequence>("BattleAnimations/" + path);
    private static IList Instances(BattleActionEffects effects) => Get<IList>(effects, "instances");
    private static BattleActorAnimation Actor(string key, bool friendly, Vector2 position)
    {
        RectTransform root = new GameObject(key, typeof(RectTransform)).GetComponent<RectTransform>();
        root.SetParent(field, false);
        root.anchoredPosition = position;
        Image body = new GameObject("Body", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        body.transform.SetParent(root, false);
        BattleActorAnimation actor = root.gameObject.AddComponent<BattleActorAnimation>();
        BattleAnimationCatalog.Entry entry = BattleAnimationCatalog.Find(key);
        foreach (BattleAnimationCatalog.Animation animation in entry.animations)
            if (animation != null && !animation.archived) Check(animation.Load() != null, "Battle clip loads synchronously for editor validation: " + animation.resource);
        Check(actor.Bind(body, root, key, friendly, () => false, key), "Battle actor binds " + key);
        return actor;
    }

    private static Button MakeButton(string name, Transform parent, Vector2 position, Vector2 size)
    {
        Button button = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button)).GetComponent<Button>();
        button.transform.SetParent(parent, false);
        RectTransform rect = (RectTransform)button.transform;
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
        return button;
    }

    private static void Capture(string name)
    {
        Canvas.ForceUpdateCanvases();
        RenderTexture target = new RenderTexture(1920, 1080, 24);
        target.Create();
        camera.targetTexture = target;
        camera.Render();
        RenderTexture.active = target;
        Texture2D image = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
        image.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0);
        image.Apply();
        File.WriteAllBytes(Path.Combine(output, name + ".png"), image.EncodeToPNG());
        RenderTexture.active = null;
        camera.targetTexture = null;
        target.Release();
        UnityEngine.Object.DestroyImmediate(target);
        UnityEngine.Object.DestroyImmediate(image);
    }

    private static T Get<T>(object owner, string name) => (T)owner.GetType().GetField(name, Members).GetValue(owner);
    private static void Set(object owner, string name, object value) => owner.GetType().GetField(name, Members).SetValue(owner, value);
    private static object Invoke(object owner, string name, params object[] args) => owner.GetType().GetMethod(name, Members).Invoke(owner, args);
    private static void Check(bool valid, string message)
    {
        checks++;
        if (!valid) throw new BuildFailedException(message);
    }
}
