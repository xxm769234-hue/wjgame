using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// 模拟经营页左上角资源栏（主页同款）：货币区 = 金币、万能彩墨(+)；右侧「本区产出」= 当前场景建筑会产出的资源。
///
/// 货币格的尺寸、图标框、文字框逐项照抄 HomeScene 里序列化的 BookMetric（不是 HomePageUI 代码里那套
/// 188×48 的旧参数）：格子 208×70、ResourcePaper 九宫格 pixelsPerUnitMultiplier 2.1714、图标框 42.228 放在 (17.7, -12.2)、
/// 数字框 (67.7, -17.757) 110×34 居中、加号 36×36 放在 (164, -17)。本区产出格是货币格的 0.78 倍。
///
/// 数量来源：金币 = CurrentUser.gold，万能彩墨 = CurrentUser.diamond（主页同样把 Crystal 显示在万能彩墨格里），
/// 其他资源 = CurrentInventory 里按资源名归一后求和。收取飞入期间对应格子「先按住」，图标落到格子时再涨数字。
/// </summary>
public sealed class SimulationResourceBar : MonoBehaviour
{
    public const string ObjectName = "Simulation Resource Bar";
    public const string PendingHomeEntryKey = "PendingHomeEntry";   // HomePageUI 读取后打开充值

    // ---- 布局（1920×1080 参考像素，左上角为原点，y 向下为负）
    private static readonly Vector2 BarOrigin = new Vector2(140f, -24f);  // 让开左上角「返回」按钮（28,-28，宽 96）；与它顶边大致对齐
    private const float CurrencyStep = 250f;                             // 与主页 BookMetric 间距一致
    private static readonly Vector2 CurrencySize = new Vector2(208f, 70f);
    private const float HomePaperPpuMultiplier = 2.1714287f;
    private const float ProduceScale = 0.78f;
    private const float ProduceGap = 12f;
    private const int MaxProduceCells = 6;
    private const float LabelWidth = 88f;

    private static readonly Color NumberColor = new Color(1f, 0.94509804f, 0.85490197f, 1f);   // 主页 #FFF1DA

    private sealed class Cell
    {
        public string canonical;
        public RectTransform root;
        public Image icon;
        public Vector2 iconSize;
        public TMP_Text text;
        public long target;
        public double shown = -1;
        public float holdUntil;
        public float bump;
    }

    public static SimulationResourceBar Instance { get; private set; }

    private RectTransform root;
    private RectTransform produceRoot;
    private RectTransform labelRect;
    private readonly List<Cell> currencyCells = new List<Cell>();
    private readonly List<Cell> produceCells = new List<Cell>();
    private readonly Dictionary<string, Cell> cellByName = new Dictionary<string, Cell>();
    private readonly List<string> produceNames = new List<string>();
    private readonly Dictionary<string, float> pendingHolds = new Dictionary<string, float>();
    private RectTransform moreCell;
    private TMP_Text moreText;
    private bool expanded;
    private float nextScanAt;
    private BackendGameService subscribedService;

    public static SimulationResourceBar Ensure(Canvas canvas)
    {
        if (Instance != null) return Instance;
        if (canvas == null) return null;
        Transform existing = canvas.transform.Find(ObjectName);
        GameObject go = existing != null ? existing.gameObject : new GameObject(ObjectName, typeof(RectTransform));
        if (existing == null) go.transform.SetParent(canvas.transform, false);
        SimulationResourceBar bar = go.GetComponent<SimulationResourceBar>();
        if (bar == null) bar = go.AddComponent<SimulationResourceBar>();
        if (go.GetComponent<ResourceCollectFeedback>() == null) go.AddComponent<ResourceCollectFeedback>();
        return bar;
    }

    private void Awake()
    {
        Instance = this;
        root = (RectTransform)transform;
        root.anchorMin = root.anchorMax = root.pivot = new Vector2(0f, 1f);
        root.anchoredPosition = BarOrigin;
        root.sizeDelta = new Vector2(1600f, 70f);
        Build();
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
        Unsubscribe();
    }

    // ------------------------------------------------------------------ 对外：收取飞入联动

    /// <summary>飞入开始前按住格子数字（避免背包快照先到、数字先涨）。</summary>
    public void Hold(string canonical, float seconds)
    {
        if (string.IsNullOrEmpty(canonical)) return;
        float until = Time.unscaledTime + seconds;
        if (cellByName.TryGetValue(canonical, out Cell cell)) cell.holdUntil = Mathf.Max(cell.holdUntil, until);
        else pendingHolds[canonical] = until;
    }

    public void Release(string canonical)
    {
        if (string.IsNullOrEmpty(canonical)) return;
        pendingHolds.Remove(canonical);
        if (cellByName.TryGetValue(canonical, out Cell cell)) cell.holdUntil = 0f;
    }

    /// <summary>飞入图标落到格子：图标弹一下。</summary>
    public void Bump(string canonical)
    {
        if (cellByName.TryGetValue(canonical, out Cell cell)) cell.bump = 1f;
    }

    /// <summary>飞入终点：对应格子的图标；没有对应格子时落到「本区产出」标题。</summary>
    public RectTransform GetFlyTarget(string canonical)
    {
        if (cellByName.TryGetValue(canonical, out Cell cell) && cell.root.gameObject.activeInHierarchy) return cell.icon.rectTransform;
        return labelRect;
    }

    // ------------------------------------------------------------------ 构建

    private void Build()
    {
        currencyCells.Add(BuildCell(SimResourceIcons.Gold, root, new Vector2(0f, 0f), 1f, false));
        currencyCells.Add(BuildCell(SimResourceIcons.Ink, root, new Vector2(CurrencyStep, 0f), 1f, true));
        foreach (Cell cell in currencyCells) cellByName[cell.canonical] = cell;

        // 「本区产出」标题：和「返回」「一键收取」同一套导航标签样式（深褐字 + 奶油描边）
        GameObject labelObject = new GameObject("ProduceLabel", typeof(RectTransform), typeof(TextMeshProUGUI));
        labelObject.transform.SetParent(root, false);
        labelRect = (RectTransform)labelObject.transform;
        SetTopLeft(labelRect, new Vector2(CurrencyStep * 2f, -18f), new Vector2(LabelWidth, 34f));
        TMP_Text label = labelObject.GetComponent<TMP_Text>();
        label.font = RuntimeFontAssetProvider.Resolve();
        label.text = "本区产出";
        label.fontSize = 18f;
        label.fontStyle = FontStyles.Bold;
        label.alignment = TextAlignmentOptions.MidlineLeft;
        label.enableWordWrapping = false;
        label.raycastTarget = false;
        SmallButtonIconUtility.ApplyNavigationLabel(label);

        GameObject produce = new GameObject("ProduceCells", typeof(RectTransform));
        produce.transform.SetParent(root, false);
        produceRoot = (RectTransform)produce.transform;
        SetTopLeft(produceRoot, new Vector2(CurrencyStep * 2f + LabelWidth, 0f), new Vector2(1100f, 70f));
    }

    private Cell BuildCell(string canonical, RectTransform parent, Vector2 position, float scale, bool hasPlus)
    {
        Cell cell = new Cell { canonical = canonical };
        GameObject box = new GameObject("SimMetric (" + canonical + ")", typeof(RectTransform), typeof(Image));
        box.transform.SetParent(parent, false);
        cell.root = (RectTransform)box.transform;
        Vector2 size = CurrencySize * scale;
        SetTopLeft(cell.root, position + new Vector2(0f, -(CurrencySize.y - size.y) * 0.5f), size);

        Image paper = box.GetComponent<Image>();
        paper.raycastTarget = false;
        Sprite paperSprite = SimulationHudStyle.ResourcePaper;
        if (paperSprite != null)
        {
            paper.sprite = paperSprite;
            paper.type = Image.Type.Sliced;
            paper.pixelsPerUnitMultiplier = HomePaperPpuMultiplier / scale;
            paper.color = Color.white;
        }
        else paper.color = new Color(0.36f, 0.22f, 0.12f, 0.92f);

        // 图标：主页 BookMetricIcon = 42.228 方框放在 (17.7, -12.2)
        float box42 = 42.228f * scale;
        GameObject iconObject = new GameObject("SimMetricIcon", typeof(RectTransform), typeof(Image));
        iconObject.transform.SetParent(box.transform, false);
        cell.icon = iconObject.GetComponent<Image>();
        cell.icon.raycastTarget = false;
        cell.icon.preserveAspect = false;
        RectTransform iconRect = cell.icon.rectTransform;
        iconRect.anchorMin = iconRect.anchorMax = new Vector2(0f, 1f);
        iconRect.pivot = new Vector2(0.5f, 0.5f);
        iconRect.anchoredPosition = new Vector2(17.7f * scale + box42 * 0.5f, -12.2f * scale - box42 * 0.5f);
        Sprite sprite = SimResourceIcons.Load(canonical);
        cell.icon.sprite = sprite;
        cell.iconSize = SimResourceIcons.FitSize(canonical, sprite, box42);
        iconRect.sizeDelta = cell.iconSize;
        if (sprite == null) cell.icon.color = new Color(1f, 1f, 1f, 0f);

        // 数字：主页 BookMetricText = (67.7, -17.757) 110×34 居中；有加号时 (64, -17.757) 94×34
        GameObject textObject = new GameObject("SimMetricText", typeof(RectTransform), typeof(TextMeshProUGUI));
        textObject.transform.SetParent(box.transform, false);
        cell.text = textObject.GetComponent<TMP_Text>();
        SetTopLeft((RectTransform)textObject.transform,
            hasPlus ? new Vector2(64f, -17.757f) * scale : new Vector2(67.7f, -17.757f) * scale,
            hasPlus ? new Vector2(94f, 34f) * scale : new Vector2(110f, 34f) * scale);
        cell.text.font = SimulationHudStyle.BoldFont;
        cell.text.fontStyle = SimulationHudStyle.HasBoldFont ? FontStyles.Normal : FontStyles.Bold;
        cell.text.fontSize = 18f * scale;
        cell.text.enableAutoSizing = true;          // 普通数值和主页一样是 18 号；位数特别多时才缩，最小 12
        cell.text.fontSizeMax = 18f * scale;
        cell.text.fontSizeMin = 12f * scale;
        cell.text.color = NumberColor;
        cell.text.alignment = TextAlignmentOptions.Center;
        cell.text.enableWordWrapping = false;
        cell.text.raycastTarget = false;
        cell.text.text = "0";

        if (sprite == null)
        {
            // 找不到图标：在图标位写资源名首字（墨色描边的奶油字），不再用兜底金币图
            GameObject glyph = new GameObject("Glyph", typeof(RectTransform), typeof(TextMeshProUGUI));
            glyph.transform.SetParent(iconObject.transform, false);
            TMP_Text g = glyph.GetComponent<TMP_Text>();
            ((RectTransform)glyph.transform).sizeDelta = new Vector2(box42, box42);
            g.font = RuntimeFontAssetProvider.Resolve();
            g.text = SimResourceIcons.FallbackGlyph(canonical);
            g.fontSize = 22f * scale;
            g.fontStyle = FontStyles.Bold;
            g.alignment = TextAlignmentOptions.Center;
            g.color = NumberColor;
            g.raycastTarget = false;
        }

        if (hasPlus)
        {
            GameObject plusObject = new GameObject("SimMetricPlus", typeof(RectTransform), typeof(Image), typeof(Button));
            plusObject.transform.SetParent(box.transform, false);
            SetTopLeft((RectTransform)plusObject.transform, new Vector2(164f, -17f) * scale, new Vector2(36f, 36f) * scale);
            Image plusImage = plusObject.GetComponent<Image>();
            plusImage.sprite = SimulationHudStyle.ResourcePlus;
            plusImage.preserveAspect = true;
            plusImage.color = plusImage.sprite != null ? Color.white : NumberColor;
            Button plus = plusObject.GetComponent<Button>();
            plus.targetGraphic = plusImage;
            plus.onClick.AddListener(OnClickRecharge);
            UiButtonSoundScope.Set(plus.transform, UiButtonSoundKind.Navigation);
        }

        if (pendingHolds.TryGetValue(canonical, out float hold)) { cell.holdUntil = hold; pendingHolds.Remove(canonical); }
        return cell;
    }

    private static void SetTopLeft(RectTransform rect, Vector2 position, Vector2 size)
    {
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
    }

    // ------------------------------------------------------------------ 「本区产出」

    private void RebuildProduceCells()
    {
        foreach (Cell cell in produceCells)
        {
            cellByName.Remove(cell.canonical);
            Destroy(cell.root.gameObject);
        }
        produceCells.Clear();
        if (moreCell != null) { Destroy(moreCell.gameObject); moreCell = null; }

        float step = CurrencySize.x * ProduceScale + ProduceGap;
        bool overflow = produceNames.Count > MaxProduceCells;
        int firstRow = overflow ? MaxProduceCells - 1 : produceNames.Count;
        for (int i = 0; i < produceNames.Count; i++)
        {
            bool secondRow = i >= firstRow;
            int column = secondRow ? i - firstRow : i;
            Vector2 position = new Vector2(column * step, secondRow ? -CurrencySize.y - 6f : 0f);
            Cell cell = BuildCell(produceNames[i], produceRoot, position, ProduceScale, false);
            cell.root.gameObject.SetActive(!secondRow || expanded);
            produceCells.Add(cell);
            cellByName[cell.canonical] = cell;
        }

        if (overflow) BuildMoreCell(new Vector2(firstRow * step, 0f), produceNames.Count - firstRow);
        RefreshValues(true);
    }

    private void BuildMoreCell(Vector2 position, int hiddenCount)
    {
        GameObject box = new GameObject("SimMetricMore", typeof(RectTransform), typeof(Image), typeof(Button));
        box.transform.SetParent(produceRoot, false);
        moreCell = (RectTransform)box.transform;
        Vector2 size = new Vector2(92f, CurrencySize.y * ProduceScale);
        SetTopLeft(moreCell, position + new Vector2(0f, -(CurrencySize.y - size.y) * 0.5f), size);
        Image paper = box.GetComponent<Image>();
        paper.sprite = SimulationHudStyle.ResourcePaper;
        paper.type = Image.Type.Sliced;
        paper.pixelsPerUnitMultiplier = HomePaperPpuMultiplier / ProduceScale;
        Button button = box.GetComponent<Button>();
        button.targetGraphic = paper;
        button.onClick.AddListener(() => { expanded = !expanded; RebuildProduceCells(); });

        GameObject textObject = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
        textObject.transform.SetParent(box.transform, false);
        RectTransform rect = (RectTransform)textObject.transform;
        rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.offsetMin = rect.offsetMax = Vector2.zero;
        moreText = textObject.GetComponent<TMP_Text>();
        moreText.font = RuntimeFontAssetProvider.Resolve();
        moreText.fontStyle = FontStyles.Bold;
        moreText.fontSize = 15f;
        moreText.color = NumberColor;
        moreText.alignment = TextAlignmentOptions.Center;
        moreText.raycastTarget = false;
        moreText.text = expanded ? "收起" : "+" + hiddenCount + " 种";
    }

    private void ScanProduceNames()
    {
        List<string> names = new List<string>();
        LandSlotController[] slots = FindObjectsByType<LandSlotController>(FindObjectsSortMode.None);
        foreach (LandSlotController slot in slots)
        {
            if (slot == null || !slot.HasBuilding) continue;
            IReadOnlyList<ProductionResponse> productions = slot.LatestProductions;
            for (int i = 0; i < productions.Count; i++)
            {
                ProductionResponse p = productions[i];
                if (p != null) AddName(names, SimResourceIcons.Canonical(p.itemKey, p.itemName, p.icon));
            }
            if (slot.CurrentBuilding != null) AddName(names, SimResourceIcons.Canonical(slot.CurrentBuilding.resourceName));
        }
        names.Sort((a, b) =>
        {
            int order = SimResourceIcons.OrderOf(a).CompareTo(SimResourceIcons.OrderOf(b));
            return order != 0 ? order : string.CompareOrdinal(a, b);
        });

        bool changed = names.Count != produceNames.Count;
        for (int i = 0; !changed && i < names.Count; i++) changed = names[i] != produceNames[i];
        if (!changed) return;
        produceNames.Clear();
        produceNames.AddRange(names);
        RebuildProduceCells();
    }

    private static void AddName(List<string> names, string canonical)
    {
        if (string.IsNullOrEmpty(canonical) || SimResourceIcons.IsCurrency(canonical) || names.Contains(canonical)) return;
        names.Add(canonical);
    }

    // ------------------------------------------------------------------ 数量

    private void Update()
    {
        EnsureSubscribed();
        if (Time.unscaledTime >= nextScanAt)
        {
            nextScanAt = Time.unscaledTime + 1f;
            ScanProduceNames();
            RefreshValues(false);
        }

        float dt = Time.unscaledDeltaTime;
        foreach (Cell cell in cellByName.Values) Animate(cell, dt);
    }

    private void Animate(Cell cell, float dt)
    {
        if (cell.shown < 0) cell.shown = cell.target;
        if (Time.unscaledTime >= cell.holdUntil && System.Math.Abs(cell.shown - cell.target) > 0.01)
        {
            // 约 0.35 秒滚到目标值
            cell.shown += (cell.target - cell.shown) * Mathf.Min(1f, dt * 9f);
            if (System.Math.Abs(cell.shown - cell.target) < 1.0) cell.shown = cell.target;
        }
        string label = System.Math.Round(cell.shown).ToString("0");
        if (cell.text.text != label) cell.text.text = label;

        if (cell.bump > 0f)
        {
            cell.bump = Mathf.Max(0f, cell.bump - dt * 5f);
            cell.icon.rectTransform.localScale = Vector3.one * (1f + 0.25f * cell.bump);
        }
    }

    private void RefreshValues(bool snap)
    {
        BackendGameService service = BackendGameService.Instance;
        UserResponse user = service != null ? service.CurrentUser : null;
        InventoryItemResponse[] items = service != null ? service.CurrentInventory : null;

        foreach (Cell cell in cellByName.Values)
        {
            long value;
            if (cell.canonical == SimResourceIcons.Gold) value = user != null ? user.gold : PlayerPrefs.GetInt("Gold", 0);
            else if (cell.canonical == SimResourceIcons.Ink) value = user != null ? user.diamond : PlayerPrefs.GetInt("Crystal", 0);
            else value = SumInventory(items, cell.canonical);
            cell.target = value;
            if (snap && cell.shown < 0) cell.shown = value;
        }
    }

    private static long SumInventory(InventoryItemResponse[] items, string canonical)
    {
        if (items == null) return 0L;
        long total = 0L;
        foreach (InventoryItemResponse item in items)
        {
            if (item != null && SimResourceIcons.Canonical(item.itemKey, item.name, item.icon) == canonical) total += System.Math.Max(0L, item.quantity);
        }
        return total;
    }

    private void EnsureSubscribed()
    {
        BackendGameService service = BackendGameService.Instance;
        if (service == subscribedService) return;
        Unsubscribe();
        subscribedService = service;
        if (service == null) return;
        service.UserSnapshotChanged += OnUserSnapshot;
        service.InventorySnapshotChanged += OnInventorySnapshot;
        RefreshValues(true);
    }

    private void Unsubscribe()
    {
        if (subscribedService == null) return;
        subscribedService.UserSnapshotChanged -= OnUserSnapshot;
        subscribedService.InventorySnapshotChanged -= OnInventorySnapshot;
        subscribedService = null;
    }

    private void OnUserSnapshot(UserResponse user) => RefreshValues(false);
    private void OnInventorySnapshot(InventoryItemResponse[] items) => RefreshValues(false);

    // ------------------------------------------------------------------ 加号 → 回主页打开充值

    private void OnClickRecharge()
    {
        if (PlayerOnboardingInputLock.IsGameplayInputBlocked) return;
        PlayerPrefs.SetString(PendingHomeEntryKey, "recharge");
        PlayerPrefs.Save();
        if (BuildManager.Instance != null) BuildManager.Instance.ExitBuild();
        Time.timeScale = 1f;
        GameContent.LoadScene("HomeScene");
    }
}
