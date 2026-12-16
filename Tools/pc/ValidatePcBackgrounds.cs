using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

public static class ValidatePcBackgrounds
{
    private static readonly string[] Folders = { "Assets/_Project/Resources/BattleAnimations/Environment", "Assets/_Project/Resources/IdleAdventure/Backgrounds" };
    private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
    [Serializable] private sealed class Profile { public string outputDirectory; }
    [Serializable] private sealed class SequenceResult
    {
        public string path;
        public int frames;
        public int width;
        public int height;
    }
    [Serializable] private sealed class Result
    {
        public bool passed;
        public int sequences;
        public int frames;
        public int renderedFrames;
        public SequenceResult[] assets;
    }

    private static string[] SequencePaths() => AssetDatabase.FindAssets("t:BattleAnimationSequence", Folders)
        .Select(AssetDatabase.GUIDToAssetPath).OrderBy(path => path).ToArray();

    public static HashSet<string> TexturePaths()
    {
        var paths = new HashSet<string>();
        foreach (string path in SequencePaths())
        {
            BattleAnimationSequence sequence = AssetDatabase.LoadAssetAtPath<BattleAnimationSequence>(path);
            if (sequence == null || !sequence.IsValid) throw new BuildFailedException("Background sequence is missing: " + path);
            foreach (Sprite sprite in sequence.frames)
            {
                if (sprite == null) throw new BuildFailedException("Background frame is missing: " + path);
                paths.Add(AssetDatabase.GetAssetPath(sprite.texture));
            }
            sequence = null;
            EditorUtility.UnloadUnusedAssetsImmediate();
        }
        return paths;
    }

    private static string Output()
    {
        string[] arguments = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(arguments, "-background-check-output");
        string output = index >= 0 && index + 1 < arguments.Length ? arguments[index + 1]
            : Path.Combine(Path.GetDirectoryName(JsonUtility.FromJson<Profile>(File.ReadAllText("ProjectSettings/WindowsRelease.json")).outputDirectory), "Checks");
        Directory.CreateDirectory(output);
        return output;
    }

    public static void CaptureBaseline()
    {
        string output = Output();
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        BattleAnimationSequence sequence = Resources.Load<BattleAnimationSequence>("BattleAnimations/Environment/BattleBackground");
        Texture2D texture = sequence.frames[0].texture;
        File.WriteAllText(Path.Combine(output, "background-baseline.json"), JsonUtility.ToJson(new SequenceResult
        {
            path = AssetDatabase.GetAssetPath(sequence), frames = sequence.FrameCount, width = texture.width, height = texture.height
        }, true));
        Render(sequence, 0, 3840, 2160, Path.Combine(output, "background-before-3840x2160.png"));
        Debug.Log("[PCBackgrounds] Baseline " + texture.width + "x" + texture.height);
    }

    public static void Run()
    {
        string output = Output();
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var results = new List<SequenceResult>();
        int frames = 0;
        int rendered = 0;
        foreach (string path in SequencePaths())
        {
            BattleAnimationSequence sequence = AssetDatabase.LoadAssetAtPath<BattleAnimationSequence>(path);
            if (sequence == null || !sequence.IsValid || sequence.Duration <= 0f)
                throw new BuildFailedException("Background sequence is invalid: " + path);
            foreach (Sprite sprite in sequence.frames)
            {
                if (sprite == null) throw new BuildFailedException("Missing background frame: " + path);
                string texturePath = AssetDatabase.GetAssetPath(sprite.texture);
                var importer = (TextureImporter)AssetImporter.GetAtPath(texturePath);
                importer.GetSourceTextureWidthAndHeight(out int sourceWidth, out int sourceHeight);
                var settings = importer.GetPlatformTextureSettings("Standalone");
                if (settings.format != TextureImporterFormat.BC7 || settings.crunchedCompression || settings.compressionQuality < 100)
                    throw new BuildFailedException("Background requires high quality BC7: " + texturePath);
                if (sprite.texture.width != sourceWidth || sprite.texture.height != sourceHeight)
                    throw new BuildFailedException("Background was downscaled: " + texturePath + " " + sprite.texture.width + "x" + sprite.texture.height + " vs " + sourceWidth + "x" + sourceHeight);
                if (sprite.rect.xMin < 0 || sprite.rect.yMin < 0 || sprite.rect.xMax > sourceWidth || sprite.rect.yMax > sourceHeight)
                    throw new BuildFailedException("Background sprite exceeds its texture: " + texturePath);
                frames++;
            }
            results.Add(new SequenceResult { path = path, frames = sequence.FrameCount, width = sequence.frames[0].texture.width, height = sequence.frames[0].texture.height });
            if (sequence.name == "BattleBackground")
            {
                foreach (int frame in new[] { 0, sequence.FrameCount / 2, sequence.FrameCount - 1 })
                {
                    Render(sequence, frame, 1920, 1080, Path.Combine(output, "background-after-frame-" + frame + "-1920x1080.png"));
                    rendered++;
                }
                Render(sequence, 0, 3840, 2160, Path.Combine(output, "background-after-3840x2160.png"));
                rendered++;
            }
            sequence = null;
            EditorUtility.UnloadUnusedAssetsImmediate();
        }
        if (results.Count < 12 || frames < 959 || rendered != 4)
            throw new BuildFailedException("Expected battle backgrounds or rendering checks are missing.");
        File.WriteAllText(Path.Combine(output, "background-check.json"), JsonUtility.ToJson(new Result
        {
            passed = true, sequences = results.Count, frames = frames, renderedFrames = rendered, assets = results.ToArray()
        }, true));
        Debug.Log("[PCBackgrounds] PASS " + results.Count + " sequences, " + frames + " full-resolution frames, " + rendered + " renders.");
    }

    private static void Render(BattleAnimationSequence sequence, int frame, int width, int height, string path)
    {
        Canvas canvas = new GameObject("Background Check Canvas", typeof(RectTransform), typeof(Canvas)).GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        RectTransform rectangle = (RectTransform)canvas.transform;
        rectangle.sizeDelta = new Vector2(width, height);
        RawImage target = new GameObject("Battle Background", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
        target.transform.SetParent(canvas.transform, false);
        target.rectTransform.anchorMin = Vector2.zero;
        target.rectTransform.anchorMax = Vector2.one;
        target.rectTransform.offsetMin = target.rectTransform.offsetMax = Vector2.zero;
        BattleSceneAnimation animation = BattleSceneAnimation.Configure(target);
        typeof(BattleSceneAnimation).GetField("sequence", PrivateInstance).SetValue(animation, sequence);
        typeof(BattleSceneAnimation).GetField("visible", PrivateInstance).SetValue(animation, true);
        float time = sequence.frameTimes != null && sequence.frameTimes.Length == sequence.FrameCount
            ? sequence.frameTimes[frame] + .0001f : (frame + .01f) / sequence.FrameCount * sequence.Duration;
        typeof(BattleSceneAnimation).GetField("elapsed", PrivateInstance).SetValue(animation, time);
        typeof(BattleSceneAnimation).GetMethod("ApplyFrame", PrivateInstance).Invoke(animation, null);
        if (animation.CurrentFrame != frame) throw new BuildFailedException("Background playback did not select frame " + frame);
        Camera camera = new GameObject("Background Check Camera", typeof(Camera)).GetComponent<Camera>();
        camera.enabled = false;
        camera.orthographic = true;
        camera.orthographicSize = height * .5f;
        camera.aspect = (float)width / height;
        camera.transform.position = new Vector3(0, 0, -10);
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = Color.magenta;
        canvas.worldCamera = camera;
        RenderTexture render = new RenderTexture(width, height, 24);
        render.Create();
        camera.targetTexture = render;
        Canvas.ForceUpdateCanvases();
        camera.Render();
        RenderTexture previous = RenderTexture.active;
        RenderTexture.active = render;
        Texture2D image = new Texture2D(width, height, TextureFormat.RGB24, false);
        image.ReadPixels(new Rect(0, 0, width, height), 0, 0);
        image.Apply();
        File.WriteAllBytes(path, image.EncodeToPNG());
        RenderTexture.active = previous;
        camera.targetTexture = null;
        UnityEngine.Object.DestroyImmediate(image);
        render.Release();
        UnityEngine.Object.DestroyImmediate(render);
        UnityEngine.Object.DestroyImmediate(canvas.gameObject);
        UnityEngine.Object.DestroyImmediate(camera.gameObject);
    }
}
