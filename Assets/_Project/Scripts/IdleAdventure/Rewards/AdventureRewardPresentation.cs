using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using UnityEngine;

public static class AdventureRewardPresentation
{
    private static MethodInfo registryFind;
    private static Component inventoryArt;
    private static MethodInfo inventoryIcon;
    private static MethodInfo inventoryQuality;

    public sealed class PreviewItem
    {
        public IdleAdventureRewardItemResponse reward;
        public string scope;
        public string poolName;
        public int drawCount;
        public decimal quantity;
        public bool random;
        public bool HasChance => random && ProbabilityValue(reward) > 0m && ProbabilityValue(reward) < 100m;
        public string Probability => random ? ProbabilityText(reward) : string.Empty;
        public string ProbabilityBadge => HasChance ? Probability : string.Empty;
        public string Quantity => quantity.ToString("0", CultureInfo.InvariantCulture);
    }

    private static string ProbabilityText(IdleAdventureRewardItemResponse reward)
        => decimal.Round(ProbabilityValue(reward), 2, MidpointRounding.AwayFromZero).ToString("0.00", CultureInfo.InvariantCulture) + "%";

    private static decimal ProbabilityValue(IdleAdventureRewardItemResponse reward)
    {
        decimal percent = reward.probability_percent;
        if (percent == 0m && reward.probability_units > 0L) percent = reward.probability_units / 1000000m;
        return percent;
    }

    public static List<PreviewItem> Items(IdleAdventureStageRewardResponse stage)
    {
        var items = new List<PreviewItem>();
        if (stage == null) return items;
        foreach (var reward in stage.rewards ?? Array.Empty<IdleAdventureRewardItemResponse>())
            if (reward != null && reward.quantity > 0)
                items.Add(new PreviewItem { reward = reward, scope = Scope(reward.ResolvedScope), quantity = reward.quantity });
        foreach (var pool in stage.random_pools ?? Array.Empty<IdleAdventureRandomPoolResponse>())
        {
            if (pool == null) continue;
            int count = 0;
            foreach (var candidate in pool.rewards ?? Array.Empty<IdleAdventureRewardItemResponse>())
                if (candidate != null && candidate.quantity > 0 && ProbabilityValue(candidate) > 0m) count++;
            foreach (var reward in pool.rewards ?? Array.Empty<IdleAdventureRewardItemResponse>())
            {
                if (reward == null || reward.quantity <= 0 || ProbabilityValue(reward) <= 0m) continue;
                bool guaranteed = count == 1 && ProbabilityValue(reward) == 100m && pool.draw_count > 0;
                items.Add(new PreviewItem { reward = reward, scope = Scope(pool.grant_scope), poolName = pool.pool_name,
                    drawCount = pool.draw_count, random = true,
                    quantity = guaranteed ? (decimal)reward.quantity * pool.draw_count : reward.quantity });
            }
        }
        return items.OrderBy(item => item.HasChance).ThenByDescending(item => QualityRank(item.reward.ResolvedQuality)).ToList();
    }

    public static int QualityRank(string quality)
    {
        switch ((quality ?? "").Trim().ToUpperInvariant())
        {
            case "LEGENDARY": return 5;
            case "EPIC": return 4;
            case "EXCELLENT": return 3;
            case "FINE": return 2;
            case "COMMON": return 1;
            default: return 0;
        }
    }

    private static void LoadInventoryArt()
    {
        if (inventoryArt != null) return;
        var prefab = GameContent.Load<GameObject>("UI/InventoryPanel");
        if (prefab == null) return;
        inventoryArt = prefab.GetComponent("InventoryPanelView");
        if (inventoryArt == null) return;
        inventoryIcon = inventoryArt.GetType().GetMethod("ResolveIcon");
        inventoryQuality = inventoryArt.GetType().GetMethod("ResolveQualityBackground");
    }

    public static Sprite QualityFrame(string quality)
    {
        LoadInventoryArt();
        return inventoryQuality?.Invoke(inventoryArt, new object[] { string.IsNullOrWhiteSpace(quality) ? "COMMON" : quality }) as Sprite;
    }
    public static Sprite Icon(IdleAdventureRewardItemResponse reward)
    {
        if(reward==null) return EquipmentAssetIcons.Default;
        if(string.Equals(reward.ResolvedRewardType,"EQUIPMENT",StringComparison.OrdinalIgnoreCase))
            return EquipmentAssetIcons.Find(reward.ResolvedIcon) ?? EquipmentAssetIcons.Default;
        if(string.Equals(reward.ResolvedRewardType,"NPC",StringComparison.OrdinalIgnoreCase))
        {
            var appearance = CharacterAppearanceCatalog.Find(reward.ResolvedIcon, reward.ResolvedItemKey,
                reward.ResolvedAssetId.ToString(CultureInfo.InvariantCulture), reward.ResolvedDisplayName);
            if (appearance != null && appearance.residentPortrait != null) return appearance.residentPortrait;
        }
        LoadInventoryArt();
        var inventorySprite = inventoryIcon?.Invoke(inventoryArt, new object[] { reward.ResolvedItemKey,
            reward.ResolvedDisplayName, reward.ResolvedIcon, reward.ResolvedQuality,
            reward.rewardCategory ?? reward.reward_category ?? reward.item_type }) as Sprite;
        if (inventorySprite != null) return inventorySprite;
        var catalog=GameContent.Load<IdleAdventurePreviewIconCatalog>("IdleAdventureUI/PreviewIcons");
        foreach(string key in new[]{reward.ResolvedIcon,reward.ResolvedItemKey,reward.ResolvedDisplayName})
        {
            if(string.IsNullOrWhiteSpace(key)) continue;
            Sprite result=catalog?.Find(key) ?? GameContent.Load<Sprite>(key);
            if(result!=null) return result;
            if(registryFind==null) foreach(Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
                if((registryFind=assembly.GetType("ProjectSpriteRegistry")?.GetMethod("Find",BindingFlags.Public|BindingFlags.Static))!=null) break;
            if(registryFind!=null)
            {
                foreach(string path in new[]{key,"_Project/Art/UI/资源图标/"+key,"_Project/Art/UI/角色/Q版/"+key})
                    if(registryFind.Invoke(null,new object[]{path}) is Sprite sprite) return sprite;
            }
        }
        return EquipmentAssetIcons.Default;
    }
    public static List<RewardDetailSheet.Row> Preview(IdleAdventureStageRewardResponse stage)
    {
        var rows = new List<RewardDetailSheet.Row>();
        if (stage == null)
        {
            rows.Add(new RewardDetailSheet.Row("奖励加载失败", "请稍后重试。"));
            return rows;
        }
        var items = Items(stage);
        foreach (string scope in new[] { "FIRST_CLEAR", "EVERY_CLEAR", "" })
        {
            var group = new List<RewardDetailSheet.Row>();
            foreach (var item in items.Where(item => item.scope == scope))
            {
                string details = item.HasChance ? "单次概率：" + item.Probability + " · 抽取 " + item.drawCount + " 次"
                    : item.quantity != item.reward.quantity ? "必得（合计）" : "必得";
                group.Add(new RewardDetailSheet.Row(RewardName(item.reward) + " ×" + item.Quantity, details, Icon(item.reward)));
            }
            if (group.Count == 0) continue;
            rows.Add(new RewardDetailSheet.Row(scope == "FIRST_CLEAR"
                ? "首通奖励" + (stage.first_clear_completed ? " · 已完成" : "")
                : scope == "EVERY_CLEAR" ? "每次通关奖励" : "奖励",
                scope == "FIRST_CLEAR" ? (stage.first_clear_completed ? "仅首次通关可得，不重复发放。" : "仅首次通关可得。")
                : scope == "EVERY_CLEAR" ? "首次与重复通关均可获得。" : null, heading: true));
            rows.AddRange(group);
        }
        rows.Add(rows.Count == 0 ? new RewardDetailSheet.Row("暂无奖励")
            : new RewardDetailSheet.Row("领取方式", "退出冒险时，统一领取已累积的通关奖励。"));
        return rows;
    }

    public static List<RewardDetailSheet.Row> ItemDetails(PreviewItem item, IdleAdventureStageRewardResponse stage)
    {
        string scope = item.scope == "FIRST_CLEAR" ? "仅首次通关可得" : item.scope == "EVERY_CLEAR" ? "每次通关可得（含首次）" : "奖励范围待确认";
        if (item.scope == "FIRST_CLEAR" && stage?.first_clear_completed == true) scope += " · 首通已完成";
        var rows = new List<RewardDetailSheet.Row> { new RewardDetailSheet.Row(RewardName(item.reward) + " ×" + item.Quantity, scope, Icon(item.reward)) };
        if (item.HasChance)
            rows.Add(new RewardDetailSheet.Row("单次概率：" + item.Probability, "该奖池抽取 " + item.drawCount + " 次；数量为单次所得。"));
        else rows.Add(new RewardDetailSheet.Row(item.quantity != item.reward.quantity ? "必得 · 数量为合计所得" : "必得"));
        return rows;
    }
    private static string RewardName(IdleAdventureRewardItemResponse reward)
        => !string.IsNullOrWhiteSpace(reward.ResolvedDisplayName) ? reward.ResolvedDisplayName : reward.ResolvedItemKey;
    private static string Scope(string value) => value == "FIRST_CLEAR" || value == "EVERY_CLEAR" ? value : "";
    public static List<RewardDetailSheet.Row> Granted(IdleAdventureRewardItemResponse[] rewards)
    {
        var totals = new Dictionary<string, long>();
        var compensation = new Dictionary<string, long>();
        var records = new Dictionary<string, IdleAdventureRewardItemResponse>();
        foreach (var reward in rewards ?? Array.Empty<IdleAdventureRewardItemResponse>())
        {
            if (reward == null || reward.quantity <= 0) continue;
            string key = reward.AssetIdentity;
            totals.TryGetValue(key, out long amount);
            totals[key] = amount + reward.quantity;
            if (!records.ContainsKey(key)) records[key] = reward;
            if (reward.fallback_applied || reward.fallbackApplied)
            {
                compensation.TryGetValue(key, out long converted);
                compensation[key] = converted + reward.quantity;
            }
        }
        var rows = new List<RewardDetailSheet.Row>();
        foreach (var pair in totals)
        {
            var reward = records[pair.Key];
            compensation.TryGetValue(pair.Key, out long converted);
            rows.Add(new RewardDetailSheet.Row(RewardName(reward) + " ×" + pair.Value,
                converted > 0 ? "含重复奖励补偿 ×" + converted : null, Icon(reward)));
        }
        if (rows.Count == 0) rows.Add(new RewardDetailSheet.Row("本次未获得奖励"));
        return rows;
    }
}
