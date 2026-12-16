using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public static partial class ValidateGuideTargetAccess
{
    private const BindingFlags Members = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    private static readonly Dictionary<string, string> strings = new Dictionary<string, string>();
    private static readonly Dictionary<string, int?> ints = new Dictionary<string, int?>();
    private static string output;
    private static int checks, controls, actions;
    private static double deadline;
    private static Type access;
    private static Component manager;
    private static Canvas canvas;
    private static Camera camera;
    private static EventSystem events;
    private static RectTransform root;
    [Serializable] private sealed class Profile { public string outputDirectory; }
    [Serializable] private sealed class Report { public bool passed; public int checks; public int dismissControls; public int actions; public int pointerTypes = 2; public int resolutions = 4; public bool liveAccountActions; public string error; }
    public static void Run()
    {
        output = Path.Combine(Path.GetDirectoryName(JsonUtility.FromJson<Profile>(File.ReadAllText("ProjectSettings/WindowsRelease.json")).outputDirectory), "Checks");
        Directory.CreateDirectory(output);
        foreach (string key in new[] { "AuthToken", "SessionMode", "TokenExpiresAtUtc", "weijun.onboarding.actionKey", "weijun.onboarding.targetKey", "weijun.onboarding.sceneCode", "weijun.onboarding.stepCode", "weijun.onboarding.playerLandId", "weijun.onboarding.playerBuildingId", "weijun.onboarding.landConfigId", "weijun.onboarding.buildingConfigId" })
            strings[key] = PlayerPrefs.HasKey(key) ? PlayerPrefs.GetString(key) : null;
        foreach (string key in new[] { "LoginState", "PlayerId", "weijun.onboarding.inputLocked", "weijun.onboarding.targetOnly", "weijun.onboarding.slotId" })
            ints[key] = PlayerPrefs.HasKey(key) ? PlayerPrefs.GetInt(key) : (int?)null;
        PlayerPrefs.SetInt("LoginState", 0);
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        EditorSettings.enterPlayModeOptionsEnabled = true;
        EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload | EnterPlayModeOptions.DisableSceneReload;
        deadline = EditorApplication.timeSinceStartup + 60;
        EditorApplication.update += AwaitPlay;
        EditorApplication.isPlaying = true;
    }
    private static void AwaitPlay()
    {
        if (!Application.isPlaying && EditorApplication.timeSinceStartup < deadline) return;
        EditorApplication.update -= AwaitPlay;
        try { Check(Application.isPlaying, "Entered isolated play mode"); Verify(); Finish(null); }
        catch (Exception error) { Finish(error); }
    }
    private static void Verify()
    {
        events = new GameObject("Guide Events", typeof(EventSystem)).GetComponent<EventSystem>();
        camera = new GameObject("Guide Camera", typeof(Camera)).GetComponent<Camera>();
        camera.tag = "MainCamera"; camera.orthographic = true; camera.transform.position = new Vector3(0, 0, -10);
        camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.40f, .45f, .48f);
        canvas = new GameObject("Game Canvas", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster)).GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace; canvas.worldCamera = camera; root = (RectTransform)canvas.transform;
        Type managerType = Type.GetType("PlayerOnboardingManager, WeijunGameProject", true);
        access = Type.GetType("PlayerOnboardingTargetAccess, WeijunGameProject", true);
        GameObject guide = new GameObject("Guide"); guide.SetActive(false); manager = guide.AddComponent(managerType);
        Invoke(manager, "EnsureOverlay"); ((Behaviour)manager).enabled = false; guide.SetActive(true);
        ((MonoBehaviour)manager).StopAllCoroutines();
        Canvas guideCanvas = Get<GameObject>(manager, "overlayObject").GetComponentInParent<Canvas>();
        guideCanvas.GetComponent<CanvasScaler>().enabled = false; guideCanvas.renderMode = RenderMode.WorldSpace; guideCanvas.worldCamera = camera;
        RectTransform guideRoot = (RectTransform)guideCanvas.transform; guideRoot.localScale = Vector3.one; guideRoot.position = Vector3.zero;
        Button back = Button("Return Home Button", root, new Vector2(-530, 280));
        int returns = 0; back.onClick.AddListener(() => returns++);
        var supplyObject = new GameObject("Actual Supply UI"); supplyObject.SetActive(false);
        ProductionWorkTimePanel supply = supplyObject.AddComponent<ProductionWorkTimePanel>();
        Set(supply, "rootCanvas", canvas); Set(supply, "canvasRect", root); Invoke(supply, "BuildUi");
        Button close = Get<Button>(supply, "closeButton");
        GameObject popup = Get<GameObject>(supply, "popupObject"), blocker = Get<GameObject>(supply, "modalRoot");
        foreach (Vector2 size in new[] { new Vector2(1280, 720), new Vector2(1440, 1080), new Vector2(1920, 1080), new Vector2(2560, 1080) })
        {
            root.sizeDelta = guideRoot.sizeDelta = size;
            camera.targetTexture = new RenderTexture((int)size.x, (int)size.y, 24); camera.orthographicSize = size.y * .5f; camera.aspect = size.x / size.y;
            foreach (int pointerId in new[] { -1, 7 })
            {
                blocker.SetActive(true); popup.SetActive(true); Set(supply, "activeModal", supply); Invoke(supply, "FitPopupToCanvas");
                object step = Snapshot("OPEN_TASKS"); Present(step);
                Check(Get<RectTransform>(manager, "resolvedTarget") == close.transform, "Supply-to-task routes to actual close, size " + size + ", pointer " + pointerId
                    + "; resolved=" + Get<RectTransform>(manager, "resolvedTarget")?.name
                    + "; intended=" + ((RectTransform)Invoke(manager, "ResolveIntendedTarget", step))?.name
                    + "; backHit=" + ((Transform)access.GetMethod("FirstHit", Members).Invoke(null, new object[] { back.transform, manager.transform }))?.name
                    + "; closeHit=" + ((Transform)access.GetMethod("FirstHit", Members).Invoke(null, new object[] { close.transform, manager.transform }))?.name
                    + "; hint=" + Get<string>(manager, "routeHint"));
                Check(Get<bool>(manager, "targetNavigationPending"), "Closing modal is a prerequisite, not tutorial completion.");
                int before = returns;
                Click((RectTransform)close.transform, pointerId);
                Check(!popup.activeSelf && !blocker.activeSelf && returns == before, "Real pointer closes popup and shield without clicking Return behind it.");
                Check(ProductionWorkTimePanel.BlocksWorldInput, "Closing frame still guards world input.");
                Present(step);
                Check(Get<RectTransform>(manager, "resolvedTarget") == back.transform, "After closing, guide reaches Return.");
                Click((RectTransform)back.transform, pointerId);
                Check(returns == before + 1, "Return receives exactly one real pointer click.");
            }
            Capture("guide-return-" + (int)size.x + "x" + (int)size.y);
        }
        blocker.SetActive(true); popup.SetActive(true); Set(supply, "workTimeRequestRunning", true); Invoke(supply, "RefreshUi");
        object busyStep = Snapshot("OPEN_TASKS"); Present(busyStep);
        Check(!close.IsInteractable() && Get<RectTransform>(manager, "resolvedTarget") == null, "In-flight consumption never offers a nonfunctional close or a consume button.");
        Check(Get<bool>(manager, "targetMissing") && Get<Button>(manager, "acknowledgeButton").interactable,
            "Blocked target exposes dismissible guide instead of locking the player.");
        Set(supply, "workTimeRequestRunning", false); Invoke(supply, "RefreshUi");
        Present(busyStep); Check(Get<RectTransform>(manager, "resolvedTarget") == close.transform, "After request ends, close becomes the target.");
        Click((RectTransform)close.transform, -1);
        Invoke(manager, "HideOverlay", false);
        VerifyModalMatrix(back);
        VerifyActionMatrix(back);
        VerifyHomePanels();
        VerifyFormationRegion();
        VerifyConstructionFlow();
        VerifyV198();
    }
    private static void VerifyModalMatrix(Button back)
    {
        var names = (HashSet<string>)access.GetField("DismissButtons", Members).GetValue(null);
        foreach (string name in names)
        {
            GameObject overlay = Overlay("Modal " + name);
            Button dismiss = Button(name, overlay.transform, new Vector2(140, 80));
            int clicks = 0; dismiss.onClick.AddListener(() => { clicks++; overlay.SetActive(false); });
            Canvas.ForceUpdateCanvases();
            Check(Resolve((RectTransform)back.transform, out bool blocked) == dismiss.transform && blocked, "Occluding modal chooses safe close: " + name);
            Click((RectTransform)dismiss.transform, 7);
            Check(clicks == 1 && Resolve((RectTransform)back.transform, out blocked) == back.transform && !blocked,
                "Dismissal restores intended target: " + name);
            controls++;
            UnityEngine.Object.Destroy(overlay);
        }
        GameObject outer = Overlay("Parent modal"); Button outerClose = Button("InventoryCloseButton", outer.transform, new Vector2(-80, 80));
        GameObject inner = Overlay("Sale details", outer.transform); Button innerClose = Button("CloseButton", inner.transform, new Vector2(150, 80));
        innerClose.onClick.AddListener(() => inner.SetActive(false)); outerClose.onClick.AddListener(() => outer.SetActive(false));
        Canvas.ForceUpdateCanvases();
        Check(Resolve((RectTransform)back.transform, out _) == innerClose.transform, "Nested overlay selects topmost operable close first.");
        Click((RectTransform)innerClose.transform, -1);
        Check(Resolve((RectTransform)back.transform, out _) == outerClose.transform, "Parent close follows nested close.");
        Click((RectTransform)outerClose.transform, -1);
        GameObject unknown = Overlay("Pending purchase");
        Button spend = Button("Confirm Purchase", unknown.transform, new Vector2(150, 80));
        Button cancelBuild = Button("Cancel Building Action Button", unknown.transform, new Vector2(-150, 80));
        int mutations = 0; spend.onClick.AddListener(() => mutations++); cancelBuild.onClick.AddListener(() => mutations++);
        Check(Resolve((RectTransform)back.transform, out bool hidden) == null && hidden && mutations == 0,
            "No safe close never selects purchase or cancels construction.");
        unknown.SetActive(false);
        GameObject disabled = Overlay("Disabled modal"); Button disabledClose = Button("CloseButton", disabled.transform, new Vector2(150, 80));
        disabled.AddComponent<CanvasGroup>().interactable = false;
        Check(Resolve((RectTransform)back.transform, out _) == null, "CanvasGroup-disabled close is not offered."); disabled.SetActive(false);
        GameObject nonmodal = Overlay("Unrelated corner window");
        RectTransform small = (RectTransform)nonmodal.transform; small.anchorMin = small.anchorMax = Vector2.one * .5f; small.sizeDelta = new Vector2(200, 100); small.anchoredPosition = new Vector2(600, -200);
        Button("CloseButton", small, Vector2.zero);
        Check(Resolve((RectTransform)back.transform, out bool unrelated) == back.transform && !unrelated, "Unrelated nonblocking window does not redirect target.");
        nonmodal.SetActive(false);
        back.interactable = false;
        Check(Resolve((RectTransform)back.transform, out bool unavailable) == null && unavailable, "Disabled intended control is not presented as clickable.");
        back.interactable = true;
    }
    private static void VerifyActionMatrix(Button back)
    {
        GameObject overlay = Overlay("Cross-step shield"); Button dismiss = Button("CloseButton", overlay.transform, new Vector2(150, 80));
        manager.GetType().GetMethod("RegisterTarget", Members).Invoke(null, new object[] { "PRODUCTION_SUPPLY", back.transform });
        foreach (string action in new[] { "OPEN_HOME_MAP", "OPEN_LAND_PLACEMENT", "PLACE_LAND", "FOCUS_FREE_LAND", "OPEN_BUILDING_PANEL", "START_BUILDING", "FOCUS_BUILDING", "OPEN_PRODUCTION", "OPEN_SUPPLY", "OPEN_EXPANSION", "OPEN_NPC_SETTLEMENT", "OPEN_CARD_DRAW", "OPEN_NPC_UPGRADE", "OPEN_EQUIPMENT", "OPEN_TASKS", "OPEN_SIGN_IN", "OPEN_SHOP", "OPEN_MAIL", "OPEN_FRIENDS", "OPEN_FORMATION", "OPEN_ADVENTURE", "OPEN_AFK" })
        {
            object step = Snapshot(action); Present(step);
            Check(Get<RectTransform>(manager, "resolvedTarget") == dismiss.transform, "Action respects modal first: " + action);
            Check(!(bool)Invoke(manager, "IsStepReady", step), "Prerequisite dismissal cannot complete the step: " + action);
            actions++;
        }
        object overview = Snapshot("OPEN_SUPPLY"); Set(overview, "completionType", "CLIENT_ACK");
        Set(manager, "confirmedSupplyStep", "TASK_FLOW/1/1/CLAIM_TASK"); Present(overview);
        Check(!(bool)Invoke(manager, "IsStepReady", overview), "Confirmed CLIENT_ACK still cannot skip prerequisite modal navigation.");
        Set(manager, "confirmedSupplyStep", null);
        object navigation = Snapshot("OPEN_HOME_MAP"); Set(navigation, "stepCode", "OPEN_HOME_MAP");
        Set(navigation, "inputMode", "ALLOW_ALL");
        int closeClicks = 0; dismiss.onClick.AddListener(() => { closeClicks++; overlay.SetActive(false); });
        Present(navigation); Invoke(manager, "AcknowledgeCurrentStep");
        Check(closeClicks == 1 && !overlay.activeSelf, "Go-to-map shortcut closes the blocking window before invoking entry.");
        Invoke(manager, "HideOverlay", false);
    }
    private static void VerifyHomePanels()
    {
        Type home = Type.GetType("HomePageUI, WeijunGameProject", true);
        Array panels = (Array)home.GetField("OnboardingClosablePanels", Members).GetValue(null);
        Check(panels.Length == 15, "All 15 home panel types have a close route.");
        foreach (object panel in panels)
            Check(!string.IsNullOrEmpty((string)home.GetMethod("OnboardingCloseButtonName", Members).Invoke(null, new[] { panel })), "Home close mapping exists: " + panel);
    }
    private static object Snapshot(string action)
    {
        Type type = manager.GetType();
        object snapshot = JsonUtility.FromJson("{\"available\":true,\"contractVersion\":2,\"guideCode\":\"TASK_FLOW\",\"guideVersion\":1,\"instanceId\":1,\"stateVersion\":2,\"status\":\"IN_PROGRESS\",\"allowSkip\":true,\"currentStep\":{\"stepCode\":\"CLAIM_TASK\",\"actionKey\":\"" + action + "\",\"uiTargetKey\":\"PRODUCTION_SUPPLY\",\"presentationType\":\"SPOTLIGHT\",\"inputMode\":\"ALLOW_TARGET_ONLY\",\"completionType\":\"BUSINESS_EVENT\"}}", type.GetNestedType("OnboardingCurrentData", BindingFlags.NonPublic));
        Set(manager, "currentSnapshot", snapshot); return Get<object>(snapshot, "currentStep");
    }
    private static void Present(object step)
    {
        Canvas.ForceUpdateCanvases(); camera.Render(); Set(manager, "nextTargetResolveTime", 0f);
        Invoke(manager, "ShowOverlayHierarchy"); Invoke(manager, "ConfigureTargetPresentation", step, false, true);
        Invoke(manager, "UpdateExitControl");
        ((MonoBehaviour)manager).StopAllCoroutines(); Set(manager, "presentationTrackingCoroutine", null);
        Canvas.ForceUpdateCanvases(); camera.Render();
    }
    private static RectTransform Resolve(RectTransform target, out bool obstructed)
    {
        Canvas.ForceUpdateCanvases(); camera.Render();
        object[] args = { target, manager.transform, false, null };
        RectTransform result = (RectTransform)access.GetMethod("Resolve", Members).Invoke(null, args); obstructed = (bool)args[2]; return result;
    }
    private static GameObject Overlay(string name, Transform parent = null)
    {
        var overlay = new GameObject(name, typeof(RectTransform), typeof(Image)); overlay.transform.SetParent(parent ?? root, false);
        var rect = (RectTransform)overlay.transform; rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.offsetMin = rect.offsetMax = Vector2.zero;
        overlay.GetComponent<Image>().color = new Color(0, 0, 0, .25f); return overlay;
    }
    private static Button Button(string name, Transform parent, Vector2 position)
    {
        var button = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button)).GetComponent<Button>();
        button.transform.SetParent(parent, false); var rect = (RectTransform)button.transform;
        rect.sizeDelta = new Vector2(100, 70); rect.anchoredPosition = position; return button;
    }
    private static void Click(RectTransform target, int pointerId)
    {
        Canvas.ForceUpdateCanvases(); camera.Render();
        var data = new PointerEventData(events) { pointerId = pointerId, button = PointerEventData.InputButton.Left,
            position = RectTransformUtility.WorldToScreenPoint(camera, target.TransformPoint(target.rect.center)) };
        var hits = new List<RaycastResult>(); events.RaycastAll(data, hits);
        Check(hits.Count > 0 && hits[0].gameObject.GetComponentInParent<Button>() == target.GetComponent<Button>(), "Highlighted control is the first real raycast hit: " + target.name
            + "; hit=" + (hits.Count > 0 ? hits[0].gameObject.name : "none"));
        ExecuteEvents.ExecuteHierarchy(hits[0].gameObject, data, ExecuteEvents.pointerDownHandler);
        ExecuteEvents.ExecuteHierarchy(hits[0].gameObject, data, ExecuteEvents.pointerUpHandler);
        ExecuteEvents.ExecuteHierarchy(hits[0].gameObject, data, ExecuteEvents.pointerClickHandler);
    }
    private static void Capture(string name)
    {
        RenderTexture.active = camera.targetTexture; camera.Render(); var image = new Texture2D(camera.targetTexture.width, camera.targetTexture.height, TextureFormat.RGB24, false);
        image.ReadPixels(new Rect(0, 0, image.width, image.height), 0, 0); image.Apply(); File.WriteAllBytes(Path.Combine(output, name + ".png"), image.EncodeToPNG());
        RenderTexture.active = null; UnityEngine.Object.Destroy(image);
    }
    private static void Finish(Exception error)
    {
        if (manager != null) { ((MonoBehaviour)manager).StopAllCoroutines(); Invoke(manager, "HideOverlay", false); }
        foreach (var pair in strings) { if (pair.Value == null) PlayerPrefs.DeleteKey(pair.Key); else PlayerPrefs.SetString(pair.Key, pair.Value); }
        foreach (var pair in ints) { if (!pair.Value.HasValue) PlayerPrefs.DeleteKey(pair.Key); else PlayerPrefs.SetInt(pair.Key, pair.Value.Value); }
        PlayerPrefs.Save();
        File.WriteAllText(Path.Combine(output, "guide-target-access-check.json"), JsonUtility.ToJson(new Report { passed = error == null, checks = checks, dismissControls = controls, actions = actions, error = error?.ToString() ?? "" }, true));
        if (error == null) Debug.Log("[GuideTargetAccess] PASS " + checks); else Debug.LogException(error);
        EditorApplication.Exit(error == null ? 0 : 1);
    }
    private static void Check(bool condition, string message) { if (!condition) throw new Exception(message); checks++; }
    private static object Invoke(object owner, string name, params object[] args) => owner.GetType().GetMethod(name, Members).Invoke(owner, args);
    private static void Set(object owner, string name, object value) => owner.GetType().GetField(name, Members).SetValue(owner, value);
    private static T Get<T>(object owner, string name) => (T)owner.GetType().GetField(name, Members).GetValue(owner);
}
