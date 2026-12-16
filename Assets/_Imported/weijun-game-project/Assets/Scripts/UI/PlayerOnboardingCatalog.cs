using System;
using System.Collections.Generic;

public static class PlayerOnboardingCatalog
{
    public static readonly string[] CommonGuides =
    {
        "MAIN_FLOW", "ADVENTURE_FLOW", "PRODUCTION_FLOW", "NPC_SETTLEMENT_FLOW", "EQUIPMENT_FLOW",
        "EQUIPMENT_UPGRADE_FLOW", "EQUIPMENT_BREAKTHROUGH_FLOW", "SUPPLY_FLOW", "EXPANSION_FLOW",
        "LAND_PURCHASE_FLOW", "NPC_FIRST_SYNTHESIS_FLOW", "NPC_BREAKTHROUGH_FLOW", "TASK_FLOW",
        "SIGN_IN_FLOW", "AFK_FLOW", "SHOP_FLOW", "MAIL_FLOW", "SOCIAL_FLOW"
    };

    public static readonly string[] PageGuides =
    {
        "BUILDING_MANAGEMENT_FLOW", "BUILDING_UPGRADE_FLOW", "PRODUCTION_MANAGEMENT_FLOW",
        "PRODUCTION_COLLECT_ALL_FLOW", "SCENE_MANAGEMENT_FLOW", "NPC_GROWTH_FLOW", "NPC_SYNTHESIS_FLOW",
        "ADVENTURE_TOOLS_FLOW", "AFK_ACCELERATION_FLOW", "ACTIVITY_ENTRY_FLOW", "RESOURCE_SALE_FLOW",
        "RESOURCE_SALE_PRACTICE_FLOW", "DIAMOND_SHOP_FLOW", "FRIEND_GIFT_FLOW", "INVENTORY_ENTRY_FLOW",
        "NPC_CATALOG_FLOW", "NOTICE_ENTRY_FLOW", "BUILDING_MOVE_FLOW", "BUILDING_DEMOLISH_FLOW",
        "BUILDING_INSTANT_FINISH_FLOW", "PRODUCTION_RECIPE_SWITCH_FLOW", "PRODUCTION_CONTINUOUS_FLOW",
        "SCENE_SWITCH_FLOW", "SCENE_CHEST_FLOW", "ADVENTURE_PAUSE_FLOW", "ADVENTURE_RETRY_FLOW",
        "ADVENTURE_BUFF_FLOW", "AFK_ACCELERATION_PRACTICE_FLOW", "ACTIVITY_REWARD_FLOW",
        "ACTIVITY_EXCHANGE_FLOW", "DIAMOND_SHOP_PRACTICE_FLOW", "FRIEND_GIFT_PRACTICE_FLOW",
        "ACTIVITY_TICKET_DRAW_FLOW", "FRIEND_REQUEST_SEND_FLOW", "ADVENTURE_BUFF_VIEW_FLOW",
        "ADVENTURE_SETTLEMENT_FLOW", "EQUIPMENT_MATERIAL_PROTECTION_FLOW", "FRIEND_REQUEST_INBOX_FLOW",
        "BUILDING_CANCEL_FLOW", "SIGN_IN_MAKEUP_FLOW", "MAIL_BATCH_FLOW", "COIN_SHOP_PURCHASE_FLOW",
        "NPC_GROWTH_MATERIALS_HELP_FLOW", "EQUIPMENT_GROWTH_MATERIALS_HELP_FLOW",
        "NPC_SETTLEMENT_RELEASE_HELP_FLOW", "NPC_ACQUISITION_HELP_FLOW"
    };

    public static readonly HashSet<string> PageTargets = new HashSet<string>(StringComparer.Ordinal)
    {
        "BUILDING_MANAGEMENT", "BUILDING_UPGRADE", "PRODUCTION_MANAGEMENT", "PRODUCTION_COLLECT_ALL",
        "SCENE_MANAGEMENT", "NPC_GROWTH", "NPC_SYNTHESIS", "NPC_BREAKTHROUGH", "ADVENTURE_TOOLS",
        "AFK_ACCELERATION", "ACTIVITY_ENTRY", "RESOURCE_SALE", "DIAMOND_SHOP", "FRIEND_GIFT",
        "INVENTORY_ENTRY", "NPC_CATALOG", "NOTICE_ENTRY", "BUILDING_MOVE", "BUILDING_DEMOLISH",
        "BUILDING_INSTANT_FINISH", "PRODUCTION_RECIPE_SWITCH", "PRODUCTION_CONTINUOUS", "SCENE_SWITCH",
        "SCENE_CHEST", "ADVENTURE_PAUSE", "ADVENTURE_RETRY", "ADVENTURE_BUFF", "ACTIVITY_REWARD",
        "ACTIVITY_EXCHANGE", "ACTIVITY_TICKET_DRAW", "FRIEND_REQUEST_SEND", "ADVENTURE_SETTLEMENT",
        "EQUIPMENT_MATERIAL_PROTECTION", "FRIEND_REQUEST_INBOX", "BUILDING_CANCEL", "SIGN_IN_MAKEUP",
        "MAIL_BATCH", "COIN_SHOP_PURCHASE", "GROWTH_MATERIALS_HELP", "NPC_SETTLEMENT_RELEASE_HELP",
        "NPC_ACQUISITION_HELP", "EQUIPMENT_UPGRADE", "EQUIPMENT_BREAKTHROUGH", "LAND_PURIFICATION"
    };

    private static readonly HashSet<string> Practices = new HashSet<string>(StringComparer.Ordinal)
    {
        "BUILDING_UPGRADE_FLOW", "PRODUCTION_COLLECT_ALL_FLOW", "RESOURCE_SALE_PRACTICE_FLOW",
        "BUILDING_MOVE_FLOW", "BUILDING_DEMOLISH_FLOW", "BUILDING_INSTANT_FINISH_FLOW",
        "PRODUCTION_RECIPE_SWITCH_FLOW", "PRODUCTION_CONTINUOUS_FLOW", "SCENE_SWITCH_FLOW",
        "SCENE_CHEST_FLOW", "ADVENTURE_PAUSE_FLOW", "ADVENTURE_RETRY_FLOW", "ADVENTURE_BUFF_FLOW",
        "AFK_ACCELERATION_PRACTICE_FLOW", "ACTIVITY_REWARD_FLOW", "ACTIVITY_EXCHANGE_FLOW",
        "DIAMOND_SHOP_PRACTICE_FLOW", "FRIEND_GIFT_PRACTICE_FLOW", "ACTIVITY_TICKET_DRAW_FLOW",
        "FRIEND_REQUEST_SEND_FLOW", "NPC_FIRST_SYNTHESIS_FLOW", "NPC_BREAKTHROUGH_FLOW"
    };

    public static bool IsPage(string guide) => Array.IndexOf(PageGuides, guide) >= 0;
    public static bool IsProgressWrite(string path, string method)
    {
        if (string.IsNullOrWhiteSpace(path) || method != "POST" && method != "PUT" && method != "DELETE") return false;
        if (Uri.TryCreate(path, UriKind.Absolute, out Uri url)) path = url.AbsolutePath;
        path = path.TrimStart('/');
        if (path.StartsWith("api/", StringComparison.Ordinal)) path = path.Substring(4);
        if (path.Contains("preview") || path.Contains("/sync") || path.Contains("/heartbeat")) return false;
        foreach (string prefix in new[] { "player/gender", "npc/", "equipment/", "production/", "land/", "building/",
            "tasks/", "sign-in/", "mail/", "mails/", "friends/", "resource-sales", "coin-shop/", "diamond-shop/", "card-draw/", "idle-adventure/" })
            if (path.StartsWith(prefix, StringComparison.Ordinal)) return true;
        return false;
    }
    public static bool IsPractice(string guide) => Practices.Contains(guide ?? string.Empty);
    public static string[] AllGuides()
    {
        var result = new List<string>(CommonGuides);
        result.AddRange(PageGuides);
        return result.ToArray();
    }
}

[Serializable]
public sealed class OnboardingEquipmentTarget
{
    public long playerNpcId;
    public long playerEquipmentId;
    public string equipmentType;
    public int currentLevel;
    public int targetLevel;
    public bool materialsReady;
}

[Serializable]
public sealed class OnboardingNpcTarget
{
    public long npcId;
    public long playerNpcId;
    public int targetLevel;
}

[Serializable]
public sealed class OnboardingLandSlotTarget
{
    public long sceneId;
    public int positionX;
    public int positionY;
    public long itemId;
    public string itemKey;
    public long amount;
    public bool purchaseRequiredAfterPurification;
    public long minimumClientVersionCode;
}
