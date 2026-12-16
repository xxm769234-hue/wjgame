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

public static class ValidateRoleEquipment
{
    private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private static readonly List<string> Checks = new List<string>();
    private static GameObject fixture;
    private static Type homeType;
    private static Component home;
    [Serializable] private sealed class Profile { public string outputDirectory; }
    [Serializable] private sealed class Report { public bool passed; public bool liveAccountActions; public string[] checks; public string error; }

    public static void Run()
    {
        var scene = EditorSceneManager.OpenScene("Assets/_Project/Scenes/HomeScene.unity");
        foreach (GameObject root in scene.GetRootGameObjects()) root.SetActive(false);
        Type panelType = Type.GetType("HomePageScenePanel, WeijunGameProject", true);
        Component template = Resources.FindObjectsOfTypeAll(panelType).Cast<Component>().Single(value => value.gameObject.scene == scene
            && panelType.GetProperty("PanelType").GetValue(value).ToString() == "Equipment");
        var copy = UnityEngine.Object.Instantiate(template.gameObject); copy.SetActive(false);
        fixture = PrefabUtility.SaveAsPrefabAsset(copy, "Assets/Editor/RoleEquipmentFixture.prefab");
        UnityEngine.Object.DestroyImmediate(copy);
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        EditorSettings.enterPlayModeOptionsEnabled = true;
        EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload | EnterPlayModeOptions.DisableSceneReload;
        EditorApplication.update += Await;
        EditorApplication.isPlaying = true;
    }

    private static void Await()
    {
        if (!Application.isPlaying) return;
        EditorApplication.update -= Await;
        Validate();
    }

    private static void Validate()
    {
        string output = Path.Combine(Path.GetDirectoryName(JsonUtility.FromJson<Profile>(File.ReadAllText("ProjectSettings/WindowsRelease.json")).outputDirectory), "Checks");
        Exception failure = null;
        try
        {
            homeType = Type.GetType("HomePageUI, WeijunGameProject", true);
            var owner = new GameObject("Offline equipment controller"); owner.SetActive(false);
            home = owner.AddComponent(homeType);
            object item = Model("InventoryItemResponse", "{\"playerEquipmentId\":501,\"equipmentId\":1,\"equipmentKey\":\"armor_fine\",\"equipmentType\":\"armor\",\"name\":\"测试优秀护甲\",\"quality\":\"FINE\",\"itemType\":\"EQUIPMENT\",\"level\":5,\"attackBonus\":20,\"defenseBonus\":10,\"healthBonus\":150,\"speedBonus\":2,\"quantity\":1}");
            object npc = Model("PlayerNpcResponse", "{\"playerNpcId\":601,\"npcId\":3,\"npcCode\":\"Npc_3\",\"name\":\"岑岳\",\"level\":19,\"maxLevel\":100}");
            object single = Model("EquipmentUpgradePreviewData", "{\"playerEquipmentId\":501,\"currentLevel\":5,\"targetLevel\":6,\"maxLevel\":100,\"goldCost\":30,\"availableGold\":5000}");
            Set(home, "equipmentServerBacked", true); Set(home, "_equipmentDataReadSucceeded", true);
            Set(home, "equipmentUpgradePreviewRequestId", 501L); Set(home, "equipmentAutoUpgradePreviewId", 501L);
            Set(home, "equipmentUpgradePreview", single);
            object preview = Model("EquipmentAutoUpgradePreviewData", "{\"playerEquipmentId\":501,\"contractVersion\":1,\"currentLevel\":5,\"requestedTargetLevel\":100,\"payableTargetLevel\":19,\"upgradeLevelCount\":14,\"planFingerprint\":\"offline\",\"upgradeSteps\":[{\"fromLevel\":6,\"targetLevel\":7,\"deltaAttack\":9999},{\"fromLevel\":5,\"targetLevel\":6,\"deltaAttack\":3,\"deltaDefense\":2,\"deltaHealth\":20,\"deltaSpeed\":1},null]}");
            Set(home, "equipmentAutoUpgradePreview", preview);
            string expected = "下一级 Lv.6（装备属性）\n攻击 +23　防御 +12\n生命 +170　速度 +3";
            Check(Preview(item) == expected, "Only the exact next step is shown, even when server steps are out of order");
            Set(item, "level", 6);
            Check(Preview(item).Contains("等级已变化"), "Upgraded item never displays an old-level preview");
            Set(item, "level", 5); Set(preview, "playerEquipmentId", 502L);
            Check(!Preview(item).Contains("攻击"), "Other equipment response cannot supply attributes");
            Set(preview, "playerEquipmentId", 501L);
            object steps = preview.GetType().GetField("upgradeSteps").GetValue(preview);
            Set(preview, "upgradeSteps", null);
            Check(Preview(item).Contains("暂未返回"), "Missing next step does not invent attributes");
            Set(preview, "upgradeSteps", steps);
            Set(home, "equipmentAutoUpgradePreviewRunning", true);
            Check(!Preview(item).Contains("攻击"), "Loading never leaks stale attributes");
            Set(home, "equipmentAutoUpgradePreviewRunning", false);
            Set(single, "maxLevelReached", true);
            Check(Preview(item).Contains("最高等级"), "Max-level equipment has no imaginary next level");
            Set(single, "maxLevelReached", false); Set(single, "isBreakthrough", true);
            Check(Preview(item).Contains("手动突破"), "Breakthrough material selection remains explicit");
            Set(single, "isBreakthrough", false);
            foreach (string values in new[] {
                "\"attackBonusDelta\":3,\"defenseBonusDelta\":2,\"healthBonusDelta\":20,\"speedBonusDelta\":1",
                "\"beforeAttackBonus\":20,\"afterAttackBonus\":23,\"beforeDefenseBonus\":10,\"afterDefenseBonus\":12,\"beforeHealthBonus\":150,\"afterHealthBonus\":170,\"beforeSpeedBonus\":2,\"afterSpeedBonus\":3" })
            {
                Set(home, "equipmentAutoUpgradePreview", Model("EquipmentAutoUpgradePreviewData", "{\"playerEquipmentId\":501,\"currentLevel\":5,\"upgradeSteps\":[{\"fromLevel\":5,\"targetLevel\":6," + values + "}]}"));
                Check(Preview(item) == expected, "Legacy server bonus fields still yield next-level totals");
            }
            Set(home, "equipmentAutoUpgradePreview", preview);
            SetArray("currentEquipmentItems", item); SetArray("serverEquipmentWarehouse", item); SetArray("serverPlayerNpcs", npc);
            Camera camera = new GameObject("Equipment camera", typeof(Camera)).GetComponent<Camera>();
            camera.transform.position = new Vector3(0, 0, -1000); camera.orthographic = true; camera.farClipPlane = 2000;
            camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = Color.black;
            Canvas canvas = new GameObject("Equipment canvas", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster)).GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace; canvas.worldCamera = camera;
            RectTransform viewport = (RectTransform)canvas.transform;
            GameObject instance = UnityEngine.Object.Instantiate(fixture, viewport); instance.SetActive(true);
            Type panelType = Type.GetType("HomePageScenePanel, WeijunGameProject", true);
            Component panel = instance.GetComponent(panelType);
            Transform root = (Transform)panelType.GetProperty("PanelRoot").GetValue(panel);
            Set(home, "equipmentPanelObject", instance);
            foreach (Vector2 size in new[] { new Vector2(960, 540), new Vector2(1280, 720), new Vector2(1440, 1080), new Vector2(2560, 1080) })
            {
                if (camera.targetTexture != null) { camera.targetTexture.Release(); UnityEngine.Object.DestroyImmediate(camera.targetTexture); }
                camera.targetTexture = new RenderTexture((int)size.x, (int)size.y, 24);
                camera.orthographicSize = size.y * .5f; camera.aspect = size.x / size.y; viewport.sizeDelta = size;
                panelType.GetMethod("ApplyViewport").Invoke(panel, new object[] { new Rect(0, 0, 1, 1), Rect.zero });
                Call("ConfigureEquipmentPresentation", root);
                Call("RenderEquipmentScenePanel", root);
                Canvas.ForceUpdateCanvases(); camera.Render();
                TMP_Text label = Find(root, "EquipmentDetailUpgradePreview").GetComponent<TMP_Text>();
                label.ForceMeshUpdate();
                RectTransform clip = Find(root, "EquipmentUpgradePreviewViewport") as RectTransform;
                Capture(camera, Path.Combine(output, "role-equipment-" + (int)size.x + "x" + (int)size.y + ".png"));
                Check(label.text.Contains(expected) && !label.text.Contains("9999"), "Only next-level attributes appear alongside upgrade costs at " + size);
                Check(label.text.Contains("金币 ×30") && label.text.Contains("一键升级至 Lv.19"), "Single and automatic upgrade costs share the detail at " + size);
                ScrollRect previewScroll = clip.GetComponent<ScrollRect>();
                Check(label.preferredHeight <= clip.rect.height + 1f || previewScroll.vertical,
                    "Upgrade details fit or scroll without covering actions at " + size);
                Check(!Find(root, "EquipmentNpcName").gameObject.activeSelf && !Find(root, "EquipmentModeText").gameObject.activeSelf, "Both redundant character labels stay hidden at " + size);
                Check(Find(root, "EquipmentDetailName").GetComponent<TMP_Text>().text == "测试优秀护甲", "Actual equipment name is retained at " + size);
                Check(Find(root, "EquipmentDetailType").GetComponent<TMP_Text>().text.Contains("Lv.5"), "Actual equipment level is retained at " + size);
                Check(Find(root, "EquipmentUpgradeButton").GetComponent<Button>().interactable, "Single upgrade action is still available at " + size);
                Capture(camera, Path.Combine(output, "role-equipment-" + (int)size.x + "x" + (int)size.y + ".png"));
            }
            Set(home, "serverEquipmentLoadout", Model("EquipmentLoadoutData", "{\"playerNpcId\":601,\"equipment\":[]}"));
            Call("RenderEquipmentScenePanel", root);
            Check((RectTransform)Call("ResolveEquipmentOnboardingTarget", root) == Find(root, "EquipmentActionButton"),
                "Equip tutorial targets the actual Wear button, never the entire equipment panel");
            Set(home, "selectedEquipmentItemKey", "");
            RectTransform rowTarget = (RectTransform)Call("ResolveEquipmentOnboardingTarget", root);
            Check(rowTarget != null && rowTarget.name.StartsWith("EquipmentItemRow") && rowTarget.name != "EquipmentItemRow0",
                "Unselected equipment targets a real usable warehouse card");
            Set(home, "equipmentMutationRunning", true);
            Check((RectTransform)Call("ResolveEquipmentOnboardingTarget", root) == Find(root, "EquipmentDetailName"),
                "Pending equip waits in the panel without repeating the Wear operation");
            Set(home, "equipmentMutationRunning", false);
            var wearers = (System.Collections.IDictionary)homeType.GetField("_equipmentWearers", Flags).GetValue(home);
            wearers[501L] = npc;
            Check(!(bool)Call("CanWearForOnboarding", item), "An equipped item is never selected as an Unequip tutorial target");
            Check((RectTransform)Call("ResolveEquipmentOnboardingTarget", root) == Find(root, "EquipmentCloseButton"),
                "No valid warehouse item exposes a safe close while server checks existing equip progress");
            wearers.Clear();
            foreach (object selected in new[] { null, npc })
            {
                Find(root, "EquipmentNpcName").gameObject.SetActive(true);
                Find(root, "EquipmentModeText").gameObject.SetActive(true);
                Call("RenderEquipmentNpcSummary", root, selected);
                Check(!Find(root, "EquipmentNpcName").gameObject.activeSelf && !Find(root, "EquipmentModeText").gameObject.activeSelf, "Empty selection and role refresh cannot restore labels");
            }
        }
        catch (Exception error) { failure = error; Debug.LogException(error); }
        File.WriteAllText(Path.Combine(output, "role-equipment-check.json"), JsonUtility.ToJson(new Report
            { passed = failure == null, checks = Checks.ToArray(), error = failure?.ToString() ?? "" }, true));
        if (failure == null) Debug.Log("[RoleEquipment] PASS " + Checks.Count);
        EditorApplication.Exit(failure == null ? 0 : 1);
    }

    private static object Model(string name, string json) => JsonUtility.FromJson(json, homeType.GetNestedType(name, Flags));
    private static object Call(string name, params object[] args)
    {
        MethodInfo method = homeType.GetMethod(name, Flags);
        object[] values = method.GetParameters().Select((parameter, index) => index < args.Length ? args[index] : parameter.DefaultValue).ToArray();
        return method.Invoke(home, values);
    }
    private static string Preview(object item) => (string)Call("BuildEquipmentAutoUpgradePreviewText", item);
    private static void Set(object owner, string name, object value) => owner.GetType().GetField(name, Flags).SetValue(owner, value);
    private static void SetArray(string name, object value)
    {
        Array values = Array.CreateInstance(value.GetType(), 1); values.SetValue(value, 0); Set(home, name, values);
    }
    private static Transform Find(Transform root, string name) => root.GetComponentsInChildren<Transform>(true).First(value => value.name == name);
    private static void Check(bool valid, string message) { if (!valid) throw new Exception(message); Checks.Add(message); }
    private static void Capture(Camera camera, string path)
    {
        RenderTexture previous = RenderTexture.active; RenderTexture.active = camera.targetTexture;
        var picture = new Texture2D(camera.targetTexture.width, camera.targetTexture.height, TextureFormat.RGB24, false);
        picture.ReadPixels(new Rect(0, 0, picture.width, picture.height), 0, 0); picture.Apply();
        File.WriteAllBytes(path, picture.EncodeToPNG()); UnityEngine.Object.DestroyImmediate(picture); RenderTexture.active = previous;
    }
}
