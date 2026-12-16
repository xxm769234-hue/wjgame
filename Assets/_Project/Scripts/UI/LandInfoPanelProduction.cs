using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed partial class LandInfoPanel
{
    private sealed class ProductionRow
    {
        public RectTransform root;
        public TMP_Text title;
        public TMP_Text stock;
        public TMP_Text timer;
        public TMP_Text rate;
        public TMP_Text bonus;
        public TMP_Text cost;
        public TMP_Text period;
        public TMP_Text percent;
        public TMP_Text ready;
        public Image icon;
        public Image fill;
        public LayoutElement layout;
    }

    private readonly List<ProductionRow> productionRows = new List<ProductionRow>();
    private RectTransform productionRowsHost;
    private RectTransform productionRowsContent;
    private float nextProductionPanelRefreshAt;
    private float nextProductionPanelSyncAt;
    private bool productionPanelSyncPending;
    private TMP_Text productionMessageText;
    private string transientProductionMessage;
    private float productionMessageUntil;

    private void ClearProductionMessage()
    {
        transientProductionMessage = null;
        productionMessageUntil = 0f;
        if (productionMessageText != null) productionMessageText.gameObject.SetActive(false);
    }

    private void ShowProductionMessage(string message)
    {
        transientProductionMessage = message;
        productionMessageUntil = Time.unscaledTime + 6f;
        RefreshProductionStatus();
        if (productionRowsHost != null) productionRowsHost.GetComponent<ScrollRect>().verticalNormalizedPosition = 1f;
    }

    private void EnsureProductionRows()
    {
        if (productionRowsHost != null || panelRect == null) return;
        productionRowsHost = new GameObject("Production Progress Area", typeof(RectTransform)).GetComponent<RectTransform>();
        productionRowsHost.SetParent(panelRect, false);
        productionRowsHost.anchoredPosition = ArtPoint(1192.5f, 737.5f);
        productionRowsHost.sizeDelta = new Vector2(825f, 505f) * (panelSize.x / 2048f);
        productionRowsContent = new GameObject("Production Rows", typeof(RectTransform), typeof(VerticalLayoutGroup)).GetComponent<RectTransform>();
        productionRowsContent.SetParent(productionRowsHost, false);
        VerticalLayoutGroup layout = productionRowsContent.GetComponent<VerticalLayoutGroup>();
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;
        layout.spacing = 10f;
        ScrollRect scroll = ConfigureScrollArea(productionRowsHost, productionRowsContent, Vector2.zero, Vector2.zero);
        scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
        informationScrolls.Add(scroll);
        productionMessageText = CreateProductionLabel("Production Message", productionRowsContent, 0f, 38f, 12f);
        productionMessageText.enableWordWrapping = true;
        productionMessageText.color = new Color(.55f, .19f, .12f);
        productionMessageText.gameObject.AddComponent<LayoutElement>().preferredHeight = 38f;
        productionMessageText.gameObject.SetActive(false);
        productionRowsHost.gameObject.SetActive(false);
    }

    private void SetProductionRowCount(int count)
    {
        EnsureProductionRows();
        if (productionRowsHost == null) return;
        for (int index = productionRows.Count; index < count; index++) productionRows.Add(CreateProductionRow(index));
        for (int index = 0; index < productionRows.Count; index++)
            productionRows[index].root.gameObject.SetActive(index < count);
        bool hasMessage = !string.IsNullOrEmpty(transientProductionMessage) && Time.unscaledTime < productionMessageUntil;
        productionMessageText.gameObject.SetActive(hasMessage);
        if (hasMessage) SetText(productionMessageText, transientProductionMessage);
        productionRowsHost.gameObject.SetActive(count > 0 || hasMessage);
        if (productionText != null) productionText.gameObject.SetActive(count == 0 && !hasMessage);
    }

    private ProductionRow CreateProductionRow(int index)
    {
        var row = new ProductionRow();
        row.root = new GameObject("Production Item " + index, typeof(RectTransform), typeof(LayoutElement)).GetComponent<RectTransform>();
        row.root.SetParent(productionRowsContent, false);
        row.layout = row.root.GetComponent<LayoutElement>();
        row.layout.preferredHeight = 157f;
        Image iconPaper = CreateProductionBar("Product Medallion", row.root, GameContent.Load<Sprite>("UI/SimHud/disc_paper"));
        iconPaper.rectTransform.anchorMax = iconPaper.rectTransform.anchorMin;
        iconPaper.rectTransform.pivot = new Vector2(0f, 1f);
        iconPaper.rectTransform.anchoredPosition = new Vector2(2f, -1f);
        iconPaper.rectTransform.sizeDelta = new Vector2(43f, 43f);
        iconPaper.preserveAspect = true;
        iconPaper.color = new Color(1f, .95f, .84f);
        row.icon = CreateProductionBar("Product Icon", iconPaper.rectTransform, null);
        row.icon.rectTransform.anchorMin = row.icon.rectTransform.anchorMax = new Vector2(.5f, .5f);
        row.icon.rectTransform.pivot = new Vector2(.5f, .5f);
        row.icon.rectTransform.anchoredPosition = Vector2.zero;
        row.icon.preserveAspect = true;
        row.title = CreateProductionLabel("Product", row.root, 0f, 32f, 18f);
        SetProductionColumns(row.title, 0f, .63f, 55f, 4f);
        row.title.fontStyle = FontStyles.Bold;
        row.period = CreateProductionLabel("Cycle Duration", row.root, 30f, 21f, 12f);
        SetProductionColumns(row.period, 0f, .63f, 55f, 4f);
        row.period.color = PanelMutedTextColor;
        row.rate = CreateProductionLabel("Cycle Output", row.root, 0f, 36f, 22f);
        SetProductionColumns(row.rate, .63f, 1f, 0f, 2f);
        row.rate.alignment = TextAlignmentOptions.MidlineRight;
        row.rate.fontStyle = FontStyles.Bold;
        row.rate.color = new Color(.52f, .25f, .09f);
        TMP_Text outputCaption = CreateProductionLabel("Output Caption", row.root, 35f, 19f, 11f);
        SetProductionColumns(outputCaption, .63f, 1f, 0f, 2f);
        outputCaption.alignment = TextAlignmentOptions.MidlineRight;
        outputCaption.color = PanelMutedTextColor;
        SetText(outputCaption, "每轮产出");
        row.timer = CreateProductionLabel("Cycle State", row.root, 58f, 23f, 13f);
        SetProductionColumns(row.timer, 0f, 1f, 2f, 46f);
        row.percent = CreateProductionLabel("Cycle Percent", row.root, 58f, 23f, 13f);
        SetProductionColumns(row.percent, .8f, 1f, 0f, 2f);
        row.percent.alignment = TextAlignmentOptions.MidlineRight;
        row.percent.fontStyle = FontStyles.Bold;
        Sprite capsule = GameContent.Load<Sprite>("UI/SimHud/pill_white");
        Image track = CreateProductionBar("Cycle Progress", row.root, capsule);
        track.rectTransform.anchoredPosition = new Vector2(0f, -84f);
        track.rectTransform.sizeDelta = new Vector2(-4f, 12f);
        track.type = Image.Type.Sliced;
        float spriteScale = capsule != null ? (rootCanvas != null ? rootCanvas.referencePixelsPerUnit : 100f) / capsule.pixelsPerUnit : 1f;
        track.pixelsPerUnitMultiplier = 3f * spriteScale;
        track.color = new Color(.69f, .55f, .36f, .48f);
        Image inset = CreateProductionBar("Cycle Inset", track.rectTransform, null);
        inset.rectTransform.anchorMin = Vector2.zero;
        inset.rectTransform.anchorMax = Vector2.one;
        inset.rectTransform.offsetMin = new Vector2(2f, 2f);
        inset.rectTransform.offsetMax = new Vector2(-2f, -2f);
        inset.color = Color.clear;
        row.fill = CreateProductionBar("Cycle Fill", inset.rectTransform, capsule);
        row.fill.rectTransform.anchorMin = Vector2.zero;
        row.fill.rectTransform.anchorMax = Vector2.one;
        row.fill.rectTransform.offsetMin = Vector2.zero;
        row.fill.rectTransform.offsetMax = Vector2.zero;
        row.fill.type = Image.Type.Sliced;
        row.fill.pixelsPerUnitMultiplier = 4.5f * spriteScale;
        Image separator = CreateProductionBar("Inventory Divider", row.root, null);
        separator.rectTransform.anchoredPosition = new Vector2(0f, -104f);
        separator.rectTransform.sizeDelta = new Vector2(-4f, 1f);
        separator.color = new Color(.53f, .34f, .16f, .18f);
        row.stock = CreateProductionLabel("Inventory", row.root, 111f, 24f, 14f);
        SetProductionColumns(row.stock, 0f, 1f, 2f, 62f);
        row.ready = CreateProductionLabel("Collect Status", row.root, 111f, 24f, 12f);
        SetProductionColumns(row.ready, .78f, 1f, 0f, 2f);
        row.ready.alignment = TextAlignmentOptions.MidlineRight;
        row.ready.color = new Color(.32f, .43f, .22f);
        row.ready.fontStyle = FontStyles.Bold;
        row.bonus = CreateProductionLabel("Resident Bonus", row.root, 137f, 22f, 12f);
        row.bonus.color = PanelMutedTextColor;
        row.cost = CreateProductionLabel("Production Cost", row.root, 163f, 38f, 12f);
        row.cost.enableWordWrapping = true;
        SimResourceText.Attach(row.cost);
        return row;
    }

    private static void SetProductionColumns(TMP_Text text, float min, float max, float left, float right)
    {
        text.rectTransform.anchorMin = new Vector2(min, 1f);
        text.rectTransform.anchorMax = new Vector2(max, 1f);
        text.rectTransform.anchoredPosition = new Vector2((left - right) * .5f, text.rectTransform.anchoredPosition.y);
        text.rectTransform.sizeDelta = new Vector2(-left - right, text.rectTransform.sizeDelta.y);
    }

    private TMP_Text CreateProductionLabel(string name, RectTransform parent, float top, float height, float fontSize)
    {
        TMP_Text label = CreatePanelText(name, parent);
        label.rectTransform.anchorMin = new Vector2(0f, 1f);
        label.rectTransform.anchorMax = Vector2.one;
        label.rectTransform.pivot = new Vector2(.5f, 1f);
        label.rectTransform.anchoredPosition = new Vector2(0f, -top);
        label.rectTransform.sizeDelta = new Vector2(-4f, height);
        ConfigurePanelTextStyle(label, PanelTextColor, TextAlignmentOptions.MidlineLeft);
        label.fontSize = fontSize;
        label.fontStyle = FontStyles.Normal;
        label.enableAutoSizing = false;
        label.enableWordWrapping = false;
        label.overflowMode = TextOverflowModes.Ellipsis;
        return label;
    }

    private static Image CreateProductionBar(string name, RectTransform parent, Sprite sprite)
    {
        Image image = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        image.transform.SetParent(parent, false);
        image.rectTransform.anchorMin = new Vector2(0f, 1f);
        image.rectTransform.anchorMax = Vector2.one;
        image.rectTransform.pivot = new Vector2(.5f, 1f);
        image.rectTransform.anchoredPosition = Vector2.zero;
        image.rectTransform.sizeDelta = new Vector2(-4f, 66f);
        image.sprite = sprite;
        image.raycastTarget = false;
        return image;
    }

    private void RefreshProductionRows(IReadOnlyList<ProductionResponse> productions)
    {
        int count = 0;
        foreach (ProductionResponse production in productions)
            if (production != null && production.playerBuildingId == current.PlayerBuildingId) count++;
        SetProductionRowCount(count);
        if (count == 0)
        {
            SetText(productionText, "正在查看产出…");
            return;
        }
        BackendGameService service = BackendGameService.Instance;
        bool waiting = false;
        int rowIndex = 0;
        string productionCost = FormatProductionCosts(current.CurrentBuilding);
        foreach (ProductionResponse production in productions)
        {
            if (production == null || production.playerBuildingId != current.PlayerBuildingId) continue;
            ProductionRow row = productionRows[rowIndex++];
            LandProductionProgress progress = LandProductionProgress.Resolve(current, production, service);
            waiting |= progress.waitingForServer;
            string productName = SimResourceIcons.Canonical(production.itemKey, production.itemName, production.icon);
            SetText(row.title, string.IsNullOrEmpty(productName) ? "产物" : productName);
            Sprite productIcon = SimResourceIcons.Load(productName);
            if (row.icon.sprite != productIcon)
            {
                row.icon.sprite = productIcon;
                row.icon.rectTransform.sizeDelta = SimResourceIcons.FitSize(productName, productIcon, 29f, 1.1f);
            }
            row.icon.enabled = productIcon != null;
            string capacity = production.storageCapacity > 0 ? $" / {production.storageCapacity:N0}" : string.Empty;
            SetText(row.stock, $"库存  <b>{System.Math.Max(0, production.storedAmount):N0}</b>{capacity}");
            SetText(row.ready, production.canCollect && production.storedAmount > 0 ? "可收取" : "待产出");
            row.fill.fillAmount = progress.fraction;
            row.fill.rectTransform.anchorMax = new Vector2(progress.fraction, 1f);
            row.fill.enabled = progress.fraction > 0f;
            row.fill.color = progress.running || progress.waitingForServer ? new Color(.79f, .49f, .19f)
                : progress.storageFull ? new Color(.48f, .57f, .29f) : new Color(.63f, .55f, .42f);
            SetText(row.timer, progress.running
                ? $"生产中 · 剩余 {LandProductionProgress.FormatTime(progress.remainingSeconds)}"
                : progress.storageFull ? "仓库已满 · 收取后继续" : progress.waitingForServer ? "本轮完成 · 同步产物中" : progress.label);
            SetText(row.percent, progress.storageFull ? "满仓" : progress.known ? $"{Mathf.FloorToInt(progress.fraction * 100f)}%" : "—");
            SetText(row.rate, $"+{production.produceAmount:N0}");
            SetText(row.period, production.produceIntervalSeconds > 0 ? $"{FormatCardInterval(production.produceIntervalSeconds)} / 轮" : "周期待同步");
            string bonus = FormatProductionBonusSummary(production);
            SetText(row.bonus, bonus);
            row.bonus.gameObject.SetActive(!string.IsNullOrEmpty(bonus));
            bool hasCost = !string.IsNullOrEmpty(productionCost);
            row.cost.gameObject.SetActive(hasCost);
            SetText(row.cost, hasCost ? "每轮消耗 " + productionCost : string.Empty);
            float costTop = string.IsNullOrEmpty(bonus) ? 137f : 163f;
            row.cost.rectTransform.anchoredPosition = new Vector2(0f, -costTop);
            row.layout.preferredHeight = hasCost ? costTop + 38f : string.IsNullOrEmpty(bonus) ? 135f : 159f;
        }
        ScrollRect scroll = productionRowsHost.GetComponent<ScrollRect>();
        float contentHeight = productionMessageText.gameObject.activeSelf ? 48f : 0f;
        for (int index = 0; index < count; index++) contentHeight += productionRows[index].layout.preferredHeight + (index > 0 ? 10f : 0f);
        if (scroll.verticalScrollbar != null) scroll.verticalScrollbar.gameObject.SetActive(contentHeight > scroll.viewport.rect.height + .5f);
        if (waiting && !productionPanelSyncPending && Time.unscaledTime >= nextProductionPanelSyncAt && service != null && service.IsAuthenticated)
        {
            productionPanelSyncPending = true;
            nextProductionPanelSyncAt = Time.unscaledTime + 5f;
            LandSlotController requested = current;
            service.LoadProductionDetail(requested, result =>
            {
                productionPanelSyncPending = false;
                if (current == requested && panel != null && panel.activeSelf) RefreshProductionStatus();
            });
        }
    }

    private static string FormatProductionBonusSummary(ProductionResponse production)
    {
        if (production.npcProduceBonusRate <= 0f) return string.Empty;
        string bonus = $"居民 +{production.npcProduceBonusRate * 100f:0.##}%";
        return production.baseProduceAmount > 0 && production.produceAmount >= production.baseProduceAmount
            ? $"基础 {production.baseProduceAmount:N0} + 增产 {production.produceAmount - production.baseProduceAmount:N0}（{bonus}）"
            : bonus + "（已计入产量）";
    }
}
