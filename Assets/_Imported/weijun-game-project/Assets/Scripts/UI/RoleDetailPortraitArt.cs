using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Aligned first-frame previews, with legacy artwork as a fallback.</summary>
public static class RoleDetailPortraitArt
{
    private static readonly Dictionary<string, Sprite> Cached = new Dictionary<string, Sprite>();

    public static Sprite Resolve(string[] keys, string roleName, string starterGender)
    {
        string portraitKey = ResolveKey(keys, roleName, starterGender);
        if (portraitKey == null) return null;
        if (!Cached.TryGetValue(portraitKey, out Sprite sprite) || sprite == null)
        {
            sprite = GameContent.Load<Sprite>("UI/RolePortraitPreviews/" + portraitKey)
                ?? GameContent.Load<Sprite>("UI/RoleDetailPortraits/" + portraitKey);
            Cached[portraitKey] = sprite;
        }
        return sprite;
    }

    public static string ResolveKey(string[] keys, string roleName, string starterGender)
    {
        if (keys != null)
            foreach (string key in keys)
            {
                string specific = ExplicitStarterKey(Normalize(key));
                if (specific != null) return specific;
            }
        string namedStarter = ExplicitStarterKey(Normalize(roleName));
        if (namedStarter != null) return namedStarter;

        if (keys != null)
            foreach (string key in keys)
            {
                string matched = Match(Normalize(key), starterGender);
                if (matched != null) return matched;
            }
        return Match(Normalize(roleName), starterGender);
    }

    private static string Match(string key, string gender)
    {
        switch (key)
        {
            case "8": case "400004": case "npc_8": case "npc_0": case "moyuan": case "墨渊": return "Npc_1_Male";
            case "1": case "3001": case "npc_1": case "field_steward": case "npc_field_steward":
            case "漫画家": case "田园管家":
                return "Npc_1_Female";
            case "2": case "3002": case "npc_2": case "workshop_foreman": case "npc_workshop_foreman":
            case "澄言": case "沧祈": return "Npc_2";
            case "3": case "3003": case "npc_3": case "master_manager": case "npc_master_manager":
            case "岑岳": return "Npc_3";
            case "4": case "400000": case "npc_4": case "chief_manager": case "绮萝": case "绮罗": return "Npc_4";
            case "5": case "400001": case "npc_5": case "yanheng": case "砚衡": return "Npc_5";
            case "6": case "400003": case "npc_6": case "shuoying": case "朔影": return "Npc_6";
            case "7": case "400002": case "npc_7": case "lingke": case "铃珂": case "玲珂": return "Npc_7";
            default: return null;
        }
    }

    private static string ExplicitStarterKey(string key)
    {
        switch (key)
        {
            case "墨渊": case "moyuan": case "npc_1_male": case "field_steward_male": case "npc_field_steward_male":
            case "主角男": case "主角男1": case "男主": case "男主角": case "执笔者": case "见习编纂官": return "Npc_1_Male";
            case "夏织": case "xiazhi": case "npc_1_female": case "field_steward_female": case "npc_field_steward_female":
            case "主角女": case "主角女1": case "女主": case "女主角": case "绘梦者": case "见习绘卷师": return "Npc_1_Female";
            default: return null;
        }
    }

    private static string Normalize(string key)
    {
        if (string.IsNullOrWhiteSpace(key)) return string.Empty;
        key = key.Trim().Replace('\\', '/');
        int slash = key.LastIndexOf('/');
        if (slash >= 0) key = key.Substring(slash + 1);
        int extension = key.LastIndexOf('.');
        if (extension >= 0) key = key.Substring(0, extension);
        return key.ToLowerInvariant();
    }
}
