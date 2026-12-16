using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public static class ValidateBuildingProduction
{
    private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
    private static readonly List<string> Checks = new List<string>();
    [Serializable] private sealed class Profile { public string outputDirectory; }
    [Serializable] private sealed class Report { public bool passed; public bool liveAccountActions; public string[] checks; public string error; }

    public static void RunRelatedChecks()
    {
        ValidateResourceBubblePlacement.Run();
        ValidateConstructionGuideFocus.Run();
    }

    public static void Run()
    {
        string output = Path.Combine(Path.GetDirectoryName(JsonUtility.FromJson<Profile>(File.ReadAllText("ProjectSettings/WindowsRelease.json")).outputDirectory), "Checks");
        Directory.CreateDirectory(output);
        Exception failure = null;
        try
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            VerifyMap();
            VerifyBonus();
            VerifyList(output);
        }
        catch (Exception error) { failure = error; Debug.LogException(error); }
        File.WriteAllText(Path.Combine(output, "building-production-check.json"), JsonUtility.ToJson(new Report
        { passed = failure == null, checks = Checks.ToArray(), error = failure?.ToString() ?? "" }, true));
        if (failure != null) throw failure;
        Debug.Log("[BuildingProduction] PASS " + Checks.Count);
    }

    private static void VerifyMap()
    {
        var map = new GameObject("Offline map").AddComponent<MapManager>();
        Set(map, "autoFitGridOriginToSceneSlots", false);
        var slots = new LandSlotController[4];
        for (int index = 0; index < slots.Length; index++)
        {
            slots[index] = new GameObject("Land " + index).AddComponent<LandSlotController>();
            slots[index].SetSimulationShapeSprite(Resources.Load<Sprite>("SimulationLandShapes/" + (index + 1)), new Vector3(index * 4, 0));
            slots[index].SetRuntimeLayoutGridPosition(new Vector2Int(index, 0));
        }
        MapDataResponse snapshot = Map();
        map.ApplyRemoteMapData(snapshot);
        for (int index = 0; index < 3; index++)
        {
            slots[index].ReplaceRemoteProductions(new[] { Production(index) });
            Set(slots[index], "productionSnapshotWorkClock", (double?)123d);
            CheckReady(slots[index], "Initial " + index);
        }
        NpcConfig originalNpc = slots[1].CurrentNpc;
        var originalBubble = Get<ResourceBubbleController>(slots[1], "resourceBubble");
        for (int iteration = 0; iteration < 4; iteration++)
        {
            snapshot.buildings[0].status = "UPGRADING";
            snapshot.buildings[0].remainingTime = 90;
            slots[0].ApplyRemoteBuilding(RuntimeConfigFactory.ResolveBuilding(snapshot.buildings[0]), snapshot.buildings[0]);
            map.ApplyRemoteMapData(snapshot);
            Check(slots[0].IsBuildingInProgress, "Upgrade status applied " + iteration);
            for (int index = 1; index < 3; index++) CheckReady(slots[index], "During upgrade " + iteration + "/" + index);
            snapshot.buildings[0].status = "COMPLETED";
            snapshot.buildings[0].remainingTime = 0;
            slots[0].ApplyRemoteBuilding(RuntimeConfigFactory.ResolveBuilding(snapshot.buildings[0]), snapshot.buildings[0]);
            CheckReady(slots[0], "Cancel before map sync " + iteration);
            map.ApplyRemoteMapData(snapshot);
            for (int index = 0; index < 3; index++)
            {
                CheckReady(slots[index], "After cancel " + iteration + "/" + index);
                Check(Get<double?>(slots[index], "productionSnapshotWorkClock") == 123d, "Map sync does not restart production clock " + iteration + "/" + index);
            }
            Check(ReferenceEquals(originalNpc, slots[1].CurrentNpc), "Unchanged resident object retained " + iteration);
            Check(originalBubble == Get<ResourceBubbleController>(slots[1], "resourceBubble"), "Unchanged bubble object retained " + iteration);
        }
        var collected = Production(1);
        collected.canCollect = false;
        collected.storedAmount = 0;
        map.ApplyRemoteProductionSnapshotForBuilding(102, new[] { collected });
        map.ApplyRemoteMapData(snapshot);
        Check(!slots[1].HasResourceReady && slots[1].HasNpc, "Collected output stays collected; resident remains");
        map.ApplyRemoteProductionSnapshotForBuilding(102, Array.Empty<ProductionResponse>());
        map.ApplyRemoteMapData(snapshot);
        Check(!slots[1].HasResourceReady && !slots[1].HasNpc && slots[1].LatestProductions.Count == 0, "Authoritative empty snapshot remains empty");
        slots[1].ReplaceRemoteProductions(new[] { Production(1) });
        snapshot.buildings[1].playerBuildingId = 202;
        map.ApplyRemoteMapData(snapshot);
        Check(!slots[1].HasResourceReady && !slots[1].HasNpc && slots[1].LatestProductions.Count == 0, "Replacement building cannot inherit output or resident");
        CheckReady(slots[2], "Replacement leaves neighbor intact");
        snapshot.buildings = new[] { snapshot.buildings[0], snapshot.buildings[2] };
        map.ApplyRemoteMapData(snapshot);
        Check(!slots[1].HasBuilding, "Demolished building removed");
        snapshot.buildings[0].playerLandId = 4;
        snapshot.buildings[0].positionX = 3;
        snapshot.lands = new[] { snapshot.lands[0], snapshot.lands[1], snapshot.lands[2], new LandTileResponse
            { sceneId = 1, playerLandId = 4, landId = 1, landType = "FARMLAND", positionX = 3 } };
        map.ApplyRemoteMapData(snapshot);
        Check(!slots[0].HasBuilding && slots[3].PlayerBuildingId == 101, "Move uses playerLandId and clears source");
        CheckReady(slots[2], "Move leaves neighbor intact");
        map.ApplyRemoteProductionSnapshotForBuilding(101, new[] { Production(0) });
        CheckReady(slots[3], "Moved building accepts authoritative production");
        snapshot.sceneId = 2;
        map.ApplyRemoteMapData(snapshot);
        Check(!slots[2].HasResourceReady && !slots[2].HasNpc, "Scene switch cannot reuse old output or resident");
        slots[2].ReplaceRemoteProductions(new[] { Production(2) });
        snapshot.playerId = 2;
        map.ApplyRemoteMapData(snapshot);
        Check(!slots[2].HasResourceReady && !slots[2].HasNpc, "Account switch clears previous player state");
        map.ApplyRemoteMapData(new MapDataResponse { playerId = 2, sceneId = 2, width = 10, height = 10 });
        foreach (var slot in slots) Check(!slot.IsBuilt && !slot.HasBuilding && !slot.HasNpc && !slot.HasResourceReady, "Empty map clears land " + slot.name);
        snapshot = Map();
        snapshot.lands[1].positionX = snapshot.lands[0].positionX;
        map.ApplyRemoteMapData(snapshot);
        Check(map.PlacedLandCount == 3 && map.OccupiedSlots.Count == 3, "Legacy duplicate coordinates still allocate separate slots");
        map.ApplyRemoteMapData(snapshot);
        Check(map.PlacedLandCount == 3 && map.OccupiedSlots.Count == 3, "Legacy coordinate reconciliation is stable");
        foreach (var slot in slots) UnityEngine.Object.DestroyImmediate(slot.gameObject);
        UnityEngine.Object.DestroyImmediate(map.gameObject);
    }

    private static MapDataResponse Map()
    {
        var value = new MapDataResponse { playerId = 1, sceneId = 1, width = 10, height = 10,
            lands = new LandTileResponse[3], buildings = new BuildingResponse[3] };
        for (int index = 0; index < 3; index++)
        {
            value.lands[index] = new LandTileResponse { playerLandId = index + 1, sceneId = 1, landId = 1,
                landName = "农田", landType = "FARMLAND", positionX = index };
            value.buildings[index] = new BuildingResponse { playerBuildingId = 101 + index, playerLandId = index + 1,
                landId = 99, sceneId = 1, buildingId = 1, buildingName = "农场", buildingType = "FARM",
                level = 1, status = "COMPLETED", positionX = index };
        }
        return value;
    }

    private static ProductionResponse Production(int index) => new ProductionResponse
    {
        sceneId = 1, playerBuildingId = 101 + index, itemId = 1, itemKey = "wheat", itemName = "小麦",
        baseProduceAmount = 100, produceAmount = 125, npcProduceBonusRate = .25f, produceIntervalSeconds = 60,
        storedAmount = 125, storageCapacity = 1000, canCollect = true, remainingSeconds = 30, status = "PRODUCING",
        settledNpc = new SettledNpcResponse { playerNpcId = 1 + index, npcId = 1 + index, name = "居民", npcCode = "Npc_" + (index + 1), produceBonusRate = .25f }
    };

    private static void CheckReady(LandSlotController slot, string context)
    {
        Check(slot.HasResourceReady && slot.LatestProductions.Count > 0, context + " retains ready output");
        Check(slot.TryGetReadyResourceBounds(out Bounds bounds) && bounds.size.sqrMagnitude > 0f, context + " exposes collectible bounds");
        Check(slot.HasNpc && Get<SpriteRenderer>(slot, "npcRenderer").enabled, context + " retains portrait");
    }

    private static void VerifyBonus()
    {
        var production = Production(0);
        string text = (string)CallStatic(typeof(LandInfoPanel), "FormatProductionStatus", null, new[] { production });
        Check(text.Contains("+125") && text.Contains("基础 100 + 增产 25") && text.Contains("25%（已计入）"), "Actual output is not multiplied twice");
        production.baseProduceAmount = 3; production.produceAmount = 3; production.npcProduceBonusRate = .125f;
        text = (string)CallStatic(typeof(LandInfoPanel), "FormatProductionBonus", production);
        Check(text.Contains("12.5%") && text.Contains("增产 0"), "Fractional rate and server rounding displayed exactly");
        production.baseProduceAmount = 0;
        text = (string)CallStatic(typeof(LandInfoPanel), "FormatProductionBonus", production);
        Check(!text.Contains("基础"), "Missing legacy base does not invent a base amount");
        production.npcProduceBonusRate = 0;
        Check((string)CallStatic(typeof(LandInfoPanel), "FormatProductionBonus", production) == "", "No bonus displayed when resident removed");
        var npc = NpcManager.CreateRuntimeNpc(new NpcResponse { npcId = 1, npcCode = "Npc_1", produceBonusRate = .125f });
        Check(npc.ProductionBonusLabel.Contains("12.5%") && npc.npcSprite != null, "NPC factory retains numeric rate and portrait");
        UnityEngine.Object.DestroyImmediate(npc);
    }

    private static void VerifyList(string output)
    {
        var camera = new GameObject("UI validation camera").AddComponent<Camera>();
        camera.transform.position = new Vector3(0, 0, -1000);
        camera.orthographic = true; camera.farClipPlane = 2000;
        camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.22f, .18f, .14f);
        Canvas canvas = new GameObject("UI validation canvas", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster)).GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace; canvas.worldCamera = camera;
        GraphicRaycaster raycaster = canvas.GetComponent<GraphicRaycaster>();
        if (!RaycasterManager.GetRaycasters().Contains(raycaster)) RaycasterManager.GetRaycasters().Add(raycaster);
        var viewport = (RectTransform)canvas.transform;
        var panelObject = new GameObject("Land panel", typeof(RectTransform), typeof(Image), typeof(LandInfoPanel));
        panelObject.transform.SetParent(canvas.transform, false);
        LandInfoPanel panel = panelObject.GetComponent<LandInfoPanel>();
        Call(panel, "Awake");
        panelObject.SetActive(true);
        RectTransform list = Get<RectTransform>(panel, "npcListPanel");
        RectTransform content = Get<RectTransform>(panel, "npcListContent");
        list.gameObject.SetActive(true);
        viewport.sizeDelta = new Vector2(1280, 720);
        Canvas.ForceUpdateCanvases();
        int clicks = 0;
        var buttons = new List<Button>();
        string[] names = { "漫画家", "沧祈", "岑岳", "绮萝", "砚衡", "朔影", "铃珂" };
        for (int index = 0; index < names.Length; index++)
        {
            NpcConfig npc = NpcManager.CreateRuntimeNpc(new NpcResponse { npcId = index + 1, npcCode = "Npc_" + (index + 1),
                name = names[index], produceBonusRate = index * .125f });
            Check(npc.npcSprite != null, "Catalog portrait resolves for resident " + index);
            string label = (string)CallStatic(typeof(LandInfoPanel), "FormatNpcLabel", npc);
            Button button = (Button)Call(panel, "CreateTextButton", "NPC Item " + index, content, label, Vector2.zero, new Vector2(180, 64), 15f, (UnityAction)(() => clicks++));
            UnityEngine.Object.DestroyImmediate(button.GetComponent<EventTrigger>());
            Call(panel, "ApplyListItemSkin", button, "ListItem");
            Call(panel, "ConfigureNpcListItem", button, npc);
            buttons.Add(button);
        }
        EventSystem events = new GameObject("UI validation events").AddComponent<EventSystem>();
        foreach (Vector2Int size in new[] { new Vector2Int(960, 540), new Vector2Int(1280, 720), new Vector2Int(1920, 1080), new Vector2Int(2340, 1080) })
        {
            viewport.sizeDelta = size;
            camera.orthographicSize = size.y * .5f;
            var target = new RenderTexture(size.x, size.y, 24);
            camera.targetTexture = target;
            RectTransform panelRect = (RectTransform)panel.transform;
            panelRect.localScale = Vector3.one * Mathf.Min(1.3f, (size.y - 48f) / 400f);
            var scroll = list.GetComponent<ScrollRect>();
            scroll.verticalNormalizedPosition = 1f;
            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(content);
            Canvas.ForceUpdateCanvases(); camera.Render();
            Check(content.rect.height > scroll.viewport.rect.height, size + " list scrolls instead of compressing items");
            foreach (Button button in buttons)
            {
                var portrait = button.transform.Find("Resident Portrait").GetComponent<Image>();
                Check(portrait.preserveAspect && !portrait.raycastTarget && portrait.rectTransform.rect.size == new Vector2(64, 64), size + " portrait dimensions and input " + button.name);
                TMP_Text text = button.GetComponentInChildren<TMP_Text>();
                text.ForceMeshUpdate();
                Check(!text.isTextTruncated, size + " complete label " + button.name);
                Check(text.rectTransform.rect.width > 180f && text.rectTransform.offsetMin.x > portrait.rectTransform.anchoredPosition.x + 64f, size + " portrait and text do not overlap " + button.name);
            }
            string path = Path.Combine(output, "resident-list-" + size.x + "x" + size.y + ".png");
            RenderTexture.active = target;
            var screenshot = new Texture2D(size.x, size.y, TextureFormat.RGB24, false);
            screenshot.ReadPixels(new Rect(0, 0, size.x, size.y), 0, 0); screenshot.Apply();
            File.WriteAllBytes(path, screenshot.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(screenshot);
            Button first = buttons[0];
            var firstPortrait = (RectTransform)first.transform.Find("Resident Portrait");
            Vector2 pointer = RectTransformUtility.WorldToScreenPoint(camera, firstPortrait.TransformPoint(firstPortrait.rect.center));
            var data = new PointerEventData(events) { position = pointer, button = PointerEventData.InputButton.Left };
            var hits = new List<RaycastResult>();
            events.RaycastAll(data, hits);
            Debug.Log("Resident raycast " + size + " pointer=" + pointer + " hits=" + string.Join(",", hits.ConvertAll(hit => hit.gameObject.name)) + " depth=" + first.GetComponent<Image>().depth);
            Check(hits.Count > 0 && ExecuteEvents.GetEventHandler<IPointerClickHandler>(hits[0].gameObject) == first.gameObject, size + " portrait click reaches its resident row");
            ExecuteEvents.Execute(first.gameObject, data, ExecuteEvents.pointerClickHandler);
            scroll.verticalNormalizedPosition = 0f;
            Canvas.ForceUpdateCanvases(); camera.Render();
            Vector2 lastPoint = RectTransformUtility.WorldToScreenPoint(camera, buttons[buttons.Count - 1].transform.position);
            Check(RectTransformUtility.RectangleContainsScreenPoint(scroll.viewport, lastPoint, camera), size + " final resident reachable by scrolling");
            RenderTexture.active = null; camera.targetTexture = null;
            UnityEngine.Object.DestroyImmediate(target);
        }
        Check(clicks == 4, "One row action per portrait click");
    }

    private static object Call(object target, string name, params object[] args) => target.GetType().GetMethod(name, Flags).Invoke(target, args);
    private static object CallStatic(Type type, string name, params object[] args) => type.GetMethod(name, Flags).Invoke(null, args);
    private static void Set(object target, string name, object value) => target.GetType().GetField(name, Flags).SetValue(target, value);
    private static T Get<T>(object target, string name) => (T)target.GetType().GetField(name, Flags).GetValue(target);
    private static void Check(bool valid, string message)
    {
        if (!valid) throw new Exception(message);
        Checks.Add(message);
    }
}
