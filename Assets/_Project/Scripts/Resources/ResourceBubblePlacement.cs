using UnityEngine;

public static class ResourceBubblePlacement
{
    public static bool TryFit(Vector2[] polygon, Vector2 preferred, float radius, bool avoidPortrait,
        Vector2 portraitCenter, float portraitRadius, out Vector2 center, out float fittedRadius)
    {
        center = preferred;
        fittedRadius = 0f;
        if (polygon == null || polygon.Length < 3 || radius <= 0f) return false;
        Vector2 minimum = polygon[0];
        Vector2 maximum = polygon[0];
        foreach (Vector2 point in polygon)
        {
            minimum = Vector2.Min(minimum, point);
            maximum = Vector2.Max(maximum, point);
        }
        float inset = Mathf.Min(maximum.x - minimum.x, maximum.y - minimum.y) * .01f;
        float requiredRadius = radius + inset;
        float available = Clearance(preferred, polygon, avoidPortrait, portraitCenter, portraitRadius);
        if (available >= requiredRadius)
        {
            fittedRadius = radius;
            return true;
        }
        float bestDistance = float.PositiveInfinity;
        Vector2 step = (maximum - minimum) / 32f;
        for (int row = 0; row <= 32; row++)
        for (int column = 0; column <= 32; column++)
        {
            Vector2 candidate = minimum + Vector2.Scale(step, new Vector2(column, row));
            Consider(candidate, polygon, preferred, requiredRadius, avoidPortrait, portraitCenter, portraitRadius,
                ref center, ref fittedRadius, ref bestDistance);
        }
        for (int pass = 0; pass < 3; pass++)
        {
            Vector2 origin = center;
            step *= .25f;
            for (int row = -4; row <= 4; row++)
            for (int column = -4; column <= 4; column++)
                Consider(origin + Vector2.Scale(step, new Vector2(column, row)), polygon, preferred, requiredRadius,
                    avoidPortrait, portraitCenter, portraitRadius, ref center, ref fittedRadius, ref bestDistance);
        }
        fittedRadius = Mathf.Min(radius, Mathf.Max(0f, fittedRadius - inset));
        return fittedRadius > .0001f;
    }

    private static void Consider(Vector2 candidate, Vector2[] polygon, Vector2 preferred, float radius,
        bool avoidPortrait, Vector2 portraitCenter, float portraitRadius, ref Vector2 center,
        ref float fittedRadius, ref float bestDistance)
    {
        float available = Mathf.Min(radius, Clearance(candidate, polygon, avoidPortrait, portraitCenter, portraitRadius));
        float distance = (candidate - preferred).sqrMagnitude;
        if (available <= 0f || available < fittedRadius || available == fittedRadius && distance >= bestDistance) return;
        center = candidate;
        fittedRadius = available;
        bestDistance = distance;
    }

    private static float Clearance(Vector2 point, Vector2[] polygon, bool avoidPortrait, Vector2 portraitCenter, float portraitRadius)
    {
        bool inside = false;
        float nearestEdgeSquared = float.PositiveInfinity;
        for (int index = 0, previous = polygon.Length - 1; index < polygon.Length; previous = index++)
        {
            Vector2 start = polygon[previous];
            Vector2 end = polygon[index];
            if ((start.y > point.y) != (end.y > point.y)
                && point.x < (end.x - start.x) * (point.y - start.y) / (end.y - start.y) + start.x)
                inside = !inside;
            Vector2 edge = end - start;
            float along = Mathf.Clamp01(Vector2.Dot(point - start, edge) / Mathf.Max(.000001f, edge.sqrMagnitude));
            nearestEdgeSquared = Mathf.Min(nearestEdgeSquared, (point - (start + along * edge)).sqrMagnitude);
        }
        if (!inside) return 0f;
        float clearance = Mathf.Sqrt(nearestEdgeSquared);
        if (avoidPortrait) clearance = Mathf.Min(clearance, Vector2.Distance(point, portraitCenter) - portraitRadius);
        return Mathf.Max(0f, clearance);
    }
}
