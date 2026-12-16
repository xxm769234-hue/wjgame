using System;
using System.Collections;
using System.Reflection;
using System.Web.Script.Serialization;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;

namespace UnityEngine
{
    public enum RuntimeInitializeLoadType { SubsystemRegistration }
    public sealed class RuntimeInitializeOnLoadMethodAttribute : Attribute
    {
        public RuntimeInitializeOnLoadMethodAttribute(RuntimeInitializeLoadType phase) { }
    }
    public class MonoBehaviour
    {
        public GameObject gameObject = new GameObject();
        public static void DontDestroyOnLoad(GameObject target) { }
        public void StartCoroutine(IEnumerator routine) { Harness.Run(routine); }
    }
    public class GameObject
    {
        public bool activeSelf = true;
        public GameObject(string name = "") { }
        public void SetActive(bool value) { activeSelf = value; }
        public T AddComponent<T>() where T : new() { return new T(); }
    }
    public class Transform
    {
        public Transform parent => this;
        public GameObject gameObject = new GameObject();
        public Transform Find(string name) { return null; }
    }
    public static class JsonUtility
    {
        public static T FromJson<T>(string value)
        {
            try { return new JavaScriptSerializer().Deserialize<T>(value); }
            catch (Exception error) { throw new ArgumentException("Bad response", error); }
        }
    }
}
namespace UnityEngine.UI
{
    public class Button
    {
        public bool interactable;
        public string name = "Button";
        public GameObject gameObject = new GameObject();
        public Transform transform = new Transform();
    }
}
namespace UnityEngine.Networking
{
    public sealed class DownloadHandler { public string text; }
    public sealed class UnityWebRequest : IDisposable
    {
        public enum Result { Success, ProtocolError }
        public Result result;
        public DownloadHandler downloadHandler;
        public object SendWebRequest() { ApiRequestUtility.Sent++; return null; }
        public void Dispose() { }
    }
}
public static class ApiRequestUtility
{
    public static int Created, Sent;
    public static bool CreateAllowed = true;
    public static UnityWebRequest.Result Result = UnityWebRequest.Result.Success;
    public static string Body;
    public static bool TryCreateGet(string path, bool authorized, out UnityWebRequest request, out string error)
    {
        if (path != "/client/channels" || authorized) throw new Exception("Unexpected directory request");
        Created++;
        error = "request unavailable";
        request = new UnityWebRequest { result = Result, downloadHandler = new DownloadHandler { text = Body } };
        return CreateAllowed;
    }
    public static string GetErrorMessage(UnityWebRequest request, string fallback) { return fallback; }
}
public sealed class SteamPlatformBridge
{
#if UNITY_WEBGL || BOOKDREAM_DIRECT_PC
    public static bool IsSupported => false;
#else
    public static bool IsSupported => true;
#endif
    public static int Initializations;
    public static SteamPlatformBridge EnsureInstance() { return new SteamPlatformBridge(); }
    public bool Initialize(uint appId, out string error) { Initializations++; error = null; return true; }
}
public static class GameSession
{
    public static bool IsSteamSession;
    public static uint SteamAppId;
    public static string SteamEnvironment;
}
public static class ApiRuntimeConfig
{
    public static string GetConfiguredClientChannel() { return "DEFAULT"; }
}
public static class WeChatPlatformBridge { public static bool IsAvailable = true; }
public partial class GameBoot
{
    private bool channelRefreshRunning, requestRunning, runtimePolicyBlocked, steamLoginRunning;
    private Button loginButton = new Button(), registerButton = new Button(), weChatButton = new Button(), steamLoginButton = new Button();
    public int PolicyCalls;
    public bool PolicyBlocks;
    public string Channel, Error;
    private IEnumerator LoadClientRuntimePolicy(string channel)
    {
        PolicyCalls++;
        Channel = channel;
        runtimePolicyBlocked = PolicyBlocks;
        yield break;
    }
    private void ShowError(string message) { Error = message; }
    public void Initialize() { Harness.Run(InitializeLoginChannels()); }
    public bool LoginEnabled => loginButton.interactable;
    public bool WeChatEnabled => weChatButton.interactable;
    public bool SteamEnabled => steamLoginButton.interactable;
    public bool LegacyGate() { return CanUseLegacyLogin(); }
    /* GAMEBOOT_CHANNEL_METHODS */
}
public static class Harness
{
    private static int checks;
    public static void Run(IEnumerator routine)
    {
        using (routine as IDisposable)
            while (routine.MoveNext())
                if (routine.Current is IEnumerator nested) Run(nested);
    }
    private static void Check(bool valid, string message)
    {
        if (!valid) throw new Exception(message);
        checks++;
        Console.WriteLine("PASS " + message);
    }
    private static void Reset()
    {
        typeof(ClientChannelAccess).GetMethod("ResetStatics", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, null);
        ApiRequestUtility.Created = ApiRequestUtility.Sent = SteamPlatformBridge.Initializations = 0;
        ApiRequestUtility.CreateAllowed = true;
        ApiRequestUtility.Result = UnityWebRequest.Result.Success;
        ApiRequestUtility.Body = "{\"code\":200,\"data\":{\"configVersion\":1,\"legacyLoginEnabled\":true,\"legacyPaymentEnabled\":true,\"steamLoginEnabled\":true,\"steamPaymentEnabled\":true,\"steamAppId\":123,\"steamEnvironment\":\"SANDBOX\"}}";
        GameSession.IsSteamSession = false;
        GameSession.SteamAppId = 123;
        GameSession.SteamEnvironment = "SANDBOX";
    }
    public static void Main()
    {
        Reset();
#if UNITY_WEBGL || BOOKDREAM_DIRECT_PC
        Check(!ClientChannelAccess.RequiresChannelDirectory, "WebGL does not depend on the Steam channel directory");
        ApiRequestUtility.Result = UnityWebRequest.Result.ProtocolError;
        ApiRequestUtility.Body = "{\"code\":401,\"message\":\"unauthenticated\",\"data\":null}";
        var boot = new GameBoot(); boot.Initialize();
        Check(ApiRequestUtility.Created == 0 && ApiRequestUtility.Sent == 0, "startup makes no channel request even when the server would return 401");
        Check(boot.PolicyCalls == 1 && boot.Channel == "DEFAULT", "original runtime policy still runs on the configured channel");
        Check(boot.LoginEnabled && boot.WeChatEnabled && boot.LegacyGate() && boot.Error == null, "account and WeChat login remain usable after policy succeeds");
        Check(!boot.SteamEnabled && !ClientChannelAccess.SteamLoginAllowed && SteamPlatformBridge.Initializations == 0, "WebGL never enables or initializes Steam");
        Check(ClientChannelAccess.Current == null, "no fabricated remote channel snapshot");
        ClientChannelAccess.Refresh(); Run(ClientChannelAccess.RefreshNow());
        Check(typeof(ClientChannelAccess).GetField("instance", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null) == null,
            "WebGL refresh does not create a persistent channel polling component");
        ClientChannelAccess owner = ClientChannelAccess.EnsureInstance();
        typeof(ClientChannelAccess).GetMethod("OnApplicationFocus", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(owner, new object[] { true });
        typeof(ClientChannelAccess).GetMethod("OnApplicationPause", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(owner, new object[] { false });
        Check(ApiRequestUtility.Created == 0, "focus, resume and payment refresh do not request the directory");
        Check(ClientChannelAccess.PaymentAllowed, "legacy payment uses its existing authenticated backend flow");
        GameSession.IsSteamSession = true;
        Check(!ClientChannelAccess.PaymentAllowed, "a stale Steam session cannot enable Steam payment on WebGL");
        var blocked = new GameBoot { PolicyBlocks = true }; blocked.Initialize();
        Check(!blocked.LoginEnabled && !blocked.WeChatEnabled && !blocked.SteamEnabled, "runtime policy blocks all login buttons when maintenance or upgrade is required");
#else
        Check(ClientChannelAccess.RequiresChannelDirectory && !ClientChannelAccess.LegacyLoginAllowed && !ClientChannelAccess.PaymentAllowed,
            "Windows keeps login and payment disabled before channel data arrives");
        var boot = new GameBoot(); boot.Initialize();
        Check(ApiRequestUtility.Sent == 1 && boot.LoginEnabled && boot.SteamEnabled, "Windows still requests and applies valid channel flags");
        Check(SteamPlatformBridge.Initializations == 1, "Windows initializes the configured Steam application");
        ClientChannelAccess.Current.legacyLoginEnabled = false;
        ClientChannelAccess.Current.legacyPaymentEnabled = false;
        Check(!ClientChannelAccess.LegacyLoginAllowed && !ClientChannelAccess.PaymentAllowed, "server-disabled legacy login and payment stay disabled");
        GameSession.IsSteamSession = true;
        Check(ClientChannelAccess.PaymentAllowed, "matching Steam payment session is accepted");
        GameSession.SteamAppId = 456;
        Check(!ClientChannelAccess.PaymentAllowed, "different Steam application is rejected");
        GameSession.SteamAppId = 123; GameSession.SteamEnvironment = "PRODUCTION";
        Check(!ClientChannelAccess.PaymentAllowed, "different Steam payment environment is rejected");
        ClientChannelAccess.Current.steamPaymentEnabled = false;
        GameSession.SteamEnvironment = "SANDBOX";
        Check(!ClientChannelAccess.PaymentAllowed, "server-disabled Steam payment stays disabled");
        foreach (string invalid in new[] { "{\"code\":401}", "{\"code\":503}", "not-json", "{\"code\":200,\"data\":{\"configVersion\":0,\"legacyLoginEnabled\":true}}" })
        {
            Reset(); ApiRequestUtility.Body = invalid; Run(ClientChannelAccess.RefreshNow());
            Check(ClientChannelAccess.Current == null && !ClientChannelAccess.LegacyLoginAllowed && !ClientChannelAccess.SteamLoginAllowed
                && !ClientChannelAccess.PaymentAllowed, "invalid or rejected directory cannot open Windows channels: " + invalid);
        }
        Reset(); ApiRequestUtility.Result = UnityWebRequest.Result.ProtocolError; Run(ClientChannelAccess.RefreshNow());
        Check(ClientChannelAccess.Current == null && !ClientChannelAccess.LegacyLoginAllowed, "HTTP error cannot be overridden by a success-looking body");
        Reset(); ApiRequestUtility.CreateAllowed = false; Run(ClientChannelAccess.RefreshNow());
        Check(!ClientChannelAccess.LegacyLoginAllowed && ApiRequestUtility.Sent == 0, "request creation failure keeps Windows login closed");
#endif
        Console.WriteLine("Channel checks passed: " + checks);
    }
}
