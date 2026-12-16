using System;
using System.Collections;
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

public static class ValidateProfileEquipmentMoyuan
{
    internal static string Output;
    internal static readonly Dictionary<string, GameObject> Fixtures = new Dictionary<string, GameObject>();
    internal static readonly Dictionary<string, object> Sprites = new Dictionary<string, object>();
    internal static readonly List<string> Checks = new List<string>();
    internal static readonly Dictionary<string, int?> Preferences = new Dictionary<string, int?>();
    [Serializable] private class Profile { public string outputDirectory; }
    [Serializable] private class Report { public bool passed; public bool liveAccountActions; public string[] checks; public string error; }
    public static void Run()
    {
        Output = Path.Combine(Path.GetDirectoryName(JsonUtility.FromJson<Profile>(File.ReadAllText("ProjectSettings/WindowsRelease.json")).outputDirectory), "Checks");
        var scene = EditorSceneManager.OpenScene("Assets/_Project/Scenes/HomeScene.unity");
        foreach (var root in scene.GetRootGameObjects()) root.SetActive(false);
        var type = Type.GetType("HomePageScenePanel, WeijunGameProject", true);
        foreach (Component panel in Resources.FindObjectsOfTypeAll(type))
        {
            if (panel.gameObject.scene != scene) continue;
            string kind = type.GetProperty("PanelType").GetValue(panel).ToString();
            if (!new[] { "Equipment", "Role", "Shop", "Inventory", "AccountProfile", "Friends", "NewbieSign", "DailySign" }.Contains(kind)) continue;
            var copy = UnityEngine.Object.Instantiate(panel.gameObject); copy.SetActive(false);
            Fixtures[kind] = PrefabUtility.SaveAsPrefabAsset(copy, "Assets/Editor/PolishFixture" + kind + ".prefab");
            UnityEngine.Object.DestroyImmediate(copy);
        }
        var homeType = Type.GetType("HomePageUI, WeijunGameProject", true);
        var home = Resources.FindObjectsOfTypeAll(homeType).Cast<Component>().First(value => value.gameObject.scene == scene);
        foreach (string field in new[] { "equipmentCommonBackground", "equipmentFineBackground", "equipmentExcellentBackground", "equipmentEpicBackground", "equipmentLegendaryBackground" })
            Sprites[field] = homeType.GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(home);
        foreach (string key in new[] { "PlayerLv", "PlayerCurrentLevelExperience", "PlayerRequiredExperience", "PlayerMaxLevel" })
            Preferences[key] = PlayerPrefs.HasKey(key) ? PlayerPrefs.GetInt(key) : (int?)null;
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
        new GameObject("Profile equipment validation").AddComponent<ProfileEquipmentMoyuanRunner>().Begin();
    }
    internal static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
        Checks.Add(message);
    }
    internal static void Finish(Exception error)
    {
        foreach (var pair in Preferences)
            if (pair.Value.HasValue) PlayerPrefs.SetInt(pair.Key, pair.Value.Value); else PlayerPrefs.DeleteKey(pair.Key);
        PlayerPrefs.Save();
        File.WriteAllText(Path.Combine(Output, "profile-equipment-moyuan-check.json"), JsonUtility.ToJson(new Report { passed = error == null, checks = Checks.ToArray(), error = error?.ToString() ?? "" }, true));
        if (error != null) Debug.LogException(error); else Debug.Log("[ProfileEquipmentMoyuan] PASS " + Checks.Count);
        EditorApplication.Exit(error == null ? 0 : 1);
    }
}

public sealed class ProfileEquipmentMoyuanRunner : MonoBehaviour
{
    private const BindingFlags Flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    private readonly Type homeType = Type.GetType("HomePageUI, WeijunGameProject", true);
    private readonly Type panelType = Type.GetType("HomePageScenePanel, WeijunGameProject", true);
    private Component home;
    private Camera camera;
    private RectTransform viewport;
    private readonly Dictionary<string, Component> panels = new Dictionary<string, Component>();
    public void Begin() => StartCoroutine(Guard());
    private IEnumerator Guard()
    {
        var work = Verify();
        while (true)
        {
            object next;
            try { if (!work.MoveNext()) break; next = work.Current; }
            catch (Exception error) { ValidateProfileEquipmentMoyuan.Finish(error); yield break; }
            yield return next;
        }
        ValidateProfileEquipmentMoyuan.Finish(null);
    }
    private static void Check(bool condition, string message) => ValidateProfileEquipmentMoyuan.Check(condition, message);
    private void Set(string field, object value) => homeType.GetField(field, Flags).SetValue(home, value);
    private object Call(string name, params object[] args)
    {
        MethodInfo method = homeType.GetMethod(name, Flags);
        object[] values = method.GetParameters().Select((parameter, index) => index < args.Length ? args[index] : parameter.DefaultValue).ToArray();
        return method.Invoke(home, values);
    }
    private Transform Root(string kind) => (Transform)panelType.GetProperty("PanelRoot").GetValue(panels[kind]);
    private static Transform Find(Transform root, string name) => root.GetComponentsInChildren<Transform>(true).First(value => value.name == name);
    private IEnumerator Verify()
    {
        Check(BackendGameService.Instance == null || !BackendGameService.Instance.IsAuthenticated, "Validation uses offline models without a live account");
        camera = new GameObject("Panel camera", typeof(Camera)).GetComponent<Camera>();
        camera.transform.position = new Vector3(0, 0, -1000); camera.orthographic = true; camera.farClipPlane = 2000;
        camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.27f,.23f,.19f);
        var canvas = new GameObject("Panel canvas", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster)).GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace; canvas.worldCamera = camera; viewport = (RectTransform)canvas.transform;
        var owner = new GameObject("Offline controller"); owner.SetActive(false); home = owner.AddComponent(homeType);
        foreach (var pair in ValidateProfileEquipmentMoyuan.Sprites) Set(pair.Key, pair.Value);
        foreach (var pair in ValidateProfileEquipmentMoyuan.Fixtures)
        {
            var instance = Instantiate(pair.Value, viewport); instance.SetActive(false);
            panels[pair.Key] = instance.GetComponent(panelType);
        }
        var registryType = Type.GetType("HomePageScenePanels, WeijunGameProject", true);
        Component registry = canvas.gameObject.AddComponent(registryType);
        Array panelArray = Array.CreateInstance(panelType, panels.Count); int cursor = 0;
        foreach (var panel in panels.Values) panelArray.SetValue(panel, cursor++);
        registryType.GetField("panels", Flags).SetValue(registry, panelArray); Set("scenePanels", registry);
        Type npcType = homeType.GetNestedType("PlayerNpcResponse", Flags);
        Array npcs = Array.CreateInstance(npcType, 8);
        string[] names = { "田园管家", "澄言", "岑岳", "绮萝", "砚衡", "朔影", "铃珂", "墨渊" };
        for (int i = 0; i < 8; i++) npcs.SetValue(JsonUtility.FromJson("{\"playerNpcId\":"+(601+i)+",\"npcId\":"+(i+1)+",\"npcCode\":\"Npc_"+(i+1)+"\",\"icon\":\"Npc_"+(i+1)+"\",\"name\":\""+names[i]+"\",\"level\":20,\"maxLevel\":100}", npcType),i);
        Set("serverPlayerNpcs", npcs); Set("equipmentServerBacked", false); Set("equipmentPanelObject", panels["Equipment"].gameObject);
        Call("ConfigureHomePanelReadability");
        var events = new GameObject("Panel input", typeof(EventSystem), typeof(StandaloneInputModule)).GetComponent<EventSystem>();
        events.GetComponent<StandaloneInputModule>().enabled = false;
        foreach (Vector2 size in new[] { new Vector2(960,540),new Vector2(1280,720),new Vector2(1440,1080),new Vector2(2560,1080) })
        {
            viewport.sizeDelta = size; camera.orthographicSize = size.y/2; camera.aspect = size.x/size.y;
            if (camera.targetTexture != null) Destroy(camera.targetTexture);
            camera.targetTexture = new RenderTexture((int)size.x,(int)size.y,24);
            var surfaces = new Dictionary<string,Rect>();
            foreach (string kind in new[] { "Equipment", "Role", "Shop", "Inventory" })
            {
                foreach (var p in panels.Values) p.gameObject.SetActive(false);
                var panel = panels[kind]; panel.gameObject.SetActive(true);
                panelType.GetMethod("ApplyViewport").Invoke(panel, new object[] { new Rect(0,0,1,1),Rect.zero });
                if (kind == "Equipment") Call("RenderEquipmentScenePanel", Root(kind));
                Canvas.ForceUpdateCanvases(); yield return null;
                if (kind == "Equipment")
                {
                    yield return new WaitForSecondsRealtime(.65f);
                    var equipment = Root(kind);
                    Check(Bounds((RectTransform)Find(equipment,"EquipmentSlotAccessory")).center.y
                        > Bounds((RectTransform)Find(equipment,"EquipmentNpcAvatar")).center.y,
                        "Arc layout survives the periodic viewport refresh " + size);
                }
                var paper = panel.GetComponentsInChildren<Image>(true).First(image => image.name == kind+"Panel" && image.sprite != null && image.rectTransform.rect.width > 1000);
                surfaces[kind] = Bounds(paper.rectTransform);
                Check(surfaces[kind].xMin >= viewport.rect.xMin && surfaces[kind].xMax <= viewport.rect.xMax, "Panel fits horizontally "+kind+size);
                Capture(kind.ToLowerInvariant()+"-layout-"+(int)size.x+"x"+(int)size.y);
            }
            foreach (string kind in new[] { "Role", "Shop", "Inventory" })
            {
                Check(Mathf.Abs(surfaces[kind].width/surfaces["Equipment"].width-1)<.025f, "Peer paper width matches equipment "+kind+size);
                Check(Mathf.Abs(surfaces[kind].height/surfaces["Equipment"].height-1)<.025f, "Peer paper height matches equipment "+kind+size);
            }
            foreach (var p in panels.Values) p.gameObject.SetActive(false);
            panels["AccountProfile"].gameObject.SetActive(true);
            panelType.GetMethod("ApplyViewport").Invoke(panels["AccountProfile"], new object[] { new Rect(0,0,1,1),Rect.zero });
            Call("RefreshAccountProfileScenePanel",Root("AccountProfile"),"");
            PlayerPrefs.SetInt("PlayerCurrentLevelExperience",400); PlayerPrefs.SetInt("PlayerRequiredExperience",1000); PlayerPrefs.SetInt("PlayerMaxLevel",0);
            Call("ConfigureProfileExperienceRow",Root("AccountProfile"),true);
            foreach (string name in new[] { "ProfileAccountStatusText","ProfileCancellationDetailsText","ProfileComplianceText" })
                Check(!Find(Root("AccountProfile"),name).gameObject.activeSelf,"Removed profile field stays hidden "+name+size);
            RectTransform fill=(RectTransform)Find(Root("AccountProfile"),"ExperienceFill");
            Check(Mathf.Abs(fill.anchorMax.x-.4f)<.001f,"Experience reflects current-level ratio "+size);
            Canvas.ForceUpdateCanvases(); Capture("profile-layout-"+(int)size.x+"x"+(int)size.y);
        }
        foreach (var p in panels.Values) p.gameObject.SetActive(false);
        panels["Equipment"].gameObject.SetActive(true); Call("RenderEquipmentScenePanel",Root("Equipment")); Canvas.ForceUpdateCanvases();
        yield return null; Canvas.ForceUpdateCanvases(); camera.Render();
        Transform region=Find(Root("Equipment"),"EquipmentSlotsCard");
        Rect helmet=Bounds((RectTransform)Find(region,"EquipmentSlotAccessory"));
        foreach (string name in new[] { "EquipmentSlotWeapon","EquipmentSlotGloves","EquipmentSlotArmor","EquipmentSlotPet" })
            Check(Bounds((RectTransform)Find(region,name)).center.y < helmet.center.y,"Helmet above side equipment "+name);
        Check(Bounds((RectTransform)Find(region,"EquipmentSlotWeapon")).center.x < helmet.center.x && Bounds((RectTransform)Find(region,"EquipmentSlotGloves")).center.x < helmet.center.x,"Weapon and gloves on the left");
        Check(Bounds((RectTransform)Find(region,"EquipmentSlotArmor")).center.x > helmet.center.x && Bounds((RectTransform)Find(region,"EquipmentSlotPet")).center.x > helmet.center.x,"Armor and boots on the right");
        ScrollRect strip=Find(region,"EquipmentRoleStrip").GetComponent<ScrollRect>();
        Check(strip.content.childCount==8 && strip.horizontal && !strip.vertical,"All eight characters available in the horizontal strip");
        var button=strip.content.GetChild(0).GetComponent<Button>();
        Vector2 press=camera.WorldToScreenPoint(((RectTransform)button.transform).TransformPoint(((RectTransform)button.transform).rect.center));
        var pointerHits=new List<RaycastResult>();
        canvas.GetComponent<GraphicRaycaster>().Raycast(new PointerEventData(events){position=press},pointerHits);
        Check(pointerHits.Count>0 && pointerHits[0].gameObject.GetComponentInParent<Button>()==button,"Visible character card receives the real graphic raycast; position="+press+" hits="+string.Join(",",pointerHits.Select(hit=>hit.gameObject.name))+" target="+button.GetComponent<Image>().raycastTarget+" active="+button.gameObject.activeInHierarchy+" depth="+button.GetComponent<Image>().depth+" cull="+button.GetComponent<Image>().canvasRenderer.cull+" camera="+camera.pixelRect);
        var pointer=new PointerEventData(events) { button=PointerEventData.InputButton.Left,pressPosition=press,position=press,pointerPress=button.gameObject,rawPointerPress=button.gameObject,pointerDrag=strip.gameObject,eligibleForClick=true, pointerPressRaycast=pointerHits[0] };
        ExecuteEvents.Execute(strip.gameObject,pointer,ExecuteEvents.initializePotentialDrag);
        pointer.delta=new Vector2(-80,0);pointer.position+=pointer.delta;
        typeof(PointerInputModule).GetMethod("ProcessDrag",Flags).Invoke(events.GetComponent<StandaloneInputModule>(),new object[]{pointer});
        pointer.position+=new Vector2(-100,0);
        typeof(PointerInputModule).GetMethod("ProcessDrag",Flags).Invoke(events.GetComponent<StandaloneInputModule>(),new object[]{pointer});
        Check(pointer.dragging && !pointer.eligibleForClick && strip.content.anchoredPosition.x<0,"Dragging the strip scrolls and cancels character clicks");
        ExecuteEvents.Execute(strip.gameObject,pointer,ExecuteEvents.endDragHandler);strip.StopMovement();
        strip.horizontalNormalizedPosition=1;Canvas.ForceUpdateCanvases();
        var last=strip.content.GetChild(7).GetComponent<Button>();
        Vector2 lastPoint=camera.WorldToScreenPoint(((RectTransform)last.transform).TransformPoint(((RectTransform)last.transform).rect.center));
        pointerHits.Clear();canvas.GetComponent<GraphicRaycaster>().Raycast(new PointerEventData(events){position=lastPoint},pointerHits);
        Check(pointerHits.Count>0 && pointerHits[0].gameObject.GetComponentInParent<Button>()==last,"Last character receives pointer after scrolling into the clipped viewport");
        ExecuteEvents.Execute(last.gameObject,new PointerEventData(events){button=PointerEventData.InputButton.Left,position=lastPoint},ExecuteEvents.pointerClickHandler);
        Check((int)homeType.GetField("selectedEquipmentNpcIndex",Flags).GetValue(home)==7,"Last character can be selected without a network mutation");
        float retained=strip.content.anchoredPosition.x;Call("RenderEquipmentScenePanel",Root("Equipment"));
        Check(Mathf.Abs(strip.content.anchoredPosition.x-retained)<.01f,"Refresh preserves the carousel position");
        Set("equipmentMutationRunning",true);Call("RenderEquipmentScenePanel",Root("Equipment"));
        strip.content.GetChild(0).GetComponent<Button>().onClick.Invoke();
        Check((int)homeType.GetField("selectedEquipmentNpcIndex",Flags).GetValue(home)==7,"Pending equipment mutation prevents character changes");
        Set("equipmentMutationRunning",false);
        foreach (int current in new[] { 0,1000,2000 })
        {
            PlayerPrefs.SetInt("PlayerCurrentLevelExperience",current);Call("ConfigureProfileExperienceRow",Root("AccountProfile"),true);
            var fill=(RectTransform)Find(Root("AccountProfile"),"ExperienceFill");
            Check(fill.anchorMax.x>=0 && fill.anchorMax.x<=1,"Experience clamps valid range "+current);
        }
        PlayerPrefs.SetInt("PlayerMaxLevel",1);Call("ConfigureProfileExperienceRow",Root("AccountProfile"),true);
        Check(Find(Root("AccountProfile"),"ExperienceAmount").GetComponent<TMP_Text>().text=="已满级","Max-level experience is explicit");
        ValidateSelectedUiMerge.Verify(home, panels, viewport, camera);
        var entry=BattleAnimationCatalog.Find("moyuan");
        Check(entry!=null && entry==BattleAnimationCatalog.Find("Npc_8") && entry==BattleAnimationCatalog.Find("400004"),"Moyuan aliases resolve to one battle entry");
        foreach (var clip in entry.animations)
        {
            var sequence=clip.Load();Check(sequence!=null && sequence.IsValid && sequence.frames.All(frame=>frame!=null),"Imported sequence references are complete "+clip.id);
            Check(sequence.frameRate==24,"Source frames retained at 24 fps "+clip.id);
            foreach (var binding in sequence.effects ?? Array.Empty<BattleEffectBinding>()) Check(binding.effect!=null && binding.effect.IsValid,"Action effect has complete frames and anchors "+clip.id);
        }
        Check(entry.Resolve(BattleAnimationAction.SkillAttack,"moyuan_heavy_strike").sequenceId=="Moyuan_HeavyStrike","Second server skill resolves to the supplied twin-dragon action");
        Check(entry.Resolve(BattleAnimationAction.SkillAttack,"moyuan_power_strike").sequenceId=="Moyuan_PowerStrike","First server skill resolves to the supplied skill action");
        var portrait=Resources.Load("UI/RolePortraitAnimations/Npc_1_Male");
        var frames=(Sprite[])portrait.GetType().GetField("frames").GetValue(portrait);
        Check(frames.Length==107 && frames.All(frame=>frame.rect.size==new Vector2(960,1024) && Vector2.Distance(frame.pivot,new Vector2(480,64))<.1f),"Moyuan portrait matches all characters' canvas, feet pivot and full 107-frame idle");
        foreach (var texture in frames.Select(frame=>frame.texture).Distinct())
        {
            var importer=(TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(texture));
            Check(importer.GetPlatformTextureSettings("Standalone").format==TextureImporterFormat.BC7 && !importer.mipmapEnabled,"Portrait preserves BC7 quality without mip reduction");
        }
    }
    private Rect Bounds(RectTransform rect)
    {
        var corners=new Vector3[4];rect.GetWorldCorners(corners);
        Vector2 min=viewport.InverseTransformPoint(corners[0]),max=viewport.InverseTransformPoint(corners[2]);return Rect.MinMaxRect(min.x,min.y,max.x,max.y);
    }
    private void Capture(string name)
    {
        camera.Render();var previous=RenderTexture.active;RenderTexture.active=camera.targetTexture;
        var texture=new Texture2D(camera.targetTexture.width,camera.targetTexture.height,TextureFormat.RGB24,false);
        texture.ReadPixels(new Rect(0,0,texture.width,texture.height),0,0);texture.Apply();
        File.WriteAllBytes(Path.Combine(ValidateProfileEquipmentMoyuan.Output,name+".png"),texture.EncodeToPNG());Destroy(texture);RenderTexture.active=previous;
    }
}
