using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using TMPro;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class ValidateResourceBubblePlacement
{
    private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
    private const BindingFlags PrivateStatic = BindingFlags.Static | BindingFlags.NonPublic;
    private static int checks;
    private static int cases;
    [Serializable] private sealed class Profile { public string outputDirectory; }

    public static void Run()
    {
        Profile profile = JsonUtility.FromJson<Profile>(File.ReadAllText("ProjectSettings/WindowsRelease.json"));
        string output = Path.Combine(Path.GetDirectoryName(profile.outputDirectory), "Checks");
        Directory.CreateDirectory(output);
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        BackendGameService service = new GameObject("Offline Bubble Check").AddComponent<BackendGameService>();
        typeof(BackendGameService).GetField("<Instance>k__BackingField", PrivateStatic).SetValue(null, service);
        typeof(BackendGameService).GetField("<CurrentWorkState>k__BackingField", PrivateInstance).SetValue(service,
            new ProductionWorkStateResponse { productionRunning = false, remainingWorkSeconds = 3600 });
        var slots = new List<LandSlotController>();
        var bubbles = new List<ResourceBubbleController>();
        Bounds allBounds = new Bounds();
        for (int index = 0; index < 32; index++)
        {
            Sprite shape = Resources.Load<Sprite>("SimulationLandShapes/" + (index + 1));
            Check(shape != null, "Original land shape exists.");
            LandSlotController slot = new GameObject("Land " + (index + 1)).AddComponent<LandSlotController>();
            slot.SetSimulationShapeSprite(shape, new Vector3(index % 8 * 3.2f, -(index / 8) * 3.6f));
            if (index == 0) allBounds = slot.Collider.bounds;
            else allBounds.Encapsulate(slot.Collider.bounds);
            object[] portraitArgs = { Vector2.zero, 0f };
            bool cornerFound = (bool)Invoke(slot, "TryGetResidentCorner", portraitArgs);
            Check(cornerFound, "Portrait fits actual shape " + (index + 1));
            SpriteRenderer portrait = new GameObject("Resident Portrait Frame").AddComponent<SpriteRenderer>();
            portrait.transform.SetParent(slot.transform, false);
            Sprite portraitSprite = (Sprite)typeof(LandSlotController).GetMethod("GetUnknownResidentPortrait", PrivateStatic).Invoke(null, null);
            Invoke(slot, "SetResidentRenderer", portrait, portraitSprite, (Vector2)portraitArgs[0], (float)portraitArgs[1] * 2f, 0);
            Set(slot, "residentPortraitFrame", portrait);
            Set(slot, "residentPortraitCenter", portraitArgs[0]);
            Set(slot, "residentPortraitRadius", portraitArgs[1]);
            ResourceBubbleController bubble = new GameObject("Resource Bubble").AddComponent<ResourceBubbleController>();
            bubble.transform.SetParent(slot.transform, false);
            bubble.transform.localPosition = (Vector3)Invoke(slot, "CalculateResourceBubbleLocalPosition");
            bubble.Initialize(slot);
            string layer = Get<string>(slot, "buildingSortingLayer");
            int order = (int)Invoke(slot, "GetRuntimeSortingOrder") + Get<int>(slot, "resourceBubbleSortingOrderOffset");
            for (int portraitState = 0; portraitState < 2; portraitState++)
            {
                portrait.enabled = portraitState != 0;
                for (int mode = 0; mode < 3; mode++)
                {
                    if (mode == 0) bubble.ShowProducing("小麦", 3600, 2724, true, layer, order);
                    else bubble.ShowReady(new[] { new ResourceBubbleOutput("小麦", "小麦", mode == 1 ? 123 : 123456789),
                        new ResourceBubbleOutput("金币", "金币", 42) }, mode == 2, layer, order);
                    foreach (float scale in new[] { .005f, .01f, .02f, .04f })
                    {
                        foreach (float animation in new[] { .2f, 1f, 1.18f })
                        {
                            Transform tag = Get<Transform>(bubble, "tagRoot");
                            tag.localRotation = Quaternion.Euler(0, 0, mode == 2 ? 2f : 0f);
                            Invoke(bubble, "ApplyPlacement", new Vector3(4, -4), scale, animation);
                            CheckPlacement(slot, bubble, mode == 0);
                        }
                        Vector3 stable = Get<Transform>(bubble, "visual").localPosition;
                        Invoke(bubble, "ApplyPlacement", new Vector3(4, -4), scale, 1.18f);
                        Check((Get<Transform>(bubble, "visual").localPosition - stable).sqrMagnitude < .000001f, "Placement stays stable between repeated frames.");
                        cases++;
                    }
                }
            }
            portrait.enabled = true;
            if (index % 2 == 0) bubble.ShowProducing("小麦", 300, 164, true, layer, order);
            else bubble.ShowReady(new[] { new ResourceBubbleOutput("小麦", "小麦", 123) }, false, layer, order);
            Invoke(bubble, "ApplyPlacement", Vector3.zero, .012f, 1f);
            slots.Add(slot);
            bubbles.Add(bubble);
        }
        Render(allBounds, output, 1280, 720);
        Render(allBounds, output, 1920, 1080);
        CheckInvalidAndConcaveShapes();
        File.WriteAllText(Path.Combine(output, "resource-bubble-placement.json"), "{\"passed\":true,\"shapes\":32,\"cases\":" + cases + ",\"checks\":" + checks + ",\"renders\":2}");
        Debug.Log("[ResourceBubblePlacement] PASS " + cases + " cases, " + checks + " checks; all 32 land shapes, portraits, ready/producing, zoom and animation.");
    }

    private static void CheckPlacement(LandSlotController slot, ResourceBubbleController bubble, bool producing)
    {
        Transform visual = Get<Transform>(bubble, "visual");
        Check(visual.gameObject.activeSelf && visual.localScale.x > 0f, "Bubble remains visible.");
        Check(Mathf.Approximately(visual.localScale.x, visual.localScale.y), "Icons and text scale uniformly.");
        Vector2 center = Get<Vector2>(bubble, "placementCenter");
        float radius = Get<float>(bubble, "footprintRadius") * Get<float>(bubble, "placementScale");
        Physics2D.SyncTransforms();
        for (int point = 0; point < 32; point++)
        {
            float angle = point * Mathf.PI / 16f;
            Vector2 local = center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius * .999f;
            Check(slot.Collider.OverlapPoint(slot.transform.TransformPoint(local)), "Animation envelope stays inside its own polygon: " + slot.name);
        }
        if (slot.TryGetResidentPortraitCircle(out Vector2 portraitCenter, out float portraitRadius))
            Check(Vector2.Distance(center, portraitCenter) + .0001f >= radius + portraitRadius, "Bubble avoids resident portrait.");
        foreach (Renderer renderer in visual.GetComponentsInChildren<Renderer>())
        {
            if (!renderer.enabled) continue;
            TMP_Text text = renderer.GetComponent<TMP_Text>();
            if (text != null) text.ForceMeshUpdate();
            Bounds bounds = renderer.localBounds;
            for (int corner = 0; corner < 4; corner++)
            {
                Vector3 local = new Vector3((corner & 1) == 0 ? bounds.min.x : bounds.max.x,
                    (corner & 2) == 0 ? bounds.min.y : bounds.max.y, 0);
                Check(slot.Collider.OverlapPoint(renderer.transform.TransformPoint(local)), "Rendered content stays in the building's cell: " + renderer.name + " / " + slot.name);
            }
        }
        Check(Get<BoxCollider2D>(bubble, "clickCollider").enabled == !producing, "Only collectible output has a click target.");
    }

    private static void CheckInvalidAndConcaveShapes()
    {
        Check(!ResourceBubblePlacement.TryFit(Array.Empty<Vector2>(), Vector2.zero, 1f, false, Vector2.zero, 0f, out _, out _), "Invalid polygon does not place a bubble in another cell.");
        Vector2[] polygon = { new Vector2(0, 0), new Vector2(4, 0), new Vector2(4, 1), new Vector2(1, 1), new Vector2(1, 4), new Vector2(0, 4) };
        Check(ResourceBubblePlacement.TryFit(polygon, new Vector2(3, 3), 3f, true, new Vector2(.5f, .5f), .2f, out Vector2 center, out float radius)
            && radius > 0f && radius < 3f && (center.x < 1f || center.y < 1f), "Concave cell shrinks and repositions inside its own outline.");
    }

    private static void Render(Bounds bounds, string output, int width, int height)
    {
        Camera camera = new GameObject("Placement Capture").AddComponent<Camera>();
        camera.enabled = false;
        camera.orthographic = true;
        camera.aspect = (float)width / height;
        camera.orthographicSize = Mathf.Max(bounds.extents.y, bounds.extents.x / camera.aspect) + .4f;
        camera.transform.position = new Vector3(bounds.center.x, bounds.center.y, -20);
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(.86f, .81f, .72f);
        RenderTexture target = new RenderTexture(width, height, 24);
        target.Create();
        camera.targetTexture = target;
        UnityEngine.Rendering.SortingGroup.UpdateAllSortingGroups();
        camera.Render();
        RenderTexture.active = target;
        Texture2D image = new Texture2D(width, height, TextureFormat.RGB24, false);
        image.ReadPixels(new Rect(0, 0, width, height), 0, 0);
        image.Apply();
        int indicatorPixels = 0;
        foreach (Color32 pixel in image.GetPixels32())
            if (pixel.r < 110 && pixel.g < 90 && pixel.b < 80) indicatorPixels++;
        Check(indicatorPixels > 100, "Captured preview contains visible production and collection indicators.");
        File.WriteAllBytes(Path.Combine(output, "resource-bubble-placement-" + width + "x" + height + ".png"), image.EncodeToPNG());
        RenderTexture.active = null;
        camera.targetTexture = null;
        target.Release();
        UnityEngine.Object.DestroyImmediate(image);
        UnityEngine.Object.DestroyImmediate(target);
        UnityEngine.Object.DestroyImmediate(camera.gameObject);
    }

    private static object Invoke(object target, string method, params object[] arguments) => target.GetType().GetMethod(method, PrivateInstance).Invoke(target, arguments);
    private static void Set(object target, string field, object value) => target.GetType().GetField(field, PrivateInstance).SetValue(target, value);
    private static T Get<T>(object target, string field) => (T)target.GetType().GetField(field, PrivateInstance).GetValue(target);
    private static void Check(bool passed, string message)
    {
        checks++;
        if (!passed) throw new BuildFailedException(message);
    }
}
