using System;
using UnityEngine;

public sealed class EquipmentAssetIcons : ScriptableObject
{
    [Serializable] public sealed class Binding { public string key; public Sprite sprite; }
    public Binding[] bindings = Array.Empty<Binding>();
    public Sprite defaultIcon;
    private static EquipmentAssetIcons catalog;

    public static Sprite Find(string key)
    {
        if (string.IsNullOrWhiteSpace(key)) return null;
        if (catalog == null) catalog = GameContent.Load<EquipmentAssetIcons>("UI/EquipmentAssetIcons");
        if (catalog == null) return null;
        foreach (Binding binding in catalog.bindings)
            if (binding != null && string.Equals(binding.key, key.Trim(), StringComparison.OrdinalIgnoreCase)) return binding.sprite;
        return null;
    }

    public static Sprite Default
    {
        get
        {
            if (catalog == null) catalog = GameContent.Load<EquipmentAssetIcons>("UI/EquipmentAssetIcons");
            return catalog != null && catalog.defaultIcon != null ? catalog.defaultIcon
                : GameContent.Load<Sprite>("IdleAdventureUI/Afk/RewardIconGray");
        }
    }
}
