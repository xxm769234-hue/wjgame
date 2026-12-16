using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public static class ValidateSummonBoss
{
    internal const BindingFlags Members = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    private static readonly List<string> checks = new List<string>();
    private static string output;
    [Serializable] private class Profile { public string outputDirectory; }
    [Serializable] private class Report { public bool passed; public bool liveAccountActions; public string[] checks; public string error; }
    public static void Run()
    {
        output = Path.Combine(Path.GetDirectoryName(JsonUtility.FromJson<Profile>(File.ReadAllText("ProjectSettings/WindowsRelease.json")).outputDirectory), "Checks");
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
        new GameObject("Summon and boss validation").AddComponent<SummonBossValidationRunner>().StartTests();
    }
    internal static void Check(bool valid, string message)
    {
        if (!valid) throw new Exception(message);
        checks.Add(message);
    }
    internal static void Finish(Exception error)
    {
        Directory.CreateDirectory(output);
        File.WriteAllText(Path.Combine(output,"summon-boss-check.json"),JsonUtility.ToJson(new Report
        { passed=error==null, checks=checks.ToArray(),error=error?.ToString() ?? "" },true));
        if(error!=null) Debug.LogException(error); else Debug.Log("[SummonBoss] PASS " + checks.Count);
        EditorApplication.Exit(error==null?0:1);
    }
    internal static Color32[] Capture(Camera camera, string name)
    {
        Canvas.ForceUpdateCanvases(); camera.Render();
        RenderTexture old=RenderTexture.active;RenderTexture.active=camera.targetTexture;
        var picture=new Texture2D(camera.targetTexture.width,camera.targetTexture.height,TextureFormat.RGB24,false);
        picture.ReadPixels(new Rect(0,0,picture.width,picture.height),0,0);picture.Apply();
        if(name!=null)File.WriteAllBytes(Path.Combine(output,name+".png"),picture.EncodeToPNG());
        Color32[] pixels=picture.GetPixels32();
        UnityEngine.Object.Destroy(picture);RenderTexture.active=old;return pixels;
    }
}

public partial class SummonBossValidationRunner:MonoBehaviour
{
    private const BindingFlags Flags=ValidateSummonBoss.Members;
    public void StartTests()=>StartCoroutine(Guard());
    private IEnumerator Guard()
    {
        IEnumerator tests=Verify();
        while(true)
        {
            bool more;object current;
            try { more=tests.MoveNext();current=more?tests.Current:null; }
            catch(Exception error){ValidateSummonBoss.Finish(error);yield break;}
            if(!more)break;
            yield return current;
        }
        ValidateSummonBoss.Finish(null);
    }
    private void Check(bool valid,string message)=>ValidateSummonBoss.Check(valid,message);
    private IEnumerator Verify()
    {
        Type home=Type.GetType("HomePageUI, WeijunGameProject",true);
        VerifyAttributes(home);
        var reject=home.GetMethod("IsRejectedCardDraw",Flags);
        foreach(long http in new long[]{200,400,409,422})
            foreach(int code in new[]{6301,6302,6303,6304})
                Check((bool)reject.Invoke(null,new object[]{http,code}),"Known rejected draw is final for HTTP="+http+" code="+code);
        foreach(long http in new long[]{0,200,408,429,500,502})
            Check(!(bool)reject.Invoke(null,new object[]{http,500}),"Unknown result keeps original intent for HTTP="+http);
        Check(!(bool)reject.Invoke(null,new object[]{500L,6304}),"Contradictory server HTTP failure keeps pending intent.");
        Type data=home.GetNestedType("CardDrawData",BindingFlags.NonPublic);
        var confirm=home.GetMethod("IsConfirmedCardDraw",Flags);
        foreach(string json in new[]{"{}","{\"drawBatchId\":1,\"optionCode\":\"SINGLE\",\"drawCount\":1,\"results\":[]}",
            "{\"drawBatchId\":1,\"optionCode\":\"FIVE\",\"drawCount\":1,\"results\":[{\"drawResultId\":2}]}"})
            Check(!(bool)confirm.Invoke(null,new[]{JsonUtility.FromJson(json,data),(object)"SINGLE"}),"Incomplete or mismatched success cannot finish tutorial or discard intent.");
        object good=JsonUtility.FromJson("{\"drawBatchId\":1,\"optionCode\":\"SINGLE\",\"drawCount\":1,\"results\":[{\"drawResultId\":2}]}",data);
        Check((bool)confirm.Invoke(null,new[]{good,(object)"SINGLE"}),"Confirmed single result permits reveal and guide advancement.");
        string message=(string)home.GetMethod("CardDrawFailureText",Flags).Invoke(null,new object[]{false,"服务器异常"});
        Check(message.Contains("服务器异常")&&message.Contains("同一次"),"Retry text exposes cause and identifies same draw.");
        int? oldPlayer=PlayerPrefs.HasKey("PlayerId")?PlayerPrefs.GetInt("PlayerId"):(int?)null;
        const string pending="weijun.cardDraw.pending.900003";
        string oldIntent=PlayerPrefs.HasKey(pending)?PlayerPrefs.GetString(pending):null;
        var inactive=new GameObject("Offline draw intent");inactive.SetActive(false);
        Component fixture=inactive.AddComponent(home);
        try
        {
            PlayerPrefs.SetInt("PlayerId",900003);
            home.GetField("currentDrawPath",Flags).SetValue(fixture,"/card-draw/draw");
            Check((bool)home.GetMethod("SaveCardDrawIntent",Flags).Invoke(fixture,new object[]{"SINGLE"}),"Initial single draw persists before sending.");
            string saved=PlayerPrefs.GetString(pending);
            string key=(string)home.GetField("pendingCardDrawKey",Flags).GetValue(fixture);
            home.GetField("pendingCardDrawKey",Flags).SetValue(fixture,"");
            home.GetMethod("RestoreCardDrawIntent",Flags).Invoke(fixture,null);
            Check((string)home.GetField("pendingCardDrawKey",Flags).GetValue(fixture)==key&&PlayerPrefs.GetString(pending)==saved,"Restart and retry reuse exact original key and payload.");
            Check((string)home.GetField("pendingCardDrawJson",Flags).GetValue(fixture)=="{\"optionCode\":\"SINGLE\"}","Retry remains the original single tier.");
            home.GetMethod("ClearCardDrawIntent",Flags).Invoke(fixture,new object[]{900003});
            Check(!PlayerPrefs.HasKey(pending),"Confirmed or explicitly rejected draw clears only matching player's intent.");
        }
        finally
        {
            if(oldPlayer.HasValue)PlayerPrefs.SetInt("PlayerId",oldPlayer.Value);else PlayerPrefs.DeleteKey("PlayerId");
            if(oldIntent==null)PlayerPrefs.DeleteKey(pending);else PlayerPrefs.SetString(pending,oldIntent);
            PlayerPrefs.Save();Destroy(inactive);
        }

        var camera=new GameObject("Validation Camera").AddComponent<Camera>();camera.transform.position=new Vector3(0,0,-1000);
        camera.orthographic=true;camera.orthographicSize=400;camera.aspect=1.6f;camera.clearFlags=CameraClearFlags.SolidColor;
        camera.backgroundColor=new Color(.23f,.25f,.29f);camera.targetTexture=new RenderTexture(1280,800,24);
        var canvas=new GameObject("Canvas",typeof(RectTransform),typeof(Canvas),typeof(GraphicRaycaster)).GetComponent<Canvas>();
        canvas.renderMode=RenderMode.WorldSpace;canvas.worldCamera=camera;var root=(RectTransform)canvas.transform;root.sizeDelta=new Vector2(1280,800);
        var image=new GameObject("RoleDetailPortrait",typeof(RectTransform),typeof(Image)).GetComponent<Image>();image.transform.SetParent(root,false);
        image.rectTransform.sizeDelta=new Vector2(720,768);
        Type animation=Type.GetType("RolePortraitAnimation, WeijunGameProject",true);
        var configure=animation.GetMethod("Configure",Flags);
        var portraitType=Type.GetType("RolePortraitSequence, WeijunGameProject",true);
        foreach(string key in new[]{"Npc_1_Female","Npc_1_Male","Npc_2","Npc_3","Npc_4","Npc_5","Npc_6","Npc_7"})
        {
            configure.Invoke(null,new object[]{image,key,null});
            Component player=image.GetComponent(animation);
            float timeout=Time.realtimeSinceStartup+15f;
            while(animation.GetField("sequence",Flags).GetValue(player)==null&&Time.realtimeSinceStartup<timeout)yield return null;
            var clip=animation.GetField("sequence",Flags).GetValue(player) as ScriptableObject;
            Check(clip!=null,"Portrait loads asynchronously: "+key);
            var frames=(Sprite[])portraitType.GetField("frames").GetValue(clip);
            Check(frames.Length==107,"Portrait retains all source frames: "+key);
            Check(Mathf.Abs(frames.Length/(float)portraitType.GetField("duration").GetValue(clip)-24f)<.01f,"Portrait plays at original 24 fps: "+key);
            foreach(Sprite sprite in frames)Check(sprite!=null&&sprite.rect.size==new Vector2(960,1024),"Stable full-resolution portrait frame: "+key);
            foreach(Sprite sprite in frames)Check(sprite.texture.format==TextureFormat.BC7,"Portrait uses BC7 instead of crunchy compression: "+key);
            Sprite first=image.sprite;
            yield return new WaitForSecondsRealtime(.25f);
            Check(image.sprite!=first,"Portrait advances: "+key);
            Check(image.preserveAspect&&!image.raycastTarget,"Portrait preserves shape and allows UI input: "+key);
            ValidateSummonBoss.Capture(camera,"portrait-"+key);
            image.gameObject.SetActive(false);
            Check(animation.GetField("sequence",Flags).GetValue(player)==null,"Hidden portrait releases clip reference: "+key);
            clip=null;frames=null;first=null;
            yield return Resources.UnloadUnusedAssets();
            image.gameObject.SetActive(true);
        }
        image.gameObject.SetActive(false);
        VerifyBossLayout(root,camera);
        VerifyWhaleBeamAndBackstab(root,camera);
        foreach(string key in new[]{"BossStaffMage","BossWhale","BossDragon"})
        {
            BattleAnimationCatalog.Entry entry=BattleAnimationCatalog.Find(key);
            Check(entry!=null&&entry.IsEnemy,"Boss is independently resolved: "+key);
            var body=new GameObject(key,typeof(RectTransform),typeof(Image)).GetComponent<Image>();body.transform.SetParent(root,false);
            foreach(var item in entry.animations)
            {
                BattleAnimationSequence sequence=item.Load();Check(sequence!=null&&sequence.IsValid,"Boss sequence loads: "+item.id);
                foreach(Sprite sprite in sequence.frames)Check(sprite!=null,"Boss frame present: "+item.id);
                foreach(var effect in sequence.effects??Array.Empty<BattleEffectBinding>())
                {
                    Check(effect.effect!=null&&effect.effect.IsValid,"Layered skill effect resolves: "+item.id);
                    foreach(Vector2 anchor in effect.effect.frameAnchors)
                        Check(!float.IsNaN(anchor.x)&&!float.IsNaN(anchor.y)&&anchor.magnitude<20f,"Imported effect anchor is finite and bounded: "+item.id+" anchor="+anchor);
                    foreach(Vector2 tip in effect.effect.beamTips??Array.Empty<Vector2>())
                        Check(!float.IsNaN(tip.x)&&!float.IsNaN(tip.y)&&tip.magnitude<20f,"Imported beam tip is finite and bounded: "+item.id+" tip="+tip);
                }
                Sprite frame=sequence.frames[sequence.frames.Length/2];
                body.sprite=frame;body.preserveAspect=true;body.rectTransform.sizeDelta=frame.rect.size/frame.pixelsPerUnit*125f;
                body.rectTransform.pivot=frame.pivot/frame.rect.size;body.rectTransform.anchoredPosition=new Vector2(0,-250);
                ValidateSummonBoss.Capture(camera,"boss-"+item.id);
            }
            Destroy(body.gameObject);yield return null;
        }
        Check(BattleActorAnimation.FindEnemyEntry("enemy_boss_staff_mage").key=="BossStaffMage","Live staff boss model selects staff animations.");
        Check(BattleActorAnimation.FindEnemyEntry("enemy_boss_whale").key=="BossWhale","Live whale boss model selects whale animations.");
        Check(BattleAnimationCatalog.Find("Whale").key=="BossWhale","Old whale alias no longer selects purple mage.");
        Check(!BattleActorAnimation.FindEnemyEntry("enemy_1").key.StartsWith("Boss"),"Generic enemy slot does not select a boss appearance.");
        Check(BattleAnimationCatalog.Find("purple_mage").key=="Elite04","Purple mage retains existing artwork.");
        Check(BattleAnimationCatalog.Find("BossStaffMage").Resolve(BattleAnimationAction.SkillAttack,"palace_shadow_wave").sequenceId=="BossStaffMage_ShadowWave","Live staff skill maps explicitly.");
        Check(BattleAnimationCatalog.Find("BossWhale").Resolve(BattleAnimationAction.SkillAttack,"rift_whale_song").sequenceId=="BossWhale_AtomicBreath","Live whale skill uses paired breath action and effect.");
        Check(BattleAnimationCatalog.Find("BossWhale").Resolve(BattleAnimationAction.NormalAttack).sequenceId=="BossWhale_StarPressure","Whale normal attack uses paired pressure action and effect.");
        var field=new GameObject("Battlefield",typeof(RectTransform)).GetComponent<RectTransform>();field.SetParent(root,false);field.sizeDelta=root.sizeDelta;
        var friends=new[]{Actor(field,"Swordsman",true,new Vector2(-300,-180)),Actor(field,"Cangqi",true,new Vector2(-300,90))};
        foreach(string key in new[]{"BossStaffMage","BossWhale","BossDragon"})
        {
            Vector2 bossAnchor=(Vector2)typeof(IdleAdventureModeController).GetMethod("BossFormationAnchor",Flags).Invoke(null,null);
            var actor=Actor(field,key,false,field.rect.min+Vector2.Scale(field.rect.size,bossAnchor));
            actor.ActorRoot.anchoredPosition+=Vector2.down*Mathf.Max(0f,actor.BodyHeight-BattleActorAnimation.ReferenceBodyHeight*actor.PresentationScale*2f)*.5f;
            var effects=actor.GetComponent<BattleActionEffects>();
            foreach(var item in BattleAnimationCatalog.Find(key).animations)
            {
                var clip=item.Load();if(clip.effects==null||clip.effects.Length==0)continue;
                var recipients=clip.action==BattleAnimationAction.NormalAttack?new[]{friends[0]}:friends;
                IEnumerator playback=actor.PlayAction(clip,friends[0],new[]{actor},friends,0,null,recipients);
                Check(playback.MoveNext(),"Boss action starts through runtime playback: "+item.id);
                yield return null;
                typeof(BattleActorAnimation).GetMethod("Sample",Flags).Invoke(actor,new object[]{clip.Duration*.65f});
                var instances=(IList)typeof(BattleActionEffects).GetField("instances",Flags).GetValue(effects);
                Check(instances.Count>0,"Actual battle creates target effect: "+item.id);
                VerifyEffectScale(actor,effects,clip,friends,recipients,instances,item.id);
                if(clip.action==BattleAnimationAction.NormalAttack)
                    Check(instances.Count==1,"Normal attack affects only the server-selected target: "+item.id);
                if(item.id=="BossWhale_AtomicBreath")
                {
                    Check(clip.effects[0].beamFromCaster,"Whale breath retains caster beam mode after Unity import.");
                    Image beam=(Image)instances[0].GetType().GetField("image",Flags).GetValue(instances[0]);
                    var corners=new Vector3[4];beam.rectTransform.GetWorldCorners(corners);
                    Vector3 left=(corners[0]+corners[1])*.5f,right=(corners[2]+corners[3])*.5f;
                    Check(right.x>actor.FootPosition.x-actor.BodyHeight&&left.x<0,"Whale breath connects caster side to player formation.");
                    Check(clip.effects[0].effect.beamTips != null && clip.effects[0].effect.beamTips.Length == clip.effects[0].effect.sequence.FrameCount,
                        "Whale beam length uses visible tips rather than transparent canvas bounds.");
                    foreach(float sourceFrame in new[]{12f,24f,36f})
                    {
                        typeof(BattleActorAnimation).GetMethod("Sample",Flags).Invoke(actor,new object[]{clip.Duration*sourceFrame/(clip.FrameCount-1)});
                        ValidateSummonBoss.Capture(camera,"whale-breath-"+sourceFrame);
                    }
                    typeof(BattleActorAnimation).GetMethod("Sample",Flags).Invoke(actor,new object[]{clip.Duration*.65f});
                }
                if(item.id=="BossStaffMage_Normal")
                {
                    Image missile=(Image)instances[0].GetType().GetField("image",Flags).GetValue(instances[0]);
                    Check(clip.effects[0].placement==BattleEffectPlacement.Projectile&&clip.effects[0].width>=7f,"Staff missile travels and has increased size.");
                    var positions=new List<Vector3>();
                    foreach(float sourceFrame in new[]{12f,24f,36f})
                    {
                        effects.Sample(sourceFrame);positions.Add(missile.rectTransform.position);
                        ValidateSummonBoss.Capture(camera,"staff-flight-"+sourceFrame);
                    }
                    Check(Vector3.Distance(positions[0],positions[1])>100f&&Vector3.Distance(positions[1],positions[2])>100f,"Staff missile visibly moves from caster toward target.");
                    typeof(BattleActorAnimation).GetMethod("Sample",Flags).Invoke(actor,new object[]{clip.Duration*.65f});
                }
                foreach(object instance in instances)
                {
                    Image graphic=(Image)instance.GetType().GetField("image",Flags).GetValue(instance);
                    Check(graphic.enabled&&graphic.sprite!=null&&graphic.rectTransform.rect.width>0,"Battle effect is visible: "+item.id);
                    var corners=new Vector3[4];graphic.rectTransform.GetWorldCorners(corners);
                    Check(Mathf.Abs(graphic.transform.position.x)<1280&&Mathf.Abs(graphic.transform.position.y)<800,"Effect center remains inside battlefield vicinity: "+item.id);
                    Check(graphic.rectTransform.rect.width<1280&&graphic.rectTransform.rect.height<800,"Effect size fits battle viewport: "+item.id);
                }
                Color32[] withEffects=ValidateSummonBoss.Capture(camera,"effect-"+item.id);
                foreach(object instance in instances)
                    ((Image)instance.GetType().GetField("image",Flags).GetValue(instance)).enabled=false;
                Color32[] withoutEffects=ValidateSummonBoss.Capture(camera,null);
                int changed=0;
                for(int pixel=0;pixel<withEffects.Length;pixel++)
                    if(Math.Abs(withEffects[pixel].r-withoutEffects[pixel].r)+Math.Abs(withEffects[pixel].g-withoutEffects[pixel].g)+Math.Abs(withEffects[pixel].b-withoutEffects[pixel].b)>24)changed++;
                Check(changed>200,"Rendered effect changes visible pixels: "+item.id+" pixels="+changed);
                Debug.Log("[SummonBoss] Effect "+item.id+" pixels="+changed);
                effects.Clear();
                actor.Rest();
            }
            Destroy(actor.gameObject);yield return null;
        }
    }
    private void VerifyEffectScale(BattleActorAnimation actor,BattleActionEffects effects,BattleAnimationSequence clip,
        BattleActorAnimation[] friends,BattleActorAnimation[] recipients,IList instances,string key)
    {
        float configured=actor.Appearance.battleScale;
        Image graphic=(Image)instances[0].GetType().GetField("image",Flags).GetValue(instances[0]);
        Vector2 doubled=Vector2.Scale(graphic.rectTransform.rect.size,new Vector2(Mathf.Abs(graphic.transform.localScale.x),Mathf.Abs(graphic.transform.localScale.y)));
        try
        {
            actor.Appearance.battleScale=1f;
            effects.Begin(actor,clip,friends[0],new[]{actor},friends,0,recipients);
            typeof(BattleActorAnimation).GetMethod("Sample",Flags).Invoke(actor,new object[]{clip.Duration*.65f});
            var originalInstances=(IList)typeof(BattleActionEffects).GetField("instances",Flags).GetValue(effects);
            Image original=(Image)originalInstances[0].GetType().GetField("image",Flags).GetValue(originalInstances[0]);
            Vector2 originalSize=Vector2.Scale(original.rectTransform.rect.size,new Vector2(Mathf.Abs(original.transform.localScale.x),Mathf.Abs(original.transform.localScale.y)));
            Check(Mathf.Abs(doubled.y/originalSize.y-2f)<.01f,"Effect thickness doubles with boss body: "+key);
            if(!clip.effects[0].beamFromCaster)
                Check(Mathf.Abs(doubled.x/originalSize.x-2f)<.01f,"Effect width doubles with boss body: "+key);
        }
        finally
        {
            actor.Appearance.battleScale=configured;
            effects.Begin(actor,clip,friends[0],new[]{actor},friends,0,recipients);
            typeof(BattleActorAnimation).GetMethod("Sample",Flags).Invoke(actor,new object[]{clip.Duration*.65f});
        }
    }
    private void VerifyBossLayout(RectTransform root,Camera camera)
    {
        var field=new GameObject("Battlefield",typeof(RectTransform)).GetComponent<RectTransform>();field.SetParent(root,false);
        field.anchorMin=Vector2.zero;field.anchorMax=Vector2.one;field.offsetMin=field.offsetMax=Vector2.zero;
        var owner=new GameObject("Offline boss layout");owner.SetActive(false);
        var controller=owner.AddComponent<IdleAdventureModeController>();
        var party=(List<IdleAdventureCombatant>)typeof(IdleAdventureModeController).GetField("enemies",Flags).GetValue(controller);
        typeof(IdleAdventureModeController).GetMethod("BuildPartySlots",Flags).Invoke(controller,new object[]{field,false});
        var views=(IdleAdventureActorView[])typeof(IdleAdventureModeController).GetField("enemyViews",Flags).GetValue(controller);
        var refresh=typeof(IdleAdventureModeController).GetMethod("RefreshPartyViews",Flags);
        var slotAnchor=typeof(IdleAdventureModeController).GetMethod("BattleSlotAnchor",Flags);
        Vector2 minimum=Vector2.one,maximum=Vector2.zero;
        for(int slot=0;slot<6;slot++)
        {
            Vector2 anchor=(Vector2)slotAnchor.Invoke(null,new object[]{false,slot,false,false});
            minimum=Vector2.Min(minimum,anchor);maximum=Vector2.Max(maximum,anchor);
            party.Add(null);
        }
        Vector2 center=(minimum+maximum)*.5f;
        foreach(string key in new[]{"BossStaffMage","BossWhale","BossDragon"})
        {
            var entry=BattleAnimationCatalog.Find(key);
            foreach(var animation in entry.animations)animation.Load();
            Check(entry.IsBoss&&entry.battleScale==2f,"Boss uses exactly twice its previous scale: "+key);
            var unit=owner.AddComponent<IdleAdventureCombatant>();unit.Initialize(key,1000,50,20,10,false,4);unit.SetAppearanceKey(key);
            party[4]=unit;
            refresh.Invoke(controller,new object[]{party,views});
            var actor=views[4].Animation;
            Check(Vector2.Distance(views[4].Root.anchorMin,center)<.0001f,"Boss occupies enemy formation center regardless of slot: "+key);
            var companion=owner.AddComponent<IdleAdventureCombatant>();companion.Initialize("MinorSpider",100,10,5,5,false,0);companion.SetAppearanceKey("MinorSpider");
            party[0]=companion;
            typeof(IdleAdventureModeController).GetField("enemyLayoutKey",Flags).SetValue(controller,null);
            refresh.Invoke(controller,new object[]{party,views});
            Check(Vector2.Distance(views[4].Root.anchorMin,center)<.0001f,"Boss remains centered with accompanying enemies: "+key);
            Check(Vector2.Distance(views[0].Root.anchorMin,(Vector2)slotAnchor.Invoke(null,new object[]{false,0,false,false}))<.0001f,"Companion retains its original formation slot: "+key);
            party[0]=null;refresh.Invoke(controller,new object[]{party,views});
            foreach(Vector2 resolution in new[]{new Vector2(1280,720),new Vector2(1440,1080),new Vector2(1920,1080),new Vector2(2560,1080)})
            {
                root.sizeDelta=resolution;Canvas.ForceUpdateCanvases();actor.Rest();
                typeof(IdleAdventureActorView).GetMethod("ConfigureActorHeader",Flags).Invoke(views[4],null);
                camera.aspect=resolution.x/resolution.y;camera.orthographicSize=resolution.y*.5f;
                ResetRenderTarget(camera,(int)resolution.x,(int)resolution.y);
                float expected=124f*1.1f*Mathf.Min(resolution.x/1920f,resolution.y/1080f)*entry.visualScale*2f;
                Check(Mathf.Abs(actor.BodyHeight-expected)<.01f,"Boss body stays doubled at resolution "+resolution+": "+key);
                var body=(Image)typeof(BattleActorAnimation).GetField("body",Flags).GetValue(actor);
                foreach(var view in views)
                    typeof(IdleAdventureActorView).GetMethod("LateUpdate",Flags).Invoke(view,null);
                ValidateSummonBoss.Capture(camera,"boss-layout-"+key+"-"+(int)resolution.x+"x"+(int)resolution.y);
                Vector3[] corners=VisibleSpriteCorners(body);
                foreach(Vector3 corner in corners)
                    Check(Mathf.Abs(corner.x)<resolution.x*.5f+1f&&Mathf.Abs(corner.y)<resolution.y*.5f+1f,"Enlarged resting boss fits screen "+resolution+": "+key);
            }
            party[4]=null;refresh.Invoke(controller,new object[]{party,views});
        }
        DestroyImmediate(field.gameObject);DestroyImmediate(owner);
        root.sizeDelta=new Vector2(1280,800);camera.orthographicSize=400;camera.aspect=1.6f;
        ResetRenderTarget(camera,1280,800);
    }
    private void ResetRenderTarget(Camera camera,int width,int height)
    {
        RenderTexture previous=camera.targetTexture;camera.targetTexture=null;
        previous.Release();DestroyImmediate(previous);
        camera.targetTexture=new RenderTexture(width,height,24);
    }
    private Vector3[] VisibleSpriteCorners(Image body)
    {
        Sprite sprite=body.sprite;
        var atlas=new Texture2D(2,2,TextureFormat.RGBA32,false);
        atlas.LoadImage(File.ReadAllBytes(AssetDatabase.GetAssetPath(sprite)));
        Color32[] pixels=atlas.GetPixels32();
        Vector2 minimum=sprite.rect.size,maximum=Vector2.zero;
        for(int row=0;row<(int)sprite.rect.height;row++)
            for(int column=0;column<(int)sprite.rect.width;column++)
                if(pixels[((int)sprite.rect.y+row)*atlas.width+(int)sprite.rect.x+column].a>32)
                {
                    minimum=Vector2.Min(minimum,new Vector2(column,row));
                    maximum=Vector2.Max(maximum,new Vector2(column+1,row+1));
                }
        DestroyImmediate(atlas);
        var corners=new[]{minimum,new Vector2(minimum.x,maximum.y),maximum,new Vector2(maximum.x,minimum.y)};
        var result=new Vector3[4];
        for(int index=0;index<corners.Length;index++)
            result[index]=body.rectTransform.TransformPoint(Vector2.Scale(corners[index]-sprite.pivot,body.rectTransform.rect.size/sprite.rect.size));
        return result;
    }
    private void VerifyAttributes(Type home)
    {
        var parse=typeof(IdleAdventureModeController).GetMethod("ParseAttribute",Flags);
        Type entryType=home.GetNestedType("RoleDisplayEntry",BindingFlags.NonPublic);
        Type catalogType=entryType.GetField("catalog",Flags).FieldType;
        var format=home.GetMethod("FormatRoleCombatAttributeForDisplay",Flags);
        var badge=typeof(BattleDamageNumbers).GetMethod("AttributeChar",Flags);
        string[] codes={"PHYSICAL","FIRE","ICE","ROCK","WIND","POISON","STAR","DARK","WATER","WOOD","EARTH","THUNDER","LIGHT"};
        string[] labels={"物理","炎","冰","岩","风","毒","星","暗","水","木","土","雷","光"};
        for(int index=0;index<codes.Length;index++)
        {
            string code=codes[index];
            var parsed=(IdleAdventureDamageAttribute)parse.Invoke(null,new object[]{code});
            Check(parsed.ToString().Equals(code,StringComparison.OrdinalIgnoreCase),"Server attribute retains distinct identity: "+code);
            Check(BattleDamagePlan.NormalizeAttribute(code)==code.ToLowerInvariant(),"Damage badge does not fall back to physical: "+code);
            object entry=System.Runtime.Serialization.FormatterServices.GetUninitializedObject(entryType),catalog=Activator.CreateInstance(catalogType,true);
            catalogType.GetField("combatAttribute",Flags).SetValue(catalog,code);entryType.GetField("catalog",Flags).SetValue(entry,catalog);
            Check((string)format.Invoke(null,new[]{entry})==labels[index],"Role detail recognizes server attribute: "+code);
            Check((string)badge.Invoke(null,new object[]{code.ToLowerInvariant()})==(index==0?"物":labels[index]),"Badge label matches server attribute: "+code);
        }
        var restrained=typeof(BattleDamagePlan).GetMethod("IsRestrained",Flags);
        var formula=new IdleAdventureDamageFormulaResponse{attacker_attribute="FIRE",defender_attribute="ICE",attribute_restraint_multiplier=.2f};
        var target=new IdleAdventureBattleTargetResponse{defender_attribute="ROCK"};
        Check(!(bool)restrained.Invoke(null,new object[]{formula,target,false}),"AOE does not copy primary target restraint onto different defender.");
        target.defender_attribute="";
        Check(!(bool)restrained.Invoke(null,new object[]{formula,target,false}),"Missing secondary defender evidence cannot claim restraint.");
        target.damage_formula=new IdleAdventureDamageFormulaResponse{attribute_restraint_multiplier=.2f};
        Check((bool)restrained.Invoke(null,new object[]{target.damage_formula,target,false}),"Per-target server formula controls restraint.");
        target.damage_formula.attribute_restraint_multiplier=0;
        Check(!(bool)restrained.Invoke(null,new object[]{target.damage_formula,target,true}),"Zero server bonus cannot be replaced by current rules.");
        string sessionJson="{\"actions\":[{\"targets\":[{\"runtime_id\":\"enemy\",\"damage\":24,\"health_after\":0,\"defender_attribute\":\"ICE\",\"damage_formula\":{\"attacker_attribute\":\"FIRE\",\"defender_attribute\":\"ICE\",\"attribute_restraint_multiplier\":0.2}}]}]}";
        var session=JsonUtility.FromJson<IdleAdventureSessionResponse>(sessionJson);
        BackendBattleActionJson.RestoreActionPresence("{\"data\":"+sessionJson+"}",session);
        var restored=session.actions[0].targets[0];
        Check(restored.has_health_after&&restored.health_after==0&&restored.damage_formula!=null
            &&restored.damage_formula.attacker_attribute=="FIRE"&&Mathf.Approximately(restored.damage_formula.attribute_restraint_multiplier,.2f),
            "Presence restoration preserves per-target server formula and explicit zero HP.");
        object ownedEntry=System.Runtime.Serialization.FormatterServices.GetUninitializedObject(entryType);
        object ownedCatalog=Activator.CreateInstance(catalogType,true);
        Type playerType=entryType.GetField("player",Flags).FieldType;
        object player=Activator.CreateInstance(playerType,true);
        catalogType.GetField("combatAttribute",Flags).SetValue(ownedCatalog,"FIRE");
        playerType.GetField("combatAttribute",Flags).SetValue(player,"STAR");
        entryType.GetField("catalog",Flags).SetValue(ownedEntry,ownedCatalog);
        entryType.GetField("player",Flags).SetValue(ownedEntry,player);
        Check((string)format.Invoke(null,new[]{ownedEntry})=="星","Owned character attribute takes precedence over catalog defaults.");
    }
    private BattleActorAnimation Actor(RectTransform field,string key,bool friendly,Vector2 position)
    {
        var root=new GameObject(key,typeof(RectTransform)).GetComponent<RectTransform>();root.SetParent(field,false);root.anchoredPosition=position;
        var body=new GameObject("Body",typeof(RectTransform),typeof(Image)).GetComponent<Image>();body.transform.SetParent(root,false);
        var actor=root.gameObject.AddComponent<BattleActorAnimation>();
        foreach(var animation in BattleAnimationCatalog.Find(key).animations)animation.Load();
        Check(actor.Bind(body,root,key,friendly,()=>false,key),"Battle actor binds "+key);return actor;
    }
}
