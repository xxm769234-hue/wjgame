using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

public static class ValidateProductionProgress
{
    private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private static readonly List<string> Checks = new List<string>();
    private static BackendGameService service;
    private static LandSlotController slot;
    private static ProductionResponse production;
    [Serializable] private sealed class Profile { public string outputDirectory; }
    [Serializable] private sealed class Report { public bool passed; public bool liveAccountActions; public string[] checks; public string error; }

    public static void RunAll()
    {
        Run();
        ValidateLandPanelLayout.RunAll();
    }

    public static void Run()
    {
        string output = Path.Combine(Path.GetDirectoryName(JsonUtility.FromJson<Profile>(File.ReadAllText("ProjectSettings/WindowsRelease.json")).outputDirectory), "Checks");
        Directory.CreateDirectory(output);
        Exception failure = null;
        try { VerifyClock(); VerifyRows(output); }
        catch (Exception error) { failure = error; Debug.LogException(error); }
        finally { Time.timeScale = 1f; }
        File.WriteAllText(Path.Combine(output, "production-progress-check.json"), JsonUtility.ToJson(new Report
            { passed = failure == null, checks = Checks.ToArray(), error = failure?.ToString() ?? "" }, true));
        if (failure != null) throw failure;
        Debug.Log("[ProductionProgress] PASS " + Checks.Count);
    }

    private static void CreateFixture()
    {
        service = new GameObject("Offline progress service").AddComponent<BackendGameService>();
        service.enabled = false;
        Set(service, "<Instance>k__BackingField", service);
        Set(service, "<Token>k__BackingField", string.Empty);
        SetClock(1000d, false);
        slot = new GameObject("Offline production building").AddComponent<LandSlotController>();
        slot.enabled = false;
        var land = ScriptableObject.CreateInstance<LandConfig>(); land.landName = "草原牧场地块";
        slot.ApplyRemoteLand(land, new LandTileResponse { playerLandId = 1 });
        var building = ScriptableObject.CreateInstance<BuildingConfig>(); building.buildingName = "牧场"; building.maxLevel = 3; building.buildingType = "RANCH";
        slot.ApplyRemoteBuilding(building, new BuildingResponse { playerBuildingId = 1, status = "COMPLETED", level = 2 });
        production = Product("meat", "肉", 90);
        slot.ReplaceRemoteProductions(new[] { production });
    }

    private static ProductionResponse Product(string key, string name, long remaining) => new ProductionResponse
    {
        playerBuildingId = 1, itemKey = key, itemName = name, status = "PRODUCING", baseProduceAmount = 130,
        produceAmount = 195, npcProduceBonusRate = .5f, produceIntervalSeconds = 180, remainingSeconds = remaining,
        storedAmount = 195, storageCapacity = 1000, canCollect = true,
        settledNpc = new SettledNpcResponse { npcId = 3, playerNpcId = 3, npcCode = "Npc_3", name = "岑岳", produceBonusRate = .5f }
    };

    private static void SetClock(double clock, bool running, long remainingWork = 3600)
    {
        Set(service, "<CurrentWorkState>k__BackingField", new ProductionWorkStateResponse
            { currentWorkClockSeconds = (long)clock, productionRunning = running, remainingWorkSeconds = remainingWork });
        Set(service, "workStateReceivedAt", Time.realtimeSinceStartupAsDouble);
    }

    private static LandProductionProgress Progress() => LandProductionProgress.Resolve(slot, production, service);
    private static void VerifyClock()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        CreateFixture();
        SetClock(1000, true);
        Check(Mathf.Abs(Progress().fraction - .5f) < .002f && Progress().running, "Initial current-cycle progress is 50 percent");
        SetClock(1030, true);
        Check(Mathf.Abs(Progress().remainingSeconds - 60) < .2f, "Advancing work clock updates countdown");
        Check(production.storedAmount == 195 && production.canCollect, "Already collectible output coexists with next cycle");
        Time.timeScale = 2f;
        Check(Mathf.Abs(Progress().remainingSeconds - 60) < .2f, "Battle double speed cannot accelerate production");
        Time.timeScale = 1f;
        SetClock(1030, false);
        float paused = Progress().fraction;
        Set(service, "workStateReceivedAt", Time.realtimeSinceStartupAsDouble - 600d);
        Check(Mathf.Approximately(paused, Progress().fraction) && Progress().label.Contains("工时不足"), "No work time freezes progress despite wall time");
        SetClock(1030, true);
        Check(Mathf.Abs(Progress().remainingSeconds - 60) < .2f, "Refueling resumes same cycle instead of restarting");
        SetClock(1030, true, 10);
        Set(service, "workStateReceivedAt", Time.realtimeSinceStartupAsDouble - 50d);
        Check(Mathf.Abs(Progress().remainingSeconds - 50) < .01f && !Progress().running, "Elapsed time is capped when work time runs out");
        foreach (string status in new[] { "PAUSED", "NO_FUEL", "STOPPED", "WAITING", "FULL", "NO_MATERIAL", "INSUFFICIENT_MATERIALS" })
        {
            production.status = status; SetClock(1100, true);
            Check(Mathf.Approximately(Progress().remainingSeconds, 90f) && !Progress().running, "Building pause never advances: " + status);
        }
        production.status = "PRODUCING";
        production.storedAmount = 1000;
        Check(Progress().storageFull && Progress().fraction == 1 && Progress().label.Contains("仓库已满"), "Full inventory is explicitly full");
        production.storedAmount = 195;
        slot.ApplyRemoteBuilding(slot.CurrentBuilding, new BuildingResponse { playerBuildingId = 1, status = "UPGRADING", remainingTime = 60, level = 2 });
        Check(!Progress().running && Progress().label.Contains("升级中"), "Upgrade prevents production animation");
        slot.ApplyRemoteBuilding(slot.CurrentBuilding, new BuildingResponse { playerBuildingId = 1, status = "COMPLETED", level = 2 });
        Check(Progress().waitingForServer && Progress().fraction == 1 && production.storedAmount == 195, "Finishing cycle waits for server without inventing stock");
        production = Product("meat", "肉", 180); production.storedAmount = 390;
        slot.ReplaceRemoteProductions(new[] { production });
        Check(Progress().fraction < .002f && production.storedAmount == 390, "Server response confirms stock and starts next cycle");
        production.remainingSeconds = 999;
        Check(Progress().fraction >= 0f && Progress().fraction <= 1f, "Oversized remaining duration is clamped");
        production.remainingSeconds = -10;
        Check(Progress().fraction == 1f, "Negative duration does not underflow");
        production.produceIntervalSeconds = 0;
        Check(Progress().fraction == 0 && Progress().label.Contains("周期待同步"), "Missing interval is not divided by zero");
        production.produceIntervalSeconds = 180; production.remainingSeconds = 90;
        Set(service, "<CurrentWorkState>k__BackingField", null);
        slot.ReplaceRemoteProductions(new[] { production });
        Check(!Progress().running && Progress().label.Contains("同步工时"), "Missing work state cannot invent running progress");
        production.remainingSeconds = 0;
        Check(!Progress().known && Progress().fraction == 0f, "Missing work state cannot claim a completed cycle");
        production.remainingSeconds = 90;
        SetClock(2000, true);
        Check(Mathf.Abs(Progress().remainingSeconds - 90) < .2f, "Late work clock establishes local anchor");
        SetClock(2010, true);
        Check(Mathf.Abs(Progress().remainingSeconds - 80) < .2f, "Late clock advances after anchor established");
        Check(LandProductionProgress.FormatTime(3661) == "1:01:01" && LandProductionProgress.FormatTime(0) == "00:00", "Countdown formats hours and zero");
    }

    private static void VerifyRows(string output)
    {
        var scene = EditorSceneManager.OpenScene("Assets/_Project/Scenes/Simulation management mode.unity");
        LandInfoPanel template = Resources.FindObjectsOfTypeAll<LandInfoPanel>().Single(value => value.gameObject.scene == scene);
        foreach (var root in scene.GetRootGameObjects()) root.SetActive(false);
        CreateFixture(); SetClock(1000, true);
        var camera = new GameObject("Progress preview camera").AddComponent<Camera>();
        camera.orthographic = true; camera.transform.position = new Vector3(0, 0, -1000); camera.farClipPlane = 2000;
        camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.26f, .32f, .24f);
        Canvas canvas = new GameObject("Progress canvas", typeof(RectTransform), typeof(Canvas)).GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace; canvas.worldCamera = camera;
        ((RectTransform)canvas.transform).sizeDelta = new Vector2(960, 540);
        var panel = UnityEngine.Object.Instantiate(template, canvas.transform); panel.gameObject.SetActive(true);
        Invoke(panel, "Awake"); panel.enabled = false; panel.gameObject.SetActive(true);
        Set(panel, "current", slot); Get<TMP_Text>(panel, "nameText").text = "草原牧场地块";
        Invoke(panel, "RefreshPreviewImages", slot); Invoke(panel, "RefreshBuildingStatus"); Invoke(panel, "RefreshNpcStatus");
        foreach (Renderer renderer in slot.GetComponentsInChildren<Renderer>()) renderer.enabled = false;
        ((RectTransform)panel.transform).localScale = Vector3.one * 1.25f;
        camera.orthographicSize = 270;
        var target = new RenderTexture(960, 540, 24); camera.targetTexture = target;
        foreach (string state in new[] { "start", "running", "paused", "full", "upgrading", "syncing", "unknown", "multiple" })
        {
            SetClock(1000, state != "paused");
            production = Product("meat", "肉", state == "syncing" || state == "unknown" ? 0 : state == "start" ? 180 : 90);
            if (state == "unknown") Set(service, "<CurrentWorkState>k__BackingField", null);
            if (state == "full") production.storedAmount = 1000;
            slot.ApplyRemoteBuilding(slot.CurrentBuilding, new BuildingResponse { playerBuildingId = 1, level = 2,
                status = state == "upgrading" ? "UPGRADING" : "COMPLETED", remainingTime = 60 });
            var products = state == "multiple" ? new[] { production, Product("wheat", "小麦", 30), Product("bread", "面包", 120) } : new[] { production };
            slot.ReplaceRemoteProductions(products);
            foreach (Renderer renderer in slot.GetComponentsInChildren<Renderer>(true)) renderer.enabled = false;
            Invoke(panel, "RefreshBuildingStatus"); Invoke(panel, "RefreshProductionStatus");
            Canvas.ForceUpdateCanvases();
            RectTransform content = Get<RectTransform>(panel, "productionRowsContent");
            LayoutRebuilder.ForceRebuildLayoutImmediate(content); Canvas.ForceUpdateCanvases(); camera.Render();
            Image[] fills = content.GetComponentsInChildren<Image>().Where(image => image.name == "Cycle Fill").ToArray();
            Check(fills.Length == products.Length, state + " one progress bar per output");
            foreach (Image fill in fills) Check(!fill.raycastTarget && fill.fillAmount >= 0 && fill.fillAmount <= 1, state + " bar is bounded and does not swallow scrolling");
            foreach (Image fill in fills)
            {
                Check(fill.sprite.name == "pill_white" && fill.type == Image.Type.Sliced, state + " progress uses rounded existing art");
                Check(Mathf.Approximately(fill.rectTransform.anchorMax.x, fill.fillAmount), state + " rendered width matches actual progress");
                RectTransform inset = (RectTransform)fill.transform.parent;
                RectTransform track = (RectTransform)inset.parent;
                RectTransform row = (RectTransform)track.parent;
                Check(track.rect.height == 12f && inset.offsetMin == new Vector2(2, 2), state + " thin progress bar has consistent inset");
                Image trackImage = track.GetComponent<Image>();
                float capWidth = trackImage.sprite.border.x / (trackImage.sprite.pixelsPerUnit / canvas.referencePixelsPerUnit * trackImage.pixelsPerUnitMultiplier);
                Check(capWidth <= track.rect.height * .5f, state + " rounded cap is not stretched into an ellipse");
                Check(track.GetComponentsInChildren<TMP_Text>().Length == 0, state + " progress color cannot obscure text");
                TMP_Text productLabel = row.Find("Product").GetComponent<TMP_Text>();
                TMP_Text outputLabel = row.Find("Cycle Output").GetComponent<TMP_Text>();
                TMP_Text stateLabel = row.Find("Cycle State").GetComponent<TMP_Text>();
                TMP_Text durationLabel = row.Find("Cycle Duration").GetComponent<TMP_Text>();
                Check(outputLabel.text == "+195" && durationLabel.text.Contains("3分钟"), state + " product yield and duration remain grouped");
                Image icon = row.Find("Product Medallion/Product Icon").GetComponent<Image>();
                Check(icon.sprite != null && icon.preserveAspect && Mathf.Abs(icon.rectTransform.rect.width / icon.rectTransform.rect.height - icon.sprite.rect.width / icon.sprite.rect.height) < .001f, state + " resource icon retains its aspect ratio");
                foreach (TMP_Text label in new[] { productLabel, outputLabel, stateLabel, durationLabel })
                {
                    var corners = new Vector3[4]; label.rectTransform.GetWorldCorners(corners);
                    Rect bounds = Rect.MinMaxRect(row.rect.xMin - .05f, row.rect.yMin - .05f, row.rect.xMax + .05f, row.rect.yMax + .05f);
                    Check(corners.All(corner => bounds.Contains(row.InverseTransformPoint(corner))), state + " summary text remains within its row: " + label.name);
                }
                Check(!string.IsNullOrWhiteSpace(stateLabel.text), state + " progress label explains current production state");
            }
            if (state == "start") Check(fills[0].fillAmount < .002f, "New cycle renders an empty bar");
            if (state == "running")
            {
                Check(Mathf.Abs(fills[0].fillAmount - .5f) < .002f, "Half cycle renders exactly half the inner bar");
                Transform row = fills[0].transform.parent.parent.parent;
                TMP_Text stateLabel = row.Find("Cycle State").GetComponent<TMP_Text>();
                Check(row.Find("Cycle Percent").GetComponent<TMP_Text>().text == "50%" && stateLabel.text.Contains("01:30"), "Half-cycle row groups percentage and remaining time above bar");
            }
            if (state == "full") Check(fills[0].fillAmount == 1f, "Full inventory renders the entire inner bar");
            if (state == "unknown") Check(fills[0].fillAmount == 0f && content.GetComponentsInChildren<TMP_Text>().Any(text => text.text.Contains("同步工时")), "Unknown work state shows pending rather than 100 percent");
            Check(content.GetComponentsInChildren<TMP_Text>().Where(text => text.name == "Resident Bonus").All(text => !text.text.Contains("\n")), state + " resident bonus is consolidated into one line");
            Check(!Get<TMP_Text>(panel, "productionText").gameObject.activeSelf, state + " legacy paragraphs are hidden");
            Check(!panel.GetComponentsInChildren<ScrollRect>().Any(scroll => scroll.name.Contains("Text (TMP) (3)")), state + " building status has no separate scroll card");
            Capture(target, camera, Path.Combine(output, "production-" + state + ".png"));
            foreach (TMP_Text text in content.GetComponentsInChildren<TMP_Text>())
            {
                text.ForceMeshUpdate();
                Check(!text.isTextTruncated, state + " complete text: " + text.name + " rect=" + text.rectTransform.rect.size + " preferred=" + text.GetPreferredValues());
                Check(Mathf.Approximately(text.transform.lossyScale.x, text.transform.lossyScale.y), state + " unstretched text");
            }
            ScrollRect scrollArea = Get<RectTransform>(panel, "productionRowsHost").GetComponent<ScrollRect>();
            Check(scrollArea.verticalScrollbar.gameObject.activeSelf == (state == "multiple"), state + " scrollbar visible only when useful");
            if (state == "multiple")
            {
                Check(content.rect.height > scrollArea.viewport.rect.height, "Multiple outputs scroll inside single card");
                scrollArea.verticalNormalizedPosition = 0f; Canvas.ForceUpdateCanvases();
                RectTransform last = (RectTransform)content.Find("Production Item 2");
                Vector2 point = RectTransformUtility.WorldToScreenPoint(camera, last.TransformPoint(last.rect.center));
                Check(RectTransformUtility.RectangleContainsScreenPoint(scrollArea.viewport, point, camera), "Final output reachable by scrolling");
            }
            Capture(target, camera, Path.Combine(output, "production-" + state + ".png"));
        }
        panel.SetProductionMessage("收取失败，请稍后重试");
        Invoke(panel, "RefreshProductionStatus");
        TMP_Text message = Get<TMP_Text>(panel, "productionMessageText");
        Check(message.gameObject.activeSelf && message.text.Contains("收取失败"), "Action errors remain visible after progress refresh");
        Check(Get<RectTransform>(panel, "productionRowsContent").Find("Production Item 0").gameObject.activeSelf, "Action message does not replace production rows");
        Set(panel, "productionMessageUntil", -1f); Invoke(panel, "RefreshProductionStatus");
        Check(!message.gameObject.activeSelf, "Transient action message expires without blocking the panel");
        slot.ReplaceRemoteProductions(Array.Empty<ProductionResponse>());
        Invoke(panel, "RefreshProductionStatus");
        Check(!Get<RectTransform>(panel, "productionRowsHost").gameObject.activeSelf && Get<TMP_Text>(panel, "productionText").gameObject.activeSelf, "Empty server response removes stale bars");
        slot.ClearBuildingStateFromBackend(); Invoke(panel, "RefreshBuildingStatus"); Invoke(panel, "RefreshProductionStatus");
        Check(Get<TMP_Text>(panel, "productionText").text.Contains("建成后"), "Unbuilt land shows honest empty state");
        camera.targetTexture = null; RenderTexture.active = null; UnityEngine.Object.DestroyImmediate(target);
    }

    private static void Capture(RenderTexture target, Camera camera, string path)
    {
        camera.Render(); RenderTexture.active = target;
        var image = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
        image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0); image.Apply(); File.WriteAllBytes(path, image.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(image); RenderTexture.active = null;
    }
    private static void Check(bool value, string message) { if (!value) throw new Exception(message); Checks.Add(message); }
    private static object Invoke(object target, string name, params object[] args) => target.GetType().GetMethod(name, Flags).Invoke(target, args);
    private static T Get<T>(object target, string name) => (T)target.GetType().GetField(name, Flags).GetValue(target);
    private static void Set(object target, string name, object value) => target.GetType().GetField(name, Flags).SetValue(target, value);
}
