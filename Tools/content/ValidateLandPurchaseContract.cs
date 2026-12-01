using System;
using UnityEditor.Build;
using UnityEngine;

public static class ValidateLandPurchaseContract
{
    private static int assertions;

    public static void Validate()
    {
        assertions = 0;
        LandSlotStateResponse state = JsonUtility.FromJson<LandSlotStateResponse>(
            "{\"sceneId\":1,\"positionX\":2,\"positionY\":3,\"unitIndex\":6,\"requiredLevel\":20,"
            + "\"levelUnlocked\":true,\"requiresPurification\":true,\"purified\":true,\"purificationAvailable\":false,"
            + "\"unlockMode\":\"DIAMOND\",\"costAmount\":30,\"requiresPurchase\":true,\"purchaseAvailable\":true,"
            + "\"placementUnlocked\":false,\"goldCost\":0,\"sceneConfigVersion\":12,"
            + "\"ruleFingerprint\":\"" + new string('a', 64) + "\","
            + "\"purchaseCost\":{\"itemId\":2,\"itemKey\":\"diamond\",\"itemName\":\"钻石\",\"icon\":\"diamond\",\"amount\":30}}");
        LandPurchaseQuote quote = LandPurchaseQuote.FromState(state)?.ForPlayer(5);
        Check(quote != null && quote.Amount == 30 && quote.CurrencyItemKey == "diamond", "Diamond cost must not use legacy goldCost=0.");
        PurchaseLandSlotRequest request = JsonUtility.FromJson<PurchaseLandSlotRequest>(JsonUtility.ToJson(quote.ToRequest()));
        Check(request.playerId == 5 && request.sceneId == 1 && request.positionX == 2 && request.positionY == 3, "Purchase target must match confirmation.");
        Check(request.expectedSceneVersion == 12 && request.expectedUnlockMode == "DIAMOND"
            && request.expectedCurrencyItemId == 2 && request.expectedCurrencyItemKey == "diamond"
            && request.expectedCostAmount == 30 && request.expectedRuleFingerprint == new string('a', 64), "All expected quote fields must round-trip.");
        state.purchaseCost.amount = state.costAmount = 60;
        state.sceneConfigVersion = 13;
        state.ruleFingerprint = new string('b', 64);
        Check(quote.Amount == 30 && quote.SceneVersion == 12 && quote.RuleFingerprint == new string('a', 64), "Refresh must not mutate displayed quote.");
        request.expectedCostAmount = 999;
        Check(quote.ToRequest().expectedCostAmount == 30, "Each request must be an independent quote copy.");
        Check(quote.ForPlayer(0) == null, "Unauthenticated quote must be rejected.");
        GameObject slotObject = new GameObject("LandContractValidation");
        slotObject.SetActive(false);
        try
        {
            LandSlotController slot = slotObject.AddComponent<LandSlotController>();
            slot.ApplyRemoteUnlockState(state);
            slot.SetRuntimeUnlockState(0, 1, false, false);
            Check(slot.RequiredPlayerLevel == 20 && slot.IsUnlocked && slot.IsPurchaseAvailable && !slot.IsPurchased,
                "Local unit rules must not override coordinate-specific server state.");
            Check(!slot.IsPlacementUnlocked, "Server placement denial must be authoritative.");
            state.purchased = true;
            state.purchaseAvailable = false;
            state.placementUnlocked = false;
            slot.ApplyRemoteUnlockState(state);
            slot.SetRuntimeUnlockState(6, 1, true, true);
            slot.ApplyPurchasedState(true);
            Check(!slot.IsPlacementUnlocked, "Purchased status alone must not grant placement.");
            state.purified = false;
            state.purificationAvailable = false;
            slot.ApplyRemoteUnlockState(state);
            Check(!slot.IsPurificationAvailable, "Server purification denial must be authoritative.");
            state.unlockMode = "FREE";
            state.requiresPurchase = false;
            state.purchaseAvailable = true;
            state.placementUnlocked = true;
            slot.ApplyRemoteUnlockState(state);
            Check(slot.IsPurchased && !slot.IsPurchaseAvailable && slot.IsPlacementUnlocked && slot.CreatePurchaseQuote(5) == null,
                "Free slots must not show purchases or require a quote.");
            state.unlockMode = "GOLD";
            state.purchaseCost.itemId = 1;
            state.purchaseCost.itemKey = "gold";
            state.purchaseCost.itemName = "金币";
            Check(LandPurchaseQuote.FromState(state)?.CurrencyItemKey == "gold", "Gold quotes must preserve currency identity.");
            state.purchaseCost.amount++;
            Check(LandPurchaseQuote.FromState(state) == null, "Inconsistent monetary amounts must disable purchase.");
            state.purchaseCost.amount = state.costAmount;
            state.ruleFingerprint = "invalid";
            Check(LandPurchaseQuote.FromState(state) == null, "Incomplete rule fingerprints must disable purchase.");
            state.ruleFingerprint = new string('b', 64);
            state.unlockMode = "UNKNOWN";
            Check(LandPurchaseQuote.FromState(state) == null, "Unknown currency modes must disable purchase.");
            Check(new LandSceneResponse { minimumClientVersionCode = long.MaxValue }.RequiresClientUpdate,
                "Future-version scenes must show update guidance.");
            Check(!new LandSceneResponse { minimumClientVersionCode = 10003 }.RequiresClientUpdate,
                "Current client must support the new land contract.");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(slotObject);
        }
        Debug.Log("[LandPurchaseContractCheck] PASS " + assertions + " assertions using actual DTOs, immutable quotes and land controller.");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new BuildFailedException(message);
        assertions++;
    }
}
