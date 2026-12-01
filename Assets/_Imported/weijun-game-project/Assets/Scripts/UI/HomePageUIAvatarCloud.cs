using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;

public partial class HomePageUI
{
    private AvatarOptionsData avatarOptions;
    private readonly List<AvatarPresetOption> systemAvatarOptions = new List<AvatarPresetOption>();
    private bool avatarChoicesLoading;
    private int avatarSelectionPlayerId;
    private string avatarSelectionToken;
    private PendingAvatarUpload pendingAvatarUpload;

    private bool CanChangeAvatar => avatarOptions != null && avatarOptions.enabled && !avatarMutationRunning && HasAuthSession();

    private IEnumerator RefreshAvatarChoices()
    {
        if (avatarChoicesLoading || !HasAuthSession()) yield break;
        avatarChoicesLoading = true;
        avatarOptions = null;
        systemAvatarOptions.Clear();
        int playerId = GameSession.PlayerId;
        string token = GameSession.Token;
        RefreshAvatarChoiceControls();
        try
        {
            using (UnityWebRequest request = CreateAuthorizedGet("/user/avatar/options"))
            {
                if (request == null) { RefreshProfileAvatarPanel(requestCreationError); yield break; }
                yield return request.SendWebRequest();
                if (!IsAvatarSessionCurrent(playerId, token) || HandleUnauthorizedResponse(request)) yield break;
                AvatarOptionsEnvelope response = ParseJson<AvatarOptionsEnvelope>(request.downloadHandler.text);
                if (request.result != UnityWebRequest.Result.Success || response == null || response.code != 200 || response.data == null)
                {
                    RefreshProfileAvatarPanel(ApiRequestUtility.GetErrorMessage(request, "头像选项读取失败"));
                    yield break;
                }
                avatarOptions = response.data;
            }
            using (UnityWebRequest request = CreateAuthorizedGet("/user/avatar/system"))
            {
                if (request == null) { RefreshProfileAvatarPanel(requestCreationError); yield break; }
                yield return request.SendWebRequest();
                if (!IsAvatarSessionCurrent(playerId, token) || HandleUnauthorizedResponse(request)) yield break;
                SystemAvatarEnvelope response = ParseJson<SystemAvatarEnvelope>(request.downloadHandler.text);
                if (request.result == UnityWebRequest.Result.Success && response != null && response.code == 200 && response.data != null)
                    foreach (SystemAvatarData entry in response.data)
                        if (entry != null && !string.IsNullOrWhiteSpace(entry.avatarCode))
                            systemAvatarOptions.Add(new AvatarPresetOption
                            {
                                avatarCode = entry.avatarCode,
                                displayName = entry.displayName,
                                avatarUrl = entry.avatarUrl,
                                isSystem = true,
                                enabled = true
                            });
                else RefreshProfileAvatarPanel(ApiRequestUtility.GetErrorMessage(request, "系统头像列表暂不可用"));
            }
            yield return RefreshPresetAvatarCatalog(false);
        }
        finally
        {
            avatarChoicesLoading = false;
            if (IsAvatarSessionCurrent(playerId, token)) RefreshAvatarChoiceControls();
        }
    }

    private void RefreshAvatarChoiceControls()
    {
        if (avatarPresetPickerObject == null) return;
        Transform root = avatarPresetPickerObject.transform;
        BuildPresetAvatarOptions(root);
        string title = avatarChoicesLoading ? "正在读取头像选项…"
            : avatarOptions == null ? "头像选项暂不可用"
            : !avatarOptions.enabled ? "头像更换暂未开放"
            : avatarOptions.dailyUpdateLimit > 0 ? "选择头像 · 每日最多更换 " + avatarOptions.dailyUpdateLimit + " 次" : "选择头像";
        SetSceneText(root, "ProfileAvatarPickerTitle", title);
        Button wechat = FindSceneComponent<Button>(root, "ProfileWechatAvatarButton");
        if (wechat != null) wechat.interactable = CanChangeAvatar && avatarOptions.wechatEnabled && WeChatPlatformBridge.SupportsAvatarSelection;
        Button reset = FindSceneComponent<Button>(root, "ProfileDefaultAvatarButton");
        if (reset != null) reset.interactable = HasAuthSession() && !avatarMutationRunning;
        Button retry = FindSceneComponent<Button>(root, "ProfileRetryAvatarButton");
        if (retry != null)
        {
            retry.gameObject.SetActive(pendingAvatarUpload != null);
            retry.interactable = !avatarMutationRunning && pendingAvatarUpload != null
                && IsAvatarSessionCurrent(pendingAvatarUpload.playerId, pendingAvatarUpload.token);
        }
    }

    private void ConfigureCloudAvatarPicker(Transform card, RectTransform content)
    {
        var viewport = new GameObject("ProfileAvatarViewport", typeof(RectTransform), typeof(RectMask2D), typeof(ScrollRect)).GetComponent<RectTransform>();
        viewport.SetParent(card, false);
        SetRect(viewport, Vector2.zero, Vector2.one, new Vector2(.5f, .5f), new Vector2(0f, -10f), new Vector2(-140f, -250f));
        content.SetParent(viewport, false);
        content.anchorMin = new Vector2(0f, 1f);
        content.anchorMax = Vector2.one;
        content.pivot = new Vector2(.5f, 1f);
        content.anchoredPosition = Vector2.zero;
        content.sizeDelta = Vector2.zero;
        var fitter = content.gameObject.AddComponent<ContentSizeFitter>();
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        var scroll = viewport.GetComponent<ScrollRect>();
        scroll.viewport = viewport;
        scroll.content = content;
        scroll.horizontal = false;
        scroll.vertical = true;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 32f;
        Button reset = CreateButton(card, "ProfileDefaultAvatarButton", "恢复默认", Color.white, Color.white);
        SetRect(reset.GetComponent<RectTransform>(), new Vector2(.5f, 0f), new Vector2(.5f, 0f), new Vector2(.5f, 0f), new Vector2(110f, 48f), new Vector2(200f, 52f));
        ApplyPresentationButton(reset, false, 23f);
        BindSceneButton(reset, () => StartCoroutine(ResetCurrentAvatar()));
        Button retry = CreateButton(card, "ProfileRetryAvatarButton", "重试上次上传", Color.white, Color.white);
        SetRect(retry.GetComponent<RectTransform>(), new Vector2(.5f, 0f), new Vector2(.5f, 0f), new Vector2(.5f, 0f), new Vector2(0f, 8f), new Vector2(240f, 34f));
        ApplyPresentationButton(retry, false, 18f);
        BindSceneButton(retry, RetryAvatarUpload);
        retry.gameObject.SetActive(false);
    }

    private static bool IsAvatarSessionCurrent(int playerId, string token) => GameSession.IsAuthenticated
        && GameSession.PlayerId == playerId && GameSession.Token == token;

    private void RetryAvatarUpload()
    {
        if (avatarMutationRunning || pendingAvatarUpload == null) return;
        if (!IsAvatarSessionCurrent(pendingAvatarUpload.playerId, pendingAvatarUpload.token)) { pendingAvatarUpload = null; return; }
        avatarMutationRunning = true;
        HidePresetAvatarPicker();
        StartCoroutine(UploadPendingAvatar());
    }

    private IEnumerator UploadPendingAvatar()
    {
        PendingAvatarUpload upload = pendingAvatarUpload;
        if (upload == null || !IsAvatarSessionCurrent(upload.playerId, upload.token)) { avatarMutationRunning = false; yield break; }
        if (!ApiRuntimeConfig.TryBuildUrl("/user/avatar/wechat", out string url, out string error))
        {
            avatarMutationRunning = false;
            RefreshProfileAvatarPanel(error);
            yield break;
        }
        var sections = new List<IMultipartFormSection>
        {
            new MultipartFormFileSection("file", upload.bytes, upload.fileName, upload.mimeType),
            new MultipartFormDataSection("requestId", upload.requestId),
            new MultipartFormDataSection("expectedVersion", upload.expectedVersion.ToString(CultureInfo.InvariantCulture))
        };
        byte[] boundary = UnityWebRequest.GenerateBoundary();
        using (var request = new UnityWebRequest(url, UnityWebRequest.kHttpVerbPOST))
        {
            request.uploadHandler = new UploadHandlerRaw(UnityWebRequest.SerializeFormSections(sections, boundary));
            request.downloadHandler = new DownloadHandlerBuffer();
            request.timeout = 20;
            request.SetRequestHeader("Authorization", "Bearer " + upload.token);
            request.SetRequestHeader("X-Client-Channel", ApiRuntimeConfig.GetClientChannel());
            request.SetRequestHeader("X-Client-Version-Code", ApiRuntimeConfig.GetClientVersionCode().ToString(CultureInfo.InvariantCulture));
            request.SetRequestHeader("Content-Type", "multipart/form-data; boundary=" + Encoding.UTF8.GetString(boundary));
            yield return request.SendWebRequest();
            if (!IsAvatarSessionCurrent(upload.playerId, upload.token)) { pendingAvatarUpload = null; avatarMutationRunning = false; yield break; }
            AvatarApiResponse response = ParseJson<AvatarApiResponse>(request.downloadHandler.text);
            if (request.result != UnityWebRequest.Result.Success || response == null || response.code != 200 || response.data == null)
            {
                if (request.responseCode > 0 && request.responseCode < 500) pendingAvatarUpload = null;
                yield return HandleAvatarMutationFailure(request, response);
                yield break;
            }
            pendingAvatarUpload = null;
            SaveCurrentAvatarState(response.data.avatarUrl, response.data.avatarSource, response.data.avatarCode,
                response.data.avatarVersion, response.data.avatarUpdatedTime);
        }
        avatarMutationRunning = false;
        RefreshProfileAvatarPanel("头像更新成功");
    }

    private IEnumerator HandleAvatarMutationFailure(UnityWebRequest request, BasicApiResponse response)
    {
        avatarMutationRunning = false;
        if (HandleUnauthorizedResponse(request)) yield break;
        int code = response != null ? response.code : (int)request.responseCode;
        if (request.responseCode == 409 || code == 409)
        {
            yield return RefreshAvatarVersion();
            RefreshProfileAvatarPanel("头像已在其他操作中更新，请重新选择");
        }
        else if (request.responseCode == 429 || code == 429)
            RefreshProfileAvatarPanel(response != null && !string.IsNullOrWhiteSpace(response.message) ? response.message : "今日头像更换次数已用完或操作繁忙，请稍后再试");
        else if (request.responseCode == 503 || code == 503)
            RefreshProfileAvatarPanel("头像服务暂不可用，请稍后再试");
        else RefreshProfileAvatarPanel(pendingAvatarUpload != null
            ? "上传结果暂未确认，可在头像面板重试上次上传"
            : ApiRequestUtility.GetErrorMessage(request, "头像更新失败"));
        RefreshAvatarChoiceControls();
    }

    private IEnumerator RefreshAvatarVersion()
    {
        int playerId = GameSession.PlayerId;
        string token = GameSession.Token;
        using (UnityWebRequest request = CreateAuthorizedGet("/user/me"))
        {
            if (request == null) yield break;
            yield return request.SendWebRequest();
            if (!IsAvatarSessionCurrent(playerId, token) || HandleUnauthorizedResponse(request)) yield break;
            AvatarApiResponse response = ParseJson<AvatarApiResponse>(request.downloadHandler.text);
            if (request.result == UnityWebRequest.Result.Success && response != null && response.code == 200 && response.data != null)
                SaveCurrentAvatarState(response.data.avatarUrl, response.data.avatarSource, response.data.avatarCode,
                    response.data.avatarVersion, response.data.avatarUpdatedTime);
        }
    }

    [Serializable]
    private sealed class AvatarOptionsEnvelope : BasicApiResponse { public AvatarOptionsData data; }
    [Serializable]
    private sealed class AvatarOptionsData
    {
        public bool enabled;
        public bool wechatEnabled;
        public int dailyUpdateLimit;
    }
    [Serializable]
    private sealed class SystemAvatarEnvelope : BasicApiResponse { public SystemAvatarData[] data; }
    [Serializable]
    private sealed class SystemAvatarData
    {
        public string avatarCode;
        public string displayName;
        public string avatarUrl;
    }
    private sealed class PendingAvatarUpload
    {
        public int playerId;
        public string token;
        public string requestId;
        public long expectedVersion;
        public byte[] bytes;
        public string fileName;
        public string mimeType;
    }
}
