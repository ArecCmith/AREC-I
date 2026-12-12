using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

// ===== Fraksiyalar: oyna (Ustaxona, Shifoxona, Magazin, Tranzit) =====
// Ramka: Icons/ui_faction_window. Hamma maydonlar Inspector'da Rect (0..1, pastki chap burchakdan).
// Valyuta: vintovka o'qi.
public class FactionWindow : MonoBehaviour
{
    public TravelController travel;
    public Inventory inventory;
    public SurvivalStats stats;
    public CraftingSystem crafting;

    [Header("Valyuta va xizmatlar")]
    public string currency = "rifle_ammo";
    public float clinicHours = 2f;            // davolanish vaqti
    public float transitKmPerDay = 400f;      // tranzit tezligi
    public float seaKmPerDay = 250f;          // dengiz yo'li sekinroq
    public float seaPriceKm = 1500f;          // dengiz yo'li narxi shu masofadan oshmaydi
    public bool sameCountryTransit = true;    // hozircha o'z davlatidagi fraksiyalarga ham olib boradi

    [Header("Ramka maydonlari (x, y, eni, bo'yi)")]
    public Rect emblemArea = new Rect(0.086f, 0.802f, 0.059f, 0.101f);
    public Rect titleArea = new Rect(0.228f, 0.812f, 0.543f, 0.071f);
    public Rect closeArea = new Rect(0.879f, 0.811f, 0.043f, 0.073f);
    public Rect[] tabAreas =
    {
        new Rect(0.082f, 0.623f, 0.171f, 0.103f),
        new Rect(0.082f, 0.511f, 0.171f, 0.095f),
        new Rect(0.082f, 0.386f, 0.171f, 0.101f),
        new Rect(0.082f, 0.270f, 0.171f, 0.095f)
    };
    public Rect contentArea = new Rect(0.307f, 0.255f, 0.615f, 0.480f);
    public Rect currencyArea = new Rect(0.074f, 0.114f, 0.588f, 0.066f);
    public Rect bottomArea = new Rect(0.699f, 0.101f, 0.235f, 0.095f);

    [Header("Ko'rinish")]
    public float rowHeight = 120f;
    public int tabFont = 30;

    static readonly string[] TabNames = { "Ustaxona", "Shifoxona", "Magazin", "Tranzit" };
    static readonly Color Ink = new Color(0.22f, 0.16f, 0.10f, 1f);
    static readonly Color Cream = new Color(0.95f, 0.9f, 0.8f, 1f);
    static readonly Color Gold = new Color(1f, 0.82f, 0.4f, 1f);

    GameObject root;
    RectTransform emblemRt, titleRt, closeRt, contentRt, currencyRt, bottomRt, list;
    readonly RectTransform[] tabRt = new RectTransform[4];
    readonly Image[] tabImg = new Image[4];
    readonly Text[] tabText = new Text[4];
    Image emblem, currencyIcon;
    Text title, currencyText, emptyText;
    ScrollRect scroll;
    Sprite btnLight, btnGreen;
    TownFaction cur;
    int tab;
    string note = "";

    public bool IsOpen { get { return root != null && root.activeSelf; } }

    void Start()
    {
        if (travel == null) travel = FindFirstObjectByType<TravelController>();
        if (inventory == null) inventory = FindFirstObjectByType<Inventory>();
        if (stats == null) stats = FindFirstObjectByType<SurvivalStats>();
        if (crafting == null) crafting = FindFirstObjectByType<CraftingSystem>();
        Build();
        root.SetActive(false);
    }

    public void Open(TownFaction f)
    {
        if (f == null) return;
        Build();
        cur = f;
        tab = 0;
        note = "";
        if (inventory != null) inventory.Close();
        root.SetActive(true);
        Refresh();
    }

    public void Close()
    {
        if (root != null) root.SetActive(false);
    }

    bool Busy()
    {
        return travel == null || inventory == null || travel.locked || travel.IsMoving || (stats != null && stats.IsDead);
    }

    // ---------- qurish ----------

    static void PlaceArea(RectTransform rt, Rect r)
    {
        rt.anchorMin = new Vector2(r.xMin, r.yMin);
        rt.anchorMax = new Vector2(r.xMax, r.yMax);
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }

    Text InkText(string n, Transform parent, int size, TextAnchor a)
    {
        var t = UiKit.NewText(n, parent, size, a);
        t.color = Ink;
        return t;
    }

    void Build()
    {
        if (root != null) return;
        var winSp = IconDatabase.Load("Icons/ui_faction_window");
        btnLight = IconDatabase.Load("Icons/ui_btn_light");
        btnGreen = IconDatabase.Load("Icons/ui_btn_green");
        var closeSp = IconDatabase.Load("Icons/ui_icon_close");

        var canvas = UiKit.MakeCanvas("FactionUI", 30);
        var dim = UiKit.NewImage("FactionWindow", canvas.transform, new Color(0f, 0f, 0f, 0.6f), null);
        root = dim.gameObject;
        UiKit.Place(dim.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

        var holder = UiKit.NewRect("Holder", dim.transform);
        UiKit.Place(holder, new Vector2(0.03f, 0.03f), new Vector2(0.97f, 0.97f), Vector2.zero, Vector2.zero);
        var win = UiKit.NewImage("Window", holder, winSp != null ? Color.white : UiKit.PanelColor, winSp);
        UiKit.Place(win.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        var fit = win.gameObject.AddComponent<AspectRatioFitter>();
        fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
        fit.aspectRatio = winSp != null ? winSp.rect.width / Mathf.Max(1f, winSp.rect.height) : 1.78f;
        var wt = win.transform;

        // belgi va sarlavha
        emblem = UiKit.NewImage("Emblem", wt, Color.white, null);
        emblem.preserveAspect = true;
        emblem.raycastTarget = false;
        emblemRt = emblem.rectTransform;
        title = UiKit.NewText("Title", wt, 40, TextAnchor.MiddleCenter);
        title.fontStyle = FontStyle.Bold;
        title.color = Cream;
        titleRt = title.rectTransform;

        // yopish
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
            UiKit.Place(x.rectTransform, new Vector2(0.15f, 0.15f), new Vector2(0.85f, 0.85f), Vector2.zero, Vector2.zero);
        }
        else
        {
            var x = UiKit.NewText("X", cl.transform, 52, TextAnchor.MiddleCenter);
            x.fontStyle = FontStyle.Bold;
            x.color = Cream;
            UiKit.Place(x.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        }

        // bo'limlar
        for (int i = 0; i < 4; i++)
        {
            var img = UiKit.NewImage("Tab" + i, wt, Color.clear, null);
            tabImg[i] = img;
            tabRt[i] = img.rectTransform;
            var b = img.gameObject.AddComponent<Button>();
            b.targetGraphic = img;
            int k = i;
            b.onClick.AddListener(() => { tab = k; note = ""; Refresh(); });
            var t = UiKit.NewText("Label", img.transform, tabFont, TextAnchor.MiddleCenter);
            t.fontStyle = FontStyle.Bold;
            t.color = Cream;
            t.text = TabNames[i];
            t.raycastTarget = false;
            UiKit.Place(t.rectTransform, Vector2.zero, Vector2.one, new Vector2(6f, 4f), new Vector2(-6f, -4f));
            tabText[i] = t;
        }

        // mazmun: aylantiriladigan ro'yxat
        contentRt = UiKit.NewRect("Content", wt);
        var vp = UiKit.NewImage("Viewport", contentRt, new Color(0f, 0f, 0f, 0.001f), null);
        UiKit.Place(vp.rectTransform, Vector2.zero, Vector2.one, new Vector2(16f, 16f), new Vector2(-16f, -16f));
        vp.gameObject.AddComponent<RectMask2D>();
        list = UiKit.NewRect("List", vp.rectTransform);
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
        emptyText = InkText("Empty", contentRt, 30, TextAnchor.MiddleCenter);
        emptyText.raycastTarget = false;
        UiKit.Place(emptyText.rectTransform, Vector2.zero, Vector2.one, new Vector2(30f, 30f), new Vector2(-30f, -30f));

        // valyuta qatori
        currencyRt = UiKit.NewRect("Currency", wt);
        currencyIcon = UiKit.NewImage("Icon", currencyRt, Color.white, null);
        currencyIcon.preserveAspect = true;
        currencyIcon.raycastTarget = false;
        UiKit.Place(currencyIcon.rectTransform, new Vector2(0.01f, 0f), new Vector2(0.07f, 1f), new Vector2(0f, 2f), new Vector2(0f, -2f));
        currencyText = InkText("Text", currencyRt, 28, TextAnchor.MiddleLeft);
        currencyText.fontStyle = FontStyle.Bold;
        currencyText.horizontalOverflow = HorizontalWrapMode.Overflow;
        UiKit.Place(currencyText.rectTransform, new Vector2(0.08f, 0f), Vector2.one, Vector2.zero, Vector2.zero);

        // pastki tugma
        Image bb;
        var bt = UiKit.MakeButton(wt, "Chiqish", Close, 32, out bb);
        Skin(bb, bt, btnLight);
        bottomRt = bb.rectTransform;

        ApplyAreas();
    }

    void Skin(Image b, Text t, Sprite sp)
    {
        if (sp != null)
        {
            b.sprite = sp;
            b.color = Color.white;
            if (sp.border != Vector4.zero) b.type = Image.Type.Sliced;
            t.color = Ink;
        }
        t.fontStyle = FontStyle.Bold;
        var btn = b.GetComponent<Button>();
        if (btn != null)
        {
            var cb = btn.colors;
            cb.disabledColor = new Color(0.55f, 0.55f, 0.55f, 1f);
            btn.colors = cb;
        }
    }

    void ApplyAreas()
    {
        if (emblemRt == null) return;
        PlaceArea(emblemRt, emblemArea);
        PlaceArea(titleRt, titleArea);
        PlaceArea(closeRt, closeArea);
        for (int i = 0; i < 4 && i < tabAreas.Length; i++) PlaceArea(tabRt[i], tabAreas[i]);
        PlaceArea(contentRt, contentArea);
        PlaceArea(currencyRt, currencyArea);
        PlaceArea(bottomRt, bottomArea);
    }

    void Update()
    {
        if (!IsOpen) return;
        ApplyAreas();
        if (stats != null && stats.IsDead) Close();
    }

    // ---------- mazmun ----------

    int Money { get { return inventory != null ? inventory.Count(currency) : 0; } }

    bool Pay(int price)
    {
        if (Busy()) { note = "Hozir mumkin emas"; return false; }
        if (Money < price) { note = "O'q yetarli emas"; return false; }
        inventory.Remove(currency, price);
        return true;
    }

    void Refresh()
    {
        if (cur == null || root == null) return;
        emblem.sprite = IconDatabase.Load("Icons/" + cur.banner);
        emblem.enabled = emblem.sprite != null;
        title.text = cur.name;
        for (int i = 0; i < 4; i++)
        {
            tabImg[i].color = i == tab ? new Color(1f, 0.82f, 0.4f, 0.25f) : new Color(0f, 0f, 0f, 0.001f);
            tabText[i].color = i == tab ? Gold : Cream;
        }
        var cd = ItemDatabase.Get(currency);
        currencyIcon.sprite = IconDatabase.Item(currency);
        currencyIcon.enabled = currencyIcon.sprite != null;
        currencyText.text = (cd != null ? cd.name : currency) + ": " + Money + (note.Length > 0 ? "      " + note : "");

        for (int i = list.childCount - 1; i >= 0; i--) Destroy(list.GetChild(i).gameObject);
        emptyText.gameObject.SetActive(false);
        switch (tab)
        {
            case 0: Workshop(); break;
            case 1: Clinic(); break;
            case 2: Shop(); break;
            default: Transit(); break;
        }
        scroll.verticalNormalizedPosition = 1f;
    }

    void Empty(string text)
    {
        emptyText.text = text;
        emptyText.gameObject.SetActive(true);
    }

    void Row(Sprite icon, string head, string sub, string btnLabel, int price, UnityAction act, bool enabled)
    {
        var row = UiKit.NewImage("Row", list, new Color(0f, 0f, 0f, 0.06f), null);
        var le = row.gameObject.AddComponent<LayoutElement>();
        le.preferredHeight = rowHeight;
        le.minHeight = rowHeight;
        var rt = row.transform;

        if (icon != null)
        {
            var img = UiKit.NewImage("Icon", rt, Color.white, icon);
            img.preserveAspect = true;
            img.raycastTarget = false;
            UiKit.Place(img.rectTransform, Vector2.zero, new Vector2(0f, 1f), new Vector2(10f, 8f), new Vector2(rowHeight - 10f, -8f));
        }
        var t = InkText("Text", rt, 28, TextAnchor.MiddleLeft);
        t.supportRichText = true;
        t.raycastTarget = false;
        UiKit.Place(t.rectTransform, Vector2.zero, new Vector2(0.66f, 1f), new Vector2(rowHeight + 6f, 4f), new Vector2(0f, -4f));
        t.text = "<b>" + head + "</b>" + (string.IsNullOrEmpty(sub) ? "" : "\n<size=22>" + sub + "</size>");

        if (btnLabel == null) return;
        Image b;
        var bt = UiKit.MakeButton(rt, btnLabel + (price > 0 ? "  " + price : ""), act, 26, out b);
        Skin(b, bt, price > 0 ? btnGreen : btnLight);
        UiKit.Place(b.rectTransform, new Vector2(0.67f, 0f), Vector2.one, new Vector2(6f, 16f), new Vector2(-10f, -16f));
        b.GetComponent<Button>().interactable = enabled && Money >= price;
    }

    // Ustaxona: eskirgan buyumlarni to'liq ta'mirlash
    void Workshop()
    {
        var worn = inventory.WornItems();
        if (worn.Count == 0) { Empty("Ta'mirlanadigan buyum yo'q.\nHamma narsangiz butun."); return; }
        foreach (var id in worn)
        {
            var d = ItemDatabase.Get(id);
            if (d == null) continue;
            float w = inventory.FactionWear(id);
            int price = Mathf.Max(1, Mathf.CeilToInt(w * cur.repair));
            string sid = id;
            Row(IconDatabase.Item(id), d.name, "Eskirgan: " + Mathf.RoundToInt(w * 100f) + "%", "Ta'mirlash", price, () =>
            {
                if (Pay(price))
                {
                    inventory.FactionRepair(sid);
                    note = d.name + " ta'mirlandi";
                }
                Refresh();
            }, true);
        }
    }

    // Shifoxona: sog'liq va radiatsiya
    void Clinic()
    {
        if (stats == null) { Empty("Shifokor yo'q"); return; }
        float miss = stats.maxHealth - stats.health;
        bool hurt = miss > 0.5f;
        int hp = hurt ? Mathf.Max(1, Mathf.CeilToInt(miss * cur.heal)) : 0;
        Row(IconDatabase.Item("medkit"), "Davolash",
            "Sog'liq: " + Mathf.RoundToInt(stats.health) + " / " + Mathf.RoundToInt(stats.maxHealth) +
            (hurt ? ",  " + Mathf.RoundToInt(clinicHours) + " soat" : " (to'liq)"),
            "Davolash", hp, () =>
            {
                if (Pay(hp))
                {
                    stats.health = stats.maxHealth;
                    travel.AddDays(clinicHours / 24f);
                    note = "Sog'liq to'ldi";
                }
                Refresh();
            }, hurt);

        float rad = stats.radiation;
        bool dirty = rad > 0.5f;
        int rp = dirty ? Mathf.Max(1, Mathf.CeilToInt(rad * cur.rad)) : 0;
        Row(IconDatabase.Item("antirad"), "Radiatsiyani tozalash",
            "Radiatsiya: " + Mathf.RoundToInt(rad) + (dirty ? ",  " + Mathf.RoundToInt(clinicHours) + " soat" : " (toza)"),
            "Tozalash", rp, () =>
            {
                if (Pay(rp))
                {
                    stats.radiation = 0f;
                    travel.AddDays(clinicHours / 24f);
                    note = "Radiatsiya tozalandi";
                }
                Refresh();
            }, dirty);
    }

    // Magazin: narsalar va chizmalar (faqat sotib olish)
    void Shop()
    {
        int shown = 0;
        foreach (var e in cur.shop)
        {
            var entry = e;
            if (entry.recipe != null)
            {
                var r = RecipeDatabase.Get(entry.recipe);
                var res = r != null ? ItemDatabase.Get(r.result) : null;
                if (res == null) continue;
                bool own = crafting != null && crafting.HasRecipe(entry.recipe);
                Row(IconDatabase.Item(r.result), "Chizma: " + res.name,
                    own ? "Sotib olingan: ustaxonada yasash mumkin" : "Ustaxonada yasash yo'lini ochadi",
                    own ? "Bor" : "Sotib olish", own ? 0 : entry.price, () =>
                    {
                        if (Pay(entry.price))
                        {
                            crafting.UnlockRecipe(entry.recipe);
                            note = "Chizma olindi: " + res.name;
                        }
                        Refresh();
                    }, !own && crafting != null);
            }
            else
            {
                var d = ItemDatabase.Get(entry.item);
                if (d == null) continue;
                Row(IconDatabase.Item(entry.item), d.name, "Sizda: " + inventory.Count(entry.item), "Sotib olish", entry.price, () =>
                {
                    if (Pay(entry.price))
                    {
                        inventory.Add(entry.item, 1);
                        note = d.name + " sotib olindi";
                    }
                    Refresh();
                }, true);
            }
            shown++;
        }
        if (shown == 0) Empty("Hozircha sotuvda hech narsa yo'q");
    }

    // Tranzit: qo'shni davlatlardagi fraksiyalarga
    void Transit()
    {
        int shown = 0;
        foreach (var f in TownFactionDatabase.All)
        {
            if (f == cur) continue;
            bool land = cur.neighbors.Contains(f.country) || (sameCountryTransit && f.country == cur.country);
            bool sea = !land && cur.seaNeighbors.Contains(f.country);
            if (!land && !sea) continue;
            var dest = f;
            float km = TownFactionDatabase.DistanceKm(cur.lat, cur.lon, f.lat, f.lon);
            float priceKm = sea ? Mathf.Min(km, seaPriceKm) : km;   // dengiz yo'li qimmatlashmaydi
            int price = Mathf.Max(1, Mathf.CeilToInt(priceKm / 100f * cur.transit));
            float days = km / Mathf.Max(1f, sea ? seaKmPerDay : transitKmPerDay);
            string time = days < 1f ? Mathf.Max(1, Mathf.RoundToInt(days * 24f)) + " soat" : days.ToString("0.#") + " kun";
            Row(IconDatabase.Load("Icons/" + f.banner), f.name, (sea ? "Dengiz yo'li: " : "") + Mathf.RoundToInt(km) + " km, yo'lda " + time, "Borish", price, () =>
            {
                if (!Pay(price)) { Refresh(); return; }
                Vector3 arrive;
                var fmv = FactionMapView.Instance;
                if (fmv != null && fmv.ArrivalPos(dest, out arrive)) travel.TeleportWorld(arrive, dest.lat, dest.lon);
                else travel.Teleport(dest.lat, dest.lon);
                travel.AddDaysQuiet(days);   // karvonda: vaqt o'tadi, resurs va radiatsiya o'zgarmaydi
                travel.SetMessage(dest.name + " hududiga yetib keldingiz");
                Toast.Show(dest.name + " hududiga yetib keldingiz");
                note = "";
                Close();
            }, true);
            shown++;
        }
        if (shown == 0) Empty("Qo'shni davlatlarda hali fraksiya yo'q");
    }
}
