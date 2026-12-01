using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class AudioPolishValidation
{
    public static readonly List<string> Checks = new List<string>();
    private static double deadline;
    public static void RunBatch()
    {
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
        AudioListener.volume = 0; // Exercise real voices without playing test tones to the user.
        new GameObject("Audio validation runner", typeof(AudioListener)).AddComponent<AudioPolishRunner>().StartTests();
    }
    public static void Check(bool success, string text)
    {
        if (!success) throw new Exception(text);
        Checks.Add(text);
    }
    public static void Finish(Exception error)
    {
        string folder = Path.GetFullPath("../../../Temp/BattleAudioPolish");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "unity-validation.json"), JsonUtility.ToJson(new Report
        { passed = error == null, checks = Checks.ToArray(), error = error == null ? "" : error.ToString() }, true));
        if (error == null) Debug.Log("[AudioPolish] PASS " + Checks.Count);
        else Debug.LogException(error);
        EditorApplication.Exit(error == null ? 0 : 1);
    }
    [Serializable] private class Report { public bool passed; public string[] checks; public string error; }
}

public sealed class AudioPolishRunner : MonoBehaviour
{
    private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    private static void Check(bool ok, string text) => AudioPolishValidation.Check(ok, text);
    public void StartTests() => StartCoroutine(Drive());
    private IEnumerator Drive()
    {
        IEnumerator tests = Tests();
        while (true)
        {
            object next = null;
            bool more;
            try { more = tests.MoveNext(); if (more) next = tests.Current; }
            catch (Exception error) { AudioPolishValidation.Finish(error); yield break; }
            if (!more) break;
            yield return next;
        }
        AudioPolishValidation.Finish(null);
    }
    private static BattleAnimationSequence Load(string path)
    {
        var sequence = Resources.Load<BattleAnimationSequence>("BattleAnimations/" + path);
        Check(sequence != null && sequence.IsValid && sequence.HasAudio, "Imported sequence: " + path);
        foreach (BattleAudioCue cue in sequence.audioCues)
        {
            Check(cue.IsValid && cue.clip.loadState == AudioDataLoadState.Loaded, "Audio imported and loaded: " + cue.clip.name);
            var samples = new float[cue.clip.samples * cue.clip.channels];
            Check(cue.clip.GetData(samples, 0), "PCM readable: " + cue.clip.name);
            Check(Mathf.Abs(samples[0]) < .0001f && Mathf.Abs(samples[samples.Length - 1]) < .0001f,
                "PCM edges at silence: " + cue.clip.name);
        }
        return sequence;
    }
    private IEnumerator Tests()
    {
        PlayerPrefs.SetInt("SoundEnabled", 1);
        PlayerPrefs.SetInt("SoundVolume", 100);
        Load("Characters/Cangqi/Cangqi_NormalAttack_01/Cangqi_NormalAttack_01");
        Load("Characters/Priest/Priest_NormalAttack_01/Priest_NormalAttack_01");
        Load("Enemies/EliteEnemies/Elite04/Elite04_Normal");
        var sword = Load("Characters/Swordsman/Swordsman_SkillAttack_01/Swordsman_SkillAttack_01");
        Check(sword.audioCues.Length == 3 && sword.audioCuesIncludeImpacts, "Three sword cues, no duplicate generic impacts");
        foreach (BattleAudioCue cue in sword.audioCues)
            Check(cue.clip == sword.audioCues[0].clip && cue.preservePitch, "Sword waves reuse the same clip at original pitch");
        foreach (int fps in new[] { 15, 30, 60, 120 })
        {
            var go = new GameObject("Three waves " + fps);
            var player = go.AddComponent<BattleAnimationAudio>();
            player.Begin(sword, sword.Duration);
            for (float t = 0; t < sword.Duration; t += 1f / fps)
                player.Sample(BattleActorAnimation.SourceFrame(sword, t), false);
            player.Sample(sword.FrameCount, false);
            Check(player.StartedCount == 3, "Exactly three sound triggers at " + fps + " FPS");
            for (float t = 0; t < sword.Duration; t += 1f / fps)
                player.Sample(BattleActorAnimation.SourceFrame(sword, t), false);
            player.Sample(sword.FrameCount, false);
            Check(player.StartedCount == 6, "Rewinding replays all three released cues at " + fps + " FPS");
            DestroyImmediate(go);
        }
        var tone = AudioClip.Create("Envelope test", 96000, 1, 48000, false);
        var samplesTone = new float[96000];
        for (int i = 0; i < samplesTone.Length; i++) samplesTone[i] = Mathf.Sin(i * .0576f) * .05f;
        tone.SetData(samplesTone, 0);
        var seq = ScriptableObject.CreateInstance<BattleAnimationSequence>();
        seq.frames = new Sprite[100];
        seq.playbackDuration = 2;
        seq.action = BattleAnimationAction.Buff;
        seq.audioCues = new[] { new BattleAudioCue { clip = tone, startFrame = 0, endFrame = 100, volume = .8f } };
        var actor = new GameObject("Envelope playback");
        var audio = actor.AddComponent<BattleAnimationAudio>();
        audio.Begin(seq, 2);
        audio.Sample(0, false);
        var first = actor.GetComponentInChildren<AudioSource>();
        Check(first.volume == 0, "Starts at zero gain");
        yield return null;
        audio.Sample(.5f, false);
        Check(first.volume > 0 && first.volume < .8f, "Short attack ramp preserves a gradual onset");
        yield return null;
        audio.Sample(5, false);
        Check(Mathf.Abs(first.volume - .8f) < .001f && first.isPlaying, "Reaches configured gain");
        float beforeSeek = first.time;
        audio.Sample(25, false);
        Check(Mathf.Abs(first.time - beforeSeek) < .02f, "Sync correction does not seek across the waveform");
        Time.timeScale = 2;
        audio.Sample(26, false);
        Check(first.pitch > 1.8f && first.pitch <= 2.16f, "Double speed uses bounded pitch correction");
        Time.timeScale = 1;
        audio.Clear();
        Check(first.clip != null && first.isPlaying, "Action end retains an audible release");
        float releaseVolume = first.volume;
        audio.Begin(seq, 2);
        audio.Sample(0, false);
        Check(actor.GetComponentsInChildren<AudioSource>().Length == 2 && first.clip != null,
            "Next action does not reuse or cut the previous voice");
        audio.SetPaused(true);
        yield return new WaitForSecondsRealtime(.16f);
        Check(first.clip != null && Mathf.Abs(first.volume - releaseVolume) < .001f, "Pause holds the releasing voice");
        audio.SetPaused(false);
        // Advance deterministically: end-of-action state must survive without a sequence.
        typeof(BattleAnimationAudio).GetMethod("AdvanceReleases", Hidden).Invoke(audio, new object[] { .06f });
        Check(first.volume > 0 && first.volume < releaseVolume, "Interrupted sound fades halfway");
        typeof(BattleAnimationAudio).GetMethod("AdvanceReleases", Hidden).Invoke(audio, new object[] { .07f });
        Check(first.clip == null, "Released voice is recycled after 120 ms");
        audio.Sample(5, false);
        PlayerPrefs.SetInt("SoundEnabled", 0);
        audio.Sample(6, false);
        foreach (AudioSource source in actor.GetComponentsInChildren<AudioSource>())
            if (source.clip != null) Check(source.mute, "Mute remains effective during the envelope");
        PlayerPrefs.SetInt("SoundEnabled", 1);
        PlayerPrefs.SetInt("SoundVolume", 50);
        audio.Sample(7, false);
        foreach (AudioSource source in actor.GetComponentsInChildren<AudioSource>())
            if (source.clip != null) Check(Mathf.Abs(source.volume - .4f) < .001f, "Volume setting multiplies the envelope");
        int sourceCount = actor.GetComponentsInChildren<AudioSource>().Length;
        audio.Clear();
        typeof(BattleAnimationAudio).GetMethod("AdvanceReleases", Hidden).Invoke(audio, new object[] { .13f });
        audio.Begin(seq, 2);
        Check(actor.GetComponentsInChildren<AudioSource>().Length == sourceCount, "Voice pool is reused after release");
        actor.SetActive(false);
        Check(audio.ActiveVoiceCount == 0, "Disabled actor leaves no playing audio");
        DestroyImmediate(actor);
        DestroyImmediate(seq);
        DestroyImmediate(tone);
    }
}
