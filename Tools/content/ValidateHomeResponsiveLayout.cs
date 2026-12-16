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
using UnityEngine.EventSystems;
using UnityEngine.UI;

public static class ValidateHomeResponsiveLayout
{
    public static void ValidateAndRender()
    {
        if (!File.Exists("ProjectSettings/ContentStaging.json"))
            throw new BuildFailedException("Responsive layout validation requires the isolated staging project.");
        string output = Path.GetFullPath("../ResponsiveLayout/checks");
        Directory.CreateDirectory(output);
        var scene = EditorSceneManager.OpenScene("Assets/_Project/Scenes/HomeScene.unity");
        GameObject panels = GameObject.Find("HomePanelsCanvas");
        foreach (GameObject root in scene.GetRootGameObjects()) root.SetActive(root == panels);
        RectTransform viewport = (RectTransform)panels.transform;
        Canvas canvas = panels.GetComponent<Canvas>();
        panels.GetComponent<CanvasScaler>().enabled = false;
        canvas.renderMode = RenderMode.WorldSpace;
        viewport.anchorMin = viewport.anchorMax = viewport.pivot = Vector2.zero;
        viewport.position = Vector3.zero;
        viewport.localScale = Vector3.one;
        viewport.sizeDelta = new Vector2(1920f, 1080f);
        RectTransform book = (RectTransform)panels.transform.Find("BookHomeCanvas");
        foreach (Transform child in viewport) child.gameObject.SetActive(child == book);
        Type homeType = Type.GetType("HomePageUI, WeijunGameProject", true);
        Component home = book.GetComponent(homeType);
        homeType.GetMethod("GetOrCreateBookHomeRoot", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(home, null);
        Type layoutType = Type.GetType("HomePageBookLayout, WeijunGameProject", true);
        Component layout = book.GetComponent(layoutType);
        MethodInfo apply = layoutType.GetMethod("ApplyViewportWithCapsule");
        Type panelType = Type.GetType("HomePageScenePanel, WeijunGameProject", true);
        MethodInfo applyPanel = panelType.GetMethod("ApplyViewport");
        Type backdropType = Type.GetType("HomePageModalBackdrop, WeijunGameProject", true);
        MethodInfo isModal = backdropType.GetMethod("IsModalRoot");
        Component profile = panels.GetComponentsInChildren(panelType, true).Single(panel => panel.name == "AccountProfileScenePanel");
        Image background = book.Find("MainBookPage").GetComponent<Image>();
        Sprite originalBackground = background.sprite;
        Camera camera = new GameObject("ResponsiveLayoutValidationCamera", typeof(Camera)).GetComponent<Camera>();
        camera.orthographic = true;
        camera.nearClipPlane = .1f;
        camera.farClipPlane = 100f;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = Color.magenta;
        canvas.worldCamera = camera;
        EventSystem events = new GameObject("ResponsiveLayoutEvents", typeof(EventSystem)).GetComponent<EventSystem>();
        GraphicRaycaster raycaster = panels.GetComponent<GraphicRaycaster>();
        RaycasterManager.GetRaycasters().Add(raycaster);
        Type iconType = Type.GetType("ScreenSpaceIconAspect, WeijunGameProject", true);
        VerifyIconGeometry(viewport, iconType);
        Type textType = Type.GetType("ScreenSpaceTextAspect, WeijunGameProject", true);
        ValidateScreenSpaceText.VerifyDynamicText(book, textType);
        var iconRatios = new Dictionary<int, float>();
        int iconChecks = 0;
        int textChecks = 0;
        int cases = 0;
        foreach (Vector2 size in new[] { new Vector2(1920, 1080), new Vector2(2340, 1080),
            new Vector2(2400, 1080), new Vector2(1440, 1080), new Vector2(2532, 1170) })
        {
            viewport.sizeDelta = size;
            bool notched = size.x > 2000;
            Rect safe = notched ? new Rect(44f / 844f, 21f / 390f, 756f / 844f, 369f / 390f) : new Rect(0, 0, 1, 1);
            Rect capsule = new Rect(699f / 844f, 346f / 390f, 103f / 844f, 44f / 390f);
            profile.gameObject.SetActive(false);
            for (int repeat = 0; repeat < 3; repeat++) apply.Invoke(layout, new object[] { safe, capsule });
            Canvas.ForceUpdateCanvases();
            Check(Mathf.Abs(book.localScale.x - size.x / 1920f) < .001f && Mathf.Abs(book.localScale.y - size.y / 1080f) < .001f,
                "Home must stretch independently in width and height to fill the screen.");
            Check(book.anchoredPosition == Vector2.zero && book.rect.size == new Vector2(1920, 1080),
                "Artwork and controls must share the original design coordinates.");
            Rect artwork = Bounds(background.rectTransform, viewport);
            Check(Vector2.Distance(artwork.size, viewport.rect.size) < .1f && Vector2.Distance(artwork.center, viewport.rect.center) < .1f,
                "The original complete background must cover every edge of the viewport.");
            Check(originalBackground != null && background.sprite == originalBackground && !background.preserveAspect,
                "The original background must stretch without substitution or letterboxing.");
            Check(book.Find("HomeViewportBackdrop") == null, "Home must not add a separate desktop backdrop.");
            foreach (Button button in book.GetComponentsInChildren<Button>())
            {
                Rect bounds = Bounds((RectTransform)button.transform, viewport);
                Check(Inside(bounds, ScreenRect(viewport, safe)), "Home button must remain within the device safe area: " + button.name);
                Check(!bounds.Overlaps(ScreenRect(viewport, capsule)), "Home button must avoid the capsule: " + button.name);
            }
            textChecks += ValidateScreenSpaceText.VerifySceneText(book, textType);
            Render(camera, viewport, output, "home-" + (int)size.x + "x" + (int)size.y);
            iconChecks += VerifySceneIcons(book, iconType, iconRatios);
            foreach (string buttonName in new[] { "RoleButton", "BottomTaskButton", "BattleEnterButton" })
                VerifyHit(events, camera, book.GetComponentsInChildren<Button>().Single(button => button.name == buttonName));
            profile.gameObject.SetActive(true);
            profile.transform.SetAsLastSibling();
            homeType.GetMethod("ConfigurePanelPresentation", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(home, new object[] { profile });
            for (int repeat = 0; repeat < 3; repeat++) applyPanel.Invoke(profile, new object[] { safe, capsule });
            Canvas.ForceUpdateCanvases();
            RectTransform paper = profile.GetComponentsInChildren<RectTransform>(true).Single(rectangle => rectangle.name == "ProfilePanel");
            Rect paperBounds = Bounds(paper, viewport);
            Rect safeBounds = ScreenRect(viewport, safe);
            Check(Inside(paperBounds, safeBounds), "Profile panel must fit the viewport.");
            Check(Mathf.Abs(paperBounds.center.x - safeBounds.center.x) < 25f, "Profile panel must stay horizontally centered.");
            Check(Mathf.Max(paperBounds.height / safeBounds.height, paperBounds.width / safeBounds.width) > .8f,
                "Profile must use available width or height instead of shrinking into the center.");
            RectTransform dimmer = (RectTransform)profile.transform.Find("Dimmer/FullScreenShade");
            Check(Vector2.Distance(Bounds(dimmer, viewport).size, viewport.rect.size) < .1f, "Modal dimmer must cover the viewport.");
            Render(camera, viewport, output, "profile-" + (int)size.x + "x" + (int)size.y);
            Button close = profile.GetComponentsInChildren<Button>().Single(button => button.name == "ProfileCloseButton");
            Rect closeBounds = Bounds((RectTransform)close.transform, viewport);
            Check(Inside(closeBounds, safeBounds) && !closeBounds.Overlaps(ScreenRect(viewport, capsule)), "Profile close button must stay usable.");
            VerifyHit(events, camera, close);
            profile.gameObject.SetActive(false);
            foreach (Component panel in panels.GetComponentsInChildren(panelType, true))
            {
                panel.gameObject.SetActive(true);
                panel.transform.SetAsLastSibling();
                applyPanel.Invoke(panel, new object[] { safe, capsule });
                Canvas.ForceUpdateCanvases();
                foreach (Transform child in panel.transform)
                {
                    RectTransform rectangle = child as RectTransform;
                    if (rectangle == null || (bool)isModal.Invoke(null, new object[] { rectangle }) || !child.gameObject.activeSelf
                        || rectangle.rect.width <= 1f || rectangle.rect.height <= 1f) continue;
                    Check(Inside(Bounds(rectangle, viewport), safeBounds), "Panel content must fit: " + panel.name + "/" + child.name);
                }
                VerifyModalLayers(panel, viewport, safe, capsule, applyPanel, isModal, events, camera, output);
                panel.gameObject.SetActive(false);
            }
            cases++;
        }
        Debug.Log("[HomeResponsiveLayoutCheck] PASS " + cases + " screen shapes; original background stretched edge-to-edge; no added backdrop; home-button raycasts; safe buttons; centered profile; close-button raycasts; repeated layout stable; nested modal size stable; full-screen shades block corner input.");
        Check(iconRatios.Count >= 15, "Real homepage icon coverage must include entries, currency and avatar.");
        Check(background.GetComponent(iconType) == null, "Background must not receive icon aspect correction.");
        Debug.Log("[ScreenSpaceIconCheck] PASS " + iconChecks + " rendered icons; 5 screen shapes; sprite replacement; rotated nonuniform parents; stable hit rectangles.");
        Check(textChecks > 100, "Real homepage text coverage must include labels, names and numbers.");
        Debug.Log("[ScreenSpaceTextCheck] PASS " + textChecks + " rendered glyphs; 5 screen shapes; dynamic text; repeated rebuild; alignment; unchanged rectangles.");
        RaycasterManager.GetRaycasters().Remove(raycaster);
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
    }

    private static int VerifySceneIcons(Transform root, Type iconType, Dictionary<int, float> ratios)
    {
        int count = 0;
        foreach (Component component in root.GetComponentsInChildren(iconType))
        {
            Image icon = component.GetComponent<Image>();
            if (icon.overrideSprite == null) continue;
            Vector3[] positions = IconVertices(icon);
            Check(positions.Length >= 4, "Icon must produce rendered geometry: " + icon.name);
            Quaternion inverseRotation = Quaternion.Inverse(icon.transform.rotation);
            Vector3 minimum = inverseRotation * positions[0], maximum = minimum;
            foreach (Vector3 position in positions)
            {
                Vector3 aligned = inverseRotation * position;
                minimum = Vector3.Min(minimum, aligned);
                maximum = Vector3.Max(maximum, aligned);
            }
            float ratio = (maximum.x - minimum.x) / (maximum.y - minimum.y);
            int key = icon.GetInstanceID();
            if (ratios.TryGetValue(key, out float expected))
                Check(Mathf.Abs(ratio / expected - 1f) < .002f, "Icon screen aspect must stay stable: " + icon.name);
            else ratios.Add(key, ratio);
            count++;
        }
        return count;
    }

    private static void VerifyIconGeometry(RectTransform viewport, Type iconType)
    {
        GameObject parent = new GameObject("IconAspectProbeParent", typeof(RectTransform));
        parent.transform.SetParent(viewport, false);
        GameObject child = new GameObject("IconAspectProbe", typeof(RectTransform), typeof(Image));
        child.transform.SetParent(parent.transform, false);
        Image icon = child.GetComponent<Image>();
        icon.rectTransform.sizeDelta = new Vector2(200f, 180f);
        icon.rectTransform.anchoredPosition = new Vector2(50f, 70f);
        icon.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 27f);
        var texture = new Texture2D(64, 64);
        Sprite wide = Sprite.Create(texture, new Rect(0, 0, 64, 32), new Vector2(.5f, .5f), 100f, 0, SpriteMeshType.FullRect);
        Sprite tall = Sprite.Create(texture, new Rect(0, 0, 32, 64), new Vector2(.5f, .5f), 100f, 0, SpriteMeshType.FullRect);
        MethodInfo apply = iconType.GetMethod("Apply");
        foreach (Vector3 scale in new[] { new Vector3(2f, 1f, 1f), new Vector3(.75f, 1.25f, 1f), Vector3.one })
        {
            parent.transform.localScale = scale;
            foreach (Sprite sprite in new[] { wide, tall })
            {
                icon.sprite = sprite;
                Vector3[] originalCorners = new Vector3[4];
                icon.rectTransform.GetWorldCorners(originalCorners);
                Vector3[] previous = null;
                for (int repeat = 0; repeat < 3; repeat++)
                {
                    apply.Invoke(null, new object[] { icon });
                    Vector3[] positions = IconVertices(icon);
                    Check(positions.Length == 4, "Probe must produce a simple quad.");
                    Vector3 horizontal = positions[2] - positions[1];
                    Vector3 vertical = positions[1] - positions[0];
                    Check(Mathf.Abs(horizontal.magnitude / vertical.magnitude - sprite.rect.width / sprite.rect.height) < .001f,
                        "Rendered icon must preserve the replacement sprite aspect under nonuniform scaling.");
                    Check(Mathf.Abs(Vector3.Dot(horizontal.normalized, vertical.normalized)) < .001f,
                        "Parent scaling must not shear rotated icons.");
                    if (previous != null)
                        for (int index = 0; index < positions.Length; index++)
                            Check(Vector3.Distance(previous[index], positions[index]) < .001f, "Repeated refresh must not shrink icons.");
                    previous = positions;
                    Vector3[] corners = new Vector3[4];
                    icon.rectTransform.GetWorldCorners(corners);
                    for (int index = 0; index < corners.Length; index++)
                        Check(Vector3.Distance(originalCorners[index], corners[index]) < .001f, "Icon correction must preserve the hit rectangle.");
                }
            }
        }
        UnityEngine.Object.DestroyImmediate(parent);
        UnityEngine.Object.DestroyImmediate(wide);
        UnityEngine.Object.DestroyImmediate(tall);
        UnityEngine.Object.DestroyImmediate(texture);
    }

    private static Vector3[] IconVertices(Image icon)
    {
        icon.SetVerticesDirty();
        icon.Rebuild(CanvasUpdate.PreRender);
        Mesh mesh = icon.canvasRenderer.GetMesh();
        Check(mesh != null, "CanvasRenderer must contain the generated icon mesh: " + icon.name);
        return mesh.vertices.Select(icon.transform.TransformPoint).ToArray();
    }

    private static void VerifyModalLayers(Component panel, RectTransform viewport, Rect safe, Rect capsule,
        MethodInfo apply, MethodInfo isModal, EventSystem events, Camera camera, string output)
    {
        RectTransform root = (RectTransform)panel.transform;
        var overlays = root.Cast<Transform>().Select(child => child as RectTransform)
            .Where(child => child != null && (bool)isModal.Invoke(null, new object[] { child })).ToList();
        var originalStates = overlays.ToDictionary(overlay => overlay, overlay => overlay.gameObject.activeSelf);
        foreach (RectTransform overlay in overlays)
            if (overlay.name != "Dimmer") overlay.gameObject.SetActive(false);
        apply.Invoke(panel, new object[] { safe, capsule });
        Vector3 baseScale = root.localScale;
        Vector2 basePosition = root.anchoredPosition;
        string suffix = "-" + (int)viewport.rect.width + "x" + (int)viewport.rect.height;
        if (panel.name == "RoleScenePanel") Render(camera, viewport, output, "role" + suffix);
        foreach (RectTransform overlay in overlays)
        {
            if (overlay.name == "Dimmer" && !originalStates[overlay]) continue;
            overlay.gameObject.SetActive(true);
            for (int repeat = 0; repeat < 3; repeat++) apply.Invoke(panel, new object[] { safe, capsule });
            Check(Vector3.Distance(root.localScale, baseScale) < .0001f && Vector2.Distance(root.anchoredPosition, basePosition) < .1f,
                "Opening a nested modal must not resize or move its parent: " + panel.name + "/" + overlay.name);
            VerifyShade(overlay, viewport, events, camera);
            if (overlay.name == "RoleGrowthOverlay") Render(camera, viewport, output, "role-growth" + suffix);
            foreach (Button button in overlay.GetComponentsInChildren<Button>().Where(button => button.name.Contains("Close")))
                VerifyHit(events, camera, button);
            if (overlay.name != "Dimmer") overlay.gameObject.SetActive(false);
            apply.Invoke(panel, new object[] { safe, capsule });
            Check(Vector3.Distance(root.localScale, baseScale) < .0001f && Vector2.Distance(root.anchoredPosition, basePosition) < .1f,
                "Closing a nested modal must preserve its parent layout: " + overlay.name);
        }
        GameObject runtime = new GameObject("RuntimeModalProbe", typeof(RectTransform), typeof(Image), typeof(Button));
        runtime.transform.SetParent(root, false);
        RectTransform runtimeRect = (RectTransform)runtime.transform;
        runtimeRect.anchorMin = Vector2.zero;
        runtimeRect.anchorMax = Vector2.one;
        runtimeRect.offsetMin = runtimeRect.offsetMax = Vector2.zero;
        runtime.GetComponent<Image>().color = new Color(0f, 0f, 0f, .6f);
        apply.Invoke(panel, new object[] { safe, capsule });
        Check(Vector3.Distance(root.localScale, baseScale) < .0001f && Vector2.Distance(root.anchoredPosition, basePosition) < .1f,
            "Runtime modal creation must not resize its parent.");
        VerifyShade(runtimeRect, viewport, events, camera);
        UnityEngine.Object.DestroyImmediate(runtime);
        foreach (RectTransform overlay in overlays) overlay.gameObject.SetActive(originalStates[overlay]);
        apply.Invoke(panel, new object[] { safe, capsule });
    }

    private static void VerifyShade(RectTransform overlay, RectTransform viewport, EventSystem events, Camera camera)
    {
        RectTransform shade = overlay.Find("FullScreenShade") as RectTransform;
        Check(shade != null, "Modal must have an independent full-screen shade: " + overlay.name);
        Canvas.ForceUpdateCanvases();
        Rect bounds = Bounds(shade, viewport);
        Check(Vector2.Distance(bounds.size, viewport.rect.size) < .1f && Vector2.Distance(bounds.center, viewport.rect.center) < .1f,
            "Shade must cover the full viewport, including the safe-area margins: " + overlay.name);
        var target = new RenderTexture(1920, 1080, 24);
        target.Create();
        camera.targetTexture = target;
        camera.Render();
        foreach (Vector2 corner in new[] { new Vector2(.002f, .002f), new Vector2(.998f, .002f),
            new Vector2(.002f, .998f), new Vector2(.998f, .998f) })
        {
            Vector2 local = viewport.rect.min + Vector2.Scale(viewport.rect.size, corner);
            Vector2 point = RectTransformUtility.WorldToScreenPoint(camera, viewport.TransformPoint(local));
            var hits = new List<RaycastResult>();
            events.RaycastAll(new PointerEventData(events) { position = point }, hits);
            Check(hits.Count > 0 && hits[0].gameObject == shade.gameObject,
                "Modal shade must block background clicks at every screen corner: " + overlay.name);
        }
        camera.targetTexture = null;
        target.Release();
        UnityEngine.Object.DestroyImmediate(target);
    }

    private static void VerifyHit(EventSystem events, Camera camera, Button button)
    {
        var target = new RenderTexture(1920, 1080, 24);
        target.Create();
        camera.targetTexture = target;
        camera.Render();
        RectTransform rectangle = (RectTransform)button.transform;
        Vector2 point = RectTransformUtility.WorldToScreenPoint(camera, rectangle.TransformPoint(rectangle.rect.center));
        var hits = new List<RaycastResult>();
        events.RaycastAll(new PointerEventData(events) { position = point }, hits);
        Check(hits.Count > 0 && ExecuteEvents.GetEventHandler<IPointerClickHandler>(hits[0].gameObject) == button.gameObject,
            "Button must receive input at its visible center: " + button.name);
        camera.targetTexture = null;
        target.Release();
        UnityEngine.Object.DestroyImmediate(target);
    }

    private static Rect ScreenRect(RectTransform viewport, Rect normalized)
    {
        return new Rect(viewport.rect.min + Vector2.Scale(viewport.rect.size, normalized.min), Vector2.Scale(viewport.rect.size, normalized.size));
    }

    private static Rect Bounds(RectTransform rectangle, RectTransform viewport)
    {
        Vector3[] corners = new Vector3[4]; rectangle.GetWorldCorners(corners);
        Vector2 minimum = viewport.InverseTransformPoint(corners[0]);
        Vector2 maximum = minimum;
        foreach (Vector3 corner in corners)
        {
            Vector2 local = viewport.InverseTransformPoint(corner);
            minimum = Vector2.Min(minimum, local); maximum = Vector2.Max(maximum, local);
        }
        return Rect.MinMaxRect(minimum.x, minimum.y, maximum.x, maximum.y);
    }

    private static bool Inside(Rect inner, Rect outer)
    {
        return inner.xMin >= outer.xMin - .2f && inner.xMax <= outer.xMax + .2f
            && inner.yMin >= outer.yMin - .2f && inner.yMax <= outer.yMax + .2f;
    }

    private static void Render(Camera camera, RectTransform viewport, string output, string name)
    {
        int width = Mathf.RoundToInt(viewport.rect.width), height = Mathf.RoundToInt(viewport.rect.height);
        var target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
        target.Create();
        camera.targetTexture = target;
        camera.transform.position = new Vector3(viewport.rect.width / 2f, viewport.rect.height / 2f, -10f);
        camera.orthographicSize = viewport.rect.height / 2f;
        camera.aspect = viewport.rect.width / viewport.rect.height;
        Canvas.ForceUpdateCanvases();
        camera.Render();
        RenderTexture.active = target;
        var texture = new Texture2D(width, height, TextureFormat.RGB24, false);
        texture.ReadPixels(new Rect(0, 0, width, height), 0, 0);
        texture.Apply();
        File.WriteAllBytes(Path.Combine(output, name + ".png"), texture.EncodeToPNG());
        RenderTexture.active = null;
        camera.targetTexture = null;
        UnityEngine.Object.DestroyImmediate(texture);
        target.Release(); UnityEngine.Object.DestroyImmediate(target);
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new BuildFailedException(message);
    }
}
