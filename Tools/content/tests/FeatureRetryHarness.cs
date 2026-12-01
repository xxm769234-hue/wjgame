using System;
using System.Collections;
using System.Reflection;
using System.Web.Script.Serialization;

namespace UnityEngine
{
    public class MonoBehaviour
    {
        public GameObject gameObject = new GameObject();
        public static void DontDestroyOnLoad(object value) { }
        public void StartCoroutine(IEnumerator value) { }
    }
    public sealed class GameObject
    {
        public GameObject(string name = "") { }
        public T AddComponent<T>() where T : new() => new T();
    }
    public enum RuntimeInitializeLoadType { SubsystemRegistration, AfterSceneLoad }
    public sealed class RuntimeInitializeOnLoadMethodAttribute : Attribute
    {
        public RuntimeInitializeOnLoadMethodAttribute(RuntimeInitializeLoadType kind) { }
    }
    public static class Application { public static bool isPlaying = true; }
    public static class PlayerPrefs { public static int GetInt(string key, int fallback) => fallback; }
    public static class Time { public static float unscaledTime; }
    public static class Mathf { public static float Min(float left, float right) => Math.Min(left, right); }
    public static class Debug { public static void LogWarning(string text) { } }
    public static class JsonUtility { public static T FromJson<T>(string text) => new JavaScriptSerializer().Deserialize<T>(text); }
}
namespace UnityEngine.Networking
{
    public sealed class DownloadHandler { public string text; }
    public sealed class UnityWebRequest : IDisposable
    {
        public enum Result { Success, ProtocolError }
        public long responseCode;
        public Result result;
        public DownloadHandler downloadHandler = new DownloadHandler();
        public object SendWebRequest() => null;
        public void Dispose() { }
    }
}
public static class GameSession
{
    public static bool IsAuthenticated = true;
    public static int PlayerId = 1;
    public static string Token = "test-one";
}
public static class ApiRequestUtility
{
    public static UnityEngine.Networking.UnityWebRequest response;
    public static bool valid = true;
    public static bool TryCreateGetWithToken(string path, string token, out UnityEngine.Networking.UnityWebRequest request, out string error)
    {
        request = response; error = "configuration error"; return valid;
    }
}
public static class FeatureRetryHarness
{
    private const BindingFlags Flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    private static int checks;
    private static object Get(PlayerFeatureAccess target, string name) => typeof(PlayerFeatureAccess).GetField(name, Flags).GetValue(target);
    private static void Set(PlayerFeatureAccess target, string name, object value) => typeof(PlayerFeatureAccess).GetField(name, Flags).SetValue(target, value);
    private static object Call(PlayerFeatureAccess target, string name) => typeof(PlayerFeatureAccess).GetMethod(name, Flags).Invoke(target, null);
    private static void Check(bool value, string label)
    {
        if (!value) throw new Exception(label);
        checks++; Console.WriteLine("PASS " + label);
    }
    private static PlayerFeatureAccess Reset()
    {
        Call(null, "ResetStatics"); GameSession.PlayerId = 1; GameSession.Token = "test-one";
        UnityEngine.Time.unscaledTime = 100; ApiRequestUtility.valid = true;
        var access = new PlayerFeatureAccess(); Set(null, "instance", access); Call(access, "CheckSession"); return access;
    }
    private static IEnumerator Begin(PlayerFeatureAccess access, int status, string body)
    {
        ApiRequestUtility.response = new UnityEngine.Networking.UnityWebRequest {
            responseCode = status, result = status == 200 ? UnityEngine.Networking.UnityWebRequest.Result.Success : UnityEngine.Networking.UnityWebRequest.Result.ProtocolError,
            downloadHandler = new UnityEngine.Networking.DownloadHandler { text = body }
        };
        var routine = (IEnumerator)Call(access, "Load"); routine.MoveNext(); return routine;
    }
    public static void Main()
    {
        var access = Reset(); Begin(access, 403, "{\"code\":403,\"message\":\"denied\"}").MoveNext();
        Check(!(bool)Get(access,"queued") && !(bool)Get(access,"running"), "403 stops automatic polling and releases running state");
        Check((float)Get(access,"nextRefresh") == 160 && PlayerFeatureAccess.LockedReason("ADVENTURE") == "denied", "server denial remains visible with a cooldown");
        Check(!PlayerFeatureAccess.IsUnlocked("ADVENTURE"), "failure does not bypass feature gating");
        PlayerFeatureAccess.Refresh(); Check((bool)Get(access,"queued") && (float)Get(access,"nextRefresh") == 160, "explicit refresh respects denial cooldown");

        access = Reset(); Begin(access, 503, "{}").MoveNext();
        Check((bool)Get(access,"queued") && (float)Get(access,"nextRefresh") == 105, "temporary failure schedules first five-second retry");
        UnityEngine.Time.unscaledTime = 105; Begin(access,503,"{}").MoveNext();
        Check((float)Get(access,"nextRefresh") == 115, "repeated temporary failure backs off to ten seconds");
        for (int attempt = 0; attempt < 6; attempt++) Begin(access,503,"{}").MoveNext();
        Check((float)Get(access,"nextRefresh") == 165, "temporary retry delay is capped at sixty seconds");
        Begin(access,200,"{\"code\":200,\"data\":{\"contractVersion\":1,\"features\":[{\"featureCode\":\"ADVENTURE\",\"enabled\":true,\"unlocked\":true}]}}").MoveNext();
        Check(PlayerFeatureAccess.IsUnlocked("ADVENTURE") && (int)Get(access,"consecutiveFailures") == 0, "valid contract restores access and resets retry history");

        access = Reset(); Begin(access,401,"{}").MoveNext(); Check(!(bool)Get(access,"queued"), "401 does not poll with the same rejected token");
        access = Reset(); Begin(access,200,"{\"code\":7603}").MoveNext(); Check(!(bool)Get(access,"queued"), "version rejection stops automatic retry even in an HTTP 200 envelope");
        access = Reset(); Begin(access,200,"{\"code\":200,\"data\":{\"contractVersion\":99,\"features\":[]}}").MoveNext();
        Check(!(bool)Get(access,"queued"), "unsupported feature contract does not retry forever");

        access = Reset(); IEnumerator old = Begin(access,403,"{}"); GameSession.PlayerId = 2; GameSession.Token = "test-two";
        Call(access,"CheckSession"); old.MoveNext();
        Check((bool)Get(access,"queued") && (float)Get(access,"nextRefresh") == 0 && (int)Get(access,"consecutiveFailures") == 0, "old account failure cannot delay or erase new account refresh");
        access = Reset(); old = Begin(access,403,"{}"); PlayerFeatureAccess.Refresh(); old.MoveNext();
        Check((bool)Get(access,"queued") && (int)Get(access,"consecutiveFailures") == 0, "stale revision preserves a newer pending refresh");
        access = Reset(); ApiRequestUtility.valid = false; ((IEnumerator)Call(access,"Load")).MoveNext();
        Check(!(bool)Get(access,"queued") && !(bool)Get(access,"running"), "invalid API configuration stops retry");
        Console.WriteLine("Feature retry checks passed: " + checks);
    }
}
