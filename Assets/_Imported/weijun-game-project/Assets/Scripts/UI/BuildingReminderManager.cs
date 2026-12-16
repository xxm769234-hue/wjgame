using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.SceneManagement;

public sealed class BuildingReminderManager : MonoBehaviour
{
    [Serializable] public sealed class Envelope { public int code; public Reminder[] data; }
    [Serializable] public sealed class AckEnvelope { public int code; public Reminder data; }
    [Serializable] public sealed class Reminder
    {
        public string guideCode; public int contractVersion; public long minimumClientVersionCode;
        public long guideVersion; public long instanceId; public long stateVersion; public string status; public Step currentStep;
    }
    [Serializable] public sealed class Step
    {
        public string stepCode; public string title; public string content; public string completionType;
        public string inputMode; public string presentationType; public Parameters presentationParams;
    }
    [Serializable] public sealed class Parameters { public int triggerPlayerLevel; public long buildingConfigId; }
    [Serializable] public sealed class Intent
    {
        public long instanceId; public string guideCode; public long expectedGuideVersion; public long expectedStateVersion;
        public string key; public bool navigate; public long buildingConfigId;
    }
    [Serializable] private sealed class AckBody { public long expectedGuideVersion; public long expectedStateVersion; }
    private readonly List<Reminder> queue = new List<Reminder>();
    private int player; private string token; private int level; private int revision;
    private bool reading; private bool sending; private bool refresh = true;
    private float nextRead; private float nextTick;
    private RewardDetailSheet sheet; private Reminder shown; private Intent intent;
    private string StorageKey => "building-reminder.intent."+player;
    private bool Current(int owner,string credential,int version) => player == owner && token == credential && revision == version
        && GameSession.IsAuthenticated && GameSession.PlayerId == owner && GameSession.Token == credential;
    private void Update()
    {
        if(Time.unscaledTime < nextTick) return; nextTick = Time.unscaledTime + .5f;
        if(player != GameSession.PlayerId || token != GameSession.Token)
        {
            revision++; player = GameSession.PlayerId; token = GameSession.Token; reading = sending = false;
            queue.Clear(); CloseSheet(); intent = null; nextRead = 0; refresh = true;
            try { intent = JsonUtility.FromJson<Intent>(PlayerPrefs.GetString(StorageKey,"")); } catch { intent = null; }
        }
        if(!GameSession.IsAuthenticated) { CloseSheet(); return; }
        int latestLevel = PlayerPrefs.GetInt("PlayerLv",1);
        if(level != latestLevel) { level = latestLevel; refresh = true; }
        string scene = SceneManager.GetActiveScene().name;
        if(scene != "HomeScene" && scene != "Simulation management mode") { CloseSheet(); return; }
        if(refresh && !reading && !sending && Time.unscaledTime >= nextRead) StartCoroutine(Read());
        if(PlayerOnboardingManager.HasActivePresentation) { CloseSheet(); return; }
        if(sheet == null && !RewardDetailSheet.HasOpenSheet && !ImportantPanelOpen() && queue.Count > 0) Show(queue[0]);
    }
    private void OnApplicationFocus(bool focused) { if(focused) { refresh = true; nextRead = 0; } }
    private void OnApplicationPause(bool paused) { if(!paused) { refresh = true; nextRead = 0; } }
    private void OnDestroy() => CloseSheet();
    private static bool ImportantPanelOpen()
    {
        foreach(HomePageScenePanel panel in FindObjectsOfType<HomePageScenePanel>())
            if(panel.gameObject.activeInHierarchy && panel.PanelRoot != null && panel.PanelRoot.gameObject.activeInHierarchy) return true;
        return FindObjectOfType<SummonRevealPlayer>() != null;
    }
    public static bool Supported(Reminder reminder) => reminder != null && reminder.instanceId > 0
        && !string.IsNullOrEmpty(reminder.guideCode) && reminder.contractVersion == 1
        && reminder.minimumClientVersionCode <= ApiRuntimeConfig.GetClientVersionCode()
        && reminder.status != "COMPLETED" && reminder.currentStep?.stepCode == "NOTICE"
        && reminder.currentStep.presentationType == "DIALOG" && reminder.currentStep.completionType == "CLIENT_ACK" && reminder.currentStep.inputMode == "ALLOW_ALL";
    private UnityWebRequest Request(string path,string body = null,string key = null)
    {
        if(!ApiRuntimeConfig.TryGetBaseUrl(out string baseUrl,out string error)) throw new InvalidOperationException(error);
        string url = baseUrl.TrimEnd('/') + "/" + path.TrimStart('/');
        var request = new UnityWebRequest(url,body == null ? "GET" : "POST"); request.downloadHandler = new DownloadHandlerBuffer();
        request.timeout = 15; request.SetRequestHeader("Authorization","Bearer "+token);
        request.SetRequestHeader("X-Client-Version-Code",ApiRuntimeConfig.GetClientVersionCode().ToString());
        request.SetRequestHeader("X-Client-Channel","DEFAULT"); request.SetRequestHeader("Cache-Control","no-store");
        if(body != null) { request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body)); request.SetRequestHeader("Content-Type","application/json"); }
        if(key != null) request.SetRequestHeader("Idempotency-Key",key);
        return request;
    }
    private IEnumerator Read()
    {
        int owner=player,version=revision; string credential=token; reading=true; refresh=false;
        using(var request=Request("onboarding/building-reminders"))
        {
            yield return request.SendWebRequest(); if(!Current(owner,credential,version)) yield break;
            reading=false; nextRead=Time.unscaledTime+30;
            Envelope response=null;
            if(request.result==UnityWebRequest.Result.Success) try { response=JsonUtility.FromJson<Envelope>(request.downloadHandler.text); } catch { }
            if(response?.code!=200) { refresh=true; if(request.responseCode==404) nextRead=Time.unscaledTime+300; yield break; }
            queue.Clear(); var seen=new HashSet<long>();
            foreach(Reminder reminder in response.data ?? Array.Empty<Reminder>()) if(Supported(reminder)&&seen.Add(reminder.instanceId)) queue.Add(reminder);
            if(intent != null && !queue.Exists(item=>item.instanceId==intent.instanceId)) { intent=null; PlayerPrefs.DeleteKey(StorageKey); PlayerPrefs.Save(); }
            if(shown != null && !sending) CloseSheet();
        }
    }
    private void Show(Reminder reminder)
    {
        shown=reminder;
        sheet=RewardDetailSheet.Show(reminder.currentStep.title,new[]{new RewardDetailSheet.Row(reminder.currentStep.content)},
            intent?.instanceId==reminder.instanceId ? "重试确认" : "知道了",()=>Confirm(false),"去看看",()=>Confirm(true),true,"building-reminder");
    }
    private void Confirm(bool navigate)
    {
        if(sending || shown==null) return;
        if(intent==null || intent.instanceId!=shown.instanceId)
        {
            intent=new Intent {instanceId=shown.instanceId,guideCode=shown.guideCode,expectedGuideVersion=shown.guideVersion,
                expectedStateVersion=shown.stateVersion,key=Guid.NewGuid().ToString("D"),navigate=navigate,
                buildingConfigId=shown.currentStep.presentationParams?.buildingConfigId ?? 0};
            PlayerPrefs.SetString(StorageKey,JsonUtility.ToJson(intent)); PlayerPrefs.Save();
        }
        StartCoroutine(Acknowledge(intent));
    }
    private IEnumerator Acknowledge(Intent operation)
    {
        sending=true; sheet?.SetBusy(true,"确认中…"); int owner=player,version=revision; string credential=token;
        string body=JsonUtility.ToJson(new AckBody {expectedGuideVersion=operation.expectedGuideVersion,expectedStateVersion=operation.expectedStateVersion});
        using(var request=Request("onboarding/guides/"+Uri.EscapeDataString(operation.guideCode)+"/steps/NOTICE/ack",body,operation.key))
        {
            yield return request.SendWebRequest(); if(!Current(owner,credential,version)) yield break;
            sending=false; AckEnvelope response=null;
            try {response=JsonUtility.FromJson<AckEnvelope>(request.downloadHandler.text);} catch { }
            if(request.result==UnityWebRequest.Result.Success && response?.code==200 && response.data?.status=="COMPLETED")
            {
                PlayerPrefs.DeleteKey(StorageKey); PlayerPrefs.Save(); intent=null;
                queue.RemoveAll(item=>item.instanceId==operation.instanceId); CloseSheet(); refresh=true; nextRead=0;
                if(operation.navigate)
                {
                    foreach(Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
                    {
                        MethodInfo method=assembly.GetType("PlayerOnboardingGameplayBridge")?.GetMethod("OpenBuildingReminder",BindingFlags.Static|BindingFlags.Public);
                        if(method!=null) {method.Invoke(null,new object[]{operation.buildingConfigId,owner,credential}); break;}
                    }
                }
                yield break;
            }
            if(request.responseCode==409 || response != null && response.code!=200 && request.responseCode>=400 && request.responseCode<500)
            { intent=null; PlayerPrefs.DeleteKey(StorageKey); PlayerPrefs.Save(); refresh=true; nextRead=0; CloseSheet(); }
            else sheet?.SetBusy(false,"尚未确认，请重试；将继续使用同一次请求。");
        }
    }
    private void CloseSheet() { if(sheet!=null) sheet.Close(); sheet=null; shown=null; }
}
