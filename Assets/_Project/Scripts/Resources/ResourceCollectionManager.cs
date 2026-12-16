using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// 基于 2026-11-24 工程里的 ResourceCollectionManager.cs（228 行）改写。改动处都标了「气泡A」。
// 按钮本体（ApprovedUi/Icons/18_resource_reward + 导航标签「一键收取」）、位置、收取请求都没动。
public sealed class ResourceCollectionManager : MonoBehaviour
{
    private const string SimulationSceneName = "Simulation management mode";

    public static ResourceCollectionManager Instance { get; private set; }

    public RectTransform ResolvePageGuideTarget()
        => readyCount > 0 ? PlayerOnboardingGameplayBridge.PageButton(collectAllButton) : null;

    [Header("Collect All Button")]
    [SerializeField] private bool createRuntimeButton = true;
    [SerializeField] private string buttonObjectName = "Collect All Resources Button";
    [SerializeField] private Vector2 buttonPosition = new Vector2(210f, 70f);
    [SerializeField] private Vector2 buttonSize = new Vector2(72f, 72f);
    [SerializeField, Min(0.05f)] private float refreshInterval = 0.25f;

    // 气泡A：角标 / 朱印 / 涟漪 / 满仓提示纸签
    [Header("Full Storage Hint (气泡A)")]
    [SerializeField] private bool showSealWhenFull = true;
    [SerializeField, Min(0.5f)] private float rippleInterval = 2.4f;
    [SerializeField, Min(0.5f)] private float toastSeconds = 3f;

    private const float IconCenterY = 18f;   // ApplyIconButtonWithLabel：72 图标放在按钮中心上方 (32+4)/2
    private static readonly Vector2 BadgeOffset = new Vector2(30f, IconCenterY + 29f);

    private Button collectAllButton;
    private TMP_Text collectAllButtonText;
    private Canvas simulationCanvas;
    private float nextRefreshAt;

    private RectTransform readyBadge;
    private TMP_Text readyBadgeText;
    private RectTransform sealBadge;
    private TMP_Text sealBadgeText;
    private Image ripple;
    private RectTransform toast;
    private CanvasGroup toastGroup;
    private TMP_Text toastText;
    private float toastStartedAt = -99f;
    private float toastBaseY;
    private int lastFullCount;
    private int readyCount;
    private int fullCount;

    public static ResourceCollectionManager EnsureInstance()
    {
        if (SceneManager.GetActiveScene().name != SimulationSceneName) return null;
        if (Instance != null) return Instance;

        ResourceCollectionManager existing = FindFirstObjectByType<ResourceCollectionManager>();
        if (existing != null)
        {
            Instance = existing;
            return existing;
        }

        GameObject managerObject = new GameObject("ResourceCollectionManager");
        return managerObject.AddComponent<ResourceCollectionManager>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
    }

    private void OnEnable()
    {
        SceneManager.activeSceneChanged += OnActiveSceneChanged;
    }

    private void OnDisable()
    {
        SceneManager.activeSceneChanged -= OnActiveSceneChanged;
        if (collectAllButton != null) collectAllButton.gameObject.SetActive(false);
        if (toast != null) toast.gameObject.SetActive(false);
    }

    private void OnActiveSceneChanged(Scene previousScene, Scene currentScene)
    {
        RefreshButtonState();
    }

    private void Start()
    {
        RefreshButtonState();
    }

    private void Update()
    {
        UpdateHintAnimation();   // 气泡A：涟漪和提示纸签每帧动
        if (Time.unscaledTime < nextRefreshAt) return;
        nextRefreshAt = Time.unscaledTime + refreshInterval;
        RefreshButtonState();
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    public int CountReadyResources()
    {
        int count = 0;
        LandSlotController[] slots = FindObjectsByType<LandSlotController>(FindObjectsSortMode.None);
        for (int i = 0; i < slots.Length; i++)
        {
            if (slots[i] != null && slots[i].HasResourceReady) count++;
        }
        return count;
    }

    // 气泡A：满仓建筑数（storedAmount ≥ storageCapacity，满仓会暂停产出）
    public int CountFullResources()
    {
        int count = 0;
        LandSlotController[] slots = FindObjectsByType<LandSlotController>(FindObjectsSortMode.None);
        for (int i = 0; i < slots.Length; i++)
        {
            if (slots[i] != null && slots[i].HasResourceReady && slots[i].IsStorageFull) count++;
        }
        return count;
    }

    public void OnClickCollectAll()
    {
        if (SceneManager.GetActiveScene().name != SimulationSceneName) return;
        if (PlayerOnboardingInputLock.IsLocked)
        {
            Debug.LogWarning("Onboarding currently locks resource collection input.", this);
            return;
        }

        BackendGameService service = BackendGameService.Instance;
        if (service == null || !service.IsAuthenticated)
        {
            Debug.LogWarning("Backend collect-all failed: Backend session is not authenticated.", this);
            RefreshButtonState();
            return;
        }

        // 气泡A：先让所有可收取的气泡进入「收取中」，并登记飞入（服务器确认后依次播放）
        List<LandSlotController> collecting = new List<LandSlotController>();
        LandSlotController[] slots = FindObjectsByType<LandSlotController>(FindObjectsSortMode.None);
        System.Array.Sort(slots, (a, b) => a.CenterWorld.x.CompareTo(b.CenterWorld.x));   // 从左到右依次飞
        foreach (LandSlotController slot in slots)
        {
            if (slot != null && slot.HasResourceReady && slot.BeginCollectFeedback()) collecting.Add(slot);
        }

        if (collectAllButton != null) collectAllButton.interactable = false;
        service.CollectAllProductions((success, message, collectedCount) =>
        {
            foreach (LandSlotController slot in collecting) if (slot != null) slot.FinishCollectFeedback(success);
            if (!success)
            {
                Debug.LogWarning($"Backend collect-all failed: {message}", this);
            }
            else
            {
                Debug.Log($"Backend collect-all gathered {collectedCount} item type(s).", this);
                if (collectedCount > 0) PlayerOnboardingGameplayBridge.NotifyBusinessSucceeded();
            }
            RefreshButtonState();
        });
    }

    private void EnsureCollectAllButton()
    {
        Scene activeScene = SceneManager.GetActiveScene();
        if (activeScene.name != SimulationSceneName) return;
        if (collectAllButton != null) return;

        Canvas canvas = null;
        foreach (Canvas candidate in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
        {
            if (candidate.gameObject.scene == activeScene && candidate.isRootCanvas)
            {
                canvas = candidate;
                break;
            }
        }
        if (canvas == null)
        {
            Debug.LogWarning("ResourceCollectionManager could not create Collect All button because no simulation Canvas exists.", this);
            return;
        }
        simulationCanvas = canvas;

        Transform existing = canvas.transform.Find(buttonObjectName);
        if (existing != null)
        {
            collectAllButton = existing.GetComponent<Button>();
            collectAllButtonText = existing.GetComponentInChildren<TMP_Text>(true);
            if (collectAllButton != null)
            {
                collectAllButton.onClick.RemoveListener(OnClickCollectAll);
                collectAllButton.onClick.AddListener(OnClickCollectAll);
                ConfigureButtonRect(collectAllButton.GetComponent<RectTransform>());
                SmallButtonIconUtility.ApplyIconButtonWithLabel(collectAllButton, "一键收取", "一键收取");
                BuildHint();
                return;
            }
        }

        GameObject buttonObject = new GameObject(buttonObjectName, typeof(RectTransform), typeof(Image), typeof(Button));
        buttonObject.transform.SetParent(canvas.transform, false);

        RectTransform rect = buttonObject.GetComponent<RectTransform>();
        ConfigureButtonRect(rect);

        Image image = buttonObject.GetComponent<Image>();
        image.color = new Color(0.16f, 0.52f, 0.28f, 0.95f);
        image.raycastTarget = true;

        collectAllButton = buttonObject.GetComponent<Button>();
        collectAllButton.targetGraphic = image;
        collectAllButton.onClick.AddListener(OnClickCollectAll);

        GameObject textObject = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
        textObject.transform.SetParent(buttonObject.transform, false);

        RectTransform textRect = textObject.GetComponent<RectTransform>();
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.offsetMin = new Vector2(8f, 4f);
        textRect.offsetMax = new Vector2(-8f, -4f);

        collectAllButtonText = textObject.GetComponent<TMP_Text>();
        collectAllButtonText.font = RuntimeFontAssetProvider.Resolve();
        collectAllButtonText.fontSize = 24f;
        collectAllButtonText.color = Color.white;
        collectAllButtonText.alignment = TextAlignmentOptions.Center;
        collectAllButtonText.enableWordWrapping = true;
        SmallButtonIconUtility.ApplyIconButtonWithLabel(collectAllButton, "一键收取", "一键收取");
        BuildHint();
    }

    private void ConfigureButtonRect(RectTransform rect)
    {
        if (rect == null) return;

        rect.anchorMin = new Vector2(0.5f, 0f);
        rect.anchorMax = new Vector2(0.5f, 0f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = buttonPosition;
        rect.sizeDelta = buttonSize;
    }

    private void RefreshButtonState()
    {
        if (SceneManager.GetActiveScene().name != SimulationSceneName)
        {
            if (collectAllButton != null) collectAllButton.gameObject.SetActive(false);
            return;
        }

        if (createRuntimeButton) EnsureCollectAllButton();
        if (simulationCanvas != null) SimulationResourceBar.Ensure(simulationCanvas);   // 气泡A：主页同款资源栏
        if (simulationCanvas != null) SimulationSceneSwitcher.Ensure(simulationCanvas);   // 底部场景翻页器

        readyCount = CountReadyResources();
        fullCount = CountFullResources();
        if (collectAllButtonText != null)
        {
            collectAllButtonText.text = "一键收取";
        }
        if (collectAllButton != null)
        {
            collectAllButton.gameObject.SetActive(true);
            collectAllButton.interactable = readyCount > 0;
        }
        RefreshHint();
    }

    // ------------------------------------------------------------------ 气泡A：角标 / 朱印 / 涟漪 / 提示纸签

    private void BuildHint()
    {
        if (collectAllButton == null || readyBadge != null) return;
        Transform button = collectAllButton.transform;

        ripple = UiImage("FullRipple", button, "ring_white", false, new Vector2(80f, 80f), new Vector2(0f, IconCenterY));
        ripple.color = new Color(SimHudArt.Vermilion.r, SimHudArt.Vermilion.g, SimHudArt.Vermilion.b, 0f);
        ripple.transform.SetAsFirstSibling();

        Image cream = UiImage("ReadyBadge", button, "badge_cream", true, new Vector2(26f, 22f), BadgeOffset);
        readyBadge = cream.rectTransform;
        readyBadgeText = UiText(readyBadge, 14f, SimHudArt.Ink);

        Image seal = UiImage("FullSeal", button, "seal_blank", false, new Vector2(42f, 42f), BadgeOffset);
        sealBadge = seal.rectTransform;
        sealBadgeText = UiText(sealBadge, 17f, new Color32(255, 246, 238, 255));
        sealBadgeText.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 7f);   // 跟着印章略微倾斜

        // 提示纸签挂在 Canvas 上（不受按钮缩放 / 置灰影响），位置在按钮正上方
        GameObject toastObject = new GameObject("FullStorageToast", typeof(RectTransform), typeof(CanvasGroup));
        toastObject.transform.SetParent(button.parent, false);
        toast = (RectTransform)toastObject.transform;
        toast.anchorMin = toast.anchorMax = new Vector2(0.5f, 0f);
        toast.pivot = new Vector2(0.5f, 0f);
        toastGroup = toastObject.GetComponent<CanvasGroup>();
        toastGroup.blocksRaycasts = false;
        toastGroup.interactable = false;
        UiImage("Shadow", toast, "tag_shadow", true, Vector2.zero, Vector2.zero);
        UiImage("Paper", toast, "tag_body_ink", true, Vector2.zero, new Vector2(0f, 17f));
        UiImage("Tail", toast, "tag_tail_ink", false, new Vector2(22f, 15f), new Vector2(0f, 0f));
        UiImage("Seal", toast, "seal_full", false, new Vector2(28f, 28f), Vector2.zero);
        GameObject textObject = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
        textObject.transform.SetParent(toast, false);
        toastText = textObject.GetComponent<TMP_Text>();
        toastText.font = RuntimeFontAssetProvider.Resolve();
        toastText.fontSize = 16f;
        toastText.fontStyle = FontStyles.Bold;
        toastText.color = SimHudArt.Ink;
        toastText.alignment = TextAlignmentOptions.MidlineLeft;
        toastText.enableWordWrapping = false;
        toastText.raycastTarget = false;
        toast.gameObject.SetActive(false);
    }

    private void RefreshHint()
    {
        if (readyBadge == null) return;
        bool sealMode = showSealWhenFull && fullCount > 0;
        readyBadge.gameObject.SetActive(readyCount > 0 && !sealMode);
        sealBadge.gameObject.SetActive(sealMode);
        readyBadgeText.text = readyCount.ToString();
        sealBadgeText.text = fullCount.ToString();

        if (showSealWhenFull && fullCount > lastFullCount) ShowToast(fullCount);   // 同一批满仓只弹一次
        lastFullCount = fullCount;
    }

    private void ShowToast(int count)
    {
        if (toast == null) return;
        string content = count + " 处仓库已满，产出已暂停";
        toastText.text = content;
        float textWidth = toastText.GetPreferredValues(content).x;
        float width = textWidth + 44f;
        const float height = 34f;
        RectTransform button = (RectTransform)collectAllButton.transform;
        // 按钮中心 = buttonPosition；图标顶 = 中心 + 18 + 36；纸签下沿再空 18（尾巴 8 落在空隙里）
        toastBaseY = button.anchoredPosition.y + IconCenterY + 36f + 10f;
        toast.anchoredPosition = new Vector2(button.anchoredPosition.x, toastBaseY);
        toast.sizeDelta = new Vector2(width, height + 8f);
        Place(toast.Find("Paper"), new Vector2(width, height), new Vector2(0f, 8f + height * 0.5f));
        Place(toast.Find("Shadow"), new Vector2(width + 24f, height + 24f), new Vector2(0f, 8f + height * 0.5f - 3f));
        // 尾巴贴图顶部 2 单位是盖住纸签下描边的纸色条 → 贴图上沿 = 纸签下沿 + 2；尖端落在按钮方向
        Place(toast.Find("Tail"), new Vector2(22f, 15f), new Vector2(0f, 8f + 2f - 7.5f));
        Place(toast.Find("Seal"), new Vector2(28f, 28f), new Vector2(-width * 0.5f + 18f, 8f + height * 0.5f));
        Place(toastText.transform, new Vector2(textWidth + 4f, height), new Vector2(-width * 0.5f + 34f + (textWidth + 4f) * 0.5f, 8f + height * 0.5f + 1f));
        toast.SetAsLastSibling();
        toast.gameObject.SetActive(true);
        toastStartedAt = Time.unscaledTime;
    }

    private void UpdateHintAnimation()
    {
        if (ripple != null)
        {
            bool on = showSealWhenFull && fullCount > 0 && collectAllButton != null && collectAllButton.gameObject.activeInHierarchy;
            float ph = (Time.unscaledTime % rippleInterval) / rippleInterval;
            float a = on && ph < 0.5f ? 0.5f * (1f - ph / 0.5f) : 0f;
            float radius = 72f * 0.55f + ph * 36f;
            ripple.rectTransform.sizeDelta = Vector2.one * radius * 2f;
            Color c = ripple.color; c.a = a; ripple.color = c;
        }

        if (toast != null && toast.gameObject.activeSelf)
        {
            float t = Time.unscaledTime - toastStartedAt;
            float fadeIn = Mathf.Clamp01(t / 0.25f);
            float fadeOut = t > toastSeconds ? Mathf.Clamp01(1f - (t - toastSeconds) / 0.4f) : 1f;
            toastGroup.alpha = Mathf.Min(fadeIn, fadeOut);
            toast.anchoredPosition = new Vector2(toast.anchoredPosition.x, toastBaseY - 8f * (1f - fadeIn));   // 淡入时上浮 8
            if (t > toastSeconds + 0.4f) toast.gameObject.SetActive(false);
        }
    }

    private static Image UiImage(string objectName, Transform parent, string art, bool sliced, Vector2 size, Vector2 position)
    {
        GameObject go = new GameObject(objectName, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        Image image = go.GetComponent<Image>();
        image.sprite = SimHudArt.Get(art);
        image.raycastTarget = false;
        if (sliced) image.type = Image.Type.Sliced;
        image.pixelsPerUnitMultiplier = SimHudArt.UiPixelsPerUnitMultiplier;
        RectTransform rect = image.rectTransform;
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = size;
        rect.anchoredPosition = position;
        return image;
    }

    private static TMP_Text UiText(RectTransform parent, float size, Color color)
    {
        GameObject go = new GameObject("Count", typeof(RectTransform), typeof(TextMeshProUGUI));
        go.transform.SetParent(parent, false);
        RectTransform rect = (RectTransform)go.transform;
        rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.offsetMin = rect.offsetMax = Vector2.zero;
        TMP_Text text = go.GetComponent<TMP_Text>();
        text.font = SimulationHudStyle.BoldFont;
        text.fontStyle = SimulationHudStyle.HasBoldFont ? FontStyles.Normal : FontStyles.Bold;
        text.fontSize = size;
        text.color = color;
        text.alignment = TextAlignmentOptions.Center;
        text.enableWordWrapping = false;
        text.raycastTarget = false;
        return text;
    }

    private static void Place(Transform target, Vector2 size, Vector2 position)
    {
        if (target == null) return;
        RectTransform rect = (RectTransform)target;
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = size;
        rect.anchoredPosition = position;
    }
}
