using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class SummonBroadcastViewport : MonoBehaviour
{
    private Image banner;
    private RectTransform viewport;

    public void Configure(Image image, RectTransform textViewport)
    {
        banner = image;
        viewport = textViewport;
        Refresh();
    }

    private void LateUpdate() => Refresh();
    private void OnRectTransformDimensionsChange() => Refresh();

    public void Refresh()
    {
        if (banner == null || viewport == null) return;
        RectTransform rectangle = banner.rectTransform;
        Rect artwork = banner.GetPixelAdjustedRect();
        Sprite sprite = banner.overrideSprite;
        if (sprite != null && banner.preserveAspect && artwork.width > 0f && artwork.height > 0f)
        {
            float ratio = sprite.rect.width / sprite.rect.height;
            Vector2 size = artwork.size;
            if (ratio > size.x / size.y) size.y = size.x / ratio;
            else size.x = size.y * ratio;
            artwork.position += Vector2.Scale(artwork.size - size, rectangle.pivot);
            artwork.size = size;
        }

        ScreenSpaceIconAspect aspect = banner.GetComponent<ScreenSpaceIconAspect>();
        if (aspect != null && aspect.isActiveAndEnabled)
        {
            float horizontal = rectangle.TransformVector(Vector3.right).magnitude;
            float vertical = rectangle.TransformVector(Vector3.up).magnitude;
            float scale = Mathf.Min(horizontal, vertical);
            if (scale > 0f)
            {
                Vector2 center = artwork.center;
                artwork.size = Vector2.Scale(artwork.size, new Vector2(scale / horizontal, scale / vertical));
                artwork.center = center;
            }
        }

        Vector2 minimum = artwork.min + Vector2.Scale(artwork.size, new Vector2(.225f, .325f));
        Vector2 maximum = artwork.min + Vector2.Scale(artwork.size, new Vector2(.90f, .65f));
        Vector2 position = (minimum + maximum) * .5f;
        Vector2 sizeDelta = maximum - minimum;
        if (viewport.anchorMin != rectangle.pivot) viewport.anchorMin = rectangle.pivot;
        if (viewport.anchorMax != rectangle.pivot) viewport.anchorMax = rectangle.pivot;
        if (viewport.pivot != Vector2.one * .5f) viewport.pivot = Vector2.one * .5f;
        if (viewport.anchoredPosition != position) viewport.anchoredPosition = position;
        if (viewport.sizeDelta != sizeDelta) viewport.sizeDelta = sizeDelta;
    }
}
