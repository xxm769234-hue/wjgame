using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using TMPro;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public static class ValidateWorkTimeInteraction
{
    private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
    private const BindingFlags PrivateStatic = BindingFlags.Static | BindingFlags.NonPublic;
    private static int checks;
    private static ProductionWorkTimePanel panel;
    private static Camera camera;
    private static Canvas canvas;
    private static EventSystem events;
    private static RenderTexture target;
    private static string output;

    [Serializable] private sealed class Profile { public string outputDirectory; }

    public static void Run()
    {
        if (!File.Exists("ProjectSettings/WindowsRelease.json")) throw new BuildFailedException("Isolated PC project required.");
        Profile profile = JsonUtility.FromJson<Profile>(File.ReadAllText("ProjectSettings/WindowsRelease.json"));
        output = Path.Combine(Path.GetDirectoryName(profile.outputDirectory), "Checks");
        Directory.CreateDirectory(output);
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        events = new GameObject("Interaction Check Events", typeof(EventSystem)).GetComponent<EventSystem>();
        if (EventSystem.current == null) Invoke(events, "OnEnable");
        Check(EventSystem.current == events, "EventSystem registered for synchronous raycasts.");
        canvas = new GameObject("Interaction Check Canvas", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster)).GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        RectTransform viewport = (RectTransform)canvas.transform;
        viewport.pivot = Vector2.zero;
        viewport.position = Vector3.zero;
        camera = new GameObject("Interaction Check Camera", typeof(Camera)).GetComponent<Camera>();
        camera.enabled = false;
        camera.orthographic = true;
        camera.nearClipPlane = .1f;
        camera.farClipPlane = 100f;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(.22f, .27f, .31f);
        canvas.worldCamera = camera;
        GraphicRaycaster raycaster = canvas.GetComponent<GraphicRaycaster>();
        if (!RaycasterManager.GetRaycasters().Contains(raycaster)) RaycasterManager.GetRaycasters().Add(raycaster);
        Resize(new Vector2(1920, 1080));
        panel = new GameObject("Work Time Check", typeof(RectTransform)).AddComponent<ProductionWorkTimePanel>();
        Set(panel, "rootCanvas", canvas);
        Set(panel, "canvasRect", viewport);
        Invoke(panel, "BuildUi");
        ClearFuelRows();
        Invoke(panel, "OpenPopup");
        var fuel = new ProductionFuelResponse { itemId = 1, itemKey = "bread", itemName = "面包", ownedQuantity = 30, maxConsumableQuantity = 30, workSecondsPerItem = 60, configVersion = 1 };
        Set(panel, "workState", new ProductionWorkStateResponse { remainingWorkSeconds = 3600, maxWorkSeconds = 86400, productionRunning = true, fuels = new[] { fuel }, configVersion = 1 });
        Set(panel, "selectedFuel", fuel);
        Set(panel, "selectedQuantity", 15L);
        Refresh();
        Button confirm = Get<Button>(panel, "confirmButton");
        Check(confirm.interactable && Get<object>(panel, "workTimePreview") == null, "Confirm accepts a selection without requiring manual preview.");
        Check(Get<TMP_Text>(panel, "previewText").text.Contains("直接确认"), "UI explains direct confirmation.");
        foreach (Vector2 size in new[] { new Vector2(1280, 720), new Vector2(1920, 1080), new Vector2(2560, 1080), new Vector2(1440, 1080) })
        {
            Resize(size);
            Invoke(panel, "FitPopupToCanvas");
            Canvas.ForceUpdateCanvases();
            camera.Render();
            Vector2 center = RectTransformUtility.WorldToScreenPoint(camera, confirm.transform.position);
            List<RaycastResult> hits = Raycast(center);
            Check(hits.Count > 0 && hits[0].gameObject.GetComponentInParent<Button>() == confirm, "Confirm is the first click target at " + size);
            GameObject modal = Get<GameObject>(panel, "modalRoot");
            foreach (Vector2 point in new[] { new Vector2(2, 2), new Vector2(size.x - 2, 2), new Vector2(2, size.y - 2), size - Vector2.one * 2 })
            {
                hits = Raycast(point);
                Check(hits.Count > 0 && hits[0].gameObject == modal, "Full-screen blocker covers corner " + point);
                Check(GameplayPointerGuard.IsBlocked(point, 7), "Touch pointer blocked outside popup.");
            }
            Check(GameplayPointerGuard.IsBlocked(center), "Mouse pointer blocked over confirm.");
            Capture("work-time-" + (int)size.x + "x" + (int)size.y);
        }
        Set(panel, "workTimeRequestRunning", true);
        Refresh();
        Check(!confirm.interactable && confirm.GetComponentInChildren<TMP_Text>().text == "处理中…", "Busy confirmation disables duplicate clicks and shows progress.");
        ClearFuelRows();
        Invoke(panel, "ClosePopup");
        Check(ProductionWorkTimePanel.BlocksWorldInput, "In-flight request keeps modal open.");
        Set(panel, "workTimeRequestRunning", false);
        Refresh();
        LandSlotController land = new GameObject("Underlying Unpurified Land").AddComponent<LandSlotController>();
        Set(land, "runtimeUnlocked", true);
        Set(land, "runtimeRequiresPurification", true);
        Set(land, "runtimePurified", false);
        Set(land, "runtimePurificationAvailable", true);
        Check(land.IsPurificationAvailable, "Test land is eligible for purification.");
        Invoke(land, "OnMouseDown");
        Check(Get<int>(land, "purificationPanelOpenedFrame") == -1 && LandSlotPurchasePanel.Instance == null, "Modal prevents opening underlying purification panel.");
        MapCameraController map = camera.gameObject.AddComponent<MapCameraController>();
        Set(map, "dragging", true);
        Invoke(map, "Update");
        Check(!Get<bool>(map, "dragging"), "Opening modal stops map drag.");
        ClearFuelRows();
        Invoke(panel, "ClosePopup");
        Check(!Get<GameObject>(panel, "modalRoot").activeSelf && ProductionWorkTimePanel.BlocksWorldInput, "Closing click remains blocked for its frame.");
        typeof(ProductionWorkTimePanel).GetField("blockedThroughFrame", PrivateStatic).SetValue(null, Time.frameCount - 1);
        Check(!ProductionWorkTimePanel.BlocksWorldInput && !GameplayPointerGuard.IsBlocked(new Vector2(2, 2)), "Modal releases world input next frame.");
        Image control = new GameObject("Normal UI Control", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        control.transform.SetParent(viewport, false);
        control.rectTransform.anchorMin = control.rectTransform.anchorMax = Vector2.one * .5f;
        control.rectTransform.sizeDelta = new Vector2(200, 100);
        Canvas.ForceUpdateCanvases();
        camera.Render();
        Vector2 uiPoint = RectTransformUtility.WorldToScreenPoint(camera, control.transform.position);
        Check(!events.IsPointerOverGameObject(), "Legacy pointer state is empty before input update.");
        Check(GameplayPointerGuard.IsBlocked(uiPoint) && GameplayPointerGuard.IsBlocked(uiPoint, 9), "Synchronous UI raycast blocks mouse and touch before EventSystem update.");
        control.gameObject.SetActive(false);
        BoxCollider world = new GameObject("World Physics Hit", typeof(BoxCollider)).GetComponent<BoxCollider>();
        world.transform.position = new Vector3(viewport.rect.width * .5f, viewport.rect.height * .5f, 1f);
        world.size = new Vector3(300, 300, 1);
        Physics.SyncTransforms();
        PhysicsRaycaster physics = camera.gameObject.AddComponent<PhysicsRaycaster>();
        if (!RaycasterManager.GetRaycasters().Contains(physics)) RaycasterManager.GetRaycasters().Add(physics);
        Check(Raycast(uiPoint).Exists(hit => hit.gameObject == world.gameObject), "World physics test has an actual raycast hit.");
        Check(!GameplayPointerGuard.IsBlocked(uiPoint), "World physics hit alone does not block gameplay.");
        File.WriteAllText(Path.Combine(output, "work-time-interaction.json"), "{\"passed\":true,\"checks\":" + checks + ",\"resolutions\":4,\"liveAccountConsumption\":false}");
        Debug.Log("[WorkTimeInteraction] PASS " + checks + " checks; button, full-screen blocker, purification, drag, mouse and touch raycasts.");
    }

    private static void Resize(Vector2 size)
    {
        ((RectTransform)canvas.transform).sizeDelta = size;
        camera.targetTexture = null;
        if (target != null) { target.Release(); UnityEngine.Object.DestroyImmediate(target); }
        target = new RenderTexture((int)size.x, (int)size.y, 24);
        target.Create();
        camera.targetTexture = target;
        camera.transform.position = new Vector3(size.x * .5f, size.y * .5f, -10f);
        camera.orthographicSize = size.y * .5f;
        camera.aspect = size.x / size.y;
    }

    private static void Capture(string name)
    {
        RenderTexture.active = target;
        Texture2D texture = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
        texture.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
        texture.Apply();
        File.WriteAllBytes(Path.Combine(output, name + ".png"), texture.EncodeToPNG());
        RenderTexture.active = null;
        UnityEngine.Object.DestroyImmediate(texture);
    }

    private static List<RaycastResult> Raycast(Vector2 position)
    {
        var hits = new List<RaycastResult>();
        events.RaycastAll(new PointerEventData(events) { position = position }, hits);
        return hits;
    }

    private static void ClearFuelRows()
    {
        Transform content = Get<RectTransform>(panel, "fuelContent");
        while (content.childCount > 0) UnityEngine.Object.DestroyImmediate(content.GetChild(0).gameObject);
    }

    private static void Refresh() { ClearFuelRows(); Invoke(panel, "RefreshUi"); }
    private static void Set(object instance, string field, object value) { instance.GetType().GetField(field, PrivateInstance).SetValue(instance, value); }
    private static T Get<T>(object instance, string field) { return (T)instance.GetType().GetField(field, PrivateInstance).GetValue(instance); }
    private static void Invoke(object instance, string method) { instance.GetType().GetMethod(method, PrivateInstance).Invoke(instance, null); }
    private static void Check(bool condition, string message)
    {
        checks++;
        if (!condition) throw new BuildFailedException(message);
    }
}
