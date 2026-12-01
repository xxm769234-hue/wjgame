public sealed class LandPurchaseQuote
{
    public int PlayerId { get; }
    public int SceneId { get; }
    public int PositionX { get; }
    public int PositionY { get; }
    public long SceneVersion { get; }
    public string UnlockMode { get; }
    public long CurrencyItemId { get; }
    public string CurrencyItemKey { get; }
    public string CurrencyName { get; }
    public string CurrencyIcon { get; }
    public long Amount { get; }
    public string RuleFingerprint { get; }

    private LandPurchaseQuote(int playerId, LandSlotStateResponse state)
    {
        PlayerId = playerId;
        SceneId = state.sceneId;
        PositionX = state.positionX;
        PositionY = state.positionY;
        SceneVersion = state.sceneConfigVersion;
        UnlockMode = state.unlockMode;
        CurrencyItemId = state.purchaseCost.itemId;
        CurrencyItemKey = state.purchaseCost.itemKey;
        CurrencyName = string.IsNullOrEmpty(state.purchaseCost.itemName)
            ? (UnlockMode == "DIAMOND" ? "钻石" : "金币") : state.purchaseCost.itemName;
        CurrencyIcon = state.purchaseCost.icon;
        Amount = state.purchaseCost.amount;
        RuleFingerprint = state.ruleFingerprint;
    }

    private LandPurchaseQuote(int playerId, LandPurchaseQuote source)
    {
        PlayerId = playerId;
        SceneId = source.SceneId;
        PositionX = source.PositionX;
        PositionY = source.PositionY;
        SceneVersion = source.SceneVersion;
        UnlockMode = source.UnlockMode;
        CurrencyItemId = source.CurrencyItemId;
        CurrencyItemKey = source.CurrencyItemKey;
        CurrencyName = source.CurrencyName;
        CurrencyIcon = source.CurrencyIcon;
        Amount = source.Amount;
        RuleFingerprint = source.RuleFingerprint;
    }

    public static LandPurchaseQuote FromState(LandSlotStateResponse state)
    {
        if (state == null || (state.unlockMode != "GOLD" && state.unlockMode != "DIAMOND")) return null;
        LandPurchaseCostResponse cost = state.purchaseCost;
        if (state.sceneId <= 0 || state.sceneConfigVersion <= 0 || state.positionX < 0 || state.positionY < 0
            || cost == null || cost.itemId <= 0 || cost.amount <= 0 || cost.amount != state.costAmount
            || cost.itemKey != (state.unlockMode == "GOLD" ? "gold" : "diamond")
            || string.IsNullOrEmpty(state.ruleFingerprint) || state.ruleFingerprint.Length != 64) return null;
        foreach (char character in state.ruleFingerprint)
            if (!(character >= '0' && character <= '9') && !(character >= 'a' && character <= 'f')) return null;
        return new LandPurchaseQuote(0, state);
    }

    public LandPurchaseQuote ForPlayer(int playerId)
    {
        return playerId > 0 ? new LandPurchaseQuote(playerId, this) : null;
    }

    public PurchaseLandSlotRequest ToRequest()
    {
        return new PurchaseLandSlotRequest
        {
            playerId = PlayerId,
            sceneId = SceneId,
            positionX = PositionX,
            positionY = PositionY,
            expectedSceneVersion = SceneVersion,
            expectedUnlockMode = UnlockMode,
            expectedCurrencyItemId = CurrencyItemId,
            expectedCurrencyItemKey = CurrencyItemKey,
            expectedCostAmount = Amount,
            expectedRuleFingerprint = RuleFingerprint
        };
    }
}
