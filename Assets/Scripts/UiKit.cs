using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

public static class UiKit
{
    public static readonly Color PanelColor = new Color(0.12f, 0.11f, 0.09f, 0.96f);
    public static readonly Color ButtonColor = new Color(0.34f, 0.28f, 0.20f, 1f);
    public static readonly Color ActiveColor = new Color(0.60f, 0.48f, 0.25f, 1f);
    public static readonly Color CardColor = new Color(0.22f, 0.19f, 0.15f, 1f);
    public static readonly Color ItemBack = new Color(0f, 0f, 0f, 0.06f);   // qog'oz ustidagi buyum rasmi orqasidagi yengil fon (hamma oynada bir xil)
    public static readonly Color TextColor = new Color(0.95f, 0.92f, 0.85f, 1f);
    static Font font;
    static Sprite circle;

    public static Font Font
    {
        get
        {
            if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            return font;
        }
    }

    public static Sprite Circle
    {
        get
        {
            if (circle == null) circle = MakeCircle();
            return circle;
        }
    }

    public static Canvas MakeCanvas(string name, int order)
    {
        var go = new GameObject(name, typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        var c = go.GetComponent<Canvas>();
        c.renderMode = RenderMode.ScreenSpaceOverlay;
        c.sortingOrder = order;
        var s = go.GetComponent<CanvasScaler>();
        s.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        s.referenceResolution = new Vector2(1080f, 1920f);
        s.matchWidthOrHeight = 0.5f;
        return c;
    }

    public static void Place(RectTransform rt, Vector2 aMin, Vector2 aMax, Vector2 offMin, Vector2 offMax)
    {
        rt.anchorMin = aMin;
        rt.anchorMax = aMax;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.offsetMin = offMin;
        rt.offsetMax = offMax;
    }

    public static void PlaceFixed(RectTransform rt, Vector2 anchor, Vector2 pos, Vector2 size)
    {
        Place(rt, anchor, anchor, pos - size * 0.5f, pos + size * 0.5f);
    }

    public static RectTransform NewRect(string n, Transform parent)
    {
        var go = new GameObject(n, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }

    public static Image NewImage(string n, Transform parent, Color col, Sprite sp)
    {
        var rt = NewRect(n, parent);
        var img = rt.gameObject.AddComponent<Image>();
        img.color = col;
        img.sprite = sp;
        return img;
    }

    public static Text NewText(string n, Transform parent, int size, TextAnchor align)
    {
        var rt = NewRect(n, parent);
        var t = rt.gameObject.AddComponent<Text>();
        t.font = Font;
        t.fontStyle = FontStyle.Bold;
        t.fontSize = size;
        t.color = TextColor;
        t.alignment = align;
        t.horizontalOverflow = HorizontalWrapMode.Wrap;
        t.verticalOverflow = VerticalWrapMode.Truncate;
        t.raycastTarget = false;
        return t;
    }

    public static Text MakeButton(Transform parent, string label, UnityAction onClick, int fontSize, out Image bg)
    {
        bg = NewImage(label, parent, ButtonColor, null);
        var b = bg.gameObject.AddComponent<Button>();
        b.targetGraphic = bg;
        var cb = b.colors;
        cb.pressedColor = new Color(0.7f, 0.7f, 0.7f, 1f);
        cb.disabledColor = new Color(0.5f, 0.5f, 0.5f, 0.6f);
        b.colors = cb;
        if (onClick != null) b.onClick.AddListener(onClick);

        var t = NewText("Label", bg.transform, fontSize, TextAnchor.MiddleCenter);
        Place(t.rectTransform, Vector2.zero, Vector2.one, new Vector2(6f, 4f), new Vector2(-6f, -4f));
        t.text = label;
        return t;
    }

    static Sprite MakeCircle()
    {
        int s = 128;
        var tex = new Texture2D(s, s, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Bilinear;
        var px = new Color32[s * s];
        float c = (s - 1) * 0.5f;
        for (int y = 0; y < s; y++)
            for (int x = 0; x < s; x++)
            {
                float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c)) / (s * 0.5f);
                float a = Mathf.Clamp01((1f - d) * 20f);
                px[y * s + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
            }
        tex.SetPixels32(px);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), s);
    }
}