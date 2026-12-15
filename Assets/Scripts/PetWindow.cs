using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// Hamrohlar oynasi: yaxlit ramka (ui_pet_window), uyalarga qog'oz, matn va tugmalar joylanadi
public class PetWindow : MonoBehaviour
{
    public PetSystem pet;
    public TravelController travel;

    [Header("Ko'rinish")]
    public Color paperTint = new Color(0.88f, 0.78f, 0.6f, 1f);
    public int abilitySlots = 10;

    [Header("Uyalar (oyna rasmiga nisbatan, 0..1)")]
    public Rect titleArea = new Rect(0.047f, 0.816f, 0.815f, 0.109f);
    public Rect closeArea = new Rect(0.882f, 0.816f, 0.070f, 0.109f);
    public Rect listArea = new Rect(0.047f, 0.070f, 0.169f, 0.714f);
    public Rect infoArea = new Rect(0.235f, 0.212f, 0.717f, 0.572f);
    public Rect btn1Area = new Rect(0.235f, 0.070f, 0.226f, 0.109f);
    public Rect btn2Area = new Rect(0.481f, 0.070f, 0.226f, 0.109f);
    public Rect btn3Area = new Rect(0.726f, 0.070f, 0.226f, 0.109f);

    static readonly Color Ink = new Color(0.22f, 0.16f, 0.10f, 1f);
    static readonly Color Cream = new Color(0.95f, 0.9f, 0.8f, 1f);
    static readonly Color Good = new Color(0.22f, 0.52f, 0.18f, 1f);
    static readonly Color Warn = new Color(0.72f, 0.42f, 0.08f, 1f);
    static readonly Color Bad = new Color(0.75f, 0.18f, 0.12f, 1f);

    bool open;
    string lastSig;
    string note = "";
    GameObject root;
    RectTransform titleRt, closeRt, listRt, infoRt, b1Rt, b2Rt, b3Rt;
    RectTransform listRow, abilityRow, xpFill;
    GridLayoutGroup abilityGrid;
    Image bigPortrait;
    Text nameText, levelText, xpText, hpText, dmgText, noteText;
    readonly Text[] statusTexts = new Text[3];
    readonly List<Image> papers = new List<Image>();
    readonly List<LayoutElement> listItems = new List<LayoutElement>();
    Sprite parchSp, cardSp, btnLightSp;

    public bool IsOpen { get { return open; } }
    public void Open() { open = true; note = ""; lastSig = null; }
    public void Close() { open = false; }

    void Start()
    {
        if (pet == null) pet = FindFirstObjectByType<PetSystem>();
        if (travel == null) travel = FindFirstObjectByType<TravelController>();
        Build();
        root.SetActive(false);
    }

    Sprite Portrait(PetSystem.Pet p)
    {
        return pet != null ? pet.Portrait(p) : IconDatabase.Load("Icons/ui_icon_pet");
    }

    // ---------- yordamchilar ----------

    static void PlaceArea(RectTransform rt, Rect r)
    {
        rt.anchorMin = new Vector2(r.xMin, r.yMin);
        rt.anchorMax = new Vector2(r.xMax, r.yMax);
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }

    static void Rel(RectTransform rt, float x0, float y0, float x1, float y1)
    {
        UiKit.Place(rt, new Vector2(x0, y0), new Vector2(x1, y1), Vector2.zero, Vector2.zero);
    }

    Image Paper(string n, Transform parent)
    {
        var img = UiKit.NewImage(n, parent, parchSp != null ? paperTint : new Color(0.45f, 0.37f, 0.25f), parchSp);
        if (parchSp != null && parchSp.border != Vector4.zero) img.type = Image.Type.Sliced;
        if (parchSp != null) papers.Add(img);
        return img;
    }

    Image Card(string n, Transform parent)
    {
        var img = UiKit.NewImage(n, parent, cardSp != null ? Color.white : UiKit.CardColor, cardSp);
        if (cardSp != null && cardSp.border != Vector4.zero) img.type = Image.Type.Sliced;
        return img;
    }

    Text InkText(string n, Transform parent, int size, TextAnchor a, bool bold = false)
    {
        var t = UiKit.NewText(n, parent, size, a);
        t.color = parchSp != null ? Ink : UiKit.TextColor;
        if (bold) t.fontStyle = FontStyle.Bold;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        return t;
    }

    // kvadrat belgi: balandlik bo'yicha, chap chetda
    Image SquareIcon(Transform parent, string name, Color col)
    {
        var sp = IconDatabase.Load("Icons/" + name);
        var img = UiKit.NewImage(name, parent, col, sp != null ? sp : UiKit.Circle);
        img.preserveAspect = true;
        img.raycastTarget = false;
        var rt = img.rectTransform;
        rt.anchorMin = new Vector2(0f, 0.1f);
        rt.anchorMax = new Vector2(0f, 0.9f);
        rt.pivot = new Vector2(0f, 0.5f);
        rt.anchoredPosition = Vector2.zero;
        rt.sizeDelta = Vector2.zero;
        var f = img.gameObject.AddComponent<AspectRatioFitter>();
        f.aspectMode = AspectRatioFitter.AspectMode.HeightControlsWidth;
        f.aspectRatio = 1f;
        return img;
    }

    // belgi + matn qatori
    Text IconRow(Transform parent, string icon, Color iconCol, float x0, float y0, float x1, float y1, int size)
    {
        var row = UiKit.NewRect("Row", parent);
        Rel(row, x0, y0, x1, y1);
        SquareIcon(row, icon, iconCol);
        var t = InkText("Text", row, size, TextAnchor.MiddleLeft, true);
        UiKit.Place(t.rectTransform, Vector2.zero, Vector2.one, new Vector2(52f, 0f), Vector2.zero);
        return t;
    }

    Image Btn(Transform parent, string label, UnityEngine.Events.UnityAction act)
    {
        Image b;
        var t = UiKit.MakeButton(parent, label, act, 34, out b);
        if (btnLightSp != null)
        {
            b.sprite = btnLightSp;
            b.color = Color.white;
            if (btnLightSp.border != Vector4.zero) b.type = Image.Type.Sliced;
            t.color = Ink;
        }
        t.fontStyle = FontStyle.Bold;
        return b;
    }

    // ---------- qurish ----------

    void Build()
    {
        parchSp = IconDatabase.Load("Icons/ui_paper_panel") ?? IconDatabase.Load("Icons/ui_parchment");
        cardSp = IconDatabase.Load("Icons/ui_card");
        btnLightSp = Resources.Load<Sprite>("Icons/ui_btn_light") ?? IconDatabase.Load("Icons/ui_btn_light");
        var closeSp = IconDatabase.Load("Icons/ui_icon_close");
        var winSp = IconDatabase.Load("Icons/ui_pet_window");

        var canvas = UiKit.MakeCanvas("PetUI", 22);
        var dim = UiKit.NewImage("PetWindow", canvas.transform, new Color(0f, 0f, 0f, 0.6f), null);
        root = dim.gameObject;
        UiKit.Place(dim.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

        var holder = UiKit.NewRect("Holder", dim.transform);
        UiKit.Place(holder, new Vector2(0.05f, 0.04f), new Vector2(0.95f, 0.96f), Vector2.zero, Vector2.zero);
        var win = UiKit.NewImage("Window", holder, winSp != null ? Color.white : UiKit.PanelColor, winSp);
        UiKit.Place(win.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        var fit = win.gameObject.AddComponent<AspectRatioFitter>();
        fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
        fit.aspectRatio = winSp != null ? winSp.rect.width / Mathf.Max(1f, winSp.rect.height) : 1.5f;

        // sarlavha uyasi: to'q fon va krem yozuv
        var title = UiKit.NewImage("Title", win.transform, new Color(0.12f, 0.09f, 0.07f, 0.95f), null);
        title.raycastTarget = false;
        titleRt = title.rectTransform;
        var tt = UiKit.NewText("Text", title.transform, 32, TextAnchor.MiddleCenter);
        tt.fontStyle = FontStyle.Bold;
        tt.color = Cream;
        UiKit.Place(tt.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        tt.text = "Hamrohlar";

        // X uyasi
        var close = UiKit.NewImage("Close", win.transform, new Color(0.12f, 0.09f, 0.07f, 0.95f), null);
        closeRt = close.rectTransform;
        var cb = close.gameObject.AddComponent<Button>();
        cb.targetGraphic = close;
        cb.onClick.AddListener(() => open = false);
        if (closeSp != null)
        {
            var x = UiKit.NewImage("Icon", close.transform, Color.white, closeSp);
            x.raycastTarget = false;
            x.preserveAspect = true;
            Rel(x.rectTransform, 0.15f, 0.15f, 0.85f, 0.85f);
        }
        else
        {
            var x = UiKit.NewText("X", close.transform, 48, TextAnchor.MiddleCenter);
            x.fontStyle = FontStyle.Bold;
            x.color = Cream;
            Rel(x.rectTransform, 0f, 0f, 1f, 1f);
        }

        // chap uya: hamrohlar ro'yxati
        var list = Paper("List", win.transform);
        listRt = list.rectTransform;
        // aylantiriladigan ro'yxat: hamrohlar tagma-tag, sig'masa scroll
        var view = UiKit.NewRect("View", list.transform);
        UiKit.Place(view, Vector2.zero, Vector2.one, new Vector2(14f, 14f), new Vector2(-14f, -14f));
        var vimg = view.gameObject.AddComponent<Image>();
        vimg.color = new Color(0f, 0f, 0f, 0f);
        view.gameObject.AddComponent<RectMask2D>();
        var scroll = view.gameObject.AddComponent<ScrollRect>();
        scroll.horizontal = false;
        scroll.vertical = true;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 30f;
        listRow = UiKit.NewRect("Row", view);
        listRow.anchorMin = new Vector2(0f, 1f);
        listRow.anchorMax = new Vector2(1f, 1f);
        listRow.pivot = new Vector2(0.5f, 1f);
        listRow.offsetMin = Vector2.zero;
        listRow.offsetMax = Vector2.zero;
        var vl = listRow.gameObject.AddComponent<VerticalLayoutGroup>();
        vl.spacing = 10f;
        vl.childControlWidth = true;
        vl.childControlHeight = true;
        vl.childForceExpandWidth = true;
        vl.childForceExpandHeight = false;
        var csf = listRow.gameObject.AddComponent<ContentSizeFitter>();
        csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        scroll.viewport = view;
        scroll.content = listRow;

        BuildInfo(win.transform);

        // pastki uyalar: tugmalar
        b1Rt = Btn(win.transform, "Davolash", () => { if (pet != null) note = pet.Heal(); lastSig = null; }).rectTransform;
        b2Rt = Btn(win.transform, "Boqish", () => { if (pet != null) note = pet.Feed(); lastSig = null; }).rectTransform;
        b3Rt = Btn(win.transform, "Topshiriqlar", () => { note = "Topshiriqlar tez orada qo'shiladi"; lastSig = null; }).rectTransform;

        ApplyAreas();
    }

    void ApplyAreas()
    {
        PlaceArea(titleRt, titleArea);
        PlaceArea(closeRt, closeArea);
        PlaceArea(listRt, listArea);
        PlaceArea(infoRt, infoArea);
        PlaceArea(b1Rt, btn1Area);
        PlaceArea(b2Rt, btn2Area);
        PlaceArea(b3Rt, btn3Area);
    }
    // katta uya: ma'lumot qog'ozi
    void BuildInfo(Transform win)
    {
        var info = Paper("Info", win);
        infoRt = info.rectTransform;
        var p = info.transform;

        // chap ustun: portret, nom, daraja, tajriba, sog'liq, zarar
        var pc = Card("Portrait", p);
        var prt = pc.rectTransform;
        prt.anchorMin = new Vector2(0.03f, 0.64f);
        prt.anchorMax = new Vector2(0.03f, 0.96f);
        prt.pivot = new Vector2(0f, 0.5f);
        prt.anchoredPosition = Vector2.zero;
        prt.sizeDelta = Vector2.zero;
        var pf = pc.gameObject.AddComponent<AspectRatioFitter>();
        pf.aspectMode = AspectRatioFitter.AspectMode.HeightControlsWidth;
        pf.aspectRatio = 1f;
        bigPortrait = UiKit.NewImage("Img", pc.transform, Color.white, null);
        bigPortrait.preserveAspect = true;
        bigPortrait.raycastTarget = false;
        Rel(bigPortrait.rectTransform, 0.06f, 0.06f, 0.94f, 0.94f);

        nameText = InkText("Name", p, 34, TextAnchor.MiddleLeft, true);
        Rel(nameText.rectTransform, 0.2f, 0.86f, 0.5f, 0.96f);
        levelText = InkText("Level", p, 28, TextAnchor.MiddleLeft, true);
        Rel(levelText.rectTransform, 0.2f, 0.76f, 0.5f, 0.86f);

        var barBg = UiKit.NewImage("XpBar", p, new Color(0.18f, 0.14f, 0.1f, 0.9f), null);
        barBg.raycastTarget = false;
        Rel(barBg.rectTransform, 0.2f, 0.66f, 0.49f, 0.74f);
        var fillSp = Resources.Load<Sprite>("Icons/ui_bar_fill");
        var fill = UiKit.NewImage("Fill", barBg.transform, fillSp != null ? new Color(0.75f, 0.85f, 0.35f) : new Color(0.55f, 0.7f, 0.25f), fillSp);
        if (fillSp != null && fillSp.border != Vector4.zero) fill.type = Image.Type.Sliced;
        fill.raycastTarget = false;
        xpFill = fill.rectTransform;
        UiKit.Place(xpFill, Vector2.zero, Vector2.one, new Vector2(3f, 3f), new Vector2(-3f, -3f));
        xpText = UiKit.NewText("XpText", barBg.transform, 24, TextAnchor.MiddleCenter);
        xpText.fontStyle = FontStyle.Bold;
        Rel(xpText.rectTransform, 0f, 0f, 1f, 1f);

        hpText = IconRow(p, "ui_icon_health", new Color(0.45f, 0.8f, 0.35f), 0.03f, 0.48f, 0.25f, 0.58f, 30);
        dmgText = IconRow(p, "ui_icon_swords", Ink, 0.26f, 0.48f, 0.49f, 0.58f, 30);
        noteText = InkText("Note", p, 22, TextAnchor.MiddleLeft, true);
        noteText.horizontalOverflow = HorizontalWrapMode.Wrap;
        Rel(noteText.rectTransform, 0.03f, 0.04f, 0.49f, 0.44f);

        // ajratuvchi chiziq
        var sep = UiKit.NewImage("Sep", p, new Color(0.35f, 0.25f, 0.15f, 0.45f), null);
        sep.raycastTarget = false;
        UiKit.Place(sep.rectTransform, new Vector2(0.505f, 0.06f), new Vector2(0.505f, 0.94f), new Vector2(-1f, 0f), new Vector2(1f, 0f));

        // o'ng ustun: holati va qobiliyatlar
        var st = InkText("StatusTitle", p, 28, TextAnchor.MiddleLeft, true);
        Rel(st.rectTransform, 0.53f, 0.86f, 0.97f, 0.96f);
        st.text = "Holati:";
        string[] icons = { "ui_icon_health", "ui_icon_food", "ui_icon_clock" };
        for (int i = 0; i < 3; i++)
        {
            float y1 = 0.85f - i * 0.1f;
            statusTexts[i] = IconRow(p, icons[i], Ink, 0.55f, y1 - 0.09f, 0.97f, y1, 26);
        }
        var at = InkText("AbTitle", p, 28, TextAnchor.MiddleLeft, true);
        Rel(at.rectTransform, 0.53f, 0.43f, 0.97f, 0.53f);
        at.text = "Qobiliyatlar:";
        abilityRow = UiKit.NewRect("Abilities", p);
        Rel(abilityRow, 0.53f, 0.04f, 0.97f, 0.42f);
        abilityGrid = abilityRow.gameObject.AddComponent<GridLayoutGroup>();
        abilityGrid.spacing = new Vector2(6f, 6f);
        abilityGrid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
        abilityGrid.constraintCount = 5;
    }

    // ---------- yangilash ----------

    void Rebuild()
    {
        for (int i = listRow.childCount - 1; i >= 0; i--) Destroy(listRow.GetChild(i).gameObject);
        for (int i = abilityRow.childCount - 1; i >= 0; i--) Destroy(abilityRow.GetChild(i).gameObject);
        listItems.Clear();

        bool has = pet != null && pet.HasPet;
        var cur = has ? pet.Selected : null;
        var portrait = Portrait(cur);

        if (has)
        {
            var swords = IconDatabase.Load("Icons/ui_icon_swords");
            for (int i = 0; i < pet.Pets.Count; i++)
            {
                var p = pet.Pets[i];
                int idx = i;
                var item = Card("Pet" + i, listRow);
                item.color = i == pet.SelectedIndex ? new Color(1f, 0.92f, 0.6f) : Color.white;
                listItems.Add(item.gameObject.AddComponent<LayoutElement>());
                var ib = item.gameObject.AddComponent<Button>();
                ib.targetGraphic = item;
                ib.onClick.AddListener(() => { pet.Select(idx); note = ""; lastSig = null; });
                var img = UiKit.NewImage("Img", item.transform, Color.white, Portrait(p));
                img.preserveAspect = true;
                img.raycastTarget = false;
                Rel(img.rectTransform, 0.06f, 0.06f, 0.94f, 0.94f);

                // qilich belgisi: jangga olib chiqish (bosilsa yoqiladi/o'chadi)
                var fb = UiKit.NewImage("Fight", item.transform, p.fight ? Color.white : new Color(1f, 1f, 1f, 0.3f), swords != null ? swords : UiKit.Circle);
                fb.preserveAspect = true;
                Rel(fb.rectTransform, 0.6f, 0.6f, 0.98f, 0.98f);
                var fbb = fb.gameObject.AddComponent<Button>();
                fbb.targetGraphic = fb;
                fbb.onClick.AddListener(() => { note = pet.ToggleFight(p); lastSig = null; });
            }
        }

        for (int i = 0; i < abilitySlots; i++)
        {
            var c = Card("Ability" + i, abilityRow);
            c.color = new Color(1f, 1f, 1f, 0.45f);
        }

        if (!has)
        {
            bigPortrait.enabled = false;
            nameText.text = "Hamroh yo'q";
            levelText.text = "";
            xpText.text = "";
            xpFill.anchorMax = new Vector2(0f, 1f);
            hpText.text = "";
            dmgText.text = "";
            SetStatus(0, "Ayiq bosslarini yoki itlar yo'lboshchisini yenging", Ink);
            SetStatus(1, "", Ink);
            SetStatus(2, "", Ink);
            noteText.text = "";
            return;
        }

        bigPortrait.sprite = portrait;
        bigPortrait.enabled = portrait != null;
        nameText.text = pet.PetName;
        levelText.text = pet.Level + "-daraja";
        xpFill.anchorMax = new Vector2(Mathf.Clamp01(pet.Xp / Mathf.Max(1f, pet.XpToNext)), 1f);
        xpText.text = Mathf.FloorToInt(pet.Xp) + " / " + Mathf.RoundToInt(pet.XpToNext);

        float hpPct = pet.Hp / Mathf.Max(1f, pet.MaxHp);
        hpText.text = Mathf.CeilToInt(pet.Hp) + " / " + Mathf.RoundToInt(pet.MaxHp);
        hpText.color = hpPct < 0.25f ? Bad : Ink;
        dmgText.text = Mathf.RoundToInt(pet.DmgMin) + "-" + Mathf.RoundToInt(pet.DmgMax);

        if (pet.Hp <= 0f) SetStatus(0, "Yiqilgan", Bad);
        else if (hpPct < 0.25f) SetStatus(0, "O'lim yoqasida", Bad);
        else if (hpPct < 0.6f) SetStatus(0, "Yarador", Warn);
        else SetStatus(0, "Sog'lom", Good);

        float h = pet.Hunger;
        if (h >= 75f) SetStatus(1, "Juda och", Bad);
        else if (h >= 40f) SetStatus(1, "Och", Warn);
        else SetStatus(1, "To'q", Good);

        string s = pet.StatusText();
        if (!string.IsNullOrEmpty(s)) s = char.ToUpper(s[0]) + s.Substring(1);
        SetStatus(2, s, cur != null && cur.fight && cur.CanFight ? Good : Warn);

        noteText.text = note.Length > 0 ? note
            : "Boqish: " + pet.FeedCost() + " ta go'sht (sizda " + pet.MeatCount() + " ta)\nJangga: " + pet.BattlePets().Count + " / " + pet.Slots + " (qilich belgisini bosing)";
    }

    void SetStatus(int i, string text, Color c)
    {
        statusTexts[i].text = text;
        statusTexts[i].color = c;
    }

    void Update()
    {
        if (root == null) return;
        if (travel != null && travel.locked) open = false;
        if (root.activeSelf != open) root.SetActive(open);
        if (!open) return;

        ApplyAreas();
        foreach (var p in papers) if (p != null && p.color != paperTint) p.color = paperTint;

        // ro'yxat kataklari kvadrat, qobiliyat kataklari uyaga sig'adi
        float lw = listRow.rect.width;
        foreach (var le in listItems) if (le != null) le.preferredHeight = lw;
        var ar = abilityRow.rect;
        if (ar.width > 10f && ar.height > 10f)
        {
            float c = Mathf.Floor(Mathf.Min((ar.width - abilityGrid.spacing.x * 4f) / 5f, (ar.height - abilityGrid.spacing.y) / 2f));
            if (Mathf.Abs(abilityGrid.cellSize.x - c) > 0.5f) abilityGrid.cellSize = new Vector2(c, c);
        }

        string sig = (pet != null && pet.HasPet ? pet.StateSig() + "|" + pet.MeatCount() : "none") + "|" + note;
        if (sig != lastSig)
        {
            lastSig = sig;
            Rebuild();
        }
    }
}