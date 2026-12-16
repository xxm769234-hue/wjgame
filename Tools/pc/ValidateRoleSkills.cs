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

public static class ValidateRoleSkills
{
    internal const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    internal static string Output;
    internal static GameObject Fixture;
    internal static readonly List<string> Checks = new List<string>();
    [Serializable] private sealed class Profile { public string outputDirectory; }
    [Serializable] private sealed class Report { public bool passed; public bool liveAccountActions; public string[] checks; public string error; }
    public static void Run()
    {
        Output = Path.Combine(Path.GetDirectoryName(JsonUtility.FromJson<Profile>(File.ReadAllText("ProjectSettings/WindowsRelease.json")).outputDirectory), "Checks");
        var scene = EditorSceneManager.OpenScene("Assets/_Project/Scenes/HomeScene.unity");
        foreach (GameObject root in scene.GetRootGameObjects()) root.SetActive(false);
        Type type = Type.GetType("HomePageScenePanel, WeijunGameProject", true);
        Component panel = Resources.FindObjectsOfTypeAll(type).Cast<Component>().Single(value => value.gameObject.scene == scene
            && type.GetProperty("PanelType").GetValue(value).ToString() == "Role");
        var copy = UnityEngine.Object.Instantiate(panel.gameObject); copy.SetActive(false);
        Fixture = PrefabUtility.SaveAsPrefabAsset(copy, "Assets/Editor/RoleSkillPanelFixture.prefab");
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
        new GameObject("Role skill validation").AddComponent<RoleSkillsValidationRunner>().StartTests();
    }
    internal static void Check(bool valid, string message)
    {
        if (!valid) throw new Exception(message);
        Checks.Add(message);
    }
    internal static void Finish(Exception error)
    {
        Directory.CreateDirectory(Output);
        File.WriteAllText(Path.Combine(Output, "role-skills-check.json"), JsonUtility.ToJson(new Report
        { passed = error == null, checks = Checks.ToArray(), error = error?.ToString() ?? "" }, true));
        if (error != null) Debug.LogException(error);
        else Debug.Log("[RoleSkills] PASS " + Checks.Count);
        EditorApplication.Exit(error == null ? 0 : 1);
    }
}

public sealed class RoleSkillsValidationRunner : MonoBehaviour
{
    private const BindingFlags Flags = ValidateRoleSkills.Flags;
    [Serializable] private sealed class FixtureData { public ProfileData[] profiles; public Catalog[] catalog; public Buff[] buffs; }
    [Serializable] private sealed class ProfileData { public int definition_id; public string attribute_type; public Slot[] skill_slots; }
    [Serializable] private sealed class Slot { public int slot_index; public Skill skill; }
    [Serializable] private sealed class Skill { public string skill_key; public string skill_name; public float skill_multiplier; public string damage_attribute; public string effect_type; public string target_side; public string target_mode; public long target_buff_preset_id; public float heal_multiplier; }
    [Serializable] private sealed class Catalog { public int npcId; public string name; public string icon; public string combatAttribute; }
    [Serializable] private sealed class Buff { public long buff_preset_id; public float effect_value; }
    private Camera renderCamera;
    private RectTransform viewport;
    private Component panel;
    private Component home;
    private Type homeType;
    private Type presentationType;
    private EventSystem events;
    private object presets;
    private FixtureData data;
    private static void Check(bool value, string message) => ValidateRoleSkills.Check(value, message);
    public void StartTests() => StartCoroutine(Guard());
    private IEnumerator Guard()
    {
        IEnumerator routine = Verify();
        while (true)
        {
            object current;
            try { if (!routine.MoveNext()) break; current = routine.Current; }
            catch (Exception error) { ValidateRoleSkills.Finish(error); yield break; }
            yield return current;
        }
        ValidateRoleSkills.Finish(null);
    }
    private IEnumerator Verify()
    {
        homeType = Type.GetType("HomePageUI, WeijunGameProject", true);
        presentationType = Type.GetType("RoleSkillPresentation, WeijunGameProject", true);
        string json = File.ReadAllText("Assets/Editor/RoleSkillsFixture.json");
        data = JsonUtility.FromJson<FixtureData>(json);
        var homeObject = new GameObject("Offline role UI"); homeObject.SetActive(false);
        home = homeObject.AddComponent(homeType);
        // Parse the same server JSON into the game's actual private response models.
        string profilesJson = "{\"data\":" + ExtractArray(json, "profiles") + "}";
        var profileResponse = JsonUtility.FromJson(profilesJson, homeType.GetNestedType("RoleCombatProfilesApiResponse", Flags));
        homeType.GetField("roleCombatProfiles", Flags).SetValue(home, profileResponse.GetType().GetField("data", Flags).GetValue(profileResponse));
        var buffResponse = JsonUtility.FromJson("{\"data\":" + ExtractArray(json, "buffs") + "}", homeType.GetNestedType("RoleSkillBuffResponse", Flags));
        presets = buffResponse.GetType().GetField("data", Flags).GetValue(buffResponse);
        homeType.GetField("roleSkillBuffs", Flags).SetValue(home, presets);
        renderCamera = new GameObject("Role skill camera", typeof(Camera)).GetComponent<Camera>();
        renderCamera.transform.position = new Vector3(0, 0, -1000);
        renderCamera.orthographic = true;
        renderCamera.farClipPlane = 2000f;
        renderCamera.clearFlags = CameraClearFlags.SolidColor;
        renderCamera.backgroundColor = new Color(.24f, .20f, .17f);
        Canvas canvas = new GameObject("Role canvas", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster)).GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace; canvas.worldCamera = renderCamera;
        viewport = (RectTransform)canvas.transform;
        GameObject instance = Instantiate(ValidateRoleSkills.Fixture, viewport);
        panel = instance.GetComponent(Type.GetType("HomePageScenePanel, WeijunGameProject", true));
        homeType.GetField("rolePanelObject", Flags).SetValue(home, instance);
        instance.SetActive(true);
        homeType.GetMethod("CloseRoleActionPanels", Flags).Invoke(home, new object[] { panel.transform });
        events = EventSystem.current ?? new GameObject("Role events", typeof(EventSystem)).GetComponent<EventSystem>();
        Resize(new Vector2(1280, 720));
        var descriptions = new List<string>();
        foreach (ProfileData profile in data.profiles)
        {
            Catalog catalog = data.catalog.Single(item => item.npcId == profile.definition_id);
            Configure(catalog);
            yield return null;
            Check(!Find("RoleDetailDescriptionViewport").gameObject.activeSelf && !Find("RoleDetailDescription").gameObject.activeSelf,
                "Old description is hidden: " + catalog.name);
            Check(Find("RoleDetailDescriptionT").GetComponent<TMP_Text>().text == "角色技能", "Role skill heading replaces description: " + catalog.name);
            Button[] buttons = Find("RoleSkills").GetComponentsInChildren<Button>();
            Check(buttons.Length == profile.skill_slots.Length, "Exact server skill slots shown: " + catalog.name);
            for (int index = 0; index < buttons.Length; index++)
            {
                Button button = buttons[index];
                Skill skill = profile.skill_slots.OrderBy(slot => slot.slot_index).ElementAt(index).skill;
                Check(button.name.EndsWith(skill.skill_key, StringComparison.Ordinal), "Server slot order retained: " + skill.skill_key);
                Image icon = button.GetComponent<Image>();
                string expectedIcon = skill.skill_key == "power_strike_3001" ? "XiazhiPowerStrike"
                    : skill.skill_key == "xiazhi_heavy_strike" ? "XiazhiHeavyStrike"
                    : skill.skill_key == "moyuan_power_strike" ? "MoyuanPowerStrike"
                    : skill.skill_key == "moyuan_heavy_strike" ? "MoyuanHeavyStrike" : null;
                if (expectedIcon != null) Check(icon.sprite != null && icon.sprite.name == expectedIcon,
                    "Protagonist artwork matches animation identity: " + skill.skill_key);
                Check(icon.sprite != null && icon.sprite.rect.size == new Vector2(512, 512), "Imported user icon present: " + skill.skill_key);
                Check(icon.rectTransform.sizeDelta == new Vector2(88, 88) && icon.preserveAspect, "Uniform icon size: " + skill.skill_key);
                foreach (Vector2 size in new[] { new Vector2(960,540), new Vector2(1280,720), new Vector2(1440,1080), new Vector2(2560,1080) })
                {
                    Resize(size);
                    GameObject iconHit = TopHit(icon.rectTransform);
                    if (iconHit != button.gameObject) Capture("pointer-failure");
                    Check(iconHit == button.gameObject, "Skill icon receives pointer: " + skill.skill_key + size + " hit=" + iconHit?.name
                        + " depth=" + icon.depth + " culled=" + icon.canvasRenderer.cull + " canvas=" + icon.canvas.name);
                    Click(button.gameObject);
                    yield return null;
                    Transform modal = Find("RoleSkillOverlay");
                    Check(modal.gameObject.activeSelf, "Pointer opens skill window: " + skill.skill_key + size);
                    TMP_Text text = Find("SkillDescription").GetComponent<TMP_Text>();
                    Check(text.text.Contains("【") && !text.text.Contains("暂不可用") && !text.text.Contains("读取"), "Server skill has complete description: " + skill.skill_key);
                    if (expectedIcon != null)
                        Check(text.text.Contains("敌方单体") && text.text.Contains("星属性")
                            && text.text.Contains((skill.skill_multiplier * 100f).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + "%"),
                            "Protagonist description uses current server target, multiplier and attribute: " + skill.skill_key);
                    if (skill.effect_type == "HEAL") Check(text.text.Contains("30%") && text.text.Contains("目标最大生命值"), "Healing uses server target-health formula");
                    if (skill.target_buff_preset_id == 16186) Check(text.text.Contains("全部伤害") && text.text.Contains("15%") && !text.text.Contains("攻击力"), "Damage buff is not mislabeled as attack");
                    if (skill.target_buff_preset_id == 16185) Check(text.text.Contains("防御") && text.text.Contains("降低") && text.text.Contains("20%"), "Armor debuff uses negative server value");
                    if (skill.skill_key == "crushing_blow_3002") Check(text.text.Contains("物理") && text.text.Contains("部分目标") && text.text.Contains("150%"), "Explicit server damage attribute overrides role attribute");
                    if (skill.skill_key == "power_strike_3002") Check(text.text.Contains("星属性") && text.text.Contains("敌方全体"), "Missing damage attribute inherits role attribute");
                    RectTransform paper = (RectTransform)Find("RoleSkillPaper");
                    Check(Mathf.Abs(paper.lossyScale.x / paper.lossyScale.y - 1f) < .001f, "Popup and font are not stretched: " + size);
                    Rect shadeBounds = Bounds((RectTransform)Find("FullScreenShade"));
                    Check(shadeBounds.xMin <= viewport.rect.xMin + .1f && shadeBounds.xMax >= viewport.rect.xMax - .1f
                        && shadeBounds.yMin <= viewport.rect.yMin + .1f && shadeBounds.yMax >= viewport.rect.yMax - .1f, "Shade covers entire screen: " + size);
                    Vector3 positionBefore = panel.transform.position;
                    Vector3 scaleBefore = panel.transform.localScale;
                    panel.GetType().GetMethod("ApplyViewport").Invoke(panel, new object[] { new Rect(0,0,1,1), Rect.zero });
                    Check(Vector3.Distance(positionBefore,panel.transform.position)<.01f && Vector3.Distance(scaleBefore,panel.transform.localScale)<.01f, "Popup does not resize the role page");
                    GameObject hit = TopHit(icon.rectTransform);
                    Check(hit != button.gameObject, "Modal prevents clicking role skills underneath");
                    Click(paper.gameObject);
                    Check(modal.gameObject.activeSelf, "Clicking paper does not dismiss or leak through");
                    if (index == 0 && size.x == 1280)
                    {
                        homeType.GetField("roleActionPanelNpcId", Flags).SetValue(home, catalog.npcId);
                        homeType.GetMethod("ConfigureRoleActionPanels", Flags).Invoke(home, new object[] { panel.transform, MakeEntry(catalog) });
                        Check(modal.gameObject.activeSelf, "Refreshing an unowned role does not dismiss skill details");
                    }
                    if (size.x == 1280)
                    {
                        descriptions.Add(catalog.name + " / " + skill.skill_name + "\n" + text.text);
                        Capture("skill-" + skill.skill_key);
                    }
                    Click(Find("RoleSkillCloseButton").gameObject);
                    Check(!modal.gameObject.activeSelf, "Close button dismisses skill details");
                }
            }
            Resize(new Vector2(1280,720));
            Capture("role-skills-" + catalog.npcId);
            Click(buttons[0].gameObject);
            Configure(data.catalog.First(item => item.npcId != catalog.npcId));
            Check(!Find("RoleSkillOverlay").gameObject.activeSelf, "Switching role closes stale skill window");
        }
        File.WriteAllText(Path.Combine(ValidateRoleSkills.Output,"skill-descriptions.txt"),string.Join("\n\n",descriptions));
        Catalog last = data.catalog.First(); Configure(last); yield return null;
        Button first = Find("RoleSkills").GetComponentInChildren<Button>();
        Click(first.gameObject);
        Click(Find("RoleSkillOverlay").gameObject);
        Check(!Find("RoleSkillOverlay").gameObject.activeSelf,"Outer shade dismisses details");
        Click(first.gameObject);
        panel.gameObject.SetActive(false); panel.gameObject.SetActive(true);
        Check(!Find("RoleSkillOverlay").gameObject.activeSelf,"Reopening role page does not reopen stale details");
        var definitionsResponse = JsonUtility.FromJson("{\"data\":" + ExtractArray(json, "skills") + "}", homeType.GetNestedType("RoleSkillDefinitionsResponse", Flags));
        homeType.GetField("protagonistSkillDefinitions", Flags).SetValue(home, definitionsResponse.GetType().GetField("data", Flags).GetValue(definitionsResponse));
        homeType.GetField("roleCombatProfiles", Flags).SetValue(home, null);
        foreach (int id in new[] { 3001, 400004 })
        {
            Configure(data.catalog.Single(item => item.npcId == id));
            yield return null;
            Button[] preview = Find("RoleSkills").GetComponentsInChildren<Button>();
            Check(preview.Length == 2, "Unowned protagonist previews both server skills: " + id);
            foreach (Button button in preview)
            {
                Click(button.gameObject);
                Check(Find("SkillDescription").GetComponent<TMP_Text>().text.Contains("星属性"), "Unowned preview inherits server catalog attribute: " + id);
                Click(Find("RoleSkillCloseButton").gameObject);
            }
        }
        homeType.GetField("roleCombatProfiles",Flags).SetValue(home,null);
        homeType.GetField("roleCombatProfilesLoading",Flags).SetValue(home,true);
        Configure(last);
        Check(Find("RoleSkills").GetComponentsInChildren<Button>().Length==0,"Loading new session cannot display old skill buttons");
        Check(Find("SkillStatus").GetComponent<TMP_Text>().text.Contains("读取中"),"Loading state is explicit");
        Check(Directory.GetFiles("Assets/_Project/Resources/UI/RoleSkillIcons","*.png").Length==16,"Twelve existing and four protagonist skill icons imported");
    }

    private void Configure(Catalog catalog)
    {
        object entry = MakeEntry(catalog);
        homeType.GetMethod("ConfigureRoleDescription",Flags).Invoke(home,new object[]{panel.transform,entry});
        foreach(var text in panel.GetComponentsInChildren<TMP_Text>(true))
        {
            if(text.name=="RoleDetailName")text.text=catalog.name;
        }
        Image portrait = Find("NPCModel").GetComponent<Image>();
        homeType.GetMethod("ApplyRoleIcon",Flags).Invoke(home,new object[]{portrait,null,catalog.name,new[]{catalog.icon},true});
    }
    private object MakeEntry(Catalog catalog)
    {
        Type entryType = homeType.GetNestedType("RoleDisplayEntry",Flags);
        Type catalogType = homeType.GetNestedType("RoleCatalogEntry",Flags);
        object actualCatalog = JsonUtility.FromJson(JsonUtility.ToJson(catalog),catalogType);
        return Activator.CreateInstance(entryType,Flags,null,new object[]{actualCatalog,null,false},null);
    }
    private Transform Find(string name) => panel.GetComponentsInChildren<Transform>(true).First(item=>item.name==name);
    private void Resize(Vector2 size)
    {
        if(renderCamera.targetTexture!=null){renderCamera.targetTexture.Release();Destroy(renderCamera.targetTexture);}
        renderCamera.targetTexture=new RenderTexture((int)size.x,(int)size.y,24);
        renderCamera.orthographicSize=size.y*.5f;renderCamera.aspect=size.x/size.y;
        viewport.sizeDelta=size;
        panel.GetType().GetMethod("ApplyViewport").Invoke(panel,new object[]{new Rect(0,0,1,1),Rect.zero});
        Canvas.ForceUpdateCanvases();
        renderCamera.Render();
    }
    private Rect Bounds(RectTransform rectangle)
    {
        var corners=new Vector3[4];rectangle.GetWorldCorners(corners);
        Vector2 min=viewport.InverseTransformPoint(corners[0]),max=viewport.InverseTransformPoint(corners[2]);
        return Rect.MinMaxRect(min.x,min.y,max.x,max.y);
    }
    private GameObject TopHit(RectTransform rectangle)
    {
        var pointer=new PointerEventData(events){position=renderCamera.WorldToScreenPoint(rectangle.TransformPoint(rectangle.rect.center))};
        var hits=new List<RaycastResult>();events.RaycastAll(pointer,hits);return hits.Count==0?null:hits[0].gameObject;
    }
    private void Click(GameObject target)=>ExecuteEvents.Execute(target,new PointerEventData(events){button=PointerEventData.InputButton.Left},ExecuteEvents.pointerClickHandler);
    private void Capture(string name)
    {
        Canvas.ForceUpdateCanvases();renderCamera.Render();
        RenderTexture old=RenderTexture.active;RenderTexture.active=renderCamera.targetTexture;
        var picture=new Texture2D(renderCamera.targetTexture.width,renderCamera.targetTexture.height,TextureFormat.RGB24,false);
        picture.ReadPixels(new Rect(0,0,picture.width,picture.height),0,0);picture.Apply();
        File.WriteAllBytes(Path.Combine(ValidateRoleSkills.Output,name+".png"),picture.EncodeToPNG());Destroy(picture);RenderTexture.active=old;
    }
    private static string ExtractArray(string json,string key)
    {
        int start=json.IndexOf('[',json.IndexOf("\""+key+"\"",StringComparison.Ordinal)),depth=0;
        bool quoted=false,escape=false;
        for(int index=start;index<json.Length;index++)
        {
            char c=json[index];if(escape){escape=false;continue;}if(quoted&&c=='\\'){escape=true;continue;}
            if(c=='"'){quoted=!quoted;continue;}if(quoted)continue;
            if(c=='[')depth++;else if(c==']'&&--depth==0)return json.Substring(start,index-start+1);
        }
        throw new Exception("Missing fixture array: "+key);
    }
}
