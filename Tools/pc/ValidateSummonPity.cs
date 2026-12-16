using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

public static class ValidateSummonPity
{
    private const BindingFlags Flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    private static readonly List<string> Checks = new List<string>();
    private static GameObject fixture;
    [Serializable] private sealed class Profile { public string outputDirectory; }
    [Serializable] private sealed class Report { public bool passed; public bool liveAccountActions; public string[] checks; public string error; }

    public static void Run()
    {
        var scene = EditorSceneManager.OpenScene("Assets/_Project/Scenes/HomeScene.unity");
        foreach (GameObject root in scene.GetRootGameObjects()) root.SetActive(false);
        Type panelType = Type.GetType("HomePageScenePanel, WeijunGameProject", true);
        Component template = Resources.FindObjectsOfTypeAll(panelType).Cast<Component>().Single(value => value.gameObject.scene == scene
            && panelType.GetProperty("PanelType").GetValue(value).ToString() == "Lottery");
        var copy = UnityEngine.Object.Instantiate(template.gameObject); copy.SetActive(false);
        fixture = PrefabUtility.SaveAsPrefabAsset(copy, "Assets/Editor/SummonPityPanelFixture.prefab");
        UnityEngine.Object.DestroyImmediate(copy);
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
        Validate();
    }

    private static void Validate()
    {
        string output = Path.Combine(Path.GetDirectoryName(JsonUtility.FromJson<Profile>(File.ReadAllText("ProjectSettings/WindowsRelease.json")).outputDirectory), "Checks");
        var strings = new Dictionary<string, string>();
        var integers = new Dictionary<string, int?>();
        foreach (string key in new[] { "AuthToken", "SessionMode", "TokenExpiresAtUtc" })
            strings[key] = PlayerPrefs.HasKey(key) ? PlayerPrefs.GetString(key) : null;
        foreach (string key in new[] { "PlayerId", "LoginState" })
            integers[key] = PlayerPrefs.HasKey(key) ? PlayerPrefs.GetInt(key) : (int?)null;
        Exception failure = null;
        try
        {
            Type panelType = Type.GetType("HomePageScenePanel, WeijunGameProject", true);
            Type homeType = Type.GetType("HomePageUI, WeijunGameProject", true);
            var owner = new GameObject("Offline summon controller"); owner.SetActive(false);
            Component home = owner.AddComponent(homeType);
            object response = JsonUtility.FromJson(File.ReadAllText("Assets/Editor/SummonPityFixture.json"), homeType.GetNestedType("CardDrawPoolApiResponse", Flags));
            object pool = response.GetType().GetField("data", Flags).GetValue(response);
            JsonUtility.FromJsonOverwrite("{\"qualityProbabilities\":[{\"quality\":\"LEGENDARY\",\"probability\":0.005},{\"quality\":\"EPIC\",\"probability\":0.02},{\"quality\":\"EXCELLENT\",\"probability\":0.075},{\"quality\":\"FINE\",\"probability\":0.3},{\"quality\":\"COMMON\",\"probability\":0.6}]}",pool);
            homeType.GetField("serverCardDrawPool", Flags).SetValue(home, pool);
            PlayerPrefs.SetInt("PlayerId", 900003); PlayerPrefs.SetInt("LoginState", 1);
            PlayerPrefs.SetString("AuthToken", "offline-layout-fixture"); PlayerPrefs.SetString("SessionMode", "account");
            PlayerPrefs.SetString("TokenExpiresAtUtc", DateTimeOffset.UtcNow.AddHours(1).ToUnixTimeSeconds().ToString());
            Camera camera = new GameObject("Summon camera", typeof(Camera)).GetComponent<Camera>();
            camera.transform.position = new Vector3(0, 0, -1000);
            camera.orthographic = true; camera.farClipPlane = 2000;
            camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = Color.black;
            Canvas canvas = new GameObject("Summon canvas", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster)).GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace; canvas.worldCamera = camera;
            RectTransform viewport = (RectTransform)canvas.transform;
            GameObject instance = UnityEngine.Object.Instantiate(fixture, viewport); instance.SetActive(true);
            Component panel = instance.GetComponent(panelType);
            Transform page = Find(panel, "LotteryPanel");
            homeType.GetField("lotteryPanelObject", Flags).SetValue(home, instance);
            foreach (string name in new[] { "LotteryPoolPanel", "LotteryRewardConfirmPanel", "LotteryRareBroadcast" })
            {
                Transform item = panel.GetComponentsInChildren<Transform>(true).FirstOrDefault(value => value.name == name);
                if (item != null) item.gameObject.SetActive(false);
            }
            object cards = pool.GetType().GetField("cards", Flags).GetValue(pool);
            homeType.GetMethod("ConfigureLotteryPrizeRail", Flags).Invoke(home, new[] { panel.transform, cards });
            homeType.GetMethod("ConfigureSummonBook", Flags).Invoke(home, new[] { panel.transform, cards, false, null, null });
            TMP_Text status = Find(panel, "LotteryStatus").GetComponent<TMP_Text>();
            status.text = "抽奖结果待确认，请重试本次召唤";
            float expectedGlyphAspect = 0f;
            foreach (Vector2 size in new[] { new Vector2(960, 540), new Vector2(1280, 720), new Vector2(1440, 1080), new Vector2(2560, 1080) })
            {
                if (camera.targetTexture != null) { camera.targetTexture.Release(); UnityEngine.Object.DestroyImmediate(camera.targetTexture); }
                camera.targetTexture = new RenderTexture((int)size.x, (int)size.y, 24);
                camera.orthographicSize = size.y * .5f; camera.aspect = size.x / size.y;
                viewport.sizeDelta = size;
                foreach (int remaining in new[] { 7, 6, 1, 10, 100 })
                {
                    pool.GetType().GetField("pityThreshold", Flags).SetValue(pool, remaining == 100 ? 100 : 10);
                    pool.GetType().GetField("pityCount", Flags).SetValue(pool, remaining == 100 ? 0 : 10 - remaining);
                    pool.GetType().GetField("pityRemaining", Flags).SetValue(pool, remaining);
                    homeType.GetMethod("ConfigureSummonPity", Flags).Invoke(home, new object[] { page });
                    panelType.GetMethod("ApplyViewport").Invoke(panel, new object[] { new Rect(0, 0, 1, 1), Rect.zero });
                    Canvas.ForceUpdateCanvases(); camera.Render();
                    TMP_Text label = Find(panel, "LotteryPityText").GetComponent<TMP_Text>();
                    label.ForceMeshUpdate();
                    if (remaining == 7) Capture(camera, Path.Combine(output, "summon-pity-" + (int)size.x + "x" + (int)size.y + ".png"));
                    Check(label.text.Contains(">" + remaining + "</color>"), "Correct count " + remaining + " at " + size);
                    Check(label.textInfo.characterCount >= 18 && !label.isTextOverflowing, "Caption fits fully at " + size + " remaining=" + remaining
                        + " characters=" + label.textInfo.characterCount + " overflow=" + label.isTextOverflowing + " bounds=" + label.rectTransform.rect);
                    Check(!label.raycastTarget, "Caption does not intercept clicks " + size);
                    TMP_Text quality = Find(panel,"LotteryQualityProbabilities").GetComponent<TMP_Text>();
                    quality.ForceMeshUpdate();
                    Check(quality.gameObject.activeSelf && quality.text.Contains("0.5%") && quality.text.Contains("60%") && quality.text.Contains("稀有 7.5%") && quality.text.Contains("优秀 30%") && !quality.isTextOverflowing,"Five quality rates fit at " + size);
                    Rect qualityBounds = Bounds(quality.rectTransform,viewport);
                    Rect bounds = Bounds(label.rectTransform, viewport);
                    Check(!qualityBounds.Overlaps(bounds),"Quality rates avoid pity text " + size);
                    Check(!qualityBounds.Overlaps(Bounds((RectTransform)Find(panel,"Reward Scroll"),viewport)),"Quality rates avoid reward scrollbar " + size + " quality=" + qualityBounds + " track=" + Bounds((RectTransform)Find(panel,"Reward Scroll"),viewport));
                    Check(viewport.rect.Contains(bounds.min) && viewport.rect.Contains(bounds.max), "Caption stays onscreen " + size);
                    foreach (string name in new[] { "LotterySingleButton", "LotteryTenButton", "LotteryStatus", "LotteryPrizeBounds" })
                        Check(!bounds.Overlaps(Bounds((RectTransform)Find(panel, name), viewport)), "Caption avoids " + name + " at " + size);
                    float glyphAspect = GlyphAspect(label);
                    if (expectedGlyphAspect == 0f) expectedGlyphAspect = glyphAspect;
                    Check(Mathf.Abs(glyphAspect / expectedGlyphAspect - 1) < .01f, "Rendered caption glyph is not stretched " + size);
                    Transform actions = Find(panel, "LotteryActionBar");
                    Check(label.transform.parent == actions.parent && label.transform.GetSiblingIndex() < actions.GetSiblingIndex(),
                        "Caption remains in the page layer before actions and overlays " + size);
                    if (remaining == 7) Capture(camera, Path.Combine(output, "summon-pity-" + (int)size.x + "x" + (int)size.y + ".png"));
                }
            }
            pool.GetType().GetField("pityEnabled", Flags).SetValue(pool, false);
            homeType.GetMethod("ConfigureSummonPity", Flags).Invoke(home, new object[] { page });
            Check(!Find(panel, "LotteryPityText").gameObject.activeSelf, "Disabled pool hides promise");
            pool.GetType().GetField("pityEnabled", Flags).SetValue(pool, true);
            PlayerPrefs.SetInt("LoginState", 0);
            homeType.GetMethod("ConfigureSummonPity", Flags).Invoke(home, new object[] { page });
            Check(!Find(panel, "LotteryPityText").gameObject.activeSelf, "Guest mode hides promise");
        }
        catch (Exception error) { failure = error; Debug.LogException(error); }
        finally
        {
            foreach (var pair in strings) if (pair.Value == null) PlayerPrefs.DeleteKey(pair.Key); else PlayerPrefs.SetString(pair.Key, pair.Value);
            foreach (var pair in integers) if (pair.Value.HasValue) PlayerPrefs.SetInt(pair.Key, pair.Value.Value); else PlayerPrefs.DeleteKey(pair.Key);
            PlayerPrefs.Save();
        }
        File.WriteAllText(Path.Combine(output, "summon-pity-check.json"), JsonUtility.ToJson(new Report
            { passed = failure == null, checks = Checks.ToArray(), error = failure?.ToString() ?? "" }, true));
        if (failure == null) Debug.Log("[SummonPity] PASS " + Checks.Count);
        EditorApplication.Exit(failure == null ? 0 : 1);
    }

    private static Transform Find(Component root, string name) => root.GetComponentsInChildren<Transform>(true).First(value => value.name == name);
    private static void Check(bool valid, string message) { if (!valid) throw new Exception(message); Checks.Add(message); }
    private static Rect Bounds(RectTransform rectangle, Transform viewport)
    {
        var corners = new Vector3[4]; rectangle.GetWorldCorners(corners);
        Vector2 minimum = viewport.InverseTransformPoint(corners[0]), maximum = viewport.InverseTransformPoint(corners[2]);
        return Rect.MinMaxRect(minimum.x, minimum.y, maximum.x, maximum.y);
    }
    private static float GlyphAspect(TMP_Text label)
    {
        TMP_CharacterInfo character = label.textInfo.characterInfo.First(value => value.isVisible);
        Vector3[] vertices = label.textInfo.meshInfo[character.materialReferenceIndex].vertices;
        Vector3 bottom = label.transform.TransformPoint(vertices[character.vertexIndex]);
        Vector3 top = label.transform.TransformPoint(vertices[character.vertexIndex + 1]);
        Vector3 right = label.transform.TransformPoint(vertices[character.vertexIndex + 3]);
        return Vector3.Distance(bottom, right) / Vector3.Distance(bottom, top);
    }
    private static void Capture(Camera camera, string path)
    {
        RenderTexture old = RenderTexture.active; RenderTexture.active = camera.targetTexture;
        var picture = new Texture2D(camera.targetTexture.width, camera.targetTexture.height, TextureFormat.RGB24, false);
        picture.ReadPixels(new Rect(0, 0, picture.width, picture.height), 0, 0); picture.Apply();
        File.WriteAllBytes(path, picture.EncodeToPNG()); UnityEngine.Object.DestroyImmediate(picture); RenderTexture.active = old;
    }
}
