using System;
using UnityEngine;
using UnityEngine.UI;

public partial class HomePageUI
{
    public RectTransform ResolveOnboardingPageTarget(string scene, string key, string stepJson)
    {
        if (!HasAuthSession() || RequiresStarterSelection || IsOnboardingSummonPresentationActive) return null;
        Transform root = OnboardingPageRoot(key == "SCENE_CHEST" ? "TASK" : scene);
        if (root == null) return null;
        if (string.IsNullOrEmpty(key)) return root as RectTransform;
        var step = ParseJson<OnboardingNavigationStep>(stepJson);
        if (scene == "NPC") return ResolveRoleGuideControl(root, key, step?.businessContext?.npcTarget);
        if (scene == "EQUIPMENT") return ResolveEquipmentGuideControl(root, key,
            ResolveGuideEquipmentContext(step));
        switch (key)
        {
            case "INVENTORY_ENTRY":
                return !resourceSaleSubmitting ? root as RectTransform : null;
            case "RESOURCE_SALE":
                if (resourceSaleOptionsLoading || resourceSaleSubmitting) return null;
                if (resourceSaleDialogVisible && resourceSaleDialogView != null && activeResourceSaleOption != null
                    && GetResourceSaleMaximumLots(activeResourceSaleOption) >= GetResourceSaleMinimumLots(activeResourceSaleOption))
                    return GuideControl(resourceSaleDialogView.transform, "SubmitButton");
                return FindObjectOfType<InventoryPanelView>()?.OnboardingSaleTarget;
            case "SCENE_CHEST":
                return ResolveTaskPageGuide(root, task => task.objectiveType == "SCENE_SLOT_UNLOCK_COUNT" || task.objectiveType == "SCENE_FULLY_BUILT");
            case "NOTICE_ENTRY":
                return !notificationListRunning ? root as RectTransform : null;
            case "ACTIVITY_ENTRY":
                return serverSignOverviewReady && !serverSignOverviewRunning ? root as RectTransform : null;
            case "ACTIVITY_REWARD":
                if (scene == "TASK") return ResolveTaskPageGuide(root, task => task.activityBonus?.status == "ELIGIBLE" && task.activityBonus.canClaim);
                if (scene == "SIGN_IN" && serverSignOverviewReady && serverSignPlanCode != "MONTHLY"
                    && !serverSignMutationRunning) return GuideControlPrefix(root, "NewbieSignCard", "ActivityRewardCard");
                return null;
            case "SIGN_IN_MAKEUP":
                return !serverSignMutationRunning && signMakeupConfirmObject != null && signMakeupConfirmObject.activeInHierarchy
                    ? GuideControl(signMakeupConfirmObject.transform, "SignMakeupConfirmButton") : null;
            case "MAIL_BATCH":
                return !mailShowingNotifications && !mailMutationRunning ? GuideControl(root, "ClaimAllButton") : null;
            case "COIN_SHOP_PURCHASE":
                return activeShopCategory == GoldShopCategory && shopDetailVisible && !coinShopPurchaseRunning
                    && !coinShopCatalogLoading ? GuideControl(root, "ShopBuyGoldButton") : null;
            case "DIAMOND_SHOP":
            case "ACTIVITY_EXCHANGE":
                CoinShopProductResponse product = FindCoinShopProduct(selectedCoinShopProductId);
                bool activity = !string.IsNullOrEmpty(product?.activityCode);
                return activeShopCategory == DiamondShopCategory && shopDetailVisible && !coinShopPurchaseRunning && !coinShopCatalogLoading
                    && product != null && product.maxPurchasableLots >= Math.Max(1L, product.minLotsPerOrder)
                    && (key == "ACTIVITY_EXCHANGE" ? activity && product.activityOpen : !activity)
                    ? GuideControl(root, "ShopBuyGoldButton") : null;
            case "FRIEND_REQUEST_SEND":
                return friendSearchDialogOpen && !friendSearchLoading && !v37MutationRunning && v37FriendSearchResult != null
                    ? GuideControl(root, "FriendSearchActionButton") : null;
            case "FRIEND_REQUEST_INBOX":
                return serverFriendPanelMode == ServerFriendPanelMode.IncomingRequests && !v37Loading && v37IncomingRequests.Count > 0
                    ? GuideControl(root, "RequestPrimaryButton") : null;
            case "FRIEND_GIFT":
                return !v37Loading && !v37MutationRunning && v37Friends.Count > 0
                    ? GuideControl(root, "FriendsGiftButton") : null;
            case "ACTIVITY_TICKET_DRAW":
                return !serverCardDrawRunning && !serverCardDrawPoolRunning && serverCardDrawPool != null
                    && viewingLimitedSummon && !cardDrawRoutePoolMismatch
                    ? GuideControl(root, "LotterySingleButton", "LotteryTenButton") : null;
            default: return null;
        }
    }

    private Transform OnboardingPageRoot(string scene)
    {
        GameObject page;
        switch (scene)
        {
            case "NPC": page = rolePanelObject; break;
            case "EQUIPMENT": page = equipmentPanelObject; break;
            case "INVENTORY": page = inventoryPanelObject; break;
            case "SHOP": page = shopPanelObject; break;
            case "SIGN_IN": page = signPanelObject; break;
            default:
                HomePageScenePanelType type;
                switch (scene)
                {
                    case "TASK": type = HomePageScenePanelType.Task; break;
                    case "MAIL": type = HomePageScenePanelType.Mail; break;
                    case "SOCIAL": type = HomePageScenePanelType.Friends; break;
                    case "CARD_DRAW": type = HomePageScenePanelType.Lottery; break;
                    case "NOTICE": type = HomePageScenePanelType.Announcement; break;
                    default: return null;
                }
                HomePageScenePanel panel = GetRegisteredScenePanel(type);
                return panel != null && panel.gameObject.activeInHierarchy ? panel.PanelRoot : null;
        }
        return page != null && page.activeInHierarchy ? page.transform : null;
    }

    private RectTransform ResolveTaskPageGuide(Transform root, Predicate<ServerTaskResponse> matches)
    {
        if (serverTaskListRunning || currentServerTasks == null) return null;
        TaskDisplayItem[] items = BuildServerTaskItems(activeTaskCategory);
        for (int index = 0; index < items.Length && index < _taskRows.Count; index++)
            foreach (ServerTaskResponse task in currentServerTasks)
            {
                if (task == null || !task.canClaim || !matches(task)) continue;
                string identity = string.IsNullOrEmpty(task.taskCode) ? task.id.ToString() : task.taskCode;
                if (items[index].id == identity) return GuideControl(_taskRows[index], "TaskActionButton");
            }
        return null;
    }

    private static RectTransform GuideControl(Transform root, params string[] names)
    {
        if (root == null || !root.gameObject.activeInHierarchy) return null;
        foreach (string name in names)
        {
            Transform control = FindSceneTransform(root, name);
            if (control == null || !control.gameObject.activeInHierarchy) continue;
            Selectable selectable = control.GetComponent<Selectable>();
            if (selectable != null && !selectable.IsInteractable()) continue;
            return control as RectTransform;
        }
        return null;
    }

    private static OnboardingEquipmentTarget ResolveGuideEquipmentContext(OnboardingNavigationStep step)
    {
        OnboardingEquipmentTarget equipped = step?.businessContext?.equipmentTarget;
        OnboardingEquipmentTarget growth = step?.businessContext?.equipmentGrowthTarget;
        return equipped != null && equipped.playerEquipmentId > 0 ? equipped
            : growth != null && growth.playerEquipmentId > 0 ? growth : null;
    }

    private static RectTransform GuideControlPrefix(Transform root, params string[] prefixes)
    {
        if (root == null) return null;
        foreach (Button button in root.GetComponentsInChildren<Button>())
            if (button.IsActive() && button.IsInteractable())
                foreach (string prefix in prefixes)
                    if (button.name.StartsWith(prefix, StringComparison.Ordinal)) return button.transform as RectTransform;
        return null;
    }

    private RectTransform ResolveRoleGuideControl(Transform root, string key, OnboardingNpcTarget target)
    {
        if (rolePanelLoading || roleUpgradeRunning || synthesisSending) return null;
        if (target != null && target.npcId > 0 && target.npcId <= int.MaxValue && roleSelectedNpcId != target.npcId)
        {
            if (!roleCatalogMode && key == "NPC_SYNTHESIS") return GuideControl(root, "RoleCatalogTab");
            return ResolveRoleGuideChoice(root, target);
        }
        RoleDisplayEntry selected = FindRoleDisplayEntry(roleSelectedNpcId);
        if (target != null && target.playerNpcId > 0 && selected?.player?.playerNpcId != target.playerNpcId)
            return ResolveRoleGuideChoice(root, target);
        switch (key)
        {
            case "NPC_CATALOG": return roleCatalogMode ? GuideControl(root, "RoleListViewport", "RoleDetailCard") : null;
            case "NPC_GROWTH": return selected?.owned == true ? GuideControl(root, "RoleGrowthCard", "RoleOpenGrowthButton") : null;
            case "NPC_SYNTHESIS":
                if (synthesisOverlay != null && synthesisOverlay.activeInHierarchy)
                    return synthesisPlan != null && synthesisPlan.npcId == synthesisNpcId && synthesisPlan.canSynthesize
                        ? ActiveRect(synthesisAction) : null;
                return selected != null && !selected.owned ? GuideControl(root, "RoleDetailAcquireButton") : null;
            case "NPC_BREAKTHROUGH":
                if (selected?.owned != true || !IsRoleAtBreakthrough(selected)) return null;
                return GuideControl(root, "BreakthroughButton", "RoleOpenGrowthButton");
            case "NPC_ACQUISITION_HELP":
                return selected != null && !selected.owned ? GuideControl(root, "RoleDetailAcquireButton", "RoleDetailCard") : null;
            case "GROWTH_MATERIALS_HELP":
                if (synthesisOverlay != null && synthesisOverlay.activeInHierarchy && synthesisObservedPreview?.fragment != null
                    && synthesisObservedPreview.fragment.currentAmount < synthesisObservedPreview.fragment.requiredAmount) return synthesisCount.rectTransform;
                if (roleBreakthroughPreview != null && !roleBreakthroughPreviewLoading
                    && (roleBreakthroughPreview.missingGold > 0 || roleBreakthroughPreview.missingFragments > 0))
                    return GuideControl(root, "RoleDetailUpgradePreview", "RoleGrowthCard");
                RoleAutoUpgradePreviewData preview = GetCurrentRoleAutoUpgradePreview(selected);
                return preview?.blockedRequirements != null && Array.Exists(preview.blockedRequirements,
                    row => row != null && row.missingAmount > 0) ? GuideControl(root, "RoleGrowthCard") : null;
            default: return null;
        }
    }

    private RectTransform ResolveRoleGuideChoice(Transform root, OnboardingNpcTarget target)
    {
        var entries = GetRoleDisplayEntries(roleCatalogMode);
        for (int index = 0; index < entries.Count; index++)
        {
            var entry = entries[index];
            if (target.npcId > 0 ? entry.catalog.npcId != target.npcId : entry.player?.playerNpcId != target.playerNpcId) continue;
            var rows = GetRoleListRows(root);
            RectTransform choice = index < rows.Count ? rows[index] as RectTransform : null;
            RevealOnboardingEquipmentTarget(roleListScrollRect, choice);
            return choice;
        }
        return null;
    }

    private RectTransform ResolveEquipmentGuideControl(Transform root, string key, OnboardingEquipmentTarget target)
    {
        if (equipmentRefreshRunning || equipmentMutationRunning || equipmentBreakthroughBusy) return null;
        if (target != null && target.playerNpcId > 0 && GetCurrentEquipmentNpc()?.playerNpcId != target.playerNpcId)
        {
            for (int index = 0; index < serverPlayerNpcs.Length && index < equipmentRoleChoices.Count; index++)
                if (serverPlayerNpcs[index]?.playerNpcId == target.playerNpcId)
                {
                    RectTransform choice = ActiveRect(equipmentRoleChoices[index]);
                    RevealOnboardingEquipmentTarget(equipmentRoleStrip, choice);
                    return choice;
                }
            return null;
        }
        InventoryItemResponse selected = FindEquipmentItem(selectedEquipmentItemKey);
        if (target != null && target.playerEquipmentId > 0 && selected?.playerEquipmentId != target.playerEquipmentId)
        {
            var items = GetFilteredEquipmentItems();
            for (int index = 0; index < items.Count && index < _equipmentRows.Count; index++)
                if (items[index]?.playerEquipmentId == target.playerEquipmentId)
                {
                    RectTransform row = _equipmentRows[index];
                    RevealOnboardingEquipmentTarget(FindSceneComponent<ScrollRect>(root, "EquipmentItemsViewport"), row);
                    return row;
                }
            return activeEquipmentCategory != "all" && _equipmentCategoryButtons.Count > 0
                ? ActiveRect(_equipmentCategoryButtons[0]) : null;
        }
        if (key == "EQUIPMENT_EQUIP") return target == null ? ResolveEquipmentOnboardingTarget(root)
            : CanWearForOnboarding(selected) ? GuideControl(root, "EquipmentActionButton") : null;
        if (key == "EQUIPMENT_MATERIAL_PROTECTION")
            return equipmentBreakthroughPanel != null && equipmentBreakthroughPanel.activeInHierarchy
                ? GuideControl(equipmentBreakthroughPanel.transform, "BreakthroughCost") : null;
        bool ready = selected != null && equipmentUpgradePreviewRequestId == selected.playerEquipmentId
            && !equipmentUpgradePreviewRunning && IsValidEquipmentSinglePreview(equipmentUpgradePreview, selected.playerEquipmentId, selected.level);
        if (!ready) return null;
        if (key == "GROWTH_MATERIALS_HELP")
            return !equipmentUpgradePreview.maxLevelReached && (!HasEquipmentUpgradeFunds(equipmentUpgradePreview)
                || equipmentUpgradePreview.missingMaterialCount > 0)
                ? GuideControl(root, "EquipmentDetailDescription", "EquipmentDetailUpgradePreview") : null;
        if (key == "EQUIPMENT_BREAKTHROUGH")
        {
            if (!equipmentUpgradePreview.isBreakthrough) return null;
            if (equipmentBreakthroughPanel != null && equipmentBreakthroughPanel.activeInHierarchy)
                return GuideControl(equipmentBreakthroughPanel.transform, "BreakthroughConfirm", "BreakthroughPreview", "MaterialCandidate0", "BreakthroughCost");
            return GuideControl(root, "EquipmentUpgradeButton", "EquipmentDetailDescription");
        }
        return key == "EQUIPMENT_UPGRADE" && !equipmentUpgradePreview.isBreakthrough && HasEquipmentUpgradeFunds(equipmentUpgradePreview)
            ? GuideControl(root, "EquipmentUpgradeButton") : null;
    }

    public void CloseOnboardingPreview(string key)
    {
        if ((key == "NPC_SYNTHESIS" || key == "GROWTH_MATERIALS_HELP") && !synthesisSending) CloseSynthesisPanel();
        if ((key == "EQUIPMENT_BREAKTHROUGH" || key == "EQUIPMENT_MATERIAL_PROTECTION" || key == "GROWTH_MATERIALS_HELP")
            && !equipmentBreakthroughBusy) CloseEquipmentBreakthroughPanel();
        if (key == "RESOURCE_SALE" && !resourceSaleSubmitting) HideResourceSaleDialog();
        if (key == "SIGN_IN_MAKEUP" && !serverSignMutationRunning) HideSignMakeupConfirmation();
    }
}
