using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

public static class ValidateProtagonistAnimations
{
    internal static string Output;
    internal static readonly List<string> Checks = new List<string>();
    [Serializable] private class Profile { public string outputDirectory; }
    [Serializable] private class Report { public bool passed; public bool liveAccountActions; public string[] checks; public string error; }
    public static void Run()
    {
        Output = Path.Combine(Path.GetDirectoryName(JsonUtility.FromJson<Profile>(File.ReadAllText("ProjectSettings/WindowsRelease.json")).outputDirectory), "Checks");
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        EditorSettings.enterPlayModeOptionsEnabled = true;
        EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload | EnterPlayModeOptions.DisableSceneReload;
        EditorApplication.update += Await;
        EditorApplication.isPlaying = true;
    }
    private static void Await() { if (!Application.isPlaying) return; EditorApplication.update -= Await; new GameObject("Protagonist validation").AddComponent<ProtagonistAnimationRunner>().StartTests(); }
    internal static void Check(bool value,string message) { if(!value) throw new Exception(message); Checks.Add(message); }
    internal static void Finish(Exception error)
    {
        Time.captureDeltaTime=0;
        File.WriteAllText(Path.Combine(Output,"protagonist-animation-check.json"),JsonUtility.ToJson(new Report { passed=error==null,checks=Checks.ToArray(),error=error?.ToString()??"" },true));
        if(error!=null) Debug.LogException(error); else Debug.Log("[Protagonists] PASS "+Checks.Count);
        EditorApplication.Exit(error==null?0:1);
    }
}
public sealed class ProtagonistAnimationRunner : MonoBehaviour
{
    private Camera camera;
    private RectTransform field;
    private static void Check(bool value,string text)=>ValidateProtagonistAnimations.Check(value,text);
    public void StartTests()=>StartCoroutine(Drive());
    private IEnumerator Drive()
    {
        IEnumerator routine=Tests();
        while(true) { object value; try { if(!routine.MoveNext()) break; value=routine.Current; } catch(Exception e) { ValidateProtagonistAnimations.Finish(e); yield break; } yield return value; }
        BattlePlaybackClock.Release(this); ValidateProtagonistAnimations.Finish(null);
    }
    private IEnumerator Tests()
    {
        Time.captureDeltaTime=1f/60f;
        camera=new GameObject("Camera").AddComponent<Camera>();camera.orthographic=true;camera.orthographicSize=540;camera.aspect=16f/9;camera.transform.position=new Vector3(0,0,-1000);camera.backgroundColor=new Color(.2f,.22f,.25f);camera.clearFlags=CameraClearFlags.SolidColor;
        camera.targetTexture=new RenderTexture(1280,720,24);
        field=Rect("Canvas",null);field.sizeDelta=new Vector2(1920,1080);
        var canvas=field.gameObject.AddComponent<Canvas>();canvas.renderMode=RenderMode.WorldSpace;canvas.worldCamera=camera;
        var bg=Rect("Background",field).gameObject.AddComponent<Image>(); bg.rectTransform.sizeDelta=new Vector2(1920,1080);bg.sprite=Resources.Load<BattleAnimationSequence>("BattleAnimations/Environment/BattleBackground").frames[0];
        var enemy=Actor("Elite04",false,280);
        foreach(string key in new[]{"Npc_8","Npc_1"})
        {
            var actor=Actor(key,true,-280);var entry=actor.Appearance;
            Check(entry.referenceBodyHeight==3 && Mathf.Approximately(actor.BodyHeight,BattleActorAnimation.ReferenceBodyHeight*1.21f),key+" matches standard friendly body size");
            string prefix=key=="Npc_8"?"Moyuan":"Xiazhi";
            string[] skillKeys=key=="Npc_8"?new[]{"moyuan_power_strike","moyuan_heavy_strike"}:new[]{"power_strike_3001","xiazhi_heavy_strike"};
            var idleImage = Rect("Formation preview", field).gameObject.AddComponent<Image>();
            Check(CharacterIdleImage.TryApply(idleImage, key), "Formation uses a complete full-body sequence: " + key);
            var idlePlayer = idleImage.GetComponent<CharacterIdleImage>();
            var idle = entry.Resolve(BattleAnimationAction.Idle);
            Check(idlePlayer != null && idlePlayer.Sequence.FrameCount == 107 && idlePlayer.Sequence.FrameAt(0) == idle.frames[0], "Formation references the later supplied battle idle, not a head icon: " + key);
            Check(AssetDatabase.GetAssetPath(idleImage.sprite).Contains(prefix + "20261209"), "Formation source matches supplied new character: " + key);
            Destroy(idleImage.gameObject);
            var normal = entry.Resolve(BattleAnimationAction.NormalAttack);
            Check(normal.sourceFolder.Contains("普攻动作层") && normal.effects[0].placement == BattleEffectPlacement.Projectile, "Horizontal projectile is exclusively the labeled normal attack: " + key);
            foreach (var skill in skillKeys)
                Check(entry.Resolve(BattleAnimationAction.SkillAttack, skill).sourceFolder.Contains("技能"), "Skills never reuse the labeled normal-attack layer: " + skill);
            if (key == "Npc_8")
            {
                var first = entry.Resolve(BattleAnimationAction.SkillAttack, "moyuan_power_strike");
                var second = entry.Resolve(BattleAnimationAction.SkillAttack, "moyuan_heavy_strike");
                Check(first.sourceFolder.Contains("男主(1).zip") && first.sourceFolder.Contains("技能1动作层") && first.FrameCount == 120, "Moyuan skill 1 preserves all 120 newly supplied actor frames");
                Check(second.sourceFolder.Contains("技能2动作层") && first.frames[0] != second.frames[0] && first.effects[0].effect != second.effects[0].effect, "Moyuan skill 1 and skill 2 use independent authored actor/effect layers");
                var effect = first.effects[0];
                Check(effect.effect.sequence.FrameCount == 120 && effect.effect.sequence.sourceFolder.Contains("技能1特效层"), "Moyuan skill 1 preserves all 120 matching effect frames");
                Check(effect.placement == BattleEffectPlacement.Projectile && effect.startFrame == 38 && effect.launchFrame == 48 && effect.contactFrame == 72 && effect.endFrame == 120 && first.impactFrames.SequenceEqual(new[] { 72 }), "Moyuan skill 1 cast, flight, contact and tail share the authored timeline");
                Check(first.frames.Concat(effect.effect.sequence.frames).All(f => f.texture.format == TextureFormat.BC7 && f.texture.width <= 2048 && f.texture.height <= 2048), "New Moyuan atlas pages use full-resolution BC7");
                Check(Mathf.Abs(first.frames[0].rect.height / first.frames[0].pixelsPerUnit - 3f) < .05f, "Moyuan skill 1 retains the standard three-unit body height");
            }
            var sharedMagic = Resources.Load<BattleAnimationSequence>("BattleAnimations/Characters/Cangqi/Cangqi_NormalAttack_01/Cangqi_NormalAttack_01");
            foreach(string skill in skillKeys) Check(entry.Resolve(BattleAnimationAction.SkillAttack,skill).sequenceId.StartsWith(prefix),"Exact server skill mapping: "+skill);
            foreach(var clip in entry.animations)
            {
                var sequence=clip.Load();Check(sequence!=null&&sequence.frames.All(f=>f!=null)&&sequence.frameRate==24,"Complete 24fps source sequence: "+clip.id);
                Check(sequence.environmentMusic==null,"No source video music attached: "+clip.id);
                foreach(var effect in sequence.effects??Array.Empty<BattleEffectBinding>()) Check(effect.effect.IsValid&&effect.effect.frameAnchors.Length==effect.effect.sequence.FrameCount,"All effect anchors: "+clip.id);
                if(sequence.action!=BattleAnimationAction.NormalAttack&&sequence.action!=BattleAnimationAction.SkillAttack) continue;
                Check(sequence.HasAudio&&sequence.audioCuesIncludeImpacts,"Shared magic audio suppresses duplicate generic impacts: "+clip.id);
                Check(sequence.audioCues.All(c=>c.preservePitch&&c.clip!=null),"Original pitch for action cues: "+clip.id);
                Check(sequence.audioCues.All(c => c.clip == sharedMagic.audioCues[0].clip && Mathf.Approximately(c.volume, sharedMagic.audioCues[0].volume)) && Mathf.Approximately(sequence.audioMasterGain, sharedMagic.audioMasterGain), "Exact Cangqi magic projectile clip and gain: " + clip.id);
                float expectedWidth = clip.id.EndsWith("NormalAttack") ? (key == "Npc_8" ? 2.7f : 2.5f) : key == "Npc_8" ? (clip.id.EndsWith("PowerStrike") ? 6.4f : 9.2f) : clip.id.EndsWith("PowerStrike") ? 5.4f : 6.4f;
                Check(Mathf.Approximately(sequence.effects[0].width, expectedWidth), "Effect enlarged without changing actor size: " + clip.id);
                int contacts=0;bool finished=false;
                StartCoroutine(Play(actor,enemy,sequence,()=>{contacts++;},()=>finished=true));
                int ticks=0;int shot=0;
                var binding=sequence.effects[0];
                Check(binding.targetBodyOffset==Vector2.zero,"Effect uses the existing defense contact without extra body height: "+clip.id);
                float[] shotFractions = { (binding.startFrame+binding.contactFrame)*.5f/sequence.FrameCount, (binding.contactFrame+.5f)/sequence.FrameCount, (binding.contactFrame+binding.endFrame)*.5f/sequence.FrameCount };
                if (clip.id == "Moyuan_PowerStrike") shotFractions[2] = 78f / sequence.FrameCount;
                while(!finished)
                {
                    yield return null;
                    if(++ticks>360) throw new Exception("Action failed to complete: "+clip.id);
                    float fraction=actor.CurrentSourceFrame/sequence.FrameCount;
                    if(shot<3 && fraction>shotFractions[shot]) Capture(clip.id+"-"+(shot++));
                }
                Check(actor.GetComponent<BattleAnimationAudio>().StartedCount > 0,"Shared magic audio actually starts: "+clip.id);
                Check(contacts==sequence.impactFrames.Length,"Unique impact count: "+clip.id);
                Check(shot==3,"Actual attack rendered at windup/travel/contact: "+clip.id);
                yield return new WaitForSecondsRealtime(.2f);
            }
            Destroy(actor.gameObject);yield return null;
        }
    }
    private IEnumerator Play(BattleActorAnimation actor,BattleActorAnimation target,BattleAnimationSequence sequence,Action hit,Action done)
    { yield return actor.PlayAction(sequence,target,new[]{actor},new[]{target},0,_=>hit(),new[]{target});done(); }
    private BattleActorAnimation Actor(string key,bool friendly,float x)
    { var root=Rect(key,field);root.anchoredPosition=new Vector2(x,-120);var body=Rect("Body",root).gameObject.AddComponent<Image>();var actor=root.gameObject.AddComponent<BattleActorAnimation>();Check(actor.Bind(body,root,key,friendly,()=>false,key),"Actor binds "+key);return actor; }
    private static RectTransform Rect(string name,Transform parent) { var rect=new GameObject(name,typeof(RectTransform)).GetComponent<RectTransform>();rect.SetParent(parent,false);return rect; }
    private void Capture(string name)
    { Canvas.ForceUpdateCanvases();camera.Render();var previous=RenderTexture.active;RenderTexture.active=camera.targetTexture;var image=new Texture2D(1280,720,TextureFormat.RGB24,false);image.ReadPixels(new Rect(0,0,1280,720),0,0);image.Apply();File.WriteAllBytes(Path.Combine(ValidateProtagonistAnimations.Output,name+".png"),image.EncodeToPNG());Destroy(image);RenderTexture.active=previous; }
}
