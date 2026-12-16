using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Non-interactive turn title; its timing belongs to the battle clock.</summary>
public sealed class BattleRoundAnnouncement : MonoBehaviour
{
    public const float Duration = 1.05f;
    private const float ArtWidth = 2040f;
    private const float ArtHeight = 330f;
    private RectTransform host;
    private RectTransform art;
    private CanvasGroup opacity;
    private Image ornament;
    private readonly List<Image> letters = new List<Image>();
    private readonly Dictionary<string, Sprite> sprites = new Dictionary<string, Sprite>();
    private int generation;
    private int lastVersion = -1;
    private int lastStage = -1;
    private int lastRound = -1;
    public int DisplayedRound { get; private set; }
    public bool Visible => opacity != null && opacity.alpha > 0f;

    public static BattleRoundAnnouncement Create(RectTransform parent)
    {
        var obj = new GameObject("Battle Round Announcement", typeof(RectTransform), typeof(CanvasGroup));
        obj.layer = parent.gameObject.layer;
        obj.transform.SetParent(parent, false);
        var view = obj.AddComponent<BattleRoundAnnouncement>();
        view.host = parent;
        var root = (RectTransform)obj.transform;
        root.anchorMin = Vector2.zero;
        root.anchorMax = Vector2.one;
        root.offsetMin = root.offsetMax = Vector2.zero;
        view.opacity = obj.GetComponent<CanvasGroup>();
        view.opacity.blocksRaycasts = false;
        view.opacity.interactable = false;
        view.opacity.alpha = 0f;
        view.art = new GameObject("Round Art", typeof(RectTransform)).GetComponent<RectTransform>();
        view.art.SetParent(root, false);
        view.art.anchorMin = view.art.anchorMax = view.art.pivot = new Vector2(.5f, .5f);
        view.art.sizeDelta = new Vector2(ArtWidth, ArtHeight);
        view.ornament = view.MakeImage("Ornament", view.Load("Ornament"));
        view.ornament.rectTransform.sizeDelta = view.art.sizeDelta;
        return view;
    }

    public IEnumerator Play(int stage, int round, int version, Func<bool> current, Func<bool> paused)
    {
        if (current == null || !current()) yield break;
        round = Mathf.Max(1, round);
        if (lastVersion == version && lastStage == stage && lastRound == round) yield break;
        lastVersion = version;
        lastStage = stage;
        lastRound = round;
        int ticket = ++generation;
        var required = new List<string> { "Ornament", "Prefix", "Suffix1", "Suffix2" };
        foreach (char digit in round.ToString(CultureInfo.InvariantCulture))
        {
            string key = "Digit" + digit;
            if (!required.Contains(key)) required.Add(key);
        }
        foreach (string key in required)
        {
            if (Load(key) == null)
            {
                ContentRequest request = GameContent.LoadAsync<Sprite>("UI/BattleRound/" + key);
                yield return request;
                if (ticket != generation || !current()) yield break;
                sprites[key] = request.asset as Sprite;
                if (sprites[key] == null)
                {
                    Debug.LogWarning("Round artwork unavailable: " + key, this);
                    yield break;
                }
            }
        }
        if (ticket != generation || !current()) yield break;
        ornament.sprite = Load("Ornament");
        SetRound(round);
        float elapsed = 0f;
        try
        {
            while (elapsed < Duration && ticket == generation && current())
            {
                bool waiting = paused != null && paused();
                // A pause dialog must not be covered by the title. Resume at the
                // same point; neither a pause nor 2x changes the round number.
                opacity.alpha = waiting ? 0f : Mathf.Min(Mathf.Clamp01(elapsed / .16f), Mathf.Clamp01((Duration - elapsed) / .22f));
                Fit();
                yield return null;
                if (!waiting && (paused == null || !paused())) elapsed += BattlePlaybackClock.DeltaTime;
            }
        }
        finally
        {
            if (ticket == generation && opacity != null) opacity.alpha = 0f;
        }
    }

    public void Cancel()
    {
        ++generation;
        lastVersion = lastStage = lastRound = -1;
        if (opacity != null) opacity.alpha = 0f;
    }

    private void OnDisable() => Cancel();

    private void SetRound(int round)
    {
        DisplayedRound = round;
        var glyphs = new List<Sprite> { Load("Prefix") };
        foreach (char digit in round.ToString(CultureInfo.InvariantCulture)) glyphs.Add(Load("Digit" + digit));
        glyphs.Add(Load("Suffix1"));
        glyphs.Add(Load("Suffix2"));
        float width = 16f * (glyphs.Count - 1);
        foreach (Sprite glyph in glyphs) width += glyph != null ? 214f * glyph.rect.width / glyph.rect.height : 128f;
        float scale = Mathf.Min(1f, 880f / width);
        float cursor = -width * scale * .5f;
        for (int i = 0; i < glyphs.Count; i++)
        {
            if (i == letters.Count) letters.Add(MakeImage("Round Glyph " + i, null));
            Image letter = letters[i];
            letter.gameObject.SetActive(true);
            letter.sprite = glyphs[i];
            float glyphWidth = glyphs[i] != null ? 214f * glyphs[i].rect.width / glyphs[i].rect.height : 128f;
            letter.rectTransform.sizeDelta = new Vector2(glyphWidth, 214f) * scale;
            letter.rectTransform.anchoredPosition = new Vector2(cursor + glyphWidth * scale * .5f, 3f);
            cursor += (glyphWidth + 16f) * scale;
        }
        for (int i = glyphs.Count; i < letters.Count; i++) letters[i].gameObject.SetActive(false);
        Fit();
    }

    private void Fit()
    {
        if (host == null || art == null) return;
        // Convert screen-size constraints back into local space uniformly.
        // Do not inherit a nonuniformly stretched HUD or stretch the letterforms.
        Vector3 inherited = ((RectTransform)transform).lossyScale;
        float sx = Mathf.Max(.0001f, Mathf.Abs(inherited.x));
        float sy = Mathf.Max(.0001f, Mathf.Abs(inherited.y));
        float width = Mathf.Min(host.rect.width * sx * .66f, 900f * Mathf.Min(sx, sy));
        float height = host.rect.height * sy * .23f;
        float scale = Mathf.Min(width / ArtWidth, height / ArtHeight);
        art.localScale = new Vector3(scale / sx, scale / sy, 1f);
        art.anchoredPosition = Vector2.zero;
    }

    private Sprite Load(string key)
    {
        if (!sprites.TryGetValue(key, out Sprite sprite) || sprite == null)
        {
            sprite = GameContent.Load<Sprite>("UI/BattleRound/" + key);
            sprites[key] = sprite;
        }
        return sprite;
    }

    private Image MakeImage(string name, Sprite sprite)
    {
        var image = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image)).GetComponent<Image>();
        image.gameObject.layer = gameObject.layer;
        image.transform.SetParent(art, false);
        image.rectTransform.anchorMin = image.rectTransform.anchorMax = image.rectTransform.pivot = new Vector2(.5f, .5f);
        image.sprite = sprite;
        image.preserveAspect = true;
        image.raycastTarget = false;
        return image;
    }
}
