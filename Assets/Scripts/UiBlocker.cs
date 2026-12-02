using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;

public static class UiBlocker
{
    // true bo'lsa, eski sinov panellari ham ko'rinadi
    public static bool LegacyGui = false;

    static readonly Dictionary<string, Rect> rects = new Dictionary<string, Rect>();

    public static void Set(string key, Rect guiRect, float scale)
    {
        rects[key] = new Rect(guiRect.x * scale, guiRect.y * scale,
                              guiRect.width * scale, guiRect.height * scale);
    }

    public static void Clear(string key)
    {
        rects.Remove(key);
    }

    public static bool IsOver(Vector2 mousePos)
    {
        var es = EventSystem.current;
        if (es != null)
        {
            if (es.IsPointerOverGameObject()) return true;
            for (int i = 0; i < Input.touchCount; i++)
                if (es.IsPointerOverGameObject(Input.GetTouch(i).fingerId)) return true;
        }

        Vector2 p = new Vector2(mousePos.x, Screen.height - mousePos.y);
        foreach (var kv in rects)
            if (kv.Value.Contains(p)) return true;
        return false;
    }
}