using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class BattleAnimationAudio : MonoBehaviour
{
    private sealed class Voice
    {
        public AudioSource source;
        public AudioClip clip;
        public float firstFrame;
        public float lastFrame;
        public float firstTime;
        public float lastTime;
        public float pitch = 1f;
        public float span;
        public bool started;
        public bool paused;
        public bool synchronized;
        public bool looping;
        public bool emphasize;
        public bool emphasized;
        public bool active;
        public bool retiring;
        public float gain;
        public float envelope;
        public float fadeElapsed;
        public float fadeStart;
    }

    private readonly List<Voice> voices = new List<Voice>();
    private BattleAnimationSequence sequence;
    private const float AttackFadeSeconds = .035f;
    private const float ReleaseFadeSeconds = .18f;
    private const float InterruptedFadeSeconds = .16f;
    private float duration;
    private float previousFrame = -1f;
    private bool samplePaused;
    private bool applicationPaused;
    private static BattleHitFeedbackProfile defaultImpact;

    public int StartedCount { get; private set; }
    public int ActiveVoiceCount => voices.FindAll(voice => voice.clip != null && voice.started
        && (voice.paused || voice.source.isPlaying)).Count;

    public void Begin(BattleAnimationSequence animation, float seconds)
    {
        Clear();
        sequence = animation;
        if (sequence == null || !sequence.IsValid) return;
        duration = Mathf.Max(.01f, seconds > 0f ? seconds : sequence.Duration);
        bool attack = sequence.action == BattleAnimationAction.NormalAttack || sequence.action == BattleAnimationAction.SkillAttack;
        bool authored = sequence.HasAudio;
        if (authored)
        {
            foreach (BattleAudioCue cue in sequence.audioCues)
            {
                if (cue == null || !cue.IsValid) continue;
                AddVoice(cue.clip, cue.startFrame, Mathf.Min(sequence.FrameCount, cue.endFrame), cue.volume, !cue.preservePitch, false, attack);
            }
            if (!attack || sequence.audioCuesIncludeImpacts) return;
        }
        if (!attack) return;
        int impacts = sequence.impactFrames?.Length ?? 0;
        HashSet<AudioClip> sustained = new HashSet<AudioClip>();
        for (int index = 0; index < Mathf.Max(attack ? 1 : 0, impacts); index++)
        {
            BattleHitFeedbackProfile profile = sequence.impactFeedback != null && index < sequence.impactFeedback.Length
                ? sequence.impactFeedback[index] : null;
            if (attack && profile == null)
            {
                if (defaultImpact == null) defaultImpact = GameContent.Load<BattleHitFeedbackProfile>("BattleAnimations/Feedback/Medium");
                profile = defaultImpact;
            }
            if (profile == null) continue;
            float impactFrame = index < impacts ? sequence.impactFrames[index] : sequence.FrameCount / 2;
            if (authored)
            {
                AddFeedbackVoice(profile.contactSounds, index, impactFrame, profile.contactGain * .45f, true);
                continue;
            }
            float windupFrame = FrameAtPlaybackTime(PlaybackTime(impactFrame) - profile.windupLead);
            AddFeedbackVoice(profile.windupSounds, index, windupFrame, attack ? .29f : .36f * .55f);
            AddFeedbackVoice(profile.contactSounds, index, impactFrame, profile.contactGain * (attack ? .78f : .55f), attack);
            AddFeedbackVoice(profile.tailSounds, index, impactFrame, .25f * .55f);
            if (profile.sustainSound != null && sustained.Add(profile.sustainSound))
            {
                float endFrame = sequence.releaseFrame > impactFrame ? sequence.releaseFrame : sequence.FrameCount;
                AddVoice(profile.sustainSound, impactFrame, endFrame, .18f * .55f, false, true);
            }
        }
    }

    public void Sample(float sourceFrame, bool paused)
    {
        samplePaused = paused;
        if (sequence == null || !sequence.IsValid) return;
        if (samplePaused || applicationPaused || Time.timeScale <= 0f)
        {
            ApplyPause(true);
            return;
        }
        float frame = Mathf.Clamp(sourceFrame, 0f, sequence.FrameCount);
        if (frame + .001f < previousFrame)
        {
            // Replay every cue after a rewind, including voices already released.
            Begin(sequence, duration);
        }
        previousFrame = frame;
        foreach (Voice voice in voices)
        {
            if (!voice.active || frame < voice.firstFrame) continue;
            if (frame >= voice.lastFrame)
            {
                Retire(voice);
                continue;
            }
            float relativeTime = Mathf.Max(0f, PlaybackTime(frame) - voice.firstTime);
            float progress = relativeTime / voice.span;
            float audioTime = voice.synchronized ? progress * voice.clip.length
                : relativeTime;
            if (voice.looping) audioTime %= Mathf.Max(.001f, voice.clip.length);
            audioTime = Mathf.Clamp(audioTime, 0f, Mathf.Max(0f, voice.clip.length - 1f / voice.clip.frequency));
            float correction = voice.synchronized && voice.started && voice.source.isPlaying
                ? Mathf.Clamp((audioTime - voice.source.time) * .5f, -.08f, .08f) : 0f;
            voice.source.pitch = Mathf.Clamp(voice.pitch * Time.timeScale * BattlePlaybackClock.Speed * (1f + correction), .01f, 3f);
            float audibleSpan = voice.looping ? voice.lastTime - voice.firstTime
                : Mathf.Min(voice.lastTime - voice.firstTime, voice.clip.length / Mathf.Max(.01f, voice.pitch));
            float fadeIn = Mathf.Min(AttackFadeSeconds, audibleSpan * .2f);
            float fadeOut = Mathf.Min(ReleaseFadeSeconds, audibleSpan * .3f);
            float envelope = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(relativeTime / Mathf.Max(.001f, fadeIn)))
                * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((audibleSpan - relativeTime) / Mathf.Max(.001f, fadeOut)));
            SetEnvelope(voice, voice.started ? envelope : 0f);
            if (!voice.started)
            {
                voice.source.time = audioTime;
                voice.source.Play();
                voice.started = true;
                StartedCount++;
            }
            else if (voice.paused)
            {
                voice.source.UnPause();
            }
            voice.paused = false;
            if (voice.emphasize && !voice.emphasized && !voice.source.mute && voice.source.volume > 0f)
            {
                SceneBackgroundMusic.EmphasizeBattleSound();
                voice.emphasized = true;
            }
        }
    }

    public void SetPaused(bool paused)
    {
        samplePaused = paused;
        ApplyPause(paused || applicationPaused || Time.timeScale <= 0f);
    }

    public void Clear()
    {
        foreach (Voice voice in voices)
        {
            if (voice.active) Retire(voice);
        }
        sequence = null;
        previousFrame = -1f;
        samplePaused = false;
    }

    private void AddFeedbackVoice(AudioClip[] clips, int index, float frame, float gain, bool emphasize = false)
    {
        if (clips == null || clips.Length == 0) return;
        AudioClip clip = clips[index % clips.Length];
        if (clip == null) return;
        float lastFrame = FrameAtPlaybackTime(PlaybackTime(frame) + clip.length);
        AddVoice(clip, frame, lastFrame, gain, false, false, emphasize);
    }

    private void AddVoice(AudioClip clip, float firstFrame, float lastFrame, float gain, bool synchronized, bool looping, bool emphasize = false)
    {
        firstFrame = Mathf.Max(0f, firstFrame);
        if (clip == null || lastFrame <= firstFrame) return;
        Voice voice = voices.Find(candidate => !candidate.active && !candidate.retiring);
        if (voice == null)
        {
            GameObject sound = new GameObject("Battle Animation Sound " + voices.Count);
            sound.transform.SetParent(transform, false);
            AudioSource source = sound.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0f;
            source.dopplerLevel = 0f;
            voice = new Voice { source = source };
            voices.Add(voice);
        }
        voice.active = true;
        voice.retiring = false;
        voice.started = false;
        voice.emphasized = false;
        voice.paused = false;
        voice.gain = Mathf.Clamp01(gain * Mathf.Max(0f, sequence.audioMasterGain));
        voice.clip = clip;
        voice.source.clip = clip;
        voice.source.loop = looping;
        voice.firstFrame = firstFrame;
        voice.lastFrame = lastFrame;
        voice.firstTime = PlaybackTime(firstFrame);
        voice.lastTime = PlaybackTime(lastFrame);
        voice.synchronized = synchronized;
        voice.looping = looping;
        voice.emphasize = emphasize;
        voice.span = Mathf.Max(.001f, voice.lastTime - voice.firstTime);
        // 节奏调整过的动画：音轨按匀速时长对齐（原速、不变调），只有画面按 frameTimes 快慢变化
        if (synchronized && sequence.audioReferenceDuration > 0f)
            voice.span = Mathf.Max(.001f, (lastFrame - firstFrame) / Mathf.Max(1, sequence.FrameCount)
                * sequence.audioReferenceDuration * duration / Mathf.Max(.01f, sequence.Duration));
        voice.pitch = synchronized ? clip.length / voice.span : 1f;
        SetEnvelope(voice, 0f);
    }

    private static void SetEnvelope(Voice voice, float envelope)
    {
        voice.envelope = Mathf.Clamp01(envelope);
        BattleAudioSettingsBridge.RegisterAudioSource(voice.source, false, voice.gain * voice.envelope);
    }

    private static void StopVoice(Voice voice)
    {
        SetEnvelope(voice, 0f);
        if (voice.source != null)
        {
            voice.source.Stop();
            voice.source.clip = null;
        }
        voice.clip = null;
        voice.active = voice.retiring = voice.started = voice.paused = false;
    }

    private static void Retire(Voice voice)
    {
        voice.active = false;
        if (voice.source == null || !voice.started || (!voice.source.isPlaying && !voice.paused) || voice.envelope <= 0f)
        {
            StopVoice(voice);
            return;
        }
        // A new action can start while this source finishes its short release.
        voice.retiring = true;
        voice.fadeElapsed = 0f;
        voice.fadeStart = voice.envelope;
    }

    private float PlaybackTime(float frame) => BattleActorAnimation.SourceTime(sequence, frame)
        * duration / Mathf.Max(.01f, sequence.Duration);

    private float FrameAtPlaybackTime(float seconds) => BattleActorAnimation.SourceFrame(sequence,
        Mathf.Clamp(seconds, 0f, duration) * sequence.Duration / duration);

    private void ApplyPause(bool paused)
    {
        foreach (Voice voice in voices)
        {
            if (!voice.started) continue;
            if (paused && !voice.paused && voice.source.isPlaying)
            {
                voice.source.Pause();
                voice.paused = true;
            }
            else if (!paused && voice.paused)
            {
                voice.source.UnPause();
                voice.paused = false;
            }
        }
    }

    private void Update()
    {
        bool paused = samplePaused || applicationPaused || Time.timeScale <= 0f;
        ApplyPause(paused);
        if (!paused) AdvanceReleases(BattlePlaybackClock.DeltaTime);
    }

    private void AdvanceReleases(float deltaTime)
    {
        foreach (Voice voice in voices)
        {
            if (!voice.retiring) continue;
            voice.fadeElapsed += Mathf.Max(0f, deltaTime);
            voice.source.pitch = Mathf.Clamp(voice.pitch * Time.timeScale * BattlePlaybackClock.Speed, .01f, 3f);
            SetEnvelope(voice, voice.fadeStart * (1f - Mathf.SmoothStep(0f, 1f, voice.fadeElapsed / InterruptedFadeSeconds)));
            if (voice.fadeElapsed >= InterruptedFadeSeconds || !voice.source.isPlaying) StopVoice(voice);
        }
    }
    private void OnApplicationPause(bool paused)
    {
        applicationPaused = paused;
        ApplyPause(paused || samplePaused || Time.timeScale <= 0f);
    }
    private void OnDisable()
    {
        Clear();
        foreach (Voice voice in voices) StopVoice(voice);
    }
    private void OnDestroy()
    {
        Clear();
        foreach (Voice voice in voices)
        {
            BattleAudioSettingsBridge.UnregisterAudioSource(voice.source);
            if (voice.source != null) Destroy(voice.source.gameObject);
        }
        voices.Clear();
    }
}
