using System;
using System.IO;
using System.Reflection;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public static class ValidateLoadingOverlay
{
    private static int checks;
    public static void Export()
    {
        Validate();
        ValidateHomeBookLayout.ValidateAndRender();
        ValidateWeChatLoginPayload.Export();
        File.WriteAllText("../build-complete.txt", "Validated current Unity source, loading overlay and exported WeChat package.\n");
    }

    public static void Validate()
    {
        checks = 0;
        if (!File.Exists("ProjectSettings/ContentStaging.json"))
            throw new BuildFailedException("Loading validation requires the isolated staging project.");
        var scene = EditorSceneManager.OpenScene("Assets/_Project/Scenes/Launch.unity");
        foreach (GameObject root in scene.GetRootGameObjects()) root.SetActive(false);
        GameObject runnerObject = new GameObject("LoadingOverlayValidation");
        GameContentRunner runner = runnerObject.AddComponent<GameContentRunner>();
        GameObject transitionObject = null;
        try
        {
            transitionObject = new GameObject("PageTurnOverlayValidation");
            PageTurnTransition transition = transitionObject.AddComponent<PageTurnTransition>();
            typeof(PageTurnTransition).GetMethod("Build", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(transition, null);
            Canvas transitionCanvas = transition.GetComponent<Canvas>();
            runner.ShowLoading();
            Canvas loadingCanvas = runner.GetComponentInChildren<Canvas>(true);
            Check(loadingCanvas != null && transitionCanvas != null, "Both loading and page-turn canvases must exist.");
            Check(loadingCanvas.sortingOrder > transitionCanvas.sortingOrder, "Downloads must remain visible above the page-turn screenshot.");
            MethodInfo update = typeof(GameContentRunner).GetMethod("Update", BindingFlags.NonPublic | BindingFlags.Instance);
            TMP_Text label = (TMP_Text)typeof(GameContentRunner).GetField("label", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(runner);
            Slider slider = runner.GetComponentInChildren<Slider>(true);
            TMP_Text percentage = loadingCanvas.transform.Find("Content/Percentage").GetComponent<TMP_Text>();
            ContentLoadingTheme theme = Resources.Load<ContentLoadingTheme>("ContentLoadingTheme");
            Check(theme != null && theme.background != null && theme.logo != null && theme.progressTrack != null
                && theme.progressFill != null && theme.button != null, "All loading artwork must be available locally before downloads.");
            Check((bool)typeof(GameContentBuild).GetMethod("IsBootstrap", BindingFlags.NonPublic | BindingFlags.Static)
                .Invoke(null, new object[] { "Assets/_Project/Resources/ContentLoadingTheme.asset" }), "Loading theme must remain in bootstrap resources.");
            Check(slider != null && !slider.interactable && slider.value == 0f, "Progress starts at zero and cannot be dragged.");
            RectTransform background = (RectTransform)loadingCanvas.transform.Find("Background");
            Check(background.GetComponent<Image>().color.a == 1f && background.GetComponent<Image>().raycastTarget,
                "Loading background must be opaque and block the login UI.");
            var request = new ContentRequest();
            typeof(ContentRequest).GetProperty("progress").SetValue(request, .37f);
            typeof(ContentRequest).GetProperty("cacheStatusKnown").SetValue(request, true);
            typeof(ContentRequest).GetProperty("totalBytes").SetValue(request, 100000000L);
            typeof(ContentRequest).GetProperty("localBytes").SetValue(request, 100000000L);
            runner.ShowDownloadProgress(request);
            update.Invoke(runner, null);
            Check(label.text.Contains("正在读取本地资源") && !label.text.Contains("缺少"), "Cached loads must be labelled as local reads.");
            Check(Mathf.Abs(slider.value - .37f) < .0001f && percentage.text == "37%", "The custom bar must follow actual request progress.");
            typeof(ContentRequest).GetProperty("progress").SetValue(request, .2f);
            runner.ShowDownloadProgress(request);
            update.Invoke(runner, null);
            Check(Mathf.Abs(slider.value - .37f) < .0001f, "Retries or repeated updates must not move the current progress backwards.");
            typeof(ContentRequest).GetProperty("missingBytes").SetValue(request, 25000000L);
            typeof(ContentRequest).GetProperty("localBytes").SetValue(request, 75000000L);
            runner.ShowDownloadProgress(request);
            update.Invoke(runner, null);
            Check(label.text.Contains("正在下载游戏资源") && !label.text.Contains("MB"), "Missing resources must use a short download status without byte diagnostics.");
            typeof(ContentRequest).GetProperty("cacheStatusKnown").SetValue(request, false);
            runner.ShowDownloadProgress(request);
            update.Invoke(runner, null);
            Check(label.text.Contains("正在准备游戏资源") && !label.text.Contains("MB"), "Unknown cache state must not claim network download size.");
            runner.ShowScenePreparation();
            update.Invoke(runner, null);
            Check(label.text.Contains("正在打开场景"), "Scene creation must be distinguished from resource loading.");
            Check(slider.value >= .95f && slider.value < 1f, "Scene creation must keep the bar below completion.");
            typeof(ContentRequest).GetProperty("progress").SetValue(request, .98f);
            runner.ShowDownloadProgress(request);
            update.Invoke(runner, null);
            Check(percentage.text == "98%", "Scene preparation progress must continue to update the bar.");
            runner.ShowSceneReady();
            Check(slider.value == 1f && percentage.text == "100%", "Only a ready scene completes the bar.");
            runner.HideLoading();
            Check(!loadingCanvas.gameObject.activeSelf, "Loading must hide before revealing the scene.");
            int retries = 0;
            runner.ShowFailure("test failure", () => retries++);
            Check(loadingCanvas.gameObject.activeSelf && loadingCanvas.sortingOrder > transitionCanvas.sortingOrder,
                "Retry controls must remain above the transition.");
            Button retry = loadingCanvas.transform.Find("Content/Retry").GetComponent<Button>();
            Button back = loadingCanvas.transform.Find("Content/Back").GetComponent<Button>();
            Check(retry.gameObject.activeSelf && back.gameObject.activeSelf, "Failures must expose retry and return controls.");
            retry.onClick.Invoke();
            Check(retries == 1, "Retry must invoke the original download callback.");
            runner.ShowLoading();
            Check(slider.value == 0f && !retry.gameObject.activeSelf && !back.gameObject.activeSelf,
                "A new attempt resets the bar and hides error controls.");
            ValidateScreens(runner, loadingCanvas, update, request, background, retry, back);
            Debug.Log("[LoadingOverlayCheck] PASS " + checks + " checks; custom fullscreen loading; real progress; local artwork; opaque coverage; retry; 5 screen shapes.");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(runnerObject);
            if (transitionObject != null) UnityEngine.Object.DestroyImmediate(transitionObject);
        }
    }

    private static void ValidateScreens(GameContentRunner runner, Canvas canvas, MethodInfo update, ContentRequest request,
        RectTransform background, Button retry, Button back)
    {
        string output = Path.GetFullPath("../LoadingLayout/checks");
        Directory.CreateDirectory(output);
        Camera camera = new GameObject("LoadingValidationCamera", typeof(Camera)).GetComponent<Camera>();
        camera.orthographic = true;
        camera.nearClipPlane = .1f;
        camera.farClipPlane = 100f;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = Color.magenta;
        EventSystem events = new GameObject("LoadingValidationEvents", typeof(EventSystem)).GetComponent<EventSystem>();
        GraphicRaycaster raycaster = canvas.GetComponent<GraphicRaycaster>();
        RaycasterManager.GetRaycasters().Add(raycaster);
        canvas.GetComponent<CanvasScaler>().enabled = false;
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = camera;
        RectTransform viewport = (RectTransform)canvas.transform;
        viewport.anchorMin = viewport.anchorMax = viewport.pivot = Vector2.zero;
        viewport.position = Vector3.zero;
        viewport.localScale = Vector3.one;
        foreach (Vector2 size in new[] { new Vector2(1920, 1080), new Vector2(2340, 1080),
            new Vector2(2400, 1080), new Vector2(1440, 1080), new Vector2(2532, 1170) })
        {
            viewport.sizeDelta = size;
            camera.transform.position = new Vector3(size.x * .5f, size.y * .5f, -10f);
            camera.orthographicSize = size.y * .5f;
            camera.aspect = size.x / size.y;
            runner.ShowLoading();
            typeof(ContentRequest).GetProperty("progress").SetValue(request, .37f);
            typeof(ContentRequest).GetProperty("cacheStatusKnown").SetValue(request, true);
            runner.ShowDownloadProgress(request);
            update.Invoke(runner, null);
            Canvas.ForceUpdateCanvases();
            Check(Vector2.Distance(background.rect.size, size) < .1f, "Opaque background must fill every screen shape.");
            RectTransform artwork = (RectTransform)canvas.transform.Find("Artwork");
            Check(Vector2.Distance(artwork.rect.size, size) < .1f, "Original startup artwork must stretch to every edge.");
            Render(camera, viewport, output, "loading-" + (int)size.x + "x" + (int)size.y, events, background.gameObject);
            runner.ShowFailure("validation failure", () => { });
            update.Invoke(runner, null);
            Render(camera, viewport, output, "failure-" + (int)size.x + "x" + (int)size.y, events, background.gameObject);
            Check(runner.Progress == .37f, "Failure keeps the last real progress visible.");
            VerifyButton(events, camera, retry);
            VerifyButton(events, camera, back);
        }
        RaycasterManager.GetRaycasters().Remove(raycaster);
        UnityEngine.Object.DestroyImmediate(camera.gameObject);
        UnityEngine.Object.DestroyImmediate(events.gameObject);
    }

    private static void Render(Camera camera, RectTransform viewport, string output, string name, EventSystem events, GameObject background)
    {
        var target = new RenderTexture((int)viewport.rect.width / 2, (int)viewport.rect.height / 2, 24);
        target.Create();
        camera.targetTexture = target;
        camera.Render();
        foreach (Vector2 corner in new[] { new Vector2(.002f, .002f), new Vector2(.998f, .002f),
            new Vector2(.002f, .998f), new Vector2(.998f, .998f) })
        {
            Vector2 point = RectTransformUtility.WorldToScreenPoint(camera, viewport.TransformPoint(Vector2.Scale(viewport.rect.size, corner)));
            var hits = new List<RaycastResult>();
            events.RaycastAll(new PointerEventData(events) { position = point }, hits);
            Check(hits.Count > 0 && hits[0].gameObject == background, "Loading must block clicks through all four corners.");
        }
        RenderTexture.active = target;
        var texture = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
        texture.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
        texture.Apply();
        File.WriteAllBytes(Path.Combine(output, name + ".png"), texture.EncodeToPNG());
        RenderTexture.active = null;
        camera.targetTexture = null;
        UnityEngine.Object.DestroyImmediate(texture);
        target.Release();
        UnityEngine.Object.DestroyImmediate(target);
    }

    private static void VerifyButton(EventSystem events, Camera camera, Button button)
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
            "Loading action must receive input: " + button.name);
        camera.targetTexture = null;
        target.Release();
        UnityEngine.Object.DestroyImmediate(target);
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new BuildFailedException(message);
        checks++;
    }
}
