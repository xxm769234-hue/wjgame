using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using TMPro;

public static class ValidateRolePortraitPlacement
{
    internal const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    internal static string Output;
    internal static GameObject Fixture;
    internal static readonly List<string> Checks = new List<string>();
    [Serializable] private sealed class Profile { public string outputDirectory; }
    [Serializable] private sealed class Report { public bool passed; public string[] checks; public string error; }
    public static void Run()
    {
        Output = Path.Combine(Path.GetDirectoryName(JsonUtility.FromJson<Profile>(File.ReadAllText("ProjectSettings/WindowsRelease.json")).outputDirectory), "Checks");
        var scene = EditorSceneManager.OpenScene("Assets/_Project/Scenes/HomeScene.unity");
        foreach (GameObject root in scene.GetRootGameObjects()) root.SetActive(false);
        var fixture = new GameObject("Actual role and battle-entry objects"); fixture.SetActive(false);
        foreach (string name in new[] { "NPCModel", "NPCModelBg", "BattleModeEntry" })
        {
            Image source = Resources.FindObjectsOfTypeAll<Image>().Single(image => image.gameObject.scene == scene && image.name == name);
            var copy = UnityEngine.Object.Instantiate(source.gameObject, fixture.transform);
            copy.name = name;
        }
        Fixture = PrefabUtility.SaveAsPrefabAsset(fixture, "Assets/Editor/RolePlacementFixture.prefab");
        UnityEngine.Object.DestroyImmediate(fixture);
        EditorSettings.enterPlayModeOptionsEnabled = true;
        EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload | EnterPlayModeOptions.DisableSceneReload;
        EditorApplication.update += Await;
        EditorApplication.isPlaying = true;
    }
    private static void Await()
    {
        if (!Application.isPlaying) return;
        EditorApplication.update -= Await;
        new GameObject("Portrait placement checks").AddComponent<RolePortraitPlacementRunner>().StartTests();
    }
    internal static void Check(bool valid, string message)
    {
        if (!valid) throw new Exception(message);
        Checks.Add(message);
    }
    internal static void Finish(Exception error)
    {
        File.WriteAllText(Path.Combine(Output, "role-portrait-placement-check.json"), JsonUtility.ToJson(new Report { passed = error == null, checks = Checks.ToArray(), error = error?.ToString() ?? "" }, true));
        if (error != null) Debug.LogException(error);
        EditorApplication.Exit(error == null ? 0 : 1);
    }
}

public sealed class RolePortraitPlacementRunner : MonoBehaviour
{
    private const BindingFlags Flags = ValidateRolePortraitPlacement.Flags;
    private static void Check(bool valid, string message) => ValidateRolePortraitPlacement.Check(valid, message);
    public void StartTests() => StartCoroutine(Guard());
    private IEnumerator Guard()
    {
        IEnumerator routine = Verify();
        while (true)
        {
            object current;
            try { if (!routine.MoveNext()) break; current = routine.Current; }
            catch (Exception error) { ValidateRolePortraitPlacement.Finish(error); yield break; }
            yield return current;
        }
        ValidateRolePortraitPlacement.Finish(null);
    }
    private IEnumerator Verify()
    {
        var originals = ValidateRolePortraitPlacement.Fixture.GetComponentsInChildren<Image>(true);
        Image originalModel = originals.Single(image => image.name == "NPCModel");
        Image originalPlatform = originals.Single(image => image.name == "NPCModelBg");
        var camera = new GameObject("Portrait camera", typeof(Camera)).GetComponent<Camera>();
        camera.transform.position = new Vector3(0,0,-1000); camera.orthographic = true;
        camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.3f,.32f,.35f);
        Canvas canvas = new GameObject("Portrait canvas", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster)).GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace; canvas.worldCamera = camera;
        var viewport = (RectTransform)canvas.transform;
        var panel = new GameObject("Actual role presentation", typeof(RectTransform)).GetComponent<RectTransform>();
        panel.SetParent(viewport, false); panel.sizeDelta = new Vector2(1920,1080);
        Image platform = Instantiate(originalPlatform, panel); Image model = Instantiate(originalModel, panel);
        platform.name = "NPCModelBg"; model.name = "NPCModel";
        platform.gameObject.SetActive(true); model.gameObject.SetActive(true);
        var animationType = Type.GetType("RolePortraitAnimation, WeijunGameProject", true);
        var artType = Type.GetType("RoleDetailPortraitArt, WeijunGameProject", true);
        Check((string)artType.GetMethod("ResolveKey").Invoke(null,new object[]{new[]{"field_steward"},"夏织","MALE"})=="Npc_1_Female","Explicit server Xiazhi identity keeps female animation despite unrelated saved starter gender");
        var configure = animationType.GetMethod("Configure", Flags);
        var align = animationType.GetMethod("AlignToPlatform", Flags);
        var homeType = Type.GetType("HomePageUI, WeijunGameProject", true);
        var homeObject = new GameObject("Offline role UI"); homeObject.SetActive(false);
        var home = homeObject.AddComponent(homeType);
        var applyRole = homeType.GetMethod("ApplyRoleIcon", Flags);
        var portraitSizes = new Dictionary<Vector2, Vector2>();
        foreach (string alias in new[] { "Npc_8", "moyuan", "400004", "墨渊" })
            Check((string)artType.GetMethod("ResolveKey").Invoke(null,new object[] {new[]{alias},"墨渊","FEMALE"}) == "Npc_1_Male", "Moyuan always uses the orange-haired male: " + alias);
        var avatar = new GameObject("Moyuan list avatar",typeof(RectTransform),typeof(Image)).GetComponent<Image>();
        applyRole.Invoke(home,new object[]{avatar,null,"墨渊",new[]{"Npc_8","moyuan","400004"},false});
        Check(avatar.enabled && avatar.sprite != null,"Moyuan list and catalog avatar resolves from server keys");
        foreach (string key in new[] { "Npc_1_Female", "Npc_1_Male", "Npc_2", "Npc_3", "Npc_4", "Npc_5", "Npc_6", "Npc_7", "Npc_8" })
        {
            Sprite preview = (Sprite)artType.GetMethod("Resolve").Invoke(null, new object[] { new[] { key }, key, "FEMALE" });
            Check(preview != null && preview.rect.size == new Vector2(960,1024) && preview.pivot == new Vector2(480,64), "Aligned preview loaded: " + key);
            model.gameObject.SetActive(false);
            applyRole.Invoke(home, new object[] { model, null, key, new[] { key }, true });
            Check(model.sprite == preview, "Switch immediately uses the new matching preview: " + key);
            model.gameObject.SetActive(true);
            Component player = model.GetComponent(animationType);
            float deadline = Time.realtimeSinceStartup + 20f;
            while (animationType.GetField("sequence", Flags).GetValue(player) == null && Time.realtimeSinceStartup < deadline) yield return null;
            var sequence = animationType.GetField("sequence", Flags).GetValue(player) as ScriptableObject;
            Check(sequence != null, "Animation loaded: " + key);
            Sprite[] frames = (Sprite[])sequence.GetType().GetField("frames").GetValue(sequence);
            if (key == "Npc_1_Male" || key == "Npc_1_Female") Check(frames.All(f => AssetDatabase.GetAssetPath(f).Contains("BossPortrait20261204/" + key + "/")), "Role platform uses the authored front idle: " + key);
            foreach (Vector2 size in new[] { new Vector2(1280,720), new Vector2(1440,1080), new Vector2(1920,1080), new Vector2(2560,1080) })
            {
                viewport.sizeDelta = size; panel.localScale = new Vector3(size.x/1920f,size.y/1080f,1);
                panel.anchoredPosition = new Vector2(120*size.x/1920f,0);
                Canvas.ForceUpdateCanvases();
                model.sprite = preview;
                Vector3[] before = MeshPoints(model, player);
                Vector2 portraitSize = new Vector2(Vector3.Distance(before[1], before[2]), Vector3.Distance(before[1], before[3]));
                if (portraitSizes.TryGetValue(size, out Vector2 firstSize))
                    Check(Vector2.Distance(portraitSize, firstSize) < .01f, "All roles use one display size: " + key + " " + size);
                else portraitSizes.Add(size, portraitSize);
                float platformWidth = platform.rectTransform.TransformVector(Vector3.right * platform.rectTransform.rect.width).magnitude;
                float platformHeight = platform.rectTransform.TransformVector(Vector3.up * platform.rectTransform.rect.height).magnitude;
                float originalHeight = Mathf.Min(platformWidth * .96f / 960f, platformHeight * .91f / 1024f) * 1024f;
                Check(Mathf.Abs(portraitSize.y / originalHeight - 1.12f) < .001f, "Portrait is enlarged by 12 percent: " + key + " " + size);
                Vector3 expectedFoot = platform.rectTransform.TransformPoint(new Vector3(platform.rectTransform.rect.center.x, Mathf.Lerp(platform.rectTransform.rect.yMin,platform.rectTransform.rect.yMax,.14f)));
                for (int frame = 0; frame < frames.Length; frame++)
                {
                    model.sprite = frames[frame];
                    Vector3[] points = MeshPoints(model, player);
                    Check(Vector3.Distance(points[0], expectedFoot) < .01f, "Feet stay on platform: " + key + " " + size + " frame=" + frame);
                    Check(Vector3.Distance(points[1], before[1]) < .01f && Vector3.Distance(points[2], before[2]) < .01f, "Preview and every frame retain one size: " + key + " " + size + " frame=" + frame);
                    Check(Mathf.Abs(Vector3.Distance(points[1],points[2]) / Vector3.Distance(points[1],points[3]) - 960f/1024f) < .001f, "Portrait retains proportions: " + key);
                }
                model.sprite = frames[0];
                animationType.GetField("elapsed",Flags).SetValue(player,0f);
                camera.aspect = size.x/size.y; camera.orthographicSize = size.y*.5f;
                if(camera.targetTexture != null) { camera.targetTexture.Release(); Destroy(camera.targetTexture); }
                camera.targetTexture = new RenderTexture((int)size.x,(int)size.y,24);
                Canvas.ForceUpdateCanvases(); camera.Render();
                RenderTexture previous = RenderTexture.active; RenderTexture.active = camera.targetTexture;
                var picture = new Texture2D((int)size.x,(int)size.y,TextureFormat.RGB24,false);
                picture.ReadPixels(new Rect(0,0,size.x,size.y),0,0); picture.Apply();
                File.WriteAllBytes(Path.Combine(ValidateRolePortraitPlacement.Output,"role-platform-"+key+"-"+(int)size.x+"x"+(int)size.y+".png"),picture.EncodeToPNG());
                Destroy(picture); RenderTexture.active = previous;
            }
            applyRole.Invoke(home, new object[] { model, null, key, new[] { key }, true });
            Check(model.sprite != null && model.sprite.rect.size == preview.rect.size, "Repeated role refresh never substitutes legacy size: " + key);
            model.gameObject.SetActive(false);
            Check(model.sprite == preview, "Closing restores aligned preview: " + key);
            sequence = null; frames = null;
            yield return Resources.UnloadUnusedAssets();
        }
        var events = new GameObject("Offline events",typeof(EventSystem)).GetComponent<EventSystem>();
        var viewType = Type.GetType("HomePageBookView, WeijunGameProject",true);
        var view = canvas.gameObject.AddComponent(viewType);
        Image card = Instantiate(originals.Single(image=>image.name=="BattleModeEntry"),viewport);
        card.gameObject.SetActive(true);
        Button button = card.GetComponentInChildren<Button>(true);
        button.onClick.RemoveAllListeners();
        viewType.GetField("battleButton",Flags).SetValue(view,button);
        viewType.GetMethod("ApplyApprovedEntryIcons").Invoke(view,null);
        Check(button.GetComponent<Image>().enabled && button.GetComponent<Image>().sprite != null,"Homepage battle entry keeps its original icon");
        Check(button.IsActive(),"Homepage battle entry remains interactive");
        int clicked = 0; button.onClick.AddListener(()=>clicked++);
        ExecuteEvents.Execute(button.gameObject,new PointerEventData(events){button=PointerEventData.InputButton.Left},ExecuteEvents.pointerClickHandler);
        Check(clicked==1,"Homepage battle button retains its action");
        button.interactable=false;
        ExecuteEvents.Execute(button.gameObject,new PointerEventData(events){button=PointerEventData.InputButton.Left},ExecuteEvents.pointerClickHandler);
        Check(clicked==1,"Homepage battle button respects locked feature gate");
        Sprite enemyDecor = Resources.Load<Sprite>("IdleAdventureUI/FormationBook/Decor");
        Check(enemyDecor != null && enemyDecor.rect.size == new Vector2(1024,576),"Enemy preview decor keeps existing PC import size");
        var starterType = Type.GetType("StarterCharacterSelectionView, WeijunGameProject", true);
        Component starter = (Component)starterType.GetMethod("Create").Invoke(null, new object[] { home.transform, (Action)(() => {}) });
        Canvas starterCanvas = starter.GetComponent<Canvas>();
        starterCanvas.GetComponent<CanvasScaler>().enabled = false;
        starterCanvas.renderMode = RenderMode.WorldSpace;
        starterCanvas.worldCamera = camera;
        var starterRect = (RectTransform)starter.transform;
        starterRect.position = Vector3.zero;
        starterRect.localScale = Vector3.one;
        starterRect.sizeDelta = new Vector2(1920,1080);
        int confirmations = 0;
        starterType.GetMethod("ShowLive").Invoke(starter,new object[] { (Action<string>)(_ => confirmations++), (Action)(() => {}) });
        starterType.GetMethod("SetLiveState").Invoke(starter,new object[] { true,false,false,null,"请选择一位伙伴" });
        Check(starter.transform.Find("StarterClose") == null, "Starter selection has no Later button or leftover hit target");
        foreach (int chosen in new[] { 0,1 })
        {
            starterType.GetMethod("SelectSide").Invoke(starter,new object[] { chosen });
            starterType.GetMethod("PreviewSelection").Invoke(starter,null);
            yield return new WaitForSecondsRealtime(.8f);
            foreach (Vector2 size in new[] { new Vector2(1920,1080),new Vector2(1440,1080),new Vector2(2560,1080) })
            {
                starterRect.sizeDelta = size;
                starterType.GetMethod("Layout",Flags).Invoke(starter,null);
                Canvas.ForceUpdateCanvases();
                camera.aspect=size.x/size.y; camera.orthographicSize=size.y*.5f;
                if(camera.targetTexture!=null) { camera.targetTexture.Release(); Destroy(camera.targetTexture); }
                camera.targetTexture=new RenderTexture((int)size.x,(int)size.y,24);
                camera.Render();
                var savedTarget=RenderTexture.active; RenderTexture.active=camera.targetTexture;
                var snapshot=new Texture2D((int)size.x,(int)size.y,TextureFormat.RGB24,false);
                snapshot.ReadPixels(new Rect(0,0,size.x,size.y),0,0); snapshot.Apply();
                File.WriteAllBytes(Path.Combine(ValidateRolePortraitPlacement.Output,"starter-confirm-"+chosen+"-"+(int)size.x+".png"),snapshot.EncodeToPNG());
                Destroy(snapshot); RenderTexture.active=savedTarget;
                foreach (Button control in starter.GetComponentsInChildren<Button>())
                {
                    TMP_Text label = control.GetComponentInChildren<TMP_Text>();
                    if (label == null) continue;
                    label.ForceMeshUpdate();
                    var rectangle = (RectTransform)control.transform;
                    Check(Vector3.Distance(rectangle.TransformPoint(rectangle.rect.center),label.rectTransform.TransformPoint(label.rectTransform.rect.center))<.01f,
                        "Starter button text remains centered on its plate: " + control.name + " " + size);
                    Check(!label.isTextTruncated, "Starter button caption fits: " + control.name + " " + size);
                    for (int character=0; character<label.textInfo.characterCount; character++)
                    {
                        var glyph=label.textInfo.characterInfo[character];
                        if (!glyph.isVisible) continue;
                        Vector2 low=rectangle.InverseTransformPoint(label.transform.TransformPoint(glyph.bottomLeft));
                        Vector2 high=rectangle.InverseTransformPoint(label.transform.TransformPoint(glyph.topRight));
                        Check(rectangle.rect.Contains(low) && rectangle.rect.Contains(high),"Starter caption glyph stays inside button artwork: " + control.name);
                    }
                }
            }
            starterType.GetMethod("ConfirmSelection").Invoke(starter,null);
            Check(confirmations == chosen+1, "Selecting and confirming each starter retains its original action");
            starterType.GetMethod("ReturnToSelection").Invoke(starter,null);
            yield return new WaitForSecondsRealtime(.6f);
        }
        Destroy(starter.gameObject);
    }
    private static Vector3[] MeshPoints(Image image, Component player)
    {
        using(var vertices=new VertexHelper())
        {
            typeof(Image).GetMethod("OnPopulateMesh",BindingFlags.Instance|BindingFlags.NonPublic,null,new[]{typeof(VertexHelper)},null).Invoke(image,new object[]{vertices});
            player.GetType().GetMethod("ModifyMesh",new[]{typeof(VertexHelper)}).Invoke(player,new object[]{vertices});
            var points=new Vector3[4]; UIVertex vertex=default;
            for(int index=0;index<4;index++){vertices.PopulateUIVertex(ref vertex,index);points[index]=image.rectTransform.TransformPoint(vertex.position);}
            Vector4 padding=UnityEngine.Sprites.DataUtility.GetPadding(image.sprite);
            Vector2 size=image.sprite.rect.size;
            Vector3 x=(points[3]-points[0])/(size.x-padding.x-padding.z);
            Vector3 y=(points[1]-points[0])/(size.y-padding.y-padding.w);
            Vector3 origin=points[0]-x*padding.x-y*padding.y;
            Vector3 foot=origin+x*image.sprite.pivot.x+y*image.sprite.pivot.y;
            return new[]{foot,origin,origin+x*size.x,origin+y*size.y};
        }
    }
}
