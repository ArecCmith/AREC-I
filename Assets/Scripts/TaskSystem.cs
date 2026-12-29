using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// Birinchi soatdagi topshiriqlar (Data/tasks.csv). Navbat bilan beriladi, bajarilgach mukofot olinadi.
// Boshqa tizimlar bajarilgan ishni TaskSystem.Report("hodisa") orqali bildiradi.
// O'zi SaveSystem yonida yaratiladi, sahnaga qo'yish shart emas.
public class TaskSystem : MonoBehaviour
{
    public static TaskSystem Instance { get; private set; }

    class Task
    {
        public string id, ev, icon, title, text;
        public int count, xp;
        public readonly List<KeyValuePair<string, int>> reward = new List<KeyValuePair<string, int>>();
    }

    readonly List<Task> tasks = new List<Task>();
    int index;          // hozirgi topshiriq (tasks.Count = hammasi tugagan)
    int progress;

    SaveSystem save;
    SurvivalStats stats;
    TravelController travel;
    Inventory inventory;
    EncounterSystem encounters;
    GroundSystem ground;
    ProgressionSystem progression;
    readonly List<string> woods = new List<string>();
    float nextPoll;
    bool open, dirty = true, wasDone;

    Task Cur { get { return index < tasks.Count ? tasks[index] : null; } }
    bool Done { get { var t = Cur; return t != null && progress >= t.count; } }

    // ---------- hodisalar ----------

    public static void Report(string ev, int n = 1)
    {
        if (Instance != null) Instance.Add(ev, n);
    }

    void Add(string ev, int n)
    {
        var t = Cur;
        if (t == null || t.ev != ev || n <= 0) return;
        SetProgress(progress + n);
    }

    void SetProgress(int p)
    {
        var t = Cur;
        if (t == null) return;
        p = Mathf.Clamp(p, 0, t.count);
        if (p == progress) return;
        progress = p;
        dirty = true;
    }

    void OnSearched(int biome) { Add("search", 1); }
    void OnKill(EnemyDef d) { Add("kill", 1); }

    // ish emas, holat tekshiriladigan topshiriqlar: oldin qilib qo'yilgan bo'lsa ham hisobga o'tadi
    void Poll()
    {
        var t = Cur;
        if (t == null || progress >= t.count) return;
        if (t.ev == "wood" && inventory != null)
        {
            int n = 0;
            foreach (var id in woods) n += inventory.Count(id);
            SetProgress(n);
        }
        else if (t.ev == "house" && ground != null && travel != null && ground.HasHouse(travel.PlayerCell)) SetProgress(t.count);
    }

    // ---------- hayot sikli ----------

    void Awake()
    {
        Instance = this;
        LoadTable();
    }

    void Start()
    {
        save = GetComponent<SaveSystem>();
        if (save != null)
        {
            stats = save.stats;
            travel = save.travel;
            inventory = save.inventory;
            ground = save.groundSystem;
            progression = save.progression;
        }
        encounters = FindFirstObjectByType<EncounterSystem>();
        if (stats != null) stats.Searched += OnSearched;
        if (encounters != null) encounters.EnemyKilled += OnKill;
        foreach (var d in ItemDatabase.All)
            if (d.tags != null && System.Array.IndexOf(d.tags.Split(';'), "wood") >= 0) woods.Add(d.id);
        BuildCard();
        BuildWindow();
    }

    void OnDestroy()
    {
        if (stats != null) stats.Searched -= OnSearched;
        if (encounters != null) encounters.EnemyKilled -= OnKill;
        if (Instance == this) Instance = null;
    }

    void LoadTable()
    {
        var ta = Resources.Load<TextAsset>("Data/tasks");
        if (ta == null) { Debug.LogWarning("tasks.csv topilmadi: Assets/Resources/Data/tasks.csv"); return; }
        var lines = ta.text.Split('\n');
        for (int i = 1; i < lines.Length; i++)
        {
            var c = lines[i].Trim().Split(';');
            if (c.Length < 8 || c[0].Length == 0) continue;
            var t = new Task { id = c[0], ev = c[1], icon = c[3], title = c[4], text = c[5] };
            int.TryParse(c[2], out t.count);
            t.count = Mathf.Max(1, t.count);
            int.TryParse(c[6], out t.xp);
            foreach (var part in c[7].Split('|'))
            {
                var kv = part.Split(':');
                int n;
                if (kv.Length < 2 || !int.TryParse(kv[1], out n)) continue;
                if (ItemDatabase.Get(kv[0]) == null) { Debug.LogWarning("tasks.csv: noma'lum narsa " + kv[0]); continue; }
                t.reward.Add(new KeyValuePair<string, int>(kv[0], n));
            }
            tasks.Add(t);
        }
    }

    // ---------- saqlash ----------

    public string SaveString()
    {
        var t = Cur;
        return (t != null ? t.id : "end") + ":" + progress;
    }

    public void LoadSave(string s)
    {
        index = 0;
        progress = 0;
        dirty = true;
        if (string.IsNullOrEmpty(s)) return;      // eski saqlanma: boshidan
        var p = s.Split(':');
        if (p[0] == "end") { index = tasks.Count; return; }
        int i = tasks.FindIndex(x => x.id == p[0]);
        if (i < 0) return;
        index = i;
        if (p.Length > 1) int.TryParse(p[1], out progress);
        progress = Mathf.Clamp(progress, 0, tasks[i].count);
    }

    // ---------- mukofot ----------

    void Claim()
    {
        var t = Cur;
        if (t == null || !Done || inventory == null) return;
        foreach (var kv in t.reward) inventory.Add(kv.Key, kv.Value);
        if (progression != null) progression.AddXp(t.xp);
        index++;
        progress = 0;
        dirty = true;
        open = false;
        Toast.Show(Cur != null ? "Mukofot olindi. Yangi topshiriq: " + Cur.title : "Barcha topshiriqlar bajarildi. Endi yo'lingiz ochiq!", 3f);
    }

    // ---------- ko'rinish ----------

    const float CardW = 407f, CardH = 94f;
    static readonly Color Gold = new Color(1f, 0.85f, 0.45f, 1f);
    GameObject card, win;
    Image cardBg, cardIcon, winIcon, claimBg;
    RectTransform cardFill, rewardRow;
    Text cardTitle, cardState, winTitle, winText, winState, claimText;

    void BuildCard()
    {
        var canvas = UiKit.MakeCanvas("TaskUI", 11);
        cardBg = UiKit.NewImage("TaskCard", canvas.transform, Color.white, PlateUi.Picture("loading_note"));
        var rt = cardBg.rectTransform;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
        rt.sizeDelta = new Vector2(CardW, CardH);
        rt.anchoredPosition = new Vector2(24f, -238f);          // daraja plastinkasining tagida
        card = cardBg.gameObject;
        var b = card.AddComponent<Button>();
        b.targetGraphic = cardBg;
        b.onClick.AddListener(() => { open = true; dirty = true; });

        cardIcon = Icon(rt, new Vector2(0.035f, 0.16f), new Vector2(0.175f, 0.84f));
        cardTitle = Label(rt, 26, PlateUi.Ink, TextAnchor.MiddleLeft, new Vector2(0.2f, 0.47f), new Vector2(0.96f, 0.9f));
        cardState = Label(rt, 21, PlateUi.Accent, TextAnchor.MiddleRight, new Vector2(0.72f, 0.12f), new Vector2(0.96f, 0.44f));
        var rail = UiKit.NewImage("Rail", rt, new Color(0.2f, 0.13f, 0.08f, 0.55f), null);
        rail.raycastTarget = false;
        UiKit.Place(rail.rectTransform, new Vector2(0.2f, 0.22f), new Vector2(0.7f, 0.34f), Vector2.zero, Vector2.zero);
        var fill = UiKit.NewImage("Fill", rail.transform, Color.white, PlateUi.Picture("ui_slider_fill"));
        fill.raycastTarget = false;
        cardFill = fill.rectTransform;
        UiKit.Place(cardFill, Vector2.zero, new Vector2(0f, 1f), Vector2.zero, Vector2.zero);
        card.SetActive(false);
    }

    void BuildWindow()
    {
        var canvas = UiKit.MakeCanvas("TaskWindowUI", 30);
        var dim = UiKit.NewImage("Dim", canvas.transform, new Color(0f, 0f, 0f, 0.7f), null);
        UiKit.Place(dim.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        win = dim.gameObject;

        var holder = UiKit.NewRect("Holder", dim.transform);
        UiKit.Place(holder, new Vector2(0.03f, 0.02f), new Vector2(0.97f, 0.98f), Vector2.zero, Vector2.zero);
        var sp = IconDatabase.Load("Icons/ui/ui_medal_window");
        var bg = UiKit.NewImage("Window", holder, sp != null ? Color.white : UiKit.PanelColor, sp);
        var fit = bg.gameObject.AddComponent<AspectRatioFitter>();
        fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
        fit.aspectRatio = sp != null ? sp.rect.width / sp.rect.height : 1.6f;
        var w = bg.rectTransform;

        winTitle = Label(w, 40, Gold, TextAnchor.MiddleCenter, new Vector2(0.327f, 0.831f), new Vector2(0.688f, 0.915f));
        winIcon = Icon(w, new Vector2(0.155f, 0.47f), new Vector2(0.295f, 0.695f));
        winText = Label(w, 32, PlateUi.Ink, TextAnchor.MiddleLeft, new Vector2(0.325f, 0.515f), new Vector2(0.85f, 0.73f));
        winState = Label(w, 32, PlateUi.Accent, TextAnchor.MiddleLeft, new Vector2(0.325f, 0.45f), new Vector2(0.85f, 0.51f));
        var line = UiKit.NewImage("Line", w, new Color(0.3f, 0.2f, 0.1f, 0.4f), null);
        line.raycastTarget = false;
        UiKit.Place(line.rectTransform, new Vector2(0.15f, 0.435f), new Vector2(0.855f, 0.438f), Vector2.zero, Vector2.zero);
        var rl = Label(w, 32, PlateUi.Ink, TextAnchor.MiddleCenter, new Vector2(0.15f, 0.27f), new Vector2(0.3f, 0.42f));
        rl.text = "Mukofot";
        rewardRow = UiKit.NewRect("Reward", w);
        UiKit.Place(rewardRow, new Vector2(0.325f, 0.262f), new Vector2(0.85f, 0.425f), Vector2.zero, Vector2.zero);

        Click(w, new Vector2(0.245f, 0.119f), new Vector2(0.467f, 0.179f), () => open = false, out claimText).text = "Yopish";
        claimText.color = new Color(0.95f, 0.9f, 0.8f);
        Click(w, new Vector2(0.533f, 0.119f), new Vector2(0.758f, 0.179f), Claim, out claimText).text = "Olish";
        win.SetActive(false);
    }

    Text Click(RectTransform parent, Vector2 a, Vector2 b, UnityEngine.Events.UnityAction act, out Text label)
    {
        var img = UiKit.NewImage("Btn", parent, new Color(0f, 0f, 0f, 0f), null);
        UiKit.Place(img.rectTransform, a, b, new Vector2(0f, -10f), new Vector2(0f, 10f));   // barmoq uchun kengroq
        var btn = img.gameObject.AddComponent<Button>();
        btn.targetGraphic = img;
        btn.onClick.AddListener(act);
        label = Label(img.rectTransform, 34, Gold, TextAnchor.MiddleCenter, Vector2.zero, Vector2.one);
        return label;
    }

    static Image Icon(RectTransform parent, Vector2 a, Vector2 b)
    {
        var i = UiKit.NewImage("Icon", parent, Color.white, null);
        i.raycastTarget = false;
        i.preserveAspect = true;
        UiKit.Place(i.rectTransform, a, b, Vector2.zero, Vector2.zero);
        return i;
    }

    static Text Label(RectTransform parent, int size, Color col, TextAnchor al, Vector2 a, Vector2 b)
    {
        var t = UiKit.NewText("Text", parent, size, al);
        t.color = col;
        t.resizeTextForBestFit = true;
        t.resizeTextMinSize = 12;
        t.resizeTextMaxSize = size;
        UiKit.Place(t.rectTransform, a, b, Vector2.zero, Vector2.zero);
        return t;
    }

    void Update()
    {
        if (card == null) return;
        if (Time.unscaledTime >= nextPoll) { nextPoll = Time.unscaledTime + 0.5f; Poll(); }

        var t = Cur;
        bool hide = t == null || travel == null || travel.locked || (stats != null && stats.IsDead);
        if (hide) open = false;
        if (card.activeSelf == hide) card.SetActive(!hide);
        if (win.activeSelf != open) win.SetActive(open);
        if (hide) { wasDone = false; return; }

        bool done = Done;
        if (done && !wasDone) Toast.Show("Topshiriq bajarildi: " + t.title);
        wasDone = done;
        // bajarilgan topshiriq kartasi asta miltillaydi
        cardBg.color = done ? Color.Lerp(Color.white, new Color(1f, 0.78f, 0.35f), 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 4f)) : Color.white;
        if (dirty) { dirty = false; Refresh(t, done); }
    }

    void Refresh(Task t, bool done)
    {
        var icon = IconDatabase.Load("Icons/" + t.icon);
        cardIcon.sprite = winIcon.sprite = icon;
        cardIcon.enabled = winIcon.enabled = icon != null;
        cardTitle.text = t.title;
        cardState.text = done ? "Oling!" : progress + "/" + t.count;
        cardFill.anchorMax = new Vector2(Mathf.Clamp01(progress / (float)t.count), 1f);

        winTitle.text = t.title;
        winText.text = t.text;
        winState.text = done ? "Bajarildi! Mukofotni oling" : "Bajarildi: " + progress + "/" + t.count + "      Topshiriq " + (index + 1) + "/" + tasks.Count;
        claimText.color = done ? Gold : new Color(0.5f, 0.47f, 0.43f);

        for (int i = rewardRow.childCount - 1; i >= 0; i--) Destroy(rewardRow.GetChild(i).gameObject);
        int n = 0;
        if (t.xp > 0) Reward(n++, IconDatabase.Load("Icons/ui_icon_star"), "+" + t.xp + " tajriba", new Color(0.95f, 0.62f, 0.15f, 1f));
        foreach (var kv in t.reward)
            Reward(n++, IconDatabase.Item(kv.Key), ItemDatabase.Get(kv.Key).name + (kv.Value > 1 ? " x" + kv.Value : ""), Color.white);
    }

    void Reward(int i, Sprite sp, string name, Color tint)
    {
        var cell = UiKit.NewRect("Cell", rewardRow);
        UiKit.Place(cell, new Vector2(i * 0.25f, 0f), new Vector2(i * 0.25f + 0.24f, 1f), Vector2.zero, Vector2.zero);
        var ic = Icon(cell, new Vector2(0.1f, 0.36f), new Vector2(0.9f, 1f));
        ic.sprite = sp;
        ic.enabled = sp != null;
        ic.color = tint;
        Label(cell, 24, PlateUi.Ink, TextAnchor.MiddleCenter, Vector2.zero, new Vector2(1f, 0.34f)).text = name;
    }
}
