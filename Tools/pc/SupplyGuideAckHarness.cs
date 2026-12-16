using System;
using System.Collections;
using System.Collections.Generic;
using System.Web.Script.Serialization;

public static class GameSession
{
    public static bool IsAuthenticated = true;
    public static int PlayerId = 900001;
    public static string Token = "offline-fixture";
}
public static class JsonUtility
{
    public static string ToJson(object value) => new JavaScriptSerializer().Serialize(value);
    public static T FromJson<T>(string value) => new JavaScriptSerializer().Deserialize<T>(value);
}
public static class PlayerPrefs
{
    public static readonly Dictionary<string, string> values = new Dictionary<string, string>();
    public static void SetString(string key, string value) { values[key] = value; }
    public static string GetString(string key, string fallback = "") => values.ContainsKey(key) ? values[key] : fallback;
    public static bool HasKey(string key) => values.ContainsKey(key);
    public static void DeleteKey(string key) { values.Remove(key); }
    public static void Save() { }
}
public static class UnityWebRequest { public static string EscapeURL(string value) => Uri.EscapeDataString(value); }
public static class Mathf { public static int Clamp(int value, int min, int max) => Math.Max(min, Math.Min(value, max)); }
public static class Debug { public static void LogWarning(string message, object context) { } }
public sealed class PlayerOnboardingManager
{
    private static PlayerOnboardingManager instance;
    private OnboardingCurrentData currentSnapshot;
    private string confirmedSupplyStep, completedBusinessStep;
    private int snapshotPlayerId = 900001;
    private string snapshotToken = "offline-fixture";
    private bool mutationRunning, hasPendingMutation, pendingRetryBlocked, pendingMutationIsSkip, legacyMainRoute, retryPendingOnClick;
    private int pendingRetryAttempts;
    private string pendingMutationGuideCode, pendingMutationStepCode, pendingMutationKey, pendingMutationPath, pendingMutationJson;
    private OnboardingMutationRequest pendingMutationRequest;
    private int writesScheduled, refreshes, polls;
    private bool hidden;
    private static readonly string[] GuideCodes = { "MAIN_FLOW", "SUPPLY_FLOW" };
    private static PlayerOnboardingManager EnsureInstance() => instance;
    private void HideOverlay(bool animate) { hidden = true; }
    private void RefreshCurrent() { refreshes++; }
    private void EnsureBusinessPollingState() { polls++; }
    private void StartCoroutine(IEnumerator routine) { writesScheduled++; }
    private IEnumerator MutateRoutine(bool skip) { yield break; }
    private static bool IsSupportedSnapshot(OnboardingCurrentData snapshot) => snapshot.contractVersion == 2;
    private static bool IsSupportedStep(OnboardingStepData step) => step != null;
    private static T ParseResponse<T>(string json) => JsonUtility.FromJson<T>(json);

/* SUPPLY_GUIDE_METHODS */
/* SUPPLY_GUIDE_MODELS */

    private static int checks;
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
        checks++;
        Console.WriteLine("PASS " + message);
    }
    public static void ResetFixture()
    {
        PlayerPrefs.values.Clear();
        GameSession.IsAuthenticated = true;
        instance = new PlayerOnboardingManager();
        instance.currentSnapshot = JsonUtility.FromJson<OnboardingCurrentData>(/* LIVE_FIXTURE */);
    }
    public static void VerifyNoAck(string reason)
    {
        Check(instance.writesScheduled == 0 && !instance.hasPendingMutation, reason);
    }
    public static void VerifyConfirmedSuccess(int consumes)
    {
        PlayerOnboardingManager manager = instance;
        Check(consumes == 1 && manager.writesScheduled == 1 && manager.hasPendingMutation && manager.hidden,
            "Confirmed consumption closes panel and schedules exactly one actual CLIENT_ACK intent");
        Check(manager.pendingMutationPath == "/onboarding/guides/MAIN_FLOW/steps/LEARN_FOOD_SUPPLY/ack" && !manager.pendingMutationIsSkip,
            "Real server step uses versioned ACK endpoint, not skip or another consumption");
        OnboardingMutationRequest body = JsonUtility.FromJson<OnboardingMutationRequest>(manager.pendingMutationJson);
        Check(body.expectedGuideVersion == 8 && body.expectedStateVersion == 11, "ACK carries actual server guide and state versions");
        Check(Guid.TryParseExact(manager.pendingMutationKey, "D", out _), "ACK has its own idempotency key");
        string originalKey = manager.pendingMutationKey, originalJson = manager.pendingMutationJson, originalPath = manager.pendingMutationPath;
        NotifyActionSucceeded("OPEN_SUPPLY");
        Check(manager.writesScheduled == 1 && manager.pendingMutationKey == originalKey,
            "Repeated success notification cannot send a second ACK");
        string stored = PlayerPrefs.GetString(PendingStorageKey(GameSession.PlayerId, "MAIN_FLOW"));
        Check(!string.IsNullOrEmpty(stored), "ACK intent persists before asynchronous transport");
        manager.pendingRetryAttempts = 1;
        manager.BeginMutation(false);
        Check(manager.writesScheduled == 2 && manager.pendingMutationKey == originalKey && manager.pendingMutationJson == originalJson
            && manager.pendingMutationPath == originalPath, "Network retry reuses the same key, versions and route");
        instance = new PlayerOnboardingManager { currentSnapshot = manager.currentSnapshot };
        instance.RestorePendingIntent(stored, "MAIN_FLOW");
        Check(instance.IsSupplyAcknowledgementPending() && instance.pendingMutationKey == originalKey
            && instance.pendingMutationJson == originalJson, "Restart restores pending ACK without asking for food again");
        instance.BeginMutation(false);
        Check(instance.writesScheduled == 1 && instance.pendingMutationKey == originalKey, "Restored ACK retries original intent");
        SetBusinessFixture(); NotifyActionSucceeded("OPEN_SUPPLY");
        Check(instance.writesScheduled == 0 && instance.completedBusinessStep != null && instance.polls == 1 && instance.refreshes == 1,
            "Separate BUSINESS_EVENT tutorial still refreshes authoritative progress without ACK");
        ResetFixture(); GameSession.IsAuthenticated = false; NotifyActionSucceeded("OPEN_SUPPLY");
        VerifyNoAck("Logged-out success cannot acknowledge");
        ResetFixture(); instance.snapshotToken = "previous-login"; NotifyActionSucceeded("OPEN_SUPPLY");
        VerifyNoAck("Previous session snapshot cannot acknowledge for the current player");
    }
    private static void SetBusinessFixture()
    {
        ResetFixture(); instance.currentSnapshot.guideCode = "SUPPLY_FLOW";
        instance.currentSnapshot.currentStep.stepCode = "SUPPLY_ONCE";
        instance.currentSnapshot.currentStep.completionType = "BUSINESS_EVENT";
    }
    public static int CheckCount => checks;
}
