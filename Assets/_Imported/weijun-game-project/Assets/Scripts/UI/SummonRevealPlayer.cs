using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class SummonRevealPlayer : MonoBehaviour
{
    private Texture2D texture;
    private AudioSource sound;

    private CanvasGroup curtain;
    private Button skipButton;
    private Action rewardCallback;
    private bool completed;

    public static SummonRevealPlayer Show(Transform parent, string clipName, Action showRewards)
    {
        if (parent == null || !parent.gameObject.activeInHierarchy) return null;
        var overlay = new GameObject("Summon Reveal", typeof(RectTransform), typeof(Image), typeof(CanvasGroup), typeof(SummonRevealPlayer));
        overlay.layer = parent.gameObject.layer;
        var rect = (RectTransform)overlay.transform;
        rect.SetParent(parent, false);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        overlay.GetComponent<Image>().color = Color.black;
        var reveal = overlay.GetComponent<SummonRevealPlayer>();
        reveal.curtain = overlay.GetComponent<CanvasGroup>();
        reveal.curtain.alpha = 0f;
        reveal.rewardCallback = showRewards;
        reveal.CreateSkipButton();
        reveal.StartCoroutine(reveal.Play(clipName));
        return reveal;
    }

    private void CreateSkipButton()
    {
        var control = new GameObject("Skip Animation", typeof(RectTransform), typeof(Image), typeof(Button), typeof(CanvasGroup));
        control.layer = gameObject.layer;
        control.transform.SetParent(transform, false);
        control.GetComponent<CanvasGroup>().ignoreParentGroups = true;
        var background = control.GetComponent<Image>();
        background.sprite = GameContent.Load<Sprite>("UI/SummonBook/Single");
        background.color = Color.white;
        background.preserveAspect = true;
        skipButton = control.GetComponent<Button>();
        skipButton.targetGraphic = background;
        skipButton.navigation = new Navigation { mode = Navigation.Mode.None };
        var colors = skipButton.colors;
        colors.highlightedColor = new Color(1f, .97f, .89f);
        colors.pressedColor = new Color(.86f, .77f, .62f);
        colors.fadeDuration = .08f;
        skipButton.colors = colors;
        skipButton.onClick.AddListener(CompleteReveal);
        var rectangle = (RectTransform)control.transform;
        rectangle.anchorMin = rectangle.anchorMax = rectangle.pivot = Vector2.one;
        rectangle.sizeDelta = new Vector2(164f, 64f);
        var caption = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
        caption.layer = gameObject.layer;
        caption.transform.SetParent(control.transform, false);
        var label = caption.GetComponent<TextMeshProUGUI>();
        label.font = RuntimeFontAssetProvider.Resolve();
        label.text = "跳过";
        label.fontSize = 27f;
        label.characterSpacing = 3f;
        label.color = new Color(.34f, .22f, .12f);
        label.alignment = TextAlignmentOptions.Center;
        label.raycastTarget = false;
        label.rectTransform.anchorMin = Vector2.zero;
        label.rectTransform.anchorMax = Vector2.one;
        label.rectTransform.offsetMin = label.rectTransform.offsetMax = Vector2.zero;
        ScreenSpaceTextAspect.Apply(label);
        LateUpdate();
    }

    private void LateUpdate()
    {
        if (skipButton != null && !completed)
            LayoutSkipButton(HomePageBookLayout.GetSafeArea(), WeChatPlatformBridge.GetHomeCapsule());
    }

    private void LayoutSkipButton(Rect safeArea, Rect capsule)
    {
        Canvas canvas = GetComponentInParent<Canvas>();
        var viewport = canvas != null ? (RectTransform)canvas.rootCanvas.transform : (RectTransform)transform;
        var overlay = (RectTransform)transform;
        float scale = Mathf.Min(viewport.rect.width / 1920f, viewport.rect.height / 1080f);
        if (scale <= 0f) return;
        Rect available = HomePageBookLayout.ViewportRect(viewport, safeArea);
        Vector2 size = new Vector2(164f, 64f) * scale;
        float margin = 24f * scale;
        Vector2 topRight = available.max - Vector2.one * margin;
        Rect blocked = HomePageBookLayout.ViewportRect(viewport, capsule);
        if (capsule.width > 0f && capsule.height > 0f && new Rect(topRight - size, size).Overlaps(blocked))
            topRight.y = blocked.yMin - margin;
        var rectangle = (RectTransform)skipButton.transform;
        float horizontal = overlay.TransformVector(Vector3.right).magnitude;
        float vertical = overlay.TransformVector(Vector3.up).magnitude;
        if (horizontal <= 0f || vertical <= 0f) return;
        rectangle.localScale = new Vector3(viewport.TransformVector(Vector3.right).magnitude * scale / horizontal,
            viewport.TransformVector(Vector3.up).magnitude * scale / vertical, 1f);
        rectangle.position = viewport.TransformPoint(topRight);
    }

    private void CompleteReveal()
    {
        if (completed || !isActiveAndEnabled) return;
        completed = true;
        StopAllCoroutines();
        if (sound != null) sound.Stop();
        if (skipButton != null) skipButton.gameObject.SetActive(false);
        Action callback = rewardCallback;
        rewardCallback = null;
        try
        {
            callback?.Invoke();
        }
        finally
        {
            if (this != null && isActiveAndEnabled)
            {
                transform.SetAsLastSibling();
                StartCoroutine(Dismiss());
            }
        }
    }

    private IEnumerator Dismiss()
    {
        yield return Fade(curtain.alpha, 0f, .32f);
        Destroy(gameObject);
    }

    private IEnumerator Fade(float from, float to, float duration)
    {
        for (float elapsed = 0f; elapsed < duration; elapsed += Time.unscaledDeltaTime)
        {
            curtain.alpha = Mathf.SmoothStep(from, to, elapsed / duration);
            yield return null;
        }
        curtain.alpha = to;
    }

    private IEnumerator Play(string clipName)
    {
        string path = "UI/SummonBook/Reveal/" + clipName;
        ContentRequest framesRequest = GameContent.LoadAsync<TextAsset>(path);
        ContentRequest soundRequest = GameContent.LoadAsync<AudioClip>(path + "Sound");
        yield return Fade(0f, .45f, .18f);
        yield return framesRequest;
        yield return soundRequest;
        var asset = framesRequest.asset as TextAsset;
        if (asset != null) yield return PlayFilm(asset, soundRequest.asset as AudioClip);
        CompleteReveal();
    }

    private IEnumerator PlayFilm(TextAsset asset, AudioClip audio)
    {
        byte[] bytes = asset.bytes;
        Resources.UnloadAsset(asset);
        if (bytes.Length < 12 || BitConverter.ToInt32(bytes, 0) != 0x31584653) yield break;
        int count = BitConverter.ToInt32(bytes, 4);
        int duration = BitConverter.ToInt32(bytes, 8);
        if (count <= 0 || count > (bytes.Length - 12) / 8 || duration <= 0) yield break;
        int[] offsets = new int[count + 1];
        int[] times = new int[count];
        offsets[0] = 12 + count * 8;
        for (int index = 0; index < count; index++)
        {
            times[index] = BitConverter.ToInt32(bytes, 12 + index * 8);
            int size = BitConverter.ToInt32(bytes, 16 + index * 8);
            if (size <= 0 || size > bytes.Length - offsets[index]) yield break;
            offsets[index + 1] = offsets[index] + size;
        }
        var screen = new GameObject("Film", typeof(RectTransform), typeof(RawImage));
        screen.transform.SetParent(transform, false);
        screen.transform.SetAsFirstSibling();
        screen.layer = gameObject.layer;
        var picture = screen.GetComponent<RawImage>();
        picture.raycastTarget = false;
        picture.rectTransform.anchorMin = Vector2.zero;
        picture.rectTransform.anchorMax = Vector2.one;
        picture.rectTransform.offsetMin = picture.rectTransform.offsetMax = Vector2.zero;
        texture = new Texture2D(2, 2, TextureFormat.RGB24, false);
        texture.wrapMode = TextureWrapMode.Clamp;
        picture.texture = texture;
        sound = gameObject.AddComponent<AudioSource>();
        sound.playOnAwake = false;
        sound.clip = audio;
        GameSettingsRuntime.RegisterAudioSource(sound, false, 1f);
        int displayed = -1;
        int next = 0;
        float elapsed = 0f;
        float end = Mathf.Max(duration * .001f, sound.clip != null ? sound.clip.length : 0f);
        while (elapsed < end || displayed < count - 1)
        {
            while (next + 1 < count && times[next + 1] <= elapsed * 1000f) next++;
            if (next != displayed)
            {
                byte[] frame = new byte[offsets[next + 1] - offsets[next]];
                Buffer.BlockCopy(bytes, offsets[next], frame, 0, frame.Length);
                if (!texture.LoadImage(frame, true)) break;
                if (displayed < 0)
                {
                    yield return Fade(.45f, 1f, .15f);
                    if (sound.clip != null) sound.Play();
                }
                displayed = next;
            }
            yield return null;
            elapsed += Time.unscaledDeltaTime;
        }
    }

    private void OnDisable()
    {
        completed = true;
        rewardCallback = null;
        StopAllCoroutines();
        if (sound != null) sound.Stop();
        GameSettingsRuntime.UnregisterAudioSource(sound);
        if (texture != null) Destroy(texture);
        Destroy(gameObject);
    }
}
