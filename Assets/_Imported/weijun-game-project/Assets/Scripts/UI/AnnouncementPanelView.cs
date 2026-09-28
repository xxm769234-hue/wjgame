using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using TMPro;

[DisallowMultipleComponent]
public sealed class AnnouncementPanelView : MonoBehaviour
{
    [Header("Editable Artwork")]
    [SerializeField] private Image dimmerImage;
    [SerializeField] private Image paperImage;
    [SerializeField] private Image titleBannerImage;
    [SerializeField] private Image confirmButtonImage;

    [Header("Announcement Text")]
    [SerializeField] private TMP_Text titleText;
    [SerializeField] private TMP_Text versionText;
    [SerializeField] private TMP_Text publishDateText;
    [SerializeField] private TMP_Text bodyText;
    [SerializeField] private TMP_Text scrollHintText;

    [Header("Scrolling")]
    [SerializeField] private ScrollRect scrollRect;
    [SerializeField] private RectTransform contentRoot;

    [Header("Actions")]
    [SerializeField] private Button closeButton;
    [SerializeField] private Button confirmButton;

    [Header("Announcement Types")]
    [SerializeField] private RectTransform announcementTypeRoot;
    [SerializeField] private Button announcementTypeTemplate;
    [SerializeField] private RectTransform announcementTypeContent;
    [SerializeField] private ScrollRect announcementTypeScrollRect;

    private bool missingReferenceWarningLogged;
    private bool announcementTypeListInitialized;
    private Vector2 announcementTypeTemplatePosition;
    private Vector2 announcementTypeTemplateSize;
    private Vector2 announcementTypeTemplatePivot;
    private float announcementTypeStep;
    private readonly List<Button> announcementTypeButtons = new List<Button>();
    private readonly List<AnnouncementTypeGroup> announcementTypeGroups = new List<AnnouncementTypeGroup>();

    [Serializable]
    public sealed class AnnouncementItem
    {
        public string categoryKey;
        public string categoryName;
        public string title;
        public string version;
        public string publishDate;
        public string body;
    }

    private sealed class AnnouncementTypeGroup
    {
        public string key;
        public string name;
        public readonly List<AnnouncementItem> items = new List<AnnouncementItem>();
    }

    private void Awake()
    {
        ResolveMissingReferences();
    }

    public void SetAnnouncement(string title, string version, string publishDate, string body)
    {
        SetAnnouncements(new[]
        {
            new AnnouncementItem
            {
                categoryKey = "SYSTEM",
                categoryName = "系统公告",
                title = title,
                version = version,
                publishDate = publishDate,
                body = body
            }
        });
    }

    public void SetAnnouncements(AnnouncementItem[] items)
    {
        ResolveMissingReferences();
        BuildAnnouncementTypeGroups(items);
        RebuildAnnouncementTypeButtons();

        if (announcementTypeGroups.Count == 0)
        {
            SetText(titleText, "游戏公告");
            SetText(versionText, string.Empty);
            SetText(publishDateText, string.Empty);
            SetText(bodyText, "暂无公告内容");
            return;
        }

        SelectAnnouncementType(0);
    }

    public bool HasAnnouncementTypeList
    {
        get
        {
            ResolveMissingReferences();
            return announcementTypeRoot != null && announcementTypeTemplate != null;
        }
    }

    public void BindClose(UnityAction closeAction)
    {
        ResolveMissingReferences();
        Bind(closeButton, closeAction);
        Bind(confirmButton, closeAction);
    }

    private void ResolveMissingReferences()
    {
        titleText = titleText != null ? titleText : FindNamedComponent<TMP_Text>("Title");
        versionText = versionText != null ? versionText : FindNamedComponent<TMP_Text>("Version");
        publishDateText = publishDateText != null ? publishDateText : FindNamedComponent<TMP_Text>("PublishDate");
        bodyText = bodyText != null ? bodyText : FindNamedComponent<TMP_Text>("Body");
        scrollHintText = scrollHintText != null ? scrollHintText : FindNamedComponent<TMP_Text>("ScrollHint");
        closeButton = closeButton != null ? closeButton : FindNamedComponent<Button>("CloseButton");
        confirmButton = confirmButton != null ? confirmButton : FindNamedComponent<Button>("ConfirmButton");
        announcementTypeRoot = announcementTypeRoot != null
            ? announcementTypeRoot
            : FindNamedComponent<RectTransform>("AnnouncementType");
        announcementTypeTemplate = announcementTypeTemplate != null
            ? announcementTypeTemplate
            : FindNamedComponent<Button>("SystemNotice");

        if (!missingReferenceWarningLogged
            && (titleText == null || versionText == null || publishDateText == null || bodyText == null))
        {
            missingReferenceWarningLogged = true;
            Debug.LogWarning("AnnouncementPanelView 缺少公告文本节点引用，请检查 Title、Version、PublishDate 和 Body 节点。", this);
        }
    }

    private void BuildAnnouncementTypeGroups(AnnouncementItem[] items)
    {
        announcementTypeGroups.Clear();
        if (items == null)
        {
            return;
        }

        for (int index = 0; index < items.Length; index++)
        {
            AnnouncementItem item = items[index];
            if (item == null)
            {
                continue;
            }

            string key = string.IsNullOrEmpty(item.categoryKey) ? "SYSTEM" : item.categoryKey;
            string name = string.IsNullOrEmpty(item.categoryName) ? key : item.categoryName;
            AnnouncementTypeGroup group = null;
            for (int groupIndex = 0; groupIndex < announcementTypeGroups.Count; groupIndex++)
            {
                if (string.Equals(announcementTypeGroups[groupIndex].key, key, StringComparison.OrdinalIgnoreCase))
                {
                    group = announcementTypeGroups[groupIndex];
                    break;
                }
            }

            if (group == null)
            {
                group = new AnnouncementTypeGroup
                {
                    key = key,
                    name = name
                };
                announcementTypeGroups.Add(group);
            }

            group.items.Add(item);
        }
    }

    private void InitializeAnnouncementTypeList()
    {
        if (announcementTypeListInitialized)
        {
            return;
        }

        if (announcementTypeRoot == null || announcementTypeTemplate == null)
        {
            Debug.LogWarning("AnnouncementPanelView 缺少 AnnouncementType 或 SystemNotice 节点，无法生成公告类型按钮。", this);
            announcementTypeListInitialized = true;
            return;
        }

        RectTransform templateRect = announcementTypeTemplate.GetComponent<RectTransform>();
        if (templateRect == null)
        {
            Debug.LogWarning("AnnouncementPanelView 的 SystemNotice 缺少 RectTransform。", this);
            announcementTypeListInitialized = true;
            return;
        }

        announcementTypeTemplatePosition = templateRect.anchoredPosition;
        announcementTypeTemplateSize = templateRect.sizeDelta;
        announcementTypeTemplatePivot = templateRect.pivot;
        announcementTypeStep = ResolveAnnouncementTypeStep(templateRect);

        Transform existingContent = announcementTypeRoot.Find("AnnouncementTypeContent");
        if (existingContent != null)
        {
            announcementTypeContent = existingContent as RectTransform;
        }

        if (announcementTypeContent == null)
        {
            GameObject contentObject = new GameObject("AnnouncementTypeContent", typeof(RectTransform));
            announcementTypeContent = contentObject.GetComponent<RectTransform>();
            announcementTypeContent.SetParent(announcementTypeRoot, false);
        }

        announcementTypeTemplate.transform.SetParent(announcementTypeContent, false);

        if (announcementTypeRoot.GetComponent<RectMask2D>() == null)
        {
            announcementTypeRoot.gameObject.AddComponent<RectMask2D>();
        }

        announcementTypeScrollRect = announcementTypeRoot.GetComponent<ScrollRect>();
        if (announcementTypeScrollRect == null)
        {
            announcementTypeScrollRect = announcementTypeRoot.gameObject.AddComponent<ScrollRect>();
        }

        announcementTypeScrollRect.viewport = announcementTypeRoot;
        announcementTypeScrollRect.content = announcementTypeContent;
        announcementTypeScrollRect.horizontal = false;
        announcementTypeScrollRect.vertical = true;
        announcementTypeScrollRect.horizontalScrollbar = null;
        announcementTypeScrollRect.verticalScrollbar = null;
        announcementTypeScrollRect.movementType = ScrollRect.MovementType.Clamped;
        announcementTypeScrollRect.inertia = true;
        announcementTypeScrollRect.scrollSensitivity = 30f;

        Transform gameNotice = announcementTypeRoot.Find("GameNotice");
        if (gameNotice != null && gameNotice.gameObject != announcementTypeTemplate.gameObject)
        {
            gameNotice.gameObject.SetActive(false);
        }

        announcementTypeListInitialized = true;
    }

    private float ResolveAnnouncementTypeStep(RectTransform templateRect)
    {
        Transform secondTemplate = announcementTypeRoot.Find("GameNotice");
        RectTransform secondRect = secondTemplate == null ? null : secondTemplate as RectTransform;
        if (secondRect != null)
        {
            float sceneStep = Mathf.Abs(templateRect.anchoredPosition.y - secondRect.anchoredPosition.y);
            if (sceneStep > 1f)
            {
                return sceneStep;
            }
        }

        return Mathf.Max(1f, templateRect.sizeDelta.y + 10f);
    }

    private void RebuildAnnouncementTypeButtons()
    {
        InitializeAnnouncementTypeList();
        if (announcementTypeContent == null || announcementTypeTemplate == null)
        {
            return;
        }

        for (int index = announcementTypeButtons.Count - 1; index >= 0; index--)
        {
            Button button = announcementTypeButtons[index];
            if (button != null && button != announcementTypeTemplate)
            {
                Destroy(button.gameObject);
            }
        }

        announcementTypeButtons.Clear();
        announcementTypeTemplate.gameObject.SetActive(announcementTypeGroups.Count > 0);

        if (announcementTypeGroups.Count == 0)
        {
            SetAnnouncementTypeContentHeight(0);
            return;
        }

        for (int index = 0; index < announcementTypeGroups.Count; index++)
        {
            Button button = index == 0
                ? announcementTypeTemplate
                : Instantiate(announcementTypeTemplate, announcementTypeContent, false);
            button.gameObject.name = index == 0
                ? "SystemNotice"
                : "AnnouncementTypeButton_" + index;
            button.gameObject.SetActive(true);
            button.onClick.RemoveAllListeners();
            int buttonIndex = index;
            button.onClick.AddListener(delegate { SelectAnnouncementType(buttonIndex); });
            SetAnnouncementTypeButtonText(button, announcementTypeGroups[index].name);
            PositionAnnouncementTypeButton(button.GetComponent<RectTransform>(), index);
            announcementTypeButtons.Add(button);
        }

        SetAnnouncementTypeContentHeight(announcementTypeGroups.Count);
        if (announcementTypeScrollRect != null)
        {
            announcementTypeScrollRect.verticalNormalizedPosition = 1f;
        }
    }

    private void PositionAnnouncementTypeButton(RectTransform buttonRect, int index)
    {
        if (buttonRect == null || announcementTypeRoot == null)
        {
            return;
        }

        float rootHeight = announcementTypeRoot.rect.height;
        if (rootHeight <= 0f)
        {
            rootHeight = announcementTypeRoot.sizeDelta.y;
        }

        buttonRect.anchorMin = new Vector2(0.5f, 1f);
        buttonRect.anchorMax = new Vector2(0.5f, 1f);
        buttonRect.pivot = announcementTypeTemplatePivot;
        float centerDistanceFromTop = rootHeight * 0.5f
            - announcementTypeTemplatePosition.y
            + announcementTypeStep * index;
        buttonRect.anchoredPosition = new Vector2(
            announcementTypeTemplatePosition.x,
            -centerDistanceFromTop);
        buttonRect.sizeDelta = announcementTypeTemplateSize;
    }

    private void SetAnnouncementTypeContentHeight(int itemCount)
    {
        if (announcementTypeContent == null || announcementTypeRoot == null)
        {
            return;
        }

        float rootHeight = announcementTypeRoot.rect.height;
        if (rootHeight <= 0f)
        {
            rootHeight = announcementTypeRoot.sizeDelta.y;
        }

        float rootWidth = announcementTypeRoot.rect.width;
        if (rootWidth <= 0f)
        {
            rootWidth = announcementTypeRoot.sizeDelta.x;
        }

        float firstCenterDistance = rootHeight * 0.5f - announcementTypeTemplatePosition.y;
        float lastCenterDistance = firstCenterDistance + Mathf.Max(0, itemCount - 1) * announcementTypeStep;
        float bottomDistance = lastCenterDistance
            + announcementTypeTemplateSize.y * (1f - announcementTypeTemplatePivot.y);
        float contentHeight = Mathf.Max(rootHeight, bottomDistance + 8f);

        announcementTypeContent.anchorMin = new Vector2(0.5f, 1f);
        announcementTypeContent.anchorMax = new Vector2(0.5f, 1f);
        announcementTypeContent.pivot = new Vector2(0.5f, 1f);
        announcementTypeContent.anchoredPosition = Vector2.zero;
        announcementTypeContent.sizeDelta = new Vector2(rootWidth, contentHeight);
    }

    private void SetAnnouncementTypeButtonText(Button button, string value)
    {
        if (button == null)
        {
            return;
        }

        TMP_Text label = button.GetComponentInChildren<TMP_Text>(true);
        if (label == null)
        {
            Debug.LogWarning("公告类型按钮缺少 TMP 文本节点。", button);
            return;
        }

        label.text = value ?? string.Empty;
    }

    private void SelectAnnouncementType(int index)
    {
        if (index < 0 || index >= announcementTypeGroups.Count)
        {
            return;
        }

        if (index < announcementTypeButtons.Count && announcementTypeButtons[index] != null)
        {
            announcementTypeButtons[index].Select();
        }

        AnnouncementTypeGroup group = announcementTypeGroups[index];
        AnnouncementItem firstItem = group.items.Count > 0 ? group.items[0] : null;
        SetText(titleText, firstItem == null || string.IsNullOrEmpty(firstItem.title) ? group.name : firstItem.title);
        SetText(versionText, BuildAnnouncementTypeMeta(group));
        SetText(publishDateText, firstItem == null ? string.Empty : firstItem.publishDate);
        SetText(bodyText, BuildAnnouncementTypeBody(group));
    }

    private string BuildAnnouncementTypeMeta(AnnouncementTypeGroup group)
    {
        if (group == null)
        {
            return string.Empty;
        }

        return "公告类型 " + group.name + " · 共 " + group.items.Count + " 条";
    }

    private string BuildAnnouncementTypeBody(AnnouncementTypeGroup group)
    {
        if (group == null || group.items.Count == 0)
        {
            return "暂无公告内容";
        }

        StringBuilder builder = new StringBuilder();
        for (int index = 0; index < group.items.Count; index++)
        {
            AnnouncementItem item = group.items[index];
            if (item == null)
            {
                continue;
            }

            if (builder.Length > 0)
            {
                builder.Append("\n\n------------------------------\n\n");
            }

            if (!string.IsNullOrEmpty(item.title))
            {
                builder.Append(item.title);
            }

            if (!string.IsNullOrEmpty(item.publishDate))
            {
                builder.Append("\n").Append(item.publishDate);
            }

            if (!string.IsNullOrEmpty(item.body))
            {
                builder.Append("\n\n").Append(item.body);
            }
        }

        return builder.Length == 0 ? "暂无公告内容" : builder.ToString();
    }

    private T FindNamedComponent<T>(string objectName) where T : Component
    {
        T[] components = GetComponentsInChildren<T>(true);
        for (int index = 0; index < components.Length; index++)
        {
            T component = components[index];
            if (component != null && component.gameObject.name == objectName)
            {
                return component;
            }
        }

        return null;
    }

    private static void Bind(Button button, UnityAction action)
    {
        if (button == null)
        {
            return;
        }

        button.onClick.RemoveAllListeners();
        if (action != null)
        {
            button.onClick.AddListener(action);
        }
    }

    private static void SetText(TMP_Text label, string value)
    {
        if (label != null)
        {
            label.text = value ?? string.Empty;
        }
    }

#if UNITY_EDITOR
    public void EditorSetReferences(
        Image dimmer,
        Image paper,
        Image titleBanner,
        Image confirmBackground,
        TMP_Text title,
        TMP_Text version,
        TMP_Text publishDate,
        TMP_Text body,
        TMP_Text scrollHint,
        ScrollRect announcementScrollRect,
        RectTransform announcementContent,
        Button close,
        Button confirm)
    {
        dimmerImage = dimmer;
        paperImage = paper;
        titleBannerImage = titleBanner;
        confirmButtonImage = confirmBackground;
        titleText = title;
        versionText = version;
        publishDateText = publishDate;
        bodyText = body;
        scrollHintText = scrollHint;
        scrollRect = announcementScrollRect;
        contentRoot = announcementContent;
        closeButton = close;
        confirmButton = confirm;
    }
#endif
}
