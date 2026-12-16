using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Networking;
using TMPro;

public partial class HomePageUI
{
    private RoleSkillBuff[] roleSkillBuffs;
    private string roleSkillBuffStatus;
    private RoleSkillDefinition[] protagonistSkillDefinitions;
    private bool protagonistSkillDefinitionsLoading;

    [Serializable] private sealed class RoleSkillBuffResponse : BasicApiResponse { public RoleSkillBuff[] data; }
    [Serializable] private sealed class RoleSkillDefinitionsResponse : BasicApiResponse { public RoleSkillDefinition[] data; }

    private IEnumerator LoadRoleSkillBuffs(int panelVersion, int playerId, string token, int version)
    {
        // The player's combat profiles contain owned roles only. Read the skill
        // catalogue as well so an unowned protagonist can show real skill data.
        protagonistSkillDefinitions = null;
        protagonistSkillDefinitionsLoading = true;
        StartCoroutine(LoadProtagonistSkillDefinitions(panelVersion, playerId, token, version));
        roleSkillBuffStatus = "增益／减益效果正在读取，请稍后查看。";
        UnityWebRequest request = CreateAuthorizedGet("/idle-adventure/buff-presets");
        if (request == null) { roleSkillBuffStatus = "技能效果读取失败，请重新进入角色界面。"; yield break; }
        using (request)
        {
            yield return request.SendWebRequest();
            if (version != roleCombatProfilesRequestVersion || !IsRoleRequestCurrent(panelVersion, playerId, token)) yield break;
            if (HandleUnauthorizedResponse(request)) yield break;
            RoleSkillBuffResponse response = ParseJson<RoleSkillBuffResponse>(request.downloadHandler.text);
            if (request.result == UnityWebRequest.Result.Success && response?.code == 200 && response.data != null)
            { roleSkillBuffs = response.data; roleSkillBuffStatus = null; }
            else roleSkillBuffStatus = "技能效果读取失败，请重新进入角色界面。";
        }
        if (!rolePanelLoading) RefreshRoleDetail();
    }

    private IEnumerator LoadProtagonistSkillDefinitions(int panelVersion, int playerId, string token, int version)
    {
        UnityWebRequest request = CreateAuthorizedGet("/idle-adventure/skills");
        if (request == null) { protagonistSkillDefinitionsLoading = false; yield break; }
        using (request)
        {
            yield return request.SendWebRequest();
            if (version != roleCombatProfilesRequestVersion || !IsRoleRequestCurrent(panelVersion, playerId, token)) yield break;
            protagonistSkillDefinitionsLoading = false;
            if (HandleUnauthorizedResponse(request)) yield break;
            var response = ParseJson<RoleSkillDefinitionsResponse>(request.downloadHandler.text);
            if (request.result == UnityWebRequest.Result.Success && response?.code == 200)
                protagonistSkillDefinitions = response.data;
        }
        if (!rolePanelLoading) RefreshRoleDetail();
    }

    private RoleSkillSlot[] ProtagonistPreviewSkills(int npcId)
    {
        string[] keys = npcId == 3001 ? new[] { "power_strike_3001", "xiazhi_heavy_strike" }
            : npcId == 400004 ? new[] { "moyuan_power_strike", "moyuan_heavy_strike" } : null;
        if (keys == null || protagonistSkillDefinitions == null) return null;
        var slots = new System.Collections.Generic.List<RoleSkillSlot>();
        for (int i = 0; i < keys.Length; i++)
        {
            RoleSkillDefinition skill = Array.Find(protagonistSkillDefinitions, item => item != null && item.skill_key == keys[i]);
            if (skill != null) slots.Add(new RoleSkillSlot { slot_index = i, skill = skill });
        }
        return slots.ToArray();
    }

    private void ConfigureRoleSkills(Transform root, RoleDisplayEntry entry)
    {
        SetSceneObjectActive(root, "RoleDetailDescription", false);
        SetSceneObjectActive(root, "RoleDetailDescriptionViewport", false);
        TMP_Text heading = FindSceneComponent<TMP_Text>(root, "RoleDetailDescriptionT");
        if (heading != null) heading.text = "角色技能";
        Transform card = FindSceneTransform(root, "RoleDetailCard");
        if (card == null) return;
        Transform skills = card.Find("RoleSkills");
        if (skills == null)
        {
            var obj = new GameObject("RoleSkills", typeof(RectTransform), typeof(RoleSkillView));
            obj.layer = card.gameObject.layer;
            obj.transform.SetParent(card, false);
            skills = obj.transform;
            var rect = (RectTransform)skills;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(30f, -345f);
            rect.sizeDelta = new Vector2(330f, 130f);
        }
        RoleCombatProfile profile = null;
        if (entry != null && roleCombatProfiles != null)
            profile = Array.Find(roleCombatProfiles, item => item != null && item.DefinitionId == entry.catalog.npcId);
        bool protagonist = entry?.catalog.npcId == 3001 || entry?.catalog.npcId == 400004;
        RoleSkillSlot[] slots = profile != null ? profile.skill_slots ?? profile.skillSlots
            : protagonist && !roleCombatProfilesLoading ? ProtagonistPreviewSkills(entry.catalog.npcId) : null;
        string status = roleCombatProfilesLoading || rolePanelLoading || (protagonist && protagonistSkillDefinitionsLoading) ? "技能读取中…"
            : !string.IsNullOrEmpty(roleCombatProfilesError) ? "技能读取失败，请重新进入" : "暂无技能";
        skills.GetComponent<RoleSkillView>().Configure((RectTransform)root, entry?.catalog.npcId ?? 0,
            slots,
            !string.IsNullOrEmpty(profile?.attribute_type) ? profile.attribute_type : entry?.catalog.combatAttribute,
            roleSkillBuffs, status, roleSkillBuffStatus);
    }
}
