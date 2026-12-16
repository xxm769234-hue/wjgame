using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using TMPro;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

// Run only in the isolated release project. Creates the real runtime dialog,
// uses synthetic rewards, and never logs in or changes a player's account.
public static class ValidateStageEndRewardPanel
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private static int checks;
    private static int renders;
    private static string output;
    private static Camera camera;
    [Serializable] private sealed class Profile { public string outputDirectory; }

    public static void Run()
    {
        Profile profile = JsonUtility.FromJson<Profile>(File.ReadAllText("ProjectSettings/WindowsRelease.json"));
        output = Path.Combine(Path.GetDirectoryName(profile.outputDirectory), "Checks");
        Directory.CreateDirectory(output);
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        Canvas canvas = new GameObject("Settlement Preview", typeof(RectTransform), typeof(Canvas)).GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        RectTransform canvasRect = (RectTransform)canvas.transform;
        canvasRect.pivot = Vector2.zero;
        canvasRect.sizeDelta = new Vector2(1280, 720);
        canvasRect.position = Vector3.zero;
        GameObject owner = new GameObject("Controller");
        owner.SetActive(false);
        IdleAdventureModeController controller = owner.AddComponent<IdleAdventureModeController>();
        typeof(IdleAdventureModeController).GetMethod("BuildEndPanel", Private).Invoke(controller, new object[] { canvasRect });
        IdleAdventureStageEndPanel view = canvas.GetComponentInChildren<IdleAdventureStageEndPanel>(true);
        RectTransform modal = (RectTransform)view.transform;
        RectTransform paper = (RectTransform)modal.Find("End Panel Body");
        var layout = paper.GetComponent<IdleAdventureDialogLayout>();
        ScrollRect scroll = paper.Find("Dialog Text Viewport").GetComponent<ScrollRect>();
        string[] keys = { "gold", "wood", "stone", "iron", "food", "universal_ink" };
        int[] counts = { 0, 1, 4, 6, 12 };
        foreach (int count in counts)
        {
            var rewards = new Dictionary<string, int>();
            for (int i = 0; i < count; i++) rewards.Add(i < keys.Length ? keys[i] : "unknown_" + i, i == 0 ? 1000000 : 20 + i);
            view.SetContent("第 12 关通关", "可继续挑战第 13 关，或退出领取奖励。", rewards, null);
            view.SetButtonLabels("继续", "退出领奖");
            Refresh(layout);
            RectTransform content = scroll.content;
            IList cards = (IList)typeof(IdleAdventureStageEndPanel).GetField("rewardCards", Private).GetValue(view);
            Check(paper.sizeDelta == new Vector2(720, 460), "Settlement remains compact for every reward count.");
            Check(modal.rect.size == canvasRect.rect.size && modal.GetComponent<Image>().raycastTarget,
                "Fullscreen modal blocker is independent from paper size.");
            Check(scroll.viewport.GetComponent<RectMask2D>() != null, "Overflow is clipped inside the paper.");
            Check(Inside(paper, scroll.viewport) && Inside(paper, (RectTransform)view.ContinueButton.transform)
                && Inside(paper, (RectTransform)view.EndModeButton.transform), "Content and buttons stay on the paper.");
            Check(TopFrom(paper, (RectTransform)view.ContinueButton.transform) > 90f + scroll.viewport.rect.height,
                "Buttons do not overlap the reward viewport.");
            int active = 0;
            foreach (object card in cards)
            {
                RectTransform root = (RectTransform)card.GetType().GetField("root").GetValue(card);
                if (!root.gameObject.activeSelf) continue;
                active++;
                Check(!root.GetComponent<Image>().enabled && !root.GetComponent<Outline>().enabled, "No reward background or outline.");
                Check(Inside(content, root), "Reward fits its scroll content.");
                Image icon = (Image)card.GetType().GetField("icon").GetValue(card);
                if (icon.gameObject.activeSelf)
                    Check(icon.sprite != null && icon.preserveAspect && Inside(root, icon.rectTransform), "Original icon is fitted without distortion.");
                else
                    Check(((TMP_Text)card.GetType().GetField("fallbackName").GetValue(card)).gameObject.activeSelf,
                        "Unknown rewards keep their name visible.");
            }
            Check(active == count, "No reward omitted or stale card left visible.");
            if (count <= 6) Check(content.rect.height <= scroll.viewport.rect.height + .5f, "Up to six rewards fit without scrolling.");
            else
            {
                Check(content.rect.height > scroll.viewport.rect.height && scroll.verticalScrollbar.gameObject.activeSelf,
                    "Additional rewards scroll without enlarging the dialog.");
                scroll.verticalNormalizedPosition = 0f;
                Canvas.ForceUpdateCanvases();
                object last = cards[count - 1];
                Check(Inside(scroll.viewport, (RectTransform)last.GetType().GetField("root").GetValue(last)), "Last reward is reachable by scrolling.");
                Render(canvasRect, "stage-end-reward-scroll-bottom");
                scroll.verticalNormalizedPosition = 1f;
            }
            if (count == 4 || count == 6) Render(canvasRect, "stage-end-reward-" + count);
        }
        // Reuse the same instance after a long list and after a failed stage.
        view.SetContent("队伍战败", "可重试本关，或退出并领取已累积的奖励。", new Dictionary<string, int> { { "gold", 120 } }, null);
        view.SetButtonLabels("重试", "退出模式");
        Refresh(layout);
        Check(Mathf.Abs(scroll.content.anchoredPosition.y) < .1f, "Reopened settlement starts at the top.");
        foreach (Vector2 size in new[] { new Vector2(800, 450), new Vector2(480, 800) })
        {
            canvasRect.sizeDelta = size;
            Refresh(layout);
            Check(Inside(canvasRect, paper), "Compact paper fits a small or portrait window.");
            Check(Mathf.Approximately(paper.localScale.x, paper.localScale.y), "Text and icons use uniform scaling.");
            Check(modal.rect.size == size, "Modal blocker covers resized canvas.");
            Render(canvasRect, "stage-end-reward-" + (int)size.x + "x" + (int)size.y);
        }
        view.SetContent("提示", "当前没有待领取奖励。");
        Refresh(layout);
        Check(scroll.content.GetComponent<TMP_Text>() != null, "Plain message view remains usable after rewards.");
        bool continued = false, ended = false;
        view.Bind(() => continued = true, () => ended = true);
        view.ContinueButton.onClick.Invoke();
        view.EndModeButton.onClick.Invoke();
        Check(continued && ended, "Both settlement actions retain their callbacks.");
        File.WriteAllText(Path.Combine(output, "stage-end-reward-check.json"),
            "{\"passed\":true,\"checks\":" + checks + ",\"panelWidth\":720,\"panelHeight\":460,\"rewardCounts\":[0,1,4,6,12],\"renderedFrames\":" + renders + ",\"liveAccountActions\":false}");
        Debug.Log("[StageEndReward] PASS " + checks + " checks, " + renders + " renders.");
    }

    private static void Refresh(IdleAdventureDialogLayout layout)
    {
        Canvas.ForceUpdateCanvases();
        typeof(IdleAdventureDialogLayout).GetMethod("RefreshGeometry", Private).Invoke(layout, null);
        Canvas.ForceUpdateCanvases();
    }

    private static float TopFrom(RectTransform parent, RectTransform child)
    {
        Vector3[] corners = new Vector3[4];
        child.GetWorldCorners(corners);
        return parent.rect.yMax - parent.InverseTransformPoint(corners[1]).y;
    }

    private static bool Inside(RectTransform parent, RectTransform child)
    {
        Vector3[] corners = new Vector3[4];
        child.GetWorldCorners(corners);
        foreach (Vector3 corner in corners)
        {
            Vector3 p = parent.InverseTransformPoint(corner);
            if (p.x < parent.rect.xMin - .5f || p.x > parent.rect.xMax + .5f
                || p.y < parent.rect.yMin - .5f || p.y > parent.rect.yMax + .5f) return false;
        }
        return true;
    }

    private static void Render(RectTransform canvas, string name)
    {
        if (camera == null) camera = new GameObject("Settlement Capture", typeof(Camera)).GetComponent<Camera>();
        camera.enabled = false;
        camera.orthographic = true;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(.30f, .34f, .38f, 1f);
        camera.transform.position = new Vector3(canvas.rect.width * .5f, canvas.rect.height * .5f, -10f);
        camera.orthographicSize = canvas.rect.height * .5f;
        camera.aspect = canvas.rect.width / canvas.rect.height;
        canvas.GetComponent<Canvas>().worldCamera = camera;
        RenderTexture target = new RenderTexture((int)canvas.rect.width, (int)canvas.rect.height, 24);
        target.Create();
        camera.targetTexture = target;
        Canvas.ForceUpdateCanvases();
        camera.Render();
        RenderTexture.active = target;
        Texture2D texture = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
        texture.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
        texture.Apply();
        File.WriteAllBytes(Path.Combine(output, name + ".png"), texture.EncodeToPNG());
        RenderTexture.active = null;
        camera.targetTexture = null;
        UnityEngine.Object.DestroyImmediate(texture);
        target.Release();
        UnityEngine.Object.DestroyImmediate(target);
        renders++;
    }

    private static void Check(bool condition, string message)
    {
        checks++;
        if (!condition) throw new BuildFailedException(message);
    }
}
