using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// bitta halokat yozuvi (keyinchalik onlayn o'yinda boshqa o'yinchilarniki ham shu ko'rinishda keladi)
public class DeathEntry
{
    public string name, cause, date;
}

// ===== Halokat jetoni oynasi =====
// Ramka: Icons/ui_death_window. Maydonlar Inspector'da Rect (0..1, pastki chap burchakdan).
// Eng yangi yozuv tepada, eskilari pastga suriladi, ko'p bo'lsa aylantiriladi.
public class DeathTokenWindow : MonoBehaviour
{
    [Header("Ramka maydonlari (x, y, eni, bo'yi)")]
    public Rect emblemArea = new Rect(0.103f, 0.864f, 0.106f, 0.080f);
    public Rect titleArea = new Rect(0.224f, 0.878f, 0.588f, 0.047f);
    public Rect closeArea = new Rect(0.835f, 0.877f, 0.061f, 0.044f);
    public Rect listArea = new Rect(0.099f, 0.162f, 0.801f, 0.664f);
    public Rect bottomArea = new Rect(0.273f, 0.057f, 0.452f, 0.070f);

    [Header("Ko'rinish")]
    public float windowHeight = 0.9f;    // ekran balandligiga nisbatan
    public float rowHeight = 120f;
    public int titleFont = 30;

    static readonly Color Ink = new Color(0.22f, 0.16f, 0.10f, 1f);
    static readonly Color Cream = new Color(0.95f, 0.9f, 0.8f, 1f);

    GameObject root;
    RectTransform emblemRt, titleRt, closeRt, listRt, bottomRt, list;
    Image emblem;
    Text title;
    ScrollRect scroll;
    RectTransform holder;

    public bool IsOpen { get { return root != null && root.activeSelf; } }

    void Start()
    {
        Build();
        root.SetActive(false);
    }

    public void Show(List<DeathEntry> entries)
    {
        Build();
        root.SetActive(true);
        title.text = "Halok bo'lganlar: " + entries.Count;
        for (int i = list.childCount - 1; i >= 0; i--) Destroy(list.GetChild(i).gameObject);
        foreach (var e in entries) Row(e);   // ro'yxat allaqachon eng yangisidan boshlanadi
        scroll.verticalNormalizedPosition = 1f;
    }

    public void Close()
    {
        if (root != null) root.SetActive(false);
    }

    static void PlaceArea(RectTransform rt, Rect r)
    {
        rt.anchorMin = new Vector2(r.xMin, r.yMin);
        rt.anchorMax = new Vector2(r.xMax, r.yMax);
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }

    void Build()
    {
        if (root != null) return;
        var winSp = IconDatabase.Load("Icons/ui_death_window");
        var btnSp = IconDatabase.Load("Icons/ui_btn_light");
        var closeSp = IconDatabase.Load("Icons/ui_icon_close");

        var canvas = UiKit.MakeCanvas("DeathTokenUI", 22);
        var dim = UiKit.NewImage("DeathWindow", canvas.transform, new Color(0f, 0f, 0f, 0.6f), null);
        root = dim.gameObject;
        UiKit.Place(dim.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        var dimBtn = dim.gameObject.AddComponent<Button>();   // fonni bosganda ham yopiladi
        dimBtn.transition = Selectable.Transition.None;
        dimBtn.onClick.AddListener(Close);

        holder = UiKit.NewRect("Holder", dim.transform);
        float m = (1f - windowHeight) * 0.5f;
        UiKit.Place(holder, new Vector2(0.05f, m), new Vector2(0.95f, 1f - m), Vector2.zero, Vector2.zero);
        var win = UiKit.NewImage("Window", holder, winSp != null ? Color.white : UiKit.PanelColor, winSp);
        UiKit.Place(win.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        var fit = win.gameObject.AddComponent<AspectRatioFitter>();
        fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
        fit.aspectRatio = winSp != null ? winSp.rect.width / Mathf.Max(1f, winSp.rect.height) : 0.8f;
        var wt = win.transform;

        emblem = UiKit.NewImage("Emblem", wt, Color.white, IconDatabase.Load("Icons/death_token"));
        emblem.preserveAspect = true;
        emblem.raycastTarget = false;
        emblemRt = emblem.rectTransform;

        title = UiKit.NewText("Title", wt, titleFont, TextAnchor.MiddleCenter);
        title.fontStyle = FontStyle.Bold;
        title.color = Cream;
        title.resizeTextForBestFit = true;
        title.resizeTextMinSize = 14;
        title.resizeTextMaxSize = titleFont;
        titleRt = title.rectTransform;

        var cl = UiKit.NewImage("Close", wt, new Color(1f, 1f, 1f, 0.001f), null);
        closeRt = cl.rectTransform;
        var cb = cl.gameObject.AddComponent<Button>();
        cb.targetGraphic = cl;
        cb.onClick.AddListener(Close);
        if (closeSp != null)
        {
            var x = UiKit.NewImage("Icon", cl.transform, Color.white, closeSp);
            x.raycastTarget = false;
            x.preserveAspect = true;
            UiKit.Place(x.rectTransform, new Vector2(0.1f, 0.1f), new Vector2(0.9f, 0.9f), Vector2.zero, Vector2.zero);
        }
        else
        {
            var x = UiKit.NewText("X", cl.transform, 40, TextAnchor.MiddleCenter);
            x.fontStyle = FontStyle.Bold;
            x.color = Cream;
            UiKit.Place(x.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        }

        // ro'yxat
        listRt = UiKit.NewRect("List", wt);
        var vp = UiKit.NewImage("Viewport", listRt, new Color(0f, 0f, 0f, 0.001f), null);
        UiKit.Place(vp.rectTransform, Vector2.zero, Vector2.one, new Vector2(14f, 14f), new Vector2(-14f, -14f));
        vp.gameObject.AddComponent<RectMask2D>();
        list = UiKit.NewRect("Rows", vp.rectTransform);
        list.anchorMin = new Vector2(0f, 1f);
        list.anchorMax = Vector2.one;
        list.pivot = new Vector2(0.5f, 1f);
        list.offsetMin = Vector2.zero;
        list.offsetMax = Vector2.zero;
        var vlg = list.gameObject.AddComponent<VerticalLayoutGroup>();
        vlg.spacing = 8f;
        vlg.childControlWidth = true;
        vlg.childControlHeight = true;
        vlg.childForceExpandWidth = true;
        vlg.childForceExpandHeight = false;
        list.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        scroll = vp.gameObject.AddComponent<ScrollRect>();
        scroll.viewport = vp.rectTransform;
        scroll.content = list;
        scroll.horizontal = false;
        scroll.vertical = true;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 30f;

        // pastki tugma
        Image bb;
        var bt = UiKit.MakeButton(wt, "Yopish", Close, 30, out bb);
        if (btnSp != null)
        {
            bb.sprite = btnSp;
            bb.color = Color.white;
            if (btnSp.border != Vector4.zero) bb.type = Image.Type.Sliced;
            bt.color = Ink;
        }
        bt.fontStyle = FontStyle.Bold;
        bottomRt = bb.rectTransform;

        ApplyAreas();
    }

    void ApplyAreas()
    {
        if (emblemRt == null) return;
        PlaceArea(emblemRt, emblemArea);
        PlaceArea(titleRt, titleArea);
        PlaceArea(closeRt, closeArea);
        PlaceArea(listRt, listArea);
        PlaceArea(bottomRt, bottomArea);
    }

    void Update()
    {
        if (IsOpen) ApplyAreas();
    }

    // bitta qator: ism (qalin) va sana o'ngda, ostida sabab
    void Row(DeathEntry e)
    {
        var row = UiKit.NewImage("Row", list, new Color(0f, 0f, 0f, 0.07f), null);
        var le = row.gameObject.AddComponent<LayoutElement>();
        le.preferredHeight = rowHeight;
        le.minHeight = rowHeight;

        var name = UiKit.NewText("Name", row.transform, 30, TextAnchor.MiddleLeft);
        name.color = Ink;
        name.fontStyle = FontStyle.Bold;
        name.raycastTarget = false;
        name.horizontalOverflow = HorizontalWrapMode.Overflow;
        UiKit.Place(name.rectTransform, new Vector2(0f, 0.5f), new Vector2(0.6f, 1f), new Vector2(18f, 0f), new Vector2(0f, -6f));
        name.text = e.name;

        var date = UiKit.NewText("Date", row.transform, 24, TextAnchor.MiddleRight);
        date.color = Ink;
        date.raycastTarget = false;
        UiKit.Place(date.rectTransform, new Vector2(0.6f, 0.5f), Vector2.one, new Vector2(0f, 0f), new Vector2(-18f, -6f));
        date.text = e.date;

        var cause = UiKit.NewText("Cause", row.transform, 24, TextAnchor.MiddleLeft);
        cause.color = new Color(Ink.r, Ink.g, Ink.b, 0.85f);
        cause.raycastTarget = false;
        UiKit.Place(cause.rectTransform, Vector2.zero, new Vector2(1f, 0.5f), new Vector2(18f, 6f), new Vector2(-18f, 0f));
        cause.text = "Sabab: " + e.cause;
    }
}