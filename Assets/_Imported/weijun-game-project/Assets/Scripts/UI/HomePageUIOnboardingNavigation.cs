using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public partial class HomePageUI
{
    private string onboardingNavigationSignature;
    private bool onboardingRoleGrowthOpened;
    private bool onboardingSignPlanSelected;
    private bool onboardingTaskCategorySelected;
    private bool onboardingWaitingForReward;
    private RectTransform starterSelectionPanel;

    public RectTransform ResolveOnboardingRewardConfirmation()
    {
        return FindActiveOnboardingChild(GetRegisteredScenePanel(HomePageScenePanelType.Lottery), "LotteryRewardConfirmButton");
    }

    public bool IsOnboardingSummonPresentationActive => summonReveal != null && summonReveal.isActiveAndEnabled;

    /// <summary>引导面板上「下一下点哪里」的提示，随 ResolveOnboardingNavigationTarget 一起更新。</summary>
    public string OnboardingHint { get; private set; }

    private static readonly HomePageScenePanelType[] OnboardingClosablePanels =
    {
        HomePageScenePanelType.Role, HomePageScenePanelType.Lottery, HomePageScenePanelType.Equipment,
        HomePageScenePanelType.Task, HomePageScenePanelType.DailySign, HomePageScenePanelType.NewbieSign,
        HomePageScenePanelType.Shop, HomePageScenePanelType.Mail, HomePageScenePanelType.Friends,
        HomePageScenePanelType.Inventory, HomePageScenePanelType.Settings, HomePageScenePanelType.AccountProfile,
        HomePageScenePanelType.Recharge, HomePageScenePanelType.Announcement, HomePageScenePanelType.Content,
    };

    private static string OnboardingCloseButtonName(HomePageScenePanelType type)
    {
        switch (type)
        {
            case HomePageScenePanelType.Role: return "RoleCloseButton";
            case HomePageScenePanelType.Lottery: return "LotteryCloseButton";
            case HomePageScenePanelType.Equipment: return "EquipmentCloseButton";
            case HomePageScenePanelType.Task: return "TaskCloseButton";
            case HomePageScenePanelType.DailySign: return "DailySignCloseButton";
            case HomePageScenePanelType.NewbieSign: return "NewbieSignCloseButton";
            case HomePageScenePanelType.Shop: return "ShopCloseButton";
            case HomePageScenePanelType.Mail: return "SystemMailCloseButton";
            case HomePageScenePanelType.Friends: return "FriendsCloseButton";
            case HomePageScenePanelType.Inventory: return "InventoryCloseButton";
            case HomePageScenePanelType.Settings: return "SettingsCloseButton";
            case HomePageScenePanelType.AccountProfile: return "ProfileCloseButton";
            case HomePageScenePanelType.Recharge: return "RechargeCloseButton";
            case HomePageScenePanelType.Announcement: return "CloseButton";
            case HomePageScenePanelType.Content: return "ContentCloseButton";
            default: return null;
        }
    }

    private Button OnboardingEntryButton(string actionKey, out string label)
    {
        HomePageBookView view = boundBookView;
        label = null;
        if (view == null) return null;
        switch (actionKey)
        {
            case "OPEN_CARD_DRAW": label = "抽奖"; return view.LotteryButton;
            case "OPEN_NPC_UPGRADE": label = "角色"; return view.RoleButton;
            case "OPEN_EQUIPMENT": label = "装备"; return view.EquipmentButton;
            case "OPEN_TASKS": label = "任务"; return view.TaskButton;
            case "OPEN_SIGN_IN": label = "签到"; return view.DailySignButton;
            case "OPEN_SHOP": label = "商店"; return view.ShopButton;
            case "OPEN_MAIL": label = "邮件"; return view.MailButton;
            case "OPEN_FRIENDS": label = "好友"; return view.FriendsButton;
            default: return null;
        }
    }

    private static RectTransform ActiveRect(Component component)
    {
        return component != null && component.gameObject.activeInHierarchy ? component.transform as RectTransform : null;
    }

    /// <summary>召唤动画或召唤结果正在显示：引导不打断，返回 true。</summary>
    private bool OnboardingSummonBusy(out RectTransform rewardTarget)
    {
        rewardTarget = null;
        if (summonReveal != null && summonReveal.isActiveAndEnabled)
        {
            OnboardingHint = "正在召唤，请等待召唤结果";
            return true;
        }
        HomePageScenePanel lottery = GetRegisteredScenePanel(HomePageScenePanelType.Lottery);
        RectTransform reward = FindActiveOnboardingChild(lottery, "LotteryRewardConfirmPanel");
        if (reward == null) return false;
        Button confirm = lottery != null ? lottery.FindButton("LotteryRewardConfirmButton") : null;
        rewardTarget = ActiveRect(confirm) ?? reward;
        OnboardingHint = "查看召唤结果，点击确认收下";
        return true;
    }

    /// <summary>
    /// 挡在前面、与这一步无关的窗口：返回它的关闭按钮（角色培养小窗优先），玩家先关掉它。
    /// keep 为这一步本身要用的面板，不会被要求关闭。
    /// </summary>
    public RectTransform ResolveOnboardingBlockingClose(HomePageScenePanelType? keep, bool keepGrowth, out string hint)
    {
        hint = null;
        HomePageScenePanel role = GetRegisteredScenePanel(HomePageScenePanelType.Role);
        if (!keepGrowth && role != null && role.gameObject.activeInHierarchy)
        {
            RectTransform growth = FindActiveOnboardingChild(role, "RoleGrowthOverlay");
            Button growthClose = growth != null ? role.FindButton("RoleGrowthCloseButton") : null;
            if (ActiveRect(growthClose) != null)
            {
                hint = "先点「×」关闭培养窗口";
                return ActiveRect(growthClose);
            }
        }
        foreach (HomePageScenePanelType type in OnboardingClosablePanels)
        {
            if (keep.HasValue && keep.Value == type) continue;
            HomePageScenePanel panel = GetRegisteredScenePanel(type);
            if (panel == null || !panel.gameObject.activeInHierarchy) continue;
            Button close = panel.FindButton(OnboardingCloseButtonName(type));
            if (ActiveRect(close) == null || !close.interactable) continue;
            hint = "先点「×」关闭当前窗口，回到主页";
            return ActiveRect(close);
        }
        return null;
    }

    /// <summary>主页 → 经营 / 冒险：先关掉挡住的窗口，再高亮对应入口。</summary>
    public RectTransform ResolveOnboardingSceneEntry(bool adventure, out string hint)
    {
        hint = null;
        if (!HasAuthSession() || !isActiveAndEnabled) return null;
        if (OnboardingSummonBusy(out RectTransform reward)) { hint = OnboardingHint; return reward; }
        RectTransform close = ResolveOnboardingBlockingClose(null, false, out hint);
        if (close != null) return close;
        HomePageBookView view = boundBookView;
        Button entry = view == null ? null : adventure ? view.BattleButton : view.EnterMapButton;
        hint = adventure ? "点击「闯关冒险」进入冒险" : "点击「小镇经营」进入经营地图";
        return ActiveRect(entry);
    }

    /// <summary>
    /// 按玩家当前实际所在的界面，返回下一下要点的控件，并在 OnboardingHint 里给出提示：
    /// 召唤中先等 → 无关窗口先关 → 主页入口 → 面板里的具体按钮。不替玩家打开任何面板（activate 参数已不再使用）。
    /// </summary>
    public RectTransform ResolveOnboardingNavigationTarget(string stepJson, bool activate)
    {
        OnboardingHint = null;
        if (!HasAuthSession() || !isActiveAndEnabled) return null;
        OnboardingNavigationStep step = ParseJson<OnboardingNavigationStep>(stepJson);
        if (step != null && step.actionKey != "OPEN_GENDER_SELECTION") HideStarterSelection();
        if (step == null || !TryGetOnboardingPanel(step.actionKey, out HomePageScenePanelType panelType))
            return step != null && step.actionKey == "OPEN_GENDER_SELECTION" ? ResolveStarterSelectionTarget(false) : null;
        string signature = GameSession.PlayerId + ":" + step.stepCode + ":" + step.actionKey;
        if (onboardingNavigationSignature != signature)
        {
            onboardingNavigationSignature = signature;
            onboardingRoleGrowthOpened = false;
            onboardingSignPlanSelected = false;
            onboardingTaskCategorySelected = false;
        }

        if (OnboardingSummonBusy(out RectTransform rewardTarget)) return rewardTarget;

        bool upgradeStep = step.actionKey == "OPEN_NPC_UPGRADE";
        RectTransform blocking = ResolveOnboardingBlockingClose(panelType, upgradeStep, out string closeHint);
        if (blocking != null)
        {
            OnboardingHint = closeHint;
            return blocking;
        }

        HomePageScenePanel panel = GetRegisteredScenePanel(panelType);
        if (step.actionKey == "OPEN_SIGN_IN" && signPanelObject != null && signPanelObject.activeInHierarchy)
            panel = signPanelObject.GetComponent<HomePageScenePanel>();
        if (panel == null || !panel.gameObject.activeInHierarchy)
        {
            Button entry = OnboardingEntryButton(step.actionKey, out string label);
            OnboardingHint = "点击主页上的「" + label + "」";
            Transform icon = entry != null ? entry.transform.Find("IconPatch") : null;
            return ActiveRect(icon) ?? ActiveRect(entry);
        }

        RectTransform target = panel.PanelRoot;
        switch (step.actionKey)
        {
            case "OPEN_CARD_DRAW":
                RectTransform poolDialog = FindActiveOnboardingChild(panel, "LotteryPoolPanel");
                string drawButton = !string.IsNullOrEmpty(pendingCardDrawKey) && pendingCardDrawOption != "SINGLE"
                    ? "LotteryTenButton" : "LotterySingleButton";
                target = poolDialog != null ? FindActiveOnboardingChild(panel, "LotteryPoolCloseButton")
                    : FindActiveOnboardingChild(panel, drawButton);
                OnboardingHint = poolDialog != null ? "查看奖池后点击「×」返回，再召唤伙伴"
                    : !string.IsNullOrEmpty(pendingCardDrawKey) ? serverLotteryStatus : "点击「召唤1次」";
                break;
            case "OPEN_NPC_UPGRADE":
                if (step.uiTargetKey == "NPC_SYNTHESIS" || step.uiTargetKey == "NPC_BREAKTHROUGH")
                {
                    target = ResolveRoleGuideControl(panel.PanelRoot, step.uiTargetKey, step.businessContext?.npcTarget);
                    OnboardingHint = step.uiTargetKey == "NPC_SYNTHESIS" ? "选择目标伙伴，查看专属碎片后确认合成"
                        : "选择目标伙伴，查看金币和碎片需求后确认突破";
                    break;
                }
                RectTransform growthOverlay = FindActiveOnboardingChild(panel, "RoleGrowthOverlay");
                if (growthOverlay == null)
                {
                    // 先在角色详情里点「升级」打开培养窗口
                    Button open = panel.FindButton("RoleOpenGrowthButton");
                    target = ActiveRect(open);
                    OnboardingHint = "选择要培养的伙伴，点击「升级」";
                }
                else
                {
                    Button upgrade = panel.FindButton("RoleDetailUpgradeButton");
                    target = upgrade != null && upgrade.interactable ? ActiveRect(upgrade) : null;
                    OnboardingHint = target != null ? "查看所需资源后，点击「升级」提升伙伴等级"
                        : "当前伙伴暂时无法升级，请查看资源需求，或关闭培养窗口选择其他已拥有伙伴";
                }
                break;
            case "OPEN_TASKS":
                if (!serverTaskListRunning && !onboardingTaskCategorySelected)
                {
                    onboardingTaskCategorySelected = true;
                    foreach (ServerTaskResponse task in currentServerTasks)
                    {
                        if (task == null || !task.canClaim) continue;
                        string category = GetServerTaskDisplayCategory(task);
                        if (category != activeTaskCategory) ShowTaskPanel(category, "领取已完成的任务奖励");
                        break;
                    }
                }
                target = FindAvailableOnboardingButton(panel, "TaskActionButton");
                OnboardingHint = target != null ? "点击「领取」，收下已完成任务的奖励" : "当前没有可领取的任务，完成任务条件后再领取奖励";
                break;
            case "OPEN_SIGN_IN":
                if (serverSignOverviewReady && serverSignInOverview != null && !onboardingSignPlanSelected)
                {
                    onboardingSignPlanSelected = true;
                    SignInPlanResponse plan = SelectOnboardingSignPlan(serverSignInOverview.plans);
                    if (plan != null)
                    {
                        serverSignPlanCode = plan.planCode;
                        ShowCurrentServerSignPanel();
                        if (signPanelObject != null) panel = signPanelObject.GetComponent<HomePageScenePanel>();
                        target = panel != null ? panel.PanelRoot : null;
                    }
                }
                target = FindAvailableOnboardingButton(panel, "SignMakeupConfirmButton", "DailySignCard", "NewbieSignCard", "ActivityRewardCard");
                OnboardingHint = target != null ? "点击高亮的签到奖励并确认领取" : "正在读取签到奖励；若今日已领取，可先浏览其他页面";
                break;
            case "OPEN_EQUIPMENT":
                target = ResolveEquipmentGuideControl(panel.PanelRoot, step.uiTargetKey,
                    ResolveGuideEquipmentContext(step));
                break;
        }
        if (target != null && target.gameObject.activeInHierarchy)
            RegisterOnboardingTarget(step.uiTargetKey, target);
        return target;
    }

    public bool IsOnboardingNavigationReady(string stepJson)
    {
        OnboardingNavigationStep step = ParseJson<OnboardingNavigationStep>(stepJson);
        if (step == null || !HasAuthSession()) return false;
        if (step.actionKey == "OPEN_GENDER_SELECTION") return false;
        if (!TryGetOnboardingPanel(step.actionKey, out HomePageScenePanelType panelType)) return false;
        HomePageScenePanel panel = GetRegisteredScenePanel(panelType);
        if (step.actionKey == "OPEN_SIGN_IN" && signPanelObject != null)
            panel = signPanelObject.GetComponent<HomePageScenePanel>();
        if (panel == null || !panel.gameObject.activeInHierarchy) return false;
        switch (step.actionKey)
        {
            case "OPEN_CARD_DRAW": return serverCardDrawPool != null && !serverCardDrawPoolRunning && FindCardDrawOption("SINGLE") != null;
            case "OPEN_NPC_UPGRADE": return !rolePanelLoading && rolePlayerEntries.Length > 0;
            case "OPEN_EQUIPMENT": return !equipmentRefreshRunning;
            case "OPEN_TASKS": return !serverTaskListRunning;
            case "OPEN_SIGN_IN": return serverSignOverviewReady;
            case "OPEN_SHOP": return coinShopCatalog != null && !coinShopCatalogLoading;
            case "OPEN_FRIENDS": return !v37Loading && !v37LastLoadFailed;
            case "OPEN_MAIL": return currentServerMails != null && !mailMutationRunning;
            default: return false;
        }
    }

    private static bool TryGetOnboardingPanel(string actionKey, out HomePageScenePanelType panelType)
    {
        switch (actionKey)
        {
            case "OPEN_CARD_DRAW": panelType = HomePageScenePanelType.Lottery; return true;
            case "OPEN_NPC_UPGRADE": panelType = HomePageScenePanelType.Role; return true;
            case "OPEN_EQUIPMENT": panelType = HomePageScenePanelType.Equipment; return true;
            case "OPEN_TASKS": panelType = HomePageScenePanelType.Task; return true;
            case "OPEN_SIGN_IN": panelType = HomePageScenePanelType.DailySign; return true;
            case "OPEN_SHOP": panelType = HomePageScenePanelType.Shop; return true;
            case "OPEN_MAIL": panelType = HomePageScenePanelType.Mail; return true;
            case "OPEN_FRIENDS": panelType = HomePageScenePanelType.Friends; return true;
            default: panelType = HomePageScenePanelType.Content; return false;
        }
    }

    private static SignInPlanResponse SelectOnboardingSignPlan(SignInPlanResponse[] plans)
    {
        SignInPlanResponse fallback = null;
        foreach (SignInPlanResponse plan in plans ?? new SignInPlanResponse[0])
        {
            if (plan == null || !IsSignInPlanVersionSupported(plan) || plan.days == null || plan.days.Length == 0) continue;
            if (fallback == null) fallback = plan;
            if (plan.canClaim || Array.Exists(plan.days, day => day != null && day.canClaim)) return plan;
        }
        return fallback;
    }

    private static RectTransform FindActiveOnboardingChild(HomePageScenePanel panel, string objectName)
    {
        Transform target = panel != null && panel.gameObject.activeInHierarchy ? panel.FindTransform(objectName) : null;
        return target != null && target.gameObject.activeInHierarchy ? target as RectTransform : null;
    }

    private static RectTransform FindAvailableOnboardingButton(HomePageScenePanel panel, params string[] prefixes)
    {
        if (panel == null) return null;
        foreach (string prefix in prefixes)
            foreach (Button button in panel.GetComponentsInChildren<Button>())
                if (button.interactable && button.gameObject.activeInHierarchy && button.name.StartsWith(prefix, StringComparison.Ordinal))
                    return button.transform as RectTransform;
        return null;
    }

    [Serializable]
    private sealed class OnboardingNavigationStep
    {
        public string stepCode;
        public string actionKey;
        public string uiTargetKey;
        public OnboardingNavigationContext businessContext;
    }

    [Serializable]
    private sealed class OnboardingNavigationContext
    {
        public OnboardingEquipmentTarget equipmentTarget;
        public OnboardingEquipmentTarget equipmentGrowthTarget;
        public OnboardingNpcTarget npcTarget;
    }
}
