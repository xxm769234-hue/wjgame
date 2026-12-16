using System.Collections.Generic;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public partial class HomePageUI
{
    private ScrollRect equipmentRoleStrip;
    private readonly List<Button> equipmentRoleChoices = new List<Button>();
    private readonly List<long> equipmentRoleChoiceIds = new List<long>();
    private long equipmentStripSelectedId = -1;

    private void ConfigureProfileExperienceRow(Transform root, bool authenticated)
    {
        foreach (string name in new[] { "ProfileExperienceText", "ProfileAccountStatusText",
            "ProfileCancellationDetailsText", "ProfileComplianceText", "ProfileCancellationStatus" })
            SetSceneObjectActive(root, name, false);
        RectTransform details = FindSceneComponent<RectTransform>(root, "ProfileDetailsCard");
        if (details == null) return;
        RectTransform row = details.Find("ProfileExperienceRow") as RectTransform;
        if (row == null)
        {
            row = new GameObject("ProfileExperienceRow", typeof(RectTransform)).GetComponent<RectTransform>();
            row.SetParent(details, false);
            EnsurePresentationCaption(row, "ExperienceCaption", "升级经验");
            Image track = CreateImage("ExperienceTrack", row, new Color(.75f, .67f, .53f, .5f));
            track.sprite = GameContent.Load<Sprite>("IdleAdventureUI/RoundedPanel");
            track.type = Image.Type.Sliced;
            track.raycastTarget = false;
            Image fill = CreateImage("ExperienceFill", track.transform, new Color(.30f, .58f, .55f, 1f));
            fill.sprite = track.sprite;
            fill.type = Image.Type.Sliced;
            fill.raycastTarget = false;
            EnsurePresentationCaption(row, "ExperienceAmount", "");
        }
        row.anchorMin = new Vector2(0, 1);
        row.anchorMax = Vector2.one;
        row.pivot = new Vector2(.5f, 1);
        row.anchoredPosition = new Vector2(0, -20);
        row.sizeDelta = new Vector2(-24, 52);
        float width = Mathf.Max(400, details.rect.width - 24);
        PlaceReadableRect(row, "ExperienceCaption", 0, 0, 116, 52);
        PlaceReadableRect(row, "ExperienceTrack", 128, 13, Mathf.Max(100, width - 380), 26);
        PlaceReadableRect(row, "ExperienceAmount", width - 236, 0, 236, 52);
        int current = Mathf.Max(0, PlayerPrefs.GetInt("PlayerCurrentLevelExperience", 0));
        int required = Mathf.Max(0, PlayerPrefs.GetInt("PlayerRequiredExperience", 0));
        bool maximum = authenticated && PlayerPrefs.GetInt("PlayerMaxLevel", 0) == 1;
        float progress = !authenticated ? 0 : maximum ? 1 : required > 0 ? Mathf.Clamp01((float)current / required) : 0;
        RectTransform fillRect = (RectTransform)row.Find("ExperienceTrack/ExperienceFill");
        fillRect.anchorMin = Vector2.zero;
        fillRect.anchorMax = new Vector2(progress, 1);
        fillRect.offsetMin = new Vector2(2, 2);
        fillRect.offsetMax = new Vector2(-2, -2);
        fillRect.gameObject.SetActive(progress > .005f);
        TMP_Text caption = row.Find("ExperienceCaption").GetComponent<TMP_Text>();
        TMP_Text amount = row.Find("ExperienceAmount").GetComponent<TMP_Text>();
        amount.text = !authenticated ? "登录后查看" : maximum ? "已满级" : required > 0
            ? current.ToString("N0", CultureInfo.InvariantCulture) + " / " + required.ToString("N0", CultureInfo.InvariantCulture)
            : "等待经验数据";
        foreach (TMP_Text label in new[] { caption, amount })
        {
            label.color = PresentationInk;
            label.fontSize = label.fontSizeMax = 22;
            label.fontSizeMin = 17;
            label.enableAutoSizing = true;
            label.enableWordWrapping = false;
            label.fontStyle = FontStyles.Normal;
            label.alignment = label == caption ? TextAlignmentOptions.MidlineLeft : TextAlignmentOptions.MidlineRight;
            label.raycastTarget = false;
        }
    }

    private void ConfigureEquipmentCharacterLayout(Transform root)
    {
        RectTransform region = FindSceneComponent<RectTransform>(root, "EquipmentSlotsCard");
        if (region == null) return;
        // Positions use the existing 480-unit character area; the character art
        // and its platform retain their authored size and foot position.
        Vector2[] positions = { new Vector2(88, 102), new Vector2(240, 35), new Vector2(392, 102),
            new Vector2(444, 218), new Vector2(36, 218) };
        for (int index = 0; index < EquipmentSlotIds.Length; index++)
        {
            Button slot = FindEquipmentSlotButton(region, "EquipmentSlot", EquipmentSlotIds[index]);
            if (slot == null) continue;
            RectTransform rect = (RectTransform)slot.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(0, 1);
            rect.pivot = new Vector2(.5f, .5f);
            rect.anchoredPosition = new Vector2(positions[index].x, -positions[index].y);
            rect.sizeDelta = new Vector2(72, 76);
            rect.localScale = Vector3.one;
            slot.transform.SetAsLastSibling();
            foreach (TMP_Text label in slot.GetComponentsInChildren<TMP_Text>(true))
                if (label.name.StartsWith("EquipmentSlotName") || label.name.StartsWith("EquipmentSlotEmpty")) label.gameObject.SetActive(false);
        }
        foreach (Transform child in region)
            if (child.name.StartsWith("EquipmentSlot") && child.name.EndsWith(" (1)")) child.gameObject.SetActive(false);
        ConfigureEquipmentRoleStrip(region);
        root.GetComponentInParent<HomePageScenePanel>()?.RefreshContentLayout();
    }

    private void ConfigureEquipmentRoleStrip(RectTransform region)
    {
        if (equipmentRoleStrip == null || equipmentRoleStrip.transform.parent != region)
        {
            Image viewport = CreateImage("EquipmentRoleStrip", region, Color.clear);
            PlaceReadableRect(region, viewport.name, 0, 556, 480, 104);
            viewport.raycastTarget = true;
            viewport.gameObject.AddComponent<RectMask2D>();
            equipmentRoleStrip = viewport.gameObject.AddComponent<ScrollRect>();
            equipmentRoleStrip.viewport = viewport.rectTransform;
            equipmentRoleStrip.horizontal = true;
            equipmentRoleStrip.vertical = false;
            equipmentRoleStrip.movementType = ScrollRect.MovementType.Clamped;
            equipmentRoleStrip.scrollSensitivity = 30;
            RectTransform content = new GameObject("Characters", typeof(RectTransform)).GetComponent<RectTransform>();
            content.SetParent(viewport.transform, false);
            content.anchorMin = new Vector2(0, 0);
            content.anchorMax = new Vector2(0, 1);
            content.pivot = new Vector2(0, .5f);
            equipmentRoleStrip.content = content;
            equipmentRoleChoices.Clear();
            equipmentRoleChoiceIds.Clear();
            equipmentStripSelectedId = -1;
        }
        int count = serverPlayerNpcs == null ? 0 : serverPlayerNpcs.Length;
        bool rebuild = equipmentRoleChoices.Count != count;
        for (int index = 0; !rebuild && index < count; index++)
            rebuild = equipmentRoleChoiceIds[index] != (serverPlayerNpcs[index]?.playerNpcId ?? 0);
        if (rebuild)
        {
            foreach (Button old in equipmentRoleChoices)
                if (old != null) { old.gameObject.SetActive(false); Destroy(old.gameObject); }
            equipmentRoleChoices.Clear(); equipmentRoleChoiceIds.Clear();
            for (int index = 0; index < count; index++)
            {
                int choice = index;
                Image hit = CreateImage("Character " + index, equipmentRoleStrip.content, Color.clear);
                PlaceReadableRect(equipmentRoleStrip.content, hit.name, index * 90 + 3, 2, 84, 100);
                Button button = hit.gameObject.AddComponent<Button>();
                button.navigation = new Navigation { mode = Navigation.Mode.None };
                Image frame = CreateImage("Frame", hit.transform, Color.white);
                PlaceReadableRect(hit.transform, frame.name, 6, 0, 72, 72);
                frame.preserveAspect = true; frame.raycastTarget = false;
                Image portrait = CreateImage("Portrait", frame.transform, Color.white);
                portrait.rectTransform.anchorMin = Vector2.zero; portrait.rectTransform.anchorMax = Vector2.one;
                portrait.rectTransform.offsetMin = new Vector2(4, 4); portrait.rectTransform.offsetMax = new Vector2(-4, -4);
                portrait.preserveAspect = true; portrait.raycastTarget = false;
                TMP_Text name = EnsurePresentationCaption(hit.transform, "Name", "");
                PlaceReadableRect(hit.transform, name.name, 0, 75, 84, 24);
                name.fontSize = name.fontSizeMax = 20; name.fontSizeMin = 16; name.enableAutoSizing = true;
                name.alignment = TextAlignmentOptions.Center; name.enableWordWrapping = false; name.color = PresentationInk;
                button.targetGraphic = frame;
                button.onClick.AddListener(() =>
                {
                    if (choice != selectedEquipmentNpcIndex && !equipmentRefreshRunning && !equipmentMutationRunning)
                        ChangeEquipmentNpc(choice - selectedEquipmentNpcIndex);
                });
                equipmentRoleChoices.Add(button);
                equipmentRoleChoiceIds.Add(serverPlayerNpcs[index]?.playerNpcId ?? 0);
            }
        }
        float contentWidth = Mathf.Max(480, count * 90);
        equipmentRoleStrip.content.sizeDelta = new Vector2(contentWidth, 0);
        for (int index = 0; index < count; index++)
        {
            PlayerNpcResponse npc = serverPlayerNpcs[index];
            Button choice = equipmentRoleChoices[index];
            Image frame = choice.transform.Find("Frame").GetComponent<Image>();
            frame.sprite = index == selectedEquipmentNpcIndex ? equipmentLegendaryBackground : equipmentCommonBackground;
            Image portrait = frame.transform.Find("Portrait").GetComponent<Image>();
            string[] keys = npc == null ? new string[0] : new[] { npc.npcCode, npc.modelKey, npc.icon, npc.npcId.ToString() };
            portrait.sprite = npc == null ? null : ResolveRoleSprite(keys, false) ?? ResolveNpcSprite(npc);
            portrait.enabled = portrait.sprite != null;
            choice.transform.Find("Name").GetComponent<TMP_Text>().text = npc?.name ?? "";
            choice.interactable = npc != null && !equipmentRefreshRunning && !equipmentMutationRunning;
        }
        long selectedId = GetCurrentEquipmentNpc()?.playerNpcId ?? 0;
        if (equipmentStripSelectedId != selectedId || rebuild)
        {
            equipmentRoleStrip.StopMovement();
            float offset = Mathf.Clamp(-equipmentRoleStrip.content.anchoredPosition.x, 0, contentWidth - 480);
            float left = selectedEquipmentNpcIndex * 90;
            if (left < offset) offset = left;
            if (left + 90 > offset + 480) offset = left + 90 - 480;
            equipmentRoleStrip.content.anchoredPosition = new Vector2(-Mathf.Clamp(offset, 0, contentWidth - 480), 0);
            equipmentStripSelectedId = selectedId;
        }
    }
}
