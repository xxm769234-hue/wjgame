using System;
using System.Collections.Generic;
using System.Globalization;

[Serializable]
public sealed class SteamProductCatalog
{
    public long configVersion;
    public string currency;
    public string environment;
    public SteamPaymentProduct[] products;

    public bool Contains(SteamPaymentProduct selected)
    {
        if (selected == null || configVersion <= 0 || products == null
            || (environment != "SANDBOX" && environment != "PRODUCTION")) return false;
        foreach (SteamPaymentProduct product in products)
            if (product != null && product.enabled && product.amount > 0 && product.rewardAmount > 0
                && product.rewardItemId > 0 && !string.IsNullOrEmpty(product.productCode)
                && product.currency == currency && product.productCode == selected.productCode
                && product.amount == selected.amount && product.currency == selected.currency
                && product.rewardItemId == selected.rewardItemId && product.rewardAmount == selected.rewardAmount) return true;
        return false;
    }
}

[Serializable]
public sealed class SteamPaymentProduct
{
    public string productCode;
    public string currency;
    public long steamItemId;
    public long amount;
    public string description;
    public long rewardItemId;
    public long rewardAmount;
    public bool enabled;
}

[Serializable]
public sealed class SteamOrderCreateRequest
{
    public string requestId;
    public string productCode;
    public string currency;
    public long expectedAmount;
    public long configVersion;
    public string language;
}

[Serializable]
public sealed class SteamPaymentOrder
{
    public string orderId;
    public string status;
    public string environment;
    public uint appId;
    public string steamId;
}

[Serializable]
public sealed class SteamPurchaseRecord
{
    public SteamOrderCreateRequest request;
    public string orderId;
    public string status;
    public bool authorizationPending;
    public bool authorized;
    public bool resourcesRefreshed;
}

[Serializable]
public sealed class SteamAuthorizationNotice
{
    public string orderId;
    public bool authorized;
}

[Serializable]
public sealed class SteamPurchaseBook
{
    public int playerId;
    public uint appId;
    public string environment;
    public string steamId;
    public List<SteamPurchaseRecord> orders = new List<SteamPurchaseRecord>();
    public List<SteamAuthorizationNotice> earlyAuthorizations = new List<SteamAuthorizationNotice>();

    public bool Matches(int player, uint app, string realm, string user)
    {
        return player > 0 && app > 0 && !string.IsNullOrEmpty(user) && playerId == player && appId == app
            && environment == realm && steamId == user && (realm == "SANDBOX" || realm == "PRODUCTION");
    }

    public int PendingCount
    {
        get
        {
            int count = 0;
            foreach (SteamPurchaseRecord record in orders)
                if (record != null && !SteamPaymentRules.IsSettled(record.status)) count++;
            return count;
        }
    }

    public bool HasUnknownPurchase
    {
        get
        {
            foreach (SteamPurchaseRecord record in orders)
                if (record != null && (string.IsNullOrEmpty(record.orderId) && !SteamPaymentRules.IsSettled(record.status)
                    || record.status == "INITIALIZING" || record.status == "INIT_PENDING"
                    || record.status == "FINALIZING" || record.status == "FINALIZE_UNKNOWN"
                    || record.status == "MANUAL_REVIEW")) return true;
            return false;
        }
    }

    public SteamPurchaseRecord FindOrder(string orderId)
    {
        if (string.IsNullOrEmpty(orderId)) return null;
        return orders.Find(record => record != null && record.orderId == orderId);
    }

    public bool AcceptOrder(SteamPurchaseRecord record, SteamPaymentOrder response)
    {
        if (record == null || !orders.Contains(record) || response == null || !SteamPaymentRules.IsOrderId(response.orderId)
            || string.IsNullOrEmpty(response.status) || !string.IsNullOrEmpty(record.orderId) && response.orderId != record.orderId
            || response.appId != 0 && response.appId != appId
            || !string.IsNullOrEmpty(response.environment) && response.environment != environment
            || !string.IsNullOrEmpty(response.steamId) && response.steamId != steamId) return false;
        SteamPurchaseRecord existing = FindOrder(response.orderId);
        if (existing != null && existing != record) return false;
        if (record.status == "REFUNDED" && response.status != "REFUNDED") return false;
        if (record.status == "DELIVERED" && !SteamPaymentRules.IsAfterDelivery(response.status)) return false;
        if (record.status != response.status) record.resourcesRefreshed = false;
        record.orderId = response.orderId;
        record.status = response.status;
        SteamAuthorizationNotice notice = earlyAuthorizations.Find(entry => entry.orderId == record.orderId);
        if (notice != null)
        {
            AcceptAuthorization(appId, steamId, notice.orderId, notice.authorized);
            earlyAuthorizations.Remove(notice);
        }
        if (SteamPaymentRules.IsSettled(record.status)) record.authorizationPending = false;
        return true;
    }

    public bool AcceptAuthorization(uint callbackAppId, string callbackSteamId, string orderId, bool authorized)
    {
        if (callbackAppId != appId || callbackSteamId != steamId) return false;
        SteamPurchaseRecord record = FindOrder(orderId);
        if (record == null || SteamPaymentRules.IsSettled(record.status)) return false;
        record.authorizationPending = true;
        record.authorized = authorized;
        return true;
    }

    public bool RememberAuthorization(uint callbackAppId, string callbackSteamId, string orderId, bool authorized)
    {
        if (callbackAppId != appId || callbackSteamId != steamId || !SteamPaymentRules.IsOrderId(orderId)) return false;
        if (AcceptAuthorization(callbackAppId, callbackSteamId, orderId, authorized)) return true;
        if (FindOrder(orderId) != null || !orders.Exists(record => record != null && string.IsNullOrEmpty(record.orderId)
            && !SteamPaymentRules.IsSettled(record.status))) return false;
        SteamAuthorizationNotice notice = earlyAuthorizations.Find(entry => entry.orderId == orderId);
        if (notice == null)
        {
            if (earlyAuthorizations.Count >= 3) return false;
            notice = new SteamAuthorizationNotice { orderId = orderId };
            earlyAuthorizations.Add(notice);
        }
        notice.authorized = authorized;
        return true;
    }
}

public static class SteamPaymentRules
{
    public static string FormatMoney(long amount, string currency)
    {
        return (amount / 100m).ToString("0.00", CultureInfo.InvariantCulture) + " " + currency;
    }

    public static bool IsOrderId(string value)
    {
        return !string.IsNullOrEmpty(value) && ulong.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out ulong order)
            && order != 0 && order.ToString(CultureInfo.InvariantCulture) == value;
    }

    public static bool IsSettled(string status)
    {
        return status == "DELIVERED" || status == "TEST_SUCCEEDED" || status == "ABANDONED"
            || status == "CANCELLED" || status == "EXPIRED" || status == "FAILED" || status == "REFUNDED"
            || status == "REJECTED";
    }

    public static bool IsAfterDelivery(string status)
    {
        return status == "DELIVERED" || status == "REFUND_PENDING" || status == "RECOVERY_PENDING"
            || status == "REFUNDED" || status == "MANUAL_REVIEW";
    }

    public static bool NeedsResourceRefresh(string status)
    {
        return status == "DELIVERED" || status == "REFUND_PENDING" || status == "RECOVERY_PENDING" || status == "REFUNDED";
    }

    public static string StatusText(string status)
    {
        switch (status)
        {
            case "INIT_PENDING":
            case "INITIALIZING": return "订单初始化中，请勿重复购买";
            case "AWAITING_AUTH": return "请在 Steam 浮层中确认或取消购买";
            case "FINALIZING": return "正在确认扣款，请稍候";
            case "FINALIZE_UNKNOWN": return "支付结果待确认，正在查单，请勿重复购买";
            case "DELIVERED": return "奖励已到账";
            case "TEST_SUCCEEDED": return "沙箱测试成功，实际奖励以服务器背包为准";
            case "ABANDONED": return "订单初始化未确认；重新选择商品并确认后可新购";
            case "CANCELLED": return "购买已取消";
            case "EXPIRED": return "订单未扣款，已过期";
            case "FAILED": return "购买已确认失败";
            case "REFUND_PENDING": return "退款处理中";
            case "RECOVERY_PENDING": return "奖励追回处理中";
            case "REFUNDED": return "已退款";
            case "MANUAL_REVIEW": return "交易异常，等待人工核对";
            case "REJECTED": return "购买请求未被接受，请刷新后重新确认";
            default: return "订单状态待确认，请刷新查询";
        }
    }
}
