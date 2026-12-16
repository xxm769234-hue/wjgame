using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

[DefaultExecutionOrder(200)]
public sealed class RoleSkillView : MonoBehaviour
{
    private readonly List<GameObject> entries = new List<GameObject>();
    private RectTransform panelRoot;
    private GameObject modal;
    private RectTransform paper;
    private TMP_Text title;
    private TMP_Text detail;
    private TMP_Text cooldown;
    private Image modalIcon;
    private HomePageModalBackdrop backdrop;
    private int npcId;
    private RoleSkillDefinition selected;
    private RoleSkillBuff[] buffs;
    private string attribute;
    private string buffStatus;
    private int modalIconVersion;

    public void Configure(RectTransform root, int roleId, RoleSkillSlot[] slots, string roleAttribute,
        RoleSkillBuff[] presets, string status, string presetStatus)
    {
        if (npcId != roleId) Close();
        npcId = roleId;
        panelRoot = root;
        attribute = roleAttribute;
        buffs = presets;
        buffStatus = presetStatus;
        foreach (GameObject entry in entries) { entry.SetActive(false); Destroy(entry); }
        entries.Clear();
        var ordered = new List<RoleSkillSlot>(slots ?? Array.Empty<RoleSkillSlot>());
        ordered.RemoveAll(slot => slot?.skill == null);
        ordered.Sort((a, b) => a.slot_index.CompareTo(b.slot_index));
        if (ordered.Count == 0)
        {
            TMP_Text empty = Text("SkillStatus", transform, string.IsNullOrEmpty(status) ? "暂无技能" : status, 23f);
            Place(empty.rectTransform, new Vector2(165f, -45f), new Vector2(330f, 80f));
            entries.Add(empty.gameObject);
        }
        for (int index = 0; index < ordered.Count; index++)
        {
            RoleSkillDefinition skill = ordered[index].skill;
            Image icon = Graphic("RoleSkillIcon_" + skill.skill_key, transform, null);
            int columns = Mathf.Min(ordered.Count, 3);
            float spacing = 330f / columns;
            Place(icon.rectTransform, new Vector2(spacing * (index % columns + .5f), -44f - index / columns * 126f), new Vector2(88f, 88f));
            icon.raycastTarget = true;
            icon.preserveAspect = true;
            ScreenSpaceIconAspect.Apply(icon);
            LoadIcon(icon, skill);
            Button button = icon.gameObject.AddComponent<Button>();
            button.targetGraphic = icon;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            button.onClick.AddListener(() => Open(skill));
            entries.Add(icon.gameObject);
            string name = skill.skill_name ?? "技能";
            int separator = name.IndexOf('·');
            if (separator > 0) name = name.Substring(0, separator);
            TMP_Text caption = Text("SkillName", transform, name, 22f);
            Place(caption.rectTransform, new Vector2(spacing * (index % columns + .5f), -107f - index / columns * 126f), new Vector2(spacing - 6f, 38f));
            entries.Add(caption.gameObject);
        }
        if (modal != null && modal.activeSelf && selected != null)
        {
            RoleSkillSlot current = ordered.Find(slot => slot.skill.skill_key == selected.skill_key);
            if (current == null) Close();
            else { selected = current.skill; RefreshDescription(); }
        }
    }

    private void LoadIcon(Image icon, RoleSkillDefinition skill)
    {
        int version = icon == modalIcon ? ++modalIconVersion : 0;
        string path = "UI/RoleSkillIcons/" + RoleSkillPresentation.IconKey(skill);
        Sprite sprite = GameContent.Load<Sprite>(path);
        icon.sprite = sprite;
        icon.color = sprite == null ? Color.clear : Color.white;
        if (sprite == null) StartCoroutine(LoadIconAsync(icon, path, version));
    }

    private IEnumerator LoadIconAsync(Image icon, string path, int version)
    {
        ContentRequest request = GameContent.LoadAsync<Sprite>(path);
        yield return request;
        if (icon == null || icon == modalIcon && version != modalIconVersion) yield break;
        icon.sprite = request.asset as Sprite;
        icon.color = icon.sprite == null ? Color.clear : Color.white;
    }

    private void Open(RoleSkillDefinition skill)
    {
        if (panelRoot == null || !panelRoot.gameObject.activeInHierarchy) return;
        EnsureModal();
        selected = skill;
        LoadIcon(modalIcon, skill);
        RefreshDescription();
        modal.SetActive(true);
        modal.transform.SetAsLastSibling();
        LayoutModal();
    }

    private void RefreshDescription()
    {
        title.text = selected.skill_name ?? "技能说明";
        cooldown.text = selected.cooldown_rounds > 0 ? "冷却  " + selected.cooldown_rounds + " 回合" : "无冷却";
        detail.text = RoleSkillPresentation.Describe(selected, attribute, buffs);
        if (buffs == null && !string.IsNullOrEmpty(buffStatus))
            detail.text = detail.text.Replace("增益／减益效果正在读取，请稍后查看。", buffStatus);
        detail.rectTransform.anchoredPosition = Vector2.zero;
        modal.GetComponentInChildren<ScrollRect>(true).verticalNormalizedPosition = 1f;
    }

    public void Close()
    {
        if (modal != null) modal.SetActive(false);
        selected = null;
    }

    private void EnsureModal()
    {
        if (modal != null) return;
        Image shade = Graphic("RoleSkillOverlay", panelRoot, null);
        modal = shade.gameObject;
        shade.color = new Color(0f, 0f, 0f, .62f);
        shade.raycastTarget = true;
        Stretch(shade.rectTransform);
        Button dismiss = modal.AddComponent<Button>();
        dismiss.targetGraphic = shade;
        dismiss.navigation = new Navigation { mode = Navigation.Mode.None };
        dismiss.onClick.AddListener(Close);
        backdrop = modal.AddComponent<HomePageModalBackdrop>();
        backdrop.Configure(Viewport());

        Image card = Graphic("RoleSkillPaper", modal.transform, GameContent.Load<Sprite>("UI/ApprovedUi/Panels/PaperPanel"));
        if (card.sprite == null) StartCoroutine(LoadIconAsync(card, "UI/ApprovedUi/Panels/PaperPanel", 0));
        card.raycastTarget = true;
        card.gameObject.AddComponent<EventTrigger>(); // Consume clicks on the paper; only the outer shade dismisses.
        paper = card.rectTransform;
        paper.sizeDelta = new Vector2(760f, 470f);
        modalIcon = Graphic("SkillIcon", paper, null);
        PlaceCenter(modalIcon.rectTransform, new Vector2(-253f, 116f), new Vector2(100f, 100f));
        ScreenSpaceIconAspect.Apply(modalIcon);
        title = Text("SkillTitle", paper, "", 32f);
        PlaceCenter(title.rectTransform, new Vector2(40f, 146f), new Vector2(430f, 72f));
        cooldown = Text("SkillCooldown", paper, "", 24f);
        PlaceCenter(cooldown.rectTransform, new Vector2(30f, 85f), new Vector2(410f, 42f));

        Image scrollSurface = Graphic("SkillDescriptionViewport", paper, null);
        scrollSurface.color = Color.clear;
        scrollSurface.raycastTarget = true;
        PlaceCenter(scrollSurface.rectTransform, new Vector2(0f, -61f), new Vector2(600f, 208f));
        scrollSurface.gameObject.AddComponent<RectMask2D>();
        ScrollRect scroll = scrollSurface.gameObject.AddComponent<ScrollRect>();
        scroll.horizontal = false;
        scroll.vertical = true;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.viewport = scrollSurface.rectTransform;
        detail = Text("SkillDescription", scrollSurface.transform, "", 28f);
        detail.alignment = TextAlignmentOptions.TopLeft;
        detail.enableWordWrapping = true;
        detail.overflowMode = TextOverflowModes.Overflow;
        detail.rectTransform.anchorMin = new Vector2(0f, 1f);
        detail.rectTransform.anchorMax = Vector2.one;
        detail.rectTransform.pivot = new Vector2(.5f, 1f);
        detail.rectTransform.sizeDelta = Vector2.zero;
        detail.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        scroll.content = detail.rectTransform;
        Image close = Graphic("RoleSkillCloseButton", paper, GameContent.Load<Sprite>("UI/ApprovedUi/Panels/CloseButton"));
        if (close.sprite == null) StartCoroutine(LoadIconAsync(close, "UI/ApprovedUi/Panels/CloseButton", 0));
        PlaceCenter(close.rectTransform, new Vector2(302f, 164f), new Vector2(52f, 52f));
        close.raycastTarget = true;
        close.preserveAspect = true;
        Button closeButton = close.gameObject.AddComponent<Button>();
        closeButton.targetGraphic = close;
        closeButton.navigation = new Navigation { mode = Navigation.Mode.None };
        closeButton.onClick.AddListener(Close);
        modal.SetActive(false);
    }

    private RectTransform Viewport()
    {
        Canvas canvas = panelRoot.GetComponentInParent<Canvas>();
        return canvas == null ? (RectTransform)panelRoot.parent : (RectTransform)canvas.rootCanvas.transform;
    }

    private void LateUpdate()
    {
        if (modal == null || !modal.activeSelf) return;
        if (Input.GetKeyDown(KeyCode.Escape)) { Close(); return; }
        LayoutModal();
    }

    private void LayoutModal()
    {
        RectTransform viewport = Viewport();
        Rect safe = HomePageBookLayout.ViewportRect(viewport, HomePageBookLayout.GetSafeArea());
        float scale = Mathf.Min(safe.width / 820f, safe.height / 530f,
            Mathf.Min(viewport.rect.width / 1920f, viewport.rect.height / 1080f) * 1.25f);
        paper.localScale = new Vector3(viewport.TransformVector(Vector3.right).magnitude * scale / modal.transform.TransformVector(Vector3.right).magnitude,
            viewport.TransformVector(Vector3.up).magnitude * scale / modal.transform.TransformVector(Vector3.up).magnitude, 1f);
        paper.position = viewport.TransformPoint(safe.center);
        backdrop.Refresh();
    }

    private void OnDisable() => Close();
    private void OnDestroy() { if (modal != null) Destroy(modal); }

    private static Image Graphic(string name, Transform parent, Sprite sprite)
    {
        var obj = new GameObject(name, typeof(RectTransform), typeof(Image));
        obj.layer = parent.gameObject.layer;
        obj.transform.SetParent(parent, false);
        Image image = obj.GetComponent<Image>();
        image.sprite = sprite;
        image.raycastTarget = false;
        return image;
    }

    private static TMP_Text Text(string name, Transform parent, string value, float size)
    {
        var obj = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
        obj.layer = parent.gameObject.layer;
        obj.transform.SetParent(parent, false);
        TMP_Text text = obj.GetComponent<TextMeshProUGUI>();
        text.font = RuntimeFontAssetProvider.Resolve();
        text.text = value;
        text.fontSize = size;
        text.color = new Color(.24f, .16f, .10f, 1f);
        text.alignment = TextAlignmentOptions.Center;
        text.raycastTarget = false;
        ScreenSpaceTextAspect.Apply(text);
        return text;
    }

    private static void Place(RectTransform rect, Vector2 position, Vector2 size)
    {
        rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(.5f, .5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
    }

    private static void PlaceCenter(RectTransform rect, Vector2 position, Vector2 size)
    {
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
    }

    private static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
    }
}
