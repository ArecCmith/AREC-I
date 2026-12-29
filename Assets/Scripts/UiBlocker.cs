using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;

// Tugma, panel yoki oyna ustiga bosilganini aniqlaydi: ostidagi xarita bosilmasin.
// Telefonda barmoq ko'tarilgan paytda EventSystem barmoqni allaqachon unutgan bo'ladi, bosilgan oyna ham
// yopilib ulgurishi mumkin. Shuning uchun bosish BOSHLANGAN payt eslab qolinadi.
public static class UiBlocker
{
    // true bo'lsa, eski sinov panellari ham ko'rinadi
    public static bool LegacyGui = false;

    static readonly Dictionary<string, Rect> rects = new Dictionary<string, Rect>();
    static readonly List<RaycastResult> hits = new List<RaycastResult>();
    static PointerEventData data;
    static EventSystem dataOwner;
    static bool pressOnUi;       // hozirgi (yoki shu kadrda tugagan) bosish tugma ustida boshlanganmi

    public static void Set(string key, Rect guiRect, float scale)
    {
        rects[key] = new Rect(guiRect.x * scale, guiRect.y * scale,
                              guiRect.width * scale, guiRect.height * scale);
    }

    public static void Clear(string key)
    {
        rects.Remove(key);
    }

    public static bool IsOver(Vector2 screenPos)
    {
        bool pressed = Input.touchCount > 0 || Input.GetMouseButton(0) || Input.GetMouseButtonUp(0);
        return (pressed && pressOnUi) || HitsUi(screenPos);
    }

    static bool HitsUi(Vector2 screenPos)
    {
        var es = EventSystem.current;
        if (es != null)
        {
            if (data == null || dataOwner != es) { data = new PointerEventData(es); dataOwner = es; }
            data.position = screenPos;
            hits.Clear();
            es.RaycastAll(data, hits);
            if (hits.Count > 0) return true;
        }
        Vector2 p = new Vector2(screenPos.x, Screen.height - screenPos.y);
        foreach (var kv in rects)
            if (kv.Value.Contains(p)) return true;
        return false;
    }

    // UiPressWatcher har kadr, hamma narsadan oldin chaqiradi
    public static void Watch()
    {
        for (int i = 0; i < Input.touchCount; i++)
        {
            var t = Input.GetTouch(i);
            if (t.phase != TouchPhase.Began) continue;
            bool ui = HitsUi(t.position);
            pressOnUi = Input.touchCount == 1 ? ui : pressOnUi || ui;
        }
        if (Input.touchCount == 0 && Input.GetMouseButtonDown(0)) pressOnUi = HitsUi(Input.mousePosition);
    }
}
