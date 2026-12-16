using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

public static class ValidateBattleRound
{
    [Serializable] private class Profile { public string outputDirectory; }
    [Serializable] private class Report { public bool passed; public bool liveAccountActions; public string[] checks; public string error; }
    private static readonly List<string> checks = new List<string>();
    internal static string Output;
    public static void Run()
    {
        Output = Path.Combine(Path.GetDirectoryName(JsonUtility.FromJson<Profile>(File.ReadAllText("ProjectSettings/WindowsRelease.json")).outputDirectory), "Checks");
        Directory.CreateDirectory(Output);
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
        new GameObject("Round validation").AddComponent<BattleRoundValidationRunner>().StartTests();
    }
    internal static void Check(bool result, string label)
    {
        if (!result) throw new Exception(label);
        checks.Add(label);
    }
    internal static void Finish(Exception error)
    {
        Time.captureDeltaTime = 0;
        File.WriteAllText(Path.Combine(Output, "battle-round-check.json"), JsonUtility.ToJson(new Report
        { passed = error == null, checks = checks.ToArray(), error = error?.ToString() ?? "" }, true));
        if (error != null) Debug.LogException(error); else Debug.Log("[BattleRound] PASS " + checks.Count);
        EditorApplication.Exit(error == null ? 0 : 1);
    }
}

public sealed class BattleRoundValidationRunner : MonoBehaviour
{
    private static void Check(bool result, string label) => ValidateBattleRound.Check(result, label);
    public void StartTests() => StartCoroutine(Run());
    private IEnumerator Run()
    {
        Time.captureDeltaTime = 1f / 60f;
        yield return null;
        Exception failure = null;
        try { Verify(); } catch (Exception error) { failure = error; }
        BattlePlaybackClock.Release(this);
        ValidateBattleRound.Finish(failure);
    }
    private void Verify()
    {
        var root = new GameObject("Round canvas", typeof(RectTransform), typeof(Canvas)).GetComponent<RectTransform>();
        var canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        root.sizeDelta = new Vector2(1280, 720);
        var camera = new GameObject("Round camera", typeof(Camera)).GetComponent<Camera>();
        camera.transform.position = new Vector3(0, 0, -1000);
        camera.orthographic = true;
        camera.farClipPlane = 2000f;
        camera.backgroundColor = new Color(.23f, .28f, .29f);
        canvas.worldCamera = camera;
        var view = BattleRoundAnnouncement.Create(root);
        int normal = Count(view.Play(1, 1, 1, () => true, () => false));
        Check(normal >= 62 && normal <= 65, "First round has bounded 1.05-second presentation");
        Check(!view.Visible, "Completion hides the banner");
        Check(Count(view.Play(1, 1, 1, () => true, () => false)) == 0, "Same round is not replayed for each action or retry");
        BattlePlaybackClock.SetSpeed(this, 2f);
        int fast = Count(view.Play(1, 2, 1, () => true, () => false));
        Check(Math.Abs(fast*2-normal) <= 2, "2x halves turn presentation duration");
        Check(Count(view.Play(2, 1, 1, () => true, () => false)) == fast, "New stage restarts from round 1");
        Check(Count(view.Play(2, 1, 2, () => true, () => false)) == fast, "New battle version restarts the same stage/round");
        bool paused = false, current = true;
        IEnumerator playback = view.Play(2, 3, 2, () => current, () => paused);
        for (int i=0; i<10; i++) Check(playback.MoveNext(), "Title advances before pause " + i);
        paused = true;
        for (int i=0; i<80; i++) Check(playback.MoveNext(), "Paused title retains remaining time " + i);
        Check(!view.Visible, "Paused title does not cover a modal dialog");
        paused = false;
        Check(playback.MoveNext() && view.Visible, "Resume restores current title");
        current = false;
        Check(!playback.MoveNext() && !view.Visible, "Invalidated stage/session immediately hides title");
        playback = view.Play(3, 12, 3, () => true, () => false);
        for (int i=0; i<10; i++) playback.MoveNext();
        view.Cancel();
        Check(!view.Visible && !playback.MoveNext(), "Explicit cancellation terminates old presentation");
        int version = 10;
        foreach (Vector2 size in new[] { new Vector2(960,540), new Vector2(1280,720), new Vector2(1440,1080), new Vector2(2560,1080), new Vector2(720,1280) })
        foreach (int round in new[] { 1, 12, 128 })
        {
            root.sizeDelta = size;
            root.localScale = new Vector3(1.13f, .89f, 1f);
            playback = view.Play(3, round, ++version, () => true, () => false);
            for (int i=0; i<10; i++) playback.MoveNext();
            Canvas.ForceUpdateCanvases();
            var art = (RectTransform)view.transform.Find("Round Art");
            Check(view.DisplayedRound == round, "Exact live round number " + round + " at " + size);
            Check(Mathf.Abs(art.lossyScale.x-art.lossyScale.y)<.0001f, "Art and lettering stay proportional at " + size);
            Check(art.anchoredPosition == Vector2.zero, "Banner stays centred at " + size);
            Image[] images = view.GetComponentsInChildren<Image>();
            Check(images.All(i => i.sprite != null && !i.raycastTarget && i.preserveAspect), "All title sprites loaded and nonblocking at " + size);
            Check(images.Length == round.ToString().Length+4, "No stale glyphs from previous number " + round);
            Check(!view.GetComponent<CanvasGroup>().blocksRaycasts, "Title group never intercepts clicks");
            if (size.x == 1280) Capture(camera, root, round);
            Check(Count(playback) < 64, "Title finishes after layout changes");
        }
        playback = view.Play(9, 999, 99, () => true, () => false);
        for (int i=0; i<10; i++) playback.MoveNext();
        view.gameObject.SetActive(false);
        Check(!view.Visible && !playback.MoveNext(), "Disabling screen cancels visible banner");
        string controller = File.ReadAllText("Assets/_Project/Scripts/IdleAdventure/Core/IdleAdventureModeController.cs");
        int begin = controller.IndexOf("backendRoundPlaybackActive = true;", StringComparison.Ordinal);
        int title = controller.IndexOf("yield return ShowRoundAnnouncement(result.Data.round_before", StringComparison.Ordinal);
        int actions = controller.IndexOf("yield return PlayBackendActions", StringComparison.Ordinal);
        Check(begin < title && title < actions, "Backend terminal-state guard covers title before actions");
        Check(controller.Contains("roundAnnouncement?.Cancel();"), "Existing exit/reset animation cancellation includes banner");
    }
    private static int Count(IEnumerator routine)
    {
        int count=0;
        while (routine.MoveNext()) { if (++count>500) throw new Exception("Unbounded title playback"); }
        return count;
    }
    private static void Capture(Camera camera, RectTransform root, int round)
    {
        camera.orthographicSize = root.rect.height * root.lossyScale.y * .5f;
        camera.targetTexture = new RenderTexture(1280,720,24);
        camera.Render();
        RenderTexture previous=RenderTexture.active;
        RenderTexture.active=camera.targetTexture;
        var picture=new Texture2D(1280,720,TextureFormat.RGB24,false);
        picture.ReadPixels(new Rect(0,0,1280,720),0,0); picture.Apply();
        File.WriteAllBytes(Path.Combine(ValidateBattleRound.Output,"round-"+round+".png"),picture.EncodeToPNG());
        RenderTexture.active=previous;
        DestroyImmediate(picture);
        var target=camera.targetTexture; camera.targetTexture=null; target.Release(); DestroyImmediate(target);
    }
}
