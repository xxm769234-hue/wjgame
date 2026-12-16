using System;
using System.Collections;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

public sealed class SteamPaymentService : MonoBehaviour
{
    private static SteamPaymentService instance;
    private SteamPurchaseBook book;
    private string ownerToken;
    private string storageKey;
    private int sessionRevision;
    private bool busy;
    private bool recoveryRequested;
    private bool storageInvalid;
    private float nextRecovery;
    private string sessionOwner;
    private float retryAfter;
    public SteamProductCatalog Catalog { get; private set; }
    public string Message { get; private set; } = string.Empty;
    public bool Busy => busy;
    public bool CanBuy => !busy && !storageInvalid && Time.unscaledTime >= retryAfter && IsCurrentSession() && ClientChannelAccess.PaymentAllowed
        && Catalog != null && book.PendingCount < 3 && !book.HasUnknownPurchase;
    public IReadOnlyList<SteamPurchaseRecord> Orders => book == null ? Array.Empty<SteamPurchaseRecord>() : book.orders;
    public event Action Changed;

    public static SteamPaymentService EnsureInstance()
    {
        if (instance != null) return instance;
        instance = new GameObject("Steam Payments").AddComponent<SteamPaymentService>();
        DontDestroyOnLoad(instance.gameObject);
        instance.ReconcileSession();
        return instance;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => instance = null;

    private void OnEnable() => SteamPlatformBridge.PurchaseAuthorized += OnAuthorization;
    private void OnDisable() => SteamPlatformBridge.PurchaseAuthorized -= OnAuthorization;

    private void Update()
    {
        ReconcileSession();
        if (!IsCurrentSession() || busy || storageInvalid || Time.unscaledTime < nextRecovery || Time.unscaledTime < retryAfter) return;
        if (recoveryRequested || book.PendingCount > 0) StartCoroutine(Recover());
    }

    private void ReconcileSession()
    {
        bool authenticated = GameSession.IsAuthenticated && GameSession.IsSteamSession;
        string identity = authenticated ? GameSession.Token + ":" + GameSession.PlayerId + ":" + GameSession.SteamAppId
            + ":" + GameSession.SteamEnvironment + ":" + GameSession.SteamId : string.Empty;
        if (identity == sessionOwner) return;
        sessionOwner = identity;
        if (authenticated && book != null && ownerToken == GameSession.Token
            && book.Matches(GameSession.PlayerId, GameSession.SteamAppId, GameSession.SteamEnvironment, GameSession.SteamId)) return;
        if (!authenticated && book == null) return;
        sessionRevision++;
        book = null;
        Catalog = null;
        ownerToken = null;
        storageKey = null;
        storageInvalid = false;
        Message = string.Empty;
        retryAfter = 0f;
        if (!authenticated) { Changed?.Invoke(); return; }
        ownerToken = GameSession.Token;
        SteamPlatformBridge.EnsureInstance().Initialize(GameSession.SteamAppId, out _);
        string endpoint = ApiRuntimeConfig.TryGetBaseUrl(out string baseUrl, out _) ? baseUrl : string.Empty;
        using (SHA256 hash = SHA256.Create())
            storageKey = "Steam.Payment.v1." + BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(endpoint))).Replace("-", "")
                + "." + GameSession.PlayerId + "." + GameSession.SteamAppId + "." + GameSession.SteamEnvironment + "." + GameSession.SteamId;
        string saved = PlayerPrefs.GetString(storageKey, string.Empty);
        if (!string.IsNullOrEmpty(saved))
        {
            try { book = JsonUtility.FromJson<SteamPurchaseBook>(saved); }
            catch (ArgumentException) { }
            storageInvalid = book == null || !book.Matches(GameSession.PlayerId, GameSession.SteamAppId, GameSession.SteamEnvironment, GameSession.SteamId)
                || book.orders == null || book.orders.Exists(record => record == null || record.request == null
                    || !Guid.TryParseExact(record.request.requestId, "D", out _)
                    || !string.IsNullOrEmpty(record.orderId) && !SteamPaymentRules.IsOrderId(record.orderId));
            if (book != null && book.earlyAuthorizations == null) book.earlyAuthorizations = new List<SteamAuthorizationNotice>();
            if (book != null && book.earlyAuthorizations.Exists(notice => notice == null || !SteamPaymentRules.IsOrderId(notice.orderId))) storageInvalid = true;
        }
        if (storageInvalid)
        {
            book = null;
            Message = "本机支付记录暂时无法读取，请联系客服核对后再购买";
            Changed?.Invoke();
            return;
        }
        if (book == null) book = new SteamPurchaseBook
        {
            playerId = GameSession.PlayerId, appId = GameSession.SteamAppId,
            environment = GameSession.SteamEnvironment, steamId = GameSession.SteamId
        };
        recoveryRequested = true;
        nextRecovery = Time.unscaledTime;
        Changed?.Invoke();
    }

    private bool IsCurrentSession()
    {
        return book != null && GameSession.IsAuthenticated && GameSession.IsSteamSession && ownerToken == GameSession.Token
            && book.Matches(GameSession.PlayerId, GameSession.SteamAppId, GameSession.SteamEnvironment, GameSession.SteamId)
            && SteamPlatformBridge.EnsureInstance().MatchesSession();
    }

    public IEnumerator LoadCatalog()
    {
        ReconcileSession();
        while (busy) yield return null;
        if (Time.unscaledTime < retryAfter) { SetMessage("服务暂忙，请稍后刷新；已有订单将自动恢复查询"); yield break; }
        if (!IsCurrentSession()) { SetMessage("请通过 Steam 重新登录后查看商品"); yield break; }
        busy = true;
        int revision = sessionRevision;
        try
        {
            Catalog = null;
            yield return ClientChannelAccess.RefreshNow();
            if (!IsCurrentSession() || revision != sessionRevision) yield break;
            if (!ClientChannelAccess.PaymentAllowed)
            {
                SetMessage("Steam 新购买暂未开放，已有订单仍可查询");
                yield break;
            }
            if (!ApiRequestUtility.TryCreateGetWithToken("/steam/payment/products", ownerToken, out UnityWebRequest request, out string error))
            { SetMessage(error); yield break; }
            using (request)
            {
                yield return request.SendWebRequest();
                if (!IsCurrentSession() || revision != sessionRevision) yield break;
                SteamCatalogEnvelope response = Parse<SteamCatalogEnvelope>(request);
                if (!Succeeded(request, response == null ? 0 : response.code) || response.data == null
                    || response.data.configVersion <= 0 || response.data.environment != book.environment
                    || string.IsNullOrEmpty(response.data.currency) || response.data.products == null)
                { HandleFailure(request, response == null ? 0 : response.code); yield break; }
                Catalog = response.data;
                SetMessage(Catalog.products.Length == 0 ? "当前币种暂未开放购买"
                    : book.environment == "SANDBOX" ? "Steam 沙箱测试，默认不发放真实奖励" : "使用 Steam 钱包购买");
            }
        }
        finally { busy = false; Changed?.Invoke(); }
    }

    public void Buy(SteamPaymentProduct product, long quotedVersion, string quotedEnvironment)
    {
        ReconcileSession();
        if (Time.unscaledTime < retryAfter || !CanBuy || Catalog.configVersion != quotedVersion || Catalog.environment != quotedEnvironment || !Catalog.Contains(product))
        { SetMessage("报价或支付状态已变化，请刷新商品并重新确认"); return; }
        if (!SteamPlatformBridge.EnsureInstance().OverlayEnabled)
        { SetMessage("Steam 浮层不可用，请在 Steam 中启用游戏内浮层后重试"); return; }
        SteamPurchaseRecord record = new SteamPurchaseRecord
        {
            status = "INIT_PENDING",
            request = new SteamOrderCreateRequest
            {
                requestId = Guid.NewGuid().ToString("D"), productCode = product.productCode, currency = product.currency,
                expectedAmount = product.amount, configVersion = Catalog.configVersion,
                language = Application.systemLanguage == SystemLanguage.Chinese || Application.systemLanguage == SystemLanguage.ChineseSimplified
                    || Application.systemLanguage == SystemLanguage.ChineseTraditional ? "zh" : "en"
            }
        };
        book.orders.Add(record);
        if (!Save())
        {
            book.orders.Remove(record);
            SetMessage("无法保存购买记录，请检查本机存储后重试");
            return;
        }
        recoveryRequested = true;
        nextRecovery = 0f;
        SetMessage("订单处理中，请勿重复购买");
    }

    public void RefreshOrders()
    {
        ReconcileSession();
        recoveryRequested = true;
        nextRecovery = 0f;
    }

    private IEnumerator Recover()
    {
        busy = true;
        bool refreshAll = recoveryRequested;
        recoveryRequested = false;
        int revision = sessionRevision;
        try
        {
            foreach (SteamPurchaseRecord record in book.orders.ToArray())
            {
                if (!IsCurrentSession() || sessionRevision != revision) yield break;
                if (record.status == "REJECTED") continue;
                if (!refreshAll && SteamPaymentRules.IsSettled(record.status)) continue;
                bool create = string.IsNullOrEmpty(record.orderId);
                if (create && SteamPaymentRules.IsSettled(record.status)) continue;
                UnityWebRequest request;
                string error;
                bool ready = create
                    ? ApiRequestUtility.TryCreateJsonRequestWithToken("/steam/payment/orders", "POST", JsonUtility.ToJson(record.request), ownerToken, out request, out error)
                    : ApiRequestUtility.TryCreateGetWithToken("/steam/payment/orders/" + Uri.EscapeDataString(record.orderId), ownerToken, out request, out error);
                if (!ready) { SetMessage(error); yield break; }
                using (request)
                {
                    if (create) ApiRequestUtility.SetIdempotencyKey(request, record.request.requestId);
                    yield return request.SendWebRequest();
                    if (!IsCurrentSession() || sessionRevision != revision) yield break;
                    SteamOrderEnvelope response = Parse<SteamOrderEnvelope>(request);
                    int code = response == null ? 0 : response.code;
                    if (Succeeded(request, code) && book.AcceptOrder(record, response.data))
                    {
                        Save();
                        SetMessage(SteamPaymentRules.StatusText(record.status));
                    }
                    else
                    {
                        bool definitive = request.responseCode == 400 || request.responseCode == 403 || request.responseCode == 409
                            || code == 400 || code == 403 || code == 409;
                        if (create && definitive) { record.status = "REJECTED"; Save(); }
                        HandleFailure(request, code);
                        yield break;
                    }
                }
                if (record.authorizationPending && !SteamPaymentRules.IsSettled(record.status))
                    yield return SubmitAuthorization(record, revision);
            }
        }
        finally
        {
            busy = false;
            nextRecovery = Mathf.Max(retryAfter, recoveryRequested ? Time.unscaledTime : Time.unscaledTime + 10f);
            Changed?.Invoke();
        }
    }

    private IEnumerator SubmitAuthorization(SteamPurchaseRecord record, int revision)
    {
        bool submittedAuthorization = record.authorized;
        if (!ApiRequestUtility.TryCreateJsonRequestWithToken("/steam/payment/orders/" + Uri.EscapeDataString(record.orderId) + "/authorization",
            "POST", submittedAuthorization ? "{\"authorized\":true}" : "{\"authorized\":false}", ownerToken,
            out UnityWebRequest request, out string error)) { SetMessage(error); yield break; }
        using (request)
        {
            yield return request.SendWebRequest();
            if (!IsCurrentSession() || sessionRevision != revision) yield break;
            SteamOrderEnvelope response = Parse<SteamOrderEnvelope>(request);
            int code = response == null ? 0 : response.code;
            if (Succeeded(request, code))
            {
                if (record.authorized == submittedAuthorization) record.authorizationPending = false;
                book.AcceptOrder(record, response.data);
                Save();
                SetMessage(SteamPaymentRules.StatusText(record.status));
            }
            else HandleFailure(request, code);
        }
    }

    private void OnAuthorization(uint appId, string orderId, bool authorized)
    {
        if (!IsCurrentSession() || appId != book.appId || !SteamPaymentRules.IsOrderId(orderId)) return;
        if (!book.RememberAuthorization(appId, SteamPlatformBridge.EnsureInstance().SteamId, orderId, authorized)) return;
        Save();
        recoveryRequested = true;
        nextRecovery = 0f;
    }

    public void MarkResourcesRefreshed(string orderId, string expectedStatus)
    {
        if (!IsCurrentSession()) return;
        SteamPurchaseRecord record = book.FindOrder(orderId);
        if (record == null || record.status != expectedStatus) return;
        record.resourcesRefreshed = true;
        Save();
    }

    private bool Save()
    {
        if (!IsCurrentSession() || string.IsNullOrEmpty(storageKey) || storageInvalid) return false;
        try
        {
            PlayerPrefs.SetString(storageKey, JsonUtility.ToJson(book));
            PlayerPrefs.Save();
            return true;
        }
        catch (Exception)
        {
            storageInvalid = true;
            Message = "购买记录无法保存，请检查本机存储后重新登录";
            return false;
        }
    }

    private void SetMessage(string message)
    {
        Message = message;
        Changed?.Invoke();
    }

    private void HandleFailure(UnityWebRequest request, int code)
    {
        if (request.responseCode == 429 || code == 429 || request.responseCode == 503 || code == 503)
        {
            float seconds = 30f;
            if (float.TryParse(request.GetResponseHeader("Retry-After"), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out float delay) && delay > seconds) seconds = Mathf.Min(delay, 3600f);
            retryAfter = Time.unscaledTime + seconds;
        }
        if (request.responseCode == 401 || code == 401)
        {
            GameSession.Clear();
            PlayerPrefs.SetString("ComplianceBlockedMessage", "Steam 会话已失效，请重新登录");
            GameContent.LoadScene("Launch");
            return;
        }
        if (request.responseCode == 409 || code == 409)
        {
            Catalog = null;
            SetMessage("报价已变化，请刷新商品并重新确认，原购买不会重复创建");
        }
        else if (request.responseCode == 403 || code == 403) SetMessage("当前账号暂不能购买，请检查实名、初始角色选择或账号限制；已有订单仍可查询");
        else if (request.responseCode == 429 || code == 429) SetMessage("购买请求过多，请先处理已有订单，稍后重试");
        else if (request.responseCode == 503 || code == 503) SetMessage("Steam 支付暂不可用，已有订单将继续查询");
        else SetMessage(ApiRequestUtility.GetErrorMessage(request, "支付结果暂未确认，请查询订单，勿重复购买"));
    }

    private static bool Succeeded(UnityWebRequest request, int code) => request.result == UnityWebRequest.Result.Success && code == 200;
    private static T Parse<T>(UnityWebRequest request) where T : class
    {
        try { return JsonUtility.FromJson<T>(request.downloadHandler.text); }
        catch (ArgumentException) { return null; }
    }

    private void OnApplicationFocus(bool focused)
    {
        if (focused) RefreshOrders();
    }

    private void OnApplicationPause(bool paused)
    {
        if (!paused) RefreshOrders();
    }

    [Serializable]
    private sealed class SteamCatalogEnvelope
    {
        public int code;
        public string message;
        public SteamProductCatalog data;
    }

    [Serializable]
    private sealed class SteamOrderEnvelope
    {
        public int code;
        public string message;
        public SteamPaymentOrder data;
    }
}
