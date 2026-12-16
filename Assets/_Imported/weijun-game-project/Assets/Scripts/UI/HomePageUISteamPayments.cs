using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

public partial class HomePageUI
{
    private SteamPaymentService steamPayments;
    private PaymentProductResponse[] steamDisplayedProducts = Array.Empty<PaymentProductResponse>();
    private int steamProductPage;
    private int steamOrderPage;
    private bool steamCatalogLoading;
    private bool steamResourceRefreshing;
    private float nextSteamResourceRefresh;
    private GameObject steamPaymentDialog;
    private bool steamOrdersVisible;

    private void InitializeSteamPayments()
    {
        if (!GameSession.IsSteamSession) return;
        steamPayments = SteamPaymentService.EnsureInstance();
        steamPayments.Changed += OnSteamPaymentChanged;
        ClientChannelAccess.Changed += OnSteamPaymentChanged;
        steamPayments.RefreshOrders();
    }

    private void DisposeSteamPayments()
    {
        if (steamPayments != null) steamPayments.Changed -= OnSteamPaymentChanged;
        ClientChannelAccess.Changed -= OnSteamPaymentChanged;
    }

    private IEnumerator LoadSteamRecharge()
    {
        if (steamCatalogLoading || !GameSession.IsSteamSession) yield break;
        steamCatalogLoading = true;
        string token = GameSession.Token;
        try
        {
            if (steamPayments == null) InitializeSteamPayments();
            steamDisplayedProducts = Array.Empty<PaymentProductResponse>();
            steamProductPage = 0;
            ShowRechargePanel(steamDisplayedProducts, "正在读取 Steam 商品与订单...", true);
            List<string> synced = new List<string>();
            List<string> failed = new List<string>();
            yield return RefreshCardDrawInventoryState(synced, failed);
            if (GameSession.Token != token) yield break;
            yield return steamPayments.LoadCatalog();
            if (GameSession.Token != token) yield break;
            SteamProductCatalog catalog = steamPayments.Catalog;
            List<PaymentProductResponse> products = new List<PaymentProductResponse>();
            if (catalog != null && catalog.products != null)
            {
                foreach (SteamPaymentProduct product in catalog.products)
                {
                    if (!catalog.Contains(product)) continue;
                    InventoryItemResponse item = currentInventoryItems == null ? null
                        : Array.Find(currentInventoryItems, entry => entry != null && entry.itemId == product.rewardItemId);
                    products.Add(new PaymentProductResponse
                    {
                        productCode = product.productCode, name = product.description ?? "Steam 商品",
                        description = product.description, currency = product.currency,
                        rewardItemName = item == null ? "物品 " + product.rewardItemId : item.name,
                        rewardItemKey = item == null ? string.Empty : item.itemKey,
                        rewardIcon = item == null ? string.Empty : item.icon,
                        steamProduct = product, steamCatalogVersion = catalog.configVersion, steamEnvironment = catalog.environment
                    });
                }
            }
            steamDisplayedProducts = products.ToArray();
            steamPayments.RefreshOrders();
        }
        finally
        {
            steamCatalogLoading = false;
            OnSteamPaymentChanged();
        }
    }

    private void OnSteamPaymentChanged()
    {
        if (!GameSession.IsSteamSession || steamPayments == null || rechargePanelObject == null
            || !rechargePanelObject.activeInHierarchy) return;
        if (steamPayments.Catalog == null && !steamPayments.Busy && !steamCatalogLoading && steamDisplayedProducts.Length > 0)
        {
            CloseSteamPaymentDialog();
            StartCoroutine(LoadSteamRecharge());
            return;
        }
        HomePageScenePanel panel = GetRegisteredScenePanel(HomePageScenePanelType.Recharge);
        if (panel != null) RenderSteamRechargePanel(panel.PanelRoot, steamDisplayedProducts,
            steamCatalogLoading ? "正在刷新 Steam 商品..." : steamPayments.Message, steamCatalogLoading || !steamPayments.CanBuy);
        if (steamOrdersVisible && steamPaymentDialog != null && steamPaymentDialog.activeInHierarchy) RenderSteamOrders();
    }

    private bool RenderSteamRechargePanel(Transform root, PaymentProductResponse[] products, string status, bool disabled)
    {
        Transform container = FindSceneTransform(root, "RechargePanel") ?? root;
        Button template = FindSceneComponent<Button>(root, "RechargePriceButton");
        EnsureSteamRechargeControls(root, container, template);
        BindSceneButton(FindSceneComponent<Button>(root, "RechargeCloseButton"), () =>
        {
            CloseSteamPaymentDialog();
            HideRechargePanel();
        });
        Button guide = FindSceneComponent<Button>(root, "RechargeGuideButton");
        SetSceneButtonText(guide, "订单进度");
        BindSceneButton(guide, OpenSteamOrders);
        SetSceneText(root, "RechargeTitle", "Steam 充值");
        SetSceneText(root, "RechargeGoldText", "金币  " + PlayerPrefs.GetInt("Gold", 0));
        SetSceneText(root, "RechargeCrystalText", "彩墨  " + PlayerPrefs.GetInt("Crystal", 0));
        SetSceneText(root, "RechargeStatus", status);
        SetSceneText(root, "RechargeWarning", GameSession.SteamEnvironment == "SANDBOX" ? "沙箱测试 · 默认不发真实奖励" : "适度娱乐，理性消费");
        int count = products == null ? 0 : products.Length;
        int capacity = GetSteamRechargeCapacity(root);
        int pages = Mathf.Max(1, (count + capacity - 1) / capacity);
        steamProductPage = Mathf.Clamp(steamProductPage, 0, pages - 1);
        ConfigureSteamPageButton(container, template, "SteamRefresh", "刷新商品", new Vector2(400f, -150f),
            () => StartCoroutine(LoadSteamRecharge()), !steamCatalogLoading);
        ConfigureSteamPageButton(container, template, "SteamPrevious", "上一页", new Vector2(220f, -770f),
            () => { steamProductPage--; OnSteamPaymentChanged(); }, steamProductPage > 0);
        ConfigureSteamPageButton(container, template, "SteamNext", "下一页", new Vector2(400f, -770f),
            () => { steamProductPage++; OnSteamPaymentChanged(); }, steamProductPage + 1 < pages);
        SetSceneText(root, "SteamPageIndicator", (steamProductPage + 1) + " / " + pages);
        for (int index = 0; index < capacity; index++)
        {
            Transform card = FindSceneTransform(root, "RechargeProductCard" + index);
            if (card == null) continue;
            int offset = steamProductPage * capacity + index;
            bool visible = offset < count;
            card.gameObject.SetActive(visible);
            Transform shadow = FindSceneTransform(root, "RechargeProductShadow" + index);
            if (shadow != null) shadow.gameObject.SetActive(visible);
            if (!visible) continue;
            PaymentProductResponse product = products[offset];
            SetSceneText(card, "ProductName", product.name);
            SetSceneText(card, "HeaderText", product.rewardItemName);
            SetSceneText(card, "RewardAmount", product.steamProduct.rewardAmount.ToString());
            SetSceneText(card, "BonusText", product.description ?? string.Empty);
            Image icon = FindSceneComponent<Image>(card, "ProductCrystal");
            if (icon != null)
            {
                Sprite sprite = ResolveMailInventorySprite(product.rewardIcon) ?? ResolveMailInventorySprite(product.rewardItemKey)
                    ?? ResolveMailInventorySprite(product.rewardItemName);
                icon.sprite = sprite;
                icon.overrideSprite = null;
                icon.color = sprite == null ? Color.clear : Color.white;
                icon.preserveAspect = true;
            }
            SetSceneText(card, "ProductCrystalText", string.Empty);
            Button price = FindSceneComponent<Button>(card, "RechargePriceButton");
            SetSceneButtonText(price, FormatRechargePrice(product));
            BindSceneButton(price, () => ConfirmSteamPurchase(product));
            if (price != null) price.interactable = !disabled;
        }
        return true;
    }

    private static int GetSteamRechargeCapacity(Transform root)
    {
        int capacity = 0;
        while (capacity < 8 && FindSceneTransform(root, "RechargeProductCard" + capacity) != null) capacity++;
        return Mathf.Max(1, capacity);
    }

    private void EnsureSteamRechargeControls(Transform root, Transform container, Button template)
    {
        if (FindSceneComponent<Button>(root, "RechargeGuideButton") == null)
            ConfigureSteamPageButton(container, template, "RechargeGuideButton", "订单进度", new Vector2(220f, -150f), OpenSteamOrders, true);
        TMP_Text textTemplate = FindSceneComponent<TMP_Text>(root, "RechargeWarning");
        if (textTemplate == null) return;
        if (FindSceneComponent<TMP_Text>(root, "RechargeStatus") == null)
        {
            CreateFriendDialogText(textTemplate, container, "RechargeStatus", string.Empty, Vector2.zero, new Vector2(720f, 64f), 18);
            SetRect(FindSceneComponent<TMP_Text>(root, "RechargeStatus").rectTransform,
                TopLeftAnchor(), TopLeftAnchor(), TopLeftAnchor(), new Vector2(220f, -814f), new Vector2(1200f, 48f));
        }
        if (FindSceneComponent<TMP_Text>(root, "SteamPageIndicator") == null)
        {
            CreateFriendDialogText(textTemplate, container, "SteamPageIndicator", string.Empty, Vector2.zero, new Vector2(100f, 36f), 18);
            SetRect(FindSceneComponent<TMP_Text>(root, "SteamPageIndicator").rectTransform,
                TopLeftAnchor(), TopLeftAnchor(), TopLeftAnchor(), new Vector2(580f, -770f), new Vector2(100f, 36f));
        }
    }

    private void ConfigureSteamPageButton(Transform root, Button template, string name, string caption,
        Vector2 position, Action action, bool enabled)
    {
        if (template == null) return;
        Button button = FindSceneComponent<Button>(root, name);
        if (button == null)
        {
            button = Instantiate(template, root, false);
            button.name = name;
            button.onClick = new Button.ButtonClickedEvent();
        }
        button.gameObject.SetActive(true);
        SetRect((RectTransform)button.transform, TopLeftAnchor(), TopLeftAnchor(), TopLeftAnchor(), position, new Vector2(160f, 36f));
        SetSceneButtonText(button, caption);
        BindSceneButton(button, action);
        button.interactable = enabled;
    }

    private bool OpenSteamPaymentDialog(string title, string body, string confirm, Action action)
    {
        if (rechargePanelObject == null) return false;
        if (steamPaymentDialog == null)
        {
            HomePageScenePanel sign = GetRegisteredScenePanel(HomePageScenePanelType.DailySign);
            Transform template = sign == null ? null : FindSceneTransform(sign.transform, "SignMakeupConfirmation");
            if (template == null) { SetStatus("确认面板暂不可用，请稍后重试"); return false; }
            steamPaymentDialog = Instantiate(template.gameObject, rechargePanelObject.transform, false);
            steamPaymentDialog.name = "SteamPaymentConfirmation";
        }
        steamPaymentDialog.SetActive(true);
        Transform root = steamPaymentDialog.transform;
        root.SetAsLastSibling();
        SetSceneText(root, "SignMakeupTitle", title);
        TMP_Text details = FindSceneComponent<TMP_Text>(root, "SignMakeupDetails");
        if (details != null)
        {
            details.text = body;
            details.richText = false;
            details.enableAutoSizing = true;
            details.fontSizeMax = 24f;
            details.fontSizeMin = 16f;
            details.alignment = TextAlignmentOptions.Center;
            ContentSizeFitter fitter = details.GetComponent<ContentSizeFitter>();
            if (fitter != null) fitter.enabled = false;
            Stretch(details.rectTransform);
            details.margin = new Vector4(50f, 0f, 50f, 0f);
        }
        Button cancel = FindSceneComponent<Button>(root, "SignMakeupCancelButton");
        Button accept = FindSceneComponent<Button>(root, "SignMakeupConfirmButton");
        SetSceneButtonText(cancel, "关闭");
        SetSceneButtonText(accept, confirm);
        BindSceneButton(cancel, CloseSteamPaymentDialog);
        BindSceneButton(accept, action);
        if (accept != null) accept.interactable = true;
        Transform viewport = FindSceneTransform(root, "SignMakeupDetailsViewport");
        Transform icon = viewport == null ? null : viewport.Find("Icon");
        if (icon != null) icon.gameObject.SetActive(false);
        foreach (string name in new[] { "SteamOrderPrevious", "SteamOrderNext" })
        {
            Transform navigation = FindSceneTransform(root, name);
            if (navigation != null) navigation.gameObject.SetActive(steamOrdersVisible);
        }
        return accept != null;
    }

    private void CloseSteamPaymentDialog()
    {
        steamOrdersVisible = false;
        if (steamPaymentDialog != null) steamPaymentDialog.SetActive(false);
    }

    private void ConfirmSteamPurchase(PaymentProductResponse product)
    {
        if (product == null || product.steamProduct == null || steamPayments == null || !steamPayments.CanBuy) return;
        steamOrdersVisible = false;
        string quoteToken = GameSession.Token;
        string body = product.description + "\n" + product.rewardItemName + " × " + product.steamProduct.rewardAmount
            + "\n支付 " + FormatRechargePrice(product)
            + (product.steamEnvironment == "SANDBOX" ? "\n沙箱测试，默认不发真实奖励" : "\n将在 Steam 浮层中确认付款");
        OpenSteamPaymentDialog("确认购买", body, "继续购买", () =>
        {
            CloseSteamPaymentDialog();
            if (GameSession.Token != quoteToken) return;
            steamPayments.Buy(product.steamProduct, product.steamCatalogVersion, product.steamEnvironment);
            OpenSteamOrders();
        });
    }

    private void OpenSteamOrders()
    {
        if (steamPayments == null) return;
        steamOrdersVisible = true;
        steamOrderPage = 0;
        RenderSteamOrders();
        steamPayments.RefreshOrders();
    }

    private void RenderSteamOrders()
    {
        IReadOnlyList<SteamPurchaseRecord> orders = steamPayments.Orders;
        int pages = Mathf.Max(1, orders.Count);
        steamOrderPage = Mathf.Clamp(steamOrderPage, 0, pages - 1);
        StringBuilder body = new StringBuilder();
        if (orders.Count == 0) body.Append("本账号暂无本机购买记录");
        else
        {
            SteamPurchaseRecord order = orders[orders.Count - 1 - steamOrderPage];
            body.Append("订单 ").Append(string.IsNullOrEmpty(order.orderId) ? "创建中" : order.orderId)
                .Append('\n').Append(SteamPaymentRules.FormatMoney(order.request.expectedAmount, order.request.currency))
                .Append('\n').Append(SteamPaymentRules.StatusText(order.status));
        }
        body.Append('\n').Append(steamPayments.Message);
        OpenSteamPaymentDialog("订单进度 " + (steamOrderPage + 1) + "/" + pages, body.ToString(), "刷新进度",
            () => steamPayments.RefreshOrders());
        if (steamPaymentDialog == null) return;
        Transform root = steamPaymentDialog.transform;
        Button template = FindSceneComponent<Button>(root, "SignMakeupCancelButton");
        if (template == null) return;
        foreach (string name in new[] { "SteamOrderPrevious", "SteamOrderNext" })
        {
            Button button = FindSceneComponent<Button>(root, name);
            if (button == null)
            {
                button = Instantiate(template, template.transform.parent, false);
                button.name = name;
                button.onClick = new Button.ButtonClickedEvent();
            }
            bool previous = name == "SteamOrderPrevious";
            button.gameObject.SetActive(true);
            RectTransform rect = (RectTransform)button.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
            rect.anchoredPosition = new Vector2(previous ? -260f : 260f, 0f);
            rect.sizeDelta = new Vector2(76f, 48f);
            SetSceneButtonText(button, previous ? "上一单" : "下一单");
            button.interactable = previous ? steamOrderPage > 0 : steamOrderPage + 1 < pages;
            BindSceneButton(button, () => { steamOrderPage += previous ? -1 : 1; RenderSteamOrders(); });
        }
    }

    private void TickSteamPaymentResources()
    {
        if (!GameSession.IsSteamSession || steamPayments == null || steamResourceRefreshing || Time.unscaledTime < nextSteamResourceRefresh) return;
        foreach (SteamPurchaseRecord record in steamPayments.Orders)
            if (!record.resourcesRefreshed && SteamPaymentRules.NeedsResourceRefresh(record.status))
            {
                StartCoroutine(RefreshSteamPaymentResources(record.orderId, record.status));
                break;
            }
    }

    private IEnumerator RefreshSteamPaymentResources(string orderId, string status)
    {
        steamResourceRefreshing = true;
        string token = GameSession.Token;
        List<string> synced = new List<string>();
        List<string> failed = new List<string>();
        try
        {
            yield return RefreshAccountSnapshot(string.Empty, false, message => failed.Add(message));
            if (GameSession.Token != token) yield break;
            yield return RefreshCardDrawInventoryState(synced, failed);
            if (GameSession.Token == token && failed.Count == 0 && synced.Count > 0)
                steamPayments.MarkResourcesRefreshed(orderId, status);
        }
        finally
        {
            steamResourceRefreshing = false;
            nextSteamResourceRefresh = Time.unscaledTime + 10f;
            OnSteamPaymentChanged();
        }
    }
}
