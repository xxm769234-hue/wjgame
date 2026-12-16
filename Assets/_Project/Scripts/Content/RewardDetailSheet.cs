using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class RewardDetailSheet : MonoBehaviour
{
    public sealed class Row
    {
        public string title;
        public string detail;
        public Sprite icon;
        public bool heading;
        public Row(string title, string detail = null, Sprite icon = null, bool heading = false)
        { this.title = title; this.detail = detail; this.icon = icon; this.heading = heading; }
    }
    public static bool HasOpenSheet => active != null && active.gameObject.activeInHierarchy;
    private static RewardDetailSheet active;
    private RectTransform paper;
    private RectTransform content;
    private TextMeshProUGUI status;
    private Button primary;
    private Button secondary;
    private Canvas canvas;
    private TMP_FontAsset font;
    private bool compact;
    private bool settlement;
    private float rowsHeight;
    private TextMeshProUGUI caption;
    private ScrollRect scroll;
    private string statusMessage;
    public string Owner { get; private set; }
    public RectTransform ContentRoot => content;
    public float PreferredHeight { get; set; }
    public static void CloseOwned(string owner)
    {
        if (active != null && active.Owner == owner) active.Close();
    }
    public static RewardDetailSheet Show(string title, IList<Row> rows, string primaryText = "知道了", Action primaryAction = null,
        string secondaryText = null, Action secondaryAction = null, bool allowBackground = false, string owner = null)
    {
        if (active != null) active.Close();
        var root = new GameObject("Reward Detail Sheet", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster), typeof(RewardDetailSheet));
        var sheet = root.GetComponent<RewardDetailSheet>();
        active = sheet;
        sheet.Owner = owner;
        sheet.Build(title, rows, primaryText, primaryAction, secondaryText, secondaryAction, allowBackground);
        return sheet;
    }
    public void Close() { if (active == this) active = null; gameObject.SetActive(false); Destroy(gameObject); }
    public void SetBusy(bool busy, string message)
    {
        primary.interactable = !busy;
        if (secondary != null) secondary.interactable = !busy;
        statusMessage = message ?? string.Empty;
        status.text = statusMessage;
    }
    private void Build(string title, IList<Row> rows, string first, Action firstAction, string second, Action secondAction, bool allowBackground)
    {
        compact = allowBackground;
        settlement = Owner == "adventure-granted";
        canvas = GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 31000;
        var scaler = GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920,1080); scaler.matchWidthOrHeight = .5f;
        foreach (TMP_Text existing in FindObjectsOfType<TMP_Text>(true)) if (existing.font != null) { font = existing.font; break; }
        if (font == null) font = TMP_Settings.defaultFontAsset;
        Image shade = Image("Shade", transform, null);
        Stretch(shade.rectTransform, Vector2.zero, Vector2.one);
        shade.color = allowBackground ? Color.clear : new Color(0,0,0,.58f);
        shade.raycastTarget = !allowBackground;
        Image surface = Image("Paper", transform, GameContent.Load<Sprite>("UI/ApprovedUi/Panels/PaperPanel"));
        paper = surface.rectTransform; paper.anchorMin = paper.anchorMax = paper.pivot = new Vector2(.5f,.5f);
        surface.type = UnityEngine.UI.Image.Type.Simple; surface.raycastTarget = true;
        caption = Label("Title", paper, title, 32, true);
        Stretch(caption.rectTransform, new Vector2(0,.78f), new Vector2(1,.94f), new Vector2(90,0), new Vector2(-90,0));
        caption.alignment = TextAlignmentOptions.Center;
        Image viewport = Image("Scroll View", paper, null); viewport.color = Color.clear; viewport.raycastTarget = true;
        Stretch(viewport.rectTransform, Vector2.zero, new Vector2(1,.78f), new Vector2(90,145), new Vector2(-90,-16));
        viewport.gameObject.AddComponent<RectMask2D>();
        scroll = viewport.gameObject.AddComponent<ScrollRect>(); scroll.viewport = viewport.rectTransform;
        scroll.horizontal = false; scroll.movementType = ScrollRect.MovementType.Clamped; scroll.scrollSensitivity = 32;
        content = new GameObject("Rows",typeof(RectTransform)).GetComponent<RectTransform>(); content.SetParent(viewport.transform,false);
        content.anchorMin = new Vector2(0,1); content.anchorMax = Vector2.one; content.pivot = new Vector2(.5f,1);
        content.sizeDelta = Vector2.zero; scroll.content = content;
        var layout = content.gameObject.AddComponent<VerticalLayoutGroup>(); layout.spacing = 10;
        layout.childControlWidth = layout.childForceExpandWidth = true; layout.childControlHeight = true; layout.childForceExpandHeight = false;
        content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        foreach (Row row in rows ?? Array.Empty<Row>())
        {
            var item = new GameObject("Reward Row",typeof(RectTransform),typeof(LayoutElement)); item.transform.SetParent(content,false);
            item.GetComponent<LayoutElement>().preferredHeight = row.heading ? (string.IsNullOrEmpty(row.detail) ? 48 : 88) : string.IsNullOrEmpty(row.detail) ? 76 : 104;
            rowsHeight += item.GetComponent<LayoutElement>().preferredHeight + (rowsHeight > 0 ? layout.spacing : 0);
            float inset = row.heading || row.icon == null ? 4 : 82;
            if (row.icon != null)
            {
                Image icon = Image("Icon",item.transform,row.icon); icon.preserveAspect = true; icon.raycastTarget = false;
                icon.rectTransform.anchorMin = icon.rectTransform.anchorMax = new Vector2(0,.5f);
                icon.rectTransform.pivot = new Vector2(0,.5f); icon.rectTransform.sizeDelta = new Vector2(68,68);
            }
            TextMeshProUGUI text = Label("Text",item.transform,row.title + (string.IsNullOrEmpty(row.detail) ? "" : "\n" + row.detail),28,row.heading);
            Stretch(text.rectTransform,Vector2.zero,Vector2.one,new Vector2(inset,4),new Vector2(-4,-4));
            text.enableAutoSizing = true; text.fontSizeMin = 22; text.fontSizeMax = 28;
        }
        status = Label("Status",paper,"",20,false); status.alignment = TextAlignmentOptions.Center;
        Stretch(status.rectTransform,Vector2.zero,new Vector2(1,0),new Vector2(62,105),new Vector2(-62,140));
        primary = Button(paper,"Primary",first,second == null ? 0 : -150,() => { if(firstAction != null) firstAction(); else Close(); });
        if(second != null) secondary = Button(paper,"Secondary",second,150,() => { if(secondAction != null) secondAction(); else Close(); });
        Resize(); Canvas.ForceUpdateCanvases(); scroll.verticalNormalizedPosition = 1;
    }
    private void Update()
    {
        Resize();
        if(status != null && string.IsNullOrEmpty(statusMessage))
            status.text = scroll != null && content.rect.height > scroll.viewport.rect.height + 2 ? "上下滑动查看更多" : "";
    }
    private void Resize()
    {
        if(paper == null) return;
        Rect available = ((RectTransform)canvas.transform).rect;
        if (settlement)
        {
            // A one-line/empty result should not occupy the full reward browser.
            // Keep readable type and buttons; longer rewards scroll in the same frame.
            float width = Mathf.Min(780f, available.width - 64f);
            float settlementHeight = Mathf.Clamp(rowsHeight + 270f, 350f, 610f);
            settlementHeight = Mathf.Min(settlementHeight, available.height - 64f);
            paper.sizeDelta = new Vector2(width, settlementHeight);
            Stretch(caption.rectTransform, new Vector2(0,1), Vector2.one, new Vector2(64,-98), new Vector2(-64,-32));
            caption.fontSize = 30;
            Stretch(scroll.viewport, Vector2.zero, Vector2.one, new Vector2(64,128), new Vector2(-64,-132));
            Stretch(status.rectTransform, Vector2.zero, new Vector2(1,0), new Vector2(56,86), new Vector2(-56,114));
            primary.GetComponent<RectTransform>().anchoredPosition = new Vector2(0,56);
            primary.GetComponent<RectTransform>().sizeDelta = new Vector2(230,58);
            return;
        }
        float height = PreferredHeight > 0 ? PreferredHeight : compact ? 450 : 820;
        paper.sizeDelta = new Vector2(Mathf.Min(compact ? 760 : 1000,available.width - 48),Mathf.Min(height,available.height - 48));
    }
    private TextMeshProUGUI Label(string name,Transform parent,string text,float size,bool bold)
    {
        var label = new GameObject(name,typeof(RectTransform),typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
        label.transform.SetParent(parent,false); label.font = font; label.text = text ?? ""; label.fontSize = size;
        label.fontStyle = bold ? FontStyles.Bold : FontStyles.Normal; label.color = new Color(.27f,.17f,.10f);
        label.richText = false; label.raycastTarget = false; label.enableWordWrapping = true;
        label.alignment = TextAlignmentOptions.MidlineLeft; return label;
    }
    private Button Button(Transform parent,string name,string text,float horizontal,Action callback)
    {
        Image image = Image(name,parent,GameContent.Load<Sprite>("UI/SummonBook/Single"));
        image.rectTransform.anchorMin = image.rectTransform.anchorMax = new Vector2(.5f,0);
        image.rectTransform.anchoredPosition = new Vector2(horizontal,70); image.rectTransform.sizeDelta = new Vector2(250,62);
        var button = image.gameObject.AddComponent<Button>(); button.targetGraphic = image; button.onClick.AddListener(()=>callback());
        var label = Label("Label",image.transform,text,26,true); label.alignment = TextAlignmentOptions.Center;
        Stretch(label.rectTransform,Vector2.zero,Vector2.one,new Vector2(12,6),new Vector2(-12,-6)); return button;
    }
    private static Image Image(string name,Transform parent,Sprite sprite)
    {
        var image = new GameObject(name,typeof(RectTransform),typeof(Image)).GetComponent<Image>();
        image.transform.SetParent(parent,false); image.sprite = sprite; return image;
    }
    private static void Stretch(RectTransform rect,Vector2 minimum,Vector2 maximum,Vector2 low = default,Vector2 high = default)
    { rect.anchorMin=minimum; rect.anchorMax=maximum; rect.offsetMin=low; rect.offsetMax=high; }
}
