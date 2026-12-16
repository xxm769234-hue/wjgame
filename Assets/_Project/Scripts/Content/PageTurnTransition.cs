using System.Collections;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// A 档转场「翻页」：切换场景前截下当前画面当作一页纸，新场景加载完成后，
/// 这页纸从右下角卷起向左上翻走，露出新页面。全程使用不受暂停影响的真实时间。
/// 用法：GameContent 在单场景切换时自动调用 Capture → 加载 → Reveal；失败时 Cancel。
/// </summary>
public sealed class PageTurnTransition : MonoBehaviour
{
    public static bool Enabled = true;
    public static float Duration = 0.9f;
    public static event System.Action Turning;
    /// <summary>仅调试：设置后翻页期间每帧截图保存到该目录（编辑器截图工具用），翻完自动清空。</summary>
    public static string DebugCaptureDir;

    private static PageTurnTransition instance;
    private Canvas canvas;
    private RawImage page;
    private Material material;
    private Texture2D snapshot;
    private Coroutine running;
    private float foldStart, foldEnd;

    private static readonly int FoldId = Shader.PropertyToID("_Fold");
    private static readonly int AspectId = Shader.PropertyToID("_Aspect");
    private static readonly int RadiusId = Shader.PropertyToID("_Radius");
    private static readonly int DirId = Shader.PropertyToID("_Dir");

    /// <summary>正在显示旧页面截图（等待新场景）或正在翻页。</summary>
    public static bool Busy => instance != null && instance.canvas != null && instance.canvas.gameObject.activeSelf;

    public static bool ShouldUse(string sceneName)
    {
        return Enabled && !Busy && !string.IsNullOrEmpty(sceneName) && sceneName != "Launch" && Application.isPlaying;
    }

    /// <summary>在帧末截下当前画面并冻结在最上层（遮住加载过程）。必须在切换场景之前调用。</summary>
    public static IEnumerator Capture()
    {
        if (!Enabled) yield break;
        EnsureInstance();
        yield return new WaitForEndOfFrame();
        Texture2D texture = ScreenCapture.CaptureScreenshotAsTexture();
        texture.Apply(false, true);
        instance.ShowSnapshot(texture);
        Debug.Log("[PageTurn] captured " + Screen.width + "x" + Screen.height);
    }

    /// <summary>新场景就绪后调用：等新页面完成首帧布局，再把旧页面翻走。</summary>
    public static void Reveal()
    {
        if (instance == null || instance.snapshot == null) return;
        if (!Enabled) { instance.Hide(); return; }
        if (instance.running != null) return;
        instance.running = instance.StartCoroutine(instance.TurnRoutine(Duration, 2));
    }

    /// <summary>仅调试：截屏后把截图原样铺满（翻页起点），再截一次，比较两张的平均亮度，检查颜色是否被处理错。</summary>
    public static IEnumerator DebugColorTest(string path)
    {
        EnsureInstance();
        yield return new WaitForEndOfFrame();
        Texture2D a = ScreenCapture.CaptureScreenshotAsTexture();
        Color32[] pa = a.GetPixels32();
        instance.ShowSnapshot(Object.Instantiate(a));
        yield return null;
        yield return new WaitForEndOfFrame();
        Texture2D b = ScreenCapture.CaptureScreenshotAsTexture();
        Color32[] pb = b.GetPixels32();
        double ma = 0, mb = 0;
        for (int i = 0; i < pa.Length; i += 7) { ma += pa[i].r + pa[i].g + pa[i].b; mb += pb[i].r + pb[i].g + pb[i].b; }
        int n = (pa.Length + 6) / 7 * 3;
        System.IO.File.WriteAllText(path, string.Format("screen={0:0.0} redraw={1:0.0} linear={2}", ma / n, mb / n, QualitySettings.activeColorSpace));
        System.IO.File.WriteAllBytes(path + ".screen.png", a.EncodeToPNG());
        System.IO.File.WriteAllBytes(path + ".redraw.png", b.EncodeToPNG());
        Object.Destroy(a);
        Object.Destroy(b);
        instance.Hide();
    }

    /// <summary>
    /// 用已截好的旧画面直接翻页（页面内子界面开关用）：截图所有权交给转场，翻完自动释放。
    /// 新界面此时已经显示在下面，只等一帧就开始翻。
    /// </summary>
    public static void PlayFromSnapshot(Texture2D shot, float duration)
    {
        if (shot == null) return;
        if (!Enabled || duration <= 0f) { Destroy(shot); return; }
        EnsureInstance();
        if (instance.running != null) { instance.StopCoroutine(instance.running); instance.running = null; }
        instance.ShowSnapshot(shot);
        instance.running = instance.StartCoroutine(instance.TurnRoutine(duration, 1));
    }

    public static void Cancel()
    {
        if (instance != null) instance.Hide();
    }

    private static void EnsureInstance()
    {
        if (instance != null) return;
        var go = new GameObject("Page Turn Transition");
        DontDestroyOnLoad(go);
        instance = go.AddComponent<PageTurnTransition>();
        instance.Build();
    }

    private void Build()
    {
        canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 32760;
        gameObject.AddComponent<GraphicRaycaster>();

        var image = new GameObject("Page", typeof(RectTransform), typeof(RawImage));
        image.transform.SetParent(transform, false);
        var rect = (RectTransform)image.transform;
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        page = image.GetComponent<RawImage>();
        page.raycastTarget = true;   // 翻页期间挡住点击，避免误触新页面

        Shader shader = Resources.Load<Shader>("Shaders/PageCurl");
        if (shader == null) shader = Shader.Find("ShuYu/UI/PageCurl");
        material = new Material(shader);
        page.material = material;
        gameObject.SetActive(false);
    }

    private void ShowSnapshot(Texture2D texture)
    {
        if (snapshot != null) Destroy(snapshot);
        snapshot = texture;
        page.texture = snapshot;

        float aspect = Screen.height > 0 ? (float)Screen.width / Screen.height : 16f / 9f;
        Vector2 dir = new Vector2(0.94f, -0.34f).normalized;   // 朝右下角：从右下卷起、向左上翻走
        float radius = 0.12f;
        // 画面四角在翻页方向上的投影范围
        float s0 = Vector2.Dot(new Vector2(0f, 1f), dir);
        float s1 = Vector2.Dot(new Vector2(aspect, 0f), dir);
        float sMin = Mathf.Min(Mathf.Min(0f, s0), Mathf.Min(Vector2.Dot(new Vector2(aspect, 1f), dir), s1));
        float sMax = Mathf.Max(Mathf.Max(0f, s0), Mathf.Max(Vector2.Dot(new Vector2(aspect, 1f), dir), s1));
        foldStart = sMax + radius;
        foldEnd = sMin - Mathf.PI * radius * 0.5f - 0.03f;

        material.SetFloat(AspectId, aspect);
        material.SetFloat(RadiusId, radius);
        material.SetVector(DirId, dir);
        material.SetFloat(FoldId, foldStart);
        gameObject.SetActive(true);
    }

    private IEnumerator TurnRoutine(float duration, int waitFrames)
    {
        // 等几帧：新场景的 UI 完成布局、首帧渲染后再翻
        for (int i = 0; i < waitFrames; i++) yield return null;
        if (!Enabled || duration <= 0f || snapshot == null || material == null
            || material.shader == null || !material.shader.isSupported
            || !canvas.isActiveAndEnabled || !page.isActiveAndEnabled)
        {
            running = null;
            Hide();
            yield break;
        }
        // The shared entry point covers both scene reveals and panel page curls.
        // Waiting for loading/layout, canceled transitions and plain navigation stay silent.
        Turning?.Invoke();
        Debug.Log("[PageTurn] turning, shader=" + (material.shader != null ? material.shader.name : "null") + " supported=" + (material.shader != null && material.shader.isSupported));
        float t = 0f;
        int shot = 0;
        string dir = DebugCaptureDir;
        if (!string.IsNullOrEmpty(dir)) System.IO.Directory.CreateDirectory(dir);
        while (t < duration)
        {
            // 调试截图按固定 1/30 秒步进，保证成片节奏与真实时长一致
            t += string.IsNullOrEmpty(dir) ? Time.unscaledDeltaTime : 1f / 30f;
            float u = Mathf.Clamp01(t / duration);
            // 先慢后快再缓停：像手指捏起书角、甩过去、纸落定
            float e = u < 0.5f ? 4f * u * u * u : 1f - Mathf.Pow(-2f * u + 2f, 3f) / 2f;
            material.SetFloat(FoldId, Mathf.Lerp(foldStart, foldEnd, e));
            if (!string.IsNullOrEmpty(dir))
            {
                yield return new WaitForEndOfFrame();
                Texture2D frame = ScreenCapture.CaptureScreenshotAsTexture();
                System.IO.File.WriteAllBytes(System.IO.Path.Combine(dir, $"curl_{shot++:00}.png"), frame.EncodeToJPG(90));
                Destroy(frame);
            }
            yield return null;
        }
        Debug.Log("[PageTurn] done, frames=" + shot);
        DebugCaptureDir = null;
        running = null;
        Hide();
    }

    private void Hide()
    {
        if (running != null) { StopCoroutine(running); running = null; }
        gameObject.SetActive(false);
        page.texture = null;
        if (snapshot != null) { Destroy(snapshot); snapshot = null; }
    }

    private void OnDestroy()
    {
        if (snapshot != null) Destroy(snapshot);
        if (material != null) Destroy(material);
        if (instance == this) instance = null;
    }
}
