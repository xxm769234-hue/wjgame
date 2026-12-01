using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class PlayerFeatureButton : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler
{
    private Button button;
    private string featureCode;
    private CanvasGroup gate;
    private float nextVisualRefresh;
    private GameObject hintObject;
    private TMP_Text hintText;
    private float hintUntil;
    private readonly Dictionary<Graphic, Color> textColors = new Dictionary<Graphic, Color>();
    private readonly List<PlayerFeatureGrayGraphic> images = new List<PlayerFeatureGrayGraphic>();

    public static void Bind(Button target, string code)
    {
        if (target == null || !Application.isPlaying) return;
        PlayerFeatureButton binding = target.GetComponent<PlayerFeatureButton>();
        if (binding == null) binding = target.gameObject.AddComponent<PlayerFeatureButton>();
        binding.button = target;
        binding.featureCode = code;
        if (binding.gate == null) binding.gate = target.gameObject.AddComponent<CanvasGroup>();
        binding.Apply();
    }

    private void OnEnable()
    {
        PlayerFeatureAccess.Changed += Apply;
        Apply();
    }

    private void OnDisable()
    {
        PlayerFeatureAccess.Changed -= Apply;
        HideHint();
    }

    private void OnDestroy()
    {
        if (hintObject != null) Destroy(hintObject);
    }

    private void LateUpdate()
    {
        if (hintObject != null && hintObject.activeSelf && Time.unscaledTime >= hintUntil) HideHint();
        if (Time.unscaledTime < nextVisualRefresh) return;
        nextVisualRefresh = Time.unscaledTime + .25f;
        Apply();
    }

    private void Apply()
    {
        if (button == null || gate == null || string.IsNullOrEmpty(featureCode)) return;
        bool locked = !PlayerFeatureAccess.IsUnlocked(featureCode);
        gate.interactable = !locked;
        gate.alpha = locked ? .65f : 1f;
        if (locked)
        {
            foreach (Graphic graphic in button.GetComponentsInChildren<Graphic>(true))
            {
                if (graphic is Image || graphic is RawImage)
                {
                    PlayerFeatureGrayGraphic effect = graphic.GetComponent<PlayerFeatureGrayGraphic>();
                    if (effect == null) effect = graphic.gameObject.AddComponent<PlayerFeatureGrayGraphic>();
                    if (!images.Contains(effect)) images.Add(effect);
                    effect.SetGray(true);
                }
                else
                {
                    if (!textColors.ContainsKey(graphic)) textColors.Add(graphic, graphic.color);
                    Color original = textColors[graphic];
                    graphic.color = new Color(original.grayscale, original.grayscale, original.grayscale, original.a);
                }
            }
        }
        else
        {
            HideHint();
            foreach (PlayerFeatureGrayGraphic effect in images)
                if (effect != null) effect.SetGray(false);
            foreach (KeyValuePair<Graphic, Color> entry in textColors)
                if (entry.Key != null) entry.Key.color = entry.Value;
            textColors.Clear();
        }
    }

    public void OnPointerEnter(PointerEventData eventData) => ShowHint();
    public void OnPointerDown(PointerEventData eventData) => ShowHint();
    public void OnPointerExit(PointerEventData eventData) => HideHint();

    private void HideHint()
    {
        if (hintObject != null) hintObject.SetActive(false);
    }

    private void ShowHint()
    {
        if (button == null || PlayerFeatureAccess.IsUnlocked(featureCode)) return;
        Canvas canvas = GetComponentInParent<Canvas>();
        if (canvas == null) return;
        RectTransform canvasRect = canvas.rootCanvas.transform as RectTransform;
        if (canvasRect == null) return;
        if (hintObject == null)
        {
            hintObject = new GameObject("Feature Unlock Hint", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            hintObject.transform.SetParent(canvasRect, false);
            Image background = hintObject.GetComponent<Image>();
            background.color = new Color(1f, .96f, .85f, .98f);
            background.raycastTarget = false;
            hintText = new GameObject("Reason", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI)).GetComponent<TMP_Text>();
            hintText.transform.SetParent(hintObject.transform, false);
            TMP_Text label = button.GetComponentInChildren<TMP_Text>(true);
            if (label != null) hintText.font = label.font;
            hintText.fontSize = 18f;
            hintText.color = new Color(.30f, .16f, .11f, 1f);
            hintText.alignment = TextAlignmentOptions.Center;
            hintText.enableWordWrapping = true;
            hintText.richText = false;
            hintText.raycastTarget = false;
            hintText.rectTransform.anchorMin = Vector2.zero;
            hintText.rectTransform.anchorMax = Vector2.one;
            hintText.rectTransform.offsetMin = new Vector2(12f, 8f);
            hintText.rectTransform.offsetMax = new Vector2(-12f, -8f);
        }
        hintText.text = PlayerFeatureAccess.LockedReason(featureCode);
        RectTransform hintRect = hintObject.GetComponent<RectTransform>();
        float width = Mathf.Min(420f, canvasRect.rect.width - 24f);
        float height = Mathf.Clamp(hintText.GetPreferredValues(hintText.text, width - 24f, 0f).y + 16f, 42f, 180f);
        hintRect.anchorMin = hintRect.anchorMax = new Vector2(.5f, .5f);
        hintRect.sizeDelta = new Vector2(width, height);
        Vector3 center = canvasRect.InverseTransformPoint(button.transform.TransformPoint(button.GetComponent<RectTransform>().rect.center));
        float halfWidth = canvasRect.rect.width * .5f;
        float halfHeight = canvasRect.rect.height * .5f;
        hintRect.anchoredPosition = new Vector2(
            Mathf.Clamp(center.x, -halfWidth + width * .5f + 8f, halfWidth - width * .5f - 8f),
            Mathf.Clamp(center.y + 65f, -halfHeight + height * .5f + 8f, halfHeight - height * .5f - 8f));
        hintRect.SetAsLastSibling();
        hintObject.SetActive(true);
        hintUntil = Time.unscaledTime + 5f;
    }
}

public sealed class PlayerFeatureGrayGraphic : MonoBehaviour, IMaterialModifier
{
    private static Shader grayShader;
    private bool gray;
    private Material material;
    private Graphic graphic;

    public void SetGray(bool value)
    {
        if (gray == value) return;
        gray = value;
        if (graphic == null) graphic = GetComponent<Graphic>();
        if (graphic != null) graphic.SetMaterialDirty();
    }

    public Material GetModifiedMaterial(Material original)
    {
        if (!gray || !isActiveAndEnabled || original == null) return original;
        if (grayShader == null) grayShader = GameContent.Load<Shader>("UI/PlayerFeatureGray");
        if (grayShader == null) return original;
        if (material == null) material = new Material(grayShader) { hideFlags = HideFlags.HideAndDontSave };
        material.CopyPropertiesFromMaterial(original);
        return material;
    }

    private void OnDisable()
    {
        if (graphic != null) graphic.SetMaterialDirty();
    }

    private void OnDestroy()
    {
        if (material != null) Destroy(material);
    }
}
