using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Editor-only regression check for the targeted decorative UI rectangles.
// It does not enter play mode, log in, or save scene changes.
public static class ValidateUiBackplates
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private static int checks;
    private static int renders;
    private static readonly string[] DecorativeNames =
    {
        "TaskPanelShadow", "EquipmentPanelShadow", "RolePanelShadow", "ProfilePanelShadow",
        "BookAvatarShadow", "LotteryPanelShadow", "LotteryMachineShadow", "PrizeShadow",
        "SignPanelShadow", "SignCardShadow", "SystemMailPanelShadow", "RechargePanelShadow",
        "TopMetricShadow", "TopPlusButtonShadow", "AvatarFrameShadow", "TopStatBoxShadow",
        "LeftContentPanelShadow"
    };

    private static readonly string[] FunctionalOverlayNames =
    {
        "Dimmer", "Overlay", "InventoryInputBlocker", "ShopDetailBlocker", "CoinShopHistoryBlocker",
        "LotteryRewardConfirmPanel", "RoleEquipmentOverlay", "RoleGrowthOverlay", "FriendSearchOverlay",
        "FriendRequestsOverlay", "SignMakeupConfirmation"
    };

    public static void Run()
    {
        var profile = JsonUtility.FromJson<ReleaseProfile>(File.ReadAllText("ProjectSettings/WindowsRelease.json"));
        string output = Path.Combine(Path.GetDirectoryName(profile.outputDirectory), "Checks");
        Directory.CreateDirectory(output);
        Scene scene = EditorSceneManager.OpenScene("Assets/_Project/Scenes/HomeScene.unity", OpenSceneMode.Single);
        Type homeType = Type.GetType("HomePageUI, WeijunGameProject", true);
        GameObject canvas = GameObject.Find("HomePanelsCanvas");
        Component home = canvas.GetComponentInChildren(homeType, true);
        Type panelType = Type.GetType("HomePageScenePanel, WeijunGameProject", true);
        Component[] panels = canvas.GetComponentsInChildren(panelType, true);
        Image[] decorations = canvas.GetComponentsInChildren<Image>(true).Where(image =>
            DecorativeNames.Contains(image.name) || image.name.StartsWith("TaskRowShadow", StringComparison.Ordinal)).ToArray();
        Check(decorations.Length == 9, "Nine authored homepage rectangles are covered.");
        RectTransform viewport = SetCanvas(canvas.GetComponent<Canvas>(), 1920, 1080);
        foreach (GameObject root in scene.GetRootGameObjects()) root.SetActive(root == canvas);
        string[] captures = { "TaskScenePanel", "EquipmentScenePanel", "AccountProfileScenePanel" };
        foreach (string name in captures)
        {
            Component panel = panels.Single(item => item.name == name);
            foreach (Transform child in viewport) child.gameObject.SetActive(child == panel.transform);
            panelType.GetMethod("ApplyViewport").Invoke(panel, new object[] { new Rect(0, 0, 1, 1), Rect.zero });
            Render(viewport, Path.Combine(output, name + "-before.png"));
        }
        var overlays = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<Image>(true))
            .Where(image => FunctionalOverlayNames.Contains(image.name))
            .Select(image => new { image, image.enabled, image.raycastTarget, image.color }).ToArray();
        foreach (Component panel in panels)
            homeType.GetMethod("ConfigurePanelPresentation", Private).Invoke(home, new object[] { panel });
        Type bookType = Type.GetType("HomePageBookView, WeijunGameProject", true);
        Component book = canvas.GetComponentInChildren(bookType, true);
        bookType.GetMethod("CaptureReferences").Invoke(book, null);
        homeType.GetMethod("BindBookView", Private).Invoke(home, new object[] { book });
        int decorative = decorations.Length;
        foreach (Image image in decorations) CheckHidden(image);
        foreach (var state in overlays)
            Check(state.image.enabled == state.enabled && state.image.raycastTarget == state.raycastTarget && state.image.color == state.color,
                "Functional overlay is unchanged: " + state.image.name);
        foreach (string name in captures)
        {
            Component panel = panels.Single(item => item.name == name);
            foreach (Transform child in viewport) child.gameObject.SetActive(child == panel.transform);
            for (int pass = 0; pass < 2; pass++)
            {
                panel.gameObject.SetActive(false);
                panelType.GetMethod("SetVisible").Invoke(panel, new object[] { true });
                homeType.GetMethod("ConfigurePanelPresentation", Private).Invoke(home, new object[] { panel });
            }
            foreach (Image image in decorations) CheckHidden(image);
            Render(viewport, Path.Combine(output, name + "-after.png"));
        }
        // Exercise the real factory used by legacy generated layouts, including reactivation.
        GameObject generated = new GameObject("Generated UI", typeof(RectTransform));
        foreach (string name in DecorativeNames.Concat(new[] { "TaskRowShadow_27", "RechargeProductShadow3" }))
        {
            Image image = (Image)homeType.GetMethod("CreateImage", Private).Invoke(home,
                new object[] { name, generated.transform, new Color(.12f, .08f, .04f, .4f) });
            image.gameObject.SetActive(false);
            image.gameObject.SetActive(true);
            CheckHidden(image);
            decorative++;
        }
        UnityEngine.Object.DestroyImmediate(generated);

        Scene launch = EditorSceneManager.OpenScene("Assets/_Project/Scenes/Launch.unity", OpenSceneMode.Single);
        InputField[] inputs = launch.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<InputField>(true)).ToArray();
        Check(inputs.Length == 3, "Three authored login inputs exist.");
        foreach (InputField field in inputs)
        {
            Type styleType = Type.GetType("LoginCanvasStyle, WeijunGameProject", true);
            styleType.GetMethod("ApplyDialogInput", BindingFlags.Static | BindingFlags.Public).Invoke(null, new object[] { field });
            Transform shadow = field.transform.parent.Find(field.name + "Shadow");
            Check(shadow != null && !shadow.gameObject.activeSelf, "Existing login skin hides its input shadow: " + field.name);
            Check(field.targetGraphic.enabled && field.targetGraphic.raycastTarget && field.textComponent != null,
                "Input surface and text remain usable: " + field.name);
            decorative++;
        }

        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        GameObject announcementPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/UI/AnnouncementPanel.prefab");
        GameObject announcement = announcementPrefab == null ? null : UnityEngine.Object.Instantiate(announcementPrefab);
        Check(announcement != null, "Authored announcement prefab exists.");
        {
            Component view = announcement.GetComponent("AnnouncementPanelView");
            MethodInfo apply = view.GetType().GetMethod("ApplyPaperPresentation", BindingFlags.Instance | BindingFlags.NonPublic);
            // Both normal fallback and the authored-content early-return path must clear rectangles.
            for (int pass = 0; pass < 2; pass++)
            {
                if (pass == 1) view.GetType().GetField("announcementContentRoot", Private).SetValue(view, announcement.transform);
                foreach (string name in new[] { "PaperShadow", "ConfirmShadow" })
                {
                    Image image = FindImage(announcement.transform, name);
                    Check(image != null, "Announcement decoration exists: " + name);
                    image.enabled = true;
                    image.color = new Color(0, 0, 0, .5f);
                }
                apply.Invoke(view, null);
                foreach (string name in new[] { "PaperShadow", "ConfirmShadow" }) CheckHidden(FindImage(announcement.transform, name));
            }
            Check(FindImage(announcement.transform, "Dimmer").enabled, "Announcement dimmer remains visible.");
            decorative += 2;
            UnityEngine.Object.DestroyImmediate(announcement);
        }
        VerifyRewardFallback();

        File.WriteAllText(Path.Combine(output, "ui-backplate-check.json"),
            "{\"passed\":true,\"decorativeFramesChecked\":" + decorative
            + ",\"functionalOverlaysPreserved\":" + overlays.Length + ",\"loginInputsChecked\":3,\"announcementFramesChecked\":2,\"renderedFrames\":"
            + renders + ",\"checks\":" + checks + ",\"liveAccountActions\":false}");
        Debug.Log("[UiBackplates] PASS " + checks + " checks; decorative=" + decorative + " functional=" + overlays.Length);
    }

    private static void VerifyRewardFallback()
    {
        var root = new GameObject("Start Panel", typeof(RectTransform));
        ((RectTransform)root.transform).sizeDelta = new Vector2(1920, 1080);
        var layout = root.AddComponent<IdleAdventureStartPreviewLayout>();
        typeof(IdleAdventureStartPreviewLayout).GetMethod("BuildLayout", Private).Invoke(layout, new object[] { root.transform });
        typeof(IdleAdventureStartPreviewLayout).GetMethod("EnsurePreviewIcons", Private).Invoke(layout, null);
        var content = root.transform.Find("Start Preview Layout/Reward Preview Content");
        content.gameObject.AddComponent<Image>().color = new Color(0, 0, 0, .3f);
        layout.SetRewards(null, null);
        CheckHidden(content.GetComponent<Image>());
        foreach (Image slot in content.GetComponentsInChildren<Image>(true))
        {
            if (slot.name.StartsWith("Reward Slot", StringComparison.Ordinal) || slot.name == "Reward Category")
                CheckHidden(slot);
        }
        Check(content.GetComponentsInChildren<TMP_Text>(true).Any(label => label.gameObject.activeInHierarchy && !string.IsNullOrEmpty(label.text)),
            "Reward fallback still displays its labels.");
        UnityEngine.Object.DestroyImmediate(root);
    }

    private static void CheckHidden(Image image)
    {
        Check(image != null && !image.enabled && !image.raycastTarget && image.color.a <= .001f,
            "Decorative rectangle is disabled: " + (image == null ? "missing" : image.name));
    }

    private static RectTransform SetCanvas(Canvas canvas, int width, int height)
    {
        canvas.GetComponent<CanvasScaler>().enabled = false;
        canvas.renderMode = RenderMode.WorldSpace;
        RectTransform rect = (RectTransform)canvas.transform;
        rect.pivot = Vector2.zero;
        rect.position = Vector3.zero;
        rect.localScale = Vector3.one;
        rect.sizeDelta = new Vector2(width, height);
        return rect;
    }

    private static void Render(RectTransform canvas, string path)
    {
        var camera = new GameObject("UI Capture", typeof(Camera)).GetComponent<Camera>();
        camera.enabled = false;
        camera.orthographic = true;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(.30f, .34f, .38f, 1f);
        camera.transform.position = new Vector3(canvas.rect.width * .5f, canvas.rect.height * .5f, -10);
        camera.orthographicSize = canvas.rect.height * .5f;
        camera.aspect = canvas.rect.width / canvas.rect.height;
        canvas.GetComponent<Canvas>().worldCamera = camera;
        var target = new RenderTexture((int)canvas.rect.width, (int)canvas.rect.height, 24);
        target.Create();
        camera.targetTexture = target;
        Canvas.ForceUpdateCanvases();
        camera.Render();
        RenderTexture.active = target;
        var texture = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
        texture.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
        texture.Apply();
        File.WriteAllBytes(path, texture.EncodeToPNG());
        RenderTexture.active = null;
        camera.targetTexture = null;
        UnityEngine.Object.DestroyImmediate(texture);
        UnityEngine.Object.DestroyImmediate(target);
        UnityEngine.Object.DestroyImmediate(camera.gameObject);
        renders++;
    }

    private static Image FindImage(Transform root, string name)
    {
        foreach (Image image in root.GetComponentsInChildren<Image>(true))
            if (image.name == name) return image;
        return null;
    }

    private static void Check(bool condition, string message)
    {
        checks++;
        if (!condition) throw new InvalidOperationException(message);
    }

    [Serializable]
    private sealed class ReleaseProfile { public string outputDirectory; }
}
