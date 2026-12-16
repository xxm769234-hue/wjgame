using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

public partial class GameBoot
{
    private Button steamLoginButton;
    private bool lastLoginWasSteam;
    private string steamLoginUser;
    private uint steamLoginAppId;
    private string steamLoginEnvironment;
    private bool channelRefreshRunning;
    private bool steamLoginRunning;

    private void InitializeChannelButtons()
    {
        if (SteamPlatformBridge.IsSupported && weChatButton != null)
        {
            steamLoginButton = Instantiate(weChatButton, weChatButton.transform.parent, false);
            steamLoginButton.name = "SteamLoginButton";
            steamLoginButton.onClick = new Button.ButtonClickedEvent();
            TMPro.TMP_Text label = steamLoginButton.GetComponentInChildren<TMPro.TMP_Text>(true);
            if (label != null) label.text = "Steam 登录";
            UnityEngine.UI.Text legacyLabel = steamLoginButton.GetComponentInChildren<UnityEngine.UI.Text>(true);
            if (legacyLabel != null) legacyLabel.text = "Steam 登录";
            LoginCanvasStyle.ApplyDialogButton(steamLoginButton, false);
            steamLoginButton.onClick.AddListener(TrySteamLogin);
        }
        ClientChannelAccess.Changed += ApplyChannelAvailability;
        ApplyChannelAvailability();
    }

    private IEnumerator InitializeLoginChannels()
    {
        channelRefreshRunning = true;
        yield return ClientChannelAccess.RefreshNow();
        string channel = ApiRuntimeConfig.GetConfiguredClientChannel();
        if (ClientChannelAccess.SteamLoginAllowed && !ClientChannelAccess.LegacyLoginAllowed) channel = "STEAM";
        yield return LoadClientRuntimePolicy(channel);
        channelRefreshRunning = false;
        ApplyChannelAvailability();
        if (ClientChannelAccess.RequiresChannelDirectory && ClientChannelAccess.Current == null)
            ShowError(ClientChannelAccess.Error);
    }

    private void ApplyChannelAvailability()
    {
        bool ready = !requestRunning && !runtimePolicyBlocked && !steamLoginRunning && !channelRefreshRunning;
        bool legacy = ready && ClientChannelAccess.LegacyLoginAllowed;
        if (loginButton != null) loginButton.interactable = legacy;
        if (registerButton != null) registerButton.interactable = legacy;
        if (weChatButton != null)
        {
            weChatButton.gameObject.SetActive(WeChatPlatformBridge.IsAvailable);
            Transform shadow = weChatButton.transform.parent.Find(weChatButton.name + "Shadow");
            if (shadow != null) shadow.gameObject.SetActive(WeChatPlatformBridge.IsAvailable || ClientChannelAccess.SteamLoginAllowed);
            weChatButton.interactable = legacy && WeChatPlatformBridge.IsAvailable;
        }
        if (steamLoginButton != null)
        {
            steamLoginButton.gameObject.SetActive(ClientChannelAccess.SteamLoginAllowed);
            steamLoginButton.interactable = ready && ClientChannelAccess.SteamLoginAllowed;
        }
    }

    private bool CanUseLegacyLogin()
    {
        if (steamLoginRunning || channelRefreshRunning || requestRunning) return false;
        if (ClientChannelAccess.LegacyLoginAllowed) return true;
        ShowError(ClientChannelAccess.Current == null ? ClientChannelAccess.Error : "原有登录入口暂未开放");
        ClientChannelAccess.Refresh();
        return false;
    }

    private void TrySteamLogin()
    {
        if (requestRunning || steamLoginRunning || channelRefreshRunning || runtimePolicyBlocked || !ValidatePrivacyConsentForAuthentication()) return;
        if (!ClientChannelAccess.SteamLoginAllowed)
        {
            ShowError("Steam 登录暂未开放");
            ClientChannelAccess.Refresh();
            return;
        }
        lastLoginWasSteam = true;
        lastLoginWasWeChat = false;
        StartCoroutine(LoginWithSteam());
    }

    private IEnumerator LoginWithSteam()
    {
        steamLoginRunning = true;
        try { yield return LoginWithSteamCore(); }
        finally
        {
            steamLoginRunning = false;
            SteamPlatformBridge.CancelActiveTicket();
            if (string.IsNullOrEmpty(complianceToken)) ApiRuntimeConfig.LoginChannelOverride = null;
            ApplyChannelAvailability();
        }
    }

    private IEnumerator LoginWithSteamCore()
    {
        SetBusyState(true, "正在连接 Steam...");
        yield return ClientChannelAccess.RefreshNow();
        if (!ClientChannelAccess.SteamLoginAllowed)
        {
            SetBusyState(false, "Steam 登录暂未开放");
            yield break;
        }
        yield return LoadClientRuntimePolicy("STEAM");
        if (runtimePolicyBlocked || !ValidatePrivacyConsentForAuthentication()) yield break;
        SetBusyState(true, "正在获取 Steam 登录凭证...");
        ClientChannelSnapshot channels = ClientChannelAccess.Current;
        SteamPlatformBridge platform = SteamPlatformBridge.EnsureInstance();
        if (!platform.Initialize(channels.steamAppId, out string initializationError))
        {
            SetBusyState(false, initializationError);
            yield break;
        }
        steamLoginUser = platform.SteamId;
        steamLoginAppId = channels.steamAppId;
        steamLoginEnvironment = channels.steamEnvironment;
        try
        {
            string ticket = null;
            string ticketError = null;
            yield return platform.GetWebApiTicket(channels.steamTicketIdentity, (value, error) => { ticket = value; ticketError = error; });
            if (string.IsNullOrEmpty(ticket) || !IsSteamLoginIdentityCurrent())
            {
                SetBusyState(false, ticketError ?? "Steam 账号已变化，请重新登录");
                yield break;
            }
            SteamLoginRequest payload = new SteamLoginRequest
            {
                ticket = ticket, privacyAgreed = true, policyVersion = currentPolicyVersion,
                requestId = Guid.NewGuid().ToString("D"), clientVersion = Application.version
            };
            yield return SendAuthRequest("/user/steam-login", JsonUtility.ToJson(payload));
        }
        finally
        {
            platform.CancelTicket();
        }
    }

    private bool IsSteamLoginIdentityCurrent()
    {
        SteamPlatformBridge platform = SteamPlatformBridge.EnsureInstance();
        return platform.IsLoggedOn && platform.SteamId == steamLoginUser && platform.AppId == steamLoginAppId;
    }

    private void OnApplicationFocus(bool focused)
    {
        if (focused && !requestRunning && !channelRefreshRunning && !runtimePolicyBlocked)
            StartCoroutine(InitializeLoginChannels());
    }

    private void OnDestroy()
    {
        ClientChannelAccess.Changed -= ApplyChannelAvailability;
        if (lastLoginWasSteam) SteamPlatformBridge.CancelActiveTicket();
    }

    [Serializable]
    private sealed class SteamLoginRequest
    {
        public string ticket;
        public bool privacyAgreed;
        public string policyVersion;
        public string requestId;
        public string clientVersion;
    }
}
