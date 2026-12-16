using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using TMPro;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;

public sealed partial class PlayerOnboardingManager
{
    [Serializable] private sealed class PageIndexEnvelope { public int code; public PageIndexEntry[] data; }
    [Serializable] private sealed class PageIndexEntry
    {
        public string guideCode;
        public string sceneCode;
        public string[] sceneCodes;
        public string uiTargetKey;
    }

    private readonly List<PageIndexEntry> pageGuideIndex = new List<PageIndexEntry>();
    private readonly Dictionary<string, string> deferredGuides = new Dictionary<string, string>(StringComparer.Ordinal);
    private readonly Dictionary<string, int> pageQueryTargets = new Dictionary<string, int>(StringComparer.Ordinal);
    private readonly Dictionary<string, float> pageQueryTimes = new Dictionary<string, float>(StringComparer.Ordinal);
    private readonly List<string> commonGuideOrder = new List<string>(PlayerOnboardingCatalog.CommonGuides);
    private bool commonGuidesLoaded;
    private bool pageIndexRunning;
    private bool pageIndexReady;
    private float nextPageIndexTime;
    private float nextPageTick;
    private MethodInfo pageGameplayTarget;
    private MethodInfo dismissGameplayPreview;
    private Button exitGuideButton;
    private Button resumeGuideButton;
    private TMP_Text exitGuideLabel;
    private TMP_Text resumeGuideLabel;
    private string skipConfirmationIdentity;
    private Coroutine businessRefreshRoutine;

    public static void ObserveBusinessResponse(string path, string method, int code, string token)
    {
        if (!GameSession.IsAuthenticated || token != GameSession.Token) return;
        if (code == 2014)
        {
            PlayerOnboardingManager guide = EnsureInstance();
            guide.HideOverlay(false);
            HomePageUI home = FindObjectOfType<HomePageUI>();
            if (home != null) home.RequireStarterSelectionRefresh();
            else if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().name != "HomeScene" && GameContent.CanLoadScene("HomeScene"))
                GameContent.LoadSceneAsync("HomeScene");
            return;
        }
        if (code != 200 || !PlayerOnboardingCatalog.IsProgressWrite(path, method)) return;
        PlayerOnboardingManager manager = EnsureInstance();
        if (manager.businessRefreshRoutine == null) manager.businessRefreshRoutine = manager.StartCoroutine(manager.RefreshAfterBusinessResponse());
    }

    private IEnumerator RefreshAfterBusinessResponse()
    {
        yield return new WaitForSecondsRealtime(.2f);
        businessRefreshRoutine = null;
        RefreshCurrent();
    }

    private static bool CanSkipSnapshot(OnboardingCurrentData snapshot)
        => snapshot != null && snapshot.available && snapshot.allowSkip
            && (snapshot.status == "IN_PROGRESS" || snapshot.status == "PAUSED");

    private static string SkipIdentity(OnboardingCurrentData snapshot)
        => snapshot == null ? null : snapshot.guideCode + "/" + snapshot.instanceId + "/" + snapshot.guideVersion + "/" + snapshot.stateVersion;

    private void ShowSkipConfirmation()
    {
        ShowMessage("跳过这条教程？", "永久跳过后，这条教程不会再次提示。若只是暂时不想操作，请返回教学并选择「退出引导」。", true, true, false);
        presentationUnsupported = true;
        acknowledgeButtonText.text = "返回教学";
        skipButtonText.text = "永久跳过";
    }

    private static void NormalizeCommonTargetAction(OnboardingCurrentData snapshot)
    {
        OnboardingStepData step = snapshot?.currentStep;
        if (step == null || PlayerOnboardingCatalog.IsPage(snapshot.guideCode) || step.stepCode == "FINISH"
            || !string.IsNullOrEmpty(step.actionKey) && step.actionKey != "CONFIRM") return;
        switch (step.uiTargetKey)
        {
            case "NPC_SYNTHESIS": case "NPC_BREAKTHROUGH": step.actionKey = "OPEN_NPC_UPGRADE"; break;
            case "EQUIPMENT_UPGRADE": case "EQUIPMENT_BREAKTHROUGH": step.actionKey = "OPEN_EQUIPMENT"; break;
            case "LAND_PURIFICATION": case "LAND_EXPANSION": step.actionKey = "OPEN_EXPANSION"; break;
        }
    }

    private void EnsurePageIndex()
    {
        if (pageIndexRunning || !GameSession.IsAuthenticated || Time.unscaledTime < nextPageIndexTime) return;
        StartCoroutine(ReadPageIndex());
    }

    private IEnumerator ReadPageIndex()
    {
        pageIndexRunning = true;
        int playerId = GameSession.PlayerId;
        string token = GameSession.Token;
        try
        {
            if (!ApiRequestUtility.TryCreateGet("/onboarding/page-guides", true, out UnityWebRequest request, out _)) yield break;
            using (request)
            {
                yield return request.SendWebRequest();
                if (!IsSessionCurrent(playerId, token)) yield break;
                if (ApiRequestUtility.IsUnauthorized(request)) { HandleUnauthorized(); yield break; }
                if (request.responseCode == 404) { nextPageIndexTime = Time.unscaledTime + 300f; yield break; }
                var response = ParseResponse<PageIndexEnvelope>(request.downloadHandler.text);
                if (request.result != UnityWebRequest.Result.Success || response?.code != 200 || response.data == null)
                {
                    nextPageIndexTime = Time.unscaledTime + GetRetryDelay(request, 30f);
                    yield break;
                }
                pageGuideIndex.Clear();
                var seen = new HashSet<string>(StringComparer.Ordinal);
                foreach (PageIndexEntry entry in response.data)
                    if (entry != null && PlayerOnboardingCatalog.IsPage(entry.guideCode) && seen.Add(entry.guideCode)
                        && (string.IsNullOrEmpty(entry.uiTargetKey) || PlayerOnboardingCatalog.PageTargets.Contains(entry.uiTargetKey)))
                        pageGuideIndex.Add(entry);
                pageGuideIndex.Sort((left, right) => PlayerOnboardingCatalog.IsPractice(right.guideCode)
                    .CompareTo(PlayerOnboardingCatalog.IsPractice(left.guideCode)));
                pageIndexReady = true;
                nextPageIndexTime = Time.unscaledTime + 300f;
            }
        }
        finally { pageIndexRunning = false; }
    }

    private void InvalidatePageQueries()
    {
        pageQueryTargets.Clear();
        nextPageTick = 0f;
    }

    private void TickPageGuides()
    {
        if (!GameSession.IsAuthenticated || Time.unscaledTime < nextPageTick) return;
        nextPageTick = Time.unscaledTime + .5f;
        EnsurePageIndex();
        UpdateResumeControl();
        UpdateExitControl();
        if (currentSnapshot != null && PlayerOnboardingCatalog.IsPage(currentSnapshot.guideCode)
            && !CanPresentPage(currentSnapshot))
        {
            HideOverlay(false);
            SelectActiveSnapshot();
        }
        if (!CanOfferPageGuides() || queryRunning || mutationRunning) return;
        foreach (PageIndexEntry entry in pageGuideIndex)
        {
            if (guideSnapshots.TryGetValue(entry.guideCode, out OnboardingCurrentData known)
                && (IsTerminalStatus(known.status) || IsDeferred(known))) continue;
            OnboardingStepData step = known?.currentStep ?? new OnboardingStepData
            {
                sceneCode = entry.sceneCode,
                uiTargetKey = entry.uiTargetKey,
                presentationParams = new OnboardingPresentationParamsData { sceneCodes = entry.sceneCodes }
            };
            RectTransform target = ResolvePageTarget(step);
            if (target == null) { pageQueryTargets.Remove(entry.guideCode); continue; }
            int targetId = target.GetInstanceID();
            if (pageQueryTargets.TryGetValue(entry.guideCode, out int previous) && previous == targetId
                && pageQueryTimes.TryGetValue(entry.guideCode, out float retryAt) && Time.unscaledTime < retryAt) continue;
            pageQueryTargets[entry.guideCode] = targetId;
            pageQueryTimes[entry.guideCode] = Time.unscaledTime + 15f;
            RefreshGuide(entry.guideCode);
            break;
        }
    }

    private bool CanOfferPageGuides()
    {
        HomePageUI home = FindObjectOfType<HomePageUI>();
        if (home != null && home.RequiresStarterSelection) return false;
        if (!commonGuidesLoaded) return false;
        return !guideSnapshots.TryGetValue("MAIN_FLOW", out OnboardingCurrentData main)
            || main.instanceId == 0 && !main.available && string.IsNullOrEmpty(main.unavailableReason)
            || IsTerminalStatus(main.status);
    }

    private OnboardingCurrentData SelectPageSnapshot()
    {
        if (!CanOfferPageGuides()) return null;
        foreach (bool practice in new[] { true, false })
            foreach (PageIndexEntry entry in pageGuideIndex)
                if (guideSnapshots.TryGetValue(entry.guideCode, out OnboardingCurrentData candidate)
                    && !IsDeferred(candidate) && (PlayerOnboardingCatalog.IsPractice(entry.guideCode)
                        || candidate.currentStep?.completionType == "BUSINESS_EVENT") == practice
                    && CanPresentPage(candidate)) return candidate;
        return null;
    }

    private bool CanPresentPage(OnboardingCurrentData snapshot)
    {
        if (!CanDisplayStep(snapshot) || !IsSupportedSnapshot(snapshot) || !IsSupportedStep(snapshot.currentStep)
            || !CanOfferPageGuides() || IsGameplaySuspended(snapshot.currentStep)) return false;
        OnboardingStepData step = snapshot.currentStep;
        if (ResolvePageTarget(step) != null) return true;
        if (step.stepCode != "FINISH" || step.completionType != "CLIENT_ACK") return false;
        return IsPageSceneOpen(step);
    }

    private bool IsPageSceneOpen(OnboardingStepData step)
    {
        return ResolvePageTarget(new OnboardingStepData { sceneCode = step.sceneCode,
            presentationParams = step.presentationParams, uiTargetKey = string.Empty }) != null;
    }

    private RectTransform ResolvePageTarget(OnboardingStepData step)
    {
        if (step == null) return null;
        string[] scenes = step.presentationParams?.sceneCodes;
        if (scenes == null || scenes.Length == 0) scenes = new[] { step.sceneCode };
        HomePageUI home = FindObjectOfType<HomePageUI>();
        if (pageGameplayTarget == null)
        {
            Type bridge = Type.GetType("PlayerOnboardingGameplayBridge, Assembly-CSharp");
            pageGameplayTarget = bridge?.GetMethod("ResolvePageTarget", BindingFlags.Public | BindingFlags.Static);
            dismissGameplayPreview = bridge?.GetMethod("DismissGuidePreview", BindingFlags.Public | BindingFlags.Static);
        }
        foreach (string scene in scenes)
        {
            RectTransform target = home != null ? home.ResolveOnboardingPageTarget(scene, step.uiTargetKey, JsonUtility.ToJson(step)) : null;
            if (target == null && pageGameplayTarget != null)
            {
                try { target = pageGameplayTarget.Invoke(null, new object[] { scene, step.uiTargetKey,
                    JsonUtility.ToJson(step), GameSession.PlayerId, GameSession.Token }) as RectTransform; }
                catch (Exception exception) { Debug.LogWarning("页面引导目标暂不可用：" + exception.GetBaseException().Message, this); }
            }
            if (target != null && target.gameObject.activeInHierarchy) return target;
        }
        return null;
    }

    private bool IsDeferred(OnboardingCurrentData snapshot)
        => snapshot != null && deferredGuides.ContainsKey(snapshot.guideCode) && !IsTerminalStatus(snapshot.status);

    private void DeferGuide(OnboardingCurrentData snapshot)
    {
        deferredGuides[snapshot.guideCode] = BusinessStepIdentity(snapshot);
        FindObjectOfType<HomePageUI>()?.CloseOnboardingPreview(snapshot.currentStep?.uiTargetKey);
        try { dismissGameplayPreview?.Invoke(null, new object[] { snapshot.currentStep?.uiTargetKey }); } catch (Exception) { }
    }

    private void UpdateExitControl()
    {
        if (panelRect == null || stateText == null) return;
        if (exitGuideButton == null)
        {
            exitGuideButton = CreateButton("ExitGuideButton", panelRect, "退出引导", Vector2.zero, out exitGuideLabel);
            exitGuideButton.onClick.AddListener(SnoozeCurrentStep);
            exitGuideButton.GetComponent<Image>().color = Color.clear;
            exitGuideLabel.color = new Color32(110, 65, 28, 255);
            exitGuideLabel.fontSize = 20f;
            exitGuideLabel.margin = Vector4.zero;
        }
        bool visible = !messageMode && CanDisplayStep(currentSnapshot)
            && currentSnapshot.currentStep.actionKey != "OPEN_GENDER_SELECTION";
        exitGuideButton.gameObject.SetActive(visible);
        stateText.enabled = !visible;
        if (!visible) return;
        RectTransform target = exitGuideButton.transform as RectTransform;
        RectTransform source = stateText.rectTransform;
        target.anchorMin = source.anchorMin; target.anchorMax = source.anchorMax; target.pivot = source.pivot;
        target.anchoredPosition = source.anchoredPosition;
        target.sizeDelta = source.sizeDelta;
        exitGuideButton.interactable = !mutationRunning;
    }

    private void UpdateResumeControl()
    {
        if (deferredGuides.Count == 0 || panelRect == null || overlayObject == null)
        {
            if (resumeGuideButton != null) resumeGuideButton.gameObject.SetActive(false);
            return;
        }
        if (resumeGuideButton == null)
        {
            resumeGuideButton = CreateButton("ResumeGuideButton", overlayObject.transform.parent,
                "继续引导", Vector2.zero, out resumeGuideLabel);
            resumeGuideButton.onClick.AddListener(ResumeCurrentStep);
            RectTransform rect = resumeGuideButton.transform as RectTransform;
            rect.anchorMin = rect.anchorMax = new Vector2(1f, .5f);
            rect.pivot = new Vector2(1f, .5f);
            rect.anchoredPosition = new Vector2(-24f, 0f);
            rect.sizeDelta = new Vector2(180f, 52f);
            resumeGuideLabel.fontSize = 20f;
        }
        bool hasDeferred = false;
        foreach (string guide in deferredGuides.Keys)
            if (guideSnapshots.TryGetValue(guide, out OnboardingCurrentData snapshot) && IsDeferred(snapshot)) hasDeferred = true;
        resumeGuideButton.gameObject.SetActive(hasDeferred && !overlayObject.activeInHierarchy && !IsBattlePresentationActive());
    }

    private void ClearPageGuides()
    {
        pageGuideIndex.Clear();
        deferredGuides.Clear();
        pageQueryTargets.Clear();
        pageQueryTimes.Clear();
        commonGuideOrder.Clear();
        commonGuideOrder.AddRange(PlayerOnboardingCatalog.CommonGuides);
        commonGuidesLoaded = false;
        businessRefreshRoutine = null;
        pageIndexReady = pageIndexRunning = false;
        nextPageIndexTime = nextPageTick = 0f;
        skipConfirmationIdentity = null;
        if (resumeGuideButton != null) resumeGuideButton.gameObject.SetActive(false);
    }
}
