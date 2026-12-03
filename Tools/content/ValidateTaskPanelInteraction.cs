using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public static class ValidateTaskPanelInteraction
{
    public static void Validate()
    {
        if (!File.Exists("ProjectSettings/ContentStaging.json"))
            throw new BuildFailedException("Interaction validation requires the isolated staging project.");
        var scene = EditorSceneManager.OpenScene("Assets/_Project/Scenes/HomeScene.unity");
        GameObject panels = GameObject.Find("HomePanelsCanvas");
        Type homeType = Type.GetType("HomePageUI, WeijunGameProject", true);
        Component home = panels.GetComponentInChildren(homeType, true);
        Type panelType = Type.GetType("HomePageScenePanel, WeijunGameProject", true);
        ScrollRect scroll = panels.GetComponentsInChildren<ScrollRect>(true)
            .Single(candidate => candidate.name == "TaskRowsViewport");
        Component panel = scroll.GetComponentsInParent(panelType, true).First();
        foreach (GameObject root in scene.GetRootGameObjects()) root.SetActive(root == panels);
        foreach (Transform child in panels.transform) child.gameObject.SetActive(false);
        for (Transform current = scroll.transform; current != null; current = current.parent)
            current.gameObject.SetActive(true);
        Canvas canvas = panels.GetComponent<Canvas>();
        panels.GetComponent<CanvasScaler>().enabled = false;
        canvas.renderMode = RenderMode.WorldSpace;
        RectTransform canvasRect = (RectTransform)panels.transform;
        canvasRect.anchorMin = canvasRect.anchorMax = canvasRect.pivot = Vector2.zero;
        canvasRect.position = Vector3.zero;
        canvasRect.localScale = Vector3.one;
        canvasRect.sizeDelta = new Vector2(1920f, 1080f);
        Camera camera = new GameObject("TaskValidationCamera", typeof(Camera)).GetComponent<Camera>();
        camera.orthographic = true;
        camera.orthographicSize = 540f;
        camera.aspect = 1920f / 1080f;
        camera.transform.position = new Vector3(960f, 540f, -10f);
        var target = new RenderTexture(1920, 1080, 24);
        target.Create();
        camera.targetTexture = target;
        canvas.worldCamera = camera;
        GraphicRaycaster raycaster = panels.GetComponent<GraphicRaycaster>();
        RaycasterManager.GetRaycasters().Add(raycaster);
        EventSystem events = new GameObject("TaskValidationEvents", typeof(EventSystem)).GetComponent<EventSystem>();
        RectTransform template = (RectTransform)scroll.content.Find("TaskRow0");
        Vector2 rowPoint = new Vector2(200f, -50f);
        Canvas.ForceUpdateCanvases();
        camera.Render();
        Check(scroll.GetComponent<Graphic>() == null, "The published scene must reproduce the missing drag surface.");
        GameObject oldHit = Hit(events, ScreenPoint(scroll.viewport, rowPoint, camera));
        Check(oldHit == null || ExecuteEvents.GetEventHandler<IDragHandler>(oldHit) != scroll.gameObject,
            "The original task card must reproduce the missing drag handler.");
        Type taskType = homeType.GetNestedType("TaskDisplayItem", BindingFlags.NonPublic);
        MethodInfo render = homeType.GetMethod("RenderTaskSceneRows", BindingFlags.Instance | BindingFlags.NonPublic);
        Array tasks = Tasks(taskType, 12);
        render.Invoke(home, new object[] { panel.transform, tasks });
        Canvas.ForceUpdateCanvases();
        camera.Render();
        Check(scroll.content.rect.height > scroll.viewport.rect.height, "Long task lists must overflow the viewport.");
        RectTransform firstRow = (RectTransform)scroll.content.Find("TaskRowRuntime1");
        RectTransform secondRow = (RectTransform)scroll.content.Find("TaskRowRuntime2");
        RectTransform thirdRow = (RectTransform)scroll.content.Find("TaskRowRuntime3");
        RectTransform fourthRow = (RectTransform)scroll.content.Find("TaskRowRuntime4");
        float rowHeight = firstRow.rect.height * firstRow.localScale.y;
        Check(rowHeight > template.rect.height && Mathf.Approximately(firstRow.localScale.x, firstRow.localScale.y),
            "Task cards and their contents must enlarge uniformly.");
        Check(Mathf.Abs(thirdRow.anchoredPosition.y - rowHeight + scroll.viewport.rect.height) < 0.1f
            && fourthRow.anchoredPosition.y < -scroll.viewport.rect.height,
            "Exactly three complete rows must fit before scrolling.");
        Vector2 gapPoint = new Vector2(200f, (firstRow.anchoredPosition.y - rowHeight + secondRow.anchoredPosition.y) * 0.5f);
        Check(scroll.GetComponent<Image>().color.a == 0f, "The input surface must not cover the task artwork.");
        Drag(events, scroll, ScreenPoint(scroll.viewport, rowPoint, camera));
        Reset(scroll);
        Drag(events, scroll, ScreenPoint(scroll.viewport, gapPoint, camera));
        Reset(scroll);
        Button claim = scroll.content.Find("TaskRowRuntime1").GetComponentsInChildren<Button>(true)
            .Single(button => button.name == "TaskActionButton");
        RectTransform buttonRect = (RectTransform)claim.transform;
        Vector2 buttonPoint = RectTransformUtility.WorldToScreenPoint(camera, buttonRect.TransformPoint(buttonRect.rect.center));
        GameObject buttonHit = Hit(events, buttonPoint);
        Check(buttonHit != null && ExecuteEvents.GetEventHandler<IPointerClickHandler>(buttonHit) == claim.gameObject,
            "Claim buttons must still receive pointer clicks.");
        int clicks = 0;
        claim.onClick = new Button.ButtonClickedEvent();
        claim.onClick.AddListener(() => clicks++);
        ExecuteEvents.Execute(claim.gameObject, new PointerEventData(events) { button = PointerEventData.InputButton.Left },
            ExecuteEvents.pointerClickHandler);
        Check(clicks == 1, "An enabled claim button must invoke its click once.");
        Drag(events, scroll, buttonPoint);
        Check(clicks == 1, "Dragging must not invoke the claim callback.");
        Reset(scroll);
        claim.interactable = false;
        Drag(events, scroll, buttonPoint);
        Reset(scroll);
        scroll.OnScroll(new PointerEventData(events) { scrollDelta = new Vector2(0f, -3f) });
        Check(scroll.verticalNormalizedPosition < 0.999f, "Mouse wheel scrolling must remain available.");
        render.Invoke(home, new object[] { panel.transform, Tasks(taskType, 1) });
        Canvas.ForceUpdateCanvases();
        Check(Mathf.Abs(scroll.content.rect.height - scroll.viewport.rect.height) < 0.1f,
            "Switching to a short category must reset the content height.");
        float contentTop = scroll.viewport.InverseTransformPoint(
            scroll.content.TransformPoint(new Vector3(0f, scroll.content.rect.yMax, 0f))).y;
        Check(Mathf.Abs(contentTop - scroll.viewport.rect.yMax) < 0.1f, "Category changes must reset scrolling to the top.");
        Check(scroll.GetComponents<Graphic>().Length == 1, "Repeated refreshes must not duplicate the input surface.");
        render.Invoke(home, new object[] { panel.transform, Tasks(taskType, 0) });
        Check(scroll.content.Cast<Transform>().All(child => !child.gameObject.activeSelf), "Empty categories must hide task rows.");
        MethodInfo setVisible = panelType.GetMethod("SetVisible");
        foreach (bool visible in new[] { false, true, true, false, true })
        {
            setVisible.Invoke(panel, new object[] { visible });
            Check(panel.gameObject.activeSelf == visible, "Panel visibility changes must be immediate.");
        }
        Check(UnityEngine.Object.FindObjectsOfType<ComicPanelTransition>(true).Length == 0
            && UnityEngine.Object.FindObjectsOfType<PageTurnTransition>(true).Length == 0,
            "Panel changes must not create a transition overlay.");
        Check(PageTurnTransition.Enabled, "Actual scene page turns must remain enabled.");
        Canvas.ForceUpdateCanvases();
        render.Invoke(home, new object[] { panel.transform, Tasks(taskType, 12) });
        Canvas.ForceUpdateCanvases();
        camera.Render();
        Drag(events, scroll, ScreenPoint(scroll.viewport, rowPoint, camera));
        Debug.Log("[TaskPanelInteractionCheck] PASS: old drag failure reproduced; card/gap/button/disabled-button drags; claim click; wheel; long/short/empty categories; immediate panel visibility; scene transition retained.");
        RaycasterManager.GetRaycasters().Remove(raycaster);
        camera.targetTexture = null;
        target.Release();
        UnityEngine.Object.DestroyImmediate(target);
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
    }

    private static Array Tasks(Type taskType, int count)
    {
        Array tasks = Array.CreateInstance(taskType, count);
        for (int index = 0; index < count; index++)
            tasks.SetValue(Activator.CreateInstance(taskType, new object[] {
                "validation_" + index, "任务 " + index, "滚动验证", 1, 1, "Gold", "金币", 1,
                false, null, true, (long)index + 1, "COMPLETED", null }), index);
        return tasks;
    }

    private static Vector2 ScreenPoint(RectTransform viewport, Vector2 offset, Camera camera)
    {
        return RectTransformUtility.WorldToScreenPoint(camera,
            viewport.TransformPoint(new Vector3(viewport.rect.xMin + offset.x, viewport.rect.yMax + offset.y, 0f)));
    }

    private static GameObject Hit(EventSystem events, Vector2 position)
    {
        var results = new List<RaycastResult>();
        events.RaycastAll(new PointerEventData(events) { position = position }, results);
        return results.Count == 0 ? null : results[0].gameObject;
    }

    private static void Drag(EventSystem events, ScrollRect scroll, Vector2 start)
    {
        GameObject hit = Hit(events, start);
        Check(hit != null, "The drag point must hit the task UI: " + start);
        GameObject handler = ExecuteEvents.GetEventHandler<IDragHandler>(hit);
        Check(handler == scroll.gameObject, "Task dragging must reach the ScrollRect; hit=" + hit.name);
        var results = new List<RaycastResult>();
        var pointer = new PointerEventData(events) { position = start, button = PointerEventData.InputButton.Left };
        events.RaycastAll(pointer, results);
        pointer.pointerPressRaycast = results[0];
        pointer.pointerDrag = handler;
        float before = scroll.verticalNormalizedPosition;
        ExecuteEvents.Execute(handler, pointer, ExecuteEvents.initializePotentialDrag);
        ExecuteEvents.Execute(handler, pointer, ExecuteEvents.beginDragHandler);
        pointer.position += Vector2.up * 120f;
        pointer.delta = Vector2.up * 120f;
        ExecuteEvents.Execute(handler, pointer, ExecuteEvents.dragHandler);
        ExecuteEvents.Execute(handler, pointer, ExecuteEvents.endDragHandler);
        Check(scroll.verticalNormalizedPosition < before - 0.001f, "A drag must move the task list.");
    }

    private static void Reset(ScrollRect scroll)
    {
        scroll.StopMovement();
        scroll.verticalNormalizedPosition = 1f;
        Canvas.ForceUpdateCanvases();
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new BuildFailedException(message);
    }
}
