using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class AdventureRewardGrid : MonoBehaviour
{
    private readonly List<RectTransform> adventureRewardGroups = new List<RectTransform>();
    private RectTransform content;
    private const float IconSize = 88f;
    private const float ColumnSpacing = 30f;
    private const float RowSpacing = 24f;

    public static void CloseAdventureRewards()
    {
        RewardDetailSheet.CloseOwned("stage-rewards");
        RewardDetailSheet.CloseOwned("stage-reward-item");
    }

    public static RewardDetailSheet ShowAdventureRewards(int stageNumber, IdleAdventureStageRewardResponse stage)
    {
        if (stage == null) return RewardDetailSheet.Show("第 " + stageNumber + " 关 · 奖励详情", AdventureRewardPresentation.Preview(null), owner: "stage-rewards");
        var sheet = RewardDetailSheet.Show("第 " + stageNumber + " 关 · 奖励详情", new RewardDetailSheet.Row[0], owner: "stage-rewards");
        var view = sheet.gameObject.AddComponent<AdventureRewardGrid>();
        view.content = sheet.ContentRoot;
        view.content.GetComponent<VerticalLayoutGroup>().spacing = 24;
        var items = AdventureRewardPresentation.Items(stage);
        view.AddAdventureRewardGroup("首通奖励", stage.first_clear_completed ? "已完成" : "", items.FindAll(item => item.scope == "FIRST_CLEAR"), stage);
        view.AddAdventureRewardGroup("重复奖励", "", items.FindAll(item => item.scope == "EVERY_CLEAR"), stage);
        var other = items.FindAll(item => string.IsNullOrEmpty(item.scope));
        if (other.Count > 0) view.AddAdventureRewardGroup("其他奖励", "范围待确认", other, stage);
        view.ResizeAdventureRewards();
        Canvas.ForceUpdateCanvases();
        sheet.GetComponentInChildren<ScrollRect>().verticalNormalizedPosition = 1;
        return sheet;
    }

    private void AddAdventureRewardGroup(string heading, string condition, List<AdventureRewardPresentation.PreviewItem> items, IdleAdventureStageRewardResponse stage)
    {
        var group = Image(heading, content, null);
        group.color = Color.clear;
        group.raycastTarget = false;
        group.gameObject.AddComponent<LayoutElement>();
        adventureRewardGroups.Add(group.rectTransform);
        var title = Label("Heading", group.transform, heading, 26, false);
        title.color = new Color(.40f,.27f,.16f);
        title.characterSpacing = 1f;
        Stretch(title.rectTransform, new Vector2(0,1), Vector2.one, new Vector2(18,-48), new Vector2(-180,-8));
        var scope = Label("Scope", group.transform, condition, 21, false);
        scope.gameObject.SetActive(!string.IsNullOrEmpty(condition));
        scope.color = new Color(.40f,.26f,.14f);
        scope.alignment = TextAlignmentOptions.MidlineRight;
        Stretch(scope.rectTransform, new Vector2(1,1), Vector2.one, new Vector2(-190,-48), new Vector2(-18,-8));
        var rule = Image("Heading Rule",group.transform,null);
        rule.color = new Color(.56f,.36f,.13f,.4f);
        rule.raycastTarget = false;
        Stretch(rule.rectTransform,new Vector2(0,1),Vector2.one,new Vector2(18,-48),new Vector2(-18,-47));
        var grid = new GameObject("Reward Grid", typeof(RectTransform), typeof(GridLayoutGroup)).GetComponent<RectTransform>();
        grid.SetParent(group.transform,false);
        Stretch(grid, Vector2.zero, Vector2.one, new Vector2(18,20), new Vector2(-18,-64));
        var layout = grid.GetComponent<GridLayoutGroup>();
        layout.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
        layout.cellSize = new Vector2(IconSize,AdventureRewardCard.Height(IconSize));
        layout.spacing = new Vector2(ColumnSpacing,RowSpacing);
        foreach (var item in items)
        {
            var card = AdventureRewardCard.Create(grid, item, () => RewardDetailSheet.Show("奖励说明", AdventureRewardPresentation.ItemDetails(item,stage),
                "返回奖励", () => ShowAdventureRewards(stage.stage,stage), "关闭", () => RewardDetailSheet.CloseOwned("stage-reward-item"), owner: "stage-reward-item"));
            AdventureRewardCard.Resize(card,IconSize);
        }
        if (items.Count == 0)
        {
            var empty = Label("Empty", group.transform, "无", 24, false);
            empty.color = new Color(.27f,.17f,.10f);
            Stretch(empty.rectTransform, Vector2.zero, Vector2.one, new Vector2(22,14),new Vector2(-22,-52));
        }
    }

    private void LateUpdate() => ResizeAdventureRewards();

    private void ResizeAdventureRewards()
    {
        if (content == null || adventureRewardGroups.Count == 0) return;
        float width = Mathf.Max(1,content.rect.width-36);
        int columns = Mathf.Clamp(Mathf.FloorToInt((width+ColumnSpacing)/(IconSize+ColumnSpacing)),1,6);
        float totalHeight = Mathf.Max(0,adventureRewardGroups.Count-1)*24;
        foreach (var group in adventureRewardGroups)
        {
            var grid = group.Find("Reward Grid").GetComponent<GridLayoutGroup>();
            grid.constraintCount = columns;
            int rows = Mathf.Max(1,Mathf.CeilToInt(grid.transform.childCount/(float)columns));
            float height = 84+rows*AdventureRewardCard.Height(IconSize)+Mathf.Max(0,rows-1)*RowSpacing;
            group.GetComponent<LayoutElement>().preferredHeight = height;
            totalHeight += height;
        }
        GetComponent<RewardDetailSheet>().PreferredHeight = Mathf.Clamp((totalHeight+161)/.78f+10,450,820);
    }

    private static Image Image(string name, Transform parent, Sprite sprite)
    {
        var image = new GameObject(name,typeof(RectTransform),typeof(Image)).GetComponent<Image>();
        image.transform.SetParent(parent,false);
        image.sprite = sprite;
        return image;
    }

    private static TMP_Text Label(string name, Transform parent, string text, float size, bool bold)
    {
        var label = new GameObject(name,typeof(RectTransform),typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
        label.transform.SetParent(parent,false);
        label.font = RuntimeFontAssetProvider.Resolve();
        label.text = text;
        label.fontSize = size;
        label.enableAutoSizing = true;
        label.fontSizeMax = size;
        label.fontSizeMin = size-4;
        label.fontStyle = bold ? FontStyles.Bold : FontStyles.Normal;
        label.alignment = TextAlignmentOptions.MidlineLeft;
        label.enableWordWrapping = false;
        label.richText = false;
        label.raycastTarget = false;
        return label;
    }

    private static void Stretch(RectTransform rect, Vector2 minimum, Vector2 maximum, Vector2 low, Vector2 high)
    {
        rect.anchorMin = minimum;
        rect.anchorMax = maximum;
        rect.offsetMin = low;
        rect.offsetMax = high;
    }
}
