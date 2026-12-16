using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

// Offline fixtures exercise the real bridge/panel and the scene's real land polygons.
// No build, quote, confirm, login or guide-mutation requests are sent.
public static class ValidateConstructionGuideFocus
{
    private const BindingFlags Members = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    private static int checks;
    private static string output;
    [Serializable] private sealed class Profile { public string outputDirectory; }
    [Serializable] private sealed class Report { public bool passed; public int checks; public int resolutions = 4; public bool liveAccountActions; public string error; }
    public static void Run()
    {
        output = Path.Combine(Path.GetDirectoryName(JsonUtility.FromJson<Profile>(File.ReadAllText("ProjectSettings/WindowsRelease.json")).outputDirectory), "Checks");
        Directory.CreateDirectory(output);
        int? savedSlot = PlayerPrefs.HasKey("weijun.onboarding.slotId") ? PlayerPrefs.GetInt("weijun.onboarding.slotId") : (int?)null;
        Exception error = null;
        try { VerifyGuide(); VerifyCamera(); }
        catch (Exception caught) { error = caught; }
        finally
        {
            if (savedSlot.HasValue) PlayerPrefs.SetInt("weijun.onboarding.slotId", savedSlot.Value);
            else PlayerPrefs.DeleteKey("weijun.onboarding.slotId");
            File.WriteAllText(Path.Combine(output, "construction-guide-focus-check.json"), JsonUtility.ToJson(new Report { passed = error == null, checks = checks, error = error?.ToString() ?? "" }, true));
        }
        if (error != null) throw error;
        Debug.Log("[ConstructionGuideFocus] PASS " + checks + " checks, offline fixtures.");
    }
    private static void VerifyGuide()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var camera = new GameObject("Main Camera", typeof(Camera)).GetComponent<Camera>();
        camera.tag = "MainCamera"; camera.orthographic = true; camera.transform.position = new Vector3(0, 0, -10);
        var service = new GameObject("Offline Server Fixture").AddComponent<BackendGameService>();
        service.enabled = false;
        Property(service, "Instance", service); Property(service, "PlayerId", 900001); Property(service, "Token", "offline-fixture");
        Property(service, "CurrentSceneId", 1); Property(service, "LandScenes", new[] { new LandSceneResponse { sceneId = 1, sceneKey = "HOME" } });
        var canvas = new GameObject("Panel Canvas", typeof(RectTransform), typeof(Canvas)).GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace; ((RectTransform)canvas.transform).sizeDelta = new Vector2(1920, 1080);
        var panel = new GameObject("Land Panel", typeof(RectTransform)).AddComponent<LandInfoPanel>();
        panel.transform.SetParent(canvas.transform, false); Invoke(panel, "Awake"); panel.gameObject.SetActive(true);
        var slot = new GameObject("Bound Farm").AddComponent<LandSlotController>();
        Set(slot, "runtimePlayerLandId", 101); Set(slot, "currentLand", ScriptableObject.CreateInstance<LandConfig>());
        Set(panel, "current", slot);
        var bridge = new GameObject("Guide Bridge").AddComponent<PlayerOnboardingGameplayBridge>();
        Set(bridge, "_playerId", 900001); Set(bridge, "_token", "offline-fixture");
        Type stepType = typeof(PlayerOnboardingGameplayBridge).GetNestedType("Step", BindingFlags.NonPublic);
        object start = Step(stepType, "START_FARM_BUILD", "OPEN_BUILDING_PANEL", 0);
        RectTransform target = (RectTransform)Invoke(bridge, "Resolve", start);
        Check(target == Get<Button>(panel, "buildButton").transform, "Before successful response, guide points to Build.");
        var config = ScriptableObject.CreateInstance<BuildingConfig>(); config.buildingId = 7; config.buildingName = "农场";
        Set(slot, "currentBuilding", config); Set(slot, "playerBuildingId", 202);
        Set(slot, "buildingStatus", BuildingRuntimeStatus.BUILDING); Set(slot, "buildingEndsAt", Time.realtimeSinceStartup + 600f);
        target = (RectTransform)Invoke(bridge, "Resolve", start);
        Check(target == Get<Button>(panel, "instantFinishButton").transform && target.gameObject.activeInHierarchy,
            "Delayed START snapshot immediately points to acceleration after real farm state arrives.");
        Check(Get<string>(bridge, "_hint").Contains("万能彩墨"), "Transition explains acceleration currency.");
        object complete = Step(stepType, "COMPLETE_FARM_BUILD", "FOCUS_BUILDING", 0);
        Check((RectTransform)Invoke(bridge, "Resolve", complete) == target, "Land/config binding safely resolves while guide building ID is still absent.");
        Check(Invoke(bridge, "Resolve", Step(stepType, "COMPLETE_FARM_BUILD", "FOCUS_BUILDING", 999)) == null,
            "Explicit different building ID never targets this farm.");
        var quote = new BuildingInstantFinishQuoteResponse { enabled = true, affordable = true, cost = 2, balance = 10, remainingSeconds = 600, unitMinutes = 5, unitCost = 1 };
        Set(panel, "instantFinishQuote", quote);
        Invoke(panel, "ShowInstantFinishPopup", "建造 · 剩余 10 分钟\n消耗 万能彩墨 ×2\n拥有 10", true);
        target = (RectTransform)Invoke(bridge, "Resolve", complete);
        Check(target == Get<Button>(panel, "instantFinishConfirmButton").transform && Get<string>(bridge, "_hint").Contains("确认加速"), "Quoted cost requires explicit confirm target.");
        Check(Get<BuildingInstantFinishQuoteResponse>(panel, "instantFinishQuote") == quote, "Resolving guide does not spend or replace quote.");
        Set(panel, "instantFinishBusy", true);
        Check(Invoke(bridge, "Resolve", complete) == null, "Pending quote/confirmation has no repeat target.");
        Set(panel, "instantFinishBusy", false);
        quote.affordable = false;
        Invoke(panel, "ShowInstantFinishPopup", "万能彩墨不足，可继续等待", false);
        target = (RectTransform)Invoke(bridge, "Resolve", complete);
        Check(target == Get<Button>(panel, "instantFinishCancelButton").transform, "Insufficient currency exposes an operable Close target.");
        Get<Button>(panel, "instantFinishCancelButton").onClick.Invoke();
        Check(!Get<RectTransform>(panel, "instantFinishPopup").gameObject.activeSelf, "Close actually dismisses unaffordable quote.");
        Invoke(panel, "ShowInstantFinishPopup", "查询加速费用失败", false);
        Check((RectTransform)Invoke(bridge, "Resolve", complete) == Get<Button>(panel, "instantFinishCancelButton").transform, "Failed quote also points to Close.");
        Set(panel, "instantFinishBusy", true); Invoke(panel, "HideInstantFinishPopup");
        Check(!Get<bool>(panel, "instantFinishBusy"), "Invalidating popup also clears its pending state.");
        Set(slot, "buildingStatus", BuildingRuntimeStatus.COMPLETED);
        Check(Invoke(bridge, "Resolve", complete) == null && Get<string>(bridge, "_hint").Contains("已建成"), "Completed farm waits for authoritative guide without reopening acceleration.");
        Set(slot, "currentBuilding", null);
        Check(Invoke(bridge, "Resolve", complete) == null && Get<string>(bridge, "_hint").Contains("同步农场"), "Missing farm snapshot is not mistaken for completion.");
        Property(service, "Instance", null);
    }
    private static object Step(Type type, string code, string action, int building)
        => JsonUtility.FromJson("{\"stepCode\":\"" + code + "\",\"actionKey\":\"" + action + "\",\"businessContext\":{\"playerLandId\":101,\"buildingConfigId\":7,\"playerBuildingId\":" + building + "}}", type);

    private static void VerifyCamera()
    {
        EditorSceneManager.OpenScene("Assets/_Project/Scenes/Simulation management mode.unity", OpenSceneMode.Single);
        MapManager map = MapManager.EnsureInstance();
        Check(map != null, "Management map controller created as at runtime.");
        map.BuildRuntimeLandslotLayout();
        Invoke(map, "RebuildSlotCache"); Physics2D.SyncTransforms();
        Camera camera = Camera.main;
        Check(camera != null && map.TryGetUnlockedLandBounds(out _), "Starter map has real unlocked polygons.");
        LandSlotController[] slots = UnityEngine.Object.FindObjectsByType<LandSlotController>(FindObjectsSortMode.None);
        foreach (Vector2 resolution in new[] { new Vector2(1280, 720), new Vector2(1920, 1080), new Vector2(2560, 1080), new Vector2(1440, 1080) })
        {
            if (camera.GetComponent<MapCameraController>() != null) UnityEngine.Object.DestroyImmediate(camera.GetComponent<MapCameraController>());
            var texture = new RenderTexture((int)resolution.x, (int)resolution.y, 24); texture.Create();
            camera.targetTexture = texture; camera.aspect = resolution.x / resolution.y;
            map.RefreshLandUnlockState(1); Set(map, "hasAuthoritativeCameraFocus", false);
            Invoke(map, "ConfigureCameraController");
            float fullSize = camera.orthographicSize;
            MapCameraController control = camera.GetComponent<MapCameraController>();
            Check(map.TryGetUnlockedLandBounds(out Bounds starter), "Starter bounds are available.");
            Invoke(map, "FocusCameraOnUnlockedLand", false, 0);
            Check(camera.orthographicSize < fullSize * .7f, "Entry zoom meaningfully enlarges unlocked land at " + resolution);
            AssertFramed(camera, starter);
            Capture(camera, "unlocked-focus-" + (int)resolution.x + "x" + (int)resolution.y);
            map.RefreshLandUnlockState(5); map.TryGetUnlockedLandBounds(out Bounds expanded);
            Check(expanded.size.x > starter.size.x || expanded.size.y > starter.size.y, "Higher-level fixture unlocks more land.");
            Invoke(map, "FocusCameraOnUnlockedLand", true, 1); AssertFramed(camera, expanded);
            camera.transform.position += Vector3.left * .2f;
            camera.orthographicSize = Mathf.Min(camera.orthographicSize * 1.05f, Get<float>(control, "maxOrthographicSize"));
            Invoke(control, "ClampToBounds");
            Vector3 manualPosition = camera.transform.position; float manualSize = camera.orthographicSize;
            Invoke(map, "FocusCameraOnUnlockedLand", true, 1);
            Check(camera.transform.position == manualPosition && camera.orthographicSize == manualSize, "Repeated authoritative refresh preserves player view.");
            control.Configure(map.RuntimeMapBounds, map.RuntimeUnitWidth, map.RuntimeUnitHeight);
            Check(camera.transform.position == manualPosition && Mathf.Approximately(camera.orthographicSize, manualSize), "Reconfiguration does not reset zoom/center.");
            Set(control, "<HasUserAdjustedView>k__BackingField", true); Set(map, "hasAuthoritativeCameraFocus", false);
            Invoke(map, "FocusCameraOnUnlockedLand", true, 1);
            Check(camera.transform.position == manualPosition && camera.orthographicSize == manualSize, "Late first snapshot respects a manual gesture.");
            map.RefreshLandUnlockState(1); Invoke(map, "FocusCameraOnUnlockedLand", true, 2); AssertFramed(camera, starter);
            Check(!control.HasUserAdjustedView, "Different map entry gets a new initial focus.");
            camera.targetTexture = null; texture.Release(); UnityEngine.Object.DestroyImmediate(texture);
        }
        // Select by actual usable/occupied land, excluding merely level-eligible clouded slots.
        foreach (LandSlotController slot in slots) { Set(slot, "runtimePlacementUnlocked", false); Set(slot, "currentLand", null); }
        Check(!map.TryGetUnlockedLandBounds(out _), "No usable land safely keeps fallback camera.");
        LandSlotController chosen = slots[0]; Set(chosen, "runtimeUnlocked", true);
        Check(!map.TryGetUnlockedLandBounds(out _), "Level eligibility without purchase/purification is excluded.");
        Set(chosen, "currentLand", ScriptableObject.CreateInstance<LandConfig>());
        Check(map.TryGetUnlockedLandBounds(out Bounds occupied) && Vector3.Distance(occupied.center, chosen.Collider.bounds.center) < .001f, "Existing occupied land remains a focus candidate.");
        chosen.gameObject.SetActive(false);
        Check(!map.TryGetUnlockedLandBounds(out _), "Inactive slots cannot distort focus bounds.");
        // Exercise actual map response integration, not only the framing helper.
        chosen.gameObject.SetActive(true);
        Set(map, "hasAuthoritativeCameraFocus", false);
        var response = new MapDataResponse { sceneId = 3, width = 100, height = 100, landSlots = new[] {
            new LandSlotStateResponse { positionX = chosen.GridPosition.x, positionY = chosen.GridPosition.y, levelUnlocked = true, placementUnlocked = true, unlockMode = "FREE" }
        } };
        map.ApplyRemoteMapData(response);
        Check(Get<bool>(map, "hasAuthoritativeCameraFocus") && Get<int>(map, "cameraFocusSceneId") == 3, "First real map response applies authoritative focus.");
    }
    private static void AssertFramed(Camera camera, Bounds bounds)
    {
        Vector3 center = camera.WorldToViewportPoint(bounds.center);
        Check(Mathf.Abs(center.x - .5f) < .22f && Mathf.Abs(center.y - .5f) < .22f, "Unlocked area stays near center within the original background boundary.");
        foreach (Vector3 point in new[] { bounds.min, bounds.max })
        {
            Vector3 viewport = camera.WorldToViewportPoint(point);
            Check(viewport.x >= .03f && viewport.x <= .97f && viewport.y >= .04f && viewport.y <= .96f, "Entire unlocked area fits with edge room.");
        }
        Bounds background = GameObject.Find("MapBackground").GetComponent<SpriteRenderer>().bounds;
        float halfHeight = camera.orthographicSize, halfWidth = halfHeight * camera.aspect;
        Check(camera.transform.position.x - halfWidth >= background.min.x - .001f
            && camera.transform.position.x + halfWidth <= background.max.x + .001f
            && camera.transform.position.y - halfHeight >= background.min.y - .001f
            && camera.transform.position.y + halfHeight <= background.max.y + .001f, "Original background covers every viewport corner.");
    }
    private static void Capture(Camera camera, string name)
    {
        Canvas.ForceUpdateCanvases(); camera.Render(); RenderTexture.active = camera.targetTexture;
        Texture2D image = new Texture2D(camera.targetTexture.width, camera.targetTexture.height, TextureFormat.RGB24, false);
        image.ReadPixels(new Rect(0, 0, image.width, image.height), 0, 0); image.Apply();
        File.WriteAllBytes(Path.Combine(output, name + ".png"), image.EncodeToPNG());
        RenderTexture.active = null; UnityEngine.Object.DestroyImmediate(image);
    }
    private static void Check(bool condition, string message) { if (!condition) throw new Exception(message); checks++; }
    private static object Invoke(object owner, string name, params object[] args) => owner.GetType().GetMethod(name, Members).Invoke(owner, args);
    private static void Set(object owner, string name, object value) => owner.GetType().GetField(name, Members).SetValue(owner, value);
    private static T Get<T>(object owner, string name) => (T)owner.GetType().GetField(name, Members).GetValue(owner);
    private static void Property(object owner, string name, object value) => owner.GetType().GetProperty(name, Members).SetValue(owner, value);
}
