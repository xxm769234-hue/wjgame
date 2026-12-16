using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Owns one map shape, its mask range, and the land currently built there.</summary>
[RequireComponent(typeof(PolygonCollider2D))]
public sealed partial class LandSlotController : MonoBehaviour
{
    private const int UnassignedSortingOrder = int.MinValue;
    private static int nextRuntimeSortingOffset;

    [SerializeField] private int slotId;
    [SerializeField] private SpriteRenderer landRenderer;
    [SerializeField] private SpriteMask spriteMask;
    [SerializeField] private PolygonCollider2D polygonCollider;

    [Header("Grid")]
    [SerializeField] private bool useManualGridPosition;
    [SerializeField] private Vector2Int gridPosition;

    [Header("Rendering Layers")]
    [SerializeField] private string landSortingLayer = "Land";
    [SerializeField] private int sortingOrderBase = 100;
    [SerializeField, Min(3)] private int sortingOrderStep = 10;
    [SerializeField, Min(0.001f)] private float outlineWidth = 0.06f;
    [SerializeField] private Color outlineColor = Color.black;
    [SerializeField] private Color purificationOutlineColor = new Color(0.2f, 0.76f, 0.67f, 0.95f);
    [SerializeField] private Color unpurchasedOutlineColor = new Color(0.76f, 0.79f, 0.8f, 0.9f);
    [SerializeField] private int outlineSortingOrderOffset = 2;
    [SerializeField] private string buildingSortingLayer = "Building";
    [SerializeField] private int buildingSortingOrderOffset = 5;
    [SerializeField] private int npcSortingOrderOffset = 8;

    [Header("Purification Overlay")]
    [SerializeField] private Sprite purificationOverlaySprite;
    [SerializeField] private Color purificationOverlayTint = Color.white;

    [Header("Resource Bubble")]
    [SerializeField] private Vector2 resourceBubbleOffset = new Vector2(0f, 2.1f);
    [SerializeField] private int resourceBubbleSortingOrderOffset = 12;
    [Tooltip("气泡A：生产中是否在建筑上方显示「图标注色」纸圆")]
    [SerializeField] private bool showProducingIndicator = true;
    [Tooltip("气泡A：全局工时有效时，仍隐藏以下建筑状态的生产中纸圆")]
    [SerializeField] private string[] nonProducingStatuses = { "PAUSED", "STOPPED", "IDLE", "FULL", "NO_FUEL", "WAITING" };

    private int runtimeSortingOrder = UnassignedSortingOrder;
    private int runtimePlayerLandId;
    private LandConfig currentLand;
    private BuildingConfig currentBuilding;
    private NpcConfig currentNpc;
    private SpriteRenderer buildingRenderer;
    private SpriteRenderer npcRenderer;
    private SpriteRenderer simulationShapeRenderer;
    private SpriteRenderer purificationOverlayRenderer;
    private ResourceBubbleController resourceBubble;
    private LineRenderer outlineRenderer;
    private bool hasGridPosition;
    private int playerBuildingId;
    private int buildingLevel = 1;
    private BuildingRuntimeStatus buildingStatus = BuildingRuntimeStatus.COMPLETED;
    private float buildingStartedAt;
    private float buildingEndsAt;
    private float buildingDuration;
    private bool remoteCompletionPending;
    private float nextRemoteCompletionAttemptAt;
    private bool resourceReady;
    private string remoteResourceName;
    private long remoteResourceAmount;
    // 气泡A
    private readonly List<ResourceBubbleOutput> readyOutputs = new List<ResourceBubbleOutput>();
    private bool storageFull;
    private double? productionSnapshotWorkClock;
    private bool productionClockRunning;
    private bool productionClockKnown;
    private bool productionDueRefreshPending;
    private static float nextProductionDueRefreshAt;
    private bool runtimeUnlocked = true;
    private int runtimeUnlockUnitIndex = -1;
    private int runtimeRequiredPlayerLevel = 1;
    private bool runtimeRequiresPurification;
    private bool runtimePurified = true;
    private bool runtimePurificationAvailable;
    private bool runtimeRequiresGoldPurchase;
    private bool runtimePurchased = true;
    private bool runtimePurchaseAvailable;
    private bool runtimePlacementUnlocked = true;
    private long runtimePurchaseGoldCost;
    private LandPurchaseQuote runtimePurchaseQuote;
    private long runtimePurificationItemId;
    private string runtimePurificationItemKey = string.Empty;
    private long runtimePurificationItemAmount;
    private bool hasRemoteUnlockState;
    private bool hasRuntimeLayoutGridPosition;
    private TextMeshPro purchaseIndicator;
    private int purificationPanelOpenedFrame = -1;
    private readonly List<ProductionResponse> latestProductions = new List<ProductionResponse>();
    private static Material outlineMaterial;
    private static Sprite fallbackPurificationOverlaySprite;

    public int SlotId => slotId;
    public bool HasRemotePlayerLandId => runtimePlayerLandId > 0;
    public int RemotePlayerLandId => runtimePlayerLandId;
    public LandConfig CurrentLand => currentLand;
    public BuildingConfig CurrentBuilding => currentBuilding;
    public NpcConfig CurrentNpc => currentNpc;
    public bool IsBuilt => currentLand != null;
    public bool HasBuilding => currentBuilding != null;
    public bool HasNpc => currentNpc != null;
    public int PlayerLandId => runtimePlayerLandId > 0 ? runtimePlayerLandId : slotId > 0 ? slotId : GridPosition.x * 1000 + GridPosition.y + 1;
    public int PlayerBuildingId => playerBuildingId;
    public int BuildingLevel => HasBuilding ? buildingLevel : 0;
    public BuildingRuntimeStatus BuildingStatus => buildingStatus;
    public bool IsBuildingCompleted => HasBuilding && buildingStatus == BuildingRuntimeStatus.COMPLETED;
    public bool IsBuildingInProgress => HasBuilding && (buildingStatus == BuildingRuntimeStatus.BUILDING || buildingStatus == BuildingRuntimeStatus.UPGRADING);
    public float BuildingRemainingSeconds => IsBuildingInProgress ? Mathf.Max(0f, buildingEndsAt - Time.realtimeSinceStartup) : 0f;
    public float BuildingProgress => IsBuildingInProgress && buildingDuration > 0f ? Mathf.Clamp01((Time.realtimeSinceStartup - buildingStartedAt) / buildingDuration) : IsBuildingCompleted ? 1f : 0f;
    public bool HasResourceReady => resourceReady;
    /// <summary>气泡A：有可收取产出且至少一种已达仓库上限（满仓会暂停产出）。</summary>
    public bool IsStorageFull => resourceReady && storageFull;
    public IReadOnlyList<ProductionResponse> LatestProductions => latestProductions;
    public float GetProductionRemainingSeconds(ProductionResponse production)
    {
        if (production == null || production.playerBuildingId != playerBuildingId) return 0f;
        double remaining = System.Math.Max(0L, production.remainingSeconds);
        BackendGameService service = BackendGameService.Instance;
        bool full = production.storageCapacity > 0 && production.storedAmount >= production.storageCapacity;
        if (!productionSnapshotWorkClock.HasValue && service != null && service.CurrentWorkState != null)
            productionSnapshotWorkClock = service.ProductionWorkClockSeconds;
        if (IsBuildingCompleted && !full && !IsProductionStatusStopped(production)
            && service != null && service.CurrentWorkState != null && productionSnapshotWorkClock.HasValue)
            remaining -= System.Math.Max(0d, service.ProductionWorkClockSeconds - productionSnapshotWorkClock.Value);
        return Mathf.Clamp((float)remaining, 0f, Mathf.Max(0, production.produceIntervalSeconds));
    }

    public bool IsProductionStatusStopped(ProductionResponse production)
    {
        if (production == null) return true;
        string status = (production.status ?? string.Empty).Trim().ToUpperInvariant();
        return IsNonProducingStatus(status) || status == "STORAGE_FULL" || status == "NO_MATERIAL"
            || status == "NO_MATERIALS" || status == "INSUFFICIENT_MATERIALS";
    }
    public PolygonCollider2D Collider => polygonCollider;
    public Vector3 CenterWorld => polygonCollider != null ? ShapeHelper.GetWorldCentroid(polygonCollider) : transform.position;
    public Vector2Int GridPosition => gridPosition;
    public bool HasGridPosition => hasGridPosition || useManualGridPosition;
    public bool UsesManualGridPosition => useManualGridPosition;
    public bool UsesRuntimeLayoutGridPosition => hasRuntimeLayoutGridPosition;
    public bool IsUnlocked => runtimeUnlocked;
    public int UnlockUnitIndex => runtimeUnlockUnitIndex;
    public int RequiredPlayerLevel => runtimeRequiredPlayerLevel;
    public bool RequiresPurification => runtimeRequiresPurification;
    public bool IsPurified => !runtimeRequiresPurification || runtimePurified;
    public bool IsPurificationAvailable => hasRemoteUnlockState ? runtimePurificationAvailable
        : runtimePurificationAvailable || runtimeUnlocked && runtimeRequiresPurification && !runtimePurified;
    public bool RequiresGoldPurchase => runtimeRequiresGoldPurchase && runtimePurchaseQuote?.UnlockMode != "DIAMOND";
    public bool IsPurchased => !runtimeRequiresGoldPurchase || runtimePurchased;
    public bool IsPurchaseAvailable => runtimePurchaseAvailable;
    public bool IsPlacementUnlocked => runtimePlacementUnlocked;
    public long PurchaseGoldCost => runtimePurchaseGoldCost;
    public long PurificationItemId => runtimePurificationItemId;
    public string PurificationItemKey => runtimePurificationItemKey;
    public long PurificationItemAmount => runtimePurificationItemAmount;

    public LandPurchaseQuote CreatePurchaseQuote(int playerId)
    {
        return runtimePurchaseQuote?.ForPlayer(playerId);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetSortingOrderAllocator()
    {
        nextRuntimeSortingOffset = 0;
    }

    private void Awake()
    {
        int landSlotLayer = LayerMask.NameToLayer("LandSlot");
        if (landSlotLayer >= 0) gameObject.layer = landSlotLayer;
        SortingGroup parentSortingGroup = GetComponentInParent<SortingGroup>();
        if (parentSortingGroup != null) parentSortingGroup.enabled = false;
        ResolveReferences(false);
        if (polygonCollider != null) polygonCollider.isTrigger = true;
        hasGridPosition = useManualGridPosition;
        ConfigureRenderingLayers();
        if (landRenderer != null)
        {
            // Preserve preconfigured land when loading a saved or authored scene.
            if (landRenderer.sprite == null) landRenderer.enabled = false;
            else
            {
                currentLand = null;
                FitLandRendererToCollider();
            }
        }
        if (Application.isPlaying && MapManager.Instance != null) MapManager.Instance.RegisterSlot(this);
    }

    private void OnValidate()
    {
        ResolveReferences(false);
        if (polygonCollider != null) polygonCollider.isTrigger = true;
        if (useManualGridPosition) hasGridPosition = true;
        ConfigureRenderingLayers();
        ConfigureOutlineRenderer(false);
    }

    private void OnEnable()
    {
        if (Application.isPlaying && MapManager.Instance != null) MapManager.Instance.RegisterSlot(this);
    }

    private void OnDestroy()
    {
        if (Application.isPlaying && MapManager.Instance != null) MapManager.Instance.UnregisterSlot(this);
    }

    private void Update()
    {
        HandlePurificationPointerDown();
        UpdateBuildingLifecycle();
        UpdateResourceProduction();
        UpdateCloudCover();
    }

    public bool CanBuild() => currentLand == null;

    public LandConfig GetLand() => currentLand;

    public bool TryGetReadyResourceBounds(out Bounds bounds)
    {
        bounds = default;
        return resourceBubble != null && resourceBubble.TryGetReadyBounds(out bounds);
    }

    public void CollectReadyResource()
    {
        BackendGameService service = BackendGameService.Instance;
        if (service != null && service.IsAuthenticated)
        {
            if (resourceBubble != null && resourceBubble.IsPending) return;   // 气泡A：收取中再点无效
            BeginCollectFeedback();
            service.CollectProduction(this, (success, message) =>
            {
                FinishCollectFeedback(success);
                if (!success)
                {
                    Debug.LogWarning($"Backend production collect failed: {message}", this);
                    if (LandInfoPanel.Instance != null) LandInfoPanel.Instance.SetProductionMessage($"生产收取失败：{message}");
                }
                else PlayerOnboardingGameplayBridge.NotifyActionSucceeded("OPEN_PRODUCTION");
            });
            return;
        }

        Debug.LogWarning("Backend production collect failed: Backend session is not authenticated.", this);
        if (LandInfoPanel.Instance != null) LandInfoPanel.Instance.SetProductionMessage("请先登录账号再收取产出。");
    }

    /// <summary>气泡A：气泡进入「收取中」，登记升字和飞入（服务器确认后由 ResourceCollectFeedback 播放）。</summary>
    public bool BeginCollectFeedback()
    {
        if (!resourceReady || readyOutputs.Count == 0 || resourceBubble == null || resourceBubble.IsPending) return false;
        resourceBubble.SetPending(true);
        ResourceCollectFeedback feedback = ResourceCollectFeedback.Instance;
        if (feedback != null) feedback.BeginCollect(this, new List<ResourceBubbleOutput>(readyOutputs), resourceBubble.IconWorldPosition);
        return true;
    }

    /// <summary>气泡A：请求结束。成功但反馈组件没接管（例如资源栏未创建）时直接播放消失；失败则轻摇恢复。</summary>
    public void FinishCollectFeedback(bool success)
    {
        if (resourceBubble == null) return;
        if (success)
        {
            if (resourceBubble.IsPending) resourceBubble.PlayCollected();
            return;
        }
        ResourceCollectFeedback feedback = ResourceCollectFeedback.Instance;
        if (feedback != null) feedback.Cancel(this);
        if (resourceBubble.IsPending) resourceBubble.PlayFailShake();
    }

    /// <summary>气泡A：服务器确认收取成功（由 ResourceCollectFeedback 按顺序调用）。</summary>
    public void ConfirmCollectFeedback()
    {
        if (resourceBubble != null) resourceBubble.PlayCollected();
    }

    /// <summary>气泡A：生产中纸圆本地倒计时到点 → 请求一次产出刷新（多块同时到点只刷新一次）。</summary>
    public void NotifyProductionDue()
    {
        productionDueRefreshPending = true;
    }

    /// <summary>气泡A：气泡播完「收取成功」后按当前数据重画。</summary>
    public void RefreshResourceBubbleState()
    {
        RefreshResourceBubble();
    }

    public bool CanReceiveMovedBuilding(BuildingConfig config, out string reason)
    {
        reason = string.Empty;
        if (!IsBuilt)
        {
            reason = "目标地块尚未购买。";
            return false;
        }
        if (HasBuilding)
        {
            reason = "目标地块已有建筑。";
            return false;
        }
        if (!AllowsBuildingType(config))
        {
            reason = "目标地块不允许建造此类型的建筑。";
            return false;
        }
        return true;
    }

    public void SetRuntimeGridPosition(Vector2Int value)
    {
        if (useManualGridPosition) return;
        gridPosition = value;
        hasGridPosition = true;
    }

    public void SetRuntimeLayoutGridPosition(Vector2Int value)
    {
        if (useManualGridPosition) return;
        gridPosition = value;
        hasGridPosition = true;
        hasRuntimeLayoutGridPosition = true;
    }

    public void SetSimulationShapeSprite(Sprite sprite, Vector3 centerWorld)
    {
        ResolveReferences(false);
        if (sprite == null)
        {
            if (simulationShapeRenderer != null) simulationShapeRenderer.enabled = false;
            ConfigureRenderingLayers();
            return;
        }

        if (simulationShapeRenderer == null)
        {
            Transform existing = transform.Find("Simulation Shape Renderer");
            if (existing != null) simulationShapeRenderer = existing.GetComponent<SpriteRenderer>();
        }
        if (simulationShapeRenderer == null)
        {
            GameObject rendererObject = new GameObject("Simulation Shape Renderer");
            rendererObject.transform.SetParent(transform, false);
            simulationShapeRenderer = rendererObject.AddComponent<SpriteRenderer>();
        }

        transform.position = new Vector3(centerWorld.x, centerWorld.y, transform.position.z);
        transform.localScale = Vector3.one;
        ApplySpritePhysicsShape(sprite);

        simulationShapeRenderer.sprite = sprite;
        simulationShapeRenderer.color = Color.white;
        simulationShapeRenderer.maskInteraction = SpriteMaskInteraction.None;
        simulationShapeRenderer.sortingLayerName = landSortingLayer;
        simulationShapeRenderer.sortingOrder = GetRuntimeSortingOrder() - 2;
        simulationShapeRenderer.transform.localPosition = Vector3.zero;
        simulationShapeRenderer.transform.localScale = Vector3.one;
        simulationShapeRenderer.enabled = true;

        if (spriteMask != null)
        {
            spriteMask.sprite = sprite;
            spriteMask.transform.localPosition = Vector3.zero;
            spriteMask.transform.localScale = Vector3.one;
        }
        ConfigureRenderingLayers();
        FitLandRendererToCollider();
    }

    private void ApplySpritePhysicsShape(Sprite sprite)
    {
        if (polygonCollider == null || sprite == null) return;

        int physicsShapeCount = sprite.GetPhysicsShapeCount();
        if (physicsShapeCount <= 0)
        {
            Bounds bounds = sprite.bounds;
            polygonCollider.pathCount = 1;
            polygonCollider.SetPath(0, new[]
            {
                new Vector2(bounds.min.x, bounds.min.y),
                new Vector2(bounds.min.x, bounds.max.y),
                new Vector2(bounds.max.x, bounds.max.y),
                new Vector2(bounds.max.x, bounds.min.y)
            });
            return;
        }

        List<Vector2> path = new List<Vector2>();
        polygonCollider.pathCount = physicsShapeCount;
        for (int shapeIndex = 0; shapeIndex < physicsShapeCount; shapeIndex++)
        {
            path.Clear();
            sprite.GetPhysicsShape(shapeIndex, path);
            polygonCollider.SetPath(shapeIndex, path);
        }
    }

    public void SetRuntimeUnlockState(int unitIndex, int requiredPlayerLevel, bool unlocked, bool requiresGoldPurchase)
    {
        if (hasRemoteUnlockState)
        {
            RefreshPurchaseIndicator();
            return;
        }
        int normalizedUnitIndex = Mathf.Max(0, unitIndex);
        bool unitChanged = runtimeUnlockUnitIndex != normalizedUnitIndex;
        if (unitChanged) hasRemoteUnlockState = false;

        runtimeUnlockUnitIndex = normalizedUnitIndex;
        runtimeRequiredPlayerLevel = Mathf.Max(1, requiredPlayerLevel);
        runtimeUnlocked = unlocked;
        runtimeRequiresGoldPurchase = requiresGoldPurchase;

        runtimeRequiresPurification = false;
        runtimePurified = true;
        runtimePurificationAvailable = false;
        runtimePurificationItemId = 0;
        runtimePurificationItemKey = string.Empty;
        runtimePurificationItemAmount = 0;
        runtimePurchaseGoldCost = requiresGoldPurchase ? LandUnlockRules.DefaultPaidSlotGoldCost : 0;
        if (!requiresGoldPurchase)
        {
            runtimePurchased = true;
            runtimePurchaseAvailable = false;
        }
        else if (unitChanged)
        {
            runtimePurchased = false;
            runtimePurchaseAvailable = false;
        }
        if (!unlocked) runtimePurchaseAvailable = false;
        runtimePlacementUnlocked = runtimeUnlocked && IsPurified && IsPurchased;
        RefreshPurchaseIndicator();
    }

    public void ApplyRemoteUnlockState(LandSlotStateResponse response)
    {
        if (response == null) return;

        runtimeUnlockUnitIndex = Mathf.Max(0, response.unitIndex);
        runtimeRequiredPlayerLevel = Mathf.Max(1, response.requiredLevel);
        runtimeUnlocked = response.levelUnlocked;
        runtimeRequiresPurification = response.requiresPurification;
        runtimePurified = !response.requiresPurification || response.purified;
        runtimePurificationAvailable = response.purificationAvailable;
        runtimePurificationItemId = System.Math.Max(0L, response.purificationItemId);
        runtimePurificationItemKey = response.purificationItemKey ?? string.Empty;
        runtimePurificationItemAmount = System.Math.Max(0L, response.purificationItemAmount);
        runtimeRequiresGoldPurchase = response.unlockMode != "FREE" && response.requiresPurchase;
        runtimePurchased = !runtimeRequiresGoldPurchase || response.purchased;
        runtimePurchaseQuote = LandPurchaseQuote.FromState(response);
        runtimePurchaseAvailable = response.purchaseAvailable && runtimePurchaseQuote != null && runtimeRequiresGoldPurchase;
        runtimePlacementUnlocked = response.placementUnlocked;
        runtimePurchaseGoldCost = System.Math.Max(0L, response.goldCost);
        hasRemoteUnlockState = true;
        RefreshPurchaseIndicator();
    }

    public void ApplyPurchasedState(bool purchased)
    {
        if (hasRemoteUnlockState) return;
        runtimePurchased = !runtimeRequiresGoldPurchase || purchased;
        if (runtimePurchased) runtimePurchaseAvailable = false;
        runtimePlacementUnlocked = runtimeUnlocked && IsPurified && IsPurchased;
        RefreshPurchaseIndicator();
    }

    public void ResetRemotePurchaseState()
    {
        hasRemoteUnlockState = false;
        runtimePurchaseQuote = null;
        runtimeRequiresPurification = false;
        runtimePurified = true;
        runtimePurificationAvailable = false;
        runtimePurificationItemId = 0;
        runtimePurificationItemKey = string.Empty;
        runtimePurificationItemAmount = 0;
        runtimePurchased = !runtimeRequiresGoldPurchase;
        runtimePurchaseAvailable = false;
        runtimePlacementUnlocked = runtimeUnlocked && IsPurchased;
        runtimePurchaseGoldCost = runtimeRequiresGoldPurchase ? LandUnlockRules.DefaultPaidSlotGoldCost : 0;
        RefreshPurchaseIndicator();
    }

    public void ApplyRemoteLand(LandConfig config, LandTileResponse response)
    {
        if (response != null)
        {
            if (runtimePlayerLandId != response.playerLandId) ClearBuildingState();
            runtimePlayerLandId = response.playerLandId;
            if (!useManualGridPosition && !hasRuntimeLayoutGridPosition)
            {
                gridPosition = new Vector2Int(response.positionX, response.positionY);
                hasGridPosition = true;
            }
        }

        ForceBuildLand(config);
        RefreshPurchaseIndicator();
    }

    public void ApplyRemoteBuilding(BuildingConfig config, BuildingResponse response)
    {
        if (config == null || response == null || !IsBuilt) return;

        if (playerBuildingId != response.playerBuildingId) ClearBuildingState();
        currentBuilding = config;
        playerBuildingId = response.playerBuildingId;
        buildingLevel = Mathf.Max(1, response.level);
        buildingStatus = RuntimeConfigFactory.ParseBuildingStatus(response.status);
        ApplyRemoteBuildingTimer(response);
        ConfigureBuildingRenderer(true);

        ConfigureNpcRenderer(true);
        RefreshResourceBubble();
    }

    public void ApplyRemoteProduction(ProductionResponse response)
    {
        if (response == null || response.playerBuildingId != playerBuildingId) return;

        UpsertProduction(response);
        ApplyRemoteSettledNpc(response.settledNpc);
        RebuildProductionState();
    }

    public void ReplaceRemoteProductions(ProductionResponse[] productions)
    {
        latestProductions.Clear();
        ApplyRemoteSettledNpc(null);

        if (productions != null)
        {
            for (int index = 0; index < productions.Length; index++)
            {
                ProductionResponse production = productions[index];
                if (production != null && production.playerBuildingId == playerBuildingId)
                {
                    UpsertProduction(production);
                    ApplyRemoteSettledNpc(production.settledNpc);
                }
            }
        }
        RebuildProductionState();
    }

    public void ClearRemoteProductionState(long remainingSeconds = 0L)
    {
        resourceReady = false;
        storageFull = false;
        readyOutputs.Clear();
        remoteResourceAmount = 0;
        HideResourceBubble();
    }

    // 气泡A：由 latestProductions 统一推出「可收取的全部产出」「是否满仓」，再刷新气泡
    private void RebuildProductionState()
    {
        BackendGameService service = BackendGameService.Instance;
        productionSnapshotWorkClock = service != null && service.CurrentWorkState != null
            ? (double?)service.ProductionWorkClockSeconds : null;
        productionDueRefreshPending = false;
        readyOutputs.Clear();
        storageFull = false;
        for (int i = 0; i < latestProductions.Count; i++)
        {
            ProductionResponse production = latestProductions[i];
            if (production == null) continue;
            long stored = System.Math.Max(0L, production.storedAmount);
            bool full = production.storageCapacity > 0 && stored >= production.storageCapacity;
            if (!production.canCollect || stored <= 0) continue;
            string displayName = string.IsNullOrEmpty(production.itemName) ? production.itemKey : production.itemName;
            ResourceBubbleOutput output = new ResourceBubbleOutput(
                SimResourceIcons.Canonical(production.itemKey, production.itemName, production.icon), displayName, stored);
            if (full) readyOutputs.Insert(0, output);   // 满仓的那种排第一，纸签上显示它
            else readyOutputs.Add(output);
            storageFull |= full;
        }

        resourceReady = readyOutputs.Count > 0;
        remoteResourceName = resourceReady ? readyOutputs[0].displayName : string.Empty;
        remoteResourceAmount = resourceReady ? readyOutputs[0].amount : 0L;
        RefreshResourceBubble();
    }

    private ProductionResponse FindProducingProduction()
    {
        ProductionResponse best = null;
        for (int i = 0; i < latestProductions.Count; i++)
        {
            ProductionResponse production = latestProductions[i];
            if (production == null || production.produceIntervalSeconds <= 0 || production.remainingSeconds <= 0) continue;
            if (production.storageCapacity > 0 && production.storedAmount >= production.storageCapacity) continue;
            if (!IsPausedStatus(production.status) && IsNonProducingStatus(production.status)) continue;
            if (best == null || production.remainingSeconds < best.remainingSeconds) best = production;
        }
        return best;
    }

    // 暂停不算「不在生产」：纸圆照常显示，只是进度和倒计时停住
    private static bool IsPausedStatus(string status)
    {
        if (string.IsNullOrEmpty(status)) return false;
        string trimmed = status.Trim();
        return string.Equals(trimmed, "PAUSED", System.StringComparison.OrdinalIgnoreCase)
            || string.Equals(trimmed, "NO_FUEL", System.StringComparison.OrdinalIgnoreCase);
    }

    private bool IsNonProducingStatus(string status)
    {
        if (string.IsNullOrEmpty(status) || nonProducingStatuses == null) return false;
        for (int i = 0; i < nonProducingStatuses.Length; i++)
        {
            if (string.Equals(status.Trim(), nonProducingStatuses[i], System.StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    private void UpsertProduction(ProductionResponse response)
    {
        for (int i = 0; i < latestProductions.Count; i++)
        {
            ProductionResponse existing = latestProductions[i];
            if (existing == null) continue;

            bool sameItemId = response.itemId > 0 && existing.itemId == response.itemId;
            bool sameItemKey = !string.IsNullOrEmpty(response.itemKey) && string.Equals(existing.itemKey, response.itemKey, System.StringComparison.OrdinalIgnoreCase);
            if (sameItemId || sameItemKey)
            {
                latestProductions[i] = response;
                return;
            }
        }

        latestProductions.Add(response);
    }

    private void ApplyRemoteSettledNpc(SettledNpcResponse settledNpc)
    {
        if (settledNpc != null && settledNpc.playerNpcId > 0)
        {
            currentNpc = NpcManager.CreateRuntimeNpc(settledNpc);
            ConfigureNpcRenderer(true);
            return;
        }

        currentNpc = null;
        if (npcRenderer != null) npcRenderer.enabled = false;
        HideResidentPortraitFrame();
    }

    public void ClearLandStateFromBackend()
    {
        ClearBuildingState();
        runtimePlayerLandId = 0;
        currentLand = null;
        if (landRenderer != null) landRenderer.enabled = false;
        SetOutlineVisible(false);
        RefreshPurchaseIndicator();
    }

    public void ClearBuildingStateFromBackend()
    {
        ClearBuildingState();
    }

    private void OnMouseDown()
    {
        if (PlayerOnboardingInputLock.IsGameplayInputBlocked) return;
        if (GameplayPointerGuard.IsCurrentPointerBlocked()) return;
        if (TryOpenPurificationPanel()) return;
        if (currentLand == null)
        {
            if (runtimePurchaseAvailable)
            {
                LandSlotPurchasePanel.EnsureInstance().Show(this);
            }
            return;
        }
        if (BuildingManager.Instance != null && BuildingManager.Instance.HandleLandSlotClicked(this)) return;
        if (LandInfoPanel.Instance != null) LandInfoPanel.Instance.Show(this);
    }

    private void HandlePurificationPointerDown()
    {
        if (PlayerOnboardingInputLock.IsGameplayInputBlocked) return;
        if (!Input.GetMouseButtonDown(0) || !IsPurificationAvailable || IsBuilt) return;
        if (GameplayPointerGuard.IsCurrentPointerBlocked()) return;
        if (LandSlotPurchasePanel.Instance != null
            && LandSlotPurchasePanel.Instance.gameObject.activeInHierarchy)
        {
            return;
        }

        ResolveReferences(false);
        Camera worldCamera = Camera.main;
        if (worldCamera == null || polygonCollider == null) return;

        Vector3 screenPosition = Input.mousePosition;
        screenPosition.z = Mathf.Abs(worldCamera.transform.position.z - transform.position.z);
        Vector3 worldPosition = worldCamera.ScreenToWorldPoint(screenPosition);
        if (!polygonCollider.OverlapPoint(worldPosition)) return;

        TryOpenPurificationPanel();
    }

    private bool TryOpenPurificationPanel()
    {
        if (IsBuilt || !IsPurificationAvailable) return false;
        if (purificationPanelOpenedFrame == Time.frameCount) return true;

        purificationPanelOpenedFrame = Time.frameCount;
        LandSlotPurchasePanel.EnsureInstance().Show(this);
        return true;
    }

    private void RefreshPurchaseIndicator()
    {
        RefreshCloudCover();
        bool showPurificationOutline = Application.isPlaying
            && !IsBuilt
            && runtimeUnlocked
            && runtimeRequiresPurification
            && !runtimePurified;
        RefreshPurificationOverlay(showPurificationOutline);
        bool showUnpurchasedOutline = Application.isPlaying
            && !IsBuilt
            && runtimeUnlocked
            && IsPurified
            && runtimeRequiresGoldPurchase
            && !runtimePurchased;
        if (IsBuilt) SetOutlineVisible(false);
        else if (showPurificationOutline) SetOutlineVisible(true, purificationOutlineColor);
        else if (showUnpurchasedOutline) SetOutlineVisible(true, unpurchasedOutlineColor);
        else SetOutlineVisible(false);

        bool showPurificationAction = showPurificationOutline && runtimePurificationAvailable;
        bool showPurchaseAction = showUnpurchasedOutline && runtimePurchaseAvailable;
        bool visible = showPurificationAction || showPurchaseAction;
        if (!visible)
        {
            if (purchaseIndicator != null) purchaseIndicator.gameObject.SetActive(false);
            return;
        }

        if (purchaseIndicator == null)
        {
            Transform existing = transform.Find("Land Purchase Indicator");
            if (existing != null) purchaseIndicator = existing.GetComponent<TextMeshPro>();
        }
        if (purchaseIndicator == null)
        {
            GameObject indicatorObject = new GameObject("Land Purchase Indicator");
            indicatorObject.transform.SetParent(transform, false);
            purchaseIndicator = indicatorObject.AddComponent<TextMeshPro>();
            purchaseIndicator.font = RuntimeFontAssetProvider.Resolve();
            purchaseIndicator.alignment = TextAlignmentOptions.Center;
            purchaseIndicator.enableWordWrapping = false;
            purchaseIndicator.enableAutoSizing = true;
            purchaseIndicator.fontSizeMin = 0.62f;
            purchaseIndicator.fontSizeMax = 1.25f;
            purchaseIndicator.overflowMode = TextOverflowModes.Ellipsis;
            purchaseIndicator.fontSize = 1.25f;
            purchaseIndicator.fontStyle = FontStyles.Bold;
            purchaseIndicator.color = new Color(1f, 0.78f, 0.2f, 1f);
            purchaseIndicator.rectTransform.sizeDelta = new Vector2(3.2f, 1f);
        }

        Vector3 localCenter = polygonCollider != null
            ? transform.InverseTransformPoint(CenterWorld)
            : Vector3.zero;
        purchaseIndicator.transform.localPosition = new Vector3(localCenter.x, localCenter.y, -0.15f);
        purchaseIndicator.sortingLayerID = SortingLayer.NameToID(buildingSortingLayer);
        purchaseIndicator.sortingOrder = GetRuntimeSortingOrder() + npcSortingOrderOffset + 1;
        float indicatorFontSize = showPurificationAction ? 1f : 1.25f;
        purchaseIndicator.fontSize = indicatorFontSize;
        purchaseIndicator.fontSizeMax = indicatorFontSize;
        purchaseIndicator.color = showPurificationAction
            ? new Color(0.42f, 1f, 0.86f, 1f)
            : new Color(1f, 0.78f, 0.2f, 1f);
        purchaseIndicator.text = showPurificationAction ? "净化" : runtimePurchaseQuote != null
            ? $"{runtimePurchaseQuote.Amount:N0} {runtimePurchaseQuote.CurrencyName}" : "报价待刷新";
        purchaseIndicator.gameObject.SetActive(true);
    }

    private void ResolveReferences(bool forceRefresh = false)
    {
        if (forceRefresh || polygonCollider == null) polygonCollider = GetComponent<PolygonCollider2D>();
        if (forceRefresh || landRenderer == null) landRenderer = FindLandRenderer();
        if (forceRefresh || spriteMask == null) spriteMask = GetComponentInChildren<SpriteMask>(true);
    }

    private SpriteRenderer FindLandRenderer()
    {
        SpriteRenderer[] renderers = GetComponentsInChildren<SpriteRenderer>(true);
        foreach (SpriteRenderer candidate in renderers)
        {
            if (candidate == null || candidate.GetComponent<SpriteMask>() != null) continue;
            if (candidate == purificationOverlayRenderer
                || candidate.name == "Unpurified Overlay"
                || candidate.name == "Simulation Shape Renderer"
                || candidate.name == "Building Renderer"
                || candidate.name == "NPC Renderer"
                || candidate.name == "Resident Portrait Frame"
                || candidate.GetComponentInParent<ResourceBubbleController>() != null) continue;
            return candidate;
        }
        return null;
    }

    private void FitLandRendererToCollider()
    {
        FitSpriteRendererToCollider(landRenderer);
    }

    private void FitSpriteRendererToCollider(SpriteRenderer renderer)
    {
        if (renderer == null) return;
        FitSpriteTransformToCollider(renderer.transform, renderer.sprite);
    }

    private void FitSpriteTransformToCollider(Transform target, Sprite sprite)
    {
        if (target == null || sprite == null || polygonCollider == null) return;

        Vector2[] path = ShapeHelper.GetLargestPath(polygonCollider);
        if (path.Length == 0) return;

        Vector2 min = path[0];
        Vector2 max = path[0];
        for (int i = 1; i < path.Length; i++)
        {
            min = Vector2.Min(min, path[i]);
            max = Vector2.Max(max, path[i]);
        }

        Vector2 spriteSize = sprite.bounds.size;
        if (spriteSize.x <= 0.0001f || spriteSize.y <= 0.0001f) return;

        Vector2 targetSize = max - min;
        float scale = Mathf.Max(targetSize.x / spriteSize.x, targetSize.y / spriteSize.y);
        Vector2 center = (min + max) * 0.5f;
        target.localPosition = new Vector3(center.x, center.y, target.localPosition.z);
        target.localScale = new Vector3(scale, scale, 1f);
    }

    private void ConfigureRenderingLayers()
    {
        if (landRenderer == null || spriteMask == null) return;
        int order = GetRuntimeSortingOrder();
        int layerId = SortingLayer.NameToID(landSortingLayer);

        landRenderer.sortingLayerName = landSortingLayer;
        landRenderer.sortingOrder = order;
        landRenderer.maskInteraction = SpriteMaskInteraction.VisibleInsideMask;

        spriteMask.enabled = true;
        spriteMask.isCustomRangeActive = true;
        spriteMask.frontSortingLayerID = layerId;
        spriteMask.backSortingLayerID = layerId;
        spriteMask.frontSortingOrder = order + 2;
        spriteMask.backSortingOrder = order - 1;
        ConfigurePurificationOverlayRenderer(false);
        ConfigureOutlineRenderer(false);
        ConfigureBuildingRenderer(false);
        ConfigureNpcRenderer(false);
        RefreshResourceBubble();
    }

    private void RefreshPurificationOverlay(bool visible)
    {
        if (!visible)
        {
            if (purificationOverlayRenderer != null) purificationOverlayRenderer.enabled = false;
            return;
        }

        if (spriteMask != null) spriteMask.enabled = true;
        ConfigurePurificationOverlayRenderer(true);
        if (purificationOverlayRenderer != null) purificationOverlayRenderer.enabled = true;
    }

    private void ConfigurePurificationOverlayRenderer(bool createIfMissing)
    {
        if (purificationOverlayRenderer == null)
        {
            Transform existing = transform.Find("Unpurified Overlay");
            if (existing != null) purificationOverlayRenderer = existing.GetComponent<SpriteRenderer>();
        }
        if (purificationOverlayRenderer == null && createIfMissing)
        {
            GameObject overlayObject = new GameObject("Unpurified Overlay");
            overlayObject.transform.SetParent(transform, false);
            overlayObject.transform.localPosition = new Vector3(0f, 0f, -0.02f);
            purificationOverlayRenderer = overlayObject.AddComponent<SpriteRenderer>();
        }
        if (purificationOverlayRenderer == null) return;

        purificationOverlayRenderer.sprite = purificationOverlaySprite != null
            ? purificationOverlaySprite
            : GetFallbackPurificationOverlaySprite();
        purificationOverlayRenderer.color = purificationOverlayTint;
        purificationOverlayRenderer.maskInteraction = SpriteMaskInteraction.VisibleInsideMask;
        purificationOverlayRenderer.sortingLayerName = landSortingLayer;
        purificationOverlayRenderer.sortingOrder = GetRuntimeSortingOrder() + 1;
        FitSpriteRendererToCollider(purificationOverlayRenderer);
    }

    private int GetRuntimeSortingOrder()
    {
        if (!Application.isPlaying) return sortingOrderBase + transform.GetSiblingIndex() * sortingOrderStep;
        if (runtimeSortingOrder != UnassignedSortingOrder) return runtimeSortingOrder;
        runtimeSortingOrder = sortingOrderBase + nextRuntimeSortingOffset * sortingOrderStep;
        nextRuntimeSortingOffset++;
        if (runtimeSortingOrder > short.MaxValue)
        {
            Debug.LogWarning("Land slot sorting order exceeded Unity's recommended range. Increase sorting layers or lower the map slot count.", this);
        }
        return runtimeSortingOrder;
    }

    private void SetOutlineVisible(bool visible)
    {
        SetOutlineVisible(visible, outlineColor);
    }

    private void SetOutlineVisible(bool visible, Color color)
    {
        ConfigureOutlineRenderer(visible);
        if (outlineRenderer != null)
        {
            outlineRenderer.startColor = color;
            outlineRenderer.endColor = color;
            outlineRenderer.enabled = visible;
        }
    }

    private void ConfigureOutlineRenderer(bool createIfMissing)
    {
        if (polygonCollider == null) return;
        if (outlineRenderer == null)
        {
            Transform existing = transform.Find("Land Outline");
            if (existing != null) outlineRenderer = existing.GetComponent<LineRenderer>();
        }
        if (outlineRenderer == null && createIfMissing)
        {
            GameObject outlineObject = new GameObject("Land Outline");
            outlineObject.transform.SetParent(transform, false);
            outlineRenderer = outlineObject.AddComponent<LineRenderer>();
        }
        if (outlineRenderer == null) return;

        Vector2[] path = ShapeHelper.GetLargestPath(polygonCollider);
        outlineRenderer.useWorldSpace = false;
        outlineRenderer.loop = true;
        outlineRenderer.positionCount = path.Length;
        for (int i = 0; i < path.Length; i++)
        {
            outlineRenderer.SetPosition(i, new Vector3(path[i].x, path[i].y, -0.01f));
        }

        outlineRenderer.widthMultiplier = outlineWidth;
        outlineRenderer.startColor = outlineColor;
        outlineRenderer.endColor = outlineColor;
        outlineRenderer.numCornerVertices = 2;
        outlineRenderer.numCapVertices = 2;
        outlineRenderer.sortingLayerName = landSortingLayer;
        outlineRenderer.sortingOrder = GetRuntimeSortingOrder() + outlineSortingOrderOffset;
        Material material = GetOutlineMaterial();
        if (material != null) outlineRenderer.material = material;
    }

    private static Material GetOutlineMaterial()
    {
        if (outlineMaterial != null) return outlineMaterial;

        Shader shader = Shader.Find("Sprites/Default");
        if (shader == null) shader = Shader.Find("Default-Line");
        if (shader == null) return null;
        outlineMaterial = new Material(shader);
        return outlineMaterial;
    }

    private void ConfigureBuildingRenderer(bool createIfMissing)
    {
        if (currentBuilding == null) return;

        if (buildingRenderer == null)
        {
            Transform existing = transform.Find("Building Renderer");
            if (existing != null) buildingRenderer = existing.GetComponent<SpriteRenderer>();
        }
        if (buildingRenderer == null && createIfMissing)
        {
            GameObject buildingObject = new GameObject("Building Renderer");
            buildingObject.transform.SetParent(transform, false);
            buildingRenderer = buildingObject.AddComponent<SpriteRenderer>();
        }
        if (buildingRenderer == null) return;

        if (UsesSimulationComicShape)
        {
            ConfigureComicBuildingScene();
            return;
        }

        Vector3 localCenter = polygonCollider != null ? polygonCollider.transform.InverseTransformPoint(CenterWorld) : Vector3.zero;
        buildingRenderer.transform.localPosition = new Vector3(
            localCenter.x + currentBuilding.visualOffset.x,
            localCenter.y + currentBuilding.visualOffset.y,
            -0.05f);
        buildingRenderer.transform.localScale = Vector3.one * currentBuilding.visualScale;
        LandSceneMotion.Apply(buildingRenderer, null);
        buildingRenderer.sprite = currentBuilding.buildingSprite != null ? currentBuilding.buildingSprite : CreateFallbackBuildingSprite(currentBuilding.fallbackColor);
        buildingRenderer.color = buildingStatus == BuildingRuntimeStatus.COMPLETED ? Color.white : new Color(1f, 1f, 1f, 0.55f);
        buildingRenderer.maskInteraction = SpriteMaskInteraction.None;
        buildingRenderer.sortingLayerName = buildingSortingLayer;
        buildingRenderer.sortingOrder = GetRuntimeSortingOrder() + buildingSortingOrderOffset;
        buildingRenderer.enabled = true;
    }

    private void ConfigureNpcRenderer(bool createIfMissing)
    {
        if (currentNpc == null) return;

        if (npcRenderer == null)
        {
            Transform existing = transform.Find("NPC Renderer");
            if (existing != null) npcRenderer = existing.GetComponent<SpriteRenderer>();
        }
        if (npcRenderer == null && createIfMissing)
        {
            GameObject npcObject = new GameObject("NPC Renderer");
            npcObject.transform.SetParent(transform, false);
            npcRenderer = npcObject.AddComponent<SpriteRenderer>();
        }
        if (npcRenderer == null) return;

        if (UsesSimulationComicShape)
        {
            ConfigureComicResidentPortrait();
            return;
        }
        HideResidentPortraitFrame();

        Vector3 localCenter = polygonCollider != null ? polygonCollider.transform.InverseTransformPoint(CenterWorld) : Vector3.zero;
        npcRenderer.transform.localPosition = new Vector3(
            localCenter.x + currentNpc.visualOffset.x,
            localCenter.y + currentNpc.visualOffset.y,
            -0.08f);
        npcRenderer.transform.localScale = Vector3.one * currentNpc.visualScale;
        npcRenderer.sprite = currentNpc.npcSprite != null ? currentNpc.npcSprite : CreateFallbackNpcSprite(currentNpc.fallbackColor);
        npcRenderer.color = Color.white;
        npcRenderer.maskInteraction = SpriteMaskInteraction.None;
        npcRenderer.sortingLayerName = buildingSortingLayer;
        npcRenderer.sortingOrder = GetRuntimeSortingOrder() + npcSortingOrderOffset;
        npcRenderer.enabled = true;
    }

    private void UpdateResourceProduction()
    {
        if (latestProductions.Count == 0 || resourceReady || !showProducingIndicator) return;
        BackendGameService service = BackendGameService.Instance;
        bool known = service != null && service.CurrentWorkState != null;
        bool running = known && service.IsProductionClockRunning;
        if (running != productionClockRunning || known != productionClockKnown) RefreshResourceBubble();
        if (!running || !productionDueRefreshPending || Time.unscaledTime < nextProductionDueRefreshAt) return;
        productionDueRefreshPending = false;
        nextProductionDueRefreshAt = Time.unscaledTime + 3f;   // RefreshProductions 是整场景刷新，3 秒内只发一次
        if (service.IsAuthenticated) service.RefreshProductions();
    }

    private void RefreshResourceBubble()
    {
        BackendGameService service = BackendGameService.Instance;
        productionClockKnown = service != null && service.CurrentWorkState != null;
        productionClockRunning = productionClockKnown && service.IsProductionClockRunning;
        if (!productionClockRunning) productionDueRefreshPending = false;
        if (currentBuilding == null || !IsBuildingCompleted)
        {
            HideResourceBubble();
            return;
        }

        bool ready = resourceReady && readyOutputs.Count > 0;
        // 工时暂停时纸圆不隐藏：工时钟停走，进度和倒计时自然停在原地；只有还没拿到工时状态时才不显示
        ProductionResponse producing = !ready && showProducingIndicator && productionClockKnown ? FindProducingProduction() : null;
        if (!ready && producing == null)
        {
            HideResourceBubble();
            return;
        }

        ResourceBubbleController bubble = EnsureResourceBubble();
        if (bubble == null) return;

        bubble.transform.localPosition = CalculateResourceBubbleLocalPosition();
        int order = GetRuntimeSortingOrder() + resourceBubbleSortingOrderOffset;
        if (ready)
        {
            bubble.ShowReady(readyOutputs, storageFull, buildingSortingLayer, order);
            return;
        }

        double workClock = service.ProductionWorkClockSeconds;
        if (!productionSnapshotWorkClock.HasValue) productionSnapshotWorkClock = workClock;
        bubble.ShowProducing(
            SimResourceIcons.Canonical(producing.itemKey, producing.itemName, producing.icon),
            producing.produceIntervalSeconds,
            (float)(producing.remainingSeconds - System.Math.Max(0d, workClock - productionSnapshotWorkClock.Value)),
            IsPausedStatus(producing.status),
            buildingSortingLayer,
            order);
    }

    private ResourceBubbleController EnsureResourceBubble()
    {
        if (resourceBubble == null)
        {
            Transform existing = transform.Find("Resource Bubble");
            if (existing != null) resourceBubble = existing.GetComponent<ResourceBubbleController>();
        }

        if (resourceBubble == null)
        {
            GameObject bubbleObject = new GameObject("Resource Bubble");
            bubbleObject.transform.SetParent(transform, false);
            resourceBubble = bubbleObject.AddComponent<ResourceBubbleController>();
        }

        resourceBubble.Initialize(this);
        return resourceBubble;
    }

    private Vector3 CalculateResourceBubbleLocalPosition()
    {
        Vector3 localCenter = polygonCollider != null ? polygonCollider.transform.InverseTransformPoint(CenterWorld) : Vector3.zero;
        return new Vector3(localCenter.x + resourceBubbleOffset.x, localCenter.y + resourceBubbleOffset.y, -0.12f);
    }

    private void HideResourceBubble()
    {
        if (resourceBubble != null) resourceBubble.HideBubble();
    }

    public bool AllowsBuildingType(BuildingConfig config)
    {
        if (currentLand == null || config == null) return false;
        if (!string.IsNullOrWhiteSpace(config.requiredLandType)
            && !string.Equals(
                config.requiredLandType.Trim(),
                currentLand.LandTypeKey,
                System.StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        string[] allowedTypes = currentLand.allowBuildingType;
        if (allowedTypes == null || allowedTypes.Length == 0) return false;

        for (int i = 0; i < allowedTypes.Length; i++)
        {
            string allowed = allowedTypes[i];
            if (string.IsNullOrEmpty(allowed) || allowed.Trim().Length == 0) continue;
            if (string.Equals(allowed, config.buildingType, System.StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    private void UpdateBuildingLifecycle()
    {
        if (!IsBuildingInProgress || BuildingRemainingSeconds > 0f) return;
        TryRequestRemoteBuildingSync();
    }

    private void TryRequestRemoteBuildingSync()
    {
        if (remoteCompletionPending || Time.unscaledTime < nextRemoteCompletionAttemptAt) return;
        BackendGameService service = BackendGameService.Instance;
        if (service == null || !service.IsAuthenticated) return;

        remoteCompletionPending = true;
        nextRemoteCompletionAttemptAt = Time.unscaledTime + 5f;
        service.SyncBuildingStatus(result =>
        {
            remoteCompletionPending = false;
            if (result == null || !result.Success)
            {
                Debug.LogWarning($"Backend building sync failed: {ResultMessage(result)}. {BuildDebugSummary()}", this);
            }
            else if (IsBuildingCompleted) PlayerOnboardingGameplayBridge.NotifyBusinessSucceeded();
            // 倒计时已到、服务端同步后仍是建造中：直接替玩家确认完成，不用再手动点「完成」
            else if (IsBuildingInProgress && BuildingRemainingSeconds <= 0f && BuildingManager.Instance != null)
                BuildingManager.Instance.TryCompleteBuildingAction(this, out _);
            if (LandInfoPanel.Instance != null) LandInfoPanel.Instance.RefreshIfShowing(this);
        });
    }

    private string BuildDebugSummary()
    {
        string buildingName = currentBuilding != null ? currentBuilding.buildingName : "None";
        int buildingId = currentBuilding != null ? currentBuilding.buildingId : 0;
        return $"playerBuildingId={playerBuildingId}, buildingId={buildingId}, buildingName={buildingName}, playerLandId={PlayerLandId}, grid={GridPosition}, status={buildingStatus}, remaining={BuildingRemainingSeconds:0.00}s, progress={BuildingProgress:0.00}";
    }

    private static string ResultMessage<T>(BackendResult<T> result)
    {
        if (result == null) return "连接中断，请稍后重试。";
        return FrontendTextLocalization.Normalize(string.IsNullOrEmpty(result.Message) ? $"请求状态：{result.HttpStatus}" : result.Message);
    }

    private void ClearBuildingTimer()
    {
        buildingStartedAt = 0f;
        buildingEndsAt = 0f;
        buildingDuration = 0f;
    }

    private void ClearBuildingState()
    {
        currentBuilding = null;
        currentNpc = null;
        playerBuildingId = 0;
        buildingLevel = 1;
        buildingStatus = BuildingRuntimeStatus.COMPLETED;
        remoteCompletionPending = false;
        nextRemoteCompletionAttemptAt = 0f;
        ClearBuildingTimer();
        resourceReady = false;
        remoteResourceName = string.Empty;
        remoteResourceAmount = 0;
        latestProductions.Clear();
        readyOutputs.Clear();
        storageFull = false;
        productionDueRefreshPending = false;
        if (ResourceCollectFeedback.Instance != null) ResourceCollectFeedback.Instance.Cancel(this);
        HideResourceBubble();
        if (buildingRenderer != null) buildingRenderer.enabled = false;
        if (npcRenderer != null) npcRenderer.enabled = false;
        HideResidentPortraitFrame();
    }

    private string GetDisplayedResourceName()
    {
        return !string.IsNullOrEmpty(remoteResourceName) ? remoteResourceName : currentBuilding != null ? currentBuilding.resourceName : string.Empty;
    }

    private int GetDisplayedResourceAmount()
    {
        return remoteResourceAmount > int.MaxValue ? int.MaxValue : (int)remoteResourceAmount;
    }

    private void ForceBuildLand(LandConfig config)
    {
        if (config == null) return;

        ResolveReferences(true);
        currentLand = config;
        ConfigureRenderingLayers();
        if (spriteMask != null) spriteMask.enabled = true;
        if (landRenderer != null)
        {
            Sprite terrainSprite = LandTerrainCatalog.GetTerrain(config);
            landRenderer.sprite = terrainSprite != null ? terrainSprite : config.landSprite;
            LandSceneMotion.Apply(landRenderer, landRenderer.sprite);
            FitLandRendererToCollider();
            landRenderer.enabled = landRenderer.sprite != null;
        }
        SetOutlineVisible(false);
    }

    private void ApplyRemoteBuildingTimer(BuildingResponse response)
    {
        if (buildingStatus == BuildingRuntimeStatus.COMPLETED)
        {
            ClearBuildingTimer();
            return;
        }

        float safeRemainingSeconds = (float)System.Math.Min(float.MaxValue, System.Math.Max(0L, response.remainingTime));
        buildingDuration = ResolveRemoteBuildingDuration(response, safeRemainingSeconds);
        safeRemainingSeconds = Mathf.Min(safeRemainingSeconds, buildingDuration);

        float elapsedSeconds = Mathf.Max(0f, buildingDuration - safeRemainingSeconds);
        float realtimeNow = Time.realtimeSinceStartup;
        buildingStartedAt = realtimeNow - elapsedSeconds;
        buildingEndsAt = realtimeNow + safeRemainingSeconds;
    }

    private float ResolveRemoteBuildingDuration(BuildingResponse response, float remainingSeconds)
    {
        if (TryGetRemoteBuildingDuration(response, out float timestampDuration))
        {
            return timestampDuration;
        }

        float normalizedProgress = Mathf.Clamp01(response.progress / 100f);
        if (normalizedProgress > 0f && normalizedProgress < 1f && remainingSeconds > 0f)
        {
            return remainingSeconds / Mathf.Max(0.001f, 1f - normalizedProgress);
        }

        float configuredDuration = currentBuilding != null ? currentBuilding.buildSeconds : 0f;
        return Mathf.Max(1f, configuredDuration, remainingSeconds);
    }

    private static bool TryGetRemoteBuildingDuration(BuildingResponse response, out float durationSeconds)
    {
        durationSeconds = 0f;
        if (response == null
            || string.IsNullOrWhiteSpace(response.buildStartTime)
            || string.IsNullOrWhiteSpace(response.buildEndTime))
        {
            return false;
        }

        bool hasStartTime = System.DateTime.TryParse(
            response.buildStartTime,
            System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.RoundtripKind,
            out System.DateTime startTime);
        bool hasEndTime = System.DateTime.TryParse(
            response.buildEndTime,
            System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.RoundtripKind,
            out System.DateTime endTime);
        if (!hasStartTime || !hasEndTime) return false;

        durationSeconds = (float)(endTime - startTime).TotalSeconds;
        return durationSeconds > 0f;
    }

    private static Sprite CreateFallbackBuildingSprite(Color color)
    {
        const int size = 64;
        Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                bool roof = y > 38 && Mathf.Abs(x - 32) < y - 32;
                bool body = x >= 14 && x <= 50 && y >= 10 && y <= 38;
                bool door = x >= 28 && x <= 36 && y >= 10 && y <= 24;
                Color pixel = Color.clear;
                if (roof) pixel = new Color(0.55f, 0.18f, 0.12f, 1f);
                if (body) pixel = color;
                if (door) pixel = new Color(0.26f, 0.16f, 0.1f, 1f);
                texture.SetPixel(x, y, pixel);
            }
        }
        texture.Apply();
        Sprite sprite = Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.25f), size);
        sprite.name = "RuntimeFallbackBuilding";
        return sprite;
    }

    private static Sprite GetFallbackPurificationOverlaySprite()
    {
        if (fallbackPurificationOverlaySprite != null) return fallbackPurificationOverlaySprite;

        const int size = 128;
        Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
        texture.name = "RuntimeUnpurifiedOverlayTexture";
        texture.filterMode = FilterMode.Bilinear;
        texture.wrapMode = TextureWrapMode.Clamp;
        Color32[] pixels = new Color32[size * size];
        Color darkPollution = new Color(0.055f, 0.075f, 0.07f, 0.88f);
        Color mineralHaze = new Color(0.22f, 0.34f, 0.28f, 0.82f);
        Color toxicVein = new Color(0.25f, 0.62f, 0.48f, 0.92f);

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float broadNoise = Mathf.PerlinNoise((x + 17f) * 0.042f, (y + 41f) * 0.042f);
                float detailNoise = Mathf.PerlinNoise((x + 73f) * 0.115f, (y + 11f) * 0.115f);
                float veinNoise = 1f - Mathf.Abs(
                    Mathf.PerlinNoise((x + 29f) * 0.068f, (y + 97f) * 0.068f) * 2f - 1f);
                float pollution = Mathf.Clamp01(broadNoise * 0.7f + detailNoise * 0.3f);
                Color pixel = Color.Lerp(darkPollution, mineralHaze, pollution);
                if (veinNoise > 0.86f)
                {
                    float veinStrength = Mathf.InverseLerp(0.86f, 1f, veinNoise);
                    pixel = Color.Lerp(pixel, toxicVein, veinStrength * 0.72f);
                }
                pixel.a = Mathf.Lerp(0.78f, 0.94f, pollution);
                pixels[y * size + x] = pixel;
            }
        }

        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        fallbackPurificationOverlaySprite = Sprite.Create(
            texture,
            new Rect(0f, 0f, size, size),
            new Vector2(0.5f, 0.5f),
            size);
        fallbackPurificationOverlaySprite.name = "RuntimeUnpurifiedOverlay";
        return fallbackPurificationOverlaySprite;
    }

    private static Sprite CreateFallbackNpcSprite(Color color)
    {
        const int size = 64;
        Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = x - 32f;
                float dy = y - 34f;
                bool head = dx * dx + dy * dy <= 15f * 15f;
                bool body = x >= 18 && x <= 46 && y >= 7 && y <= 28;
                bool shoulder = Mathf.Abs(dx) < 22f && y >= 19 && y <= 30;
                Color pixel = Color.clear;
                if (shoulder || body) pixel = color;
                if (head) pixel = new Color(1f, 0.82f, 0.62f, 1f);
                if (head && y > 43 && Mathf.Abs(dx) < 13f) pixel = new Color(0.18f, 0.12f, 0.08f, 1f);
                texture.SetPixel(x, y, pixel);
            }
        }
        texture.Apply();
        Sprite sprite = Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.18f), size);
        sprite.name = "RuntimeFallbackNpc";
        return sprite;
    }
}
