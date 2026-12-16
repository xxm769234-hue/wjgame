using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Web.Script.Serialization;
using UnityEngine;
using UnityEngine.Networking;

namespace UnityEngine
{
    public class MonoBehaviour
    {
        public GameObject gameObject = null;
        protected static void DontDestroyOnLoad(GameObject value) { }
        protected void StartCoroutine(IEnumerator routine) { Harness.Run(routine); }
    }
    public class GameObject
    {
        public GameObject(string name) { }
        public T AddComponent<T>() where T : MonoBehaviour, new() { return new T { gameObject = this }; }
    }
    public enum RuntimeInitializeLoadType { SubsystemRegistration }
    [AttributeUsage(AttributeTargets.Method)]
    public class RuntimeInitializeOnLoadMethodAttribute : Attribute
    {
        public RuntimeInitializeOnLoadMethodAttribute(RuntimeInitializeLoadType value) { }
    }
    public static class Time { public static float unscaledTime; public static float realtimeSinceStartup; }
    public static class Mathf
    {
        public static float Max(float first, float second) { return Math.Max(first, second); }
        public static float Min(float first, float second) { return Math.Min(first, second); }
    }
    public enum SystemLanguage { Chinese, ChineseSimplified, ChineseTraditional, English }
    public static class Application { public static SystemLanguage systemLanguage = SystemLanguage.English; }
    public static class PlayerPrefs
    {
        public static Dictionary<string, string> Values = new Dictionary<string, string>();
        public static bool FailSave;
        public static string GetString(string key, string fallback) { return Values.ContainsKey(key) ? Values[key] : fallback; }
        public static void SetString(string key, string value) { if (FailSave) throw new Exception("storage"); Values[key] = value; }
        public static void Save() { }
    }
    public static class JsonUtility
    {
        private static readonly JavaScriptSerializer Serializer = new JavaScriptSerializer();
        public static T FromJson<T>(string value) { return Serializer.Deserialize<T>(value); }
        public static string ToJson(object value) { return Serializer.Serialize(value); }
    }
}

namespace UnityEngine.Networking
{
    public class DownloadHandler { public string text; }
    public class UnityWebRequest : IDisposable
    {
        public enum Result { Success, ConnectionError, ProtocolError }
        public Result result;
        public long responseCode;
        public string path, body, retryAfter;
        public DownloadHandler downloadHandler = new DownloadHandler();
        public object SendWebRequest() { return null; }
        public string GetResponseHeader(string header) { return retryAfter; }
        public void Dispose() { }
    }
}

public static class GameSession
{
    public static bool IsAuthenticated = true, IsSteamSession = true;
    public static string Token = "token", SteamEnvironment = "SANDBOX", SteamId = "76561198000000001";
    public static uint SteamAppId = 123;
    public static int PlayerId = 42;
    public static void Clear() { IsAuthenticated = false; IsSteamSession = false; Token = ""; }
}
public static class GameContent { public static void LoadScene(string scene) { } }
public static class ClientChannelAccess
{
    public static bool PaymentAllowed = true;
    public static IEnumerator RefreshNow() { yield break; }
}
public static class ApiRuntimeConfig
{
    public static bool TryGetBaseUrl(out string url, out string error) { url = "http://test/api"; error = null; return true; }
}
public static class ApiRequestUtility
{
    public static Queue<UnityWebRequest> Responses = new Queue<UnityWebRequest>();
    public static List<UnityWebRequest> Requests = new List<UnityWebRequest>();
    public static bool TryCreateGetWithToken(string path, string token, out UnityWebRequest request, out string error)
    { return TryCreateJsonRequestWithToken(path, "GET", null, token, out request, out error); }
    public static bool TryCreateJsonRequestWithToken(string path, string method, string body, string token, out UnityWebRequest request, out string error)
    {
        if (Responses.Count == 0) throw new Exception("Unexpected request " + path);
        request = Responses.Dequeue(); request.path = path; request.body = body; error = null; Requests.Add(request); return true;
    }
    public static void SetIdempotencyKey(UnityWebRequest request, string key) { }
    public static string GetErrorMessage(UnityWebRequest request, string fallback) { return fallback; }
}

public sealed class FakeSteamAdapter : ISteamClientAdapter
{
    public bool IsLoggedOn { get; set; } = true;
    public bool OverlayEnabled { get; set; } = true;
    public string SteamId { get; set; } = GameSession.SteamId;
    public uint AppId { get; set; } = 123;
    public event Action<uint, byte[], int, bool> TicketCompleted;
    public event Action<uint, string, bool> PurchaseAuthorized;
    public int Cancelled;
    private uint ticket;
    public bool Initialize(uint appId, out string error) { error = null; return appId == AppId; }
    public uint RequestTicket(string identity) { return ++ticket; }
    public void CancelTicket(uint handle) { Cancelled++; }
    public void RunCallbacks() { TicketCompleted?.Invoke(ticket, new byte[] { 0x01, 0xab, 0x00, 0xff }, 2, true); }
    public void Shutdown() { }
    public void Authorize(string order, bool value) { PurchaseAuthorized?.Invoke(AppId, order, value); }
}

public static class Harness
{
    private static int checks;
    private static readonly BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic;
    public static void Run(IEnumerator routine)
    {
        while (routine.MoveNext()) if (routine.Current is IEnumerator nested) Run(nested);
        (routine as IDisposable)?.Dispose();
    }
    private static object Call(object target, string method, params object[] arguments)
    { return target.GetType().GetMethod(method, Flags).Invoke(target, arguments); }
    private static void Set(object target, string field, object value) { target.GetType().GetField(field, Flags).SetValue(target, value); }
    private static void Check(bool value, string label)
    { if (!value) throw new Exception(label); checks++; Console.WriteLine("PASS " + label); }
    private static SteamPaymentProduct Product(string currency = "USD", long amount = 100)
    {
        return new SteamPaymentProduct { productCode = "STEAM_PRODUCT_20261201_0123456789ABCDEF0123456789ABCDEF", currency = currency,
            amount = amount, rewardAmount = 60, rewardItemId = 7, steamItemId = 1, enabled = true, description = "60 ink" };
    }
    private static SteamProductCatalog Catalog(SteamPaymentProduct product)
    { return new SteamProductCatalog { configVersion = 8, currency = product.currency, environment = "SANDBOX", products = new[] { product } }; }
    private static void Reply(object data, int code = 200)
    {
        ApiRequestUtility.Responses.Enqueue(new UnityWebRequest { result = code == 200 ? UnityWebRequest.Result.Success : UnityWebRequest.Result.ProtocolError,
            responseCode = code, downloadHandler = new DownloadHandler { text = JsonUtility.ToJson(new { code = code, data = data }) } });
    }
    private static SteamPaymentOrder Order(string id, string status)
    { return new SteamPaymentOrder { orderId = id, status = status, appId = 123, environment = "SANDBOX", steamId = GameSession.SteamId }; }
    private static SteamPaymentService Service()
    { var service = new SteamPaymentService(); Call(service, "ReconcileSession"); return service; }
    private static void Recover(SteamPaymentService service) { Run((IEnumerator)Call(service, "Recover")); }

    public static void Main()
    {
        foreach (string currency in new[] { "USD", "CNY", "JPY", "KRW" })
            Check(SteamPaymentRules.FormatMoney(12345, currency) == "123.45 " + currency, currency + " uses decimal hundredths");
        Check(SteamPaymentRules.IsOrderId("18446744073709551615") && !SteamPaymentRules.IsOrderId("1E18"), "ulong order ID remains exact decimal string");
        var product = Product(); var catalog = Catalog(product);
        Check(catalog.Contains(product) && !catalog.Contains(Product("CNY")) && !catalog.Contains(Product("USD", 200)), "quote rejects wrong currency and changed price");
        Check(!SteamPaymentRules.NeedsResourceRefresh("TEST_SUCCEEDED") && SteamPaymentRules.NeedsResourceRefresh("DELIVERED"), "sandbox never grants real inventory locally");
        foreach (string status in new[] { "INIT_PENDING", "INITIALIZING", "AWAITING_AUTH", "FINALIZING", "FINALIZE_UNKNOWN", "REFUND_PENDING", "RECOVERY_PENDING", "MANUAL_REVIEW" })
            Check(!SteamPaymentRules.IsSettled(status), status + " continues recovery");

        SteamPlatformBridge bridge = SteamPlatformBridge.EnsureInstance();
        var adapter = new FakeSteamAdapter();
        Set(bridge, "adapter", adapter);
        adapter.TicketCompleted += (handle, bytes, length, success) => Call(bridge, "OnTicketCompleted", handle, bytes, length, success);
        Check(bridge.Initialize(123, out _) && bridge.MatchesSession(), "Steam identity initialized and matches session");
        string ticket = null;
        IEnumerator ticketRoutine = bridge.GetWebApiTicket("backend", (value, error) => ticket = value);
        Check(ticketRoutine.MoveNext(), "Web API ticket waits for SDK callback");
        adapter.RunCallbacks(); Run(ticketRoutine);
        Check(ticket == "01AB", "only valid ticket bytes encoded, buffer tail excluded");
        bridge.CancelTicket();
        Check(adapter.Cancelled == 1, "consumed ticket cancelled");
        ticketRoutine = bridge.GetWebApiTicket("backend", (value, error) => ticket = value);
        ticketRoutine.MoveNext(); Time.realtimeSinceStartup = 21; Run(ticketRoutine);
        Check(ticket == null && adapter.Cancelled == 2, "ticket timeout cancels handle and requires fresh attempt");

        SteamPaymentService service = Service(); Reply(catalog); Run(service.LoadCatalog());
        Check(service.CanBuy, "valid server catalog enables purchase");
        service.Buy(product, 9, "SANDBOX"); Check(service.Orders.Count == 0, "channel version cannot replace catalog version");
        service.Buy(product, 8, "SANDBOX");
        Check(service.Orders.Count == 1 && !service.CanBuy && PlayerPrefs.Values.Count == 1, "intent persisted before network and unknown result blocks new purchase");
        Reply(null, 503); Recover(service);
        string original = ApiRequestUtility.Requests[ApiRequestUtility.Requests.Count - 1].body;
        service = Service(); Reply(Order("18446744073709551615", "AWAITING_AUTH")); Recover(service);
        Check(ApiRequestUtility.Requests[ApiRequestUtility.Requests.Count - 1].body == original, "restart replays exact UUID and quote after unknown create response");
        Check(original.Contains(product.productCode) && original.Contains("\"expectedAmount\":100") && original.Contains("\"language\":\"en\""), "full product code, integer amount and short language submitted");
        int before = ApiRequestUtility.Requests.Count;
        Reply(Order("18446744073709551615", "AWAITING_AUTH")); Recover(service);
        Check(ApiRequestUtility.Requests.Count == before + 1 && ApiRequestUtility.Requests[before].body == null, "restore queries without inventing authorization");
        Call(service, "OnAuthorization", 999u, "18446744073709551615", true);
        Call(service, "OnAuthorization", 123u, "44", true);
        Check(!service.Orders[0].authorizationPending, "wrong app and unknown order callbacks ignored");
        Call(service, "OnAuthorization", 123u, "18446744073709551615", false);
        ClientChannelAccess.PaymentAllowed = false;
        service = Service();
        Reply(Order("18446744073709551615", "AWAITING_AUTH")); Reply(Order("18446744073709551615", "CANCELLED")); Recover(service);
        Check(ApiRequestUtility.Requests[ApiRequestUtility.Requests.Count - 1].body == "{\"authorized\":false}" && service.Orders[0].status == "CANCELLED",
            "real denial survives restart and submits while new purchases disabled");
        ClientChannelAccess.PaymentAllowed = true;

        PlayerPrefs.Values.Clear(); service = Service(); Reply(catalog); Run(service.LoadCatalog()); service.Buy(product, 8, "SANDBOX");
        Call(service, "OnAuthorization", 123u, "55", true); service = Service();
        Reply(Order("55", "AWAITING_AUTH")); Reply(Order("55", "FINALIZING")); Recover(service);
        Check(service.Orders[0].status == "FINALIZING" && ApiRequestUtility.Requests[ApiRequestUtility.Requests.Count - 1].body == "{\"authorized\":true}",
            "early SDK callback retained through restart and matched to server-owned order");
        Reply(Order("55", "DELIVERED")); Recover(service);
        Check(!service.Orders[0].resourcesRefreshed && service.Orders[0].status == "DELIVERED", "delivery requests server inventory refresh");
        service.MarkResourcesRefreshed("55", "DELIVERED"); service.RefreshOrders(); Reply(Order("55", "REFUNDED")); Recover(service);
        Check(!service.Orders[0].resourcesRefreshed && service.Orders[0].status == "REFUNDED", "refund invalidates previous resource snapshot");
        GameSession.PlayerId = 43; Call(service, "ReconcileSession"); Check(service.Orders.Count == 0, "another backend player never inherits orders");
        GameSession.PlayerId = 42; GameSession.SteamEnvironment = "PRODUCTION"; Call(service, "ReconcileSession"); Check(service.Orders.Count == 0, "production never recovers sandbox orders");
        GameSession.SteamEnvironment = "SANDBOX";

        PlayerPrefs.Values.Clear(); service = Service(); Reply(catalog); Run(service.LoadCatalog()); service.Buy(product, 8, "SANDBOX");
        Reply(null, 409); Recover(service);
        Check(service.Catalog == null && service.Orders[0].status == "REJECTED", "409 invalidates quote without changing original request");
        Reply(Catalog(Product("USD", 200))); Run(service.LoadCatalog()); service.Buy(Product("USD", 200), 8, "SANDBOX");
        Check(service.Orders.Count == 2 && service.Orders[0].request.requestId != service.Orders[1].request.requestId
            && service.Orders[0].request.expectedAmount == 100, "reconfirmed price uses new UUID and preserves old quote");

        var book = new SteamPurchaseBook { playerId = 42, appId = 123, environment = "SANDBOX", steamId = GameSession.SteamId };
        for (int index = 0; index < 3; index++) book.orders.Add(new SteamPurchaseRecord { orderId = (100 + index).ToString(), status = "AWAITING_AUTH" });
        Check(book.PendingCount == 3, "three unfinished orders include awaiting authorization");
        Check(!book.AcceptAuthorization(123, "other-user", "100", true), "callback from another Steam user rejected");
        Check(!book.AcceptOrder(book.orders[0], new SteamPaymentOrder { orderId = "100", status = "DELIVERED", appId = 999 }), "foreign order identity rejected");

        PlayerPrefs.Values.Clear(); service = Service(); Reply(catalog); Run(service.LoadCatalog()); PlayerPrefs.FailSave = true;
        before = ApiRequestUtility.Requests.Count; service.Buy(product, 8, "SANDBOX");
        Check(service.Orders.Count == 0 && ApiRequestUtility.Requests.Count == before && !service.CanBuy, "storage failure prevents creating an untracked purchase");
        PlayerPrefs.FailSave = false;
        adapter.SteamId = "76561198000000002"; Call(bridge, "Update");
        Check(!GameSession.IsAuthenticated, "Steam user change clears backend session");
        Check(ApiRequestUtility.Responses.Count == 0, "all scripted network responses consumed");
        Console.WriteLine("Steam payment checks passed: " + checks);
    }
}
