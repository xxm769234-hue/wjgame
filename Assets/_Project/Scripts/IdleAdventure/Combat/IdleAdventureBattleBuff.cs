using System;
using UnityEngine;

public enum IdleAdventureBuffCategory
{
    Benefit,
    Detriment
}

public enum IdleAdventureBuffSource
{
    CharacterSkill,
    Other
}

public enum IdleAdventureBuffEffectType
{
    NormalDamage,
    AttributeDamage,
    Field
}

public enum IdleAdventureDamageAttribute
{
    None,
    Physical,
    Fire,
    Water,
    Wood,
    Earth,
    Light,
    Dark,
    Ice,
    Rock,
    Wind,
    Poison,
    Star,
    Thunder,
    Unknown
}

[Serializable]
public sealed class IdleAdventureBattleBuff
{
    private IdleAdventureBattleBuff(string id, string displayName, IdleAdventureBuffCategory category, IdleAdventureBuffSource source, IdleAdventureBuffEffectType effectType, int durationRounds, int attackModifier, int defenseModifier, int speedModifier, float normalDamageMultiplier, float attributeDamageMultiplier, IdleAdventureDamageAttribute affectedAttribute)
    {
        Id = string.IsNullOrEmpty(id) ? "battle_buff" : id;
        DisplayName = string.IsNullOrEmpty(displayName) ? Id : displayName;
        Category = category;
        Source = source;
        EffectType = effectType;
        RemainingRounds = Mathf.Max(1, durationRounds);
        AttackModifier = attackModifier;
        DefenseModifier = defenseModifier;
        SpeedModifier = speedModifier;
        NormalDamageMultiplier = normalDamageMultiplier;
        AttributeDamageMultiplier = attributeDamageMultiplier;
        AffectedAttribute = affectedAttribute;
    }

    public string Id { get; }
    public string DisplayName { get; }
    public IdleAdventureBuffCategory Category { get; }
    public IdleAdventureBuffSource Source { get; }
    public IdleAdventureBuffEffectType EffectType { get; }
    public int RemainingRounds { get; private set; }
    public int AttackModifier { get; }
    public int DefenseModifier { get; }
    public int SpeedModifier { get; }
    public float NormalDamageMultiplier { get; }
    public float AttributeDamageMultiplier { get; }
    public IdleAdventureDamageAttribute AffectedAttribute { get; }
    /// <summary>规则 2 的效果类型：ATTACK_RATE / DEFENSE_RATE / SPEED_RATE / ALL_DAMAGE / ATTRIBUTE_DAMAGE / RESTRAINT_DAMAGE；旧规则为空。</summary>
    public string RateEffect { get; private set; }
    /// <summary>规则 2 的带符号比例，0.15 = +15%。</summary>
    public float EffectValue { get; private set; }
    /// <summary>服务端 BUFF 模板的图标键（如 buff_battle_focus），可为空。</summary>
    public string IconKey { get; private set; }
    public string InstanceId { get; private set; }
    public string SourceRuntimeId { get; private set; }
    public long SourceSkillId { get; private set; }
    public string TargetRuntimeId { get; private set; }
    /// <summary>图标右下角显示的数字；-1 表示整关有效（显示 ∞）。旧规则等于剩余回合。</summary>
    public int DisplayCount => RateEffect == null ? RemainingRounds : displayCount;
    private int displayCount;

    public void ApplyServerIdentity(string instanceId, string sourceRuntimeId, long sourceSkillId, string targetRuntimeId)
    {
        InstanceId = instanceId;
        SourceRuntimeId = sourceRuntimeId;
        SourceSkillId = sourceSkillId;
        TargetRuntimeId = targetRuntimeId;
    }

    public void ApplyRule2(string rateEffect, float effectValue, string durationUnit, int remainingActions, string iconKey = null)
    {
        IconKey = iconKey;
        // 规则 2 禁止零比例；旧规则的 BUFF 没有 effect_value（为 0），保持原来的固定数值和按回合计数显示
        if (string.IsNullOrEmpty(rateEffect) || Mathf.Approximately(effectValue, 0f)) return;
        RateEffect = rateEffect.Trim().ToUpperInvariant();
        EffectValue = effectValue;
        displayCount = string.Equals(durationUnit, "STAGE", StringComparison.OrdinalIgnoreCase) ? -1 : Mathf.Max(0, remainingActions);
    }
    public string SourceLabel => Source == IdleAdventureBuffSource.CharacterSkill ? "角色技能" : "其他来源";
    public string SourceShortLabel => Source == IdleAdventureBuffSource.CharacterSkill ? "技" : "其";
    public string EffectShortLabel
    {
        get
        {
            switch (EffectType)
            {
                case IdleAdventureBuffEffectType.AttributeDamage:
                    return "属";
                case IdleAdventureBuffEffectType.Field:
                    return "场";
                default:
                    return "普";
            }
        }
    }

    public static IdleAdventureBattleBuff StatBuff(string id, string displayName, IdleAdventureBuffCategory category, IdleAdventureBuffSource source, int durationRounds, int attackModifier, int defenseModifier, int speedModifier)
    {
        return new IdleAdventureBattleBuff(id, displayName, category, source, IdleAdventureBuffEffectType.NormalDamage, durationRounds, attackModifier, defenseModifier, speedModifier, 0f, 0f, IdleAdventureDamageAttribute.None);
    }

    public static IdleAdventureBattleBuff DamageMultiplierBuff(string id, string displayName, IdleAdventureBuffCategory category, IdleAdventureBuffSource source, IdleAdventureBuffEffectType effectType, int durationRounds, float normalDamageMultiplier, float attributeDamageMultiplier, IdleAdventureDamageAttribute affectedAttribute)
    {
        return new IdleAdventureBattleBuff(id, displayName, category, source, effectType, durationRounds, 0, 0, 0, normalDamageMultiplier, attributeDamageMultiplier, affectedAttribute);
    }

    public static IdleAdventureBattleBuff Create(string id, string displayName, IdleAdventureBuffCategory category, IdleAdventureBuffSource source, IdleAdventureBuffEffectType effectType, int durationRounds, int attackModifier, int defenseModifier, int speedModifier, float normalDamageMultiplier, float attributeDamageMultiplier, IdleAdventureDamageAttribute affectedAttribute)
    {
        return new IdleAdventureBattleBuff(id, displayName, category, source, effectType, durationRounds, attackModifier, defenseModifier, speedModifier, normalDamageMultiplier, attributeDamageMultiplier, affectedAttribute);
    }

    public IdleAdventureBattleBuff FreshCopy()
    {
        IdleAdventureBattleBuff copy = new IdleAdventureBattleBuff(Id, DisplayName, Category, Source, EffectType, RemainingRounds, AttackModifier, DefenseModifier, SpeedModifier, NormalDamageMultiplier, AttributeDamageMultiplier, AffectedAttribute);
        copy.RateEffect = RateEffect;
        copy.IconKey = IconKey;
        copy.EffectValue = EffectValue;
        copy.displayCount = displayCount;
        copy.ApplyServerIdentity(InstanceId, SourceRuntimeId, SourceSkillId, TargetRuntimeId);
        return copy;
    }

    public bool CanRefreshFrom(IdleAdventureBattleBuff source)
    {
        if (source == null) return false;
        if (!string.IsNullOrEmpty(InstanceId) || !string.IsNullOrEmpty(source.InstanceId))
            return !string.IsNullOrEmpty(InstanceId) && InstanceId == source.InstanceId;
        return Id == source.Id && Source == source.Source && EffectType == source.EffectType
            && SourceRuntimeId == source.SourceRuntimeId && SourceSkillId == source.SourceSkillId
            && TargetRuntimeId == source.TargetRuntimeId;
    }

    public void RefreshFrom(IdleAdventureBattleBuff source)
    {
        RemainingRounds = Mathf.Max(RemainingRounds, source.RemainingRounds);
    }

    public void TickRound()
    {
        RemainingRounds--;
    }
}
