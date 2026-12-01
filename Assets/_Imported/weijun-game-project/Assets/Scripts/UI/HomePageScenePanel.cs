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

    private void RefreshLayout()
    {
        ApplyViewport(HomePageBookLayout.GetSafeArea(), WeChatPlatformBridge.GetHomeCapsule());
        nextLayoutCheck = Time.unscaledTime + 0.5f;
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
        bool found = false;
        Rect bounds = Rect.zero;
        foreach (Transform child in root)
        {
            RectTransform rectangle = child as RectTransform;
            if (rectangle == null || child.name == "Dimmer" || !child.gameObject.activeSelf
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
        RectTransform dimmer = root.Find("Dimmer") as RectTransform;
        if (dimmer != null)
        {
            dimmer.anchorMin = dimmer.anchorMax = dimmer.pivot = new Vector2(.5f, .5f);
            dimmer.sizeDelta = viewport.rect.size / scale;
            dimmer.anchoredPosition = -root.anchoredPosition / scale;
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
