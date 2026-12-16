using System;
using UnityEngine;

public struct LandProductionProgress
{
    public float fraction;
    public float remainingSeconds;
    public string label;
    public bool running;
    public bool waitingForServer;
    public bool storageFull;
    public bool known;

    public static LandProductionProgress Resolve(LandSlotController slot, ProductionResponse production, BackendGameService service)
    {
        var result = new LandProductionProgress();
        if (slot == null || production == null || production.playerBuildingId != slot.PlayerBuildingId)
        {
            result.label = "正在读取生产状态…";
            return result;
        }
        int interval = production.produceIntervalSeconds;
        result.known = interval > 0;
        result.remainingSeconds = slot.GetProductionRemainingSeconds(production);
        result.fraction = interval > 0 ? Mathf.Clamp01(1f - result.remainingSeconds / interval) : 0f;
        result.storageFull = production.storageCapacity > 0 && production.storedAmount >= production.storageCapacity;
        if (!slot.IsBuildingCompleted)
        {
            result.label = slot.BuildingStatus == BuildingRuntimeStatus.UPGRADING ? "升级中 · 生产暂停" : "建造中 · 尚未生产";
            return result;
        }
        if (result.storageFull)
        {
            result.known = true;
            result.fraction = 1f;
            result.label = "仓库已满 · 收取后继续生产";
            return result;
        }
        string status = (production.status ?? string.Empty).Trim().ToUpperInvariant();
        if (status == "NO_MATERIAL" || status == "NO_MATERIALS" || status == "INSUFFICIENT_MATERIALS")
        {
            result.label = "材料不足 · 生产暂停";
            return result;
        }
        if (slot.IsProductionStatusStopped(production))
        {
            result.label = status == "NO_FUEL" ? "工时不足 · 生产暂停" : "生产暂停";
            return result;
        }
        if (interval <= 0)
        {
            result.fraction = 0f;
            result.label = "生产周期待同步";
            return result;
        }
        if (service == null || service.CurrentWorkState == null)
        {
            result.known = false;
            result.fraction = 0f;
            result.label = "正在同步工时…";
            return result;
        }
        if (!service.IsProductionClockRunning)
        {
            result.label = "工时不足 · 生产暂停";
            return result;
        }
        result.waitingForServer = result.remainingSeconds <= 0f;
        result.running = !result.waitingForServer;
        result.label = result.waitingForServer ? "本轮完成 · 正在同步产物…" : "生产中 · 剩余 " + FormatTime(result.remainingSeconds);
        return result;
    }

    public static string FormatTime(float seconds)
    {
        long total = (long)Math.Ceiling(Math.Max(0d, seconds));
        return total >= 3600 ? $"{total / 3600}:{total % 3600 / 60:00}:{total % 60:00}" : $"{total / 60:00}:{total % 60:00}";
    }
}
