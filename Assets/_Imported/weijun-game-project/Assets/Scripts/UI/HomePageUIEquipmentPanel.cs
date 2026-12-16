using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;
using TMPro;
using Text = TMPro.TMP_Text;

public partial class HomePageUI
{
    private const int EquipmentColumns = 3;
    private const float EquipmentCellWidth = 104f;
    private const float EquipmentGridSidePadding = 8f;
    private const float EquipmentNameGap = 14f;
    private const float EquipmentNameHeight = 52f;

    [Header("Equipment quality backgrounds")]
    [SerializeField] private Sprite equipmentCommonBackground;
    [SerializeField] private Sprite equipmentFineBackground;
    [SerializeField] private Sprite equipmentExcellentBackground;
    [SerializeField] private Sprite equipmentEpicBackground;
    [SerializeField] private Sprite equipmentLegendaryBackground;
    [SerializeField] private EquipmentIconBinding[] equipmentIconBindings = new EquipmentIconBinding[0];

    [Header("Equipment list layout")]
    [Tooltip("Preferred spacing between generated equipment cells. Horizontal spacing can shrink to fit the viewport.")]
    [SerializeField] private Vector2 equipmentGridSpacing = new Vector2(20.232f, 37.209f);

    private RectTransform _equipmentItemParent;
    private RectTransform _equipmentRowTemplate;
    private readonly List<RectTransform> _equipmentRows = new List<RectTransform>();
    private int _equipmentReadVersion;
    private bool _equipmentDataReadSucceeded;
    private readonly Dictionary<string, Sprite> _equipmentIconCache = new Dictionary<string, Sprite>();
    private readonly Dictionary<long, EquipmentLoadoutData> _equipmentLoadouts = new Dictionary<long, EquipmentLoadoutData>();
    private readonly Dictionary<long, PlayerNpcResponse> _equipmentWearers = new Dictionary<long, PlayerNpcResponse>();
    private readonly HashSet<string> _equipmentUnknownQualities = new HashSet<string>();
    private readonly HashSet<string> _equipmentMissingIconKeys = new HashSet<string>();

    [Serializable]
    private sealed class EquipmentIconBinding
    {
        public string iconKey;
        public Sprite sprite;
    }

    private static readonly string[] EquipmentSlotIds = { "weapon", "helmet", "armor", "boots", "gloves" };
    private static readonly string[] EquipmentSlotLabels = { "武器", "头盔", "护甲", "靴子", "手套" };
    private Transform _equipmentCategoryRoot;
    private readonly List<Button> _equipmentCategoryButtons = new List<Button>();
    private int _equipmentSinglePreviewVersion;
    private int _equipmentAutoPreviewVersion;

    private GameObject equipmentPanelObject;
    private InventoryItemResponse[] currentEquipmentItems = new InventoryItemResponse[0];
    private InventoryItemResponse[] serverEquipmentWarehouse = new InventoryItemResponse[0];
    private PlayerNpcResponse[] serverPlayerNpcs = new PlayerNpcResponse[0];
    private EquipmentLoadoutData serverEquipmentLoadout;
    private bool equipmentServerBacked;
    private bool equipmentRefreshRunning;
    private bool equipmentMutationRunning;
    private int selectedEquipmentNpcIndex;
    private string activeEquipmentCategory = "all";
    private const float EquipmentCategoryButtonWidth = 128f;
    private const float EquipmentCategoryButtonHeight = 74f;
    private const float EquipmentCategorySpacing = 19f;
    private const int EquipmentCategoryFontSize = 28;
    private ScrollRect _equipmentCategoryScroll;
    private string selectedEquipmentItemKey = string.Empty;
    private string equipmentStatusMessage = string.Empty;
    private EquipmentUpgradePreviewData equipmentUpgradePreview;
    private long equipmentUpgradePreviewRequestId;
    private bool equipmentUpgradePreviewRunning;
    private string equipmentUpgradePreviewError = string.Empty;
    private EquipmentAutoUpgradePreviewData equipmentAutoUpgradePreview;
    private long equipmentAutoUpgradePreviewId;
    private bool equipmentAutoUpgradePreviewRunning;
    private string equipmentAutoUpgradePreviewError = string.Empty;
    private NpcAutoUpgradePreviewData npcAutoUpgradePreview;
    private long npcAutoUpgradePreviewId;
    private bool npcAutoUpgradePreviewRunning;
    private string npcAutoUpgradePreviewError = string.Empty;
    private string npcAutoUpgradeIdempotencyKey = string.Empty;
    private string equipmentAutoUpgradeIdempotencyKey = string.Empty;
    private string npcAutoUpgradeRequestSignature = string.Empty;
    private string equipmentAutoUpgradeRequestSignature = string.Empty;
    private readonly Dictionary<string, string> autoUpgradePendingKeys = new Dictionary<string, string>();

    private void ShowEquipmentPanel()
    {
        if (!PlayerFeatureAccess.IsUnlocked("EQUIPMENT")) { SetStatus(PlayerFeatureAccess.LockedReason("EQUIPMENT")); return; }
        LoadPendingEquipmentGrowthRequests();
        HideEquipmentPanel();
        HideSystemMailPanel();
        HideSignPanel();
        HideLotteryPanel();
        HideRechargePanel();
        HideTaskPanel();
        HideInventoryPanel();
        HideShopPanel();
        HideAnnouncementPanel();
        HideAccountProfilePanel();
        HideFriendsPanel();
        HideSettingsPanel();

        if (equipmentMutationRunning)
        {
            ShowEquipmentScenePanel(currentEquipmentItems, true, "正在处理装备操作，请稍候...");
            return;
        }

        activeEquipmentCategory = "all";
        selectedEquipmentItemKey = string.Empty;
        equipmentStatusMessage = string.Empty;
        serverPlayerNpcs = new PlayerNpcResponse[0];
        serverEquipmentWarehouse = new InventoryItemResponse[0];
        serverEquipmentLoadout = null;
        _equipmentLoadouts.Clear();
        _equipmentWearers.Clear();
        ResetEquipmentUpgradePreview();
        ResetEquipmentAutoUpgradePreviews();

        equipmentRefreshRunning = true;
        ShowEquipmentScenePanel(
            new InventoryItemResponse[0],
            true,
            "正在加载角色与装备...");
        StartCoroutine(GetEquipmentInventoryList());
        ResumePendingEquipmentGrowthRequest();
    }

    private void ShowEquipmentScenePanel(InventoryItemResponse[] items, bool serverBacked, string status)
    {
        HomePageScenePanel panel = OpenRegisteredScenePanel(HomePageScenePanelType.Equipment);
        if (panel == null)
        {
            SetLeftContent(
                "装备",
                BuildEquipmentFallbackText(items),
                "装备页面暂时无法打开");
            return;
        }

        currentEquipmentItems = items ?? new InventoryItemResponse[0];
        equipmentServerBacked = serverBacked;
        equipmentStatusMessage = status ?? string.Empty;
        equipmentPanelObject = panel.gameObject;
        RenderEquipmentScenePanel(panel.PanelRoot);
        ResetEquipmentScroll(panel.PanelRoot);
        SetStatus(equipmentStatusMessage);
    }

    private IEnumerator GetEquipmentInventoryList(bool allowHidden = false)
    {
        int readVersion = ++_equipmentReadVersion;
        string sessionToken = GameSession.Token;
        _equipmentDataReadSucceeded = false;
        serverEquipmentLoadout = null;
        ResetEquipmentUpgradePreview();
        ResetEquipmentAutoUpgradePreviews();
        long selectedNpcId = GetCurrentEquipmentNpc() != null ? GetCurrentEquipmentNpc().playerNpcId : 0;
        int playerId = GameSession.PlayerId;
        UnityWebRequest npcRequest = CreateAuthorizedGet($"/npc/list/{playerId}");
        if (npcRequest == null)
        {
            equipmentRefreshRunning = false;
            equipmentStatusMessage = requestCreationError;
            RenderEquipmentScenePanel(GetEquipmentPanelRoot());
            yield break;
        }

        using (npcRequest)
        {
            yield return npcRequest.SendWebRequest();
            if (readVersion != _equipmentReadVersion || playerId != GameSession.PlayerId || sessionToken != GameSession.Token) yield break;

            if (equipmentPanelObject == null && !allowHidden)
            {
                equipmentRefreshRunning = false;
                yield break;
            }

            if (HandleUnauthorizedResponse(npcRequest))
            {
                equipmentRefreshRunning = false;
                yield break;
            }

            PlayerNpcListApiResponse response = ParseJson<PlayerNpcListApiResponse>(npcRequest.downloadHandler.text);
            if (npcRequest.result != UnityWebRequest.Result.Success || response == null || response.code != 200)
            {
                equipmentRefreshRunning = false;
                equipmentStatusMessage = "NPC 列表读取失败：" + (response == null
                    ? ApiRequestUtility.GetErrorMessage(npcRequest, "连接失败，请稍后重试")
                    : GetApiError(response));
                RenderEquipmentScenePanel(GetEquipmentPanelRoot());
                yield break;
            }

            serverPlayerNpcs = response.data ?? new PlayerNpcResponse[0];
            selectedEquipmentNpcIndex = 0;
            if (selectedNpcId > 0)
            {
                for (int i = 0; i < serverPlayerNpcs.Length; i++)
                {
                    if (serverPlayerNpcs[i] != null && serverPlayerNpcs[i].playerNpcId == selectedNpcId)
                    {
                        selectedEquipmentNpcIndex = i;
                        break;
                    }
                }
            }
        }

        yield return RefreshServerEquipmentWarehouse(allowHidden);
        if (readVersion != _equipmentReadVersion || playerId != GameSession.PlayerId || sessionToken != GameSession.Token) yield break;
        if (!equipmentRefreshRunning || (equipmentPanelObject == null && !allowHidden))
        {
            yield break;
        }

        _equipmentLoadouts.Clear();
        for (int npcIndex = 0; npcIndex < serverPlayerNpcs.Length; npcIndex++)
        {
            PlayerNpcResponse npc = serverPlayerNpcs[npcIndex];
            if (npc == null) continue;
            yield return RefreshEquipmentNpcLoadout(npc, allowHidden);
            if (readVersion != _equipmentReadVersion || playerId != GameSession.PlayerId || sessionToken != GameSession.Token) yield break;
            if (!equipmentRefreshRunning || (equipmentPanelObject == null && !allowHidden))
            {
                RebuildServerEquipmentItems();
                RenderEquipmentScenePanel(GetEquipmentPanelRoot());
                yield break;
            }
        }
        PlayerNpcResponse selectedNpc = GetCurrentEquipmentNpc();
        serverEquipmentLoadout = selectedNpc != null && _equipmentLoadouts.ContainsKey(selectedNpc.playerNpcId)
            ? _equipmentLoadouts[selectedNpc.playerNpcId] : null;

        RebuildServerEquipmentItems();
        _equipmentDataReadSucceeded = true;
        equipmentRefreshRunning = false;
        equipmentStatusMessage = !string.IsNullOrEmpty(equipmentGrowthPersistenceError)
            ? equipmentGrowthPersistenceError
            : HasPendingEquipmentGrowthRequest()
            ? "正在确认上次升级结果"
            : serverPlayerNpcs.Length == 0
            ? "暂无可穿戴装备的伙伴"
            : string.Empty;
        RenderEquipmentScenePanel(GetEquipmentPanelRoot());
        ResumePendingEquipmentGrowthRequest();
    }

    private IEnumerator RefreshServerEquipmentWarehouse(bool allowHidden = false)
    {
        int readVersion = _equipmentReadVersion;
        int playerId = GameSession.PlayerId;
        string sessionToken = GameSession.Token;
        UnityWebRequest request = CreateAuthorizedGet("/equipment/warehouse");
        if (request == null)
        {
            equipmentRefreshRunning = false;
            equipmentStatusMessage = requestCreationError;
            RenderEquipmentScenePanel(GetEquipmentPanelRoot());
            yield break;
        }

        using (request)
        {
            yield return request.SendWebRequest();
            if (readVersion != _equipmentReadVersion || playerId != GameSession.PlayerId || sessionToken != GameSession.Token
                || (equipmentPanelObject == null && !allowHidden)) yield break;
            if (HandleUnauthorizedResponse(request))
            {
                equipmentRefreshRunning = false;
                yield break;
            }

            EquipmentWarehouseApiResponse response = ParseJson<EquipmentWarehouseApiResponse>(request.downloadHandler.text);
            if (request.result != UnityWebRequest.Result.Success || response == null || response.code != 200)
            {
                equipmentRefreshRunning = false;
                equipmentStatusMessage = "装备仓库读取失败：" + (response == null
                    ? ApiRequestUtility.GetErrorMessage(request, "请求失败")
                    : GetApiError(response));
                RenderEquipmentScenePanel(GetEquipmentPanelRoot());
                yield break;
            }

            serverEquipmentWarehouse = response.data ?? new InventoryItemResponse[0];
            for (int i = 0; i < serverEquipmentWarehouse.Length; i++)
            {
                NormalizeServerEquipmentItem(serverEquipmentWarehouse[i], "WAREHOUSE");
            }
        }
    }

    private IEnumerator RefreshSelectedNpcLoadout()
    {
        PlayerNpcResponse npc = GetCurrentEquipmentNpc();
        if (npc == null) yield break;
        int readVersion = _equipmentReadVersion;
        yield return RefreshEquipmentNpcLoadout(npc);
        if (readVersion != _equipmentReadVersion) yield break;
        EquipmentLoadoutData loadout;
        serverEquipmentLoadout = _equipmentLoadouts.TryGetValue(npc.playerNpcId, out loadout) ? loadout : null;
    }

    private IEnumerator RefreshEquipmentNpcLoadout(PlayerNpcResponse npc, bool allowHidden = false)
    {
        int readVersion = _equipmentReadVersion;
        int playerId = GameSession.PlayerId;
        string sessionToken = GameSession.Token;
        if (npc == null)
        {
            serverEquipmentLoadout = null;
            yield break;
        }

        UnityWebRequest request = CreateAuthorizedGet($"/equipment/loadout/{npc.playerNpcId}");
        if (request == null)
        {
            equipmentRefreshRunning = false;
            equipmentStatusMessage = requestCreationError;
            yield break;
        }

        using (request)
        {
            yield return request.SendWebRequest();
            if (readVersion != _equipmentReadVersion || playerId != GameSession.PlayerId || sessionToken != GameSession.Token
                || (equipmentPanelObject == null && !allowHidden)) yield break;
            if (HandleUnauthorizedResponse(request))
            {
                equipmentRefreshRunning = false;
                yield break;
            }

            EquipmentLoadoutApiResponse response = ParseJson<EquipmentLoadoutApiResponse>(request.downloadHandler.text);
            if (request.result != UnityWebRequest.Result.Success || response == null || response.code != 200 || response.data == null)
            {
                equipmentRefreshRunning = false;
                equipmentStatusMessage = "NPC 装备读取失败：" + (response == null
                    ? ApiRequestUtility.GetErrorMessage(request, "请求失败")
                    : GetApiError(response));
                yield break;
            }

            _equipmentLoadouts[npc.playerNpcId] = response.data;
        }
    }

    private void RebuildServerEquipmentItems()
    {
        List<InventoryItemResponse> items = new List<InventoryItemResponse>();
        HashSet<long> instanceIds = new HashSet<long>();
        for (int i = 0; i < serverEquipmentWarehouse.Length; i++)
        {
            InventoryItemResponse item = serverEquipmentWarehouse[i];
            if (item != null && instanceIds.Add(item.playerEquipmentId))
            {
                items.Add(item);
            }
        }

        _equipmentWearers.Clear();
        for (int npcIndex = 0; npcIndex < serverPlayerNpcs.Length; npcIndex++)
        {
            PlayerNpcResponse npc = serverPlayerNpcs[npcIndex];
            EquipmentLoadoutData loadout;
            if (npc == null || !_equipmentLoadouts.TryGetValue(npc.playerNpcId, out loadout)
                || loadout == null || loadout.equipment == null) continue;
            for (int itemIndex = 0; itemIndex < loadout.equipment.Length; itemIndex++)
            {
                EquipmentLoadoutItem equipped = loadout.equipment[itemIndex];
                if (equipped == null || equipped.playerEquipmentId <= 0) continue;
                _equipmentWearers[equipped.playerEquipmentId] = npc;
                InventoryItemResponse item = items.Find(candidate => candidate.playerEquipmentId == equipped.playerEquipmentId);
                if (item == null)
                {
                    item = new InventoryItemResponse { playerEquipmentId = equipped.playerEquipmentId };
                    items.Add(item);
                }
                item.equipmentId = equipped.equipmentId;
                item.equipmentKey = equipped.equipmentKey;
                item.name = equipped.name;
                item.equipmentType = equipped.equipmentType;
                item.quality = equipped.quality;
                item.icon = equipped.icon;
                item.modelKey = equipped.modelKey;
                item.level = equipped.level;
                item.locked = equipped.locked;
                item.healthBonus = equipped.healthBonus;
                item.attackBonus = equipped.attackBonus;
                item.defenseBonus = equipped.defenseBonus;
                item.speedBonus = equipped.speedBonus;
                item.status = "EQUIPPED";
                NormalizeServerEquipmentItem(item, "EQUIPPED");
            }
        }

        currentEquipmentItems = items.ToArray();
    }

    private static void NormalizeServerEquipmentItem(InventoryItemResponse item, string fallbackStatus)
    {
        if (item == null)
        {
            return;
        }

        item.itemKey = "equipment-instance-" + item.playerEquipmentId;
        item.itemType = string.IsNullOrEmpty(item.equipmentType) ? "EQUIPMENT" : item.equipmentType;
        item.quantity = 1;
        if (string.IsNullOrEmpty(item.status))
        {
            item.status = fallbackStatus;
        }
    }

    private Transform GetEquipmentPanelRoot()
    {
        HomePageScenePanel panel = GetRegisteredScenePanel(HomePageScenePanelType.Equipment);
        return panel != null ? panel.PanelRoot : null;
    }

    private void RenderEquipmentNpcSummary(Transform root, PlayerNpcResponse npc)
    {
        Image avatar = FindSceneComponent<Image>(root, "EquipmentNpcAvatar");
        Text avatarFallback = FindSceneComponent<Text>(root, "EquipmentNpcAvatarText");
        SetSceneText(root, "EquipmentNpcName", string.Empty);
        SetSceneText(root, "EquipmentModeText", string.Empty);
        SetSceneObjectActive(root, "EquipmentNpcName", false);
        SetSceneObjectActive(root, "EquipmentModeText", false);
        if (npc == null)
        {
            if (avatar != null) avatar.enabled = false;
            if (avatarFallback != null)
            {
                avatarFallback.gameObject.SetActive(true);
                avatarFallback.text = "NPC";
            }
            SetSceneText(root, "EquipmentNpcLevel", "等级 -");
            SetSceneText(root, "EquipmentNpcAttribute", "战斗属性 -");
            SetSceneText(root, "EquipmentNpcDescription", "请选择角色查看穿戴装备");
            SetSceneText(root, "EquipmentNpcStats", "基础属性  -\n装备加成  -\n最终属性  -");
            return;
        }

        ApplyNpcIcon(avatar, avatarFallback, npc);
        SetSceneText(root, "EquipmentNpcLevel", $"等级 Lv.{npc.level}/{Mathf.Max(npc.maxLevel, npc.level)}");
        SetSceneText(root, "EquipmentNpcAttribute", string.IsNullOrEmpty(npc.combatAttribute) ? "战斗属性 -" : $"战斗属性 {npc.combatAttribute}");
        SetSceneText(root, "EquipmentNpcDescription", string.IsNullOrEmpty(npc.description) ? "" : npc.description);
        SetSceneText(root, "EquipmentNpcStats", BuildEquipmentLoadoutStatsText());
    }

    private string BuildEquipmentLoadoutStatsText()
    {
        if (!equipmentServerBacked || serverEquipmentLoadout == null)
        {
            return "正在加载角色属性...";
        }

        string baseText = $"生命 {serverEquipmentLoadout.baseHealth}  攻击 {serverEquipmentLoadout.baseAttack}  防御 {serverEquipmentLoadout.baseDefense}";
        string bonusText = $"生命 +{serverEquipmentLoadout.equipmentHealthBonus}  攻击 +{serverEquipmentLoadout.equipmentAttackBonus}  防御 +{serverEquipmentLoadout.equipmentDefenseBonus}";
        string totalText = $"生命 {serverEquipmentLoadout.totalHealth}  攻击 {serverEquipmentLoadout.totalAttack}  防御 {serverEquipmentLoadout.totalDefense}";
        if (serverEquipmentLoadout.baseSpeed != 0
            || serverEquipmentLoadout.equipmentSpeedBonus != 0
            || serverEquipmentLoadout.totalSpeed != 0)
        {
            baseText += $"  速度 {serverEquipmentLoadout.baseSpeed}";
            bonusText += $"  速度 +{serverEquipmentLoadout.equipmentSpeedBonus}";
            totalText += $"  速度 {serverEquipmentLoadout.totalSpeed}";
        }

        return $"基础属性  {baseText}\n装备加成  {bonusText}\n最终属性  {totalText}";
    }

    private void ApplyEquipmentIcon(Image image, Text fallback, InventoryItemResponse item, string fallbackName = null)
    {
        if (image == null) return;
        string displayName = item == null ? fallbackName : item.name;
        Sprite sprite = ResolveEquipmentSprite(item);
        image.sprite = sprite;
        image.enabled = sprite != null;
        if (fallback != null)
        {
            fallback.gameObject.SetActive(sprite == null);
            fallback.text = string.IsNullOrEmpty(displayName) ? string.Empty
                : System.Globalization.StringInfo.GetNextTextElement(displayName);
        }

        if (item != null && sprite == null)
        {
            string missingKey = string.Join("|", item.equipmentKey, item.icon, item.quality, item.equipmentType);
            if (_equipmentMissingIconKeys.Add(missingKey))
            {
                Debug.LogWarning("Equipment sprite was not found: " + missingKey, image);
            }
        }
    }

    private void ApplyNpcIcon(Image image, Text fallback, PlayerNpcResponse npc)
    {
        if (image == null) return;

        Sprite sprite = ResolveNpcSprite(npc);
        image.sprite = sprite;
        image.enabled = sprite != null;
        if (fallback != null)
        {
            fallback.gameObject.SetActive(sprite == null);
            fallback.text = npc == null || string.IsNullOrEmpty(npc.name)
                ? "NPC"
                : System.Globalization.StringInfo.GetNextTextElement(npc.name);
        }
        if (sprite == null && npc != null && !string.IsNullOrEmpty(npc.icon))
        {
            Debug.LogWarning("NPC portrait sprite was not found for icon: " + npc.icon, image);
        }
    }

    private Sprite ResolveNpcSprite(PlayerNpcResponse npc)
    {
        if (npc == null) return null;

        string npcId = npc.npcId > 0 ? npc.npcId.ToString() : null;
        string[] keys = { npc.icon, npc.npcCode, npc.modelKey, npcId, npc.npcId > 0 ? "Npc_" + npcId : null };
        Sprite boundSprite = FindBoundRoleSprite(keys, true);
        if (boundSprite != null) return boundSprite;

        for (int index = 0; index < keys.Length; index++)
        {
            string key = keys[index];
            if (string.IsNullOrWhiteSpace(key)) continue;

            key = key.Trim().Replace('\\', '/');
            int separator = key.LastIndexOf('/');
            if (separator >= 0) key = key.Substring(separator + 1);
            int extension = key.LastIndexOf('.');
            if (extension > 0) key = key.Substring(0, extension);

            string[] candidates =
            {
                "_Project/Art/UI/角色/Q版/" + key + ".png",
                "_Project/Art/UI/角色/角色立绘/" + key + ".png",
                "_Project/Art/UI/角色/" + key + ".png"
            };
            for (int candidateIndex = 0; candidateIndex < candidates.Length; candidateIndex++)
            {
                Sprite sprite = LoadSpriteFromAsset(candidates[candidateIndex]);
                if (sprite != null) return sprite;
            }
        }

        return null;
    }

    private Sprite ResolveEquipmentSprite(InventoryItemResponse item)
    {
        if (item == null) return null;

        if (equipmentServerBacked) return ResolveEquipmentSprite(item.icon) ?? EquipmentAssetIcons.Default;

        string[] candidates = { item.icon, item.equipmentKey, item.name };
        for (int index = 0; index < candidates.Length; index++)
        {
            Sprite sprite = ResolveEquipmentSprite(candidates[index]);
            if (sprite != null) return sprite;
        }

        string slotId = GetEquipmentSlot(item);
        Sprite boundSprite = ResolveEquipmentSprite(GetEquipmentIconBindingKey(item.quality, slotId));
        return boundSprite != null ? boundSprite : LoadEquipmentSpriteFromProject(item.quality, slotId);
    }

    private Sprite LoadEquipmentSpriteFromProject(string quality, string slotId)
    {
        string qualityDirectory;
        switch ((quality ?? string.Empty).Trim().ToUpperInvariant())
        {
            case "FINE": qualityDirectory = "优秀级"; break;
            case "EXCELLENT": qualityDirectory = "稀有级"; break;
            case "EPIC": qualityDirectory = "史诗级"; break;
            case "LEGENDARY": qualityDirectory = "传说级/橙金"; break;
            default: qualityDirectory = "普通级"; break;
        }

        string fileName;
        switch (NormalizeEquipmentType(slotId))
        {
            case "weapon": fileName = qualityDirectory == "优秀级" || qualityDirectory == "传说级/橙金" ? "武器1" : "武器"; break;
            case "helmet": fileName = "头盔"; break;
            case "armor": fileName = qualityDirectory == "普通级" || qualityDirectory == "传说级/橙金" ? "胸甲" : "护甲"; break;
            case "boots": fileName = "鞋子"; break;
            case "gloves": fileName = "手套"; break;
            default: return null;
        }

        return LoadSpriteFromAsset("_Project/Art/UI/装备图标/" + qualityDirectory + "/" + fileName + ".png");
    }

    private static string GetEquipmentIconBindingKey(string quality, string slotId)
    {
        string normalizedQuality = (quality ?? string.Empty).Trim().ToUpperInvariant();
        switch (normalizedQuality)
        {
            case "FINE":
            case "EXCELLENT":
            case "EPIC":
            case "LEGENDARY":
                break;
            default:
                normalizedQuality = "COMMON";
                break;
        }

        string normalizedSlot = NormalizeEquipmentType(slotId);
        return string.IsNullOrEmpty(normalizedSlot)
            ? string.Empty
            : normalizedQuality + ":" + normalizedSlot;
    }

    private Sprite ResolveEquipmentSprite(string iconKey)
    {
        if (string.IsNullOrWhiteSpace(iconKey)) return null;
        Sprite mapped = EquipmentAssetIcons.Find(iconKey);
        if (mapped != null) return mapped;
        Sprite cached;
        if (_equipmentIconCache.TryGetValue(iconKey, out cached) && cached != null) return cached;
        string resourceName = iconKey.Trim().Replace('\\', '/');
        int separator = resourceName.LastIndexOf('/');
        if (separator >= 0) resourceName = resourceName.Substring(separator + 1);
        int extension = resourceName.LastIndexOf('.');
        if (extension > 0) resourceName = resourceName.Substring(0, extension);
        Sprite sprite = null;
        for (int index = 0; equipmentIconBindings != null && index < equipmentIconBindings.Length; index++)
        {
            EquipmentIconBinding binding = equipmentIconBindings[index];
            if (binding != null && binding.sprite != null && (string.Equals(binding.iconKey, iconKey, StringComparison.OrdinalIgnoreCase)
                || string.Equals(binding.iconKey, resourceName, StringComparison.OrdinalIgnoreCase)))
            {
                sprite = binding.sprite;
                break;
            }
        }
        if (sprite == null) sprite = LoadMailAttachmentResourceSprite(iconKey);
        if (sprite == null)
        {
            // 打包后也能用：查打包前生成的登记表（ProjectSpriteRegistry），候选路径与下方编辑器分支一致
            string registryPath = iconKey.Replace('\\', '/');
            if (registryPath.StartsWith("Assets/", StringComparison.Ordinal)) registryPath = registryPath.Substring(7);
            string[] registryCandidates = { registryPath, "Sprites/" + registryPath, "Sprites/Arts/" + registryPath, "Sprites/Arts/png/" + registryPath };
            for (int index = 0; index < registryCandidates.Length && sprite == null; index++)
            {
                sprite = ProjectSpriteRegistry.Find(registryCandidates[index])
                    ?? ProjectSpriteRegistry.Find("_Imported/weijun-game-project/Assets/" + registryCandidates[index]);
            }
        }
#if UNITY_EDITOR
        if (sprite == null)
        {
            string path = iconKey.Replace('\\', '/');
            if (path.StartsWith("Assets/", StringComparison.Ordinal)) path = path.Substring(7);
            if (!System.IO.Path.HasExtension(path)) path += ".png";
            string[] candidates = { path, "Sprites/" + path, "Sprites/Arts/" + path, "Sprites/Arts/png/" + path };
            for (int index = 0; index < candidates.Length && sprite == null; index++)
            {
                sprite = UnityEditor.AssetDatabase.LoadAssetAtPath<Sprite>("Assets/" + candidates[index]);
                if (sprite == null)
                    sprite = UnityEditor.AssetDatabase.LoadAssetAtPath<Sprite>(
                        "Assets/_Imported/weijun-game-project/Assets/" + candidates[index]);
            }
        }
#endif
        if (sprite != null) _equipmentIconCache[iconKey] = sprite;
        return sprite;
    }

    private void RenderEquipmentScenePanel(Transform root, bool revealSelection = false)
    {
        if (root == null)
        {
            return;
        }

        List<string> categoryIds = GetBackendEquipmentCategoryIds(currentEquipmentItems);
        if (!categoryIds.Contains(activeEquipmentCategory)) activeEquipmentCategory = "all";
        List<InventoryItemResponse> allVisibleItems = GetFilteredEquipmentItems();
        InventoryItemResponse selected = FindEquipmentItem(selectedEquipmentItemKey);
        if (selected == null || !allVisibleItems.Contains(selected))
        {
            selected = allVisibleItems.Count > 0 ? allVisibleItems[0] : null;
            selectedEquipmentItemKey = selected == null ? string.Empty : GetInventoryItemKey(selected);
        }

        EquipmentStats totalStats = CalculateEquippedStats();
        PlayerNpcResponse selectedNpc = GetCurrentEquipmentNpc();
        RenderEquipmentNpcSummary(root, selectedNpc);
        SetSceneText(root, "EquipmentTitle", "装备大厅");
        SetSceneText(root, "EquipmentCount", $"装备 {allVisibleItems.Count} 件");
        SetSceneText(root, "EquipmentStatus", equipmentStatusMessage);
        SetSceneText(root, "EquipmentAttackText", $"攻击  {totalStats.Attack}");
        SetSceneText(root, "EquipmentDefenseText", $"防御  {totalStats.Defense}");
        SetSceneText(root, "EquipmentHealthText", $"生命  {totalStats.Health}");
        SetSceneText(root, "EquipmentSpeedText", $"速度  {totalStats.Speed}");
        ConfigureServerNpcControls(root);

        BindSceneButton(FindSceneComponent<Button>(root, "EquipmentCloseButton"), HideEquipmentPanel);
        Button refresh = FindSceneComponent<Button>(root, "EquipmentRefreshButton");
        if (refresh != null)
        {
            refresh.interactable = HasAuthSession() && !equipmentRefreshRunning && !equipmentMutationRunning;
        }
        SetSceneButtonText(refresh, "刷新背包");
        BindSceneButton(refresh, () =>
        {
            if (HasAuthSession() && !equipmentRefreshRunning && !equipmentMutationRunning)
            {
                equipmentRefreshRunning = true;
                equipmentStatusMessage = "正在刷新装备...";
                RenderEquipmentScenePanel(root);
                StartCoroutine(GetEquipmentInventoryList());
            }
        });

        RenderEquipmentCategories(root, categoryIds);

        RenderEquipmentSlots(root);
        RenderEquipmentRows(root, allVisibleItems);
        RenderEquipmentDetail(root, selected);
        ConfigureEquipmentCharacterLayout(root);
        if (revealSelection && selected != null)
            RevealEquipmentRow(root, allVisibleItems.IndexOf(selected));
    }

    private static string NormalizeEquipmentType(string equipmentType)
    {
        string value = (equipmentType ?? string.Empty).Trim().ToLowerInvariant();
        switch (value)
        {
            case "weapon":
            case "weapons":
            case "sword":
            case "bow":
            case "武器":
                return "weapon";
            case "helmet":
            case "head":
            case "headgear":
            case "hat":
            case "头盔":
            case "头部":
                return "helmet";
            case "armor":
            case "armour":
            case "chest":
            case "body":
            case "护甲":
            case "胸甲":
                return "armor";
            case "boots":
            case "boot":
            case "shoes":
            case "footwear":
            case "鞋子":
            case "靴子":
                return "boots";
            case "gloves":
            case "glove":
            case "hands":
            case "hand":
            case "手套":
                return "gloves";
            default:
                return value;
        }
    }

    private static List<string> GetBackendEquipmentCategoryIds(InventoryItemResponse[] items)
    {
        List<string> categories = new List<string> { "all", "armor", "boots", "gloves", "helmet", "weapon" };
        int standardCount = categories.Count;
        HashSet<string> seen = new HashSet<string>(categories, StringComparer.Ordinal);
        if (items != null)
        {
            for (int index = 0; index < items.Length; index++)
            {
                InventoryItemResponse item = items[index];
                if (item == null || item.playerEquipmentId <= 0) continue;
                string equipmentType = NormalizeEquipmentType(item.equipmentType);
                if (!string.IsNullOrEmpty(equipmentType) && seen.Add(equipmentType)) categories.Add(equipmentType);
            }
        }
        categories.Sort(standardCount, categories.Count - standardCount, StringComparer.Ordinal);
        return categories;
    }

    private void RenderEquipmentCategories(Transform root, List<string> categoryIds)
    {
        Transform categoryRoot = FindSceneTransform(root, "EquipmentCategory");
        if (categoryRoot == null) return;
        if (_equipmentCategoryRoot != categoryRoot)
        {
            _equipmentCategoryRoot = categoryRoot;
            _equipmentCategoryButtons.Clear();
            _equipmentCategoryScroll = categoryRoot.GetComponent<ScrollRect>();
            Transform buttonParent = _equipmentCategoryScroll != null && _equipmentCategoryScroll.content != null
                ? _equipmentCategoryScroll.content : categoryRoot;
            for (int index = 0; index < buttonParent.childCount; index++)
            {
                Button button = buttonParent.GetChild(index).GetComponent<Button>();
                if (button != null && button.name.StartsWith("EquipmentCategory", StringComparison.Ordinal))
                    _equipmentCategoryButtons.Add(button);
            }
            _equipmentCategoryButtons.Sort((left, right) =>
                ((RectTransform)right.transform).anchoredPosition.y.CompareTo(((RectTransform)left.transform).anchoredPosition.y));
            if (_equipmentCategoryButtons.Count > 0)
                _equipmentCategoryScroll = ConfigureEquipmentCategoryScroll(root, (RectTransform)categoryRoot);
        }
        if (_equipmentCategoryButtons.Count == 0) return;
        RectTransform content = _equipmentCategoryScroll.content;
        while (_equipmentCategoryButtons.Count < categoryIds.Count)
        {
            Button template = _equipmentCategoryButtons.Count > 1 ? _equipmentCategoryButtons[1] : _equipmentCategoryButtons[0];
            Button clone = Instantiate(template, content, false);
            clone.name = "EquipmentCategory_" + categoryIds[_equipmentCategoryButtons.Count];
            _equipmentCategoryButtons.Add(clone);
        }
        float contentHeight = categoryIds.Count * (EquipmentCategoryButtonHeight + EquipmentCategorySpacing) - EquipmentCategorySpacing;
        content.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, Mathf.Max(contentHeight, _equipmentCategoryScroll.viewport.rect.height));
        _equipmentCategoryScroll.vertical = contentHeight > _equipmentCategoryScroll.viewport.rect.height;
        if (!_equipmentCategoryScroll.vertical)
        {
            _equipmentCategoryScroll.StopMovement();
            content.anchoredPosition = Vector2.zero;
        }
        for (int index = 0; index < _equipmentCategoryButtons.Count; index++)
        {
            Button button = _equipmentCategoryButtons[index];
            if (button == null) continue;
            bool visible = index < categoryIds.Count;
            button.gameObject.SetActive(visible);
            if (!visible) continue;
            string categoryId = categoryIds[index];
            RectTransform buttonRect = (RectTransform)button.transform;
            buttonRect.anchorMin = new Vector2(0f, 1f);
            buttonRect.anchorMax = Vector2.one;
            buttonRect.pivot = new Vector2(0f, 1f);
            buttonRect.anchoredPosition = new Vector2(0f, -index * (EquipmentCategoryButtonHeight + EquipmentCategorySpacing));
            buttonRect.sizeDelta = new Vector2(0f, EquipmentCategoryButtonHeight);
            SetSceneButtonText(button, categoryId == "all" ? "全部" : GetEquipmentSlotLabel(categoryId));
            button.interactable = !equipmentRefreshRunning && !equipmentMutationRunning;
            ConfigureEquipmentCategoryButton(button, activeEquipmentCategory == categoryId);
            if (button.GetComponentInChildren<TMP_Text>(true) is TMP_Text text)
            {
                text.fontSize = EquipmentCategoryFontSize;
                text.fontStyle |= FontStyles.Bold;
                text.enableWordWrapping = false;
                text.enableAutoSizing = true;
                text.fontSizeMin = 18f;
                text.fontSizeMax = EquipmentCategoryFontSize;
                text.overflowMode = TextOverflowModes.Ellipsis;
                text.color = Color.white;
            }
            BindSceneButton(button, () =>
            {
                activeEquipmentCategory = categoryId;
                selectedEquipmentItemKey = string.Empty;
                equipmentStatusMessage = "已切换装备分类";
                RenderEquipmentScenePanel(root);
                ResetEquipmentScroll(root);
            });
        }
    }

    private ScrollRect ConfigureEquipmentCategoryScroll(Transform root, RectTransform viewport)
    {
        ScrollRect scroll = viewport.GetComponent<ScrollRect>();
        if (scroll != null && scroll.content != null) return scroll;

        RectTransform list = (RectTransform)viewport.parent;
        RectTransform items = FindSceneComponent<RectTransform>(root, "EquipmentItemsViewport");
        Rect itemBounds = items != null ? HomePageBookLayout.BoundsInViewport(items, list) : list.rect;
        viewport.anchorMin = viewport.anchorMax = viewport.pivot = new Vector2(0f, 1f);
        viewport.anchoredPosition = new Vector2(itemBounds.xMin - list.rect.xMin - EquipmentCategoryButtonWidth - 20f,
            itemBounds.yMax - list.rect.yMax);
        viewport.sizeDelta = new Vector2(EquipmentCategoryButtonWidth, itemBounds.height);
        Image background = viewport.GetComponent<Image>() ?? viewport.gameObject.AddComponent<Image>();
        background.color = Color.clear;
        if (!viewport.TryGetComponent<RectMask2D>(out _)) viewport.gameObject.AddComponent<RectMask2D>();

        var contentObject = new GameObject("EquipmentCategoryContent", typeof(RectTransform));
        contentObject.layer = viewport.gameObject.layer;
        RectTransform content = (RectTransform)contentObject.transform;
        content.SetParent(viewport, false);
        content.anchorMin = new Vector2(0f, 1f);
        content.anchorMax = Vector2.one;
        content.pivot = new Vector2(0f, 1f);
        content.anchoredPosition = Vector2.zero;
        content.sizeDelta = Vector2.zero;
        foreach (Button button in _equipmentCategoryButtons)
            button.transform.SetParent(content, false);

        if (scroll == null) scroll = viewport.gameObject.AddComponent<ScrollRect>();
        scroll.viewport = viewport;
        scroll.content = content;
        scroll.horizontal = false;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 35f;
        return scroll;
    }

    private static Button FindEquipmentSlotButton(Transform root, string prefix, string slotId)
    {
        Button button = FindSceneComponent<Button>(root, prefix + ToPascalCase(slotId));
        if (button == null && slotId == "helmet") button = FindSceneComponent<Button>(root, prefix + "Accessory");
        if (button == null && slotId == "boots") button = FindSceneComponent<Button>(root, prefix + "Pet");
        return button;
    }

    private static T FindEquipmentCellComponent<T>(Transform root, string prefix) where T : Component
    {
        if (root == null) return null;
        T[] components = root.GetComponentsInChildren<T>(true);
        for (int index = 0; index < components.Length; index++)
        {
            if (components[index].name.StartsWith(prefix, StringComparison.Ordinal)) return components[index];
        }
        return null;
    }

    private static void SetEquipmentCellText(Transform root, string prefix, string value)
    {
        Text label = FindEquipmentCellComponent<Text>(root, prefix);
        if (label != null) label.text = value;
    }

    private static void ConfigureEquipmentCategoryButton(Button button, bool selected)
    {
        if (button == null) return;
        Transform marker = button.transform.Find("Image");
        if (marker != null) marker.gameObject.SetActive(selected);
        Image background = button.targetGraphic as Image;
        SpriteState sprites = button.spriteState;
        if (background == null || sprites.selectedSprite == null) return;
        if (button.transition == Selectable.Transition.SpriteSwap)
            button.transition = Selectable.Transition.None;
        background.overrideSprite = !button.interactable ? sprites.disabledSprite : selected ? sprites.selectedSprite : null;
    }

    private void RenderEquipmentSlots(Transform root)
    {
        for (int index = 0; index < EquipmentSlotIds.Length; index++)
        {
            string slotId = EquipmentSlotIds[index];
            InventoryItemResponse item = FindEquipmentItem(GetEquippedItemKey(slotId));
            Button slot = FindEquipmentSlotButton(root, "EquipmentSlot", slotId);
            if (slot == null) continue;
            if (slot.targetGraphic is Image background)
            {
                if (slot.transition == Selectable.Transition.SpriteSwap)
                    slot.transition = Selectable.Transition.None;
                background.overrideSprite = item == null ? null : GetEquipmentQualityBackground(item.quality);
            }
            Image icon = FindEquipmentCellComponent<Image>(slot.transform, "EquipmentSlotIconBackground");
            Text fallback = FindEquipmentCellComponent<Text>(slot.transform, "EquipmentSlotIcon");
            ApplyEquipmentIcon(icon, fallback, item, EquipmentSlotLabels[index]);
            SetEquipmentCellText(slot.transform, "EquipmentSlotName", item == null ? "空装备位" : item.name);
            SetEquipmentCellText(slot.transform, "EquipmentSlotState", EquipmentSlotLabels[index]);
            slot.interactable = item != null && !equipmentRefreshRunning && !equipmentMutationRunning;
            BindSceneButton(slot, () => SelectEquipmentItem(root, GetEquippedItemKey(slotId), revealSelection: true));
        }
    }

    private void RenderEquipmentRows(Transform root, List<InventoryItemResponse> items)
    {
        RectTransform content = FindSceneTransform(root, "EquipmentItemP") as RectTransform;
        if (content == null) return;
        ScrollRect scroll = FindSceneComponent<ScrollRect>(root, "EquipmentItemsViewport");
        RectTransform viewport = scroll != null ? scroll.viewport : null;
        float gridWidth = viewport != null ? viewport.rect.width : content.rect.width;
        float gridHeight = viewport != null ? viewport.rect.height : 0f;
        if (_equipmentItemParent != content || _equipmentRowTemplate == null)
        {
            RectTransform template = content.Find("EquipmentItemRow0") as RectTransform;
            if (template == null)
            {
                Debug.LogWarning("EquipmentItemRow0 is missing; equipment cells cannot be generated.", this);
                return;
            }
            HideEquipmentRowsFrom(0);
            _equipmentRows.Clear();
            _equipmentItemParent = content;
            _equipmentRowTemplate = template;
        }

        float availableWidth = Mathf.Max(1f, gridWidth - 2f * EquipmentGridSidePadding);
        float preferredGap = Mathf.Max(0f, equipmentGridSpacing.x);
        float minimumGap = Mathf.Min(preferredGap, 14f, availableWidth / 8f);
        float cellWidth = Mathf.Min(EquipmentCellWidth,
            (availableWidth - minimumGap * (EquipmentColumns - 1)) / EquipmentColumns);
        float columnGap = Mathf.Clamp((availableWidth - cellWidth * EquipmentColumns) / (EquipmentColumns - 1),
            minimumGap, preferredGap);
        Vector2 cellSize = new Vector2(cellWidth, cellWidth * (106f / EquipmentCellWidth));
        float usedWidth = cellWidth * EquipmentColumns + columnGap * (EquipmentColumns - 1);
        Vector2 firstCell = new Vector2((gridWidth - usedWidth) * .5f, Mathf.Min(-9f, _equipmentRowTemplate.anchoredPosition.y));
        content.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, gridWidth);
        _equipmentRowTemplate.gameObject.SetActive(false);
        _equipmentRowTemplate.sizeDelta = cellSize;
        _equipmentRowTemplate.anchoredPosition = firstCell;
        ConfigureEquipmentCellReadability(_equipmentRowTemplate);
        // Keep generated rows in a small runtime pool. Scene-authored children are
        // never removed, and inactive rows are reused when the list grows again.
        HideEquipmentRowsFrom(items.Count);
        while (_equipmentRows.Count < items.Count)
        {
            RectTransform row = Instantiate(_equipmentRowTemplate, content, false);
            row.name = "EquipmentItemRow" + (_equipmentRows.Count + 1);
            _equipmentRows.Add(row);
        }

        float columnStride = cellWidth + columnGap;
        float rowStride = cellSize.y + Mathf.Max(EquipmentNameGap + EquipmentNameHeight + 16f, equipmentGridSpacing.y);
        int rowCount = Mathf.CeilToInt(items.Count / (float)EquipmentColumns);
        float requiredHeight = rowCount == 0 ? 0f
            : GetEquipmentTemplateBottom(content) + (rowCount - 1) * rowStride;
        content.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, Mathf.Max(gridHeight, requiredHeight));
        for (int index = 0; index < _equipmentRows.Count; index++)
        {
            RectTransform row = _equipmentRows[index];
            if (row == null) continue;
            bool visible = index < items.Count;
            row.gameObject.SetActive(visible);
            if (!visible) continue;
            row.sizeDelta = cellSize;
            row.anchoredPosition = firstCell
                + new Vector2(index % EquipmentColumns * columnStride, -index / EquipmentColumns * rowStride);
            InventoryItemResponse item = items[index];
            string itemKey = GetInventoryItemKey(item);
            Transform selection = row.Find("Select");
            if (selection != null) selection.gameObject.SetActive(itemKey == selectedEquipmentItemKey);
            Image background = row.GetComponent<Image>();
            Sprite qualitySprite = GetEquipmentQualityBackground(item.quality);
            if (background != null && qualitySprite != null)
            {
                background.sprite = qualitySprite;
                background.overrideSprite = null;
            }
            Image icon = FindEquipmentCellComponent<Image>(row, "EquipmentRowIconBackground");
            Text fallback = FindEquipmentCellComponent<Text>(row, "EquipmentRowIcon");
            ApplyEquipmentIcon(icon, fallback, item);
            SetEquipmentCellText(row, "EquipmentRowName", item.name);
            SetEquipmentCellText(row, "EquipmentRowMeta", $"Lv.{item.level}");
            ConfigureEquipmentCellReadability(row);
            ConfigureEquipmentWearerBadge(row, item);
            Button button = row.GetComponent<Button>();
            if (button != null) button.interactable = !equipmentRefreshRunning && !equipmentMutationRunning;
            BindSceneButton(button, () => SelectEquipmentItem(root, itemKey));
        }
    }

    private void ConfigureEquipmentCellReadability(RectTransform row)
    {
        Image icon = FindEquipmentCellComponent<Image>(row, "EquipmentRowIconBackground");
        if (icon != null)
        {
            RectTransform rectangle = icon.rectTransform;
            rectangle.anchorMin = new Vector2(.12f, .29f);
            rectangle.anchorMax = new Vector2(.88f, .9f);
            rectangle.offsetMin = rectangle.offsetMax = Vector2.zero;
            icon.preserveAspect = true;
        }
        if (row.Find("Select") is RectTransform selection)
        {
            selection.anchorMin = Vector2.zero;
            selection.anchorMax = Vector2.one;
            selection.offsetMin = new Vector2(-3f, -4f);
            selection.offsetMax = new Vector2(3f, 4f);
        }
        Text name = FindEquipmentCellComponent<Text>(row, "EquipmentRowName");
        if (name != null)
        {
            RectTransform rectangle = name.rectTransform;
            rectangle.anchorMin = rectangle.anchorMax = new Vector2(.5f, 0f);
            rectangle.pivot = new Vector2(.5f, 1f);
            rectangle.anchoredPosition = new Vector2(0f, -EquipmentNameGap);
            rectangle.sizeDelta = new Vector2(row.rect.width, EquipmentNameHeight);
            ConfigureReadableText(name, name.name);
        }
    }

    private void HideEquipmentRowsFrom(int firstHiddenIndex)
    {
        for (int index = firstHiddenIndex; index < _equipmentRows.Count; index++)
        {
            RectTransform row = _equipmentRows[index];
            if (row != null) row.gameObject.SetActive(false);
        }
    }

    private void ConfigureEquipmentWearerBadge(RectTransform row, InventoryItemResponse item)
    {
        RectTransform badge = FindSceneComponent<RectTransform>(row, "EquipmentRowNPC");
        if (badge == null) return;
        badge.anchorMin = badge.anchorMax = badge.pivot = Vector2.one;
        badge.anchoredPosition = Vector2.one * (row.rect.width * .07f);
        badge.sizeDelta = Vector2.one * (row.rect.width * .34f);

        PlayerNpcResponse wearer;
        bool worn = _equipmentWearers.TryGetValue(item.playerEquipmentId, out wearer) && wearer != null;
        Sprite portrait = null;
        if (worn)
        {
            string npcId = wearer.npcId > 0 ? wearer.npcId.ToString(System.Globalization.CultureInfo.InvariantCulture) : null;
            string[] keys = { wearer.icon, wearer.npcCode, npcId, npcId != null ? "Npc_" + npcId : null, wearer.modelKey };
            portrait = ResolveRoleSprite(keys, false);
        }

        Image head = FindSceneComponent<Image>(badge, "NPCHead");
        if (head != null)
        {
            RectTransform rectangle = head.rectTransform;
            rectangle.anchorMin = Vector2.zero;
            rectangle.anchorMax = Vector2.one;
            rectangle.offsetMin = Vector2.one * 2f;
            rectangle.offsetMax = Vector2.one * -2f;
            head.preserveAspect = true;
            head.overrideSprite = null;
            head.sprite = portrait;
            head.enabled = portrait != null;
        }

        Image background = badge.GetComponent<Image>();
        if (background != null)
        {
            background.color = worn ? GetEquipmentWearerQualityColor(wearer.quality) : Color.white;
        }

        Text label = badge.GetComponentInChildren<Text>(true);
        if (label != null)
        {
            label.text = worn && (head == null || portrait == null) && !string.IsNullOrEmpty(wearer.name)
                ? System.Globalization.StringInfo.GetNextTextElement(wearer.name) : string.Empty;
        }
        badge.gameObject.SetActive(worn);
    }

    private static Color GetEquipmentWearerQualityColor(string quality)
    {
        switch (GetEquipmentQualityRank(quality))
        {
            case 4: return new Color(1f, 0.75f, 0.2f, 1f);
            case 3: return new Color(0.65f, 0.32f, 0.86f, 1f);
            case 2: return new Color(0.15f, 0.55f, 0.82f, 1f);
            case 1: return new Color(0.22f, 0.68f, 0.38f, 1f);
            default: return Color.white;
        }
    }

    private float GetEquipmentTemplateBottom(RectTransform content)
    {
        float bottom = 0f;
        Vector3[] corners = new Vector3[4];
        RectTransform[] children = _equipmentRowTemplate.GetComponentsInChildren<RectTransform>(true);
        for (int index = 0; index < children.Length; index++)
        {
            children[index].GetWorldCorners(corners);
            for (int cornerIndex = 0; cornerIndex < corners.Length; cornerIndex++)
                bottom = Mathf.Max(bottom, content.rect.yMax - content.InverseTransformPoint(corners[cornerIndex]).y);
        }
        return bottom;
    }

    private Sprite GetEquipmentQualityBackground(string quality)
    {
        switch ((quality ?? string.Empty).Trim().ToUpperInvariant())
        {
            case "COMMON": return equipmentCommonBackground;
            case "FINE": return equipmentFineBackground != null ? equipmentFineBackground : equipmentCommonBackground;
            case "EXCELLENT": return equipmentExcellentBackground;
            case "EPIC": return equipmentEpicBackground;
            case "LEGENDARY": return equipmentLegendaryBackground;
            default:
                if (_equipmentUnknownQualities.Add(quality ?? string.Empty))
                    Debug.LogWarning("Unknown equipment quality: " + quality + "; using COMMON.", this);
                return equipmentCommonBackground;
        }
    }

    private void ResetEquipmentScroll(Transform root)
    {
        ScrollRect scroll = FindSceneComponent<ScrollRect>(root, "EquipmentItemsViewport");
        if (scroll == null) return;
        scroll.StopMovement();
        scroll.verticalNormalizedPosition = 1f;
    }

    private void RevealEquipmentRow(Transform root, int index)
    {
        if (index < 0 || index >= _equipmentRows.Count || _equipmentRows[index] == null) return;
        ScrollRect scroll = FindSceneComponent<ScrollRect>(root, "EquipmentItemsViewport");
        if (scroll == null || scroll.viewport == null || scroll.content != _equipmentItemParent) return;

        scroll.StopMovement();
        Rect viewport = scroll.viewport.rect;
        Rect content = HomePageBookLayout.BoundsInViewport(scroll.content, scroll.viewport);
        RectTransform cell = _equipmentRows[index];
        Rect row = HomePageBookLayout.BoundsInViewport(cell.Find("Select") as RectTransform ?? cell, scroll.viewport);
        RectTransform badge = FindSceneComponent<RectTransform>(cell, "EquipmentRowNPC");
        float top = badge != null && badge.gameObject.activeSelf
            ? Mathf.Max(row.yMax, HomePageBookLayout.BoundsInViewport(badge, scroll.viewport).yMax) : row.yMax;
        Text name = FindEquipmentCellComponent<Text>(cell, "EquipmentRowName");
        float bottom = name != null ? HomePageBookLayout.BoundsInViewport(name.rectTransform, scroll.viewport).yMin : row.yMin;
        float offset = top > viewport.yMax
            ? viewport.yMax - top : Mathf.Max(0f, viewport.yMin - bottom);
        float scrollableHeight = content.height - viewport.height;
        scroll.verticalNormalizedPosition = scrollableHeight > 0f
            ? Mathf.Clamp01((viewport.yMin - content.yMin - offset) / scrollableHeight) : 1f;
    }

    private void RenderEquipmentDetail(Transform root, InventoryItemResponse item)
    {
        bool hasItem = item != null;
        SetSceneObjectActive(root, "EquipmentDetailEmpty", !hasItem);
        SetSceneObjectActive(root, "EquipmentDetailContent", hasItem);
        if (!hasItem)
        {
            SetSceneText(root, "EquipmentDetailStatus", "暂无可选装备");
            return;
        }

        EnsureEquipmentUpgradePreview(item);
        EquipmentStats stats = GetEquipmentStats(item);
        Image detailIconBackground = FindSceneComponent<Image>(root, "EquipmentDetailIconBackground");
        Text detailIconFallback = FindSceneComponent<Text>(root, "EquipmentDetailIcon");
        ApplyEquipmentIcon(detailIconBackground, detailIconFallback, item);
        SetSceneText(root, "EquipmentDetailName", item.name);
        SetSceneText(
            root,
            "EquipmentDetailType",
            equipmentServerBacked
                ? $"{GetEquipmentTypeLabel(item)} · Lv.{item.level} · {GetEquipmentQualityLabel(item.quality)}"
                : $"{GetEquipmentTypeLabel(item)}  ·  数量 x{item.quantity}");
        SetSceneText(root, "EquipmentDetailDescription", GetEquipmentDescription(item));
        string nextUpgrade = BuildEquipmentNextUpgradeText(item);
        string autoUpgrade = BuildEquipmentAutoUpgradePreviewText(item);
        string costs = string.IsNullOrEmpty(nextUpgrade) || string.IsNullOrEmpty(autoUpgrade)
            ? nextUpgrade + autoUpgrade : nextUpgrade + "\n" + autoUpgrade;
        if (equipmentServerBacked && _equipmentDataReadSucceeded && !equipmentAutoUpgradePreviewRunning && !equipmentRefreshRunning
            && equipmentUpgradePreview != null && !equipmentUpgradePreview.maxLevelReached && !equipmentUpgradePreview.isBreakthrough
            && !HasPendingEquipmentGrowthRequest(item.playerEquipmentId)
            && string.IsNullOrEmpty(equipmentAutoUpgradePreviewError)
            && equipmentAutoUpgradePreviewId == item.playerEquipmentId
            && equipmentAutoUpgradePreview != null
            && equipmentAutoUpgradePreview.playerEquipmentId == item.playerEquipmentId
            && equipmentAutoUpgradePreview.currentLevel == item.level)
            costs += "\n" + FormatEquipmentAutoUpgradeCosts(equipmentAutoUpgradePreview);
        Text costLabel = FindSceneComponent<Text>(root, "EquipmentDetailUpgradePreview");
        bool costsChanged = costLabel != null && costLabel.text != costs;
        SetSceneText(root, "EquipmentDetailUpgradePreview", costs);
        SetSceneText(root, "EquipmentDetailAttack", $"攻击  +{stats.Attack}");
        SetSceneText(root, "EquipmentDetailDefense", $"防御  +{stats.Defense}");
        SetSceneText(root, "EquipmentDetailHealth", $"生命  +{stats.Health}");
        SetSceneText(root, "EquipmentDetailSpeed", $"速度  +{stats.Speed}");

        bool equipped = IsItemEquipped(item);
        PlayerNpcResponse wearer;
        bool wornByOther = _equipmentWearers.TryGetValue(item.playerEquipmentId, out wearer) && !equipped;
        Button action = FindSceneComponent<Button>(root, "EquipmentActionButton");
        if (action != null)
        {
            action.interactable = !equipmentMutationRunning && !equipmentRefreshRunning
                && !HasPendingEquipmentGrowthRequest(item.playerEquipmentId)
                && (!equipmentServerBacked || (GetCurrentEquipmentNpc() != null && serverEquipmentLoadout != null))
                && !wornByOther
                && (equipped || string.IsNullOrEmpty(GetEquippedItemKey(GetEquipmentSlot(item))));
        }
        bool slotOccupied = !equipped && !string.IsNullOrEmpty(GetEquippedItemKey(GetEquipmentSlot(item)));
        SetSceneButtonText(action, equipped ? "卸下" : "穿戴");
        BindSceneButton(action, () => ToggleEquipment(root, item));
        ConfigureServerEquipmentDetailActions(root, item);
        string detailStatus = equipmentServerBacked
            ? $"{(wearer != null ? wearer.name + " 已穿戴" : "当前位于仓库")} · {(item.locked ? "已锁定" : "未锁定")}" +
                (wornByOther ? " · 请先在原角色卸下" : slotOccupied ? " · 请先卸下同部位装备" : string.Empty)
            : (equipped ? "当前已穿戴" : "选择穿戴后会替换同一栏位的装备");
        SetSceneText(root, "EquipmentDetailStatus", string.IsNullOrWhiteSpace(equipmentStatusMessage)
            ? detailStatus : equipmentStatusMessage + "\n" + detailStatus);
        ConfigureEquipmentPresentation(root, costsChanged);
    }

    private RectTransform ResolveEquipmentOnboardingTarget(Transform root)
    {
        if (root == null) return null;
        if (equipmentRefreshRunning || equipmentMutationRunning)
        {
            OnboardingHint = "正在同步装备信息，请稍候";
            return FindSceneTransform(root, "EquipmentDetailName") as RectTransform;
        }
        InventoryItemResponse selected = FindEquipmentItem(selectedEquipmentItemKey);
        Button action = FindSceneComponent<Button>(root, "EquipmentActionButton");
        if (CanWearForOnboarding(selected) && action != null && action.IsInteractable())
        {
            OnboardingHint = "点击「穿戴」，为「" + (GetCurrentEquipmentNpc()?.name ?? "当前伙伴") + "」装备「" + selected.name + "」";
            return action.transform as RectTransform;
        }
        var items = GetFilteredEquipmentItems();
        for (int index = 0; index < items.Count && index < _equipmentRows.Count; index++)
        {
            if (!CanWearForOnboarding(items[index])) continue;
            RectTransform row = _equipmentRows[index];
            if (row == null || !row.gameObject.activeInHierarchy) continue;
            RevealOnboardingEquipmentTarget(FindSceneComponent<ScrollRect>(root, "EquipmentItemsViewport"), row);
            OnboardingHint = "点击「" + items[index].name + "」查看装备，再点击「穿戴」";
            return row;
        }
        if (activeEquipmentCategory != "all" && _equipmentCategoryButtons.Count > 0)
        {
            OnboardingHint = "点击「全部」，查看仓库中可穿戴的装备";
            return ActiveRect(_equipmentCategoryButtons[0]);
        }
        for (int index = 0; serverPlayerNpcs != null && index < serverPlayerNpcs.Length && index < equipmentRoleChoices.Count; index++)
        {
            PlayerNpcResponse npc = serverPlayerNpcs[index];
            if (index == selectedEquipmentNpcIndex || npc == null) continue;
            _equipmentLoadouts.TryGetValue(npc.playerNpcId, out EquipmentLoadoutData loadout);
            bool candidate = false;
            foreach (InventoryItemResponse item in serverEquipmentWarehouse ?? Array.Empty<InventoryItemResponse>())
            {
                if (item == null || item.playerEquipmentId <= 0 || _equipmentWearers.ContainsKey(item.playerEquipmentId)) continue;
                string slot = GetEquipmentSlot(item);
                if (string.IsNullOrEmpty(slot)) continue;
                bool occupied = loadout?.equipment != null && Array.Exists(loadout.equipment,
                    worn => worn != null && NormalizeEquipmentType(worn.equipmentType) == slot);
                if (!occupied) { candidate = true; break; }
            }
            if (!candidate || !equipmentRoleChoices[index].IsInteractable()) continue;
            RectTransform choice = equipmentRoleChoices[index].transform as RectTransform;
            RevealOnboardingEquipmentTarget(equipmentRoleStrip, choice);
            OnboardingHint = "点击下方「" + npc.name + "」头像，切换伙伴后选择装备穿戴";
            return choice;
        }
        OnboardingHint = "当前没有可直接穿戴的仓库装备。已穿戴的记录由服务器确认，请稍候；也可关闭窗口查看其他页面";
        return ActiveRect(FindSceneComponent<Button>(root, "EquipmentCloseButton"));
    }

    private bool CanWearForOnboarding(InventoryItemResponse item)
    {
        return item != null && item.playerEquipmentId > 0 && !IsItemEquipped(item)
            && !_equipmentWearers.ContainsKey(item.playerEquipmentId) && !HasPendingEquipmentGrowthRequest(item.playerEquipmentId)
            && GetCurrentEquipmentNpc() != null && serverEquipmentLoadout != null
            && !string.IsNullOrEmpty(GetEquipmentSlot(item)) && string.IsNullOrEmpty(GetEquippedItemKey(GetEquipmentSlot(item)));
    }

    private static void RevealOnboardingEquipmentTarget(ScrollRect scroll, RectTransform target)
    {
        if (scroll == null || scroll.viewport == null || scroll.content == null || target == null) return;
        Canvas.ForceUpdateCanvases();
        Bounds bounds = RectTransformUtility.CalculateRelativeRectTransformBounds(scroll.viewport, target);
        Rect view = scroll.viewport.rect;
        Vector2 offset = Vector2.zero;
        if (scroll.vertical) offset.y = bounds.min.y < view.yMin ? view.yMin - bounds.min.y
            : bounds.max.y > view.yMax ? view.yMax - bounds.max.y : 0f;
        if (scroll.horizontal) offset.x = bounds.min.x < view.xMin ? view.xMin - bounds.min.x
            : bounds.max.x > view.xMax ? view.xMax - bounds.max.x : 0f;
        if (offset.sqrMagnitude < .01f) return;
        scroll.StopMovement();
        scroll.content.anchoredPosition += offset;
    }

    private void SelectEquipmentItem(Transform root, string itemKey, bool revealSelection = false)
    {
        InventoryItemResponse item = FindEquipmentItem(itemKey);
        if (item == null)
        {
            return;
        }

        if (selectedEquipmentItemKey != itemKey)
        {
            CloseEquipmentBreakthroughPanel();
        }
        if (activeEquipmentCategory != "all" && activeEquipmentCategory != GetEquipmentSlot(item))
        {
            activeEquipmentCategory = "all";
        }
        selectedEquipmentItemKey = itemKey;
        equipmentStatusMessage = string.Empty;
        RenderEquipmentScenePanel(root, revealSelection);
    }

    private void ToggleEquipment(Transform root, InventoryItemResponse item)
    {
        if (item == null || equipmentMutationRunning || equipmentRefreshRunning || HasPendingEquipmentGrowthRequest(item.playerEquipmentId))
        {
            return;
        }

        string slotId = GetEquipmentSlot(item);
        if (string.IsNullOrEmpty(slotId))
        {
            equipmentStatusMessage = "该物品没有可用装备栏位";
            RenderEquipmentScenePanel(root);
            return;
        }

        if (equipmentServerBacked)
        {
            PlayerNpcResponse npc = GetCurrentEquipmentNpc();
            if (npc == null || serverEquipmentLoadout == null)
            {
                equipmentStatusMessage = "当前没有可穿戴装备的 NPC";
                RenderEquipmentScenePanel(root);
                return;
            }

            if (_equipmentWearers.TryGetValue(item.playerEquipmentId, out PlayerNpcResponse wearer)
                && wearer.playerNpcId != npc.playerNpcId)
            {
                equipmentStatusMessage = "请切换到 " + wearer.name + " 后卸下该装备";
                RenderEquipmentScenePanel(root);
                return;
            }
            if (IsItemEquipped(item))
            {
                StartCoroutine(UnequipServerEquipment(npc.playerNpcId, item.playerEquipmentId));
            }
            else
            {
                if (!string.IsNullOrEmpty(GetEquippedItemKey(slotId)))
                {
                    equipmentStatusMessage = "请先卸下该角色同部位的装备";
                    RenderEquipmentScenePanel(root);
                    return;
                }
                StartCoroutine(EquipServerEquipment(npc.playerNpcId, item.playerEquipmentId));
            }
            return;
        }

        string currentKey = GetEquippedItemKey(slotId);
        if (currentKey == GetInventoryItemKey(item))
        {
            ClearEquippedItemKey(slotId);
            equipmentStatusMessage = equipmentServerBacked ? "已取消预览" : $"已卸下：{item.name}";
        }
        else
        {
            SetEquippedItemKey(slotId, GetInventoryItemKey(item));
            equipmentStatusMessage = equipmentServerBacked ? $"已预览穿戴：{item.name}" : $"已穿戴：{item.name}";
        }

        SaveEquipmentState();
        RenderEquipmentScenePanel(root);
    }

    private void UnequipEquipment(Transform root, string slotId)
    {
        string currentKey = GetEquippedItemKey(slotId);
        if (string.IsNullOrEmpty(currentKey))
        {
            equipmentStatusMessage = "该装备位当前为空";
            RenderEquipmentScenePanel(root);
            return;
        }

        if (equipmentServerBacked)
        {
            PlayerNpcResponse npc = GetCurrentEquipmentNpc();
            InventoryItemResponse item = FindEquipmentItem(currentKey);
            if (npc == null || item == null)
            {
                equipmentStatusMessage = "当前 NPC 的装备状态已变化，请刷新";
                RenderEquipmentScenePanel(root);
                return;
            }

            StartCoroutine(UnequipServerEquipment(npc.playerNpcId, item.playerEquipmentId));
            return;
        }

        ClearEquippedItemKey(slotId);
        SaveEquipmentState();
        equipmentStatusMessage = equipmentServerBacked ? "已取消预览" : $"已卸下{GetEquipmentSlotLabel(slotId)}装备";
        RenderEquipmentScenePanel(root);
    }

    private List<InventoryItemResponse> GetFilteredEquipmentItems()
    {
        List<InventoryItemResponse> result = new List<InventoryItemResponse>();
        if (currentEquipmentItems == null)
        {
            return result;
        }

        for (int i = 0; i < currentEquipmentItems.Length; i++)
        {
            InventoryItemResponse item = currentEquipmentItems[i];
            if (item == null
                || (equipmentServerBacked && item.playerEquipmentId <= 0)
                || (!equipmentServerBacked && (item.quantity <= 0 || (!IsEquipmentItem(item) && !IsPetItem(item)))))
            {
                continue;
            }

            string slotId = GetEquipmentSlot(item);
            if (activeEquipmentCategory != "all" && slotId != activeEquipmentCategory)
            {
                continue;
            }

            result.Add(item);
        }

        result.Sort(CompareEquipmentItems);
        return result;
    }

    private static int GetEquipmentQualityRank(string quality)
    {
        switch ((quality ?? string.Empty).Trim().ToUpperInvariant())
        {
            case "LEGENDARY": return 4;
            case "EPIC": return 3;
            case "EXCELLENT": return 2;
            case "FINE": return 1;
            default: return 0;
        }
    }

    private static int CompareEquipmentItems(InventoryItemResponse left, InventoryItemResponse right)
    {
        int qualityOrder = GetEquipmentQualityRank(right.quality).CompareTo(GetEquipmentQualityRank(left.quality));
        if (qualityOrder != 0) return qualityOrder;
        int levelOrder = right.level.CompareTo(left.level);
        if (levelOrder != 0) return levelOrder;
        int nameOrder = string.Compare(left.name, right.name, StringComparison.OrdinalIgnoreCase);
        return nameOrder != 0 ? nameOrder : left.playerEquipmentId.CompareTo(right.playerEquipmentId);
    }

    private InventoryItemResponse FindEquipmentItem(string itemKey)
    {
        if (string.IsNullOrEmpty(itemKey) || currentEquipmentItems == null)
        {
            return null;
        }

        for (int i = 0; i < currentEquipmentItems.Length; i++)
        {
            if (currentEquipmentItems[i] != null && GetInventoryItemKey(currentEquipmentItems[i]) == itemKey)
            {
                return currentEquipmentItems[i];
            }
        }

        return null;
    }

    private string GetEquipmentSlot(InventoryItemResponse item)
    {
        if (item == null)
        {
            return string.Empty;
        }

        if (equipmentServerBacked) return NormalizeEquipmentType(item.equipmentType);

        string equipmentType = (!string.IsNullOrEmpty(item.equipmentType) ? item.equipmentType : item.itemType ?? string.Empty)
            .Trim()
            .ToUpperInvariant();
        if (equipmentType == "WEAPON") return "weapon";
        if (equipmentType == "HELMET") return "helmet";
        if (equipmentType == "ARMOR") return "armor";
        if (equipmentType == "BOOTS") return "boots";
        if (equipmentType == "GLOVES") return "gloves";

        if (!IsEquipmentItem(item))
        {
            return string.Empty;
        }

        string key = NormalizeInventoryKey(
            string.IsNullOrEmpty(item.equipmentKey) ? GetInventoryItemKey(item) : item.equipmentKey);
        string name = item.name ?? string.Empty;
        if (IsWeaponEquipment(key, name))
        {
            return "weapon";
        }

        if (IsHelmetEquipment(key, name))
        {
            return "helmet";
        }

        if (IsArmorEquipment(key, name))
        {
            return "armor";
        }

        if (IsBootsEquipment(key, name))
        {
            return "boots";
        }

        if (IsGlovesEquipment(key, name))
        {
            return "gloves";
        }

        return string.Empty;
    }

    private static bool IsWeaponEquipment(string key, string name)
    {
        return key.Contains("weapon") || key.Contains("sword") || key.Contains("blade") || key.Contains("bow")
            || key.Contains("staff") || key.Contains("axe") || key.Contains("spear")
            || name.Contains("剑") || name.Contains("刀") || name.Contains("弓") || name.Contains("杖") || name.Contains("武器");
    }

    private static bool IsArmorEquipment(string key, string name)
    {
        return key.Contains("armor") || key.Contains("plate") || key.Contains("shield") || key.Contains("clothes")
            || name.Contains("甲") || name.Contains("铠") || name.Contains("盾") || name.Contains("护甲") || name.Contains("防具");
    }

    private static bool IsHelmetEquipment(string key, string name)
    {
        return key.Contains("helmet") || key.Contains("helm") || key.Contains("headgear")
            || name.Contains("头盔") || name.Contains("盔") || name.Contains("帽");
    }

    private static bool IsBootsEquipment(string key, string name)
    {
        return key.Contains("boots") || key.Contains("boot") || key.Contains("shoes") || key.Contains("shoe")
            || name.Contains("靴") || name.Contains("鞋");
    }

    private static bool IsGlovesEquipment(string key, string name)
    {
        return key.Contains("gloves") || key.Contains("glove") || key.Contains("gauntlet")
            || name.Contains("手套") || name.Contains("护手") || name.Contains("拳套");
    }

    private string GetEquippedItemKey(string slotId)
    {
        if (equipmentServerBacked)
        {
            if (currentEquipmentItems == null)
            {
                return string.Empty;
            }

            for (int i = 0; i < currentEquipmentItems.Length; i++)
            {
                InventoryItemResponse item = currentEquipmentItems[i];
                if (item != null && IsItemEquipped(item) && GetEquipmentSlot(item) == slotId)
                {
                    return GetInventoryItemKey(item);
                }
            }

            return string.Empty;
        }

        string key = PlayerPrefs.GetString(GetEquipmentStateKey(slotId), string.Empty);
        if (!string.IsNullOrEmpty(key))
        {
            return key;
        }

        if (!equipmentServerBacked && slotId == "weapon")
        {
            return PlayerPrefs.GetString("EquippedItemKey", string.Empty);
        }

        return string.Empty;
    }

    private void SetEquippedItemKey(string slotId, string itemKey)
    {
        PlayerPrefs.SetString(GetEquipmentStateKey(slotId), itemKey ?? string.Empty);
        if (!equipmentServerBacked && slotId == "weapon")
        {
            PlayerPrefs.SetString("EquippedItemKey", itemKey ?? string.Empty);
        }
    }

    private void ClearEquippedItemKey(string slotId)
    {
        PlayerPrefs.DeleteKey(GetEquipmentStateKey(slotId));
        if (!equipmentServerBacked && slotId == "weapon")
        {
            PlayerPrefs.DeleteKey("EquippedItemKey");
        }
    }

    private string GetEquipmentStateKey(string slotId)
    {
        string prefix = equipmentServerBacked ? "EquipmentPreview" : "Equipped";
        string suffix = char.ToUpper(slotId[0]) + slotId.Substring(1);
        return prefix + suffix + "Key";
    }

    private void SaveEquipmentState()
    {
        PlayerPrefs.Save();
    }

    private bool IsItemEquipped(InventoryItemResponse item)
    {
        if (equipmentServerBacked)
        {
            PlayerNpcResponse wearer;
            PlayerNpcResponse selectedNpc = GetCurrentEquipmentNpc();
            return item != null && selectedNpc != null
                && _equipmentWearers.TryGetValue(item.playerEquipmentId, out wearer)
                && wearer.playerNpcId == selectedNpc.playerNpcId;
        }

        string slotId = GetEquipmentSlot(item);
        return !string.IsNullOrEmpty(slotId) && GetEquippedItemKey(slotId) == GetInventoryItemKey(item);
    }

    private static bool IsItemEquippedByStatus(InventoryItemResponse item)
    {
        return item != null && string.Equals(item.status, "EQUIPPED", StringComparison.OrdinalIgnoreCase);
    }

    private EquipmentStats CalculateEquippedStats()
    {
        if (equipmentServerBacked && serverEquipmentLoadout != null)
        {
            EquipmentStats serverStats = new EquipmentStats
            {
                Attack = serverEquipmentLoadout.totalAttack,
                Defense = serverEquipmentLoadout.totalDefense,
                Health = serverEquipmentLoadout.totalHealth,
                Speed = serverEquipmentLoadout.totalSpeed
            };
            return serverStats;
        }

        if (equipmentServerBacked) return new EquipmentStats();

        EquipmentStats result = new EquipmentStats
        {
            Attack = 10,
            Defense = 8,
            Health = 100,
            Speed = 10
        };

        for (int i = 0; i < EquipmentSlotIds.Length; i++)
        {
            InventoryItemResponse item = FindEquipmentItem(GetEquippedItemKey(EquipmentSlotIds[i]));
            if (item == null)
            {
                continue;
            }

            EquipmentStats itemStats = GetEquipmentStats(item);
            result.Attack += itemStats.Attack;
            result.Defense += itemStats.Defense;
            result.Health += itemStats.Health;
            result.Speed += itemStats.Speed;
        }

        return result;
    }

    private EquipmentStats GetEquipmentStats(InventoryItemResponse item)
    {
        if (equipmentServerBacked && item != null)
        {
            EquipmentStats serverStats = new EquipmentStats
            {
                Attack = item.attackBonus,
                Defense = item.defenseBonus,
                Health = item.healthBonus,
                Speed = item.speedBonus
            };
            return serverStats;
        }

        string slotId = GetEquipmentSlot(item);
        string key = NormalizeInventoryKey(GetInventoryItemKey(item));
        int variant = StableInventoryHash(key) % 6;
        EquipmentStats result = new EquipmentStats();
        if (slotId == "weapon")
        {
            result.Attack = 12 + variant;
        }
        else if (slotId == "helmet")
        {
            result.Defense = 7 + variant;
            result.Health = 20 + variant * 2;
        }
        else if (slotId == "armor")
        {
            result.Defense = 12 + variant;
            result.Health = 35 + variant * 3;
        }
        else if (slotId == "boots")
        {
            result.Defense = 3 + variant / 2;
            result.Health = 8 + variant;
            result.Speed = 3 + variant / 2;
        }
        else if (slotId == "gloves")
        {
            result.Attack = 5 + variant;
            result.Defense = 2 + variant / 2;
            result.Speed = 1 + variant / 3;
        }

        return result;
    }

    private string GetEquipmentDescription(InventoryItemResponse item)
    {
        if (equipmentServerBacked && item != null && !string.IsNullOrEmpty(item.description))
        {
            return item.description;
        }

        string slot = GetEquipmentSlot(item);
        if (slot == "weapon") return "适合领主出征的攻击装备，提升基础攻击。";
        if (slot == "helmet") return "保护头部的防御装备，提升生命与防御。";
        if (slot == "armor") return "守护领地的护甲装备，提升防御与生命。";
        if (slot == "boots") return "兼顾防护与行动的靴子，可提升速度。";
        if (slot == "gloves") return "强化攻击动作的手套，补充战斗属性。";
        return string.Empty;
    }

    private string BuildEquipmentNextUpgradeText(InventoryItemResponse item)
    {
        EquipmentUpgradePreviewData preview = equipmentUpgradePreview;
        if (!equipmentServerBacked || item == null || equipmentUpgradePreviewRequestId != item.playerEquipmentId
            || equipmentUpgradePreviewRunning || !string.IsNullOrEmpty(equipmentUpgradePreviewError)
            || preview == null || preview.maxLevelReached) return string.Empty;

        var costs = new List<string>();
        if (preview.goldCost > 0) costs.Add($"金币 ×{preview.goldCost:N0}");
        foreach (EquipmentUpgradeResourceCostPreviewData resource in preview.resourceCosts ?? Array.Empty<EquipmentUpgradeResourceCostPreviewData>())
        {
            if (resource == null || resource.amount <= 0) continue;
            string name = string.IsNullOrWhiteSpace(resource.itemName) ? GetRewardDisplayName("ITEM", resource.itemKey) : resource.itemName;
            costs.Add($"{name} ×{resource.amount:N0}");
        }
        if (preview.isBreakthrough && preview.requiredMaterialCount > 0)
            costs.Add($"同款装备 ×{preview.requiredMaterialCount}");
        string action = preview.isBreakthrough ? "突破" : "升级";
        string availability = HasEquipmentUpgradeFunds(preview) ? string.Empty : "（资源不足）";
        return $"{action}至 Lv.{preview.targetLevel}{availability}\n{(costs.Count == 0 ? "无需资源" : string.Join(" · ", costs))}";
    }

    private string BuildEquipmentAutoUpgradePreviewText(InventoryItemResponse item)
    {
        if (!equipmentServerBacked || item == null)
        {
            return string.Empty;
        }
        if (!string.IsNullOrEmpty(equipmentGrowthPersistenceError)) return equipmentGrowthPersistenceError;
        if (HasPendingEquipmentGrowthRequest(item.playerEquipmentId))
        {
            return "正在确认升级结果，无需重复操作";
        }
        if (equipmentRefreshRunning) return "正在查看装备…";
        if (!_equipmentDataReadSucceeded) return "请刷新背包后再升级";
        if (equipmentUpgradePreviewRequestId == item.playerEquipmentId && !string.IsNullOrEmpty(equipmentUpgradePreviewError))
            return "升级预览：" + equipmentUpgradePreviewError + "。请刷新背包重试。";
        if (equipmentUpgradePreviewRunning) return "正在读取升级费用...";
        if (equipmentUpgradePreviewRequestId == item.playerEquipmentId && equipmentUpgradePreview != null
            && equipmentUpgradePreview.maxLevelReached)
        {
            return $"已达到最高等级 Lv.{equipmentUpgradePreview.maxLevel}";
        }
        if (equipmentUpgradePreviewRequestId == item.playerEquipmentId && equipmentUpgradePreview != null
            && equipmentUpgradePreview.isBreakthrough)
        {
            return "已到达突破门槛，请先选择材料手动突破，再继续一键升级";
        }
        if (equipmentAutoUpgradePreviewId != item.playerEquipmentId || equipmentAutoUpgradePreviewRunning)
        {
            return "正在读取下一级属性...";
        }
        if (!string.IsNullOrEmpty(equipmentAutoUpgradePreviewError))
        {
            return "下一级属性：" + equipmentAutoUpgradePreviewError;
        }
        if (equipmentAutoUpgradePreview == null)
        {
            return "下一级属性暂未返回，请刷新重试";
        }

        EquipmentAutoUpgradePreviewData preview = equipmentAutoUpgradePreview;
        if (preview.playerEquipmentId != item.playerEquipmentId || preview.currentLevel != item.level)
        {
            return "装备等级已变化，请刷新下一级属性";
        }
        int nextLevel = item.level + 1;
        if (preview.upgradeSteps != null)
        {
            foreach (EquipmentAutoUpgradeStepData step in preview.upgradeSteps)
            {
                if (step == null || step.fromLevel != item.level || step.targetLevel != nextLevel)
                {
                    continue;
                }
                long attack = item.attackBonus + GetEquipmentStepDeltaAttack(step);
                long defense = item.defenseBonus + GetEquipmentStepDeltaDefense(step);
                long health = item.healthBonus + GetEquipmentStepDeltaHealth(step);
                long speed = item.speedBonus + GetEquipmentStepDeltaSpeed(step);
                return $"下一级 Lv.{nextLevel}（装备属性）"
                    + $"\n攻击 {attack:+#;-#;0}　防御 {defense:+#;-#;0}"
                    + $"\n生命 {health:+#;-#;0}　速度 {speed:+#;-#;0}";
            }
        }
        return $"下一级 Lv.{nextLevel} 的属性暂未返回，请刷新重试";
    }

    private static string FormatEquipmentAutoUpgradeCosts(EquipmentAutoUpgradePreviewData preview)
    {
        if (preview.payableTargetLevel <= preview.currentLevel)
            return "一键升级：当前无可升级等级";

        long gold = 0;
        var resources = new Dictionary<string, (string name, long amount)>(StringComparer.OrdinalIgnoreCase);
        var levels = new HashSet<int>();
        foreach (EquipmentAutoUpgradeStepData step in preview.upgradeSteps ?? Array.Empty<EquipmentAutoUpgradeStepData>())
        {
            if (step == null || step.targetLevel <= preview.currentLevel || step.targetLevel > preview.payableTargetLevel
                || !levels.Add(step.targetLevel)) continue;
            gold += step.goldCost;
            foreach (EquipmentAutoUpgradeResourceCostData resource in step.resourceCosts ?? Array.Empty<EquipmentAutoUpgradeResourceCostData>())
            {
                if (resource == null || resource.amount <= 0) continue;
                string name = string.IsNullOrWhiteSpace(resource.itemName) ? GetRewardDisplayName("ITEM", resource.itemKey) : resource.itemName;
                string key = !string.IsNullOrWhiteSpace(resource.itemKey) ? resource.itemKey
                    : resource.itemId > 0 ? "#" + resource.itemId : name;
                resources.TryGetValue(key, out var total);
                resources[key] = (name, total.amount + resource.amount);
            }
        }
        string heading = $"一键升级至 Lv.{preview.payableTargetLevel}";
        if (levels.Count != preview.payableTargetLevel - preview.currentLevel)
            return heading + "\n费用暂不可用";
        var costs = new List<string>();
        if (gold > 0) costs.Add($"金币 ×{gold:N0}");
        foreach (var resource in resources.Values) costs.Add($"{resource.name} ×{resource.amount:N0}");
        return heading + "\n" + (costs.Count == 0 ? "无需资源" : string.Join(" · ", costs));
    }

    private static long GetEquipmentStepDeltaHealth(EquipmentAutoUpgradeStepData step)
    {
        return step.deltaHealth != 0 ? step.deltaHealth : step.healthBonusDelta != 0
            ? step.healthBonusDelta : step.afterHealthBonus - step.beforeHealthBonus;
    }

    private static long GetEquipmentStepDeltaAttack(EquipmentAutoUpgradeStepData step)
    {
        return step.deltaAttack != 0 ? step.deltaAttack : step.attackBonusDelta != 0
            ? step.attackBonusDelta : step.afterAttackBonus - step.beforeAttackBonus;
    }

    private static long GetEquipmentStepDeltaDefense(EquipmentAutoUpgradeStepData step)
    {
        return step.deltaDefense != 0 ? step.deltaDefense : step.defenseBonusDelta != 0
            ? step.defenseBonusDelta : step.afterDefenseBonus - step.beforeDefenseBonus;
    }

    private static long GetEquipmentStepDeltaSpeed(EquipmentAutoUpgradeStepData step)
    {
        return step.deltaSpeed != 0 ? step.deltaSpeed : step.speedBonusDelta != 0
            ? step.speedBonusDelta : step.afterSpeedBonus - step.beforeSpeedBonus;
    }

    private static string FormatAutoUpgradeOutcome(string outcome)
    {
        if (string.Equals(outcome, "TARGET_REACHED", StringComparison.OrdinalIgnoreCase))
        {
            return "可达到目标";
        }
        if (string.Equals(outcome, "PARTIAL", StringComparison.OrdinalIgnoreCase))
        {
            return "资源不足，部分升级";
        }
        if (string.Equals(outcome, "BREAKTHROUGH_REQUIRED", StringComparison.OrdinalIgnoreCase))
        {
            return "已到突破门槛，需要手动突破";
        }
        return string.IsNullOrEmpty(outcome) ? "待确认" : outcome;
    }

    private void ResetEquipmentUpgradePreview()
    {
        if (!equipmentGrowthPreservesBreakthrough) CloseEquipmentBreakthroughPanel();
        _equipmentSinglePreviewVersion++;
        equipmentUpgradePreview = null;
        equipmentUpgradePreviewRequestId = 0L;
        equipmentUpgradePreviewRunning = false;
        equipmentUpgradePreviewError = string.Empty;
    }

    private void EnsureEquipmentUpgradePreview(InventoryItemResponse item)
    {
        if (!equipmentServerBacked
            || item == null
            || item.playerEquipmentId <= 0L
            || !_equipmentDataReadSucceeded
            || equipmentRefreshRunning
            || equipmentMutationRunning)
        {
            return;
        }
        if (equipmentUpgradePreviewRequestId == item.playerEquipmentId
            && (equipmentUpgradePreviewRunning
                || equipmentUpgradePreview != null
                || !string.IsNullOrEmpty(equipmentUpgradePreviewError)))
        {
            return;
        }

        equipmentUpgradePreview = null;
        equipmentUpgradePreviewRequestId = item.playerEquipmentId;
        equipmentUpgradePreviewRunning = true;
        equipmentUpgradePreviewError = string.Empty;
        StartCoroutine(RefreshEquipmentUpgradePreview(item.playerEquipmentId, item.level));
    }

    private IEnumerator RefreshEquipmentUpgradePreview(long playerEquipmentId, int expectedLevel)
    {
        int previewVersion = ++_equipmentSinglePreviewVersion;
        int readVersion = _equipmentReadVersion;
        int playerId = GameSession.PlayerId;
        string sessionToken = GameSession.Token;
        UnityWebRequest request = CreateAuthorizedGet($"/equipment/{playerEquipmentId}/upgrade-preview");
        if (request == null)
        {
            if (equipmentUpgradePreviewRequestId == playerEquipmentId)
            {
                equipmentUpgradePreviewRunning = false;
                equipmentUpgradePreviewError = requestCreationError;
                RenderEquipmentScenePanel(GetEquipmentPanelRoot());
            }
            yield break;
        }

        using (request)
        {
            yield return request.SendWebRequest();
            if (equipmentUpgradePreviewRequestId != playerEquipmentId
                || previewVersion != _equipmentSinglePreviewVersion || readVersion != _equipmentReadVersion
                || playerId != GameSession.PlayerId || sessionToken != GameSession.Token
                || equipmentPanelObject == null)
            {
                yield break;
            }
            if (HandleUnauthorizedResponse(request))
            {
                equipmentUpgradePreviewRunning = false;
                yield break;
            }

            EquipmentUpgradePreviewApiResponse response = ParseJson<EquipmentUpgradePreviewApiResponse>(
                request.downloadHandler.text);
            if (request.result != UnityWebRequest.Result.Success
                || response == null
                || response.code != 200
                || response.data == null)
            {
                equipmentUpgradePreviewError = response == null
                    ? ApiRequestUtility.GetErrorMessage(request, "请求失败")
                    : GetApiError(response);
            }
            else if (!IsValidEquipmentSinglePreview(response.data, playerEquipmentId, expectedLevel))
            {
                equipmentUpgradePreview = null;
                equipmentUpgradePreviewError = "装备状态已变化，请刷新后重试";
            }
            else
            {
                equipmentUpgradePreview = response.data;
                equipmentUpgradePreviewError = string.Empty;
            }
        }

        equipmentUpgradePreviewRunning = false;
        RenderEquipmentScenePanel(GetEquipmentPanelRoot());
    }

    private string GetEquipmentTypeLabel(InventoryItemResponse item)
    {
        string slot = GetEquipmentSlot(item);
        return GetEquipmentSlotLabel(slot);
    }

    private static string GetEquipmentQualityLabel(string quality)
    {
        switch (GetEquipmentQualityRank(quality))
        {
            case 4: return "传说";
            case 3: return "史诗";
            case 2: return "稀有";
            case 1: return "优秀";
            default: return "普通";
        }
    }

    private static string GetEquipmentSlotLabel(string slotId)
    {
        if (slotId == "weapon") return "武器";
        if (slotId == "helmet") return "头盔";
        if (slotId == "armor") return "护甲";
        if (slotId == "boots") return "靴子";
        if (slotId == "gloves") return "手套";
        return string.IsNullOrEmpty(slotId) ? "未分类" : slotId.ToUpperInvariant();
    }

    private static string GetSlotIcon(string slotId)
    {
        if (slotId == "weapon") return "剑";
        if (slotId == "helmet") return "盔";
        if (slotId == "armor") return "甲";
        if (slotId == "boots") return "靴";
        if (slotId == "gloves") return "套";
        return "装";
    }

    private Color GetEquipmentColor(InventoryItemResponse item)
    {
        return GetEquipmentSlotColor(GetEquipmentSlot(item));
    }

    private static Color GetEquipmentSlotColor(string slot)
    {
        if (slot == "weapon") return new Color(0.83f, 0.38f, 0.24f, 1f);
        if (slot == "helmet") return new Color(0.76f, 0.57f, 0.22f, 1f);
        if (slot == "armor") return new Color(0.28f, 0.55f, 0.76f, 1f);
        if (slot == "boots") return new Color(0.32f, 0.62f, 0.43f, 1f);
        if (slot == "gloves") return new Color(0.63f, 0.42f, 0.68f, 1f);
        return new Color(0.55f, 0.55f, 0.55f, 1f);
    }

    private static string ToPascalCase(string value)
    {
        return string.IsNullOrEmpty(value) ? string.Empty : char.ToUpper(value[0]) + value.Substring(1);
    }

    private PlayerNpcResponse GetCurrentEquipmentNpc()
    {
        if (serverPlayerNpcs == null || serverPlayerNpcs.Length == 0)
        {
            return null;
        }

        selectedEquipmentNpcIndex = Mathf.Clamp(selectedEquipmentNpcIndex, 0, serverPlayerNpcs.Length - 1);
        return serverPlayerNpcs[selectedEquipmentNpcIndex];
    }

    private void ConfigureServerNpcControls(Transform root)
    {
        Transform panel = FindSceneTransform(root, "EquipmentSlotsCard");
        if (panel == null)
        {
            panel = FindSceneTransform(root, "EquipmentPanel");
        }
        if (panel == null)
        {
            return;
        }

        Button previous = FindSceneComponent<Button>(panel, "EquipmentNpcPreviousButton");
        Button next = FindSceneComponent<Button>(panel, "EquipmentNpcNextButton");
        if (previous != null) previous.gameObject.SetActive(false);
        if (next != null) next.gameObject.SetActive(false);
        Button upgrade = FindSceneComponent<Button>(panel, "EquipmentNpcUpgradeButton");
        if (!equipmentServerBacked)
        {
            if (previous != null) previous.gameObject.SetActive(false);
            if (next != null) next.gameObject.SetActive(false);
            if (upgrade != null) upgrade.gameObject.SetActive(false);
            return;
        }

        PlayerNpcResponse selectedNpc = GetCurrentEquipmentNpc();
        if (upgrade != null) EnsureNpcAutoUpgradePreview(selectedNpc);
        bool npcMaxLevelReached = selectedNpc != null
            && selectedNpc.maxLevel > 0
            && selectedNpc.level >= selectedNpc.maxLevel;
        bool canSwitch = serverPlayerNpcs.Length > 1 && !equipmentRefreshRunning && !equipmentMutationRunning;
        if (previous != null) previous.interactable = canSwitch;
        if (next != null) next.interactable = canSwitch;
        bool autoReady = selectedNpc != null
            && npcAutoUpgradePreviewId == selectedNpc.playerNpcId
            && npcAutoUpgradePreview != null
            && !string.IsNullOrEmpty(npcAutoUpgradePreview.planFingerprint)
            && npcAutoUpgradePreview.payableTargetLevel > npcAutoUpgradePreview.currentLevel;
        bool autoUnavailable = selectedNpc != null
            && npcAutoUpgradePreviewId == selectedNpc.playerNpcId
            && npcAutoUpgradePreview != null
            && !string.IsNullOrEmpty(npcAutoUpgradePreview.planFingerprint)
            && npcAutoUpgradePreview.payableTargetLevel <= npcAutoUpgradePreview.currentLevel;
        bool autoLoading = selectedNpc != null
            && npcAutoUpgradePreviewId == selectedNpc.playerNpcId
            && npcAutoUpgradePreviewRunning;
        if (upgrade != null) upgrade.interactable = selectedNpc != null
            && !equipmentRefreshRunning
            && !equipmentMutationRunning
            && !autoLoading
            && !autoUnavailable
            && !npcMaxLevelReached
            && autoReady;
        SetSceneButtonText(upgrade, "一键升级");
        BindSceneButton(previous, () => ChangeEquipmentNpc(-1));
        BindSceneButton(next, () => ChangeEquipmentNpc(1));
        BindSceneButton(upgrade, () =>
        {
            if (autoReady && !equipmentMutationRunning && !equipmentRefreshRunning)
                StartCoroutine(AutoUpgradeCurrentServerNpc(selectedNpc));
        });
    }

    private void ChangeEquipmentNpc(int offset)
    {
        if (serverPlayerNpcs == null || serverPlayerNpcs.Length == 0 || equipmentRefreshRunning || equipmentMutationRunning)
        {
            return;
        }

        selectedEquipmentNpcIndex = (selectedEquipmentNpcIndex + offset + serverPlayerNpcs.Length) % serverPlayerNpcs.Length;
        selectedEquipmentItemKey = string.Empty;
        ResetEquipmentUpgradePreview();
        ResetEquipmentAutoUpgradePreviews();
        if (!equipmentServerBacked)
        {
            RenderEquipmentScenePanel(GetEquipmentPanelRoot());
            return;
        }
        equipmentRefreshRunning = true;
        serverEquipmentLoadout = null;
        RebuildServerEquipmentItems();
        equipmentStatusMessage = "正在读取所选 NPC 的装备...";
        RenderEquipmentScenePanel(GetEquipmentPanelRoot());
        StartCoroutine(ChangeSelectedNpcLoadout());
    }

    private IEnumerator ChangeSelectedNpcLoadout()
    {
        int readVersion = ++_equipmentReadVersion;
        serverEquipmentLoadout = null;
        yield return RefreshSelectedNpcLoadout();
        if (readVersion != _equipmentReadVersion) yield break;
        if (!equipmentRefreshRunning)
        {
            RenderEquipmentScenePanel(GetEquipmentPanelRoot());
            yield break;
        }

        RebuildServerEquipmentItems();
        equipmentRefreshRunning = false;
        PlayerNpcResponse npc = GetCurrentEquipmentNpc();
        equipmentStatusMessage = npc == null ? "当前没有 NPC" : $"已切换到 {npc.name}";
        RenderEquipmentScenePanel(GetEquipmentPanelRoot());
    }

    private void ConfigureServerEquipmentDetailActions(Transform root, InventoryItemResponse item)
    {
        Button upgrade = FindSceneComponent<Button>(root, "EquipmentUpgradeButton");
        Button autoUpgrade = FindSceneComponent<Button>(root, "EquipmentAutoUpgradeButton");
        Button lockButton = FindSceneComponent<Button>(root, "EquipmentLockButton");
        if (!equipmentServerBacked)
        {
            SetSceneButtonText(upgrade, "升级");
            SetSceneButtonText(autoUpgrade, "一键升级");
            SetSceneButtonText(lockButton, item != null && item.locked ? "解锁" : "锁定");
            if (upgrade != null) upgrade.interactable = false;
            if (autoUpgrade != null) autoUpgrade.interactable = false;
            if (lockButton != null) lockButton.interactable = false;
            return;
        }

        EnsureEquipmentAutoUpgradePreview(item);
        bool busy = equipmentMutationRunning || equipmentRefreshRunning;
        bool previewMatches = item != null && equipmentUpgradePreviewRequestId == item.playerEquipmentId;
        bool singleReady = previewMatches && equipmentUpgradePreview != null
            && equipmentUpgradePreview.currentLevel == item.level && !equipmentUpgradePreviewRunning;
        bool maxLevelReached = singleReady && (equipmentUpgradePreview.maxLevelReached
            || item.level >= equipmentUpgradePreview.maxLevel);
        bool breakthrough = singleReady && equipmentUpgradePreview.isBreakthrough;
        bool singleInsufficient = singleReady && !HasEquipmentUpgradeFunds(equipmentUpgradePreview);
        bool pending = item != null && HasPendingEquipmentGrowthRequest(item.playerEquipmentId);
        bool autoReady = HasCurrentEquipmentAutoUpgradePreview(item)
            && !equipmentAutoUpgradePreviewRunning;
        bool canAutoUpgrade = autoReady && equipmentAutoUpgradePreview.payableTargetLevel > item.level;
        bool canPersistGrowth = string.IsNullOrEmpty(equipmentGrowthPersistenceError);

        if (upgrade != null) upgrade.interactable = canPersistGrowth && !busy && !pending && item != null && !maxLevelReached
            && !singleInsufficient && singleReady;
        if (autoUpgrade != null) autoUpgrade.interactable = canPersistGrowth && !busy && !pending && !breakthrough && item != null && !maxLevelReached
            && canAutoUpgrade;
        if (lockButton != null) lockButton.interactable = item != null && !busy && !pending;

        SetSceneButtonText(upgrade, breakthrough ? "突破" : "升级");
        SetSceneButtonText(autoUpgrade, "一键升级");
        SetSceneButtonText(lockButton, item != null && item.locked ? "解锁" : "锁定");

        BindSceneButton(upgrade, () =>
        {
            if (busy || equipmentMutationRunning || equipmentRefreshRunning || !canPersistGrowth) return;
            if (item == null) return;
            if (HasPendingEquipmentGrowthRequest(item.playerEquipmentId)) return;
            if (!singleReady || maxLevelReached || singleInsufficient) return;
            if (breakthrough)
            {
                ShowEquipmentBreakthroughPanel(item);
                return;
            }
            UpgradeServerEquipment(item);
        });
        BindSceneButton(autoUpgrade, () =>
        {
            if (busy || item == null || equipmentMutationRunning || equipmentRefreshRunning || !canPersistGrowth
                || HasPendingEquipmentGrowthRequest(item.playerEquipmentId) || breakthrough) return;
            if (!canAutoUpgrade) return;
            StartCoroutine(AutoUpgradeServerEquipment(item));
        });
        BindSceneButton(lockButton, () => ToggleServerEquipmentLock(item));
    }

    private void RetryEquipmentUpgradePreview(Transform root)
    {
        if (equipmentMutationRunning || equipmentRefreshRunning || equipmentPanelObject == null) return;
        ResetEquipmentUpgradePreview();
        _equipmentAutoPreviewVersion++;
        equipmentAutoUpgradePreview = null;
        equipmentAutoUpgradePreviewId = 0L;
        equipmentAutoUpgradePreviewRunning = false;
        equipmentAutoUpgradePreviewError = string.Empty;
        equipmentRefreshRunning = true;
        equipmentStatusMessage = "正在查看升级费用…";
        RenderEquipmentScenePanel(root);
        StartCoroutine(GetEquipmentInventoryList());
    }

    private bool HasCurrentEquipmentAutoUpgradePreview(InventoryItemResponse item)
    {
        return _equipmentDataReadSucceeded && item != null && equipmentAutoUpgradePreviewId == item.playerEquipmentId
            && IsValidEquipmentAutoUpgradePreview(equipmentAutoUpgradePreview, item.playerEquipmentId,
                item.level, equipmentUpgradePreview != null ? equipmentUpgradePreview.maxLevel : 0);
    }

    private static bool IsValidEquipmentAutoUpgradePreview(EquipmentAutoUpgradePreviewData preview,
        long playerEquipmentId, int currentLevel, int maxLevel)
    {
        if (preview == null || preview.playerEquipmentId != playerEquipmentId
            || preview.currentLevel != currentLevel || currentLevel < 1
            || preview.requestedTargetLevel <= currentLevel
            || preview.requestedTargetLevel > Math.Min(maxLevel, 100)
            || preview.payableTargetLevel < currentLevel || preview.payableTargetLevel > preview.requestedTargetLevel
            || preview.upgradeLevelCount != preview.payableTargetLevel - currentLevel
            || !IsValidUpgradePlanFingerprint(preview.planFingerprint)) return false;
        return true;
    }

    private static bool IsValidNpcAutoUpgradePreview(
        NpcAutoUpgradePreviewData preview,
        long playerNpcId,
        int requestedTargetLevel)
    {
        return preview != null
            && preview.playerNpcId == playerNpcId
            && preview.currentLevel >= 1
            && preview.requestedTargetLevel == requestedTargetLevel
            && preview.requestedTargetLevel > preview.currentLevel
            && preview.payableTargetLevel >= preview.currentLevel
            && preview.payableTargetLevel <= preview.requestedTargetLevel
            && preview.upgradeLevelCount == preview.payableTargetLevel - preview.currentLevel
            && IsValidUpgradePlanFingerprint(preview.planFingerprint);
    }

    private void UpgradeServerEquipment(InventoryItemResponse item)
    {
        if (item != null && !equipmentMutationRunning && !equipmentRefreshRunning
            && !HasPendingEquipmentGrowthRequest(item.playerEquipmentId))
        {
            StartCoroutine(UpgradeServerEquipmentRequest(item.playerEquipmentId));
        }
    }

    private void ToggleServerEquipmentLock(InventoryItemResponse item)
    {
        if (item != null && !equipmentMutationRunning && !equipmentRefreshRunning && !HasPendingEquipmentGrowthRequest(item.playerEquipmentId))
        {
            StartCoroutine(SetServerEquipmentLock(item.playerEquipmentId, !item.locked));
        }
    }

    private void UpgradeCurrentServerNpc()
    {
        PlayerNpcResponse npc = GetCurrentEquipmentNpc();
        if (npc != null
            && (npc.maxLevel <= 0 || npc.level < npc.maxLevel)
            && !equipmentMutationRunning
            && !equipmentRefreshRunning)
        {
            StartCoroutine(UpgradeServerNpcRequest(npc.playerNpcId));
        }
    }

    private void ResetEquipmentAutoUpgradePreviews()
    {
        _equipmentAutoPreviewVersion++;
        equipmentAutoUpgradePreview = null;
        equipmentAutoUpgradePreviewId = 0L;
        equipmentAutoUpgradePreviewRunning = false;
        equipmentAutoUpgradePreviewError = string.Empty;
        npcAutoUpgradePreview = null;
        npcAutoUpgradePreviewId = 0L;
        npcAutoUpgradePreviewRunning = false;
        npcAutoUpgradePreviewError = string.Empty;
        npcAutoUpgradeIdempotencyKey = string.Empty;
        equipmentAutoUpgradeIdempotencyKey = string.Empty;
        npcAutoUpgradeRequestSignature = string.Empty;
        equipmentAutoUpgradeRequestSignature = string.Empty;
    }

    private void EnsureNpcAutoUpgradePreview(PlayerNpcResponse npc)
    {
        if (!equipmentServerBacked || npc == null || npc.playerNpcId <= 0L || equipmentRefreshRunning || equipmentMutationRunning)
        {
            return;
        }
        if (npc.maxLevel > 0 && npc.level >= npc.maxLevel)
        {
            npcAutoUpgradePreview = null;
            npcAutoUpgradePreviewId = npc.playerNpcId;
            npcAutoUpgradePreviewRunning = false;
            npcAutoUpgradePreviewError = "NPC 已满级";
            return;
        }

        if (npcAutoUpgradePreviewId == npc.playerNpcId
            && (npcAutoUpgradePreviewRunning || npcAutoUpgradePreview != null || !string.IsNullOrEmpty(npcAutoUpgradePreviewError)))
        {
            return;
        }

        if (npcAutoUpgradePreviewId != npc.playerNpcId)
        {
            npcAutoUpgradeIdempotencyKey = string.Empty;
            npcAutoUpgradeRequestSignature = string.Empty;
        }

        npcAutoUpgradePreview = null;
        npcAutoUpgradePreviewId = npc.playerNpcId;
        npcAutoUpgradePreviewRunning = true;
        npcAutoUpgradePreviewError = string.Empty;
        int targetLevel = npc.maxLevel > npc.level ? npc.maxLevel : 100;
        StartCoroutine(LoadNpcAutoUpgradePreview(npc.playerNpcId, targetLevel));
    }

    private IEnumerator LoadNpcAutoUpgradePreview(long playerNpcId, int targetLevel)
    {
        UnityWebRequest request = CreateAuthorizedGet($"/npc/{playerNpcId}/auto-upgrade-preview?targetLevel={Mathf.Clamp(targetLevel, 1, 100)}");
        if (request == null)
        {
            npcAutoUpgradePreviewRunning = false;
            npcAutoUpgradePreviewError = requestCreationError;
            RenderEquipmentScenePanel(GetEquipmentPanelRoot());
            yield break;
        }

        using (request)
        {
            yield return request.SendWebRequest();
            if (npcAutoUpgradePreviewId != playerNpcId)
            {
                yield break;
            }
            if (HandleUnauthorizedResponse(request))
            {
                npcAutoUpgradePreviewRunning = false;
                yield break;
            }

            NpcAutoUpgradePreviewApiResponse response = ParseJson<NpcAutoUpgradePreviewApiResponse>(request.downloadHandler.text);
            if (request.result != UnityWebRequest.Result.Success || response == null || response.code != 200 || response.data == null)
            {
                npcAutoUpgradePreviewError = response == null
                    ? ApiRequestUtility.GetErrorMessage(request, "请求失败")
                    : GetApiError(response);
            }
            else if (!IsValidNpcAutoUpgradePreview(response.data, playerNpcId, targetLevel))
            {
                npcAutoUpgradePreview = null;
                npcAutoUpgradePreviewError = "NPC 升级预览与当前角色不一致，请重新预览";
            }
            else
            {
                npcAutoUpgradePreview = response.data;
                npcAutoUpgradePreviewError = string.Empty;
            }
        }

        npcAutoUpgradePreviewRunning = false;
        if (equipmentPanelObject != null) RenderEquipmentScenePanel(GetEquipmentPanelRoot());
    }

    private IEnumerator AutoUpgradeCurrentServerNpc(PlayerNpcResponse npc)
    {
        if (npc == null || npcAutoUpgradePreview == null || string.IsNullOrEmpty(npcAutoUpgradePreview.planFingerprint))
        {
            equipmentStatusMessage = "NPC 一键升级预览已失效，请重新读取升级方案";
            RenderEquipmentScenePanel(GetEquipmentPanelRoot());
            yield break;
        }
        if (npcAutoUpgradePreview.payableTargetLevel <= npcAutoUpgradePreview.currentLevel)
        {
            equipmentStatusMessage = "当前资源不足或 NPC 已无法继续升级";
            RenderEquipmentScenePanel(GetEquipmentPanelRoot());
            yield break;
        }

        equipmentMutationRunning = true;
        equipmentStatusMessage = "正在执行 NPC 一键升级...";
        RenderEquipmentScenePanel(GetEquipmentPanelRoot());
        AutoUpgradeRequestPayload payload = new AutoUpgradeRequestPayload
        {
            playerNpcId = npc.playerNpcId,
            expectedCurrentLevel = Mathf.Max(1, npcAutoUpgradePreview.currentLevel),
            targetLevel = npcAutoUpgradePreview.requestedTargetLevel > npcAutoUpgradePreview.currentLevel
                ? npcAutoUpgradePreview.requestedTargetLevel
                : npcAutoUpgradePreview.payableTargetLevel,
            planFingerprint = npcAutoUpgradePreview.planFingerprint
        };
        yield return SendAutoUpgradeRequest("/npc/auto-upgrade", JsonUtility.ToJson(payload), true, npc.playerNpcId);
    }

    private void EnsureEquipmentAutoUpgradePreview(InventoryItemResponse item)
    {
        if (!equipmentServerBacked || !_equipmentDataReadSucceeded || item == null || item.playerEquipmentId <= 0L || equipmentRefreshRunning || equipmentMutationRunning)
        {
            return;
        }

        if (equipmentUpgradePreviewRequestId != item.playerEquipmentId || equipmentUpgradePreview == null
            || equipmentUpgradePreviewRunning || equipmentUpgradePreview.maxLevelReached || equipmentUpgradePreview.isBreakthrough)
        {
            return;
        }
        int targetLevel = Mathf.Min(equipmentUpgradePreview.maxLevel, 100);
        if (targetLevel <= item.level)
        {
            return;
        }

        if (equipmentAutoUpgradePreviewId == item.playerEquipmentId
            && (equipmentAutoUpgradePreviewRunning || equipmentAutoUpgradePreview != null || !string.IsNullOrEmpty(equipmentAutoUpgradePreviewError)))
        {
            return;
        }

        if (equipmentAutoUpgradePreviewId != item.playerEquipmentId)
        {
            equipmentAutoUpgradeIdempotencyKey = string.Empty;
            equipmentAutoUpgradeRequestSignature = string.Empty;
        }

        equipmentAutoUpgradePreview = null;
        equipmentAutoUpgradePreviewId = item.playerEquipmentId;
        equipmentAutoUpgradePreviewRunning = true;
        equipmentAutoUpgradePreviewError = string.Empty;
        StartCoroutine(LoadEquipmentAutoUpgradePreview(item.playerEquipmentId, targetLevel));
    }

    private IEnumerator LoadEquipmentAutoUpgradePreview(long playerEquipmentId, int targetLevel)
    {
        int previewVersion = ++_equipmentAutoPreviewVersion;
        int readVersion = _equipmentReadVersion;
        int playerId = GameSession.PlayerId;
        string sessionToken = GameSession.Token;
        int currentLevel = equipmentUpgradePreview != null ? equipmentUpgradePreview.currentLevel : 0;
        UnityWebRequest request = CreateAuthorizedGet($"/equipment/{playerEquipmentId}/auto-upgrade-preview?targetLevel={targetLevel}");
        if (request == null)
        {
            equipmentAutoUpgradePreviewRunning = false;
            equipmentAutoUpgradePreviewError = requestCreationError;
            RenderEquipmentScenePanel(GetEquipmentPanelRoot());
            yield break;
        }

        using (request)
        {
            yield return request.SendWebRequest();
            if (equipmentAutoUpgradePreviewId != playerEquipmentId || equipmentPanelObject == null
                || playerId != GameSession.PlayerId || sessionToken != GameSession.Token
                || previewVersion != _equipmentAutoPreviewVersion || readVersion != _equipmentReadVersion)
            {
                yield break;
            }
            if (HandleUnauthorizedResponse(request))
            {
                equipmentAutoUpgradePreviewRunning = false;
                yield break;
            }

            EquipmentAutoUpgradePreviewApiResponse response = ParseJson<EquipmentAutoUpgradePreviewApiResponse>(request.downloadHandler.text);
            if (request.result != UnityWebRequest.Result.Success || response == null || response.code != 200 || response.data == null)
            {
                equipmentAutoUpgradePreviewError = response == null
                    ? ApiRequestUtility.GetErrorMessage(request, "请求失败")
                    : GetApiError(response);
            }
            else if (!IsValidEquipmentAutoUpgradePreview(response.data, playerEquipmentId, currentLevel, targetLevel)
                || response.data.requestedTargetLevel != targetLevel)
            {
                equipmentAutoUpgradePreview = null;
                equipmentAutoUpgradePreviewError = "升级预览与当前装备不一致，请重新预览";
            }
            else
            {
                equipmentAutoUpgradePreview = response.data;
                equipmentAutoUpgradePreviewError = string.Empty;
            }
        }

        equipmentAutoUpgradePreviewRunning = false;
        if (equipmentPanelObject != null) RenderEquipmentScenePanel(GetEquipmentPanelRoot());
    }

    private IEnumerator AutoUpgradeServerEquipment(InventoryItemResponse item)
    {
        if (item == null || equipmentMutationRunning || equipmentRefreshRunning || HasPendingEquipmentGrowthRequest(item.playerEquipmentId)
            || !string.IsNullOrEmpty(equipmentGrowthPersistenceError)
            || (equipmentUpgradePreview != null && equipmentUpgradePreview.isBreakthrough))
        {
            yield break;
        }
        if (!HasCurrentEquipmentAutoUpgradePreview(item))
        {
            equipmentStatusMessage = "一键升级预览已失效，请重新预览";
            RetryEquipmentUpgradePreview(GetEquipmentPanelRoot());
            yield break;
        }
        if (equipmentAutoUpgradePreview.payableTargetLevel <= equipmentAutoUpgradePreview.currentLevel)
        {
            equipmentStatusMessage = "当前资源不足或装备已无法继续升级";
            RenderEquipmentScenePanel(GetEquipmentPanelRoot());
            yield break;
        }

        EquipmentAutoUpgradeRequestPayload payload = new EquipmentAutoUpgradeRequestPayload
        {
            playerEquipmentId = item.playerEquipmentId,
            expectedCurrentLevel = equipmentAutoUpgradePreview.currentLevel,
            targetLevel = equipmentAutoUpgradePreview.requestedTargetLevel,
            planFingerprint = equipmentAutoUpgradePreview.planFingerprint
        };
        yield return SendEquipmentGrowthRequest(new EquipmentGrowthRequest
        {
            playerId = GameSession.PlayerId,
            playerEquipmentId = item.playerEquipmentId,
            expectedLevel = item.level,
            targetLevel = payload.targetLevel,
            path = "/equipment/auto-upgrade",
            json = JsonUtility.ToJson(payload),
            idempotencyKey = Guid.NewGuid().ToString("D")
        });
    }

    private IEnumerator SendAutoUpgradeRequest(string path, string json, bool npc, long targetId)
    {
        if (!ApiRequestUtility.TryCreateJsonRequest(path, UnityWebRequest.kHttpVerbPOST, json, true, out UnityWebRequest request, out string error))
        {
            equipmentMutationRunning = false;
            equipmentStatusMessage = error;
            RenderEquipmentScenePanel(GetEquipmentPanelRoot());
            yield break;
        }

        string requestSignature = GameSession.PlayerId + ":" + path + ":" + targetId + ":" + json;
        if (!autoUpgradePendingKeys.TryGetValue(requestSignature, out string idempotencyKey)
            || !Guid.TryParse(idempotencyKey, out _))
        {
            idempotencyKey = Guid.NewGuid().ToString("D");
            autoUpgradePendingKeys[requestSignature] = idempotencyKey;
        }
        if (npc)
        {
            npcAutoUpgradeIdempotencyKey = idempotencyKey;
            npcAutoUpgradeRequestSignature = requestSignature;
        }
        else
        {
            equipmentAutoUpgradeIdempotencyKey = idempotencyKey;
            equipmentAutoUpgradeRequestSignature = requestSignature;
        }
        ApiRequestUtility.SetIdempotencyKey(request, idempotencyKey);
        string completionMessage = string.Empty;
        using (request)
        {
            yield return request.SendWebRequest();
            if (HandleUnauthorizedResponse(request))
            {
                equipmentMutationRunning = false;
                yield break;
            }

            AutoUpgradeApiResponse response = ParseJson<AutoUpgradeApiResponse>(request.downloadHandler.text);
            if (request.result != UnityWebRequest.Result.Success || response == null || response.code != 200 || response.data == null)
            {
                bool definitiveRejection = response != null
                    && response.code != 200
                    && request.responseCode > 0
                    && request.responseCode < 500;
                equipmentMutationRunning = false;
                equipmentStatusMessage = (npc ? "NPC" : "装备") + "一键升级失败：" + (response == null
                    ? ApiRequestUtility.GetErrorMessage(request, "请求失败")
                    : GetApiError(response));
                if (definitiveRejection)
                {
                    autoUpgradePendingKeys.Remove(requestSignature);
                    if (npc)
                    {
                        npcAutoUpgradePreview = null;
                        npcAutoUpgradePreviewId = 0L;
                        npcAutoUpgradePreviewRunning = false;
                        npcAutoUpgradePreviewError = string.Empty;
                        npcAutoUpgradeIdempotencyKey = string.Empty;
                        npcAutoUpgradeRequestSignature = string.Empty;
                    }
                    else
                    {
                        ResetEquipmentUpgradePreview();
                        _equipmentAutoPreviewVersion++;
                        equipmentAutoUpgradePreview = null;
                        equipmentAutoUpgradePreviewId = 0L;
                        equipmentAutoUpgradePreviewRunning = false;
                        equipmentAutoUpgradePreviewError = string.Empty;
                        equipmentAutoUpgradeIdempotencyKey = string.Empty;
                        equipmentAutoUpgradeRequestSignature = string.Empty;
                    }
                }
                RenderEquipmentScenePanel(GetEquipmentPanelRoot());
                yield break;
            }

            autoUpgradePendingKeys.Remove(requestSignature);
            completionMessage = (npc ? "NPC" : "装备") + $"已升级到 Lv.{response.data.reachedLevel}"
                + (response.data.targetReached ? "，已达到目标等级" : "，本次仅完成部分升级")
                + "，消耗已结算";
        }

        equipmentMutationRunning = false;
        ResetEquipmentAutoUpgradePreviews();
        equipmentRefreshRunning = true;
        yield return RefreshGeneralInventoryAfterEquipmentMutation();
        yield return GetEquipmentInventoryList();
        equipmentStatusMessage = completionMessage;
        RenderEquipmentScenePanel(GetEquipmentPanelRoot());
    }

    private IEnumerator EquipServerEquipment(long playerNpcId, long playerEquipmentId)
    {
        EquipmentRelationRequest payload = new EquipmentRelationRequest
        {
            playerNpcId = playerNpcId,
            playerEquipmentId = playerEquipmentId
        };
        yield return SendServerEquipmentRelation("/equipment/equip", payload, "正在穿戴装备...", "装备已穿戴");
    }

    private IEnumerator UnequipServerEquipment(long playerNpcId, long playerEquipmentId)
    {
        EquipmentRelationRequest payload = new EquipmentRelationRequest
        {
            playerNpcId = playerNpcId,
            playerEquipmentId = playerEquipmentId
        };
        yield return SendServerEquipmentRelation("/equipment/unequip", payload, "正在卸下装备...", "装备已卸下");
    }

    private IEnumerator SendServerEquipmentRelation(
        string path,
        EquipmentRelationRequest payload,
        string pendingMessage,
        string successMessage)
    {
        if (equipmentMutationRunning || HasPendingEquipmentGrowthRequest(payload.playerEquipmentId))
        {
            yield break;
        }

        int readVersion = _equipmentReadVersion;
        equipmentMutationRunning = true;
        equipmentStatusMessage = pendingMessage;
        RenderEquipmentScenePanel(GetEquipmentPanelRoot());
        if (!TryCreateAuthorizedPost(path, JsonUtility.ToJson(payload), out UnityWebRequest request, out string error))
        {
            equipmentMutationRunning = false;
            equipmentStatusMessage = error;
            RenderEquipmentScenePanel(GetEquipmentPanelRoot());
            yield break;
        }

        using (request)
        {
            yield return request.SendWebRequest();
            if (readVersion != _equipmentReadVersion)
            {
                equipmentMutationRunning = false;
                yield break;
            }
            if (HandleUnauthorizedResponse(request))
            {
                equipmentMutationRunning = false;
                yield break;
            }

            EquipmentLoadoutApiResponse response = ParseJson<EquipmentLoadoutApiResponse>(request.downloadHandler.text);
            if (request.result != UnityWebRequest.Result.Success || response == null || response.code != 200 || response.data == null)
            {
                equipmentMutationRunning = false;
                equipmentStatusMessage = "装备操作失败：" + (response == null
                    ? ApiRequestUtility.GetErrorMessage(request, "请求失败")
                    : GetApiError(response));
                RenderEquipmentScenePanel(GetEquipmentPanelRoot());
                yield break;
            }

            serverEquipmentLoadout = response.data;
            _equipmentLoadouts[payload.playerNpcId] = response.data;
            if (path == "/equipment/equip") PlayerOnboardingManager.NotifyActionSucceeded("OPEN_EQUIPMENT");
            else PlayerOnboardingManager.NotifyBusinessSucceeded();
        }

        equipmentRefreshRunning = true;
        yield return RefreshServerEquipmentWarehouse();
        if (readVersion != _equipmentReadVersion)
        {
            equipmentMutationRunning = false;
            yield break;
        }
        equipmentMutationRunning = false;
        if (equipmentRefreshRunning)
        {
            RebuildServerEquipmentItems();
            equipmentRefreshRunning = false;
            equipmentStatusMessage = successMessage;
        }
        RenderEquipmentScenePanel(GetEquipmentPanelRoot());
    }

    private IEnumerator UpgradeServerEquipmentRequest(long playerEquipmentId)
    {
        EquipmentUpgradePreviewData preview = equipmentUpgradePreview;
        if (equipmentMutationRunning || equipmentRefreshRunning || HasPendingEquipmentGrowthRequest(playerEquipmentId)
            || !string.IsNullOrEmpty(equipmentGrowthPersistenceError)
            || !_equipmentDataReadSucceeded || preview == null || preview.playerEquipmentId != playerEquipmentId || preview.isBreakthrough
            || preview.maxLevelReached || !HasEquipmentUpgradeFunds(preview)) yield break;
        long playerId = GameSession.PlayerId;
        string token = GameSession.Token;
        EquipmentAutoUpgradePreviewData singlePlan = null;
        UnityWebRequest request = CreateAuthorizedGet($"/equipment/{playerEquipmentId}/auto-upgrade-preview?targetLevel={preview.targetLevel}");
        if (request == null)
        {
            equipmentStatusMessage = requestCreationError;
            RenderEquipmentScenePanel(GetEquipmentPanelRoot());
            yield break;
        }
        equipmentMutationRunning = true;
        equipmentStatusMessage = "正在升级装备...";
        RenderEquipmentScenePanel(GetEquipmentPanelRoot());
        try
        {
            using (request)
            {
                yield return request.SendWebRequest();
                if (playerId != GameSession.PlayerId || token != GameSession.Token || HandleUnauthorizedResponse(request)) yield break;
                EquipmentAutoUpgradePreviewApiResponse response = ParseJson<EquipmentAutoUpgradePreviewApiResponse>(request.downloadHandler.text);
                if (request.result != UnityWebRequest.Result.Success || response == null || response.code != 200
                    || !IsValidEquipmentAutoUpgradePreview(response.data, playerEquipmentId, preview.currentLevel, preview.maxLevel)
                    || response.data.requestedTargetLevel != preview.targetLevel)
                {
                    equipmentStatusMessage = response == null || response.code == 200
                        ? "升级费用读取失败，请稍后再试"
                        : EquipmentGrowthError(response.code, GetApiError(response));
                    yield break;
                }
                if (response.data.payableTargetLevel < preview.targetLevel)
                {
                    equipmentStatusMessage = "当前资源不足，无法升级";
                    yield break;
                }
                singlePlan = response.data;
            }
        }
        finally
        {
            equipmentMutationRunning = false;
            RenderEquipmentScenePanel(GetEquipmentPanelRoot());
        }
        if (singlePlan == null) yield break;
        EquipmentAutoUpgradeRequestPayload payload = new EquipmentAutoUpgradeRequestPayload
        {
            playerEquipmentId = playerEquipmentId,
            expectedCurrentLevel = singlePlan.currentLevel,
            targetLevel = singlePlan.requestedTargetLevel,
            planFingerprint = singlePlan.planFingerprint
        };
        yield return SendEquipmentGrowthRequest(new EquipmentGrowthRequest
        {
            playerId = playerId,
            playerEquipmentId = playerEquipmentId,
            expectedLevel = singlePlan.currentLevel,
            targetLevel = singlePlan.requestedTargetLevel,
            path = "/equipment/auto-upgrade",
            json = JsonUtility.ToJson(payload),
            idempotencyKey = Guid.NewGuid().ToString("D")
        });
    }

    private void SyncEquipmentUpgradeResourceBalances(EquipmentUpgradeData result)
    {
        EquipmentUpgradeResourceCostData[] resourceCosts = result.resourceCosts
            ?? new EquipmentUpgradeResourceCostData[0];
        InventoryItemResponse[] balances = new InventoryItemResponse[resourceCosts.Length + 1];
        balances[0] = new InventoryItemResponse
        {
            itemKey = "gold",
            quantity = ClampEquipmentInventoryQuantity(result.remainingGold)
        };
        for (int i = 0; i < resourceCosts.Length; i++)
        {
            EquipmentUpgradeResourceCostData resourceCost = resourceCosts[i];
            balances[i + 1] = new InventoryItemResponse
            {
                itemKey = resourceCost != null ? resourceCost.itemKey : string.Empty,
                quantity = resourceCost == null
                    ? 0
                    : ClampEquipmentInventoryQuantity(resourceCost.remainingAmount)
            };
        }
        SyncInventoryResourceValues(balances);
    }

    private static int ClampEquipmentInventoryQuantity(long quantity)
    {
        if (quantity <= 0L) return 0;
        return quantity >= int.MaxValue ? int.MaxValue : (int)quantity;
    }

    private static string FormatEquipmentUpgradeResourceCosts(
        EquipmentUpgradeResourceCostData[] resourceCosts)
    {
        if (resourceCosts == null || resourceCosts.Length == 0)
        {
            return string.Empty;
        }

        List<string> descriptions = new List<string>();
        for (int i = 0; i < resourceCosts.Length; i++)
        {
            EquipmentUpgradeResourceCostData resourceCost = resourceCosts[i];
            if (resourceCost == null || resourceCost.amount <= 0L)
            {
                continue;
            }
            string displayName = string.IsNullOrWhiteSpace(resourceCost.itemName)
                ? resourceCost.itemKey
                : resourceCost.itemName;
            descriptions.Add($"{displayName} x{resourceCost.amount}");
        }
        return descriptions.Count == 0
            ? string.Empty
            : $"，消耗仓库资源 {string.Join("、", descriptions)}";
    }

    private IEnumerator RefreshGeneralInventoryAfterEquipmentMutation()
    {
        List<string> syncedCategories = new List<string>();
        List<string> failedCategories = new List<string>();
        yield return RefreshCardDrawInventoryState(syncedCategories, failedCategories);
        if (failedCategories.Count > 0)
        {
            SetStatus("装备已升级，背包暂时无法查看："
                + string.Join("、", failedCategories.ToArray()));
        }
    }

    private IEnumerator SetServerEquipmentLock(long playerEquipmentId, bool locked)
    {
        if (equipmentMutationRunning || HasPendingEquipmentGrowthRequest(playerEquipmentId)) yield break;
        equipmentMutationRunning = true;
        equipmentStatusMessage = locked ? "正在锁定装备..." : "正在解锁装备...";
        RenderEquipmentScenePanel(GetEquipmentPanelRoot());
        EquipmentLockRequest payload = new EquipmentLockRequest
        {
            playerEquipmentId = playerEquipmentId,
            locked = locked
        };
        if (!TryCreateAuthorizedPost("/equipment/lock", JsonUtility.ToJson(payload), out UnityWebRequest request, out string error))
        {
            equipmentMutationRunning = false;
            equipmentStatusMessage = error;
            RenderEquipmentScenePanel(GetEquipmentPanelRoot());
            yield break;
        }

        using (request)
        {
            yield return request.SendWebRequest();
            if (HandleUnauthorizedResponse(request))
            {
                equipmentMutationRunning = false;
                yield break;
            }

            BasicApiResponse response = ParseJson<BasicApiResponse>(request.downloadHandler.text);
            if (request.result != UnityWebRequest.Result.Success || response == null || response.code != 200)
            {
                equipmentMutationRunning = false;
                equipmentStatusMessage = "装备锁定状态修改失败：" + (response == null
                    ? ApiRequestUtility.GetErrorMessage(request, "请求失败")
                    : GetApiError(response));
                RenderEquipmentScenePanel(GetEquipmentPanelRoot());
                yield break;
            }
        }

        equipmentMutationRunning = false;
        equipmentRefreshRunning = true;
        yield return GetEquipmentInventoryList();
        equipmentStatusMessage = locked ? "装备已锁定" : "装备已解锁";
        RenderEquipmentScenePanel(GetEquipmentPanelRoot());
    }

    private IEnumerator UpgradeServerNpcRequest(long playerNpcId)
    {
        equipmentMutationRunning = true;
        equipmentStatusMessage = "正在升级 NPC...";
        RenderEquipmentScenePanel(GetEquipmentPanelRoot());
        PlayerNpcInstanceRequest payload = new PlayerNpcInstanceRequest { playerNpcId = playerNpcId };
        if (!TryCreateAuthorizedPost("/npc/upgrade", JsonUtility.ToJson(payload), out UnityWebRequest request, out string error))
        {
            equipmentMutationRunning = false;
            equipmentStatusMessage = error;
            RenderEquipmentScenePanel(GetEquipmentPanelRoot());
            yield break;
        }

        NpcUpgradeData result = null;
        using (request)
        {
            yield return request.SendWebRequest();
            if (HandleUnauthorizedResponse(request))
            {
                equipmentMutationRunning = false;
                yield break;
            }

            NpcUpgradeApiResponse response = ParseJson<NpcUpgradeApiResponse>(request.downloadHandler.text);
            if (request.result != UnityWebRequest.Result.Success || response == null || response.code != 200 || response.data == null)
            {
                equipmentMutationRunning = false;
                equipmentStatusMessage = "NPC 升级失败：" + (response == null
                    ? ApiRequestUtility.GetErrorMessage(request, "请求失败")
                    : GetApiError(response));
                RenderEquipmentScenePanel(GetEquipmentPanelRoot());
                yield break;
            }
            result = response.data;
        }

        PlayerPrefs.SetInt("Gold", ClampEquipmentInventoryQuantity(result.remainingGold));
        PlayerPrefs.Save();
        RefreshHomeResourceMetrics();
        equipmentMutationRunning = false;
        ResetEquipmentAutoUpgradePreviews();
        equipmentRefreshRunning = true;
        yield return RefreshGeneralInventoryAfterEquipmentMutation();
        yield return GetEquipmentInventoryList();
        equipmentStatusMessage = $"{result.name} 已升级到 Lv.{result.level}，消耗金币 {result.goldCost}";
        RenderEquipmentScenePanel(GetEquipmentPanelRoot());
    }

    private string BuildEquipmentFallbackText(InventoryItemResponse[] items)
    {
        List<InventoryItemResponse> equipment = new List<InventoryItemResponse>();
        if (items != null)
        {
            for (int i = 0; i < items.Length; i++)
            {
                if (items[i] != null && (IsEquipmentItem(items[i]) || IsPetItem(items[i])))
                {
                    equipment.Add(items[i]);
                }
            }
        }

        if (equipment.Count == 0)
        {
            return "暂无装备物品。";
        }

        string text = "装备列表\n\n";
        for (int i = 0; i < equipment.Count; i++)
        {
            text += $"{i + 1}. {equipment[i].name}  x{equipment[i].quantity}\n";
        }
        return text;
    }

    private void HideEquipmentPanel()
    {
        CloseEquipmentBreakthroughPanel();
        if (!equipmentMutationRunning) _equipmentReadVersion++;
        HomePageScenePanel panel = GetRegisteredScenePanel(HomePageScenePanelType.Equipment);
        if (panel != null)
        {
            panel.SetVisible(false);
        }

        equipmentPanelObject = null;
        if (!equipmentMutationRunning) equipmentRefreshRunning = false;
    }

#pragma warning disable 0649
    [Serializable]
    private class PlayerNpcListApiResponse : BasicApiResponse
    {
        public PlayerNpcResponse[] data;
    }

    [Serializable]
    private class PlayerNpcResponse
    {
        public long playerNpcId;
        public int npcId;
        public string npcCode;
        public string name;
        public string icon;
        public string modelKey;
        public string description;
        public string combatAttribute;
        public string quality;
        public int level;
        public int maxLevel;
        public string state;
        public long settledPlayerBuildingId;
        public float produceBonusRate;
    }

    [Serializable]
    private class EquipmentWarehouseApiResponse : BasicApiResponse
    {
        public InventoryItemResponse[] data;
    }

    [Serializable]
    private class EquipmentLoadoutApiResponse : BasicApiResponse
    {
        public EquipmentLoadoutData data;
    }

    [Serializable]
    private class EquipmentLoadoutData
    {
        public long playerNpcId;
        public int npcId;
        public int npcLevel;
        public int baseHealth;
        public int baseAttack;
        public int baseDefense;
        public int baseSpeed;
        public int equipmentHealthBonus;
        public int equipmentAttackBonus;
        public int equipmentDefenseBonus;
        public int equipmentSpeedBonus;
        public int totalHealth;
        public int totalAttack;
        public int totalDefense;
        public int totalSpeed;
        public EquipmentLoadoutItem[] equipment;
    }

    [Serializable]
    private class EquipmentLoadoutItem
    {
        public long relationId;
        public long playerEquipmentId;
        public int equipmentId;
        public string equipmentKey;
        public string name;
        public string equipmentType;
        public string quality;
        public string icon;
        public string modelKey;
        public int level;
        public bool locked;
        public int healthBonus;
        public int attackBonus;
        public int defenseBonus;
        public int speedBonus;
    }

    [Serializable]
    private class EquipmentRelationRequest
    {
        public long playerNpcId;
        public long playerEquipmentId;
    }

    [Serializable]
    private class EquipmentInstanceRequest
    {
        public long playerEquipmentId;
    }

    [Serializable]
    private class EquipmentLockRequest
    {
        public long playerEquipmentId;
        public bool locked;
    }

    [Serializable]
    private class PlayerNpcInstanceRequest
    {
        public long playerNpcId;
    }

    [Serializable]
    private class EquipmentUpgradeApiResponse : BasicApiResponse
    {
        public EquipmentUpgradeData data;
    }

    [Serializable]
    private class EquipmentUpgradePreviewApiResponse : BasicApiResponse
    {
        public EquipmentUpgradePreviewData data;
    }

    [Serializable]
    private class EquipmentUpgradePreviewData
    {
        public long playerEquipmentId;
        public int equipmentId;
        public string equipmentKey;
        public string name;
        public int currentLevel;
        public int targetLevel;
        public int maxLevel;
        public bool maxLevelReached;
        public long goldCost;
        public long availableGold;
        public int sameEquipmentCount;
        public bool isBreakthrough;
        public int requiredMaterialCount;
        public int materialCandidateCount;
        public int missingMaterialCount;
        public long missingGold;
        public EquipmentBreakthroughMaterial[] materialCandidates;
        public long[] safeRecommendedMaterialIds;
        public long[] completeRecommendedMaterialIds;
        public bool recommendationContainsHighLevel;
        public string materialPolicy;
        public string refundPolicy;
        public string planFingerprint;
        public EquipmentUpgradeResourceCostPreviewData[] resourceCosts;
    }

    [Serializable]
    private class EquipmentUpgradeResourceCostPreviewData
    {
        public string itemKey;
        public string itemName;
        public long amount;
        public long availableAmount;
    }

    [Serializable]
    private class EquipmentUpgradeData
    {
        public long upgradeRecordId;
        public long playerEquipmentId;
        public int equipmentId;
        public string equipmentKey;
        public string name;
        public int fromLevel;
        public int level;
        public string status;
        public long goldCost;
        public int sameEquipmentCount;
        public long[] consumedPlayerEquipmentIds;
        public long remainingGold;
        public EquipmentUpgradeResourceCostData[] resourceCosts;
        public int healthBonus;
        public int attackBonus;
        public int defenseBonus;
        public int speedBonus;
    }

    [Serializable]
    private class EquipmentUpgradeResourceCostData
    {
        public string itemKey;
        public string itemName;
        public long amount;
        public long remainingAmount;
    }

    [Serializable]
    private class NpcUpgradeApiResponse : BasicApiResponse
    {
        public NpcUpgradeData data;
    }

    [Serializable]
    private class NpcUpgradeData
    {
        public long upgradeRecordId;
        public long playerNpcId;
        public long npcId;
        public string npcCode;
        public string name;
        public string quality;
        public string combatAttribute;
        public int fromLevel;
        public int level;
        public long goldCost;
        public long fragmentCost;
        public string fragmentItemKey;
        public long remainingGold;
        public long remainingFragments;
        public long health;
        public long attack;
        public long defense;
        public long speed;
        public double produceBonusRate;
    }

    [Serializable]
    private class EquipmentAutoUpgradeRequestPayload
    {
        public long playerEquipmentId;
        public int expectedCurrentLevel;
        public int targetLevel;
        public string planFingerprint;
    }

    [Serializable]
    private class AutoUpgradeRequestPayload
    {
        public long playerNpcId;
        public long playerEquipmentId;
        public int expectedCurrentLevel;
        public int targetLevel;
        public string planFingerprint;
    }

    [Serializable]
    private class NpcAutoUpgradePreviewApiResponse : BasicApiResponse
    {
        public NpcAutoUpgradePreviewData data;
    }

    [Serializable]
    private class NpcAutoUpgradePreviewData
    {
        public long playerNpcId;
        public int contractVersion;
        public int currentLevel;
        public int requestedTargetLevel;
        public int payableTargetLevel;
        public int upgradeLevelCount;
        public bool targetReached;
        public string outcome;
        public string stopReason;
        public int blockedLevel;
        public EquipmentAutoUpgradeBlockedRequirementData[] blockedRequirements;
        public string planFingerprint;
        public EquipmentAutoUpgradeStepData[] upgradeSteps;
    }

    [Serializable]
    private class EquipmentAutoUpgradePreviewApiResponse : BasicApiResponse
    {
        public EquipmentAutoUpgradePreviewData data;
    }

    [Serializable]
    private class EquipmentAutoUpgradePreviewData
    {
        public long playerEquipmentId;
        public int contractVersion;
        public int currentLevel;
        public int requestedTargetLevel;
        public int payableTargetLevel;
        public int upgradeLevelCount;
        public bool targetReached;
        public string outcome;
        public string stopReason;
        public int blockedLevel;
        public int maxLevel;
        public bool resourceSufficient;
        public EquipmentAutoUpgradeBlockedRequirementData[] blockedRequirements;
        public string planFingerprint;
        public EquipmentAutoUpgradeStepData[] upgradeSteps;
    }

    [Serializable]
    private class EquipmentAutoUpgradeBlockedRequirementData
    {
        public string requirementType;
        public string itemKey;
        public long itemId;
        public long requiredAmount;
        public long availableAmount;
        public string message;
    }

    [Serializable]
    private class EquipmentAutoUpgradeStepData
    {
        public int fromLevel;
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
        public long deltaHealth;
        public long deltaAttack;
        public long deltaDefense;
        public long deltaSpeed;
        public long goldCost;
        public long beforeHealthBonus;
        public long afterHealthBonus;
        public long healthBonusDelta;
        public long beforeAttackBonus;
        public long afterAttackBonus;
        public long attackBonusDelta;
        public long beforeDefenseBonus;
        public long afterDefenseBonus;
        public long defenseBonusDelta;
        public long beforeSpeedBonus;
        public long afterSpeedBonus;
        public long speedBonusDelta;
        public long goldItemId;
        public string goldItemKey;
        public bool payable;
        public long[] consumedPlayerEquipmentIds;
        public EquipmentAutoUpgradeResourceCostData[] resourceCosts;
        public EquipmentAutoUpgradeBlockedRequirementData[] requirements;
    }

    [Serializable]
    private class EquipmentAutoUpgradeResourceCostData
    {
        public long itemId;
        public string itemKey;
        public string itemName;
        public long amount;
        public long availableAmount;
        public long remainingAmount;
    }

    [Serializable]
    private class AutoUpgradeApiResponse : BasicApiResponse
    {
        public AutoUpgradeData data;
    }

    [Serializable]
    private class AutoUpgradeData
    {
        public int contractVersion;
        public string requestNo;
        public long playerNpcId;
        public long playerEquipmentId;
        public int fromLevel;
        public int requestedTargetLevel;
        public int reachedLevel;
        public int upgradedLevelCount;
        public int level;
        public bool targetReached;
        public string outcome;
        public long totalGoldCost;
        public long remainingGold;
        public EquipmentAutoUpgradeResourceCostData[] totalResourceCosts;
        public string planFingerprint;
        public string businessTime;
        public EquipmentAutoUpgradeStepData[] upgradeSteps;
    }
#pragma warning restore 0649

    private struct EquipmentStats
    {
        public int Attack;
        public int Defense;
        public int Health;
        public int Speed;
    }
}
