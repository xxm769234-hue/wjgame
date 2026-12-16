using UnityEngine;
using UnityEngine.UI;

/// <summary>Shared, readable unread/claimable marker. Never intercepts input.</summary>
public static class NotificationBadgeStyle
{
    private static Sprite sprite;
    public static void Apply(Image image, float size, bool attention = true)
    {
        if (image == null) return;
        if (sprite == null) sprite = CreateSprite();
        image.sprite = sprite;
        image.type = Image.Type.Simple;
        image.preserveAspect = true;
        image.color = attention ? Color.white : new Color(.58f,.58f,.58f,1f);
        image.raycastTarget = false;
        image.rectTransform.sizeDelta = new Vector2(size,size);
        ScreenSpaceIconAspect.Apply(image);
    }

    private static Sprite CreateSprite()
    {
        const int size=64;
        var texture = new Texture2D(size,size,TextureFormat.RGBA32,false);
        texture.name="Notification bright red";
        texture.wrapMode=TextureWrapMode.Clamp;
        texture.filterMode=FilterMode.Bilinear;
        var pixels=new Color[size*size];
        for(int y=0;y<size;y++) for(int x=0;x<size;x++)
        {
            float radius=Vector2.Distance(new Vector2(x+.5f,y+.5f),new Vector2(32,32));
            Color color=radius>29f ? new Color32(104,28,25,255) : radius>26.5f
                ? new Color32(255,235,190,255) : Color.Lerp(new Color32(226,22,43,255),new Color32(255,65,68,255),y/63f);
            color.a=Mathf.Clamp01(31f-radius);
            pixels[y*size+x]=color;
        }
        texture.SetPixels(pixels);texture.Apply(false,true);
        var result=Sprite.Create(texture,new Rect(0,0,size,size),new Vector2(.5f,.5f),100);
        result.name="Notification bright red";
        return result;
    }
}
