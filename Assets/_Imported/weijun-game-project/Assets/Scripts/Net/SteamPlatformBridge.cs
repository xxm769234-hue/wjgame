using System;
using System.Collections;
using UnityEngine;

public interface ISteamClientAdapter
{
    bool Initialize(uint appId, out string error);
    bool IsLoggedOn { get; }
    bool OverlayEnabled { get; }
    string SteamId { get; }
    uint AppId { get; }
    event Action<uint, byte[], int, bool> TicketCompleted;
    event Action<uint, string, bool> PurchaseAuthorized;
    uint RequestTicket(string identity);
    void CancelTicket(uint handle);
    void RunCallbacks();
    void Shutdown();
}

public sealed class SteamPlatformBridge : MonoBehaviour
{
    private static SteamPlatformBridge instance;
    private ISteamClientAdapter adapter;
    private uint pendingTicket;
    private string completedTicket;
    private bool ticketFinished;
    private bool initialized;
    public static event Action<uint, string, bool> PurchaseAuthorized;
    public bool IsLoggedOn => initialized && adapter.IsLoggedOn;
    public bool OverlayEnabled => IsLoggedOn && adapter.OverlayEnabled;
    public string SteamId => IsLoggedOn ? adapter.SteamId : string.Empty;
    public uint AppId => initialized ? adapter.AppId : 0;
    public static bool IsSupported
    {
        get
        {
#if UNITY_STANDALONE_WIN && !DISABLESTEAMWORKS
            return true;
#else
            return false;
#endif
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        instance = null;
        PurchaseAuthorized = null;
    }

    public static SteamPlatformBridge EnsureInstance()
    {
        if (instance != null) return instance;
        instance = new GameObject("Steam Platform").AddComponent<SteamPlatformBridge>();
        DontDestroyOnLoad(instance.gameObject);
        return instance;
    }

    public bool Initialize(uint expectedAppId, out string error)
    {
        error = "请通过 Windows Steam 客户端启动游戏";
        if (!IsSupported || expectedAppId == 0) return false;
        if (initialized)
        {
            bool matches = adapter.AppId == expectedAppId && adapter.IsLoggedOn;
            error = matches ? string.Empty : "Steam 应用或登录账号与当前游戏不匹配";
            return matches;
        }
        try
        {
            if (adapter == null)
            {
                Type implementation = Type.GetType("SteamWindowsAdapter, BookDream.SteamWindows");
                if (implementation == null) return false;
                adapter = (ISteamClientAdapter)Activator.CreateInstance(implementation);
                adapter.TicketCompleted += OnTicketCompleted;
                adapter.PurchaseAuthorized += (appId, orderId, authorized) => PurchaseAuthorized?.Invoke(appId, orderId, authorized);
            }
            initialized = adapter.Initialize(expectedAppId, out error);
            if (!initialized) adapter.Shutdown();
            return initialized && adapter.IsLoggedOn;
        }
        catch (Exception)
        {
            try { adapter?.Shutdown(); } catch (Exception) { }
            initialized = false;
            error = "Steam 初始化失败，请检查 Steam 客户端与游戏安装";
            return false;
        }
    }

    public IEnumerator GetWebApiTicket(string identity, Action<string, string> completed)
    {
        CancelTicket();
        if (!IsLoggedOn || string.IsNullOrWhiteSpace(identity))
        {
            completed(null, "Steam 登录状态或票据配置不可用");
            yield break;
        }
        string requestedUser = SteamId;
        ticketFinished = false;
        completedTicket = null;
        pendingTicket = adapter.RequestTicket(identity);
        float deadline = Time.realtimeSinceStartup + 20f;
        while (pendingTicket != 0 && !ticketFinished && Time.realtimeSinceStartup < deadline
            && IsLoggedOn && SteamId == requestedUser) yield return null;
        if (!ticketFinished || string.IsNullOrEmpty(completedTicket) || SteamId != requestedUser)
        {
            CancelTicket();
            completed(null, "Steam 票据获取失败，请重新登录");
            yield break;
        }
        string ticket = completedTicket;
        completedTicket = null;
        completed(ticket, null);
    }

    private void OnTicketCompleted(uint handle, byte[] bytes, int length, bool success)
    {
        if (handle != pendingTicket || pendingTicket == 0) return;
        ticketFinished = true;
        completedTicket = success && bytes != null && length > 0 && length <= bytes.Length
            ? BitConverter.ToString(bytes, 0, length).Replace("-", string.Empty) : null;
    }

    public void CancelTicket()
    {
        if (initialized && pendingTicket != 0) adapter.CancelTicket(pendingTicket);
        pendingTicket = 0;
        completedTicket = null;
    }

    public static void CancelActiveTicket()
    {
        if (instance != null) instance.CancelTicket();
    }

    public bool MatchesSession()
    {
        return GameSession.IsSteamSession && IsLoggedOn && SteamId == GameSession.SteamId && AppId == GameSession.SteamAppId;
    }

    private void Update()
    {
        if (!initialized) return;
        adapter.RunCallbacks();
        if (GameSession.IsSteamSession && !MatchesSession())
        {
            CancelTicket();
            GameSession.Clear();
            PlayerPrefs.SetString("ComplianceBlockedMessage", "Steam 账号已变化，请重新登录");
            GameContent.LoadScene("Launch");
        }
    }

    private void OnDestroy()
    {
        CancelTicket();
        if (initialized) adapter.Shutdown();
        initialized = false;
        if (instance == this) instance = null;
    }
}
