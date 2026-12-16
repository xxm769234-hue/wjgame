using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;
using Text = TMPro.TMP_Text;
using InputField = TMPro.TMP_InputField;
using LegacyText = UnityEngine.UI.Text;

public partial class HomePageUI
{

    private GameObject accountProfilePanelObject;
    private GameObject friendsPanelObject;
    private ServerDailyGiftStatus serverDailyGiftStatus;
    private bool profileRefreshRunning;
    private bool profileNicknamePolicyLoading;
    private bool profileNicknameSaving;
    private bool profileNicknameEditing;
    private bool profileSwitchLoginConfirmation;
    private bool profileCancellationStatusLoading;
    private bool profileCancellationRequestRunning;
    private bool profileCancellationConfirmation;
    private bool profileCancellationStatusLoaded;
    private bool profileComplianceStatusLoading;
    private bool profileComplianceStatusLoaded;
    private bool friendDeleteConfirmation;
    private bool friendsOnlineOnly;
    private int friendsPageIndex;
    private string friendsSearchQuery = string.Empty;
    private string selectedFriendId = string.Empty;
    private string friendsStatusMessage = string.Empty;
    private bool serverFriendsLoading;
    private bool serverFriendMutationRunning;
    private NicknamePolicyData profileNicknamePolicy;
    private string profileNicknamePolicyStatus = string.Empty;
    private ProfileCancellationData profileCancellationStatus;
    private string profileCancellationStatusMessage = string.Empty;
    private ProfileComplianceData profileComplianceStatus;
    private string profileComplianceStatusMessage = string.Empty;
    private string profileCancellationRequestId = string.Empty;
    private string profileCancellationRecoveryRequestId = string.Empty;

    private void ShowAccountProfilePanel()
    {
        HideFriendsPanel();
        HidePanelsBehindSocialOverlay();

        HomePageScenePanel panel = OpenRegisteredScenePanel(HomePageScenePanelType.AccountProfile);
        if (panel == null)
        {
            SetLeftContent("个人信息", BuildAccountProfileFallbackText(), "个人档案暂时无法打开");
            return;
        }

        accountProfilePanelObject = panel.gameObject;
        profileNicknameEditing = false;
        profileSwitchLoginConfirmation = false;
        profileCancellationConfirmation = false;
        profileCancellationStatusLoading = false;
        profileCancellationRequestRunning = false;
        profileCancellationStatusLoaded = false;
        profileCancellationStatus = null;
        profileCancellationStatusMessage = string.Empty;
        profileComplianceStatusLoading = false;
        profileComplianceStatusLoaded = false;
        profileComplianceStatus = null;
        profileComplianceStatusMessage = string.Empty;
        RefreshAccountProfileScenePanel(panel.PanelRoot, string.Empty);
        if (HasAuthSession())
        {
            StartCoroutine(RefreshCurrentUserProfile(panel.PanelRoot));
        }
        SetStatus("已打开个人档案");
    }

    private void RefreshAccountProfileScenePanel(Transform root, string status)
    {
        if (root == null)
        {
            return;
        }

        EnsureAccountProfileTextMeshPro(root);

        string nickname = PlayerPrefs.GetString("PlayerNickname", "玩家");
        string identifier = GetCurrentProfileIdentifier();
        string username = PlayerPrefs.GetString("LoginUsername", string.Empty);
        bool isAuthenticated = HasAuthSession();

        SetSceneText(root, "ProfileTitle", "个人信息");
        SetSceneText(root, "ProfileModeBadge", "账号登录");
        SetSceneText(root, "ProfileAvatarInitial", GetNicknameInitial(nickname));
        SetSceneText(root, "ProfileIdentifier", $"玩家ID  {identifier}");
        SetSceneText(root, "ProfileAccount", $"登录账号  {(string.IsNullOrEmpty(username) ? "未设置" : username)}");
        SetSceneText(root, "ProfileLevel", $"领主等级  Lv.{PlayerPrefs.GetInt("PlayerLv", 1)}");
        RefreshProfileResourceSummary(root);
        SetSceneText(root, "ProfileSignStat", $"签到天数\n{PlayerPrefs.GetInt("DailySignDays", 0)} 天");
        SetSceneText(root, "ProfileFriendStat", $"好友数量\n{v37Friends.Count} 人");
        SetSceneText(root, "ProfileGrowthTitle", "旅途概览");
        SetSceneObjectActive(root, "ProfileSyncText", false);
        SetSceneText(root, "ProfileStatus", status);
        ConfigureProfileLayout(root);
        ConfigureProfileExperienceRow(root, isAuthenticated);
        SetSceneText(root, "ProfileNicknameHint", BuildProfileNicknameHint());
        ConfigureProfileAvatarControls(root, isAuthenticated, nickname);

        InputField nicknameInput = FindSceneComponent<InputField>(root, "ProfileNicknameInput");
        bool canEditNickname = isAuthenticated
            && profileNicknamePolicy != null
            && profileNicknamePolicy.enabled
            && profileNicknamePolicy.canChangeNow
            && !profileRefreshRunning
            && !profileNicknameSaving
            && !profileNicknamePolicyLoading;
        SetSceneText(root, "ProfileNicknameLabel", nickname);
        SetSceneObjectActive(root, "ProfileNicknameLabel", !profileNicknameEditing);
        SetSceneObjectActive(root, "ProfileNicknameInput", profileNicknameEditing);
        SetSceneObjectActive(root, "ProfileNicknameHint", profileNicknameEditing);
        if (nicknameInput != null)
        {
            // Background profile/status refreshes must not replace an unfinished nickname draft.
            if (!profileNicknameEditing)
            {
                nicknameInput.SetTextWithoutNotify(nickname);
            }
            if (nicknameInput.textViewport == null)
            {
                nicknameInput.textViewport = nicknameInput.transform as RectTransform;
            }
            TMP_Text placeholder = nicknameInput.placeholder as TMP_Text;
            if (placeholder != null)
            {
                placeholder.text = "请输入昵称";
            }
            nicknameInput.characterLimit = 12;
            nicknameInput.readOnly = !canEditNickname;
            nicknameInput.interactable = isAuthenticated && !profileRefreshRunning && !profileNicknameSaving && !profileNicknamePolicyLoading;
        }

        Button saveButton = FindSceneComponent<Button>(root, "ProfileSaveNicknameButton");
        if (saveButton != null)
        {
            saveButton.interactable = nicknameInput != null && (profileNicknameEditing
                ? canEditNickname
                : isAuthenticated && !profileRefreshRunning && !profileNicknameSaving && !profileNicknamePolicyLoading);
            SetSceneButtonText(saveButton, profileNicknameSaving ? "保存中..." : profileNicknameEditing ? "保存昵称" : "编辑资料");
            BindSceneButton(saveButton, () =>
            {
                if (profileNicknameEditing) TrySaveProfileNickname(root);
                else BeginEditProfileNickname(root);
            });
        }

        Button switchButton = FindSceneComponent<Button>(root, "ProfileSwitchLoginButton");
        SetSceneButtonText(switchButton, profileSwitchLoginConfirmation ? "确认切换账号" : "切换账号");
        BindSceneButton(switchButton, () => HandleProfileSwitchLogin(root));

        Button cancellationButton = FindSceneComponent<Button>(root, "ProfileCancelAccountButton");
        bool cancellationStateReady = isAuthenticated
            && profileCancellationStatusLoaded
            && !profileCancellationStatusLoading
            && !profileCancellationRequestRunning
            && !profileRefreshRunning;
        SetSceneButtonText(cancellationButton, GetProfileCancellationButtonText(isAuthenticated));
        if (cancellationButton != null)
        {
            cancellationButton.interactable = cancellationStateReady
                && !IsProfileCancellationCompleted()
                && (HasCancellableProfileCancellation() || CanApplyProfileCancellation());
        }
        BindSceneButton(cancellationButton, () => HandleProfileCancellation(root));
        Button copyButton = FindSceneComponent<Button>(root, "ProfileCopyIdButton");
        SetSceneButtonText(copyButton, "复制");
        BindSceneButton(copyButton, () => CopyProfileIdentifier(root));
        BindSceneButton(FindSceneComponent<Button>(root, "ProfileCloseButton"), HideAccountProfilePanel);
    }

    private void CopyProfileIdentifier(Transform root)
    {
        GUIUtility.systemCopyBuffer = GetCurrentProfileIdentifier();
        profileSwitchLoginConfirmation = false;
        RefreshAccountProfileScenePanel(root, "玩家ID已复制");
    }

    private void EnsureAccountProfileTextMeshPro(Transform root)
    {
        Transform nicknameInput = FindSceneTransform(root, "ProfileNicknameInput");
        TMP_FontAsset fontAsset = RuntimeFontAssetProvider.Resolve();

        LegacyText[] legacyLabels = root.GetComponentsInChildren<LegacyText>(true);
        for (int i = 0; i < legacyLabels.Length; i++)
        {
            LegacyText legacy = legacyLabels[i];
            if (legacy == null || (nicknameInput != null && (legacy.transform == nicknameInput || legacy.transform.IsChildOf(nicknameInput))))
            {
                continue;
            }

            GameObject target = legacy.gameObject;
            string value = legacy.text ?? string.Empty;
            int fontSize = legacy.fontSize;
            Color color = legacy.color;
            TextAnchor alignment = legacy.alignment;
            bool bestFit = legacy.resizeTextForBestFit;
            int minSize = legacy.resizeTextMinSize;
            int maxSize = legacy.resizeTextMaxSize;
            bool wrap = legacy.horizontalOverflow == HorizontalWrapMode.Wrap;
            bool overflow = legacy.verticalOverflow == VerticalWrapMode.Overflow;
            bool richText = legacy.supportRichText;
            bool raycastTarget = legacy.raycastTarget;
            FontStyle fontStyle = legacy.fontStyle;
            bool enabled = legacy.enabled;
            TextMeshProUGUI replacement = target.GetComponent<TextMeshProUGUI>();
            if (replacement == null)
            {
                UnityEngine.Object.DestroyImmediate(legacy);
                replacement = target.AddComponent<TextMeshProUGUI>();
            }
            else
            {
                UnityEngine.Object.DestroyImmediate(legacy);
            }

            if (replacement == null)
            {
                Debug.LogWarning("Unable to create TMP label for account profile text: " + target.name, target);
                continue;
            }

            TMP_FontAsset fallbackFontAsset = fontAsset != null ? fontAsset : TMP_Settings.defaultFontAsset;
            if (fallbackFontAsset != null)
            {
                replacement.font = fallbackFontAsset;
            }
            replacement.text = value;
            replacement.fontSize = Mathf.Max(1, fontSize);
            replacement.color = color;
            replacement.alignment = ConvertProfileTextAlignment(alignment);
            replacement.enableAutoSizing = bestFit;
            replacement.fontSizeMin = Mathf.Max(1, minSize);
            replacement.fontSizeMax = Mathf.Max(replacement.fontSizeMin, maxSize);
            replacement.enableWordWrapping = wrap;
            replacement.overflowMode = overflow
                ? TextOverflowModes.Overflow
                : TextOverflowModes.Truncate;
            replacement.richText = richText;
            replacement.raycastTarget = raycastTarget;
            replacement.fontStyle = ConvertProfileFontStyle(fontStyle);
            replacement.enabled = enabled;
        }
    }

    private void ConfigureProfileLayout(Transform root)
    {
        Transform panel = FindSceneTransform(root, "ProfilePanel");
        if (panel == null) return;

        PlaceReadableRect(panel, "ProfileIdentityCard", 218f, 173f, 1000f, 193f);
        PlaceReadableRect(panel, "ProfileAvatarBackground", 0f, 0f, 146f, 146f);
        PlaceReadableRect(panel, "ProfileLevel", 0f, 151f, 146f, 31f);
        PlaceReadableRect(panel, "ProfileNicknameLabel", 213f, 52f, 126f, 40f);
        PlaceReadableRect(panel, "ProfileNicknameInput", 213f, 52f, 126f, 40f);
        PlaceReadableRect(panel, "ProfileNicknameHint", 213f, 92f, 426f, 27f);
        PlaceReadableRect(panel, "ProfileSaveNicknameButton", 345f, 60f, 115f, 33f);
        PlaceReadableRect(panel, "ProfileIdentifier", 735f, 52f, 205f, 40f);
        PlaceReadableRect(panel, "ProfileCopyIdButton", 950f, 58f, 50f, 28f);
        PlaceReadableRect(panel, "ProfileDetailsCard", 430f, 297f, 815f, 89f);
        PlaceReadableRect(panel, "ProfileFooterDivider", 401f, 387f, 916f, 2f);
        PlaceReadableRect(panel, "ProfileVitalBar", 283f, 405f, 913f, 114f);
        PlaceReadableRect(panel, "ProfileSignStat", 290f, 548f, 446f, 98f);
        PlaceReadableRect(panel, "ProfileFriendStat", 750f, 548f, 336f, 98f);
        PlaceReadableRect(panel, "ProfileStatus", 365f, 652f, 760f, 36f);
        PlaceReadableRect(panel, "ProfileSwitchLoginButton", 503f, 698f, 150f, 76f);
        PlaceReadableRect(panel, "ProfileCancelAccountButton", 847f, 698f, 150f, 76f);
        SetSceneObjectActive(panel, "ProfileGrowthTitle", false);
        SetSceneObjectActive(panel, "ProfileExploreStatCard", false);

        TMP_Text identifier = FindSceneComponent<TMP_Text>(panel, "ProfileIdentifier");
        if (identifier != null)
        {
            identifier.fontSizeMin = 11f;
            identifier.fontSizeMax = 22f;
            float width = Mathf.Clamp(Mathf.Ceil(identifier.GetPreferredValues(identifier.text).x), 80f, 205f);
            PlaceReadableRect(panel, "ProfileIdentifier", 735f, 52f, width, 40f);
            PlaceReadableRect(panel, "ProfileCopyIdButton", 745f + width, 58f, 50f, 28f);
        }
        TMP_Text level = FindSceneComponent<TMP_Text>(panel, "ProfileLevel");
        if (level != null)
        {
            level.alignment = TextAlignmentOptions.Center;
            level.fontSizeMin = 13f;
            level.fontSizeMax = 22f;
        }
        ConfigureReadableButtonLabel(panel, "ProfileCopyIdButton", 17f);

        HomePageScenePanel scenePanel = panel.GetComponentInParent<HomePageScenePanel>();
        if (scenePanel != null)
        {
            foreach (string name in new[] { "ProfileAvatarBackground", "ProfileNicknameInput",
                "ProfileSaveNicknameButton", "ProfileCopyIdButton", "ProfileSwitchLoginButton", "ProfileCancelAccountButton" })
            {
                RectTransform control = FindSceneComponent<RectTransform>(panel, name);
                if (control != null) scenePanel.RememberControlPosition(control);
            }
        }

        foreach (string name in new[] { "ProfileSignStat", "ProfileFriendStat" })
        {
            TMP_Text stat = FindSceneComponent<TMP_Text>(panel, name);
            if (stat == null) continue;

            Image card = EnsureProfileCard(stat.transform.parent, name + "Background");
            SetRect(card.rectTransform, stat.rectTransform.anchorMin, stat.rectTransform.anchorMax,
                stat.rectTransform.pivot, stat.rectTransform.anchoredPosition, stat.rectTransform.sizeDelta);
            card.transform.SetSiblingIndex(Mathf.Min(card.transform.GetSiblingIndex(), stat.transform.GetSiblingIndex()));
            stat.alignment = TextAlignmentOptions.Center;
            stat.fontSizeMax = 26f;
        }
    }

    private Image EnsureProfileCard(Transform parent, string name)
    {
        Image card = parent.Find(name)?.GetComponent<Image>();
        if (card != null) return card;

        card = CreateImage(name, parent, new Color32(204, 170, 138, 58));
        card.sprite = GameContent.Load<Sprite>("IdleAdventureUI/RoundedPanel");
        card.type = card.sprite != null ? Image.Type.Sliced : Image.Type.Simple;
        card.raycastTarget = false;
        return card;
    }

    private void RefreshProfileResourceSummary(Transform root)
    {
        TMP_Text template = FindSceneComponent<TMP_Text>(root, "ProfileVital");
        if (template == null) return;
        template.gameObject.SetActive(false);

        SetProfileBalance(template, 0, "金币", "金币", PlayerPrefs.GetInt("Gold"));
        SetProfileBalance(template, 1, "体力", "体力", serverStaminaLoaded ? GetHomeStamina() : (int?)null);
        SetProfileBalance(template, 2, "万能彩墨", "彩墨", PlayerPrefs.GetInt("Crystal"));
    }

    private void SetProfileBalance(TMP_Text template, int column, string resourceName, string caption, int? amount)
    {
        Transform bar = template.transform.parent;
        string itemName = "ProfileBalance_" + resourceName;
        Image card = EnsureProfileCard(bar, itemName + "Card");
        PlaceReadableRect(bar, card.name, column * 308f, 0f, 297f, 114f);

        Image icon = card.transform.Find("Icon")?.GetComponent<Image>();
        if (icon == null)
        {
            icon = CreateImage("Icon", card.transform, Color.white);
            icon.sprite = LoadNewbieSignResourceSprite(GetResourceIconAssetPath(resourceName));
            icon.preserveAspect = true;
            icon.raycastTarget = false;
            PlaceReadableRect(card.transform, icon.name, 49f, 26f, 59f, 59f);
        }

        TMP_Text title = EnsurePresentationCaption(card.transform, "ResourceName", caption);
        ConfigureProfileBalanceLabel(title, template, 19f, 28f, 24f, PresentationSecondaryInk);

        string value = amount.HasValue ? amount.Value.ToString(CultureInfo.InvariantCulture) : "—";
        TMP_Text quantity = EnsurePresentationCaption(card.transform, "ResourceAmount", value);
        ConfigureProfileBalanceLabel(quantity, template, 51f, 46f, 31f, PresentationInk);
    }

    private void ConfigureProfileBalanceLabel(TMP_Text label, TMP_Text template, float top, float height,
        float fontSize, Color color)
    {
        if (template.font != null)
        {
            label.font = template.font;
            label.fontSharedMaterial = template.fontSharedMaterial;
        }

        label.gameObject.SetActive(true);
        label.enabled = true;
        SetRect(label.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(126f, -top), new Vector2(156f, height));
        label.margin = Vector4.zero;
        label.enableWordWrapping = false;
        label.enableAutoSizing = false;
        label.fontSize = fontSize;
        label.fontStyle = FontStyles.Bold;
        label.alignment = TextAlignmentOptions.MidlineLeft;
        label.overflowMode = TextOverflowModes.Overflow;
        label.color = color;
        label.raycastTarget = false;
    }

    private static TextAlignmentOptions ConvertProfileTextAlignment(TextAnchor alignment)
    {
        switch (alignment)
        {
            case TextAnchor.UpperLeft:
                return TextAlignmentOptions.TopLeft;
            case TextAnchor.UpperCenter:
                return TextAlignmentOptions.Top;
            case TextAnchor.UpperRight:
                return TextAlignmentOptions.TopRight;
            case TextAnchor.MiddleLeft:
                return TextAlignmentOptions.MidlineLeft;
            case TextAnchor.MiddleCenter:
                return TextAlignmentOptions.Center;
            case TextAnchor.MiddleRight:
                return TextAlignmentOptions.MidlineRight;
            case TextAnchor.LowerLeft:
                return TextAlignmentOptions.BottomLeft;
            case TextAnchor.LowerCenter:
                return TextAlignmentOptions.Bottom;
            case TextAnchor.LowerRight:
                return TextAlignmentOptions.BottomRight;
            default:
                return TextAlignmentOptions.TopLeft;
        }
    }

    private static FontStyles ConvertProfileFontStyle(FontStyle style)
    {
        switch (style)
        {
            case FontStyle.Bold:
                return FontStyles.Bold;
            case FontStyle.Italic:
                return FontStyles.Italic;
            case FontStyle.BoldAndItalic:
                return FontStyles.Bold | FontStyles.Italic;
            default:
                return FontStyles.Normal;
        }
    }

    private void HandleProfileSwitchLogin(Transform root)
    {
        if (!profileSwitchLoginConfirmation)
        {
            profileSwitchLoginConfirmation = true;
            RefreshAccountProfileScenePanel(root, "再次点击“确认切换账号”返回登录界面");
            return;
        }

        ReturnToLogin();
    }

    private IEnumerator RefreshProfileCancellationStatus(Transform root, string status)
    {
        if (root == null || !HasAuthSession() || profileCancellationStatusLoading)
        {
            yield break;
        }

        profileCancellationStatusLoading = true;
        profileCancellationStatusLoaded = false;
        RefreshAccountProfileScenePanel(root, status);

        UnityWebRequest request = CreateAuthorizedGet("/user/privacy/account-cancellation");
        if (request == null)
        {
            profileCancellationStatusLoading = false;
            profileCancellationStatusMessage = requestCreationError;
            RefreshAccountProfileScenePanel(root, requestCreationError);
            yield break;
        }

        using (request)
        {
            yield return request.SendWebRequest();

            if (HandleUnauthorizedResponse(request))
            {
                profileCancellationStatusLoading = false;
                profileCancellationStatusMessage = "登录状态已失效，请重新登录";
                yield break;
            }

            ProfileCancellationApiResponse response = ParseJson<ProfileCancellationApiResponse>(request.downloadHandler.text);
            if (HandleClosedAccountCancellationResponse(response))
            {
                yield break;
            }

            if (request.result != UnityWebRequest.Result.Success || response == null || response.code != 200 || response.data == null)
            {
                profileCancellationStatusLoading = false;
                profileCancellationStatusMessage = response == null
                    ? ApiRequestUtility.GetErrorMessage(request, "注销状态读取失败")
                    : GetApiError(response);
                RefreshAccountProfileScenePanel(root, profileCancellationStatusMessage);
                yield break;
            }

            profileCancellationStatus = response.data;
            profileCancellationStatusLoaded = true;
            profileCancellationStatusLoading = false;
            profileCancellationConfirmation = false;
            profileCancellationStatusMessage = string.Empty;
            SaveProfileAccountStatus(response.data.accountStatus);
            RefreshAccountProfileScenePanel(root, status);
        }
    }

    private IEnumerator RefreshProfileComplianceStatus(Transform root, string status)
    {
        if (root == null || !HasAuthSession() || profileComplianceStatusLoading)
        {
            yield break;
        }

        profileComplianceStatusLoading = true;
        profileComplianceStatusLoaded = false;
        profileComplianceStatus = null;
        profileComplianceStatusMessage = string.Empty;
        RefreshAccountProfileScenePanel(root, status);

        UnityWebRequest request = CreateAuthorizedGet("/anti-addiction/status");
        if (request == null)
        {
            profileComplianceStatusLoading = false;
            profileComplianceStatusMessage = requestCreationError;
            RefreshAccountProfileScenePanel(root, status);
            yield break;
        }

        using (request)
        {
            yield return request.SendWebRequest();

            if (HandleUnauthorizedResponse(request))
            {
                profileComplianceStatusLoading = false;
                profileComplianceStatusMessage = "登录状态已失效，请重新登录";
                yield break;
            }

            ProfileComplianceApiResponse response = ParseJson<ProfileComplianceApiResponse>(request.downloadHandler.text);
            if (request.result != UnityWebRequest.Result.Success || response == null || response.code != 200 || response.data == null)
            {
                profileComplianceStatusLoading = false;
                profileComplianceStatusLoaded = false;
                profileComplianceStatusMessage = response == null
                    ? ApiRequestUtility.GetErrorMessage(request, "实名及防沉迷状态读取失败")
                    : GetApiError(response);
                RefreshAccountProfileScenePanel(root, status);
                yield break;
            }

            profileComplianceStatus = response.data;
            profileComplianceStatusLoaded = true;
            profileComplianceStatusLoading = false;
            profileComplianceStatusMessage = string.Empty;
            RefreshAccountProfileScenePanel(root, status);
        }
    }

    private void HandleProfileCancellation(Transform root)
    {
        if (!HasAuthSession() || profileCancellationStatusLoading || profileCancellationRequestRunning)
        {
            return;
        }

        if (!profileCancellationStatusLoaded)
        {
            RefreshAccountProfileScenePanel(root, "正在查询注销进度，请稍候");
            StartCoroutine(RefreshProfileCancellationStatus(root, "正在读取账号注销状态..."));
            return;
        }

        if (IsProfileCancellationCompleted())
        {
            RefreshAccountProfileScenePanel(root, "账号已经完成注销，无法恢复");
            return;
        }

        if (HasCancellableProfileCancellation())
        {
            if (!profileCancellationConfirmation)
            {
                profileCancellationConfirmation = true;
                RefreshAccountProfileScenePanel(root, "再次点击“确认撤销注销”以恢复账号");
                return;
            }

            StartCoroutine(CancelProfileCancellation(root));
            return;
        }

        if (!CanApplyProfileCancellation())
        {
            RefreshAccountProfileScenePanel(root, "当前注销状态不可提交新申请，请刷新状态");
            return;
        }

        if (!profileCancellationConfirmation)
        {
            profileCancellationConfirmation = true;
            RefreshAccountProfileScenePanel(root, "再次点击“确认注销账号”提交申请");
            return;
        }

        StartCoroutine(ApplyProfileCancellation(root));
    }

    private IEnumerator ApplyProfileCancellation(Transform root)
    {
        profileCancellationRequestRunning = true;
        profileCancellationConfirmation = false;
        if (string.IsNullOrEmpty(profileCancellationRequestId))
        {
            profileCancellationRequestId = Guid.NewGuid().ToString("D").ToLowerInvariant();
        }

        RefreshAccountProfileScenePanel(root, "正在提交注销申请...");
        ProfileCancellationRequest payload = new ProfileCancellationRequest
        {
            requestId = profileCancellationRequestId
        };

        if (!TryCreateAuthorizedPost(
                "/user/privacy/account-cancellation",
                JsonUtility.ToJson(payload),
                out UnityWebRequest request,
                out string error))
        {
            profileCancellationRequestRunning = false;
            profileCancellationStatusMessage = error;
            RefreshAccountProfileScenePanel(root, error);
            yield break;
        }

        using (request)
        {
            yield return request.SendWebRequest();

            if (HandleUnauthorizedResponse(request))
            {
                profileCancellationRequestRunning = false;
                profileCancellationStatusMessage = "登录状态已失效，请重新登录";
                yield break;
            }

            ProfileCancellationApiResponse response = ParseJson<ProfileCancellationApiResponse>(request.downloadHandler.text);
            if (HandleClosedAccountCancellationResponse(response))
            {
                yield break;
            }

            if (request.result == UnityWebRequest.Result.Success && response != null && response.code == 200 && response.data != null)
            {
                profileCancellationStatus = response.data;
                profileCancellationStatusLoaded = true;
                profileCancellationRequestRunning = false;
                profileCancellationStatusMessage = string.Empty;
                SaveProfileAccountStatus(response.data.accountStatus);
                RefreshAccountProfileScenePanel(root, string.IsNullOrEmpty(response.message)
                    ? "注销申请已提交，账号进入冷静期"
                    : response.message);
                SetStatus("注销申请已提交，冷静期内可以撤销");
                yield break;
            }

            profileCancellationRequestRunning = false;
            profileCancellationStatusLoaded = false;
            string message = response == null
                ? ApiRequestUtility.GetErrorMessage(request, "申请账号注销失败")
                : GetApiError(response);
            profileCancellationStatusMessage = message;
            RefreshAccountProfileScenePanel(root, message);
            yield return RefreshProfileCancellationStatus(root, message);
        }
    }

    private IEnumerator CancelProfileCancellation(Transform root)
    {
        profileCancellationRequestRunning = true;
        profileCancellationConfirmation = false;
        if (string.IsNullOrEmpty(profileCancellationRecoveryRequestId))
        {
            profileCancellationRecoveryRequestId = Guid.NewGuid().ToString("D").ToLowerInvariant();
        }

        RefreshAccountProfileScenePanel(root, "正在撤销注销申请...");
        ProfileCancellationCancelRequest payload = new ProfileCancellationCancelRequest
        {
            requestId = profileCancellationRecoveryRequestId
        };

        if (!TryCreateAuthorizedPost(
                "/user/privacy/account-cancellation/cancel",
                JsonUtility.ToJson(payload),
                out UnityWebRequest request,
                out string error))
        {
            profileCancellationRequestRunning = false;
            profileCancellationStatusMessage = error;
            RefreshAccountProfileScenePanel(root, error);
            yield break;
        }

        using (request)
        {
            yield return request.SendWebRequest();

            if (HandleUnauthorizedResponse(request))
            {
                profileCancellationRequestRunning = false;
                profileCancellationStatusMessage = "登录状态已失效，请重新登录";
                yield break;
            }

            ProfileCancellationApiResponse response = ParseJson<ProfileCancellationApiResponse>(request.downloadHandler.text);
            if (HandleClosedAccountCancellationResponse(response))
            {
                yield break;
            }

            if (request.result == UnityWebRequest.Result.Success && response != null && response.code == 200 && response.data != null)
            {
                profileCancellationStatus = response.data;
                profileCancellationStatusLoaded = true;
                profileCancellationRequestRunning = false;
                profileCancellationRequestId = string.Empty;
                profileCancellationRecoveryRequestId = string.Empty;
                profileCancellationStatusMessage = string.Empty;
                SaveProfileAccountStatus(response.data.accountStatus);
                RefreshAccountProfileScenePanel(root, string.IsNullOrEmpty(response.message)
                    ? "注销申请已撤销，账号已恢复"
                    : response.message);
                SetStatus("注销申请已撤销，账号已恢复");
                yield break;
            }

            profileCancellationRequestRunning = false;
            profileCancellationStatusLoaded = false;
            string message = response == null
                ? ApiRequestUtility.GetErrorMessage(request, "撤销账号注销失败")
                : GetApiError(response);
            profileCancellationStatusMessage = message;
            RefreshAccountProfileScenePanel(root, message);
            yield return RefreshProfileCancellationStatus(root, message);
        }
    }

    private bool HasCancellableProfileCancellation()
    {
        return profileCancellationStatus != null && profileCancellationStatus.cancellable;
    }

    private bool CanApplyProfileCancellation()
    {
        if (profileCancellationStatus == null)
        {
            return false;
        }

        if (!string.IsNullOrEmpty(profileCancellationStatus.accountStatus)
            && !string.Equals(profileCancellationStatus.accountStatus, "ACTIVE", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return string.IsNullOrEmpty(profileCancellationStatus.cancellationStatus)
            || string.Equals(profileCancellationStatus.cancellationStatus, "CANCELLED", StringComparison.OrdinalIgnoreCase);
    }

    private bool HandleClosedAccountCancellationResponse(ProfileCancellationApiResponse response)
    {
        if (response == null || response.code != 7708)
        {
            return false;
        }

        profileCancellationStatusLoading = false;
        profileCancellationRequestRunning = false;
        profileCancellationStatusLoaded = false;
        profileCancellationStatus = null;
        ClearClosedAccountProfileState();
        ReturnToLogin();
        return true;
    }

    private void ClearClosedAccountProfileState()
    {
        int playerId = GameSession.PlayerId;
        GameSession.Clear();
        string[] accountStateKeys =
        {
            "LoginUsername",
            "PlayerNickname",
            "PlayerAvatarUrl",
            "PlayerAvatarSource",
            "PlayerAvatarCode",
            "PlayerAvatarVersion",
            "PlayerAvatarUpdatedTime",
            "AccountStatus",
            "AccountManagementOnly",
            "PrivacyConsentRequired",
            "PrivacyPolicyVersion",
            "PlayerTotalExperience",
            "PlayerLevelCurveRevision",
            "PlayerCurrentLevelExperience",
            "PlayerRequiredExperience",
            "PlayerExperienceProgressBps",
            "PlayerMaxLevel",
            "PlayerEconomyFrozen",
            "PlayerLv",
            "Gold",
            "Wood",
            "Stone",
            "Iron",
            "Crystal",
            "SoulCrystal"
        };

        for (int index = 0; index < accountStateKeys.Length; index++)
        {
            PlayerPrefs.DeleteKey(accountStateKeys[index]);
        }

        if (playerId > 0)
        {
            string avatarStateKeyPrefix = GetPlayerAvatarStateKeyPrefix(playerId);
            PlayerPrefs.DeleteKey(avatarStateKeyPrefix + "Code");
            PlayerPrefs.DeleteKey(avatarStateKeyPrefix + "Source");
            PlayerPrefs.DeleteKey(avatarStateKeyPrefix + "Version");
            PlayerPrefs.DeleteKey(avatarStateKeyPrefix + "UpdatedTime");
            PlayerPrefs.DeleteKey(avatarStateKeyPrefix + "HasState");
            avatarByPlayerId.Remove(playerId);
        }

        PlayerPrefs.Save();
    }

    private bool IsProfileCancellationCompleted()
    {
        return profileCancellationStatus != null
            && (string.Equals(profileCancellationStatus.cancellationStatus, "COMPLETED", StringComparison.OrdinalIgnoreCase)
                || string.Equals(profileCancellationStatus.accountStatus, "CLOSED", StringComparison.OrdinalIgnoreCase));
    }

    private string GetProfileCancellationButtonText(bool isAuthenticated)
    {
        if (!isAuthenticated)
        {
            return "账号注销";
        }

        if (profileCancellationStatusLoading)
        {
            return "查询中";
        }

        if (profileCancellationRequestRunning)
        {
            return "处理中...";
        }

        if (IsProfileCancellationCompleted())
        {
            return "账号已注销";
        }

        if (HasCancellableProfileCancellation())
        {
            return profileCancellationConfirmation ? "确认撤销注销" : "撤销注销";
        }

        if (CanApplyProfileCancellation())
        {
            return profileCancellationConfirmation ? "确认注销账号" : "注销账号";
        }

        string cancellationState = profileCancellationStatus == null ? string.Empty : profileCancellationStatus.cancellationStatus;
        return string.Equals(cancellationState, "PENDING", StringComparison.OrdinalIgnoreCase)
            || string.Equals(cancellationState, "PROCESSING", StringComparison.OrdinalIgnoreCase)
            ? "注销处理中" : "待确认";
    }

    private string BuildProfileCancellationStatus(bool isAuthenticated)
    {
        if (!isAuthenticated)
        {
            return "账号注销仅适用于已登录账号";
        }

        if (profileCancellationStatusLoading)
        {
            return "注销状态：查询中";
        }

        if (!profileCancellationStatusLoaded || profileCancellationStatus == null)
        {
            return "注销状态：待确认";
        }

        if (string.IsNullOrEmpty(profileCancellationStatus.cancellationStatus))
        {
            return "账号注销状态：未申请";
        }

        string state = profileCancellationStatus.cancellationStatus;
        if (string.Equals(state, "PENDING", StringComparison.OrdinalIgnoreCase)
            || string.Equals(state, "PROCESSING", StringComparison.OrdinalIgnoreCase))
        {
            string scheduledTime = string.IsNullOrEmpty(profileCancellationStatus.scheduledTime)
                ? string.Empty
                : "，冷静期截止：" + profileCancellationStatus.scheduledTime;
            return "账号注销状态：" + FrontendTextLocalization.DisplayStatus(state) + scheduledTime;
        }

        if (string.Equals(state, "CANCELLED", StringComparison.OrdinalIgnoreCase))
        {
            return "账号注销状态：已撤销，可重新申请";
        }

        if (string.Equals(state, "COMPLETED", StringComparison.OrdinalIgnoreCase))
        {
            return "账号注销状态：已完成，账号不可恢复";
        }

        return "账号注销状态：" + FrontendTextLocalization.DisplayStatus(state);
    }

    private string BuildProfileExperienceText(bool isAuthenticated)
    {
        if (!isAuthenticated)
        {
            return "经验详情\n请登录账号后查看";
        }

        long totalExperience = 0;
        long.TryParse(
            PlayerPrefs.GetString("PlayerTotalExperience", "0"),
            NumberStyles.Integer,
            CultureInfo.InvariantCulture,
            out totalExperience);

        int currentExperience = Mathf.Max(0, PlayerPrefs.GetInt("PlayerCurrentLevelExperience", 0));
        int requiredExperience = Mathf.Max(0, PlayerPrefs.GetInt("PlayerRequiredExperience", 0));
        bool maxLevel = PlayerPrefs.GetInt("PlayerMaxLevel", 0) == 1;
        if (maxLevel)
        {
            return "经验详情\n总经验：" + totalExperience.ToString("N0", CultureInfo.InvariantCulture) + "\n当前等级已达上限";
        }

        if (requiredExperience > 0)
        {
            int progressBps = Mathf.Clamp(PlayerPrefs.GetInt("PlayerExperienceProgressBps", 0), 0, 10000);
            int remainingExperience = Mathf.Max(0, requiredExperience - currentExperience);
            return "经验详情\n总经验：" + totalExperience.ToString("N0", CultureInfo.InvariantCulture)
                + "\n本级经验：" + currentExperience + "/" + requiredExperience
                + "  " + (progressBps / 100f).ToString("0.0", CultureInfo.InvariantCulture) + "%"
                + "，升级还需：" + remainingExperience;
        }

        return "经验详情\n总经验：" + totalExperience.ToString("N0", CultureInfo.InvariantCulture)
            + "\n本级经验：" + currentExperience;
    }

    private string BuildProfileAccountStatusText(bool isAuthenticated)
    {
        if (!isAuthenticated)
        {
            return "账号状态\n未登录";
        }

        string accountStatus = profileCancellationStatus != null
            && !string.IsNullOrEmpty(profileCancellationStatus.accountStatus)
            ? profileCancellationStatus.accountStatus
            : PlayerPrefs.GetString("AccountStatus", "UNKNOWN");
        bool managementOnly = PlayerPrefs.GetInt("AccountManagementOnly", 0) == 1;
        bool economyFrozen = PlayerPrefs.GetInt("PlayerEconomyFrozen", 0) == 1;
        string mode = managementOnly ? "\n仅可进行账号管理" : string.Empty;
        string economy = economyFrozen ? "\n交易状态：受限" : string.Empty;
        return "账号状态\n" + FrontendTextLocalization.DisplayStatus(accountStatus) + mode + economy;
    }

    private string BuildProfileCancellationDetailsText(bool isAuthenticated)
    {
        if (!isAuthenticated)
        {
            return "注销详情\n仅适用于已登录账号";
        }

        if (profileCancellationStatusLoading)
        {
            return "注销详情\n查询中";
        }

        if (!profileCancellationStatusLoaded || profileCancellationStatus == null)
        {
            return "注销详情\n" + (string.IsNullOrEmpty(profileCancellationStatusMessage)
                ? "待确认"
                : FrontendTextLocalization.NormalizePlayerMessage(profileCancellationStatusMessage));
        }

        string cancellationState = string.IsNullOrEmpty(profileCancellationStatus.cancellationStatus)
            ? "未申请"
            : FrontendTextLocalization.DisplayStatus(profileCancellationStatus.cancellationStatus);
        string requestedTime = string.IsNullOrEmpty(profileCancellationStatus.requestedTime)
            ? "未记录"
            : profileCancellationStatus.requestedTime;
        string scheduledTime = string.IsNullOrEmpty(profileCancellationStatus.scheduledTime)
            ? "未设置"
            : profileCancellationStatus.scheduledTime;
        return "注销详情\n状态：" + cancellationState
            + "  可撤销：" + (profileCancellationStatus.cancellable ? "是" : "否")
            + "\n申请时间：" + requestedTime + "\n冷静期截止：" + scheduledTime;
    }

    private string BuildProfileComplianceText(bool isAuthenticated)
    {
        if (!isAuthenticated)
        {
            return "实名/防沉迷\n仅适用于已登录账号";
        }

        if (profileComplianceStatusLoading)
        {
            return "实名/防沉迷\n查询中";
        }

        if (!profileComplianceStatusLoaded || profileComplianceStatus == null)
        {
            return "实名/防沉迷\n" + (string.IsNullOrEmpty(profileComplianceStatusMessage)
                ? "待确认"
                : FrontendTextLocalization.NormalizePlayerMessage(profileComplianceStatusMessage));
        }

        string verificationStatus = FrontendTextLocalization.DisplayStatus(profileComplianceStatus.verificationStatus);
        string ageGroup = FrontendTextLocalization.DisplayStatus(profileComplianceStatus.ageGroup);
        string access = profileComplianceStatus.gameAccessAllowed ? "允许进入" : "暂不允许进入";
        string remaining = profileComplianceStatus.remainingSeconds < 0
            ? "不限时"
            : FormatProfileRemainingSeconds(profileComplianceStatus.remainingSeconds);
        string reason = string.IsNullOrEmpty(profileComplianceStatus.blockReason)
            ? "无"
            : FrontendTextLocalization.DisplayStatus(profileComplianceStatus.blockReason);
        string nextAllowed = string.IsNullOrEmpty(profileComplianceStatus.nextAllowedTime)
            ? string.Empty
            : "，下次可进入：" + profileComplianceStatus.nextAllowedTime;
        string message = string.IsNullOrEmpty(profileComplianceStatus.message)
            ? string.Empty
            : "\n提示：" + FrontendTextLocalization.NormalizePlayerMessage(profileComplianceStatus.message);
        return "实名：" + verificationStatus + "  年龄：" + ageGroup
            + "\n防沉迷：" + (profileComplianceStatus.enforcementEnabled ? access : "未启用")
            + "  剩余：" + remaining
            + "\n限制原因：" + reason + nextAllowed + message;
    }

    private static string FormatProfileRemainingSeconds(int seconds)
    {
        if (seconds <= 0)
        {
            return "0秒";
        }

        int hours = seconds / 3600;
        int minutes = (seconds % 3600) / 60;
        int remainder = seconds % 60;
        if (hours > 0)
        {
            return hours + "小时" + minutes + "分";
        }

        if (minutes > 0)
        {
            return minutes + "分" + remainder + "秒";
        }

        return remainder + "秒";
    }

    private void SaveProfileAccountStatus(string accountStatus)
    {
        if (string.IsNullOrEmpty(accountStatus))
        {
            return;
        }

        PlayerPrefs.SetString("AccountStatus", accountStatus);
        PlayerPrefs.Save();
    }

    private IEnumerator RefreshCurrentUserProfile(Transform root)
    {
        if (profileRefreshRunning || profileNicknameSaving || !HasAuthSession())
        {
            yield break;
        }

        profileRefreshRunning = true;
        profileSwitchLoginConfirmation = false;
        RefreshAccountProfileScenePanel(root, "正在刷新资料...");

        UnityWebRequest request = CreateAuthorizedGet("/user/me");
        if (request == null)
        {
            profileRefreshRunning = false;
            RefreshAccountProfileScenePanel(root, requestCreationError);
            yield break;
        }

        using (request)
        {
            yield return request.SendWebRequest();

            if (HandleUnauthorizedResponse(request))
            {
                profileRefreshRunning = false;
                yield break;
            }

            if (request.result != UnityWebRequest.Result.Success)
            {
                profileRefreshRunning = false;
                RefreshAccountProfileScenePanel(root, $"暂时无法查看个人资料：{ApiRequestUtility.GetErrorMessage(request, "请求失败")}");
                yield break;
            }

            UserProfileApiResponse response;
            try
            {
                response = JsonUtility.FromJson<UserProfileApiResponse>(request.downloadHandler.text);
            }
            catch (Exception)
            {
                profileRefreshRunning = false;
                RefreshAccountProfileScenePanel(root, "资料读取失败，请稍后重试");
                yield break;
            }

            if (response == null || response.code != 200 || response.data == null)
            {
                profileRefreshRunning = false;
                RefreshAccountProfileScenePanel(root, response == null ? "暂时无法读取资料" : GetApiError(response));
                yield break;
            }

            SaveUserProfile(response.data);
            yield return RefreshProfileNicknamePolicy(root);
            yield return RefreshProfileCancellationStatus(root, string.Empty);
            yield return RefreshProfileComplianceStatus(root, string.Empty);
            profileRefreshRunning = false;
            RefreshAccountProfileScenePanel(root, string.Empty);
            SetStatus(string.Empty);
        }
    }

    private void SaveUserProfile(UserProfileData profile)
    {
        PlayerPrefs.SetInt(PlayerIdKey, profile.id);
        PlayerPrefs.SetString("LoginUsername", profile.username ?? string.Empty);
        PlayerPrefs.SetString("PlayerNickname", profile.nickname ?? string.Empty);
        PlayerPrefs.SetString("PlayerNicknameVersion", Math.Max(0L, profile.nicknameVersion).ToString());
        PlayerPrefs.SetString("PlayerNicknameUpdatedTime", profile.nicknameUpdatedTime ?? string.Empty);
        PlayerPrefs.SetInt("PlayerNicknameChangeCount", Math.Max(0, profile.nicknameChangeCount));
        PlayerPrefs.SetInt("PlayerNicknameChangeRequired", profile.nicknameChangeRequired ? 1 : 0);
        PlayerPrefs.SetInt("PlayerLv", profile.level);
        PlayerPrefs.SetString("PlayerTotalExperience", Math.Max(0L, profile.totalExperience).ToString());
        PlayerPrefs.SetInt("PlayerLevelCurveRevision", Mathf.Max(0, profile.levelCurveRevision));
        PlayerPrefs.SetInt("PlayerCurrentLevelExperience", Mathf.Max(0, profile.currentLevelExperience));
        PlayerPrefs.SetInt("PlayerRequiredExperience", Mathf.Max(0, profile.requiredExperienceForNextLevel));
        PlayerPrefs.SetInt("PlayerExperienceProgressBps", Mathf.Clamp(profile.experienceProgressBps, 0, 10000));
        PlayerPrefs.SetInt("PlayerMaxLevel", profile.maxLevel ? 1 : 0);
        PlayerPrefs.SetInt("PlayerEconomyFrozen", profile.economyFrozen ? 1 : 0);
        PlayerPrefs.SetInt("Gold", profile.gold);
        PlayerPrefs.SetInt("Wood", profile.wood);
        PlayerPrefs.SetInt("Stone", profile.stone);
        PlayerPrefs.SetInt("Iron", profile.iron);
        PlayerPrefs.SetInt("Crystal", Mathf.Max(0, profile.diamond));
        SaveCurrentAvatarState(
            profile.avatarUrl,
            profile.avatarSource,
            profile.avatarCode,
            profile.avatarVersion,
            profile.avatarUpdatedTime);
        PlayerPrefs.Save();
        WeChatPlatformBridge.SyncFriendLevel(profile.level);
        SyncInventoryResourceValues(profile.items);
        RefreshHomeResourceMetrics();
        UpdateHomeAvatarNickname(profile.nickname);
    }

    private string GetCurrentProfileIdentifier()
    {
        return GameSession.PlayerId.ToString();
    }

    private static string GetNicknameInitial(string nickname)
    {
        return string.IsNullOrEmpty(nickname) ? "游" : nickname.Substring(0, 1);
    }

    private string BuildAccountProfileFallbackText()
    {
        return
            $"昵称：{PlayerPrefs.GetString("PlayerNickname", "玩家")}\n" +
            $"账号：{PlayerPrefs.GetString("LoginUsername", string.Empty)}\n" +
            "状态：账号登录\n" +
            $"等级：Lv.{PlayerPrefs.GetInt("PlayerLv", 1)}\n\n" +
            $"金币：{PlayerPrefs.GetInt("Gold", 1000)}\n" +
            $"木材：{PlayerPrefs.GetInt("Wood", 500)}\n" +
            $"石材：{PlayerPrefs.GetInt("Stone", 500)}\n" +
            $"铁矿：{PlayerPrefs.GetInt("Iron", 300)}";
    }

    private void UpdateHomeAvatarNickname(string nickname)
    {
        if (mainPageTransform == null || string.IsNullOrEmpty(nickname))
        {
            return;
        }

        LegacyText[] labels = mainPageTransform.GetComponentsInChildren<LegacyText>(true);
        for (int i = 0; i < labels.Length; i++)
        {
            if (labels[i].name == "AvatarName" || labels[i].name == "BookAvatarName")
            {
                labels[i].text = nickname;
            }
        }

        TMP_Text[] tmpLabels = mainPageTransform.GetComponentsInChildren<TMP_Text>(true);
        for (int i = 0; i < tmpLabels.Length; i++)
        {
            if (tmpLabels[i].name == "AvatarName" || tmpLabels[i].name == "BookAvatarName")
            {
                tmpLabels[i].text = nickname;
            }
        }

        RefreshBookAvatarSummary();
    }

    private IEnumerator RefreshProfileNicknamePolicy(Transform root)
    {
        if (profileNicknamePolicyLoading || !HasAuthSession())
        {
            yield break;
        }

        profileNicknamePolicyLoading = true;
        RefreshAccountProfileScenePanel(root, "正在读取昵称规则...");
        UnityWebRequest request = CreateAuthorizedGet("/user/nickname/policy");
        if (request == null)
        {
            profileNicknamePolicyLoading = false;
            profileNicknamePolicyStatus = requestCreationError;
            RefreshAccountProfileScenePanel(root, "昵称规则读取失败");
            yield break;
        }

        using (request)
        {
            yield return request.SendWebRequest();
            if (HandleUnauthorizedResponse(request))
            {
                profileNicknamePolicyLoading = false;
                yield break;
            }

            NicknamePolicyApiResponse response = ParseJson<NicknamePolicyApiResponse>(request.downloadHandler.text);
            profileNicknamePolicyLoading = false;
            if (request.result != UnityWebRequest.Result.Success || response == null || response.code != 200 || response.data == null)
            {
                profileNicknamePolicyStatus = response == null
                    ? ApiRequestUtility.GetErrorMessage(request, "请求失败")
                    : GetApiError(response);
                RefreshAccountProfileScenePanel(root, "昵称规则读取失败");
                yield break;
            }

            profileNicknamePolicy = response.data;
            profileNicknamePolicyStatus = string.Empty;
            SaveProfileNicknamePolicyState(response.data);
            RefreshAccountProfileScenePanel(root, string.Empty);
        }
    }

    private void BeginEditProfileNickname(Transform root)
    {
        if (root == null || profileNicknameEditing || profileNicknameSaving
            || profileNicknamePolicyLoading || profileRefreshRunning || !HasAuthSession())
        {
            return;
        }

        InputField nicknameInput = FindSceneComponent<InputField>(root, "ProfileNicknameInput");
        if (nicknameInput == null)
        {
            Debug.LogWarning("[Profile] ProfileNicknameInput is missing.", this);
            return;
        }

        profileNicknameEditing = true;
        nicknameInput.SetTextWithoutNotify(string.Empty);
        profileNicknamePolicy = null;
        profileNicknamePolicyStatus = string.Empty;
        // Always fetch the current cooldown and concurrency version when entering edit mode.
        StartCoroutine(RefreshProfileNicknamePolicy(root));
    }

    private void TrySaveProfileNickname(Transform root)
    {
        if (!profileNicknameEditing || profileNicknameSaving || profileNicknamePolicyLoading
            || profileRefreshRunning || !HasAuthSession())
        {
            return;
        }

        if (profileNicknamePolicy == null)
        {
            StartCoroutine(RefreshProfileNicknamePolicy(root));
            return;
        }

        if (!profileNicknamePolicy.enabled || !profileNicknamePolicy.canChangeNow)
        {
            RefreshAccountProfileScenePanel(root, "当前昵称暂不可修改");
            return;
        }

        InputField nicknameInput = FindSceneComponent<InputField>(root, "ProfileNicknameInput");
        string requestedNickname = nicknameInput == null ? string.Empty : nicknameInput.text.Trim();
        if (string.IsNullOrEmpty(requestedNickname))
        {
            RefreshAccountProfileScenePanel(root, "请输入昵称后再保存");
            return;
        }

        string currentNickname = PlayerPrefs.GetString("PlayerNickname", string.Empty);
        if (string.Equals(requestedNickname, currentNickname, StringComparison.Ordinal))
        {
            profileNicknameEditing = false;
            RefreshAccountProfileScenePanel(root, "昵称未变化");
            return;
        }

        StartCoroutine(SaveProfileNickname(root, requestedNickname, profileNicknamePolicy.nicknameVersion));
    }

    private IEnumerator SaveProfileNickname(Transform root, string requestedNickname, long expectedNicknameVersion)
    {
        profileNicknameSaving = true;
        RefreshAccountProfileScenePanel(root, "正在保存昵称...");
        NicknameUpdateRequest payload = new NicknameUpdateRequest
        {
            nickname = requestedNickname,
            expectedNicknameVersion = expectedNicknameVersion
        };

        if (!ApiRequestUtility.TryCreateJsonRequest(
                "/user/nickname",
                UnityWebRequest.kHttpVerbPUT,
                JsonUtility.ToJson(payload),
                true,
                out UnityWebRequest request,
                out string error))
        {
            profileNicknameSaving = false;
            RefreshAccountProfileScenePanel(root, error);
            yield break;
        }

        using (request)
        {
            yield return request.SendWebRequest();
            if (HandleUnauthorizedResponse(request))
            {
                profileNicknameSaving = false;
                yield break;
            }

            NicknameUpdateApiResponse response = ParseJson<NicknameUpdateApiResponse>(request.downloadHandler.text);
            if (request.result == UnityWebRequest.Result.Success && response != null && response.code == 200 && response.data != null)
            {
                ApplyProfileNicknameUpdate(response.data);
                profileNicknameSaving = false;
                profileNicknameEditing = false;
                profileNicknamePolicy = null;
                yield return RefreshProfileNicknamePolicy(root);
                RefreshAccountProfileScenePanel(root, "昵称已修改");
                SetStatus("昵称已更新");
                yield break;
            }

            profileNicknameSaving = false;
            int code = response == null ? 0 : response.code;
            string message = response == null
                ? ApiRequestUtility.GetErrorMessage(request, "昵称修改失败")
                : GetApiError(response);
            if (code == 2009 || code == 2010 || code == 2011)
            {
                yield return RefreshProfileNicknamePolicy(root);
            }

            RefreshAccountProfileScenePanel(root, message);
            InputField nicknameInput = FindSceneComponent<InputField>(root, "ProfileNicknameInput");
            if (nicknameInput != null)
            {
                nicknameInput.SetTextWithoutNotify(requestedNickname);
            }
        }
    }

    private string BuildProfileNicknameHint()
    {
        if (profileNicknamePolicyLoading)
        {
            return "正在查询昵称修改条件...";
        }

        if (profileNicknamePolicy == null)
        {
            return string.IsNullOrEmpty(profileNicknamePolicyStatus)
                ? "昵称规则尚未读取"
                : "昵称规则读取失败：" + profileNicknamePolicyStatus;
        }

        if (!profileNicknamePolicy.enabled)
        {
            return "昵称修改暂未开放";
        }

        if (!profileNicknamePolicy.canChangeNow)
        {
            return string.IsNullOrEmpty(profileNicknamePolicy.nextChangeAvailableTime)
                ? "昵称修改仍在冷却中"
                : "下次可修改：" + profileNicknamePolicy.nextChangeAvailableTime;
        }

        return "昵称长度 " + profileNicknamePolicy.minLength + "-" + profileNicknamePolicy.maxLength + "，仅支持中文、英文和数字";
    }

    private static void SaveProfileNicknamePolicyState(NicknamePolicyData policy)
    {
        if (policy == null)
        {
            return;
        }

        PlayerPrefs.SetString("PlayerNicknameVersion", Math.Max(0L, policy.nicknameVersion).ToString());
        PlayerPrefs.SetString("PlayerNicknameUpdatedTime", policy.nicknameUpdatedTime ?? string.Empty);
        PlayerPrefs.SetInt("PlayerNicknameChangeCount", Math.Max(0, policy.nicknameChangeCount));
        PlayerPrefs.SetInt("PlayerNicknameChangeRequired", policy.nicknameChangeRequired ? 1 : 0);
        PlayerPrefs.Save();
    }

    private void ApplyProfileNicknameUpdate(NicknameUpdateData update)
    {
        PlayerPrefs.SetString("PlayerNickname", update.nickname ?? string.Empty);
        PlayerPrefs.SetString("PlayerNicknameVersion", Math.Max(0L, update.nicknameVersion).ToString());
        PlayerPrefs.SetString("PlayerNicknameUpdatedTime", update.nicknameUpdatedTime ?? string.Empty);
        PlayerPrefs.SetInt("PlayerNicknameChangeCount", Math.Max(0, update.nicknameChangeCount));
        PlayerPrefs.SetInt("PlayerNicknameChangeRequired", update.nicknameChangeRequired ? 1 : 0);
        PlayerPrefs.Save();
        UpdateHomeAvatarNickname(update.nickname);
    }

    private void HideAccountProfilePanel()
    {
        HomePageScenePanel panel = GetRegisteredScenePanel(HomePageScenePanelType.AccountProfile);
        if (panel != null)
        {
            panel.SetVisible(false);
        }

        accountProfilePanelObject = null;
        profileNicknameEditing = false;
        profileSwitchLoginConfirmation = false;
    }

    private void ShowFriendsPanel()
    {
        HideAccountProfilePanel();
        HidePanelsBehindSocialOverlay();

        HomePageScenePanel panel = OpenRegisteredScenePanel(HomePageScenePanelType.Friends);
        if (panel == null)
        {
            SetLeftContent("好友列表", "好友列表暂不可用，请稍后重试。", "无法打开好友列表");
            return;
        }

        friendsPanelObject = panel.gameObject;
        friendDeleteConfirmation = false;
        if (!HasAuthSession())
        {
            SetStatus("请先登录账号");
            return;
        }

        ResetServerFriendRequestPanel();
        EnsureFriendRequestsEntry(panel.PanelRoot);
        EnsureFriendSearchDialog(panel.PanelRoot);
        EnsureFriendRequestsDialog(panel.PanelRoot);
        RefreshFriendsScenePanel(panel.PanelRoot, "正在加载好友与申请...");
        StartCoroutine(RefreshServerFriendRequestState(panel.PanelRoot, true, "好友已刷新"));
        SetStatus("已打开好友列表");
    }

    private void RefreshFriendsScenePanel(Transform root, string status)
    {
        if (root == null)
        {
            return;
        }

        if (!HasAuthSession())
        {
            return;
        }

        RefreshServerFriendRequestPanel(root, status);
    }

    private void HideFriendsPanel()
    {
        HomePageScenePanel panel = GetRegisteredScenePanel(HomePageScenePanelType.Friends);
        if (panel != null)
        {
            panel.SetVisible(false);
        }

        friendsPanelObject = null;
        friendDeleteConfirmation = false;
        InvalidateServerFriendRequestPanel();
    }

    private void HidePanelsBehindSocialOverlay()
    {
        HideSystemMailPanel();
        HideSignPanel();
        HideLotteryPanel();
        HideRechargePanel();
        HideTaskPanel();
        HideInventoryPanel();
        HideEquipmentPanel();
        HideShopPanel();
        HideAnnouncementPanel();
        HideSettingsPanel();
    }

#pragma warning disable 0649
    [Serializable]
    private class UserProfileApiResponse : BasicApiResponse
    {
        public UserProfileData data;
    }

    [Serializable]
    private class UserProfileData
    {
        public int id;
        public string username;
        public string nickname;
        public long nicknameVersion;
        public string nicknameUpdatedTime;
        public int nicknameChangeCount;
        public bool nicknameChangeRequired;
        public int level;
        public long totalExperience;
        public int levelCurveRevision;
        public int currentLevelExperience;
        public int requiredExperienceForNextLevel;
        public int experienceProgressBps;
        public bool maxLevel;
        public bool economyFrozen;
        public int gold;
        public int wood;
        public int stone;
        public int iron;
        public int diamond;
        public string avatarUrl;
        public string avatarSource;
        public string avatarCode;
        public long avatarVersion;
        public string avatarUpdatedTime;
        public InventoryItemResponse[] items;
    }

    [Serializable]
    private class NicknamePolicyApiResponse : BasicApiResponse
    {
        public NicknamePolicyData data;
    }

    [Serializable]
    private class NicknamePolicyData
    {
        public bool enabled;
        public int minLength;
        public int maxLength;
        public string allowedCharacterType;
        public bool pureNumberAllowed;
        public int cooldownHours;
        public string[] reservedWords;
        public long configVersion;
        public long nicknameVersion;
        public string nicknameUpdatedTime;
        public int nicknameChangeCount;
        public bool nicknameChangeRequired;
        public bool canChangeNow;
        public string nextChangeAvailableTime;
    }

    [Serializable]
    private class NicknameUpdateRequest
    {
        public string nickname;
        public long expectedNicknameVersion;
    }

    [Serializable]
    private class NicknameUpdateApiResponse : BasicApiResponse
    {
        public NicknameUpdateData data;
    }

    [Serializable]
    private class NicknameUpdateData
    {
        public string nickname;
        public long nicknameVersion;
        public string nicknameUpdatedTime;
        public int nicknameChangeCount;
        public bool nicknameChangeRequired;
        public string nextChangeAvailableTime;
    }

    [Serializable]
    private class ProfileCancellationApiResponse : BasicApiResponse
    {
        public ProfileCancellationData data;
    }

    [Serializable]
    private class ProfileCancellationData
    {
        public long cancellationId;
        public string accountStatus;
        public string cancellationStatus;
        public string requestedTime;
        public string scheduledTime;
        public string cancelledTime;
        public string completedTime;
        public bool cancellable;
    }

    [Serializable]
    private class ProfileComplianceApiResponse : BasicApiResponse
    {
        public ProfileComplianceData data;
    }

    [Serializable]
    private class ProfileComplianceData
    {
        public bool enforcementEnabled;
        public string verificationStatus;
        public string ageGroup;
        public bool gameAccessAllowed;
        public bool restrictedToken;
        public string blockReason;
        public string message;
        public int usedSeconds;
        public int remainingSeconds;
        public string nextAllowedTime;
        public string profileValidUntil;
        public string serverTime;
    }

    [Serializable]
    private class ProfileCancellationRequest
    {
        public string requestId;
    }

    [Serializable]
    private class ProfileCancellationCancelRequest
    {
        public string requestId;
    }

    [Serializable]
    private class ServerFriendResponse
    {
        public int playerId;
        public string nickname;
        public int level;
        public string friendsSince;
        public string avatarUrl;
        public string avatarCode;
        public long avatarVersion;
        public bool dailyStaminaGiftSent;
        public bool dailyStaminaGiftReceived;
        public string onlineStatus;
        public long presenceVersion;
        public string lastActiveTime;
        public string lastOfflineTime;
    }

    [Serializable]
    private class ServerFriendCursor
    {
        public int level;
        public int playerId;
    }

    [Serializable]
    private class ServerDailyGiftStatus
    {
        public bool enabled;
        public string periodKey;
        public int quantity;
        public int perFriendDailyLimit;
        public int sentCount;
        public int receivedCount;
        public int configVersion;
    }

    [Serializable]
    private class ServerFriendMutationApiResponse : BasicApiResponse
    {
        public ServerFriendResponse data;
    }

    [Serializable]
    private class ServerDailyGiftApiResponse : BasicApiResponse
    {
        public ServerDailyGiftSendResponse data;
    }

    [Serializable]
    private class ServerDailyGiftSendResponse
    {
        public long recordId;
        public int senderPlayerId;
        public int receiverPlayerId;
        public string periodKey;
        public int quantity;
        public int receiverStaminaBefore;
        public int receiverStaminaAfter;
        public int maxStamina;
        public bool overCap;
        public int policyModeConfigId;
        public int policyVersion;
        public int configVersion;
        public string sentTime;
        public bool replayed;
    }
#pragma warning restore 0649
}
