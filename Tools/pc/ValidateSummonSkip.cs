using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public static class ValidateSummonSkip
{
    internal static string Output;
    internal static TextAsset InvalidFilm;
    internal static readonly List<string> Checks = new List<string>();
    [Serializable] private sealed class Profile { public string outputDirectory; }
    [Serializable] private sealed class Report { public bool passed; public bool liveAccountActions; public string[] checks; public string error; }

    public static void Run()
    {
        Output = Path.Combine(Path.GetDirectoryName(JsonUtility.FromJson<Profile>(File.ReadAllText("ProjectSettings/WindowsRelease.json")).outputDirectory), "Checks");
        Directory.CreateDirectory(Output);
        File.WriteAllBytes("Assets/Editor/InvalidSummonFilm.bytes", new byte[12]);
        AssetDatabase.ImportAsset("Assets/Editor/InvalidSummonFilm.bytes", ImportAssetOptions.ForceSynchronousImport);
        InvalidFilm = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Editor/InvalidSummonFilm.bytes");
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        EditorSettings.enterPlayModeOptionsEnabled = true;
        EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload | EnterPlayModeOptions.DisableSceneReload;
        EditorApplication.update += Await;
        EditorApplication.isPlaying = true;
    }

    private static void Await()
    {
        if (!Application.isPlaying) return;
        EditorApplication.update -= Await;
        new GameObject("Summon skip validation").AddComponent<SummonSkipValidationRunner>().StartTests();
    }

    internal static void Check(bool valid, string message)
    {
        if (!valid) throw new Exception(message);
        Checks.Add(message);
    }

    internal static void Finish(Exception error)
    {
        File.WriteAllText(Path.Combine(Output, "summon-skip-check.json"), JsonUtility.ToJson(new Report
        { passed = error == null, checks = Checks.ToArray(), error = error?.ToString() ?? "" }, true));
        if (error != null) Debug.LogException(error);
        else Debug.Log("[SummonSkip] PASS " + Checks.Count);
        EditorApplication.Exit(error == null ? 0 : 1);
    }
}

public sealed class SummonSkipValidationRunner : MonoBehaviour
{
    private const BindingFlags Flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    private readonly Type revealType = Type.GetType("SummonRevealPlayer, WeijunGameProject", true);
    private Camera camera;
    private RectTransform viewport;
    private RectTransform panel;
    private EventSystem events;
    private int callbacks;
    private int backgroundClicks;

    public void StartTests() => StartCoroutine(Guard());

    private IEnumerator Guard()
    {
        IEnumerator routine = Verify();
        while (true)
        {
            object current;
            try { if (!routine.MoveNext()) break; current = routine.Current; }
            catch (Exception error) { ValidateSummonSkip.Finish(error); yield break; }
            yield return current;
        }
        ValidateSummonSkip.Finish(null);
    }

    private static void Check(bool valid, string message) => ValidateSummonSkip.Check(valid, message);
    private MonoBehaviour Show(string clip, Action callback = null) => (MonoBehaviour)revealType.GetMethod("Show", Flags)
        .Invoke(null, new object[] { panel, clip, callback ?? new Action(() => callbacks++) });
    private Button Skip(MonoBehaviour reveal) => reveal.transform.Find("Skip Animation").GetComponent<Button>();

    private IEnumerator Verify()
    {
        camera = new GameObject("Skip check camera", typeof(Camera)).GetComponent<Camera>();
        camera.transform.position = new Vector3(0f, 0f, -1000f);
        camera.orthographic = true;
        camera.farClipPlane = 2000f;
        camera.clearFlags = CameraClearFlags.SolidColor;
        Canvas canvas = new GameObject("Skip check canvas", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster)).GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = camera;
        viewport = (RectTransform)canvas.transform;
        panel = new GameObject("Summon panel", typeof(RectTransform)).GetComponent<RectTransform>();
        panel.SetParent(viewport, false);
        panel.sizeDelta = new Vector2(1920f, 1080f);
        var background = new GameObject("Underlying draw button", typeof(RectTransform), typeof(Image), typeof(Button));
        background.transform.SetParent(panel, false);
        var backgroundRect = (RectTransform)background.transform;
        backgroundRect.anchorMin = Vector2.zero;
        backgroundRect.anchorMax = Vector2.one;
        backgroundRect.offsetMin = backgroundRect.offsetMax = Vector2.zero;
        background.GetComponent<Button>().onClick.AddListener(() => backgroundClicks++);
        events = new GameObject("Skip check events", typeof(EventSystem)).GetComponent<EventSystem>();
        Resize(new Vector2(1280f, 720f));

        MonoBehaviour reveal = Show("Epic");
        Button skip = Skip(reveal);
        Check(skip.isActiveAndEnabled && skip.IsInteractable(), "Skip is available immediately while resources load");
        Check(skip.GetComponent<Image>().sprite == GameContent.Load<Sprite>("UI/SummonBook/Single")
            && skip.GetComponent<Image>().sprite != null && skip.GetComponent<Image>().preserveAspect,
            "Skip uses the existing summon parchment button without stretching its artwork");
        skip.onClick.Invoke();
        skip.onClick.Invoke();
        Check(callbacks == 1, "Repeated loading-stage skips deliver the existing result once");
        Check(!skip.gameObject.activeSelf, "Skip disappears immediately after completion");
        yield return new WaitForSecondsRealtime(.5f);
        Check(reveal == null, "Loading-stage skip removes the curtain");
        yield return new WaitForSecondsRealtime(.5f);
        Check(callbacks == 1 && panel.GetComponentsInChildren<RawImage>().Length == 0, "Late resource completion cannot restart playback or rewards");

        Type homeType = Type.GetType("HomePageUI, WeijunGameProject", true);
        var homeObject = new GameObject("Offline tutorial state");
        homeObject.SetActive(false);
        Component home = homeObject.AddComponent(homeType);
        foreach (string clip in new[] { "Blue", "Epic", "Legendary" })
        {
            int previous = callbacks;
            reveal = Show(clip);
            homeType.GetField("summonReveal", Flags).SetValue(home, reveal);
            Check((bool)homeType.GetProperty("IsOnboardingSummonPresentationActive").GetValue(home), "Tutorial waits during " + clip + " reveal");
            float timeout = Time.realtimeSinceStartup + 30f;
            while (reveal != null && (reveal.GetComponent<AudioSource>() == null || !reveal.GetComponent<AudioSource>().isPlaying)
                && Time.realtimeSinceStartup < timeout) yield return null;
            Check(reveal != null && reveal.GetComponent<AudioSource>().isPlaying, "Actual film and audio play: " + clip);
            AudioSource audio = reveal.GetComponent<AudioSource>();
            Texture texture = reveal.GetComponentInChildren<RawImage>().texture;
            skip = Skip(reveal);
            foreach (Vector2 size in new[] { new Vector2(960f, 540f), new Vector2(1280f, 720f), new Vector2(1440f, 1080f), new Vector2(2560f, 1080f) })
            {
                Resize(size);
                foreach (bool mobile in new[] { false, true })
                {
                    Rect safe = mobile ? new Rect(.04f, .04f, .92f, .92f) : new Rect(0f, 0f, 1f, 1f);
                    Rect capsule = mobile ? new Rect(.85f, .86f, .1f, .1f) : Rect.zero;
                    revealType.GetMethod("LayoutSkipButton", Flags).Invoke(reveal, new object[] { safe, capsule });
                    Canvas.ForceUpdateCanvases();
                    Rect bounds = Bounds((RectTransform)skip.transform);
                    Rect available = Normalized(safe);
                    Check(available.Contains(bounds.min) && available.Contains(bounds.max), "Skip stays inside safe area: " + clip + size + mobile);
                    Check(bounds.center.x > 0f && bounds.center.y > 0f, "Skip stays in upper-right corner: " + clip + size + mobile);
                    Check(!mobile || !bounds.Overlaps(Normalized(capsule)), "Skip avoids WeChat capsule: " + clip + size + mobile);
                    Check(Mathf.Abs(bounds.width / bounds.height - 164f / 64f) < .01f, "Button is not stretched: " + clip + size + mobile);
                    TMP_Text text = skip.GetComponentInChildren<TMP_Text>();
                    Check(text.text == "跳过" && text.font != null && !text.raycastTarget, "Readable label does not consume clicks");
                    Check(Mathf.Abs(text.transform.lossyScale.x / text.transform.lossyScale.y - 1f) < .01f, "Text scale stays uniform");
                    Check(TopHit(skip) == skip.gameObject, "Button receives pointer above film: " + clip + size + mobile);
                    Check(skip.GetComponent<CanvasRenderer>().GetInheritedAlpha() > .95f, "Button remains opaque during film fades");
                    if (clip == "Epic") Capture("summon-skip-" + (int)size.x + "x" + (int)size.y + (mobile ? "-safe" : ""));
                }
            }
            var pointer = new PointerEventData(events) { button = PointerEventData.InputButton.Left };
            ExecuteEvents.Execute(TopHit(skip), pointer, ExecuteEvents.pointerClickHandler);
            skip.onClick.Invoke();
            Check(callbacks == previous + 1 && !audio.isPlaying, "Pointer skip shows rewards once and stops film audio: " + clip);
            Check(backgroundClicks == 0, "Skip cannot trigger another draw underneath: " + clip);
            yield return new WaitForSecondsRealtime(.5f);
            Check(reveal == null && texture == null, "Film, texture, skip and curtain are released: " + clip);
            Check(!(bool)homeType.GetProperty("IsOnboardingSummonPresentationActive").GetValue(home), "Tutorial can continue after skip: " + clip);
        }

        int beforeNatural = callbacks;
        reveal = Show("Blue");
        float naturalDeadline = Time.realtimeSinceStartup + 40f;
        while (reveal != null && Time.realtimeSinceStartup < naturalDeadline) yield return null;
        Check(reveal == null && callbacks == beforeNatural + 1, "Natural film completion still delivers exactly one result and removes curtain");

        int beforeMissing = callbacks;
        reveal = Show("MissingOfflineFilm");
        float missingDeadline = Time.realtimeSinceStartup + 5f;
        while (reveal != null && Time.realtimeSinceStartup < missingDeadline) yield return null;
        Check(reveal == null && callbacks == beforeMissing + 1, "Unavailable film still reaches the reward page");

        reveal = Show("Blue");
        reveal.StopAllCoroutines();
        IEnumerator invalid = (IEnumerator)revealType.GetMethod("PlayFilm", Flags).Invoke(reveal, new object[] { ValidateSummonSkip.InvalidFilm, null });
        Check(!invalid.MoveNext(), "Invalid film is rejected without starting playback");
        int beforeInvalid = callbacks;
        Skip(reveal).onClick.Invoke();
        yield return new WaitForSecondsRealtime(.5f);
        Check(reveal == null && callbacks == beforeInvalid + 1, "Invalid film does not prevent skip or curtain cleanup");

        int beforeClose = callbacks;
        reveal = Show("Epic");
        reveal.gameObject.SetActive(false);
        yield return new WaitForSecondsRealtime(.5f);
        Check(reveal == null && callbacks == beforeClose, "External closure cancels presentation without reopening rewards");
        reveal = Show("Epic", () => { callbacks++; panel.gameObject.SetActive(false); });
        Skip(reveal).onClick.Invoke();
        yield return new WaitForSecondsRealtime(.5f);
        Check(reveal == null && callbacks == beforeClose + 1, "Reward callback may close the panel without restarting a coroutine");
        panel.gameObject.SetActive(true);
        Check(panel.GetComponentsInChildren<RawImage>().Length == 0 && backgroundClicks == 0, "No reveal blockers or additional draw actions remain");
    }

    private void Resize(Vector2 size)
    {
        if (camera.targetTexture != null) Destroy(camera.targetTexture);
        camera.targetTexture = new RenderTexture((int)size.x, (int)size.y, 24);
        camera.orthographicSize = size.y * .5f;
        camera.aspect = size.x / size.y;
        viewport.sizeDelta = size;
        panel.localScale = new Vector3(size.x / 1920f, size.y / 1080f, 1f);
        Canvas.ForceUpdateCanvases();
    }

    private Rect Normalized(Rect area) => new Rect(viewport.rect.min + Vector2.Scale(area.min, viewport.rect.size), Vector2.Scale(area.size, viewport.rect.size));

    private Rect Bounds(RectTransform rectangle)
    {
        var corners = new Vector3[4];
        rectangle.GetWorldCorners(corners);
        Vector2 minimum = viewport.InverseTransformPoint(corners[0]);
        Vector2 maximum = viewport.InverseTransformPoint(corners[2]);
        return Rect.MinMaxRect(minimum.x, minimum.y, maximum.x, maximum.y);
    }

    private GameObject TopHit(Button button)
    {
        RectTransform rectangle = (RectTransform)button.transform;
        var pointer = new PointerEventData(events) { position = camera.WorldToScreenPoint(rectangle.TransformPoint(rectangle.rect.center)) };
        var hits = new List<RaycastResult>();
        events.RaycastAll(pointer, hits);
        return hits.Count > 0 ? hits[0].gameObject : null;
    }

    private void Capture(string name)
    {
        camera.Render();
        RenderTexture previous = RenderTexture.active;
        RenderTexture.active = camera.targetTexture;
        var image = new Texture2D(camera.targetTexture.width, camera.targetTexture.height, TextureFormat.RGB24, false);
        image.ReadPixels(new Rect(0, 0, image.width, image.height), 0, 0);
        image.Apply();
        File.WriteAllBytes(Path.Combine(ValidateSummonSkip.Output, name + ".png"), image.EncodeToPNG());
        Destroy(image);
        RenderTexture.active = previous;
    }
}
