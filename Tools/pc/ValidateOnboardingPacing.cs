using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.UI;

public static partial class ValidateGuideTargetAccess
{
    private static void VerifyOnboardingPacing()
    {
        int firstCheck = flowChecks.Count;
        foreach (string guide in new[] { "SUPPLY_FLOW", "NPC_SETTLEMENT_FLOW" })
        {
            object intro = FlowStep("INTRO", "CONFIRM", "CLIENT_ACK", 1);
            object snapshot = Get<object>(manager, "currentSnapshot");
            Set(snapshot, "guideCode", guide);
            Invoke(manager, "NormalizeFeatureIntroduction", snapshot);
            string action = guide == "SUPPLY_FLOW" ? "OPEN_SUPPLY" : "OPEN_NPC_SETTLEMENT";
            FlowCheck(Get<string>(intro, "actionKey") == action && Get<string>(intro, "sceneCode") == "HOME"
                && (bool)Invoke(manager, "IsAutomaticFeatureAcknowledgement", intro),
                "Legacy introduction becomes a concrete panel instruction: " + guide);
            Set(intro, "stepCode", "EXPERIENCE"); Set(intro, "completionType", "BUSINESS_EVENT");
            FlowCheck(!(bool)Invoke(manager, "IsAutomaticFeatureAcknowledgement", intro),
                "Business experience cannot be acknowledged automatically: " + guide);
            Set(intro, "stepCode", "FINISH"); Set(intro, "completionType", "CLIENT_ACK"); Set(intro, "actionKey", "CONFIRM");
            Set(manager, "targetNavigationPending", false);
            Invoke(manager, "RenderSnapshot");
            FlowCheck(!Get<GameObject>(manager, "overlayObject").activeSelf
                && (bool)Invoke(manager, "IsFeatureObservationComplete", 50f),
                "Server-confirmed finish closes quietly without another Continue panel: " + guide);
        }
        foreach (string guide in new[] { "MAIN_FLOW", "EXPANSION_FLOW", "ADVENTURE_FLOW", "EQUIPMENT_FLOW" })
        {
            object step = FlowStep("INTRO", "CONFIRM", "CLIENT_ACK", 1);
            object snapshot = Get<object>(manager, "currentSnapshot"); Set(snapshot, "guideCode", guide);
            Invoke(manager, "NormalizeFeatureIntroduction", snapshot);
            FlowCheck(Get<string>(step, "actionKey") == "CONFIRM" && !(bool)Invoke(manager, "IsAutomaticFeatureAcknowledgement", step),
                "Other guides keep their authored acknowledgements: " + guide);
        }
        FlowStep("EXPERIENCE", "OPEN_SUPPLY", "BUSINESS_EVENT", 2);
        Set(Get<object>(manager, "currentSnapshot"), "guideCode", "SUPPLY_FLOW");
        Set(manager, "queryRunning", true);
        Set(manager, "refreshAllRequested", false);
        var requested = Get<HashSet<string>>(manager, "requestedGuides"); requested.Clear();
        Invoke(manager, "RefreshProgress");
        FlowCheck(requested.SetEquals(new[] { "SUPPLY_FLOW" }) && !Get<bool>(manager, "refreshAllRequested"),
            "Successful gameplay queues only the current guide instead of scanning all tutorials.");
        Set(manager, "refreshAllRequested", true); requested.Add("MAIN_FLOW");
        FlowCheck((string)Invoke(manager, "TakeRequestedGuide") == "SUPPLY_FLOW" && Get<bool>(manager, "refreshAllRequested"),
            "Active guide refresh takes priority over unrelated and full-list refreshes.");
        FlowCheck((string)Invoke(manager, "TakeRequestedGuide") == "MAIN_FLOW"
            && Invoke(manager, "TakeRequestedGuide") == null && !Get<bool>(manager, "refreshAllRequested"),
            "Queued background refreshes still run after the active guide.");
        Set(manager, "nextQueryTime", 0f); Set(manager, "hasPendingMutation", false);
        FlowCheck((float)Invoke(manager, "QueryResumeDelay", 10f) < .2f,
            "Queued healthy refreshes do not acquire the old five-second retry penalty.");
        Set(manager, "nextQueryTime", 18f);
        FlowCheck(Mathf.Abs((float)Invoke(manager, "QueryResumeDelay", 10f) - 8f) < .01f,
            "Explicit server backoff remains respected.");
        Set(manager, "nextQueryTime", 0f); Set(manager, "hasPendingMutation", true); Set(manager, "nextPendingRetryTime", 20f);
        FlowCheck(Mathf.Abs((float)Invoke(manager, "QueryResumeDelay", 10f) - 10f) < .01f,
            "Uncertain acknowledgement preserves its own retry deadline and idempotency recovery.");
        Set(manager, "hasPendingMutation", false); Set(manager, "queryRunning", false); Set(manager, "queryQueued", false);
        object supplySuccess = FlowStep("EXPERIENCE", "OPEN_SUPPLY", "BUSINESS_EVENT", 2);
        object completedSupply = Get<object>(manager, "currentSnapshot");
        Set(completedSupply, "guideCode", "SUPPLY_FLOW");
        FlowCheck((bool)Invoke(manager, "RecordBusinessSuccess", "OPEN_SUPPLY"), "Successful supply records its exact guide instance.");
        var completed = Get<HashSet<string>>(manager, "completedBusinessSteps");
        string successKey = (string)manager.GetType().GetMethod("BusinessStepIdentity", Members).Invoke(null,new[] { completedSupply });
        FlowCheck(completed.Contains(successKey), "Confirmed supply remains recorded independently of currently selected guide.");
        Set(manager, "completedBusinessStep", null);
        var rememberedSnapshots = (System.Collections.IDictionary)Get<object>(manager, "guideSnapshots");
        rememberedSnapshots.Clear(); rememberedSnapshots["SUPPLY_FLOW"] = completedSupply;
        Invoke(manager, "SelectActiveSnapshot");
        FlowCheck(Get<string>(manager, "completedBusinessStep") == successKey
            && !Get<GameObject>(manager, "overlayObject").activeSelf,
            "Reselecting a confirmed supply hides the completed operation instead of reopening its entry.");
        Set(completedSupply, "stateVersion", 8L);
        FlowCheck(completed.Contains((string)manager.GetType().GetMethod("BusinessStepIdentity", Members).Invoke(null,new[] { completedSupply })),
            "A same-step newer snapshot cannot request a second supply.");
        Set(completedSupply, "instanceId", 999L);
        FlowCheck(!completed.Contains((string)manager.GetType().GetMethod("BusinessStepIdentity", Members).Invoke(null,new[] { completedSupply })),
            "A different guide instance never inherits a prior supply success.");
        Set(completedSupply, "instanceId", 1L);
        Set(manager, "completedBusinessStep", null); completed.Clear();
        Set(manager, "nextPendingRetryTime", 0f);
        object current = Get<object>(manager, "currentSnapshot");
        var snapshots = (System.Collections.IDictionary)Get<object>(manager, "guideSnapshots");
        snapshots.Clear(); snapshots["SUPPLY_FLOW"] = current;
        Set(manager, "queryRunning", true);
        Invoke(manager, "ApplyMutationResponse", current, "SUPPLY_FLOW");
        FlowCheck(!Get<bool>(manager, "queryQueued") && !Get<bool>(manager, "refreshAllRequested") && requested.Count == 0,
            "Authoritative ACK response renders its next step without an extra full-list request.");
        ((MonoBehaviour)manager).StopAllCoroutines();
        Set(manager, "queryRunning", false); Set(manager, "businessPollingCoroutine", null);
        Set(manager, "presentationTrackingCoroutine", null);
        snapshots.Clear();
        File.WriteAllText(Path.Combine(output, "onboarding-pacing-check.json"), JsonUtility.ToJson(
            new FlowReport { passed = true, checks = flowChecks.GetRange(firstCheck, flowChecks.Count - firstCheck).ToArray() }, true));
    }
}
