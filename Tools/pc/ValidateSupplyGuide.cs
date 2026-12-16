using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using TMPro;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public static class ValidateSupplyGuide
{
    private const BindingFlags Members = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    private static int checks;
    [Serializable] private sealed class Profile { public string outputDirectory; }
    [Serializable] private sealed class Report { public bool passed; public int checks; public bool liveAccountActions; public string error; }
    private const string Fixture = "{\"available\":true,\"contractVersion\":2,\"minimumClientVersionCode\":1,\"guideCode\":\"MAIN_FLOW\",\"guideVersion\":8,\"instanceId\":11,\"stateVersion\":11,\"status\":\"IN_PROGRESS\",\"allowSkip\":true,\"currentStep\":{\"stepCode\":\"LEARN_FOOD_SUPPLY\",\"sequence\":11,\"sceneCode\":\"HOME\",\"presentationType\":\"SPOTLIGHT\",\"uiTargetKey\":\"PRODUCTION_SUPPLY\",\"inputMode\":\"ALLOW_ALL\",\"actionKey\":\"OPEN_SUPPLY\",\"completionType\":\"CLIENT_ACK\"}}";
    public static void Run()
    {
        string output = Path.Combine(Path.GetDirectoryName(JsonUtility.FromJson<Profile>(File.ReadAllText("ProjectSettings/WindowsRelease.json")).outputDirectory), "Checks");
        var strings = new Dictionary<string, string>(); var ints = new Dictionary<string, int?>();
        foreach (string key in new[] { "AuthToken", "SessionMode", "TokenExpiresAtUtc", "weijun.onboarding.actionKey", "weijun.onboarding.targetKey", "weijun.onboarding.sceneCode", "weijun.onboarding.stepCode" })
            strings[key] = PlayerPrefs.HasKey(key) ? PlayerPrefs.GetString(key) : null;
        foreach (string key in new[] { "LoginState", "PlayerId", "weijun.onboarding.inputLocked", "weijun.onboarding.targetOnly" })
            ints[key] = PlayerPrefs.HasKey(key) ? PlayerPrefs.GetInt(key) : (int?)null;
        Exception error = null;
        try { Verify(); }
        catch (Exception caught) { error = caught; }
        finally
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            foreach (var pair in strings) { if (pair.Value == null) PlayerPrefs.DeleteKey(pair.Key); else PlayerPrefs.SetString(pair.Key, pair.Value); }
            foreach (var pair in ints) { if (!pair.Value.HasValue) PlayerPrefs.DeleteKey(pair.Key); else PlayerPrefs.SetInt(pair.Key, pair.Value.Value); }
            PlayerPrefs.Save();
            Directory.CreateDirectory(output);
            File.WriteAllText(Path.Combine(output, "supply-guide-check.json"), JsonUtility.ToJson(new Report { passed = error == null, checks = checks, error = error?.ToString() ?? "" }, true));
        }
        if (error != null) throw error;
        Debug.Log("[SupplyGuide] PASS " + checks + " checks; no live account actions.");
    }
    private static void Verify()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        Directory.CreateDirectory("Assets/Editor/OnboardingValidationScenes");
        EditorSceneManager.SaveScene(SceneManager.GetActiveScene(), "Assets/Editor/OnboardingValidationScenes/Simulation management mode.unity");
        PlayerPrefs.SetInt("PlayerId", 900001); PlayerPrefs.SetInt("LoginState", 1);
        PlayerPrefs.SetString("AuthToken", "offline-fixture"); PlayerPrefs.SetString("SessionMode", "account");
        PlayerPrefs.SetString("TokenExpiresAtUtc", (DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 3600).ToString());
        Type type = Type.GetType("PlayerOnboardingManager, WeijunGameProject", true);
        GameObject owner = new GameObject("Offline supply guide"); owner.SetActive(false);
        Component manager = owner.AddComponent(type);
        Invoke(manager, "EnsureOverlay"); ((Behaviour)manager).enabled = false; owner.SetActive(true);
        Set(manager, "snapshotPlayerId", 900001); Set(manager, "snapshotToken", "offline-fixture");
        object snapshot = JsonUtility.FromJson(Fixture, type.GetNestedType("OnboardingCurrentData", BindingFlags.NonPublic));
        object step = Get<object>(snapshot, "currentStep"); Set(manager, "currentSnapshot", snapshot);
        Check(!(bool)Invoke(manager, "IsStepReady", step), "Closed supply is not automatically acknowledged.");
        Check(!(bool)Invoke(manager, "RecordSupplyAcknowledgement", "OPEN_PRODUCTION"), "Unrelated success cannot acknowledge supply.");
        Check((bool)Invoke(manager, "RecordSupplyAcknowledgement", "OPEN_SUPPLY"), "Real MAIN_FLOW CLIENT_ACK accepts successful supply.");
        Check((bool)Invoke(manager, "IsStepReady", step), "Consumption success stays ready after popup closes.");
        Check(!(bool)Invoke(manager, "RecordSupplyAcknowledgement", "OPEN_SUPPLY"), "Duplicate success cannot create a second acknowledgement.");
        Set(snapshot, "stateVersion", 12L);
        Check((bool)Invoke(manager, "IsStepReady", step), "Same step's newer read does not lose confirmed success.");
        Set(snapshot, "instanceId", 12L);
        Check(!(bool)Invoke(manager, "IsStepReady", step), "New tutorial instance cannot inherit prior success.");
        Set(snapshot, "instanceId", 11L); Set(manager, "confirmedSupplyStep", null);
        Set(manager, "snapshotToken", "old-session");
        Check(!(bool)Invoke(manager, "RecordSupplyAcknowledgement", "OPEN_SUPPLY"), "Previous login snapshot cannot be acknowledged for current login.");
        Set(manager, "snapshotToken", "offline-fixture");
        foreach (string field in new[] { "mutationRunning", "hasPendingMutation", "pendingRetryBlocked" })
        {
            Set(manager, field, true);
            Check(!(bool)Invoke(manager, "RecordSupplyAcknowledgement", "OPEN_SUPPLY"), "Existing intent is protected: " + field);
            Set(manager, field, false);
        }
        Set(step, "stepCode", "INTRO");
        Check(!(bool)Invoke(manager, "RecordSupplyAcknowledgement", "OPEN_SUPPLY"), "Supply intro cannot be auto-skipped by consumption.");
        Set(step, "stepCode", "LEARN_FOOD_SUPPLY"); Set(step, "completionType", "BUSINESS_EVENT");
        Check(!(bool)Invoke(manager, "RecordSupplyAcknowledgement", "OPEN_SUPPLY") && (bool)Invoke(manager, "RecordBusinessSuccess", "OPEN_SUPPLY"), "Business-event tutorial still requires authoritative business progress.");
        Set(manager, "completedBusinessStep", null); Set(step, "completionType", "CLIENT_ACK");
        string content = (string)type.GetMethod("StepContent", Members).Invoke(null, new[] { step });
        Check(content.Contains("无需消耗食物") && !content.Contains("继续"), "Main supply overview stays non-spending without redundant Continue prose.");

        var service = new GameObject("Offline HOME state").AddComponent<BackendGameService>(); service.enabled = false;
        Property(service, "Instance", service); Property(service, "PlayerId", 900001); Property(service, "Token", "offline-fixture");
        Property(service, "CurrentSceneId", 1); Property(service, "LandScenes", new[] { new LandSceneResponse { sceneId = 1, sceneKey = "HOME" } });
        var bridge = new GameObject("Supply Bridge").AddComponent<PlayerOnboardingGameplayBridge>();
        Set(bridge, "_instance", bridge); Set(bridge, "_playerId", 900001); Set(bridge, "_token", "offline-fixture");
        object bridgeStep = JsonUtility.FromJson(JsonUtility.ToJson(step), typeof(PlayerOnboardingGameplayBridge).GetNestedType("Step", BindingFlags.NonPublic));
        var panel = new GameObject("Supply Panel").AddComponent<ProductionWorkTimePanel>();
        var popup = new GameObject("Supply Popup", typeof(RectTransform));
        var button = new GameObject("Open", typeof(RectTransform), typeof(Button)).GetComponent<Button>();
        var info = new GameObject("Work state", typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
        info.transform.SetParent(popup.transform, false);
        Set(panel, "popupObject", popup); Set(panel, "popupRect", (RectTransform)popup.transform);
        Set(panel, "openButton", button); Set(panel, "manualTab", button); Set(panel, "stateText", info);
        popup.SetActive(false);
        Check((RectTransform)Invoke(bridge, "Resolve", bridgeStep) == button.transform, "Closed overview points to existing open button.");
        Check(!PlayerOnboardingGameplayBridge.IsStepReady("LEARN_FOOD_SUPPLY", 900001, "offline-fixture"), "Closed overview cannot continue.");
        popup.SetActive(true);
        Check((RectTransform)Invoke(bridge, "Resolve", bridgeStep) == info.rectTransform && !panel.IsOnboardingOverviewReady, "Empty state keeps its in-panel anchor while waiting for loaded data.");
        Set(panel, "workState", new ProductionWorkStateResponse()); Set(panel, "stateRequestRunning", true);
        Check(!panel.IsOnboardingOverviewReady, "In-flight state request is not ready.");
        Set(panel, "stateRequestRunning", false);
        Check((RectTransform)Invoke(bridge, "Resolve", bridgeStep) == info.rectTransform, "Overview highlights actual work info, not consume button.");
        Check(PlayerOnboardingGameplayBridge.IsStepReady("LEARN_FOOD_SUPPLY", 900001, "offline-fixture"), "Loaded overview can continue even with zero food.");
        Check((bool)Invoke(manager, "IsStepReady", step), "Manager delegates Continue readiness to loaded supply overview.");
        Check(!PlayerOnboardingGameplayBridge.IsStepReady("LEARN_FOOD_SUPPLY", 900001, "wrong-session"), "Different session cannot enable Continue.");
        Set(panel, "continuousMode", true);
        Check(!panel.IsOnboardingOverviewReady && (RectTransform)Invoke(bridge, "Resolve", bridgeStep) == button.transform, "Continuous tab first points to manual overview.");
        Set(panel, "continuousMode", false); Set(panel, "workTimeRequestRunning", true);
        Check(!panel.IsOnboardingOverviewReady, "Pending consumption prevents competing Continue.");
        Set(panel, "workTimeRequestRunning", false); popup.SetActive(false);
        Check(!(bool)Invoke(manager, "IsStepReady", step), "Merely closing the panel cannot acknowledge.");

        Set(manager, "hasPendingMutation", true); Set(manager, "pendingMutationGuideCode", "MAIN_FLOW");
        Set(manager, "pendingMutationStepCode", "LEARN_FOOD_SUPPLY");
        GameObject overlay = Get<GameObject>(manager, "overlayObject"); overlay.SetActive(true);
        Invoke(manager, "RenderSnapshot");
        Check(!overlay.activeSelf, "Late old snapshot cannot send player back to supply during ACK.");
        Invoke(manager, "ShowPendingRecovery");
        Check(overlay.activeSelf && Get<Button>(manager, "acknowledgeButton").interactable && Get<bool>(manager, "retryPendingOnClick"), "Uncertain ACK still exposes operable retry recovery.");
        Invoke(manager, "RenderSnapshot");
        Check(overlay.activeSelf, "Pending suppression does not hide retry message.");
        Set(manager, "confirmedSupplyStep", "MAIN_FLOW/11/8/LEARN_FOOD_SUPPLY"); Invoke(manager, "ClearSnapshot");
        Check(Get<string>(manager, "confirmedSupplyStep") == null && !Get<bool>(manager, "hasPendingMutation"), "Session reset clears local confirmation and pending state.");
        VerifySnapshotOrder(manager, type);
        GameObject battleOwner = new GameObject("Offline battle suspension"); battleOwner.SetActive(false);
        var battle = battleOwner.AddComponent<IdleAdventureModeController>(); battle.enabled = false;
        battleOwner.SetActive(true); Set(battle, "battleStarted", true);
        foreach (string action in new[] { "OPEN_FORMATION", "OPEN_ADVENTURE", "OPEN_NPC_SETTLEMENT", "OPEN_SUPPLY", "OPEN_EXPANSION" })
            Check(PlayerOnboardingGameplayBridge.IsPresentationSuspended("{\"actionKey\":\"" + action + "\"}", 900001, "offline-fixture"),
                "Active battle suppresses every late or next guide: " + action);
        Set(battle, "battleStarted", false);
        Check(!PlayerOnboardingGameplayBridge.IsPresentationSuspended("{\"actionKey\":\"OPEN_NPC_SETTLEMENT\"}", 900001, "offline-fixture"),
            "Ending battle restores resident navigation readiness");
        UnityEngine.Object.DestroyImmediate(battleOwner);
        Property(service, "Instance", null);
    }

    private static void VerifySnapshotOrder(Component manager, Type type)
    {
        Type snapshotType = type.GetNestedType("OnboardingCurrentData", BindingFlags.NonPublic);
        object previous = JsonUtility.FromJson(Fixture, snapshotType);
        Check((bool)Invoke(manager, "StoreSnapshot", previous, null), "Initial server step is accepted.");
        string identity = (string)Invoke(manager, "StepIdentity", previous);
        object advanced = JsonUtility.FromJson(Fixture, snapshotType);
        Set(advanced, "stateVersion", 12L);
        Check(identity == (string)Invoke(manager, "StepIdentity", advanced), "State-only refresh does not replay the tutorial popup animation.");
        Set(Get<object>(advanced, "currentStep"), "sequence", 12);
        Set(Get<object>(advanced, "currentStep"), "stepCode", "NEXT_STEP");
        Check((bool)Invoke(manager, "StoreSnapshot", advanced, null), "Server-confirmed next step is accepted.");
        for (int repeat = 0; repeat < 5; repeat++)
        {
            object delayed = JsonUtility.FromJson(Fixture, snapshotType);
            Set(delayed, "stateVersion", 13L + repeat);
            Check(!(bool)Invoke(manager, "StoreSnapshot", delayed, null), "Older completed step cannot reappear from delayed reads: " + repeat);
        }
        Invoke(manager, "ClearSnapshot");
        Check(!(bool)Invoke(manager, "StoreSnapshot", previous, null), "Same-session access refresh retains confirmed progression.");
        var restored = Get<System.Collections.IDictionary>(manager, "guideSnapshots");
        Check(ReferenceEquals(restored["MAIN_FLOW"], advanced), "Rejected old read restores the last authoritative step.");
        object terminal = JsonUtility.FromJson(JsonUtility.ToJson(advanced), snapshotType);
        Set(terminal, "status", "COMPLETED");
        Check(!(bool)Invoke(manager, "CanAcceptSnapshot", terminal, advanced), "Completed guide cannot regress to an in-progress response.");
        object nextInstance = JsonUtility.FromJson(Fixture, snapshotType);
        Set(nextInstance, "instanceId", 12L); Set(nextInstance, "stateVersion", 1L);
        Check(!(bool)Invoke(manager, "CanAcceptSnapshot", terminal, nextInstance), "V198 frozen player progress cannot be rebound to a new instance during the same session.");
        Check(identity != (string)Invoke(manager, "StepIdentity", nextInstance), "New instance has a distinct popup identity.");
        Check(!(bool)Invoke(manager, "CanAcceptSnapshot", nextInstance, previous), "Old instance cannot replace the current instance.");
        Set(previous, "guideVersion", 9L);
        Check(!(bool)Invoke(manager, "CanAcceptSnapshot", terminal, previous), "A newly published guide version cannot overwrite this player's frozen version.");
        Set(manager, "snapshotToken", "different-session"); Invoke(manager, "ClearSnapshot");
        Check(Get<System.Collections.IDictionary>(manager, "acceptedSnapshots").Count == 0, "Account or session change clears accepted history.");
        Set(manager, "snapshotToken", "offline-fixture");
    }
    private static void Check(bool condition, string message) { if (!condition) throw new Exception(message); checks++; }
    private static object Invoke(object owner, string name, params object[] args) => owner.GetType().GetMethod(name, Members).Invoke(owner, args);
    private static void Set(object owner, string name, object value) => owner.GetType().GetField(name, Members).SetValue(owner, value);
    private static T Get<T>(object owner, string name) => (T)owner.GetType().GetField(name, Members).GetValue(owner);
    private static void Property(object owner, string name, object value) => owner.GetType().GetProperty(name, Members).SetValue(owner, value);
}
