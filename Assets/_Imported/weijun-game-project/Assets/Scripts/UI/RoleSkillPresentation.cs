using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

[Serializable]
public sealed class RoleSkillDefinition
{
    public long skill_id;
    public string skill_key;
    public string skill_name;
    public int cooldown_rounds;
    public float skill_multiplier;
    public string damage_attribute;
    public long self_buff_preset_id;
    public long target_buff_preset_id;
    public string effect_type;
    public string target_side;
    public string target_mode;
    public int target_count;
    public bool include_self;
    public string heal_formula;
    public float heal_base_value;
    public float heal_multiplier;
}

[Serializable]
public sealed class RoleSkillSlot
{
    public int slot_index;
    public RoleSkillDefinition skill;
}

[Serializable]
public sealed class RoleSkillBuff
{
    public long buff_preset_id;
    public string display_name;
    public string effect_type;
    public string affected_attribute;
    public float effect_value;
    public int duration_rounds;
    public string duration_unit;
    public float attack_modifier;
    public float defense_modifier;
    public float speed_modifier;
}

public static class RoleSkillPresentation
{
    public static string IconKey(RoleSkillDefinition skill)
    {
        switch (skill?.skill_key)
        {
            case "power_strike_3001": return "XiazhiPowerStrike";
            case "xiazhi_heavy_strike": return "XiazhiHeavyStrike";
            case "moyuan_power_strike": return "MoyuanPowerStrike";
            case "moyuan_heavy_strike": return "MoyuanHeavyStrike";
            case "single_heal_qiluo": return "SingleHeal";
            case "group_heal_qiluo": return "GroupHeal";
            case "crushing_blow_3002": return "StarShards";
            case "power_strike_3002": return "MeteorRain";
            case "battle_focus_strike_3003": return "SingleSlash";
            case "crushing_blow_3003": return "GroupSlash";
            case "team_focus_yanheng": return "TeamPotion";
            case "armor_break_yanheng": return "ArmorPotion";
            case "backstab_shuoying": return "Backstab";
            case "shadow_focus_shuoying": return "ShadowFocus";
            case "row_strike_lingke": return "HammerStrike";
            case "hammer_focus_lingke": case "jiaqianghuagj": return "RockFocus";
        }
        // Unknown future skills retain effect-appropriate fallback artwork.
        if (skill?.effect_type == "HEAL") return skill.target_mode == "ALL" ? "GroupHeal" : "SingleHeal";
        if (skill?.effect_type == "BUFF") return skill.target_side == "OPPONENT" ? "ArmorPotion"
            : skill.target_side == "SELF" ? "ShadowFocus" : "TeamPotion";
        return skill?.target_mode == "SINGLE" ? "SingleSlash" : "GroupSlash";
    }

    public static string Attribute(string value)
    {
        switch ((value ?? "").ToUpperInvariant())
        {
            case "PHYSICAL": return "物理";
            case "FIRE": return "火属性";
            case "ICE": return "冰属性";
            case "ROCK": case "EARTH": return "岩属性";
            case "STAR": return "星属性";
            case "DARK": return "暗属性";
            case "POISON": return "毒属性";
            case "WIND": return "风属性";
            case "WATER": return "水属性";
            case "LIGHT": return "光属性";
            default: return string.IsNullOrEmpty(value) ? "角色属性" : value;
        }
    }

    public static string Describe(RoleSkillDefinition skill, string attribute, RoleSkillBuff[] buffs)
    {
        if (skill == null) return "暂无技能效果说明。";
        string target = Target(skill);
        var lines = new List<string>();
        switch (skill.effect_type)
        {
            case "DAMAGE":
                lines.Add("对" + target + "造成相当于自身攻击力【" + Percent(skill.skill_multiplier) + "】的【"
                    + Attribute(string.IsNullOrEmpty(skill.damage_attribute) ? attribute : skill.damage_attribute) + "】伤害。");
                break;
            case "HEAL":
                string amount;
                switch (skill.heal_formula)
                {
                    case "TARGET_MAX_HEALTH_RATE": amount = "目标最大生命值【" + Percent(skill.heal_multiplier) + "】"; break;
                    case "SELF_MAX_HEALTH_RATE": case "CASTER_MAX_HEALTH_RATE": amount = "自身最大生命值【" + Percent(skill.heal_multiplier) + "】"; break;
                    case "ATTACK_RATE": case "CASTER_ATTACK_RATE": amount = "自身攻击力【" + Percent(skill.heal_multiplier) + "】"; break;
                    case "FIXED": amount = "【" + Number(skill.heal_base_value) + "】"; break;
                    default: amount = null; break;
                }
                if (amount == null) lines.Add("治疗效果说明暂不可用。");
                else
                {
                    if (skill.heal_formula != "FIXED" && skill.heal_base_value != 0f) amount += " + 【" + Number(skill.heal_base_value) + "】";
                    lines.Add("对" + target + "提供相当于" + amount + "的治疗。");
                }
                break;
            case "BUFF": break;
            default: lines.Add("技能效果说明暂不可用。"); break;
        }
        AppendBuff(lines, target, skill.target_buff_preset_id, buffs);
        AppendBuff(lines, "自身", skill.self_buff_preset_id, buffs);
        if (lines.Count == 0) lines.Add("技能效果说明暂不可用。");
        return string.Join("\n\n", lines);
    }

    private static string Target(RoleSkillDefinition skill)
    {
        if (skill.target_side == "SELF") return "自身";
        string side = skill.target_side == "ALLY" ? "友方" : skill.target_side == "OPPONENT" ? "敌方" : "目标方";
        string scope = skill.target_mode == "ALL" ? "全体" : skill.target_mode == "SINGLE" ? "单体"
            : skill.target_count > 0 ? "部分目标（" + skill.target_count + "个）" : "部分目标";
        return side + scope;
    }

    private static void AppendBuff(List<string> lines, string target, long id, RoleSkillBuff[] buffs)
    {
        if (id <= 0) return;
        RoleSkillBuff buff = Array.Find(buffs ?? Array.Empty<RoleSkillBuff>(), item => item != null && item.buff_preset_id == id);
        if (buff == null) { lines.Add("增益／减益效果正在读取，请稍后查看。"); return; }
        string stat;
        bool percent = true;
        switch (buff.effect_type)
        {
            case "ATTACK_RATE": stat = "攻击力"; break;
            case "DEFENSE_RATE": stat = "防御"; break;
            case "SPEED_RATE": stat = "速度"; break;
            case "HEALTH_RATE": case "MAX_HEALTH_RATE": stat = "最大生命值"; break;
            case "ALL_DAMAGE": stat = "全部伤害"; break;
            case "NORMAL_DAMAGE": stat = "普通攻击伤害"; break;
            case "ATTRIBUTE_DAMAGE": stat = Attribute(buff.affected_attribute) + "伤害"; break;
            case "ATTACK_FLAT": stat = "攻击力"; percent = false; break;
            case "DEFENSE_FLAT": stat = "防御"; percent = false; break;
            case "SPEED_FLAT": stat = "速度"; percent = false; break;
            default: lines.Add("【" + buff.display_name + "】效果说明暂不可用。"); return;
        }
        bool down = buff.effect_value < 0f;
        string value = percent ? Percent(Mathf.Abs(buff.effect_value)) : Number(Mathf.Abs(buff.effect_value));
        string duration = buff.duration_rounds <= 0 ? "" : "持续【" + buff.duration_rounds + "】"
            + (buff.duration_unit == "TARGET_ACTION" ? "次目标行动。" : "回合。");
        lines.Add("对" + target + "提供【" + stat + "】" + (down ? "降低" : "提升") + "【" + value + "】的"
            + (down ? "减益" : "增益") + "效果。" + duration);
    }

    private static string Percent(float value) => Number(value * 100f) + "%";
    private static string Number(float value) => value.ToString("0.##", CultureInfo.InvariantCulture);
}
