using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>一条可收取产出（气泡上显示、收取时升字和飞入用）。</summary>
public struct ResourceBubbleOutput
{
    public string canonical;     // 归一后的中文资源名（查图标、找资源栏格子）
    public string displayName;   // 升字里显示的名字
    public long amount;

    public ResourceBubbleOutput(string canonical, string displayName, long amount)
    {
        this.canonical = canonical;
        this.displayName = string.IsNullOrEmpty(displayName) ? canonical : displayName;
        this.amount = amount;
    }
}

/// <summary>
/// 资源气泡 A「纸签」+ 生产中 ①「图标注色」纸圆。
///
/// 坐标约定：Visual 子物体的本地 1 单位 = 1 个 1080p 参考像素（每帧按镜头反向缩放，屏幕上大小恒定，
/// 缩远看全图时再放大 15%）。锚点（本物体位置）= 小尾巴尖端，由 LandSlotController 放在建筑上方。
/// 整个气泡挂一个 SortingGroup，作为一个整体和相邻地块的建筑、NPC 排序，内部各层用 0–12 的相对顺序。
/// 所有尺寸见《资源气泡A_实施方案.md》第三节。
/// </summary>
public sealed class ResourceBubbleController : MonoBehaviour
{
    private enum Mode { Hidden, Ready, Producing }

    // ---- 纸签尺寸（参考像素）
    private const float TagHeight = 50f;
    private const float TailHeight = 12f;
    private const float IconBox = 40f;
    private const float AmountFontPx = 22f;
    private const float TagCenterY = TailHeight + TagHeight * 0.5f;
    // ---- 生产中纸圆
    private const float DiscRadius = 30f;
    private const float DiscCenterY = DiscRadius + 8f;
    private const float DiscIconBox = DiscRadius * 1.5f;
    // ---- 动画
    private const float FloatAmplitude = 4f;
    private const float FloatSpeed = 2.2f;
    private const float AppearDuration = 0.25f;
    private const float BurstDuration = 0.22f;
    private const float CompletePopDuration = 0.25f;
    private const float ShakeDuration = 0.24f;
    private const float ZoomOutBoost = 0.15f;
    private const float PendingTimeout = 20f;
    private const float ReferenceWidth = 1920f;   // 模拟经营 Canvas 参考分辨率 1920×1080，按宽匹配
    private static readonly Color SilhouetteTint = new Color(0.23f, 0.17f, 0.11f, 0.42f);

    private static readonly Dictionary<Texture, Material> FillMaterials = new Dictionary<Texture, Material>();
    private static float maxOrthographicSizeSeen;
    private static int maxOrthographicCameraId;

    private LandSlotController owner;
    private SortingGroup sortingGroup;
    private Transform visual;
    private BoxCollider2D clickCollider;
    private bool built;
    private Renderer[] footprintRenderers;
    private bool footprintDirty = true;
    private Vector2 footprintCenter;
    private float footprintRadius;
    private bool placementCached;
    private uint placementShapeHash;
    private Vector2[] placementPolygon;
    private Vector2 placementColliderOffset;
    private float placementRequestedScale;
    private Vector2 placementAnchor;
    private Vector2 placementPortraitCenter;
    private float placementPortraitRadius;
    private Vector2 placementCenter;
    private float placementScale;

    // 纸签
    private Transform tagRoot;
    private SpriteRenderer tagShadow, tagBack, tagBody, tagTail, iconBack, icon, sealRenderer, badge;
    private TextMeshPro amountText, badgeText, glyphText;
    private float tagWidth = 110f;

    // 生产中
    private Transform discRoot;
    private SpriteRenderer discShadow, disc, silhouette, shine, timePill;
    private MeshFilter fillFilter;
    private MeshRenderer fillRenderer;
    private Mesh fillMesh;
    private TextMeshPro timeText;
    private Vector2 discIconSize;
    private string producingCanonical;
    private float producingInterval;
    private double producingDueWorkClock;
    private bool producingPaused;
    private float producingPausedRemaining;
    private bool producingDueNotified;

    private readonly List<SpriteRenderer> tagSprites = new List<SpriteRenderer>();
    private readonly List<Color> tagSpriteColors = new List<Color>();

    private Mode mode = Mode.Hidden;
    private bool full;
    private bool pending;
    private float pendingSince;
    private float floatPhase;
    private float appearT, burstT, popT, shakeT;
    private bool hasQueued;
    private Mode queuedMode;
    private System.Action queuedApply;

    public bool IsPending => pending;
    public bool IsShowingReady => mode == Mode.Ready && burstT <= 0f;
    public bool TryGetReadyBounds(out Bounds bounds)
    {
        bounds = default;
        if (!IsShowingReady || pending || clickCollider == null || !clickCollider.enabled) return false;
        bounds = clickCollider.bounds;
        return bounds.size.x > 0f && bounds.size.y > 0f;
    }
    /// <summary>纸签图标的世界坐标（升字、飞入的起点）。</summary>
    public Vector3 IconWorldPosition => icon != null && mode == Mode.Ready ? icon.transform.position : transform.position;

    public void Initialize(LandSlotController slot)
    {
        owner = slot;
        EnsureVisuals();
        floatPhase = (slot != null ? (slot.PlayerLandId * 0.6180339f) % 1f : Random.value) * Mathf.PI * 2f;
        if (mode == Mode.Hidden) ApplyHidden();
    }

    // ------------------------------------------------------------------ 对外状态接口

    public void ShowReady(IReadOnlyList<ResourceBubbleOutput> outputs, bool isFull, string sortingLayerName, int sortingOrder)
    {
        if (outputs == null || outputs.Count == 0) { HideBubble(); return; }
        ResourceBubbleOutput primary = outputs[0];
        int extra = outputs.Count - 1;
        Request(Mode.Ready, () => ApplyReady(primary, extra, isFull, sortingLayerName, sortingOrder));
    }

    /// <param name="paused">该建筑自身被暂停：进度和倒计时固定在 remainingSeconds，不跟工时钟走。</param>
    public void ShowProducing(string canonical, float intervalSeconds, float remainingSeconds, bool paused, string sortingLayerName, int sortingOrder)
    {
        BackendGameService service = BackendGameService.Instance;
        if (service == null || service.CurrentWorkState == null) { HideBubble(); return; }   // 工时暂停不隐藏，只有没有工时状态时才隐藏
        float clampedRemaining = Mathf.Clamp(remainingSeconds, 0f, intervalSeconds);
        double dueWorkClock = service.ProductionWorkClockSeconds + clampedRemaining;
        Request(Mode.Producing, () => ApplyProducing(canonical, intervalSeconds, dueWorkClock, paused, clampedRemaining, sortingLayerName, sortingOrder));
    }

    /// <summary>旧接口，保留兼容：单产出、无满仓。</summary>
    public void Show(string resourceName, int amount, Sprite iconSprite, Color color, string sortingLayerName, int sortingOrder)
    {
        string canonical = SimResourceIcons.Canonical(resourceName);
        ShowReady(new[] { new ResourceBubbleOutput(canonical, resourceName, amount) }, false, sortingLayerName, sortingOrder);
    }

    public void HideBubble()
    {
        Request(Mode.Hidden, ApplyHidden);
    }

    /// <summary>点击后立即进入「收取中」：半透明、不可再点。</summary>
    public void SetPending(bool value)
    {
        pending = value;
        pendingSince = Time.unscaledTime;
        if (clickCollider != null) clickCollider.enabled = mode == Mode.Ready && !pending;
        if (!pending && burstT <= 0f) FlushQueued();   // 正在播「收取成功」时不打断，播完自己会切
    }

    /// <summary>收取失败：左右轻摇两下，恢复可点。</summary>
    public void PlayFailShake()
    {
        shakeT = ShakeDuration;
        SetPending(false);
    }

    /// <summary>服务器确认收取成功：弹一下再消失（0.22 秒），之后切到最新状态（生产中 / 隐藏 / 新的纸签）。</summary>
    public void PlayCollected()
    {
        pending = false;
        if (mode != Mode.Ready) { FlushQueued(); return; }
        burstT = BurstDuration;
        clickCollider.enabled = false;
    }

    // 规则：
    // · 正在播「收取成功」→ 新状态排队，播完再切；
    // · 收取中（等服务器）→ 纸签状态直接刷新（数量可能变），其他状态（隐藏、生产中）先排队，
    //   等确认成功播完消失、或失败恢复后再切。这样 30 秒轮询、一键收取前的清空都不会把收取中的纸签直接抹掉。
    private void Request(Mode next, System.Action apply)
    {
        EnsureVisuals();
        if (burstT > 0f || pending && mode == Mode.Ready && next != Mode.Ready)
        {
            hasQueued = true; queuedMode = next; queuedApply = apply;
            return;
        }
        if (next == Mode.Ready) hasQueued = false;
        if (next == Mode.Ready && mode != Mode.Ready) appearT = AppearDuration;
        apply();
    }

    private void FlushQueued()
    {
        if (!hasQueued) return;
        hasQueued = false;
        System.Action apply = queuedApply;
        queuedApply = null;
        if (queuedMode == Mode.Ready && mode != Mode.Ready) appearT = AppearDuration;
        apply?.Invoke();
    }

    // ------------------------------------------------------------------ 应用状态

    private void ApplyHidden()
    {
        mode = Mode.Hidden;
        pending = false;
        burstT = 0f;
        if (tagRoot != null) tagRoot.gameObject.SetActive(false);
        if (discRoot != null) discRoot.gameObject.SetActive(false);
        if (clickCollider != null) clickCollider.enabled = false;
    }

    private void ApplyReady(ResourceBubbleOutput primary, int extra, bool isFull, string layer, int order)
    {
        mode = Mode.Ready;
        full = isFull;
        SetSorting(layer, order);
        gameObject.SetActive(true);
        discRoot.gameObject.SetActive(false);
        tagRoot.gameObject.SetActive(true);

        amountText.text = "+" + primary.amount.ToString("N0");
        amountText.ForceMeshUpdate();
        float textWidth = Mathf.Max(24f, amountText.GetPreferredValues(amountText.text).x);
        tagWidth = IconBox + textWidth + 30f;
        float left = -tagWidth * 0.5f;

        SetSliced(tagShadow, tagWidth + 24f, TagHeight + 24f, new Vector2(0f, TagCenterY - 4f));
        SetSliced(tagBody, tagWidth, TagHeight, new Vector2(0f, TagCenterY));
        tagBody.sprite = SimHudArt.Get(isFull ? "tag_body_red" : "tag_body_ink");
        tagTail.sprite = SimHudArt.Get(isFull ? "tag_tail_red" : "tag_tail_ink");
        tagTail.transform.localPosition = new Vector3(0f, TailHeight, 0f);

        tagBack.gameObject.SetActive(extra > 0);
        if (extra > 0) SetSliced(tagBack, tagWidth, TagHeight, new Vector2(5f, TagCenterY + 5f));

        Vector2 iconCenter = new Vector2(left + 8f + IconBox * 0.5f, TagCenterY);
        iconBack.transform.localPosition = iconCenter;
        iconBack.transform.localScale = Vector3.one * (IconBox / 32f);   // disc_white = 64 px / PPU2 = 32 单位
        iconBack.color = SimHudArt.CategoryTint(primary.canonical);

        Sprite sprite = SimResourceIcons.Load(primary.canonical);
        icon.sprite = sprite;
        icon.gameObject.SetActive(sprite != null);
        glyphText.gameObject.SetActive(sprite == null);
        if (sprite != null)
        {
            FitSprite(icon, SimResourceIcons.FitSize(primary.canonical, sprite, IconBox * 0.95f));
            icon.transform.localPosition = iconCenter;
        }
        else
        {
            glyphText.text = SimResourceIcons.FallbackGlyph(primary.canonical);
            glyphText.transform.localPosition = iconCenter;
            iconBack.color = new Color(SimHudArt.Ink.r, SimHudArt.Ink.g, SimHudArt.Ink.b, 0.18f);
        }

        amountText.rectTransform.pivot = new Vector2(0f, 0.5f);
        amountText.transform.localPosition = new Vector3(left + IconBox + 16f, TagCenterY + 1f, 0f);

        badge.gameObject.SetActive(extra > 0);
        badgeText.gameObject.SetActive(extra > 0);
        if (extra > 0)
        {
            Vector2 badgeCenter = new Vector2(tagWidth * 0.5f + 7f, TailHeight + TagHeight + 3f);
            SetSliced(badge, 30f, 18f, badgeCenter);
            badgeText.text = "+" + extra;
            badgeText.transform.localPosition = badgeCenter;
        }

        sealRenderer.gameObject.SetActive(isFull);
        if (isFull) sealRenderer.transform.localPosition = new Vector3(tagWidth * 0.5f - 2f, TailHeight + TagHeight - 3f, 0f);

        CaptureTagColors();
        footprintDirty = true;
        clickCollider.enabled = !pending;
        name = "Resource Bubble (" + primary.canonical + ")";
    }

    private void ApplyProducing(string canonical, float interval, double dueWorkClock, bool paused, float pausedRemaining, string layer, int order)
    {
        mode = Mode.Producing;
        pending = false;
        SetSorting(layer, order);
        gameObject.SetActive(true);
        tagRoot.gameObject.SetActive(false);
        discRoot.gameObject.SetActive(true);
        clickCollider.enabled = false;   // 生产中不挡点击，点到的是地块本身

        producingCanonical = canonical;
        producingInterval = Mathf.Max(1f, interval);
        producingDueWorkClock = dueWorkClock;
        producingPaused = paused;
        producingPausedRemaining = pausedRemaining;

        Sprite sprite = SimResourceIcons.Load(canonical);
        silhouette.sprite = sprite;
        silhouette.color = SilhouetteTint;
        discIconSize = SimResourceIcons.FitSize(canonical, sprite, DiscIconBox, 1.1f);   // 圆形容器：宽不超过 49.5，留出圆边
        if (sprite != null)
        {
            FitSprite(silhouette, discIconSize);
            fillRenderer.sharedMaterial = GetFillMaterial(sprite.texture);
        }
        silhouette.gameObject.SetActive(sprite != null);
        fillRenderer.gameObject.SetActive(sprite != null);
        UpdateProducingVisual();
        footprintDirty = true;
        name = "Resource Bubble (生产中 " + canonical + ")";
    }

    // ------------------------------------------------------------------ 每帧

    private void LateUpdate()
    {
        if (!built || mode == Mode.Hidden && burstT <= 0f && !pending) return;
        float dt = Time.unscaledDeltaTime;
        float scale = ScreenConstantScale();
        float anim = 1f;
        float alpha = pending ? 0.7f : 1f;
        Vector3 offset = Vector3.zero;

        if (burstT > 0f)
        {
            burstT = Mathf.Max(0f, burstT - dt);
            float q = 1f - burstT / BurstDuration;
            anim = q < 0.4f ? 1f + 0.18f * q / 0.4f : 1.18f * (1f - (q - 0.4f) / 0.6f);
            alpha = 1f - Mathf.Max(0f, (q - 0.4f) / 0.6f);
            if (burstT <= 0f)
            {
                // 播完：有排队状态就切过去；没有就先隐藏，再让地块按当前数据重画一次（可能又是一张新纸签）
                if (hasQueued) FlushQueued();
                else { ApplyHidden(); if (owner != null) owner.RefreshResourceBubbleState(); }
                anim = 1f; alpha = 1f;
            }
        }

        if (pending && Time.unscaledTime - pendingSince > PendingTimeout) SetPending(false);   // 兜底：回调丢失也不会永远半透明

        if (mode == Mode.Ready)
        {
            offset.y = Mathf.Sin(Time.unscaledTime * FloatSpeed + floatPhase) * FloatAmplitude;
            if (appearT > 0f)
            {
                appearT = Mathf.Max(0f, appearT - dt);
                float q = 1f - appearT / AppearDuration;
                anim *= q < 0.6f ? 0.6f + 0.55f * q / 0.6f : 1.15f - 0.15f * (q - 0.6f) / 0.4f;
            }
            if (shakeT > 0f)
            {
                shakeT = Mathf.Max(0f, shakeT - dt);
                float q = 1f - shakeT / ShakeDuration;
                offset.x = Mathf.Sin(q * Mathf.PI * 4f) * 4f * (1f - q);
            }
            tagRoot.localRotation = full ? Quaternion.Euler(0f, 0f, Mathf.Sin(Time.unscaledTime * 9f) * 2f) : Quaternion.identity;
            ApplyTagAlpha(alpha);
        }
        else if (mode == Mode.Producing)
        {
            UpdateProducingVisual();
            if (popT > 0f)
            {
                popT = Mathf.Max(0f, popT - dt);
                anim *= 1f + 0.12f * Mathf.Sin((1f - popT / CompletePopDuration) * Mathf.PI);
            }
        }

        ApplyPlacement(offset, scale, anim);
        if (clickCollider.enabled)
        {
            float displayedScale = visual.localScale.x;
            clickCollider.size = new Vector2(tagWidth + 12f, TagHeight + TailHeight + 8f) * displayedScale;
            clickCollider.offset = new Vector2(0f, (TailHeight + TagHeight) * 0.5f * displayedScale) + (Vector2)visual.localPosition;
        }
    }

    private void ApplyPlacement(Vector3 offset, float requestedScale, float animationScale)
    {
        if (owner == null || owner.Collider == null || mode == Mode.Hidden) return;
        if (footprintDirty) MeasureFootprint();
        PolygonCollider2D polygon = owner.Collider;
        uint shapeHash = polygon.GetShapeHash();
        if (placementPolygon == null || shapeHash != placementShapeHash || polygon.offset != placementColliderOffset)
        {
            var outline = new List<Vector2>(ShapeHelper.GetLargestPath(polygon));
            if (outline.Count > 8)
            {
                Vector2 minimum = outline[0];
                Vector2 maximum = outline[0];
                foreach (Vector2 point in outline) { minimum = Vector2.Min(minimum, point); maximum = Vector2.Max(maximum, point); }
                outline.Add(outline[0]);
                var simplified = new List<Vector2>();
                LineUtility.Simplify(outline, Mathf.Min(maximum.x - minimum.x, maximum.y - minimum.y) * .002f, simplified);
                if (simplified.Count > 1 && simplified[0] == simplified[simplified.Count - 1]) simplified.RemoveAt(simplified.Count - 1);
                if (simplified.Count >= 3) outline = simplified;
            }
            placementPolygon = outline.ToArray();
        }
        bool hasPortrait = owner.TryGetResidentPortraitCircle(out Vector2 portraitCenter, out float portraitRadius);
        if (!hasPortrait) { portraitCenter = Vector2.zero; portraitRadius = 0f; }
        Vector2 anchor = transform.localPosition;
        if (!placementCached || shapeHash != placementShapeHash || polygon.offset != placementColliderOffset
            || !Mathf.Approximately(requestedScale, placementRequestedScale) || anchor != placementAnchor
            || portraitCenter != placementPortraitCenter || !Mathf.Approximately(portraitRadius, placementPortraitRadius))
        {
            Vector2 preferred = anchor + footprintCenter * requestedScale;
            bool placed = ResourceBubblePlacement.TryFit(placementPolygon, preferred,
                footprintRadius * requestedScale, hasPortrait, portraitCenter, portraitRadius,
                out placementCenter, out float fittedRadius);
            placementScale = placed ? Mathf.Min(requestedScale, fittedRadius / footprintRadius) : 0f;
            placementShapeHash = shapeHash;
            placementColliderOffset = polygon.offset;
            placementRequestedScale = requestedScale;
            placementAnchor = anchor;
            placementPortraitCenter = portraitCenter;
            placementPortraitRadius = portraitRadius;
            placementCached = true;
        }
        bool visible = placementScale > 0f;
        visual.gameObject.SetActive(visible);
        clickCollider.enabled = visible && mode == Mode.Ready && !pending && burstT <= 0f;
        visual.localPosition = (Vector3)(placementCenter - anchor - footprintCenter * placementScale) + offset * placementScale;
        visual.localScale = Vector3.one * (placementScale * animationScale);
    }

    private void MeasureFootprint()
    {
        if (!visual.gameObject.activeSelf) visual.gameObject.SetActive(true);
        if (Mathf.Abs(visual.localScale.x) < .0001f) visual.localScale = Vector3.one;
        Bounds bounds = new Bounds();
        bool initialized = false;
        foreach (Renderer renderer in footprintRenderers)
        {
            if (!renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;
            TMP_Text text = renderer.GetComponent<TMP_Text>();
            if (text != null) text.ForceMeshUpdate();
            Bounds local = renderer.localBounds;
            for (int corner = 0; corner < 4; corner++)
            {
                Vector3 point = new Vector3((corner & 1) == 0 ? local.min.x : local.max.x,
                    (corner & 2) == 0 ? local.min.y : local.max.y, 0f);
                point = visual.InverseTransformPoint(renderer.transform.TransformPoint(point));
                if (!initialized) { bounds = new Bounds(point, Vector3.zero); initialized = true; }
                else bounds.Encapsulate(point);
            }
        }
        if (mode == Mode.Ready)
        {
            bounds.Encapsulate(new Vector3(-tagWidth * .5f - 6f, -4f));
            bounds.Encapsulate(new Vector3(tagWidth * .5f + 6f, TailHeight + TagHeight + 4f));
        }
        footprintCenter = bounds.center;
        float reach = ((Vector2)bounds.extents).magnitude;
        float originDistance = footprintCenter.magnitude;
        footprintRadius = Mathf.Max(originDistance, reach * 1.18f + originDistance * .18f)
            + (reach + originDistance) * .04f + 8f;
        footprintDirty = false;
        placementCached = false;
    }

    private void UpdateProducingVisual()
    {
        BackendGameService service = BackendGameService.Instance;
        if (service == null || service.CurrentWorkState == null)
        {
            HideBubble();
            return;
        }
        // 工时钟只在生产进行时前进，所以暂停 / 工时耗尽时 remaining 不变，进度条和倒计时停在原地
        float remaining = producingPaused
            ? Mathf.Clamp(producingPausedRemaining, 0f, producingInterval)
            : Mathf.Clamp((float)(producingDueWorkClock - service.ProductionWorkClockSeconds), 0f, producingInterval);
        float progress = Mathf.Clamp01(1f - remaining / Mathf.Max(1f, producingInterval));

        UpdateFillMesh(progress);

        float halfIcon = discIconSize.y * 0.5f;
        float lineY = -halfIcon + discIconSize.y * progress;
        bool showLine = progress > 0.02f && progress < 0.98f;
        shine.gameObject.SetActive(showLine);
        if (showLine)
        {
            float halfWidth = Mathf.Sqrt(Mathf.Max(0f, DiscRadius * DiscRadius - lineY * lineY)) * 0.8f;
            // 液面亮线：白色药丸压扁成 1.5 像素高（pill_white 原尺寸 18×18 单位）
            shine.transform.localPosition = new Vector3(0f, DiscCenterY + lineY, 0f);
            shine.transform.localScale = new Vector3(Mathf.Max(4f, halfWidth * 2f) / 18f, 1.5f / 18f, 1f);
        }

        int seconds = Mathf.CeilToInt(remaining);
        string label = seconds >= 3600 ? (seconds / 3600) + ":" + (seconds % 3600 / 60).ToString("00") + ":" + (seconds % 60).ToString("00")
            : (seconds / 60) + ":" + (seconds % 60).ToString("00");
        if (timeText.text != label)
        {
            timeText.text = label;
            float tw = timeText.GetPreferredValues(label).x + 12f;
            if (!Mathf.Approximately(timePill.size.x, tw)) footprintDirty = true;
            SetSliced(timePill, tw, 18f, new Vector2(0f, DiscCenterY - DiscRadius - 6f));
            timeText.transform.localPosition = new Vector3(0f, DiscCenterY - DiscRadius - 6f, 0f);
        }

        if (remaining > 0.5f) producingDueNotified = false;
        else if (remaining <= 0f && !producingDueNotified && !producingPaused && service.IsProductionClockRunning)
        {
            producingDueNotified = true;
            popT = CompletePopDuration;
            if (owner != null) owner.NotifyProductionDue();   // 本地倒计时到点 → 请求一次产出刷新，服务器确认后换成纸签
        }
    }

    private void UpdateFillMesh(float progress)
    {
        if (silhouette.sprite == null) return;
        Sprite sprite = silhouette.sprite;
        Rect uvRect = sprite.textureRect;
        float tw = sprite.texture.width, th = sprite.texture.height;
        float u0 = uvRect.xMin / tw, u1 = uvRect.xMax / tw, v0 = uvRect.yMin / th, v1 = uvRect.yMax / th;
        float w = discIconSize.x * 0.5f, h = discIconSize.y;
        float top = -h * 0.5f + h * progress;
        float vTop = Mathf.Lerp(v0, v1, progress);
        if (fillMesh == null) { fillMesh = new Mesh { name = "ResourceBubbleFill" }; fillMesh.MarkDynamic(); fillFilter.sharedMesh = fillMesh; }
        fillMesh.Clear();
        fillMesh.vertices = new[] { new Vector3(-w, -h * 0.5f), new Vector3(w, -h * 0.5f), new Vector3(w, top), new Vector3(-w, top) };
        fillMesh.uv = new[] { new Vector2(u0, v0), new Vector2(u1, v0), new Vector2(u1, vTop), new Vector2(u0, vTop) };
        fillMesh.colors = new[] { Color.white, Color.white, Color.white, Color.white };
        fillMesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };
        fillMesh.RecalculateBounds();
    }

    private float ScreenConstantScale()
    {
        Camera cam = Camera.main;
        if (cam == null || !cam.orthographic) return 0.01f;
        if (maxOrthographicCameraId != cam.GetInstanceID()) { maxOrthographicCameraId = cam.GetInstanceID(); maxOrthographicSizeSeen = 0f; }
        maxOrthographicSizeSeen = Mathf.Max(maxOrthographicSizeSeen, cam.orthographicSize);   // MapCameraController 开场就把镜头放到最远
        float zoomOut = Mathf.InverseLerp(maxOrthographicSizeSeen * 0.5f, maxOrthographicSizeSeen, cam.orthographicSize);
        float worldPerPixel = cam.orthographicSize * 2f * cam.aspect / ReferenceWidth;
        float parentScale = Mathf.Max(0.0001f, transform.parent != null ? transform.parent.lossyScale.x : 1f);
        return worldPerPixel * (1f + ZoomOutBoost * zoomOut) / parentScale;
    }

    // ------------------------------------------------------------------ 点击

    private void OnMouseDown()
    {
        if (mode != Mode.Ready || pending || burstT > 0f) return;
        if (PlayerOnboardingInputLock.IsLocked) return;
        if (GameplayPointerGuard.IsCurrentPointerBlocked()) return;
        if (owner != null) owner.CollectReadyResource();
    }

    // ------------------------------------------------------------------ 构建

    private void EnsureVisuals()
    {
        if (built) return;
        built = true;

        sortingGroup = gameObject.GetComponent<SortingGroup>();
        if (sortingGroup == null) sortingGroup = gameObject.AddComponent<SortingGroup>();

        visual = new GameObject("Visual").transform;
        visual.SetParent(transform, false);

        tagRoot = new GameObject("Tag").transform; tagRoot.SetParent(visual, false);
        tagShadow = MakeSprite("Shadow", tagRoot, "tag_shadow", 0, true);
        tagBack = MakeSprite("Back", tagRoot, "tag_back", 1, true);
        tagBody = MakeSprite("Body", tagRoot, "tag_body_ink", 2, true);
        tagTail = MakeSprite("Tail", tagRoot, "tag_tail_ink", 3, false);
        iconBack = MakeSprite("IconBack", tagRoot, "disc_white", 4, false);
        icon = MakeSprite("Icon", tagRoot, null, 5, false);
        glyphText = MakeText("Glyph", tagRoot, 22f, SimHudArt.Ink, 6, TextAlignmentOptions.Center, false);
        amountText = MakeText("Amount", tagRoot, AmountFontPx, SimHudArt.Ink, 6, TextAlignmentOptions.MidlineLeft);
        badge = MakeSprite("Badge", tagRoot, "pill_white", 7, true); badge.color = SimHudArt.BadgeBrown;
        badgeText = MakeText("BadgeText", tagRoot, 13f, Color.white, 8, TextAlignmentOptions.Center);
        sealRenderer = MakeSprite("Seal", tagRoot, "seal_full", 9, false);

        discRoot = new GameObject("Producing").transform; discRoot.SetParent(visual, false);
        discShadow = MakeSprite("DiscShadow", discRoot, "disc_shadow", 0, false); discShadow.transform.localPosition = new Vector3(0f, DiscCenterY - 3f, 0f);
        disc = MakeSprite("Disc", discRoot, "disc_paper", 1, false); disc.transform.localPosition = new Vector3(0f, DiscCenterY, 0f);
        silhouette = MakeSprite("Silhouette", discRoot, null, 2, false); silhouette.transform.localPosition = new Vector3(0f, DiscCenterY, 0f);
        GameObject fillObject = new GameObject("Fill", typeof(MeshFilter), typeof(MeshRenderer));
        fillObject.transform.SetParent(discRoot, false);
        fillObject.transform.localPosition = new Vector3(0f, DiscCenterY, 0f);
        fillFilter = fillObject.GetComponent<MeshFilter>();
        fillRenderer = fillObject.GetComponent<MeshRenderer>();
        fillRenderer.sortingOrder = 3;
        fillRenderer.shadowCastingMode = ShadowCastingMode.Off;
        fillRenderer.receiveShadows = false;
        shine = MakeSprite("Shine", discRoot, "pill_white", 4, false); shine.color = new Color(1f, 1f, 1f, 0.8f);
        timePill = MakeSprite("TimePill", discRoot, "pill_white", 5, true); timePill.color = SimHudArt.Ink;
        timeText = MakeText("Time", discRoot, 13f, SimHudArt.Paper, 6, TextAlignmentOptions.Center);

        clickCollider = gameObject.GetComponent<BoxCollider2D>();
        if (clickCollider == null) clickCollider = gameObject.AddComponent<BoxCollider2D>();
        clickCollider.isTrigger = true;
        clickCollider.enabled = false;

        CircleCollider2D legacy = gameObject.GetComponent<CircleCollider2D>();   // 旧版气泡的圆形碰撞体
        if (legacy != null) Destroy(legacy);
        footprintRenderers = visual.GetComponentsInChildren<Renderer>(true);
    }

    private SpriteRenderer MakeSprite(string objectName, Transform parent, string art, int order, bool sliced)
    {
        GameObject go = new GameObject(objectName);
        go.transform.SetParent(parent, false);
        SpriteRenderer renderer = go.AddComponent<SpriteRenderer>();
        if (art != null) renderer.sprite = SimHudArt.Get(art);
        renderer.sortingOrder = order;
        if (sliced) renderer.drawMode = SpriteDrawMode.Sliced;
        return renderer;
    }

    private TextMeshPro MakeText(string objectName, Transform parent, float px, Color color, int order, TextAlignmentOptions alignment, bool numeric = true)
    {
        GameObject go = new GameObject(objectName, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        TextMeshPro text = go.AddComponent<TextMeshPro>();
        // 数字用主页同款思源黑体 Bold；汉字（首字兜底）用全工程通用字体加粗，保证字形一定有
        bool useBold = numeric && SimulationHudStyle.HasBoldFont;
        text.font = useBold ? SimulationHudStyle.BoldFont : RuntimeFontAssetProvider.Resolve();
        text.fontStyle = useBold ? FontStyles.Normal : FontStyles.Bold;
        text.fontSize = px * 10f;   // TextMeshPro（非 UGUI）字号 10 ≈ 1 世界单位；Visual 里 1 单位 = 1 参考像素
        text.color = color;
        text.alignment = alignment;
        text.enableWordWrapping = false;
        text.overflowMode = TextOverflowModes.Overflow;
        text.rectTransform.sizeDelta = new Vector2(200f, px * 1.6f);
        text.GetComponent<MeshRenderer>().sortingOrder = order;
        return text;
    }

    private void SetSorting(string layer, int order)
    {
        sortingGroup.sortingLayerName = layer;
        sortingGroup.sortingOrder = order;
    }

    private static void SetSliced(SpriteRenderer renderer, float width, float height, Vector2 center)
    {
        renderer.size = new Vector2(width, height);
        renderer.transform.localPosition = new Vector3(center.x, center.y, 0f);
    }

    private static void FitSprite(SpriteRenderer renderer, Vector2 size)
    {
        Vector2 bounds = renderer.sprite.bounds.size;
        renderer.transform.localScale = new Vector3(size.x / Mathf.Max(0.0001f, bounds.x), size.y / Mathf.Max(0.0001f, bounds.y), 1f);
    }

    private static Material GetFillMaterial(Texture texture)
    {
        if (texture == null) return null;
        if (FillMaterials.TryGetValue(texture, out Material material) && material != null) return material;
        material = new Material(Shader.Find("Sprites/Default")) { name = "ResourceBubbleFill " + texture.name, mainTexture = texture };
        FillMaterials[texture] = material;
        return material;
    }

    private void CaptureTagColors()
    {
        tagSprites.Clear(); tagSpriteColors.Clear(); appliedAlpha = -1f;
        foreach (SpriteRenderer renderer in tagRoot.GetComponentsInChildren<SpriteRenderer>(true))
        {
            tagSprites.Add(renderer); tagSpriteColors.Add(renderer.color);
        }
    }

    private float appliedAlpha = -1f;

    private void ApplyTagAlpha(float alpha)
    {
        if (Mathf.Approximately(alpha, appliedAlpha)) return;
        appliedAlpha = alpha;
        for (int i = 0; i < tagSprites.Count; i++)
        {
            Color c = tagSpriteColors[i]; c.a *= alpha; tagSprites[i].color = c;
        }
        amountText.alpha = alpha; badgeText.alpha = alpha; glyphText.alpha = alpha;
    }

    private void OnDestroy()
    {
        if (fillMesh != null) Destroy(fillMesh);
    }
}
