using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using TMPro;
using LegacyText = UnityEngine.UI.Text;

[DisallowMultipleComponent]
public sealed class InventoryPanelView : MonoBehaviour
{
    public const int GridColumns = 5;
    public const int GridVisibleRows = 3;
    internal const float GridCellSize = 150f;
    internal static readonly Vector2 GridSpacing = new Vector2(20f, 24f);

    [SerializeField, HideInInspector] private int schemaVersion;

    [Serializable]
    public sealed class ResourceControl
    {
        public string Key;
        public string Label;
        public Image Icon;
        public TMP_Text ValueText;
        public Button AddButton;
    }

    [Serializable]
    public sealed class CategoryControl
    {
        public string Id;
        public Button Button;
        public Image Background;
        public TMP_Text Label;
        public GameObject SelectedMarker;
    }

    [Serializable]
    public sealed class SideActionControl
    {
        public string Id;
        public Button Button;
        public Image Background;
        public TMP_Text Label;
    }

    [Serializable]
    public sealed class IconControl
    {
        public string Key;
        public Sprite Icon;
    }

    [Header("Panel Components")]
    [SerializeField] private RectTransform panelRect;
    [SerializeField] private Button backButton;
    [SerializeField] private Button closeButton;
    [SerializeField] private Button expandButton;
    [SerializeField] private Button organizeButton;
    [SerializeField] private TMP_Text titleText;
    [SerializeField] private TMP_Text subtitleText;
    [SerializeField] private TMP_Text sidebarHintText;
    [SerializeField] private TMP_Text gridTitleText;
    [SerializeField] private TMP_Text emptyText;
    [SerializeField] private TMP_Text capacityText;
    [SerializeField] private TMP_Text visibleCountText;
    [SerializeField] private TMP_Text statusText;

    [Header("Reusable Controls")]
    [SerializeField] private ResourceControl[] resources = new ResourceControl[0];
    [SerializeField] private CategoryControl[] categories = new CategoryControl[0];
    [SerializeField] private GameObject categoryRoot;
    [SerializeField] private IconControl[] icons = new IconControl[0];
    [SerializeField] private InventorySlotView[] slots = new InventorySlotView[0];
    [SerializeField] private SideActionControl[] sideActions = new SideActionControl[0];

    private InventorySlotView slotTemplate;
    private RectTransform slotContent;
    private GridLayoutGroup slotGrid;
    private ScrollRect slotScroll;
    private ScrollRect detailDescriptionScroll;
    private readonly List<InventorySlotView> runtimeSlots = new List<InventorySlotView>();

    [Header("Item Quality Backgrounds")]
    [Tooltip("COMMON / 普通：白色品质框")]
    [SerializeField] private Sprite _commonBackground;
    [Tooltip("FINE / 优秀：绿色品质框")]
    [SerializeField] private Sprite _fineBackground;
    [Tooltip("EXCELLENT / 稀有：蓝色品质框")]
    [SerializeField] private Sprite _excellentBackground;
    [Tooltip("EPIC / 史诗：紫色品质框")]
    [SerializeField] private Sprite _epicBackground;
    [Tooltip("LEGENDARY / 传说：金色品质框")]
    [SerializeField] private Sprite _legendaryBackground;

    private readonly HashSet<string> _qualityWarnings = new HashSet<string>();

    [Header("Item Action Menu")]
    [SerializeField] private RectTransform contextMenu;
    [SerializeField] private TMP_Text contextNameText;
    [SerializeField] private TMP_Text contextTypeText;
    [SerializeField] private TMP_Text contextHintText;
    [SerializeField] private TMP_Text contextPrimaryLabel;
    [SerializeField] private Button contextPrimaryButton;
    [SerializeField] private Button contextSellButton;
    [SerializeField] private Button contextDismissButton;

    [Header("Resource Detail")]
    [SerializeField] private RectTransform detailRoot;
    [SerializeField] private TMP_Text detailNameText;
    [SerializeField] private TMP_Text detailTypeText;
    [SerializeField] private TMP_Text detailQuantityText;
    [SerializeField] private TMP_Text detailDescriptionText;
    [SerializeField] private TMP_FontAsset fontAsset;

    [Header("Editable Copy")]
    [SerializeField] private string inventoryTitle = "仓库";
    [SerializeField] private string inventorySubtitle = "领地物资与道具管理";
    [SerializeField] private string inventoryGridTitle = "物品栏";
    [SerializeField] private string localInventoryHint = "任务奖励物品\n点击物品查看详情";
    [SerializeField] private string serverInventoryHint = "领地物资\n选择物品查看详情或出售";
    [SerializeField] private string emptyCategoryText = "暂无物品，请获取";
    [SerializeField] private string capacityFormat = "背包空间：{0:00}/{1}";
    [SerializeField] private string visibleCountFormat = "当前物品 {0} 件  已开放 {1} 格";

    [Header("Category Style")]
    [SerializeField] private Color categoryNormalColor = new Color(0.91f, 0.67f, 0.29f, 1f);
    [SerializeField] private Color categorySelectedColor = new Color(0.92f, 0.46f, 0.16f, 1f);
    [SerializeField] private Color categoryNormalTextColor = new Color(0.44f, 0.21f, 0.07f, 1f);
    [SerializeField] private Color categorySelectedTextColor = Color.white;

    public int SlotCount => slots == null ? 0 : slots.Length;
    internal float GridScrollOffset => slotContent != null ? slotContent.anchoredPosition.y : 0f;
    public int SchemaVersion => schemaVersion;
    internal RectTransform PanelRect => panelRect;

    private void Awake()
    {
        RemoveInventoryFooter();
        RemoveInventoryResourceBadges();
        if (fontAsset == null)
        {
            fontAsset = RuntimeFontAssetProvider.Resolve();
        }
        UpgradeLegacyTextComponents();
        ResolveReferences();
        SetCategoriesVisible(false);
        EnsureResourceDetailPanel();
    }

    private void ApplyApprovedGridFrame()
    {
        GameObject frameObject = FindObject("InventoryGridFrame");
        Image frame = frameObject != null ? frameObject.GetComponent<Image>() : null;
        Sprite sprite = GameContent.Load<Sprite>("UI/ApprovedUi/Panels/InventoryFrame");
        if (frame == null || sprite == null) return;
        frame.sprite = sprite;
        frame.overrideSprite = null;
        frame.type = Image.Type.Simple;
        frame.preserveAspect = false;
        frame.color = Color.white;
    }

    private void RemoveInventoryResourceBadges()
    {
        resources = new ResourceControl[0];
        string[] names =
        {
            "InventoryResourceBadge_Gold",
            "InventoryResourceBadge_Diamond",
            "InventoryResourceShadow_Gold",
            "InventoryResourceShadow_Diamond"
        };

        Transform[] children = GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < children.Length; i++)
        {
            Transform child = children[i];
            if (child == transform || child == null)
            {
                continue;
            }

            for (int nameIndex = 0; nameIndex < names.Length; nameIndex++)
            {
                if (child.name == names[nameIndex])
                {
                    Destroy(child.gameObject);
                    break;
                }
            }
        }
    }

    private void RemoveInventoryFooter()
    {
        Transform footer = transform.Find("InventoryFooter");
        if (footer == null)
        {
            return;
        }

        Transform organizeButton = footer.Find("InventoryOrganizeButton");
        if (organizeButton != null)
        {
            organizeButton.SetParent(transform, false);
        }

        Destroy(footer.gameObject);
    }

    public InventorySlotView GetSlot(int index)
    {
        return slots != null && index >= 0 && index < slots.Length ? slots[index] : null;
    }

    public static int GetRequiredSlotCount(int itemCount)
    {
        int rows = Mathf.Max(GridVisibleRows, Mathf.CeilToInt(Mathf.Max(0, itemCount) / (float)GridColumns));
        return rows * GridColumns;
    }

    public int PrepareSlotGrid(int itemCount, float? restoredScrollOffset = null)
    {
        if (slotTemplate == null && !InitializeSlotGrid()) return 0;

        int requiredCount = GetRequiredSlotCount(itemCount);
        while (runtimeSlots.Count < requiredCount)
        {
            InventorySlotView slot = Instantiate(slotTemplate, slotContent, false);
            slot.name = "InventoryRuntimeSlot_" + runtimeSlots.Count.ToString("00");
            slot.ApplyGridLayout();
            slot.ShowEmpty();
            runtimeSlots.Add(slot);
        }
        slots = runtimeSlots.ToArray();
        for (int slotIndex = 0; slotIndex < slots.Length; slotIndex++)
        {
            slots[slotIndex].gameObject.SetActive(slotIndex < requiredCount);
        }

        float rowStride = slotGrid.cellSize.y + slotGrid.spacing.y;
        float viewportHeight = slotGrid.padding.vertical + GridVisibleRows * rowStride - slotGrid.spacing.y;
        float contentHeight = slotGrid.padding.vertical + (requiredCount / GridColumns) * rowStride - slotGrid.spacing.y;
        float scrollOffset = restoredScrollOffset ?? GridScrollOffset;
        slotScroll.viewport.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, viewportHeight);
        slotContent.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, contentHeight);
        LayoutRebuilder.ForceRebuildLayoutImmediate(slotContent);

        bool canScroll = itemCount > GridColumns * GridVisibleRows;
        slotScroll.StopMovement();
        slotScroll.horizontal = false;
        slotScroll.vertical = canScroll;
        slotScroll.enabled = canScroll;
        slotContent.anchoredPosition = new Vector2(0f,
            canScroll ? Mathf.Clamp(scrollOffset, 0f, contentHeight - viewportHeight) : 0f);
        return requiredCount;
    }

    private bool InitializeSlotGrid()
    {
        GameObject parentObject = FindObject("ItemParent");
        slotContent = parentObject != null ? parentObject.transform as RectTransform : null;
        Transform templateTransform = slotContent != null ? slotContent.Find("InventorySlot_02") : null;
        InventorySlotView template = templateTransform != null ? templateTransform.GetComponent<InventorySlotView>() : null;
        RectTransform contentParent = slotContent != null ? slotContent.parent as RectTransform : null;
        if (template == null || contentParent == null)
        {
            Debug.LogWarning("Inventory requires ItemParent/InventorySlot_02 to create its item grid.", this);
            return false;
        }

        slotGrid = slotContent.GetComponent<GridLayoutGroup>();
        if (slotGrid == null)
        {
            slotGrid = slotContent.gameObject.AddComponent<GridLayoutGroup>();
        }
        slotGrid.cellSize = Vector2.one * GridCellSize;
        slotGrid.spacing = GridSpacing;
        slotGrid.childAlignment = TextAnchor.UpperCenter;
        slotGrid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
        slotGrid.constraintCount = GridColumns;
        slotGrid.startCorner = GridLayoutGroup.Corner.UpperLeft;
        slotGrid.startAxis = GridLayoutGroup.Axis.Horizontal;
        ContentSizeFitter fitter = slotContent.GetComponent<ContentSizeFitter>();
        if (fitter != null) fitter.enabled = false;

        Vector3 topLeft = contentParent.InverseTransformPoint(
            slotContent.TransformPoint(new Vector3(slotContent.rect.xMin, slotContent.rect.yMax, 0f)));
        GameObject viewportObject = new GameObject("InventoryItemsViewport", typeof(RectTransform),
            typeof(CanvasRenderer), typeof(Image), typeof(RectMask2D), typeof(ScrollRect));
        viewportObject.layer = parentObject.layer;
        RectTransform viewport = viewportObject.GetComponent<RectTransform>();
        viewport.SetParent(contentParent, false);
        viewport.SetSiblingIndex(slotContent.GetSiblingIndex());
        viewport.anchorMin = new Vector2(0f, 1f);
        viewport.anchorMax = new Vector2(1f, 1f);
        viewport.pivot = new Vector2(0.5f, 1f);
        viewport.anchoredPosition = new Vector2(0f, topLeft.y - contentParent.rect.yMax);
        viewport.sizeDelta = new Vector2(0f, slotContent.rect.height);
        Image hitArea = viewportObject.GetComponent<Image>();
        hitArea.color = Color.clear;
        hitArea.raycastTarget = true;

        slotContent.SetParent(viewport, false);
        slotContent.anchorMin = new Vector2(0f, 1f);
        slotContent.anchorMax = new Vector2(1f, 1f);
        slotContent.pivot = new Vector2(0f, 1f);
        slotContent.anchoredPosition = Vector2.zero;
        slotContent.sizeDelta = new Vector2(0f, viewport.rect.height);
        slotScroll = viewportObject.GetComponent<ScrollRect>();
        slotScroll.viewport = viewport;
        slotScroll.content = slotContent;
        slotScroll.horizontal = false;
        slotScroll.movementType = ScrollRect.MovementType.Clamped;
        slotScroll.scrollSensitivity = Mathf.Max(1f, slotGrid.cellSize.y + slotGrid.spacing.y);

        for (int childIndex = 0; childIndex < slotContent.childCount; childIndex++)
        {
            Transform child = slotContent.GetChild(childIndex);
            const string prefix = "InventorySlot_";
            if (child.name.StartsWith(prefix, StringComparison.Ordinal)
                && int.TryParse(child.name.Substring(prefix.Length), out int slotNumber))
            {
                child.gameObject.SetActive(false);
            }
        }
        slotTemplate = template;
        return true;
    }

    /// <summary>
    /// Resolves the server quality code to an Inspector-assigned slot background.
    /// Missing or unknown quality uses the common style without changing item data.
    /// </summary>
    public Sprite ResolveQualityBackground(string quality)
    {
        string qualityCode = (quality ?? string.Empty).Trim().ToUpperInvariant();
        Sprite background;
        switch (qualityCode)
        {
            case "COMMON": background = _commonBackground; break;
            case "FINE": background = _fineBackground; break;
            case "EXCELLENT": background = _excellentBackground; break;
            case "EPIC": background = _epicBackground; break;
            case "LEGENDARY": background = _legendaryBackground; break;
            default:
                if (_qualityWarnings.Add("quality:" + qualityCode))
                {
                    Debug.LogWarning("Inventory quality is missing or unknown: '" + quality
                        + "'. Using the COMMON background; check the server item configuration.", this);
                }
                background = _commonBackground;
                break;
        }

        if (background == null)
        {
            if (_qualityWarnings.Add("sprite:" + qualityCode))
            {
                Debug.LogWarning("Inventory quality background is not assigned for '" + quality
                    + "'. Check Item Quality Backgrounds on InventoryPanelView.", this);
            }
            return _commonBackground;
        }

        return background;
    }

    public void SetSlotVisible(int index, bool visible)
    {
        InventorySlotView slot = GetSlot(index);
        if (slot != null)
        {
            slot.gameObject.SetActive(visible);
        }
    }

    public void ApplySlotImages(Sprite normalSprite, Sprite selectedSprite)
    {
        if (slots == null)
        {
            return;
        }

        for (int i = 0; i < slots.Length; i++)
        {
            if (slots[i] != null)
            {
                slots[i].SetSlotImages(normalSprite, selectedSprite);
            }
        }
    }

    public void SetMode(bool serverBacked)
    {
        ResolveReferences();
        SetText(titleText, inventoryTitle);
        SetText(subtitleText, inventorySubtitle);
        SetText(gridTitleText, inventoryGridTitle);
        string hint = serverBacked ? serverInventoryHint : localInventoryHint;
        string defaultHint = serverBacked ? "领地物资\n选择物品查看详情或出售" : "任务奖励物品\n点击物品查看详情";
        if (string.IsNullOrWhiteSpace(hint) || hint.Contains("服务器") || hint.Contains("本地")) hint = defaultHint;
        SetText(sidebarHintText, FrontendTextLocalization.NormalizePlayerMessage(hint, defaultHint));
        SetText(emptyText, emptyCategoryText);
        SetCategoriesVisible(false);
    }

    public void SetSidebarHint(string value)
    {
        SetText(sidebarHintText, string.IsNullOrWhiteSpace(value) ? string.Empty : FrontendTextLocalization.NormalizePlayerMessage(value));
    }

    public void SetResourceValue(string key, int value)
    {
        if (resources == null)
        {
            return;
        }

        for (int i = 0; i < resources.Length; i++)
        {
            ResourceControl resource = resources[i];
            if (resource != null && NormalizeKey(resource.Key) == NormalizeKey(key))
            {
                SetText(resource.ValueText, $"{resource.Label}  {Mathf.Max(0, value)}");
                if (string.Equals(NormalizeKey(key), "gold", StringComparison.OrdinalIgnoreCase))
                {
                    SetActive(resource.AddButton, false);
                }
                return;
            }
        }
    }

    public void SetResourceIcon(string key, Sprite sprite)
    {
        if (resources == null)
        {
            return;
        }

        string normalizedKey = NormalizeKey(key);
        if (normalizedKey == "crystal")
        {
            normalizedKey = "diamond";
        }

        for (int i = 0; i < resources.Length; i++)
        {
            ResourceControl resource = resources[i];
            if (resource == null || NormalizeKey(resource.Key) != normalizedKey)
            {
                continue;
            }

            if (resource.Icon != null)
            {
                resource.Icon.sprite = sprite;
                resource.Icon.enabled = sprite != null;
                resource.Icon.preserveAspect = true;
            }
        }
    }

    public Sprite ResolveIcon(string itemKey, string itemName, string iconKey, string quality = null, string itemType = null)
    {
        Sprite fragment = RoleFragmentArt.Resolve(itemKey,itemName,iconKey,quality,itemType);
        if (fragment != null) return fragment;
        if (icons == null) return null;

        string[] candidates = { iconKey, itemKey, itemName };
        foreach (string value in candidates)
        {
            for (int matchPass = 0; matchPass < 2; matchPass++)
            {
                string candidate = matchPass == 0 ? NormalizeIconLookupKey(value) : NormalizeIconKey(value);
                if (string.IsNullOrEmpty(candidate)) continue;

                foreach (IconControl icon in icons)
                {
                    if (icon != null && icon.Icon != null && NormalizeIconLookupKey(icon.Key) == candidate)
                    {
                        return icon.Icon;
                    }
                }
            }
        }

        return null;
    }

    private static string NormalizeIconKey(string value)
    {
        string normalized = NormalizeIconLookupKey(value);
        switch (normalized)
        {
            case "金币": return "gold";
            case "crystal":
            case "bluecrystal":
            case "钻石":
            case "万能彩墨": return "diamond";
            case "木材": return "wood";
            case "woodplank":
            case "woodboard":
            case "木板": return "plank";
            case "石材": return "stone";
            case "iron":
            case "ironore":
            case "矿石":
            case "铁矿": return "ore";
            case "小麦": return "wheat";
            case "鱼": return "fish";
            case "cookedfish":
            case "roastfish":
            case "roastedfish":
            case "烤鱼": return "grilledfish";
            case "肉": return "meat";
            case "cookedmeat":
            case "roastmeat":
            case "roastedmeat":
            case "烤肉": return "grilledmeat";
            case "food":
            case "面包":
            case "食物": return "bread";
            case "金属": return "metal";
            case "体力": return "stamina";
            case "purification":
            case "净化剂": return "purificationagent";
            case "宝箱":
            case "宝箱（未打开）": return "chest";
            case "lotteryticket":
            case "抽奖券": return "carddrawticket";
            default: return normalized;
        }
    }

    private static string NormalizeIconLookupKey(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return string.Empty;
        string fileName = System.IO.Path.GetFileNameWithoutExtension(value.Trim().Replace('\\', '/'));
        return NormalizeKey(fileName);
    }

    public void SetCounts(int ownedCount, int visibleCount, int capacity, int unlockedSlots)
    {
        SetText(capacityText, string.Format(capacityFormat, ownedCount, capacity));
        SetText(visibleCountText, string.Format(visibleCountFormat, visibleCount, unlockedSlots));
    }

    public void SetStatus(string message)
    {
        SetText(statusText, string.IsNullOrWhiteSpace(message) ? string.Empty : FrontendTextLocalization.NormalizePlayerMessage(message));
    }

    public void SetEmptyVisible(bool visible)
    {
        SetActive(emptyText, visible);
    }

    public void ShowResourceDetail(
        string itemName,
        string itemType,
        int quantity,
        string description)
    {
        EnsureResourceDetailPanel();
        SetActive(detailRoot, true);

        SetText(detailNameText, string.IsNullOrEmpty(itemName) ? "资源详情" : itemName);
        SetText(detailTypeText, string.IsNullOrEmpty(itemType) ? "物品" : itemType);
        SetText(detailQuantityText, $"数量  {Mathf.Max(0, quantity)}");
        description = FrontendTextLocalization.RemoveSyncNotices(description);
        SetText(detailDescriptionText, string.IsNullOrEmpty(description) ? "暂无物品说明" : description);
        if (detailDescriptionScroll != null)
        {
            Canvas.ForceUpdateCanvases();
            detailDescriptionScroll.StopMovement();
            detailDescriptionScroll.verticalNormalizedPosition = 1f;
            if (detailDescriptionScroll.content != null)
            {
                detailDescriptionScroll.content.anchoredPosition = new Vector2(detailDescriptionScroll.content.anchoredPosition.x, 0f);
            }
            Transform hint = detailRoot.Find("InventoryDetailScrollHint");
            if (hint != null) hint.gameObject.SetActive(detailDescriptionScroll.content.rect.height > detailDescriptionScroll.viewport.rect.height + 1f);
        }
    }

    public void HideResourceDetail()
    {
        SetActive(detailRoot, false);
    }

    public void SetCategoriesVisible(bool visible)
    {
        if (categoryRoot != null)
        {
            categoryRoot.SetActive(visible);
        }
    }

    public void BindChromeActions(
        UnityAction closeAction,
        UnityAction expandAction,
        UnityAction organizeAction,
        UnityAction rechargeAction)
    {
        Bind(backButton, closeAction);
        Bind(closeButton, closeAction);
        Bind(expandButton, expandAction);
        Bind(organizeButton, organizeAction);

        if (resources == null)
        {
            return;
        }

        for (int i = 0; i < resources.Length; i++)
        {
            if (resources[i] != null)
            {
                Bind(resources[i].AddButton, rechargeAction);
            }
        }
    }

    public void BindCategoryActions(string selectedCategory, Action<string> onSelected)
    {
        if (categories == null)
        {
            return;
        }

        for (int i = 0; i < categories.Length; i++)
        {
            CategoryControl control = categories[i];
            if (control == null)
            {
                continue;
            }

            bool selected = control.Id == selectedCategory;
            if (control.Background != null)
            {
                control.Background.color = selected ? categorySelectedColor : categoryNormalColor;
            }

            if (control.Label != null)
            {
                control.Label.color = selected ? categorySelectedTextColor : categoryNormalTextColor;
            }

            SetActive(control.SelectedMarker, selected);
            if (control.Button != null)
            {
                control.Button.onClick.RemoveAllListeners();
                string categoryId = control.Id;
                if (onSelected != null)
                {
                    control.Button.onClick.AddListener(() => onSelected(categoryId));
                }
            }
        }
    }

    public void ApplyShopLayout(RectTransform shopPanel, Button firstCategory, Button secondCategory)
    {
        if (panelRect == null || panelRect.rect.width <= 0f || panelRect.rect.height <= 0f) return;

        Rect shopBounds = HomePageBookLayout.BoundsInViewport(shopPanel, (RectTransform)shopPanel.parent);
        Rect shopRoot = ((RectTransform)shopPanel.parent).rect;
        var scale = new Vector2(shopBounds.width / panelRect.rect.width, shopBounds.height / panelRect.rect.height);
        Vector2 topLeft = new Vector2(0f, 1f);
        panelRect.anchorMin = panelRect.anchorMax = panelRect.pivot = topLeft;
        panelRect.anchoredPosition = new Vector2(shopBounds.xMin - shopRoot.xMin, shopBounds.yMax - shopRoot.yMax);
        panelRect.localScale = new Vector3(scale.x, scale.y, 1f);

        if (sideActions == null) return;
        foreach (SideActionControl action in sideActions)
        {
            if (action?.Button == null || action.Button.transform.parent != panelRect) continue;
            bool selected = action.Id == "warehouse";
            Button source = selected ? firstCategory : secondCategory;
            if (source == null) continue;

            Rect categoryBounds = HomePageBookLayout.BoundsInViewport((RectTransform)source.transform, shopPanel);
            var buttonRect = (RectTransform)action.Button.transform;
            buttonRect.anchorMin = buttonRect.anchorMax = buttonRect.pivot = topLeft;
            buttonRect.anchoredPosition = new Vector2(buttonRect.anchoredPosition.x, (categoryBounds.yMax - shopPanel.rect.yMax) / scale.y);
            buttonRect.sizeDelta = categoryBounds.size;
            buttonRect.localScale = new Vector3(1f / scale.x, 1f / scale.y, 1f);

            if (action.Background != null && source.targetGraphic is Image categoryImage)
            {
                SpriteState sprites = source.spriteState;
                action.Background.sprite = (selected ? sprites.selectedSprite : sprites.disabledSprite) ?? categoryImage.sprite;
                action.Background.color = categoryImage.color;
                action.Background.type = categoryImage.type;
                action.Background.preserveAspect = categoryImage.preserveAspect;
                action.Button.colors = source.colors;
                action.Button.spriteState = sprites;
                action.Button.transition = source.transition;
            }

            Transform icon = buttonRect.Find("Icon");
            if (icon != null) icon.gameObject.SetActive(false);
            TMP_Text categoryLabel = source.GetComponentInChildren<TMP_Text>(true);
            if (action.Label == null || categoryLabel == null) continue;

            TMP_Text label = action.Label;
            label.font = categoryLabel.font;
            label.fontSharedMaterial = categoryLabel.fontSharedMaterial;
            label.fontStyle = categoryLabel.fontStyle;
            label.fontSize = categoryLabel.fontSize;
            label.enableAutoSizing = categoryLabel.enableAutoSizing;
            label.color = categoryLabel.color;
            label.alignment = categoryLabel.alignment;
            label.margin = categoryLabel.margin;
            RectTransform labelRect = label.rectTransform;
            RectTransform sourceRect = categoryLabel.rectTransform;
            labelRect.anchorMin = sourceRect.anchorMin;
            labelRect.anchorMax = sourceRect.anchorMax;
            labelRect.pivot = sourceRect.pivot;
            labelRect.sizeDelta = sourceRect.sizeDelta;
            labelRect.anchoredPosition = sourceRect.anchoredPosition;
        }
    }

    public void BindSideActions(
        UnityAction warehouseAction,
        UnityAction storeAction)
    {
        if (sideActions == null)
        {
            return;
        }

        for (int i = 0; i < sideActions.Length; i++)
        {
            SideActionControl control = sideActions[i];
            if (control == null)
            {
                continue;
            }

            UnityAction action = control.Id == "warehouse" ? warehouseAction : storeAction;
            Bind(control.Button, action);
        }
    }

    public void ShowContextMenu(
        Vector2 anchoredPosition,
        string itemName,
        string itemType,
        string primaryLabel,
        string hint,
        UnityAction primaryAction,
        UnityAction sellAction,
        UnityAction dismissAction)
    {
        // The former context menu is intentionally no longer shown. Keep this
        // method as a compatibility bridge for existing inventory callers and
        // bind only the sale action that now lives under the resource detail.
        Bind(contextSellButton, sellAction);
        SetActive(contextSellButton, true);
    }

    public void BindSellAction(UnityAction sellAction)
    {
        Bind(contextSellButton, sellAction);
        SetActive(contextSellButton, sellAction != null);
    }

    public void HideContextMenu()
    {
        if (contextMenu != null)
        {
            contextMenu.gameObject.SetActive(false);
        }

        Bind(contextSellButton, null);
        SetActive(contextSellButton, false);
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
            label.text = value;
        }
    }

    private static void SetActive(Component component, bool active)
    {
        if (component != null)
        {
            component.gameObject.SetActive(active);
        }
    }

    private static void SetActive(GameObject target, bool active)
    {
        if (target != null)
        {
            target.SetActive(active);
        }
    }

#if UNITY_EDITOR
    /// <summary>Assigns serialized quality sprites when creating an inventory prefab.</summary>
    public void EditorSetQualityBackgrounds(Sprite common, Sprite fine, Sprite excellent, Sprite epic, Sprite legendary)
    {
        _commonBackground = common;
        _fineBackground = fine;
        _excellentBackground = excellent;
        _epicBackground = epic;
        _legendaryBackground = legendary;
    }

    public void EditorSetReferences(
        RectTransform panel,
        Button back,
        Button close,
        Button expand,
        Button organize,
        TMP_Text title,
        TMP_Text subtitle,
        TMP_Text sidebarHint,
        TMP_Text gridTitle,
        TMP_Text empty,
        TMP_Text capacity,
        TMP_Text visibleCount,
        TMP_Text status,
        ResourceControl[] resourceControls,
        CategoryControl[] categoryControls,
        InventorySlotView[] inventorySlots,
        SideActionControl[] actions,
        RectTransform itemContextMenu,
        TMP_Text contextName,
        TMP_Text contextType,
        TMP_Text contextHint,
        TMP_Text primaryLabel,
        Button primaryButton,
        Button sellButton,
        Button dismissButton,
        GameObject categoriesRoot,
        IconControl[] iconControls,
        RectTransform resourceDetailRoot,
        TMP_Text resourceDetailName,
        TMP_Text resourceDetailType,
        TMP_Text resourceDetailQuantity,
        TMP_Text resourceDetailDescription,
        TMP_FontAsset panelFont)
    {
        panelRect = panel;
        backButton = back;
        closeButton = close;
        expandButton = expand;
        organizeButton = organize;
        titleText = title;
        subtitleText = subtitle;
        sidebarHintText = sidebarHint;
        gridTitleText = gridTitle;
        emptyText = empty;
        capacityText = capacity;
        visibleCountText = visibleCount;
        statusText = status;
        resources = resourceControls;
        categories = categoryControls;
        categoryRoot = categoriesRoot;
        icons = iconControls;
        slots = inventorySlots;
        sideActions = actions;
        contextMenu = itemContextMenu;
        contextNameText = contextName;
        contextTypeText = contextType;
        contextHintText = contextHint;
        contextPrimaryLabel = primaryLabel;
        contextPrimaryButton = primaryButton;
        contextSellButton = sellButton;
        contextDismissButton = dismissButton;
        detailRoot = resourceDetailRoot;
        detailNameText = resourceDetailName;
        detailTypeText = resourceDetailType;
        detailQuantityText = resourceDetailQuantity;
        detailDescriptionText = resourceDetailDescription;
        fontAsset = panelFont;
    }

    public void EditorSetSchemaVersion(int version)
    {
        schemaVersion = version;
    }
#endif

    private void UpgradeLegacyTextComponents()
    {
        LegacyText[] legacyTexts = GetComponentsInChildren<LegacyText>(true);
        for (int i = 0; i < legacyTexts.Length; i++)
        {
            LegacyText legacy = legacyTexts[i];
            if (legacy == null || legacy.GetComponent<TMP_Text>() != null)
            {
                continue;
            }

            TextMeshProUGUI replacement = legacy.gameObject.AddComponent<TextMeshProUGUI>();
            replacement.text = legacy.text;
            replacement.fontSize = legacy.fontSize;
            replacement.color = legacy.color;
            replacement.raycastTarget = legacy.raycastTarget;
            replacement.alignment = ConvertAlignment(legacy.alignment);
            replacement.font = fontAsset;
            legacy.enabled = false;
        }
    }

    private void ResolveReferences()
    {
        if (categoryRoot == null)
        {
            categoryRoot = FindObject("InventorySidebar");
        }

        titleText = ResolveText(titleText, "InventoryTitle");
        subtitleText = ResolveText(subtitleText, "InventorySubtitle");
        sidebarHintText = ResolveText(sidebarHintText, "InventorySidebarHint");
        gridTitleText = ResolveText(gridTitleText, "InventoryGridTitle");
        emptyText = ResolveText(emptyText, "InventoryEmptyText");
        capacityText = ResolveText(capacityText, "InventoryCapacity");
        visibleCountText = ResolveText(visibleCountText, "InventoryVisibleCount");
        statusText = ResolveText(statusText, "InventoryStatus");
        contextNameText = ResolveText(contextNameText, "Name");
        contextTypeText = ResolveText(contextTypeText, "Type");
        contextHintText = ResolveText(contextHintText, "Hint");
        contextPrimaryLabel = ResolveText(contextPrimaryLabel, "Label");
        ApplyApprovedGridFrame();
    }

    private TMP_Text ResolveText(TMP_Text current, string objectName)
    {
        return current != null ? current : FindText(objectName);
    }

    private TMP_Text FindText(string objectName)
    {
        Transform[] children = GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < children.Length; i++)
        {
            if (children[i].name != objectName)
            {
                continue;
            }

            TMP_Text text = children[i].GetComponent<TMP_Text>();
            if (text != null)
            {
                return text;
            }
        }

        return null;
    }

    private GameObject FindObject(string objectName)
    {
        Transform[] children = GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < children.Length; i++)
        {
            if (children[i].name == objectName)
            {
                return children[i].gameObject;
            }
        }

        return null;
    }

    private void EnsureResourceDetailPanel()
    {
        const float detailWidth = 330f;
        if (detailRoot == null)
        {
            GameObject root = new GameObject("InventoryResourceDetail", typeof(RectTransform), typeof(Image));
            root.transform.SetParent(transform, false);
            detailRoot = root.GetComponent<RectTransform>();
            detailRoot.anchorMin = new Vector2(0f, 1f);
            detailRoot.anchorMax = new Vector2(0f, 1f);
            detailRoot.pivot = new Vector2(0f, 1f);
            detailRoot.anchoredPosition = new Vector2(1340f, -108f);
            detailRoot.sizeDelta = new Vector2(detailWidth, 672f);
            root.GetComponent<Image>().color = new Color(0.30f, 0.15f, 0.05f, 0.96f);
        }

        float widthChange = detailWidth - detailRoot.rect.width;
        if (Mathf.Abs(widthChange) > 0.01f)
        {
            detailRoot.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, detailWidth);
            detailRoot.anchoredPosition += Vector2.right * widthChange * detailRoot.pivot.x;
        }

        detailNameText = EnsureDetailText(detailNameText, "InventoryDetailName", "资源详情", 30, TextAlignmentOptions.Left);
        detailTypeText = EnsureDetailText(detailTypeText, "InventoryDetailType", "物品", 23, TextAlignmentOptions.Left);
        detailQuantityText = EnsureDetailText(detailQuantityText, "InventoryDetailQuantity", "数量  0", 24, TextAlignmentOptions.Left);
        detailDescriptionText = EnsureDetailText(detailDescriptionText, "InventoryDetailDescription", "点击物品查看详情", 22, TextAlignmentOptions.TopLeft);
        ConfigureDetailHeading(detailNameText, 21f, 30f);
        detailNameText.enableWordWrapping = true;
        detailNameText.maxVisibleLines = 2;
        ConfigureDetailHeading(detailTypeText, 17f, 23f);
        ConfigureDetailHeading(detailQuantityText, 18f, 24f);
        EnsureDetailDescriptionScroll();
        SetDetailTextRegion(detailNameText.rectTransform, 24f, 24f, 20f, 54f);
        SetDetailTextRegion(detailTypeText.rectTransform, 24f, 24f, 106f, 42f);
        SetDetailTextRegion(detailQuantityText.rectTransform, 24f, 24f, 174f, 44f);
        if (detailDescriptionScroll != null)
        {
            RectTransform viewport = detailDescriptionScroll.viewport;
            viewport.anchorMin = Vector2.zero;
            viewport.anchorMax = Vector2.one;
            viewport.offsetMin = new Vector2(24f, 136f);
            viewport.offsetMax = new Vector2(-24f, -254f);
        }
        TMP_Text scrollHint = detailRoot.Find("InventoryDetailScrollHint")?.GetComponent<TMP_Text>();
        scrollHint = EnsureDetailText(scrollHint, "InventoryDetailScrollHint", "上下滑动查看说明", 18f, TextAlignmentOptions.Center);
        scrollHint.color = new Color(0.44f, 0.34f, 0.25f, 1f);
        scrollHint.enableWordWrapping = false;
        scrollHint.rectTransform.anchorMin = new Vector2(0f, 0f);
        scrollHint.rectTransform.anchorMax = new Vector2(1f, 0f);
        scrollHint.rectTransform.pivot = new Vector2(0.5f, 0f);
        scrollHint.rectTransform.offsetMin = new Vector2(24f, 101f);
        scrollHint.rectTransform.offsetMax = new Vector2(-24f, 129f);
        const float buttonWidth = 116f;
        const float buttonGap = 18f;
        float offset = (buttonWidth + buttonGap) * 0.5f;
        ConfigureDetailAction(contextSellButton, organizeButton != null ? -offset : 0f, buttonWidth);
        ConfigureDetailAction(organizeButton, contextSellButton != null ? offset : 0f, buttonWidth);
    }

    private void ConfigureDetailAction(Button button, float x, float width)
    {
        if (button == null) return;

        var rect = (RectTransform)button.transform;
        if (rect.parent != detailRoot)
            rect.SetParent(detailRoot, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0f);
        rect.anchoredPosition = new Vector2(x, 27f);
        rect.sizeDelta = new Vector2(width, 58f);
        GetComponentInParent<HomePageScenePanel>()?.RememberControlPosition(rect);

        LoginCanvasStyle.ApplyDialogButton(button, true);
        TMP_Text label = button.GetComponentInChildren<TMP_Text>(true);
        if (label == null) return;

        ConfigureDetailHeading(label, 17f, 20f);
        label.alignment = TextAlignmentOptions.Center;
        label.rectTransform.anchorMin = Vector2.zero;
        label.rectTransform.anchorMax = Vector2.one;
        label.rectTransform.pivot = new Vector2(0.5f, 0.5f);
        label.rectTransform.offsetMin = new Vector2(0f, 8f);
        label.rectTransform.offsetMax = Vector2.zero;
    }

    private static void SetDetailTextRegion(RectTransform rect, float left, float right, float top, float height)
    {
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = Vector2.one;
        rect.pivot = new Vector2(0.5f, 1f);
        rect.offsetMin = new Vector2(left, -top - height);
        rect.offsetMax = new Vector2(-right, -top);
    }

    private static void ConfigureDetailHeading(TMP_Text text, float minimum, float maximum)
    {
        if (text == null) return;
        text.fontSize = maximum;
        text.enableAutoSizing = true;
        text.fontSizeMin = minimum;
        text.fontSizeMax = maximum;
        text.enableWordWrapping = false;
        text.overflowMode = TextOverflowModes.Ellipsis;
        text.raycastTarget = false;
    }

    private void EnsureDetailDescriptionScroll()
    {
        if (detailDescriptionText == null || detailDescriptionScroll != null) return;
        RectTransform content = detailDescriptionText.rectTransform;
        GameObject viewportObject = new GameObject("InventoryDetailDescriptionViewport", typeof(RectTransform), typeof(Image), typeof(RectMask2D), typeof(ScrollRect));
        RectTransform viewport = viewportObject.GetComponent<RectTransform>();
        viewport.SetParent(content.parent, false);
        viewport.SetSiblingIndex(content.GetSiblingIndex());
        viewport.anchorMin = content.anchorMin;
        viewport.anchorMax = content.anchorMax;
        viewport.pivot = content.pivot;
        viewport.anchoredPosition = content.anchoredPosition;
        viewport.sizeDelta = content.sizeDelta;
        viewport.localScale = content.localScale;
        viewport.localRotation = content.localRotation;
        viewportObject.GetComponent<Image>().color = Color.clear;
        content.SetParent(viewport, false);
        content.anchorMin = new Vector2(0f, 1f);
        content.anchorMax = Vector2.one;
        content.pivot = new Vector2(0.5f, 1f);
        content.anchoredPosition = Vector2.zero;
        content.sizeDelta = Vector2.zero;
        content.localScale = Vector3.one;
        content.localRotation = Quaternion.identity;
        detailDescriptionText.enableAutoSizing = false;
        detailDescriptionText.fontSize = 22f;
        detailDescriptionText.color = new Color(0.29f, 0.22f, 0.16f, 1f);
        detailDescriptionText.fontStyle = FontStyles.Normal;
        detailDescriptionText.characterSpacing = 0f;
        detailDescriptionText.lineSpacing = 3f;
        detailDescriptionText.paragraphSpacing = 6f;
        detailDescriptionText.alignment = TextAlignmentOptions.TopLeft;
        detailDescriptionText.enableWordWrapping = true;
        detailDescriptionText.overflowMode = TextOverflowModes.Overflow;
        detailDescriptionText.raycastTarget = false;
        ContentSizeFitter fitter = content.GetComponent<ContentSizeFitter>();
        if (fitter == null) fitter = content.gameObject.AddComponent<ContentSizeFitter>();
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        detailDescriptionScroll = viewportObject.GetComponent<ScrollRect>();
        detailDescriptionScroll.viewport = viewport;
        detailDescriptionScroll.content = content;
        detailDescriptionScroll.horizontal = false;
        detailDescriptionScroll.vertical = true;
        detailDescriptionScroll.movementType = ScrollRect.MovementType.Clamped;
        detailDescriptionScroll.scrollSensitivity = 24f;
    }

    private TMP_Text EnsureDetailText(TMP_Text current, string objectName, string value, float size, TextAlignmentOptions alignment)
    {
        if (current != null)
        {
            return current;
        }

        GameObject child = new GameObject(objectName, typeof(RectTransform), typeof(TextMeshProUGUI));
        child.transform.SetParent(detailRoot, false);
        TextMeshProUGUI text = child.GetComponent<TextMeshProUGUI>();
        text.text = value;
        text.font = fontAsset;
        text.fontSize = size;
        text.color = new Color(1f, 0.90f, 0.66f, 1f);
        text.alignment = alignment;
        text.raycastTarget = false;
        return text;
    }

    private static string NormalizeKey(string value)
    {
        return (value ?? string.Empty).Trim().ToLowerInvariant().Replace("_", string.Empty).Replace("-", string.Empty).Replace(" ", string.Empty);
    }

    private static TextAlignmentOptions ConvertAlignment(TextAnchor alignment)
    {
        switch (alignment)
        {
            case TextAnchor.UpperLeft: return TextAlignmentOptions.TopLeft;
            case TextAnchor.UpperCenter: return TextAlignmentOptions.Top;
            case TextAnchor.UpperRight: return TextAlignmentOptions.TopRight;
            case TextAnchor.MiddleLeft: return TextAlignmentOptions.MidlineLeft;
            case TextAnchor.MiddleCenter: return TextAlignmentOptions.Center;
            case TextAnchor.MiddleRight: return TextAlignmentOptions.MidlineRight;
            case TextAnchor.LowerLeft: return TextAlignmentOptions.BottomLeft;
            case TextAnchor.LowerCenter: return TextAlignmentOptions.Bottom;
            case TextAnchor.LowerRight: return TextAlignmentOptions.BottomRight;
            default: return TextAlignmentOptions.Center;
        }
    }
}
