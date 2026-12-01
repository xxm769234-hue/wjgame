using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.TextCore;

public static class SimResourceText
{
    private static readonly Dictionary<string, TMP_SpriteAsset> Icons = new Dictionary<string, TMP_SpriteAsset>();
    private static TMP_SpriteAsset root;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reset()
    {
        foreach (TMP_SpriteAsset asset in Icons.Values)
        {
            if (asset == null) continue;
            Object.Destroy(asset.material);
            Object.Destroy(asset);
        }
        Icons.Clear();
        root = null;
    }

    public static void Attach(TMP_Text text)
    {
        if (text == null) return;
        EnsureIcon(SimResourceIcons.Gold);
        text.spriteAsset = root;
        text.richText = true;
    }

    public static string Format(string itemKey, string itemName, string quantity = null, string iconKey = null)
    {
        string canonical = SimResourceIcons.Canonical(itemKey, itemName, iconKey);
        string name = string.IsNullOrEmpty(canonical) ? "资源" : canonical;
        string icon = EnsureIcon(canonical) ? $"<sprite name=\"{canonical}\"> " : string.Empty;
        return icon + name + (string.IsNullOrEmpty(quantity) ? string.Empty : " " + quantity);
    }

    private static bool EnsureIcon(string canonical)
    {
        if (string.IsNullOrEmpty(canonical)) return false;
        if (Icons.TryGetValue(canonical, out TMP_SpriteAsset cached) && cached != null) return true;
        Sprite sprite = SimResourceIcons.Load(canonical);
        TMP_SpriteAsset template = TMP_Settings.defaultSpriteAsset;
        if (sprite == null || template == null || template.material == null) return false;

        TMP_SpriteAsset asset = Object.Instantiate(template);
        asset.name = "Simulation Resource " + canonical;
        asset.hashCode = TMP_TextUtilities.GetSimpleHashCode(asset.name);
        asset.hideFlags = HideFlags.HideAndDontSave;
        asset.spriteCharacterTable.Clear();
        asset.spriteGlyphTable.Clear();
        asset.fallbackSpriteAssets = new List<TMP_SpriteAsset>();
        asset.spriteSheet = sprite.texture;
        asset.material = new Material(template.material)
        {
            name = asset.name,
            mainTexture = sprite.texture,
            hideFlags = HideFlags.HideAndDontSave
        };
        asset.materialHashCode = TMP_TextUtilities.GetSimpleHashCode(asset.material.name);
        Vector2 size = SimResourceIcons.FitSize(canonical, sprite, 32f);
        Rect rect = sprite.rect;
        TMP_SpriteGlyph glyph = new TMP_SpriteGlyph(0,
            new GlyphMetrics(size.x, size.y, 0f, (32f + size.y) * .5f - 4f, size.x + 2f),
            new GlyphRect(Mathf.RoundToInt(rect.x), Mathf.RoundToInt(rect.y), Mathf.RoundToInt(rect.width), Mathf.RoundToInt(rect.height)),
            1f, 0, sprite);
        asset.spriteGlyphTable.Add(glyph);
        asset.spriteCharacterTable.Add(new TMP_SpriteCharacter(0xFFFE, asset, glyph)
        {
            name = canonical,
            scale = size.y / 32f
        });
        asset.UpdateLookupTables();
        if (root == null) root = asset;
        else root.fallbackSpriteAssets.Add(asset);
        Icons[canonical] = asset;
        return true;
    }
}
