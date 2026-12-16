using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

// Daraja medallari: firstLevel dan boshlab har darajada 5 ta medaldan bittasini tanlash.
// Har goldEvery-darajada tanlovda bitta oltin bo'ladi. Zanjirda (I, II, III...) yangisi eskisining o'rnini oladi.
// Medallar tugasa, tizim o'zi to'xtaydi.
public class LevelMedalSystem : MonoBehaviour
{
    public static LevelMedalSystem Instance { get; private set; }

    public ProgressionSystem progression;
    public TravelController travel;
    public SurvivalStats stats;

    [Header("Qoidalar")]
    public int firstLevel = 26;      // 25-darajadan oshganda
    public int goldEvery = 5;        // har 5-darajada bitta oltin
    public int offerCount = 5;
    public string[] disabledEffects = { "fish" };   // hali o'yinda yo'q tizimlar
#if UNITY_EDITOR
    [Header("Test")]
    public bool debugAllMedals = false;   // belgilansa: barcha medallar (har zanjirning eng yuqorisi ishlaydi)
#endif

    public class MedalDef
    {
        public string id, name, tier, requires, icon, desc;
        public readonly List<KeyValuePair<string, float>> effects = new List<KeyValuePair<string, float>>();
    }
    class Pending { public int level; public List<string> offer = new List<string>(); }

    static List<MedalDef> all;
    static readonly Dictionary<string, MedalDef> byId = new Dictionary<string, MedalDef>();
    readonly HashSet<string> owned = new HashSet<string>();
    readonly List<Pending> pending = new List<Pending>();
    int grantedUpTo;
    bool open;
    string selected;
    string lastSig;

    GameObject winRoot;
    Text titleText, hintText;
    bool seen = true;   // profil ochilib, yangi tanlov ko'rilganmi
    RectTransform cardsRt;
    Image chooseBg;

    // ---------- ma'lumot ----------
    public static List<MedalDef> All { get { Load(); return all; } }
    public static MedalDef Get(string id) { Load(); MedalDef m; return id != null && byId.TryGetValue(id, out m) ? m : null; }

    static void Load()
    {
        if (all != null) return;
        all = new List<MedalDef>();
        var ta = Resources.Load<TextAsset>("Data/level_medals");
        if (ta == null) { Debug.LogWarning("level_medals.csv topilmadi"); return; }
        bool header = true;
        foreach (var raw in ta.text.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith("#")) continue;
            if (header) { header = false; continue; }
            var c = line.Split(',');
            if (c.Length < 7 || c[0].Trim().Length == 0) continue;
            var m = new MedalDef
            {
                id = c[0].Trim(),
                name = c[1].Trim(),
                tier = c[2].Trim(),
                requires = c[3].Trim(),
                icon = c[5].Trim(),
                desc = string.Join(",", c, 6, c.Length - 6).Trim()
            };
            foreach (var part in c[4].Split(';'))
            {
                var kv = part.Split('=');
                float v;
                if (kv.Length == 2 && float.TryParse(kv[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v))
                    m.effects.Add(new KeyValuePair<string, float>(kv[0].Trim(), v));
            }
            all.Add(m);
            byId[m.id] = m;
        }
    }

    public bool Owns(string id) { return owned.Contains(id); }
    public int OwnedCount { get { return owned.Count; } }
    public int PendingCount { get { return pending.Count; } }
    public bool ProfileAlert { get { return pending.Count > 0 && !seen; } }   // profil tugmasidagi "!"
    public void MarkSeen() { seen = true; }
    public void OpenChoice() { if (pending.Count > 0) { open = true; selected = null; lastSig = null; } }

    bool Disabled(MedalDef m)
    {
        foreach (var e in m.effects) if (System.Array.IndexOf(disabledEffects, e.Key) >= 0) return true;
        return false;
    }

    // zanjirda keyingisi olingan bo'lsa, bu medal endi ishlamaydi
    bool Superseded(MedalDef m)
    {
        foreach (var o in owned) { var x = Get(o); if (x != null && x.requires == m.id) return true; }
        return false;
    }

    // Profilda ko'rsatiladigan va ishlaydigan medallar (har zanjirdan eng yuqorisi)
    public List<MedalDef> ActiveMedals()
    {
        var l = new List<MedalDef>();
        foreach (var m in All) if (owned.Contains(m.id) && !Superseded(m)) l.Add(m);
        return l;
    }

    // ProfilePanel.ApplyAbilities har kadr chaqiradi
    public static void AddBonuses()
    {
        if (Instance == null) return;
        foreach (var m in Instance.ActiveMedals())
            foreach (var e in m.effects) AbilityBonus.Add(e.Key, e.Value);
    }

    bool Available(MedalDef m)
    {
        if (owned.Contains(m.id) || Disabled(m)) return false;
        return string.IsNullOrEmpty(m.requires) || owned.Contains(m.requires);
    }

    int RemainingCount()
    {
        int n = 0;
        foreach (var m in All) if (!owned.Contains(m.id) && !Disabled(m)) n++;
        return n;
    }

    void MakeOffer(Pending p)
    {
        var gold = new List<string>();
        var other = new List<string>();
        foreach (var m in All) if (Available(m)) (m.tier == "gold" ? gold : other).Add(m.id);
        Shuffle(gold);
        Shuffle(other);
        p.offer.Clear();
        bool goldLevel = goldEvery > 0 && p.level % goldEvery == 0;
        if (other.Count == 0) { foreach (var g in gold) if (p.offer.Count < offerCount) p.offer.Add(g); return; }
        if (goldLevel && gold.Count > 0) p.offer.Add(gold[0]);
        foreach (var o in other) if (p.offer.Count < offerCount) p.offer.Add(o);
    }

    static void Shuffle(List<string> l)
    {
        for (int i = l.Count - 1; i > 0; i--) { int j = Random.Range(0, i + 1); var t = l[i]; l[i] = l[j]; l[j] = t; }
    }

    void Grant()
    {
        if (progression == null) return;
        if (grantedUpTo < firstLevel - 1) grantedUpTo = firstLevel - 1;
        while (grantedUpTo < progression.Level)
        {
            grantedUpTo++;
            if (RemainingCount() <= pending.Count) continue;   // medallar tugagan
            pending.Add(new Pending { level = grantedUpTo });
            seen = false;
        }
    }

    Pending Front()
    {
        if (pending.Count == 0) return null;
        var p = pending[0];
        p.offer.RemoveAll(id => { var m = Get(id); return m == null || !Available(m); });
        if (p.offer.Count == 0) MakeOffer(p);
        if (p.offer.Count == 0) { pending.RemoveAt(0); return Front(); }
        return p;
    }

    void Choose()
    {
        var p = Front();
        if (p == null || selected == null || !p.offer.Contains(selected)) return;
        owned.Add(selected);
        var m = Get(selected);
        pending.RemoveAt(0);
        selected = null;
        lastSig = null;
        if (travel != null && m != null) travel.SetMessage("Yangi medal: " + m.name + "\n" + m.desc);
        if (pending.Count == 0) open = false;
    }

    // ---------- saqlash ----------
    public string SaveString()
    {
        var sb = new System.Text.StringBuilder();
        sb.Append(grantedUpTo).Append('|').Append(string.Join(",", new List<string>(owned).ToArray())).Append('|');
        var ps = new List<string>();
        foreach (var p in pending) ps.Add(p.level + ":" + string.Join("/", p.offer.ToArray()));
        sb.Append(string.Join(";", ps.ToArray()));
        return sb.ToString();
    }

    public void LoadSave(string s)
    {
        owned.Clear();
        pending.Clear();
        grantedUpTo = 0;
        lastSig = null;
        seen = true;
        if (string.IsNullOrEmpty(s)) return;
        var parts = s.Split('|');
        int.TryParse(parts[0], out grantedUpTo);
        if (parts.Length > 1) foreach (var id in parts[1].Split(',')) if (id.Trim().Length > 0) owned.Add(id.Trim());
        if (parts.Length > 2)
            foreach (var ps in parts[2].Split(';'))
            {
                var kv = ps.Split(':');
                int lv;
                if (kv.Length < 1 || !int.TryParse(kv[0], out lv)) continue;
                var p = new Pending { level = lv };
                if (kv.Length > 1) foreach (var id in kv[1].Split('/')) if (id.Trim().Length > 0) p.offer.Add(id.Trim());
                pending.Add(p);
            }
        seen = pending.Count == 0;
    }

    // ---------- hayot sikli ----------
    void Awake() { Instance = this; }

    void Start()
    {
        if (progression == null) progression = FindFirstObjectByType<ProgressionSystem>();
        if (travel == null) travel = FindFirstObjectByType<TravelController>();
        if (stats == null) stats = FindFirstObjectByType<SurvivalStats>();
        Load();
        BuildUi();
    }

    void Update()
    {
        Grant();
#if UNITY_EDITOR
        if (debugAllMedals)
        {
            bool added = false;
            foreach (var m in All)
                if (!Disabled(m) && owned.Add(m.id)) added = true;
            if (added) { pending.Clear(); lastSig = null; }
        }
#endif
        bool hide = travel == null || travel.locked || (stats != null && stats.IsDead);
        if (hide) open = false;

        if (winRoot.activeSelf != open) winRoot.SetActive(open);
        if (!open) return;

        var p = Front();
        if (p == null) { open = false; return; }
        string sig = p.level + "|" + string.Join("/", p.offer.ToArray()) + "|" + selected + "|" + pending.Count;
        if (sig != lastSig) { lastSig = sig; Rebuild(p); }
    }

    // ---------- ko'rinish ----------
    static string TierName(string t)
    {
        switch (t) { case "bronze": return "bronza"; case "silver": return "kumush"; case "gold": return "oltin"; default: return t; }
    }

    public static Sprite Icon(MedalDef m)
    {
        return IconDatabase.Load("Icons/medal_" + m.icon) ?? IconDatabase.Load("Icons/medal_" + m.tier);
    }

    [Header("Oyna (ui_medal_window rasmiga nisbatan, 0..1)")]
    public Rect titleArea = new Rect(0.327f, 0.831f, 0.361f, 0.084f);
    public Rect hintArea = new Rect(0.141f, 0.700f, 0.723f, 0.035f);
    public Rect cardsArea = new Rect(0.141f, 0.260f, 0.723f, 0.434f);
    public Rect laterBtnArea = new Rect(0.245f, 0.119f, 0.222f, 0.060f);
    public Rect chooseBtnArea = new Rect(0.533f, 0.119f, 0.225f, 0.060f);
    public float windowHeight = 0.98f;   // ekran balandligiga nisbatan

    RectTransform titleRt, hintRt, laterRt, chooseRt;
    GridLayoutGroup cardGrid;
    public float cardGap = 12f;
    Text chooseText;

    static void Area(RectTransform rt, Rect r)
    {
        rt.anchorMin = new Vector2(r.xMin, r.yMin);
        rt.anchorMax = new Vector2(r.xMax, r.yMax);
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }

    static Text Label(string n, Transform parent, int size, Color col)
    {
        var t = UiKit.NewText(n, parent, size, TextAnchor.MiddleCenter);
        t.color = col;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        var sh = t.gameObject.AddComponent<Shadow>();
        sh.effectColor = new Color(0f, 0f, 0f, 0.85f);
        sh.effectDistance = new Vector2(2f, -2f);
        UiKit.Place(t.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        return t;
    }

    RectTransform ClickArea(string n, Transform parent, UnityEngine.Events.UnityAction act)
    {
        var img = UiKit.NewImage(n, parent, new Color(0f, 0f, 0f, 0f), null);   // ko'rinmas, lekin bosiladi
        var b = img.gameObject.AddComponent<Button>();
        b.targetGraphic = img;
        b.onClick.AddListener(act);
        return img.rectTransform;
    }

    void BuildUi()
    {
        var c2 = UiKit.MakeCanvas("LevelMedalUI", 30);
        var dim = UiKit.NewImage("Dim", c2.transform, new Color(0f, 0f, 0f, 0.75f), null);
        UiKit.Place(dim.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        winRoot = dim.gameObject;

        var winSp = IconDatabase.Load("Icons/ui/ui_medal_window") ?? IconDatabase.Load("Icons/ui_medal_window");
        var panel = UiKit.NewImage("Window", dim.transform, winSp != null ? Color.white : UiKit.PanelColor, winSp);
        var prt = panel.rectTransform;
        prt.anchorMin = new Vector2(0.5f, 0.5f);
        prt.anchorMax = new Vector2(0.5f, 0.5f);
        prt.pivot = new Vector2(0.5f, 0.5f);
        var fit = panel.gameObject.AddComponent<AspectRatioFitter>();
        fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
        fit.aspectRatio = winSp != null ? winSp.rect.width / winSp.rect.height : 1.6f;
        var holder = UiKit.NewRect("Holder", dim.transform);   // oyna shu chegaraga sig'adi
        float m = (1f - windowHeight) * 0.5f;
        UiKit.Place(holder, new Vector2(0.03f, m), new Vector2(0.97f, 1f - m), Vector2.zero, Vector2.zero);
        prt.SetParent(holder, false);

        titleRt = UiKit.NewRect("TitleArea", prt);
        titleText = Label("Title", titleRt, 40, new Color(1f, 0.85f, 0.45f));
        titleText.fontStyle = FontStyle.Bold;

        hintRt = UiKit.NewRect("HintArea", prt);
        hintText = Label("Hint", hintRt, 28, new Color(0.25f, 0.17f, 0.1f));
        hintText.GetComponent<Shadow>().enabled = false;

        cardsRt = UiKit.NewRect("Cards", prt);
        cardGrid = cardsRt.gameObject.AddComponent<GridLayoutGroup>();   // qobiliyatlardagi kabi: bir qatorda ikkita
        cardGrid.spacing = new Vector2(cardGap, cardGap);
        cardGrid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
        cardGrid.constraintCount = 2;
        cardGrid.childAlignment = TextAnchor.MiddleCenter;

        laterRt = ClickArea("Later", prt, () => { open = false; });
        var lt = Label("Label", laterRt, 34, new Color(0.95f, 0.9f, 0.8f));
        lt.text = "Keyinroq";
        chooseRt = ClickArea("Choose", prt, Choose);
        chooseText = Label("Label", chooseRt, 34, new Color(1f, 0.85f, 0.4f));
        chooseText.fontStyle = FontStyle.Bold;
        chooseText.text = "Tanlash";
        chooseBg = chooseRt.GetComponent<Image>();

        ApplyAreas();
        winRoot.SetActive(false);
    }

    void ApplyAreas()
    {
        if (titleRt == null) return;
        Area(titleRt, titleArea);
        Area(hintRt, hintArea);
        Area(cardsRt, cardsArea);
        Area(laterRt, laterBtnArea);
        Area(chooseRt, chooseBtnArea);
    }

    void Rebuild(Pending p)
    {
        ApplyAreas();
        for (int i = cardsRt.childCount - 1; i >= 0; i--) Destroy(cardsRt.GetChild(i).gameObject);
        titleText.text = p.level + "-daraja medali";
        hintText.text = pending.Count > 1 ? "Bittasini tanlang.  Yana " + (pending.Count - 1) + " ta tanlov kutmoqda" : "Bittasini tanlang";
        chooseText.color = selected != null ? new Color(1f, 0.85f, 0.4f) : new Color(0.55f, 0.52f, 0.48f);

        Canvas.ForceUpdateCanvases();
        int rows = Mathf.Max(1, (p.offer.Count + 1) / 2);
        float w = Mathf.Floor((cardsRt.rect.width - cardGap) / 2f);
        float h = Mathf.Floor((cardsRt.rect.height - cardGap * (rows - 1)) / rows);
        cardGrid.cellSize = new Vector2(Mathf.Max(50f, w), Mathf.Max(50f, Mathf.Min(h, w * 0.3f)));
        foreach (var id in p.offer)
        {
            var m = Get(id);
            if (m != null) Card(m, h);
        }
    }

    void Card(MedalDef m, float h)
    {
        bool sel = selected == m.id;
        var cardSp = IconDatabase.Load("Icons/ui_medal_card_" + m.tier) ?? IconDatabase.Load("Icons/ui_medal_card");
        var bg = UiKit.NewImage(m.id, cardsRt, cardSp != null ? Color.white : new Color(0.45f, 0.12f, 0.1f, 1f), cardSp);
        if (!sel && selected != null) bg.color = new Color(bg.color.r * 0.6f, bg.color.g * 0.6f, bg.color.b * 0.6f, 1f);
        bg.gameObject.AddComponent<LayoutElement>().preferredHeight = h;
        string id = m.id;
        var btn = bg.gameObject.AddComponent<Button>();
        btn.targetGraphic = bg;
        btn.onClick.AddListener(() => { selected = id; });

        if (sel)
        {
            var ol = bg.gameObject.AddComponent<Outline>();
            ol.effectColor = new Color(1f, 0.85f, 0.3f, 1f);
            ol.effectDistance = new Vector2(6f, -6f);
        }

        var icon = UiKit.NewImage("Medal", bg.transform, Color.white, Icon(m) ?? UiKit.Circle);
        icon.preserveAspect = true;
        icon.raycastTarget = false;
        var mrt = icon.rectTransform;
        mrt.anchorMin = new Vector2(0.03f, 0.08f);
        mrt.anchorMax = new Vector2(0.03f, 0.92f);
        mrt.pivot = new Vector2(0f, 0.5f);
        mrt.sizeDelta = Vector2.zero;
        mrt.anchoredPosition = Vector2.zero;
        var f = icon.gameObject.AddComponent<AspectRatioFitter>();
        f.aspectMode = AspectRatioFitter.AspectMode.HeightControlsWidth;
        f.aspectRatio = 1f;

        var cream = new Color(0.95f, 0.9f, 0.8f, 1f);
        float dy = m.tier == "gold" ? -0.08f : 0f;
        var title = UiKit.NewText("Title", bg.transform, 32, TextAnchor.MiddleLeft);
        title.fontStyle = FontStyle.Bold;
        title.color = cream;
        title.verticalOverflow = VerticalWrapMode.Overflow;
        UiKit.Place(title.rectTransform, new Vector2(0.27f, 0.62f + dy), new Vector2(0.97f, 0.92f + dy), Vector2.zero, Vector2.zero);
        title.text = m.name + "  (" + TierName(m.tier) + ")";

        var desc = UiKit.NewText("Desc", bg.transform, 26, TextAnchor.UpperLeft);
        desc.color = cream;
        desc.verticalOverflow = VerticalWrapMode.Overflow;
        UiKit.Place(desc.rectTransform, new Vector2(0.27f, 0.08f + dy), new Vector2(0.97f, 0.58f + dy), Vector2.zero, Vector2.zero);
        var prev = Get(m.requires);
        desc.text = m.desc + (prev != null ? "\n<i>(" + prev.name + " o'rniga)</i>" : "");
    }
}
