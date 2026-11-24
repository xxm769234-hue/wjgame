using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 收取反馈：服务器确认后，在气泡位置升起「+120 小麦」，并让 2–6 个资源图标沿弧线飞进资源栏对应格子。
///
/// 时序（见《资源气泡A_实施方案.md》第四节）：
///   点击      → LandSlotController 调 BeginCollect：气泡进入「收取中」，资源栏对应格子先按住数字
///   服务器返回 → BackendGameService.ProductionCollectApplying 事件（在套用新快照之前发出）
///             → 本组件按顺序：气泡「弹一下再消失」0.22 秒 + 升字 + 飞入
///             （新快照随后同步到达，气泡收取中时会把它排队，播完消失再切过去）
///   图标到格子 → 格子图标弹一下；最后一个图标到达后松开数字，0.35 秒滚到新值
///   失败      → Cancel：松开数字，气泡左右轻摇恢复可点
/// 一键收取时每栋建筑间隔 0.09 秒依次播放。
/// </summary>
public sealed class ResourceCollectFeedback : MonoBehaviour
{
    private const float HoldSeconds = 8f;
    private const float PendingTimeout = 15f;
    private const float CollectAllStagger = 0.09f;
    private const float OutputStagger = 0.12f;
    private const float FlyIconPx = 34f;

    private sealed class Pending
    {
        public LandSlotController slot;
        public int playerBuildingId;
        public List<ResourceBubbleOutput> outputs;
        public Vector3 worldPosition;
        public float startedAt;
    }

    private sealed class Flyer
    {
        public RectTransform rect;
        public Vector2 from, to;
        public float t, duration, arc;
        public string canonical;
        public bool releases;
    }

    private sealed class FloatText
    {
        public RectTransform rect;
        public TMP_Text text;
        public Vector2 origin;
        public float t;
    }

    public static ResourceCollectFeedback Instance { get; private set; }

    private readonly List<Pending> pendings = new List<Pending>();
    private readonly List<Flyer> flyers = new List<Flyer>();
    private readonly List<FloatText> texts = new List<FloatText>();
    private readonly List<(float at, Pending pending)> scheduled = new List<(float, Pending)>();
    private RectTransform layer;
    private Canvas canvas;
    private BackendGameService subscribedService;

    private void Awake()
    {
        Instance = this;
        canvas = GetComponentInParent<Canvas>();
        if (canvas != null) canvas = canvas.rootCanvas;
        GameObject go = new GameObject("Collect Feedback Layer", typeof(RectTransform));
        go.transform.SetParent(canvas != null ? canvas.transform : transform, false);
        layer = (RectTransform)go.transform;
        layer.anchorMin = Vector2.zero; layer.anchorMax = Vector2.one;
        layer.offsetMin = layer.offsetMax = Vector2.zero;
        layer.SetAsLastSibling();
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
        if (subscribedService != null) subscribedService.ProductionCollectApplying -= OnCollectApplied;
        if (layer != null) Destroy(layer.gameObject);
    }

    // ------------------------------------------------------------------ 对外

    public void BeginCollect(LandSlotController slot, List<ResourceBubbleOutput> outputs, Vector3 worldPosition)
    {
        if (slot == null || outputs == null || outputs.Count == 0) return;
        Cancel(slot, false);
        pendings.Add(new Pending { slot = slot, playerBuildingId = slot.PlayerBuildingId, outputs = outputs, worldPosition = worldPosition, startedAt = Time.unscaledTime });
        SimulationResourceBar bar = SimulationResourceBar.Instance;
        if (bar != null) foreach (ResourceBubbleOutput o in outputs) bar.Hold(o.canonical, HoldSeconds);
    }

    public void Cancel(LandSlotController slot, bool releaseHolds = true)
    {
        for (int i = pendings.Count - 1; i >= 0; i--)
        {
            if (pendings[i].slot != slot) continue;
            if (releaseHolds) ReleaseHolds(pendings[i]);
            pendings.RemoveAt(i);
        }
    }

    public void CancelAll()
    {
        foreach (Pending p in pendings) ReleaseHolds(p);
        pendings.Clear();
    }

    private void OnCollectApplied(ProductionCollectResponse response, int playerBuildingId)
    {
        if (response == null) return;
        bool buildingScope = string.Equals(response.collectScope, "BUILDING", System.StringComparison.OrdinalIgnoreCase) && playerBuildingId > 0;
        float at = Time.unscaledTime;
        int index = 0;
        for (int i = 0; i < pendings.Count; i++)
        {
            Pending p = pendings[i];
            if (buildingScope && p.playerBuildingId != playerBuildingId) continue;
            scheduled.Add((at + index * CollectAllStagger, p));
            index++;
            pendings.RemoveAt(i); i--;
        }
    }

    // ------------------------------------------------------------------ 每帧

    private void Update()
    {
        EnsureSubscribed();
        float now = Time.unscaledTime;
        float dt = Time.unscaledDeltaTime;

        for (int i = pendings.Count - 1; i >= 0; i--)
        {
            if (now - pendings[i].startedAt < PendingTimeout) continue;
            ReleaseHolds(pendings[i]);
            pendings.RemoveAt(i);
        }

        for (int i = scheduled.Count - 1; i >= 0; i--)
        {
            if (now < scheduled[i].at) continue;
            Play(scheduled[i].pending);
            scheduled.RemoveAt(i);
        }

        for (int i = flyers.Count - 1; i >= 0; i--)
        {
            Flyer f = flyers[i];
            f.t += dt;
            if (f.t < 0f) { f.rect.gameObject.SetActive(false); continue; }
            f.rect.gameObject.SetActive(true);
            float q = Mathf.Clamp01(f.t / f.duration);
            float e = q * q * (3f - 2f * q);
            Vector2 p = Vector2.Lerp(f.from, f.to, e) + Vector2.up * Mathf.Sin(q * Mathf.PI) * f.arc;
            f.rect.anchoredPosition = p;
            f.rect.localScale = Vector3.one * (1f - 0.35f * q);
            if (q < 1f) continue;
            SimulationResourceBar bar = SimulationResourceBar.Instance;
            if (bar != null)
            {
                bar.Bump(f.canonical);
                if (f.releases) bar.Release(f.canonical);
            }
            Destroy(f.rect.gameObject);
            flyers.RemoveAt(i);
        }

        for (int i = texts.Count - 1; i >= 0; i--)
        {
            FloatText ft = texts[i];
            ft.t += dt;
            if (ft.t < 0f) { ft.text.alpha = 0f; continue; }
            ft.rect.anchoredPosition = ft.origin + Vector2.up * 50f * ft.t;
            ft.text.alpha = 1f - Mathf.Clamp01((ft.t - 0.6f) / 0.4f);
            if (ft.t < 1f) continue;
            Destroy(ft.rect.gameObject);
            texts.RemoveAt(i);
        }
    }

    // ------------------------------------------------------------------ 播放

    private void Play(Pending pending)
    {
        if (pending.slot != null) pending.slot.ConfirmCollectFeedback();
        Vector2 start = WorldToLayer(pending.worldPosition);
        SimulationResourceBar bar = SimulationResourceBar.Instance;
        for (int j = 0; j < pending.outputs.Count; j++)
        {
            ResourceBubbleOutput output = pending.outputs[j];
            SpawnText(start + new Vector2(0f, 20f + j * 30f), "+" + output.amount.ToString("N0") + " " + output.displayName, -j * OutputStagger);

            RectTransform target = bar != null ? bar.GetFlyTarget(output.canonical) : null;
            if (target == null) continue;
            Vector2 end = WorldToLayer(target.TransformPoint(target.rect.center), true);
            Sprite sprite = SimResourceIcons.Load(output.canonical);
            int count = Mathf.Min(6, 2 + Mathf.FloorToInt(Mathf.Log10(output.amount + 1f) * 1.5f));
            for (int i = 0; i < count; i++)
            {
                SpawnFlyer(output.canonical, sprite,
                    start + new Vector2(Random.Range(-25f, 25f), Random.Range(-15f, 15f)), end,
                    -i * 0.05f - j * OutputStagger, Random.Range(0.55f, 0.7f), Random.Range(60f, 110f),
                    i == count - 1);
            }
        }
    }

    private void SpawnFlyer(string canonical, Sprite sprite, Vector2 from, Vector2 to, float delay, float duration, float arc, bool releases)
    {
        GameObject go = new GameObject("Fly " + canonical, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(layer, false);
        RectTransform rect = (RectTransform)go.transform;
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = SimResourceIcons.FitSize(canonical, sprite, FlyIconPx);
        rect.anchoredPosition = from;
        Image image = go.GetComponent<Image>();
        image.sprite = sprite;
        image.raycastTarget = false;
        if (sprite == null) image.color = new Color(1f, 0.95f, 0.85f, 0.9f);
        go.SetActive(delay >= 0f);
        flyers.Add(new Flyer { rect = rect, from = from, to = to, t = delay, duration = duration, arc = arc, canonical = canonical, releases = releases });
    }

    private void SpawnText(Vector2 at, string content, float delay)
    {
        GameObject go = new GameObject("Collect Text", typeof(RectTransform), typeof(TextMeshProUGUI));
        go.transform.SetParent(layer, false);
        RectTransform rect = (RectTransform)go.transform;
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = new Vector2(320f, 40f);
        rect.anchoredPosition = at;
        TMP_Text text = go.GetComponent<TMP_Text>();
        text.font = RuntimeFontAssetProvider.Resolve();
        text.text = content;
        text.fontSize = 24f;
        text.fontStyle = FontStyles.Bold;
        text.alignment = TextAlignmentOptions.Center;
        text.enableWordWrapping = false;
        text.raycastTarget = false;
        text.color = new Color32(255, 246, 216, 255);
        text.outlineColor = new Color32(59, 42, 24, 255);
        text.outlineWidth = 0.25f;
        text.extraPadding = true;
        text.alpha = 0f;
        texts.Add(new FloatText { rect = rect, text = text, origin = at, t = delay });
    }

    private Vector2 WorldToLayer(Vector3 world, bool isUiWorld = false)
    {
        Vector2 screen = isUiWorld
            ? RectTransformUtility.WorldToScreenPoint(canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null, world)
            : (Vector2)(Camera.main != null ? Camera.main.WorldToScreenPoint(world) : Vector3.zero);
        Camera uiCamera = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
        RectTransformUtility.ScreenPointToLocalPointInRectangle(layer, screen, uiCamera, out Vector2 local);
        return local;
    }

    private void ReleaseHolds(Pending p)
    {
        SimulationResourceBar bar = SimulationResourceBar.Instance;
        if (bar == null) return;
        foreach (ResourceBubbleOutput o in p.outputs) bar.Release(o.canonical);
    }

    private void EnsureSubscribed()
    {
        BackendGameService service = BackendGameService.Instance;
        if (service == subscribedService) return;
        if (subscribedService != null) subscribedService.ProductionCollectApplying -= OnCollectApplied;
        subscribedService = service;
        if (service != null) service.ProductionCollectApplying += OnCollectApplied;
    }
}
