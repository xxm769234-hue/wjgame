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
using UnityEngine.UI;

public static class ValidateRewardContracts
{
    internal static string Output;
    internal static readonly List<string> Checks=new List<string>();
    [Serializable] private class Profile {public string outputDirectory;}
    [Serializable] private class Report {public bool passed; public bool liveAccountActions; public string[] checks;public string error;}
    public static void Run()
    {
        Output=Path.Combine(Path.GetDirectoryName(JsonUtility.FromJson<Profile>(File.ReadAllText("ProjectSettings/WindowsRelease.json")).outputDirectory),"Checks");
        var scene=EditorSceneManager.OpenScene("Assets/_Project/Scenes/HomeScene.unity");
        foreach(var root in scene.GetRootGameObjects()) root.SetActive(false);
        EditorSettings.enterPlayModeOptionsEnabled=true;
        EditorSettings.enterPlayModeOptions=EnterPlayModeOptions.DisableDomainReload|EnterPlayModeOptions.DisableSceneReload;
        EditorApplication.update+=Await;EditorApplication.isPlaying=true;
    }
    private static void Await()
    {if(!Application.isPlaying)return;EditorApplication.update-=Await;new GameObject("Reward checks").AddComponent<RewardContractsRunner>().StartTests();}
    internal static void Check(bool value,string message) {if(!value)throw new Exception(message);Checks.Add(message);}
    internal static void Finish(Exception error)
    {
        File.WriteAllText(Path.Combine(Output,"reward-contract-check.json"),JsonUtility.ToJson(new Report{passed=error==null,checks=Checks.ToArray(),error=error?.ToString()??""},true));
        if(error!=null)Debug.LogException(error);else Debug.Log("[RewardContracts] PASS "+Checks.Count);
        EditorApplication.Exit(error==null?0:1);
    }
}
public sealed class RewardContractsRunner:MonoBehaviour
{
    private const BindingFlags Flags=BindingFlags.Instance|BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
    private static void Check(bool value,string message)=>ValidateRewardContracts.Check(value,message);
    public void StartTests()=>StartCoroutine(Guard());
    private IEnumerator Guard()
    {
        var routine=Verify();while(true){object current;try{if(!routine.MoveNext())break;current=routine.Current;}catch(Exception error){ValidateRewardContracts.Finish(error);yield break;}yield return current;}
        ValidateRewardContracts.Finish(null);
    }
    private IEnumerator Verify()
    {
        var icons=GameContent.Load<EquipmentAssetIcons>("UI/EquipmentAssetIcons");
        Check(icons!=null&&icons.bindings.Length==30,"Exactly 30 equipment bindings loaded");
        foreach(var binding in icons.bindings) Check(binding.sprite!=null&&EquipmentAssetIcons.Find(binding.key)==binding.sprite,"Explicit icon: "+binding.key);
        Check(EquipmentAssetIcons.Default!=null&&EquipmentAssetIcons.Find("missing-key")==null,"Missing assets have an explicit default");
        var stage=new IdleAdventureStageRewardResponse {stage=70,first_clear_completed=true,rewards=new[]{
            new IdleAdventureRewardItemResponse{item_id=1,item_key="gold",display_name="金币",quantity=300,grant_scope="FIRST_CLEAR"},
            new IdleAdventureRewardItemResponse{item_id=2,item_key="bread",display_name="面包",quantity=8,grant_scope="EVERY_CLEAR"}},
            random_pools=new[]{new IdleAdventureRandomPoolResponse {pool_key="gear",pool_name="曜炎首通奖励",grant_scope="FIRST_CLEAR",draw_count=2,rewards=new[]{
                new IdleAdventureRewardItemResponse{reward_type="EQUIPMENT",asset_id=300021,reward_key="gear",reward_name="曜炎剑",reward_icon="equipment/yaoyan_weapon",quantity=6,probability_units=100000000,probability_percent=100m}}},
                new IdleAdventureRandomPoolResponse {pool_key="random",pool_name="每次通关随机奖励",grant_scope="EVERY_CLEAR",draw_count=1,rewards=new[]{
                new IdleAdventureRewardItemResponse{reward_type="NPC",asset_id=400004,reward_key="moyuan",reward_name="墨渊",quantity=1,probability_units=2400000,probability_percent=2.4m},
                new IdleAdventureRewardItemResponse{reward_type="ITEM",asset_id=1,reward_key="gold",reward_name="金币",quantity=40,probability_units=97600000,probability_percent=97.6m}}}}};
        var rows=AdventureRewardPresentation.Preview(stage);
        Check(rows.Any(row=>row.title=="首通奖励 · 已完成")&&rows.Any(row=>row.title=="每次通关奖励"),"First/every clear split and first-clear status retained");
        Check(rows.Any(row=>row.detail!=null&&row.detail.Contains("2.40%"))&&!rows.Any(row=>row.detail!=null&&row.detail.Contains("240%")),"Percent values are not multiplied twice");
        Check(rows.Any(row=>row.title=="曜炎剑 ×12" && row.detail=="必得（合计）"),"Guaranteed pool shows total quantity without a probability label");
        var previewItems=AdventureRewardPresentation.Items(stage);
        Check(previewItems.Count==5&&previewItems.Find(item=>item.reward.reward_key=="gear").Quantity=="12","Preview keeps all fixed and random candidates and totals guaranteed draws");
        Check(previewItems.Find(item=>item.reward.reward_key=="moyuan").Probability=="2.40%"&&previewItems.Find(item=>item.reward.reward_key=="moyuan").Quantity=="1","Preview random quantities remain per draw with two-decimal probability");
        var probabilityItem = new AdventureRewardPresentation.PreviewItem { random = true, reward = new IdleAdventureRewardItemResponse { probability_units = 1 } };
        Check(probabilityItem.Probability == "0.00%" && probabilityItem.HasChance && probabilityItem.reward.probability_units == 1, "Display rounding does not change raw eligibility or probability");
        probabilityItem.reward.probability_units = 99999999;
        Check(probabilityItem.ProbabilityBadge == "100.00%" && probabilityItem.HasChance, "Rounded near-certain probability does not become a guaranteed reward");
        probabilityItem.reward.probability_units = 67599999;
        Check(probabilityItem.ProbabilityBadge == "67.60%", "Probability is rounded to exactly two decimal places");
        probabilityItem.reward.probability_units = 100000000;
        Check(!probabilityItem.HasChance && probabilityItem.ProbabilityBadge == "", "Guaranteed random-pool reward has no probability badge");
        Check(rows.Any(row=>row.detail=="单次概率：2.40% · 抽取 1 次"),"Random chance and draw count are explicit");
        Check(!rows.Any(row=>(row.title+row.detail).Contains("已领取")),"First clear completion does not imply rewards were claimed");
        var decimalStage=JsonUtility.FromJson<StageEnvelope>("{\"data\":[{\"stage\":1,\"random_pools\":[{\"rewards\":[{\"probability_units\":1,\"probability_percent\":0.000001}]}]}]}");
        BackendBattleActionJson.RestoreRewardProbabilities("{\"data\":[{\"random_pools\":[{\"rewards\":[{\"probability_percent\":0.000001}]}]}]}",decimalStage.data);
        Check(decimalStage.data[0].random_pools[0].rewards[0].probability_percent==.000001m,"One-in-one-hundred-million probability preserves decimal precision");
        var grants=new[]{new IdleAdventureRewardItemResponse{reward_type="ITEM",asset_id=200012,reward_name="墨渊碎片",reward_key="npc_fragment_moyuan",quantity=20,fallback_applied=true},
            new IdleAdventureRewardItemResponse{reward_type="ITEM",asset_id=200012,reward_name="墨渊碎片",reward_key="npc_fragment_moyuan",quantity=20},
            new IdleAdventureRewardItemResponse{reward_type="EQUIPMENT",asset_id=200012,reward_name="同 ID 装备",quantity=1}};
        var granted=AdventureRewardPresentation.Granted(grants);
        Check(granted.Count==2&&granted[0].title=="墨渊碎片 ×40"&&granted[0].detail=="含重复奖励补偿 ×20","Granted rows aggregate by asset type and ID, preserving duplicate compensation");
        string historyKey="adventure.shownDrops.999997.offline-check";string old=PlayerPrefs.HasKey(historyKey)?PlayerPrefs.GetString(historyKey):null;
        try
        {
            PlayerPrefs.DeleteKey(historyKey);
            var drops=new[]{new IdleAdventureRewardItemResponse{drop_result_id=91,quantity=1},new IdleAdventureRewardItemResponse{drop_result_id=91,quantity=1}};
            Check(AdventureDropHistory.TakeNew(999997,"offline-check",drops).Count==1,"Duplicate random drop IDs play once");
            Check(AdventureDropHistory.TakeNew(999997,"offline-check",drops).Count==0,"Restored session does not replay persisted drops");
        }
        finally{if(old==null)PlayerPrefs.DeleteKey(historyKey);else PlayerPrefs.SetString(historyKey,old);PlayerPrefs.Save();}
        Type homeType=Type.GetType("HomePageUI, WeijunGameProject",true);
        object task=JsonUtility.FromJson("{\"status\":\"CLAIMED\",\"fixedRewards\":[{\"assetName\":\"错误旧角色\",\"quantity\":1}],\"rewardGrants\":[{\"grantedType\":\"ITEM\",\"grantedAssetName\":\"夏织碎片\",\"grantedQuantity\":8,\"duplicateNpcConverted\":true}]}",homeType.GetNestedType("ServerTaskResponse",Flags));
        string summary=(string)homeType.GetMethod("BuildServerTaskRewardSummary",Flags).Invoke(null,new[]{task});
        Check(summary.Contains("夏织碎片 x8")&&!summary.Contains("错误旧角色"),"Claimed task uses historical actual grant, including custom fragment quantity");
        task.GetType().GetField("rewardGrants").SetValue(task,null);
        Check(((string)homeType.GetMethod("BuildServerTaskRewardSummary",Flags).Invoke(null,new[]{task})).Contains("暂无领取明细"),"Old claimed task does not infer a reward");
        stage.random_pools[0].draw_count = 1;
        rows = AdventureRewardPresentation.Preview(stage);
        foreach(Vector2 size in new[]{new Vector2(960,540),new Vector2(1280,720),new Vector2(1440,1080),new Vector2(2560,1080)})
        {
            var sheet=RewardDetailSheet.Show("第70关 · 奖励详情",rows,owner:"offline-validation");
            yield return null;
            Capture(sheet,size,"stage-rewards");
            sheet.GetComponentInChildren<ScrollRect>().verticalNormalizedPosition=0;
            Capture(sheet,size,"stage-rewards-bottom");
            sheet.Close();yield return null;
            int clicked=0;
            sheet=RewardDetailSheet.Show("新的建筑已开放",new[]{new RewardDetailSheet.Row("矿场现已开放，可以在经营地图查看建造条件。")},"知道了",()=>clicked++,"去看看",()=>clicked++,true,"offline-validation");
            yield return null;Capture(sheet,size,"building-reminder");
            Check(!sheet.transform.Find("Shade").GetComponent<Image>().raycastTarget,"Reminder allows background input at "+size);
            var buttons=sheet.GetComponentsInChildren<Button>();sheet.SetBusy(true,"确认中…");Check(buttons.All(button=>!button.interactable),"Pending acknowledgement disables both actions");
            sheet.SetBusy(false,"");buttons[0].onClick.Invoke();Check(clicked==1,"Reminder action is explicitly selected by player");sheet.Close();yield return null;
        }
    }
    [Serializable] private sealed class StageEnvelope {public IdleAdventureStageRewardResponse[] data;}
    private static void Capture(RewardDetailSheet sheet,Vector2 size,string name)
    {
        var canvas=sheet.GetComponent<Canvas>();canvas.renderMode=RenderMode.WorldSpace;
        var scaler=sheet.GetComponent<CanvasScaler>();scaler.enabled=false;
        var viewport=(RectTransform)canvas.transform;viewport.localPosition=Vector3.zero;viewport.localScale=Vector3.one;viewport.localRotation=Quaternion.identity;
        viewport.sizeDelta=new Vector2(1920,size.y/size.x*1920);
        sheet.SendMessage("Resize");Canvas.ForceUpdateCanvases();
        var paper=sheet.transform.Find("Paper").GetComponent<RectTransform>();
        Check(paper.rect.width<viewport.rect.width&&paper.rect.height<viewport.rect.height,"Paper remains inside viewport "+name+size);
        foreach(var label in sheet.GetComponentsInChildren<TMP_Text>())
        {
            label.ForceMeshUpdate();
            Check(!label.isTextOverflowing,"Reward copy fits its row: "+label.name+" "+size);
        }
        Check(paper.GetComponent<Image>().sprite!=null&&sheet.GetComponentsInChildren<Button>().All(button=>button.image.sprite!=null),"Existing paper and button assets used "+name+size);
        var camera=new GameObject("Reward test camera",typeof(Camera)).GetComponent<Camera>();camera.transform.position=new Vector3(0,0,-1000);camera.orthographic=true;camera.farClipPlane=2000;
        camera.orthographicSize=viewport.rect.height/2;camera.aspect=size.x/size.y;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.23f,.22f,.2f);canvas.worldCamera=camera;
        camera.targetTexture=new RenderTexture((int)size.x,(int)size.y,24);camera.Render();var previous=RenderTexture.active;RenderTexture.active=camera.targetTexture;
        var image=new Texture2D((int)size.x,(int)size.y,TextureFormat.RGB24,false);image.ReadPixels(new Rect(0,0,size.x,size.y),0,0);image.Apply();
        File.WriteAllBytes(Path.Combine(ValidateRewardContracts.Output,name+"-"+(int)size.x+"x"+(int)size.y+".png"),image.EncodeToPNG());
        RenderTexture.active=previous;DestroyImmediate(image);camera.targetTexture.Release();DestroyImmediate(camera.targetTexture);DestroyImmediate(camera.gameObject);
    }
}
