using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// C 档转场「漫画格」：页面内子界面（角色、装备、商店、设置……）打开或关闭时，
/// 把切换前的画面截下来切成漫画格，格子依次飞走，露出切换后的界面。
///
/// 打开：面板立即激活（逻辑不受影响），但这一帧先把它透明，截到的就是打开前的画面，随后恢复显示。
/// 关闭：面板保留一帧再关闭，截到的是关闭前的画面。同一帧里的多次开关（如从装备切到角色）合并成一次转场。
/// </summary>
public sealed class ComicPanelTransition : MonoBehaviour
{
    public static bool Enabled = true;
    public static float Duration = 0.6f;
    /// <summary>子界面开关改用 A 档翻页（截图与开关时机仍由本组件处理）。</summary>
    public static bool UsePageTurn = true;
    public static float PageTurnDuration = 0.7f;
    /// <summary>仅调试：设置后转场期间每帧截图保存到该目录（编辑器截图工具用），播完自动清空。</summary>
    public static string DebugCaptureDir;

    private static ComicPanelTransition instance;
    private Canvas canvas;
    private RawImage image;
    private Material material;
    private Texture2D snapshot;
    private Coroutine running;
    private bool capturePending;
    private readonly List<(CanvasGroup group, float alpha, bool added)> pendingOpens = new List<(CanvasGroup, float, bool)>();
    private readonly List<GameObject> pendingCloses = new List<GameObject>();

    private static readonly int AspectId = Shader.PropertyToID("_Aspect");
    private static readonly int LiftId = Shader.PropertyToID("_Lift");
    private static readonly int[] PanelIds = { Shader.PropertyToID("_P0"), Shader.PropertyToID("_P1"), Shader.PropertyToID("_P2") };
    // 三格：左大格向左下落、右上格向右上飞、右下格向右下滑；带一点旋转
    private static readonly Vector2[] Directions = { new Vector2(-1f, -0.35f), new Vector2(0.55f, 1f), new Vector2(0.8f, -0.75f) };
    private static readonly float[] Angles = { -0.12f, 0.10f, 0.08f };
    private static readonly float[] Delays = { 0.00f, 0.07f, 0.14f };

    private static bool CanPlay()
    {
        return Enabled && Application.isPlaying && Time.timeSinceLevelLoad > 0.5f && !PageTurnTransition.Busy;
    }

    /// <summary>面板刚被激活后调用。返回 false 表示本次不播转场。</summary>
    public static bool Open(GameObject panel)
    {
        if (panel == null || !panel.activeInHierarchy || !CanPlay()) return false;
        EnsureInstance();
        CanvasGroup group = panel.GetComponent<CanvasGroup>();
        bool added = group == null;
        if (added) group = panel.AddComponent<CanvasGroup>();
        instance.pendingOpens.Add((group, group.alpha, added));
        group.alpha = 0f;
        instance.Schedule();
        return true;
    }

    /// <summary>面板将要关闭时调用。返回 true 表示由转场在截图后负责关闭；false 时调用方应立即关闭。</summary>
    public static bool Close(GameObject panel)
    {
        if (panel == null || !panel.activeInHierarchy || !CanPlay()) return false;
        EnsureInstance();
        if (!instance.pendingCloses.Contains(panel)) instance.pendingCloses.Add(panel);
        instance.Schedule();
        return true;
    }

    /// <summary>同一帧里先关后开同一个面板时，撤销等待中的关闭。</summary>
    public static void CancelClose(GameObject panel)
    {
        if (instance != null) instance.pendingCloses.Remove(panel);
    }

    private static void EnsureInstance()
    {
        if (instance != null) return;
        var go = new GameObject("Comic Panel Transition");
        DontDestroyOnLoad(go);
        instance = go.AddComponent<ComicPanelTransition>();
        instance.Build();
    }

    private void Build()
    {
        canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 32750;
        gameObject.AddComponent<GraphicRaycaster>();
        var child = new GameObject("Panels", typeof(RectTransform), typeof(RawImage));
        child.transform.SetParent(transform, false);
        var rect = (RectTransform)child.transform;
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        image = child.GetComponent<RawImage>();
        image.raycastTarget = true;   // 转场期间挡住点击
        Shader shader = Resources.Load<Shader>("Shaders/ComicPanels");
        if (shader == null) shader = Shader.Find("ShuYu/UI/ComicPanels");
        material = new Material(shader);
        image.material = material;
        canvas.enabled = false;
    }

    private void Schedule()
    {
        if (capturePending) return;
        capturePending = true;
        // 上一次转场还没播完：立即收起，避免被截进新的截图
        if (running != null) { StopCoroutine(running); running = null; }
        canvas.enabled = false;
        StartCoroutine(CaptureAndPlay());
    }

    private IEnumerator CaptureAndPlay()
    {
        yield return new WaitForEndOfFrame();
        if (snapshot != null) Destroy(snapshot);
        snapshot = ScreenCapture.CaptureScreenshotAsTexture();
        capturePending = false;

        foreach (GameObject panel in pendingCloses)
            if (panel != null) panel.SetActive(false);
        pendingCloses.Clear();
        foreach (var open in pendingOpens)
        {
            if (open.group == null) continue;
            if (open.added) Destroy(open.group);
            else open.group.alpha = open.alpha;
        }
        pendingOpens.Clear();

        if (UsePageTurn)
        {
            Texture2D shot = snapshot;
            snapshot = null;
            PageTurnTransition.PlayFromSnapshot(shot, PageTurnDuration);
            yield break;
        }

        image.texture = snapshot;
        material.SetFloat(AspectId, Screen.height > 0 ? (float)Screen.width / Screen.height : 16f / 9f);
        Apply(0f);
        canvas.enabled = true;
        running = StartCoroutine(Play());
    }

    private void Apply(float u)
    {
        Vector4 lift = Vector4.zero;
        for (int i = 0; i < 3; i++)
        {
            float p = Mathf.Clamp01((u - Delays[i]) / 0.78f);
            // 前 30%：纸片抬起（缩小、描边与网点阴影出现）；之后加速甩出
            float l = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(p / 0.3f));
            float f = Mathf.Pow(Mathf.Clamp01((p - 0.2f) / 0.8f), 2.2f);
            Vector2 off = Directions[i].normalized * f * 1.6f;
            float angle = Angles[i] * (0.25f * l + f);
            float scale = 1f - 0.045f * l;
            material.SetVector(PanelIds[i], new Vector4(off.x, off.y, angle, scale));
            lift[i] = l;
        }
        // 新界面从 30% 压暗亮起
        lift.w = 0f;
        material.SetVector(LiftId, lift);
    }

    private IEnumerator Play()
    {
        float t = 0f;
        int shot = 0;
        string dir = DebugCaptureDir;
        if (!string.IsNullOrEmpty(dir)) System.IO.Directory.CreateDirectory(dir);
        while (t < Duration)
        {
            t += string.IsNullOrEmpty(dir) ? Time.unscaledDeltaTime : 1f / 30f;
            Apply(Mathf.Clamp01(t / Duration));
            if (!string.IsNullOrEmpty(dir))
            {
                yield return new WaitForEndOfFrame();
                Texture2D frame = ScreenCapture.CaptureScreenshotAsTexture();
                System.IO.File.WriteAllBytes(System.IO.Path.Combine(dir, $"comic_{shot++:00}.png"), frame.EncodeToJPG(90));
                Destroy(frame);
            }
            yield return null;
        }
        DebugCaptureDir = null;
        running = null;
        canvas.enabled = false;
        image.texture = null;
        if (snapshot != null) { Destroy(snapshot); snapshot = null; }
    }

    private void OnDestroy()
    {
        if (snapshot != null) Destroy(snapshot);
        if (material != null) Destroy(material);
        if (instance == this) instance = null;
    }
}
