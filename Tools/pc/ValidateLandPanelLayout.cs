using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public static class ValidateLandPanelLayout
{
    private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private static readonly List<string> Checks = new List<string>();
    [Serializable] private sealed class Profile { public string outputDirectory; }
    [Serializable] private sealed class Report { public bool passed; public bool liveAccountActions; public string[] checks; public string error; }

    public static void Run()
    {
        string output = Path.Combine(Path.GetDirectoryName(JsonUtility.FromJson<Profile>(File.ReadAllText("ProjectSettings/WindowsRelease.json")).outputDirectory), "Checks");
        Directory.CreateDirectory(output);
        Exception failure = null;
        try { VerifySolver(); VerifyPanel(output); }
        catch (Exception error) { failure = error; Debug.LogException(error); }
        File.WriteAllText(Path.Combine(output, "land-panel-layout-check.json"), JsonUtility.ToJson(new Report
            { passed = failure == null, checks = Checks.ToArray(), error = failure?.ToString() ?? "" }, true));
        if (failure != null) throw failure;
        Debug.Log("[LandPanelLayout] PASS " + Checks.Count);
    }

    public static void RunRelatedChecks()
    {
        ValidateBuildingProduction.Run();
        ValidateConstructionGuideFocus.Run();
    }

    public static void RunAll()
    {
        Run();
        RunRelatedChecks();
    }

    private static void VerifySolver()
    {
        var random = new System.Random(1208);
        for (int fixture = 0; fixture < 100; fixture++)
        {
            Rect safe = new Rect(12, 20, 900 + fixture, 500);
            var obstacles = new List<Rect>();
            for (int index = 0; index < 10; index++) obstacles.Add(new Rect(random.Next(-50, 1000), random.Next(-30, 540), random.Next(10, 150), random.Next(10, 110)));
            bool found = LandPanelPlacement.TryPlace(safe, new Vector2(700, 394), new Vector2(800, 400), obstacles, out Rect panel);
            Check(found, "A free area exists for scattered HUD " + fixture);
            Check(Contains(safe, panel), "Panel remains inside safe area " + fixture);
            Check(Mathf.Abs(panel.width / panel.height - 700f / 394f) < .001f, "Uniform scaling " + fixture);
            foreach (Rect obstacle in obstacles) Check(!Overlaps(panel, obstacle), "No button intersection " + fixture);
        }
        Check(!LandPanelPlacement.TryPlace(new Rect(0, 0, 100, 100), new Vector2(70, 40), Vector2.zero,
            new[] { new Rect(-1, -1, 102, 102) }, out _), "Fully blocked area safely declines placement");
    }

    private static void VerifyPanel(string output)
    {
        var scene = EditorSceneManager.OpenScene("Assets/_Project/Scenes/Simulation management mode.unity");
        LandInfoPanel template = Resources.FindObjectsOfTypeAll<LandInfoPanel>().Single(value => value.gameObject.scene == scene);
        foreach (var root in scene.GetRootGameObjects()) root.SetActive(false);
        var camera = new GameObject("Panel camera").AddComponent<Camera>();
        camera.orthographic = true; camera.transform.position = new Vector3(0, 0, -1000); camera.farClipPlane = 2000;
        camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.26f, .32f, .24f);
        Canvas canvas = CreateCanvas("Land panel canvas", camera, 0);
        var panel = UnityEngine.Object.Instantiate(template, canvas.transform);
        panel.gameObject.SetActive(true);
        Invoke(panel, "Awake"); panel.enabled = false; panel.gameObject.SetActive(true);
        var slot = new GameObject("Offline grassland").AddComponent<LandSlotController>();
        slot.enabled = false;
        slot.SetSimulationShapeSprite(Resources.Load<Sprite>("SimulationLandShapes/1"), Vector3.zero);
        slot.ApplyRemoteLand(RuntimeConfigFactory.ResolveLand(new LandTileResponse { landId = 1, landName = "草原牧场地块", landType = "GRASSLAND" }),
            new LandTileResponse { playerLandId = 1, landId = 1 });
        var building = ScriptableObject.CreateInstance<BuildingConfig>();
        building.buildingName = "牧场"; building.buildingType = "RANCH"; building.maxLevel = 3;
        slot.ApplyRemoteBuilding(building, new BuildingResponse { playerBuildingId = 1, level = 2, status = "COMPLETED" });
        slot.ReplaceRemoteProductions(new[] { new ProductionResponse { playerBuildingId = 1, itemId = 1, itemKey = "meat", itemName = "肉",
            baseProduceAmount = 130, produceAmount = 195, npcProduceBonusRate = .5f, storedAmount = 195, storageCapacity = 1000,
            canCollect = true, produceIntervalSeconds = 180, settledNpc = new SettledNpcResponse { npcId = 3, playerNpcId = 3, npcCode = "Npc_3", name = "岑岳", produceBonusRate = .5f } } });
        Set(panel, "current", slot);
        Get<TMP_Text>(panel, "nameText").text = "草原牧场地块";
        Invoke(panel, "RefreshPreviewImages", slot);
        Invoke(panel, "RefreshBuildingStatus"); Invoke(panel, "RefreshProductionStatus"); Invoke(panel, "RefreshNpcStatus");
        foreach (Renderer renderer in slot.GetComponentsInChildren<Renderer>()) renderer.enabled = false;
        Check(Get<Image>(panel, "panelImage").sprite.name == "LandInfoPanelProduction", "Single production card used by actual scene panel");
        foreach (string field in new[] { "descText", "levelText", "npcText" })
        {
            TMP_Text text = Get<TMP_Text>(panel, field);
            Check(text == null || !text.gameObject.activeInHierarchy, "Removed field stays hidden: " + field);
        }
        Check(Get<Button>(panel, "recipeButton") == null, "Recipe button is not created");
        Check(panel.transform.Find("Resident Stamp") == null && !panel.transform.Find("Terrain Type Stamp").gameObject.activeSelf, "Removed cards have no leftover icons");
        RectTransform rows = Get<RectTransform>(panel, "productionRowsHost");
        string productionLabels = string.Join("\n", rows.GetComponentsInChildren<TMP_Text>().Select(text => text.text));
        Check(productionLabels.Contains("195") && productionLabels.Contains("增产 65"), "Actual production and resident bonus remain visible");
        Canvas hud = CreateCanvas("Separate navigation canvas", camera, 220);
        Type navigationType = Type.GetType("BuildSceneHomeNavigation, WeijunGameProject", true);
        Component navigation = new GameObject("Offline navigation").AddComponent(navigationType);
        Set(navigation, "navigationRoot", (RectTransform)hud.transform);
        Set(navigation, "nextVerticalShortcutTop", 152f);
        var buttons = new List<Button>();
        string[] labels = { "任务", "仓库", "商店", "邮件", "公告", "设置" };
        for (int index = 0; index < labels.Length; index++)
        {
            Button button = new GameObject(labels[index], typeof(RectTransform), typeof(Image), typeof(Button)).GetComponent<Button>();
            Invoke(navigation, "MoveShortcut", button, labels[index], true, index, labels[index], (Vector2?)new Vector2(96, 108));
            buttons.Add(button);
        }
        navigationType.GetMethod("ArrangeTopRightShortcuts", Flags).Invoke(null, new object[] { buttons[3], buttons[4], buttons[5] });
        Button back = CreateHudButton(hud.transform, "返回主页", new Vector2(160, 52), new Vector2(110, 54));
        Button work = CreateHudButton(hud.transform, "补充工时", new Vector2(160, 52), new Vector2(300, 54));
        buttons.Add(back); buttons.Add(work);
        var events = new GameObject("Layout events").AddComponent<EventSystem>();
        var obstacles = new List<Rect>();
        foreach (Vector2Int size in new[] { new Vector2Int(768, 447), new Vector2Int(960, 540), new Vector2Int(800, 600),
            new Vector2Int(1280, 720), new Vector2Int(1920, 1080), new Vector2Int(2340, 1080) })
        {
            var target = new RenderTexture(size.x, size.y, 24); camera.targetTexture = target;
            camera.orthographicSize = size.y * .5f; camera.aspect = size.x / (float)size.y;
            ((RectTransform)canvas.transform).sizeDelta = size;
            float hudScale = Mathf.Sqrt(size.x / 1920f * size.y / 1080f);
            hud.transform.localScale = Vector3.one * hudScale;
            ((RectTransform)hud.transform).sizeDelta = (Vector2)size / hudScale;
            var safe = new Rect(0, 0, size.x, size.y);
            Canvas.ForceUpdateCanvases();
            Invoke(panel, "PositionInScreenArea", slot, safe);
            Canvas.ForceUpdateCanvases(); camera.Render();
            Rect bounds = LandPanelPlacement.ScreenBounds((RectTransform)panel.transform, camera);
            LandPanelPlacement.CollectButtonBounds((RectTransform)panel.transform, obstacles, 0);
            Check(Contains(safe, bounds), size + " whole panel remains on screen");
            Check(bounds.width > size.x * .54f, size + " panel remains readable");
            foreach (Rect obstacle in obstacles) Check(!Overlaps(bounds, obstacle), size + " panel avoids external button");
            foreach (Button button in buttons)
            {
                Rect buttonBounds = LandPanelPlacement.ScreenBounds((RectTransform)button.transform, camera);
                var hits = new List<RaycastResult>(); events.RaycastAll(new PointerEventData(events) { position = buttonBounds.center }, hits);
                Check(hits.Count > 0 && ExecuteEvents.GetEventHandler<IPointerClickHandler>(hits[0].gameObject) == button.gameObject,
                    size + " external button independently clickable: " + button.name);
            }
            foreach (TMP_Text text in rows.GetComponentsInChildren<TMP_Text>())
            {
                text.ForceMeshUpdate();
                Check(Mathf.Abs(text.transform.lossyScale.x - text.transform.lossyScale.y) < .001f, size + " text is not stretched");
                Check(!text.isTextTruncated, size + " production label fits: " + text.name);
            }
            Check(rows.rect.width > 280f, size + " merged information card remains wide");
            ScrollRect productionScroll = rows.GetComponent<ScrollRect>();
            Check(productionScroll.content.rect.height <= productionScroll.viewport.rect.height, size + " single product fits without scrolling");
            Button close = Get<Button>(panel, "closeButton");
            var closeHits = new List<RaycastResult>(); events.RaycastAll(new PointerEventData(events)
                { position = LandPanelPlacement.ScreenBounds((RectTransform)close.transform, camera).center }, closeHits);
            Check(closeHits.Count > 0 && ExecuteEvents.GetEventHandler<IPointerClickHandler>(closeHits[0].gameObject) == close.gameObject, size + " close button accessible");
            Save(camera, target, Path.Combine(output, "land-panel-" + size.x + "x" + size.y + ".png"));
            Rect stable = bounds;
            var followCanvas = CreateCanvas("Following tutorial canvas", camera, 1000);
            followCanvas.gameObject.SetActive(false);
            followCanvas.gameObject.AddComponent(Type.GetType("PlayerOnboardingManager, WeijunGameProject", true));
            ((RectTransform)followCanvas.transform).sizeDelta = size;
            followCanvas.gameObject.SetActive(true);
            var followButton = CreateHudButton(followCanvas.transform, "Tutorial Skip", new Vector2(150, 44), Vector2.zero);
            foreach (Behaviour behaviour in followCanvas.GetComponents<Behaviour>())
                if (behaviour.GetType().Name == "PlayerOnboardingManager") { behaviour.enabled = false; ((MonoBehaviour)behaviour).StopAllCoroutines(); }
            for (int frame=0; frame<30; frame++)
            {
                var r=(RectTransform)followButton.transform; r.anchorMin=r.anchorMax=new Vector2(.5f,.5f);
                Rect current=LandPanelPlacement.ScreenBounds((RectTransform)panel.transform,camera);
                r.position=camera.ScreenToWorldPoint(new Vector3(current.center.x,current.yMin+30,1000));
                Canvas.ForceUpdateCanvases();
                Invoke(panel, "PositionInScreenArea", slot, safe);
                Rect next=LandPanelPlacement.ScreenBounds((RectTransform)panel.transform,camera);
                Check(Vector2.Distance(stable.center,next.center)<.01f && Vector2.Distance(stable.size,next.size)<.01f,
                    size + " moving follower tutorial never moves or rescales the building panel, frame " + frame);
            }
            UnityEngine.Object.DestroyImmediate(followCanvas.gameObject);
            Invoke(panel, "PositionInScreenArea", slot, safe);
            Check(Vector2.Distance(stable.center, LandPanelPlacement.ScreenBounds((RectTransform)panel.transform, camera).center) < .01f, size + " repeated placement is stable");
            Invoke(panel, "PositionInScreenArea", slot, new Rect(30, 20, size.x - 60, size.y - 40));
            Check(Contains(new Rect(30, 20, size.x - 60, size.y - 40), LandPanelPlacement.ScreenBounds((RectTransform)panel.transform, camera)), size + " safe area respected");
            camera.targetTexture = null; RenderTexture.active = null; UnityEngine.Object.DestroyImmediate(target);
        }
    }

    private static Canvas CreateCanvas(string name, Camera camera, int order)
    {
        Canvas canvas = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster)).GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace; canvas.worldCamera = camera; canvas.sortingOrder = order;
        GraphicRaycaster raycaster = canvas.GetComponent<GraphicRaycaster>();
        if (!RaycasterManager.GetRaycasters().Contains(raycaster)) RaycasterManager.GetRaycasters().Add(raycaster);
        return canvas;
    }

    private static Button CreateHudButton(Transform parent, string title, Vector2 size, Vector2 position)
    {
        Button button = new GameObject(title, typeof(RectTransform), typeof(Image), typeof(Button)).GetComponent<Button>();
        button.transform.SetParent(parent, false); button.GetComponent<Image>().color = new Color(.7f, .45f, .2f);
        var rect = (RectTransform)button.transform; rect.anchorMin = rect.anchorMax = Vector2.zero; rect.sizeDelta = size; rect.anchoredPosition = position;
        TMP_Text label = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TMP_Text>();
        label.transform.SetParent(rect, false); label.rectTransform.sizeDelta = size;
        label.text = title; label.font = RuntimeFontAssetProvider.Resolve(); label.fontSize = 20; label.alignment = TextAlignmentOptions.Center; label.raycastTarget = false;
        return button;
    }

    private static void Save(Camera camera, RenderTexture target, string path)
    {
        camera.Render(); RenderTexture.active = target;
        var image = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
        image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0); image.Apply(); File.WriteAllBytes(path, image.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(image); RenderTexture.active = null;
    }
    private static bool Overlaps(Rect first, Rect second) => first.xMin < second.xMax - .01f && first.xMax > second.xMin + .01f
        && first.yMin < second.yMax - .01f && first.yMax > second.yMin + .01f;
    private static bool Contains(Rect outer, Rect inner) => inner.xMin >= outer.xMin - .01f && inner.yMin >= outer.yMin - .01f
        && inner.xMax <= outer.xMax + .01f && inner.yMax <= outer.yMax + .01f;
    private static void Check(bool valid, string message) { if (!valid) throw new Exception(message); Checks.Add(message); }
    private static object Invoke(object target, string name, params object[] args) => target.GetType().GetMethod(name, Flags).Invoke(target, args);
    private static T Get<T>(object target, string name) => (T)target.GetType().GetField(name, Flags).GetValue(target);
    private static void Set(object target, string name, object value) => target.GetType().GetField(name, Flags).SetValue(target, value);
}
