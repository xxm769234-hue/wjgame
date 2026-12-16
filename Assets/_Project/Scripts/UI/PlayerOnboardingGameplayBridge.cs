using System;
using System.Collections;
using System.Reflection;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Scripting;
using UnityEngine.UI;

/// <summary>
/// Resolves onboarding anchors against the loaded management map. Business actions use existing controllers.
/// Invoked by the imported UI assembly through its reflection boundary.
/// </summary>
[Preserve]
public sealed partial class PlayerOnboardingGameplayBridge : MonoBehaviour
{
    private static PlayerOnboardingGameplayBridge _instance;
    private Step _step;
    private LandSlotController _slot;
    private LandConfig _land;
    private RectTransform _worldTarget;
    private RectTransform _dragSource;
    private Canvas _canvas;
    private Button _placeButton;
    private Image _targetImage;
    private bool _sceneRequestPending;
    private float _nextSceneRequestTime;
    private string _focusedStep;
    private int _playerId;
    private string _token;
    private bool _settlementLookupPending;
    private float _nextSettlementLookupTime;
    private int _settlementLookupVersion;
    private string _hint;              // 给引导面板的「下一下点哪里」提示
    private bool _worldTargetClickable;  // 地块高亮是否可点（拖拽阶段只作为落点提示，不拦截拖拽）
    private static float _nextAutoCompleteAt;

    /// <summary>当前子步骤的操作提示（由导入程序集通过反射读取）。</summary>
    [Preserve]
    public static string CurrentHint => _instance != null ? _instance._hint : null;
    private static MethodInfo notifyBusinessSucceeded;
    private static MethodInfo notifyActionSucceeded;

    [Preserve]
    public static RectTransform DragDestination => _instance != null && _instance._step != null
        && _instance._step.stepCode == "PLACE_FARM_LAND" && _instance._worldTarget != null
        && _instance._worldTarget.gameObject.activeInHierarchy && !_instance._worldTargetClickable
        ? _instance._worldTarget : null;

    public static void NotifyActionSucceeded(string actionKey)
    {
        if (notifyActionSucceeded == null)
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type manager = assembly.GetType("PlayerOnboardingManager", false);
                if (manager == null) continue;
                notifyActionSucceeded = manager.GetMethod("NotifyActionSucceeded", BindingFlags.Public | BindingFlags.Static);
                break;
            }
        try { notifyActionSucceeded?.Invoke(null, new object[] { actionKey }); }
        catch (Exception exception) { Debug.LogWarning("Onboarding refresh failed: " + exception.GetBaseException().Message); }
    }

    [Preserve]
    public static bool OpenPage(string actionKey, int playerId, string token)
    {
        string sceneName;
        switch (actionKey)
        {
            case "OPEN_HOME_MAP":
            case "OPEN_LAND_PLACEMENT":
            case "PLACE_LAND":
            case "FOCUS_FREE_LAND":
            case "OPEN_BUILDING_PANEL":
            case "START_BUILDING":
            case "FOCUS_BUILDING":
            case "OPEN_PRODUCTION":
            case "OPEN_SUPPLY":
            case "OPEN_EXPANSION":
            case "OPEN_NPC_SETTLEMENT":
                sceneName = "Simulation management mode";
                break;
            case "OPEN_FORMATION":
            case "OPEN_ADVENTURE":
            case "OPEN_AFK":
                sceneName = "Idle Adventure mode";
                break;
            default:
                return false;
        }
        if (BackendGameService.Instance == null && Application.isPlaying && playerId > 0 && !string.IsNullOrEmpty(token)
            && PlayerPrefs.GetInt("weijun.backend.playerId", 0) == playerId
            && string.Equals(PlayerPrefs.GetString("weijun.backend.token", string.Empty), token, StringComparison.Ordinal))
            BackendGameService.EnsureInstance();
        if (!IsSessionCurrent(playerId, token)) return false;
        // 不再替玩家切场景：引导会高亮「返回」/「小镇经营」/「闯关冒险」，由玩家自己点进去
        return SceneManager.GetActiveScene().name == sceneName;
    }

    [Preserve]
    public static void OpenBuildingReminder(long buildingConfigId,int playerId,string token)
    {
        var service=BackendGameService.EnsureInstance();
        service.StartCoroutine(OpenBuildingReminderRoutine(buildingConfigId,playerId,token));
    }
    private static IEnumerator OpenBuildingReminderRoutine(long buildingConfigId,int playerId,string token)
    {
        if(!IsSessionCurrent(playerId,token)) yield break;
        if(SceneManager.GetActiveScene().name!="Simulation management mode")
        {
            ContentRequest request=GameContent.LoadSceneAsync("Simulation management mode");
            while(!request.isDone) yield return null;
        }
        float deadline=Time.realtimeSinceStartup+12;
        while(IsSessionCurrent(playerId,token)&&Time.realtimeSinceStartup<deadline)
        {
            BuildingManager manager=BuildingManager.Instance;
            LandInfoPanel panel=LandInfoPanel.Instance;
            if(manager!=null&&panel!=null)
            {
                BuildingConfig desired=null;
                foreach(BuildingConfig config in manager.AvailableBuildings) if(config!=null&&config.buildingId==buildingConfigId) desired=config;
                foreach(LandSlotController slot in FindObjectsOfType<LandSlotController>())
                    if(slot.IsBuilt&&!slot.HasBuilding&&(desired==null||slot.AllowsBuildingType(desired)))
                    { panel.Show(slot); panel.OpenReminderBuildingList(buildingConfigId); yield break; }
            }
            yield return null;
        }
        if(IsSessionCurrent(playerId,token))
        {
            var button=GameObject.Find("BuildButton")?.GetComponent<Button>();
            if(button!=null) button.onClick.Invoke();
        }
    }

    [Preserve]
    public static bool IsPresentationSuspended(string stepJson, int playerId, string token)
    {
        if (!IsSessionCurrent(playerId, token)) return false;
        Step step = JsonUtility.FromJson<Step>(stepJson);
        if (step == null) return false;
        IdleAdventureModeController controller = FindFirstObjectByType<IdleAdventureModeController>();
        if (controller != null && string.IsNullOrEmpty(step.actionKey)) return controller.IsOnboardingPagePlaybackActive;
        return controller != null && controller.IsOnboardingBattlePresentationActive;
    }

    public static void NotifyBusinessSucceeded()
    {
        if (notifyBusinessSucceeded == null)
        {
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type manager = assembly.GetType("PlayerOnboardingManager", false);
                if (manager == null) continue;
                notifyBusinessSucceeded = manager.GetMethod("NotifyBusinessSucceeded", BindingFlags.Public | BindingFlags.Static);
                break;
            }
        }
        if (notifyBusinessSucceeded == null) return;
        try { notifyBusinessSucceeded.Invoke(null, null); }
        catch (Exception exception) { Debug.LogWarning("Onboarding refresh failed: " + exception.GetBaseException().Message); }
    }

    /// <summary>Returns the actual UI control or a screen-space hit target over the selected world slot.</summary>
    [Preserve]
    public static RectTransform ResolveTarget(string stepJson, int playerId, string token)
    {
        if (!IsSessionCurrent(playerId, token)) return null;
        Step step = JsonUtility.FromJson<Step>(stepJson);
        if (step == null) return null;
        if (step.actionKey == "OPEN_FORMATION" || step.actionKey == "OPEN_ADVENTURE" || step.actionKey == "OPEN_AFK")
        {
            IdleAdventureModeController controller = FindFirstObjectByType<IdleAdventureModeController>();
            return controller != null ? controller.ResolveOnboardingTarget(step.actionKey) : null;
        }
        MapManager map = MapManager.Instance;
        if (map == null || !map.isActiveAndEnabled || map.gameObject.scene.name != "Simulation management mode") return null;
        if (_instance == null)
            _instance = map.gameObject.GetComponent<PlayerOnboardingGameplayBridge>() ?? map.gameObject.AddComponent<PlayerOnboardingGameplayBridge>();
        if (_instance._playerId != playerId || _instance._token != token)
        {
            _instance._step = null;
            _instance._slot = null;
            _instance._settlementLookupVersion++;
            _instance._settlementLookupPending = false;
            _instance._playerId = playerId;
            _instance._token = token;
        }
        return _instance.Resolve(step);
    }

    /// <summary>Client acknowledgements require an actually loaded HOME map or visible free slot.</summary>
    [Preserve]
    public static bool IsStepReady(string stepCode, int playerId, string token)
    {
        if (!IsSessionCurrent(playerId, token)) return false;
        if (stepCode == "OPEN_HOME_MAP" && (_instance == null || !_instance.isActiveAndEnabled))
        {
            MapManager map = MapManager.Instance;
            if (map == null || !map.isActiveAndEnabled || map.gameObject.scene.name != "Simulation management mode") return false;
            _instance = map.GetComponent<PlayerOnboardingGameplayBridge>() ?? map.gameObject.AddComponent<PlayerOnboardingGameplayBridge>();
            _instance._playerId = playerId;
            _instance._token = token;
        }
        if (_instance == null || !_instance.isActiveAndEnabled || !_instance.IsHomeMapReady()) return false;
        if (stepCode == "OPEN_HOME_MAP") return true;
        if (_instance._step != null && _instance._step.stepCode == stepCode && stepCode == "INTRO")
        {
            if (_instance._step.actionKey == "OPEN_EXPANSION")
                return LandSlotPurchasePanel.Instance != null && LandSlotPurchasePanel.Instance.IsOnboardingReady(_instance._slot);
            if (_instance._step.actionKey == "OPEN_NPC_SETTLEMENT")
            {
                RectTransform target = LandInfoPanel.Instance != null
                    ? LandInfoPanel.Instance.ResolveSettlementOnboardingTarget(_instance._slot) : null;
                return target != null && target.name.StartsWith("NPC Item ", StringComparison.Ordinal);
            }
        }
        if (_instance._step != null && _instance._step.stepCode == stepCode
            && _instance._step.actionKey == "OPEN_SUPPLY" && _instance._step.completionType == "CLIENT_ACK")
        {
            ProductionWorkTimePanel panel = FindFirstObjectByType<ProductionWorkTimePanel>();
            return panel != null && panel.IsOnboardingOverviewReady;
        }
        return stepCode == "FOCUS_FREE_LAND" && _instance._step != null
            && _instance._step.stepCode == stepCode && _instance._worldTarget != null
            && _instance._worldTarget.gameObject.activeInHierarchy && _instance._slot != null;
    }

    private RectTransform Resolve(Step step)
    {
        if (_step == null || _step.stepCode != step.stepCode || _step.actionKey != step.actionKey
            || JsonUtility.ToJson(_step.businessContext) != JsonUtility.ToJson(step.businessContext))
        {
            bool keepFeatureSlot = _step != null && _step.actionKey == step.actionKey
                && JsonUtility.ToJson(_step.businessContext) == JsonUtility.ToJson(step.businessContext)
                && MatchesFeatureSlot(_slot, step.actionKey);
            _hint = null;
            _worldTargetClickable = false;
            if (!keepFeatureSlot) _slot = null;
            _land = null;
            _focusedStep = null;
            _settlementLookupVersion++;
            _settlementLookupPending = false;
            _nextSettlementLookupTime = 0f;
            if (_worldTarget != null) _worldTarget.gameObject.SetActive(false);
        }
        _step = step;
        long targetScene = step.businessContext?.landSlotTarget?.sceneId ?? 0;
        if (targetScene > 0 && BackendGameService.Instance?.CurrentSceneId != targetScene)
        {
            if (_worldTarget != null) _worldTarget.gameObject.SetActive(false);
            _hint = "先关闭建筑窗口，再用场景切换按钮前往目标场景";
            if (LandInfoPanel.Instance != null && LandInfoPanel.Instance.HasOpenPanel)
                return LandInfoPanel.Instance.ResolveOnboardingCloseTarget();
            return SimulationSceneSwitcher.Instance?.ResolveSceneGuideTarget(targetScene);
        }
        if (!EnsureHomeMap()) return null;
        if (step.actionKey == "OPEN_EXPANSION" && LandInfoPanel.Instance != null && LandInfoPanel.Instance.HasOpenPanel)
        {
            // The synthetic world hit area renders above map windows. Do not
            // enable it until the player dismisses the previous building window.
            _worldTargetClickable = false;
            if (_worldTarget != null) _worldTarget.gameObject.SetActive(false);
            _hint = "先点击「×」关闭当前建筑窗口，再解锁新的地块";
            return LandInfoPanel.Instance.ResolveOnboardingCloseTarget();
        }
        if (step.actionKey == "OPEN_SUPPLY")
        {
            ProductionWorkTimePanel supply = FindFirstObjectByType<ProductionWorkTimePanel>();
            RectTransform target = supply != null ? supply.ResolveOnboardingTarget(step.completionType == "CLIENT_ACK") : null;
            _hint = supply != null ? supply.OnboardingHint : "正在准备补充工时入口";
            return target;
        }
        if (step.actionKey == "OPEN_PRODUCTION" || step.actionKey == "OPEN_EXPANSION" || step.actionKey == "OPEN_NPC_SETTLEMENT")
            return ResolveFeatureTarget(step);
        if (step.stepCode == "OPEN_HOME_MAP") return null;
        bool freeLand = step.stepCode == "FOCUS_FREE_LAND" || step.stepCode == "PLACE_FARM_LAND";
        bool start = step.stepCode == "START_FARM_BUILD";
        bool complete = step.stepCode == "COMPLETE_FARM_BUILD";
        if (!freeLand && !start && !complete) return null;
        Context context = step.businessContext;
        if (!freeLand && (context == null || context.playerLandId <= 0
            || context.buildingConfigId <= 0)) return null;
        if (step.stepCode == "PLACE_FARM_LAND")
        {
            if (context == null || context.landConfigId <= 0) return null;
            _land = FindLand(context.landConfigId);
            if (_land == null) return null;
        }
        if (!MatchesSlot(_slot, context, freeLand))
        {
            _slot = null;
            LandSlotController[] slots = FindObjectsOfType<LandSlotController>();
            foreach (LandSlotController candidate in slots)
            {
                if (!MatchesSlot(candidate, context, freeLand)) continue;
                if (_slot == null || candidate.SlotId < _slot.SlotId) _slot = candidate;
            }
        }
        if (_slot == null) return null;
        PlayerPrefs.SetInt("weijun.onboarding.slotId", _slot.SlotId);
        FocusSlotOnce();
        _hint = null;
        if (!freeLand)
        {
            // A successful build response can arrive before the next guide snapshot. Continue
            // against that same server-owned farm instead of pointing at the now-hidden Build button.
            complete |= start && _slot.CurrentBuilding != null;
            LandInfoPanel panel = LandInfoPanel.Instance;
            if (complete && _slot.CurrentBuilding == null)
            {
                if (_worldTarget != null) _worldTarget.gameObject.SetActive(false);
                _hint = "正在同步农场建造状态，请稍候";
                return null;
            }
            if (complete && (!_slot.IsBuildingInProgress || _slot.BuildingRemainingSeconds <= 0f))
            {
                if (_worldTarget != null) _worldTarget.gameObject.SetActive(false);
                _hint = _slot.IsBuildingInProgress ? "农场即将完成，请稍候" : "农场已建成，正在同步引导进度";
                if (_slot.IsBuildingInProgress && _slot.BuildingRemainingSeconds <= 0f && BuildingManager.Instance != null
                    && Time.unscaledTime >= _nextAutoCompleteAt)
                {
                    _nextAutoCompleteAt = Time.unscaledTime + 5f;
                    BuildingManager.Instance.TryCompleteBuildingAction(_slot, out _);
                }
                return null;
            }
            if (panel != null && panel.IsShowing(_slot))
            {
                if (_worldTarget != null) _worldTarget.gameObject.SetActive(false);
                RectTransform control = panel.ResolveOnboardingTarget(_slot, context.buildingConfigId, complete, out _hint);
                return control;
            }
            // 地块档案还没打开：高亮这块地，玩家点它打开档案
            _hint = complete ? "点击正在建造的农场，学习使用万能彩墨加速建造" : "点击刚放好的地块，打开地块档案";
            EnsureWorldTarget();
            _worldTargetClickable = true;
            _worldTarget.gameObject.SetActive(true);
            _placeButton.interactable = true;
            UpdateWorldTarget();
            return _worldTarget;
        }
        if (step.stepCode == "PLACE_FARM_LAND")
        {
            BuildPanelController buildPanel = FindFirstObjectByType<BuildPanelController>();
            _dragSource = null;
            if (buildPanel != null && !buildPanel.IsOpen)
            {
                // 第一下：点「建造」打开地块栏
                if (_worldTarget != null) _worldTarget.gameObject.SetActive(false);
                GameObject build = GameObject.Find("BuildButton");
                _hint = "点击「建造」，打开地块栏";
                return build != null ? (build.transform.Find("SmallIcon") ?? build.transform) as RectTransform : null;
            }
            RectTransform item = buildPanel != null && context != null ? buildPanel.FindLandItem(context.landConfigId) : null;
            if (item != null)
            {
                _dragSource = item;
                // 第二下：按住颜料罐拖到空地上。空地只做落点提示，不接收点击，以免挡住拖拽
                EnsureWorldTarget();
                _worldTargetClickable = false;
                _worldTarget.gameObject.SetActive(true);
                _placeButton.interactable = false;
                UpdateWorldTarget();
                _hint = "按住「" + (_land != null ? _land.landName : "地块") + "」颜料罐，拖到发光的空地上松开";
                return item;
            }
            if (_worldTarget != null) _worldTarget.gameObject.SetActive(false);
            _hint = "正在等待可用地块列表，颜料罐显示后即可拖动";
            return null;
        }
        EnsureWorldTarget();
        _worldTargetClickable = step.stepCode != "PLACE_FARM_LAND";
        _worldTarget.gameObject.SetActive(true);
        _placeButton.interactable = false;
        UpdateWorldTarget();
        return _worldTarget;
    }

    private RectTransform ResolveFeatureTarget(Step step)
    {
        if (!MatchesFeatureSlot(_slot, step.actionKey))
        {
            _slot = null;
            if (step.actionKey == "OPEN_NPC_SETTLEMENT")
            {
                if (!_settlementLookupPending && Time.unscaledTime >= _nextSettlementLookupTime)
                    StartCoroutine(FindSettlementSlot());
            }
            else
            {
                foreach (LandSlotController candidate in FindObjectsOfType<LandSlotController>())
                {
                    if (!MatchesFeatureSlot(candidate, step.actionKey)) continue;
                    bool preferred = step.actionKey == "OPEN_EXPANSION" && LandSlotPurchasePanel.CanAfford(candidate);
                    bool currentPreferred = _slot != null && step.actionKey == "OPEN_EXPANSION" && LandSlotPurchasePanel.CanAfford(_slot);
                    if (_slot == null || preferred && !currentPreferred || preferred == currentPreferred && candidate.SlotId < _slot.SlotId)
                        _slot = candidate;
                }
            }
        }
        if (_slot == null)
        {
            _hint = step.actionKey == "OPEN_PRODUCTION" ? "等待农场产物成熟；出现悬浮产物后，点击产物即可收取" : step.actionKey == "OPEN_EXPANSION" ? "当前没有满足等级和开放条件的待解锁地块。提升等级或完成前置解锁后，再继续学习解锁。"
                : "正在查找已建成且可入驻的建筑与居民，请稍候";
            if (_worldTarget != null) _worldTarget.gameObject.SetActive(false);
            return null;
        }
        PlayerPrefs.SetInt("weijun.onboarding.slotId", _slot.SlotId);
        FocusSlotOnce();
        if (step.actionKey == "OPEN_EXPANSION")
        {
            LandSlotPurchasePanel purchase = LandSlotPurchasePanel.Instance;
            if (purchase != null && purchase.IsShowing(_slot))
            {
                if (_worldTarget != null) _worldTarget.gameObject.SetActive(false);
                RectTransform target = purchase.ResolveOnboardingTarget(_slot);
                _hint = purchase.OnboardingHint;
                return target;
            }
            _hint = _slot.IsPurificationAvailable
                ? "点击箭头指向的污染地块，先查看净化所需材料和持有数量"
                : "点击箭头指向的未解锁地块，先查看购买费用和当前余额";
            EnsureWorldTarget();
            _worldTargetClickable = true;
            _worldTarget.gameObject.SetActive(true);
            _placeButton.interactable = true;
            UpdateWorldTarget();
            return _worldTarget;
        }
        if (step.actionKey == "OPEN_NPC_SETTLEMENT")
        {
            if (LandInfoPanel.Instance != null && LandInfoPanel.Instance.IsShowing(_slot))
            {
                if (_worldTarget != null) _worldTarget.gameObject.SetActive(false);
                RectTransform resident = LandInfoPanel.Instance.ResolveSettlementOnboardingTarget(_slot);
                _hint = resident != null && resident.name.StartsWith("NPC Item ", StringComparison.Ordinal)
                    ? "点击这位居民的头像，安排到当前建筑"
                    : resident != null ? "点击「分配居民」，打开可入驻的居民列表" : "正在读取可入驻居民，请稍候";
                return resident;
            }
            _hint = "点击高亮建筑，打开地块档案，再分配居民";
            EnsureWorldTarget();
            _worldTargetClickable = true;
            _worldTarget.gameObject.SetActive(true);
            _placeButton.interactable = true;
            UpdateWorldTarget();
            return _worldTarget;
        }
        _hint = "点击农场上方发光的悬浮产物，收取本次收成";
        if (!_slot.TryGetReadyResourceBounds(out _)) return null;
        EnsureWorldTarget();
        _worldTargetClickable = true;
        _worldTarget.gameObject.SetActive(true);
        _placeButton.interactable = _slot.HasResourceReady;
        UpdateWorldTarget();
        return _worldTarget;
    }

    private IEnumerator FindSettlementSlot()
    {
        _settlementLookupPending = true;
        int version = _settlementLookupVersion;
        int playerId = _playerId;
        string token = _token;
        BackendGameService service = BackendGameService.Instance;
        LandSlotController[] candidates = FindObjectsOfType<LandSlotController>();
        Array.Sort(candidates, (left, right) => left.SlotId.CompareTo(right.SlotId));
        foreach (LandSlotController candidate in candidates)
        {
            if (!MatchesFeatureSlot(candidate, "OPEN_NPC_SETTLEMENT")) continue;
            if (version != _settlementLookupVersion || !IsSessionCurrent(playerId, token)) yield break;
            BackendResult<NpcResponse[]> result = null;
            yield return service.GetAvailableNpcs(candidate, response => result = response);
            if (version != _settlementLookupVersion || !IsSessionCurrent(playerId, token)) yield break;
            if (result == null || !result.Success || result.Data == null) continue;
            bool available = Array.Exists(result.Data, resident => resident != null && resident.playerNpcId > 0);
            if (!available || !MatchesFeatureSlot(candidate, "OPEN_NPC_SETTLEMENT")) continue;
            _slot = candidate;
            _focusedStep = null;
            break;
        }
        if (version != _settlementLookupVersion) yield break;
        _settlementLookupPending = false;
        _nextSettlementLookupTime = Time.unscaledTime + 10f;
    }

    private bool MatchesFeatureSlot(LandSlotController slot, string actionKey)
    {
        if (slot == null || !slot.gameObject.activeInHierarchy || slot.gameObject.scene != gameObject.scene) return false;
        if (actionKey != "OPEN_EXPANSION" && _step?.businessContext?.playerBuildingId > 0
            && slot.PlayerBuildingId != _step.businessContext.playerBuildingId) return false;
        SlotTarget target = _step?.businessContext?.landSlotTarget;
        if (actionKey == "OPEN_EXPANSION" && target != null && target.sceneId > 0)
        {
            if (target.minimumClientVersionCode > BackendClientMetadata.GetClientVersionCode()
                || BackendGameService.Instance?.CurrentSceneId != target.sceneId
                || slot.GridPosition.x != target.positionX || slot.GridPosition.y != target.positionY) return false;
            if (_step.uiTargetKey == "LAND_PURIFICATION" && !slot.IsPurificationAvailable) return false;
            if (_step.businessContext.eventType == "LAND_SLOT_PURCHASED" && !slot.IsPurchaseAvailable) return false;
        }
        if (actionKey == "OPEN_PRODUCTION") return slot.IsBuildingCompleted && slot.HasResourceReady;
        if (actionKey == "OPEN_NPC_SETTLEMENT") return slot.IsBuildingCompleted && !slot.HasNpc;
        return actionKey == "OPEN_EXPANSION" && !slot.IsBuilt && !slot.IsPlacementUnlocked
            && (slot.IsPurificationAvailable && slot.PurificationItemAmount > 0 || slot.IsPurchaseAvailable);
    }

    private bool MatchesSlot(LandSlotController slot, Context context, bool freeLand)
    {
        if (slot == null || !slot.gameObject.activeInHierarchy || slot.gameObject.scene != gameObject.scene) return false;
        if (freeLand)
        {
            if (slot.IsBuilt || !slot.IsPlacementUnlocked) return false;
            return _land == null || (MapManager.Instance != null && MapManager.Instance.CanPlace(slot, _land, out _));
        }
        return context != null && slot.RemotePlayerLandId == context.playerLandId
            && (context.playerBuildingId <= 0 || slot.PlayerBuildingId == context.playerBuildingId)
            && (slot.CurrentBuilding == null || slot.CurrentBuilding.buildingId == context.buildingConfigId);
    }

    private static LandConfig FindLand(long configId)
    {
        BackendGameService service = BackendGameService.Instance;
        if (service == null || service.RemoteAvailableLands == null) return null;
        foreach (LandConfig land in service.RemoteAvailableLands)
            if (land != null && land.landId == configId) return land;
        return null;
    }

    private bool IsHomeMapReady()
    {
        if (!IsSessionCurrent(_playerId, _token)) return false;
        BackendGameService service = BackendGameService.Instance;
        if (_sceneRequestPending || service == null || !service.IsAuthenticated || service.LandScenes == null) return false;
        foreach (LandSceneResponse scene in service.LandScenes)
            if (scene != null && scene.ResolvedSceneId == service.CurrentSceneId
                && (_step?.businessContext?.landSlotTarget?.sceneId > 0
                    ? scene.ResolvedSceneId == _step.businessContext.landSlotTarget.sceneId
                    : _step?.actionKey == "OPEN_PRODUCTION" || _step?.actionKey == "OPEN_SUPPLY"
                        || _step?.actionKey == "OPEN_NPC_SETTLEMENT" || _step?.actionKey == "OPEN_EXPANSION"
                        || string.Equals(scene.ResolvedSceneKey, "HOME", StringComparison.OrdinalIgnoreCase))) return true;
        return false;
    }

    private static bool IsSessionCurrent(int playerId, string token)
    {
        BackendGameService service = BackendGameService.Instance;
        return service != null && service.IsAuthenticated && service.PlayerId == playerId
            && string.Equals(service.Token, token, StringComparison.Ordinal);
    }

    private bool EnsureHomeMap()
    {
        if (IsHomeMapReady()) return true;
        BackendGameService service = BackendGameService.Instance;
        if (service == null || !service.IsAuthenticated || _sceneRequestPending || Time.unscaledTime < _nextSceneRequestTime) return false;
        _nextSceneRequestTime = Time.unscaledTime + 5f;
        _sceneRequestPending = true;
        if (service.LandScenes == null)
        {
            service.LoadLandScenes(result => { if (this != null) _sceneRequestPending = false; });
            return false;
        }
        foreach (LandSceneResponse scene in service.LandScenes)
        {
            if (scene == null || !scene.IsEnterable || !string.Equals(scene.ResolvedSceneKey, "HOME", StringComparison.OrdinalIgnoreCase)) continue;
            service.SwitchLandScene(scene.ResolvedSceneId, result =>
            {
                if (this == null) return;
                _sceneRequestPending = false;
                _slot = null;
                if (result == null || !result.Success) Debug.LogWarning("Onboarding HOME map switch failed; waiting to retry.", this);
            });
            return false;
        }
        _sceneRequestPending = false;
        return false;
    }

    private void FocusSlotOnce()
    {
        Camera camera = Camera.main;
        if (camera == null || _slot == null || _focusedStep == _step.stepCode) return;
        Vector3 viewport = camera.WorldToViewportPoint(_slot.CenterWorld);
        if (viewport.z > 0f && viewport.x >= 0.2f && viewport.x <= 0.8f && viewport.y >= 0.2f && viewport.y <= 0.8f)
        {
            _focusedStep = _step.stepCode;
            return;
        }
        camera.transform.position = new Vector3(_slot.CenterWorld.x, _slot.CenterWorld.y, camera.transform.position.z);
        _focusedStep = _step.stepCode;
    }

    private void EnsureWorldTarget()
    {
        if (_worldTarget != null) return;
        GameObject canvas = new GameObject("OnboardingWorldTargetCanvas", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
        canvas.transform.SetParent(transform, false);
        _canvas = canvas.GetComponent<Canvas>();
        _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        _canvas.sortingOrder = 32759;
        GameObject target = new GameObject("OnboardingLandTarget", typeof(RectTransform), typeof(Image), typeof(Button));
        target.transform.SetParent(canvas.transform, false);
        _worldTarget = target.GetComponent<RectTransform>();
        _worldTarget.anchorMin = _worldTarget.anchorMax = Vector2.zero;
        Image image = target.GetComponent<Image>();
        image.color = Color.clear;
        _targetImage = image;
        _placeButton = target.GetComponent<Button>();
        _placeButton.targetGraphic = image;
        _placeButton.transition = Selectable.Transition.None;
        _placeButton.onClick.AddListener(PlaceLand);
    }

    private void PlaceLand()
    {
        if (_step != null && _step.actionKey == "OPEN_EXPANSION" && IsHomeMapReady()
            && MatchesFeatureSlot(_slot, "OPEN_EXPANSION")
            && PlayerOnboardingInputLock.IsInputAllowed("OPEN_EXPANSION", "LAND_UNLOCK"))
        {
            LandSlotPurchasePanel.EnsureInstance().Show(_slot);
            return;
        }
        if (_step != null && _step.actionKey == "OPEN_PRODUCTION" && IsHomeMapReady()
            && MatchesFeatureSlot(_slot, _step.actionKey)
            && PlayerOnboardingInputLock.IsInputAllowed("OPEN_PRODUCTION", "PRODUCTION_COLLECT"))
        {
            _slot.CollectReadyResource();
            return;
        }
        // 建农场：点高亮的地块 = 打开这块地的档案（和平时点地块一样），不再替玩家直接放地块
        if (_step != null && (_step.stepCode == "START_FARM_BUILD" || _step.stepCode == "COMPLETE_FARM_BUILD" || _step.actionKey == "OPEN_NPC_SETTLEMENT")
            && _slot != null && LandInfoPanel.Instance != null)
            LandInfoPanel.Instance.Show(_slot);
    }

    private void LateUpdate()
    {
        if (_worldTarget == null) return;
        bool active = _step != null && PlayerPrefs.GetString("weijun.onboarding.stepCode", string.Empty) == _step.stepCode
            && PlayerPrefs.GetString("weijun.onboarding.actionKey", string.Empty) == (_step.actionKey ?? string.Empty)
            && (_step.stepCode == "PLACE_FARM_LAND" || _step.stepCode == "FOCUS_FREE_LAND" || _step.actionKey == "OPEN_PRODUCTION"
                || _step.actionKey == "OPEN_EXPANSION" && _worldTargetClickable
                    && (LandInfoPanel.Instance == null || !LandInfoPanel.Instance.HasOpenPanel)
                    && (LandSlotPurchasePanel.Instance == null || !LandSlotPurchasePanel.Instance.IsShowing(_slot))
                || (_step.stepCode == "START_FARM_BUILD" || _step.stepCode == "COMPLETE_FARM_BUILD" || _step.actionKey == "OPEN_NPC_SETTLEMENT")
                    && _worldTargetClickable && (LandInfoPanel.Instance == null || !LandInfoPanel.Instance.IsShowing(_slot)))
            && IsHomeMapReady();
        if (_step != null && _step.actionKey == "OPEN_PRODUCTION")
            active &= _slot != null && _slot.TryGetReadyResourceBounds(out _);
        if (_step != null && _step.stepCode == "PLACE_FARM_LAND")
        {
            BuildPanelController panel = FindFirstObjectByType<BuildPanelController>();
            active &= panel != null && panel.IsOpen && _dragSource != null && _dragSource.gameObject.activeInHierarchy;
        }
        _worldTarget.gameObject.SetActive(active);
        if (active) UpdateWorldTarget();
        if (_targetImage != null)
        {
            // 拖拽阶段：淡金色呼吸提示落点，不挡射线；点击阶段：透明的点击区
            _targetImage.raycastTarget = _worldTargetClickable;
            _targetImage.color = _worldTargetClickable ? Color.clear
                : new Color(1f, .85f, .35f, .18f + .12f * Mathf.Sin(Time.unscaledTime * 4f));
        }
    }

    private void UpdateWorldTarget()
    {
        if (_targetImage != null) _targetImage.raycastTarget = _worldTargetClickable;
        if (_worldTarget == null || _slot == null || Camera.main == null) return;
        Bounds bounds = _slot.Collider != null ? _slot.Collider.bounds : new Bounds(_slot.CenterWorld, Vector3.one);
        if (_step != null && _step.actionKey == "OPEN_PRODUCTION")
        {
            if (!_slot.TryGetReadyResourceBounds(out bounds)) return;
        }
        Vector3 minimum = Camera.main.WorldToScreenPoint(bounds.min);
        Vector3 maximum = Camera.main.WorldToScreenPoint(bounds.max);
        _worldTarget.anchoredPosition = (minimum + maximum) * 0.5f;
        _worldTarget.sizeDelta = new Vector2(Mathf.Abs(maximum.x - minimum.x), Mathf.Abs(maximum.y - minimum.y));
    }

    private void OnDestroy()
    {
        if (_instance == this) _instance = null;
    }

    [Serializable]
    private sealed class Step
    {
        public string stepCode;
        public string actionKey;
        public string uiTargetKey;
        public string completionType;
        public Context businessContext;
    }

    [Serializable]
    private sealed class Context
    {
        public string eventType;
        public long landConfigId;
        public long buildingConfigId;
        public long playerLandId;
        public long playerBuildingId;
        public SlotTarget landSlotTarget;
    }

    [Serializable]
    private sealed class SlotTarget
    {
        public long sceneId;
        public int positionX;
        public int positionY;
        public long minimumClientVersionCode;
    }
}
