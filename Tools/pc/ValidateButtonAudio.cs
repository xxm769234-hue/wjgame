using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public static class ValidateButtonAudio
{
    private static readonly List<string> checks = new List<string>();
    private static readonly Dictionary<string, int?> preferences = new Dictionary<string, int?>();
    private static string output;
    private static double deadline;
    [Serializable] private sealed class Profile { public string outputDirectory; }
    [Serializable] private sealed class Report { public bool passed; public string[] checks; public string error; }

    public static void Run()
    {
        output = Path.Combine(Path.GetDirectoryName(JsonUtility.FromJson<Profile>(File.ReadAllText("ProjectSettings/WindowsRelease.json")).outputDirectory), "Checks");
        foreach (string key in new[] { "MusicEnabled", "MusicVolume", "SoundEnabled", "SoundVolume", "MusicLastVolume", "SoundLastVolume" })
            preferences[key] = PlayerPrefs.HasKey(key) ? PlayerPrefs.GetInt(key) : (int?)null;
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        EditorSettings.enterPlayModeOptionsEnabled = true;
        EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload | EnterPlayModeOptions.DisableSceneReload;
        deadline = EditorApplication.timeSinceStartup + 60;
        EditorApplication.update += AwaitPlay;
        EditorApplication.isPlaying = true;
    }

    private static void AwaitPlay()
    {
        if (!Application.isPlaying && EditorApplication.timeSinceStartup < deadline) return;
        EditorApplication.update -= AwaitPlay;
        if (!Application.isPlaying) { Finish(new Exception("Play mode timeout")); return; }
        AudioListener.volume = 0;
        new GameObject("Button audio validation", typeof(AudioListener)).AddComponent<ButtonAudioValidationRunner>().StartTests();
    }

    public static void Check(bool valid, string message)
    {
        if (!valid) throw new Exception(message);
        checks.Add(message);
    }

    public static void Finish(Exception error)
    {
        Time.timeScale = 1;
        AudioListener.pause = false;
        PageTurnTransition.Cancel();
        PageTurnTransition.Enabled = true;
        PageTurnTransition.Duration = .9f;
        foreach (var preference in preferences)
            if (preference.Value.HasValue) PlayerPrefs.SetInt(preference.Key, preference.Value.Value); else PlayerPrefs.DeleteKey(preference.Key);
        PlayerPrefs.Save();
        File.WriteAllText(Path.Combine(output, "button-audio-check.json"), JsonUtility.ToJson(new Report
        { passed = error == null, checks = checks.ToArray(), error = error?.ToString() ?? "" }, true));
        if (error == null) Debug.Log("[ButtonAudio] PASS " + checks.Count); else Debug.LogException(error);
        EditorApplication.Exit(error == null ? 0 : 1);
    }
}

public sealed class ButtonAudioValidationRunner : MonoBehaviour
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private UiButtonAudio buttonAudio;
    private SceneBackgroundMusic music;
    private EventSystem events;
    private RectTransform canvas;
    private Camera renderCamera;
    private static void Check(bool condition, string message) => ValidateButtonAudio.Check(condition, message);
    private static object Invoke(object owner, string name, params object[] args) => owner.GetType().GetMethod(name, Members).Invoke(owner, args);
    private static T Get<T>(object owner, string name) => (T)owner.GetType().GetField(name, Members).GetValue(owner);
    private int Plays => Get<int>(buttonAudio, "playCount");

    public void StartTests() => StartCoroutine(Drive());

    private IEnumerator Drive()
    {
        IEnumerator routine = Tests();
        while (true)
        {
            bool more; object next = null;
            try { more = routine.MoveNext(); if (more) next = routine.Current; }
            catch (Exception error) { ValidateButtonAudio.Finish(error); yield break; }
            if (!more) break;
            yield return next;
        }
        ValidateButtonAudio.Finish(null);
    }

    private IEnumerator Tests()
    {
        foreach (string key in new[] { "MusicEnabled", "SoundEnabled" }) PlayerPrefs.SetInt(key, 1);
        foreach (string key in new[] { "MusicVolume", "SoundVolume" }) PlayerPrefs.SetInt(key, 100);
        buttonAudio = FindObjectOfType<UiButtonAudio>(); music = FindObjectOfType<SceneBackgroundMusic>();
        Check(buttonAudio != null && music != null, "Transition sound and background music initialize.");
        var clip = Resources.Load<AudioClip>(UiButtonAudio.ClipPath);
        Check(clip != null && clip.length > .7f && clip.length < .8f, "Original page-turn sound is unchanged.");
        Check(Resources.Load<AudioClip>(UiButtonAudio.PanelClipPath) == null, "Panel sound remains removed.");
        events = EventSystem.current ?? new GameObject("EventSystem", typeof(EventSystem)).GetComponent<EventSystem>();
        renderCamera = new GameObject("UI camera", typeof(Camera)).GetComponent<Camera>();
        renderCamera.transform.position = new Vector3(0, 0, -10); renderCamera.orthographic = true;
        renderCamera.orthographicSize = 360; renderCamera.aspect = 1280f / 720f;
        renderCamera.targetTexture = new RenderTexture(1280, 720, 24);
        var surface = new GameObject("Test UI", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster)).GetComponent<Canvas>();
        surface.renderMode = RenderMode.WorldSpace; surface.worldCamera = renderCamera;
        canvas = (RectTransform)surface.transform; canvas.sizeDelta = new Vector2(1280, 720);
        Invoke(music, "PlayTrack", "Home");
        var background = Get<AudioSource>(music, "musicSource");
        Button button = Button("Action", Vector2.zero); int actions = 0;
        button.onClick.AddListener(() => actions++); yield return null;
        int before = Plays;
        foreach (var kind in new[] { UiButtonSoundKind.Panel, UiButtonSoundKind.Navigation })
        {
            UiButtonSoundScope.Set(button.transform, kind);
            foreach (int pointer in new[] { -1, 7 })
            {
                int previousActions = actions; PointerClick(button, pointer);
                Check(Plays == before && actions == previousActions + 1, "No animation: silent click with working action " + kind + "/" + pointer);
            }
            Invoke(buttonAudio, "BindButtons");
            int previous = actions;
            ExecuteEvents.Execute(button.gameObject, new BaseEventData(events), ExecuteEvents.submitHandler);
            Check(Plays == before && actions == previous + 1, "No animation: keyboard action is silent " + kind);
            button.GetComponent<UiButtonAudioTarget>().PlayButtonAudio();
            UiButtonAudio.PlayClick(kind);
            Check(Plays == before, "Legacy relay and direct click calls stay silent " + kind);
        }
        Check(Mathf.Abs(background.volume - 1f) < .01f, "Clicks without animations do not duck music.");
        PageTurnTransition.Enabled = true;
        PageTurnTransition.PlayFromSnapshot(null, .15f);
        PageTurnTransition.Reveal();
        Check(Plays == before, "Missing snapshot and reveal without capture are silent.");
        PageTurnTransition.PlayFromSnapshot(Snapshot(), 0f);
        Check(!PageTurnTransition.Busy && Plays == before, "Zero-duration transition is silent.");
        PageTurnTransition.Enabled = false;
        PageTurnTransition.PlayFromSnapshot(Snapshot(), .15f);
        Check(!PageTurnTransition.Busy && Plays == before, "Disabled page animation is silent.");
        PageTurnTransition.Enabled = true;
        PageTurnTransition.PlayFromSnapshot(Snapshot(), .15f);
        PageTurnTransition.Cancel(); yield return null; yield return null;
        Check(Plays == before && !PageTurnTransition.Busy, "Canceled before the first animation frame stays silent.");
        PageTurnTransition.PlayFromSnapshot(Snapshot(), .15f);
        Check(Plays == before, "Snapshot/layout preparation does not start audio.");
        for (int i = 0; i < 3; i++) yield return null;
        Check(Plays == before + 1 && CurrentClip == clip, "Panel page-curl starts one original sound on its first animated frame.");
        var transition = Resources.FindObjectsOfTypeAll<PageTurnTransition>()[0];
        var material = Get<Material>(transition, "material");
        Check(PageTurnTransition.Busy && material.GetFloat("_Fold") != Get<float>(transition, "foldStart"), "Sound accompanies an actually moving page fold.");
        PageTurnTransition.Reveal(); PageTurnTransition.Reveal();
        yield return new WaitForSecondsRealtime(.2f);
        Check(Plays == before + 1 && !PageTurnTransition.Busy, "Repeated reveal cannot replay sound or restart a running animation.");
        yield return new WaitForSecondsRealtime(1.1f);
        Check(Mathf.Abs(background.volume - 1f) < .01f, "Music recovers after the page sound ends.");
        // Exercise the scene-load reveal path: freeze a captured page before revealing it.
        before = Plays; Invoke(transition, "ShowSnapshot", Snapshot());
        yield return new WaitForSecondsRealtime(.08f);
        Check(PageTurnTransition.Busy && Plays == before, "Captured page waiting for a scene is silent.");
        PageTurnTransition.Duration = .15f; PageTurnTransition.Reveal();
        Check(Plays == before, "Reveal waits for layout before audio.");
        for (int i = 0; i < 4; i++) yield return null;
        Check(Plays == before + 1, "Scene reveal starts exactly one synchronized page sound.");
        yield return new WaitForSecondsRealtime(.2f);
        Check(!PageTurnTransition.Busy && Plays == before + 1, "Scene reveal completes without duplicate sound.");
        before = Plays; PageTurnTransition.PlayFromSnapshot(Snapshot(), .15f);
        PageTurnTransition.Enabled = false;
        for (int i = 0; i < 3; i++) yield return null;
        Check(Plays == before && !PageTurnTransition.Busy, "Disabled during layout wait cancels without sound.");
        PageTurnTransition.Enabled = true; PlayerPrefs.SetInt("SoundEnabled", 0);
        PageTurnTransition.PlayFromSnapshot(Snapshot(), .15f);
        for (int i = 0; i < 3; i++) yield return null;
        Check(PageTurnTransition.Busy && Plays == before, "Muted game still animates pages without sound.");
        yield return new WaitForSecondsRealtime(.2f);
        PlayerPrefs.SetInt("SoundEnabled", 1); PlayerPrefs.SetInt("SoundVolume", 0);
        PageTurnTransition.PlayFromSnapshot(Snapshot(), .15f);
        for (int i = 0; i < 3; i++) yield return null;
        Check(Plays == before, "Zero volume suppresses transition audio.");
        yield return new WaitForSecondsRealtime(.2f);
        PlayerPrefs.SetInt("SoundVolume", 50); Time.timeScale = 0; AudioListener.pause = true;
        PageTurnTransition.PlayFromSnapshot(Snapshot(), .15f);
        for (int i = 0; i < 3; i++) yield return null;
        var voice = Get<AudioSource[]>(buttonAudio, "voices")[Get<int>(buttonAudio, "currentVoice")];
        Check(Plays == before + 1 && voice.ignoreListenerPause && Mathf.Approximately(voice.pitch, 1f), "Paused menu page animation retains original-speed sound.");
        yield return new WaitForSecondsRealtime(.2f);
        Check(!PageTurnTransition.Busy, "Pause does not stall page transition cleanup.");
        Time.timeScale = 1; AudioListener.pause = false; PageTurnTransition.Duration = .9f;
    }

    private Texture2D Snapshot()
    {
        var shot = new Texture2D(16, 16, TextureFormat.RGBA32, false);
        var colors = new Color[256]; for (int i = 0; i < colors.Length; i++) colors[i] = Color.white;
        shot.SetPixels(colors); shot.Apply(); return shot;
    }

    private AudioClip CurrentClip => Get<AudioSource[]>(buttonAudio, "voices")[Get<int>(buttonAudio, "currentVoice")].clip;

    private Button Button(string label, Vector2 position)
    {
        Button button = new GameObject(label, typeof(RectTransform), typeof(Image), typeof(Button)).GetComponent<Button>();
        button.transform.SetParent(canvas, false);
        ((RectTransform)button.transform).sizeDelta = new Vector2(220, 80);
        ((RectTransform)button.transform).anchoredPosition = position;
        button.targetGraphic = button.GetComponent<Image>();
        return button;
    }

    private void PointerClick(Button button, int pointerId = -1, bool drag = false, bool outside = false,
        PointerEventData.InputButton mouseButton = PointerEventData.InputButton.Left, Transform positionTarget = null)
    {
        Invoke(buttonAudio, "BindButtons");
        Canvas.ForceUpdateCanvases();
        renderCamera.Render();
        Vector2 position = RectTransformUtility.WorldToScreenPoint(renderCamera, positionTarget != null ? positionTarget.position : button.transform.position);
        var data = new PointerEventData(events) { position = position, pointerId = pointerId, button = mouseButton, eligibleForClick = !drag, dragging = drag };
        var hits = new List<RaycastResult>();
        events.RaycastAll(data, hits);
        Debug.Log("[ButtonAudioRaycast] position=" + position + " screen=" + Screen.width + "x" + Screen.height
            + " hits=" + hits.Count + " first=" + (hits.Count > 0 ? hits[0].gameObject.name : "none"));
        if (hits.Count == 0) return;
        data.pointerCurrentRaycast = hits[0];
        data.pointerPressRaycast = hits[0];
        data.pointerPress = ExecuteEvents.GetEventHandler<IPointerDownHandler>(hits[0].gameObject);
        if (data.pointerPress == null) return;
        ExecuteEvents.Execute(data.pointerPress, data, ExecuteEvents.pointerDownHandler);
        if (outside) data.pointerCurrentRaycast = new RaycastResult();
        ExecuteEvents.Execute(data.pointerPress, data, ExecuteEvents.pointerUpHandler);
        if (data.eligibleForClick && !outside && !drag)
            ExecuteEvents.Execute(data.pointerPress, data, ExecuteEvents.pointerClickHandler);
    }
}
