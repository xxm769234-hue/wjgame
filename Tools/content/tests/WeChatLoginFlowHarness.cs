using System;
using System.Collections;
using System.Collections.Generic;

// Only the UI, platform and HTTP boundaries are stubbed. The login entry,
// callbacks, busy state and request guard are extracted from GameBoot.cs.
public class Control { public bool interactable; public string text = ""; }
public static class Time { public static float realtimeSinceStartup = 1f; }
public static class Debug { public static void Log(object v) {} public static void LogWarning(object v) {} }
public static class Application { public static string version = "test"; }
public static class JsonUtility { public static object Last; public static string ToJson(object v) { Last = v; return "{}"; } }
public static class WeChatPlatformBridge
{
    public static bool IsAvailable = true;
    public static int LoginCalls, PrivacyCalls;
    public static void RequestPrivacyAuthorization(GameBoot b) { PrivacyCalls++; }
    public static void RequestLogin(GameBoot b) { LoginCalls++; }
}
public class GameBoot
{
    private bool requestRunning, authRequestRunning, runtimePolicyBlocked, lastLoginWasWeChat, lastLoginWasSteam;
    private bool CanUseLegacyLogin() { return true; }
    private void ApplyChannelAvailability() {}
    private bool waitingForManagementConsent, waitingForWeChatPrivacyAuthorization, waitingForWeChatLoginCode;
    private bool pendingCancellationRecovery;
    private float weChatLoginStartedAt;
    private string privacyConsentRequestId, currentPolicyVersion = "policy-v1", cancellationRecoveryRequestId;
    private Control accountInput = new Control(), nicknameInput = new Control(), passwordInput = new Control();
    private Control rememberToggle, startGameButton, loginDialogCloseButton, loginButton, registerButton;
    private Control weChatButton, privacyConsentToggle, privacyPolicyButton;
    private int MutedTextColor, ErrorColor;
    public bool Consent = true, ReleaseBackend, FailBackend;
    public int BackendRequests, ManagementRequests;
    public string LastPath, Status;
    private readonly List<Stack<IEnumerator>> routines = new List<Stack<IEnumerator>>();
    private bool ValidatePrivacyConsentForAuthentication() { return Consent; }
    private string NewRequestId() { return "request-id"; }
    private void ShowError(string message) { Status = message; }
    private void SetStatus(string message, int color) { Status = message; }
    private IEnumerator SendPrivacyConsent() { waitingForManagementConsent = false; ManagementRequests++; yield break; }
    private IEnumerator SendAuthRequestCore(string path, string json)
    {
        BackendRequests++; LastPath = path; SetBusyState(true, "backend");
        while (!ReleaseBackend) yield return null;
        SetBusyState(!FailBackend, FailBackend ? "failed" : "home");
    }
    private void StartCoroutine(IEnumerator routine)
    {
        var stack = new Stack<IEnumerator>(); stack.Push(routine);
        routines.Add(stack); Pump(stack);
    }
    private void Pump(Stack<IEnumerator> stack)
    {
        while (stack.Count > 0)
        {
            var current = stack.Peek();
            if (!current.MoveNext()) { (current as IDisposable)?.Dispose(); stack.Pop(); continue; }
            var nested = current.Current as IEnumerator;
            if (nested != null) { stack.Push(nested); continue; }
            break;
        }
    }
    private void Tick() { foreach (var stack in routines) Pump(stack); }

    /* GAMEBOOT_METHODS */

    private static int checks;
    private static void Check(bool value, string label)
    {
        if (!value) throw new Exception(label);
        checks++; Console.WriteLine("PASS " + label);
    }
    private static GameBoot Begin()
    {
        var boot = new GameBoot(); boot.TryWeChatLogin(); boot.OnWeChatPrivacyAuthorized(); return boot;
    }
    public static int Main()
    {
        try
        {
            var boot = Begin();
            Check(boot.requestRunning, "UI stays busy while obtaining the WeChat code");
            boot.OnWeChatLoginCodeReceived("test-code");
            Check(boot.BackendRequests == 1 && boot.LastPath == "/user/wx-login", "busy UI hands code to backend exactly once");
            var payload = (WeChatLoginRequest)JsonUtility.Last;
            Check(payload.privacyAuthorized && payload.privacyPolicyVersion == "policy-v1" && payload.code == "test-code", "privacy consent and code preserved");
            Check(!payload.recoverCancellation && !(payload is WeChatRecoveryLoginRequest), "ordinary login excludes the optional recovery UUID field");
            int loginCalls = WeChatPlatformBridge.LoginCalls;
            boot.OnWeChatLoginCodeReceived("duplicate"); boot.OnWeChatPrivacyAuthorized(); boot.OnWeChatLoginFailed("late");
            boot.TryWeChatLogin(); boot.StartCoroutine(boot.SendAuthRequest("/user/login", "{}"));
            Check(boot.BackendRequests == 1 && boot.requestRunning && WeChatPlatformBridge.LoginCalls == loginCalls, "duplicate clicks and callbacks cannot submit or unlock an active login");
            boot.ReleaseBackend = true; boot.FailBackend = true; boot.Tick();
            Check(!boot.authRequestRunning && !boot.requestRunning, "backend failure releases request and UI locks");
            boot.ReleaseBackend = false; boot.TryWeChatLogin(); boot.OnWeChatPrivacyAuthorized(); boot.OnWeChatLoginCodeReceived("retry");
            Check(boot.BackendRequests == 2, "retry starts a fresh backend request");
            boot.ReleaseBackend = true; boot.FailBackend = false; boot.Tick();
            Check(!boot.authRequestRunning && boot.requestRunning && boot.Status == "home", "successful backend handoff keeps UI busy for home loading");

            var denied = new GameBoot { Consent = false }; denied.TryWeChatLogin(); denied.OnWeChatLoginCodeReceived("unsolicited");
            Check(denied.BackendRequests == 0 && !denied.requestRunning, "consent is still required and unsolicited code ignored");
            var privacy = new GameBoot(); privacy.TryWeChatLogin(); privacy.OnWeChatPrivacyAuthorizationFailed("denied"); privacy.OnWeChatPrivacyAuthorized();
            Check(!privacy.requestRunning && !privacy.waitingForWeChatLoginCode, "privacy failure unlocks UI without starting login");
            var empty = Begin(); empty.OnWeChatLoginCodeReceived("");
            Check(!empty.requestRunning && empty.BackendRequests == 0, "empty code unlocks UI without a backend call");
            var timeout = Begin(); timeout.OnWeChatLoginFailed("timeout"); timeout.OnWeChatLoginCodeReceived("late");
            Check(!timeout.requestRunning && timeout.BackendRequests == 0, "platform failure unlocks UI and ignores late code");
            timeout.TryWeChatLogin(); timeout.OnWeChatPrivacyAuthorized(); timeout.OnWeChatLoginCodeReceived("retry");
            Check(timeout.BackendRequests == 1, "platform timeout can be retried");
            var management = new GameBoot { waitingForManagementConsent = true }; management.OnWeChatPrivacyAuthorized(); management.OnWeChatPrivacyAuthorized();
            Check(management.ManagementRequests == 1 && management.BackendRequests == 0, "management privacy callback cannot start login");
            var invalidRecovery = Begin(); invalidRecovery.pendingCancellationRecovery = true; invalidRecovery.cancellationRecoveryRequestId = "";
            invalidRecovery.OnWeChatLoginCodeReceived("test");
            Check(!invalidRecovery.requestRunning && invalidRecovery.BackendRequests == 0, "recovery without a valid UUID is rejected locally");
            var recovery = Begin(); recovery.pendingCancellationRecovery = true; recovery.cancellationRecoveryRequestId = "9c5790c5-e3a8-4f9a-ae53-eb09183de3a8";
            recovery.OnWeChatLoginCodeReceived("test");
            var recoveryPayload = JsonUtility.Last as WeChatRecoveryLoginRequest;
            Check(recovery.BackendRequests == 1 && recoveryPayload != null && recoveryPayload.recoverCancellation && recoveryPayload.cancellationRecoveryRequestId == recovery.cancellationRecoveryRequestId, "explicit recovery preserves its independent UUID");
            var account = new GameBoot(); account.StartCoroutine(account.SendAuthRequest("/user/login", "{}"));
            Check(account.BackendRequests == 1 && account.LastPath == "/user/login", "account login still starts normally");
            var cancelled = Begin(); cancelled.OnWeChatLoginCodeReceived("test");
            foreach (var stack in cancelled.routines) while (stack.Count > 0) (stack.Pop() as IDisposable)?.Dispose();
            Check(!cancelled.authRequestRunning, "disposing login coroutine releases auth lock");
            Console.WriteLine("Login flow checks passed: " + checks); return 0;
        }
        catch (Exception error) { Console.Error.WriteLine(error.Message); return 1; }
    }
}
