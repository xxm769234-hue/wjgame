using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public static partial class ValidateGuideTargetAccess
{
    private static readonly List<string> flowChecks = new List<string>();
    [Serializable] private sealed class FlowReport { public bool passed; public bool liveAccountActions; public string[] checks; }

    private static void VerifyFormationRegion()
    {
        var layout = new GameObject("Formation layout", typeof(RectTransform)).AddComponent<IdleAdventureStartPreviewLayout>();
        layout.transform.SetParent(root, false);
        ((RectTransform)layout.transform).sizeDelta = new Vector2(700, 400);
        Set(layout, "layoutRoot", (RectTransform)layout.transform);
        Button roster = Button("Formation Roster", layout.transform, new Vector2(-100, 0));
        Button deployed = Button("Formation Preview Content", layout.transform, new Vector2(100, 0));
        ((RectTransform)roster.transform).sizeDelta = new Vector2(260, 120);
        ((RectTransform)deployed.transform).sizeDelta = new Vector2(260, 120);
        RectTransform region = layout.ResolveOnboardingFormationTarget();
        Canvas.ForceUpdateCanvases(); camera.Render();
        object[] args = { region, manager.transform, false, null };
        FlowCheck((RectTransform)access.GetMethod("ResolveFormation", Members).Invoke(null, args) == region && !(bool)args[2],
            "Actual formation region accepts roster/slot hits although its marker is their sibling.");
        GameObject modal = Overlay("Formation detail");
        Button dismiss = Button("Formation Close Button", modal.transform, new Vector2(140, 80));
        Canvas.ForceUpdateCanvases(); camera.Render();
        FlowCheck((RectTransform)access.GetMethod("ResolveFormation", Members).Invoke(null, args) == dismiss.transform && (bool)args[2],
            "Formation region still redirects a truly blocking modal to its safe close.");
        modal.SetActive(false);
        layout.gameObject.SetActive(false);
    }

    private static void VerifyConstructionFlow()
    {
        SceneManager.SetActiveScene(SceneManager.CreateScene("Simulation management mode"));
        PlayerPrefs.SetInt("PlayerId", 900001);
        PlayerPrefs.SetInt("LoginState", 1);
        PlayerPrefs.SetString("AuthToken", "offline-fixture");
        PlayerPrefs.SetString("SessionMode", "account");
        PlayerPrefs.SetString("TokenExpiresAtUtc", (DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 3600).ToString());
        Set(manager, "snapshotPlayerId", 900001);
        Set(manager, "snapshotToken", "offline-fixture");
        var service = new GameObject("Offline flow state").AddComponent<BackendGameService>();
        service.enabled = false;
        FlowProperty(service, "PlayerId", 900001);
        FlowProperty(service, "Token", "offline-fixture");
        FlowProperty(service, "CurrentSceneId", 1);
        FlowProperty(service, "LandScenes", new[] { new LandSceneResponse { sceneId = 1, sceneKey = "HOME" } });
        MapManager map = new GameObject("Flow map").AddComponent<MapManager>();
        Set(map, "mapSize", new Vector2Int(4000, 4000));
        Set(map, "gridOriginWorld", new Vector2(-2000, -2000));
        var slot = new GameObject("Free farm slot", typeof(PolygonCollider2D)).AddComponent<LandSlotController>();
        slot.enabled = false;
        Set(slot, "slotId", 1);
        Set(slot, "runtimePlacementUnlocked", true);
        PolygonCollider2D polygon = slot.GetComponent<PolygonCollider2D>();
        polygon.points = new[] { new Vector2(-70, -50), new Vector2(70, -50), new Vector2(70, 50), new Vector2(-70, 50) };
        Set(slot, "polygonCollider", polygon);
        slot.transform.position = new Vector3(-200, 30, 0);
        Physics2D.SyncTransforms();
        var land = ScriptableObject.CreateInstance<LandConfig>();
        land.landId = 7;
        land.landName = "农场地块";
        land.backendLandType = "GRASSLAND";
        land.canPlace = true;
        Get<List<LandConfig>>(service, "remoteAvailableLands").Add(land);
        Button buildEntry = Button("BuildButton", root, new Vector2(460, 200));
        var buildObject = new GameObject("Flow build panel", typeof(RectTransform), typeof(Image));
        buildObject.SetActive(false);
        buildObject.transform.SetParent(root, false);
        var buildRect = (RectTransform)buildObject.transform;
        buildRect.sizeDelta = new Vector2(260, 240);
        buildRect.anchoredPosition = new Vector2(460, 0);
        var buildPanel = buildObject.AddComponent<BuildPanelController>();
        Set(buildPanel, "buildPanel", buildRect);
        Set(buildPanel, "landDragItemContainer", buildRect);
        Set(buildPanel, "landDragItemPrefab", AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/Land/landitem.prefab").GetComponent<LandDragItem>());
        buildObject.SetActive(true);
        buildPanel.enabled = false;
        buildPanel.SetRemoteAvailableLands(new[] { land });
        RectTransform can = buildPanel.FindLandItem(7);
        var canItem = can.GetComponentInParent<LandDragItem>();
        canItem.transform.SetParent(root, false);
        ((RectTransform)canItem.transform).anchoredPosition = new Vector2(460, -50);
        canItem.gameObject.SetActive(false);
        buildEntry.onClick.AddListener(() => { FlowProperty(buildPanel, "IsOpen", true); canItem.gameObject.SetActive(true); });
        object openMap = FlowStep("OPEN_HOME_MAP", "OPEN_HOME_MAP", "CLIENT_ACK", 3);
        FlowProperty(service, "LandScenes", null);
        FlowCheck(!(bool)Invoke(manager, "IsMapObservationComplete", 1f), "Map entry waits for HOME data without acknowledging prematurely.");
        Invoke(manager, "RenderSnapshot");
        FlowCheck(!Get<GameObject>(manager, "overlayObject").activeSelf, "Already inside management scene: stale map-entry popup immediately disappears.");
        FlowProperty(service, "LandScenes", new[] { new LandSceneResponse { sceneId = 1, sceneKey = "HOME" } });
        FlowCheck((bool)Invoke(manager, "IsMapObservationComplete", 2f), "HOME data arriving after the first render makes map entry ready without another snapshot or click.");
        object focus = FlowStep("FOCUS_FREE_LAND", "FOCUS_FREE_LAND", "CLIENT_ACK", 4);
        Present(focus);
        var bridge = map.GetComponent<PlayerOnboardingGameplayBridge>();
        FlowCheck(bridge != null, "Manager resolves the real gameplay bridge in the HOME scene.");
        Canvas world = Get<Canvas>(bridge, "_canvas");
        world.renderMode = RenderMode.WorldSpace;
        world.worldCamera = camera;
        ((RectTransform)world.transform).sizeDelta = root.sizeDelta;
        world.transform.position = Vector3.zero;
        world.transform.localScale = Vector3.one;
        Present(focus);
        RectTransform freeTarget = Get<RectTransform>(bridge, "_worldTarget");
        FlowCheck(Get<RectTransform>(manager, "resolvedTarget") == freeTarget && !freeTarget.GetComponent<Button>().interactable,
            "FOCUS_FREE_LAND retains the intentionally nonclickable land highlight.");
        FlowCheck(!Get<bool>(manager, "targetMissing") && !Get<bool>(manager, "targetNavigationPending")
            && (bool)Invoke(manager, "IsStepReady", focus) && !Get<Button>(manager, "acknowledgeButton").gameObject.activeSelf,
            "Visible free-land observation no longer requires a Continue button.");
        FlowCheck(!(bool)Invoke(manager, "IsMapObservationComplete", 10f), "Land highlight starts a short readable observation interval.");
        FlowCheck(!(bool)Invoke(manager, "IsMapObservationComplete", 10.5f), "Observation does not skip the visible hint instantly.");
        FlowCheck((bool)Invoke(manager, "IsMapObservationComplete", 11.1f), "Visible free land automatically completes after one second without a click.");
        freeTarget.gameObject.SetActive(false);
        FlowCheck(!(bool)Invoke(manager, "IsMapObservationComplete", 12f), "Hidden or lost land target cannot complete observation.");
        freeTarget.gameObject.SetActive(true);
        FlowCheck(!(bool)Invoke(manager, "IsMapObservationComplete", 13f), "Reappearing land target restarts its observation interval.");
        FlowCheck(PlayerOnboardingInputLock.IsTargetOnly && !PlayerOnboardingInputLock.IsInputAllowed("PLACE_LAND", "HOME_FREE_LAND_SLOT"),
            "Looking at free land cannot prematurely start placing a can.");
        Capture("flow-focus-free-land");
        object place = FlowStep("PLACE_FARM_LAND", "PLACE_LAND", "BUSINESS_EVENT", 5);
        Present(place);
        FlowCheck(!(bool)Invoke(manager, "IsMapObservationComplete", 50f), "Placement stays a real drag business event, never automatic ACK.");
        FlowCheck(Get<RectTransform>(manager, "resolvedTarget").GetComponentInParent<Button>() == buildEntry,
            "Next server step points to the real Build entry.");
        Click((RectTransform)buildEntry.transform, -1);
        Present(place);
        FlowCheck(Get<RectTransform>(manager, "resolvedTarget") == can && PlayerOnboardingGameplayBridge.DragDestination == freeTarget,
            "Opening Build transitions through access checks to the visible paint can and its own drop slot.");
        FlowCheck(Get<Image>(manager, "targetHighlight").rectTransform.rect.width < 140,
            "Paint-can highlight never expands to the empty card or full panel.");
        Capture("flow-paint-can");
        Set(slot, "currentLand", land);
        Set(slot, "runtimePlayerLandId", 101);
        canItem.gameObject.SetActive(false);
        buildObject.SetActive(false);
        object start = FlowStep("START_FARM_BUILD", "OPEN_BUILDING_PANEL", "BUSINESS_EVENT", 6, 101);
        Present(start);
        FlowCheck(Get<RectTransform>(manager, "resolvedTarget") == freeTarget && freeTarget.GetComponent<Button>().IsInteractable(),
            "Placed-land server step turns the same target into an operable land-profile entry.");
        var landPanel = new GameObject("Flow land profile", typeof(RectTransform)).AddComponent<LandInfoPanel>();
        landPanel.transform.SetParent(root, false);
        Set(landPanel, "current", slot);
        Get<GameObject>(landPanel, "panel").SetActive(true);
        Present(start);
        FlowCheck(Get<RectTransform>(manager, "resolvedTarget") == Get<Button>(landPanel, "buildButton").transform,
            "Opened profile points to its actual Build button, not the world target.");
        var building = ScriptableObject.CreateInstance<BuildingConfig>();
        building.buildingId = 7;
        building.buildingName = "农场";
        Set(slot, "currentBuilding", building);
        Set(slot, "playerBuildingId", 202);
        Set(slot, "buildingStatus", BuildingRuntimeStatus.BUILDING);
        Set(slot, "buildingEndsAt", Time.realtimeSinceStartup + 600f);
        Present(start);
        Present(start);
        FlowCheck(Get<RectTransform>(manager, "resolvedTarget") == Get<Button>(landPanel, "instantFinishButton").transform,
            "A delayed START snapshot already follows the real construction state to Accelerate. resolved="
            + Get<RectTransform>(manager, "resolvedTarget")?.name + "; hint=" + Get<string>(manager, "routeHint")
            + "; bridge=" + PlayerOnboardingGameplayBridge.CurrentHint + "; hit="
            + ((Transform)access.GetMethod("FirstHit", Members).Invoke(null, new object[] { Get<Button>(landPanel, "instantFinishButton").transform, manager.transform }))?.name);
        object complete = FlowStep("COMPLETE_FARM_BUILD", "FOCUS_BUILDING", "BUSINESS_EVENT", 7, 101, 202);
        Present(complete);
        FlowCheck(Get<RectTransform>(manager, "resolvedTarget") == Get<Button>(landPanel, "instantFinishButton").transform,
            "Authoritative COMPLETE step keeps the same acceleration target without returning to query UI.");
        var quote = new BuildingInstantFinishQuoteResponse { enabled = true, affordable = true, cost = 2, balance = 10, remainingSeconds = 600, unitMinutes = 5, unitCost = 1 };
        Set(landPanel, "instantFinishQuote", quote);
        Invoke(landPanel, "ShowInstantFinishPopup", "万能彩墨 ×2，确认后加速", true);
        Present(complete);
        Present(complete);
        FlowCheck(Get<RectTransform>(manager, "resolvedTarget") == Get<Button>(landPanel, "instantFinishConfirmButton").transform,
            "Actual quote window is reachable through the complete manager-to-panel path.");
        RectTransform guideRoot = (RectTransform)Get<GameObject>(manager, "overlayObject").GetComponentInParent<Canvas>().transform;
        foreach (Vector2 size in new[] { new Vector2(1280, 720), new Vector2(1440, 1080), new Vector2(1920, 1080), new Vector2(2560, 1080) })
        {
            root.sizeDelta = guideRoot.sizeDelta = ((RectTransform)world.transform).sizeDelta = size;
            camera.targetTexture = new RenderTexture((int)size.x, (int)size.y, 24);
            camera.orthographicSize = size.y * .5f;
            camera.aspect = size.x / size.y;
            Present(complete);
            object[] quoteRect = { Get<RectTransform>(landPanel, "instantFinishPopup"), null };
            Invoke(manager, "TryGetTargetRect", quoteRect);
            RectTransform instruction = Get<RectTransform>(manager, "panelRect");
            Rect instructionRect = new Rect(instruction.anchoredPosition - instruction.sizeDelta * .5f, instruction.sizeDelta);
            FlowCheck((float)Invoke(manager, "PanelOverlap", instructionRect, (Rect)quoteRect[1]) < 1f,
                "Acceleration quote and fee text stay outside instruction panel at " + size);
            Capture("flow-quote-readable-" + (int)size.x + "x" + (int)size.y);
        }
        Capture("flow-build-accelerate");
        quote.affordable = false;
        Invoke(landPanel, "ShowInstantFinishPopup", "万能彩墨不足，可等待自然建成", false);
        Present(complete);
        FlowCheck(Get<RectTransform>(manager, "resolvedTarget") == Get<Button>(landPanel, "instantFinishCancelButton").transform,
            "Unaffordable acceleration points to Close, without silently spending or trapping the guide.");
        Click((RectTransform)Get<Button>(landPanel, "instantFinishCancelButton").transform, 7);
        Set(slot, "buildingStatus", BuildingRuntimeStatus.COMPLETED);
        Present(complete);
        FlowCheck(Get<RectTransform>(manager, "resolvedTarget") == null && PlayerOnboardingGameplayBridge.CurrentHint.Contains("已建成"),
            "Natural completion waits for authoritative progression and does not reopen acceleration.");
        FlowCheck(!(bool)Invoke(manager, "IsStepReady", complete), "Business completion cannot be fabricated by a client ACK.");
        Get<GameObject>(landPanel, "panel").SetActive(false);
        var bubble = new GameObject("Real collectible bubble").AddComponent<ResourceBubbleController>();
        bubble.transform.SetParent(slot.transform, false);
        bubble.Initialize(slot);
        Set(slot, "resourceBubble", bubble);
        Set(slot, "resourceReady", true);
        bubble.ShowReady(new[] { new ResourceBubbleOutput("粮食", "粮食", 3) }, false, "Default", 1);
        Set(bubble, "appearT", 0f);
        Invoke(bubble, "LateUpdate");
        Physics2D.SyncTransforms();
        object collect = FlowStep("COLLECT_PRODUCTION", "OPEN_PRODUCTION", "BUSINESS_EVENT", 8);
        Present(collect);
        Present(collect);
        FlowCheck(bubble.IsShowingReady && slot.TryGetReadyResourceBounds(out _)
            && Get<RectTransform>(manager, "resolvedTarget") == freeTarget && freeTarget.GetComponent<Button>().IsInteractable(),
            "After building, collection resolves a visible real crop bubble with an operable target.");
        Bounds cropBounds;
        slot.TryGetReadyResourceBounds(out cropBounds);
        FlowCheck(Vector2.Distance(freeTarget.anchoredPosition, camera.WorldToScreenPoint(cropBounds.center)) < .01f,
            "Collection spotlight tracks the crop bubble itself, not a substitute whole plot.");
        Capture("flow-collect-crop");
        bubble.SetPending(true);
        Present(collect);
        Invoke(bridge, "LateUpdate");
        FlowCheck(!freeTarget.gameObject.activeSelf && !slot.TryGetReadyResourceBounds(out _),
            "Pending collection cannot intercept or repeat the collection request.");
        bubble.SetPending(false);
        Present(collect);
        FlowCheck(freeTarget.gameObject.activeSelf, "Failed collection can expose the same visible crop again.");
        Invoke(manager, "HideOverlay", false);
        VerifyFeatureFlow(service, bridge, slot, landPanel);
        VerifyPublishedOnboarding();
        map.enabled = false;
        FlowProperty(service, "Instance", null);
        File.WriteAllText(Path.Combine(output, "onboarding-flow-check.json"), JsonUtility.ToJson(
            new FlowReport { passed = true, checks = flowChecks.ToArray() }, true));
    }

    private static object FlowStep(string code, string action, string completion, int sequence, int land = 0, int building = 0)
    {
        string json = "{\"available\":true,\"contractVersion\":2,\"guideCode\":\"MAIN_FLOW\",\"guideVersion\":8,\"instanceId\":101,\"stateVersion\":" + sequence
            + ",\"status\":\"IN_PROGRESS\",\"allowSkip\":true,\"currentStep\":{\"stepCode\":\"" + code + "\",\"sequence\":" + sequence
            + ",\"actionKey\":\"" + action + "\",\"completionType\":\"" + completion
            + "\",\"presentationType\":\"SPOTLIGHT\",\"inputMode\":\"ALLOW_TARGET_ONLY\",\"uiTargetKey\":\"FREE_GRASSLAND_TILE\",\"businessContext\":{\"landConfigId\":7,\"buildingConfigId\":7,\"playerLandId\":"
            + land + ",\"playerBuildingId\":" + building + "}}}";
        object snapshot = JsonUtility.FromJson(json, manager.GetType().GetNestedType("OnboardingCurrentData", BindingFlags.NonPublic));
        Set(manager, "currentSnapshot", snapshot);
        object step = Get<object>(snapshot, "currentStep");
        Get<TMPro.TMP_Text>(manager, "titleText").text = "新手引导 · 农场建造";
        Invoke(manager, "SetContentText", Invoke(manager, "StepContent", step));
        return step;
    }

    private static void FlowCheck(bool condition, string message)
    {
        Check(condition, message);
        flowChecks.Add(message);
    }

    private static void FlowProperty(object owner, string name, object value)
        => owner.GetType().GetProperty(name, Members).SetValue(owner, value);
}
