using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;

public static partial class ValidateGuideTargetAccess
{
    [Serializable]
    private sealed class V198Report
    {
        public bool passed;
        public int checks;
        public int commonGuides;
        public int pageGuides;
        public bool liveAccountActions;
        public bool liveFullGuideTested;
        public string error;
    }

    private static void VerifyV198()
    {
        int before = checks;
        var report = new V198Report();
        try
        {
            Type catalog = Type.GetType("PlayerOnboardingCatalog, WeijunGameProject", true);
            string[] common = (string[])catalog.GetField("CommonGuides").GetValue(null);
            string[] pages = (string[])catalog.GetField("PageGuides").GetValue(null);
            report.commonGuides = common.Length;
            report.pageGuides = pages.Length;
            Check(common.Length == 18 && pages.Length == 46, "V198 discovers 18 common and 46 page guide codes.");
            var identities = new HashSet<string>(StringComparer.Ordinal);
            foreach (string guide in common)
                Check(identities.Add(guide) && (bool)Invoke(manager, "IsKnownGuide", guide), "Unique common guide: " + guide);
            foreach (string guide in pages)
                Check(identities.Add(guide) && (bool)Invoke(manager, "IsKnownGuide", guide), "Unique page guide: " + guide);

            var snapshots = (IDictionary)Get<object>(manager, "guideSnapshots");
            var accepted = (IDictionary)Get<object>(manager, "acceptedSnapshots");
            snapshots.Clear(); accepted.Clear();
            object first = V198Snapshot("EQUIPMENT_UPGRADE_FLOW", "IN_PROGRESS", true, 8, "EXPERIENCE", "BUSINESS_EVENT");
            Check((bool)Invoke(manager, "StoreSnapshot", first, "EQUIPMENT_UPGRADE_FLOW"), "First equipment snapshot stored.");
            object retargeted = V198Clone(first);
            object context = Get<object>(Get<object>(retargeted, "currentStep"), "businessContext");
            Set(Get<object>(context, "equipmentGrowthTarget"), "playerEquipmentId", 102L);
            Check((bool)Invoke(manager, "StoreSnapshot", retargeted, "EQUIPMENT_UPGRADE_FLOW")
                && ReferenceEquals(snapshots["EQUIPMENT_UPGRADE_FLOW"], retargeted), "Same-state target refresh replaces the old equipment instance.");
            object unavailable = V198Clone(retargeted); Set(unavailable, "available", false);
            Set(unavailable, "currentStep", null); Set(unavailable, "stateVersion", 0L);
            Check((bool)Invoke(manager, "StoreSnapshot", unavailable, "EQUIPMENT_UPGRADE_FLOW")
                && !(bool)Invoke(manager, "CanDisplayStep", snapshots["EQUIPMENT_UPGRADE_FLOW"]), "Unavailable response immediately removes a previously available guide.");
            Check((bool)Invoke(manager, "StoreSnapshot", retargeted, "EQUIPMENT_UPGRADE_FLOW"), "Restored eligibility retains the frozen instance.");
            object stale = V198Clone(retargeted); Set(stale, "stateVersion", 7L);
            Check(!(bool)Invoke(manager, "StoreSnapshot", stale, "EQUIPMENT_UPGRADE_FLOW"), "Out-of-order state cannot replace current state.");
            object terminal = V198Clone(retargeted); Set(terminal, "stateVersion", 9L); Set(terminal, "status", "COMPLETED"); Set(terminal, "currentStep", null);
            Check((bool)Invoke(manager, "StoreSnapshot", terminal, "EQUIPMENT_UPGRADE_FLOW")
                && !(bool)Invoke(manager, "StoreSnapshot", retargeted, "EQUIPMENT_UPGRADE_FLOW"), "Completed guide never reappears from an old response.");
            object rebound = V198Clone(terminal); Set(rebound, "guideVersion", 99L); Set(rebound, "instanceId", 999L);
            Check(!(bool)Invoke(manager, "CanAcceptSnapshot", terminal, rebound), "Published versions cannot silently replace a frozen player instance.");

            object supply = V198Snapshot("SUPPLY_FLOW", "IN_PROGRESS", true, 4, "EXPERIENCE", "BUSINESS_EVENT");
            Set(manager, "currentSnapshot", supply); Set(manager, "mutationRunning", false); Set(manager, "hasPendingMutation", false);
            Invoke(manager, "SnoozeCurrentStep");
            Check((bool)Invoke(manager, "IsDeferred", supply) && !Get<bool>(manager, "hasPendingMutation"), "Exit guide does not create an ACK or skip intent.");
            object changedSupply = V198Clone(supply); Set(changedSupply, "stateVersion", 5L);
            Set(Get<object>(changedSupply, "currentStep"), "stepCode", "FINISH");
            Check((bool)Invoke(manager, "IsDeferred", changedSupply), "Background reconciliation does not reopen a locally exited tutorial.");
            Get<Dictionary<string, string>>(manager, "deferredGuides").Clear();
            Set(manager, "snoozedStepIdentity", null); Set(manager, "deferredStepIdentity", null);
            Set(manager, "messageMode", false); Set(manager, "presentationUnsupported", false);
            Set(manager, "skipConfirmationIdentity", null); Set(manager, "currentSnapshot", supply);
            Invoke(manager, "SkipCurrentOnboarding");
            Check(Get<string>(manager, "skipConfirmationIdentity") != null && !Get<bool>(manager, "hasPendingMutation"), "First skip click only opens permanent-skip confirmation.");
            Invoke(manager, "AcknowledgeCurrentStep");
            Check(Get<string>(manager, "skipConfirmationIdentity") == null && !Get<bool>(manager, "hasPendingMutation"), "Returning from skip confirmation does not submit a mutation.");
            object paused = V198Clone(supply); Set(paused, "status", "PAUSED"); Set(paused, "currentStep", null);
            Check((bool)Invoke(manager, "CanSkipSnapshot", paused) && !(bool)Invoke(manager, "CanDisplayStep", paused), "Allowed paused skip is distinct from paused step ACK.");
            Set(paused, "allowSkip", false);
            Check(!(bool)Invoke(manager, "CanSkipSnapshot", paused), "Server skip prohibition is respected.");

            object synthesis = V198Snapshot("NPC_FIRST_SYNTHESIS_FLOW", "IN_PROGRESS", true, 1, "EXPERIENCE", "BUSINESS_EVENT");
            object synthesisStep = Get<object>(synthesis, "currentStep");
            Set(synthesisStep, "uiTargetKey", "NPC_SYNTHESIS"); Set(synthesisStep, "actionKey", "");
            Invoke(manager, "NormalizeCommonTargetAction", synthesis);
            Check((string)Invoke(manager, "RequiredSceneFor", synthesisStep) == "HomeScene", "Synthesis routes through the real home and role controls.");
            Set(synthesisStep, "content", "需要 37 个专属碎片。<b>原样文本</b>");
            Check((string)Invoke(manager, "StepContent", synthesisStep) == "需要 37 个专属碎片。<b>原样文本</b>", "Authored server amounts and wording remain plain text.");
            Type homeType = Type.GetType("HomePageUI, WeijunGameProject", true);
            Type navigationType = homeType.GetNestedType("OnboardingNavigationStep", BindingFlags.NonPublic);
            object equipmentStep = JsonUtility.FromJson("{\"businessContext\":{\"equipmentGrowthTarget\":{\"playerEquipmentId\":7301}}}", navigationType);
            object growth = homeType.GetMethod("ResolveGuideEquipmentContext", Members).Invoke(null, new[] { equipmentStep });
            Check(growth != null && Get<long>(growth, "playerEquipmentId") == 7301L, "Empty deserialized equip target cannot shadow an exact growth target.");
            object main = V198Snapshot("MAIN_FLOW", "IN_PROGRESS", true, 10, "FIRST_PRODUCTION_COLLECT", "BUSINESS_EVENT");
            object collect = Get<object>(main, "currentStep"); Set(collect, "actionKey", "OPEN_PRODUCTION"); Set(collect, "uiTargetKey", "PRODUCTION_COLLECT");
            Check((bool)Invoke(manager, "IsSupportedStep", collect) && !(bool)Invoke(manager, "IsAutomaticMapObservation", collect), "V198 production step requires business evidence.");
            Set(collect, "stepCode", "COLLECT_PRODUCTION");
            Check((bool)Invoke(manager, "IsSupportedStep", collect), "Frozen legacy production step stays compatible.");

            MethodInfo write = catalog.GetMethod("IsProgressWrite");
            foreach (string path in new[] { "/api/production/work-time/supply", "/equipment/upgrade", "/npc/7/synthesize", "/friends/requests", "/resource-sales", "/building/complete" })
                Check((bool)write.Invoke(null, new object[] { path, "POST" }), "Committed business response refreshes tutorial: " + path);
            foreach (string path in new[] { "/onboarding/guides/MAIN_FLOW/steps/WELCOME/ack", "/api/npc/7/synthesis-preview", "/building/sync/12" })
                Check(!(bool)write.Invoke(null, new object[] { path, "POST" }), "No refresh feedback loop for non-business evidence: " + path);
            Check(!(bool)write.Invoke(null, new object[] { "/equipment/upgrade-preview", "GET" }), "Read-only preview never counts as business success.");
            Type api = Type.GetType("ApiRequestUtility, WeijunGameProject", true);
            object[] getArgs = { "/onboarding/page-guides", false, null, null };
            Check((bool)api.GetMethod("TryCreateGet").Invoke(null, getArgs), "Page index request can be created without sending network traffic.");
            using (var request = (UnityWebRequest)getArgs[2])
                Check(request.GetRequestHeader("X-Onboarding-Presentation-Version") == "1"
                    && !string.IsNullOrEmpty(request.GetRequestHeader("X-Client-Version-Code")), "Page support and build version are declared together.");

            object page = V198Snapshot("BUILDING_UPGRADE_FLOW", "IN_PROGRESS", true, 1, "EXPERIENCE", "BUSINESS_EVENT");
            object pageStep = Get<object>(page, "currentStep"); Set(pageStep, "sceneCode", "HOME"); Set(pageStep, "uiTargetKey", "BUILDING_UPGRADE");
            Set(manager, "commonGuidesLoaded", false);
            Check(!(bool)Invoke(manager, "CanOfferPageGuides"), "Page guides wait for the authoritative main-flow query.");
            Set(manager, "commonGuidesLoaded", true); snapshots.Clear();
            Check(!(bool)Invoke(manager, "CanPresentPage", page), "A hidden or absent gameplay control never creates a spotlight.");
            Set(manager, "currentSnapshot", supply); Set(manager, "messageMode", false);
            Invoke(manager, "UpdateExitControl");
            Invoke(manager, "UseCompactPanelLayout", new Vector2(480, 340));
            Invoke(manager, "UpdateExitControl");
            var exit = Get<Button>(manager, "exitGuideButton");
            Check(exit != null && ((RectTransform)exit.transform).rect.height >= 44f, "Exit has a readable 44-unit touch target.");
            Invoke(manager, "ShowMessage", "提示", "确认", true, false, false);
            Check(!exit.gameObject.activeSelf, "Recovery and confirmation dialogs do not retain a stale exit overlay.");
            Invoke(manager, "HideOverlay", false);
            GameObject rosterObject = new GameObject("Resident Preview Check", typeof(RectTransform));
            rosterObject.transform.SetParent(root, false);
            var roster = rosterObject.AddComponent<IdleAdventureFormationRoster>();
            Invoke(roster, "ShowSettledBuilding", new IdleAdventureSettledNpcResponse
            {
                player_npc_id = 17, definition_id = 9, name = "墨渊", player_building_id = 11, building_name = "农场", scene_id = 1
            });
            Check(roster.SettlementHelpTarget != null && roster.SettlementHelpTarget.GetComponent<TMPro.TMP_Text>().text.Contains("可直接上阵"),
                "Settled partner help explains eligibility without requiring removal.");
            Check(Get<GameObject>(roster, "settlementOverlay").GetComponent<Image>().raycastTarget,
                "Building preview has its own full-screen raycast shield.");
            Canvas.ForceUpdateCanvases();
            Capture("v198-settled-partner-help");
            Invoke(roster, "CloseSettledBuilding");
            Check(roster.SettlementHelpTarget == null, "Closing a settled building preview unregisters its tutorial target.");
            UnityEngine.Object.Destroy(rosterObject);
            report.passed = true;
        }
        catch (Exception exception) { report.error = exception.ToString(); throw; }
        finally
        {
            report.checks = checks - before;
            File.WriteAllText(Path.Combine(output, "onboarding-v198-check.json"), JsonUtility.ToJson(report, true));
        }
    }

    private static object V198Snapshot(string guide, string status, bool available, long version, string step, string completion)
    {
        string json = "{\"available\":" + (available ? "true" : "false") + ",\"contractVersion\":2,\"guideCode\":\"" + guide
            + "\",\"instanceId\":101,\"guideVersion\":8,\"stateVersion\":" + version + ",\"status\":\"" + status
            + "\",\"allowSkip\":true,\"currentStep\":{\"stepCode\":\"" + step + "\",\"actionKey\":\"OPEN_EQUIPMENT\",\"uiTargetKey\":\"EQUIPMENT_UPGRADE\","
            + "\"presentationType\":\"SPOTLIGHT\",\"inputMode\":\"ALLOW_TARGET_ONLY\",\"completionType\":\"" + completion
            + "\",\"businessContext\":{\"equipmentGrowthTarget\":{\"playerEquipmentId\":101,\"currentLevel\":1,\"targetLevel\":2}}}}";
        return JsonUtility.FromJson(json, manager.GetType().GetNestedType("OnboardingCurrentData", BindingFlags.NonPublic));
    }

    private static object V198Clone(object value) => JsonUtility.FromJson(JsonUtility.ToJson(value), value.GetType());
}
