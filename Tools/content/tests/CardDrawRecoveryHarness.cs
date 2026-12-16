using System;
using System.Collections;
using System.Collections.Generic;
using System.Web.Script.Serialization;
using UnityEngine;
using UnityEngine.Networking;

namespace UnityEngine
{
    public sealed class Transform {}
    public static class PlayerPrefs
    {
        private static readonly Dictionary<string,string> values=new Dictionary<string,string>();
        public static string GetString(string key,string fallback="")=>values.ContainsKey(key)?values[key]:fallback;
        public static void SetString(string key,string value)=>values[key]=value;
        public static void SetInt(string key,int value)=>values[key]=value.ToString();
        public static void DeleteKey(string key)=>values.Remove(key);
        public static void Save(){}
    }
    public static class JsonUtility
    {
        public static string ToJson(object value)=>new JavaScriptSerializer().Serialize(value);
    }
    public static class Mathf { public static int Max(int first,int second)=>Math.Max(first,second); }
    public static class Debug { public static void LogWarning(string message,object context){} }
}
namespace UnityEngine.Networking
{
    public sealed class UnityWebRequest:IDisposable
    {
        public enum Result { Success,ConnectionError,ProtocolError,DataProcessingError }
        public sealed class Download { public string text; }
        public Download downloadHandler=new Download();
        public Result result;
        public long responseCode;
        public string path,body,key;
        public object SendWebRequest()=>this;
        public void SetRequestHeader(string name,string value){if(name=="Idempotency-Key")key=value;}
        public string GetResponseHeader(string name)=>"offline-request";
        public void Dispose(){}
    }
}
public static class GameSession { public static int PlayerId=900003;public static string Token="offline-fixture"; }
public static class ApiRequestUtility { public static string GetErrorMessage(UnityWebRequest request,string fallback)=>fallback; }
public static class PlayerOnboardingManager { public static int notifications;public static void NotifyBusinessSucceeded()=>notifications++; }

public partial class HomePageUI
{
    private string pendingCardDrawKey="",pendingCardDrawOption="",currentDrawPath="/card-draw/draw",serverLotteryStatus="";
    private bool serverCardDrawRunning,serverCardDrawPoolRunning,cardDrawRoutePoolMismatch,viewingLimitedSummon,serverLotteryHasResult;
    private object summonReveal;
    private sealed class Panel { public bool activeInHierarchy=true;public Transform transform=new Transform(); }
    private Panel lotteryPanelObject=new Panel();
    private string serverLotteryRewardName;
    private int serverLotteryRewardAmount,serverLotteryDisplayPage;
    private CardDrawPoolData serverCardDrawPool;
    private int summonPityRevision, pityRefreshes;
    private bool summonPityRefreshing, summonPityUnavailable;
    private bool HasAuthSession()=>GameSession.PlayerId>0;
    private string pendingCardDrawPoolCode;
    private string SummonPoolPath(string code)=>"/card-draw/pools/"+code;
    private UnityWebRequest CreateAuthorizedGet(string path){pityRefreshes++;return last=new UnityWebRequest{path=path};}
    private bool IsRoleGrowthSessionCurrent(int playerId,string token)=>playerId==GameSession.PlayerId&&token==GameSession.Token;
    private Transform FindSceneTransform(Transform root,string name)=>root;
    private void ConfigureSummonPity(Transform panel){}
    private sealed class CardDrawPoolApiResponse { public int code;public CardDrawPoolData data; }
    private sealed class CardDrawRequest { public string optionCode; }
    private sealed class CardDrawApiResponse { public int code;public string message;public CardDrawData data; }
    private IEnumerator pending;
    private UnityWebRequest last;
    private int requests,reveals;
    private void StartCoroutine(IEnumerator coroutine){if(coroutine.MoveNext())pending=coroutine;}
    private bool TryCreateAuthorizedPost(string path,string body,out UnityWebRequest request,out string error)
    { request=last=new UnityWebRequest{path=path,body=body};error="";requests++;return true; }
    private bool HandleUnauthorizedResponse(UnityWebRequest request)=>request.responseCode==401;
    private void ShowServerLotteryState(bool busy=false){}
    private CardDrawOptionResponse FindCardDrawOption(string option)=>new CardDrawOptionResponse{optionCode=option,drawCount=1,costAmount=100,costItemKey="diamond"};
    private static bool IsSummonDrawPath(string path)=>path=="/card-draw/draw";
    private static T ParseJson<T>(string json)
    { try{return new JavaScriptSerializer().Deserialize<T>(json);}catch{return default(T);} }
    private string GetApiError(CardDrawApiResponse response)=>response.message;
    private string ResolveSummonReveal(CardDrawData data)=>"fixture";
    private void RefreshHomeResourceMetrics(){}
    private string GetCardDrawResultName(CardDrawResultResponse response)=>response.grantedRewardName;
    private void PlaySummonReveal(string clip,CardDrawData data)=>reveals++;
    private IEnumerator RefreshCardDrawRewardState(CardDrawData data){yield break;}

__METHODS__

__MODELS__

    private static int checks;
    private static void Check(bool condition,string message)
    { if(!condition)throw new Exception(message);checks++; }
    private void Finish(long status,string json)
    {
        last.responseCode=status;last.result=status==200?UnityWebRequest.Result.Success:status==0?UnityWebRequest.Result.ConnectionError:UnityWebRequest.Result.ProtocolError;
        last.downloadHandler.text=json;var operation=pending;pending=null;
        Check(!operation.MoveNext(),"Response handling completes without another request");
    }
    private static HomePageUI Fresh()
    { PlayerPrefs.DeleteKey(CardDrawStorageKey(GameSession.PlayerId));return new HomePageUI(); }
    public static void Main()
    {
        const string success="{\"code\":200,\"data\":{\"drawBatchId\":1,\"optionCode\":\"SINGLE\",\"drawCount\":1,\"remainingDiamond\":100,\"results\":[{\"drawResultId\":2,\"grantedRewardName\":\"fixture reward\"}]}}";
        var client=Fresh();client.BeginServerCardDraw("SINGLE");string original=client.last.key;
        string payload=client.last.body;Check(Guid.TryParse(original,out _),"Initial key persisted before POST");
        client.BeginServerCardDraw("SINGLE");Check(client.requests==1,"Repeated busy click sends only once");
        client.Finish(0,"");Check(client.pendingCardDrawKey==original&&PlayerOnboardingManager.notifications==0,"Timeout preserves intent and does not advance tutorial");
        client=new HomePageUI();client.BeginServerCardDraw("TEN");Check(client.requests==0,"Pending single cannot become ten draws");
        client.BeginServerCardDraw("SINGLE");Check(client.last.key==original&&client.last.body==payload,"Restart retries original key and exact payload");
        client.Finish(200,success);Check(client.pendingCardDrawKey==""&&client.reveals==1&&PlayerOnboardingManager.notifications==1,"Successful replay reveals once and advances tutorial once");
        Check(PlayerPrefs.GetString(CardDrawStorageKey(GameSession.PlayerId))=="","Successful replay removes persisted intent");
        foreach(int code in new[]{6301,6302,6303,6304})
        {
            client=Fresh();client.BeginServerCardDraw("SINGLE");original=client.last.key;
            client.Finish(200,"{\"code\":"+code+",\"message\":\"明确拒绝\"}");
            Check(client.pendingCardDrawKey==""&&client.serverLotteryStatus.Contains("明确拒绝"),"Known refusal displays reason and releases intent "+code);
            client.BeginServerCardDraw("SINGLE");Check(client.last.key!=original,"Next operation receives new key after definitive rejection");
            client.Finish(0,"");
        }
        foreach(string response in new[]{"not json","{\"code\":200,\"data\":{}}","{\"code\":500,\"message\":\"服务器异常\"}"})
        {
            client=Fresh();client.BeginServerCardDraw("SINGLE");original=client.last.key;client.Finish(200,response);
            Check(client.pendingCardDrawKey==original&&client.serverLotteryStatus.Contains("待确认"),"Uncertain response preserves safe retry");
            Check(!client.serverCardDrawRunning,"Failed response releases busy state");
        }
        client=Fresh();client.BeginServerCardDraw("SINGLE");original=client.last.key;client.Finish(500,"{\"code\":6304,\"message\":\"contradictory\"}");
        Check(client.pendingCardDrawKey==original,"HTTP server failure cannot discard uncertain intent");
        client=Fresh();client.BeginServerCardDraw("SINGLE");GameSession.PlayerId++;
        client.Finish(200,success);Check(client.reveals==0,"Account change ignores previous response");GameSession.PlayerId--;
        Check(PlayerOnboardingManager.notifications==1,"Only confirmed matching-account success advances tutorial");
        VerifyPity();
        Console.WriteLine("Card draw recovery checks passed: "+checks+"; liveAccountActions=false");
    }

    private static void VerifyPity()
    {
        var client=Fresh();
        client.serverCardDrawPool=ParseJson<CardDrawPoolData>("{\"poolCode\":\"DEFAULT_CARD_9\",\"version\":8,\"pityEnabled\":true,\"pityThreshold\":10,\"pityCount\":3,\"pityRemaining\":7}");
        Check(client.SummonPityCaption().Contains(">7</color>"),"Pool GET restores server remaining count");
        client.BeginServerCardDraw("SINGLE");
        Check(client.serverCardDrawPool.pityRemaining==7,"Starting a request does not decrement pity");
        client.Finish(0,"");
        Check(client.serverCardDrawPool.pityRemaining==7,"Timeout leaves confirmed pity unchanged");
        client.BeginServerCardDraw("SINGLE");
        client.Finish(200,PityResponse(1,6));
        Check(client.serverCardDrawPool.pityRemaining==6,"Successful single reduces 7 to 6 through actual response handling");
        client.BeginServerCardDraw("FIVE");client.Finish(200,PityResponse(5,1));
        Check(client.serverCardDrawPool.pityRemaining==1,"Five draws reduce 6 to 1");
        client.BeginServerCardDraw("SINGLE");client.Finish(200,PityResponse(1,10));
        Check(client.serverCardDrawPool.pityRemaining==10,"Gold result resets using the server counter");
        client.BeginServerCardDraw("TEN");client.Finish(200,PityResponse(10,8));
        Check(client.serverCardDrawPool.pityRemaining==8,"Multi draw uses final server count across a mid-batch reset");
        client.ApplySummonPity(ParseJson<CardDrawApiResponse>(PityResponse(10,8)).data);
        Check(client.serverCardDrawPool.pityRemaining==8,"Idempotent replay does not subtract twice");
        client.BeginServerCardDraw("SINGLE");client.Finish(200,"{\"code\":6304,\"message\":\"rejected\"}");
        Check(client.serverCardDrawPool.pityRemaining==8,"Rejected draw does not reduce count");
        client.ApplySummonPity(new CardDrawData());
        Check(client.pityRefreshes==1&&client.summonPityRefreshing,"Missing response fields trigger authoritative pool refresh");
        Check(!client.SummonPityCaption().Contains("必定"),"Pending synchronization never presents stale guarantee");
        client.Finish(200,"{\"code\":200,\"data\":{\"poolCode\":\"DEFAULT_CARD_9\",\"version\":8,\"pityEnabled\":true,\"pityThreshold\":10,\"pityCount\":3,\"pityRemaining\":7}}");
        Check(client.serverCardDrawPool.pityRemaining==7&&!client.summonPityRefreshing,"Fallback GET publishes authoritative remaining count");
        client.ApplySummonPity(new CardDrawData());client.ResetSummonPityState();
        client.Finish(200,"{\"code\":200,\"data\":{\"poolCode\":\"DEFAULT_CARD_9\",\"version\":8,\"pityEnabled\":true,\"pityThreshold\":10,\"pityCount\":0,\"pityRemaining\":10}}");
        Check(client.serverCardDrawPool.pityRemaining==7,"Late old-pool read cannot overwrite reopened page");
        client.ApplySummonPity(new CardDrawData());GameSession.PlayerId++;
        client.Finish(200,"{\"code\":200,\"data\":{\"poolCode\":\"DEFAULT_CARD_9\",\"version\":8,\"pityEnabled\":true,\"pityThreshold\":10,\"pityCount\":0,\"pityRemaining\":10}}");GameSession.PlayerId--;
        Check(client.serverCardDrawPool.pityRemaining==7,"Account change ignores old pity GET");
        client.ApplySummonPity(new CardDrawData());client.Finish(500,"");
        Check(client.summonPityUnavailable&&!client.SummonPityCaption().Contains("必定"),"Failed synchronization does not show stale count");
        client.ResetSummonPityState();
        client.serverCardDrawPool.pityEnabled=false;
        Check(client.SummonPityCaption()=="","Pool without pity hides guarantee");
        client.serverCardDrawPool.pityEnabled=true;client.serverCardDrawPool.pityRemaining=0;
        Check(!client.SummonPityCaption().Contains("必定"),"Invalid zero count does not display false guarantee");
        client.serverCardDrawPool.pityRemaining=8;GameSession.PlayerId=0;
        Check(client.SummonPityCaption()=="","Guest mode has no server guarantee");
        GameSession.PlayerId=900003;
        foreach(var values in new[]{new[]{10,0,10},new[]{10,9,1},new[]{100,3,97}})
            Check(HasValidSummonPity(true,values[0],values[1],values[2]),"Supported threshold/count "+values[0]+"/"+values[1]);
        foreach(var values in new[]{new[]{0,0,0},new[]{10,-1,11},new[]{10,10,0},new[]{10,3,6}})
            Check(!HasValidSummonPity(true,values[0],values[1],values[2]),"Reject inconsistent count "+values[0]+"/"+values[1]);
    }

    private static string PityResponse(int count,int remaining)
    {
        var results=new List<string>();
        for(int index=0;index<count;index++)results.Add("{\"drawResultId\":"+(index+1)+",\"grantedRewardName\":\"fixture\"}");
        string option=count==1?"SINGLE":count==5?"FIVE":"TEN";
        return "{\"code\":200,\"data\":{\"drawBatchId\":1,\"poolCode\":\"DEFAULT_CARD_9\",\"poolVersion\":8,\"optionCode\":\""+option+"\",\"drawCount\":"+count+",\"pityEnabled\":true,\"pityThreshold\":10,\"pityCount\":"+(10-remaining)+",\"pityRemaining\":"+remaining+",\"results\":["+string.Join(",",results)+"]}}";
    }
}
