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

public static class ValidateSettlementGuidePolish
{
    internal static string Output;
    internal static readonly List<string> Checks = new List<string>();
    [Serializable] private class Profile { public string outputDirectory; }
    [Serializable] private class Report { public bool passed; public bool liveAccountActions; public string[] checks; public string error; }
    public static void Run()
    {
        Output=Path.Combine(Path.GetDirectoryName(JsonUtility.FromJson<Profile>(File.ReadAllText("ProjectSettings/WindowsRelease.json")).outputDirectory),"Checks");
        Directory.CreateDirectory(Output);
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        EditorSettings.enterPlayModeOptionsEnabled=true;
        EditorSettings.enterPlayModeOptions=EnterPlayModeOptions.DisableDomainReload|EnterPlayModeOptions.DisableSceneReload;
        EditorApplication.update+=Await;EditorApplication.isPlaying=true;
    }
    private static void Await()
    {
        if(!Application.isPlaying)return;
        EditorApplication.update-=Await;
        new GameObject("Settlement polish validation").AddComponent<SettlementPolishRunner>().StartTests();
    }
    internal static void Check(bool valid,string text)
    { if(!valid)throw new Exception(text);Checks.Add(text); }
    internal static void Finish(Exception error)
    {
        File.WriteAllText(Path.Combine(Output,"settlement-guide-polish-check.json"),JsonUtility.ToJson(new Report
        {passed=error==null,checks=Checks.ToArray(),error=error?.ToString()??""},true));
        if(error!=null)Debug.LogException(error);else Debug.Log("[SettlementGuidePolish] PASS "+Checks.Count);
        EditorApplication.Exit(error==null?0:1);
    }
}
public sealed class SettlementPolishRunner:MonoBehaviour
{
    private Camera camera;
    private EventSystem events;
    private static void Check(bool value,string text)=>ValidateSettlementGuidePolish.Check(value,text);
    public void StartTests()=>StartCoroutine(Guard());
    private IEnumerator Guard()
    {
        var routine=Verify();
        while(true)
        {
            object current;
            try { if(!routine.MoveNext())break;current=routine.Current; }
            catch(Exception error){ValidateSettlementGuidePolish.Finish(error);yield break;}
            yield return current;
        }
        ValidateSettlementGuidePolish.Finish(null);
    }
    private IEnumerator Verify()
    {
        foreach (Canvas startup in FindObjectsOfType<Canvas>()) startup.gameObject.SetActive(false);
        camera=new GameObject("Validation camera",typeof(Camera)).GetComponent<Camera>();
        camera.transform.position=new Vector3(0,0,-1000);camera.orthographic=true;camera.farClipPlane=2000;
        camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.35f,.32f,.26f);
        events=EventSystem.current??new GameObject("Validation events",typeof(EventSystem)).GetComponent<EventSystem>();
        foreach(Vector2 size in new[]{new Vector2(960,540),new Vector2(1280,720),new Vector2(1440,1080),new Vector2(2560,1080)})
        foreach(int count in new[]{0,1,3,12})
        {
            var rows=new List<RewardDetailSheet.Row>();
            if(count==0)rows.Add(new RewardDetailSheet.Row("本次未获得奖励"));
            for(int i=0;i<count;i++)rows.Add(new RewardDetailSheet.Row("冒险奖励 "+(i+1),"已到账 · 金币 100",EquipmentAssetIcons.Default));
            var sheet=RewardDetailSheet.Show("本次冒险 · 已获得奖励",rows,owner:"adventure-granted");
            yield return null;
            Setup(sheet,size);
            Canvas.ForceUpdateCanvases();
            var paper=(RectTransform)sheet.transform.Find("Paper");
            var scroll=sheet.GetComponentInChildren<ScrollRect>();
            Check(paper.rect.width<=780.1f&&paper.rect.height<=610.1f,"Settlement uses bounded compact size "+count+size);
            Check(count>1||paper.rect.height<=374.1f,"Empty/single reward no longer reserves a large empty paper "+count+size);
            Check(paper.rect.height<size.y-47,"Panel has screen breathing room "+size);
            Check(scroll.viewport.rect.height>=90,"Content stays readable without shrinking fonts "+count+size);
            var title=sheet.transform.Find("Paper/Title").GetComponent<TMP_Text>();title.ForceMeshUpdate();
            Check(!title.isTextTruncated,"Title fits compact sheet "+size);
            Button button=sheet.GetComponentInChildren<Button>();
            Check(button.GetComponent<RectTransform>().rect.height>=58,"Close button retains usable height");
            Check(sheet.transform.Find("Shade").GetComponent<Image>().raycastTarget,"Settlement still blocks background input");
            if(count==12)
            {
                Check(scroll.content.rect.height>scroll.viewport.rect.height,"Many rewards use scrolling");
                scroll.verticalNormalizedPosition=0;Canvas.ForceUpdateCanvases();
                var last=(RectTransform)scroll.content.GetChild(scroll.content.childCount-1);
                Vector3 center=scroll.viewport.InverseTransformPoint(last.TransformPoint(last.rect.center));
                Check(center.y>=scroll.viewport.rect.yMin&&center.y<=scroll.viewport.rect.yMax,"Last reward is reachable at scroll end");
            }
            if(count<=1)Check(scroll.content.rect.height<=scroll.viewport.rect.height+2,"Empty/single rewards do not show needless scrolling");
            if(size.x==1280)Capture("settlement-"+count,size);
            var hits=new List<RaycastResult>();
            Vector2 point=camera.WorldToScreenPoint(button.transform.TransformPoint(((RectTransform)button.transform).rect.center));
            events.RaycastAll(new PointerEventData(events){position=point},hits);
            Check(hits.Count>0&&hits[0].gameObject.GetComponentInParent<Button>()==button,"Actual raycast reaches confirmation "+count+size
                +" hit="+(hits.Count>0?hits[0].gameObject.name:"none")+" position="+point);
            ExecuteEvents.Execute(button.gameObject,new PointerEventData(events){position=point,button=PointerEventData.InputButton.Left},ExecuteEvents.pointerClickHandler);
            Check(!sheet.gameObject.activeSelf&&!RewardDetailSheet.HasOpenSheet,"Confirm closes settlement once");
            yield return null;
        }
        var sample=RewardDetailSheet.Show("提示红点预览",new RewardDetailSheet.Row[0],owner:"adventure-granted");
        yield return null;Setup(sample,new Vector2(1280,720));
        Type style=Type.GetType("NotificationBadgeStyle, WeijunGameProject",true);
        var paperRoot=sample.transform.Find("Paper");
        foreach(float size in new[]{36f,20f})
        {
            var icon=new GameObject("Badge "+size,typeof(RectTransform),typeof(Image)).GetComponent<Image>();
            icon.transform.SetParent(paperRoot,false);icon.rectTransform.anchoredPosition=new Vector2(size==36?-80:80,0);
            for(int repeat=0;repeat<6;repeat++)style.GetMethod("Apply").Invoke(null,new object[]{icon,size,true});
            Check(icon.rectTransform.sizeDelta==new Vector2(size,size),"Repeated refresh does not grow badge cumulatively "+size);
            Check(icon.color==Color.white&&icon.sprite!=null&&icon.preserveAspect&&!icon.raycastTarget,"Bright badge is proportional and noninteractive "+size);
            Check(icon.sprite.name=="Notification bright red","Uses new saturated marker instead of dull baked art");
        }
        Canvas.ForceUpdateCanvases();Capture("notification-badges",new Vector2(1280,720));sample.Close();
    }
    private void Setup(RewardDetailSheet sheet,Vector2 size)
    {
        var canvas=sheet.GetComponent<Canvas>();sheet.GetComponent<CanvasScaler>().enabled=false;
        canvas.renderMode=RenderMode.WorldSpace;canvas.worldCamera=camera;
        var rect=(RectTransform)canvas.transform;rect.localScale=Vector3.one;rect.position=Vector3.zero;rect.sizeDelta=size;
        camera.orthographicSize=size.y*.5f;camera.aspect=size.x/size.y;
        if(camera.targetTexture!=null)
        {
            var old=camera.targetTexture;camera.targetTexture=null;old.Release();DestroyImmediate(old);
        }
        camera.targetTexture=new RenderTexture((int)size.x,(int)size.y,24);
        sheet.SendMessage("Resize");Canvas.ForceUpdateCanvases();
        camera.Render();
    }
    private void Capture(string name,Vector2 size)
    {
        var rt=camera.targetTexture;camera.Render();
        var previous=RenderTexture.active;RenderTexture.active=rt;
        var picture=new Texture2D((int)size.x,(int)size.y,TextureFormat.RGB24,false);
        picture.ReadPixels(new Rect(Vector2.zero,size),0,0);picture.Apply();
        File.WriteAllBytes(Path.Combine(ValidateSettlementGuidePolish.Output,name+".png"),picture.EncodeToPNG());
        RenderTexture.active=previous;DestroyImmediate(picture);
    }
}
