using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// Baliq ovi oynasi (ui_fish_window rasmi):
// chapda qarmoq va xo'rak, pastda "xo'rak = baliq xN", o'ngda tutilgan narsalar.
// Har "Tutish": 1 xo'rak, qarmoq chidamliligidan 1, energiya va vaqt sarflanadi.
// Tutiladigan narsalar soni xo'rakning bait=N tegiga bog'liq ("Baliqchi" medali oshiradi);
// har bir dona Data/fishing_loot.csv dagi og'irliklar bo'yicha tanlanadi (asosan baliq).
public class FishingWindow : MonoBehaviour
{
    public GroundSystem ground;

    [Header("Tutish")]
    public int minutesPerCatch = 15;
    public float energyPerCatch = 5f;

    [Header("Oyna uyalari (ui_fish_window rasmiga nisbatan, 0..1)")]
    public Rect rodArea = new Rect(0.2597f, 0.6389f, 0.0848f, 0.1508f);
    public Rect rodPrevArea = new Rect(0.1734f, 0.6759f, 0.0439f, 0.0780f);
    public Rect rodNextArea = new Rect(0.3869f, 0.6759f, 0.0432f, 0.0780f);
    public Rect baitArea = new Rect(0.2597f, 0.3942f, 0.0841f, 0.1508f);
    public Rect baitPrevArea = new Rect(0.1734f, 0.4312f, 0.0439f, 0.0780f);
    public Rect baitNextArea = new Rect(0.3869f, 0.4312f, 0.0432f, 0.0780f);
    public Rect eqLeftArea = new Rect(0.2418f, 0.1944f, 0.0432f, 0.0767f);
    public Rect eqSignArea = new Rect(0.2850f, 0.1944f, 0.0342f, 0.0767f);
    public Rect eqRightArea = new Rect(0.3192f, 0.1958f, 0.0439f, 0.0754f);
    public Rect resultArea = new Rect(0.5208f, 0.1746f, 0.3542f, 0.6481f);
    public Rect closeArea = new Rect(0.3051f, 0.0635f, 0.1838f, 0.0661f);
    public Rect catchArea = new Rect(0.5089f, 0.0635f, 0.1845f, 0.0661f);
    public int resultColumns = 4;

    static readonly Color Ink = new Color(0.25f, 0.17f, 0.10f, 1f);       // qog'oz ustidagi yozuv
    static readonly Color Cream = new Color(0.95f, 0.9f, 0.8f, 1f);
    static readonly Color Gold = new Color(1f, 0.85f, 0.45f, 1f);

    class LootRow { public string id; public float w; }
    static List<LootRow> loot;

    GameObject popup;
    RectTransform win, rodRt, rodPrevRt, rodNextRt, baitRt, baitPrevRt, baitNextRt;
    RectTransform eqLeftRt, eqSignRt, eqRightRt, resultRt, closeRt, catchRt, gridRt;
    Image rodIcon, baitIcon, eqBaitIcon, eqFishIcon;
    Text rodFallback, baitFallback, eqFishText, infoText, catchText;
    readonly List<string> rods = new List<string>();
    readonly List<string> baits = new List<string>();
    readonly List<string> caughtOrder = new List<string>();
    readonly Dictionary<string, int> caught = new Dictionary<string, int>();
    int rodIndex, baitIndex;
    string lastSig;

    TravelController Travel { get { return ground != null ? ground.travel : null; } }
    SurvivalStats Stats { get { return ground != null ? ground.stats : null; } }
    Inventory Inv { get { return ground != null ? ground.inventory : null; } }

    void Start()
    {
        if (ground == null) ground = GetComponent<GroundSystem>();
        Build();
        popup.SetActive(false);
    }

    public bool IsOpen { get { return popup != null && popup.activeSelf; } }

    public void Open()
    {
        if (popup == null || Inv == null) return;
        caught.Clear();
        caughtOrder.Clear();
        RefreshLists();
        lastSig = null;
        popup.SetActive(true);
    }

    public void Close() { if (popup != null) popup.SetActive(false); }

    // ---------- ma'lumot ----------

    static void LoadLoot()
    {
        if (loot != null) return;
        loot = new List<LootRow>();
        var ta = Resources.Load<TextAsset>("Data/fishing_loot");
        if (ta != null)
        {
            bool header = true;
            foreach (var raw in ta.text.Split('\n'))
            {
                var line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#")) continue;
                if (header) { header = false; continue; }
                var c = line.Split(',');
                float w;
                if (c.Length >= 2 && float.TryParse(c[1].Trim(), System.Globalization.NumberStyles.Float,
                                                     System.Globalization.CultureInfo.InvariantCulture, out w) && w > 0f &&
                    ItemDatabase.Get(c[0].Trim()) != null)
                    loot.Add(new LootRow { id = c[0].Trim(), w = w });
            }
        }
        if (loot.Count == 0) loot.Add(new LootRow { id = "fish", w = 1f });
    }

    static string RollLoot()
    {
        LoadLoot();
        float sum = 0f;
        foreach (var r in loot) sum += r.w;
        float x = Random.value * sum;
        foreach (var r in loot) { x -= r.w; if (x <= 0f) return r.id; }
        return loot[loot.Count - 1].id;
    }

    // xo'rak qiymati: bait=N (faqat "bait" bo'lsa 1)
    public static int BaitValue(ItemDef d)
    {
        if (d == null || string.IsNullOrEmpty(d.tags)) return 0;
        foreach (var t in d.tags.Split(';'))
        {
            var s = t.Trim();
            if (s == "bait") return 1;
            if (s.StartsWith("bait="))
            {
                int v;
                return int.TryParse(s.Substring(5), out v) ? Mathf.Max(0, v) : 1;
            }
        }
        return 0;
    }

    // ---------- mantiq ----------

    void RefreshLists()
    {
        string curRod = rodIndex < rods.Count ? rods[rodIndex] : null;
        string curBait = baitIndex < baits.Count ? baits[baitIndex] : null;

        rods.Clear();
        if (ground != null)
            foreach (var r in ground.rodItems) if (Inv.Has(r)) rods.Add(r);

        baits.Clear();
        var list = new List<ItemDef>();
        foreach (var d in ItemDatabase.All) if (BaitValue(d) > 0 && Inv.Has(d.id)) list.Add(d);
        list.Sort((a, b) => BaitValue(b).CompareTo(BaitValue(a)));   // eng yaxshisi birinchi
        foreach (var d in list) baits.Add(d.id);

        int i = curRod != null ? rods.IndexOf(curRod) : -1;
        rodIndex = i >= 0 ? i : 0;
        i = curBait != null ? baits.IndexOf(curBait) : -1;
        baitIndex = i >= 0 ? i : 0;
    }

    ItemDef Rod { get { return rodIndex < rods.Count ? ItemDatabase.Get(rods[rodIndex]) : null; } }
    ItemDef Bait { get { return baitIndex < baits.Count ? ItemDatabase.Get(baits[baitIndex]) : null; } }

    string Blocked()
    {
        if (ground == null || ground.Busy()) return "Hozir mumkin emas";
        if (!Travel.NearWater(Travel.PlayerCell)) return "Yaqinda suv yo'q";
        if (Rod == null) return "Qarmoq kerak";
        if (Bait == null) return "Xo'rak kerak: non, qotgan buxanka, yog' yoki aynigan ovqat";
        if (Stats != null && Stats.energy < energyPerCatch) return "Energiya yetarli emas";
        return null;
    }

    void StepRod(int d)
    {
        if (rods.Count == 0) return;
        rodIndex = (rodIndex + d + rods.Count) % rods.Count;
        lastSig = null;
    }

    void StepBait(int d)
    {
        if (baits.Count == 0) return;
        baitIndex = (baitIndex + d + baits.Count) % baits.Count;
        lastSig = null;
    }

    void DoCatch()
    {
        string why = Blocked();
        if (why != null) { Travel.SetMessage(why); return; }
        var rod = Rod;
        var bait = Bait;

        Inv.Remove(bait.id, 1);
        if (Stats != null) Stats.energy = Mathf.Max(0f, Stats.energy - energyPerCatch);

        float fn = BaitValue(bait) * (1f + AbilityBonus.Get("fish") / 100f);   // "Baliqchi"
        int n = Mathf.FloorToInt(fn) + (Random.value < fn - Mathf.Floor(fn) ? 1 : 0);
        for (int i = 0; i < n; i++)
        {
            string id = RollLoot();
            ground.AddToGround(Travel.PlayerCell, id, 1);
            int c;
            caught.TryGetValue(id, out c);
            if (c == 0) caughtOrder.Add(id);
            caught[id] = c + 1;
        }

        string broken = Inventory.Num(rod, "dur") > 0f ? Inv.UseDurability(rod.id) : null;
        if (broken != null) Travel.SetMessage(broken);
        Travel.AddDays(minutesPerCatch / 1440f);
        RefreshLists();
        lastSig = null;
    }

    // ---------- ko'rinish ----------

    static void PlaceArea(RectTransform rt, Rect r)
    {
        rt.anchorMin = new Vector2(r.xMin, r.yMin);
        rt.anchorMax = new Vector2(r.xMax, r.yMax);
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }

    static Text Label(string n, Transform parent, int size, Color col, TextAnchor a)
    {
        var t = UiKit.NewText(n, parent, size, a);
        t.color = col;
        t.horizontalOverflow = HorizontalWrapMode.Wrap;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        return t;
    }

    RectTransform Click(string n, UnityEngine.Events.UnityAction act)
    {
        var img = UiKit.NewImage(n, win, new Color(0f, 0f, 0f, 0f), null);   // ko'rinmas, lekin bosiladi
        var b = img.gameObject.AddComponent<Button>();
        b.targetGraphic = img;
        b.onClick.AddListener(act);
        return img.rectTransform;
    }

    Image SlotIcon(string n, out RectTransform rt, out Text fallback)
    {
        rt = UiKit.NewRect(n, win);
        var img = UiKit.NewImage("Icon", rt, Color.white, null);
        img.preserveAspect = true;
        img.raycastTarget = false;
        UiKit.Place(img.rectTransform, Vector2.zero, Vector2.one, new Vector2(6f, 6f), new Vector2(-6f, -6f));
        fallback = Label("Name", rt, 18, Ink, TextAnchor.MiddleCenter);
        UiKit.Place(fallback.rectTransform, Vector2.zero, Vector2.one, new Vector2(4f, 4f), new Vector2(-4f, -4f));
        return img;
    }

    RectTransform Arrow(string n, Sprite arrowSp, bool flip, UnityEngine.Events.UnityAction act)
    {
        var rt = Click(n, act);
        if (arrowSp != null)
        {
            var img = UiKit.NewImage("Icon", rt, Ink, arrowSp);
            img.preserveAspect = true;
            img.raycastTarget = false;
            UiKit.Place(img.rectTransform, new Vector2(0.15f, 0.15f), new Vector2(0.85f, 0.85f), Vector2.zero, Vector2.zero);
            if (flip) img.rectTransform.localScale = new Vector3(-1f, 1f, 1f);
        }
        else
        {
            var t = Label("T", rt, 36, Ink, TextAnchor.MiddleCenter);
            UiKit.Place(t.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            t.text = flip ? "<" : ">";
            t.fontStyle = FontStyle.Bold;
        }
        return rt;
    }

    void Build()
    {
        var winSp = IconDatabase.Load("Icons/ui/ui_fish_window") ?? IconDatabase.Load("Icons/ui_fish_window");
        var arrowSp = IconDatabase.Load("Icons/ui_icon_arrow");

        var canvas = UiKit.MakeCanvas("FishUI", 25);
        var dim = UiKit.NewImage("FishPopup", canvas.transform, new Color(0f, 0f, 0f, 0.6f), null);
        popup = dim.gameObject;
        UiKit.Place(dim.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

        var holder = UiKit.NewRect("Holder", dim.transform);
        UiKit.Place(holder, new Vector2(0.03f, 0.03f), new Vector2(0.97f, 0.97f), Vector2.zero, Vector2.zero);
        var frame = UiKit.NewImage("Window", holder, winSp != null ? Color.white : new Color(0.2f, 0.15f, 0.1f), winSp);
        win = frame.rectTransform;
        UiKit.Place(win, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        var fit = frame.gameObject.AddComponent<AspectRatioFitter>();
        fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
        fit.aspectRatio = winSp != null ? winSp.rect.width / Mathf.Max(1f, winSp.rect.height) : 1.78f;

        // chap: qarmoq va xo'rak
        rodIcon = SlotIcon("Rod", out rodRt, out rodFallback);
        rodPrevRt = Arrow("RodPrev", arrowSp, true, () => StepRod(-1));
        rodNextRt = Arrow("RodNext", arrowSp, false, () => StepRod(1));
        baitIcon = SlotIcon("Bait", out baitRt, out baitFallback);
        baitPrevRt = Arrow("BaitPrev", arrowSp, true, () => StepBait(-1));
        baitNextRt = Arrow("BaitNext", arrowSp, false, () => StepBait(1));

        // pastda: xo'rak = baliq xN
        Text dummy;
        eqBaitIcon = SlotIcon("EqBait", out eqLeftRt, out dummy);
        eqSignRt = UiKit.NewRect("EqSign", win);
        var eq = Label("T", eqSignRt, 44, Cream, TextAnchor.MiddleCenter);
        eq.fontStyle = FontStyle.Bold;
        eq.horizontalOverflow = HorizontalWrapMode.Overflow;
        UiKit.Place(eq.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        eq.text = "=";
        eqFishIcon = SlotIcon("EqFish", out eqRightRt, out dummy);
        UiKit.Place(eqFishIcon.rectTransform, new Vector2(0f, 0.25f), Vector2.one, new Vector2(4f, 0f), new Vector2(-4f, -4f));
        eqFishText = Label("Count", eqRightRt, 20, Ink, TextAnchor.LowerCenter);
        eqFishText.fontStyle = FontStyle.Bold;
        eqFishText.horizontalOverflow = HorizontalWrapMode.Overflow;
        UiKit.Place(eqFishText.rectTransform, Vector2.zero, new Vector2(1f, 0.32f), Vector2.zero, Vector2.zero);

        // o'ng: oldin sarf yozuvi, keyin tutilganlar to'ri
        resultRt = UiKit.NewRect("Result", win);
        infoText = Label("Info", resultRt, 30, Ink, TextAnchor.MiddleCenter);
        infoText.fontStyle = FontStyle.Bold;
        infoText.lineSpacing = 1.3f;
        UiKit.Place(infoText.rectTransform, Vector2.zero, Vector2.one, new Vector2(20f, 20f), new Vector2(-20f, -20f));
        gridRt = UiKit.NewRect("Grid", resultRt);
        UiKit.Place(gridRt, Vector2.zero, Vector2.one, new Vector2(16f, 16f), new Vector2(-16f, -16f));
        var grid = gridRt.gameObject.AddComponent<GridLayoutGroup>();
        grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
        grid.constraintCount = Mathf.Max(1, resultColumns);
        grid.spacing = new Vector2(10f, 10f);
        grid.childAlignment = TextAnchor.UpperLeft;

        // pastki tugmalar (rasmdagi chuqurchalar ustiga yozuv)
        closeRt = Click("Close", Close);
        var ct = Label("Label", closeRt, 30, Cream, TextAnchor.MiddleCenter);
        ct.fontStyle = FontStyle.Bold;
        UiKit.Place(ct.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        ct.text = "Yopish";
        catchRt = Click("Catch", DoCatch);
        catchText = Label("Label", catchRt, 30, Gold, TextAnchor.MiddleCenter);
        catchText.fontStyle = FontStyle.Bold;
        UiKit.Place(catchText.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        catchText.text = "Tutish";

        ApplyAreas();
    }

    void ApplyAreas()
    {
        if (rodRt == null) return;
        PlaceArea(rodRt, rodArea);
        PlaceArea(rodPrevRt, rodPrevArea);
        PlaceArea(rodNextRt, rodNextArea);
        PlaceArea(baitRt, baitArea);
        PlaceArea(baitPrevRt, baitPrevArea);
        PlaceArea(baitNextRt, baitNextArea);
        PlaceArea(eqLeftRt, eqLeftArea);
        PlaceArea(eqSignRt, eqSignArea);
        PlaceArea(eqRightRt, eqRightArea);
        PlaceArea(resultRt, resultArea);
        PlaceArea(closeRt, closeArea);
        PlaceArea(catchRt, catchArea);
    }

    static void SetIcon(Image img, Text fallback, ItemDef d)
    {
        var sp = d != null ? IconDatabase.Item(d.id) : null;
        img.sprite = sp;
        img.enabled = sp != null;
        if (fallback != null) fallback.text = sp == null && d != null ? d.name : "";
    }

    void RebuildGrid()
    {
        for (int i = gridRt.childCount - 1; i >= 0; i--) Destroy(gridRt.GetChild(i).gameObject);
        if (caughtOrder.Count == 0) return;
        Canvas.ForceUpdateCanvases();
        var grid = gridRt.GetComponent<GridLayoutGroup>();
        int cols = Mathf.Max(1, resultColumns);
        float cw = Mathf.Floor((gridRt.rect.width - grid.spacing.x * (cols - 1)) / cols);
        grid.cellSize = new Vector2(Mathf.Max(40f, cw), Mathf.Max(40f, cw * 1.2f));

        foreach (var id in caughtOrder)
        {
            var d = ItemDatabase.Get(id);
            var cell = UiKit.NewRect(id, gridRt);
            var img = UiKit.NewImage("Icon", cell, Color.white, null);
            img.preserveAspect = true;
            img.raycastTarget = false;
            UiKit.Place(img.rectTransform, new Vector2(0f, 0.22f), Vector2.one, new Vector2(6f, 0f), new Vector2(-6f, -4f));
            var sp = IconDatabase.Item(id);
            img.sprite = sp;
            img.enabled = sp != null;
            var t = Label("Count", cell, 26, Ink, TextAnchor.MiddleCenter);
            t.fontStyle = FontStyle.Bold;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.Place(t.rectTransform, Vector2.zero, new Vector2(1f, 0.22f), Vector2.zero, Vector2.zero);
            t.text = (sp == null && d != null ? d.name + " " : "") + "x" + caught[id];
        }
    }

    void Refresh()
    {
        RefreshLists();
        var rod = Rod;
        var bait = Bait;

        SetIcon(rodIcon, rodFallback, rod);
        if (rod == null) rodFallback.text = "Qarmoq yo'q";
        SetIcon(baitIcon, baitFallback, bait);
        if (bait == null) baitFallback.text = "Xo'rak yo'q";
        rodPrevRt.gameObject.SetActive(rods.Count > 1);
        rodNextRt.gameObject.SetActive(rods.Count > 1);
        baitPrevRt.gameObject.SetActive(baits.Count > 1);
        baitNextRt.gameObject.SetActive(baits.Count > 1);

        SetIcon(eqBaitIcon, null, bait);
        var fishDef = ItemDatabase.Get(ground.fishItem);
        SetIcon(eqFishIcon, null, bait != null ? fishDef : null);
        eqFishText.text = bait != null ? "x" + BaitValue(bait) : "";

        bool any = caughtOrder.Count > 0;
        infoText.gameObject.SetActive(!any);
        if (!any)
        {
            string why = Blocked();
            infoText.text = "Vaqt: " + minutesPerCatch + " daqiqa\nEnergiya: -" + Mathf.RoundToInt(energyPerCatch) +
                            (why != null ? "\n\n<size=24>" + why + "</size>" : "");
        }
        RebuildGrid();
        catchText.color = Blocked() == null ? Gold : new Color(0.6f, 0.58f, 0.55f, 1f);
    }

    void Update()
    {
        if (popup == null || !popup.activeSelf) return;
        if (ground == null || !ground.IsOpen || Travel == null || Travel.locked) { Close(); return; }
        ApplyAreas();
        var sb = new System.Text.StringBuilder();
        foreach (var id in caughtOrder) sb.Append(id).Append(caught[id]).Append(',');
        string sig = Inv.SaveString() + "|" + rodIndex + "|" + baitIndex + "|" + sb + "|" +
                     (Stats != null ? Mathf.FloorToInt(Stats.energy) : 0) + "|" + Travel.PlayerCell;
        if (sig != lastSig)
        {
            lastSig = sig;
            Refresh();
        }
    }
}
