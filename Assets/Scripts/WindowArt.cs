using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

// Yaxlit oyna rasmlari (Resources/Icons/ui): rasm va uning ichidagi joylar.
// Joylar rasm pikseli bilan yoziladi: x va y chap yuqori burchakdan.
public class WindowArt
{
    public static readonly WindowArt Chat = new WindowArt("ui_chat_window", 792, 1180);
    public static readonly WindowArt Parcel = new WindowArt("ui_parcel_window", 1156, 772);
    public static readonly WindowArt Message = new WindowArt("ui_message_window", 1156, 760);

    public static readonly Color Ink = new Color(0.22f, 0.16f, 0.10f, 1f);
    public static readonly Color Cream = new Color(0.95f, 0.9f, 0.8f, 1f);

    readonly string file;
    readonly float w, h;

    WindowArt(string file, float w, float h) { this.file = file; this.w = w; this.h = h; }

    public static Sprite Picture(string name) { return Resources.Load<Sprite>("Icons/ui/" + name); }

    // kenglik bo'yicha o'lcham, nisbati rasmnikidek
    public Vector2 Size(float width) { return new Vector2(width, width * h / w); }

    public Image Make(Transform parent)
    {
        var sp = Picture(file);
        return UiKit.NewImage("Window", parent, sp != null ? Color.white : new Color(0.55f, 0.47f, 0.35f, 1f), sp);
    }

    public void Put(RectTransform rt, float x0, float y0, float x1, float y1)
    {
        UiKit.Place(rt, new Vector2(x0 / w, 1f - y1 / h), new Vector2(x1 / w, 1f - y0 / h), Vector2.zero, Vector2.zero);
    }

    // rasmda chizilgan tugma ustiga: ko'rinmas, bosilganda yoritiladi
    public Text Button(Transform win, string label, UnityAction act, int size, Color col, float x0, float y0, float x1, float y1, out Image bg)
    {
        var t = UiKit.MakeButton(win, label, act, size, out bg);
        bg.color = Color.white;
        var b = bg.GetComponent<Button>();
        var cb = b.colors;
        cb.normalColor = cb.selectedColor = cb.highlightedColor = cb.disabledColor = new Color(1f, 1f, 1f, 0f);
        cb.pressedColor = new Color(1f, 0.85f, 0.5f, 0.35f);
        bg.canvasRenderer.SetColor(new Color(1f, 1f, 1f, 0f));      // ochilganda oq bo'lib yonib o'chmasin
        b.colors = cb;
        t.color = col;
        t.resizeTextForBestFit = true;
        t.resizeTextMinSize = 14;
        t.resizeTextMaxSize = size;
        var sh = t.gameObject.AddComponent<Shadow>();
        sh.effectColor = new Color(0f, 0f, 0f, 0.8f);
        sh.effectDistance = new Vector2(2f, -2f);
        if (col == Ink) sh.enabled = false;
        Put(bg.rectTransform, x0, y0, x1, y1);
        return t;
    }

    // ism; klandosh bo'lsa, oxirida yashil qalqon belgisi va «klan» yozuvi
    public static RectTransform NameTag(Transform parent, string name, bool mate, int size)
    {
        var row = UiKit.NewRect("Name", parent);
        var h = row.gameObject.AddComponent<HorizontalLayoutGroup>();
        h.childAlignment = TextAnchor.MiddleLeft;
        h.spacing = 10f;
        h.childControlWidth = h.childControlHeight = true;
        h.childForceExpandWidth = false;
        h.childForceExpandHeight = true;
        var t = UiKit.NewText("T", row, size, TextAnchor.MiddleLeft);
        t.color = Ink;
        t.supportRichText = false;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.text = name;
        if (!mate) return row;
        var green = new Color(0.12f, 0.48f, 0.10f);
        var ic = UiKit.NewImage("Clan", row, green, IconDatabase.Load("Icons/ui_icon_shield") ?? UiKit.Circle);
        ic.preserveAspect = true;
        ic.raycastTarget = false;
        var le = ic.gameObject.AddComponent<LayoutElement>();
        le.preferredWidth = le.minWidth = size * 1.05f;
        le.preferredHeight = size;
        var k = UiKit.NewText("K", row, Mathf.RoundToInt(size * 0.75f), TextAnchor.MiddleLeft);
        k.color = green;
        k.horizontalOverflow = HorizontalWrapMode.Overflow;
        k.verticalOverflow = VerticalWrapMode.Overflow;
        k.text = "klan";
        return row;
    }
}
