using System;
using System.IO;
using UnityEngine;

public static partial class ValidateGuideTargetAccess
{
    private static void VerifyPublishedOnboarding()
    {
        string[] codes = { "WELCOME", "CHOOSE_STARTER", "OPEN_HOME_MAP", "FOCUS_FREE_LAND", "PLACE_FARM_LAND", "START_FARM_BUILD",
            "COMPLETE_FARM_BUILD", "FIRST_CARD_DRAW", "UPGRADE_NPC", "COLLECT_PRODUCTION", "LEARN_FOOD_SUPPLY", "FINISH" };
        string[] actions = { "CONFIRM", "OPEN_GENDER_SELECTION", "OPEN_HOME_MAP", "FOCUS_FREE_LAND", "PLACE_LAND", "OPEN_BUILDING_PANEL",
            "FOCUS_BUILDING", "OPEN_CARD_DRAW", "OPEN_NPC_UPGRADE", "OPEN_PRODUCTION", "OPEN_SUPPLY", "CONFIRM" };
        object previous = null;
        for (int index = 0; index < codes.Length; index++)
        {
            bool acknowledgement = index == 0 || index == 2 || index == 3 || index == 10 || index == 11;
            object step = FlowStep(codes[index], actions[index], acknowledgement ? "CLIENT_ACK" : "BUSINESS_EVENT", index + 1);
            FlowCheck((bool)Invoke(manager, "IsSupportedStep", step), "Published v8 main step is supported: " + codes[index]);
            FlowCheck((bool)Invoke(manager, "IsAutomaticMapObservation", step) == (index == 2 || index == 3),
                "Only map entry and visible free land automatically ACK: " + codes[index]);
            object snapshot = Get<object>(manager, "currentSnapshot");
            if (previous != null)
            {
                FlowCheck((bool)Invoke(manager, "CanAcceptSnapshot", previous, snapshot), "Authoritative forward step accepted: " + codes[index]);
                FlowCheck(!(bool)Invoke(manager, "CanAcceptSnapshot", snapshot, previous), "Delayed previous step cannot return after: " + codes[index]);
            }
            if (actions[index] == "OPEN_SUPPLY")
                FlowCheck(((string)Invoke(manager, "StepContent", step)).Contains("无需消耗食物"),
                    "Published main food overview never requires bakery construction, processing or food spending");
            previous = snapshot;
        }
        string[] guides = { "ADVENTURE_FLOW", "PRODUCTION_FLOW", "NPC_SETTLEMENT_FLOW", "EQUIPMENT_FLOW", "SUPPLY_FLOW", "EXPANSION_FLOW", "TASK_FLOW" };
        string[] guideActions = { "OPEN_ADVENTURE", "OPEN_PRODUCTION", "OPEN_NPC_SETTLEMENT", "OPEN_EQUIPMENT", "OPEN_SUPPLY", "OPEN_EXPANSION", "OPEN_TASKS" };
        for (int index = 0; index < guides.Length; index++)
        {
            FlowCheck((bool)Invoke(manager, "IsKnownGuide", guides[index]), "Published independent guide recognized: " + guides[index]);
            object step = FlowStep("EXPERIENCE", guideActions[index], "BUSINESS_EVENT", 2);
            object snapshot = Get<object>(manager, "currentSnapshot"); Set(snapshot, "guideCode", guides[index]);
            FlowCheck(!(bool)Invoke(manager, "RecordBusinessSuccess", "CONFIRM"), "Unrelated success cannot finish " + guides[index]);
            FlowCheck((bool)Invoke(manager, "RecordBusinessSuccess", guideActions[index]), "Matching confirmed action suppresses completed prompt: " + guides[index]);
            Set(snapshot, "stateVersion", 500L);
            FlowCheck(Get<string>(manager, "completedBusinessStep") == (string)Invoke(manager, "BusinessStepIdentity", snapshot),
                "Same-step server refresh cannot replay a completed operation: " + guides[index]);
            Set(step, "stepCode", "FINISH"); Set(step, "completionType", "CLIENT_ACK");
            FlowCheck(Get<string>(manager, "completedBusinessStep") != (string)Invoke(manager, "BusinessStepIdentity", snapshot),
                "Next FINISH confirmation is not accidentally suppressed: " + guides[index]);
        }
        Set(manager, "completedBusinessStep", null);
        foreach (string guide in new[] { "AFK_FLOW", "SHOP_FLOW", "SIGN_IN_FLOW", "MAIL_FLOW", "SOCIAL_FLOW" })
        {
            FlowStep("INTRO", "CONFIRM", "CLIENT_ACK", 1);
            object snapshot = Get<object>(manager, "currentSnapshot"); Set(snapshot, "guideCode", guide); Set(snapshot, "available", false);
            FlowCheck(!(bool)Invoke(manager, "CanDisplayStep", snapshot), "Server-disabled guide never appears: " + guide);
        }
        FlowCheck((int)Invoke(manager, "KnownStepCount", "MAIN_FLOW") == 0, "Legacy seven-step total does not misrepresent the published twelve-step flow");
    }
}
