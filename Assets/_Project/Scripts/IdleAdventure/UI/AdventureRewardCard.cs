using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public static class AdventureRewardCard
{
    public static readonly Color ChanceColor = new Color(.43f, 1f, .32f, 1f);
    private static Sprite probabilityBackdrop;

    public static RectTransform Create(Transform parent, AdventureRewardPresentation.PreviewItem item, Action clicked)
    {
        var card = Rect("Reward " + item.reward.AssetIdentity, parent);
        var frame = Image("Frame", card, AdventureRewardPresentation.QualityFrame(item.reward.ResolvedQuality));
        frame.raycastTarget = true;
        frame.preserveAspect = true;
        var button = frame.gameObject.AddComponent<Button>();
        button.targetGraphic = frame;
        button.onClick.AddListener(() => clicked());
        var icon = Image("Icon", frame.transform, AdventureRewardPresentation.Icon(item.reward));
        Stretch(icon.rectTransform);
        icon.rectTransform.anchorMin = new Vector2(.10f, .10f);
        icon.rectTransform.anchorMax = new Vector2(.90f, .90f);
        icon.preserveAspect = true;
        var probabilityBack = Image("Probability Back", frame.transform, ProbabilityBackdrop());
        probabilityBack.type = UnityEngine.UI.Image.Type.Sliced;
        probabilityBack.color = new Color(0, 0, 0, item.scope == "EVERY_CLEAR" ? .97f : .92f);
        probabilityBack.gameObject.SetActive(item.HasChance);
        var probability = Label("Probability", frame.transform, item.ProbabilityBadge, ChanceColor);
        probability.alignment = TextAlignmentOptions.MidlineLeft;
        probability.gameObject.SetActive(item.HasChance);
        return card;
    }

    public static float Height(float size) => size * (100f / 72f);

    public static void Resize(RectTransform card, float size)
    {
        card.sizeDelta = new Vector2(size, Height(size));
        float scale = size / 72f;
        var frame = (RectTransform)card.Find("Frame");
        Place(frame, Vector2.zero, Vector2.zero, new Vector2(size, size));
        var probability = frame.Find("Probability").GetComponent<TMP_Text>();
        float chanceWidth = Mathf.Min(size, Mathf.Max(42 * scale, probability.text.Length * 10.5f * scale + 12 * scale));
        Place((RectTransform)frame.Find("Probability Back"), new Vector2(0, 1), new Vector2(0, -1 * scale), new Vector2(chanceWidth, 28 * scale));
        Place(probability.rectTransform, new Vector2(0, 1), new Vector2(4 * scale, -1 * scale), new Vector2(chanceWidth - 8 * scale, 24 * scale));
        probability.fontSize = probability.fontSizeMax = 21 * scale;
        probability.fontSizeMin = 13 * scale;
    }

    private static Sprite ProbabilityBackdrop()
    {
        if (probabilityBackdrop != null) return probabilityBackdrop;
        const int width = 64, height = 32;
        var texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
        {
            name = "Reward Probability Soft Backdrop",
            hideFlags = HideFlags.HideAndDontSave,
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };
        var pixels = new Color32[width * height];
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            float horizontal = Mathf.SmoothStep(0, 1, Mathf.Min(x, width - 1 - x) / 4f);
            float vertical = Mathf.SmoothStep(0, 1, Mathf.Min(y, height - 1 - y) / 4f);
            pixels[y * width + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(255 * horizontal * vertical));
        }
        texture.SetPixels32(pixels);
        texture.Apply(false);
        probabilityBackdrop = Sprite.Create(texture, new Rect(0, 0, width, height), new Vector2(.5f, .5f), 100, 0,
            SpriteMeshType.FullRect, new Vector4(8, 8, 8, 8));
        probabilityBackdrop.name = texture.name;
        probabilityBackdrop.hideFlags = HideFlags.HideAndDontSave;
        return probabilityBackdrop;
    }

    private static void Place(RectTransform rect, Vector2 corner, Vector2 offset, Vector2 size)
    {
        rect.anchorMin = rect.anchorMax = rect.pivot = corner;
        rect.anchoredPosition = offset;
        rect.sizeDelta = size;
    }

    private static RectTransform Rect(string name, Transform parent)
    {
        var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        return rect;
    }

    private static Image Image(string name, Transform parent, Sprite sprite)
    {
        var image = Rect(name, parent).gameObject.AddComponent<Image>();
        image.sprite = sprite;
        image.raycastTarget = false;
        return image;
    }

    private static TMP_Text Label(string name, Transform parent, string value, Color color)
    {
        var label = Rect(name, parent).gameObject.AddComponent<TextMeshProUGUI>();
        label.font = RuntimeFontAssetProvider.Resolve();
        label.text = value;
        label.color = color;
        label.fontStyle = FontStyles.Bold;
        label.richText = false;
        label.enableWordWrapping = false;
        label.enableAutoSizing = true;
        label.raycastTarget = false;
        return label;
    }

    private static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
    }
}
