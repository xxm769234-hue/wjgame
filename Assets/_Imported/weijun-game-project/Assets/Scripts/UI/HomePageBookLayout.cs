using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Keeps the authored book artwork and button geometry in one coordinate system.</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(RectTransform))]
public sealed class HomePageBookLayout : MonoBehaviour
{
    public static readonly Vector2 DesignSize = new Vector2(1920f, 1080f);
    private RectTransform backdrop;
    private bool backdropLoadRequested;
    private readonly Dictionary<RectTransform, Vector2> controlPositions = new Dictionary<RectTransform, Vector2>();
    private Rect lastParentRect;
    private float nextSafeAreaCheck;

    private void LateUpdate()
    {
        RectTransform parent = transform.parent as RectTransform;
        if (parent != null && (parent.rect != lastParentRect || Time.unscaledTime >= nextSafeAreaCheck))
            RefreshLayout();
    }

    public void RefreshLayout()
    {
        ApplyViewport(GetSafeArea());
        nextSafeAreaCheck = Time.unscaledTime + 0.5f;
    }

    public static Rect GetSafeArea()
    {
        Rect safe = new Rect(0f, 0f, 1f, 1f);
        if (Screen.width > 0 && Screen.height > 0)
        {
            Rect screenSafe = Screen.safeArea;
            if (screenSafe.width > 0f && screenSafe.height > 0f)
                safe = new Rect(screenSafe.x / Screen.width, screenSafe.y / Screen.height,
                    screenSafe.width / Screen.width, screenSafe.height / Screen.height);
        }
        if (WeChatPlatformBridge.TryGetHomeSafeArea(out Rect weChatSafe)) safe = weChatSafe;
        return safe;
    }

    public void ApplyViewport(Rect safe)
    {
        ApplyViewportWithCapsule(safe, WeChatPlatformBridge.GetHomeCapsule());
    }

    public void ApplyViewportWithCapsule(Rect safe, Rect capsule)
    {
        RectTransform root = (RectTransform)transform;
        RectTransform parent = transform.parent as RectTransform;
        if (parent == null || parent.rect.width <= 0f || parent.rect.height <= 0f) return;
        float scale = Mathf.Min(parent.rect.width / DesignSize.x, parent.rect.height / DesignSize.y);
        root.anchorMin = root.anchorMax = root.pivot = new Vector2(0.5f, 0.5f);
        root.sizeDelta = DesignSize;
        root.anchoredPosition = Vector2.zero;
        root.localScale = new Vector3(scale, scale, 1f);

        if (backdrop == null)
        {
            GameObject background = new GameObject("HomeViewportBackdrop", typeof(RectTransform), typeof(Image));
            background.layer = gameObject.layer;
            background.transform.SetParent(root, false);
            backdrop = background.GetComponent<RectTransform>();
            Image image = background.GetComponent<Image>();
            image.color = new Color(0.70f, 0.48f, 0.27f, 1f);
            image.raycastTarget = false;
        }
        Image backdropImage = backdrop.GetComponent<Image>();
        if (backdropImage.sprite == null)
        {
            Sprite desk = GameContent.Load<Sprite>("UI/SidebarWoodBackdrop");
            if (desk != null)
            {
                backdropImage.sprite = desk;
                backdropImage.color = Color.white;
            }
            else if (!backdropLoadRequested && Application.isPlaying)
            {
                backdropLoadRequested = true;
                ContentRequest request = GameContent.LoadAsync<Sprite>("UI/SidebarWoodBackdrop");
                request.completed += completed =>
                {
                    if (completed.asset is Sprite sprite && backdrop != null)
                    {
                        Image image = backdrop.GetComponent<Image>();
                        image.sprite = sprite;
                        image.color = Color.white;
                    }
                };
            }
        }
        backdrop.SetAsFirstSibling();
        backdrop.anchorMin = backdrop.anchorMax = backdrop.pivot = new Vector2(0.5f, 0.5f);
        backdrop.sizeDelta = parent.rect.size / scale;
        backdrop.anchoredPosition = -root.anchoredPosition / scale;
        KeepControlsVisible(root, parent, safe, capsule, controlPositions);
        AlignSidebarButtons(root);
        lastParentRect = parent.rect;
    }

    private void AlignSidebarButtons(RectTransform root)
    {
        string[] names = { "SideSettingsButton", "BottomMailButton", "BottomNoticeButton" };
        float offset = 0f;
        foreach (string name in names)
        {
            RectTransform button = root.Find("MainBookPage/" + name) as RectTransform;
            if (button != null && controlPositions.TryGetValue(button, out Vector2 original))
                offset = Mathf.Min(offset, button.anchoredPosition.y - original.y);
        }
        foreach (string name in names)
        {
            RectTransform button = root.Find("MainBookPage/" + name) as RectTransform;
            if (button != null && controlPositions.TryGetValue(button, out Vector2 original))
                button.anchoredPosition = new Vector2(button.anchoredPosition.x, original.y + offset);
        }
    }

    public static Rect ViewportRect(RectTransform viewport, Rect normalized)
    {
        float left = Mathf.Clamp01(normalized.xMin), bottom = Mathf.Clamp01(normalized.yMin);
        float right = Mathf.Clamp01(normalized.xMax), top = Mathf.Clamp01(normalized.yMax);
        if (right <= left || top <= bottom) return viewport.rect;
        return new Rect(viewport.rect.xMin + left * viewport.rect.width, viewport.rect.yMin + bottom * viewport.rect.height,
            (right - left) * viewport.rect.width, (top - bottom) * viewport.rect.height);
    }

    public static Rect BoundsInViewport(RectTransform rectangle, RectTransform viewport)
    {
        Vector3[] corners = new Vector3[4];
        rectangle.GetWorldCorners(corners);
        Vector2 minimum = viewport.InverseTransformPoint(corners[0]);
        Vector2 maximum = minimum;
        foreach (Vector3 corner in corners)
        {
            Vector2 local = viewport.InverseTransformPoint(corner);
            minimum = Vector2.Min(minimum, local);
            maximum = Vector2.Max(maximum, local);
        }
        return Rect.MinMaxRect(minimum.x, minimum.y, maximum.x, maximum.y);
    }

    public static void KeepControlsVisible(RectTransform root, RectTransform viewport, Rect safe, Rect capsule,
        Dictionary<RectTransform, Vector2> positions, Transform centeredDialogCard = null)
    {
        Rect available = ViewportRect(viewport, safe);
        Rect blocked = capsule.width > 0f ? ViewportRect(viewport, capsule) : Rect.zero;
        foreach (Selectable control in root.GetComponentsInChildren<Selectable>(true))
        {
            RectTransform rectangle = control.transform as RectTransform;
            if (rectangle == null || !control.gameObject.activeInHierarchy || control.GetComponentInParent<ScrollRect>() != null) continue;
            if (centeredDialogCard != null && rectangle.IsChildOf(centeredDialogCard)) continue;
            if (!positions.TryGetValue(rectangle, out Vector2 original))
                positions.Add(rectangle, rectangle.anchoredPosition);
            else rectangle.anchoredPosition = original;
            Rect bounds = BoundsInViewport(rectangle, viewport);
            Vector2 offset = Vector2.zero;
            if (bounds.width <= available.width)
                offset.x = bounds.xMin < available.xMin ? available.xMin - bounds.xMin : Mathf.Min(0f, available.xMax - bounds.xMax);
            if (bounds.height <= available.height)
                offset.y = bounds.yMin < available.yMin ? available.yMin - bounds.yMin : Mathf.Min(0f, available.yMax - bounds.yMax);
            bounds.position += offset;
            if (blocked.width > 0f && bounds.Overlaps(blocked)) offset.y += blocked.yMin - bounds.yMax;
            Vector3 worldOffset = viewport.TransformVector(new Vector3(offset.x, offset.y, 0f));
            rectangle.anchoredPosition += (Vector2)rectangle.parent.InverseTransformVector(worldOffset);
        }
    }
}
