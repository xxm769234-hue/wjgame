using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public static class ValidateSelectedUiMerge
{
    private const BindingFlags Flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    private static Component home;
    private static Type homeType;
    private static Type panelType;
    private static RectTransform viewport;
    private static Camera captureCamera;

    public static void Verify(Component controller, Dictionary<string, Component> panels, RectTransform canvas, Camera camera)
    {
        home = controller;
        homeType = controller.GetType();
        panelType = panels["Role"].GetType();
        viewport = canvas;
        captureCamera = camera;
        foreach (Component panel in panels.Values) panel.gameObject.SetActive(false);
        Component profile = panels["AccountProfile"];
        profile.gameObject.SetActive(true);
        Call("RefreshAccountProfileScenePanel", Root(profile), "");
        GameObject avatar = (GameObject)Call("EnsurePresetAvatarPicker", Root(profile));
        avatar.SetActive(true);
        VerifyModal(profile, avatar.transform, "ProfileAvatarPickerCard", "avatar");
        avatar.SetActive(false);
        profile.gameObject.SetActive(false);

        Component role = panels["Role"];
        role.gameObject.SetActive(true);
        foreach (string prefix in new[] { "RoleEquipment", "RoleGrowth" })
        {
            Transform overlay = Find(Root(role), prefix + "Overlay");
            overlay.gameObject.SetActive(true);
            VerifyModal(role, overlay, prefix + "Card", prefix);
            overlay.gameObject.SetActive(false);
        }
        role.gameObject.SetActive(false);

        Component equipment = panels["Equipment"];
        equipment.gameObject.SetActive(true);
        Set("equipmentPanelObject", equipment.gameObject);
        Set("equipmentServerBacked", false);
        Type itemType = homeType.GetNestedType("InventoryItemResponse", Flags);
        Array items = Array.CreateInstance(itemType, 18);
        for (int index = 0; index < items.Length; index++)
            items.SetValue(JsonUtility.FromJson("{\"playerEquipmentId\":" + (9001 + index)
                + ",\"equipmentId\":1,\"equipmentKey\":\"weapon_common\",\"itemKey\":\"weapon_common\",\"equipmentType\":\"weapon\",\"itemType\":\"EQUIPMENT\",\"name\":\"测试长名称武器" + index
                + "\",\"quality\":\"COMMON\",\"level\":5,\"quantity\":1}", itemType), index);
        Set("currentEquipmentItems", items);
        Call("RenderEquipmentScenePanel", Root(equipment));
        ScrollRect categories = Find(Root(equipment), "EquipmentCategory").GetComponent<ScrollRect>();
        Check(categories != null && categories.viewport.GetComponent<RectMask2D>() != null,
            "Equipment categories use a clipped scroll viewport");
        ScrollRect itemScroll = Find(Root(equipment), "EquipmentItemsViewport").GetComponent<ScrollRect>();
        IList rows = (IList)homeType.GetField("_equipmentRows", Flags).GetValue(home);
        Check(rows.Count >= 18, "Equipment list retains every generated item");
        for (int index = 0; index < items.Length; index++)
        {
            RectTransform row = (RectTransform)rows[index];
            Check(row.rect.width <= 104.1f && row.rect.width > 90f, "Equipment cell width fits three columns " + index);
        }
        Call("RevealEquipmentRow", Root(equipment), 17);
        Canvas.ForceUpdateCanvases();
        Rect lastBounds = Bounds((RectTransform)rows[17], itemScroll.viewport);
        Check(lastBounds.yMin >= itemScroll.viewport.rect.yMin - 1f && lastBounds.yMax <= itemScroll.viewport.rect.yMax + 1f,
            "Selected equipment scrolls into the visible area");
        Capture("selected-equipment-list");
        equipment.gameObject.SetActive(false);

        Component activity = panels["NewbieSign"];
        activity.gameObject.SetActive(true);
        Type planType = homeType.GetNestedType("SignInPlanResponse", Flags);
        object plan = JsonUtility.FromJson("{\"planCode\":\"SPRING\",\"planType\":\"EVENT_CALENDAR\",\"planName\":\"节日签到\",\"planDescription\":\"活动期间每日签到，领取对应奖励。\",\"startsAt\":\"2026-12-15\",\"expiresAt\":\"2026-12-31\",\"activityStartTime\":\"旧日期\"}", planType);
        Check((bool)Call("IsActivitySignPlan", plan), "EVENT_CALENDAR appears in activity plans");
        Check((string)Call("FormatActivityDate", plan) == "2026-12-15 - 2026-12-31", "Activity dates use startsAt and expiresAt");
        Check((string)Call("BuildActivityDescription", plan) == "活动期间每日签到，领取对应奖励。", "Server plan description is shown verbatim");
        Call("ConfigureActivityDetails", Root(activity), plan, "");
        Call("ApplyActivityHeader", Root(activity));
        IList cards = (IList)Call("PrepareActivitySignSceneCards", Root(activity), 12);
        IList positions = (IList)homeType.GetField("_activitySignCardPositions", Flags).GetValue(home);
        Check(cards.Count >= 12 && positions.Count > 0, "Activity cards support more days than one page");
        for (int index = 0; index < positions.Count; index++)
        {
            RectTransform card = (RectTransform)(Transform)cards[index];
            card.gameObject.SetActive(true);
            card.anchoredPosition = (Vector2)positions[index];
            if (index > 0)
            {
                Rect before = Bounds((RectTransform)(Transform)cards[index - 1], (RectTransform)card.parent);
                Check(before.xMax < Bounds(card, (RectTransform)card.parent).xMin,
                    "Activity reward cards retain spacing " + index);
            }
        }
        Apply(activity);
        Capture("selected-activity-layout");
        Call("ConfigureActivityDetails", Root(activity), null, "当前暂无可参加的活动");
        Check(!Find(Root(activity), "Explain").gameObject.activeSelf && !Find(Root(activity), "Data").gameObject.activeSelf,
            "Empty activity does not retain the previous dates or description");
        activity.gameObject.SetActive(false);
    }

    private static void VerifyModal(Component panel, Transform overlay, string cardName, string label)
    {
        RectTransform card = (RectTransform)Find(overlay, cardName);
        foreach (Vector2 size in new[] { new Vector2(960, 540), new Vector2(1440, 1080), new Vector2(2560, 1080) })
        {
            viewport.sizeDelta = size;
            captureCamera.orthographicSize = size.y / 2f;
            captureCamera.aspect = size.x / size.y;
            Apply(panel);
            Rect shade = Bounds((RectTransform)overlay.Find("FullScreenShade"), viewport);
            Check(Mathf.Abs(shade.xMin - viewport.rect.xMin) < .5f && Mathf.Abs(shade.xMax - viewport.rect.xMax) < .5f
                && Mathf.Abs(shade.yMin - viewport.rect.yMin) < .5f && Mathf.Abs(shade.yMax - viewport.rect.yMax) < .5f,
                "Modal shade covers the full viewport " + label + size);
            Image image = overlay.Find("FullScreenShade").GetComponent<Image>();
            Check(image.raycastTarget && Mathf.Abs(image.color.a - .26f) < .001f && image.color.r > image.color.b,
                "Modal uses a warm 26% input-blocking shade " + label + size);
            Rect bounds = Bounds(card, viewport);
            Check(Vector2.Distance(bounds.center, viewport.rect.center) < 1f, "Modal card stays centered " + label + size);
            Check(bounds.xMin >= viewport.rect.xMin && bounds.xMax <= viewport.rect.xMax
                && bounds.yMin >= viewport.rect.yMin && bounds.yMax <= viewport.rect.yMax,
                "Modal card fits the viewport " + label + size);
            var controls = card.GetComponentsInChildren<Button>(true).ToDictionary(button => button, button => ((RectTransform)button.transform).anchoredPosition);
            Vector3 parentScale = panel.transform.localScale;
            for (int refresh = 0; refresh < 3; refresh++) Apply(panel);
            Check(Vector3.Distance(parentScale, panel.transform.localScale) < .001f, "Dialog refresh cannot resize its parent panel " + label + size);
            Check(controls.All(pair => Vector2.Distance(((RectTransform)pair.Key.transform).anchoredPosition, pair.Value) < .01f),
                "Dialog controls retain internal positions across refreshes " + label + size);
            if (size.x == 960) Capture("selected-modal-" + label);
        }
    }

    private static object Call(string name, params object[] args)
    {
        MethodInfo method = homeType.GetMethod(name, Flags);
        return method.Invoke(home, method.GetParameters().Select((parameter, index) => index < args.Length ? args[index] : parameter.DefaultValue).ToArray());
    }
    private static void Set(string name, object value) => homeType.GetField(name, Flags).SetValue(home, value);
    private static Transform Root(Component panel) => (Transform)panelType.GetProperty("PanelRoot").GetValue(panel);
    private static Transform Find(Transform root, string name) => root.GetComponentsInChildren<Transform>(true).First(child => child.name == name);
    private static void Check(bool valid, string message) => ValidateProfileEquipmentMoyuan.Check(valid, message);
    private static void Apply(Component panel)
    {
        panelType.GetMethod("ApplyViewport").Invoke(panel, new object[] { new Rect(0, 0, 1, 1), Rect.zero });
        Canvas.ForceUpdateCanvases();
    }
    private static Rect Bounds(RectTransform rectangle, RectTransform relative)
    {
        Vector3[] corners = new Vector3[4];
        rectangle.GetWorldCorners(corners);
        Vector2 minimum = relative.InverseTransformPoint(corners[0]);
        Vector2 maximum = relative.InverseTransformPoint(corners[2]);
        return Rect.MinMaxRect(minimum.x, minimum.y, maximum.x, maximum.y);
    }
    private static void Capture(string name)
    {
        if (captureCamera.targetTexture.width != (int)viewport.rect.width || captureCamera.targetTexture.height != (int)viewport.rect.height)
        {
            RenderTexture oldTarget = captureCamera.targetTexture;
            captureCamera.targetTexture = new RenderTexture((int)viewport.rect.width, (int)viewport.rect.height, 24);
            oldTarget.Release();
            UnityEngine.Object.Destroy(oldTarget);
        }
        captureCamera.Render();
        RenderTexture previous = RenderTexture.active;
        RenderTexture.active = captureCamera.targetTexture;
        Texture2D texture = new Texture2D(captureCamera.targetTexture.width, captureCamera.targetTexture.height, TextureFormat.RGB24, false);
        texture.ReadPixels(new Rect(0, 0, texture.width, texture.height), 0, 0);
        texture.Apply();
        File.WriteAllBytes(Path.Combine(ValidateProfileEquipmentMoyuan.Output, name + ".png"), texture.EncodeToPNG());
        UnityEngine.Object.Destroy(texture);
        RenderTexture.active = previous;
    }
}
