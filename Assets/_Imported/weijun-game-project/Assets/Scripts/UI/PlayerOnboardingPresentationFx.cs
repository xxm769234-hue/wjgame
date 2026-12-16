using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 新手引导的表现层动效：面板出入场、遮罩渐变、目标高亮呼吸与波纹、图形箭头、步骤进度点、网络异常轻提示。
/// 只负责「怎么显示」，不持有也不修改引导状态；由 PlayerOnboardingManager 每帧驱动。
/// </summary>
internal sealed class PlayerOnboardingPresentationFx
{
    internal delegate TMP_Text TextFactory(string objectName, Transform parent, float fontSize, TextAlignmentOptions alignment);

    private const float ShowDuration = 0.22f;
    private const float StepSwapDuration = 0.18f;
    private const float HideDuration = 0.14f;
    private const float BackdropFadeSpeed = 4.5f;   // 每秒 alpha 变化量
    private const float ToastSlideDuration = 0.25f;

    private static readonly Color Gold = new Color(0.96f, 0.78f, 0.36f, 1f);
    private static readonly Color Teal = new Color(0.20f, 0.39f, 0.43f, 1f);
    private static readonly Color Brown = new Color(0.29f, 0.21f, 0.13f, 1f);
    private static readonly Color Paper = new Color(0.98f, 0.95f, 0.86f, 0.98f);

    private GameObject overlayObject;
    private Image overlayImage;
    private RectTransform panelRect;
    private CanvasGroup panelGroup;
    private Image highlight;
    private Image ripple;
    private TMP_Text arrowText;
    private Image arrowImage;
    private TMP_Text stepText;
    private TextFactory createText;

    private bool wasVisible;
    private float showT = 1f;
    private float swapT = 1f;
    private string lastIdentity;
    private Color backdropTarget = Color.clear;
    private Color backdropCurrent = Color.clear;

    private GameObject ghost;
    private CanvasGroup ghostGroup;
    private float ghostT;

    private RectTransform dotsRoot;
    private readonly List<Image> dots = new List<Image>();
    private int dotsSequence;
    private int dotsTotal;
    private bool dotsCompact;

    private RectTransform toastRect;
    private CanvasGroup toastGroup;
    private TMP_Text toastText;
    private Button toastRetryButton;
    private bool toastVisible;
    private float toastT;

    internal bool IsBound => overlayObject != null && panelRect != null;
    internal bool HasArrowGraphic => arrowImage != null;
    internal bool ShowsProgressDots => dotsRoot != null && dotsRoot.gameObject.activeSelf;
    internal bool ToastVisible => toastVisible;

    internal void Bind(GameObject overlay, Image overlayBackdrop, RectTransform panel, Image targetHighlight,
        TMP_Text targetArrow, TMP_Text stepLabel, TextFactory textFactory)
    {
        overlayObject = overlay;
        overlayImage = overlayBackdrop;
        panelRect = panel;
        highlight = targetHighlight;
        arrowText = targetArrow;
        stepText = stepLabel;
        createText = textFactory;
        if (panelRect == null || overlayObject == null) return;

        panelGroup = panelRect.GetComponent<CanvasGroup>();
        if (panelGroup == null) panelGroup = panelRect.gameObject.AddComponent<CanvasGroup>();
        panelGroup.alpha = 1f;

        if (highlight != null && ripple == null)
        {
            GameObject rippleObject = new GameObject("TargetRipple", typeof(RectTransform), typeof(Image));
            rippleObject.layer = overlayObject.layer;
            rippleObject.transform.SetParent(overlayObject.transform, false);
            rippleObject.transform.SetSiblingIndex(highlight.transform.GetSiblingIndex());
            ripple = rippleObject.GetComponent<Image>();
            ripple.sprite = OutlineSprite();
            ripple.type = Image.Type.Sliced;
            ripple.raycastTarget = false;
            ripple.color = Color.clear;
            rippleObject.SetActive(false);
        }

        if (arrowText != null && arrowImage == null)
        {
            GameObject arrowObject = new GameObject("ArrowGraphic", typeof(RectTransform), typeof(Image), typeof(Shadow));
            arrowObject.layer = arrowText.gameObject.layer;
            RectTransform arrowRect = arrowObject.GetComponent<RectTransform>();
            arrowRect.SetParent(arrowText.transform, false);
            arrowRect.anchorMin = Vector2.zero;
            arrowRect.anchorMax = Vector2.one;
            arrowRect.offsetMin = Vector2.zero;
            arrowRect.offsetMax = Vector2.zero;
            arrowImage = arrowObject.GetComponent<Image>();
            Sprite arrowArt = GameContent.Load<Sprite>(ArrowUpPath);   // 现有的箭头图标，自带描边
            arrowImage.sprite = arrowArt != null ? arrowArt : ArrowSprite();
            arrowImage.color = arrowArt != null ? Color.white : Gold;
            arrowImage.preserveAspect = true;
            arrowImage.raycastTarget = false;
            Shadow shadow = arrowObject.GetComponent<Shadow>();
            shadow.effectColor = new Color(Brown.r, Brown.g, Brown.b, arrowArt != null ? 0.35f : 0.75f);
            shadow.effectDistance = new Vector2(0f, -2.5f);
            arrowText.text = string.Empty;
        }
    }

    // ------------------------------------------------------------------ 遮罩

    /// <summary>记录遮罩的目标颜色，返回当前帧应显示的颜色（由 Tick 渐变过去）。</summary>
    internal Color ResolveBackdrop(Color target)
    {
        backdropTarget = target;
        if (backdropCurrent.a <= 0.001f) backdropCurrent = new Color(target.r, target.g, target.b, 0f);
        return backdropCurrent;
    }

    /// <summary>挖洞遮罩（四块输入挡板）的颜色：跟随面板入场一起淡入。</summary>
    internal Color Shade(Color shade)
    {
        return new Color(shade.r, shade.g, shade.b, shade.a * EaseOutCubic(showT));
    }

    // ------------------------------------------------------------------ 箭头

    /// <summary>箭头沿「远离目标」方向来回弹动的额外偏移量（像素）。</summary>
    internal static float ArrowBob()
    {
        return 4f + 9f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * 4.6f));
    }

    // ------------------------------------------------------------------ 进度点

    /// <summary>total &gt; 0 时用进度点代替「第 N 步」文字；否则隐藏进度点。</summary>
    internal void SetProgress(int sequence, int total)
    {
        if (stepText == null) return;
        if (total <= 0 || sequence <= 0 || sequence > total)
        {
            if (dotsRoot != null) dotsRoot.gameObject.SetActive(false);
            dotsTotal = 0;
            return;
        }

        if (dotsRoot == null)
        {
            GameObject root = new GameObject("StepDots", typeof(RectTransform));
            root.layer = stepText.gameObject.layer;
            dotsRoot = root.GetComponent<RectTransform>();
            dotsRoot.SetParent(stepText.transform, false);
            dotsRoot.anchorMin = Vector2.zero;
            dotsRoot.anchorMax = Vector2.one;
            dotsRoot.offsetMin = Vector2.zero;
            dotsRoot.offsetMax = Vector2.zero;
        }
        while (dots.Count < total)
        {
            GameObject dotObject = new GameObject("Dot" + (dots.Count + 1), typeof(RectTransform), typeof(Image));
            dotObject.layer = dotsRoot.gameObject.layer;
            dotObject.transform.SetParent(dotsRoot, false);
            Image dot = dotObject.GetComponent<Image>();
            dot.sprite = CircleSprite();
            dot.raycastTarget = false;
            dots.Add(dot);
        }

        dotsRoot.gameObject.SetActive(true);
        bool changed = dotsSequence != sequence || dotsTotal != total;
        dotsSequence = sequence;
        dotsTotal = total;
        if (changed) LayoutDots();
    }

    private void LayoutDots()
    {
        if (dotsRoot == null || dotsTotal <= 0) return;
        float size = dotsCompact ? 7f : 11f;
        float gap = dotsCompact ? 4f : 9f;
        float totalWidth = dotsTotal * size + (dotsTotal - 1) * gap;
        for (int index = 0; index < dots.Count; index++)
        {
            Image dot = dots[index];
            bool used = index < dotsTotal;
            dot.gameObject.SetActive(used);
            if (!used) continue;
            RectTransform rect = dot.rectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(size, size);
            rect.anchoredPosition = new Vector2(-totalWidth * 0.5f + size * 0.5f + index * (size + gap), 0f);
            int step = index + 1;
            dot.color = step < dotsSequence ? Teal
                : step == dotsSequence ? new Color(0.80f, 0.42f, 0.16f, 1f)
                : new Color(Brown.r, Brown.g, Brown.b, 0.26f);
            rect.localScale = Vector3.one;
        }
    }

    // ------------------------------------------------------------------ 出场残影

    /// <summary>在面板被隐藏前调用：留一个不可交互的残影淡出，避免面板瞬间消失。</summary>
    internal void PlayHide()
    {
        if (!IsBound || !overlayObject.activeInHierarchy || !panelRect.gameObject.activeInHierarchy) return;
        Transform canvas = overlayObject.transform.parent;
        if (canvas == null) return;
        DestroyGhost();

        ghost = new GameObject("OnboardingHideGhost", typeof(RectTransform), typeof(CanvasGroup));
        ghost.layer = overlayObject.layer;
        RectTransform ghostRect = ghost.GetComponent<RectTransform>();
        ghostRect.SetParent(canvas, false);
        ghostRect.anchorMin = Vector2.zero;
        ghostRect.anchorMax = Vector2.one;
        ghostRect.offsetMin = Vector2.zero;
        ghostRect.offsetMax = Vector2.zero;
        ghostGroup = ghost.GetComponent<CanvasGroup>();
        ghostGroup.blocksRaycasts = false;
        ghostGroup.interactable = false;

        if (backdropCurrent.a > 0.01f)
        {
            GameObject shadeObject = new GameObject("Shade", typeof(RectTransform), typeof(Image));
            RectTransform shadeRect = shadeObject.GetComponent<RectTransform>();
            shadeRect.SetParent(ghostRect, false);
            shadeRect.anchorMin = Vector2.zero;
            shadeRect.anchorMax = Vector2.one;
            shadeRect.offsetMin = Vector2.zero;
            shadeRect.offsetMax = Vector2.zero;
            Image shade = shadeObject.GetComponent<Image>();
            shade.color = backdropCurrent;
            shade.raycastTarget = false;
        }

        GameObject panelCopy = UnityEngine.Object.Instantiate(panelRect.gameObject, ghostRect, false);
        panelCopy.name = "PanelGhost";
        foreach (Selectable selectable in panelCopy.GetComponentsInChildren<Selectable>(true)) selectable.enabled = false;
        foreach (ScrollRect scroll in panelCopy.GetComponentsInChildren<ScrollRect>(true)) scroll.enabled = false;
        CanvasGroup copyGroup = panelCopy.GetComponent<CanvasGroup>();
        if (copyGroup != null) copyGroup.alpha = 1f;
        ghostT = 0f;
    }

    internal void DestroyGhost()
    {
        if (ghost != null)
        {
            ghost.SetActive(false);
            UnityEngine.Object.Destroy(ghost);
        }
        ghost = null;
        ghostGroup = null;
    }

    // ------------------------------------------------------------------ 轻提示

    /// <summary>屏幕顶部的非阻塞提示条，用于网络异常等「可以先不管」的状态。</summary>
    internal void ShowToast(string message, bool canRetry, Action onRetry, Action onClose)
    {
        if (!IsBound) return;
        Transform canvas = overlayObject.transform.parent;
        if (canvas == null || createText == null) return;
        if (toastRect == null) BuildToast(canvas, onRetry, onClose);
        toastRect.SetAsLastSibling();
        toastText.text = message;
        toastRetryButton.gameObject.SetActive(canRetry);
        toastRetryButton.interactable = true;
        if (!toastVisible)
        {
            toastVisible = true;
            toastT = 0f;
            toastRect.gameObject.SetActive(true);
            ApplyToast();
        }
    }

    /// <summary>点了「重试」之后的即时反馈，等查询结果回来再决定收起还是重新提示。</summary>
    internal void SetToastBusy(string message)
    {
        if (!toastVisible || toastText == null) return;
        toastText.text = message;
        toastRetryButton.interactable = false;
    }

    internal void HideToast()
    {
        if (!toastVisible) return;
        toastVisible = false;
    }

    private void BuildToast(Transform canvas, Action onRetry, Action onClose)
    {
        GameObject toastObject = new GameObject("OnboardingToast", typeof(RectTransform), typeof(Image), typeof(CanvasGroup));
        toastObject.layer = overlayObject.layer;
        toastRect = toastObject.GetComponent<RectTransform>();
        toastRect.SetParent(canvas, false);
        toastRect.anchorMin = toastRect.anchorMax = new Vector2(0.5f, 1f);
        toastRect.pivot = new Vector2(0.5f, 1f);
        toastRect.sizeDelta = new Vector2(620f, 60f);
        Image background = toastObject.GetComponent<Image>();
        Sprite plaque = PlaqueSliced();   // 现有的米色牌匾按钮图，九宫格拉成长条
        background.sprite = plaque != null ? plaque : PillSprite();
        background.type = Image.Type.Sliced;
        background.pixelsPerUnitMultiplier = plaque != null ? 3f : 1f;
        background.color = plaque != null ? Color.white : Paper;
        background.raycastTarget = true;
        toastGroup = toastObject.GetComponent<CanvasGroup>();

        GameObject frameObject = new GameObject("Frame", typeof(RectTransform), typeof(Image));
        frameObject.SetActive(plaque == null);   // 牌匾图自带描边
        RectTransform frameRect = frameObject.GetComponent<RectTransform>();
        frameRect.SetParent(toastRect, false);
        frameRect.anchorMin = Vector2.zero;
        frameRect.anchorMax = Vector2.one;
        frameRect.offsetMin = Vector2.zero;
        frameRect.offsetMax = Vector2.zero;
        Image frame = frameObject.GetComponent<Image>();
        frame.sprite = OutlineSprite();
        frame.type = Image.Type.Sliced;
        frame.color = new Color(0.48f, 0.36f, 0.18f, 0.8f);
        frame.raycastTarget = false;

        GameObject dotObject = new GameObject("StatusDot", typeof(RectTransform), typeof(Image));
        RectTransform dotRect = dotObject.GetComponent<RectTransform>();
        dotRect.SetParent(toastRect, false);
        dotRect.anchorMin = dotRect.anchorMax = new Vector2(0f, 0.5f);
        dotRect.pivot = new Vector2(0.5f, 0.5f);
        dotRect.anchoredPosition = new Vector2(34f, 0f);
        dotRect.sizeDelta = new Vector2(12f, 12f);
        Image statusDot = dotObject.GetComponent<Image>();
        statusDot.sprite = CircleSprite();
        statusDot.color = new Color(0.80f, 0.42f, 0.16f, 1f);
        statusDot.raycastTarget = false;

        toastText = createText("Message", toastRect, 21f, TextAlignmentOptions.MidlineLeft);
        toastText.color = Brown;
        toastText.enableWordWrapping = false;
        toastText.enableAutoSizing = true;
        toastText.fontSizeMin = 15f;
        toastText.fontSizeMax = 21f;
        toastText.overflowMode = TextOverflowModes.Ellipsis;
        RectTransform textRect = toastText.rectTransform;
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.offsetMin = new Vector2(54f, 6f);
        textRect.offsetMax = new Vector2(-204f, -6f);

        toastRetryButton = BuildToastButton("RetryButton", "重试", new Vector2(-140f, 0f), new Vector2(112f, 36f), Teal, new Color(1f, 0.96f, 0.85f, 1f));
        if (onRetry != null) toastRetryButton.onClick.AddListener(() => onRetry());
        Button close = BuildToastButton("CloseButton", "收起", new Vector2(-46f, 0f), new Vector2(64f, 40f), new Color(0f, 0f, 0f, 0f), Brown);
        if (onClose != null) close.onClick.AddListener(() => onClose());
        toastObject.SetActive(false);
    }

    private Button BuildToastButton(string objectName, string label, Vector2 position, Vector2 size, Color fill, Color textColor)
    {
        GameObject buttonObject = new GameObject(objectName, typeof(RectTransform), typeof(Image), typeof(Button));
        buttonObject.layer = toastRect.gameObject.layer;
        RectTransform rect = buttonObject.GetComponent<RectTransform>();
        rect.SetParent(toastRect, false);
        rect.anchorMin = rect.anchorMax = new Vector2(1f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
        Image image = buttonObject.GetComponent<Image>();
        Sprite primary = fill.a > 0.5f ? GameContent.Load<Sprite>(PrimaryButtonPath) : null;   // 实心按钮用现有的主按钮图
        image.sprite = primary != null ? primary : PillSprite();
        image.type = primary != null ? Image.Type.Simple : Image.Type.Sliced;
        image.color = primary != null ? Color.white : fill;
        Button button = buttonObject.GetComponent<Button>();
        button.targetGraphic = image;
        TMP_Text text = createText("Label", rect, 19f, TextAlignmentOptions.Center);
        text.text = label;
        text.color = textColor;
        text.enableWordWrapping = false;
        RectTransform textRect = text.rectTransform;
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.offsetMin = Vector2.zero;
        textRect.offsetMax = Vector2.zero;
        return button;
    }

    private void ApplyToast()
    {
        float eased = EaseOutCubic(toastT);
        toastGroup.alpha = eased;
        toastGroup.blocksRaycasts = toastVisible;
        toastRect.anchoredPosition = new Vector2(0f, Mathf.Lerp(70f, -22f, eased));
    }

    // ------------------------------------------------------------------ 每帧

    internal void Tick(float deltaTime, string identity, bool compact)
    {
        if (!IsBound) return;
        float time = Time.unscaledTime;
        bool visible = overlayObject.activeInHierarchy && panelRect.gameObject.activeInHierarchy;

        if (visible && !wasVisible)
        {
            showT = 0f;
            swapT = 1f;
            lastIdentity = identity;
            backdropCurrent = new Color(backdropTarget.r, backdropTarget.g, backdropTarget.b, 0f);
        }
        else if (visible && identity != lastIdentity)
        {
            lastIdentity = identity;
            swapT = 0f;   // 换步骤：内容轻轻重新浮现
        }
        wasVisible = visible;

        if (visible)
        {
            showT = Mathf.Min(1f, showT + deltaTime / ShowDuration);
            swapT = Mathf.Min(1f, swapT + deltaTime / StepSwapDuration);
            float swap = EaseOutCubic(swapT);
            panelGroup.alpha = Mathf.Min(EaseOutCubic(showT), 0.25f + 0.75f * swap);
            float scale = Mathf.LerpUnclamped(0.9f, 1f, EaseOutBack(showT)) * Mathf.Lerp(0.975f, 1f, swap);
            panelRect.localScale = new Vector3(scale, scale, 1f);

            backdropCurrent.r = backdropTarget.r;
            backdropCurrent.g = backdropTarget.g;
            backdropCurrent.b = backdropTarget.b;
            backdropCurrent.a = Mathf.MoveTowards(backdropCurrent.a, backdropTarget.a, BackdropFadeSpeed * deltaTime);
            if (overlayImage != null) overlayImage.color = backdropCurrent;

            TickHighlight(time);
            TickDots(time, compact);
        }
        else
        {
            backdropCurrent.a = 0f;
            if (ripple != null && ripple.gameObject.activeSelf) ripple.gameObject.SetActive(false);
        }

        if (ghost != null)
        {
            ghostT += deltaTime / HideDuration;
            if (ghostT >= 1f) DestroyGhost();
            else
            {
                ghostGroup.alpha = 1f - EaseOutCubic(ghostT);
                Transform panelGhost = ghost.transform.Find("PanelGhost");
                if (panelGhost != null)
                {
                    float scale = Mathf.Lerp(1f, 0.95f, ghostT);
                    panelGhost.localScale = new Vector3(scale, scale, 1f);
                }
            }
        }

        if (toastRect != null && toastRect.gameObject.activeSelf)
        {
            toastT = Mathf.MoveTowards(toastT, toastVisible ? 1f : 0f, deltaTime / ToastSlideDuration);
            ApplyToast();
            if (!toastVisible && toastT <= 0f) toastRect.gameObject.SetActive(false);
            else
            {
                Transform statusDot = toastRect.Find("StatusDot");
                if (statusDot != null)
                {
                    float pulse = 0.85f + 0.3f * Mathf.Abs(Mathf.Sin(time * 3f));
                    statusDot.localScale = new Vector3(pulse, pulse, 1f);
                }
            }
        }
    }

    private void TickHighlight(float time)
    {
        if (highlight == null) return;
        bool active = highlight.gameObject.activeInHierarchy;
        if (ripple != null && ripple.gameObject.activeSelf != active) ripple.gameObject.SetActive(active);
        if (!active)
        {
            highlight.rectTransform.localScale = Vector3.one;
            return;
        }

        // 高亮框轻微呼吸；外圈一道波纹向外扩散并淡出，把视线引到目标上
        float breathe = 1f + 0.03f * Mathf.Sin(time * 4.2f);
        highlight.rectTransform.localScale = new Vector3(breathe, breathe, 1f);
        if (ripple == null) return;
        RectTransform source = highlight.rectTransform;
        RectTransform rippleRect = ripple.rectTransform;
        rippleRect.anchorMin = source.anchorMin;
        rippleRect.anchorMax = source.anchorMax;
        rippleRect.pivot = source.pivot;
        rippleRect.anchoredPosition = source.anchoredPosition;
        float phase = Mathf.Repeat(time * 0.85f, 1f);
        rippleRect.sizeDelta = source.sizeDelta + Vector2.one * (10f + 54f * EaseOutCubic(phase));
        ripple.color = new Color(Gold.r, Gold.g, Gold.b, 0.85f * (1f - phase) * (1f - phase) * EaseOutCubic(showT));
    }

    private void TickDots(float time, bool compact)
    {
        if (dotsRoot == null || !dotsRoot.gameObject.activeSelf) return;
        if (compact != dotsCompact)
        {
            dotsCompact = compact;
            LayoutDots();
        }
        int current = dotsSequence - 1;
        if (current < 0 || current >= dots.Count) return;
        float pulse = 1.3f + 0.18f * Mathf.Sin(time * 4.2f);
        dots[current].rectTransform.localScale = new Vector3(pulse, pulse, 1f);
    }

    private static float EaseOutCubic(float t)
    {
        t = 1f - Mathf.Clamp01(t);
        return 1f - t * t * t;
    }

    private static float EaseOutBack(float t)
    {
        const float overshoot = 1.55f;
        t = Mathf.Clamp01(t) - 1f;
        return 1f + t * t * ((overshoot + 1f) * t + overshoot);
    }

    // ------------------------------------------------------------------ 现有美术资源（ApprovedUi）

    internal const string PaperPanelPath = "UI/ApprovedUi/Panels/PaperPanel";
    internal const string PrimaryButtonPath = "UI/ApprovedUi/Panels/PrimaryButton";
    private const string SecondaryButtonPath = "UI/ApprovedUi/Controls/SecondaryButton";
    private const string ArrowUpPath = "UI/ApprovedUi/Controls/16_arrow_up";

    /// <summary>纸张面板九宫格缩放倍数：越大，胶带和墨点角饰越小。</summary>
    internal const float PaperPixelsPerUnitMultiplier = 4f;

    private static readonly Dictionary<string, Sprite> SlicedSprites = new Dictionary<string, Sprite>();

    /// <summary>
    /// 纸张面板的九宫格版本：四角保留胶带、星星和墨点装饰，中间纸面可任意拉伸，
    /// 这样小尺寸的提示面板也能用同一张图而不把角饰拉变形。边距按原图像素量出（左、下、右、上）。
    /// </summary>
    internal static Sprite PaperSliced()
    {
        return SlicedFromResource(PaperPanelPath, new Vector4(290f, 400f, 270f, 340f));
    }

    private static Sprite PlaqueSliced()
    {
        return SlicedFromResource(SecondaryButtonPath, new Vector4(70f, 70f, 70f, 70f));
    }

    private static Sprite SlicedFromResource(string path, Vector4 border)
    {
        if (SlicedSprites.TryGetValue(path, out Sprite cached) && cached != null) return cached;
        Sprite source = GameContent.Load<Sprite>(path);
        if (source == null || source.texture == null) return null;
        try
        {
            Sprite sliced = Sprite.Create(source.texture, source.textureRect, new Vector2(0.5f, 0.5f),
                source.pixelsPerUnit, 0, SpriteMeshType.FullRect, border);
            sliced.name = source.name + " (Sliced)";
            sliced.hideFlags = HideFlags.HideAndDontSave;
            SlicedSprites[path] = sliced;
            return sliced;
        }
        catch (Exception)
        {
            return null;   // 图被打进图集等情况下取不到独立区域：调用方退回原来的纯色样式
        }
    }

    // ------------------------------------------------------------------ 程序生成的小图形（美术资源缺失时的兜底）

    private static Sprite circleSprite;
    private static Sprite arrowSprite;
    private static Sprite outlineSprite;
    private static Sprite pillSprite;

    private static Sprite CircleSprite()
    {
        if (circleSprite == null)
            circleSprite = Build(64, Vector4.zero, (x, y) => 31f - Vector2.Distance(new Vector2(x, y), new Vector2(31.5f, 31.5f)));
        return circleSprite;
    }

    /// <summary>尖端朝上的箭头（三角形箭头加一小段箭杆）。</summary>
    private static Sprite ArrowSprite()
    {
        if (arrowSprite == null)
        {
            arrowSprite = Build(64, Vector4.zero, (x, y) =>
            {
                float px = Mathf.Abs(x - 31.5f);
                float head = Mathf.Min(y - 22f, (58f - y) * 0.62f - px);    // 三角形：底边 y=22，尖端 y=58
                float shaft = Mathf.Min(Mathf.Min(y - 5f, 24f - y), 9f - px); // 箭杆：y 5..24，半宽 9
                return Mathf.Max(head, shaft);
            });
        }
        return arrowSprite;
    }

    /// <summary>圆角描边框（九宫格）。</summary>
    private static Sprite OutlineSprite()
    {
        if (outlineSprite == null)
        {
            outlineSprite = Build(64, new Vector4(24f, 24f, 24f, 24f), (x, y) =>
            {
                float outer = RoundedBoxDistance(x, y, 64f, 16f);
                return Mathf.Min(outer, 3.2f - outer);
            });
        }
        return outlineSprite;
    }

    /// <summary>圆角实心底（九宫格）。</summary>
    private static Sprite PillSprite()
    {
        if (pillSprite == null)
            pillSprite = Build(64, new Vector4(24f, 24f, 24f, 24f), (x, y) => RoundedBoxDistance(x, y, 64f, 18f));
        return pillSprite;
    }

    /// <summary>点到圆角方块边缘的距离：内部为正，外部为负。</summary>
    private static float RoundedBoxDistance(float x, float y, float size, float radius)
    {
        float half = size * 0.5f;
        float qx = Mathf.Abs(x + 0.5f - half) - (half - radius);
        float qy = Mathf.Abs(y + 0.5f - half) - (half - radius);
        float outside = new Vector2(Mathf.Max(qx, 0f), Mathf.Max(qy, 0f)).magnitude;
        float inside = Mathf.Min(Mathf.Max(qx, qy), 0f);
        return radius - (outside + inside);
    }

    private static Sprite Build(int size, Vector4 border, Func<float, float, float> coverage)
    {
        Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            name = "OnboardingFxSprite",
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear,
            hideFlags = HideFlags.HideAndDontSave
        };
        Color32[] pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                byte alpha = (byte)Mathf.RoundToInt(Mathf.Clamp01(coverage(x, y) + 0.5f) * 255f);
                pixels[y * size + x] = new Color32(255, 255, 255, alpha);
            }
        }
        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        Sprite sprite = Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, border);
        sprite.hideFlags = HideFlags.HideAndDontSave;
        return sprite;
    }
}
