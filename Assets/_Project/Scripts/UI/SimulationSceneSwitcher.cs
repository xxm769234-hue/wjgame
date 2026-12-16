using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 模拟经营页底部的场景翻页器：◀ 场景名 ▶ 加一排页点。
/// 场景列表与当前场景以 BackendGameService 为准（land/scenes/list），翻页调用 SwitchLandScene，
/// 由服务层负责切换后重新同步地图和产出。未解锁的场景可以翻过去看到名字，但不会发起切换。
/// </summary>
public sealed class SimulationSceneSwitcher : MonoBehaviour
{
    public const string ObjectName = "Simulation Scene Switcher";

    private const string ControlsPath = "UI/ApprovedUi/Controls/";
    private static readonly Vector2 Origin = new Vector2(-300f, 70f);   // 底部左页下方，让开正中的「建造」和右侧的「一键收取」(210,70)
    private static readonly Vector2 PlaqueSize = new Vector2(230f, 62f);
    private const float ArrowSize = 64f;
    private const float ArrowGap = 10f;
    private const float DotSize = 10f;
    private const float DotGap = 8f;
    private const float SceneListRetrySeconds = 5f;
    private const float MessageSeconds = 2.4f;

    private static readonly Color DotOn = new Color32(204, 107, 41, 255);
    private static readonly Color DotOff = new Color32(255, 241, 218, 170);
    private static readonly Color DotLocked = new Color32(74, 45, 28, 120);

    public static SimulationSceneSwitcher Instance { get; private set; }

    public RectTransform ResolveSceneGuideTarget(long sceneId)
    {
        if (switching || shownIndex < 0 || root == null || !root.gameObject.activeInHierarchy || group == null || group.alpha <= 0f) return null;
        int target = scenes.FindIndex(scene => scene != null && scene.ResolvedSceneId == sceneId && scene.IsEnterable);
        if (target < 0 || target == shownIndex) return null;
        return PlayerOnboardingGameplayBridge.PageButton(target > shownIndex ? nextButton : previousButton);
    }

    public RectTransform ResolvePageGuideTarget(bool switchScene)
    {
        if (switching || root == null || !root.gameObject.activeInHierarchy || group == null || group.alpha <= 0f) return null;
        if (!switchScene) return nameText != null ? nameText.rectTransform : root;
        if (shownIndex < 0 || scenes.Count < 2) return null;
        int next = (shownIndex + 1) % scenes.Count;
        if (scenes[next].IsEnterable) return PlayerOnboardingGameplayBridge.PageButton(nextButton);
        int previous = (shownIndex + scenes.Count - 1) % scenes.Count;
        return scenes[previous].IsEnterable ? PlayerOnboardingGameplayBridge.PageButton(previousButton) : null;
    }

    private RectTransform root;
    private CanvasGroup group;
    private Button previousButton;
    private Button nextButton;
    private TMP_Text nameText;
    private TMP_Text hintText;
    private Image lockIcon;
    private RectTransform dotsRoot;
    private readonly List<Image> dots = new List<Image>();
    private readonly List<LandSceneResponse> scenes = new List<LandSceneResponse>();

    private int shownIndex = -1;        // 当前显示在牌子上的场景（可能是还没解锁、只是翻过去看的）
    private bool switching;
    private string signature;
    private float nextSceneListRequestAt;
    private bool sceneListRequestPending;
    private float messageUntil;
    private float nextRefreshAt;

    public static SimulationSceneSwitcher Ensure(Canvas canvas)
    {
        if (Instance != null) return Instance;
        if (canvas == null) return null;
        Transform existing = canvas.transform.Find(ObjectName);
        GameObject go = existing != null ? existing.gameObject : new GameObject(ObjectName, typeof(RectTransform), typeof(CanvasGroup));
        if (existing == null) go.transform.SetParent(canvas.transform, false);
        SimulationSceneSwitcher switcher = go.GetComponent<SimulationSceneSwitcher>();
        if (switcher == null) switcher = go.AddComponent<SimulationSceneSwitcher>();
        return switcher;
    }

    private void Awake()
    {
        Instance = this;
        root = (RectTransform)transform;
        root.anchorMin = root.anchorMax = new Vector2(0.5f, 0f);
        root.pivot = new Vector2(0.5f, 0.5f);
        root.anchoredPosition = Origin;
        root.sizeDelta = new Vector2(PlaqueSize.x + (ArrowSize + ArrowGap) * 2f, 96f);
        group = GetComponent<CanvasGroup>();
        if (group == null) group = gameObject.AddComponent<CanvasGroup>();
        Build();
        SetVisible(false);
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    // ------------------------------------------------------------------ 搭建

    private void Build()
    {
        GameObject plaque = new GameObject("Plaque", typeof(RectTransform), typeof(Image));
        plaque.transform.SetParent(root, false);
        RectTransform plaqueRect = (RectTransform)plaque.transform;
        Place(plaqueRect, new Vector2(0f, 8f), PlaqueSize);
        Image plaqueImage = plaque.GetComponent<Image>();
        plaqueImage.sprite = GameContent.Load<Sprite>(ControlsPath + "SecondaryButton");
        plaqueImage.color = plaqueImage.sprite != null ? Color.white : new Color32(251, 243, 226, 245);
        plaqueImage.raycastTarget = true;   // 挡住点击，避免点牌子时点到下面的地块

        nameText = CreateText("SceneName", plaqueRect, 24f);
        nameText.fontStyle = FontStyles.Bold;
        nameText.color = new Color32(73, 55, 34, 255);
        nameText.enableAutoSizing = true;
        nameText.fontSizeMin = 15f;
        nameText.fontSizeMax = 24f;
        nameText.overflowMode = TextOverflowModes.Ellipsis;
        RectTransform nameRect = nameText.rectTransform;
        nameRect.anchorMin = Vector2.zero;
        nameRect.anchorMax = Vector2.one;
        nameRect.offsetMin = new Vector2(40f, 8f);
        nameRect.offsetMax = new Vector2(-40f, -8f);

        GameObject lockObject = new GameObject("Lock", typeof(RectTransform), typeof(Image));
        lockObject.transform.SetParent(plaqueRect, false);
        lockIcon = lockObject.GetComponent<Image>();
        lockIcon.sprite = GameContent.Load<Sprite>(ControlsPath + "09_locked");
        lockIcon.preserveAspect = true;
        lockIcon.raycastTarget = false;
        RectTransform lockRect = lockIcon.rectTransform;
        lockRect.anchorMin = lockRect.anchorMax = new Vector2(0f, 0.5f);
        lockRect.pivot = new Vector2(0.5f, 0.5f);
        lockRect.anchoredPosition = new Vector2(26f, 0f);
        lockRect.sizeDelta = new Vector2(30f, 30f);

        float arrowOffset = PlaqueSize.x * 0.5f + ArrowGap + ArrowSize * 0.5f;
        previousButton = CreateArrow("Previous", "12_arrow_left", "<", new Vector2(-arrowOffset, 8f));
        previousButton.onClick.AddListener(() => Step(-1));
        nextButton = CreateArrow("Next", "13_arrow_right", ">", new Vector2(arrowOffset, 8f));
        nextButton.onClick.AddListener(() => Step(1));

        GameObject dotsObject = new GameObject("Dots", typeof(RectTransform));
        dotsObject.transform.SetParent(root, false);
        dotsRoot = (RectTransform)dotsObject.transform;
        Place(dotsRoot, new Vector2(0f, -34f), new Vector2(PlaqueSize.x, DotSize));

        hintText = CreateText("Hint", root, 18f);
        hintText.fontStyle = FontStyles.Bold;
        SmallButtonIconUtility.ApplyNavigationLabel(hintText);   // 纸面上用深褐字 + 奶油描边才看得清
        Place(hintText.rectTransform, new Vector2(0f, 60f), new Vector2(520f, 28f));
        hintText.gameObject.SetActive(false);
    }

    private Button CreateArrow(string objectName, string spriteName, string fallbackGlyph, Vector2 position)
    {
        GameObject arrow = new GameObject(objectName, typeof(RectTransform), typeof(Image), typeof(Button));
        arrow.transform.SetParent(root, false);
        Place((RectTransform)arrow.transform, position, new Vector2(ArrowSize, ArrowSize));
        Image image = arrow.GetComponent<Image>();
        image.sprite = GameContent.Load<Sprite>(ControlsPath + spriteName);
        image.preserveAspect = true;
        Button button = arrow.GetComponent<Button>();
        button.targetGraphic = image;
        ColorBlock colors = button.colors;
        colors.pressedColor = new Color(0.82f, 0.78f, 0.7f, 1f);
        colors.disabledColor = new Color(1f, 1f, 1f, 0.32f);
        button.colors = colors;
        if (image.sprite == null)
        {
            image.color = new Color32(251, 243, 226, 235);
            TMP_Text glyph = CreateText("Glyph", arrow.transform, 30f);
            glyph.text = fallbackGlyph;
            glyph.color = new Color32(73, 55, 34, 255);
            RectTransform glyphRect = glyph.rectTransform;
            glyphRect.anchorMin = Vector2.zero;
            glyphRect.anchorMax = Vector2.one;
            glyphRect.offsetMin = glyphRect.offsetMax = Vector2.zero;
        }
        return button;
    }

    private static TMP_Text CreateText(string objectName, Transform parent, float fontSize)
    {
        GameObject textObject = new GameObject(objectName, typeof(RectTransform), typeof(TextMeshProUGUI));
        textObject.transform.SetParent(parent, false);
        TMP_Text text = textObject.GetComponent<TMP_Text>();
        text.font = RuntimeFontAssetProvider.Resolve();
        text.fontSize = fontSize;
        text.alignment = TextAlignmentOptions.Center;
        text.enableWordWrapping = false;
        text.raycastTarget = false;
        return text;
    }

    private static void Place(RectTransform rect, Vector2 position, Vector2 size)
    {
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
    }

    // ------------------------------------------------------------------ 数据

    private void Update()
    {
        if (hintText.gameObject.activeSelf && Time.unscaledTime >= messageUntil) hintText.gameObject.SetActive(false);
        if (Time.unscaledTime < nextRefreshAt) return;
        nextRefreshAt = Time.unscaledTime + 0.25f;
        Refresh();
    }

    private void Refresh()
    {
        BackendGameService service = BackendGameService.Instance;
        if (service == null || !service.IsAuthenticated)
        {
            SetVisible(false);
            return;
        }

        if (service.LandScenes == null)
        {
            // 还没有场景列表：自己拉一次（带节流），拿到之前不显示
            if (!sceneListRequestPending && Time.unscaledTime >= nextSceneListRequestAt)
            {
                sceneListRequestPending = true;
                nextSceneListRequestAt = Time.unscaledTime + SceneListRetrySeconds;
                service.LoadLandScenes(_ => { if (this != null) sceneListRequestPending = false; });
            }
            SetVisible(false);
            return;
        }

        string current = BuildSignature(service);
        if (current != signature)
        {
            signature = current;
            RebuildScenes(service);
        }

        // 只有一个场景时没有可翻的页，不显示
        SetVisible(scenes.Count > 1);
        if (scenes.Count > 1) Render(service);
    }

    private static string BuildSignature(BackendGameService service)
    {
        System.Text.StringBuilder builder = new System.Text.StringBuilder();
        builder.Append(service.CurrentSceneId).Append('|');
        foreach (LandSceneResponse scene in service.LandScenes)
        {
            if (scene == null) continue;
            builder.Append(scene.ResolvedSceneId).Append(':').Append(scene.IsEnterable ? '1' : '0').Append(':')
                .Append(scene.minimumClientVersionCode).Append(':')
                .Append(scene.sortOrder > 0 ? scene.sortOrder : scene.sort_order).Append(':').Append(scene.ResolvedSceneName).Append(';');
        }
        return builder.ToString();
    }

    private void RebuildScenes(BackendGameService service)
    {
        int shownSceneId = shownIndex >= 0 && shownIndex < scenes.Count ? scenes[shownIndex].ResolvedSceneId : 0;
        scenes.Clear();
        foreach (LandSceneResponse scene in service.LandScenes)
        {
            if (scene != null && scene.ResolvedSceneId > 0) scenes.Add(scene);
        }
        scenes.Sort((a, b) =>
        {
            int order = SortOrder(a).CompareTo(SortOrder(b));
            return order != 0 ? order : a.ResolvedSceneId.CompareTo(b.ResolvedSceneId);
        });

        // 正在翻看未解锁的场景时保留它；否则回到服务端认定的当前场景
        int keep = switching || shownSceneId <= 0 ? -1 : scenes.FindIndex(scene => scene.ResolvedSceneId == shownSceneId && (!scene.IsEnterable || scene.RequiresClientUpdate));
        shownIndex = keep >= 0 ? keep : CurrentIndex(service);

        while (dots.Count < scenes.Count)
        {
            GameObject dotObject = new GameObject("Dot" + (dots.Count + 1), typeof(RectTransform), typeof(Image));
            dotObject.transform.SetParent(dotsRoot, false);
            Image dot = dotObject.GetComponent<Image>();
            dot.sprite = GameContent.Load<Sprite>(ControlsPath + "18_alert_dot");
            dot.raycastTarget = false;
            dots.Add(dot);
        }
        float total = scenes.Count * DotSize + Mathf.Max(0, scenes.Count - 1) * DotGap;
        for (int index = 0; index < dots.Count; index++)
        {
            bool used = index < scenes.Count;
            dots[index].gameObject.SetActive(used);
            if (!used) continue;
            Place(dots[index].rectTransform, new Vector2(-total * 0.5f + DotSize * 0.5f + index * (DotSize + DotGap), 0f), new Vector2(DotSize, DotSize));
        }
    }

    private static int SortOrder(LandSceneResponse scene)
    {
        return scene.sortOrder > 0 ? scene.sortOrder : scene.sort_order;
    }

    private int CurrentIndex(BackendGameService service)
    {
        int index = scenes.FindIndex(scene => scene.ResolvedSceneId == service.CurrentSceneId);
        if (index < 0) index = scenes.FindIndex(scene => scene.current);
        return Mathf.Max(0, index);
    }

    // ------------------------------------------------------------------ 显示

    private void Render(BackendGameService service)
    {
        shownIndex = Mathf.Clamp(shownIndex, 0, scenes.Count - 1);
        LandSceneResponse shown = scenes[shownIndex];
        int currentIndex = CurrentIndex(service);
        bool locked = !shown.IsEnterable || shown.RequiresClientUpdate;

        string sceneName = string.IsNullOrEmpty(shown.ResolvedSceneName) ? "场景 " + (shownIndex + 1) : shown.ResolvedSceneName;
        nameText.text = shown.RequiresClientUpdate ? sceneName + "（需要更新）" : switching ? "前往" + sceneName + "…" : sceneName;
        lockIcon.gameObject.SetActive(locked && lockIcon.sprite != null);

        previousButton.interactable = !switching && shownIndex > 0;
        nextButton.interactable = !switching && shownIndex < scenes.Count - 1;

        for (int index = 0; index < scenes.Count; index++)
        {
            Image dot = dots[index];
            bool isShown = index == shownIndex;
            dot.color = isShown ? DotOn : scenes[index].IsEnterable ? DotOff : DotLocked;
            float scale = isShown ? 1.35f : index == currentIndex ? 1.1f : 1f;
            dot.rectTransform.localScale = new Vector3(scale, scale, 1f);
        }
    }

    private void SetVisible(bool visible)
    {
        group.alpha = visible ? 1f : 0f;
        group.interactable = visible;
        group.blocksRaycasts = visible;
    }

    private void ShowMessage(string message)
    {
        hintText.text = message;
        hintText.gameObject.SetActive(true);
        messageUntil = Time.unscaledTime + MessageSeconds;
    }

    // ------------------------------------------------------------------ 翻页

    private void Step(int direction)
    {
        BackendGameService service = BackendGameService.Instance;
        if (switching || service == null || scenes.Count <= 1) return;
        int target = Mathf.Clamp(shownIndex + direction, 0, scenes.Count - 1);
        if (target == shownIndex) return;
        shownIndex = target;
        LandSceneResponse scene = scenes[target];

        if (scene.RequiresClientUpdate)
        {
            ShowMessage("此场景需要更新游戏版本，请更新后重新进入");
            Render(service);
            return;
        }

        if (!scene.IsEnterable)
        {
            // 未解锁：只翻过去看名字，不请求切换
            ShowMessage("尚未解锁：开放上一个场景的全部地块后可进入");
            Render(service);
            return;
        }
        if (scene.ResolvedSceneId == service.CurrentSceneId)
        {
            Render(service);   // 从未解锁的页翻回当前场景
            return;
        }

        switching = true;
        Render(service);
        int requestedIndex = target;
        Coroutine started = service.SwitchLandScene(scene.ResolvedSceneId, result =>
        {
            if (this == null) return;
            switching = false;
            signature = null;   // 强制按服务端的最新状态重排
            BackendGameService latest = BackendGameService.Instance;
            if (result == null || !result.Success)
            {
                if (latest != null) shownIndex = CurrentIndex(latest);
                string reason = result == null ? string.Empty : FrontendTextLocalization.NormalizePlayerMessage(result.Message, string.Empty);
                ShowMessage(string.IsNullOrEmpty(reason) ? "切换场景失败，请稍后再试" : "切换场景失败：" + reason);
            }
            else shownIndex = requestedIndex;
            Refresh();
        });
        if (started == null && switching)
        {
            // 服务层直接拒绝（例如已有切换在进行）时回调已同步触发；这里兜底，避免按钮一直禁用
            switching = false;
            shownIndex = CurrentIndex(service);
            Render(service);
        }
    }
}
