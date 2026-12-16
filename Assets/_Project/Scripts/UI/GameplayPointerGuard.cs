using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public static class GameplayPointerGuard
{
    private static readonly List<RaycastResult> hits = new List<RaycastResult>();

    public static bool IsCurrentPointerBlocked()
    {
        if (ProductionWorkTimePanel.BlocksWorldInput) return true;
        if (Input.touchCount > 0)
        {
            for (int index = 0; index < Input.touchCount; index++)
            {
                Touch touch = Input.GetTouch(index);
                if (IsBlocked(touch.position, touch.fingerId)) return true;
            }
            return false;
        }
        return IsBlocked(Input.mousePosition);
    }

    public static bool IsBlocked(Vector2 position, int pointerId = -1)
    {
        if (ProductionWorkTimePanel.BlocksWorldInput) return true;
        EventSystem events = EventSystem.current;
        if (events == null) return false;
        hits.Clear();
        events.RaycastAll(new PointerEventData(events) { position = position, pointerId = pointerId }, hits);
        bool blocked = false;
        foreach (RaycastResult hit in hits)
        {
            if (!(hit.module is GraphicRaycaster)) continue;
            blocked = true;
            break;
        }
        hits.Clear();
        return blocked;
    }
}
