using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class ValidateBattleAudio
{
    private static readonly List<string> checks = new List<string>();
    private static double deadline;
    private static string output;
    private static bool hadVolume, hadEnabled;
    private static int volume, enabled;
    [Serializable] private class Profile { public string outputDirectory; }
    [Serializable] private class ClipRecord { public string output; public string sha256; public int samples; public int channels; public int sampleRate; }
    [Serializable] private class AttackRecord { public string sequence; public float masterGain; }
    [Serializable] private class Audit { public bool passed; public ClipRecord[] clips; public AttackRecord[] attacks; }
    [Serializable] private class Report { public bool passed; public int clips; public int attacks; public int additionalBossAttacks; public int additionalProtagonistAttacks; public string[] checks; public string error; }
    private static int bossAttacks, protagonistAttacks;

    public static void Run()
    {
        output = Path.Combine(Path.GetDirectoryName(JsonUtility.FromJson<Profile>(File.ReadAllText("ProjectSettings/WindowsRelease.json")).outputDirectory), "Checks");
        Directory.CreateDirectory(output);
        hadVolume = PlayerPrefs.HasKey("SoundVolume");
        hadEnabled = PlayerPrefs.HasKey("SoundEnabled");
        volume = PlayerPrefs.GetInt("SoundVolume", 100);
        enabled = PlayerPrefs.GetInt("SoundEnabled", 1);
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        try { VerifyImports(); }
        catch (Exception error) { Finish(error); return; }
        EditorSettings.enterPlayModeOptionsEnabled = true;
        EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload | EnterPlayModeOptions.DisableSceneReload;
        deadline = EditorApplication.timeSinceStartup + 60;
        EditorApplication.update += AwaitPlay;
        EditorApplication.isPlaying = true;
    }

    private static void VerifyImports()
    {
        Audit audit = JsonUtility.FromJson<Audit>(File.ReadAllText(Path.Combine(Path.GetDirectoryName(output), "audio-polish.json")));
        Check(audit.passed && audit.clips.Length == 62, "62 processed clips present");
        foreach (AttackRecord record in audit.attacks)
        {
            AssetDatabase.ImportAsset(record.sequence, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
            var imported = AssetDatabase.LoadAssetAtPath<BattleAnimationSequence>(record.sequence);
            Check(imported != null && Mathf.Abs(imported.audioMasterGain - record.masterGain) < .00001f,
                "Exact calibrated gain survived serialization: " + record.sequence + " expected=" + record.masterGain
                + " actual=" + (imported != null ? imported.audioMasterGain : -1));
        }
        using (var sha = SHA256.Create())
        foreach (ClipRecord record in audit.clips)
        {
            string hash = BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(record.output))).Replace("-", "").ToLowerInvariant();
            Check(hash == record.sha256, "Processed WAV hash: " + record.output);
            var importer = (AudioImporter)AssetImporter.GetAtPath(record.output);
            var original = importer.defaultSampleSettings;
            try
            {
                var inspection = original;
                inspection.loadType = AudioClipLoadType.DecompressOnLoad;
                inspection.compressionFormat = AudioCompressionFormat.PCM;
                importer.defaultSampleSettings = inspection;
                importer.SaveAndReimport();
            AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(record.output);
            Check(clip != null && clip.samples == record.samples && clip.channels == record.channels && clip.frequency == record.sampleRate,
                "Sample count, channels and rate preserved: " + record.output);
            clip.LoadAudioData();
            var pcm = new float[clip.samples * clip.channels];
            Check(clip.GetData(pcm, 0), "Imported PCM readable: " + clip.name);
            Check(pcm.Take(clip.channels).Concat(pcm.Skip(pcm.Length - clip.channels)).All(value => Mathf.Abs(value) < .0001f),
                "Silent endpoints: " + clip.name);
            Check(pcm.All(value => Mathf.Abs(value) < .74f), "No clipped samples: " + clip.name);
            }
            finally { importer.defaultSampleSettings = original; importer.SaveAndReimport(); }

        }
        int attacks = 0;
        foreach (string guid in AssetDatabase.FindAssets("t:BattleAnimationSequence", new[] { "Assets/_Project/Resources/BattleAnimations/Characters", "Assets/_Project/Resources/BattleAnimations/Enemies" }))
        {
            var sequence = AssetDatabase.LoadAssetAtPath<BattleAnimationSequence>(AssetDatabase.GUIDToAssetPath(guid));
            foreach (BattleAudioCue cue in sequence.audioCues ?? Array.Empty<BattleAudioCue>())
                if (cue != null && cue.IsValid) Check((AssetDatabase.GetAssetPath(cue.clip).Contains("/Polished20261203/") || AssetDatabase.GetAssetPath(cue.clip).Contains("/Protagonists20261209/")), "Processed cue: " + sequence.name);
            if (sequence.action != BattleAnimationAction.NormalAttack && sequence.action != BattleAnimationAction.SkillAttack) continue;
            if (AssetDatabase.GUIDToAssetPath(guid).Contains("/Enemies/Bosses/")) bossAttacks++;
            else if (AssetDatabase.GUIDToAssetPath(guid).Contains("/Characters/Moyuan/") || AssetDatabase.GUIDToAssetPath(guid).Contains("/Characters/Xiazhi/")) protagonistAttacks++;
            else attacks++;
            Check(sequence.audioMasterGain > .5f && sequence.audioMasterGain < 1.5f, "Calibrated complete attack: " + sequence.name);
        }
        Check(protagonistAttacks == 6,"All six protagonist attacks inspected");
        Check(attacks == 29, "All 29 attacks calibrated, including generic fallback attacks");
        Check(!AssetDatabase.IsValidFolder("Assets/_Project/Resources/BattleAnimations/Enemies/Bosses") || bossAttacks == 10,
            "All 10 additional boss attacks inspected when boss assets are present");
    }

    private static void AwaitPlay()
    {
        if (!Application.isPlaying && EditorApplication.timeSinceStartup < deadline) return;
        EditorApplication.update -= AwaitPlay;
        if (!Application.isPlaying) { Finish(new Exception("Play mode timeout")); return; }
        AudioListener.volume = 0;
        new GameObject("Audio validation", typeof(AudioListener)).AddComponent<BattleAudioValidationRunner>().StartTests();
    }

    public static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
        checks.Add(message);
    }

    public static void Finish(Exception error)
    {
        Time.timeScale = 1;
        if (hadVolume) PlayerPrefs.SetInt("SoundVolume", volume); else PlayerPrefs.DeleteKey("SoundVolume");
        if (hadEnabled) PlayerPrefs.SetInt("SoundEnabled", enabled); else PlayerPrefs.DeleteKey("SoundEnabled");
        File.WriteAllText(Path.Combine(output, "battle-audio-runtime.json"), JsonUtility.ToJson(new Report
        { passed = error == null, clips = 62, attacks = 29, additionalBossAttacks = bossAttacks, additionalProtagonistAttacks = protagonistAttacks, checks = checks.ToArray(), error = error?.ToString() ?? "" }, true));
        if (error == null) Debug.Log("[BattleAudio] PASS " + checks.Count); else Debug.LogException(error);
        EditorApplication.Exit(error == null ? 0 : 1);
    }
}

public sealed class BattleAudioValidationRunner : MonoBehaviour
{
    private static void Check(bool condition, string text) => ValidateBattleAudio.Check(condition, text);
    private static void Release(BattleAnimationAudio audio, float delta) => typeof(BattleAnimationAudio)
        .GetMethod("AdvanceReleases", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(audio, new object[] { delta });
    public void StartTests() => StartCoroutine(Drive());
    private IEnumerator Drive()
    {
        IEnumerator tests = Tests();
        while (true)
        {
            object next = null;
            bool more;
            try { more = tests.MoveNext(); if (more) next = tests.Current; }
            catch (Exception error) { ValidateBattleAudio.Finish(error); yield break; }
            if (!more) break;
            yield return next;
        }
        ValidateBattleAudio.Finish(null);
    }

    private IEnumerator Tests()
    {
        PlayerPrefs.SetInt("SoundEnabled", 1);
        PlayerPrefs.SetInt("SoundVolume", 100);
        var sword = Resources.Load<BattleAnimationSequence>("BattleAnimations/Characters/Swordsman/Swordsman_SkillAttack_01/Swordsman_SkillAttack_01");
        Check(sword.audioCues.Length == 3 && sword.audioCuesIncludeImpacts, "Sword waves preserve three authored hits");
        foreach (int fps in new[] { 15, 30, 60, 120 })
        {
            var go = new GameObject("Cue replay " + fps);
            var player = go.AddComponent<BattleAnimationAudio>();
            player.Begin(sword, sword.Duration);
            for (int repeat = 1; repeat <= 2; repeat++)
            {
                for (float t = 0; t < sword.Duration; t += 1f / fps)
                    player.Sample(BattleActorAnimation.SourceFrame(sword, t), false);
                player.Sample(sword.FrameCount, false);
                Check(player.StartedCount == 3 * repeat, "Three cues exactly once per pass at " + fps + " FPS, pass " + repeat);
            }
            DestroyImmediate(go);
        }
        var tone = AudioClip.Create("Envelope test", 96000, 1, 48000, false);
        var pcm = new float[96000];
        for (int i = 0; i < pcm.Length; i++) pcm[i] = Mathf.Sin(i * .0576f) * .05f;
        tone.SetData(pcm, 0);
        var seq = ScriptableObject.CreateInstance<BattleAnimationSequence>();
        seq.frames = new Sprite[100];
        seq.playbackDuration = 2;
        seq.action = BattleAnimationAction.NormalAttack;
        seq.audioCuesIncludeImpacts = true;
        seq.audioMasterGain = .75f;
        seq.audioCues = new[] { new BattleAudioCue { clip = tone, startFrame = 0, endFrame = 100, volume = .8f } };
        var actor = new GameObject("Runtime envelope");
        var audio = actor.AddComponent<BattleAnimationAudio>();
        audio.Begin(seq, 2);
        audio.Sample(0, false);
        AudioSource first = actor.GetComponentInChildren<AudioSource>();
        Check(first.volume == 0, "New voice begins silently");
        yield return null;
        audio.Sample(.5f, false);
        Check(first.volume > 0 && first.volume < .6f, "35 ms ramp avoids sudden onset");
        audio.Sample(5, false);
        Check(Mathf.Abs(first.volume - .6f) < .001f && first.isPlaying, "Calibrated master gain multiplies cue gain");
        float before = first.time;
        audio.Sample(25, false);
        Check(Mathf.Abs(first.time - before) < .02f, "Sync correction does not seek across waveform");
        Time.timeScale = 2;
        audio.Sample(26, false);
        Check(first.pitch > 1.8f && first.pitch <= 2.16f, "Double speed keeps bounded pitch correction");
        Time.timeScale = 1;
        BattlePlaybackClock.SetSpeed(actor, 2f);
        audio.Sample(27, false);
        Check(first.pitch > 1.8f && first.pitch <= 2.16f && Time.timeScale == 1f, "Battle-only double speed synchronizes cues without changing global time");
        BattlePlaybackClock.Release(actor);
        audio.Sample(28, false);
        Check(first.pitch > .9f && first.pitch <= 1.08f, "Leaving double speed restores cue pitch");
        audio.Sample(97, false);
        Check(first.volume > 0 && first.volume < .3f, "Natural tail fades before cue boundary");
        audio.Clear();
        Check(first.clip != null && first.isPlaying, "Interrupt retains the tail");
        float release = first.volume;
        audio.Begin(seq, 2);
        audio.Sample(0, false);
        Check(actor.GetComponentsInChildren<AudioSource>().Length == 2 && first.clip != null, "Next attack does not cut the old tail");
        audio.SetPaused(true);
        yield return new WaitForSecondsRealtime(.2f);
        Check(first.clip != null && Mathf.Abs(first.volume - release) < .001f, "Pause holds interrupted release");
        audio.SetPaused(false);
        Release(audio, .08f);
        Check(first.volume > 0 && first.volume < release, "Interrupted release fades halfway");
        Release(audio, .09f);
        Check(first.clip == null, "Voice recycled after 160 ms release");
        audio.Sample(5, false);
        PlayerPrefs.SetInt("SoundEnabled", 0);
        audio.Sample(6, false);
        foreach (AudioSource source in actor.GetComponentsInChildren<AudioSource>())
            if (source.clip != null) Check(source.mute, "Mute still works with calibration");
        PlayerPrefs.SetInt("SoundEnabled", 1);
        PlayerPrefs.SetInt("SoundVolume", 50);
        audio.Sample(7, false);
        foreach (AudioSource source in actor.GetComponentsInChildren<AudioSource>())
            if (source.clip != null) Check(Mathf.Abs(source.volume - .3f) < .001f, "User 50 percent volume multiplies calibrated gain");
        int sourceCount = actor.GetComponentsInChildren<AudioSource>().Length;
        audio.Clear();
        Release(audio, .17f);
        audio.Begin(seq, 2);
        Check(actor.GetComponentsInChildren<AudioSource>().Length == sourceCount, "Released voice pool reused");
        actor.SetActive(false);
        Check(audio.ActiveVoiceCount == 0, "Disabled actor leaves no audible voices");
        DestroyImmediate(actor);
        DestroyImmediate(seq);
        DestroyImmediate(tone);
    }
}
