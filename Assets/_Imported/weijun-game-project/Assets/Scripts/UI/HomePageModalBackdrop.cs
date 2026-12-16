using UnityEngine;
using UnityEngine.UI;

[DefaultExecutionOrder(100)]
[DisallowMultipleComponent]
[RequireComponent(typeof(Image))]
public sealed class HomePageModalBackdrop : MonoBehaviour
{
    private RectTransform viewport;
    private Image source;
    private Image shade;
    private RectTransform dialogCard;
    private Vector3 dialogScale;

    public RectTransform DialogCard => dialogCard;

    public static bool IsModalRoot(RectTransform rectangle)
    {
        if (rectangle == null) return false;
        if (rectangle.GetComponent<HomePageModalBackdrop>() != null) return true;
        Image image = rectangle.GetComponent<Image>();
        if (image == null || image.sprite != null) return false;
        return rectangle.name == "Dimmer" || (rectangle.anchorMin == Vector2.zero
            && rectangle.anchorMax == Vector2.one && image.raycastTarget && image.color.a > 0f && image.color.a < 1f);
    }

    public void Configure(RectTransform targetViewport)
    {
        viewport = targetViewport;
        Canvas canvas = GetComponentInParent<Canvas>();
        if (canvas != null && canvas.rootCanvas.transform is RectTransform canvasRect) viewport = canvasRect;
        source = GetComponent<Image>();
        source.color = HomePageScenePanel.DialogBackdropColor;
        if (shade == null)
        {
            GameObject surface = new GameObject("FullScreenShade", typeof(RectTransform), typeof(Image));
            surface.layer = gameObject.layer;
            surface.transform.SetParent(transform, false);
            surface.transform.SetAsFirstSibling();
            shade = surface.GetComponent<Image>();
            shade.maskable = false;
        }
        Button button = GetComponent<Button>();
        if (button != null && button.targetGraphic == source)
        {
            button.targetGraphic = shade;
            button.transition = Selectable.Transition.None;
        }
        source.enabled = false;
        Refresh();
    }

    public void FitDialog(Rect safe, Rect capsule)
    {
        if (viewport == null || name == "Dimmer") return;
        if (dialogCard == null)
        {
            foreach (Transform child in transform)
            {
                RectTransform rectangle = child as RectTransform;
                if (rectangle == null || rectangle == shade.rectTransform
                    || rectangle.rect.width < 100f || rectangle.rect.height < 100f) continue;
                if (dialogCard != null) { dialogCard = null; return; }
                dialogCard = rectangle;
            }
            if (dialogCard == null) return;
            dialogScale = dialogCard.localScale;
        }
        if (dialogCard.GetComponent<EquipmentBreakthroughPanelFit>() != null) return;
        dialogCard.localScale = dialogScale;
        Rect available = HomePageBookLayout.ViewportRect(viewport, safe);
        if (capsule.width > 0f)
        {
            Rect blocked = HomePageBookLayout.ViewportRect(viewport, capsule);
            if (available.Overlaps(blocked) && blocked.yMin > available.yMin) available.yMax = blocked.yMin;
        }
        float margin = 24f * Mathf.Min(viewport.rect.width / 1920f, viewport.rect.height / 1080f);
        Rect bounds = HomePageBookLayout.BoundsInViewport(dialogCard, viewport);
        float scale = Mathf.Min(1f, (available.width - margin * 2f) / bounds.width,
            (available.height - margin * 2f) / bounds.height);
        dialogCard.localScale = dialogScale * Mathf.Max(.01f, scale);
        bounds = HomePageBookLayout.BoundsInViewport(dialogCard, viewport);
        Vector3 offset = viewport.TransformVector(available.center - bounds.center);
        dialogCard.anchoredPosition += (Vector2)dialogCard.parent.InverseTransformVector(offset);
    }

    private void OnEnable()
    {
        Refresh();
    }

    private void LateUpdate()
    {
        Refresh();
    }

    public void Refresh()
    {
        if (viewport == null || source == null || shade == null) return;
        RectTransform container = (RectTransform)transform;
        Rect bounds = HomePageBookLayout.BoundsInViewport(viewport, container);
        RectTransform rectangle = shade.rectTransform;
        rectangle.anchorMin = rectangle.anchorMax = rectangle.pivot = new Vector2(.5f, .5f);
        rectangle.sizeDelta = bounds.size;
        rectangle.anchoredPosition = bounds.center - container.rect.center;
        shade.color = source.color;
        shade.raycastTarget = source.raycastTarget;
    }
}
