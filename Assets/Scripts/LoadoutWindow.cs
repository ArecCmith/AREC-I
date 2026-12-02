using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// Jang oldidan qurol tanlash oynasi
public class LoadoutWindow : MonoBehaviour
{
    public Inventory inventory;

    [Header("Ko'rinish (oyna rasmiga nisbatan, 0..1)")]
    public Color paperTint = new Color(0.88f, 0.78f, 0.6f, 1f);
    public Rect leftArea = new Rect(0.078f, 0.286f, 0.327f, 0.594f);
    public Rect midArea = new Rect(0.469f, 0.303f, 0.062f, 0.556f);
    public Rect rightArea = new Rect(0.596f, 0.286f, 0.323f, 0.594f);
    public Rect catArea = new Rect(0.078f, 0.115f, 0.329f, 0.106f);
    public Rect startArea = new Rect(0.592f, 0.115f, 0.330f, 0.106f);

    static readonly string[] CatNames = { "Sovuq", "Yengil", "Og'ir" };
    static readonly Color Ink = new Color(0.22f, 0.16f, 0.10f, 1f);
    static readonly Color Cream = new Color(0.95f, 0.9f, 0.8f, 1f);

    bool open;
    int cat;
    string lastSig;
    string note = "";
    System.Action onStart;

    GameObject root;
    RectTransform leftRt, midRt, rightRt, catRt, startRt, availRow, chosenRow;
    GridLayoutGroup availGrid;
    Text enemyText, countText, noteText;
    readonly List<Image> catBgs = new List<Image>();
    readonly List<Text> catTexts = new List<Text>();
    readonly List<Image> papers = new List<Image>();
    Sprite parchSp, cardSp, btnGreenSp, btnLightSp;

    public bool IsOpen { get { return open; } }

    public void Open(string enemyName, System.Action start)
    {
        onStart = start;
        open = true;
        note = "";
        enemyText.text = "";
        cat = FirstNonEmptyCat();
        root.SetActive(true);
        lastSig = null;
    }

    void Start()
    {
        Build();
        root.SetActive(false);
    }

    // qurol turi: 0 sovuq, 1 yengil, 2 og'ir
    static int CatOf(ItemDef d)
    {
        if (Mathf.Max(1, d.range) <= 1) return 0;
        if (d.antiArmor || d.weight >= 5f) return 2;
        return 1;
    }

    List<ItemDef> Available(int c)
    {
        var res = new List<ItemDef>();
        foreach (var d in ItemDatabase.All)
            if (d.type == "weapon" && inventory.Has(d.id) && !inventory.InSlots(d.id) && CatOf(d) == c) res.Add(d);
        return res;
    }

    int FirstNonEmptyCat()
    {
        for (int c = 0; c < CatNames.Length; c++) if (Available(c).Count > 0) return c;
        return 0;
    }

    void StartBattle()
    {
        open = false;
        root.SetActive(false);
        var cb = onStart;
        onStart = null;
        if (cb != null) cb();
    }

    // ---------- ko'rinish ----------

    Image Paper(string n, Transform parent)
    {
        var img = UiKit.NewImage(n, parent, parchSp != null ? paperTint : new Color(0.45f, 0.37f, 0.25f), parchSp);
        if (parchSp != null && parchSp.border != Vector4.zero) img.type = Image.Type.Sliced;
        if (parchSp != null) papers.Add(img);
        return img;
    }

    Text Ink2(string n, Transform parent, int size, TextAnchor a)
    {
        var t = UiKit.NewText(n, parent, size, a);
        t.color = parchSp != null ? Ink : UiKit.TextColor;
        return t;
    }

    void Header(Transform paper, string text)
    {
        var band = UiKit.NewImage("Header", paper, new Color(0.29f, 0.2f, 0.13f, 0.92f), null);
        band.raycastTarget = false;
        UiKit.Place(band.rectTransform, new Vector2(0f, 1f), Vector2.one, new Vector2(24f, -90f), new Vector2(-24f, -24f));
        var t = UiKit.NewText("Title", band.transform, 32, TextAnchor.MiddleCenter);
        UiKit.Place(t.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        t.fontStyle = FontStyle.Bold;
        t.color = Cream;
        t.text = text;
    }

    Image Btn(Transform parent, string label, UnityEngine.Events.UnityAction act, int size, Sprite sp, out Text t)
    {
        Image b;
        t = UiKit.MakeButton(parent, label, act, size, out b);
        if (sp != null)
        {
            b.sprite = sp;
            b.color = Color.white;
            if (sp.border != Vector4.zero) b.type = Image.Type.Sliced;
            t.color = Ink;
        }
        t.fontStyle = FontStyle.Bold;
        return b;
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
        parchSp = IconDatabase.Load("Icons/ui_paper_panel") ?? IconDatabase.Load("Icons/ui_parchment");
        cardSp = IconDatabase.Load("Icons/ui_card");
        btnGreenSp = IconDatabase.Load("Icons/ui_btn_green");
        btnLightSp = IconDatabase.Load("Icons/ui_btn_light");

        var canvas = UiKit.MakeCanvas("LoadoutUI", 30);
        var dim = UiKit.NewImage("Loadout", canvas.transform, new Color(0f, 0f, 0f, 0.7f), null);
        root = dim.gameObject;
        UiKit.Place(dim.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

        var winSp = IconDatabase.Load("Icons/ui_craft_window");
        var holder = UiKit.NewRect("Holder", dim.transform);
        UiKit.Place(holder, new Vector2(0.04f, 0.04f), new Vector2(0.96f, 0.96f), Vector2.zero, Vector2.zero);
        var win = UiKit.NewImage("Window", holder, winSp != null ? Color.white : UiKit.PanelColor, winSp);
        UiKit.Place(win.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        var fit = win.gameObject.AddComponent<AspectRatioFitter>();
        fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
        fit.aspectRatio = winSp != null ? winSp.rect.width / Mathf.Max(1f, winSp.rect.height) : 1.79f;

        // chap: mavjud qurollar
        var lp = Paper("Available", win.transform);
        leftRt = lp.rectTransform;
        Header(lp.transform, "Mavjud qurollar");
        availRow = UiKit.NewRect("Row", lp.transform);
        UiKit.Place(availRow, Vector2.zero, Vector2.one, new Vector2(28f, 28f), new Vector2(-28f, -104f));
        availGrid = availRow.gameObject.AddComponent<GridLayoutGroup>();
        availGrid.cellSize = new Vector2(300f, 120f);
        availGrid.spacing = new Vector2(10f, 10f);
        availGrid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
        availGrid.constraintCount = 2;

        // o'rta: strelka
        midRt = UiKit.NewRect("Middle", win.transform);
        var arrowSp = IconDatabase.Load("Icons/ui_icon_arrow");
        enemyText = UiKit.NewText("Enemy", midRt, 24, TextAnchor.MiddleCenter);
        enemyText.color = Cream;
        enemyText.horizontalOverflow = HorizontalWrapMode.Wrap;
        UiKit.Place(enemyText.rectTransform, new Vector2(-0.4f, 0.75f), new Vector2(1.4f, 1f), Vector2.zero, Vector2.zero);
        if (arrowSp != null)
        {
            var ar = UiKit.NewImage("Arrow", midRt, Color.white, arrowSp);
            ar.preserveAspect = true;
            ar.raycastTarget = false;
            UiKit.Place(ar.rectTransform, new Vector2(0.05f, 0.4f), new Vector2(0.95f, 0.6f), Vector2.zero, Vector2.zero);
        }

        // o'ng: tanlangan qurollar
        var rp = Paper("Chosen", win.transform);
        rightRt = rp.rectTransform;
        Header(rp.transform, "Tanlangan qurollar");
        chosenRow = UiKit.NewRect("Row", rp.transform);
        UiKit.Place(chosenRow, Vector2.zero, Vector2.one, new Vector2(28f, 70f), new Vector2(-28f, -104f));
        var vl = chosenRow.gameObject.AddComponent<VerticalLayoutGroup>();
        vl.spacing = 10f;
        vl.childControlHeight = true;
        vl.childControlWidth = true;
        vl.childForceExpandHeight = true;
        vl.childForceExpandWidth = true;
        countText = Ink2("Count", rp.transform, 24, TextAnchor.MiddleCenter);
        countText.fontStyle = FontStyle.Bold;
        UiKit.Place(countText.rectTransform, Vector2.zero, new Vector2(1f, 0f), new Vector2(20f, 20f), new Vector2(-20f, 66f));

        // pastki chap uya: qurol turlari
        catRt = UiKit.NewRect("Cats", win.transform);
        for (int i = 0; i < CatNames.Length; i++)
        {
            int idx = i;
            Text t;
            var b = Btn(catRt, CatNames[i], () => { cat = idx; lastSig = null; }, 30, btnLightSp, out t);
            UiKit.Place(b.rectTransform, new Vector2(i / 3f, 0f), new Vector2((i + 1) / 3f, 1f), new Vector2(3f, 0f), new Vector2(-3f, 0f));
            catBgs.Add(b);
            catTexts.Add(t);
        }

        // pastki o'ng uya: jangni boshlash
        Text st;
        var sb = Btn(win.transform, "Jangni boshlash", StartBattle, 36, btnGreenSp, out st);
        startRt = sb.rectTransform;

        noteText = UiKit.NewText("Note", win.transform, 26, TextAnchor.MiddleCenter);
        noteText.color = Cream;
        UiKit.Place(noteText.rectTransform, new Vector2(0.41f, 0.115f), new Vector2(0.59f, 0.221f), Vector2.zero, Vector2.zero);

        ApplyAreas();
    }

    void ApplyAreas()
    {
        PlaceArea(leftRt, leftArea);
        PlaceArea(midRt, midArea);
        PlaceArea(rightRt, rightArea);
        PlaceArea(catRt, catArea);
        PlaceArea(startRt, startArea);
    }

    void WeaponCard(Transform parent, ItemDef d, bool chosen, int slot)
    {
        var bg = UiKit.NewImage(d != null ? d.id : "Empty", parent, cardSp != null ? Color.white : UiKit.CardColor, cardSp);
        if (cardSp != null && cardSp.border != Vector4.zero) bg.type = Image.Type.Sliced;
        if (d == null)
        {
            bg.color = new Color(1f, 1f, 1f, 0.45f);
            var e = Ink2("Empty", bg.transform, 26, TextAnchor.MiddleCenter);
            UiKit.Place(e.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            e.text = (slot + 1) + "-uya: bo'sh";
            return;
        }
        var b = bg.gameObject.AddComponent<Button>();
        b.targetGraphic = bg;
        string id = d.id;
        b.onClick.AddListener(() =>
        {
            if (chosen) inventory.Unequip(id);
            else if (!inventory.Equip(id)) note = Inventory.SlotCount + " ta uya to'la";
            lastSig = null;
        });

        // chap chetda yashil chiziq: tanlangan
        if (chosen)
        {
            var strip = UiKit.NewImage("Strip", bg.transform, new Color(0.35f, 0.75f, 0.3f), null);
            strip.raycastTarget = false;
            UiKit.Place(strip.rectTransform, Vector2.zero, new Vector2(0f, 1f), new Vector2(6f, 10f), new Vector2(12f, -10f));
        }

        var sp = IconDatabase.Item(d.id);
        var ic = UiKit.NewImage("Icon", bg.transform, Color.white, sp);
        ic.preserveAspect = true;
        ic.raycastTarget = false;
        ic.enabled = sp != null;
        UiKit.Place(ic.rectTransform, new Vector2(0f, 0f), new Vector2(0.32f, 1f), new Vector2(16f, 8f), new Vector2(0f, -8f));

        var info = Ink2("Info", bg.transform, 24, TextAnchor.MiddleLeft);
        UiKit.Place(info.rectTransform, new Vector2(0.32f, 0f), new Vector2(0.72f, 1f), new Vector2(10f, 6f), new Vector2(0f, -6f));
        info.text = "<b>" + d.name + "</b>\nZarar " + Mathf.RoundToInt(d.dmgMin) + "-" + Mathf.RoundToInt(d.dmgMax) +
                    "\nMasofa " + Mathf.Max(1, d.range) + "   Ochko " + Mathf.Max(1, d.ap);

        if (!string.IsNullOrEmpty(d.ammo))
        {
            var asp = IconDatabase.Item(d.ammo);
            if (asp != null)
            {
                var ai = UiKit.NewImage("Ammo", bg.transform, Color.white, asp);
                ai.preserveAspect = true;
                ai.raycastTarget = false;
                UiKit.Place(ai.rectTransform, new Vector2(0.74f, 0.35f), new Vector2(0.98f, 0.95f), Vector2.zero, Vector2.zero);
            }
            int n = inventory.Count(d.ammo);
            var at = Ink2("AmmoN", bg.transform, 24, TextAnchor.MiddleCenter);
            at.fontStyle = FontStyle.Bold;
            if (n == 0) at.color = new Color(0.69f, 0.18f, 0.12f);
            UiKit.Place(at.rectTransform, new Vector2(0.72f, 0f), new Vector2(1f, 0.35f), Vector2.zero, new Vector2(-6f, 0f));
            at.text = n.ToString();
        }
        if (d.antiArmor)
        {
            var aa = Ink2("AA", bg.transform, 20, TextAnchor.UpperRight);
            UiKit.Place(aa.rectTransform, Vector2.zero, Vector2.one, new Vector2(0f, 0f), new Vector2(-8f, -6f));
            aa.text = "<color=#8A5A14><b>zirhni teshadi</b></color>";
        }
    }

    void Rebuild()
    {
        for (int i = availRow.childCount - 1; i >= 0; i--) Destroy(availRow.GetChild(i).gameObject);
        for (int i = chosenRow.childCount - 1; i >= 0; i--) Destroy(chosenRow.GetChild(i).gameObject);

        foreach (var d in Available(cat)) WeaponCard(availRow, d, false, 0);
        if (availRow.childCount == 0)
        {
            var t = Ink2("Empty", availRow, 26, TextAnchor.MiddleCenter);
            t.text = "Bu turdagi qurol yo'q";
        }

        int chosen = 0;
        for (int i = 0; i < Inventory.SlotCount; i++)
        {
            var d = inventory.SlotItem(i);
            if (d != null) chosen++;
            WeaponCard(chosenRow, d, true, i);
        }
        countText.text = chosen > 0 ? "Tanlangan: " + chosen + " / " + Inventory.SlotCount : "Qurol tanlanmasa, musht bilan jang qilasiz";

        for (int i = 0; i < catBgs.Count; i++)
        {
            catBgs[i].sprite = i == cat && btnGreenSp != null ? btnGreenSp : btnLightSp;
            if (btnLightSp == null) catBgs[i].color = i == cat ? UiKit.ActiveColor : UiKit.ButtonColor;
            catTexts[i].text = CatNames[i] + " (" + Available(i).Count + ")";
        }
    }

    void Update()
    {
        if (!open || inventory == null) return;
        ApplyAreas();
        foreach (var p in papers) if (p != null && p.color != paperTint) p.color = paperTint;
        float w = availRow.rect.width;
        if (w > 50f) availGrid.cellSize = new Vector2(Mathf.Floor((w - availGrid.spacing.x) / 2f), 120f);

        string sig = inventory.SaveString() + "|" + inventory.SlotsString() + "|" + cat;
        if (sig != lastSig)
        {
            lastSig = sig;
            Rebuild();
        }
        noteText.text = note;
    }
}