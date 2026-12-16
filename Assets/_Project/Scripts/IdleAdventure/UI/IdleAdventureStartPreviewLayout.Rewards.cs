using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed partial class IdleAdventureStartPreviewLayout
{
    private int rewardStage;
    private int rewardReadRevision;
    private RewardDetailSheet rewardSheet;
    private bool stageRewardPreviewActive;
    private RectTransform rewardColumnsRoot;
    private IdleAdventureStageRewardResponse rewardSnapshot;
    private IdleAdventureStageRewardResponse rewardSourceSnapshot;
    private readonly List<RewardColumn> rewardColumns = new List<RewardColumn>();
    private int rewardPlayer;
    private string rewardToken;
    private bool rewardReadPending;
    private bool rewardDetailsRequested;
    private bool rewardLayoutBusy;
    private static readonly Color RewardInk = new Color(.28f,.17f,.09f);
    private static readonly Color RewardHeadingInk = new Color(.40f,.27f,.16f);

    private sealed class RewardColumn
    {
        public RectTransform root;
        public TextMeshProUGUI title;
        public TextMeshProUGUI subtitle;
        public TextMeshProUGUI hint;
        public TextMeshProUGUI empty;
        public ScrollRect scroll;
        public readonly List<RectTransform> cards = new List<RectTransform>();
    }

    public void SetRewardStage(IdleAdventureStageRewardResponse rewards,int stage)
    {
        var service = BackendGameService.Instance;
        int player = service != null ? service.PlayerId : 0;
        string token = service != null ? service.Token : null;
        bool changed = rewardStage != stage || rewardPlayer != player || rewardToken != token;
        if(changed) { rewardReadRevision++; rewardReadPending = false; rewardDetailsRequested = false; AdventureRewardGrid.CloseAdventureRewards(); }
        rewardStage=stage;
        rewardPlayer = player;
        rewardToken = token;
        stageRewardPreviewActive = true;
        if(layoutRoot==null) return;
        Transform region=layoutRoot.Find("Reward Preview Content");
        if(region!=null) region.gameObject.SetActive(false);
        if (rewardColumnsRoot == null || changed || !ReferenceEquals(rewardSourceSnapshot, rewards))
        {
            rewardSourceSnapshot = rewards;
            rewardSnapshot = rewards;
            RebuildRewardColumns();
        }
        rewardColumnsRoot.gameObject.SetActive(true);
        ConfigureStageRewardLayout();
        var title=FindText(layoutRoot,"Book Reward Title");
        if(title!=null) {title.text="奖励详情 ›"; title.raycastTarget=true; var titleButton=title.GetComponent<Button>()??title.gameObject.AddComponent<Button>();
            titleButton.onClick.RemoveAllListeners(); titleButton.onClick.AddListener(OpenRewardDetails);}
        if (changed) ReadRewardStage(false);
    }

    private void RebuildRewardColumns()
    {
        if (rewardColumnsRoot == null) rewardColumnsRoot = CreateRect("Stage Reward Columns", layoutRoot);
        foreach (var column in rewardColumns)
        {
            column.root.gameObject.SetActive(false);
            Destroy(column.root.gameObject);
        }
        rewardColumns.Clear();
        var items = AdventureRewardPresentation.Items(rewardSnapshot);
        bool unclassified = items.Exists(item => string.IsNullOrEmpty(item.scope));
        if (unclassified && !items.Exists(item => !string.IsNullOrEmpty(item.scope)))
        {
            AddRewardColumn("奖励预览", "奖励范围待服务器提供", items);
            return;
        }
        AddRewardColumn("首通奖励", rewardSnapshot?.first_clear_completed == true ? "已完成" : "",
            items.FindAll(item => item.scope == "FIRST_CLEAR"));
        AddRewardColumn("重复奖励", "", items.FindAll(item => item.scope == "EVERY_CLEAR"));
        if (unclassified) AddRewardColumn("其他奖励", "奖励范围待确认", items.FindAll(item => string.IsNullOrEmpty(item.scope)));
    }

    private void AddRewardColumn(string heading, string subtitle, List<AdventureRewardPresentation.PreviewItem> items)
    {
        var column = new RewardColumn { root = CreateRect(heading, rewardColumnsRoot) };
        rewardColumns.Add(column);
        column.title = RewardText("Heading", column.root, heading, 23, false);
        column.title.color = RewardHeadingInk;
        column.title.characterSpacing = 1f;
        column.subtitle = RewardText("Scope", column.root, subtitle, 19, false);
        column.subtitle.gameObject.SetActive(!string.IsNullOrEmpty(subtitle));
        column.hint = RewardText("Scroll Hint", column.root, "", 18, false);
        var line = CreateImage("Heading Line", column.root, new Color(.56f,.36f,.13f,.4f));
        Anchor(line.rectTransform, new Vector2(0,1), Vector2.one);
        line.rectTransform.offsetMin = new Vector2(4,-62);
        line.rectTransform.offsetMax = new Vector2(-4,-60);
        var viewportImage = CreateImage("Viewport", column.root, Color.clear);
        viewportImage.raycastTarget = true;
        viewportImage.gameObject.AddComponent<RectMask2D>();
        column.scroll = viewportImage.gameObject.AddComponent<ScrollRect>();
        column.scroll.horizontal = true;
        column.scroll.vertical = false;
        column.scroll.movementType = ScrollRect.MovementType.Clamped;
        column.scroll.scrollSensitivity = 35;
        column.scroll.viewport = viewportImage.rectTransform;
        column.scroll.content = CreateRect("Items", viewportImage.transform);
        column.scroll.content.anchorMin = new Vector2(0,0);
        column.scroll.content.anchorMax = new Vector2(0,1);
        column.scroll.content.pivot = new Vector2(0,.5f);
        column.empty = RewardText("Empty", viewportImage.transform, rewardSnapshot == null ? "正在读取奖励…" : "无", 23, false);
        Stretch(column.empty.rectTransform);
        column.empty.gameObject.SetActive(items.Count == 0);
        foreach (var item in items) AddRewardCard(column, item);
        column.scroll.onValueChanged.AddListener(position => column.hint.text = column.scroll.horizontal ? "‹ ›" : "");
    }

    private void AddRewardCard(RewardColumn column, AdventureRewardPresentation.PreviewItem item)
    {
        var card = AdventureRewardCard.Create(column.scroll.content, item, () => ShowPreviewReward(item));
        column.cards.Add(card);
    }

    private TextMeshProUGUI RewardText(string name, Transform parent, string value, float size, bool bold)
    {
        var label = CreateText(name, parent, value, size, bold ? FontStyles.Bold : FontStyles.Normal);
        label.color = RewardInk;
        label.richText = false;
        label.enableWordWrapping = false;
        label.enableAutoSizing = true;
        label.fontSizeMin = size - 2;
        label.fontSizeMax = size;
        return label;
    }

    private static void PlaceReward(RectTransform rect, float left, float top, float width, float height)
    {
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0,1);
        rect.anchoredPosition = new Vector2(left,-top);
        rect.sizeDelta = new Vector2(width,height);
    }

    private void ConfigureStageRewardLayout()
    {
        if (rewardLayoutBusy || rewardColumnsRoot == null || layoutRoot == null) return;
        rewardLayoutBusy = true;
        try
        {
            float scale = Mathf.Min(layoutRoot.rect.width / 2048f, layoutRoot.rect.height / 1152f);
            scale = Mathf.Max(.1f, scale);
            Anchor(rewardColumnsRoot, new Vector2(1084f/2048f,1f-894f/1152f), new Vector2(1764f/2048f,1f-725f/1152f));
            var title = FindText(layoutRoot,"Book Reward Title");
            if (title != null)
            {
                Anchor(title.rectTransform,new Vector2(1298f/2048f,1f-716f/1152f),new Vector2(1490f/2048f,1f-678f/1152f));
                title.text = "奖励详情 ›";
                title.fontSize = 24 * scale;
                title.fontSizeMax = title.fontSize;
                title.fontSizeMin = 20 * scale;
                title.color = RewardHeadingInk;
                title.fontStyle = FontStyles.Normal;
                title.characterSpacing = 2f;
                title.outlineWidth = 0;
            }
            float gap = 10 * scale;
            float width = rewardColumnsRoot.rect.width;
            float height = (rewardColumnsRoot.rect.height - gap * (rewardColumns.Count - 1)) / Mathf.Max(1,rewardColumns.Count);
            for (int index = 0; index < rewardColumns.Count; index++)
            {
                var column = rewardColumns[index];
                PlaceReward(column.root,0,index*(height+gap),width,height);
                float labelWidth = 124*scale;
                bool hasSubtitle = column.subtitle.gameObject.activeSelf;
                float titleTop = hasSubtitle ? (height-50*scale)*.5f : (height-32*scale)*.5f;
                PlaceReward(column.title.rectTransform,0,titleTop,labelWidth,32*scale);
                PlaceReward(column.subtitle.rectTransform,0,titleTop+30*scale,labelWidth,22*scale);
                var line = (RectTransform)column.root.Find("Heading Line");
                PlaceReward(line,0,height+gap*.5f,width,scale);
                line.gameObject.SetActive(index < rewardColumns.Count-1);
                float viewportWidth = width-labelWidth-8*scale;
                PlaceReward(column.scroll.viewport,labelWidth+8*scale,0,viewportWidth,height);
                column.scroll.viewport.GetComponent<RectMask2D>().enabled = true;
                float cardSize = Mathf.Min(60*scale, (height-4*scale)*72f/100f);
                cardSize = Mathf.Max(24*scale,cardSize);
                float cardHeight = AdventureRewardCard.Height(cardSize);
                float step = cardSize + 26*scale;
                float contentWidth = Mathf.Max(viewportWidth,column.cards.Count*step-26*scale+4*scale);
                column.scroll.content.sizeDelta = new Vector2(contentWidth,0);
                for (int itemIndex=0; itemIndex<column.cards.Count; itemIndex++)
                {
                    var card = column.cards[itemIndex];
                    PlaceReward(card,2*scale+itemIndex*step,(height-cardHeight)*.5f,cardSize,cardHeight);
                    AdventureRewardCard.Resize(card,cardSize);
                }
                column.scroll.horizontal = contentWidth > viewportWidth + 1;
                if (!column.scroll.horizontal) column.scroll.content.anchoredPosition = Vector2.zero;
                PlaceReward(column.hint.rectTransform,labelWidth-20*scale,height-21*scale,20*scale,20*scale);
                column.hint.text = column.scroll.horizontal ? "‹ ›" : "";
                foreach (var label in new[] { column.title, column.subtitle, column.hint, column.empty })
                {
                    float baseSize = label.name=="Heading" ? 23 : label.name=="Scope" ? 17 : label.name=="Empty" ? 23 : 18;
                    label.fontSize = label.fontSizeMax = baseSize*scale;
                    label.fontSizeMin = (baseSize-2)*scale;
                }
            }
        }
        finally { rewardLayoutBusy = false; }
    }

    private void ShowPreviewReward(AdventureRewardPresentation.PreviewItem item)
    {
        rewardDetailsRequested = false;
        rewardSheet = RewardDetailSheet.Show("奖励说明",AdventureRewardPresentation.ItemDetails(item,rewardSnapshot),owner:"stage-reward-item");
    }
    private void OnApplicationFocus(bool focused)
    {
        if(focused && stageRewardPreviewActive && isActiveAndEnabled) ReadRewardStage(false);
    }
    private void OnApplicationPause(bool paused)
    {
        if(!paused && stageRewardPreviewActive && isActiveAndEnabled) ReadRewardStage(false);
    }
    private void OpenRewardDetails()
    {
        ReadRewardStage(true);
    }
    private void ReadRewardStage(bool showDetails)
    {
        if (!isActiveAndEnabled) return;
        var service=BackendGameService.Instance;
        if(service==null||!service.IsAuthenticated||rewardStage<=0)
        {
            if (showDetails) rewardSheet=AdventureRewardGrid.ShowAdventureRewards(rewardStage,rewardSnapshot);
            return;
        }
        if (showDetails)
        {
            rewardDetailsRequested = true;
            rewardSheet=RewardDetailSheet.Show("第 "+rewardStage+" 关 · 奖励详情",new[]{new RewardDetailSheet.Row("正在读取奖励…")},owner:"stage-rewards");
        }
        if (rewardReadPending) return;
        int revision=++rewardReadRevision,stage=rewardStage,player=service.PlayerId; string token=service.Token;
        rewardReadPending = true;
        service.LoadIdleAdventureStageRewards(result=>
        {
            if(this==null||!isActiveAndEnabled||revision!=rewardReadRevision||player!=service.PlayerId||token!=service.Token) return;
            rewardReadPending = false;
            var snapshot=result!=null&&result.Success ? Array.Find(result.Data ?? Array.Empty<IdleAdventureStageRewardResponse>(),item=>item!=null&&item.stage==stage) : null;
            if (snapshot != null)
            {
                rewardSnapshot = snapshot;
                RebuildRewardColumns();
                ConfigureStageRewardLayout();
            }
            else if (rewardSnapshot == null)
                foreach (var column in rewardColumns) column.empty.text = "读取失败 · 点详情重试";
            if (rewardDetailsRequested && rewardSheet != null && rewardSheet.gameObject.activeInHierarchy)
                rewardSheet=AdventureRewardGrid.ShowAdventureRewards(stage,snapshot);
            rewardDetailsRequested = false;
        },stage);
    }
}
