using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using TMPro;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public sealed partial class PlayerOnboardingManager
{
    private const string ReminderHomeScene = "HomeScene";
    private const string ReminderStepCode = "NOTICE";
    private const float ReminderButtonOffset = 110f;
    private static readonly Vector2 ReminderButtonSize = new Vector2(196f, 60f);
    private readonly List<OnboardingCurrentData> buildingReminders = new List<OnboardingCurrentData>();
    private int buildingReminderPlayer;
    private string buildingReminderToken;
    private int buildingReminderLevel;
    private bool buildingReminderRefreshRequested;
    private float nextBuildingReminderQuery;
    private Coroutine buildingReminderQuery;
    private Coroutine buildingReminderAck;
    private OnboardingCurrentData displayedBuildingReminder;
    private BuildingReminderIntent buildingReminderIntent;
    private string buildingReminderMessage;
    private GameObject buildingReminderOverlay;
    private TMP_Text buildingReminderTitle;
    private TMP_Text buildingReminderContent;
    private TMP_Text buildingReminderStatus;
    private TMP_Text buildingReminderDismissLabel;
    private TMP_Text buildingReminderOpenLabel;
    private Button buildingReminderDismiss;
    private Button buildingReminderOpen;
    private long buildingReminderDestination;
    private float buildingReminderNavigationUntil;
    private MethodInfo openBuildingReminderTarget;

    private sealed class BuildingReminderIntent
    {
        public long instanceId;
        public string path;
        public string json;
        public string key;
        public bool openBuilding;
    }

    private void UpdateBuildingReminders()
    {
        if (buildingReminderPlayer != GameSession.PlayerId || buildingReminderToken != GameSession.Token)
        {
            // RefreshCurrent stops the manager's coroutines when the session changes.
            buildingReminderQuery = buildingReminderAck = null;
            buildingReminders.Clear();
            buildingReminderIntent = null;
            buildingReminderMessage = null;
            displayedBuildingReminder = null;
            buildingReminderDestination = 0;
            buildingReminderPlayer = GameSession.PlayerId;
            buildingReminderToken = GameSession.Token;
            buildingReminderLevel = PlayerPrefs.GetInt("PlayerLv", 1);
            nextBuildingReminderQuery = 0f;
            buildingReminderRefreshRequested = true;
            SetBuildingReminderVisible(false);
        }
        if (!GameSession.IsAuthenticated) return;

        int level = PlayerPrefs.GetInt("PlayerLv", 1);
        if (level != buildingReminderLevel)
        {
            buildingReminderLevel = level;
            buildingReminderRefreshRequested = true;
        }

        string scene = SceneManager.GetActiveScene().name;
        bool isHome = scene == ReminderHomeScene;
        bool isTown = scene == SimulationSceneName;
        if (!isHome && !isTown)
        {
            SetBuildingReminderVisible(false);
            return;
        }
        if (buildingReminderRefreshRequested && buildingReminderQuery == null && buildingReminderAck == null
            && Time.unscaledTime >= nextBuildingReminderQuery)
            buildingReminderQuery = StartCoroutine(QueryBuildingReminders());

        if (buildingReminderDestination != 0)
        {
            if (Time.unscaledTime >= buildingReminderNavigationUntil
                || isTown && TryOpenBuildingReminderTarget())
                buildingReminderDestination = 0;
            SetBuildingReminderVisible(false);
            return;
        }

        bool tutorialBusy = accessCheckPending || currentSnapshot != null || queryRunning || mutationRunning
            || (overlayObject != null && overlayObject.activeInHierarchy);
        if (buildingReminders.Count == 0 || buildingReminderQuery != null || tutorialBusy || GameObject.Find("ContentLoading") != null
            || (isHome && FindObjectOfType<HomePageUI>()?.CanShowBuildingReminder != true)
            || (isTown && IsTownReminderBlocked()))
        {
            SetBuildingReminderVisible(false);
            return;
        }

        OnboardingCurrentData first = buildingReminders[0];
        if (displayedBuildingReminder != first || buildingReminderOverlay == null || !buildingReminderOverlay.activeSelf)
        {
            displayedBuildingReminder = first;
            RenderBuildingReminder();
        }
    }

    private IEnumerator QueryBuildingReminders()
    {
        yield return null;
        buildingReminderRefreshRequested = false;
        int player = buildingReminderPlayer;
        string token = buildingReminderToken;
        if (!IsSessionCurrent(player, token))
        {
            buildingReminderQuery = null;
            yield break;
        }
        if (ApiRequestUtility.TryCreateGet("/onboarding/building-reminders", true, out UnityWebRequest request, out _))
        {
            using (request)
            {
                yield return request.SendWebRequest();
                if (!IsSessionCurrent(player, token))
                {
                    buildingReminderQuery = null;
                    yield break;
                }
                OnboardingListEnvelope response = ParseResponse<OnboardingListEnvelope>(request.downloadHandler.text);
                if (request.result == UnityWebRequest.Result.Success && response?.code == 200 && response.data != null)
                {
                    ApplyBuildingReminderList(response.data);
                    nextBuildingReminderQuery = 0f;
                }
                else if (request.responseCode == 404)
                {
                    ApplyBuildingReminderList(Array.Empty<OnboardingCurrentData>());
                }
                else if (ApiRequestUtility.IsUnauthorized(request))
                {
                    ApplyBuildingReminderList(Array.Empty<OnboardingCurrentData>());
                }
                else
                {
                    buildingReminderRefreshRequested = true;
                    nextBuildingReminderQuery = Time.unscaledTime + GetRetryDelay(request, QueryRetryDelaySeconds);
                }
            }
        }
        else
        {
            buildingReminderRefreshRequested = true;
            nextBuildingReminderQuery = Time.unscaledTime + QueryRetryDelaySeconds;
        }
        buildingReminderQuery = null;
    }

    private void ApplyBuildingReminderList(OnboardingCurrentData[] snapshots)
    {
        buildingReminders.Clear();
        var instances = new HashSet<long>();
        foreach (OnboardingCurrentData snapshot in snapshots)
        {
            OnboardingStepData step = snapshot?.currentStep;
            if (!IsSupportedSnapshot(snapshot) || snapshot.instanceId <= 0 || snapshot.guideVersion <= 0
                || snapshot.stateVersion <= 0 || string.IsNullOrWhiteSpace(snapshot.guideCode) || IsTerminalStatus(snapshot.status)
                || step == null || step.stepCode != ReminderStepCode || step.presentationType != "DIALOG"
                || step.inputMode != "ALLOW_ALL" || step.completionType != "CLIENT_ACK"
                || !instances.Add(snapshot.instanceId)) continue;
            buildingReminders.Add(snapshot);
        }
        if (buildingReminderIntent != null && !instances.Contains(buildingReminderIntent.instanceId))
        {
            buildingReminderIntent = null;
            buildingReminderMessage = null;
        }
        if (buildingReminderIntent != null)
        {
            int pendingIndex = buildingReminders.FindIndex(snapshot => snapshot.instanceId == buildingReminderIntent.instanceId);
            if (pendingIndex > 0)
            {
                OnboardingCurrentData pending = buildingReminders[pendingIndex];
                buildingReminders.RemoveAt(pendingIndex);
                buildingReminders.Insert(0, pending);
            }
        }
        if (buildingReminders.Count == 0) SetBuildingReminderVisible(false);
    }

    private void ConfirmBuildingReminder(bool openBuilding)
    {
        if (buildingReminderAck != null || buildingReminderQuery != null || displayedBuildingReminder == null
            || buildingReminders.Count == 0 || displayedBuildingReminder != buildingReminders[0]
            || !IsSessionCurrent(buildingReminderPlayer, buildingReminderToken)) return;
        if (buildingReminderIntent == null)
            buildingReminderIntent = CreateBuildingReminderIntent(displayedBuildingReminder, openBuilding);
        buildingReminderMessage = "正在确认…";
        buildingReminderAck = StartCoroutine(AcknowledgeBuildingReminder(displayedBuildingReminder, buildingReminderIntent));
        RenderBuildingReminder();
    }

    private static BuildingReminderIntent CreateBuildingReminderIntent(OnboardingCurrentData snapshot, bool openBuilding)
    {
        return new BuildingReminderIntent
        {
            instanceId = snapshot.instanceId,
            path = "/onboarding/guides/" + Uri.EscapeDataString(snapshot.guideCode) + "/steps/NOTICE/ack",
            json = JsonUtility.ToJson(new OnboardingMutationRequest
            {
                expectedGuideVersion = snapshot.guideVersion,
                expectedStateVersion = snapshot.stateVersion
            }),
            key = Guid.NewGuid().ToString("D"),
            openBuilding = openBuilding
        };
    }

    private IEnumerator AcknowledgeBuildingReminder(OnboardingCurrentData snapshot, BuildingReminderIntent intent)
    {
        yield return null;
        int player = buildingReminderPlayer;
        string token = buildingReminderToken;
        if (!IsSessionCurrent(player, token))
        {
            buildingReminderAck = null;
            yield break;
        }
        if (ApiRequestUtility.TryCreateJsonRequest(intent.path, UnityWebRequest.kHttpVerbPOST, intent.json, true,
            out UnityWebRequest request, out _))
        {
            using (request)
            {
                ApiRequestUtility.SetIdempotencyKey(request, intent.key);
                yield return request.SendWebRequest();
                if (!IsSessionCurrent(player, token))
                {
                    buildingReminderAck = null;
                    yield break;
                }

                OnboardingCurrentEnvelope response = ParseResponse<OnboardingCurrentEnvelope>(request.downloadHandler.text);
                int code = response?.code ?? 0;
                var data = response?.data;
                bool completed = request.result == UnityWebRequest.Result.Success && code == 200 && data?.status == "COMPLETED"
                    && (string.IsNullOrEmpty(data.guideCode) || data.guideCode == snapshot.guideCode)
                    && (data.instanceId == 0 || data.instanceId == snapshot.instanceId);
                bool conflict = IsBuildingReminderConflict(request.responseCode, code);
                if (completed || conflict || ApiRequestUtility.IsUnauthorized(request))
                {
                    buildingReminders.Clear();
                    buildingReminderIntent = null;
                    buildingReminderMessage = null;
                    displayedBuildingReminder = null;
                    buildingReminderRefreshRequested = completed || conflict;
                    nextBuildingReminderQuery = 0f;
                    SetBuildingReminderVisible(false);
                    if (completed && intent.openBuilding) NavigateToBuildingReminder(snapshot.currentStep);
                }
                else buildingReminderMessage = "确认未完成，请重试。";
            }
        }
        else buildingReminderMessage = "确认未完成，请重试。";

        buildingReminderAck = null;
        if (displayedBuildingReminder != null && buildingReminderOverlay != null && buildingReminderOverlay.activeSelf)
            RenderBuildingReminder();
    }

    private static bool IsBuildingReminderConflict(long httpStatus, int code)
    {
        return httpStatus == 409 || code == 409 || code == 8002 || code == 8003 || code == 8004 || code == 8005;
    }

    private void NavigateToBuildingReminder(OnboardingStepData step)
    {
        if (step.actionKey != "OPEN_BUILDING_PANEL") return;
        string scene = SceneManager.GetActiveScene().name;
        if (scene != ReminderHomeScene && scene != SimulationSceneName) return;
        buildingReminderDestination = step.presentationParams?.buildingConfigId ?? 0;
        if (buildingReminderDestination <= 0) buildingReminderDestination = -1;
        buildingReminderNavigationUntil = Time.unscaledTime + 45f;
        if (scene == ReminderHomeScene) FindObjectOfType<HomePageUI>()?.EnterTownFromBuildingReminder();
    }

    private bool TryOpenBuildingReminderTarget()
    {
        if (openBuildingReminderTarget == null)
            openBuildingReminderTarget = Type.GetType("PlayerOnboardingGameplayBridge, Assembly-CSharp")?
                .GetMethod("OpenBuildingReminderTarget", BindingFlags.Public | BindingFlags.Static);
        if (openBuildingReminderTarget == null) return true;
        return openBuildingReminderTarget.Invoke(null, new object[] { buildingReminderDestination, buildingReminderPlayer, buildingReminderToken }) is bool opened && opened;
    }

    private static bool IsTownReminderBlocked()
    {
        return GameObject.Find("Global Production Work Time Popup") != null
            || GameObject.Find("LandInfoPanel") != null
            || GameObject.Find("Building List Panel") != null
            || GameObject.Find("NPC List Panel") != null
            || GameObject.Find("Instant Finish Popup") != null;
    }

    private void RenderBuildingReminder()
    {
        if (displayedBuildingReminder == null) return;
        EnsureBuildingReminderOverlay();
        OnboardingStepData step = displayedBuildingReminder.currentStep;
        int triggerLevel = step.presentationParams?.triggerPlayerLevel ?? 0;
        buildingReminderTitle.text = FrontendTextLocalization.NormalizePlayerMessage(step.title,
            triggerLevel > 0 ? $"{triggerLevel} 级建造提醒" : "建造提醒");
        buildingReminderContent.text = FrontendTextLocalization.NormalizePlayerMessage(step.content);
        buildingReminderStatus.text = buildingReminderMessage ?? string.Empty;
        bool retry = buildingReminderIntent != null;
        bool open = step.actionKey == "OPEN_BUILDING_PANEL";
        buildingReminderDismissLabel.text = retry ? "重试确认" : "知道了";
        buildingReminderOpenLabel.text = "去看看";
        buildingReminderDismiss.interactable = buildingReminderAck == null;
        buildingReminderOpen.gameObject.SetActive(!retry && open);
        buildingReminderOpen.interactable = buildingReminderAck == null;
        ((RectTransform)buildingReminderDismiss.transform).anchoredPosition =
            new Vector2(retry || !open ? 0f : -ReminderButtonOffset, 53f);
        SetBuildingReminderVisible(true);
    }

    private void SetBuildingReminderVisible(bool visible)
    {
        if (buildingReminderOverlay != null && buildingReminderOverlay.activeSelf != visible)
            buildingReminderOverlay.SetActive(visible);
    }

    private void EnsureBuildingReminderOverlay()
    {
        if (buildingReminderOverlay != null) return;
        GameObject canvasObject = new GameObject("BuildingReminderCanvas",
            typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        canvasObject.transform.SetParent(transform, false);
        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 32750;
        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;

        buildingReminderOverlay = new GameObject("BuildingReminderOverlay", typeof(RectTransform));
        buildingReminderOverlay.transform.SetParent(canvas.transform, false);
        SetStretch((RectTransform)buildingReminderOverlay.transform);
        var card = new GameObject("BuildingReminderCard", typeof(RectTransform), typeof(Image));
        card.transform.SetParent(buildingReminderOverlay.transform, false);
        var rectangle = (RectTransform)card.transform;
        rectangle.sizeDelta = new Vector2(720f, 380f);
        Image image = card.GetComponent<Image>();
        image.sprite = GameContent.Load<Sprite>(PlayerOnboardingPresentationFx.PaperPanelPath);
        image.color = image.sprite != null ? Color.white : new Color(.97f, .92f, .81f);
        buildingReminderTitle = CreateText("Title", rectangle, 36f, TextAlignmentOptions.Center);
        SetRect(buildingReminderTitle.rectTransform, new Vector2(46f, 290f), new Vector2(674f, 352f));
        buildingReminderTitle.fontStyle = FontStyles.Bold;
        buildingReminderContent = CreateText("Content", rectangle, 28f, TextAlignmentOptions.Center);
        SetRect(buildingReminderContent.rectTransform, new Vector2(64f, 134f), new Vector2(656f, 286f));
        buildingReminderContent.enableAutoSizing = true;
        buildingReminderContent.fontSizeMin = 18f;
        buildingReminderContent.fontSizeMax = 28f;
        buildingReminderContent.overflowMode = TextOverflowModes.Ellipsis;
        buildingReminderStatus = CreateText("Status", rectangle, 22f, TextAlignmentOptions.Center);
        SetRect(buildingReminderStatus.rectTransform, new Vector2(46f, 91f), new Vector2(674f, 128f));
        buildingReminderDismiss = CreateButton("Dismiss", rectangle, "知道了", new Vector2(-ReminderButtonOffset, 53f), out buildingReminderDismissLabel);
        buildingReminderOpen = CreateButton("OpenBuilding", rectangle, "去看看", new Vector2(ReminderButtonOffset, 53f), out buildingReminderOpenLabel);
        ((RectTransform)buildingReminderDismiss.transform).sizeDelta = ReminderButtonSize;
        ((RectTransform)buildingReminderOpen.transform).sizeDelta = ReminderButtonSize;
        LoginCanvasStyle.ApplyDialogButton(buildingReminderDismiss, false);
        LoginCanvasStyle.ApplyDialogButton(buildingReminderOpen, true);
        buildingReminderDismiss.onClick.AddListener(() => ConfirmBuildingReminder(false));
        buildingReminderOpen.onClick.AddListener(() => ConfirmBuildingReminder(true));
    }
}
