using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using TMPro;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

public static class ValidateHomeTextEdges
{
    private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
    private static readonly string[] EntryNames = { "RoleButton", "SideEquipmentButton", "FriendsButton", "SideBagButton", "BottomTaskButton", "SideShopButton", "SideSettingsButton", "BottomMailButton", "BottomNoticeButton", "BottomDailySignButton", "ActivityButton", "LotteryButton" };
    private static string output;
    private static int checks;
    private static Camera camera;
    private static Canvas canvas;
    private static RectTransform viewport;

    [Serializable] private sealed class Profile { public string outputDirectory; }
    private sealed class LabelState
    {
        public TMP_Text text;
        public Material original;
        public Color color;
        public float size;
        public FontStyles style;
        public Vector2 position;
        public Vector2 rectangleSize;
        public float outline;
        public Color outlineColor;
        public Color underlayColor;
        public bool underlay;
    }

    public static void Run()
    {
        if (!File.Exists("ProjectSettings/WindowsRelease.json")) throw new BuildFailedException("Isolated PC project required.");
        Profile profile = JsonUtility.FromJson<Profile>(File.ReadAllText("ProjectSettings/WindowsRelease.json"));
        output = Path.Combine(Path.GetDirectoryName(profile.outputDirectory), "Checks");
        Directory.CreateDirectory(output);
        var scene = EditorSceneManager.OpenScene("Assets/_Project/Scenes/HomeScene.unity");
        GameObject panels = GameObject.Find("HomePanelsCanvas");
        foreach (GameObject root in scene.GetRootGameObjects()) root.SetActive(root == panels);
        viewport = (RectTransform)panels.transform;
        canvas = panels.GetComponent<Canvas>();
        panels.GetComponent<CanvasScaler>().enabled = false;
        canvas.renderMode = RenderMode.WorldSpace;
        viewport.anchorMin = viewport.anchorMax = viewport.pivot = Vector2.zero;
        viewport.position = Vector3.zero;
        viewport.localScale = Vector3.one;
        viewport.sizeDelta = new Vector2(1920, 1080);
        RectTransform book = (RectTransform)panels.transform.Find("BookHomeCanvas");
        foreach (Transform child in viewport) child.gameObject.SetActive(child == book);
        Type homeType = Type.GetType("HomePageUI, WeijunGameProject", true);
        Component home = book.GetComponent(homeType);
        homeType.GetMethod("GetOrCreateBookHomeRoot", PrivateInstance).Invoke(home, null);
        Type viewType = Type.GetType("HomePageBookView, WeijunGameProject", true);
        Component view = book.GetComponent(viewType);
        viewType.GetMethod("CaptureReferences").Invoke(view, null);
        MethodInfo update = viewType.GetMethod("ApplyApprovedEntryIcons");
        Type layoutType = Type.GetType("HomePageBookLayout, WeijunGameProject", true);
        Component layout = book.GetComponent(layoutType);
        MethodInfo applyLayout = layoutType.GetMethod("ApplyViewportWithCapsule");
        var labels = new List<LabelState>();
        foreach (string name in EntryNames)
        {
            Button button = book.GetComponentsInChildren<Button>(true).Single(item => item.name == name);
            TMP_Text text = button.GetComponentInChildren<TMP_Text>(true);
            Material material = text.fontSharedMaterial;
            labels.Add(new LabelState { text = text, original = material, color = text.color, size = text.fontSize,
                style = text.fontStyle, position = text.rectTransform.anchoredPosition, rectangleSize = text.rectTransform.sizeDelta,
                outline = material.GetFloat(ShaderUtilities.ID_OutlineWidth), outlineColor = material.GetColor(ShaderUtilities.ID_OutlineColor),
                underlayColor = material.GetColor(ShaderUtilities.ID_UnderlayColor), underlay = material.IsKeywordEnabled("UNDERLAY_ON") });
        }
        Check(labels.Count == 12 && labels.All(label => label.underlay && label.underlayColor.maxColorComponent > 1f), "Reproduce bright white underlay on all twelve entry labels.");
        update.Invoke(view, null);
        camera = new GameObject("Home Text Edge Capture", typeof(Camera)).GetComponent<Camera>();
        camera.enabled = false;
        camera.orthographic = true;
        camera.nearClipPlane = .1f;
        camera.farClipPlane = 100f;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(.2f, .2f, .2f);
        canvas.worldCamera = camera;
        int cases = 0;
        foreach (Vector2 size in new[] { new Vector2(960, 540), new Vector2(1264, 706), new Vector2(1280, 720), new Vector2(1920, 1080), new Vector2(2560, 1080), new Vector2(1440, 1080) })
        {
            viewport.sizeDelta = size;
            applyLayout.Invoke(layout, new object[] { new Rect(0, 0, 1, 1), Rect.zero });
            foreach (LabelState label in labels) label.text.fontSharedMaterial = label.original;
            string suffix = (int)size.x + "x" + (int)size.y;
            Render("home-text-before-" + suffix);
            update.Invoke(view, null);
            foreach (LabelState label in labels)
            {
                TMP_Text text = label.text;
                Material material = text.fontSharedMaterial;
                Check(!material.IsKeywordEnabled("UNDERLAY_ON") && !material.IsKeywordEnabled("UNDERLAY_INNER"), "Entry label halo is disabled: " + text.text);
                Check(material != label.original && material.GetColor(ShaderUtilities.ID_UnderlayColor).a == 0f, "Only the label material instance changes.");
                Check(label.original.IsKeywordEnabled("UNDERLAY_ON") == label.underlay
                    && label.original.GetColor(ShaderUtilities.ID_UnderlayColor) == label.underlayColor, "Shared font preset remains unchanged.");
                Check(text.color == label.color && text.fontSize == label.size && text.fontStyle == label.style
                    && material.GetFloat(ShaderUtilities.ID_OutlineWidth) == label.outline
                    && material.GetColor(ShaderUtilities.ID_OutlineColor) == label.outlineColor, "Face, font size and dark outline remain unchanged.");
                Check(text.rectTransform.anchoredPosition == label.position && text.rectTransform.sizeDelta == label.rectangleSize, "Label layout remains unchanged.");
                update.Invoke(view, null);
                Check(text.fontSharedMaterial == material, "Repeated refresh reuses the corrected material.");
            }
            Render("home-text-after-" + suffix);
            cases++;
        }
        File.WriteAllText(Path.Combine(output, "home-text-edge-check.json"), "{\"passed\":true,\"labels\":12,\"windowSizes\":" + cases + ",\"checks\":" + checks + "}");
        Debug.Log("[HomeTextEdges] PASS " + checks + " checks, 12 labels, " + cases + " window sizes.");
    }

    private static void Render(string name)
    {
        camera.transform.position = new Vector3(viewport.rect.width * .5f, viewport.rect.height * .5f, -10f);
        camera.orthographicSize = viewport.rect.height * .5f;
        camera.aspect = viewport.rect.width / viewport.rect.height;
        RenderTexture target = new RenderTexture((int)viewport.rect.width, (int)viewport.rect.height, 24);
        target.Create();
        camera.targetTexture = target;
        foreach (TMP_Text text in viewport.GetComponentsInChildren<TMP_Text>()) text.ForceMeshUpdate();
        Canvas.ForceUpdateCanvases();
        camera.Render();
        RenderTexture.active = target;
        Texture2D image = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
        image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
        image.Apply();
        File.WriteAllBytes(Path.Combine(output, name + ".png"), image.EncodeToPNG());
        RenderTexture.active = null;
        camera.targetTexture = null;
        UnityEngine.Object.DestroyImmediate(image);
        target.Release();
        UnityEngine.Object.DestroyImmediate(target);
    }

    private static void Check(bool condition, string message)
    {
        checks++;
        if (!condition) throw new BuildFailedException(message);
    }
}
