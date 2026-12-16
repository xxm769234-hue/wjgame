using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class AdventureDropToast : MonoBehaviour
{
    private static AdventureDropToast instance;
    private readonly Queue<IdleAdventureRewardItemResponse> queue=new Queue<IdleAdventureRewardItemResponse>();
    private bool playing;
    private int owner;
    public static void Enqueue(IList<IdleAdventureRewardItemResponse> drops,int player)
    {
        if(drops==null||drops.Count==0) return;
        if(instance==null) instance=new GameObject("New Adventure Drops").AddComponent<AdventureDropToast>();
        if(instance.owner!=player) {instance.queue.Clear();instance.owner=player;}
        foreach(var drop in drops) instance.queue.Enqueue(drop);
        if(!instance.playing) instance.StartCoroutine(instance.Play());
    }
    private IEnumerator Play()
    {
        playing=true;
        var canvasObject=new GameObject("Drop Toast Canvas",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler)); canvasObject.transform.SetParent(transform,false);
        Canvas canvas=canvasObject.GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceOverlay;canvas.sortingOrder=30000;
        var scaler=canvasObject.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;scaler.referenceResolution=new Vector2(1920,1080);scaler.matchWidthOrHeight=.5f;
        var panel=new GameObject("Paper",typeof(RectTransform),typeof(Image),typeof(CanvasGroup));panel.transform.SetParent(canvas.transform,false);
        var rect=panel.GetComponent<RectTransform>();rect.anchorMin=rect.anchorMax=new Vector2(.5f,1);rect.pivot=new Vector2(.5f,1);rect.anchoredPosition=new Vector2(0,-34);rect.sizeDelta=new Vector2(650,132);
        var image=panel.GetComponent<Image>();image.sprite=GameContent.Load<Sprite>("UI/ApprovedUi/Panels/PaperPanel");image.raycastTarget=false;
        var group=panel.GetComponent<CanvasGroup>();group.blocksRaycasts=false;group.interactable=false;
        var icon=new GameObject("Drop Icon",typeof(RectTransform),typeof(Image)).GetComponent<Image>();icon.transform.SetParent(rect,false);
        icon.rectTransform.anchorMin=icon.rectTransform.anchorMax=new Vector2(0,.5f);icon.rectTransform.anchoredPosition=new Vector2(78,0);icon.rectTransform.sizeDelta=new Vector2(72,72);icon.preserveAspect=true;icon.raycastTarget=false;
        var label=new GameObject("Drop Name",typeof(RectTransform),typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();label.transform.SetParent(rect,false);
        foreach(var text in FindObjectsOfType<TMP_Text>(true)) if(text!=label&&text.font!=null) {label.font=text.font;break;}
        label.rectTransform.anchorMin=Vector2.zero;label.rectTransform.anchorMax=Vector2.one;label.rectTransform.offsetMin=new Vector2(135,20);label.rectTransform.offsetMax=new Vector2(-34,-20);
        label.fontSize=26;label.enableAutoSizing=true;label.fontSizeMin=18;label.fontSizeMax=26;label.color=new Color(.3f,.2f,.12f);label.alignment=TextAlignmentOptions.MidlineLeft;label.raycastTarget=false;label.richText=false;
        while(queue.Count>0)
        {
            if(BackendGameService.Instance==null||BackendGameService.Instance.PlayerId!=owner) break;
            var drop=queue.Dequeue();icon.sprite=AdventureRewardPresentation.Icon(drop);
            label.text="随机掉落 · 待领取\n"+drop.ResolvedDisplayName+" ×"+drop.quantity;
            for(float elapsed=0;elapsed<2.4f;elapsed+=Time.unscaledDeltaTime)
            {
                group.alpha=Mathf.Min(Mathf.Clamp01(elapsed/.2f),Mathf.Clamp01((2.4f-elapsed)/.3f));yield return null;
            }
        }
        Destroy(canvasObject);playing=false;queue.Clear();Destroy(gameObject);
    }
}
