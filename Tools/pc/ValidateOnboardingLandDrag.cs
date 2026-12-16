using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public static class ValidateOnboardingLandDrag
{
    private const BindingFlags Members = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    private static int checks;
    private static string output;
    private static double deadline;
    private static readonly Dictionary<string, string> stringPrefs = new Dictionary<string, string>();
    private static readonly Dictionary<string, int?> intPrefs = new Dictionary<string, int?>();
    [Serializable] private sealed class Profile { public string outputDirectory; }
    [Serializable] private sealed class Report { public bool passed; public int checks; public int pointerTypes = 2; public int resolutions = 4; public bool liveAccountActions; public string error; }
    public static void Run()
    {
        output = Path.Combine(Path.GetDirectoryName(JsonUtility.FromJson<Profile>(File.ReadAllText("ProjectSettings/WindowsRelease.json")).outputDirectory), "Checks");
        Directory.CreateDirectory(output);
        foreach (string key in new[] { "actionKey", "targetKey", "sceneCode", "stepCode", "landConfigId", "playerLandId", "playerBuildingId", "buildingConfigId" })
        {
            string full = "weijun.onboarding." + key;
            stringPrefs[full] = PlayerPrefs.HasKey(full) ? PlayerPrefs.GetString(full) : null;
        }
        foreach (string key in new[] { "inputLocked", "targetOnly", "slotId" })
        {
            string full = "weijun.onboarding." + key;
            intPrefs[full] = PlayerPrefs.HasKey(full) ? PlayerPrefs.GetInt(full) : (int?)null;
        }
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
        try { Check(Application.isPlaying, "Entered isolated play mode"); Validate(); Finish(null); }
        catch (Exception error) { Finish(error); }
    }
    private static void Validate()
    {
        Camera camera = new GameObject("Drag Camera", typeof(Camera)).GetComponent<Camera>();
        camera.tag = "MainCamera"; camera.enabled = false; camera.orthographic = true;
        camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.42f, .49f, .45f);
        camera.nearClipPlane = .1f; camera.farClipPlane = 100f;
        Canvas canvas = new GameObject("Drag Canvas", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster)).GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace; canvas.worldCamera = camera;
        RectTransform root = (RectTransform)canvas.transform;
        EventSystem events = new GameObject("Drag Events", typeof(EventSystem)).GetComponent<EventSystem>();
        MapManager map = new GameObject("Map").AddComponent<MapManager>();
        map.enabled = false; // No Start/Connect or real account state.
        Set(map, "mapSize", new Vector2Int(4000, 4000)); Set(map, "gridOriginWorld", new Vector2(-2000, -2000));
        BuildManager builder = new GameObject("Build").AddComponent<BuildManager>(); builder.enabled = false;
        Set(builder, "worldCamera", camera);
        Set(builder, "landPreviewPrefab", AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/Land/landpreview.prefab"));
        GameObject panelObject = new GameObject("Build Panel Fixture", typeof(RectTransform), typeof(Image));
        panelObject.SetActive(false); panelObject.transform.SetParent(root, false);
        RectTransform panelRect = (RectTransform)panelObject.transform;
        panelRect.sizeDelta = new Vector2(310, 330); panelObject.GetComponent<Image>().color = new Color(.88f, .79f, .62f);
        BuildPanelController panel = panelObject.AddComponent<BuildPanelController>();
        Set(panel, "buildPanel", panelRect); Set(panel, "landDragItemContainer", panelRect);
        Set(panel, "landDragItemPrefab", AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/Land/landitem.prefab").GetComponent<LandDragItem>());
        panelObject.SetActive(true); panel.enabled = false;
        var wood = Get<SpriteRenderer>(panel, "sidebarWoodRenderer"); if (wood != null) wood.gameObject.SetActive(false);
        ScrollRect scroll = new GameObject("Drag Scroll", typeof(RectTransform), typeof(ScrollRect)).GetComponent<ScrollRect>();
        scroll.transform.SetParent(panelRect, false); ((RectTransform)scroll.transform).sizeDelta = new Vector2(260, 260);
        RectTransform viewport = new GameObject("Viewport", typeof(RectTransform), typeof(Image), typeof(RectMask2D)).GetComponent<RectTransform>();
        viewport.SetParent(scroll.transform, false); viewport.sizeDelta = new Vector2(250, 240); viewport.GetComponent<Image>().color = Color.clear;
        RectTransform content = new GameObject("Content", typeof(RectTransform)).GetComponent<RectTransform>();
        content.SetParent(viewport, false); content.anchorMin = content.anchorMax = new Vector2(.5f, 1f);
        content.pivot = new Vector2(.5f, 1f); content.sizeDelta = new Vector2(228, 1224);
        scroll.viewport = viewport; scroll.content = content; scroll.horizontal = false; scroll.vertical = true;
        RectTransform runtimeItems = new GameObject("Runtime Land Drag Items", typeof(RectTransform)).GetComponent<RectTransform>();
        runtimeItems.SetParent(content, false);
        Set(panel, "runtimeLandItemRoot", runtimeItems);
        LandConfig[] configs = new LandConfig[8];
        for (int i = 0; i < configs.Length; i++)
        {
            configs[i] = ScriptableObject.CreateInstance<LandConfig>(); configs[i].landId = i + 1;
            configs[i].landName = i == 6 ? "农场地块" : "其他地块"; configs[i].canPlace = true; configs[i].backendLandType = "GRASSLAND";
        }
        panel.SetRemoteAvailableLands(configs);
        LandDragItem item = Get<List<LandDragItem>>(panel, "runtimeLandItems")[6];
        Type managerType = Type.GetType("PlayerOnboardingManager, WeijunGameProject", true);
        GameObject owner = new GameObject("Guide Fixture"); owner.SetActive(false);
        Component guide = owner.AddComponent(managerType); ((Behaviour)guide).enabled = false; owner.SetActive(true);
        Invoke(guide, "EnsureOverlay");
        GameObject overlay = Get<GameObject>(guide, "overlayObject"); overlay.SetActive(true);
        Canvas guideCanvas = overlay.GetComponentInParent<Canvas>(); guideCanvas.GetComponent<CanvasScaler>().enabled = false;
        guideCanvas.renderMode = RenderMode.WorldSpace; guideCanvas.worldCamera = camera;
        ((RectTransform)guideCanvas.transform).localScale = Vector3.one;
        guideCanvas.transform.position = Vector3.zero;
        Invoke(guide, "UseCompactPanelLayout", new Vector2(520, 220));
        Get<TMP_Text>(guide, "titleText").text = "建造农场";
        Invoke(guide, "SetContentText", "按住农场地块的颜料罐，拖到左侧发光空地上松开。");
        Type stepType = managerType.GetNestedType("OnboardingStepData", BindingFlags.NonPublic);
        const string stepJson = "{\"stepCode\":\"PLACE_FARM_LAND\",\"actionKey\":\"PLACE_LAND\",\"presentationType\":\"SPOTLIGHT\",\"inputMode\":\"ALLOW_TARGET_ONLY\"}";
        object step = JsonUtility.FromJson(stepJson, stepType);
        var bridge = new GameObject("Drag Bridge").AddComponent<PlayerOnboardingGameplayBridge>(); bridge.enabled = false;
        typeof(PlayerOnboardingGameplayBridge).GetField("_instance", Members).SetValue(null, bridge);
        Set(bridge, "_step", JsonUtility.FromJson(stepJson, typeof(PlayerOnboardingGameplayBridge).GetNestedType("Step", BindingFlags.NonPublic)));
        RectTransform destination = new GameObject("Drop Area", typeof(RectTransform), typeof(Image)).GetComponent<RectTransform>();
        destination.SetParent(root, false); destination.sizeDelta = new Vector2(140, 100);
        destination.GetComponent<Image>().color = new Color(1, .85f, .35f, .5f); destination.GetComponent<Image>().raycastTarget = false;
        Set(bridge, "_worldTarget", destination); Set(bridge, "_worldTargetClickable", false);
        LandSlotController slot = Slot(1), wrongSlot = Slot(2); wrongSlot.transform.position = new Vector3(-300, -200, 0);
        foreach (Vector2 size in new[] { new Vector2(1280, 720), new Vector2(1920, 1080), new Vector2(2560, 1080), new Vector2(1440, 1080) })
        {
            if (camera.targetTexture != null) { camera.targetTexture.Release(); UnityEngine.Object.Destroy(camera.targetTexture); }
            camera.targetTexture = new RenderTexture((int)size.x, (int)size.y, 24); camera.targetTexture.Create();
            camera.transform.position = new Vector3(0, 0, -10); camera.orthographicSize = size.y / 2; camera.aspect = size.x / size.y;
            root.sizeDelta = size; ((RectTransform)guideCanvas.transform).sizeDelta = size;
            panelRect.anchoredPosition = new Vector2(size.x / 2 - 170, 80); destination.anchoredPosition = new Vector2(-180, 80);
            slot.transform.position = destination.position; content.anchoredPosition = Vector2.zero;
            Canvas.ForceUpdateCanvases();
            RectTransform source = panel.FindLandItem(7);
            Check(source != null && source.name == "Paint Can Guide Target", "Resolved can instead of card at " + size);
            Bounds visible = RectTransformUtility.CalculateRelativeRectTransformBounds(viewport, source);
            Check(visible.min.y >= viewport.rect.yMin - 1 && visible.max.y <= viewport.rect.yMax + 1, "Offscreen seventh can scrolled into view");
            Set(guide, "resolvedTarget", source); Check((bool)Invoke(guide, "ApplyTargetPresentation", step, true), "Guide resolved both targets");
            Invoke(guide, "SetBackdrop", false, Color.clear); Canvas.ForceUpdateCanvases(); camera.Render();
            Image highlight = Get<Image>(guide, "targetHighlight");
            Check(highlight.rectTransform.rect.width < 125 && highlight.rectTransform.rect.height < 125, "Highlight hugs paint can: " + highlight.rectTransform.rect);
            foreach (Vector2 corner in new[] { new Vector2(2, 2), new Vector2(size.x - 2, 2), new Vector2(2, size.y - 2), size - Vector2.one * 2 })
                Check(Raycast(events, corner).name.StartsWith("InputBlocker"), "Shade covers screen corner " + corner);
            var panelCorners = new Vector3[4];
            Get<RectTransform>(guide, "panelRect").GetWorldCorners(panelCorners);
            foreach (Vector3 corner in panelCorners)
            {
                Vector3 screen = camera.WorldToScreenPoint(corner);
                Check(screen.x >= 0 && screen.x <= size.x && screen.y >= 0 && screen.y <= size.y, "Instruction panel stays on screen");
            }
            Vector2 press = RectTransformUtility.WorldToScreenPoint(camera, source.TransformPoint(source.rect.center));
            Vector2 drop = camera.WorldToScreenPoint(slot.CenterWorld), gap = Vector2.Lerp(press, drop, .5f);
            Check(Raycast(events, gap).name.StartsWith("InputBlocker"), "Gap stays shaded and blocks new clicks");
            foreach (int pointerId in new[] { -1, 7 })
            {
                PlayerPrefs.SetInt("weijun.onboarding.inputLocked", 0); PlayerPrefs.SetInt("weijun.onboarding.targetOnly", 1);
                PlayerPrefs.SetInt("weijun.onboarding.slotId", 1); PlayerPrefs.SetString("weijun.onboarding.landConfigId", "7");
                PlayerPrefs.SetString("weijun.onboarding.playerLandId", "0"); PlayerPrefs.SetString("weijun.onboarding.playerBuildingId", "0");
                GameObject hit = Raycast(events, press), captured = ExecuteEvents.GetEventHandler<IDragHandler>(hit);
                Check(captured == item.gameObject, "Can raycast selects actual drag owner, pointer " + pointerId);
                var data = new PointerEventData(events) { pointerId = pointerId, button = PointerEventData.InputButton.Left, position = press, pressPosition = press, pointerDrag = captured };
                ExecuteEvents.ExecuteHierarchy(hit, data, ExecuteEvents.pointerDownHandler);
                ExecuteEvents.Execute(captured, data, ExecuteEvents.initializePotentialDrag);
                ExecuteEvents.Execute(captured, data, ExecuteEvents.beginDragHandler); data.dragging = true;
                LandPreview preview = Get<LandPreview>(item, "preview");
                Check(preview != null && builder.IsBuildMode, "Begin drag creates preview");
                panel.SetRemoteAvailableLands(configs);
                Check(Get<List<LandDragItem>>(panel, "runtimeLandItems")[6] == item && Get<LandPreview>(item, "preview") == preview, "Refresh keeps captured owner and preview");
                for (int segment = 1; segment <= 8; segment++)
                {
                    data.position = Vector2.Lerp(press, drop, segment / 8f); ExecuteEvents.Execute(captured, data, ExecuteEvents.dragHandler);
                    Vector3 expected = camera.ScreenToWorldPoint(new Vector3(data.position.x, data.position.y, 10));
                    Check(Vector2.Distance(preview.transform.position, expected) < .01f, "Captured drag follows event through shade, segment " + segment);
                }
                data.position = camera.WorldToScreenPoint(wrongSlot.CenterWorld); ExecuteEvents.Execute(captured, data, ExecuteEvents.dragHandler);
                Check(Get<LandSlotController>(preview, "currentSlot") == null, "Other slot rejected");
                data.position = drop + new Vector2(10, 0); ExecuteEvents.Execute(captured, data, ExecuteEvents.dragHandler);
                Check(Get<LandSlotController>(preview, "currentSlot") == slot, "Correct slot recognized by physics");
                ExecuteEvents.Execute(captured, new PointerEventData(events) { pointerId = pointerId + 20, position = Vector2.zero }, ExecuteEvents.endDragHandler);
                Check(Get<LandPreview>(item, "preview") == preview, "Second pointer cannot release drag");
                var backendHandler = (Action<LandSlotController, LandConfig>)Delegate.CreateDelegate(typeof(Action<LandSlotController, LandConfig>), builder, typeof(BuildManager).GetMethod("HandlePlacementRequested", Members));
                preview.PlacementRequested -= backendHandler;
                int submissions = 0;
                preview.PlacementRequested += (landSlot, landConfig) => { Check(landSlot == slot && landConfig.landId == 7, "Correct business request"); submissions++; };
                data.position = drop; ExecuteEvents.Execute(captured, data, ExecuteEvents.endDragHandler); ExecuteEvents.Execute(captured, data, ExecuteEvents.endDragHandler);
                Check(submissions == 1 && Get<LandPreview>(item, "preview") == null, "Release submits once"); builder.ExitBuild();
                Check(builder.BeginDrag(configs[0]) == null, "Wrong config cannot begin guided drag");
            }
            var cancelData = new PointerEventData(events) { pointerId = 9, position = press };
            item.OnBeginDrag(cancelData);
            Check(builder.IsBuildMode, "Cancellation fixture begins drag");
            item.gameObject.SetActive(false);
            Check(!builder.IsBuildMode && Get<LandPreview>(item, "preview") == null, "Disabling item cancels and clears preview");
            item.gameObject.SetActive(true);
            item.OnBeginDrag(cancelData);
            PlayerPrefs.SetInt("weijun.onboarding.inputLocked", 1);
            item.OnEndDrag(cancelData);
            Check(!builder.IsBuildMode && Get<LandPreview>(item, "preview") == null, "Lock during drag cancels cleanly on release");
            PlayerPrefs.SetInt("weijun.onboarding.inputLocked", 0);
            PlayerPrefs.SetInt("weijun.onboarding.targetOnly", 0);
            LandPreview normal = builder.BeginDrag(configs[0]);
            Check(normal != null, "Normal gameplay accepts other land types");
            normal.Cancel();
            // All cases execute within one editor update. Hide pending Destroy()
            // previews before the screenshot; Unity removes them at frame end.
            foreach (LandPreview pending in UnityEngine.Object.FindObjectsByType<LandPreview>(FindObjectsSortMode.None))
                pending.gameObject.SetActive(false);
            RenderTexture.active = camera.targetTexture; camera.Render();
            Texture2D screenshot = new Texture2D((int)size.x, (int)size.y, TextureFormat.RGB24, false);
            screenshot.ReadPixels(new Rect(0, 0, size.x, size.y), 0, 0); screenshot.Apply();
            File.WriteAllBytes(Path.Combine(output, "land-drag-" + (int)size.x + "x" + (int)size.y + ".png"), screenshot.EncodeToPNG());
            RenderTexture.active = null; UnityEngine.Object.Destroy(screenshot);
        }
    }
    private static LandSlotController Slot(int id)
    {
        var slot = new GameObject("Drop Slot " + id, typeof(PolygonCollider2D)).AddComponent<LandSlotController>(); slot.enabled = false; Set(slot, "slotId", id);
        var polygon = slot.GetComponent<PolygonCollider2D>();
        polygon.points = new[] { new Vector2(-70, -50), new Vector2(70, -50), new Vector2(70, 50), new Vector2(-70, 50) }; Set(slot, "polygonCollider", polygon); return slot;
    }
    private static GameObject Raycast(EventSystem events, Vector2 point)
    {
        var hits = new List<RaycastResult>(); events.RaycastAll(new PointerEventData(events) { position = point }, hits);
        Check(hits.Count > 0, "Raycast hit at " + point); return hits[0].gameObject;
    }
    private static void Finish(Exception error)
    {
        foreach (var pair in stringPrefs) { if (pair.Value == null) PlayerPrefs.DeleteKey(pair.Key); else PlayerPrefs.SetString(pair.Key, pair.Value); }
        foreach (var pair in intPrefs) { if (!pair.Value.HasValue) PlayerPrefs.DeleteKey(pair.Key); else PlayerPrefs.SetInt(pair.Key, pair.Value.Value); }
        File.WriteAllText(Path.Combine(output, "onboarding-land-drag-check.json"), JsonUtility.ToJson(new Report { passed = error == null, checks = checks, error = error?.ToString() ?? "" }, true));
        if (error == null) Debug.Log("[LandDrag] PASS " + checks); else Debug.LogException(error); EditorApplication.Exit(error == null ? 0 : 1);
    }
    private static void Check(bool condition, string message) { if (!condition) throw new Exception(message); checks++; }
    private static object Invoke(object owner, string method, params object[] arguments) => owner.GetType().GetMethod(method, Members).Invoke(owner, arguments);
    private static void Set(object owner, string field, object value) => owner.GetType().GetField(field, Members).SetValue(owner, value);
    private static T Get<T>(object owner, string field) => (T)owner.GetType().GetField(field, Members).GetValue(owner);
}
