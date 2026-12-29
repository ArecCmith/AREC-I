using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// Jang oldidan qurol tanlash oynasi (ui_loadout_window rasmi):
// chapda hayvonchalar (tanlangani tiniq), o'rtada mavjud qurollar (3x3, qolgani skroll),
// o'ngda tanlangan uyalar (3-4 tasi sig'adi, ko'pi skroll). Pastda turlar va «Jangni boshlash».
public class LoadoutWindow : MonoBehaviour
{
    public Inventory inventory;
    public PetSystem pets;

    [Header("Joylar (ui_loadout_window rasmiga nisbatan, 0..1)")]
    public Rect ldFrame = new Rect(0.0379f, 0.0410f, 0.9241f, 0.9180f);   // ramkaning o'zi (shaffof hoshiyasiz)
    public Rect ldPetHead = new Rect(0.0818f, 0.8122f, 0.0677f, 0.0608f);
    public Rect ldPetArea = new Rect(0.0818f, 0.2275f, 0.0677f, 0.5794f);
    public Rect ldAvailHead = new Rect(0.2083f, 0.8095f, 0.3958f, 0.0635f);
    public Rect ldAvailArea = new Rect(0.2068f, 0.2275f, 0.3988f, 0.5741f);
    public Rect ldChosenHead = new Rect(0.6749f, 0.8095f, 0.2396f, 0.0635f);
    public Rect ldChosenArea = new Rect(0.6734f, 0.2275f, 0.2426f, 0.5741f);
    public Rect[] ldCats =
    {
        new Rect(0.2091f, 0.1111f, 0.1101f, 0.0582f),
        new Rect(0.3504f, 0.1111f, 0.1101f, 0.0582f),
        new Rect(0.4933f, 0.1111f, 0.1109f, 0.0582f),
    };
    public Rect ldStart = new Rect(0.6674f, 0.1111f, 0.2522f, 0.0582f);
    [Range(0.5f, 1f)] public float windowSize = 0.94f;   // ekranga nisbatan
    public float spacing = 8f;
    public int availCols = 2, availRows = 3, petRows = 3;
    public bool fillScreen = true;   // butun ekranni egallaydi (nisbat saqlanmaydi)
    [Range(0.4f, 1f)] public float picSize = 0.8f;    // qurol rasmi (kartochka ichki balandligiga nisbatan)
    [Range(0.3f, 0.8f)] public float ammoSize = 0.5f; // o'q rasmi
    AspectRatioFitter fit;

    static readonly string[] CatNames = { "Sovuq", "Yengil", "Og'ir" };
    static readonly Color Cream = new Color(0.95f, 0.9f, 0.8f, 1f);
    static readonly Color CardBg = new Color(0.20f, 0.19f, 0.14f, 0.96f);
    static readonly Color Red = new Color(0.75f, 0.16f, 0.10f, 1f);

    bool open;
    int cat;
    string lastSig;
    System.Action onStart;

    GameObject root;
    RectTransform frameRt, winRt, petView, petContent, availView, availContent, chosenView, chosenContent;
    GridLayoutGroup petGrid, availGrid, chosenGrid;
    Text chosenHead;
    readonly List<Image> catHi = new List<Image>();
    readonly List<Text> catCount = new List<Text>();
    Sprite apSp, dmgSp, rangeSp, meleeSp, cardSp;
    [Range(0.05f, 0.4f)] public float cardBorder = 0.2f;   // uya rasmining cho'zilmaydigan cheti (rasmga nisbatan)
    [Range(0.05f, 0.4f)] public float cardCorner = 0.16f;  // ekrandagi cheti (kartochka balandligiga nisbatan)

    // bitta uya rasmi hamma kartochkaga: burchaklari cho'zilmaydi
    Image CardImage(string n, Transform parent, float ch)
    {
        var bg = UiKit.NewImage(n, parent, cardSp != null ? Color.white : CardBg, cardSp);
        if (cardSp != null)
        {
            bg.type = Image.Type.Sliced;
            bg.pixelsPerUnitMultiplier = cardSp.border.x / Mathf.Max(4f, ch * cardCorner);
        }
        return bg;
    }

    // qurol va o'q rasmi orqasidagi yengil fon: sifat rangi sezilar-sezilmas ko'rinadi
    static Color SlotColor(int q)
    {
        switch (q)
        {
            case 2: return new Color(0.58f, 0.70f, 0.42f, 0.3f);   // ov
            case 3: return new Color(0.50f, 0.64f, 0.80f, 0.3f);   // harbiy
            case 4: return new Color(0.68f, 0.58f, 0.84f, 0.3f);   // noyob
            default: return new Color(0.84f, 0.66f, 0.38f, 0.3f);  // oddiy
        }
    }

    public bool IsOpen { get { return open; } }

    public void Open(string enemyName, System.Action start)
    {
        onStart = start;
        open = true;
        AutoPick();
        cat = FirstNonEmptyCat();
        root.SetActive(true);
        lastSig = null;
    }

    void Start()
    {
        if (pets == null) pets = FindFirstObjectByType<PetSystem>();
        if (inventory == null) inventory = FindFirstObjectByType<Inventory>();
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

    // uyalar bo'sh bo'lsa, eng yaxshi qurollar o'zi tanlanadi: yangi o'yinchi mushtlashib qolmasin
    void AutoPick()
    {
        for (int i = 0; i < Inventory.SlotCount; i++) if (inventory.SlotItem(i) != null) return;
        var list = new List<ItemDef>();
        foreach (var d in ItemDatabase.All)
        {
            if (d.type != "weapon" || !inventory.Has(d.id) || d.dmgMax <= 0f) continue;
            if (d.ammo == d.id || Inventory.HasFlag(d, "grenade")) continue;            // otiladigan narsalarni o'yinchi o'zi tanlaydi
            if (!string.IsNullOrEmpty(d.ammo) && inventory.Count(d.ammo) < GridBattle.AmmoPerShot(d)) continue;
            if (Inventory.MaxDur(d) > 0 && inventory.CurrentDur(d.id) == 0) continue;
            list.Add(d);
        }
        list.Sort((a, b) => Score(b).CompareTo(Score(a)));
        for (int i = 0; i < list.Count && i < Inventory.SlotCount; i++) inventory.Equip(list[i].id);
    }

    static float Score(ItemDef d) { return (d.dmgMin + d.dmgMax) * 0.5f / Mathf.Max(1, d.ap); }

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

    // ---------- yasash ----------

    static void PlaceArea(RectTransform rt, Rect r)
    {
        rt.anchorMin = new Vector2(r.xMin, r.yMin);
        rt.anchorMax = new Vector2(r.xMax, r.yMax);
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }

    Text Label(string n, Transform parent, int size, TextAnchor a, Color c)
    {
        var t = UiKit.NewText(n, parent, size, a);
        t.color = c;
        t.raycastTarget = false;
        return t;
    }

    Text HeadText(Rect r, string text)
    {
        var rt = UiKit.NewRect("Head", winRt);
        PlaceArea(rt, r);
        var t = Label("T", rt, 30, TextAnchor.MiddleCenter, new Color(0.22f, 0.16f, 0.10f, 1f));
        t.fontStyle = FontStyle.Bold;
        t.resizeTextForBestFit = true;
        t.resizeTextMinSize = 12;
        t.resizeTextMaxSize = 30;
        UiKit.Place(t.rectTransform, Vector2.zero, Vector2.one, new Vector2(8f, 2f), new Vector2(-8f, -2f));
        t.text = text;
        return t;
    }

    // rasmdagi plastinka ustida ko'rinmas tugma
    Image PlateButton(Rect r, string label, UnityEngine.Events.UnityAction act, out Text t)
    {
        var img = UiKit.NewImage(label, winRt, new Color(1f, 1f, 1f, 0f), null);
        PlaceArea(img.rectTransform, r);
        var b = img.gameObject.AddComponent<Button>();
        b.targetGraphic = img;
        b.onClick.AddListener(act);
        t = Label("T", img.transform, 28, TextAnchor.MiddleCenter, Cream);
        t.fontStyle = FontStyle.Bold;
        t.resizeTextForBestFit = true;
        t.resizeTextMinSize = 12;
        t.resizeTextMaxSize = 28;
        UiKit.Place(t.rectTransform, Vector2.zero, Vector2.one, new Vector2(8f, 2f), new Vector2(-8f, -2f));
        t.text = label;
        return img;
    }

    // skroll bo'ladigan ro'yxat
    RectTransform ScrollList(string n, Rect r, int cols, out RectTransform view, out GridLayoutGroup grid)
    {
        var bg = UiKit.NewImage(n, winRt, new Color(0f, 0f, 0f, 0.001f), null);
        PlaceArea(bg.rectTransform, r);
        view = bg.rectTransform;
        bg.gameObject.AddComponent<RectMask2D>();
        var content = UiKit.NewRect("Content", view);
        content.anchorMin = new Vector2(0f, 1f);
        content.anchorMax = Vector2.one;
        content.pivot = new Vector2(0.5f, 1f);
        content.offsetMin = Vector2.zero;
        content.offsetMax = Vector2.zero;
        grid = content.gameObject.AddComponent<GridLayoutGroup>();
        grid.spacing = new Vector2(spacing, spacing);
        grid.padding = new RectOffset(4, 4, 4, 4);
        grid.childAlignment = TextAnchor.UpperLeft;
        grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
        grid.constraintCount = cols;
        content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        var sr = bg.gameObject.AddComponent<ScrollRect>();
        sr.viewport = view;
        sr.content = content;
        sr.horizontal = false;
        sr.vertical = true;
        sr.movementType = ScrollRect.MovementType.Clamped;
        sr.scrollSensitivity = 30f;
        return content;
    }

    void Build()
    {
        apSp = IconDatabase.Load("Icons/ui/ui_icon_ap") ?? IconDatabase.Load("Icons/ui_icon_ap");
        dmgSp = IconDatabase.Load("Icons/ui/ui_icon_damage") ?? IconDatabase.Load("Icons/ui_icon_damage");
        rangeSp = IconDatabase.Load("Icons/ui/ui_icon_range") ?? IconDatabase.Load("Icons/ui_icon_range");
        meleeSp = IconDatabase.Load("Icons/ui/ui_icon_melee") ?? IconDatabase.Load("Icons/ui_icon_melee");
        var rawCard = IconDatabase.Load("Icons/ui/ui_weapon_card") ?? IconDatabase.Load("Icons/ui_weapon_card");
        if (rawCard != null)
        {
            if (rawCard.border == Vector4.zero)
            {
                float bpx = Mathf.Round(Mathf.Min(rawCard.rect.width, rawCard.rect.height) * cardBorder);
                cardSp = Sprite.Create(rawCard.texture, rawCard.rect, new Vector2(0.5f, 0.5f), rawCard.pixelsPerUnit,
                                       0, SpriteMeshType.FullRect, new Vector4(bpx, bpx, bpx, bpx));
            }
            else cardSp = rawCard;
        }
        var winSp = IconDatabase.Load("Icons/ui/ui_loadout_window") ?? IconDatabase.Load("Icons/ui_loadout_window");

        var canvas = UiKit.MakeCanvas("LoadoutUI", 30);
        var dim = UiKit.NewImage("Loadout", canvas.transform, new Color(0f, 0f, 0f, 0.7f), null);
        root = dim.gameObject;
        UiKit.Place(dim.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

        // ramka ekranga sig'adi (nisbati saqlanadi), shaffof hoshiya tashqarida qoladi
        frameRt = UiKit.NewRect("Frame", dim.transform);
        fit = frameRt.gameObject.AddComponent<AspectRatioFitter>();
        fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
        float aspect = winSp != null ? winSp.rect.width / Mathf.Max(1f, winSp.rect.height) : 16f / 9f;
        fit.aspectRatio = aspect * ldFrame.width / Mathf.Max(0.01f, ldFrame.height);
        var win = UiKit.NewImage("Window", frameRt, winSp != null ? Color.white : UiKit.PanelColor, winSp);
        win.raycastTarget = false;
        winRt = win.rectTransform;
        ApplyFrame();

        HeadText(ldPetHead, "Hayvonchalar");
        HeadText(ldAvailHead, "Mavjud qurollar");
        chosenHead = HeadText(ldChosenHead, "Tanlangan qurollar");

        petContent = ScrollList("Pets", ldPetArea, 1, out petView, out petGrid);
        availContent = ScrollList("Available", ldAvailArea, availCols, out availView, out availGrid);
        chosenContent = ScrollList("Chosen", ldChosenArea, 1, out chosenView, out chosenGrid);

        for (int i = 0; i < CatNames.Length && i < ldCats.Length; i++)
        {
            int c = i;
            Text t;
            var plate = PlateButton(ldCats[i], CatNames[i], () => { cat = c; lastSig = null; }, out t);
            var hi = UiKit.NewImage("Active", plate.transform, new Color(1f, 0.85f, 0.45f, 0f), null);   // tanlangan tur yorishadi
            hi.raycastTarget = false;
            UiKit.Place(hi.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            hi.transform.SetAsFirstSibling();
            catHi.Add(hi);
            // qizil doirachada son
            var badge = UiKit.NewImage("Badge", plate.transform, Red, UiKit.Circle);
            badge.raycastTarget = false;
            badge.rectTransform.anchorMin = badge.rectTransform.anchorMax = new Vector2(1f, 0f);
            badge.rectTransform.sizeDelta = new Vector2(44f, 44f);
            badge.rectTransform.anchoredPosition = new Vector2(-10f, 6f);
            var bt = Label("N", badge.transform, 24, TextAnchor.MiddleCenter, Color.white);
            bt.fontStyle = FontStyle.Bold;
            UiKit.Place(bt.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            catCount.Add(bt);
        }
        Text st;
        PlateButton(ldStart, "Jangni boshlash", StartBattle, out st);
    }

    void ApplyFrame()
    {
        if (frameRt == null || winRt == null || ldFrame.width <= 0f || ldFrame.height <= 0f) return;
        if (fit != null && fit.enabled == fillScreen) fit.enabled = !fillScreen;
        float m = fillScreen ? 0f : (1f - windowSize) * 0.5f;
        UiKit.Place(frameRt, new Vector2(m, m), new Vector2(1f - m, 1f - m), Vector2.zero, Vector2.zero);
        winRt.anchorMin = new Vector2(-ldFrame.x / ldFrame.width, -ldFrame.y / ldFrame.height);
        winRt.anchorMax = new Vector2((1f - ldFrame.x) / ldFrame.width, (1f - ldFrame.y) / ldFrame.height);
        winRt.offsetMin = Vector2.zero;
        winRt.offsetMax = Vector2.zero;
    }

    // ---------- kartochkalar ----------

    Image Box(string n, Transform parent, Color c, Sprite sp, float x, float y, float w, float h)
    {
        var img = UiKit.NewImage(n, parent, c, sp);
        img.raycastTarget = false;
        var rt = img.rectTransform;
        rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
        rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = new Vector2(x, -y);
        rt.sizeDelta = new Vector2(w, h);
        return img;
    }

    Text LineText(Transform parent, string s, float x, float y, float w, float h, Color c)
    {
        var t = Label("T", parent, Mathf.Max(10, Mathf.RoundToInt(h * 0.68f)), TextAnchor.MiddleLeft, c);
        var rt = t.rectTransform;
        rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
        rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = new Vector2(x, -y);
        rt.sizeDelta = new Vector2(w, h);
        t.horizontalOverflow = HorizontalWrapMode.Wrap;   // joyidan chiqmaydi: sig'masa kichrayadi
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.resizeTextForBestFit = true;
        t.resizeTextMinSize = 8;
        t.resizeTextMaxSize = t.fontSize;
        t.text = s;
        return t;
    }

    // qurol kartochkasi: chidamlilik chizig'i | rasm | ochko, zarar, masofa | o'q
    void WeaponCard(Transform parent, ItemDef d, bool chosen, int slot, Vector2 size)
    {
        float cw = size.x, ch = size.y;
        var bg = CardImage(d != null ? d.id : "Empty", parent, ch);
        if (d == null)
        {
            bg.color = cardSp != null ? new Color(1f, 1f, 1f, 0.45f) : new Color(0.20f, 0.19f, 0.14f, 0.35f);
            var e = Label("Empty", bg.transform, 24, TextAnchor.MiddleCenter, new Color(0.35f, 0.28f, 0.18f, 1f));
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
            else if (!inventory.Equip(id)) Toast.Show(Inventory.SlotCount + " ta uya to'la");
            lastSig = null;
        });

        float pad = Mathf.Max(6f, ch * 0.12f);   // ichidagilar uya hoshiyasidan chiqmaydi
        float stripW = Mathf.Max(5f, ch * 0.06f);

        // chap chetda: qolgan chidamlilik (kamaygan sari qisqaradi)
        int max = Inventory.MaxDur(d);
        int cur = max > 0 ? inventory.CurrentDur(id) : -1;
        bool broken = max > 0 && cur == 0;
        if (max > 0)
        {
            float k = cur < 0 ? 1f : Mathf.Clamp01(cur / (float)max);
            float sh = (ch - pad * 2f) * k;
            var col = Color.Lerp(new Color(0.85f, 0.2f, 0.1f), new Color(0.55f, 0.85f, 0.15f), k);
            if (sh > 0f) Box("Dur", bg.transform, col, null, pad * 0.5f, ch - pad - sh, stripW, sh);
        }
        float x = pad * 0.5f + stripW + pad * 0.5f;   // chiziqdan keyingi joy
        float wIn = cw - x - pad;                      // ichki kenglik

        // tor kartochka (o'rtadagi 3 ustun): tepada rasm + o'q, pastda ikki qator ma'lumot
        // keng kartochka (tanlanganlar): chapda rasm, o'rtada uch qator, o'ngda o'q
        bool wide = cw >= ch * 2f;
        float s, a, x0, tw, rh, y;
        if (wide)
        {
            // namunadagidek: chapda rasm, o'ngda yuqorida o'q (soni ostida), o'rtada uch qator
            float full = ch - pad * 2f;
            s = full * picSize;
            a = string.IsNullOrEmpty(d.ammo) ? 0f : full * ammoSize;
            WeaponPic(bg.transform, d, x, pad + (full - s) * 0.5f, s);
            if (a > 0f) AmmoBox(bg.transform, d, cw - pad - a, pad, a, full - a);
            x0 = x + s + pad * 0.7f;
            tw = cw - x0 - pad - (a > 0f ? a + pad * 0.3f : 0f);
            rh = full / 3f;
            y = pad;
            ApRow(bg.transform, d, x0, y, rh);
            y += rh;
            DmgRow(bg.transform, d, x0, y, tw, rh, broken);
            y += rh;
            RangeRow(bg.transform, d, x0, y, tw, rh);
        }
        else
        {
            float top = (ch - pad * 2f) * 0.58f;
            a = string.IsNullOrEmpty(d.ammo) ? 0f : Mathf.Min(top * 0.85f, wIn * 0.38f);
            s = Mathf.Min(top, wIn - (a > 0f ? a + pad * 0.5f : 0f));
            WeaponPic(bg.transform, d, x, pad, s);
            if (a > 0f) AmmoBox(bg.transform, d, cw - pad - a, pad, a, 0f);
            rh = (ch - pad * 2f - top) / 2f;
            y = pad + top;
            // 1-qator: zarar;  2-qator: ochko soatlari va masofa
            DmgRow(bg.transform, d, x, y, wIn, rh, broken);
            y += rh;
            float apW = ApRow(bg.transform, d, x, y, rh);
            RangeRow(bg.transform, d, x + apW + rh * 0.3f, y, wIn - apW - rh * 0.3f, rh);
        }
    }

    void WeaponPic(Transform card, ItemDef d, float x, float y, float s)
    {
        var qb = Box("IconBg", card, SlotColor(IconDatabase.Quality(d)), null, x, y, s, s);
        var sp = IconDatabase.Item(d.id);
        if (sp == null) return;
        var ic = UiKit.NewImage("Icon", qb.transform, Color.white, sp);
        ic.preserveAspect = true;
        ic.raycastTarget = false;
        float inset = s * 0.08f;
        UiKit.Place(ic.rectTransform, Vector2.zero, Vector2.one, new Vector2(inset, inset), new Vector2(-inset, -inset));
    }

    // o'q: kvadrat rasm; under > 0 bo'lsa soni rasm ostida, aks holda rasm ichida
    void AmmoBox(Transform card, ItemDef d, float x, float y, float a, float under)
    {
        var ad = ItemDatabase.Get(d.ammo);
        var ab = Box("AmmoBg", card, SlotColor(ad != null ? IconDatabase.Quality(ad) : 1), null, x, y, a, a);
        var asp = IconDatabase.Item(d.ammo);
        if (asp != null)
        {
            var ai = UiKit.NewImage("Ammo", ab.transform, Color.white, asp);
            ai.preserveAspect = true;
            ai.raycastTarget = false;
            float ins = a * 0.08f;
            UiKit.Place(ai.rectTransform, Vector2.zero, Vector2.one, new Vector2(ins, under > 0f ? ins : a * 0.24f), new Vector2(-ins, -ins));
        }
        int n = inventory.Count(d.ammo);
        var col = n == 0 ? new Color(1f, 0.35f, 0.25f) : Cream;
        if (under > 0f)
        {
            var t = LineText(card, n.ToString(), x - a, y + a, a * 2f, Mathf.Min(under, a * 0.5f), col);
            t.alignment = TextAnchor.MiddleRight;
            t.fontStyle = FontStyle.Bold;
        }
        else
        {
            var at = Label("AmmoN", ab.transform, Mathf.Max(10, Mathf.RoundToInt(a * 0.27f)), TextAnchor.LowerRight, col);
            at.fontStyle = FontStyle.Bold;
            UiKit.Place(at.rectTransform, Vector2.zero, Vector2.one, new Vector2(2f, 1f), new Vector2(-3f, 0f));
            at.text = n.ToString();
        }
    }

    // soat belgilari: qancha joy olganini qaytaradi
    float ApRow(Transform card, ItemDef d, float x, float y, float rh)
    {
        float ri = rh * 0.78f;
        int ap = Mathf.Clamp(Mathf.Max(1, d.ap), 1, 5);
        for (int i = 0; i < ap; i++)
        {
            if (apSp != null) { var im = Box("AP", card, Color.white, apSp, x + i * ri * 1.05f, y, ri, ri); im.preserveAspect = true; }
            else LineText(card, "o", x + i * ri, y, ri, rh, Cream);
        }
        return ap * ri * 1.05f;
    }

    void DmgRow(Transform card, ItemDef d, float x, float y, float w, float rh, bool broken)
    {
        float ri = rh * 0.78f, tx = x;
        if (dmgSp != null) { var im = Box("Dmg", card, Color.white, dmgSp, x, y, ri, ri); im.preserveAspect = true; tx += ri * 1.15f; }
        float k = broken ? 0.5f : 1f;
        LineText(card, Mathf.RoundToInt(d.dmgMin * k) + "–" + Mathf.RoundToInt(d.dmgMax * k), tx, y, w - (tx - x), rh,
                 broken ? new Color(1f, 0.45f, 0.3f) : Cream);
    }

    void RangeRow(Transform card, ItemDef d, float x, float y, float w, float rh)
    {
        float ri = rh * 0.78f, tx = x;
        bool melee = Mathf.Max(1, d.range) <= 1;
        var rs = melee ? meleeSp : rangeSp;
        if (rs != null) { var im = Box(melee ? "Melee" : "Range", card, Color.white, rs, x, y, ri, ri); im.preserveAspect = true; tx += ri * 1.15f; }
        if (!melee) LineText(card, Mathf.Max(1, d.range).ToString(), tx, y, Mathf.Max(10f, w - (tx - x)), rh, Cream);
        else if (rs == null) LineText(card, "yaqin", tx, y, Mathf.Max(10f, w), rh, Cream);
    }

    // hayvoncha kartochkasi: tanlanmagani xira
    void PetCard(PetSystem.Pet p, Vector2 size)
    {
        var bg = CardImage(p.Name, petContent, size.y);
        var cg = bg.gameObject.AddComponent<CanvasGroup>();
        cg.alpha = p.fight ? 1f : 0.35f;
        var b = bg.gameObject.AddComponent<Button>();
        b.targetGraphic = bg;
        var pp = p;
        b.onClick.AddListener(() => { Toast.Show(pets.ToggleFight(pp)); lastSig = null; });

        float pad = Mathf.Max(4f, size.y * 0.06f);
        var sp = pets.Portrait(p);
        if (sp != null)
        {
            var ic = UiKit.NewImage("Icon", bg.transform, Color.white, sp);
            ic.preserveAspect = true;
            ic.raycastTarget = false;
            UiKit.Place(ic.rectTransform, new Vector2(0f, 0.28f), Vector2.one, new Vector2(pad, 0f), new Vector2(-pad, -pad));
        }
        var t = Label("Name", bg.transform, Mathf.Max(10, Mathf.RoundToInt(size.y * 0.13f)), TextAnchor.MiddleCenter, Cream);
        t.resizeTextForBestFit = true;
        t.resizeTextMinSize = 10;
        t.resizeTextMaxSize = Mathf.Max(10, Mathf.RoundToInt(size.y * 0.13f));
        UiKit.Place(t.rectTransform, Vector2.zero, new Vector2(1f, 0.28f), new Vector2(pad, pad * 0.5f), new Vector2(-pad, 0f));
        t.text = p.Name + "  " + p.level + "-dar." + (p.CanFight ? "" : "\n<color=#E05A3A>jangga yaroqsiz</color>");
        t.supportRichText = true;
        if (p.fight)
        {
            var o = UiKit.NewImage("Sel", bg.transform, new Color(0.55f, 0.85f, 0.15f, 1f), null);
            o.raycastTarget = false;
            UiKit.Place(o.rectTransform, Vector2.zero, new Vector2(1f, 0f), Vector2.zero, new Vector2(0f, 5f));
        }
    }

    // ---------- yangilash ----------

    Vector2 CellFor(RectTransform view, int cols, int rows)
    {
        float w = view.rect.width - 8f, h = view.rect.height - 8f;
        return new Vector2(Mathf.Floor((w - spacing * (cols - 1)) / cols), Mathf.Floor((h - spacing * (rows - 1)) / rows));
    }

    void Rebuild()
    {
        foreach (var c in new[] { petContent, availContent, chosenContent })
            for (int i = c.childCount - 1; i >= 0; i--) Destroy(c.GetChild(i).gameObject);

        // hayvonchalar: 3 tasi sig'adi
        var pc = CellFor(petView, 1, petRows);
        petGrid.cellSize = pc;
        if (pets != null && pets.HasPet) foreach (var p in pets.Pets) PetCard(p, pc);
        else
        {
            var t = Label("Empty", petContent, 22, TextAnchor.MiddleCenter, new Color(0.35f, 0.28f, 0.18f, 1f));
            t.text = "Hayvoncha\nyo'q";
        }

        // mavjud qurollar: 3x3 sig'adi
        var ac = CellFor(availView, availCols, availRows);
        availGrid.cellSize = ac;
        var list = Available(cat);
        foreach (var d in list) WeaponCard(availContent, d, false, 0, ac);
        if (list.Count == 0)
        {
            var t = Label("Empty", availContent, 26, TextAnchor.MiddleCenter, new Color(0.35f, 0.28f, 0.18f, 1f));
            t.text = "Bu turdagi qurol yo'q";
        }

        // tanlangan: 3 uya bo'lsa 3 tasi, 4 bo'lsa 4 tasi sig'adi; 5 dan boshlab skroll
        int vis = Mathf.Clamp(Inventory.SlotCount, 3, 4);
        var cc = CellFor(chosenView, 1, vis);
        chosenGrid.cellSize = cc;
        int chosen = 0;
        for (int i = 0; i < Inventory.SlotCount; i++)
        {
            var d = inventory.SlotItem(i);
            if (d != null) chosen++;
            WeaponCard(chosenContent, d, true, i, cc);
        }
        chosenHead.text = "Tanlangan qurollar " + chosen + "/" + Inventory.SlotCount;

        for (int i = 0; i < catHi.Count; i++)
        {
            catHi[i].color = new Color(1f, 0.85f, 0.45f, i == cat ? 0.28f : 0f);
            int n = Available(i).Count;
            catCount[i].text = n.ToString();
            catCount[i].transform.parent.gameObject.SetActive(n > 0);
        }
    }

    void Update()
    {
        if (!open || inventory == null) return;
        ApplyFrame();
        var ac = CellFor(availView, availCols, availRows);
        string petSig = "";
        if (pets != null) foreach (var p in pets.Pets) petSig += p.fight + "," + p.level + "," + p.CanFight + ";";
        string sig = inventory.SaveString() + "|" + inventory.SlotsString() + "|" + cat + "|" + Inventory.SlotCount + "|" +
                     petSig + "|" + Mathf.RoundToInt(ac.x) + "x" + Mathf.RoundToInt(ac.y);
        if (sig != lastSig && ac.x > 20f)
        {
            lastSig = sig;
            Rebuild();
        }
    }
}
