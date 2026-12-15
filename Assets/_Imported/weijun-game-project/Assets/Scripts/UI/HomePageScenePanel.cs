using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

public enum HomePageScenePanelType
{
    Content,
    Mail,
    DailySign,
    NewbieSign,
    Lottery,
    Recharge,
    Task,
    Inventory,
    Announcement,
    Settings,
    AccountProfile,
    Friends,
    Equipment,
    Shop,
    Role
}

[DisallowMultipleComponent]
public sealed class HomePageScenePanel : MonoBehaviour
{
    internal static readonly Color DialogBackdropColor = new Color(.22f, .17f, .12f, .26f);
    private const string DialogBackdropName = "ViewportBackdrop";

    [SerializeField] private HomePageScenePanelType panelType;
    [SerializeField] private RectTransform panelRoot;
    private Rect lastViewport;
    private float nextLayoutCheck;
    private bool childrenChanged;
    private readonly Dictionary<RectTransform, Vector2> controlPositions = new Dictionary<RectTransform, Vector2>();

    public HomePageScenePanelType PanelType => panelType;
    public RectTransform PanelRoot => panelRoot != null ? panelRoot : transform as RectTransform;

    public Button FindButton(string objectName)
    {
        Button[] buttons = GetComponentsInChildren<Button>(true);
        for (int i = 0; i < buttons.Length; i++)
        {
            if (buttons[i].name == objectName)
            {
                return buttons[i];
            }
        }

        return null;
    }

    public TMP_Text FindText(string objectName)
    {
        TMP_Text[] labels = GetComponentsInChildren<TMP_Text>(true);
        for (int i = 0; i < labels.Length; i++)
        {
            if (labels[i].name == objectName)
            {
                return labels[i];
            }
        }

        return null;
    }

    public Transform FindTransform(string objectName)
    {
        Transform[] transforms = GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < transforms.Length; i++)
        {
            if (transforms[i].name == objectName)
            {
                return transforms[i];
            }
        }

        return null;
    }

    public void SetVisible(bool visible)
    {
        gameObject.SetActive(visible);
        if (visible) RefreshLayout();
    }

    internal void RememberControlPosition(RectTransform control)
    {
        controlPositions[control] = control.anchoredPosition;
    }

    private void LateUpdate()
    {
        RectTransform viewport = transform.parent as RectTransform;
        if (viewport != null && (childrenChanged || viewport.rect != lastViewport || Time.unscaledTime >= nextLayoutCheck))
            RefreshLayout();
    }

    private void OnTransformChildrenChanged()
    {
        childrenChanged = true;
    }

    private void RefreshLayout()
    {
        childrenChanged = false;
        ApplyViewport(HomePageBookLayout.GetSafeArea(), WeChatPlatformBridge.GetHomeCapsule());
        nextLayoutCheck = Time.unscaledTime + 0.5f;
    }

    public void ApplyViewport(Rect safe, Rect capsule)
    {
        RectTransform root = transform as RectTransform;
        RectTransform viewport = transform.parent as RectTransform;
        if (root == null || viewport == null || viewport.rect.width <= 0f || viewport.rect.height <= 0f) return;
        if (panelType == HomePageScenePanelType.Lottery && root.Find("LotteryBackground") is RectTransform background)
        {
            ApplySummonViewport(root, viewport, background, safe, capsule);
            ApplyDialogBackdrops(viewport);
            lastViewport = viewport.rect;
            return;
        }

        root.anchorMin = root.anchorMax = root.pivot = new Vector2(.5f, .5f);
        root.sizeDelta = HomePageBookLayout.DesignSize;
        root.localScale = Vector3.one;
        root.anchoredPosition = Vector2.zero;
        RectTransform equipmentOverlay = panelType == HomePageScenePanelType.Role
            ? root.Find("RoleEquipmentOverlay") as RectTransform : null;
        RectTransform growthOverlay = panelType == HomePageScenePanelType.Role
            ? root.Find("RoleGrowthOverlay") as RectTransform : null;
        bool found = false;
        Rect bounds = Rect.zero;
        foreach (Transform child in root)
        {
            RectTransform rectangle = child as RectTransform;
            if (panelType == HomePageScenePanelType.Inventory && child.TryGetComponent(out InventoryPanelView inventory)
                && inventory.PanelRect != null)
                rectangle = inventory.PanelRect;
            if (rectangle == null || IsDialogOverlay(child.name)
                || child.name == "Dimmer" || !child.gameObject.activeSelf
                || rectangle.rect.width <= 1f || rectangle.rect.height <= 1f) continue;
            Rect area = HomePageBookLayout.BoundsInViewport(rectangle, root);
            bounds = found ? Rect.MinMaxRect(Mathf.Min(bounds.xMin, area.xMin), Mathf.Min(bounds.yMin, area.yMin),
                Mathf.Max(bounds.xMax, area.xMax), Mathf.Max(bounds.yMax, area.yMax)) : area;
            found = true;
        }
        if (!found) bounds = root.rect;
        Rect available = HomePageBookLayout.ViewportRect(viewport, safe);
        float baseScale = Mathf.Min(viewport.rect.width / 1920f, viewport.rect.height / 1080f);
        float margin = 24f * baseScale;
        float scale = Mathf.Min((available.width - margin * 2f) / bounds.width,
            (available.height - margin * 2f) / bounds.height, baseScale * 1.15f);
        if (scale <= 0f) return;
        root.localScale = new Vector3(scale, scale, 1f);
        root.anchoredPosition = available.center - viewport.rect.center - bounds.center * scale;
        if (capsule.width > 0f)
        {
            Rect blocked = HomePageBookLayout.ViewportRect(viewport, capsule);
            Rect displayed = new Rect(available.center - bounds.size * scale * .5f, bounds.size * scale);
            if (displayed.Overlaps(blocked))
            {
                float offset = blocked.yMin - displayed.yMax;
                if (displayed.yMin + offset >= available.yMin) root.anchoredPosition += new Vector2(0f, offset);
            }
        }
        StretchToViewport(root.Find("Dimmer") as RectTransform, root, viewport, scale);
        Vector2 dialogCenter = (available.center - viewport.rect.center) / scale;
        PositionRoleOverlay(equipmentOverlay, "RoleEquipmentCard", root, viewport, scale, dialogCenter);
        RectTransform growthCard = PositionRoleOverlay(growthOverlay, "RoleGrowthCard", root, viewport, scale, dialogCenter);
        ResourceSaleDialogView saleDialog = panelType == HomePageScenePanelType.Inventory
            ? GetComponentInChildren<ResourceSaleDialogView>()
            : null;
        if (saleDialog != null) saleDialog.FitToCanvas();
        HomePageBookLayout.KeepControlsVisible(root, viewport, safe, capsule, controlPositions,
            saleDialog != null ? saleDialog.transform : growthCard);
        ApplyDialogBackdrops(viewport);
        lastViewport = viewport.rect;
    }

    private bool IsDialogOverlay(string objectName)
    {
        switch (panelType)
        {
            case HomePageScenePanelType.DailySign:
            case HomePageScenePanelType.NewbieSign:
                return objectName == "SignMakeupConfirmation";
            case HomePageScenePanelType.Friends:
                return objectName == "FriendSearchOverlay" || objectName == "FriendRequestsOverlay";
            case HomePageScenePanelType.AccountProfile:
                return objectName == "ProfileAvatarPickerPanel";
            case HomePageScenePanelType.Role:
                return objectName == "RoleEquipmentOverlay" || objectName == "RoleGrowthOverlay"
                    || objectName == "Role Synthesis";
            case HomePageScenePanelType.Equipment:
                return objectName == "EquipmentBreakthroughPanel";
            case HomePageScenePanelType.Lottery:
                return objectName == "LotteryPoolPanel" || objectName == "LotteryRewardConfirmPanel";
            default:
                return false;
        }
    }

    private void ApplyDialogBackdrops(RectTransform viewport)
    {
        Canvas canvas = GetComponentInParent<Canvas>();
        if (canvas != null && canvas.rootCanvas.transform is RectTransform canvasRect && canvasRect.rect.width > 0f)
            viewport = canvasRect;

        if (panelType == HomePageScenePanelType.Shop)
        {
            FitShopBlocker(PanelRoot.Find("ShopPanel/ShopDetailBlocker"), viewport);
            FitShopBlocker(PanelRoot.Find("ShopPanel/CoinShopHistoryBlocker"), viewport);
        }

        foreach (Transform child in PanelRoot)
        {
            if (!IsDialogOverlay(child.name) || !child.TryGetComponent(out Image shade)) continue;

            Image backdrop = child.Find(DialogBackdropName)?.GetComponent<Image>();
            if (backdrop == null)
            {
                var backdropObject = new GameObject(DialogBackdropName, typeof(RectTransform), typeof(Image));
                backdropObject.layer = child.gameObject.layer;
                backdropObject.transform.SetParent(child, false);
                backdropObject.transform.SetAsFirstSibling();
                backdrop = backdropObject.GetComponent<Image>();
                if (child.TryGetComponent(out Button button) && button.targetGraphic == shade)
                {
                    button.targetGraphic = backdrop;
                    button.transition = Selectable.Transition.None;
                }
            }

            shade.enabled = false;
            FitBackdrop(backdrop, viewport);
        }
    }

    private static void FitShopBlocker(Transform blocker, RectTransform viewport)
    {
        if (blocker != null && blocker.TryGetComponent(out Image image))
            FitBackdrop(image, viewport);
    }

    private static void FitBackdrop(Image shade, RectTransform viewport)
    {
        RectTransform rectangle = shade.rectTransform;
        RectTransform parent = (RectTransform)rectangle.parent;
        Rect bounds = HomePageBookLayout.BoundsInViewport(viewport, parent);
        rectangle.anchorMin = rectangle.anchorMax = rectangle.pivot = new Vector2(.5f, .5f);
        rectangle.sizeDelta = bounds.size;
        rectangle.anchoredPosition = bounds.center - parent.rect.center;
        shade.color = DialogBackdropColor;
        shade.raycastTarget = true;
    }

    private static RectTransform PositionRoleOverlay(RectTransform overlay, string cardName, RectTransform root,
        RectTransform viewport, float scale, Vector2 dialogCenter)
    {
        if (overlay == null) return null;
        StretchToViewport(overlay, root, viewport, scale);
        RectTransform card = overlay.Find(cardName) as RectTransform;
        if (card != null) card.anchoredPosition = dialogCenter;
        return card;
    }

    private static void StretchToViewport(RectTransform backdrop, RectTransform root, RectTransform viewport, float scale)
    {
        if (backdrop == null) return;
        backdrop.anchorMin = backdrop.anchorMax = backdrop.pivot = new Vector2(.5f, .5f);
        backdrop.sizeDelta = viewport.rect.size / scale;
        backdrop.anchoredPosition = -root.anchoredPosition / scale;
    }

    private static void ApplySummonViewport(RectTransform root, RectTransform viewport, RectTransform background, Rect safe, Rect capsule)
    {
        Vector2 design = HomePageBookLayout.DesignSize;
        Rect available = HomePageBookLayout.ViewportRect(viewport, safe);
        if (capsule.width > 0f)
        {
            Rect blocked = HomePageBookLayout.ViewportRect(viewport, capsule);
            if (available.Overlaps(blocked) && blocked.yMin > available.yMin)
                available.yMax = blocked.yMin;
        }

        float scale = Mathf.Min(available.width / design.x, available.height / design.y);
        Vector2 center = new Vector2(.5f, .5f);
        root.anchorMin = root.anchorMax = root.pivot = center;
        root.sizeDelta = design;
        root.localScale = new Vector3(scale, scale, 1f);
        root.anchoredPosition = available.center - viewport.rect.center;

        if (background.TryGetComponent(out AspectRatioFitter fitter) && fitter.enabled)
            fitter.enabled = false;
        float coverScale = Mathf.Max(viewport.rect.width / design.x, viewport.rect.height / design.y);
        background.anchorMin = background.anchorMax = background.pivot = center;
        background.sizeDelta = design * (coverScale / scale);
        background.anchoredPosition = -root.anchoredPosition / scale;
    }

#if UNITY_EDITOR
    public void EditorSetReferences(HomePageScenePanelType type, RectTransform root)
    {
        panelType = type;
        panelRoot = root;
    }
#endif
}
