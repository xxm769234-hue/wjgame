using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;


public sealed class GameContentRunner : MonoBehaviour
{
    private GameObject panel;
    private TMP_Text label;
    private RectTransform progressFill;
    private Button retry;
    private Button back;
    private Action retryAction;
    private bool failed;
    private bool preparingScene;
    private long totalBytes;
    private long readyBytes;
    private long localBytes;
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
        totalBytes = readyBytes = 0;
        localBytes = missingBytes = 0;
        cacheStatusKnown = false;
        lastLabel = null;
        panel.SetActive(true);
        progressFill.parent.gameObject.SetActive(true);
        UpdateProgressBar();
        retry.gameObject.SetActive(false);
        back.gameObject.SetActive(false);
    }

    public void HideLoading()
    {
        if (panel != null) panel.SetActive(false);
    }

    public void ShowFailure(string reason, Action retryLoad)
    {
        ShowLoading();
        failed = true;
        progressFill.parent.gameObject.SetActive(false);
        retryAction = retryLoad;
        label.text = "资源暂时无法加载，请检查网络后重试。";
        retry.gameObject.SetActive(true);
        back.gameObject.SetActive(true);
        Debug.LogWarning("[GameContent] " + reason);
    }

    private void Update()
    {
        if (panel != null && panel.activeSelf && !failed)
        {
            UpdateProgressBar();
            string text = preparingScene ? "正在打开场景…"
                : cacheStatusKnown && missingBytes == 0 ? $"正在读取本地资源… {Mathf.FloorToInt(Progress * 100f)}%"
                : cacheStatusKnown ? $"正在准备游戏资源… {Mathf.FloorToInt(Progress * 100f)}%\n本地已有 {localBytes / 1000000d:F1} MB，本次缺少 {missingBytes / 1000000d:F1} MB"
                : totalBytes > 0 ? $"正在准备游戏资源… {Mathf.FloorToInt(Progress * 100f)}%\n已准备 {readyBytes / 1000000d:F1} / {totalBytes / 1000000d:F1} MB"
                : "正在准备游戏资源…";
            if (lastLabel != text) { label.text = text; lastLabel = text; }
        }
    }

    public void ShowDownloadProgress(ContentRequest request)
    {
        Progress = request.progress;
        totalBytes = request.totalBytes;
        readyBytes = request.readyBytes;
        localBytes = request.localBytes;
        missingBytes = request.missingBytes;
        cacheStatusKnown = request.cacheStatusKnown;
    }

    public void ShowScenePreparation()
    {
        Progress = .95f;
        preparingScene = true;
    }

    private void UpdateProgressBar()
    {
        float fill = Mathf.Clamp01(Progress);
        progressFill.anchorMax = new Vector2(fill, 1f);
        progressFill.gameObject.SetActive(fill > 0f);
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
        scaler.referenceResolution = new Vector2(1280f, 720f);
        GameObject background = new GameObject("Background", typeof(RectTransform), typeof(Image));
        background.transform.SetParent(panel.transform, false);
        RectTransform rectangle = (RectTransform)background.transform;
        rectangle.anchorMin = Vector2.zero;
        rectangle.anchorMax = Vector2.one;
        rectangle.offsetMin = rectangle.offsetMax = Vector2.zero;
        background.GetComponent<Image>().color = new Color(.08f, .07f, .1f, .72f);
        label = Text("Status", panel.transform, new Vector2(0f, 40f), new Vector2(1000f, 100f));
        var track = new GameObject("Progress Track", typeof(RectTransform), typeof(Image));
        var trackRect = (RectTransform)track.transform;
        trackRect.SetParent(panel.transform, false);
        trackRect.anchoredPosition = new Vector2(0f, -40f);
        trackRect.sizeDelta = new Vector2(600f, 16f);
        Image trackImage = track.GetComponent<Image>();
        trackImage.color = new Color(.18f, .13f, .09f, 1f);
        trackImage.raycastTarget = false;
        var fill = new GameObject("Progress Fill", typeof(RectTransform), typeof(Image));
        progressFill = (RectTransform)fill.transform;
        progressFill.SetParent(trackRect, false);
        progressFill.anchorMin = Vector2.zero;
        progressFill.offsetMin = progressFill.offsetMax = Vector2.zero;
        Image fillImage = fill.GetComponent<Image>();
        fillImage.color = new Color(.94f, .72f, .37f, 1f);
        fillImage.raycastTarget = false;
        retry = MakeButton("Retry", "重试", new Vector2(-140f, -70f), () => retryAction?.Invoke());
        back = MakeButton("Back", "返回登录", new Vector2(140f, -70f), () => { HideLoading(); GameContent.LoadScene("Launch"); });
    }

    private Button MakeButton(string name, string caption, Vector2 position, Action action)
    {
        GameObject buttonObject = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
        buttonObject.transform.SetParent(panel.transform, false);
        RectTransform rectangle = (RectTransform)buttonObject.transform;
        rectangle.sizeDelta = new Vector2(220f, 64f);
        rectangle.anchoredPosition = position;
        buttonObject.GetComponent<Image>().color = new Color(.28f, .36f, .48f);
        Button button = buttonObject.GetComponent<Button>();
        button.onClick.AddListener(() => action());
        Text("Caption", buttonObject.transform, Vector2.zero, rectangle.sizeDelta).text = caption;
        return button;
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
