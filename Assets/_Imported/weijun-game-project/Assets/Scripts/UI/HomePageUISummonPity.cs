using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.Networking;

public partial class HomePageUI
{
    private int summonPityRevision;
    private bool summonPityRefreshing;
    private bool summonPityUnavailable;

    private void ResetSummonPityState()
    {
        summonPityRevision++;
        summonPityRefreshing = false;
        summonPityUnavailable = false;
    }

    private static bool HasValidSummonPity(bool enabled, int threshold, int count, int remaining)
    {
        return enabled && threshold > 0 && count >= 0 && count < threshold
            && remaining > 0 && remaining == threshold - count;
    }

    private void ApplySummonPity(CardDrawData draw)
    {
        int revision = ++summonPityRevision;
        summonPityRefreshing = false;
        summonPityUnavailable = false;
        if (serverCardDrawPool != null && string.Equals(serverCardDrawPool.poolCode, draw.poolCode, StringComparison.OrdinalIgnoreCase)
            && serverCardDrawPool.version == draw.poolVersion
            && HasValidSummonPity(draw.pityEnabled, draw.pityThreshold, draw.pityCount, draw.pityRemaining))
        {
            serverCardDrawPool.pityEnabled = draw.pityEnabled;
            serverCardDrawPool.pityThreshold = draw.pityThreshold;
            serverCardDrawPool.pityCount = draw.pityCount;
            serverCardDrawPool.pityRemaining = draw.pityRemaining;
            return;
        }
        summonPityRefreshing = true;
        StartCoroutine(ReadSummonPity(revision));
    }

    private IEnumerator ReadSummonPity(int revision)
    {
        int playerId = GameSession.PlayerId;
        string token = GameSession.Token;
        string path = viewingLimitedSummon ? SummonPoolPath(pendingCardDrawPoolCode) : "/card-draw/current";
        using (UnityWebRequest request = CreateAuthorizedGet(path))
        {
            if (request != null) yield return request.SendWebRequest();
            if (revision != summonPityRevision || !IsRoleGrowthSessionCurrent(playerId, token)) yield break;
            summonPityRefreshing = false;
            CardDrawPoolApiResponse response = request != null && request.result == UnityWebRequest.Result.Success
                ? ParseJson<CardDrawPoolApiResponse>(request.downloadHandler.text) : null;
            CardDrawPoolData latest = response?.code == 200 ? response.data : null;
            summonPityUnavailable = latest == null || serverCardDrawPool == null
                || !string.Equals(latest.poolCode, serverCardDrawPool.poolCode, StringComparison.OrdinalIgnoreCase)
                || latest.version != serverCardDrawPool.version;
            if (!summonPityUnavailable)
            {
                serverCardDrawPool.pityEnabled = latest.pityEnabled;
                serverCardDrawPool.pityThreshold = latest.pityThreshold;
                serverCardDrawPool.pityCount = latest.pityCount;
                serverCardDrawPool.pityRemaining = latest.pityRemaining;
            }
        }
        if (lotteryPanelObject == null || !lotteryPanelObject.activeInHierarchy) yield break;
        Transform panel = FindSceneTransform(lotteryPanelObject.transform, "LotteryPanel");
        if (panel != null) ConfigureSummonPity(panel);
    }

    private string SummonPityCaption()
    {
        if (!HasAuthSession()) return string.Empty;
        if (summonPityRefreshing) return "保底次数同步中…";
        if (summonPityUnavailable) return "保底次数暂时无法读取";
        CardDrawPoolData pool = serverCardDrawPool;
        if (pool == null) return "保底次数加载中…";
        if (!pool.pityEnabled) return string.Empty;
        if (!HasValidSummonPity(pool.pityEnabled, pool.pityThreshold, pool.pityCount, pool.pityRemaining))
            return "保底次数暂时无法读取";
        return $"召唤 <color=#FFD36E>{pool.pityRemaining}</color> 次后必定获得金色角色或装备";
    }

    private void ConfigureSummonPity(Transform panel)
    {
        TMP_Text label = EnsurePresentationCaption(panel, "LotteryPityText", string.Empty);
        BookArea(label.transform, .109f, .213f, .539f, .260f);
        BookLabel(label, 26, new Color32(255, 239, 195, 255));
        label.text = SummonPityCaption();
        label.gameObject.SetActive(!string.IsNullOrEmpty(label.text));
        label.color = new Color32(255, 239, 195, 255);
        label.fontStyle = FontStyles.Bold;
        label.outlineColor = new Color32(65, 34, 25, 255);
        label.outlineWidth = .16f;
        label.enableWordWrapping = false;
        label.enableAutoSizing = true;
        label.fontSizeMin = 20f;
        label.fontSizeMax = 26f;
        label.raycastTarget = false;
        Transform actions = FindSceneTransform(panel, "LotteryActionBar");
        if (actions != null && actions.parent == label.transform.parent && label.transform.GetSiblingIndex() > actions.GetSiblingIndex())
            label.transform.SetSiblingIndex(actions.GetSiblingIndex());
    }
}
