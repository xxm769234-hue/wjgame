using System;
using System.Globalization;
using Steamworks;
using UnityEngine.Scripting;

[Preserve]
public sealed class SteamWindowsAdapter : ISteamClientAdapter
{
    private bool initialized;
    private Callback<GetTicketForWebApiResponse_t> ticketCallback;
    private Callback<MicroTxnAuthorizationResponse_t> paymentCallback;
    public event Action<uint, byte[], int, bool> TicketCompleted;
    public event Action<uint, string, bool> PurchaseAuthorized;
    public bool IsLoggedOn => initialized && SteamUser.BLoggedOn();
    public bool OverlayEnabled => initialized && SteamUtils.IsOverlayEnabled();
    public string SteamId => IsLoggedOn ? SteamUser.GetSteamID().m_SteamID.ToString(CultureInfo.InvariantCulture) : string.Empty;
    public uint AppId => initialized ? SteamUtils.GetAppID().m_AppId : 0;

    public bool Initialize(uint expectedAppId, out string error)
    {
        error = string.Empty;
        if (!initialized)
        {
            if (!SteamAPI.Init())
            {
                error = "Steam 尚未就绪，请通过 Steam 客户端启动游戏";
                return false;
            }
            initialized = true;
            ticketCallback = Callback<GetTicketForWebApiResponse_t>.Create(OnTicket);
            paymentCallback = Callback<MicroTxnAuthorizationResponse_t>.Create(OnPayment);
        }
        if (AppId != expectedAppId || !IsLoggedOn)
        {
            error = "Steam 应用或登录账号与当前游戏不匹配";
            return false;
        }
        return true;
    }

    private void OnTicket(GetTicketForWebApiResponse_t response)
    {
        TicketCompleted?.Invoke(response.m_hAuthTicket.m_HAuthTicket, response.m_rgubTicket,
            response.m_cubTicket, response.m_eResult == EResult.k_EResultOK);
    }

    private void OnPayment(MicroTxnAuthorizationResponse_t response)
    {
        PurchaseAuthorized?.Invoke(response.m_unAppID, response.m_ulOrderID.ToString(CultureInfo.InvariantCulture), response.m_bAuthorized != 0);
    }

    public uint RequestTicket(string identity) => SteamUser.GetAuthTicketForWebApi(identity).m_HAuthTicket;
    public void CancelTicket(uint handle) => SteamUser.CancelAuthTicket(new HAuthTicket(handle));
    public void RunCallbacks() => SteamAPI.RunCallbacks();

    public void Shutdown()
    {
        ticketCallback?.Dispose();
        paymentCallback?.Dispose();
        if (initialized) SteamAPI.Shutdown();
        initialized = false;
    }
}
