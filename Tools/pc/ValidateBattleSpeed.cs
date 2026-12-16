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

public static class ValidateBattleSpeed
{
    internal const BindingFlags Flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    private static readonly List<string> checks = new List<string>();
    internal static string Output;
    [Serializable] private class Profile { public string outputDirectory; }
    [Serializable] private class Report { public bool passed; public bool liveAccountActions; public string[] checks; public string error; }

    public static void Run()
    {
        Output = Path.Combine(Path.GetDirectoryName(JsonUtility.FromJson<Profile>(File.ReadAllText("ProjectSettings/WindowsRelease.json")).outputDirectory), "Checks");
        Directory.CreateDirectory(Output);
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        EditorSettings.enterPlayModeOptionsEnabled = true;
        EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload | EnterPlayModeOptions.DisableSceneReload;
        EditorApplication.update += AwaitPlay;
        EditorApplication.isPlaying = true;
    }

    private static void AwaitPlay()
    {
        if (!Application.isPlaying) return;
        EditorApplication.update -= AwaitPlay;
        new GameObject("Battle speed validation").AddComponent<BattleSpeedValidationRunner>().StartTests();
    }

    internal static void Check(bool valid, string message)
    {
        if (!valid) throw new Exception(message);
        checks.Add(message);
    }

    internal static void Finish(Exception error)
    {
        Time.captureDeltaTime = 0f;
        File.WriteAllText(Path.Combine(Output, "battle-speed-check.json"), JsonUtility.ToJson(new Report
        { passed = error == null, checks = checks.ToArray(), error = error?.ToString() ?? "" }, true));
        if (error != null) Debug.LogException(error); else Debug.Log("[BattleSpeed] PASS " + checks.Count);
        EditorApplication.Exit(error == null ? 0 : 1);
    }
}

public sealed class BattleSpeedValidationRunner : MonoBehaviour
{
    private bool paused;
    private static void Check(bool valid, string text) => ValidateBattleSpeed.Check(valid, text);
    private static object Call(object target, string name, params object[] args) => target.GetType().GetMethod(name, ValidateBattleSpeed.Flags).Invoke(target, args);
    private static void Set(object target, string name, object value) => target.GetType().GetField(name, ValidateBattleSpeed.Flags).SetValue(target, value);
    private static T Get<T>(object target, string name) => (T)target.GetType().GetField(name, ValidateBattleSpeed.Flags).GetValue(target);
    public void StartTests() => StartCoroutine(Drive());

    private IEnumerator Drive()
    {
        Time.captureDeltaTime = 1f / 60f;
        yield return null;
        Exception failure = null;
        try { Verify(); }
        catch (Exception error) { failure = error; }
        BattlePlaybackClock.Release(this);
        ValidateBattleSpeed.Finish(failure);
    }

    private void Verify()
    {
        Check(BattlePlaybackClock.Speed == 1f, "Default battle speed is 1x");
        var otherOwner = new GameObject("Other battle");
        BattlePlaybackClock.SetSpeed(otherOwner, 2f);
        BattlePlaybackClock.Release(this);
        Check(BattlePlaybackClock.Speed == 2f, "An old controller cannot release another battle's clock");
        DestroyImmediate(otherOwner);
        Check(BattlePlaybackClock.Speed == 1f, "Destroyed owner restores default speed");
        float previousScale = Time.timeScale;
        BattlePlaybackClock.SetSpeed(this, 2f);
        Check(Time.timeScale == previousScale, "Battle speed leaves global time scale unchanged");
        Check(Mathf.Approximately(BattlePlaybackClock.DeltaTime, Time.deltaTime * 2f), "Battle frame time doubles");
        var controllerObject = new GameObject("Offline controller");
        controllerObject.SetActive(false);
        var controller = controllerObject.AddComponent<IdleAdventureModeController>();
        VerifyHud(controller);
        var field = Rect("Battlefield", null);
        var sword = Actor(field, "Swordsman", true);
        var enemy = Actor(field, "Elite04", false);
        foreach (string key in new[] { "Npc_8", "Npc_1", "Swordsman", "Cangqi", "BossStaffMage", "BossWhale", "BossDragon" })
        {
            var actor = Actor(field, key, !key.StartsWith("Boss"));
            foreach (var reference in actor.Appearance.animations)
            {
                BattleAnimationSequence sequence = reference.Load();
                if (sequence == null || !sequence.IsValid) continue;
                if (sequence.action == BattleAnimationAction.NormalAttack || sequence.action == BattleAnimationAction.SkillAttack || sequence.action == BattleAnimationAction.Buff)
                {
                    int normal = Play(actor, enemy, sequence, 1f);
                    int fast = Play(actor, enemy, sequence, 2f);
                    Check(Mathf.Abs(fast * 2 - normal) <= 12, "Half-duration action and travel: " + sequence.name + " frames=" + normal + "/" + fast);
                }
                else
                {
                    BattlePlaybackClock.SetSpeed(this, 1f);
                    Call(actor, "Begin", sequence, true, null, 0f);
                    Call(actor, "Update");
                    float normal = Get<float>(actor, "elapsed");
                    BattlePlaybackClock.SetSpeed(this, 2f);
                    Call(actor, "Begin", sequence, true, null, 0f);
                    Call(actor, "Update");
                    Check(Mathf.Abs(Get<float>(actor, "elapsed") - normal * 2f) < .0001f, "Double frame advance: " + sequence.name);
                }
            }
            DestroyImmediate(actor.gameObject);
        }
        VerifyPauseAndSwitch(sword);
        VerifyPresentation(field, sword, enemy);
        VerifyControllerTiming(controller, field);
        Call(controller, "ConfigureCombatScreenVisible", true);
        Set(controller, "battlePlaybackSpeed", 2f);
        Call(controller, "ConfigureCombatScreenVisible", true);
        Check(BattlePlaybackClock.Speed == 2f, "Entering battle acquires selected speed");
        Call(controller, "ConfigureCombatScreenVisible", false);
        Check(BattlePlaybackClock.Speed == 1f && !Get<bool>(controller, "battlePresentationVisible"), "Leaving battle releases speed and visibility");
        Call(controller, "ConfigureCombatScreenVisible", true);
        Check(BattlePlaybackClock.Speed == 2f, "Next battle retains user's selection within controller lifetime");
        Call(controller, "OnDisable");
        Check(BattlePlaybackClock.Speed == 1f && Time.timeScale == previousScale, "Disable releases battle clock without changing global time");
        DestroyImmediate(controllerObject);
        DestroyImmediate(field.gameObject);
    }

    private int Play(BattleActorAnimation actor, BattleActorAnimation target, BattleAnimationSequence sequence, float speed)
    {
        BattlePlaybackClock.SetSpeed(this, speed);
        var hits = new List<int>();
        IEnumerator routine = actor.PlayAction(sequence, target, new[] { actor }, new[] { target }, 0, hits.Add, new[] { target });
        int frames = Run(routine, () => Call(actor, "Update"));
        int expected = sequence.impactFrames != null && sequence.impactFrames.Length > 0 ? sequence.impactFrames.Length : 1;
        Check(hits.Count == expected, "No missing or extra contacts at " + speed + "x: " + sequence.name + " actual=" + hits.Count + " expected=" + expected);
        for (int index = 0; index < hits.Count; index++) Check(hits[index] == index, "Ordered unique contact " + index + " at " + speed + "x: " + sequence.name);
        Check(frames < 3000, "Action completes: " + sequence.name);
        return frames;
    }

    private void VerifyPauseAndSwitch(BattleActorAnimation actor)
    {
        var sequence = actor.Appearance.Resolve(BattleAnimationAction.Idle);
        BattlePlaybackClock.SetSpeed(this, 1f);
        Call(actor, "Begin", sequence, true, null, 0f);
        Call(actor, "Update");
        float before = Get<float>(actor, "elapsed");
        BattlePlaybackClock.SetSpeed(this, 2f);
        Check(Get<float>(actor, "elapsed") == before, "Mid-action toggle does not reset elapsed animation");
        Call(actor, "Update");
        Check(Mathf.Abs(Get<float>(actor, "elapsed") - before - Time.deltaTime * 2f) < .0001f, "Mid-action toggle immediately doubles subsequent progress");
        before = Get<float>(actor, "elapsed");
        paused = true;
        Call(actor, "Update");
        Check(Get<float>(actor, "elapsed") == before, "Pause freezes actor at 2x");
        paused = false;
        Call(actor, "Update");
        Check(Get<float>(actor, "elapsed") > before && BattlePlaybackClock.Speed == 2f, "Resume preserves selected speed");
    }

    private void VerifyPresentation(RectTransform field, BattleActorAnimation sword, BattleActorAnimation enemy)
    {
        var health = Rect("Health", field).gameObject.AddComponent<BattleHealthBar>();
        health.SetPauseQuery(() => paused);
        health.Configure(BattleUnitRank.Mob, false, null);
        health.SetHealth(1, 1000, 1000);
        var numbers = field.gameObject.AddComponent<BattleDamageNumbers>();
        numbers.Bind(field, () => paused);
        var entry = new BattleDamagePlan.Entry { anchor = enemy, total = 100, kind = BattleDamageNumberKind.Damage };
        var plan = new BattleDamagePlan(numbers) { attackerAnchor = sword };
        numbers.Hit(1, plan, entry, 100, 1, true, false);
        IList counters = Get<IList>(numbers, "active");
        Check(counters.Count == 1, "Actual damage number counter created");
        object counter = counters[0];
        var shake = field.gameObject.AddComponent<BattleImpactShake>();
        shake.Bind(field, null, () => paused);
        var profile = ScriptableObject.CreateInstance<BattleHitFeedbackProfile>();
        profile.shakePixels = 4f;
        profile.shakeDuration = 1f;
        profile.sparkDuration = 1f;
        profile.sparkPixels = 10f;
        shake.Play(profile, Vector2.right);
        Set(shake, "startFrame", -1);
        var painted = enemy.GetComponent<BattleActorHitVisual>();
        painted.PlayPaintedContact(profile, Vector2.right);
        Set(painted, "paintedStartFrame", -1);
        var sceneryImage = Rect("Scenery", field).gameObject.AddComponent<Image>();
        var scenery = BattleSceneAnimation.Configure(sceneryImage);
        var preview = BattleSceneAnimation.ConfigurePreview(Rect("Preview", field).gameObject.AddComponent<Image>(), "BattleAnimations/Environment/BattleBackground");
        BattleSceneAnimation.SetBattleVisible(true, scenery);
        foreach (float speed in new[] { 1f, 2f })
        {
            BattlePlaybackClock.SetSpeed(this, speed);
            foreach (var record in new[]
            {
                new object[] { health, "activeTime", "Update" }, new object[] { counter, "age", "" },
                new object[] { shake, "elapsed", "LateUpdate" }, new object[] { painted, "paintedElapsed", "LateUpdate" },
                new object[] { scenery, "elapsed", "Update" }, new object[] { preview, "elapsed", "Update" }
            })
            {
                object component = record[0]; string member = (string)record[1];
                float before = Get<float>(component, member);
                if (component == counter) Call(numbers, "LateUpdate"); else Call(component, (string)record[2]);
                float expected = Time.deltaTime * (ReferenceEquals(component, preview) ? 1f : speed);
                Check(Mathf.Abs(Get<float>(component, member) - before - expected) < .0001f, "Presentation delta " + component.GetType().Name + " at " + speed + "x");
            }
        }
        paused = true;
        float healthBefore = Get<float>(health, "activeTime"), numberBefore = Get<float>(counter, "age");
        Call(health, "Update"); Call(numbers, "LateUpdate");
        Check(Get<float>(health, "activeTime") == healthBefore && Get<float>(counter, "age") == numberBefore, "Pause freezes health and damage numbers");
        paused = false;
        var idleImage = Rect("Unrelated portrait", field).gameObject.AddComponent<Image>();
        var idle = idleImage.gameObject.AddComponent<CharacterIdleImage>();
        var idleSequence = ScriptableObject.CreateInstance<CharacterIdleSequence>();
        Set(idleSequence, "frames", new Sprite[120]);
        Set(idle, "target", idleImage); Set(idle, "sequence", idleSequence);
        Call(idle, "Update");
        Check(Mathf.Abs(Get<float>(idle, "elapsed") - Time.unscaledDeltaTime) < .0001f, "Normal portrait keeps unscaled default playback during double-speed battle");
        idle.BattlePlayback = sword;
        float idleBefore = Get<float>(idle, "elapsed");
        Call(idle, "Update");
        Check(Mathf.Abs(Get<float>(idle, "elapsed") - idleBefore - Time.deltaTime * 2f) < .0001f, "Fallback battle idle advances at double speed");
        DestroyImmediate(idleSequence);
        BattleSceneAnimation.SetBattleVisible(false);
        DestroyImmediate(profile);
    }

    private void VerifyControllerTiming(IdleAdventureModeController controller, RectTransform field)
    {
        Set(controller, "battleStarted", true);
        int[] waits = new int[2], moves = new int[2];
        for (int index = 0; index < 2; index++)
        {
            BattlePlaybackClock.SetSpeed(this, index + 1f);
            waits[index] = Run((IEnumerator)Call(controller, "WaitForPresentationPause", 1f), null);
            moves[index] = Run((IEnumerator)Call(controller, "MoveRect", field, Vector2.zero, Vector2.one * 100f, 1f), null);
            Check(field.anchoredPosition == Vector2.one * 100f, "Fallback movement reaches exact target at " + (index + 1) + "x");
        }
        Check(Mathf.Abs(waits[0] - waits[1] * 2) <= 2 && waits[0] >= 59, "Round wait lasts half as many frames at 2x");
        Check(Mathf.Abs(moves[0] - moves[1] * 2) <= 2, "Fallback lunge duration halves at 2x");
    }

    private void VerifyHud(IdleAdventureModeController controller)
    {
        var eventSystem = new GameObject("Events", typeof(EventSystem)).GetComponent<EventSystem>();
        foreach (Vector2Int size in new[] { new Vector2Int(1280, 720), new Vector2Int(1440, 1080), new Vector2Int(1920, 1080), new Vector2Int(2560, 1080) })
        {
            var camera = new GameObject("Camera", typeof(Camera)).GetComponent<Camera>();
            camera.targetTexture = new RenderTexture(size.x, size.y, 24);
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.14f, .13f, .18f);
            var root = Rect("HUD", null);
            var canvas = root.gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = camera; canvas.planeDistance = 1f;
            var scaler = root.gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1920, 1080); scaler.matchWidthOrHeight = .5f;
            Canvas.ForceUpdateCanvases(); Call(scaler, "Handle");
            var raycaster = root.gameObject.AddComponent<GraphicRaycaster>();
            var header = Rect("Header", root);
            header.anchorMin = new Vector2(0, 1); header.anchorMax = Vector2.one; header.offsetMin = new Vector2(0, -80); header.offsetMax = Vector2.zero;
            var pause = (Button)Call(controller, "CreateButton", "Pause", header, "暂停");
            Set(controller, "pauseButton", pause); Set(controller, "pauseButtonText", pause.GetComponentInChildren<TextMeshProUGUI>());
            var title = Rect("Title", header).gameObject.AddComponent<TextMeshProUGUI>(); title.text = "第 10 关";
            var turn = Rect("Round", header).gameObject.AddComponent<TextMeshProUGUI>(); turn.text = "第 3 回合";
            Set(controller, "stageText", title); Set(controller, "turnText", turn);
            Set(controller, "battlePlaybackSpeed", 1f); Set(controller, "battlePresentationVisible", true);
            Call(controller, "ConfigureBattleTopBar", root); Call(controller, "ConfigureBattleTopBar", root);
            Button speed = Get<Button>(controller, "battleSpeedButton");
            speed.onClick.Invoke();
            Check(BattlePlaybackClock.Speed == 2f && speed.GetComponentInChildren<TextMeshProUGUI>().text == "2×", "HUD rebuilding binds exactly one toggle at " + size);
            Canvas.ForceUpdateCanvases();
            var corners = new Vector3[4]; ((RectTransform)speed.transform).GetWorldCorners(corners);
            Vector2 center = camera.WorldToScreenPoint((corners[0] + corners[2]) * .5f);
            Check(center.x > 0 && center.x < size.x && center.y > 0 && center.y < size.y, "Speed button stays on screen at " + size);
            camera.Render(); RenderTexture previous = RenderTexture.active; RenderTexture.active = camera.targetTexture;
            var picture = new Texture2D(size.x, size.y, TextureFormat.RGB24, false);
            picture.ReadPixels(new Rect(0, 0, size.x, size.y), 0, 0); picture.Apply();
            File.WriteAllBytes(Path.Combine(ValidateBattleSpeed.Output, "battle-speed-hud-" + size.x + "x" + size.y + ".png"), picture.EncodeToPNG());
            var hits = new List<RaycastResult>(); raycaster.Raycast(new PointerEventData(eventSystem) { position = center }, hits);
            Check(hits.Count > 0 && hits[0].gameObject.GetComponentInParent<Button>() == speed,
                "Speed button receives pointer without overlap at " + size + " center=" + center + " hits=" + string.Join(",", hits.ConvertAll(hit => hit.gameObject.name)));
            RenderTexture.active = previous; DestroyImmediate(picture);
            speed.onClick.Invoke(); Check(BattlePlaybackClock.Speed == 1f, "Button returns to 1x at " + size);
            DestroyImmediate(root.gameObject); DestroyImmediate(camera.targetTexture); DestroyImmediate(camera.gameObject);
        }
        DestroyImmediate(eventSystem.gameObject);
    }

    private BattleActorAnimation Actor(RectTransform parent, string key, bool friendly)
    {
        RectTransform root = Rect(key, parent);
        root.anchoredPosition = new Vector2(friendly ? -300f : 300f, 0f);
        var body = Rect("Body", root).gameObject.AddComponent<Image>();
        var actor = root.gameObject.AddComponent<BattleActorAnimation>();
        Check(actor.Bind(body, root, key, friendly, () => paused, key), "Actor binds: " + key);
        return actor;
    }

    private static RectTransform Rect(string name, Transform parent)
    {
        var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        return rect;
    }

    private static int Run(IEnumerator routine, Action tick)
    {
        var stack = new Stack<IEnumerator>(); stack.Push(routine);
        int frames = 0;
        while (stack.Count > 0)
        {
            IEnumerator current = stack.Peek();
            if (!current.MoveNext()) { (current as IDisposable)?.Dispose(); stack.Pop(); continue; }
            if (current.Current is IEnumerator nested) { stack.Push(nested); continue; }
            tick?.Invoke();
            if (++frames > 3000) throw new Exception("Animation or presentation wait did not finish");
        }
        return frames;
    }
}
