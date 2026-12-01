using System;
using System.IO;
using System.Reflection;
using UnityEditor.Build;
using TMPro;
using UnityEngine;

public static class ValidateLoadingOverlay
{
    public static void Export()
    {
        Validate();
        ValidateHomeBookLayout.ValidateAndRender();
        ValidateWeChatLoginPayload.Export();
        File.WriteAllText("../build-complete.txt", "Validated current Unity source, loading overlay and exported WeChat package.\n");
    }

    public static void Validate()
    {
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
            var request = new ContentRequest();
            typeof(ContentRequest).GetProperty("cacheStatusKnown").SetValue(request, true);
            typeof(ContentRequest).GetProperty("totalBytes").SetValue(request, 100000000L);
            typeof(ContentRequest).GetProperty("localBytes").SetValue(request, 100000000L);
            runner.ShowDownloadProgress(request);
            update.Invoke(runner, null);
            Check(label.text.Contains("正在读取本地资源") && !label.text.Contains("缺少"), "Cached loads must be labelled as local reads.");
            typeof(ContentRequest).GetProperty("missingBytes").SetValue(request, 25000000L);
            typeof(ContentRequest).GetProperty("localBytes").SetValue(request, 75000000L);
            runner.ShowDownloadProgress(request);
            update.Invoke(runner, null);
            Check(label.text.Contains("本地已有") && label.text.Contains("本次缺少"), "Local and missing resource bytes must be distinguished.");
            typeof(ContentRequest).GetProperty("cacheStatusKnown").SetValue(request, false);
            runner.ShowDownloadProgress(request);
            update.Invoke(runner, null);
            Check(label.text.Contains("已准备") && !label.text.Contains("本次缺少"), "Unknown cache state must not claim network download size.");
            runner.ShowScenePreparation();
            update.Invoke(runner, null);
            Check(label.text.Contains("正在打开场景"), "Scene creation must be distinguished from resource loading.");
            runner.HideLoading();
            Check(!loadingCanvas.gameObject.activeSelf, "Loading must hide before revealing the scene.");
            runner.ShowFailure("test failure", () => { });
            Check(loadingCanvas.gameObject.activeSelf && loadingCanvas.sortingOrder > transitionCanvas.sortingOrder,
                "Retry controls must remain above the transition.");
            Debug.Log("[LoadingOverlayCheck] PASS 8 checks; cache hit/miss/unknown labels; scene preparation; progress and retry above page-turn canvas.");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(runnerObject);
            if (transitionObject != null) UnityEngine.Object.DestroyImmediate(transitionObject);
        }
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new BuildFailedException(message);
    }
}
