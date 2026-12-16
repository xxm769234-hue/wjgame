using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Networking;

public sealed class ClientChannelAccess : MonoBehaviour
{
    private static ClientChannelAccess instance;
    private bool loading;
    public static ClientChannelSnapshot Current { get; private set; }
    public static string Error { get; private set; } = "正在读取登录与支付渠道";
    public static event Action Changed;
    public static bool RequiresChannelDirectory
    {
        get
        {
#if UNITY_WEBGL || BOOKDREAM_DIRECT_PC
            return false;
#else
            return true;
#endif
        }
    }
    public static bool LegacyLoginAllowed => !RequiresChannelDirectory || (Current != null && Current.legacyLoginEnabled);
    public static bool SteamLoginAllowed => RequiresChannelDirectory && Current != null && Current.steamLoginEnabled && SteamPlatformBridge.IsSupported;
    public static bool PaymentAllowed => !RequiresChannelDirectory ? !GameSession.IsSteamSession : Current != null && (GameSession.IsSteamSession
        ? Current.steamPaymentEnabled && Current.steamAppId == GameSession.SteamAppId
            && Current.steamEnvironment == GameSession.SteamEnvironment
        : Current.legacyPaymentEnabled);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        instance = null;
        Current = null;
        Changed = null;
        Error = "正在读取登录与支付渠道";
    }

    public static ClientChannelAccess EnsureInstance()
    {
        if (instance != null) return instance;
        instance = new GameObject("Client Channels").AddComponent<ClientChannelAccess>();
        DontDestroyOnLoad(instance.gameObject);
        return instance;
    }

    public static IEnumerator RefreshNow()
    {
        if (!RequiresChannelDirectory) yield break;
        ClientChannelAccess owner = EnsureInstance();
        if (owner.loading)
        {
            while (owner != null && owner.loading) yield return null;
            yield break;
        }
        yield return owner.Load();
    }

    public static void Refresh()
    {
        if (!RequiresChannelDirectory) return;
        ClientChannelAccess owner = EnsureInstance();
        if (!owner.loading) owner.StartCoroutine(owner.Load());
    }

    private IEnumerator Load()
    {
        if (!RequiresChannelDirectory) yield break;
        loading = true;
        try
        {
            if (!ApiRequestUtility.TryCreateGet("/client/channels", false, out UnityWebRequest request, out string error))
            {
                Current = null;
                Error = error;
                yield break;
            }
            using (request)
            {
                yield return request.SendWebRequest();
                ClientChannelEnvelope response = null;
                try { response = JsonUtility.FromJson<ClientChannelEnvelope>(request.downloadHandler.text); }
                catch (ArgumentException) { }
                Current = request.result == UnityWebRequest.Result.Success && response != null && response.code == 200
                    && response.data != null && response.data.configVersion > 0 ? response.data : null;
                Error = Current == null ? ApiRequestUtility.GetErrorMessage(request, "渠道状态暂不可用，请稍后刷新") : string.Empty;
                if (Current != null && Current.steamAppId > 0 && SteamPlatformBridge.IsSupported)
                    SteamPlatformBridge.EnsureInstance().Initialize(Current.steamAppId, out _);
            }
        }
        finally
        {
            loading = false;
            Changed?.Invoke();
        }
    }

    private void OnApplicationFocus(bool focused)
    {
        if (focused) Refresh();
    }

    private void OnApplicationPause(bool paused)
    {
        if (!paused) Refresh();
    }
}

[Serializable]
public sealed class ClientChannelSnapshot
{
    public long configVersion;
    public bool legacyLoginEnabled;
    public bool steamLoginEnabled;
    public bool legacyPaymentEnabled;
    public bool steamPaymentEnabled;
    public uint steamAppId;
    public string steamEnvironment;
    public string steamTicketIdentity;
}

[Serializable]
public sealed class ClientChannelEnvelope
{
    public int code;
    public string message;
    public ClientChannelSnapshot data;
}
