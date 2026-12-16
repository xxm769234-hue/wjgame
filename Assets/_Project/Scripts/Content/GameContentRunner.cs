using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;


public sealed class GameContentRunner : MonoBehaviour
{
    private GameObject panel;
    private TMP_Text label;
    private TMP_Text percentage;
    private TMP_Text hint;
    private Slider progressBar;
    private Image progressFill;
    private RectTransform content;
    private ContentLoadingTheme theme;
    private Button retry;
    private Button back;
    private Action retryAction;
    private bool failed;
    private bool preparingScene;
    private long missingBytes;
    private bool cacheStatusKnown;
    private string lastLabel;
    public float Progress { get; set; }

    public void ShowLoading()
    {
        if (panel == null) CreatePanel();
        failed = false;
        Progress = 0f;
        preparingScene = false;
        missingBytes = 0;
        cacheStatusKnown = false;
        lastLabel = null;
        panel.SetActive(true);
        retry.gameObject.SetActive(false);
        back.gameObject.SetActive(false);
        hint.text = "首次进入需要准备资源，请稍候";
        Update();
    }

    public void HideLoading()
    {
        if (panel != null) panel.SetActive(false);
    }

    public void ShowFailure(string reason, Action retryLoad)
    {
        if (panel == null || !panel.activeSelf) ShowLoading();
        failed = true;
        retryAction = retryLoad;
        label.text = "资源暂时无法加载，请检查网络后重试。";
        retry.gameObject.SetActive(true);
        back.gameObject.SetActive(true);
        hint.text = "请检查网络连接，然后点击重试";
        Debug.LogWarning("[GameContent] " + reason);
    }

    private void Update()
    {
        if (panel == null || !panel.activeSelf) return;
        RectTransform viewport = (RectTransform)panel.transform;
        if (viewport.rect.width > 0f && viewport.rect.height > 0f)
        {
            float scale = Mathf.Min(viewport.rect.width / 1920f, viewport.rect.height / 1080f);
            content.localScale = new Vector3(scale, scale, 1f);
        }
        float progress = Mathf.Clamp01(Progress);
        progressBar.SetValueWithoutNotify(progress);
        progressFill.enabled = progress > 0f;
        percentage.text = Mathf.FloorToInt(progress * 100f) + "%";
        if (!failed)
        {
            string text = progress >= 1f ? "准备完成，即将进入游戏…"
                : preparingScene ? "资源已就绪，正在打开场景…"
                : cacheStatusKnown && missingBytes == 0 ? "正在读取本地资源…"
                : cacheStatusKnown ? "正在下载游戏资源…"
                : "正在准备游戏资源…";
            if (lastLabel != text) { label.text = text; lastLabel = text; }
        }
    }

    public void ShowDownloadProgress(ContentRequest request)
    {
        Progress = Mathf.Max(Progress, Mathf.Clamp01(request.progress));
        missingBytes = request.missingBytes;
        cacheStatusKnown = request.cacheStatusKnown;
        if (cacheStatusKnown && missingBytes == 0) hint.text = "资源已缓存，正在为你打开新的书页";
    }

    public void ShowScenePreparation()
    {
        preparingScene = true;
        Progress = Mathf.Max(Progress, .95f);
        hint.text = "即将翻开新的书页";
    }

    public void ShowSceneReady()
    {
        Progress = 1f;
        Update();
    }

    private void CreatePanel()
    {
        panel = new GameObject("ContentLoading", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        panel.transform.SetParent(transform, false);
        Canvas canvas = panel.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 32765;
        CanvasScaler scaler = panel.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
        GameObject background = new GameObject("Background", typeof(RectTransform), typeof(Image));
        background.transform.SetParent(panel.transform, false);
        RectTransform rectangle = (RectTransform)background.transform;
        rectangle.anchorMin = Vector2.zero;
        rectangle.anchorMax = Vector2.one;
        rectangle.offsetMin = rectangle.offsetMax = Vector2.zero;
        background.GetComponent<Image>().color = new Color(.12f, .10f, .09f, 1f);
        theme = Resources.Load<ContentLoadingTheme>("ContentLoadingTheme");
        if (theme != null && theme.background != null)
        {
            Image artwork = Image("Artwork", panel.transform, Vector2.zero, Vector2.zero, theme.background);
            artwork.rectTransform.anchorMin = Vector2.zero;
            artwork.rectTransform.anchorMax = Vector2.one;
            artwork.rectTransform.offsetMin = artwork.rectTransform.offsetMax = Vector2.zero;
        }
        content = new GameObject("Content", typeof(RectTransform)).GetComponent<RectTransform>();
        content.SetParent(panel.transform, false);
        content.anchorMin = content.anchorMax = content.pivot = new Vector2(.5f, .5f);
        content.sizeDelta = new Vector2(1920f, 1080f);
        if (theme != null && theme.logo != null)
        {
            Image logo = Image("Logo", content, new Vector2(0f, 110f), new Vector2(550f, 410f), theme.logo);
            logo.preserveAspect = true;
        }
        else Text("Title", content, new Vector2(0f, 110f), new Vector2(600f, 150f)).text = "书屿梦行";
        label = Text("Status", content, new Vector2(0f, -150f), new Vector2(580f, 76f));
        label.fontSize = 26f;
        Image track = Image("ProgressBar", content, new Vector2(0f, -220f), new Vector2(560f, 40f), theme != null ? theme.progressTrack : null);
        track.type = UnityEngine.UI.Image.Type.Sliced;
        if (track.sprite == null) track.color = new Color(.28f, .21f, .15f, 1f);
        RectTransform fillArea = new GameObject("FillArea", typeof(RectTransform)).GetComponent<RectTransform>();
        fillArea.SetParent(track.transform, false);
        fillArea.anchorMin = Vector2.zero;
        fillArea.anchorMax = Vector2.one;
        fillArea.offsetMin = new Vector2(12f, 10f);
        fillArea.offsetMax = new Vector2(-12f, -10f);
        progressFill = Image("Fill", fillArea, Vector2.zero, Vector2.zero, theme != null ? theme.progressFill : null);
        progressFill.type = UnityEngine.UI.Image.Type.Sliced;
        progressFill.color = new Color(1f, .69f, .23f, 1f);
        progressFill.rectTransform.anchorMin = Vector2.zero;
        progressFill.rectTransform.anchorMax = Vector2.one;
        progressFill.rectTransform.offsetMin = progressFill.rectTransform.offsetMax = Vector2.zero;
        progressBar = track.gameObject.AddComponent<Slider>();
        progressBar.fillRect = progressFill.rectTransform;
        progressBar.interactable = false;
        progressBar.transition = Selectable.Transition.None;
        progressBar.navigation = new Navigation { mode = Navigation.Mode.None };
        percentage = Text("Percentage", content, new Vector2(0f, -272f), new Vector2(300f, 45f));
        hint = Text("Hint", content, new Vector2(0f, -390f), new Vector2(580f, 65f));
        hint.fontSize = 20f;
        hint.color = new Color(1f, .91f, .76f, 1f);
        retry = MakeButton("Retry", "重试", new Vector2(-140f, -330f), () => retryAction?.Invoke());
        back = MakeButton("Back", "返回登录", new Vector2(140f, -330f), () => { HideLoading(); GameContent.LoadScene("Launch"); });
    }

    private Button MakeButton(string name, string caption, Vector2 position, Action action)
    {
        GameObject buttonObject = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
        buttonObject.transform.SetParent(content, false);
        RectTransform rectangle = (RectTransform)buttonObject.transform;
        rectangle.sizeDelta = new Vector2(220f, 64f);
        rectangle.anchoredPosition = position;
        Image surface = buttonObject.GetComponent<Image>();
        surface.sprite = theme != null ? theme.button : null;
        surface.type = UnityEngine.UI.Image.Type.Sliced;
        surface.color = surface.sprite != null ? Color.white : new Color(.28f, .36f, .48f);
        Button button = buttonObject.GetComponent<Button>();
        button.onClick.AddListener(() => action());
        Text("Caption", buttonObject.transform, Vector2.zero, rectangle.sizeDelta).text = caption;
        return button;
    }

    private static Image Image(string name, Transform parent, Vector2 position, Vector2 size, Sprite sprite)
    {
        Image image = new GameObject(name, typeof(RectTransform), typeof(UnityEngine.UI.Image)).GetComponent<Image>();
        image.transform.SetParent(parent, false);
        image.rectTransform.anchoredPosition = position;
        image.rectTransform.sizeDelta = size;
        image.sprite = sprite;
        image.raycastTarget = false;
        return image;
    }

    private static TMP_Text Text(string name, Transform parent, Vector2 position, Vector2 size)
    {
        GameObject textObject = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
        textObject.transform.SetParent(parent, false);
        TMP_Text text = textObject.GetComponent<TMP_Text>();
        text.rectTransform.anchoredPosition = position;
        text.rectTransform.sizeDelta = size;
        text.fontSize = 28f;
        text.alignment = TextAlignmentOptions.Center;
        text.raycastTarget = false;
        TMP_Text existing = FindObjectOfType<TMP_Text>();
        if (existing != null && existing != text && existing.font != null) text.font = existing.font;
        return text;
    }
}
