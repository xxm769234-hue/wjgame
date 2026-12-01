using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 模拟经营页（资源栏、资源气泡、生产中纸圆、飞入图标）统一的资源图标查找与摆放规则。
///
/// 规则（详见《资源气泡A_实施方案.md》第二节「资源栏图标展示」）：
/// 1. 金币、万能彩墨、体力、净化剂一律用主页同款新版图（方形画布、自带留白），放进方框时按方框铺满，
///    和主页 BookMetricIcon（42.228 方框、不保持比例）完全一致。
/// 2. 其余生产图标是裁掉透明边的原图，长宽比 0.75–2.34 不等，按「面积等效」缩放：
///    让 √(宽×高) = 方框边长 × 0.86，再限制高 ≤ 方框、宽 ≤ 方框 × 1.35。
///    这样烤鱼这类扁图不会缩成一条，小麦这类竖图也不会顶出格子。
/// 3. 图标来自 Resources/UI/SimResourceIcons（256 px 副本、带 mipmap）；找不到时退回
///    Resources/UI/ProductionWorkTimeIcons；还找不到就返回 null，由调用方画「首字纸圆」。
/// </summary>
public static class SimResourceIcons
{
    public const string Gold = "金币";
    public const string Ink = "万能彩墨";

    private const string IconPath = "UI/SimResourceIcons/";
    private const float AreaFill = 0.86f;
    private const float MaxWidthRatio = 1.35f;

    private static readonly HashSet<string> HomeCanvasIcons = new HashSet<string> { "金币", "万能彩墨", "体力", "净化剂" };

    /// <summary>「本区产出」格子的固定排序；不在表里的资源排在最后，按出现顺序。</summary>
    public static readonly string[] DisplayOrder =
    {
        "小麦", "面包", "鱼", "烤鱼", "肉", "烤肉", "木材", "木板", "石材", "矿石", "金属", "净化剂", "体力"
    };

    private static readonly Dictionary<string, Sprite> Cache = new Dictionary<string, Sprite>();
    private static ProductionWorkTimeIconCatalog fallbackCatalog;
    private static bool fallbackCatalogLoaded;

    /// <summary>把后端的 itemKey / itemName / icon 归一成中文资源名（与 ProductionWorkTimePanel 的规则一致）。</summary>
    public static string Canonical(string itemKey, string itemName, string iconKey = null)
    {
        string value = ((itemKey ?? string.Empty) + " " + (iconKey ?? string.Empty) + " " + (itemName ?? string.Empty)).ToLowerInvariant();
        if (value.Contains("gold") || value.Contains("coin") || value.Contains("金币")) return "金币";
        if (value.Contains("diamond") || value.Contains("crystal") || value.Contains("万能彩墨") || value.Contains("彩墨") || value.Contains("钻石")) return "万能彩墨";
        if (value.Contains("plank") || value.Contains("木板")) return "木板";
        if (value.Contains("wood") || value.Contains("lumber") || value.Contains("木材")) return "木材";
        if (value.Contains("stone") || value.Contains("石材")) return "石材";
        if (value.Contains("iron") || value.Contains("ore") || value.Contains("矿")) return "矿石";
        if (value.Contains("wheat") || value.Contains("小麦")) return "小麦";
        if (value.Contains("grilled_fish") || value.Contains("roast_fish") || value.Contains("cooked_fish") || value.Contains("烤鱼")) return "烤鱼";
        if (value.Contains("grilled_meat") || value.Contains("roast_meat") || value.Contains("cooked_meat") || value.Contains("烤肉")) return "烤肉";
        if (value.Contains("fish") || value.Contains("鱼")) return "鱼";
        if (value.Contains("meat") || value.Contains("肉")) return "肉";
        if (value.Contains("bread") || value.Contains("food") || value.Contains("面包") || value.Contains("食物")) return "面包";
        if (value.Contains("metal") || value.Contains("金属")) return "金属";
        if (value.Contains("purification") || value.Contains("净化剂")) return "净化剂";
        if (value.Contains("stamina") || value.Contains("体力")) return "体力";
        string raw = !string.IsNullOrWhiteSpace(itemName) ? itemName : itemKey;
        return string.IsNullOrWhiteSpace(raw) ? string.Empty : raw.Trim();
    }

    public static string Canonical(string name) => Canonical(null, name);

    public static bool IsCurrency(string canonical) => canonical == Gold || canonical == Ink;

    public static bool IsHomeCanvas(string canonical) => canonical != null && HomeCanvasIcons.Contains(canonical);

    public static Sprite Load(string canonical)
    {
        if (string.IsNullOrEmpty(canonical)) return null;
        if (Cache.TryGetValue(canonical, out Sprite cached)) return cached;

        Sprite sprite = GameContent.Load<Sprite>(IconPath + canonical);
        if (sprite == null)
        {
            if (!fallbackCatalogLoaded)
            {
                fallbackCatalog = GameContent.Load<ProductionWorkTimeIconCatalog>("UI/ProductionWorkTimeIcons");
                fallbackCatalogLoaded = true;
            }
            if (fallbackCatalog != null) sprite = fallbackCatalog.Find(canonical);
        }
        Cache[canonical] = sprite;
        return sprite;
    }

    /// <summary>按上面的规则，算出图标放进边长 box 的方框时应有的显示尺寸（与 box 同单位）。</summary>
    public static Vector2 FitSize(string canonical, Sprite sprite, float box) => FitSize(canonical, sprite, box, MaxWidthRatio);

    /// <summary>maxWidthRatio：宽度上限 = box × 该值。圆形容器（生产中纸圆）用 1.1，避免烤鱼这类扁图伸出圆边。</summary>
    public static Vector2 FitSize(string canonical, Sprite sprite, float box, float maxWidthRatio)
    {
        if (sprite == null || box <= 0f) return new Vector2(box, box);
        if (IsHomeCanvas(canonical)) return new Vector2(box, box);

        Vector2 native = sprite.rect.size;
        float aspect = native.y > 0.01f ? native.x / native.y : 1f;
        float side = box * AreaFill;
        float w = side * Mathf.Sqrt(aspect);
        float h = side / Mathf.Sqrt(aspect);
        float shrink = Mathf.Min(1f, box / h, box * maxWidthRatio / w);
        return new Vector2(w * shrink, h * shrink);
    }

    /// <summary>首字（找不到图标时在纸圆里写资源名的第一个字）。</summary>
    public static string FallbackGlyph(string canonical)
    {
        if (string.IsNullOrEmpty(canonical)) return "?";
        return canonical.Substring(0, 1);
    }

    public static int OrderOf(string canonical)
    {
        int index = Array.IndexOf(DisplayOrder, canonical);
        return index >= 0 ? index : DisplayOrder.Length;
    }
}

/// <summary>模拟经营页 HUD 的程序绘制贴图（Resources/UI/SimHud，2 倍绘制，PPU = 2）。</summary>
public static class SimHudArt
{
    /// <summary>这些贴图 PPU = 2；放进 UGUI Image（参考 PPU 100）时把 pixelsPerUnitMultiplier 设成 100，九宫格边宽才是 1:1 的参考像素。</summary>
    public const float UiPixelsPerUnitMultiplier = 100f;

    public static readonly Color Ink = new Color32(59, 42, 24, 255);
    public static readonly Color Vermilion = new Color32(184, 50, 42, 255);
    public static readonly Color Paper = new Color32(251, 243, 226, 255);
    public static readonly Color Cream = new Color32(255, 241, 218, 255);
    public static readonly Color BadgeBrown = new Color32(107, 74, 42, 255);

    private static readonly Dictionary<string, Sprite> Cache = new Dictionary<string, Sprite>();

    public static Sprite Get(string name)
    {
        if (Cache.TryGetValue(name, out Sprite sprite) && sprite != null) return sprite;
        sprite = GameContent.Load<Sprite>("UI/SimHud/" + name);
        if (sprite == null) Debug.LogWarning("SimHud sprite missing: UI/SimHud/" + name);
        Cache[name] = sprite;
        return sprite;
    }

    /// <summary>资源分类底色（纸签图标后面那一圈 25% 透明的淡色）。</summary>
    public static Color CategoryTint(string canonical)
    {
        switch (canonical)
        {
            case "小麦": case "面包": return new Color32(231, 181, 74, 64);
            case "肉": case "烤肉": return new Color32(224, 138, 74, 64);
            case "鱼": case "烤鱼": return new Color32(95, 168, 216, 64);
            case "木材": case "木板": return new Color32(168, 116, 60, 64);
            case "石材": case "矿石": case "金属": return new Color32(138, 155, 176, 64);
            case "金币": return new Color32(242, 194, 48, 64);
            case "万能彩墨": return new Color32(154, 106, 216, 64);
            default: return new Color32(160, 140, 110, 64);
        }
    }
}
