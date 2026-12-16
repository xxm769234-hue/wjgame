using System;
using UnityEngine;
using UnityEngine.UI;

[DefaultExecutionOrder(-32000)]
[DisallowMultipleComponent]
public sealed class UiButtonAudio : MonoBehaviour
{
    public const string ClipPath = "Audio/UI/ButtonClick";
    public const string PanelClipPath = "Audio/UI/ButtonClickPanel";
    private static UiButtonAudio instance;
    private static bool quitting;
    private readonly AudioSource[] voices = new AudioSource[16];
    private Selectable[] selectables = new Selectable[64];
    private AudioClip clip;
    private int currentVoice;
    private float lastClickTime = float.NegativeInfinity;
    private int playCount;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetState()
    {
        instance = null;
        quitting = false;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Initialize()
    {
        if (instance == null && !quitting) new GameObject("UiButtonAudio").AddComponent<UiButtonAudio>();
    }

    private void Awake()
    {
        if (instance != null && instance != this) { Destroy(gameObject); return; }
        instance = this;
        DontDestroyOnLoad(gameObject);
        PageTurnTransition.Turning += PlayPageTurn;
        clip = Resources.Load<AudioClip>(ClipPath);
        for (int index = 0; index < voices.Length; index++)
        {
            AudioSource voice = gameObject.AddComponent<AudioSource>();
            voice.clip = clip;
            voice.playOnAwake = false;
            voice.loop = false;
            voice.spatialBlend = 0f;
            voice.dopplerLevel = 0f;
            voice.priority = 0;
            voice.ignoreListenerPause = true;
            voices[index] = voice;
            BattleAudioSettingsBridge.RegisterAudioSource(voice, false, 1f);
        }
        if (clip == null) Debug.LogWarning("Button audio is missing: " + ClipPath, this);
    }

    private void Update()
    {
        BindButtons();
        BalanceVoices();
    }

    private void BindButtons()
    {
        int required = Selectable.allSelectableCount;
        if (required > selectables.Length) Array.Resize(ref selectables, Mathf.NextPowerOfTwo(required));
        int count = Selectable.AllSelectablesNoAlloc(selectables);
        for (int index = 0; index < count; index++)
        {
            if (!(selectables[index] is Button button)) continue;
            if (!button.TryGetComponent(out UiButtonAudioTarget target)) target = button.gameObject.AddComponent<UiButtonAudioTarget>();
            target.CaptureSubmitState(button);
        }
        Array.Clear(selectables, 0, selectables.Length);
    }

    // Existing button relays and serialized events remain compatible, but clicks are silent.
    public static void PlayClick(UiButtonSoundKind kind = UiButtonSoundKind.Navigation) { }

    public static void PlayPageTurn()
    {
        if (!Application.isPlaying || quitting) return;
        Initialize();
        instance.Play();
    }

    private void Play()
    {
        AudioClip selected = clip;
        if (selected == null || Time.unscaledTime - lastClickTime < .06f) return;
        // Keep the page-turn tail when navigation happens in quick succession.
        int next = Array.FindIndex(voices, candidate => !candidate.isPlaying);
        if (next < 0) return;
        AudioSource voice = voices[next];
        BattleAudioSettingsBridge.RegisterAudioSource(voice, false, 1f);
        if (voice.mute || voice.volume <= 0f) return;
        lastClickTime = Time.unscaledTime;
        currentVoice = next;
        voice.clip = selected;
        voice.pitch = 1f;
        SceneBackgroundMusic.EmphasizeButtonClick(selected.length);
        voice.Play();
        BalanceVoices();
        playCount++;
    }

    private void BalanceVoices()
    {
        int count = 0;
        foreach (AudioSource voice in voices) if (voice != null && voice.isPlaying) count++;
        float gain = 1f / Mathf.Sqrt(Mathf.Max(1, count));
        foreach (AudioSource voice in voices)
            if (voice != null) BattleAudioSettingsBridge.RegisterAudioSource(voice, false, voice.isPlaying ? gain : 0f);
    }

    private void OnApplicationQuit() { quitting = true; }

    private void OnDestroy()
    {
        foreach (AudioSource voice in voices) BattleAudioSettingsBridge.UnregisterAudioSource(voice);
        if (instance == this)
        {
            PageTurnTransition.Turning -= PlayPageTurn;
            instance = null;
        }
    }
}
