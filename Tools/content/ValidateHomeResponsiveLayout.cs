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
        Component profile = panels.GetComponentsInChildren(panelType, true).Single(panel => panel.name == "AccountProfileScenePanel");
        Image backdrop = book.Find("HomeViewportBackdrop").GetComponent<Image>();
        string woodGuid = AssetDatabase.FindAssets("SidebarWoodBackdrop t:Sprite").First();
        backdrop.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(AssetDatabase.GUIDToAssetPath(woodGuid));
        backdrop.color = Color.white;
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
            float expected = Mathf.Min(size.x / 1920f, size.y / 1080f);
            Check(Mathf.Abs(book.localScale.x - expected) < .001f && Mathf.Abs(book.localScale.y - expected) < .001f,
                "Home must use the full design scale without shrinking for the capsule.");
            Check(book.anchoredPosition == Vector2.zero && book.rect.size == new Vector2(1920, 1080),
                "Book coordinates must stay centered and proportional.");
            Rect desk = Bounds(backdrop.rectTransform, viewport);
            Check(Vector2.Distance(desk.size, viewport.rect.size) < .1f && Vector2.Distance(desk.center, viewport.rect.center) < .1f,
                "The desktop background must cover the complete viewport.");
            Check(!backdrop.raycastTarget && backdrop.sprite != null, "The background must use artwork without intercepting clicks.");
            foreach (Button button in book.GetComponentsInChildren<Button>())
            {
                Rect bounds = Bounds((RectTransform)button.transform, viewport);
                Check(Inside(bounds, ScreenRect(viewport, safe)), "Home button must remain within the device safe area: " + button.name);
                Check(!bounds.Overlaps(ScreenRect(viewport, capsule)), "Home button must avoid the capsule: " + button.name);
            }
            Render(camera, viewport, output, "home-" + (int)size.x + "x" + (int)size.y);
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
            RectTransform dimmer = (RectTransform)profile.transform.Find("Dimmer");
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
                applyPanel.Invoke(panel, new object[] { safe, capsule });
                Canvas.ForceUpdateCanvases();
                foreach (Transform child in panel.transform)
                {
                    RectTransform rectangle = child as RectTransform;
                    if (rectangle == null || child.name == "Dimmer" || !child.gameObject.activeSelf
                        || rectangle.rect.width <= 1f || rectangle.rect.height <= 1f) continue;
                    Check(Inside(Bounds(rectangle, viewport), safeBounds), "Panel content must fit: " + panel.name + "/" + child.name);
                }
                panel.gameObject.SetActive(false);
            }
            cases++;
        }
        Debug.Log("[HomeResponsiveLayoutCheck] PASS " + cases + " screen shapes; full desktop background; proportional book; safe buttons; centered profile; close-button raycasts; repeated layout stable.");
        RaycasterManager.GetRaycasters().Remove(raycaster);
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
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
            "Profile close button must receive input at its visible center.");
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
        int width = Mathf.RoundToInt(viewport.rect.width / 2f), height = Mathf.RoundToInt(viewport.rect.height / 2f);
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
