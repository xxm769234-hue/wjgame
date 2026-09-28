using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public partial class HomePageUI
{
    private const string PendingRoleAcquisitionRouteKey = "weijun.npcAcquisition.routeKey";
    private const string PendingRoleAcquisitionRoutePlayerIdKey = "weijun.npcAcquisition.playerId";
    private const string PendingRoleAcquisitionRouteExpiresAtKey = "weijun.npcAcquisition.expiresAt";
    private const string PendingRoleAcquisitionRoutePoolCodeKey = "weijun.npcAcquisition.poolCode";
    private const string PendingRoleAcquisitionRouteHighlightNpcIdKey = "weijun.npcAcquisition.highlightNpcId";
    private const string PendingRoleAcquisitionRouteTaskCodeKey = "weijun.npcAcquisition.taskCode";
    private const string PendingRoleAcquisitionRoutePlanCodeKey = "weijun.npcAcquisition.planCode";
    private const string PendingRoleAcquisitionRouteModeCodeKey = "weijun.npcAcquisition.modeCode";
    private const string PendingRoleAcquisitionRouteStageKey = "weijun.npcAcquisition.stage";
    private const string PendingRoleAcquisitionRoutePoolKeyKey = "weijun.npcAcquisition.poolKey";
    private const string PendingRoleAcquisitionRouteMailIdKey = "weijun.npcAcquisition.mailId";
    private const int MaxRoleAcquisitionRouteTokenLength = 128;

    private GameObject rolePanelObject;
    [SerializeField] private Sprite roleQualityWhiteBackground;
    [SerializeField] private Sprite roleQualityPurpleBackground;
    [SerializeField] private Sprite roleQualityRedBackground;
    [SerializeField] private Sprite roleQualityGreenBackground;
    [SerializeField] private Sprite roleQualityBlueBackground;
    [SerializeField] private Sprite roleQualityGoldBackground;
    [Header("Role sprites")]
    [Tooltip("Role list avatars are assigned in the scene from Assets/_Project/Art/UI/角色/头像.")]
    [SerializeField] private RoleSpriteBinding[] roleIconBindings = new RoleSpriteBinding[0];
    [Tooltip("Role detail models are assigned in the scene from Assets/_Project/Art/UI/角色/Q版.")]
    [SerializeField] private RoleSpriteBinding[] roleModelBindings = new RoleSpriteBinding[0];
    private RoleCatalogEntry[] roleCatalogEntries = new RoleCatalogEntry[0];
    private RolePlayerEntry[] rolePlayerEntries = new RolePlayerEntry[0];
    private readonly HashSet<string> roleAcquisitionEventIds = new HashSet<string>();
    private bool rolePanelLoading;
    private bool roleUpgradeRunning;
    private bool roleCatalogMode;
    private int roleSelectedNpcId;
    private int roleRequestVersion;
    private int roleSessionPlayerId;
    private string roleStatusMessage = string.Empty;
    private RoleAutoUpgradePreviewData roleAutoUpgradePreview;
    private long roleAutoUpgradePreviewNpcId;
    private bool roleAutoUpgradePreviewRunning;
    private string roleAutoUpgradePreviewError = string.Empty;
    private string roleAutoUpgradeIdempotencyKey = string.Empty;
    private string roleAutoUpgradeRequestSignature = string.Empty;
    private readonly Dictionary<string, string> roleAutoUpgradePendingKeys = new Dictionary<string, string>();
    private int roleAutoUpgradePreviewRequestVersion;
    private RoleLoadoutData roleLoadoutData;
    private long roleLoadoutNpcId;
    private bool roleLoadoutLoading;
    private string roleLoadoutError = string.Empty;
    private int roleLoadoutRequestVersion;
    private RectTransform roleListContentRect;
    private float roleListSceneContentHeight;

    private void ShowRolePanel()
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
        HideAccountProfilePanel();
        HideFriendsPanel();
        HideSettingsPanel();

        HomePageScenePanel panel = OpenRegisteredScenePanel(HomePageScenePanelType.Role);
        if (panel == null)
        {
            SetLeftContent("\u89d2\u8272\u4e2d\u5fc3", "\u89d2\u8272\u9762\u677f\u573a\u666f\u8282\u70b9\u4e0d\u5b58\u5728\uff0c\u8bf7\u5728 Unity \u4e2d\u6267\u884c\u91cd\u5efa\u4e3b\u573a\u666f\u9762\u677f", "\u89d2\u8272\u9762\u677f\u672a\u627e\u5230");
            return;
        }

        rolePanelObject = panel.gameObject;
        int currentPlayerId = GameSession.PlayerId;
        if (roleSessionPlayerId != currentPlayerId)
        {
            roleAcquisitionEventIds.Clear();
            roleSessionPlayerId = currentPlayerId;
        }

        roleRequestVersion++;
        roleCatalogMode = false;
        roleSelectedNpcId = 0;
        roleCatalogEntries = new RoleCatalogEntry[0];
        rolePlayerEntries = new RolePlayerEntry[0];
        rolePanelLoading = true;
        roleUpgradeRunning = false;
        ResetRoleAutoUpgradePreview();
        ResetRoleLoadoutState();
        roleStatusMessage = HasAuthSession()
            ? "\u6b63\u5728\u540c\u6b65\u670d\u52a1\u5668\u89d2\u8272\u6570\u636e..."
            : "\u8bf7\u5148\u767b\u5f55\u8d26\u53f7\u540e\u67e5\u770b\u89d2\u8272\u6570\u636e";
        RenderRolePanel();

        if (HasAuthSession())
        {
            StartCoroutine(LoadRolePanelData(roleRequestVersion, currentPlayerId));
        }
    }

    private bool IsRoleRequestCurrent(int requestVersion, int playerId)
    {
        return requestVersion == roleRequestVersion
            && rolePanelObject != null
            && rolePanelObject.activeInHierarchy
            && HasAuthSession()
            && GameSession.PlayerId == playerId;
    }

    private IEnumerator LoadRolePanelData(int requestVersion, int playerId, Action onLoaded = null)
    {
        if (!IsRoleRequestCurrent(requestVersion, playerId))
        {
            yield break;
        }

        UnityWebRequest catalogRequest = CreateAuthorizedGet("/npc/catalog");
        if (catalogRequest == null)
        {
            rolePanelLoading = false;
            roleStatusMessage = requestCreationError;
            RenderRolePanel();
            yield break;
        }

        using (catalogRequest)
        {
            yield return catalogRequest.SendWebRequest();
            if (!IsRoleRequestCurrent(requestVersion, playerId))
            {
                yield break;
            }

            if (HandleUnauthorizedResponse(catalogRequest))
            {
                rolePanelLoading = false;
                yield break;
            }

            RoleCatalogApiResponse catalogResponse = ParseJson<RoleCatalogApiResponse>(catalogRequest.downloadHandler.text);
            if (catalogRequest.result != UnityWebRequest.Result.Success
                || catalogResponse == null
                || catalogResponse.code != 200
                || catalogResponse.data == null)
            {
                rolePanelLoading = false;
                roleStatusMessage = "角色图鉴读取失败：" + (catalogResponse == null
                    ? ApiRequestUtility.GetErrorMessage(catalogRequest, "服务器返回数据格式错误")
                    : GetApiError(catalogResponse));
                RenderRolePanel();
                yield break;
            }

            roleCatalogEntries = catalogResponse.data;
            for (int i = 0; i < roleCatalogEntries.Length; i++)
            {
                if (roleCatalogEntries[i] != null && roleCatalogEntries[i].contractVersion > 1)
                {
                    rolePanelLoading = false;
                    roleStatusMessage = "角色图鉴协议版本过高，请更新客户端";
                    RenderRolePanel();
                    yield break;
                }
            }
        }

        UnityWebRequest playerRequest = CreateAuthorizedGet($"/npc/list/{playerId}");
        if (playerRequest == null)
        {
            rolePanelLoading = false;
            roleStatusMessage = requestCreationError;
            RenderRolePanel();
            yield break;
        }

        using (playerRequest)
        {
            yield return playerRequest.SendWebRequest();
            if (!IsRoleRequestCurrent(requestVersion, playerId))
            {
                yield break;
            }

            if (HandleUnauthorizedResponse(playerRequest))
            {
                rolePanelLoading = false;
                yield break;
            }

            RolePlayerApiResponse playerResponse = ParseJson<RolePlayerApiResponse>(playerRequest.downloadHandler.text);
            if (playerRequest.result != UnityWebRequest.Result.Success
                || playerResponse == null
                || playerResponse.code != 200
                || playerResponse.data == null)
            {
                rolePanelLoading = false;
                roleStatusMessage = "我的角色读取失败：" + (playerResponse == null
                    ? ApiRequestUtility.GetErrorMessage(playerRequest, "服务器返回数据格式错误")
                    : GetApiError(playerResponse));
                RenderRolePanel();
                yield break;
            }

            rolePlayerEntries = playerResponse.data;
        }

        rolePanelLoading = false;
        if (roleCatalogEntries.Length > 0 && roleSelectedNpcId == 0)
        {
            List<RoleDisplayEntry> ownedEntries = GetRoleDisplayEntries(false);
            if (ownedEntries.Count > 0)
            {
                roleSelectedNpcId = ownedEntries[0].catalog.npcId;
            }
            else
            {
                for (int i = 0; i < roleCatalogEntries.Length; i++)
                {
                    if (roleCatalogEntries[i] != null)
                    {
                        roleSelectedNpcId = roleCatalogEntries[i].npcId;
                        break;
                    }
                }
            }
        }

        roleStatusMessage = $"已同步 {roleCatalogEntries.Length} 个角色配置，拥有 {rolePlayerEntries.Length} 个角色";
        RenderRolePanel();
        onLoaded?.Invoke();
    }

    private void RenderRolePanel()
    {
        if (rolePanelObject == null)
        {
            return;
        }

        HomePageScenePanel panel = GetRegisteredScenePanel(HomePageScenePanelType.Role);
        if (panel == null || panel.PanelRoot == null)
        {
            return;
        }

        Transform root = panel.PanelRoot;
        BindSceneButton(FindSceneComponent<Button>(root, "RoleCloseButton"), HideRolePanel);
        BindSceneButton(FindSceneComponent<Button>(root, "RoleOwnedTab"), () => SetRoleTab(false));
        BindSceneButton(FindSceneComponent<Button>(root, "RoleCatalogTab"), () => SetRoleTab(true));
        SetSceneText(root, "RoleStatus", roleStatusMessage);

        ConfigureRoleTabButton(FindSceneComponent<Button>(root, "RoleOwnedTab"), !roleCatalogMode);
        ConfigureRoleTabButton(FindSceneComponent<Button>(root, "RoleCatalogTab"), roleCatalogMode);

        List<RoleDisplayEntry> visibleEntries = GetRoleDisplayEntries(roleCatalogMode);
        SetSceneText(root, "RoleListTitle", roleCatalogMode
            ? $"角色图鉴  {visibleEntries.Count}"
            : $"我的角色  {visibleEntries.Count}");

        EnsureRoleListRows(root, visibleEntries.Count);
        List<Transform> rows = GetRoleListRows(root);
        for (int i = 0; i < rows.Count; i++)
        {
            Transform row = rows[i];
            if (row == null)
            {
                continue;
            }

            bool visible = i < visibleEntries.Count;
            row.gameObject.SetActive(visible);
            if (visible)
            {
                ConfigureRoleListRow(row, visibleEntries[i]);
            }
        }

        ConfigureRoleDetail(root, FindRoleDisplayEntry(roleSelectedNpcId));
    }

    private void SetRoleTab(bool catalog)
    {
        roleCatalogMode = catalog;
        List<RoleDisplayEntry> entries = GetRoleDisplayEntries(catalog);
        if (entries.Count > 0)
        {
            roleSelectedNpcId = entries[0].catalog.npcId;
        }

        RenderRolePanel();
    }

    private void ConfigureRoleTabButton(Button button, bool selected)
    {
        if (button == null)
        {
            return;
        }

        Image image = button.GetComponent<Image>();
        if (image == null)
        {
            return;
        }

        SpriteState spriteState = button.spriteState;
        Sprite targetSprite = selected ? spriteState.selectedSprite : spriteState.disabledSprite;
        if (targetSprite != null)
        {
            image.sprite = targetSprite;
        }

        if (selected)
        {
            button.Select();
        }
    }

    private List<RoleDisplayEntry> GetRoleDisplayEntries(bool catalog)
    {
        List<RoleDisplayEntry> result = new List<RoleDisplayEntry>();
        for (int i = 0; i < roleCatalogEntries.Length; i++)
        {
            RoleCatalogEntry entry = roleCatalogEntries[i];
            if (entry == null)
            {
                continue;
            }

            RolePlayerEntry player = FindPlayerRole(entry.npcId);
            bool owned = entry.owned || player != null;
            if (!catalog && !owned)
            {
                continue;
            }

            result.Add(new RoleDisplayEntry(entry, player, owned));
        }

        return result;
    }

    private RoleDisplayEntry FindRoleDisplayEntry(int npcId)
    {
        List<RoleDisplayEntry> entries = GetRoleDisplayEntries(roleCatalogMode);
        for (int i = 0; i < entries.Count; i++)
        {
            if (entries[i].catalog.npcId == npcId)
            {
                return entries[i];
            }
        }

        return entries.Count > 0 ? entries[0] : null;
    }

    private RolePlayerEntry FindPlayerRole(int npcId)
    {
        for (int i = 0; i < rolePlayerEntries.Length; i++)
        {
            if (rolePlayerEntries[i] != null && rolePlayerEntries[i].npcId == npcId)
            {
                return rolePlayerEntries[i];
            }
        }

        return null;
    }

    /*
    private void ConfigureRoleListRow(Transform row, RoleDisplayEntry entry)
    {
        SetSceneText(row, "RoleListRowName" + GetRoleRowIndex(row), entry.catalog.name ?? "未命名角色");
        SetSceneText(row, "RoleListRowQuality" + GetRoleRowIndex(row), "品质  " + FormatRoleQuality(entry.catalog.quality));
        SetSceneText(row, "RoleListRowLevel" + GetRoleRowIndex(row), !entry.owned || entry.player == null
            ? "待获得"
            : $"Lv.{Mathf.Max(1, entry.player.level)}");
        SetSceneText(row, "RoleListRowStatus" + GetRoleRowIndex(row), GetRoleStatusLabel(entry));

        int rowIndex = GetRoleRowIndex(row);
        SetRoleRowText(row, rowIndex, "RoleListRowName", entry.catalog.name ?? "\u672a\u547d\u540d\u89d2\u8272");
        SetRoleRowText(row, rowIndex, "RoleListRowQuality", "\u54c1\u8d28  " + FormatRoleQualityForDisplay(entry.catalog.quality));
        SetRoleRowText(row, rowIndex, "RoleListRowLevel", !entry.owned || entry.player == null
            ? "\u5f85\u83b7\u5f97"
            : $"Lv.{Mathf.Max(1, entry.player.level)}");

        Transform iconRoot = FindRoleRowChild(row, rowIndex, "RoleListRowIcon");
        Image icon = FindRoleRowAvatarImage(iconRoot);
        TMP_Text fallback = FindRoleRowComponent<TMP_Text>(row, rowIndex, "RoleListRowIconText");
        ApplyRoleIcon(icon, fallback, entry.catalog.name, GetRoleIconKeys(entry));

        Image qualityImage = FindRoleRowComponent<Image>(row, rowIndex, "RoleListRowQuality");
        Sprite qualitySprite = GetRoleQualityBackground(entry.catalog.quality);
        if (qualityImage != null && qualitySprite != null)
        {
            qualityImage.sprite = qualitySprite;
            qualityImage.color = Color.white;
        }

        Transform select = FindSceneTransform(row, "Select");
        if (select != null)
        {
            select.gameObject.SetActive(entry.catalog.npcId == roleSelectedNpcId);
        }

        Transform rowStatus = FindSceneTransform(row, "RowStatus");
        if (rowStatus == null)
        {
            rowStatus = FindRoleRowChild(row, rowIndex, "RoleListRowStatus");
        }
        if (rowStatus != null)
        {
            rowStatus.gameObject.SetActive(!entry.owned);
            SetSceneText(row, rowStatus.name, "\u672a\u83b7\u53d6");
        }

        Button button = row.GetComponent<Button>();
        BindSceneButton(button, () =>
        {
            roleSelectedNpcId = entry.catalog.npcId;
            RenderRolePanel();
        });

    }
    */

    private void ConfigureRoleListRow(Transform row, RoleDisplayEntry entry)
    {
        if (row == null || entry == null || entry.catalog == null)
        {
            return;
        }

        int rowIndex = GetRoleRowIndex(row);
        SetRoleRowText(row, rowIndex, "RoleListRowName", entry.catalog.name ?? "\u672a\u547d\u540d\u89d2\u8272");
        SetRoleRowText(row, rowIndex, "RoleListRowLevel", !entry.owned || entry.player == null
            ? "\u5f85\u83b7\u5f97"
            : $"Lv.{Mathf.Max(1, entry.player.level)}");
        SetRoleRowText(row, rowIndex, "RoleListRowStatus", GetRoleStatusLabelForDisplay(entry));

        Transform iconRoot = FindRoleRowChild(row, rowIndex, "RoleListRowIcon");
        Image icon = FindRoleRowAvatarImage(iconRoot);
        TMP_Text fallback = FindRoleRowComponent<TMP_Text>(row, rowIndex, "RoleListRowIconText");
        ApplyRoleIcon(icon, fallback, entry.catalog.name, GetRoleIconKeys(entry));

        Image qualityImage = FindRoleRowComponent<Image>(row, rowIndex, "RoleListRowQuality");
        Sprite qualitySprite = GetRoleQualityBackground(entry.catalog.quality);
        if (qualityImage != null && qualitySprite != null)
        {
            qualityImage.sprite = qualitySprite;
            qualityImage.color = Color.white;
        }

        Transform select = FindSceneTransform(row, "Select");
        if (select != null)
        {
            select.gameObject.SetActive(entry.catalog.npcId == roleSelectedNpcId);
        }

        Transform rowStatus = FindSceneTransform(row, "RowStatus");
        if (rowStatus == null)
        {
            rowStatus = FindRoleRowChild(row, rowIndex, "RoleListRowStatus");
        }
        if (rowStatus != null)
        {
            rowStatus.gameObject.SetActive(!entry.owned);
        }

        BindSceneButton(row.GetComponent<Button>(), () =>
        {
            roleSelectedNpcId = entry.catalog.npcId;
            RenderRolePanel();
        });
    }

    private static Transform FindRoleRowChild(Transform row, int rowIndex, string childPrefix)
    {
        if (row == null || string.IsNullOrEmpty(childPrefix))
        {
            return null;
        }

        Transform child = FindSceneTransform(row, childPrefix + rowIndex);
        if (child != null)
        {
            return child;
        }

        child = FindSceneTransform(row, childPrefix + "0");
        if (child != null)
        {
            return child;
        }

        return FindSceneTransform(row, childPrefix);
    }

    private static T FindRoleRowComponent<T>(Transform row, int rowIndex, string childPrefix) where T : Component
    {
        Transform child = FindRoleRowChild(row, rowIndex, childPrefix);
        return child == null ? null : child.GetComponent<T>();
    }

    private static Image FindRoleRowAvatarImage(Transform iconRoot)
    {
        if (iconRoot == null)
        {
            return null;
        }

        Transform modelMask = FindSceneTransform(iconRoot, "ModelMask");
        Transform model = modelMask == null ? null : FindSceneTransform(modelMask, "model");
        Image avatar = model == null ? null : model.GetComponent<Image>();
        if (avatar != null)
        {
            return avatar;
        }

        avatar = FindSceneComponent<Image>(iconRoot, "HeadImage");
        if (avatar != null)
        {
            return avatar;
        }

        return FindSceneComponent<Image>(iconRoot, "Image");
    }

    private static void SetRoleRowText(Transform row, int rowIndex, string childPrefix, string value)
    {
        Transform child = FindRoleRowChild(row, rowIndex, childPrefix);
        if (child != null)
        {
            SetSceneText(row, child.name, value);
        }
    }

    private static int GetRoleRowIndex(Transform row)
    {
        string value = row == null ? string.Empty : row.name.Replace("RoleListRow", string.Empty);
        return int.TryParse(value, out int index) ? index : 0;
    }

    /*
    private void ConfigureRoleDetail(Transform root, RoleDisplayEntry entry)
    {
        Button upgrade = FindSceneComponent<Button>(root, "RoleDetailUpgradeButton");
        Button autoUpgrade = EnsureRoleAutoUpgradeButton(root, upgrade);
        Button acquire = FindSceneComponent<Button>(root, "RoleDetailAcquireButton");
        if (entry == null)
        {
            SetSceneText(root, "RoleDetailName", "暂无角色数据");
            SetSceneText(root, "RoleDetailQuality", string.Empty);
            SetSceneText(root, "RoleDetailStatus", rolePanelLoading ? "正在加载..." : "暂无可显示角色");
            SetSceneText(root, "RoleDetailLevel", string.Empty);
            SetSceneText(root, "RoleDetailAttribute", string.Empty);
            SetSceneText(root, "RoleDetailBattleStats", string.Empty);
            SetSceneText(root, "RoleDetailEquipment", string.Empty);
            SetSceneText(root, "RoleDetailProduction", string.Empty);
            SetSceneText(root, "RoleDetailDescription", string.Empty);
            SetSceneText(root, "RoleDetailAcquisition", string.Empty);
            SetSceneText(root, "RoleDetailUpgradePreview", string.Empty);
            if (upgrade != null) upgrade.gameObject.SetActive(false);
            if (autoUpgrade != null) autoUpgrade.gameObject.SetActive(false);
            if (acquire != null) acquire.gameObject.SetActive(false);
            return;
        }

        SetSceneText(root, "RoleDetailName", entry.catalog.name ?? "未命名角色");
        SetSceneText(root, "RoleDetailQuality", "品质  " + FormatRoleQuality(entry.catalog.quality));
        SetSceneText(root, "RoleDetailStatus", "状态  " + GetRoleStatusLabel(entry));
        SetSceneText(root, "RoleDetailLevel", !entry.owned || entry.player == null
            ? "等级  待获得"
            : $"等级  Lv.{Mathf.Max(1, entry.player.level)} / {Mathf.Max(1, entry.catalog.maxLevel)}");
        SetSceneText(root, "RoleDetailAttribute", "战斗属性  " + (string.IsNullOrEmpty(entry.catalog.combatAttribute) ? "暂无" : entry.catalog.combatAttribute));
        EnsureRoleLoadout(entry);
        SetSceneText(root, "RoleDetailQuality", "\u54c1\u8d28  " + FormatRoleQualityForDisplay(entry.catalog.quality));
        SetSceneText(root, "RoleDetailStatus", "\u72b6\u6001  " + GetRoleStatusLabelForDisplay(entry));
        SetSceneText(root, "RoleDetailBattleStats", BuildRoleBattleStatsText(entry));
        SetSceneText(root, "RoleDetailEquipment", BuildRoleEquipmentText(entry));
        SetSceneText(root, "RoleDetailProduction", $"产出加成  {entry.catalog.produceBonusRate * 100f:0.##}%");
        SetSceneText(root, "RoleDetailDescription", string.IsNullOrEmpty(entry.catalog.description) ? "暂无角色描述" : entry.catalog.description);
        SetSceneText(root, "RoleDetailAcquisition", BuildRoleAcquisitionText(entry));

        EnsureRoleAutoUpgradePreview(entry);
        SetSceneText(root, "RoleDetailUpgradePreview", BuildRoleUpgradePreviewText(entry));

        TMP_Text fallback = FindSceneComponent<TMP_Text>(root, "RoleDetailIconText");
        Image npcModel = FindSceneComponent<Image>(root, "NPCModel");
        ApplyRoleIcon(npcModel, fallback, entry.catalog.name, GetRoleModelKeys(entry), true);

        if (upgrade != null)
        {
            upgrade.gameObject.SetActive(entry.owned && entry.player != null);
            bool previewMatches = entry.owned && entry.player != null && roleAutoUpgradePreviewNpcId == entry.player.playerNpcId;
            bool previewLoading = previewMatches && roleAutoUpgradePreviewRunning;
            bool maxLevelReached = entry.player != null
                && entry.catalog.maxLevel > 0
                && entry.player.level >= entry.catalog.maxLevel;
            if (previewMatches && roleAutoUpgradePreview != null)
            {
                maxLevelReached = maxLevelReached
                    || roleAutoUpgradePreview.payableTargetLevel <= roleAutoUpgradePreview.currentLevel;
            }
            bool useAutoUpgrade = previewMatches && roleAutoUpgradePreview != null;
            upgrade.interactable = entry.owned && entry.player != null && !roleUpgradeRunning && !previewLoading && !maxLevelReached;
            SetSceneButtonText(upgrade, !entry.owned || entry.player == null || maxLevelReached
                ? "已达上限"
                : previewLoading
                    ? "读取中..."
                    : useAutoUpgrade
                        ? $"一键升至 Lv.{roleAutoUpgradePreview.payableTargetLevel}"
                        : "升级");
            Action upgradeAction = null;
            if (entry.owned && entry.player != null && !roleUpgradeRunning && !previewLoading)
            {
                upgradeAction = useAutoUpgrade
                    ? (Action)(() => StartCoroutine(AutoUpgradeRole(entry.player, entry.catalog.maxLevel)))
                    : () => StartCoroutine(UpgradeRole(entry.player.playerNpcId));
            }
            BindSceneButton(upgrade, upgradeAction);
        }

        ConfigureNormalRoleUpgradeButton(upgrade, entry);
        ConfigureAutoRoleUpgradeButton(autoUpgrade, entry);

        if (acquire != null)
        {
            bool canAcquire = !entry.owned && entry.catalog.acquisition != null
                && string.Equals(entry.catalog.acquisition.status, "AVAILABLE", StringComparison.OrdinalIgnoreCase);
            acquire.gameObject.SetActive(!entry.owned);
            acquire.interactable = canAcquire && !rolePanelLoading;
            SetSceneButtonText(acquire, canAcquire && !string.IsNullOrEmpty(entry.catalog.acquisition.buttonText)
                ? entry.catalog.acquisition.buttonText
                : "前往获取");
            Action acquireAction = canAcquire
                ? (Action)(() => StartCoroutine(GetRoleAcquisitionGuide(entry.catalog.npcId)))
                : null;
            BindSceneButton(acquire, acquireAction);
        }
    }
    */

    private void ConfigureRoleDetail(Transform root, RoleDisplayEntry entry)
    {
        Button upgrade = FindSceneComponent<Button>(root, "RoleDetailUpgradeButton");
        Button acquire = FindSceneComponent<Button>(root, "RoleDetailAcquireButton");
        Button autoUpgrade = FindSceneComponent<Button>(root, "RoleDetailAutoUpgradeButton");
        if (autoUpgrade == null)
        {
            autoUpgrade = acquire;
        }

        if (entry == null)
        {
            SetSceneText(root, "RoleDetailName", "\u6682\u65e0\u89d2\u8272\u6570\u636e");
            SetSceneText(root, "RoleDetailQuality", string.Empty);
            SetSceneText(root, "RoleDetailStatus", rolePanelLoading ? "\u6b63\u5728\u52a0\u8f7d..." : "\u6682\u65e0\u53ef\u663e\u793a\u89d2\u8272");
            SetSceneText(root, "RoleDetailLevel", string.Empty);
            SetSceneText(root, "RoleDetailAttribute", string.Empty);
            SetSceneText(root, "RoleDetailBattleStats", string.Empty);
            SetSceneText(root, "RoleDetailEquipment", string.Empty);
            SetSceneText(root, "RoleDetailProduction", string.Empty);
            SetSceneText(root, "RoleDetailDescription", string.Empty);
            SetSceneText(root, "RoleDetailAcquisition", string.Empty);
            SetSceneText(root, "RoleDetailUpgradePreview", string.Empty);
            if (upgrade != null) upgrade.gameObject.SetActive(false);
            if (autoUpgrade != null) autoUpgrade.gameObject.SetActive(false);
            if (acquire != null && acquire != autoUpgrade) acquire.gameObject.SetActive(false);
            Image emptyModel = FindSceneComponent<Image>(root, "NPCModel");
            if (emptyModel != null) emptyModel.enabled = false;
            return;
        }

        SetSceneText(root, "RoleDetailName", entry.catalog.name ?? "\u672a\u547d\u540d\u89d2\u8272");
        SetSceneText(root, "RoleDetailQuality", "\u54c1\u8d28  " + FormatRoleQualityForDisplay(entry.catalog.quality));
        SetSceneText(root, "RoleDetailStatus", "\u72b6\u6001  " + GetRoleStatusLabelForDisplay(entry));
        SetSceneText(root, "RoleDetailLevel", !entry.owned || entry.player == null
            ? "\u7b49\u7ea7  \u5f85\u83b7\u5f97"
            : $"\u7b49\u7ea7  Lv.{Mathf.Max(1, entry.player.level)} / {Mathf.Max(1, entry.catalog.maxLevel)}");
        SetSceneText(root, "RoleDetailAttribute", "\u5c5e\u6027\u7c7b\u578b  " + FormatRoleCombatAttributeForDisplay(entry));
        EnsureRoleLoadout(entry);
        SetSceneText(root, "RoleDetailBattleStats", BuildRoleBattleStatsText(entry));
        SetSceneText(root, "RoleDetailEquipment", BuildRoleEquipmentText(entry));
        SetSceneText(root, "RoleDetailProduction", $"\u4ea7\u51fa\u52a0\u6210  {entry.catalog.produceBonusRate * 100f:0.##}%");
        SetSceneText(root, "RoleDetailDescription", string.IsNullOrEmpty(entry.catalog.description) ? "\u6682\u65e0\u89d2\u8272\u63cf\u8ff0" : entry.catalog.description);
        SetSceneText(root, "RoleDetailAcquisition", BuildRoleAcquisitionText(entry));

        EnsureRoleAutoUpgradePreview(entry);
        SetSceneText(root, "RoleDetailUpgradePreview", BuildRoleUpgradePreviewText(entry));

        TMP_Text fallback = FindSceneComponent<TMP_Text>(root, "RoleDetailIconText");
        Image npcModel = FindSceneComponent<Image>(root, "NPCModel");
        ApplyRoleIcon(npcModel, fallback, entry.catalog.name, GetRoleModelKeys(entry), true);

        ConfigureNormalRoleUpgradeButton(upgrade, entry);
        if (acquire != null && acquire != autoUpgrade)
        {
            ConfigureRoleAcquisitionButton(acquire, entry);
        }

        if (autoUpgrade != null)
        {
            if (entry.owned && entry.player != null)
            {
                ConfigureAutoRoleUpgradeButton(autoUpgrade, entry);
            }
            else if (autoUpgrade == acquire)
            {
                ConfigureRoleAcquisitionButton(autoUpgrade, entry);
            }
            else
            {
                autoUpgrade.gameObject.SetActive(false);
            }
        }
    }

    private Button EnsureRoleAutoUpgradeButton(Transform root, Button upgrade)
    {
        return root == null ? null : FindSceneComponent<Button>(root, "RoleDetailAutoUpgradeButton");
    }

    private void ConfigureNormalRoleUpgradeButton(Button button, RoleDisplayEntry entry)
    {
        if (button == null)
        {
            return;
        }

        bool available = entry != null && entry.owned && entry.player != null;
        bool maxLevel = available && entry.catalog.maxLevel > 0
            && entry.player.level >= entry.catalog.maxLevel;
        button.gameObject.SetActive(available);
        button.interactable = available && !maxLevel && !roleUpgradeRunning;
        SetSceneButtonText(button, maxLevel ? "\u5df2\u8fbe\u4e0a\u9650" : "\u5347\u7ea7");
        BindSceneButton(button, available && !maxLevel && !roleUpgradeRunning
            ? () => StartCoroutine(UpgradeRole(entry.player.playerNpcId))
            : null);
    }

    private void ConfigureRoleAcquisitionButton(Button button, RoleDisplayEntry entry)
    {
        if (button == null)
        {
            return;
        }

        bool canAcquire = entry != null && !entry.owned && entry.catalog.acquisition != null
            && string.Equals(entry.catalog.acquisition.status, "AVAILABLE", StringComparison.OrdinalIgnoreCase);
        button.gameObject.SetActive(entry != null && !entry.owned);
        button.interactable = canAcquire && !rolePanelLoading;
        SetSceneButtonText(button, canAcquire && !string.IsNullOrEmpty(entry.catalog.acquisition.buttonText)
            ? entry.catalog.acquisition.buttonText
            : "\u524d\u5f80\u83b7\u53d6");
        BindSceneButton(button, canAcquire
            ? () => StartCoroutine(GetRoleAcquisitionGuide(entry.catalog.npcId))
            : null);
    }

    private void ConfigureAutoRoleUpgradeButton(Button button, RoleDisplayEntry entry)
    {
        if (button == null)
        {
            return;
        }

        bool available = entry != null && entry.owned && entry.player != null;
        bool previewMatches = available && roleAutoUpgradePreviewNpcId == entry.player.playerNpcId;
        bool previewReady = previewMatches && roleAutoUpgradePreview != null;
        bool previewLoading = previewMatches && roleAutoUpgradePreviewRunning;
        bool maxLevel = available && entry.catalog.maxLevel > 0
            && entry.player.level >= entry.catalog.maxLevel;
        if (previewReady)
        {
            maxLevel = maxLevel || roleAutoUpgradePreview.payableTargetLevel
                <= roleAutoUpgradePreview.currentLevel;
        }

        button.gameObject.SetActive(available);
        button.interactable = available && previewReady && !previewLoading
            && !maxLevel && !roleUpgradeRunning;
        SetSceneButtonText(button, maxLevel
            ? "\u5df2\u8fbe\u4e0a\u9650"
            : previewLoading ? "\u8bfb\u53d6\u4e2d..." : "\u4e00\u952e\u5347\u7ea7");
        BindSceneButton(button, available && previewReady && !previewLoading && !maxLevel && !roleUpgradeRunning
            ? () => StartCoroutine(AutoUpgradeRole(entry.player, entry.catalog.maxLevel))
            : null);
    }

    private IEnumerator UpgradeRole(long playerNpcId)
    {
        if (playerNpcId <= 0 || roleUpgradeRunning)
        {
            yield break;
        }

        roleUpgradeRunning = true;
        roleStatusMessage = "正在请求服务器升级角色...";
        RenderRolePanel();
        if (!TryCreateAuthorizedPost("/npc/upgrade", "{\"playerNpcId\":" + playerNpcId + "}", out UnityWebRequest request, out string error))
        {
            roleUpgradeRunning = false;
            roleStatusMessage = error;
            RenderRolePanel();
            yield break;
        }

        using (request)
        {
            yield return request.SendWebRequest();
            if (HandleUnauthorizedResponse(request))
            {
                roleUpgradeRunning = false;
                yield break;
            }

            RoleUpgradeApiResponse response = ParseJson<RoleUpgradeApiResponse>(request.downloadHandler.text);
            if (request.result != UnityWebRequest.Result.Success || response == null || response.code != 200 || response.data == null)
            {
                roleUpgradeRunning = false;
                roleStatusMessage = "角色升级失败：" + (response == null
                    ? ApiRequestUtility.GetErrorMessage(request, "请求失败")
                    : GetApiError(response));
                RenderRolePanel();
                yield break;
            }

            roleStatusMessage = $"{response.data.name} 已升级到 Lv.{response.data.level}，资源已由服务器结算";
        }

        roleUpgradeRunning = false;
        ResetRoleLoadoutState();
        yield return RefreshGeneralInventoryAfterRoleMutation();
        yield return LoadRolePanelData(roleRequestVersion, GameSession.PlayerId);
    }

    private IEnumerator RefreshGeneralInventoryAfterRoleMutation()
    {
        List<string> syncedCategories = new List<string>();
        List<string> failedCategories = new List<string>();
        yield return RefreshCardDrawInventoryState(syncedCategories, failedCategories);
        if (failedCategories.Count > 0)
        {
            roleStatusMessage = "Upgrade succeeded, but inventory refresh failed: "
                + string.Join(", ", failedCategories.ToArray());
        }
    }

    private void ResetRoleAutoUpgradePreview()
    {
        roleAutoUpgradePreviewRequestVersion++;
        roleAutoUpgradePreview = null;
        roleAutoUpgradePreviewNpcId = 0L;
        roleAutoUpgradePreviewRunning = false;
        roleAutoUpgradePreviewError = string.Empty;
        roleAutoUpgradeIdempotencyKey = string.Empty;
        roleAutoUpgradeRequestSignature = string.Empty;
    }

    private List<Transform> GetRoleListRows(Transform root)
    {
        List<Transform> rows = new List<Transform>();
        Transform content = FindSceneTransform(root, "RoleListContent");
        if (content == null)
        {
            return rows;
        }

        for (int i = 0; i < content.childCount; i++)
        {
            Transform child = content.GetChild(i);
            if (child != null
                && child.name.StartsWith("RoleListRow", StringComparison.Ordinal)
                && !child.name.StartsWith("RoleListRowTemplateOld", StringComparison.Ordinal))
            {
                rows.Add(child);
            }
        }

        return rows;
    }

    private void EnsureRoleListRows(Transform root, int requiredCount)
    {
        Transform content = FindSceneTransform(root, "RoleListContent");
        if (content == null)
        {
            return;
        }

        if (requiredCount <= 0)
        {
            UpdateRoleListScrollGeometry(root, content, 0);
            return;
        }

        Transform template = content.Find("RoleListRow1");
        if (template == null)
        {
            Debug.LogWarning("RoleListRow1 is missing; cannot create additional role rows.", root);
            return;
        }

        int existingCount = GetRoleListRows(root).Count;
        int nextIndex = 1;
        while (content.Find("RoleListRow" + nextIndex) != null)
        {
            nextIndex++;
        }

        for (int i = existingCount; i < requiredCount; i++)
        {
            GameObject clone = Instantiate(template.gameObject, content, false);
            clone.name = "RoleListRow" + nextIndex;
            RenameRoleRowTemplateChildren(clone.transform, nextIndex);
            nextIndex++;
        }

        UpdateRoleListScrollGeometry(root, content, requiredCount);
    }

    private void UpdateRoleListScrollGeometry(Transform root, Transform content, int visibleCount)
    {
        RectTransform contentRect = content == null ? null : content.GetComponent<RectTransform>();
        GridLayoutGroup grid = content == null ? null : content.GetComponent<GridLayoutGroup>();
        Transform viewport = FindSceneTransform(root, "RoleListViewport");
        RectTransform viewportRect = viewport == null ? null : viewport.GetComponent<RectTransform>();
        if (contentRect == null || grid == null || viewportRect == null)
        {
            return;
        }

        if (roleListContentRect != contentRect)
        {
            roleListContentRect = contentRect;
            roleListSceneContentHeight = contentRect.sizeDelta.y;
        }

        float availableWidth = Mathf.Max(1f, viewportRect.rect.width - grid.padding.horizontal);
        int columns = Mathf.Max(1, Mathf.FloorToInt(
            (availableWidth + grid.spacing.x) / Mathf.Max(1f, grid.cellSize.x + grid.spacing.x)));
        if (grid.constraint == GridLayoutGroup.Constraint.FixedColumnCount)
        {
            columns = Mathf.Max(1, grid.constraintCount);
        }

        int rowCount = Mathf.Max(1, Mathf.CeilToInt(Mathf.Max(0, visibleCount) / (float)columns));
        float contentHeight = grid.padding.vertical
            + rowCount * grid.cellSize.y
            + Mathf.Max(0, rowCount - 1) * grid.spacing.y;
        contentRect.sizeDelta = new Vector2(
            contentRect.sizeDelta.x,
            Mathf.Max(roleListSceneContentHeight, viewportRect.rect.height, contentHeight));

        Scrollbar scrollbar = FindSceneComponent<Scrollbar>(root, "RoleListScrollbarBackground");
        if (scrollbar != null)
        {
            scrollbar.gameObject.SetActive(contentHeight > viewportRect.rect.height + 0.5f);
        }
    }

    private static void RenameRoleRowTemplateChildren(Transform row, int rowIndex)
    {
        Transform[] children = row.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < children.Length; i++)
        {
            if (children[i] == row)
            {
                continue;
            }

            string childName = children[i].name;
            if (childName.EndsWith("0", System.StringComparison.Ordinal))
            {
                children[i].name = childName.Substring(0, childName.Length - 1) + rowIndex;
            }
        }
    }

    private void ResetRoleLoadoutState()
    {
        roleLoadoutRequestVersion++;
        roleLoadoutData = null;
        roleLoadoutNpcId = 0L;
        roleLoadoutLoading = false;
        roleLoadoutError = string.Empty;
    }

    private void EnsureRoleLoadout(RoleDisplayEntry entry)
    {
        if (!HasAuthSession() || entry == null || entry.player == null || entry.player.playerNpcId <= 0L)
        {
            ResetRoleLoadoutState();
            return;
        }

        long playerNpcId = entry.player.playerNpcId;
        if (roleLoadoutNpcId == playerNpcId
            && (roleLoadoutLoading || roleLoadoutData != null || !string.IsNullOrEmpty(roleLoadoutError)))
        {
            return;
        }

        roleLoadoutNpcId = playerNpcId;
        roleLoadoutData = null;
        roleLoadoutLoading = true;
        roleLoadoutError = string.Empty;
        int requestVersion = ++roleLoadoutRequestVersion;
        StartCoroutine(LoadRoleLoadout(playerNpcId, requestVersion));
    }

    private IEnumerator LoadRoleLoadout(long playerNpcId, int requestVersion)
    {
        UnityWebRequest request = CreateAuthorizedGet($"/equipment/loadout/{playerNpcId}");
        if (request == null)
        {
            if (requestVersion == roleLoadoutRequestVersion && roleLoadoutNpcId == playerNpcId)
            {
                roleLoadoutLoading = false;
                roleLoadoutError = requestCreationError;
                RenderRolePanel();
            }
            yield break;
        }

        using (request)
        {
            yield return request.SendWebRequest();
            if (requestVersion != roleLoadoutRequestVersion || roleLoadoutNpcId != playerNpcId)
            {
                yield break;
            }

            if (HandleUnauthorizedResponse(request))
            {
                roleLoadoutLoading = false;
                yield break;
            }

            RoleLoadoutApiResponse response = ParseJson<RoleLoadoutApiResponse>(request.downloadHandler.text);
            if (request.result != UnityWebRequest.Result.Success
                || response == null
                || response.code != 200
                || response.data == null)
            {
                roleLoadoutError = response == null
                    ? ApiRequestUtility.GetErrorMessage(request, "请求失败")
                    : GetApiError(response);
            }
            else
            {
                roleLoadoutData = response.data;
                roleLoadoutError = string.Empty;
            }
        }

        roleLoadoutLoading = false;
        RenderRolePanel();
    }

    private void EnsureRoleAutoUpgradePreview(RoleDisplayEntry entry)
    {
        if (!HasAuthSession() || entry == null || entry.player == null || entry.player.playerNpcId <= 0L)
        {
            return;
        }

        long playerNpcId = entry.player.playerNpcId;
        if (roleAutoUpgradePreviewNpcId == playerNpcId
            && (roleAutoUpgradePreviewRunning || roleAutoUpgradePreview != null || !string.IsNullOrEmpty(roleAutoUpgradePreviewError)))
        {
            return;
        }

        if (roleAutoUpgradePreviewNpcId != playerNpcId)
        {
            roleAutoUpgradeIdempotencyKey = string.Empty;
            roleAutoUpgradeRequestSignature = string.Empty;
        }

        int currentLevel = Mathf.Max(1, entry.player.level);
        int maxLevel = entry.catalog.maxLevel > 0 ? entry.catalog.maxLevel : 100;
        if (currentLevel >= maxLevel)
        {
            roleAutoUpgradePreview = null;
            roleAutoUpgradePreviewNpcId = playerNpcId;
            roleAutoUpgradePreviewRunning = false;
            roleAutoUpgradePreviewError = string.Empty;
            return;
        }

        roleAutoUpgradePreview = null;
        roleAutoUpgradePreviewNpcId = playerNpcId;
        roleAutoUpgradePreviewRunning = true;
        roleAutoUpgradePreviewError = string.Empty;
        int requestVersion = ++roleAutoUpgradePreviewRequestVersion;
        StartCoroutine(LoadRoleAutoUpgradePreview(playerNpcId, maxLevel, requestVersion));
    }

    private IEnumerator LoadRoleAutoUpgradePreview(long playerNpcId, int targetLevel, int requestVersion)
    {
        UnityWebRequest request = CreateAuthorizedGet($"/npc/{playerNpcId}/auto-upgrade-preview?targetLevel={Mathf.Clamp(targetLevel, 1, 100)}");
        if (request == null)
        {
            if (requestVersion == roleAutoUpgradePreviewRequestVersion && roleAutoUpgradePreviewNpcId == playerNpcId)
            {
                roleAutoUpgradePreviewRunning = false;
                roleAutoUpgradePreviewError = requestCreationError;
                RenderRolePanel();
            }
            yield break;
        }

        using (request)
        {
            yield return request.SendWebRequest();
            if (requestVersion != roleAutoUpgradePreviewRequestVersion
                || roleAutoUpgradePreviewNpcId != playerNpcId
                || rolePanelObject == null
                || !rolePanelObject.activeInHierarchy)
            {
                yield break;
            }
            if (HandleUnauthorizedResponse(request))
            {
                roleAutoUpgradePreviewRunning = false;
                yield break;
            }

            RoleAutoUpgradePreviewApiResponse response = ParseJson<RoleAutoUpgradePreviewApiResponse>(request.downloadHandler.text);
            if (request.result != UnityWebRequest.Result.Success || response == null || response.code != 200 || response.data == null)
            {
                roleAutoUpgradePreviewError = response == null
                    ? ApiRequestUtility.GetErrorMessage(request, "请求失败")
                    : GetApiError(response);
            }
            else
            {
                roleAutoUpgradePreview = response.data;
                roleAutoUpgradePreviewError = string.Empty;
            }
        }

        roleAutoUpgradePreviewRunning = false;
        RenderRolePanel();
    }

    private IEnumerator AutoUpgradeRole(RolePlayerEntry player, int fallbackTargetLevel)
    {
        if (player == null || player.playerNpcId <= 0L || roleUpgradeRunning) yield break;

        bool hasMatchingPreview = roleAutoUpgradePreview != null
            && roleAutoUpgradePreviewNpcId == player.playerNpcId;
        int currentLevel = hasMatchingPreview
            ? Mathf.Max(1, roleAutoUpgradePreview.currentLevel)
            : Mathf.Max(1, player.level);
        int payableTargetLevel = hasMatchingPreview
            ? roleAutoUpgradePreview.payableTargetLevel
            : Mathf.Max(currentLevel, fallbackTargetLevel);
        if (payableTargetLevel <= currentLevel)
        {
            roleStatusMessage = string.IsNullOrEmpty(roleAutoUpgradePreviewError) ? "角色已经无法继续升级" : roleAutoUpgradePreviewError;
            RenderRolePanel();
            yield break;
        }
        int targetLevel = hasMatchingPreview && roleAutoUpgradePreview.requestedTargetLevel > currentLevel
            ? roleAutoUpgradePreview.requestedTargetLevel
            : payableTargetLevel;

        string planFingerprint = roleAutoUpgradePreview == null ? string.Empty : roleAutoUpgradePreview.planFingerprint;
        if (string.IsNullOrEmpty(planFingerprint))
        {
            roleStatusMessage = "升级方案已失效，请重新读取后再试";
            ResetRoleAutoUpgradePreview();
            RenderRolePanel();
            yield break;
        }

        string requestSignature = GameSession.PlayerId
            + ":"
            + player.playerNpcId
            + ":"
            + currentLevel
            + ":"
            + targetLevel
            + ":"
            + planFingerprint;
        roleUpgradeRunning = true;
        if (!roleAutoUpgradePendingKeys.TryGetValue(requestSignature, out string pendingIdempotencyKey)
            || !Guid.TryParse(pendingIdempotencyKey, out _))
        {
            pendingIdempotencyKey = Guid.NewGuid().ToString("D");
            roleAutoUpgradePendingKeys[requestSignature] = pendingIdempotencyKey;
        }
        roleAutoUpgradeIdempotencyKey = pendingIdempotencyKey;
        roleAutoUpgradeRequestSignature = requestSignature;
        roleStatusMessage = "正在执行角色一键升级...";
        RenderRolePanel();

        string json = JsonUtility.ToJson(new RoleAutoUpgradeRequest
        {
            playerNpcId = player.playerNpcId,
            expectedCurrentLevel = currentLevel,
            targetLevel = targetLevel,
            planFingerprint = planFingerprint
        });
        if (!ApiRequestUtility.TryCreateJsonRequest(
            "/npc/auto-upgrade",
            UnityWebRequest.kHttpVerbPOST,
            json,
            true,
            out UnityWebRequest request,
            out string error))
        {
            roleUpgradeRunning = false;
            roleStatusMessage = error;
            RenderRolePanel();
            yield break;
        }

        ApiRequestUtility.SetIdempotencyKey(request, roleAutoUpgradeIdempotencyKey);
        using (request)
        {
            yield return request.SendWebRequest();
            if (HandleUnauthorizedResponse(request))
            {
                roleUpgradeRunning = false;
                yield break;
            }

            RoleAutoUpgradeApiResponse response = ParseJson<RoleAutoUpgradeApiResponse>(request.downloadHandler.text);
            if (request.result != UnityWebRequest.Result.Success || response == null || response.code != 200 || response.data == null)
            {
                bool definitiveRejection = response != null
                    && response.code != 200
                    && request.responseCode > 0
                    && request.responseCode < 500;
                roleUpgradeRunning = false;
                roleStatusMessage = "角色一键升级失败：" + (response == null
                    ? ApiRequestUtility.GetErrorMessage(request, "请求失败")
                    : GetApiError(response));
                if (definitiveRejection)
                {
                    roleAutoUpgradePendingKeys.Remove(requestSignature);
                    roleAutoUpgradePreview = null;
                    roleAutoUpgradePreviewNpcId = 0L;
                    roleAutoUpgradePreviewError = string.Empty;
                    roleAutoUpgradeIdempotencyKey = string.Empty;
                    roleAutoUpgradeRequestSignature = string.Empty;
                }
                RenderRolePanel();
                yield break;
            }

            roleAutoUpgradePendingKeys.Remove(requestSignature);
            roleStatusMessage = $"角色已升级到 Lv.{response.data.reachedLevel}，服务器已同步资源";
        }

        roleUpgradeRunning = false;
        ResetRoleAutoUpgradePreview();
        yield return RefreshGeneralInventoryAfterRoleMutation();
        yield return LoadRolePanelData(roleRequestVersion, GameSession.PlayerId);
    }

    private IEnumerator GetRoleAcquisitionGuide(int npcId)
    {
        ClearPendingRoleAcquisitionRoute();
        UnityWebRequest request = CreateAuthorizedGet($"/npc/{npcId}/acquisition-guide");
        if (request == null)
        {
            roleStatusMessage = requestCreationError;
            RenderRolePanel();
            yield break;
        }

        using (request)
        {
            yield return request.SendWebRequest();
            if (HandleUnauthorizedResponse(request))
            {
                yield break;
            }

            RoleAcquisitionGuideApiResponse response = ParseJson<RoleAcquisitionGuideApiResponse>(request.downloadHandler.text);
            if (request.result != UnityWebRequest.Result.Success || response == null || response.code != 200 || response.data == null)
            {
                roleStatusMessage = "获取指引读取失败：" + (response == null
                    ? ApiRequestUtility.GetErrorMessage(request, "请求失败")
                    : GetApiError(response));
                RenderRolePanel();
                yield break;
            }

            RoleAcquisitionGuideData guide = response.data;
            ClearPendingRoleAcquisitionRoute();
            DateTime expiresAt = default(DateTime);
            if (guide.contractVersion > 1)
            {
                roleStatusMessage = "角色获取协议版本过高，请更新客户端";
                RenderRolePanel();
                yield break;
            }

            if (!string.IsNullOrEmpty(guide.instructionExpiresAt)
                && !DateTime.TryParse(
                    guide.instructionExpiresAt,
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                    out expiresAt))
            {
                roleStatusMessage = "获取指引时间格式无效，请重新点击获取";
                RenderRolePanel();
                yield break;
            }

            if (!string.IsNullOrEmpty(guide.instructionExpiresAt)
                && DateTime.UtcNow > expiresAt)
            {
                roleStatusMessage = "获取指引已过期，请重新点击获取";
                RenderRolePanel();
                yield break;
            }

            if (string.Equals(guide.action, "SHOW_TOAST", StringComparison.OrdinalIgnoreCase))
            {
                roleStatusMessage = string.IsNullOrEmpty(guide.message) ? "当前暂不可获取" : guide.message;
                RenderRolePanel();
                yield break;
            }

            if (!string.Equals(guide.action, "REDIRECT", StringComparison.OrdinalIgnoreCase))
            {
                roleStatusMessage = "服务器返回了不支持的获取动作";
                RenderRolePanel();
                yield break;
            }

            RouteRoleAcquisitionGuide(guide);
        }
    }

    private void RouteRoleAcquisitionGuide(RoleAcquisitionGuideData guide)
    {
        ClearPendingRoleAcquisitionRoute();
        if (guide == null)
        {
            roleStatusMessage = "Acquisition route is unavailable.";
            RenderRolePanel();
            return;
        }

        if (!string.Equals(guide.status, "AVAILABLE", StringComparison.OrdinalIgnoreCase))
        {
            roleStatusMessage = string.IsNullOrEmpty(guide.message)
                ? "This acquisition route is no longer available."
                : guide.message;
            RenderRolePanel();
            return;
        }

        string routeKey = guide.routeKey ?? string.Empty;
        switch (routeKey.ToUpperInvariant())
        {
            case "CARD_DRAW":
                if (!TryValidateCardDrawRoute(guide))
                {
                    roleStatusMessage = "抽奖入口参数无效";
                    RenderRolePanel();
                    break;
                }
                HideRolePanel();
                ShowLotteryContent(guide.routeParams.poolCode, guide.routeParams.highlightNpcId);
                break;
            case "PLAYER_TASK":
                if (!TryValidatePlayerTaskRoute(guide))
                {
                    roleStatusMessage = "任务入口参数无效";
                    RenderRolePanel();
                    break;
                }
                HideRolePanel();
                OpenServerTasks("daily", guide.routeParams.taskCode);
                break;
            case "SIGN_IN":
                if (!TryValidateSignInRoute(guide, out string normalizedPlanCode))
                {
                    roleStatusMessage = "签到入口参数无效";
                    RenderRolePanel();
                    break;
                }
                HideRolePanel();
                OpenServerSignIn(normalizedPlanCode);
                break;
            case "MAIL":
                if (!TryValidateMailRoute(guide))
                {
                    roleStatusMessage = "邮件入口参数无效";
                    RenderRolePanel();
                    break;
                }
                HideRolePanel();
                ShowMailContent(guide.routeParams.mailId);
                break;
            case "IDLE_ADVENTURE":
                if (!TryValidateIdleAdventureRoute(guide, out string normalizedModeCode))
                {
                    roleStatusMessage = "挂机入口参数无效";
                    RenderRolePanel();
                    break;
                }
                guide.routeParams.modeCode = normalizedModeCode;
                SavePendingRoleAcquisitionRoute("IDLE_ADVENTURE", guide.routeParams, guide.instructionExpiresAt);
                HideRolePanel();
                SceneManager.LoadScene(IdleAdventureSceneName);
                break;
            default:
                roleStatusMessage = string.IsNullOrEmpty(guide.message) ? "暂无可用获取入口" : guide.message;
                RenderRolePanel();
                break;
        }
    }

    private bool TryValidateCardDrawRoute(RoleAcquisitionGuideData guide)
    {
        RoleAcquisitionRouteParams route = guide == null ? null : guide.routeParams;
        if (route == null
            || !IsValidRoleRouteToken(route.poolCode)
            || route.highlightNpcId <= 0)
        {
            return false;
        }

        return guide.npcId <= 0 || route.highlightNpcId == guide.npcId;
    }

    private bool TryValidatePlayerTaskRoute(RoleAcquisitionGuideData guide)
    {
        return guide != null
            && guide.routeParams != null
            && IsValidRoleRouteToken(guide.routeParams.taskCode);
    }

    private bool TryValidateSignInRoute(RoleAcquisitionGuideData guide, out string planCode)
    {
        planCode = string.Empty;
        if (guide == null || guide.routeParams == null || !IsValidRoleRouteToken(guide.routeParams.planCode))
        {
            return false;
        }

        string normalized = NormalizeRoleRouteToken(guide.routeParams.planCode).ToUpperInvariant();
        if (normalized != "NEWBIE" && normalized != "MONTHLY")
        {
            return false;
        }

        planCode = normalized;
        return true;
    }

    private bool TryValidateMailRoute(RoleAcquisitionGuideData guide)
    {
        return guide != null
            && guide.routeParams != null
            && guide.routeParams.mailId > 0L;
    }

    private bool TryValidateIdleAdventureRoute(RoleAcquisitionGuideData guide, out string modeCode)
    {
        modeCode = string.Empty;
        RoleAcquisitionRouteParams route = guide == null ? null : guide.routeParams;
        if (route == null
            || !IsValidRoleRouteToken(route.modeCode)
            || !IsValidRoleRouteToken(route.poolKey)
            || route.stage < 1
            || route.stage > 10000)
        {
            return false;
        }

        string normalized = NormalizeRoleRouteToken(route.modeCode).ToUpperInvariant();
        if (normalized != "IDLE_ADVENTURE"
            && normalized != "IDLE_ADVENTURE_MODE"
            && normalized != "BATTLE")
        {
            return false;
        }

        modeCode = normalized;
        return true;
    }

    private static string NormalizeRoleRouteToken(string value)
    {
        return (value ?? string.Empty).Trim();
    }

    private static bool IsValidRoleRouteToken(string value)
    {
        string token = NormalizeRoleRouteToken(value);
        if (string.IsNullOrEmpty(token) || token.Length > MaxRoleAcquisitionRouteTokenLength)
        {
            return false;
        }

        for (int i = 0; i < token.Length; i++)
        {
            if (char.IsControl(token[i]))
            {
                return false;
            }
        }

        return true;
    }

    private void SavePendingRoleAcquisitionRoute(
        string routeKey,
        RoleAcquisitionRouteParams route,
        string instructionExpiresAt)
    {
        ClearPendingRoleAcquisitionRouteStorage();
        if (route == null || string.IsNullOrEmpty(routeKey))
        {
            return;
        }

        PlayerPrefs.SetString(PendingRoleAcquisitionRouteKey, routeKey);
        PlayerPrefs.SetInt(PendingRoleAcquisitionRoutePlayerIdKey, GameSession.PlayerId);
        PlayerPrefs.SetString(PendingRoleAcquisitionRouteExpiresAtKey, instructionExpiresAt ?? string.Empty);
        PlayerPrefs.SetString(PendingRoleAcquisitionRoutePoolCodeKey, NormalizeRoleRouteToken(route.poolCode));
        PlayerPrefs.SetInt(PendingRoleAcquisitionRouteHighlightNpcIdKey, Mathf.Max(0, route.highlightNpcId));
        PlayerPrefs.SetString(PendingRoleAcquisitionRouteTaskCodeKey, NormalizeRoleRouteToken(route.taskCode));
        PlayerPrefs.SetString(PendingRoleAcquisitionRoutePlanCodeKey, NormalizeRoleRouteToken(route.planCode));
        PlayerPrefs.SetString(PendingRoleAcquisitionRouteModeCodeKey, NormalizeRoleRouteToken(route.modeCode));
        PlayerPrefs.SetInt(PendingRoleAcquisitionRouteStageKey, Mathf.Max(0, route.stage));
        PlayerPrefs.SetString(PendingRoleAcquisitionRoutePoolKeyKey, NormalizeRoleRouteToken(route.poolKey));
        PlayerPrefs.SetString(
            PendingRoleAcquisitionRouteMailIdKey,
            route.mailId > 0L ? route.mailId.ToString(CultureInfo.InvariantCulture) : string.Empty);
        PlayerPrefs.Save();
    }

    private void ClearPendingRoleAcquisitionRoute()
    {
        ClearPendingRoleAcquisitionRouteStorage();
        pendingCardDrawPoolCode = string.Empty;
        pendingCardDrawHighlightNpcId = 0;
        cardDrawRoutePoolMismatch = false;
        pendingServerTaskCode = string.Empty;
        pendingMailRouteId = 0L;
    }

    private static void ClearPendingRoleAcquisitionRouteStorage()
    {
        PlayerPrefs.DeleteKey(PendingRoleAcquisitionRouteKey);
        PlayerPrefs.DeleteKey(PendingRoleAcquisitionRoutePlayerIdKey);
        PlayerPrefs.DeleteKey(PendingRoleAcquisitionRouteExpiresAtKey);
        PlayerPrefs.DeleteKey(PendingRoleAcquisitionRoutePoolCodeKey);
        PlayerPrefs.DeleteKey(PendingRoleAcquisitionRouteHighlightNpcIdKey);
        PlayerPrefs.DeleteKey(PendingRoleAcquisitionRouteTaskCodeKey);
        PlayerPrefs.DeleteKey(PendingRoleAcquisitionRoutePlanCodeKey);
        PlayerPrefs.DeleteKey(PendingRoleAcquisitionRouteModeCodeKey);
        PlayerPrefs.DeleteKey(PendingRoleAcquisitionRouteStageKey);
        PlayerPrefs.DeleteKey(PendingRoleAcquisitionRoutePoolKeyKey);
        PlayerPrefs.DeleteKey(PendingRoleAcquisitionRouteMailIdKey);
        PlayerPrefs.Save();
    }

    private void HideRolePanel()
    {
        roleRequestVersion++;
        HomePageScenePanel panel = GetRegisteredScenePanel(HomePageScenePanelType.Role);
        if (panel != null)
        {
            panel.SetVisible(false);
        }

        rolePanelObject = null;
        rolePanelLoading = false;
        roleUpgradeRunning = false;
    }

    private void RefreshRolePanelFromRealtime(string acquisitionId)
    {
        if (!string.IsNullOrEmpty(acquisitionId) && !roleAcquisitionEventIds.Add(acquisitionId))
        {
            return;
        }

        if (rolePanelObject != null && rolePanelObject.activeInHierarchy && HasAuthSession() && !rolePanelLoading)
        {
            roleRequestVersion++;
            StartCoroutine(LoadRolePanelData(roleRequestVersion, GameSession.PlayerId));
        }
    }

    private static string[] GetRoleIconKeys(RoleDisplayEntry entry)
    {
        if (entry == null)
        {
            return new string[0];
        }

        int catalogNpcId = entry.catalog == null ? 0 : entry.catalog.npcId;
        int playerNpcId = entry.player == null ? 0 : entry.player.npcId;
        return new[]
        {
            entry.catalog == null ? null : entry.catalog.icon,
            entry.player == null ? null : entry.player.icon,
            entry.catalog == null ? null : entry.catalog.npcCode,
            entry.player == null ? null : entry.player.npcCode,
            entry.catalog == null ? null : entry.catalog.modelKey,
            entry.player == null ? null : entry.player.modelKey,
            catalogNpcId > 0 ? catalogNpcId.ToString(CultureInfo.InvariantCulture) : null,
            playerNpcId > 0 ? playerNpcId.ToString(CultureInfo.InvariantCulture) : null,
            catalogNpcId > 0 ? "Npc_" + catalogNpcId.ToString(CultureInfo.InvariantCulture) : null,
            playerNpcId > 0 ? "Npc_" + playerNpcId.ToString(CultureInfo.InvariantCulture) : null
        };
    }

    private static string[] GetRoleModelKeys(RoleDisplayEntry entry)
    {
        if (entry == null)
        {
            return new string[0];
        }

        int catalogNpcId = entry.catalog == null ? 0 : entry.catalog.npcId;
        int playerNpcId = entry.player == null ? 0 : entry.player.npcId;
        return new[]
        {
            entry.catalog == null ? null : entry.catalog.modelKey,
            entry.player == null ? null : entry.player.modelKey,
            entry.catalog == null ? null : entry.catalog.icon,
            entry.player == null ? null : entry.player.icon,
            entry.catalog == null ? null : entry.catalog.npcCode,
            entry.player == null ? null : entry.player.npcCode,
            catalogNpcId > 0 ? catalogNpcId.ToString(CultureInfo.InvariantCulture) : null,
            playerNpcId > 0 ? playerNpcId.ToString(CultureInfo.InvariantCulture) : null,
            catalogNpcId > 0 ? "Npc_" + catalogNpcId.ToString(CultureInfo.InvariantCulture) : null,
            playerNpcId > 0 ? "Npc_" + playerNpcId.ToString(CultureInfo.InvariantCulture) : null
        };
    }

    private void ApplyRoleIcon(Image image, TMP_Text fallback, string roleName, string[] iconKeys, bool preferFullPortrait = false)
    {
        if (image == null)
        {
            return;
        }

        Sprite sprite = ResolveRoleSprite(iconKeys, preferFullPortrait);

        if (sprite != null)
        {
            image.sprite = sprite;
        }
        image.enabled = sprite != null;
        if (fallback != null)
        {
            fallback.gameObject.SetActive(sprite == null);
            fallback.text = string.IsNullOrEmpty(roleName) ? "NPC" : roleName.Substring(0, 1);
        }

        if (sprite == null)
        {
            Debug.LogWarning("Role sprite was not found for: " + (string.IsNullOrEmpty(roleName) ? "NPC" : roleName), image);
        }
    }

    private Sprite ResolveRoleSprite(string[] iconKeys, bool preferFullPortrait)
    {
        if (iconKeys == null)
        {
            return null;
        }

        Sprite boundSprite = FindBoundRoleSprite(iconKeys, preferFullPortrait);
        if (boundSprite != null)
        {
            return boundSprite;
        }

        for (int keyIndex = 0; keyIndex < iconKeys.Length; keyIndex++)
        {
            string normalizedKey = NormalizeRoleAssetKey(iconKeys[keyIndex]);
            if (string.IsNullOrEmpty(normalizedKey))
            {
                continue;
            }

            string[] candidates = preferFullPortrait
                ? new[]
                {
                    "_Project/Art/UI/角色/Q版/" + normalizedKey + ".png"
                }
                : new[]
                {
                    "_Project/Art/UI/角色/头像/" + normalizedKey + ".png"
                };

            for (int candidateIndex = 0; candidateIndex < candidates.Length; candidateIndex++)
            {
                Sprite sprite = LoadSpriteFromAsset(candidates[candidateIndex]);
                if (sprite != null)
                {
                    return sprite;
                }
            }
        }

        return null;
    }

    private Sprite FindBoundRoleSprite(string[] iconKeys, bool preferFullPortrait)
    {
        RoleSpriteBinding[] bindings = preferFullPortrait ? roleModelBindings : roleIconBindings;
        if (bindings == null || iconKeys == null)
        {
            return null;
        }

        for (int keyIndex = 0; keyIndex < iconKeys.Length; keyIndex++)
        {
            string normalizedKey = NormalizeRoleAssetKey(iconKeys[keyIndex]);
            if (string.IsNullOrEmpty(normalizedKey))
            {
                continue;
            }

            for (int bindingIndex = 0; bindingIndex < bindings.Length; bindingIndex++)
            {
                RoleSpriteBinding binding = bindings[bindingIndex];
                if (binding != null && binding.sprite != null
                    && AreRoleAssetKeysEqual(binding.key, normalizedKey))
                {
                    return binding.sprite;
                }
            }
        }

        return null;
    }

    private static bool AreRoleAssetKeysEqual(string left, string right)
    {
        string normalizedLeft = NormalizeRoleAssetKey(left);
        string normalizedRight = NormalizeRoleAssetKey(right);
        if (string.Equals(normalizedLeft, normalizedRight, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        const string npcPrefix = "npc_";
        if (normalizedLeft.StartsWith(npcPrefix, StringComparison.OrdinalIgnoreCase))
        {
            normalizedLeft = normalizedLeft.Substring(npcPrefix.Length);
        }
        if (normalizedRight.StartsWith(npcPrefix, StringComparison.OrdinalIgnoreCase))
        {
            normalizedRight = normalizedRight.Substring(npcPrefix.Length);
        }

        return string.Equals(normalizedLeft, normalizedRight, StringComparison.OrdinalIgnoreCase);
    }

    private static string NormalizeRoleAssetKey(string key)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return string.Empty;
        }

        string normalizedKey = key.Trim().Replace('\\', '/');
        int separatorIndex = normalizedKey.LastIndexOf('/');
        if (separatorIndex >= 0)
        {
            normalizedKey = normalizedKey.Substring(separatorIndex + 1);
        }

        int extensionIndex = normalizedKey.LastIndexOf('.');
        if (extensionIndex > 0)
        {
            normalizedKey = normalizedKey.Substring(0, extensionIndex);
        }

        return normalizedKey;
    }

    private static string FormatRoleQualityForDisplay(string quality)
    {
        string value = (quality ?? string.Empty).Trim().ToUpperInvariant();
        if (value == "COMMON" || value == "NORMAL" || value == "WHITE" || value == "\u666e\u901a" || value == "\u767d\u8272")
        {
            return "\u666e\u901a";
        }
        if (value == "FINE" || value == "UNCOMMON" || value == "GREEN" || value == "\u7cbe\u826f" || value == "\u7eff\u8272")
        {
            return "\u7cbe\u826f";
        }
        if (value == "EXCELLENT" || value == "RARE" || value == "BLUE" || value == "\u4f18\u79c0" || value == "\u84dd\u8272")
        {
            return "\u4f18\u79c0";
        }
        if (value == "EPIC" || value == "PURPLE" || value == "\u53f2\u8bd7" || value == "\u7d2b\u8272")
        {
            return "\u53f2\u8bd7";
        }
        if (value == "LEGENDARY" || value == "MYTHIC" || value == "SSR" || value == "GOLD"
            || value == "RED" || value == "LUXURY" || value == "\u4f20\u8bf4" || value == "\u91d1\u8272" || value == "\u7ea2\u8272")
        {
            return "\u4f20\u8bf4";
        }

        return "\u666e\u901a";
    }

    private static string GetRoleStatusLabelForDisplay(RoleDisplayEntry entry)
    {
        if (entry == null)
        {
            return "\u672a\u77e5";
        }
        if (entry.owned)
        {
            return "\u5df2\u83b7\u53d6";
        }

        string status = entry.catalog.acquisition == null ? string.Empty : entry.catalog.acquisition.status;
        switch ((status ?? string.Empty).Trim().ToUpperInvariant())
        {
            case "AVAILABLE": return "\u53ef\u83b7\u53d6";
            case "LOCKED": return "\u5f85\u89e3\u9501";
            case "UPCOMING": return "\u5373\u5c06\u5f00\u653e";
            case "ENDED": return "\u6d3b\u52a8\u7ed3\u675f";
            case "UNAVAILABLE": return "\u6682\u65e0\u9014\u5f84";
            default: return "\u672a\u83b7\u53d6";
        }
    }

    private static string FormatRoleQuality(string quality)
    {
        return string.IsNullOrEmpty(quality) ? "未知" : quality;
    }

    private Sprite GetRoleQualityBackground(string quality)
    {
        string value = (quality ?? string.Empty).Trim().ToUpperInvariant();
        if (value == "COMMON" || value == "NORMAL" || value == "WHITE" || value == "\u666e\u901a" || value == "\u767d\u8272")
        {
            return roleQualityWhiteBackground;
        }
        if (value == "FINE" || value == "UNCOMMON" || value == "GREEN" || value == "\u7cbe\u826f" || value == "\u7eff\u8272")
        {
            return roleQualityGreenBackground;
        }
        if (value == "EXCELLENT" || value == "RARE" || value == "BLUE" || value == "\u4f18\u79c0" || value == "\u84dd\u8272")
        {
            return roleQualityBlueBackground;
        }
        if (value == "EPIC" || value == "PURPLE" || value == "\u53f2\u8bd7" || value == "\u7d2b\u8272")
        {
            return roleQualityPurpleBackground;
        }
        if (value == "LEGENDARY" || value == "MYTHIC" || value == "SSR" || value == "GOLD"
            || value == "RED" || value == "LUXURY" || value == "\u4f20\u8bf4" || value == "\u91d1\u8272" || value == "\u7ea2\u8272")
        {
            return roleQualityGoldBackground;
        }

        return roleQualityWhiteBackground;
    }

    private static string GetRoleStatusLabel(RoleDisplayEntry entry)
    {
        if (entry == null)
        {
            return "未知";
        }

        if (entry.owned)
        {
            return "已获得";
        }

        string status = entry.catalog.acquisition == null ? string.Empty : entry.catalog.acquisition.status;
        switch ((status ?? string.Empty).ToUpperInvariant())
        {
            case "AVAILABLE": return "可获得";
            case "LOCKED": return "待解锁";
            case "UPCOMING": return "即将开放";
            case "ENDED": return "活动结束";
            case "UNAVAILABLE": return "暂无途径";
            default: return "待获得";
        }
    }

    private static string FormatRoleCombatAttributeForDisplay(RoleDisplayEntry entry)
    {
        string attribute = entry == null || entry.catalog == null
            ? string.Empty
            : entry.catalog.combatAttribute;
        if (string.IsNullOrWhiteSpace(attribute) && entry != null && entry.player != null)
        {
            attribute = entry.player.combatAttribute;
        }

        switch ((attribute ?? string.Empty).Trim().ToUpperInvariant())
        {
            case "PHYSICAL": return "\u7269\u7406";
            case "FIRE": return "\u706b";
            case "WATER": return "\u6c34";
            case "WOOD": return "\u6728";
            case "EARTH": return "\u571f";
            case "ICE": return "\u51b0";
            case "THUNDER": return "\u96f7";
            default: return "\u672a\u77e5";
        }
    }

    private string BuildRoleBattleStatsText(RoleDisplayEntry entry)
    {
        if (entry == null || entry.player == null)
        {
            return "\u6218\u6597\u5c5e\u6027  \u672a\u83b7\u53d6\u89d2\u8272";
        }

        if (roleLoadoutLoading && roleLoadoutNpcId == entry.player.playerNpcId)
        {
            return "\u6218\u6597\u5c5e\u6027  \u6b63\u5728\u8bfb\u53d6\u670d\u52a1\u5668\u6570\u636e...";
        }

        if (!string.IsNullOrEmpty(roleLoadoutError) && roleLoadoutNpcId == entry.player.playerNpcId)
        {
            return "\u6218\u6597\u5c5e\u6027  \u8bfb\u53d6\u5931\u8d25\uff1a" + roleLoadoutError;
        }

        if (roleLoadoutData == null || roleLoadoutNpcId != entry.player.playerNpcId)
        {
            return "\u6218\u6597\u5c5e\u6027  \u6682\u65e0\u670d\u52a1\u5668\u6570\u636e";
        }

        return $"\u6218\u6597\u5c5e\u6027  \u751f\u547d {roleLoadoutData.totalHealth}    \u653b\u51fb {roleLoadoutData.totalAttack}    \u9632\u5fa1 {roleLoadoutData.totalDefense}";
    }

    private string BuildRoleEquipmentText(RoleDisplayEntry entry)
    {
        if (entry == null || entry.player == null)
        {
            return "已穿戴装备  未获得角色";
        }

        if (roleLoadoutLoading && roleLoadoutNpcId == entry.player.playerNpcId)
        {
            return "已穿戴装备  正在读取服务器数据...";
        }

        if (!string.IsNullOrEmpty(roleLoadoutError) && roleLoadoutNpcId == entry.player.playerNpcId)
        {
            return "已穿戴装备  读取失败：" + roleLoadoutError;
        }

        if (roleLoadoutData == null || roleLoadoutNpcId != entry.player.playerNpcId)
        {
            return "已穿戴装备  暂无服务器数据";
        }

        if (roleLoadoutData.equipment == null || roleLoadoutData.equipment.Length == 0)
        {
            return "已穿戴装备  暂无装备";
        }

        List<string> equipmentLabels = new List<string>();
        for (int i = 0; i < roleLoadoutData.equipment.Length; i++)
        {
            RoleLoadoutEquipmentData equipment = roleLoadoutData.equipment[i];
            if (equipment == null)
            {
                continue;
            }

            string equipmentName = string.IsNullOrEmpty(equipment.name) ? equipment.equipmentKey : equipment.name;
            if (string.IsNullOrEmpty(equipmentName))
            {
                equipmentName = "未命名装备";
            }

            string equipmentType = string.IsNullOrEmpty(equipment.equipmentType) ? "装备" : equipment.equipmentType;
            equipmentLabels.Add($"{equipmentType}：{equipmentName} Lv.{Mathf.Max(1, equipment.level)}");
        }

        return equipmentLabels.Count == 0
            ? "已穿戴装备  暂无装备"
            : "已穿戴装备  " + string.Join("  ", equipmentLabels.ToArray());
    }

    private string BuildRoleUpgradePreviewText(RoleDisplayEntry entry)
    {
        if (entry == null || entry.player == null)
        {
            return "升级预览  未获得角色";
        }

        int currentLevel = Mathf.Max(1, entry.player.level);
        int maxLevel = entry.catalog.maxLevel > 0 ? entry.catalog.maxLevel : 100;
        if (currentLevel >= maxLevel)
        {
            return "升级预览  已达到服务器等级上限";
        }

        if (roleAutoUpgradePreviewNpcId != entry.player.playerNpcId)
        {
            return "升级预览  等待服务器返回...";
        }

        if (roleAutoUpgradePreviewRunning)
        {
            return "升级预览  正在读取服务器升级方案...";
        }

        if (!string.IsNullOrEmpty(roleAutoUpgradePreviewError))
        {
            return "升级预览  " + roleAutoUpgradePreviewError;
        }

        if (roleAutoUpgradePreview == null)
        {
            return "升级预览  暂无服务器升级方案";
        }

        string preview = $"升级预览  Lv.{roleAutoUpgradePreview.currentLevel} → Lv.{roleAutoUpgradePreview.payableTargetLevel} / 目标 Lv.{roleAutoUpgradePreview.requestedTargetLevel}";
        if (!roleAutoUpgradePreview.targetReached && !string.IsNullOrEmpty(roleAutoUpgradePreview.stopReason))
        {
            preview += "  " + roleAutoUpgradePreview.stopReason;
        }

        if (roleAutoUpgradePreview.blockedRequirements != null
            && roleAutoUpgradePreview.blockedRequirements.Length > 0)
        {
            RoleAutoUpgradeBlockedRequirementResponse requirement = roleAutoUpgradePreview.blockedRequirements[0];
            if (requirement != null)
            {
                string requirementMessage = string.IsNullOrEmpty(requirement.message)
                    ? requirement.requirementType
                    : requirement.message;
                preview += "  " + requirementMessage;
            }
        }

        if (roleAutoUpgradePreview.upgradeSteps != null
            && roleAutoUpgradePreview.upgradeSteps.Length > 0)
        {
            RoleAutoUpgradeStepResponse lastStep = roleAutoUpgradePreview.upgradeSteps[roleAutoUpgradePreview.upgradeSteps.Length - 1];
            if (lastStep != null)
            {
                preview += $"\n预计属性 生命 {lastStep.afterHealth}  攻击 {lastStep.afterAttack}  防御 {lastStep.afterDefense}  速度 {lastStep.afterSpeed}";
            }
        }

        return preview;
    }

    private static string BuildRoleAcquisitionText(RoleDisplayEntry entry)
    {
        if (entry == null || entry.owned || entry.catalog.acquisition == null)
        {
            return entry != null && entry.owned ? "获取方式  已获得" : "获取方式  暂无服务器说明";
        }

        NpcAcquisitionEntry acquisition = entry.catalog.acquisition;
        string displayName = string.IsNullOrEmpty(acquisition.displayName) ? acquisition.channelType : acquisition.displayName;
        string message = string.IsNullOrEmpty(acquisition.message) ? string.Empty : "\n" + acquisition.message;
        return "获取方式  " + (string.IsNullOrEmpty(displayName) ? "暂无" : displayName) + message;
    }

    [Serializable]
    private sealed class RoleSpriteBinding
    {
        public string key;
        public Sprite sprite;
    }

    [Serializable]
    private sealed class RoleCatalogApiResponse : BasicApiResponse
    {
        public RoleCatalogEntry[] data;
    }

    [Serializable]
    private sealed class RoleCatalogEntry
    {
        public int npcId;
        public string npcCode;
        public string name;
        public string quality;
        public string icon;
        public string modelKey;
        public string description;
        public string combatAttribute;
        public int maxLevel;
        public float produceBonusRate;
        public bool owned;
        public NpcAcquisitionEntry acquisition;
        public int configVersion;
        public int contractVersion;
    }

    [Serializable]
    private sealed class NpcAcquisitionEntry
    {
        public string status;
        public string channelType;
        public string displayName;
        public string buttonText;
        public string message;
    }

    [Serializable]
    private sealed class RolePlayerApiResponse : BasicApiResponse
    {
        public RolePlayerEntry[] data;
    }

    [Serializable]
    private sealed class RolePlayerEntry
    {
        public long playerNpcId;
        public int npcId;
        public string npcCode;
        public string name;
        public string quality;
        public string icon;
        public string modelKey;
        public string description;
        public string combatAttribute;
        public int maxLevel;
        public int level;
        public string state;
        public long settledPlayerBuildingId;
        public long settledSceneId;
        public long settledPlayerLandId;
        public float produceBonusRate;
    }

    [Serializable]
    private sealed class RoleUpgradeApiResponse : BasicApiResponse
    {
        public RoleUpgradeData data;
    }

    [Serializable]
    private sealed class RoleAutoUpgradePreviewApiResponse : BasicApiResponse
    {
        public RoleAutoUpgradePreviewData data;
    }

    [Serializable]
    private sealed class RoleAutoUpgradePreviewData
    {
        public long playerNpcId;
        public int currentLevel;
        public int requestedTargetLevel;
        public int payableTargetLevel;
        public int upgradeLevelCount;
        public bool targetReached;
        public string outcome;
        public string stopReason;
        public int blockedLevel;
        public RoleAutoUpgradeBlockedRequirementResponse[] blockedRequirements;
        public string planFingerprint;
        public RoleAutoUpgradeStepResponse[] upgradeSteps;
    }

    [Serializable]
    private sealed class RoleAutoUpgradeRequest
    {
        public long playerNpcId;
        public int expectedCurrentLevel;
        public int targetLevel;
        public string planFingerprint;
    }

    [Serializable]
    private sealed class RoleAutoUpgradeApiResponse : BasicApiResponse
    {
        public RoleAutoUpgradeData data;
    }

    [Serializable]
    private sealed class RoleAutoUpgradeData
    {
        public long playerNpcId;
        public int reachedLevel;
        public int level;
        public string outcome;
        public bool targetReached;
        public RoleAutoUpgradeStepResponse[] upgradeSteps;
    }

    [Serializable]
    private sealed class RoleUpgradeData
    {
        public long playerNpcId;
        public string name;
        public int level;
    }

    [Serializable]
    private sealed class RoleAutoUpgradeBlockedRequirementResponse
    {
        public string requirementType;
        public string itemKey;
        public long itemId;
        public long requiredAmount;
        public long availableAmount;
        public string message;
    }

    [Serializable]
    private sealed class RoleAutoUpgradeStepResponse
    {
        public int targetLevel;
        public long beforeHealth;
        public long afterHealth;
        public long beforeAttack;
        public long afterAttack;
        public long beforeDefense;
        public long afterDefense;
        public long beforeSpeed;
        public long afterSpeed;
        public long health;
        public long attack;
        public long defense;
        public long speed;
        public long goldCost;
        public RoleAutoUpgradeBlockedRequirementResponse[] requirements;
    }

    [Serializable]
    private sealed class RoleAcquisitionGuideApiResponse : BasicApiResponse
    {
        public RoleAcquisitionGuideData data;
    }

    [Serializable]
    private sealed class RoleAcquisitionGuideData
    {
        public int npcId;
        public string status;
        public string action;
        public string channelType;
        public string sourceRefKey;
        public string routeKey;
        public string message;
        public int contractVersion;
        public string instructionExpiresAt;
        public RoleAcquisitionRouteParams routeParams;
    }

    [Serializable]
    private sealed class RoleAcquisitionRouteParams
    {
        public string poolCode;
        public int highlightNpcId;
        public string taskCode;
        public string planCode;
        public string modeCode;
        public int stage;
        public string poolKey;
        public long mailId;
    }

    [Serializable]
    private sealed class RoleLoadoutApiResponse : BasicApiResponse
    {
        public RoleLoadoutData data;
    }

    [Serializable]
    private sealed class RoleLoadoutData
    {
        public long playerNpcId;
        public long npcId;
        public int npcLevel;
        public long baseHealth;
        public long baseAttack;
        public long baseDefense;
        public long baseSpeed;
        public long equipmentHealthBonus;
        public long equipmentAttackBonus;
        public long equipmentDefenseBonus;
        public long equipmentSpeedBonus;
        public long totalHealth;
        public long totalAttack;
        public long totalDefense;
        public long totalSpeed;
        public RoleLoadoutEquipmentData[] equipment;
    }

    [Serializable]
    private sealed class RoleLoadoutEquipmentData
    {
        public long relationId;
        public long playerEquipmentId;
        public long equipmentId;
        public string equipmentKey;
        public string name;
        public string equipmentType;
        public string quality;
        public string icon;
        public string modelKey;
        public int level;
        public bool locked;
        public long healthBonus;
        public long attackBonus;
        public long defenseBonus;
        public long speedBonus;
    }

    private sealed class RoleDisplayEntry
    {
        public readonly RoleCatalogEntry catalog;
        public readonly RolePlayerEntry player;
        public readonly bool owned;

        public RoleDisplayEntry(RoleCatalogEntry catalog, RolePlayerEntry player, bool owned)
        {
            this.catalog = catalog;
            this.player = player;
            this.owned = owned;
        }
    }
}
