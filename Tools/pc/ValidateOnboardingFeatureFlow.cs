using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public static partial class ValidateGuideTargetAccess
{
    private static void VerifyFeatureFlow(BackendGameService service, PlayerOnboardingGameplayBridge bridge, LandSlotController farm, LandInfoPanel landPanel)
    {
        Get<GameObject>(landPanel, "panel").SetActive(false);
        foreach (ProductionWorkTimePanel old in UnityEngine.Object.FindObjectsOfType<ProductionWorkTimePanel>(true))
            old.gameObject.SetActive(false);
        var supplyObject = new GameObject("Feature flow supply", typeof(RectTransform));
        supplyObject.transform.SetParent(root, false);
        var supply = supplyObject.AddComponent<ProductionWorkTimePanel>(); supply.enabled = false;
        GameObject popup = Get<GameObject>(supply, "popupObject"), shield = Get<GameObject>(supply, "modalRoot");
        FlowCheck(popup.transform.Find("Disable Continuous Supply") == null, "Removed obsolete Disable Continuous Supply button.");
        var info = Get<TMP_Text>(supply, "stateText");
        object intro = FlowStep("INTRO", "OPEN_SUPPLY", "CLIENT_ACK", 11);
        Present(intro);
        FlowCheck(Get<RectTransform>(manager, "resolvedTarget") == Get<Button>(supply, "openButton").transform,
            "Supply introduction starts at the actual entry rather than an untracked dialog.");
        shield.SetActive(true); popup.SetActive(true); Invoke(supply, "FitPopupToCanvas");
        Set(supply, "stateRequestRunning", true);
        Present(intro);
        FlowCheck(Get<RectTransform>(manager, "resolvedTarget") == info.rectTransform && !(bool)Invoke(manager, "IsStepReady", intro),
            "Open/loading supply stays anchored inside popup, never enables Continue early.");
        Set(supply, "stateRequestRunning", false); Set(supply, "workState", new ProductionWorkStateResponse());
        Present(intro);
        FlowCheck((bool)Invoke(manager, "IsStepReady", intro), "Supply introduction becomes ready after actual work data loads.");
        FlowCheck(!Get<TMP_Text>(manager, "contentText").text.Contains("点击「补充工时」"), "Opened supply replaces the old entry instruction immediately.");
        Vector2 stable = Get<RectTransform>(manager, "panelRect").anchoredPosition;
        for (int repeat = 0; repeat < 8; repeat++)
        {
            Present(intro);
            FlowCheck(Vector2.Distance(stable, Get<RectTransform>(manager, "panelRect").anchoredPosition) < .1f,
                "Repeated same-step reads preserve popup-relative placement " + repeat);
        }
        Capture("feature-supply-overview");
        object supplySnapshot = Get<object>(manager, "currentSnapshot");
        Set(supplySnapshot, "guideCode", "SUPPLY_FLOW");
        Present(intro);
        FlowCheck((bool)Invoke(manager, "IsAutomaticFeatureAcknowledgement", intro)
            && !Get<Button>(manager, "acknowledgeButton").gameObject.activeSelf,
            "Independent supply introduction has no extra Continue button.");
        FlowCheck(!(bool)Invoke(manager, "IsFeatureObservationComplete", 20f)
            && (bool)Invoke(manager, "IsFeatureObservationComplete", 20.3f),
            "Loaded supply overview transitions after a short stable interval, without a player acknowledgement.");
        Set(supply, "stateRequestRunning", true);
        FlowCheck(!(bool)Invoke(manager, "IsFeatureObservationComplete", 21f), "Loading supply cannot be acknowledged early.");
        Set(supply, "stateRequestRunning", false);
        FlowCheck(!(bool)Invoke(manager, "IsFeatureObservationComplete", 22f), "Interrupted loading restarts observation.");
        Set(supplySnapshot, "guideCode", "MAIN_FLOW"); Set(intro, "stepCode", "LEARN_FOOD_SUPPLY"); Present(intro);
        FlowCheck((bool)Invoke(manager, "IsAutomaticFeatureAcknowledgement", intro)
            && !Get<Button>(manager, "acknowledgeButton").gameObject.activeSelf,
            "Main food overview does not require another Continue/Understood click.");
        FlowCheck(!(bool)Invoke(manager, "IsFeatureObservationComplete", 40f)
            && !(bool)Invoke(manager, "IsFeatureObservationComplete", 40.5f)
            && (bool)Invoke(manager, "IsFeatureObservationComplete", 41.3f),
            "Main food teaching waits for a readable loaded overview before automatic acknowledgement; no consumption.");
        Invoke(supply, "ClosePopup"); supplyObject.SetActive(false); Get<Button>(supply, "openButton").gameObject.SetActive(false);

        Scene management = SceneManager.GetActiveScene();
        Scene adventure = SceneManager.CreateScene("Idle Adventure mode"); SceneManager.SetActiveScene(adventure);
        object settle = FlowStep("INTRO", "OPEN_NPC_SETTLEMENT", "CLIENT_ACK", 12);
        Present(settle);
        FlowCheck(Get<RectTransform>(manager, "resolvedTarget")?.name == "Return Home Button"
            && !(bool)Invoke(manager, "IsStepReady", settle), "Resident INTRO in adventure points to Return and cannot bypass navigation.");
        FlowCheck(Get<TMP_Text>(manager, "contentText").text.Contains("小镇经营"), "Resident route explicitly names the destination page.");
        SceneManager.SetActiveScene(management);
        Set(bridge, "_step", null);
        Set(bridge, "_settlementLookupPending", true);
        object bridgeStep = JsonUtility.FromJson(JsonUtility.ToJson(settle), typeof(PlayerOnboardingGameplayBridge).GetNestedType("Step", System.Reflection.BindingFlags.NonPublic));
        Set(bridge, "_step", bridgeStep); Set(bridge, "_slot", farm);
        Present(settle);
        FlowCheck(Get<RectTransform>(manager, "resolvedTarget") == Get<RectTransform>(bridge, "_worldTarget"), "Returning to management points at the resident building, not the old route.");
        Set(landPanel, "current", farm); Get<GameObject>(landPanel, "panel").SetActive(true);
        Present(settle);
        FlowCheck(Get<RectTransform>(manager, "resolvedTarget") == Get<Button>(landPanel, "assignNpcButton").transform,
            "Resident step next points to Assign Resident.");
        RectTransform list = Get<RectTransform>(landPanel, "npcListPanel");
        list.gameObject.SetActive(true);
        Button resident = Button("NPC Item 900001", list, Vector2.zero);
        Present(settle);
        FlowCheck(Get<RectTransform>(manager, "resolvedTarget") == resident.transform && (bool)Invoke(manager, "IsStepReady", settle),
            "Resident introduction reaches a specific resident card before Continue.");
        FlowCheck(Get<Image>(manager, "overlayImage").raycastTarget && PlayerOnboardingInputLock.IsLocked,
            "Resident introduction waits for Continue without allowing premature assignment before its server business step.");
        Set(Get<object>(manager, "currentSnapshot"), "guideCode", "NPC_SETTLEMENT_FLOW"); Present(settle);
        FlowCheck(!Get<Button>(manager, "acknowledgeButton").gameObject.activeSelf
            && !Get<TMP_Text>(manager, "contentText").text.Contains("继续"),
            "Independent resident introduction removes the Continue detour and repetitive wording.");
        FlowCheck(!(bool)Invoke(manager, "IsFeatureObservationComplete", 30f)
            && (bool)Invoke(manager, "IsFeatureObservationComplete", 30.3f),
            "Resident list readiness replaces the manual introductory acknowledgement.");
        object residentExperience = FlowStep("EXPERIENCE", "OPEN_NPC_SETTLEMENT", "BUSINESS_EVENT", 13);
        Set(Get<object>(manager, "currentSnapshot"), "guideCode", "NPC_SETTLEMENT_FLOW");
        Set(bridge, "_settlementLookupPending", false);
        Present(residentExperience);
        FlowCheck(Get<LandSlotController>(bridge, "_slot") == farm
            && !Get<bool>(bridge, "_settlementLookupPending")
            && Get<RectTransform>(manager, "resolvedTarget") == resident.transform,
            "INTRO to EXPERIENCE retains the selected building and resident card, without another building scan.");
        FlowCheck(!(bool)Invoke(manager, "IsAutomaticFeatureAcknowledgement", residentExperience)
            && !Get<Image>(manager, "overlayImage").raycastTarget,
            "Actual residence is still a real player action after the server changes to EXPERIENCE.");
        list.gameObject.SetActive(false); Get<GameObject>(landPanel, "panel").SetActive(false);

        var slot = new GameObject("Expansion slot", typeof(PolygonCollider2D)).AddComponent<LandSlotController>(); slot.enabled = false;
        Set(slot, "slotId", 9); Set(slot, "runtimePlacementUnlocked", false); Set(slot, "runtimePurificationAvailable", true);
        Set(slot, "runtimePurificationItemId", 77L); Set(slot, "runtimePurificationItemKey", "pure_ink"); Set(slot, "runtimePurificationItemAmount", 2L);
        var collider = slot.GetComponent<PolygonCollider2D>();
        collider.points = new[] { new Vector2(-60,-40), new Vector2(60,-40), new Vector2(60,40), new Vector2(-60,40) };
        Set(slot, "polygonCollider", collider); slot.transform.position = new Vector3(150, 100, 0); Physics2D.SyncTransforms();
        FlowProperty(service, "CurrentInventory", new[] { new InventoryItemResponse { itemId = 77, itemKey = "pure_ink", quantity = 3 } });
        object expand = FlowStep("UNLOCK_SLOT", "OPEN_EXPANSION", "BUSINESS_EVENT", 13);
        Get<GameObject>(landPanel, "panel").SetActive(true);
        Set(landPanel, "current", farm);
        foreach (int pointer in new[] { -1, 7 })
        {
            Get<GameObject>(landPanel, "panel").SetActive(true);
            Present(expand);
            Button closeLand = Get<Button>(landPanel, "closeButton");
            FlowCheck(Get<RectTransform>(manager, "resolvedTarget") == closeLand.transform
                && Get<bool>(manager, "targetNavigationPending"),
                "Resident-to-expansion first targets the building close button: " + pointer);
            FlowCheck(!(bool)Invoke(manager, "IsStepReady", expand), "Closing a building cannot complete land unlock.");
            Invoke(bridge, "LateUpdate");
            FlowCheck(!Get<RectTransform>(bridge, "_worldTarget").gameObject.activeSelf,
                "LateUpdate cannot reactivate the synthetic plot hit area over the window.");
            ScrollRect guideBody = Get<ScrollRect>(manager, "contentScroll");
            FlowCheck(guideBody.content.rect.height <= guideBody.viewport.rect.height + 1f,
                "Short close-window instructions fit without clipping or scrolling: " + pointer);
            FlowCheck(!Get<TMP_Text>(manager, "stateText").enabled,
                "Close-window instruction is shown once, with local exit in the footer: " + pointer);
            Capture("resident-close-before-expansion");
            Click((RectTransform)closeLand.transform, pointer);
            FlowCheck(!landPanel.HasOpenPanel, "Real pointer closes the building window: " + pointer);
        }
        Present(expand);
        RectTransform worldTarget = Get<RectTransform>(bridge, "_worldTarget");
        FlowCheck(Get<RectTransform>(manager, "resolvedTarget") == worldTarget && (LandSlotPurchasePanel.Instance == null || !LandSlotPurchasePanel.Instance.IsShowing(slot)),
            "Expansion first highlights land without automatically opening or buying it. resolved="
                + Get<RectTransform>(manager, "resolvedTarget")?.name + "; hint=" + PlayerOnboardingGameplayBridge.CurrentHint
                + "; matches=" + Invoke(bridge, "MatchesFeatureSlot", slot, "OPEN_EXPANSION"));
        Click(worldTarget, -1);
        var purchase = LandSlotPurchasePanel.Instance;
        FlowCheck(purchase != null && purchase.IsShowing(slot), "Explicit land click opens its real purification confirmation.");
        object expansionIntro = FlowStep("INTRO", "OPEN_EXPANSION", "CLIENT_ACK", 13);
        Present(expansionIntro);
        FlowCheck((bool)Invoke(manager, "IsStepReady", expansionIntro) && Get<Image>(manager, "overlayImage").raycastTarget,
            "Unlock introduction teaches cost and balance without permitting an early purchase.");
        expand = FlowStep("UNLOCK_SLOT", "OPEN_EXPANSION", "BUSINESS_EVENT", 14);
        Present(expand);
        FlowCheck(Get<RectTransform>(manager, "resolvedTarget") == Get<Button>(purchase, "purchaseButton").transform,
            "Affordable purification highlights the real confirmation button.");
        FlowCheck(Get<TMP_Text>(purchase, "balanceText").gameObject.activeSelf && Get<TMP_Text>(purchase, "balanceText").text.Contains("3"),
            "Purification shows the actual held material amount alongside its cost.");
        Capture("feature-expansion-confirm");
        Set(purchase, "purchasePending", true); Present(expand);
        FlowCheck(Get<RectTransform>(manager, "resolvedTarget") == Get<TMP_Text>(purchase, "statusText").rectTransform,
            "Pending unlock holds its status target instead of returning to the map entry.");
        Set(purchase, "purchasePending", false);
        FlowProperty(service, "CurrentInventory", new InventoryItemResponse[0]); Present(expand);
        FlowCheck(Get<RectTransform>(manager, "resolvedTarget") == Get<Button>(purchase, "cancelButton").transform && purchase.OnboardingHint.Contains("材料不足"),
            "Insufficient materials explain the prerequisite and offer safe Close, not fabricated completion.");
        Click((RectTransform)Get<Button>(purchase, "cancelButton").transform, 7); Present(expand);
        FlowCheck(!purchase.IsShowing(slot) && Get<RectTransform>(manager, "resolvedTarget") == worldTarget,
            "Cancel returns to the same locked plot without reopening confirmation automatically.");
        FlowProperty(service, "CurrentUser", new UserResponse { gold = 500, diamond = 30 });
        foreach (string currency in new[] { "GOLD", "DIAMOND" })
        {
            Set(slot, "runtimePurificationAvailable", false); Set(slot, "runtimePurchaseAvailable", true);
            Set(slot, "runtimePurchaseQuote", LandPurchaseQuote.FromState(new LandSlotStateResponse { sceneId = 1, sceneConfigVersion = 1,
                positionX = 9, positionY = 0, unlockMode = currency, costAmount = 10, ruleFingerprint = new string('a',64),
                purchaseCost = new LandPurchaseCostResponse { itemId = 1, itemKey = currency.ToLowerInvariant(), amount = 10 } }));
            Present(expand); Click(worldTarget, -1); Present(expand);
            FlowCheck(Get<RectTransform>(manager, "resolvedTarget") == Get<Button>(purchase, "purchaseButton").transform
                && LandSlotPurchasePanel.CanAfford(slot), "Purchasable " + currency + " plot follows the full click/quote/confirm path.");
            purchase.Hide();
        }
        Set(slot, "runtimePurchaseAvailable", false); Set(slot, "runtimePlacementUnlocked", true); Present(expand);
        FlowCheck(Get<RectTransform>(manager, "resolvedTarget") != worldTarget && !(bool)Invoke(manager, "IsStepReady", expand),
            "Unlocked land cannot be purchased again or acknowledged as a business event by the client.");
        var snapshots = manager.GetType().GetNestedType("OnboardingCurrentData", System.Reflection.BindingFlags.NonPublic);
        object latest = Get<object>(manager, "currentSnapshot");
        object delayed = JsonUtility.FromJson(JsonUtility.ToJson(latest), snapshots);
        Set(Get<object>(delayed, "currentStep"), "stepCode", "INTRO"); Set(Get<object>(delayed, "currentStep"), "sequence", 0);
        FlowCheck(!(bool)Invoke(manager, "CanAcceptSnapshot", latest, delayed), "Same-version delayed INTRO without sequence cannot flash back over a later step.");
        Invoke(manager, "HideOverlay", true);
        var fx = Get<object>(manager, "presentationFx");
        GameObject ghost = Get<GameObject>(fx, "ghost");
        Invoke(manager, "ShowOverlayHierarchy");
        FlowCheck(ghost == null || !ghost.activeSelf, "Showing the next step immediately removes the previous hide ghost, including its final frame.");
        Invoke(manager, "HideOverlay", false);
        VerifyOnboardingPacing();
    }
}
