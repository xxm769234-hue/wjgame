using System;
using System.IO;
using System.Linq;
using System.Reflection;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public static class SteamClientValidation
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.NonPublic;
    private static int checks;

    [MenuItem("Tools/Steam/Validate Existing Panels %#F9")]
    public static void ValidatePanels()
    {
        string output = Path.GetFullPath("Library/SteamIntegration/UI");
        Directory.CreateDirectory(output);
        HomePageScenePanels source = Resources.FindObjectsOfTypeAll<HomePageScenePanels>()
            .FirstOrDefault(component => component.gameObject.scene.IsValid() && !EditorSceneManager.IsPreviewScene(component.gameObject.scene));
        if (source == null) throw new InvalidOperationException("Open HomeScene before validating its existing panels.");
        var scene = EditorSceneManager.NewPreviewScene();
        checks = 0;
        try
        {
            GameObject copy = UnityEngine.Object.Instantiate(source.transform.root.gameObject);
            SceneManager.MoveGameObjectToScene(copy, scene);
            HomePageUI home = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<HomePageUI>(true)).First();
            HomePageScenePanels registry = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<HomePageScenePanels>(true)).First();
            typeof(HomePageUI).GetField("scenePanels", Members).SetValue(home, registry);
            HomePageScenePanel recharge = registry.Get(HomePageScenePanelType.Recharge);
            Check(recharge != null, "Existing recharge panel available");
            typeof(HomePageUI).GetField("rechargePanelObject", Members).SetValue(home, recharge.gameObject);
            Transform canvasRoot = recharge.transform.parent;
            Canvas canvas = canvasRoot.GetComponentInParent<Canvas>();
            Check(canvas != null, "Recharge remains inside authored canvas");
            foreach (GameObject root in scene.GetRootGameObjects()) root.SetActive(canvas.transform.IsChildOf(root.transform));
            foreach (Transform child in canvasRoot) child.gameObject.SetActive(child == recharge.transform);
            CanvasScaler scaler = canvas.GetComponent<CanvasScaler>();
            if (scaler != null) scaler.enabled = false;
            canvas.renderMode = RenderMode.WorldSpace;
            RectTransform viewport = canvas.transform as RectTransform;
            viewport.anchorMin = viewport.anchorMax = viewport.pivot = Vector2.zero;
            viewport.position = Vector3.zero;
            viewport.localScale = Vector3.one;
            viewport.sizeDelta = new Vector2(1920f, 1080f);
            Camera camera = new GameObject("SteamPreviewCamera", typeof(Camera)).GetComponent<Camera>();
            SceneManager.MoveGameObjectToScene(camera.gameObject, scene);
            camera.scene = scene;
            camera.orthographic = true;
            camera.orthographicSize = 540f;
            camera.transform.position = new Vector3(960f, 540f, -20f);
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.2f, .2f, .2f);
            camera.nearClipPlane = .1f;
            camera.farClipPlane = 100f;
            canvas.worldCamera = camera;
            Type productType = typeof(HomePageUI).GetNestedType("PaymentProductResponse", BindingFlags.NonPublic);
            Array products = Array.CreateInstance(productType, 10);
            for (int index = 0; index < products.Length; index++)
            {
                object product = Activator.CreateInstance(productType);
                productType.GetField("name").SetValue(product, "万能彩墨 " + (index + 1));
                productType.GetField("description").SetValue(product, "服务器商品报价");
                productType.GetField("rewardItemName").SetValue(product, "万能彩墨");
                productType.GetField("rewardItemKey").SetValue(product, "diamond");
                productType.GetField("steamProduct").SetValue(product, new SteamPaymentProduct
                {
                    amount = 100 + index * 100, currency = "USD", rewardItemId = 7, rewardAmount = 60 + index * 60,
                    productCode = "STEAM_PRODUCT_PREVIEW_" + index, enabled = true
                });
                products.SetValue(product, index);
            }
            MethodInfo render = typeof(HomePageUI).GetMethod("RenderSteamRechargePanel", Members);
            render.Invoke(home, new object[] { recharge.PanelRoot, products, "沙箱预览 · 不会创建订单", true });
            recharge.ApplyViewport(new Rect(0, 0, 1, 1), Rect.zero);
            Canvas.ForceUpdateCanvases();
            File.WriteAllLines(Path.Combine(output, "hierarchy.txt"), recharge.GetComponentsInChildren<Transform>(true)
                .Select(child => child.name + " active=" + child.gameObject.activeInHierarchy + " self=" + child.gameObject.activeSelf));
            Render(camera, output, "products-diagnostic");
            int capacity = (int)typeof(HomePageUI).GetMethod("GetSteamRechargeCapacity", BindingFlags.Static | BindingFlags.NonPublic)
                .Invoke(null, new object[] { recharge.PanelRoot });
            Check(VisibleCards(recharge) == capacity, "First page fills existing authored card slots");
            Check(recharge.FindButton("SteamPrevious") != null && !recharge.FindButton("SteamPrevious").interactable,
                "First page previous button disabled");
            Check(recharge.FindButton("SteamNext").interactable, "Additional products remain reachable");
            VerifyControls(recharge);
            Render(camera, output, "products-first-page");
            typeof(HomePageUI).GetField("steamProductPage", Members).SetValue(home, 1);
            render.Invoke(home, new object[] { recharge.PanelRoot, products, "第 2 页", true });
            Check(VisibleCards(recharge) == 10 - capacity, "Last page shows remaining products without placeholders");
            Render(camera, output, "products-last-page");
            render.Invoke(home, new object[] { recharge.PanelRoot, Array.CreateInstance(productType, 0), "当前币种暂未开放购买", true });
            Check(VisibleCards(recharge) == 0, "Empty currency never displays authored fake offers");
            Render(camera, output, "products-empty");
            bool opened = (bool)typeof(HomePageUI).GetMethod("OpenSteamPaymentDialog", Members).Invoke(home,
                new object[] { "确认购买", "60 万能彩墨\n万能彩墨 × 60\n支付 1.00 USD\n沙箱测试，默认不发真实奖励", "继续购买", (Action)(() => { }) });
            Check(opened, "Existing sign confirmation reused for purchase");
            recharge.ApplyViewport(new Rect(0, 0, 1, 1), Rect.zero);
            Canvas.ForceUpdateCanvases();
            TMP_Text detail = recharge.FindText("SignMakeupDetails");
            detail.ForceMeshUpdate();
            Check(detail.rectTransform.rect.height >= 150f && !detail.isTextOverflowing, "Confirmation text fits the reused panel");
            VerifyControls(recharge);
            Render(camera, output, "purchase-confirmation");
            File.WriteAllText(Path.Combine(output, "result.txt"), "PASS " + checks + " UI checks; preview scene only; no API or payment requests.\n");
            Debug.Log("[SteamValidation] Passed " + checks + " panel checks. " + output);
        }
        catch (Exception exception)
        {
            File.WriteAllText(Path.Combine(output, "result.txt"), exception.ToString());
            throw;
        }
        finally { EditorSceneManager.ClosePreviewScene(scene); }
    }

    private static int VisibleCards(HomePageScenePanel panel)
    {
        return panel.GetComponentsInChildren<Transform>().Count(child => child.name.StartsWith("RechargeProductCard", StringComparison.Ordinal));
    }

    private static void VerifyControls(HomePageScenePanel panel)
    {
        Button[] controls = panel.GetComponentsInChildren<Button>();
        foreach (Button control in controls.Where(button => button.name.StartsWith("Steam", StringComparison.Ordinal)))
        {
            var corners = new Vector3[4];
            ((RectTransform)control.transform).GetWorldCorners(corners);
            Check(corners.All(corner => corner.x >= 0 && corner.x <= 1920 && corner.y >= 0 && corner.y <= 1080), control.name + " stays inside viewport");
        }
    }

    private static void Render(Camera camera, string output, string name)
    {
        Canvas.ForceUpdateCanvases();
        var target = new RenderTexture(1920, 1080, 24);
        var image = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
        RenderTexture previous = RenderTexture.active;
        try
        {
            camera.targetTexture = target;
            camera.Render();
            RenderTexture.active = target;
            image.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0);
            image.Apply();
            File.WriteAllBytes(Path.Combine(output, name + ".png"), image.EncodeToPNG());
        }
        finally
        {
            camera.targetTexture = null;
            RenderTexture.active = previous;
            UnityEngine.Object.DestroyImmediate(image);
            UnityEngine.Object.DestroyImmediate(target);
        }
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
        checks++;
    }
}
