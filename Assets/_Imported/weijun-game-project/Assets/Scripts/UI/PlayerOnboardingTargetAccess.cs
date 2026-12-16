using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

internal static class PlayerOnboardingTargetAccess
{
    private static readonly HashSet<string> DismissButtons = new HashSet<string>(StringComparer.Ordinal)
    {
        "Close Production Work Time", "Close Panel Button", "Close List", "Instant Finish Cancel",
        "BuildingActionCancel", "Back",
        "LandPurchaseCancelButton", "Formation Close Button", "Close Button",
        "RoleCloseButton", "RoleGrowthCloseButton", "RoleEquipmentCloseButton", "EquipmentCloseButton",
        "BreakthroughCancel", "LotteryCloseButton", "LotteryPoolCloseButton", "LotteryRewardConfirmButton",
        "TaskCloseButton", "DailySignCloseButton", "NewbieSignCloseButton", "SignCloseButton", "SignMakeupCancelButton",
        "ShopCloseButton", "ShopDetailCloseButton", "CoinShopHistoryCloseButton", "RechargeCloseButton",
        "SystemMailCloseButton", "FriendsCloseButton", "FriendSearchCloseButton", "FriendRequestsCloseButton",
        "InventoryCloseButton", "SettingsCloseButton", "ProfileCloseButton", "ProfileAvatarPickerCloseButton",
        "RefundCenterCloseButton", "ContentCloseButton", "RightCloseButton", "CloseButton"
    };
    private static readonly List<RaycastResult> Hits = new List<RaycastResult>();

    public static RectTransform Resolve(RectTransform intended, Transform guideRoot, out bool obstructed, out string hint)
    {
        return ResolveTarget(intended, guideRoot, true, null, out obstructed, out hint);
    }

    public static RectTransform ResolveObservation(RectTransform intended, Transform guideRoot, out bool obstructed, out string hint)
    {
        return ResolveTarget(intended, guideRoot, false, null, out obstructed, out hint);
    }

    public static RectTransform ResolveFormation(RectTransform intended, Transform guideRoot, out bool obstructed, out string hint)
    {
        Transform layout = intended != null ? intended.parent : null;
        Transform[] members = layout == null ? null : new[] { layout.Find("Formation Roster"), layout.Find("Formation Preview Content") };
        return ResolveTarget(intended, guideRoot, true, members, out obstructed, out hint);
    }

    private static RectTransform ResolveTarget(RectTransform intended, Transform guideRoot, bool requiresInteraction, Transform[] members, out bool obstructed, out string hint)
    {
        obstructed = false;
        hint = null;
        if (intended == null || EventSystem.current == null) return intended;
        Transform blocking = FirstHit(intended, guideRoot);
        if (blocking == null || BelongsToTarget(blocking, intended)
            || members != null && Array.Exists(members, member => member != null && blocking.IsChildOf(member)))
        {
            Button targetButton = intended.GetComponentInParent<Button>();
            if (!requiresInteraction || targetButton == null || targetButton.IsActive() && targetButton.IsInteractable()) return intended;
            obstructed = true;
            hint = "当前入口暂不可用，请等待当前操作完成；也可暂时收起引导";
            return null;
        }
        obstructed = true;
        for (Transform container = blocking; container != null && !intended.IsChildOf(container); container = container.parent)
        {
            foreach (Button dismiss in container.GetComponentsInChildren<Button>())
            {
                if (!DismissButtons.Contains(dismiss.name) || !dismiss.IsActive() || !dismiss.IsInteractable()) continue;
                RectTransform control = dismiss.transform as RectTransform;
                Transform closeHit = FirstHit(control, guideRoot);
                if (closeHit == null || !BelongsToTarget(closeHit, control)) continue;
                hint = dismiss.name == "LotteryRewardConfirmButton" ? "先确认收下召唤结果，再继续引导"
                    : dismiss.name == "Close Production Work Time" ? "先点击「×」关闭补充工时，再继续下一步"
                    : "先关闭当前最上层的窗口，再继续引导";
                return control;
            }
        }
        hint = "当前目标被窗口遮挡，请先完成或关闭当前窗口；也可暂时收起引导";
        return null;
    }

    private static Transform FirstHit(RectTransform target, Transform guideRoot)
    {
        Canvas canvas = target.GetComponentInParent<Canvas>();
        Camera camera = canvas == null || canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        Vector2 position = RectTransformUtility.WorldToScreenPoint(camera, target.TransformPoint(target.rect.center));
        Hits.Clear();
        EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = position }, Hits);
        foreach (RaycastResult hit in Hits)
        {
            if (!(hit.module is GraphicRaycaster) || hit.gameObject == null) continue;
            Transform hitTransform = hit.gameObject.transform;
            if (guideRoot != null && hitTransform.IsChildOf(guideRoot)) continue;
            return hitTransform;
        }
        return null;
    }

    private static bool BelongsToTarget(Transform hit, RectTransform target)
    {
        Button button = target.GetComponentInParent<Button>();
        if (button != null) return hit.GetComponentInParent<Button>() == button;
        return hit.IsChildOf(target) || target.IsChildOf(hit);
    }
}
