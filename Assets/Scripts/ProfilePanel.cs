using System.Collections.Generic;
using System.Text;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

public class ProfilePanel : MonoBehaviour
{
    public TravelController travel;
    public SurvivalStats stats;
    public Inventory inventory;
    
    public CitySystem city;
    public PetSystem pet;
    public EncounterSystem encounters;   // bosslar o'ldirilganini bilish uchun

    [Header("Oyna ko'rinishi")]
    public float topOffset = 110f;
    public float bottomOffset = 140f;
    public int columns = 6;
    public Color paperTint = new Color(0.88f, 0.78f, 0.6f, 1f);
    public Color gridLine = new Color(0.35f, 0.25f, 0.15f, 0.45f);

    // kolleksiya: hayvon va hasharot bosslari, keyin odam sardorlari
    public static readonly string[] Bosses =
    {
        "brown_bear_boss", "grizzly_boss", "polar_bear_boss",
        "black_wolf_boss", "white_wolf_boss", "red_fox_boss", "white_fox_boss", "rat_boss",
        "black_ant_queen", "red_ant_queen", "termite_queen",
        "honeybee_queen", "yellowjacket_queen", "hornet_queen", "black_bee_male",
        "black_widow_boss", "tarantula_boss", "camel_spider_boss",
                                       "yellow_scorpion_boss", "black_scorpion_boss", "blue_scorpion_boss", "dog_boss", "cockroach_boss", "crocodile_boss"
    };

    static readonly string[] TabNames = { "Kolleksiya", "Raqamlar", "Qobiliyatlar", "Medallar" };
    static readonly string[] BiomeNames = { "cho'l", "dasht", "o'rmon", "tundra", "muzlik" };
    static readonly Color Ink = new Color(0.22f, 0.16f, 0.10f, 1f);
    static readonly Color Cream = new Color(0.95f, 0.9f, 0.8f, 1f);
    const float Pad = 36f;

    bool open, petMode;
    int tab;
    string petNote = "";
    string lastSig;
    string selected;
    string pendingMsg = "";
    readonly Dictionary<string, int> kills = new Dictionary<string, int>();

    GameObject root;
    RectTransform panelRt, viewport, gridContent, listContent;
    GridLayoutGroup grid;
    ScrollRect scroll;
    Text titleText, countText, infoName, infoText;
    Image portrait, infoIcon;
    GameObject infoBox;
    GameObject rightPanel;
    GameObject medalAlertBtn;   // "X" yonidagi "!" tugmasi
    Text medalTabBadge;         // "Medallar" bo'limi ustidagi "!"
    readonly List<Image> tabBgs = new List<Image>();
    readonly List<Image> papers = new List<Image>();
    Sprite parchSp, plaqueSp, btnGreenSp, btnLightSp, btnFrameSp, cardSp;

    public bool IsProfileOpen { get { return open && !petMode; } }
    public bool IsPetOpen { get { return open && petMode; } }

    public void OpenProfile()
    {
        open = true; petMode = false; lastSig = null;
        if (LevelMedalSystem.Instance != null) LevelMedalSystem.Instance.MarkSeen();
    }
    public void OpenPet() { open = true; petMode = true; petNote = ""; lastSig = null; }
    public void Close() { open = false; }

    void Start()
    {
        if (travel == null)
        {
            Debug.LogError("ProfilePanel: Travel ulanmagan");
            enabled = false;
            return;
        }
        if (encounters != null) encounters.EnemyKilled += OnKill;
        BuildUi();
        root.SetActive(false);
    }

    void OnDestroy()
    {
        if (encounters != null) encounters.EnemyKilled -= OnKill;
    }

    // ---------- kolleksiya mantig'i ----------

    // ---------- qobiliyatlar (abilities.csv) ----------
    class AbilityDef { public string id, name, tier, boss, effect, desc; public float value; }
    static List<AbilityDef> abilities;

    static void LoadAbilities()
    {
        if (abilities != null) return;
        abilities = new List<AbilityDef>();
        var ta = Resources.Load<TextAsset>("Data/abilities");
        if (ta == null) { Debug.LogWarning("abilities.csv topilmadi"); return; }
        var lines = ta.text.Split('\n');
        for (int i = 1; i < lines.Length; i++)
        {
            var c = lines[i].Trim().Split(',');
            if (c.Length < 7 || c[0].Trim().Length == 0) continue;
            var a = new AbilityDef
            {
                id = c[0].Trim(),
                name = c[1].Trim(),
                tier = c[2].Trim(),
                boss = c[3].Trim(),
                effect = c[4].Trim(),
                desc = string.Join(",", c, 6, c.Length - 6).Trim()
            };
            float.TryParse(c[5].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out a.value);
            abilities.Add(a);
        }
    }

#if UNITY_EDITOR
    [Header("Test")]
    public bool debugAllAbilities = false;   // belgilansa: barcha boss qobiliyatlari yoqiladi
    bool AbilityOn(AbilityDef a) { return debugAllAbilities || Kills(a.boss) > 0; }
#else
    bool AbilityOn(AbilityDef a) { return Kills(a.boss) > 0; }
#endif

    void ApplyAbilities()
    {
        LoadAbilities();
        AbilityBonus.Clear();
        foreach (var a in abilities) if (AbilityOn(a)) AbilityBonus.Add(a.effect, a.value);
        LevelMedalSystem.AddBonuses();

        if (inventory != null) inventory.bonusCarry = AbilityBonus.Get("carry");
        Inventory.SlotCount = Mathf.Clamp(3 + Mathf.RoundToInt(AbilityBonus.Get("weapon_slot")), 1, Inventory.MaxSlots);
        if (stats != null)
        {
            stats.bonusFood = AbilityBonus.Get("max_food");
            stats.bonusWater = AbilityBonus.Get("max_water");
        }
    }

    static string TierName(string t)
    {
        switch (t) { case "bronze": return "bronza"; case "silver": return "kumush"; case "gold": return "oltin"; default: return t; }
    }

    void BuildAbilities()
    {
        LoadAbilities();
        var cream = new Color(0.95f, 0.9f, 0.8f, 1f);
        int on = 0;
        foreach (var a in abilities)
        {
            bool unlocked = AbilityOn(a);
            // daraja bo'yicha kartochka: ui_medal_card_silver / _gold, bo'lmasa bronza
            var cardSp = IconDatabase.Load("Icons/ui_medal_card_" + a.tier) ?? IconDatabase.Load("Icons/ui_medal_card");
            if (unlocked) on++;
            var bg = UiKit.NewImage(a.id, gridContent, cardSp != null ? Color.white : new Color(0.45f, 0.12f, 0.1f, 1f), cardSp);
            if (!unlocked) bg.color = new Color(bg.color.r * 0.55f, bg.color.g * 0.55f, bg.color.b * 0.55f, 1f);
            bg.gameObject.AddComponent<LayoutElement>().preferredHeight = 200f;
            var medalSp = IconDatabase.Load("Icons/medal_" + a.id) ?? IconDatabase.Load("Icons/medal_" + a.tier);
            var m = UiKit.NewImage("Medal", bg.transform, unlocked ? Color.white : new Color(0.3f, 0.3f, 0.3f, 0.9f), medalSp != null ? medalSp : UiKit.Circle);
            m.preserveAspect = true;
            m.raycastTarget = false;
            var mrt = m.rectTransform;
            mrt.anchorMin = new Vector2(0.03f, 0.08f);
            mrt.anchorMax = new Vector2(0.03f, 0.92f);
            mrt.pivot = new Vector2(0f, 0.5f);
            mrt.sizeDelta = Vector2.zero;
            mrt.anchoredPosition = Vector2.zero;
            var mf = m.gameObject.AddComponent<AspectRatioFitter>();
            mf.aspectMode = AspectRatioFitter.AspectMode.HeightControlsWidth;
            mf.aspectRatio = 1f;

            float dy = a.tier == "gold" ? -0.08f : 0f;   // oltin kartochkada mato pastroqda
            var title = UiKit.NewText("Title", bg.transform, 32, TextAnchor.MiddleLeft);
            title.fontStyle = FontStyle.Bold;
            title.color = unlocked ? cream : new Color(0.7f, 0.65f, 0.58f);
            UiKit.Place(title.rectTransform, new Vector2(0.27f, 0.62f + dy), new Vector2(0.97f, 0.92f + dy), Vector2.zero, Vector2.zero);
            title.text = a.name + "  (" + TierName(a.tier) + ")";
            var line = UiKit.NewImage("Line", bg.transform, new Color(0.9f, 0.75f, 0.5f, 0.5f), null);
            line.raycastTarget = false;
            UiKit.Place(line.rectTransform, new Vector2(0.27f, 0.6f + dy), new Vector2(0.8f, 0.6f + dy), new Vector2(0f, -1f), new Vector2(0f, 1f));

            var desc = UiKit.NewText("Desc", bg.transform, 26, TextAnchor.UpperLeft);
            desc.color = unlocked ? cream : new Color(0.7f, 0.65f, 0.58f);
            UiKit.Place(desc.rectTransform, new Vector2(0.27f, 0.08f + dy), new Vector2(0.97f, 0.56f + dy), Vector2.zero, Vector2.zero);
            var boss = EncounterDatabase.GetEnemy(a.boss);
            desc.text = string.Format(a.desc, a.value) +
                        (unlocked ? "" : "\nOchiladi: " + (boss != null ? boss.name : a.boss) + " yengilganda");
        }
        countText.text = "Qobiliyatlar: " + on + " / " + abilities.Count;
    }

    void BuildLevelMedals()
    {
        var lm = LevelMedalSystem.Instance;
        var cream = new Color(0.95f, 0.9f, 0.8f, 1f);
        if (lm != null)
            foreach (var m in lm.ActiveMedals())
            {
                var cardSp = IconDatabase.Load("Icons/ui_medal_card_" + m.tier) ?? IconDatabase.Load("Icons/ui_medal_card");
                var bg = UiKit.NewImage(m.id, gridContent, cardSp != null ? Color.white : new Color(0.45f, 0.12f, 0.1f, 1f), cardSp);
                bg.gameObject.AddComponent<LayoutElement>().preferredHeight = 200f;
                var md = UiKit.NewImage("Medal", bg.transform, Color.white, LevelMedalSystem.Icon(m) ?? UiKit.Circle);
                md.preserveAspect = true;
                md.raycastTarget = false;
                var mrt = md.rectTransform;
                mrt.anchorMin = new Vector2(0.03f, 0.08f);
                mrt.anchorMax = new Vector2(0.03f, 0.92f);
                mrt.pivot = new Vector2(0f, 0.5f);
                mrt.sizeDelta = Vector2.zero;
                mrt.anchoredPosition = Vector2.zero;
                var mf = md.gameObject.AddComponent<AspectRatioFitter>();
                mf.aspectMode = AspectRatioFitter.AspectMode.HeightControlsWidth;
                mf.aspectRatio = 1f;

                float dy = m.tier == "gold" ? -0.08f : 0f;
                var title = UiKit.NewText("Title", bg.transform, 32, TextAnchor.MiddleLeft);
                title.fontStyle = FontStyle.Bold;
                title.color = cream;
                UiKit.Place(title.rectTransform, new Vector2(0.27f, 0.62f + dy), new Vector2(0.97f, 0.92f + dy), Vector2.zero, Vector2.zero);
                title.text = m.name + "  (" + TierName(m.tier) + ")";
                var desc = UiKit.NewText("Desc", bg.transform, 26, TextAnchor.UpperLeft);
                desc.color = cream;
                UiKit.Place(desc.rectTransform, new Vector2(0.27f, 0.08f + dy), new Vector2(0.97f, 0.56f + dy), Vector2.zero, Vector2.zero);
                desc.text = m.desc;
            }
        countText.text = "Daraja medallari: " + (lm != null ? lm.OwnedCount : 0) + " / " + LevelMedalSystem.All.Count +
                         (lm != null && lm.PendingCount > 0 ? "   (tanlov: " + lm.PendingCount + ")" : "");
    }
    public int Kills(string id)
    {
        int n;
        return kills.TryGetValue(id, out n) ? n : 0;
    }

    public int TrophyCount()
    {
        int n = 0;
        foreach (var id in Bosses) if (Kills(id) > 0) n++;
        return n;
    }

    void OnKill(EnemyDef e)
    {
        if (e == null || System.Array.IndexOf(Bosses, e.id) < 0) return;
        int n = Kills(e.id) + 1;
        kills[e.id] = n;
        if (n == 1)
        {
            pendingMsg = "Kolleksiyaga yangi kubok qo'shildi: " + e.name;
            LoadAbilities();
            foreach (var a in abilities)
                if (a.boss == e.id) pendingMsg += "\nYangi qobiliyat: " + a.name;
        }
        lastSig = null;
    }

    public string SaveString()
    {
        var parts = new List<string>();
        foreach (var kv in kills) parts.Add(kv.Key + ":" + kv.Value);
        return string.Join(";", parts);
    }

    public void LoadSave(string s)
    {
        kills.Clear();
        if (!string.IsNullOrEmpty(s))
            foreach (var part in s.Split(';'))
            {
                var kv = part.Split(':');
                int n;
                if (kv.Length >= 2 && int.TryParse(kv[1], out n) && n > 0) kills[kv[0].Trim()] = n;
            }
        lastSig = null;
    }

    Sprite TrophySprite(EnemyDef e)
    {
        var t = IconDatabase.Load("Icons/trophy_" + e.id);
        if (t != null) return t;
        return IconDatabase.Load("Icons/enemy_" + (string.IsNullOrEmpty(e.icon) ? e.id : e.icon));
    }

    static bool HasMember(EncounterDef e, string id)
    {
        foreach (var m in e.members) if (m.enemy != null && m.enemy.id == id) return true;
        return false;
    }

    string WhereText(string id)
    {
   

        var biomes = new List<string>();
        bool any = false;
        foreach (var e in EncounterDatabase.All)
        {
            if (!HasMember(e, id)) continue;
            any = true;
            if (e.weight[1] > 0f && !biomes.Contains("Dasht")) biomes.Add("Dasht");
            if (e.weight[2] > 0f && !biomes.Contains("O'rmon")) biomes.Add("O'rmon");
            if (e.swamp > 0f && !biomes.Contains("Botqoqlik")) biomes.Add("Botqoqlik");
            if (e.weight[4] > 0f && !biomes.Contains("Qorli dasht")) biomes.Add("Qorli dasht");
        }
        if (biomes.Count > 0) return "Uchraydi: " + string.Join(", ", biomes) + " hududlarida (kam uchraydi)";
        return any ? "Faqat maxsus joylarda: qarorgoh, qal'a yoki qamoqxonada" : "Hozircha o'yinda uchramaydi";
    }

    static string ButcherText(ItemDef d)
    {
        if (d == null || string.IsNullOrEmpty(d.butcher)) return "";
        var parts = new List<string>();
        foreach (var raw in d.butcher.Split(';'))
        {
            string p = raw.Trim();
            int at = p.IndexOf('@');
            string chance = at >= 0 ? " (" + p.Substring(at + 1) + "%)" : "";
            if (at >= 0) p = p.Substring(0, at);
            var kv = p.Split(':');
            var it = ItemDatabase.Get(kv[0].Trim());
            if (it != null) parts.Add(it.name + (kv.Length > 1 ? " x" + kv[1].Trim() : "") + chance);
        }
        return string.Join(", ", parts);
    }

    string RewardText(EnemyDef e)
    {
        var sb = new StringBuilder();
        sb.Append("Tajriba: +" + Mathf.RoundToInt(e.hp * 0.5f));
        var loot = new List<string>();
        foreach (var kv in e.loot)
        {
            var it = ItemDatabase.Get(kv.Key);
            if (it != null) loot.Add(it.name + " " + Mathf.RoundToInt(Mathf.Clamp01(kv.Value) * 100f) + "%");
        }
        if (loot.Count > 0) sb.Append("\nO'lja: " + string.Join(", ", loot));
        string b = ButcherText(ItemDatabase.Get(e.corpse));
        if (b.Length > 0) sb.Append("\nJasadidan: " + b);
        sb.Append("\nKolleksiyada kubok");
        return sb.ToString();
    }
    // ---------- yordamchilar ----------

    Image Paper(string n, Transform parent)
    {
        var img = UiKit.NewImage(n, parent, parchSp != null ? paperTint : new Color(0.45f, 0.37f, 0.25f), parchSp);
        if (parchSp != null && parchSp.border != Vector4.zero) img.type = Image.Type.Sliced;
        if (parchSp != null) papers.Add(img);
        return img;
    }

    Text InkText(string n, Transform parent, int size, TextAnchor a)
    {
        var t = UiKit.NewText(n, parent, size, a);
        t.color = parchSp != null ? Ink : UiKit.TextColor;
        return t;
    }

    Image Btn(Transform parent, string label, UnityEngine.Events.UnityAction act, int size, Sprite sp)
    {
        Image b;
        var t = UiKit.MakeButton(parent, label, act, size, out b);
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

    RectTransform NewContent(string n, bool asGrid)
    {
        var c = UiKit.NewRect(n, viewport);
        c.anchorMin = new Vector2(0f, 1f);
        c.anchorMax = new Vector2(1f, 1f);
        c.pivot = new Vector2(0.5f, 1f);
        c.offsetMin = Vector2.zero;
        c.offsetMax = Vector2.zero;
        if (asGrid)
        {
            grid = c.gameObject.AddComponent<GridLayoutGroup>();
            grid.cellSize = new Vector2(200f, 250f);
            grid.spacing = new Vector2(0f, 10f);
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = columns;
        }
        else
        {
            var vl = c.gameObject.AddComponent<VerticalLayoutGroup>();
            vl.spacing = 0f;
            vl.childControlHeight = true;
            vl.childControlWidth = true;
            vl.childForceExpandHeight = false;
            vl.childForceExpandWidth = true;
        }
        c.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        return c;
    }

    void BuildUi()
    {
        var bgSp = IconDatabase.Load("Icons/ui_panel_bg");
        parchSp = IconDatabase.Load("Icons/ui_paper_panel") ?? IconDatabase.Load("Icons/ui_parchment");
        plaqueSp = IconDatabase.Load("Icons/ui_plaque");
        cardSp = IconDatabase.Load("Icons/ui_card");
        btnGreenSp = IconDatabase.Load("Icons/ui_btn_green");
        btnLightSp = IconDatabase.Load("Icons/ui_btn_light");
        btnFrameSp = IconDatabase.Load("Icons/ui_btn_frame");
        var closeSp = IconDatabase.Load("Icons/ui_icon_close");

        var canvas = UiKit.MakeCanvas("ProfileUI", 21);
        var panel = UiKit.NewImage("ProfilePanel", canvas.transform, bgSp != null ? Color.white : new Color(0.1f, 0.08f, 0.06f, 1f), bgSp);
        root = panel.gameObject;
        panelRt = panel.rectTransform;
        ApplyPanel();

        // chap qog'oz: bo'limlar va kuboklar devori
        var left = Paper("Left", panel.transform);
        UiKit.Place(left.rectTransform, Vector2.zero, Vector2.one, new Vector2(24f, 24f), new Vector2(-24f, -24f));
        for (int i = 0; i < TabNames.Length; i++)
        {
            int idx = i;
            var tb = Btn(left.transform, TabNames[i], () => { tab = idx; selected = null; lastSig = null; }, 26, btnLightSp);
            UiKit.Place(tb.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(Pad + i * 230f, -110f), new Vector2(Pad + i * 230f + 215f, -30f));
            tabBgs.Add(tb);
        }
        countText = InkText("Count", left.transform, 28, TextAnchor.MiddleRight);
        countText.fontStyle = FontStyle.Bold;
        UiKit.Place(countText.rectTransform, new Vector2(0.5f, 1f), Vector2.one, new Vector2(0f, -110f), new Vector2(-250f, -30f));
        var sep = UiKit.NewImage("Sep", left.transform, gridLine, null);
        sep.raycastTarget = false;
        UiKit.Place(sep.rectTransform, new Vector2(0f, 1f), Vector2.one, new Vector2(Pad, -124f), new Vector2(-Pad, -122f));

        scroll = left.gameObject.AddComponent<ScrollRect>();
        viewport = UiKit.NewRect("Viewport", left.transform);
        UiKit.Place(viewport, Vector2.zero, Vector2.one, new Vector2(Pad, Pad), new Vector2(-Pad, -132f));
        viewport.gameObject.AddComponent<RectMask2D>();
        gridContent = NewContent("Trophies", true);
        listContent = NewContent("List", false);
        scroll.viewport = viewport;
        scroll.content = gridContent;
        scroll.horizontal = false;
        scroll.vertical = true;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 30f;

        // o'ng qog'oz: qahramon yoki boss ma'lumoti
        var right = Paper("Right", panel.transform);
        UiKit.Place(right.rectTransform, new Vector2(0.3f, 0.08f), new Vector2(0.7f, 0.92f), Vector2.zero, Vector2.zero);
        rightPanel = right.gameObject;
        var rb = right.gameObject.AddComponent<Button>();
        rb.targetGraphic = right;
        rb.onClick.AddListener(() => { selected = null; lastSig = null; });
        titleText = InkText("Title", right.transform, 36, TextAnchor.MiddleLeft);
        titleText.fontStyle = FontStyle.Bold;
        UiKit.Place(titleText.rectTransform, new Vector2(0f, 1f), Vector2.one, new Vector2(Pad, -110f), new Vector2(-140f, -30f));

        var close = UiKit.NewImage("Close", left.transform, btnFrameSp != null ? Color.white : UiKit.ButtonColor, btnFrameSp);
        if (btnFrameSp != null && btnFrameSp.border != Vector4.zero) close.type = Image.Type.Sliced;
        UiKit.PlaceFixed(close.rectTransform, Vector2.one, new Vector2(-78f, -70f), new Vector2(92f, 92f));
        var closeB = close.gameObject.AddComponent<Button>();
        closeB.targetGraphic = close;
        closeB.onClick.AddListener(() => open = false);
        if (closeSp != null)
        {
            var x = UiKit.NewImage("Icon", close.transform, Color.white, closeSp);
            x.raycastTarget = false;
            x.preserveAspect = true;
            UiKit.Place(x.rectTransform, new Vector2(0.2f, 0.2f), new Vector2(0.8f, 0.8f), Vector2.zero, Vector2.zero);
        }
        else
        {
            var x = UiKit.NewText("X", close.transform, 52, TextAnchor.MiddleCenter);
            x.fontStyle = FontStyle.Bold;
            x.color = Cream;
            UiKit.Place(x.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        }

        // daraja medali: "X" yonidagi "!" tugmasi va "Medallar" bo'limi ustidagi belgi
        var mAlert = UiKit.NewImage("MedalAlert", left.transform, btnFrameSp != null ? Color.white : UiKit.ButtonColor, btnFrameSp);
        if (btnFrameSp != null && btnFrameSp.border != Vector4.zero) mAlert.type = Image.Type.Sliced;
        UiKit.PlaceFixed(mAlert.rectTransform, Vector2.one, new Vector2(-185f, -70f), new Vector2(92f, 92f));
        var mAlertB = mAlert.gameObject.AddComponent<Button>();
        mAlertB.targetGraphic = mAlert;
        mAlertB.onClick.AddListener(() => { if (LevelMedalSystem.Instance != null) LevelMedalSystem.Instance.OpenChoice(); });
        var mEx = UiKit.NewText("Mark", mAlert.transform, 60, TextAnchor.MiddleCenter);
        mEx.verticalOverflow = VerticalWrapMode.Overflow;
        mEx.horizontalOverflow = HorizontalWrapMode.Overflow;
        mEx.fontStyle = FontStyle.Bold;
        mEx.color = new Color(1f, 0.55f, 0.1f);
        mEx.gameObject.AddComponent<Shadow>().effectColor = new Color(0f, 0f, 0f, 0.8f);
        UiKit.Place(mEx.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        mEx.text = "!";
        medalAlertBtn = mAlert.gameObject;
        medalAlertBtn.SetActive(false);

        if (tabBgs.Count > 3)
        {
            medalTabBadge = UiKit.NewText("Badge", tabBgs[3].transform, 52, TextAnchor.MiddleCenter);
            medalTabBadge.horizontalOverflow = HorizontalWrapMode.Overflow;
            medalTabBadge.verticalOverflow = VerticalWrapMode.Overflow;   // sig'masa ham chizilsin
            medalTabBadge.fontStyle = FontStyle.Bold;
            medalTabBadge.color = new Color(1f, 0.55f, 0.1f);
            medalTabBadge.gameObject.AddComponent<Shadow>().effectColor = new Color(0f, 0f, 0f, 0.8f);
            UiKit.PlaceFixed(medalTabBadge.rectTransform, Vector2.one, new Vector2(-14f, -10f), new Vector2(56f, 56f));
            medalTabBadge.text = "!";
            medalTabBadge.gameObject.SetActive(false);
        }

        portrait = UiKit.NewImage("Portrait", right.transform, Color.white, null);
        portrait.preserveAspect = true;
        portrait.raycastTarget = false;
        UiKit.Place(portrait.rectTransform, Vector2.zero, Vector2.one, new Vector2(Pad, Pad), new Vector2(-Pad, -130f));

        var box = UiKit.NewRect("Info", right.transform);
        infoBox = box.gameObject;
        UiKit.Place(box, Vector2.zero, Vector2.one, new Vector2(Pad, Pad), new Vector2(-Pad, -130f));
        infoIcon = UiKit.NewImage("Icon", box, Color.white, null);
        infoIcon.preserveAspect = true;
        infoIcon.raycastTarget = false;
        UiKit.Place(infoIcon.rectTransform, new Vector2(0.2f, 0.62f), new Vector2(0.8f, 1f), Vector2.zero, Vector2.zero);
        infoName = InkText("Name", box, 34, TextAnchor.MiddleCenter);
        infoName.fontStyle = FontStyle.Bold;
        UiKit.Place(infoName.rectTransform, new Vector2(0f, 0.54f), new Vector2(1f, 0.62f), Vector2.zero, Vector2.zero);
        infoText = InkText("Text", box, 26, TextAnchor.UpperLeft);
        infoText.lineSpacing = 1.1f;
        UiKit.Place(infoText.rectTransform, Vector2.zero, new Vector2(1f, 0.53f), Vector2.zero, Vector2.zero);
        infoBox.SetActive(false);
    }

    void ApplyPanel()
    {
        if (panelRt == null) return;
        UiKit.Place(panelRt, Vector2.zero, Vector2.one, new Vector2(0f, bottomOffset), new Vector2(0f, -topOffset));
    }

    void FitGrid()
    {
        if (grid == null || viewport == null) return;
        float vw = viewport.rect.width;
        if (!petMode && tab >= 2)   // qobiliyatlar va medallar: bir qatorda ikkita kartochka
        {
            var cs = new Vector2(Mathf.Floor((vw - 12f) / 2f), 200f);
            if (grid.cellSize != cs || grid.constraintCount != 2)
            {
                grid.cellSize = cs;
                grid.constraintCount = 2;
                grid.spacing = new Vector2(12f, 12f);
            }
            return;
        }
        if (columns <= 0) return;
        float w = Mathf.Floor(vw / columns);
        if (w > 20f && (Mathf.Abs(grid.cellSize.x - w) > 0.5f || grid.constraintCount != columns))
        {
            grid.cellSize = new Vector2(w, Mathf.Round(w * 1.25f));
            grid.constraintCount = columns;
            grid.spacing = new Vector2(0f, 10f);
        }
    }

    // ro'yxat qatori (raqamlar va hayvoncha uchun): shaffof, ostida ingichka chiziq
    Text Row(string text, bool header, float height)
    {
        var bg = UiKit.NewImage("Row", listContent, header ? new Color(0f, 0f, 0f, 0.08f) : Color.clear, null);
        bg.gameObject.AddComponent<LayoutElement>().preferredHeight = height;
        var line = UiKit.NewImage("Line", bg.transform, gridLine, null);
        line.raycastTarget = false;
        UiKit.Place(line.rectTransform, Vector2.zero, new Vector2(1f, 0f), new Vector2(8f, 0f), new Vector2(-8f, 2f));
        var t = InkText("Text", bg.transform, 28, TextAnchor.MiddleLeft);
        if (header) t.fontStyle = FontStyle.Bold;
        UiKit.Place(t.rectTransform, Vector2.zero, Vector2.one, new Vector2(16f, 6f), new Vector2(-240f, -6f));
        t.text = text;
        return t;
    }

    void RowButton(Text row, string label, UnityEngine.Events.UnityAction action)
    {
        var b = Btn(row.transform.parent, label, action, 28, btnLightSp);
        UiKit.Place(b.rectTransform, new Vector2(1f, 0f), Vector2.one, new Vector2(-220f, 10f), new Vector2(-12f, -10f));
    }

    void MakePlaque(string id)
    {
        var e = EncounterDatabase.GetEnemy(id);
        if (e == null) return;
        int n = Kills(id);
        bool sel = id == selected;

        var cell = UiKit.NewImage(id, gridContent, sel ? new Color(1f, 0.85f, 0.4f, 0.3f) : Color.clear, null);
        var b = cell.gameObject.AddComponent<Button>();
        b.targetGraphic = cell;
        b.onClick.AddListener(() => { selected = selected == id ? null : id; lastSig = null; });

        var plaque = UiKit.NewImage("Plaque", cell.transform, plaqueSp != null ? Color.white : new Color(0.3f, 0.2f, 0.12f), plaqueSp);
        plaque.preserveAspect = true;
        plaque.raycastTarget = false;
        UiKit.Place(plaque.rectTransform, new Vector2(0.06f, 0.2f), new Vector2(0.94f, 0.98f), Vector2.zero, Vector2.zero);

        if (n > 0)
        {
            var sp = TrophySprite(e);
            if (sp != null)
            {
                var tr = UiKit.NewImage("Trophy", plaque.transform, Color.white, sp);
                tr.preserveAspect = true;
                tr.raycastTarget = false;
                UiKit.Place(tr.rectTransform, new Vector2(0.12f, 0.14f), new Vector2(0.88f, 0.86f), Vector2.zero, Vector2.zero);
            }
        }

        var name = InkText("Name", cell.transform, 22, TextAnchor.MiddleCenter);
        UiKit.Place(name.rectTransform, Vector2.zero, new Vector2(1f, 0.2f), new Vector2(4f, 0f), new Vector2(-4f, 0f));
        name.fontStyle = n > 0 ? FontStyle.Bold : FontStyle.Normal;
        name.text = e.name + (n > 1 ? "  x" + n : "");
        if (n == 0) name.color = new Color(Ink.r, Ink.g, Ink.b, 0.55f);
    }
    // ---------- bo'limlar ----------

    void Rebuild()
    {
        for (int i = gridContent.childCount - 1; i >= 0; i--) Destroy(gridContent.GetChild(i).gameObject);
        for (int i = listContent.childCount - 1; i >= 0; i--) Destroy(listContent.GetChild(i).gameObject);
        for (int i = 0; i < tabBgs.Count; i++)
        {
            tabBgs[i].gameObject.SetActive(!petMode);
            tabBgs[i].sprite = btnLightSp;   // tanlangan bo'lim yashil emas, sariq tus bilan ajraladi
            if (btnLightSp != null) tabBgs[i].color = i == tab ? new Color(1f, 0.85f, 0.55f, 1f) : Color.white;
            if (btnLightSp == null) tabBgs[i].color = i == tab ? UiKit.ActiveColor : UiKit.ButtonColor;
        }

        bool collection = !petMode && tab == 0;
        bool useGrid = !petMode && (tab == 0 || tab >= 2);
        gridContent.gameObject.SetActive(useGrid);
        listContent.gameObject.SetActive(!useGrid);
        scroll.content = useGrid ? gridContent : listContent;
        if (!collection) selected = null;

        titleText.text = petMode ? "Hayvoncha" : "Profil";
        countText.text = collection ? "Kuboklar: " + TrophyCount() + " / " + Bosses.Length : "";

        if (petMode) BuildPet();
        else if (tab == 0) foreach (var id in Bosses) MakePlaque(id);
        else if (tab == 1) BuildPlates();
        else if (tab == 2) BuildAbilities();
        else BuildLevelMedals();

        UpdateRight();
    }

    void UpdateRight()
    {
        var e = selected != null ? EncounterDatabase.GetEnemy(selected) : null;
        if (e == null || petMode)
        {
            rightPanel.SetActive(false);
            return;
        }
        rightPanel.SetActive(true);
        portrait.gameObject.SetActive(false);
        infoBox.SetActive(true);

        int n = Kills(e.id);
        titleText.text = n > 0 ? "Kubok" : "Noma'lum kubok";
        infoIcon.sprite = n > 0 ? TrophySprite(e) : IconDatabase.Load("Icons/enemy_" + (string.IsNullOrEmpty(e.icon) ? e.id : e.icon));
        infoIcon.enabled = infoIcon.sprite != null;
        infoIcon.color = n > 0 ? Color.white : new Color(0.12f, 0.09f, 0.06f, 0.85f);   // yengilmagan: qora soya
        infoName.text = e.name;

        var sb = new StringBuilder();
        sb.Append(n > 0 ? "<b>Yengilgan: " + n + " marta</b>" : "<b>Hali yengilmagan</b>");
        sb.Append("\nSog'liq " + Mathf.RoundToInt(e.hp) + ",  zarba " + Mathf.RoundToInt(e.attack) + ",  himoya " + Mathf.RoundToInt(e.defense));
        sb.Append("\n\n" + WhereText(e.id));
        sb.Append("\n\n<b>Yengsangiz:</b>\n" + RewardText(e));
        infoText.text = sb.ToString();
    }

    void BuildPlates()
    {
        if (city == null) { Row("Shahar tizimi ulanmagan", true, 90f); return; }
        var countries = city.Countries();
        Row("Raqamlar: " + city.PlateCount + " / " + countries.Count +
            "     Bonus: maksimal sog'liq +" + Mathf.RoundToInt(city.PlateCount * city.healthPerPlate) +
            "\nRaqamlar shahar ko'chalaridagi mashinalarni maydalab topiladi", true, 110f);
        foreach (var co in countries)
        {
            string pid = CitySystem.PlateId(co);
            var d = ItemDatabase.Get(pid);
            string nm = d != null ? d.name : co;
            if (city.HasPlate(pid)) Row("<color=#8A5A14><b>" + nm + "</b></color>\nAlbomda", false, 90f);
            else Row("???\n" + nm + ": hali topilmagan", false, 90f);
        }
    }

    void BuildPet()
    {
        if (pet == null || !pet.HasPet)
        {
            Row("Hayvoncha hali yo'q.\nBarcha ayiq titullarini to'plasangiz, ayiq bolasini olasiz.", true, 110f);
            return;
        }
        Row("<color=#8A5A14>" + pet.PetName + "</color>   " + pet.Level + "-daraja   tajriba " +
            Mathf.FloorToInt(pet.Xp) + " / " + Mathf.RoundToInt(pet.XpToNext) +
            "\nSog'liq: " + Mathf.CeilToInt(pet.Hp) + " / " + Mathf.RoundToInt(pet.MaxHp) +
            "   Zarar: " + Mathf.RoundToInt(pet.DmgMin) + "-" + Mathf.RoundToInt(pet.DmgMax) +
            "\nOchlik: " + Mathf.RoundToInt(pet.Hunger) + "%   Holati: " + pet.StatusText(),
            true, 150f);

        var r1 = Row("Boqish: " + pet.FeedCost() + " ta go'sht kerak (sizda " + pet.MeatCount() + " ta)", false, 90f);
        RowButton(r1, "Boqish", () => { petNote = pet.Feed(); lastSig = null; });

        var r2 = Row("Davolash: bint yoki aptechka (darhol, ochlik o'zgarmaydi)", false, 90f);
        RowButton(r2, "Davolash", () => { petNote = pet.Heal(); lastSig = null; });

        Row("Har jangdan keyin ochlik +25%, yiqilsa 100%. To'q bo'lsa, kuniga 25% sog'liq tiklanadi va yana och qoladi." +
            (petNote.Length > 0 ? "\n<color=#2F7A22>" + petNote + "</color>" : ""), false, 120f);
    }

    // ---------- yangilanish ----------

    void Update()
    {
        if (travel == null || root == null) return;
        ApplyAbilities();

        if (pendingMsg.Length > 0 && !travel.locked)
        {
            travel.SetMessage(travel.Message + "\n" + pendingMsg);
            pendingMsg = "";
        }

        bool hide = travel.locked || (stats != null && stats.IsDead);
        if (hide || (inventory != null && inventory.IsOpen)) open = false;

        if (root.activeSelf != open) root.SetActive(open);
        if (!open) return;

        ApplyPanel();
        FitGrid();
        var lmSys = LevelMedalSystem.Instance;
        bool medalPending = !petMode && lmSys != null && lmSys.PendingCount > 0;
        if (medalPending) lmSys.MarkSeen();
        if (medalTabBadge != null && medalTabBadge.gameObject.activeSelf != (medalPending && tab != 3))
            medalTabBadge.gameObject.SetActive(medalPending && tab != 3);
        if (medalAlertBtn != null && medalAlertBtn.activeSelf != (medalPending && tab == 3))
            medalAlertBtn.SetActive(medalPending && tab == 3);
        foreach (var p in papers) if (p != null && p.color != paperTint) p.color = paperTint;

        string sig = petMode + "|" + tab + "|" + selected + "|" + SaveString() + "|" +
             (LevelMedalSystem.Instance != null ? LevelMedalSystem.Instance.SaveString() : "") + "|" +

             (city != null ? city.SaveString() : "") + "|" +
                     (pet != null ? pet.StateSig() + "|" + pet.MeatCount() : "") + "|" + petNote + "|" +
                     Mathf.FloorToInt(travel.Days) + "|" + (inventory != null ? inventory.ArmorId : "");
        if (sig != lastSig)
        {
            lastSig = sig;
            Rebuild();
        }
    }
}