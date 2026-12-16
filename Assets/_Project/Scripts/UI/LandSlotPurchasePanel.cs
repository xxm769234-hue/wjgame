using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Runtime confirmation panel for purifying or purchasing one land slot.</summary>
public sealed class LandSlotPurchasePanel : MonoBehaviour
{
    public static LandSlotPurchasePanel Instance { get; private set; }

    private GameObject window;
    private TMP_Text titleText;
    private TMP_Text costText;
    private TMP_Text balanceText;
    private TMP_Text statusText;
    private Button purchaseButton;
    private Button cancelButton;
    private TMP_Text purchaseButtonText;
    private LandSlotController currentSlot;
    private LandPurchaseQuote displayedQuote;
    private int dialogRevision;
    private int displayedPlayerId;
    private int displayedSceneId;
    private string displayedToken;
    private bool purchasePending;
    private bool purificationMode;
    private bool backgroundDismissEnabled;
    private Coroutine dismissArmRoutine;
    private Sprite confirmationSprite;
    private RectTransform canvasRect;

    public string OnboardingHint { get; private set; }

    public void DismissGuidePreview() { if (!purchasePending) Hide(); }

    public bool IsShowing(LandSlotController slot) => slot != null && currentSlot == slot && gameObject.activeInHierarchy;
    public bool IsOnboardingReady(LandSlotController slot)
        => IsShowing(slot) && !purchasePending && (purificationMode ? slot.PurificationItemAmount > 0 : displayedQuote != null);

    public static bool CanAfford(LandSlotController slot)
    {
        BackendGameService service = BackendGameService.Instance;
        if (slot == null || service == null) return false;
        if (slot.IsPurificationAvailable)
            return slot.PurificationItemAmount > 0 && PurificationBalance(slot) >= slot.PurificationItemAmount;
        LandPurchaseQuote quote = slot.CreatePurchaseQuote(service.PlayerId);
        return slot.IsPurchaseAvailable && quote != null && service.CurrentUser != null
            && (quote.UnlockMode == "DIAMOND" ? service.CurrentUser.diamond : service.CurrentUser.gold) >= quote.Amount;
    }

    private static long PurificationBalance(LandSlotController slot)
    {
        var inventory = BackendGameService.Instance?.CurrentInventory;
        if (inventory != null)
            foreach (InventoryItemResponse item in inventory)
                if (item != null && (slot.PurificationItemId > 0 && item.itemId == slot.PurificationItemId
                    || !string.IsNullOrEmpty(slot.PurificationItemKey)
                    && string.Equals(item.itemKey, slot.PurificationItemKey, System.StringComparison.OrdinalIgnoreCase)))
                    return item.quantity;
        return 0;
    }

    public RectTransform ResolveOnboardingTarget(LandSlotController slot)
    {
        if (!IsShowing(slot)) return null;
        if (purchasePending)
        {
            OnboardingHint = "正在确认解锁结果，请稍候";
            return statusText.rectTransform;
        }
        if (!IsOnboardingReady(slot))
        {
            OnboardingHint = "解锁费用尚未就绪，先关闭窗口，待地图更新后重新点击此地块";
            return cancelButton.transform as RectTransform;
        }
        if (!CanAfford(slot))
        {
            OnboardingHint = purificationMode
                ? "净化材料不足。费用与持有数量见窗口；先关闭窗口，收集所需材料后再来净化这块地"
                : "余额不足。购买费用与余额见窗口；先关闭窗口，积累所需货币后再来解锁这块地";
            return cancelButton.transform as RectTransform;
        }
        OnboardingHint = purificationMode
            ? "核对材料消耗和持有数量，点击「净化」解除污染；成功后可继续学习放置地块"
            : "核对购买费用和余额，点击「购买」解锁此地块；成功后可继续学习放置地块";
        return purchaseButton != null && purchaseButton.IsInteractable()
            ? purchaseButton.transform as RectTransform : cancelButton.transform as RectTransform;
    }

    public static LandSlotPurchasePanel EnsureInstance()
    {
        if (Instance != null) return Instance;

        LandSlotPurchasePanel existing = FindFirstObjectByType<LandSlotPurchasePanel>();
        if (existing != null)
        {
            Instance = existing;
            return existing;
        }

        Canvas canvas = FindFirstObjectByType<Canvas>();
        if (canvas == null)
        {
            GameObject canvasObject = new GameObject(
                "Runtime UI Canvas",
                typeof(RectTransform),
                typeof(Canvas),
                typeof(CanvasScaler),
                typeof(GraphicRaycaster));
            canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
        }

        GameObject panelObject = new GameObject(
            "Land Slot Purchase Panel",
            typeof(RectTransform),
            typeof(CanvasRenderer),
            typeof(Image));
        panelObject.transform.SetParent(canvas.transform, false);
        LandSlotPurchasePanel panel = panelObject.AddComponent<LandSlotPurchasePanel>();
        panel.BuildUi();
        panelObject.SetActive(false);
        return panel;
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

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
        if (confirmationSprite != null) Destroy(confirmationSprite);
    }

    private void OnDisable()
    {
        dialogRevision++;
        purchasePending = false;
        currentSlot = null;
        displayedQuote = null;
        displayedToken = null;
        backgroundDismissEnabled = false;
        dismissArmRoutine = null;
    }

    private void Update()
    {
        if (cancelButton != null) cancelButton.interactable = !purchasePending;
        BackendGameService service = BackendGameService.Instance;
        if (currentSlot != null && (service == null || !service.IsAuthenticated
            || service.PlayerId != displayedPlayerId || service.CurrentSceneId != displayedSceneId || service.Token != displayedToken))
        {
            purchasePending = false;
            Hide();
            return;
        }
        if (gameObject.activeSelf && Input.GetKeyDown(KeyCode.Escape) && !purchasePending && !PlayerOnboardingInputLock.IsGameplayInputBlocked) Hide();
        if (window != null && canvasRect != null)
        {
            float scale = Mathf.Min(1f, (canvasRect.rect.width - 32f) / 569f, (canvasRect.rect.height - 32f) / 421f);
            window.transform.localScale = Vector3.one * Mathf.Max(0.1f, scale);
        }
    }

    public void Show(LandSlotController slot)
    {
        if (purchasePending) return;
        if (slot == null || (!slot.IsPurificationAvailable && !slot.IsPurchaseAvailable)) return;
        if (window == null) BuildUi();

        currentSlot = slot;
        dialogRevision++;
        CaptureDisplayedQuote(slot);
        purchasePending = false;
        purificationMode = slot.IsPurificationAvailable;
        titleText.text = purificationMode ? "净化地块" : "解锁地块";
        purchaseButtonText.text = purificationMode ? "净化" : "购买";
        costText.gameObject.SetActive(true);
        balanceText.gameObject.SetActive(true);
        costText.text = purificationMode
            ? BuildPurificationCostText(slot)
            : BuildPurchaseCostText();
        statusText.text = string.Empty;
        RefreshBalance();
        purchaseButton.interactable = purificationMode || displayedQuote != null;
        gameObject.SetActive(true);
        transform.SetAsLastSibling();
        backgroundDismissEnabled = false;
        if (dismissArmRoutine != null) StopCoroutine(dismissArmRoutine);
        dismissArmRoutine = StartCoroutine(ArmBackgroundDismissal());
    }

    public void Hide()
    {
        if (purchasePending) return;
        currentSlot = null;
        gameObject.SetActive(false);
    }

    private void Purchase()
    {
        if (purchasePending || currentSlot == null) return;

        BackendGameService service = BackendGameService.Instance;
        if (service == null || !service.IsAuthenticated)
        {
            statusText.text = "请先登录账号。";
            return;
        }

        if (service.PlayerId != displayedPlayerId || service.CurrentSceneId != displayedSceneId || service.Token != displayedToken)
        {
            purchaseButton.interactable = false;
            statusText.text = "账号或场景已变化，请重新打开确认框。";
            return;
        }

        purchasePending = true;
        purchaseButton.interactable = false;
        bool requestedPurification = purificationMode;
        statusText.text = requestedPurification ? "正在净化……" : "正在购买……";
        LandSlotController requestedSlot = currentSlot;
        int requestedRevision = dialogRevision;
        System.Action<BackendResult<LandSlotStateResponse>> onComplete = result =>
        {
            if (!IsCurrentDialog(service, requestedSlot, requestedRevision)) return;
            purchasePending = false;
            bool success = result != null && result.Success && result.Data != null;
            if (success)
            {
                currentSlot = null;
                gameObject.SetActive(false);
                PlayerOnboardingGameplayBridge.NotifyActionSucceeded("OPEN_EXPANSION");
                return;
            }

            string message = result == null ? string.Empty : result.Message;
            if (result != null && (result.Code == 7603 || result.HttpStatus == 426))
            {
                purchaseButton.interactable = false;
                statusText.text = "此场景需要更新游戏版本，请更新后重新进入。";
                return;
            }
            if (!requestedPurification && result != null && result.Code == 7601)
            {
                purchasePending = true;
                statusText.text = "消耗已变化，正在更新……";
                service.SyncMap((refreshSuccess, refreshMessage) =>
                {
                    if (!IsCurrentDialog(service, requestedSlot, requestedRevision)) return;
                    purchasePending = false;
                    RefreshFromAuthoritativeSlot(
                        requestedSlot,
                        refreshSuccess
                            ? "价格已变化，请确认新的消耗后重试。"
                            : "消耗更新失败：" + FrontendTextLocalization.NormalizePlayerMessage(refreshMessage),
                        refreshSuccess);
                });
                return;
            }
            if (!requestedPurification && result != null && result.Code == 7602)
            {
                purchaseButton.interactable = false;
                statusText.text = "暂时无法解锁，正在重新查看……";
                StartCoroutine(RefreshPurchasePolicyAfterDelay(service, requestedSlot, requestedRevision));
                return;
            }

            purchaseButton.interactable = requestedPurification
                ? requestedSlot.IsPurificationAvailable
                : requestedSlot.IsPurchaseAvailable;
            statusText.text = FrontendTextLocalization.NormalizePlayerMessage(message,
                requestedPurification ? "净化失败，请稍后重试。" : "购买失败，请稍后重试。");
            if (!requestedPurification) RefreshBalance();
        };

        if (requestedPurification) service.PurifyLandSlot(requestedSlot, onComplete);
        else service.PurchaseLandSlot(requestedSlot, displayedQuote, onComplete);
    }

    private IEnumerator RefreshPurchasePolicyAfterDelay(BackendGameService service, LandSlotController slot, int revision)
    {
        yield return new WaitForSecondsRealtime(5f);
        if (!IsCurrentDialog(service, slot, revision)) yield break;

        purchasePending = true;
        service.SyncMap((success, message) =>
        {
            if (!IsCurrentDialog(service, slot, revision)) return;
            purchasePending = false;
            RefreshFromAuthoritativeSlot(
                slot,
                success
                    ? "解锁条件已更新。"
                    : "解锁条件更新失败：" + FrontendTextLocalization.NormalizePlayerMessage(message),
                success);
        });
    }

    private void RefreshFromAuthoritativeSlot(LandSlotController slot, string message, bool allowInteraction)
    {
        if (slot == null || currentSlot != slot) return;

        CaptureDisplayedQuote(slot);
        purificationMode = slot.IsPurificationAvailable;
        titleText.text = purificationMode ? "净化地块" : "解锁地块";
        purchaseButtonText.text = purificationMode ? "净化" : "购买";
        costText.text = purificationMode
            ? BuildPurificationCostText(slot)
            : BuildPurchaseCostText();
        balanceText.gameObject.SetActive(true);
        RefreshBalance();
        purchaseButton.interactable = allowInteraction
            && (purificationMode ? slot.IsPurificationAvailable : slot.IsPurchaseAvailable && displayedQuote != null);
        statusText.text = FrontendTextLocalization.NormalizePlayerMessage(message);
    }

    private void RefreshBalance()
    {
        BackendGameService service = BackendGameService.Instance;
        if (purificationMode && currentSlot != null)
        {
            balanceText.text = "持有：" + SimResourceText.Format(currentSlot.PurificationItemKey,
                FrontendTextLocalization.NormalizePlayerMessage(FrontendTextLocalization.Normalize(currentSlot.PurificationItemKey), "净化材料"),
                PurificationBalance(currentSlot).ToString("N0"));
            return;
        }
        if (displayedQuote == null)
        {
            balanceText.text = string.Empty;
            return;
        }
        long balance = service == null || service.CurrentUser == null ? 0L
            : displayedQuote.UnlockMode == "DIAMOND" ? service.CurrentUser.diamond : service.CurrentUser.gold;
        balanceText.text = "余额：" + SimResourceText.Format(displayedQuote.CurrencyItemKey, displayedQuote.CurrencyName, balance.ToString("N0"));
    }

    private void CaptureDisplayedQuote(LandSlotController slot)
    {
        BackendGameService service = BackendGameService.Instance;
        displayedPlayerId = service != null ? service.PlayerId : 0;
        displayedSceneId = service != null ? service.CurrentSceneId : 0;
        displayedToken = service != null ? service.Token : null;
        displayedQuote = slot.CreatePurchaseQuote(displayedPlayerId);
    }

    private string BuildPurchaseCostText()
    {
        return displayedQuote == null ? "报价未就绪，请刷新地图。"
            : SimResourceText.Format(displayedQuote.CurrencyItemKey, displayedQuote.CurrencyName, $"×{displayedQuote.Amount:N0}");
    }

    private bool IsCurrentDialog(BackendGameService service, LandSlotController slot, int revision)
    {
        return this != null && service != null && gameObject.activeInHierarchy && dialogRevision == revision
            && currentSlot == slot && slot != null && service.IsAuthenticated
            && service.PlayerId == displayedPlayerId && service.CurrentSceneId == displayedSceneId && service.Token == displayedToken;
    }

    private static string BuildPurificationCostText(LandSlotController slot)
    {
        if (slot == null || slot.PurificationItemAmount <= 0)
        {
            return "无法获取净化消耗";
        }

        string itemName = string.IsNullOrEmpty(slot.PurificationItemKey)
            ? "净化材料"
            : FrontendTextLocalization.NormalizePlayerMessage(FrontendTextLocalization.Normalize(slot.PurificationItemKey), "净化材料");
        return SimResourceText.Format(slot.PurificationItemKey, itemName, $"×{slot.PurificationItemAmount:N0}");
    }

    private IEnumerator ArmBackgroundDismissal()
    {
        yield return null;
        while (Input.GetMouseButton(0) || Input.touchCount > 0) yield return null;
        yield return null;
        backgroundDismissEnabled = true;
        dismissArmRoutine = null;
    }

    private void DismissFromBackground()
    {
        if (backgroundDismissEnabled) Hide();
    }

    private void BuildUi()
    {
        if (window != null) return;

        RectTransform rootRect = (RectTransform)transform;
        rootRect.anchorMin = Vector2.zero;
        rootRect.anchorMax = Vector2.one;
        rootRect.offsetMin = Vector2.zero;
        rootRect.offsetMax = Vector2.zero;
        Image rootImage = GetComponent<Image>();
        rootImage.color = Color.clear;
        rootImage.raycastTarget = false;

        GameObject background = CreateImage(
            "Background",
            transform,
            new Color(0.03f, 0.04f, 0.05f, 0.66f));
        RectTransform backgroundRect = (RectTransform)background.transform;
        backgroundRect.anchorMin = Vector2.zero;
        backgroundRect.anchorMax = Vector2.one;
        backgroundRect.offsetMin = Vector2.zero;
        backgroundRect.offsetMax = Vector2.zero;
        Button dismissArea = background.AddComponent<Button>();
        dismissArea.transition = Selectable.Transition.None;
        dismissArea.onClick.AddListener(DismissFromBackground);

        window = CreateImage("Window", transform, new Color(1f, 0.94f, 0.82f, 0.98f));
        RectTransform windowRect = (RectTransform)window.transform;
        windowRect.anchorMin = new Vector2(0.5f, 0.5f);
        windowRect.anchorMax = new Vector2(0.5f, 0.5f);
        windowRect.pivot = new Vector2(0.5f, 0.5f);
        windowRect.sizeDelta = new Vector2(569f, 421f);
        Canvas parentCanvas = GetComponentInParent<Canvas>();
        canvasRect = parentCanvas != null ? parentCanvas.transform as RectTransform : null;

        Image windowImage = window.GetComponent<Image>();
        Texture2D popupAtlas = GameContent.Load<Texture2D>("UI/LandInfoPanelPopups");
        if (windowImage != null && popupAtlas != null)
        {
            float scaleX = popupAtlas.width / 2048f;
            float scaleY = popupAtlas.height / 1536f;
            confirmationSprite = Sprite.Create(popupAtlas,
                new Rect(1042f * scaleX, 275f * scaleY, 569f * scaleX, 421f * scaleY),
                new Vector2(0.5f, 0.5f), 100f);
            windowImage.sprite = confirmationSprite;
            windowImage.type = Image.Type.Simple;
            windowImage.preserveAspect = true;
            windowImage.color = Color.white;
        }

        titleText = CreateText("Title", window.transform, "解锁地块", 32f, FontStyles.Bold);
        titleText.enableAutoSizing = true;
        titleText.fontSizeMin = 22f;
        titleText.fontSizeMax = 32f;
        titleText.enableWordWrapping = false;
        titleText.overflowMode = TextOverflowModes.Ellipsis;
        titleText.color = new Color(0.30f, 0.16f, 0.11f, 1f);
        SetRect(titleText.rectTransform, new Vector2(0f, 164f), new Vector2(390f, 48f));

        costText = CreateText("Cost", window.transform, string.Empty, 30f, FontStyles.Bold);
        SimResourceText.Attach(costText);
        costText.color = new Color(0.43f, 0.24f, 0.08f, 1f);
        costText.enableAutoSizing = true;
        costText.fontSizeMin = 18f;
        costText.fontSizeMax = 30f;
        costText.enableWordWrapping = false;
        costText.overflowMode = TextOverflowModes.Ellipsis;
        SetRect(costText.rectTransform, new Vector2(0f, 76f), new Vector2(460f, 52f));

        balanceText = CreateText("Balance", window.transform, string.Empty, 20f, FontStyles.Normal);
        SimResourceText.Attach(balanceText);
        balanceText.color = new Color(0.42f, 0.27f, 0.18f, 1f);
        balanceText.enableAutoSizing = true;
        balanceText.fontSizeMin = 16f;
        balanceText.fontSizeMax = 20f;
        balanceText.overflowMode = TextOverflowModes.Ellipsis;
        SetRect(balanceText.rectTransform, new Vector2(0f, 25f), new Vector2(460f, 32f));

        statusText = CreateText("Status", window.transform, string.Empty, 18f, FontStyles.Normal);
        statusText.color = new Color(0.62f, 0.20f, 0.08f, 1f);
        statusText.enableAutoSizing = true;
        statusText.fontSizeMin = 12f;
        statusText.fontSizeMax = 18f;
        statusText.enableWordWrapping = true;
        statusText.overflowMode = TextOverflowModes.Ellipsis;
        SetRect(statusText.rectTransform, new Vector2(0f, -32f), new Vector2(460f, 60f));

        cancelButton = CreateButton(
            "LandPurchaseCancelButton",
            window.transform,
            "取消",
            confirmationSprite != null ? Color.clear : new Color(0.82f, 0.72f, 0.59f, 1f),
            Hide);
        SetRect((RectTransform)cancelButton.transform, new Vector2(-122f, -114f), new Vector2(192f, 76f));

        purchaseButton = CreateButton(
            "购买",
            window.transform,
            "购买",
            confirmationSprite != null ? Color.clear : new Color(0.91f, 0.75f, 0.46f, 1f),
            Purchase);
        purchaseButtonText = purchaseButton.GetComponentInChildren<TMP_Text>();
        SetRect((RectTransform)purchaseButton.transform, new Vector2(111f, -114f), new Vector2(192f, 76f));
    }

    private static GameObject CreateImage(string name, Transform parent, Color color)
    {
        GameObject value = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        value.transform.SetParent(parent, false);
        value.GetComponent<Image>().color = color;
        return value;
    }

    private static TMP_Text CreateText(
        string name,
        Transform parent,
        string value,
        float fontSize,
        FontStyles style)
    {
        GameObject textObject = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        textObject.transform.SetParent(parent, false);
        TMP_Text text = textObject.GetComponent<TMP_Text>();
        text.font = RuntimeFontAssetProvider.Resolve();
        text.text = FrontendTextLocalization.Normalize(value);
        text.fontSize = fontSize;
        text.fontStyle = style;
        text.alignment = TextAlignmentOptions.Center;
        text.color = Color.white;
        text.enableWordWrapping = false;
        text.raycastTarget = false;
        return text;
    }

    private static Button CreateButton(
        string name,
        Transform parent,
        string label,
        Color color,
        UnityEngine.Events.UnityAction action)
    {
        GameObject buttonObject = CreateImage(name, parent, color);
        Button button = buttonObject.AddComponent<Button>();
        ColorBlock colors = button.colors;
        colors.highlightedColor = Color.Lerp(color, Color.white, 0.12f);
        colors.pressedColor = Color.Lerp(color, Color.black, 0.18f);
        button.colors = colors;
        button.onClick.AddListener(action);

        TMP_Text text = CreateText("Label", buttonObject.transform, label, 22f, FontStyles.Bold);
        text.color = new Color(0.30f, 0.16f, 0.11f, 1f);
        button.targetGraphic = text;
        ColorBlock paperColors = button.colors;
        paperColors.normalColor = Color.white;
        paperColors.highlightedColor = new Color(1f, 0.88f, 0.64f, 1f);
        paperColors.pressedColor = new Color(0.68f, 0.55f, 0.40f, 1f);
        paperColors.selectedColor = Color.white;
        paperColors.disabledColor = new Color(1f, 1f, 1f, 0.45f);
        button.colors = paperColors;
        text.rectTransform.anchorMin = Vector2.zero;
        text.rectTransform.anchorMax = Vector2.one;
        text.rectTransform.offsetMin = Vector2.zero;
        text.rectTransform.offsetMax = Vector2.zero;
        return button;
    }

    private static void SetRect(RectTransform rect, Vector2 position, Vector2 size)
    {
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
    }
}
