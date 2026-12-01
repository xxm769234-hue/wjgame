using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 未开放地块上的云雾：服务端确认该格还不能放置（等级不够 / 未净化 / 未购买）时，在这一格上方放一朵大云。
///
/// · 云画在所有地块之上，下面带一层淡淡的投影，看起来是浮在地图上方，而不是地块压在云上。
/// · 云不按地块形状裁剪，远大于格子，相邻的云大面积重叠成一整片，并盖到地块区域周围。
/// · 靠近已开放地块的云会自动缩小，只让云边轻轻搭在已开放地块的边缘上，不把它盖住；
///   某一格解锁时，它自己的云散开，周围的云同时向后退，露出一个云朵边缘的缺口。
///
/// 素材是 Resources/UI/LandCloud/CloudDissolve（5×4 序列帧图集：第 0 格为完整云雾，其余 19 格为散开过程）。
/// </summary>
public sealed partial class LandSlotController
{
    private const string CloudSheetResource = "UI/LandCloud/CloudDissolve";
    private const int CloudSheetColumns = 5;
    private const int CloudSheetRows = 4;
    private const string CloudSortingLayer = "Preview";   // 在 Land 之上、Building（气泡、头像、提示）之下
    private const float CloudDissolveSeconds = 1.25f;
    private const float CloudMaxWidthRatio = 3.2f;        // 远离已开放地块时：云宽 = 格子宽 × 该值
    private const float CloudMinWidthRatio = 1.25f;       // 紧挨已开放地块时最小也要盖住自己这一格
    private const float CloudEdgeOverlapRatio = 0.14f;    // 云边搭在已开放地块上的宽度（相对格子宽）
    private const float CloudCoreRatio = 0.43f;           // 云图里「实心」部分的半宽占整张图宽的比例
    private const float CloudCoreAspect = 0.58f;          // 实心部分的高 / 宽
    private const float CloudResizeSpeed = 3.5f;          // 云缩放到新大小的速度（越大越快）

    private static Sprite[] cloudFrames;
    private static bool cloudFramesLoaded;
    private static int cloudLayoutVersion;                 // 任何一格的盖云状态变化都 +1，让所有云重新计算大小
    private static int cloudOpenRectsVersion = -1;
    private static readonly List<Rect> CloudOpenRects = new List<Rect>();

    private SpriteRenderer cloudRenderer;
    private SpriteRenderer cloudShadowRenderer;
    private bool cloudCovering;
    private float cloudDissolveTime = -1f;   // ≥0 表示正在散开
    private int cloudAppliedLayoutVersion = -1;
    private Vector3 cloudBasePosition;
    private float cloudCellWorldWidth;
    private float cloudVariation = 1f;
    private float cloudDriftPhase;
    private float cloudTargetWidth;          // 世界单位
    private float cloudCurrentWidth;

    private static Sprite[] CloudFrames
    {
        get
        {
            if (cloudFramesLoaded) return cloudFrames;
            cloudFramesLoaded = true;
            Texture2D sheet = GameContent.Load<Texture2D>(CloudSheetResource);
            if (sheet == null)
            {
                Debug.LogWarning("Land cloud sheet missing: " + CloudSheetResource);
                return cloudFrames = new Sprite[0];
            }
            float cellWidth = sheet.width / (float)CloudSheetColumns;
            float cellHeight = sheet.height / (float)CloudSheetRows;
            cloudFrames = new Sprite[CloudSheetColumns * CloudSheetRows];
            for (int index = 0; index < cloudFrames.Length; index++)
            {
                int column = index % CloudSheetColumns;
                int rowFromTop = index / CloudSheetColumns;
                Rect rect = new Rect(column * cellWidth, sheet.height - (rowFromTop + 1) * cellHeight, cellWidth, cellHeight);
                Sprite frame = Sprite.Create(sheet, rect, new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
                frame.name = "Land Cloud " + index;
                frame.hideFlags = HideFlags.HideAndDontSave;
                cloudFrames[index] = frame;
            }
            return cloudFrames;
        }
    }

    private bool ShouldHaveCloudCover => hasRemoteUnlockState && !runtimePlacementUnlocked && !IsBuilt && polygonCollider != null;

    /// <summary>按当前解锁状态决定盖云、散开还是直接移除。每次解锁状态变化后调用。</summary>
    private void RefreshCloudCover()
    {
        if (!Application.isPlaying) return;
        // 只在服务端确认过状态之后才盖云：避免地图同步完成前所有格子先盖一层、再集体「散开」
        if (ShouldHaveCloudCover)
        {
            if (cloudCovering && cloudDissolveTime < 0f) return;
            ShowCloudCover();
            cloudLayoutVersion++;
            return;
        }
        if (!cloudCovering)
        {
            cloudLayoutVersion++;   // 这一格刚确认为开放：周围的云要给它让出位置
            return;
        }

        // 真正的解锁（状态仍由服务端确认，且变成可放置）才播放散开；切场景、重置状态等情况直接移除
        bool unlockedNow = hasRemoteUnlockState && runtimePlacementUnlocked && isActiveAndEnabled;
        if (unlockedNow && CloudFrames.Length > 1)
        {
            if (cloudDissolveTime < 0f)
            {
                cloudDissolveTime = 0f;
                cloudLayoutVersion++;   // 周围的云跟着后退
            }
        }
        else
        {
            HideCloudCover();
            cloudLayoutVersion++;
        }
    }

    private static SpriteRenderer EnsureCloudRenderer(Transform parent, string objectName)
    {
        Transform existing = parent.Find(objectName);
        SpriteRenderer renderer = existing != null ? existing.GetComponent<SpriteRenderer>() : null;
        if (renderer != null) return renderer;
        GameObject cloudObject = new GameObject(objectName);
        cloudObject.transform.SetParent(parent, false);
        return cloudObject.AddComponent<SpriteRenderer>();
    }

    private void ShowCloudCover()
    {
        Sprite[] frames = CloudFrames;
        if (frames.Length == 0) return;
        Bounds bounds = polygonCollider.bounds;   // 世界坐标外框
        if (bounds.size.x <= 0.0001f) return;

        if (cloudRenderer == null) cloudRenderer = EnsureCloudRenderer(transform, "Cloud Cover");
        if (cloudShadowRenderer == null) cloudShadowRenderer = EnsureCloudRenderer(transform, "Cloud Cover Shadow");

        // 每格固定的随机数（同一格每次进场景长得一样）
        System.Random random = new System.Random(HasGridPosition ? GridPosition.x * 73 + GridPosition.y * 19 + 7 : SlotId + 7);
        cloudCellWorldWidth = bounds.size.x;
        cloudVariation = 0.92f + (float)random.NextDouble() * 0.2f;
        cloudDriftPhase = (float)random.NextDouble() * Mathf.PI * 2f;
        Vector3 worldCenter = bounds.center + new Vector3(
            ((float)random.NextDouble() - 0.5f) * 0.18f * bounds.size.x,
            ((float)random.NextDouble() - 0.5f) * 0.14f * bounds.size.y, 0f);
        Vector3 local = transform.InverseTransformPoint(worldCenter);
        // 每朵云固定一个不同的深度：同一层级的云按深度排前后，避免重叠处的前后顺序来回跳
        cloudBasePosition = new Vector3(local.x, local.y, -0.03f - random.Next(200) * 0.0004f);
        bool flip = random.Next(2) == 0;

        cloudRenderer.sprite = frames[0];
        cloudRenderer.flipX = flip;
        cloudRenderer.color = Color.white;
        cloudRenderer.maskInteraction = SpriteMaskInteraction.None;
        cloudRenderer.sortingLayerName = CloudSortingLayer;
        cloudRenderer.sortingOrder = 0;
        cloudRenderer.enabled = true;

        // 投影：同一张云图染成深色半透明，往右下偏一点，排在所有云的下面，只会落在地块和书页上
        cloudShadowRenderer.sprite = frames[0];
        cloudShadowRenderer.flipX = flip;
        cloudShadowRenderer.color = new Color(0.20f, 0.16f, 0.12f, 0.16f);
        cloudShadowRenderer.maskInteraction = SpriteMaskInteraction.None;
        cloudShadowRenderer.sortingLayerName = CloudSortingLayer;
        cloudShadowRenderer.sortingOrder = -1;
        cloudShadowRenderer.enabled = true;

        cloudCovering = true;
        cloudDissolveTime = -1f;
        cloudAppliedLayoutVersion = -1;
        cloudCurrentWidth = 0f;   // 第一次直接取目标大小，不做过渡
    }

    private void HideCloudCover()
    {
        cloudCovering = false;
        cloudDissolveTime = -1f;
        if (cloudRenderer != null) cloudRenderer.enabled = false;
        if (cloudShadowRenderer != null) cloudShadowRenderer.enabled = false;
    }

    /// <summary>所有「没有云」的格子的世界外框（已开放、已有地块，或正在散开的格子）。云要避开它们。</summary>
    private static List<Rect> GetCloudOpenRects()
    {
        if (cloudOpenRectsVersion == cloudLayoutVersion) return CloudOpenRects;
        cloudOpenRectsVersion = cloudLayoutVersion;
        CloudOpenRects.Clear();
        LandSlotController[] slots = FindObjectsByType<LandSlotController>(FindObjectsSortMode.None);
        for (int i = 0; i < slots.Length; i++)
        {
            LandSlotController slot = slots[i];
            if (slot == null || slot.polygonCollider == null) continue;
            bool covered = slot.cloudCovering && slot.cloudDissolveTime < 0f;
            if (covered || !slot.hasRemoteUnlockState) continue;   // 还没同步到状态的格子不算开放
            Bounds bounds = slot.polygonCollider.bounds;
            CloudOpenRects.Add(new Rect(bounds.min.x, bounds.min.y, bounds.size.x, bounds.size.y));
        }
        return CloudOpenRects;
    }

    /// <summary>这朵云最大能有多宽：实心部分伸进任何一个开放格子都不超过 CloudEdgeOverlapRatio。</summary>
    private float ResolveCloudTargetWidth()
    {
        float maxWidth = cloudCellWorldWidth * CloudMaxWidthRatio * cloudVariation;
        float minWidth = cloudCellWorldWidth * CloudMinWidthRatio;
        Vector2 center = transform.TransformPoint(cloudBasePosition);
        float overlap = cloudCellWorldWidth * CloudEdgeOverlapRatio;
        float width = maxWidth;
        List<Rect> open = GetCloudOpenRects();
        for (int i = 0; i < open.Count; i++)
        {
            Rect rect = open[i];
            float dx = Mathf.Max(0f, Mathf.Max(rect.xMin - center.x, center.x - rect.xMax)) + overlap;
            float dy = Mathf.Max(0f, Mathf.Max(rect.yMin - center.y, center.y - rect.yMax)) + overlap;
            // 把云的实心部分看成椭圆（半宽 a、半高 a×CloudCoreAspect），让它刚好够到 (dx, dy)
            float halfWidth = Mathf.Sqrt(dx * dx + dy * dy / (CloudCoreAspect * CloudCoreAspect));
            width = Mathf.Min(width, halfWidth / CloudCoreRatio);
        }
        return Mathf.Max(minWidth, width);
    }

    /// <summary>每帧：云轻轻飘动；周围格子状态变化时平滑缩放；散开时按序列帧播放，播完移除。</summary>
    private void UpdateCloudCover()
    {
        if (!cloudCovering || cloudRenderer == null) return;
        Sprite[] frames = CloudFrames;
        if (frames.Length < 2) return;

        if (cloudAppliedLayoutVersion != cloudLayoutVersion)
        {
            cloudAppliedLayoutVersion = cloudLayoutVersion;
            cloudTargetWidth = ResolveCloudTargetWidth();
        }
        cloudCurrentWidth = cloudCurrentWidth <= 0f
            ? cloudTargetWidth
            : Mathf.Lerp(cloudCurrentWidth, cloudTargetWidth, 1f - Mathf.Exp(-CloudResizeSpeed * Time.unscaledDeltaTime));

        float progress = 0f;
        if (cloudDissolveTime >= 0f)
        {
            cloudDissolveTime += Time.unscaledDeltaTime;
            progress = Mathf.Clamp01(cloudDissolveTime / CloudDissolveSeconds);
            if (progress >= 1f)
            {
                HideCloudCover();
                return;
            }
            int frameIndex = 1 + Mathf.Min(frames.Length - 2, Mathf.FloorToInt(progress * (frames.Length - 1)));
            cloudRenderer.sprite = frames[frameIndex];
            cloudShadowRenderer.sprite = frames[frameIndex];
        }

        float lossy = Mathf.Max(0.0001f, transform.lossyScale.x);
        float scale = cloudCurrentWidth * (1f + 0.12f * progress) / (frames[0].bounds.size.x * lossy);   // 散开时略微向外扩
        float drift = Mathf.Sin(Time.unscaledTime * 0.5f + cloudDriftPhase) * 0.02f * cloudCurrentWidth / lossy;
        Vector3 position = cloudBasePosition + new Vector3(drift, 0f, 0f);
        cloudRenderer.transform.localPosition = position;
        cloudRenderer.transform.localScale = new Vector3(scale, scale, 1f);
        float shadowOffset = cloudCellWorldWidth * 0.07f / lossy;
        cloudShadowRenderer.transform.localPosition = position + new Vector3(shadowOffset * 0.5f, -shadowOffset, 0.001f);
        cloudShadowRenderer.transform.localScale = new Vector3(scale, scale, 1f);
    }
}
