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
    [SerializeField] private HomePageScenePanelType panelType;
    [SerializeField] private RectTransform panelRoot;
    private Rect lastViewport;
    private float nextLayoutCheck;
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

    private void LateUpdate()
    {
        RectTransform viewport = transform.parent as RectTransform;
        if (viewport != null && (viewport.rect != lastViewport || Time.unscaledTime >= nextLayoutCheck)) RefreshLayout();
    }

    private void OnTransformChildrenChanged()
    {
        nextLayoutCheck = 0f;
    }

    private void RefreshLayout()
    {
        ApplyViewport(HomePageBookLayout.GetSafeArea(), WeChatPlatformBridge.GetHomeCapsule());
        nextLayoutCheck = Time.unscaledTime + 0.5f;
    }

    public void RefreshContentLayout()
    {
        controlPositions.Clear();
        RefreshLayout();
    }

    public void RememberControlPosition(RectTransform control)
    {
        if (control != null) controlPositions[control] = control.anchoredPosition;
    }

    public void ApplyViewport(Rect safe, Rect capsule)
    {
        RectTransform root = transform as RectTransform;
        RectTransform viewport = transform.parent as RectTransform;
        if (root == null || viewport == null || viewport.rect.width <= 0f || viewport.rect.height <= 0f) return;
        root.anchorMin = root.anchorMax = root.pivot = new Vector2(.5f, .5f);
        root.sizeDelta = HomePageBookLayout.DesignSize;
        root.localScale = Vector3.one;
        root.anchoredPosition = Vector2.zero;
        if (panelType == HomePageScenePanelType.Lottery)
        {
            root.localScale = new Vector3(viewport.rect.width / HomePageBookLayout.DesignSize.x,
                viewport.rect.height / HomePageBookLayout.DesignSize.y, 1f);
            ScreenSpaceTextAspect.ApplyTo(root);
            CompleteLayout(root, viewport, safe, capsule);
            return;
        }
        bool found = false;
        Rect bounds = Rect.zero;
        foreach (Transform child in root)
        {
            RectTransform rectangle = child as RectTransform;
            if (rectangle == null || HomePageModalBackdrop.IsModalRoot(rectangle) || !child.gameObject.activeSelf
                || rectangle.rect.width <= 1f || rectangle.rect.height <= 1f) continue;
            Rect area = HomePageBookLayout.BoundsInViewport(rectangle, root);
            bounds = found ? Rect.MinMaxRect(Mathf.Min(bounds.xMin, area.xMin), Mathf.Min(bounds.yMin, area.yMin),
                Mathf.Max(bounds.xMax, area.xMax), Mathf.Max(bounds.yMax, area.yMax)) : area;
            found = true;
        }
        if (!found) bounds = root.rect;
        bool standardPanel = panelType == HomePageScenePanelType.Inventory || panelType == HomePageScenePanelType.Equipment
            || panelType == HomePageScenePanelType.Role || panelType == HomePageScenePanelType.Shop;
        if (standardPanel)
        {
            // Fit the primary paper surface rather than prefab wrappers or
            // secondary dialogs, so peers share one stable screen footprint.
            string surfaceName = panelType == HomePageScenePanelType.Inventory ? "InventoryPanel"
                : panelType == HomePageScenePanelType.Equipment ? "EquipmentPanel"
                : panelType == HomePageScenePanelType.Role ? "RolePanel" : "ShopPanel";
            foreach (Image image in GetComponentsInChildren<Image>(true))
                    if (image.name == surfaceName && image.sprite != null
                        && image.rectTransform.rect.width > 1000f)
                    {
                        bounds = HomePageBookLayout.BoundsInViewport(image.rectTransform, root);
                        break;
                    }
        }
        Rect available = HomePageBookLayout.ViewportRect(viewport, safe);
        float baseScale = Mathf.Min(viewport.rect.width / 1920f, viewport.rect.height / 1080f);
        float margin = 24f * baseScale;
        float scale = Mathf.Min((available.width - margin * 2f) / bounds.width,
            (available.height - margin * 2f) / bounds.height, standardPanel ? float.PositiveInfinity : baseScale * 1.15f);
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
        CompleteLayout(root, viewport, safe, capsule);
    }

    private void CompleteLayout(RectTransform root, RectTransform viewport, Rect safe, Rect capsule)
    {
        ScreenSpaceIconAspect.ApplyTo(root);
        foreach (Transform child in root)
        {
            RectTransform rectangle = child as RectTransform;
            if (!HomePageModalBackdrop.IsModalRoot(rectangle)) continue;
            HomePageModalBackdrop backdrop = child.GetComponent<HomePageModalBackdrop>();
            if (backdrop == null) backdrop = child.gameObject.AddComponent<HomePageModalBackdrop>();
            backdrop.Configure(viewport);
            backdrop.FitDialog(safe, capsule);
        }
        HomePageBookLayout.KeepControlsVisible(root, viewport, safe, capsule, controlPositions);
        lastViewport = viewport.rect;
    }

#if UNITY_EDITOR
    public void EditorSetReferences(HomePageScenePanelType type, RectTransform root)
    {
        panelType = type;
        panelRoot = root;
    }
#endif
}
