using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public partial class HomePageUI
{
    private int rewardOwner;
    private string rewardToken;
    private static string CardDisplayName(CardDrawCardResponse card) => card == null ? "奖励"
        : !string.IsNullOrWhiteSpace(card.currentDisplayName) ? card.currentDisplayName : card.rewardName;
    private void TickRewardAccount()
    {
        if(rewardOwner == GameSession.PlayerId && rewardToken == GameSession.Token) return;
        rewardOwner = GameSession.PlayerId; rewardToken = GameSession.Token;
        serverCardDrawPool = null; currentServerTasks = Array.Empty<ServerTaskResponse>();
        serverTaskListRunning = false; ResetSummonPityState();
        if(lotteryPanelObject != null) lotteryPanelObject.SetActive(false);
        if(taskPanelObject != null) taskPanelObject.SetActive(false);
        if(rewardDetailSheet != null) rewardDetailSheet.Close();
    }
    private RewardDetailSheet rewardDetailSheet;
    private void ConfigureSummonQuality(Transform panel)
    {
        TMP_Text label = EnsurePresentationCaption(panel,"LotteryQualityProbabilities",string.Empty);
        var probabilities = serverCardDrawPool?.qualityProbabilities;
        label.gameObject.SetActive(probabilities != null && probabilities.Length > 0);
        if(probabilities == null || probabilities.Length == 0) return;
        var entries = new List<string>();
        foreach(var entry in probabilities)
            if(entry != null) entries.Add(GetEquipmentQualityLabel(entry.quality) + " " + (entry.probability * 100).ToString("0.######",System.Globalization.CultureInfo.InvariantCulture) + "%");
        BookArea(label.transform,.109f,.328f,.539f,.364f);
        BookLabel(label,24,SummonInk); label.text = string.Join("  ",entries);
        label.raycastTarget = false; label.enableWordWrapping = false; label.enableAutoSizing = true;
        label.fontSizeMin = 20; label.fontSizeMax = 24;
    }
    private void BindTaskRewardDetails(Transform row,TaskDisplayItem display)
    {
        if(display == null || !display.serverBacked) return;
        Transform reward = FindSceneTransform(row,"TaskReward");
        if(reward == null) return;
        Image hit = reward.GetComponent<Image>() ?? reward.gameObject.AddComponent<Image>(); hit.color = Color.clear; hit.raycastTarget = true;
        Button button = reward.GetComponent<Button>() ?? reward.gameObject.AddComponent<Button>(); button.targetGraphic = hit;
        BindSceneButton(button,()=>ShowTaskRewardDetails(display.serverTaskId));
    }
    private void ShowTaskRewardDetails(long taskId)
    {
        ServerTaskResponse task = Array.Find(currentServerTasks,value=>value != null && value.id == taskId);
        if(task == null) return;
        bool claimed = string.Equals(task.status,"CLAIMED",StringComparison.OrdinalIgnoreCase);
        var rows = new List<RewardDetailSheet.Row>();
        if(claimed)
        {
            foreach(TaskRewardGrant grant in task.rewardGrants ?? Array.Empty<TaskRewardGrant>())
            {
                if(grant == null) continue;
                string detail = grant.duplicateNpcConverted
                    ? (string.IsNullOrWhiteSpace(grant.selectedNpcName) ? "重复角色已转为碎片。" : grant.selectedNpcName + "重复，已转为碎片。")
                    : null;
                rows.Add(new RewardDetailSheet.Row((grant.grantedAssetName ?? grant.grantedAssetKey) + " ×" + grant.grantedQuantity,detail,
                    TaskAssetIcon(grant.grantedType,grant.grantedAssetKey,grant.grantedAssetName,grant.grantedAssetIcon,grant.grantedAssetQuality,grant.grantedAssetCategory)));
            }
            if(rows.Count == 0) rows.Add(new RewardDetailSheet.Row("已领取","暂无领取明细"));
        }
        else
        {
            if ((task.fixedRewards != null && task.fixedRewards.Length > 0) || task.experienceReward > 0)
                rows.Add(new RewardDetailSheet.Row("必得奖励", heading: true));
            foreach(TaskRewardSnapshot reward in task.fixedRewards ?? Array.Empty<TaskRewardSnapshot>())
                if(reward != null) rows.Add(new RewardDetailSheet.Row((reward.assetName ?? reward.assetKey) + " ×" + reward.quantity,null,
                    TaskAssetIcon(reward.rewardType,reward.assetKey,reward.assetName,reward.assetIcon,reward.assetQuality,reward.assetCategory)));
            if(task.experienceReward > 0) rows.Add(new RewardDetailSheet.Row("经验 ×"+task.experienceReward));
            if(task.randomNpcCandidates != null && task.randomNpcCandidates.Length > 0)
            {
                rows.Add(new RewardDetailSheet.Row("随机角色 · 抽取 "+task.randomNpcDrawCount+" 次","每次获得以下 1 项，数量为单次所得。",heading:true));
                foreach(TaskRewardSnapshot reward in task.randomNpcCandidates)
                    if(reward != null) rows.Add(new RewardDetailSheet.Row((reward.assetName ?? reward.assetKey) + " ×" + reward.quantity,
                        "单次概率："+(reward.probabilityUnits / 1000000m).ToString("0.######",System.Globalization.CultureInfo.InvariantCulture)+"%",
                        TaskAssetIcon(reward.rewardType,reward.assetKey,reward.assetName,reward.assetIcon,reward.assetQuality,reward.assetCategory)));
            }
        }
        if (rows.Count == 0) rows.Add(new RewardDetailSheet.Row("暂无奖励"));
        rewardDetailSheet = RewardDetailSheet.Show(task.taskName + (claimed ? " · 已获得" : " · 奖励详情"),rows,owner:"task");
    }
    private Sprite TaskAssetIcon(string type,string key,string name,string icon,string quality,string category)
        => ResolveLotteryPrizeSprite(new CardDrawCardResponse {rewardType=type,rewardKey=key,rewardName=name,icon=icon,rewardQuality=quality,rewardCategory=category}) ?? EquipmentAssetIcons.Default;
}
