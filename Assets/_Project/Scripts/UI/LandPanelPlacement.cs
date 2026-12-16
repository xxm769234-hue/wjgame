using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public static class LandPanelPlacement
{
    public static bool TryPlace(Rect available, Vector2 preferredSize, Vector2 preferredCenter,
        IReadOnlyList<Rect> obstacles, out Rect placement)
    {
        placement = default;
        if (available.width <= 0f || available.height <= 0f || preferredSize.x <= 0f || preferredSize.y <= 0f) return false;
        var spaces = new List<Rect> { available };
        foreach (Rect obstacle in obstacles)
        {
            for (int index = spaces.Count - 1; index >= 0; index--)
            {
                Rect space = spaces[index];
                if (!space.Overlaps(obstacle)) continue;
                spaces.RemoveAt(index);
                if (obstacle.xMin > space.xMin) spaces.Add(Rect.MinMaxRect(space.xMin, space.yMin, obstacle.xMin, space.yMax));
                if (obstacle.xMax < space.xMax) spaces.Add(Rect.MinMaxRect(obstacle.xMax, space.yMin, space.xMax, space.yMax));
                if (obstacle.yMin > space.yMin) spaces.Add(Rect.MinMaxRect(space.xMin, space.yMin, space.xMax, obstacle.yMin));
                if (obstacle.yMax < space.yMax) spaces.Add(Rect.MinMaxRect(space.xMin, obstacle.yMax, space.xMax, space.yMax));
            }
            for (int index = spaces.Count - 1; index >= 0; index--)
            {
                for (int other = 0; other < spaces.Count; other++)
                {
                    if (index == other || !Contains(spaces[other], spaces[index])) continue;
                    spaces.RemoveAt(index);
                    break;
                }
            }
        }
        float bestScale = 0f;
        float bestDistance = float.PositiveInfinity;
        foreach (Rect space in spaces)
        {
            float scale = Mathf.Min(1f, space.width / preferredSize.x, space.height / preferredSize.y);
            Vector2 size = preferredSize * scale;
            Vector2 center = new Vector2(Mathf.Clamp(preferredCenter.x, space.xMin + size.x * .5f, space.xMax - size.x * .5f),
                Mathf.Clamp(preferredCenter.y, space.yMin + size.y * .5f, space.yMax - size.y * .5f));
            float distance = (center - preferredCenter).sqrMagnitude;
            if (scale < bestScale - .0001f || Mathf.Abs(scale - bestScale) < .0001f && distance >= bestDistance) continue;
            bestScale = scale;
            bestDistance = distance;
            placement = new Rect(center - size * .5f, size);
        }
        return bestScale > 0f;
    }

    public static void CollectButtonBounds(RectTransform panel, List<Rect> obstacles, float gap)
    {
        obstacles.Clear();
        foreach (Button button in Object.FindObjectsByType<Button>(FindObjectsSortMode.None))
        {
            if (!button.isActiveAndEnabled || button.transform.IsChildOf(panel) || !IsVisible(button.transform)
                || IsFollowingTutorial(button.transform)) continue;
            Canvas canvas = button.GetComponentInParent<Canvas>();
            if (canvas == null || !canvas.isActiveAndEnabled) continue;
            Camera camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            if (canvas.renderMode != RenderMode.ScreenSpaceOverlay && camera == null) continue;
            Rect bounds = ScreenBounds((RectTransform)button.transform, camera);
            foreach (Graphic graphic in button.GetComponentsInChildren<Graphic>())
            {
                if (!graphic.isActiveAndEnabled || graphic.color.a <= .01f) continue;
                Rect graphicBounds = ScreenBounds(graphic.rectTransform, camera);
                bounds = Rect.MinMaxRect(Mathf.Min(bounds.xMin, graphicBounds.xMin), Mathf.Min(bounds.yMin, graphicBounds.yMin),
                    Mathf.Max(bounds.xMax, graphicBounds.xMax), Mathf.Max(bounds.yMax, graphicBounds.yMax));
            }
            obstacles.Add(Rect.MinMaxRect(bounds.xMin - gap, bounds.yMin - gap, bounds.xMax + gap, bounds.yMax + gap));
        }
    }

    private static bool IsFollowingTutorial(Transform target)
    {
        for (Transform current = target; current != null; current = current.parent)
            if (current.GetComponent("PlayerOnboardingManager") != null
                || current.GetComponent<PlayerOnboardingGameplayBridge>() != null
                || current.name == "OnboardingWorldTargetCanvas") return true;
        return false;
    }

    public static Rect ScreenBounds(RectTransform rect, Camera camera)
    {
        var corners = new Vector3[4];
        rect.GetWorldCorners(corners);
        Vector2 minimum = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
        Vector2 maximum = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
        foreach (Vector3 corner in corners)
        {
            Vector2 point = RectTransformUtility.WorldToScreenPoint(camera, corner);
            minimum = Vector2.Min(minimum, point);
            maximum = Vector2.Max(maximum, point);
        }
        return Rect.MinMaxRect(minimum.x, minimum.y, maximum.x, maximum.y);
    }

    private static bool IsVisible(Transform target)
    {
        foreach (CanvasGroup group in target.GetComponentsInParent<CanvasGroup>())
        {
            if (!group.enabled) continue;
            if (group.alpha <= .01f) return false;
            if (group.ignoreParentGroups) break;
        }
        return true;
    }

    private static bool Contains(Rect outer, Rect inner) => outer.xMin <= inner.xMin && outer.yMin <= inner.yMin
        && outer.xMax >= inner.xMax && outer.yMax >= inner.yMax;
}
