using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UI;

public class CraftingSystem : MonoBehaviour
{
    public TravelController travel;
    public SurvivalStats stats;
    public Inventory inventory;
    public ProgressionSystem progression;
    public EncounterSystem encounters;
    public GroundSystem ground;

    [Range(0f, 1f)] public float salvageReturn = 0.5f;
    public float salvageDays = 0.1f;
    [Header("Retsept oynasi: uyalar (oyna rasmiga nisbatan, 0..1)")]
    [Header("Qog'oz rangi (oq qog'oz shu rangga bo'yaladi)")]
    [Header("Ustaxona oynasi")]
    public float topOffset = 110f;     // yuqori panel balandligi
    public float bottomOffset = 140f;  // pastki panel balandligi
    public int columns = 9;            // retseptlar ustunlari soni
    public Color gridLine = new Color(0.35f, 0.25f, 0.15f, 0.45f);   // kataklar orasidagi chiziq
    RectTransform panelRt, gridVp, catRt;
    GridLayoutGroup gridLayout, catLayout;
    Text levelNum;
    public Color paperTint = new Color(0.88f, 0.78f, 0.6f, 1f);
    readonly List<Image> papers = new List<Image>();
    public Rect needArea = new Rect(0.078f, 0.286f, 0.327f, 0.594f);
    public Rect midArea = new Rect(0.469f, 0.303f, 0.062f, 0.556f);
    public Rect resultArea = new Rect(0.596f, 0.286f, 0.323f, 0.594f);
    public Rect closeArea = new Rect(0.078f, 0.115f, 0.329f, 0.106f);
    public Rect craftArea = new Rect(0.592f, 0.115f, 0.330f, 0.106f);
    RectTransform needRt, midRt, resultRt, closeRt, craftRt;

    static readonly string[] CatIds = { "all", "build", "med", "tools", "weapon", "chem", "wear", "vehicle" };
    static readonly string[] CatNames = { "Hammasi", "Binolar", "Dorilar", "Asboblar", "Qurollar", "Pishirish va kimyo", "Kiyimlar", "Transport" };
    static readonly Color Ink = new Color(0.22f, 0.16f, 0.10f, 1f);    // pergamentdagi matn
    static readonly Color Good = new Color(0.22f, 0.52f, 0.18f, 1f);
    static readonly Color Bad = new Color(0.75f, 0.18f, 0.12f, 1f);

    readonly HashSet<string> unlocked = new HashSet<string>();
    bool open;
    int cat;
    string selected;
    string lastSig;
    string note = "";
    string pendingMsg = "";

    GameObject root, popup;
    RectTransform grid, needRow;
    GridLayoutGroup needGrid;
    Text titleText, levelText, timeText, resName, resInfo, popupNote;
    Image resIcon;
    Button craftBtn;
    readonly List<Image> catBgs = new List<Image>();
    Sprite cardSp, parchSp, frameSp, btnGreenSp, btnLightSp, clockSp, lockSp;

    public bool IsOpen { get { return open; } }

    public void Toggle()
    {
        open = !open;
        if (open && inventory != null) inventory.Close();
        if (!open && popup != null) popup.SetActive(false);
        lastSig = null;
    }

    public void Close() { open = false; }

    // hikoya: ustaxonada kerakli retseptni ochib ko'rsatish
    public void OpenRecipe(string id)
    {
        if (popup == null || RecipeDatabase.Get(id) == null) return;
        if (!open) Toggle();
        OpenPopup(id);
    }

    void Start()
    {
        RecipeDatabase.Load();
        if (encounters != null) encounters.EnemyKilled += OnKill;
        Build();
        root.SetActive(false);
        popup.SetActive(false);
    }

    void OnDestroy()
    {
        if (encounters != null) encounters.EnemyKilled -= OnKill;
    }

    // ---------- mantiq ----------

    int Level { get { return progression != null ? progression.Level : 1; } }

    bool Busy()
    {
        return travel == null || travel.locked || travel.IsMoving || (stats != null && stats.IsDead);
    }

    // ustaxona doim ochiq: daraja va chizma talab qilinmaydi
    bool IsUnlocked(RecipeDef r) { return true; }

    string LockReason(RecipeDef r)
    {
        if (string.IsNullOrEmpty(r.unlock)) return r.unlockLevel + "-darajada ochiladi";
         
        if (r.unlock.StartsWith("boss:"))
        {
            var e = EncounterDatabase.GetEnemy(r.unlock.Substring(5));
            return "Chizma: " + (e != null ? e.name : r.unlock.Substring(5)) + " yengilganda";
        }
        return "Yopiq";
    }

    Dictionary<string, int> Counts()
    {
        var dict = new Dictionary<string, int>();
        foreach (var part in inventory.SaveString().Split(';'))
        {
            string[] kv = part.Split(':');
            int n;
            if (kv.Length >= 2 && int.TryParse(kv[1], out n)) dict[kv[0]] = n;
        }
        return dict;
    }

    static bool HasTag(ItemDef d, string tag)
    {
        if (d == null || string.IsNullOrEmpty(d.tags)) return false;
        foreach (var t in d.tags.Split(';')) if (t.Trim() == tag) return true;
        return false;
    }

    int Have(Ingredient ing, Dictionary<string, int> counts)
    {
        int n;
        if (!ing.isTag) return counts.TryGetValue(ing.key, out n) ? n : 0;
        int sum = 0;
        foreach (var kv in counts) if (HasTag(ItemDatabase.Get(kv.Key), ing.key)) sum += kv.Value;
        return sum;
    }

    bool CanCraft(RecipeDef r, Dictionary<string, int> counts)
    {
        if (!StationOk(r)) return false;
        foreach (var ing in r.ingredients) if (Have(ing, counts) < ing.amount) return false;
        return true;
    }

    static string TagName(string t)
    {
        switch (t)
        {
            case "wood": return "Har qanday yog'och";
            case "metal": return "Har qanday metall";
            case "herb": return "Har qanday dorivor o'simlik";
            case "adhesive": return "Kley yoki izolenta";
            default: return t;
        }
    }

    // teg uchun ko'rsatiladigan rasm
    static string TagIcon(string t)
    {
        switch (t)
        {
            case "wood": return "wood";
            case "metal": return "scrap_metal";
            case "herb": return "healing_leaf";
            case "adhesive": return "glue";
            default: return t;
        }
    }

    string IngName(Ingredient ing)
    {
        if (ing.isTag) return TagName(ing.key);
        var d = ItemDatabase.Get(ing.key);
        return d != null ? d.name : ing.key;
    }

    bool StationOk(RecipeDef r)
    {
        foreach (var n in r.needs) if (!NeedOk(n)) return false;
        return true;
    }

    bool NeedOk(string n)
    {
        int cell = travel != null ? travel.PlayerCell : -1;
        switch (n)
        {
            case "fire": return ground != null && ground.FireAt(cell);
            case "stove": return ground != null && ground.HasStructure(cell, "stove");
            case "well": return ground != null && ground.HasStructure(cell, "well");
        }
        return ToolFor(n) != null || (ground != null && ground.HasStructure(cell, n));
    }

    // talab qilingan asbob: shu nomdagi yoki shu guruhdagi narsa
    string ToolFor(string n)
    {
        if (inventory.Has(n)) return n;
        foreach (var d in ItemDatabase.All)
            if (inventory.Has(d.id) && HasTag(d, n)) return d.id;
        return null;
    }

    static string NeedName(string n)
    {
        switch (n)
        {
            case "fire": return "Olov";
            case "stove": return "Pech";
            case "well": return "Quduq";
            case "cut": return "Pichoq";
            case "chop": return "Bolta";
            case "toolkit": return "Asboblar";
            case "dig": return "Belkurak";
            case "hammer": return "Bolg'a";
            case "saw": return "Arra";
            case "sew": return "Igna";
        }
        var d = ItemDatabase.Get(n);
        return d != null ? d.name : n;
    }

    static string NeedIcon(string n)
    {
        switch (n)
        {
            case "cut": return "knife";
            case "chop": return "axe";
            case "toolkit": return "tools";
            case "dig": return "shovel";
            case "hammer": return "hammer";
            case "saw": return "hacksaw";
            case "sew": return "needle";
        }
        return n;
    }

    // retsept qaysi bo'limga tegishli (natijaning turiga qarab)
    static string CatOf(ItemDef d)
    {
        if (d == null) return "tools";
        if (HasTag(d, "car")) return "vehicle";
        if (d.type == "building" || HasTag(d, "house") || HasTag(d, "structure") || HasTag(d, "fire")) return "build";
        switch (d.type)
        {
            case "med": return "med";
            case "weapon":
            case "ammo": return "weapon";
            case "armor": return "wear";
            case "food":
            case "drink": return "chem";
        }
        return "tools";
    }

    void Craft(RecipeDef r)
    {
        if (Busy()) { note = "Hozir mumkin emas"; return; }
        if (!IsUnlocked(r)) { note = LockReason(r); return; }
        var counts = Counts();
        if (!CanCraft(r, counts)) { note = "Material yetarli emas"; return; }

        foreach (var ing in r.ingredients)
        {
            if (!ing.isTag)
            {
                inventory.Remove(ing.key, ing.amount);
            }
            else
            {
                int left = ing.amount;
                var keys = new List<string>(counts.Keys);
                if (ing.key == "adhesive") keys.Sort((a, b) => (b == "glue").CompareTo(a == "glue"));
                foreach (var k in keys)
                {
                    if (left <= 0) break;
                    if (!HasTag(ItemDatabase.Get(k), ing.key)) continue;
                    int take = Mathf.Min(left, counts[k]);
                    inventory.Remove(k, take);
                    left -= take;
                }
            }
            counts = Counts();
        }

        string broken = "";
        foreach (var n in r.needs)
        {
            if (n == "fire" || n == "stove" || n == "well") continue;
            string tool = ToolFor(n);
            string b = tool != null ? inventory.UseDurability(tool) : null;
            if (b != null) broken += ". " + b;
        }
        var res = ItemDatabase.Get(r.result);
        bool building = res != null && (HasTag(res, "house") || HasTag(res, "structure"));
        bool fire = res != null && HasTag(res, "fire");
        if (fire && ground != null) ground.LightFire(travel.PlayerCell);
        else if (building && ground != null) ground.AddToGround(travel.PlayerCell, r.result, r.count);
        else inventory.Add(r.result, r.count);
        if (r.time > 0f) travel.AddDays(r.time);
        note = (res != null ? res.name : r.result) + (r.count > 1 ? " x" + r.count : "") + (fire ? " yoqildi" : building ? " qurildi" : " yasaldi");
        note += broken;
        travel.SetMessage(note);
    }
    // ---------- inventardagi oddiy retseptlar ----------
    // shu narsa masalliq bo'lgan, faqat olovda tayyorlanadigan, ko'pi bilan 2 masalliqli ochiq retseptlar
    public List<RecipeDef> SimpleRecipesFor(ItemDef d, int max)
    {
        var l = new List<RecipeDef>();
        if (d == null) return l;
        foreach (var r in RecipeDatabase.All)
        {
            if (l.Count >= max) break;
            if (r.ingredients.Count == 0 || r.ingredients.Count > 2) continue;
            if (r.needs.Count != 1 || !r.needs.Contains("fire")) continue;
            if (!IsUnlocked(r)) continue;
            bool uses = false;
            foreach (var ing in r.ingredients)
                if (ing.isTag ? HasTag(d, ing.key) : ing.key == d.id) uses = true;
            if (uses) l.Add(r);
        }
        return l;
    }

    // materiallar necha marta yetadi
    public int MaxCraftTimes(RecipeDef r)
    {
        var counts = Counts();
        int m = int.MaxValue;
        foreach (var ing in r.ingredients)
            if (ing.amount > 0) m = Mathf.Min(m, Have(ing, counts) / ing.amount);
        return m == int.MaxValue ? 0 : m;
    }

    public string FireHereSig() { return NeedOk("fire") ? "f" : ""; }

    // bir necha marta tayyorlash (material tugasa to'xtaydi)
    public void CraftTimes(RecipeDef r, int times)
    {
        if (!StationOk(r)) { travel.SetMessage("Olov kerak: avval olov yoqing"); return; }
        int done = 0;
        for (int i = 0; i < times; i++)
        {
            if (!CanCraft(r, Counts())) break;
            Craft(r);
            done++;
        }
        var res = ItemDatabase.Get(r.result);
        travel.SetMessage(done > 0 ? (res != null ? res.name : r.result) + " x" + done * r.count + " tayyorlandi" : "Material yetarli emas");
    }

    // ---------- ajratish (inventardan chaqiriladi) ----------

    public bool CanSalvage(ItemDef d)
    {
        return d != null && (d.type == "weapon" || d.type == "armor") && RecipeDatabase.ForResult(d.id) != null;
    }

    static string SalvageId(Ingredient ing)
    {
        if (!ing.isTag) return ing.key;
        if (ing.key == "wood") return "wood";
        if (ing.key == "metal") return "scrap_metal";
        return null;
    }

    public string SalvagePreview(ItemDef d)
    {
        var r = RecipeDatabase.ForResult(d.id);
        if (r == null) return "";
        var parts = new List<string>();
        foreach (var ing in r.ingredients)
        {
            var m = ItemDatabase.Get(SalvageId(ing));
            if (m == null) continue;
            parts.Add(m.name + " x" + Mathf.Max(1, Mathf.FloorToInt(ing.amount * salvageReturn)));
        }
        return string.Join(", ", parts);
    }

    public string Salvage(ItemDef d)
    {
        if (Busy()) return "Hozir mumkin emas";
        var r = RecipeDatabase.ForResult(d.id);
        if (r == null || !inventory.Has(d.id)) return "";

        inventory.Remove(d.id, 1);
        var got = new List<string>();
        foreach (var ing in r.ingredients)
        {
            int n = Mathf.Max(1, Mathf.FloorToInt(ing.amount * salvageReturn));
            var m = ItemDatabase.Get(SalvageId(ing));
            if (m == null) continue;
            inventory.Add(m.id, n);
            got.Add(m.name + " x" + n);
        }
        if (salvageDays > 0f) travel.AddDays(salvageDays);
        string msg = d.name + " ajratildi: " + string.Join(", ", got);
        travel.SetMessage(msg);
        return msg;
    }

    // ---------- chizmalar ----------

    void OnKill(EnemyDef e)
    {
        if (e == null) return;
        string key = "boss:" + e.id;
        foreach (var r in RecipeDatabase.All)
        {
            if (r.unlock != key || !unlocked.Add(r.id)) continue;
            var res = ItemDatabase.Get(r.result);
            pendingMsg += (pendingMsg.Length > 0 ? "\n" : "") +
                          "Yangi chizma ustaxonaga qo'shildi: " + (res != null ? res.name : r.result);
        }
    }

    // Savdogarlar qo'shilganda ishlatiladi
    public void UnlockRecipe(string id) { unlocked.Add(id); }
    public bool HasRecipe(string id) { return unlocked.Contains(id); }

    public string SaveString() { return string.Join(",", unlocked); }

    public void LoadSave(string s)
    {
        unlocked.Clear();
        if (string.IsNullOrEmpty(s)) return;
        foreach (var id in s.Split(','))
            if (id.Trim().Length > 0) unlocked.Add(id.Trim());
    }

    // ---------- ko'rinish: yordamchilar ----------

    // rasm bo'lsa rasm, bo'lmasa rang; chetlari belgilangan rasm cho'zilganda buzilmaydi
    // rasm bo'lsa rasm, bo'lmasa rang; chetlari belgilangan rasm cho'zilganda buzilmaydi
    Image Panel(string n, Transform parent, Sprite sp, Color fallback)
    {
        bool paper = sp != null && sp == parchSp;
        var img = UiKit.NewImage(n, parent, sp != null ? (paper ? paperTint : Color.white) : fallback, sp);
        if (sp != null && sp.border != Vector4.zero) img.type = Image.Type.Sliced;
        if (paper) papers.Add(img);
        return img;
    }

    Text InkText(string n, Transform parent, int size, TextAnchor a)
    {
        var t = UiKit.NewText(n, parent, size, a);
        t.color = parchSp != null ? Ink : UiKit.TextColor;
        return t;
    }

    void SkinButton(Image b, Sprite sp)
    {
        if (sp == null) return;
        b.sprite = sp;
        b.color = Color.white;
        if (sp.border != Vector4.zero) b.type = Image.Type.Sliced;
        var t = b.GetComponentInChildren<Text>();
        if (t != null) t.color = Ink;
    }

    static string FormatTime(float days)
    {
        int min = Mathf.Max(1, Mathf.RoundToInt(days * 1440f));
        return (min / 60) + ":" + (min % 60).ToString("00");
    }

    void Build()
    {
        cardSp = IconDatabase.Load("Icons/ui_card");
        parchSp = IconDatabase.Load("Icons/ui_paper_panel") ?? IconDatabase.Load("Icons/ui_parchment");
        frameSp = IconDatabase.Load("Icons/ui_frame_dark");
        btnGreenSp = IconDatabase.Load("Icons/ui_btn_green");
        btnLightSp = IconDatabase.Load("Icons/ui_btn_light");
        clockSp = IconDatabase.Load("Icons/ui_icon_clock");
        lockSp = IconDatabase.Load("Icons/ui_icon_lock");
        var bgSp = IconDatabase.Load("Icons/ui_panel_bg");
        var btnFrameSp = IconDatabase.Load("Icons/ui_btn_frame");
        var closeSp = IconDatabase.Load("Icons/ui_icon_close");

        // butun ekran: yuqori va pastki panellar orasida, xarita ko'rinmaydi
        var canvas = UiKit.MakeCanvas("CraftUI", 20);
        var panel = UiKit.NewImage("CraftPanel", canvas.transform, bgSp != null ? Color.white : new Color(0.1f, 0.08f, 0.06f, 1f), bgSp);
        root = panel.gameObject;
        panelRt = panel.rectTransform;
        ApplyPanel();

        // chap: bo'limlar (butun balandlik bo'ylab, 2 ustun, 4 qator)
        var left = Panel("Categories", panel.transform, parchSp, new Color(0.45f, 0.37f, 0.25f));
        catRt = left.rectTransform;
        UiKit.Place(catRt, Vector2.zero, new Vector2(0.22f, 1f), new Vector2(24f, 24f), new Vector2(-8f, -24f));
        catLayout = left.gameObject.AddComponent<GridLayoutGroup>();
        catLayout.cellSize = new Vector2(150f, 150f);
        catLayout.spacing = new Vector2(16f, 16f);
        catLayout.padding = new RectOffset(26, 26, 26, 26);
        catLayout.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
        catLayout.constraintCount = 2;
        catLayout.childAlignment = TextAnchor.MiddleCenter;
        for (int i = 0; i < CatIds.Length; i++)
        {
            var cb = Panel("Cat" + i, left.transform, cardSp, UiKit.CardColor);
            var b = cb.gameObject.AddComponent<Button>();
            b.targetGraphic = cb;
            int idx = i;
            b.onClick.AddListener(() => { cat = idx; lastSig = null; });
            var ic = IconDatabase.Load("Icons/ui_cat_" + CatIds[i]);
            if (ic != null)
            {
                var img = UiKit.NewImage("Icon", cb.transform, Color.white, ic);
                img.raycastTarget = false;
                img.preserveAspect = true;
                UiKit.Place(img.rectTransform, new Vector2(0.14f, 0.14f), new Vector2(0.86f, 0.86f), Vector2.zero, Vector2.zero);
            }
            else
            {
                var t = InkText("Name", cb.transform, 24, TextAnchor.MiddleCenter);
                UiKit.Place(t.rectTransform, Vector2.zero, Vector2.one, new Vector2(6f, 6f), new Vector2(-6f, -6f));
                t.text = CatNames[i];
            }
            catBgs.Add(cb);
        }

        // tepa: daraja nishoni, sarlavha va daraja
        var badge = UiKit.NewImage("LevelBadge", panel.transform, new Color(0.3f, 0.48f, 0.3f), btnFrameSp);
        if (btnFrameSp != null && btnFrameSp.border != Vector4.zero) badge.type = Image.Type.Sliced;
        badge.raycastTarget = false;
        UiKit.PlaceFixed(badge.rectTransform, new Vector2(0.22f, 1f), new Vector2(70f, -62f), new Vector2(84f, 84f));
        levelNum = UiKit.NewText("Num", badge.transform, 42, TextAnchor.MiddleCenter);
        levelNum.fontStyle = FontStyle.Bold;
        UiKit.Place(levelNum.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

        titleText = UiKit.NewText("Title", panel.transform, 38, TextAnchor.MiddleLeft);
        titleText.fontStyle = FontStyle.Bold;
        UiKit.Place(titleText.rectTransform, new Vector2(0.22f, 1f), Vector2.one, new Vector2(130f, -62f), new Vector2(-150f, -14f));
        levelText = UiKit.NewText("Level", panel.transform, 30, TextAnchor.MiddleLeft);
        levelText.color = new Color(0.6f, 0.9f, 0.45f);
        UiKit.Place(levelText.rectTransform, new Vector2(0.22f, 1f), Vector2.one, new Vector2(130f, -108f), new Vector2(-150f, -62f));

        // o'ng yuqori: kvadrat yopish tugmasi
        var close = UiKit.NewImage("Close", panel.transform, btnFrameSp != null ? Color.white : UiKit.ButtonColor, btnFrameSp);
        if (btnFrameSp != null && btnFrameSp.border != Vector4.zero) close.type = Image.Type.Sliced;
        UiKit.PlaceFixed(close.rectTransform, Vector2.one, new Vector2(-78f, -64f), new Vector2(104f, 104f));
        var closeB = close.gameObject.AddComponent<Button>();
        closeB.targetGraphic = close;
        closeB.onClick.AddListener(() => { open = false; popup.SetActive(false); });
        if (closeSp != null)
        {
            var x = UiKit.NewImage("Icon", close.transform, Color.white, closeSp);
            x.raycastTarget = false;
            x.preserveAspect = true;
            UiKit.Place(x.rectTransform, new Vector2(0.2f, 0.2f), new Vector2(0.8f, 0.8f), Vector2.zero, Vector2.zero);
        }
        else
        {
            var x = UiKit.NewText("X", close.transform, 58, TextAnchor.MiddleCenter);
            x.fontStyle = FontStyle.Bold;
            x.color = new Color(0.95f, 0.9f, 0.8f);
            UiKit.Place(x.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        }

        // o'ng: retseptlar kataklari (eniga avtomatik moslashadi)
        var gridBg = Panel("Grid", panel.transform, parchSp, new Color(0.40f, 0.33f, 0.22f));
        UiKit.Place(gridBg.rectTransform, new Vector2(0.22f, 0f), Vector2.one, new Vector2(8f, 24f), new Vector2(-24f, -124f));
        var sr = gridBg.gameObject.AddComponent<ScrollRect>();
        gridVp = UiKit.NewRect("Viewport", gridBg.transform);
        UiKit.Place(gridVp, Vector2.zero, Vector2.one, new Vector2(18f, 18f), new Vector2(-18f, -18f));
        gridVp.gameObject.AddComponent<RectMask2D>();
        grid = UiKit.NewRect("Content", gridVp);
        grid.anchorMin = new Vector2(0f, 1f);
        grid.anchorMax = new Vector2(1f, 1f);
        grid.pivot = new Vector2(0.5f, 1f);
        grid.offsetMin = Vector2.zero;
        grid.offsetMax = Vector2.zero; 
        gridLayout = grid.gameObject.AddComponent<GridLayoutGroup>();
        gridLayout.cellSize = new Vector2(170f, 170f);
        gridLayout.spacing = Vector2.zero;
        gridLayout.padding = new RectOffset(0, 0, 0, 0);
        gridLayout.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
        gridLayout.constraintCount = columns;
        grid.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        sr.viewport = gridVp;
        sr.content = grid;
        sr.horizontal = false;
        sr.vertical = true;
        sr.movementType = ScrollRect.MovementType.Clamped;
        sr.scrollSensitivity = 30f;

        BuildPopup(canvas.transform);
    }

    void ApplyPanel()
    {
        if (panelRt == null) return;
        UiKit.Place(panelRt, Vector2.zero, Vector2.one, new Vector2(0f, bottomOffset), new Vector2(0f, -topOffset));
    }

    // kataklar va bo'limlar kattaligini ekranga moslash
    void FitGrid()
    {
        if (gridLayout != null && gridVp != null && columns > 0)
        {
            float w = gridVp.rect.width - gridLayout.spacing.x * (columns - 1);
            float c = Mathf.Floor(w / columns);
            if (c > 20f && (Mathf.Abs(gridLayout.cellSize.x - c) > 0.5f || gridLayout.constraintCount != columns))
            {
                gridLayout.cellSize = new Vector2(c, c);
                gridLayout.constraintCount = columns;
            }
        }
        if (catLayout != null && catRt != null)
        {
            var r = catRt.rect;
            float cw = (r.width - catLayout.padding.horizontal - catLayout.spacing.x) / 2f;
            float ch = (r.height - catLayout.padding.vertical - catLayout.spacing.y * 3f) / 4f;
            float c = Mathf.Floor(Mathf.Min(cw, ch));
            if (c > 20f && Mathf.Abs(catLayout.cellSize.x - c) > 0.5f) catLayout.cellSize = new Vector2(c, c);
        }
    }
    // sarlavha lentasi: chetlari yumshoq to'q jigarrang chiziq (kod bilan yasaladi)
    static Sprite bannerSp;
    static Sprite Banner()
    {
        if (bannerSp != null) return bannerSp;
        int w = 256, h = 64;
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        var px = new Color32[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float ex = Mathf.Min(x, w - 1 - x) / (w * 0.1f);
                float ey = Mathf.Min(y, h - 1 - y) / (h * 0.25f);
                float a = Mathf.Clamp01(Mathf.Min(ex, ey));
                a = a * a * (3f - 2f * a);
                px[y * w + x] = new Color32(72, 50, 32, (byte)(a * 235f));
            }
        tex.SetPixels32(px);
        tex.Apply();
        bannerSp = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f, 0,
                                 SpriteMeshType.FullRect, new Vector4(40f, 0f, 40f, 0f));
        return bannerSp;
    }

    void Header(Transform paper, string text)
    {
        var bar = UiKit.NewImage("Banner", paper, Color.white, Banner());
        bar.type = Image.Type.Sliced;
        bar.raycastTarget = false;
        UiKit.Place(bar.rectTransform, new Vector2(0f, 1f), Vector2.one, new Vector2(30f, -110f), new Vector2(-30f, -30f));
        var t = UiKit.NewText("Title", bar.transform, 38, TextAnchor.MiddleCenter);
        UiKit.Place(t.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        t.fontStyle = FontStyle.Bold;
        t.color = new Color(0.96f, 0.92f, 0.82f);
        t.text = text;
    }

    static void PlaceArea(RectTransform rt, Rect r)
    {
        rt.anchorMin = new Vector2(r.xMin, r.yMin);
        rt.anchorMax = new Vector2(r.xMax, r.yMax);
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }

    void BuildPopup(Transform canvas)
    {
        const float pad = 36f;   // qog'oz chetidan ichkariga masofa
        var cream = new Color(0.95f, 0.9f, 0.8f, 1f);

        var dim = UiKit.NewImage("Popup", canvas, new Color(0f, 0f, 0f, 0.6f), null);
        popup = dim.gameObject;
        UiKit.Place(dim.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

        // oyna: yaxlit rasm, o'z nisbatini saqlaydi
        var winSp = IconDatabase.Load("Icons/ui_craft_window");
        var holder = UiKit.NewRect("Holder", dim.transform);
        UiKit.Place(holder, new Vector2(0.04f, 0.04f), new Vector2(0.96f, 0.96f), Vector2.zero, Vector2.zero);
        var win = UiKit.NewImage("Window", holder, winSp != null ? Color.white : UiKit.PanelColor, winSp != null ? winSp : frameSp);
        UiKit.Place(win.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        var fit = win.gameObject.AddComponent<AspectRatioFitter>();
        fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
        fit.aspectRatio = winSp != null ? winSp.rect.width / Mathf.Max(1f, winSp.rect.height) : 1.79f;

        // chap uya: kerakli resurslar
        var need = Panel("Need", win.transform, parchSp, new Color(0.45f, 0.37f, 0.25f));
        needRt = need.rectTransform;
        Header(need.transform, "Kerak:");
        needRow = UiKit.NewRect("Row", need.transform);
        UiKit.Place(needRow, Vector2.zero, Vector2.one, new Vector2(pad, pad), new Vector2(-pad, -130f));
        var nl = needRow.gameObject.AddComponent<GridLayoutGroup>();
        nl.cellSize = new Vector2(130f, 180f);
        nl.spacing = new Vector2(12f, 12f);
        nl.childAlignment = TextAnchor.UpperCenter;
        needGrid = nl;

        // o'rta ustun: soat, vaqt va strelka
        midRt = UiKit.NewRect("Middle", win.transform);
        var clock = UiKit.NewImage("Clock", midRt, cream, clockSp != null ? clockSp : UiKit.Circle);
        clock.preserveAspect = true;
        clock.raycastTarget = false;
        UiKit.Place(clock.rectTransform, new Vector2(0.05f, 0.64f), new Vector2(0.95f, 0.9f), Vector2.zero, Vector2.zero);
        timeText = UiKit.NewText("Time", midRt, 32, TextAnchor.MiddleCenter);
        timeText.fontStyle = FontStyle.Bold;
        timeText.color = cream;
        timeText.horizontalOverflow = HorizontalWrapMode.Overflow;
        UiKit.Place(timeText.rectTransform, new Vector2(0f, 0.52f), new Vector2(1f, 0.63f), Vector2.zero, Vector2.zero);
        var arrowSp = IconDatabase.Load("Icons/ui_icon_arrow");
        if (arrowSp != null)
        {
            var arrow = UiKit.NewImage("Arrow", midRt, Color.white, arrowSp);
            arrow.preserveAspect = true;
            arrow.raycastTarget = false;
            UiKit.Place(arrow.rectTransform, new Vector2(0.05f, 0.3f), new Vector2(0.95f, 0.5f), Vector2.zero, Vector2.zero);
        }
        else
        {
            var arrow = UiKit.NewText("Arrow", midRt, 70, TextAnchor.MiddleCenter);
            arrow.color = cream;
            UiKit.Place(arrow.rectTransform, new Vector2(0f, 0.3f), new Vector2(1f, 0.5f), Vector2.zero, Vector2.zero);
            arrow.text = "→";
        }

        // o'ng uya: natija
        var result = Panel("Result", win.transform, parchSp, new Color(0.45f, 0.37f, 0.25f));
        resultRt = result.rectTransform;
        Header(result.transform, "Natija:");
        var iconBg = Panel("IconBg", result.transform, cardSp, UiKit.CardColor);
        UiKit.PlaceFixed(iconBg.rectTransform, new Vector2(0f, 1f), new Vector2(pad + 85f, -220f), new Vector2(170f, 170f));
        resIcon = UiKit.NewImage("Icon", iconBg.transform, Color.white, null);
        resIcon.preserveAspect = true;
        resIcon.raycastTarget = false;
        UiKit.Place(resIcon.rectTransform, Vector2.zero, Vector2.one, new Vector2(14f, 14f), new Vector2(-14f, -14f));
        resName = InkText("Name", result.transform, 36, TextAnchor.MiddleLeft);
        resName.fontStyle = FontStyle.Bold;
        UiKit.Place(resName.rectTransform, new Vector2(0f, 1f), Vector2.one, new Vector2(pad + 190f, -305f), new Vector2(-pad, -135f));
        resInfo = InkText("Info", result.transform, 28, TextAnchor.UpperLeft);
        resInfo.lineSpacing = 1.1f;
        UiKit.Place(resInfo.rectTransform, Vector2.zero, Vector2.one, new Vector2(pad, pad), new Vector2(-pad, -320f));

        // pastki uyalar: tugmalar
        Image cb, ab;
        UiKit.MakeButton(win.transform, "Yopish", () => popup.SetActive(false), 38, out cb);
        closeRt = cb.rectTransform;
        SkinButton(cb, btnLightSp);
        UiKit.MakeButton(win.transform, "Yasash", OnAction, 38, out ab);
        craftRt = ab.rectTransform;
        SkinButton(ab, btnGreenSp);
        craftBtn = ab.GetComponent<Button>();
        var colors = craftBtn.colors;
        colors.disabledColor = new Color(0.55f, 0.55f, 0.55f, 1f);
        craftBtn.colors = colors;
        foreach (var t in new[] { cb.GetComponentInChildren<Text>(), ab.GetComponentInChildren<Text>() })
            if (t != null) t.fontStyle = FontStyle.Bold;

        popupNote = UiKit.NewText("Note", win.transform, 26, TextAnchor.MiddleCenter);
        popupNote.color = cream;
        UiKit.Place(popupNote.rectTransform, new Vector2(closeArea.xMax, closeArea.yMin), new Vector2(craftArea.xMin, closeArea.yMax),
                    new Vector2(10f, 0f), new Vector2(-10f, 0f));

        ApplyAreas();
    }

    // kerakli narsalar ko'p bo'lsa, kataklar kichrayib hammasi qog'ozga sig'adi
    void FitNeed()
    {
        if (needGrid == null || needRow == null) return;
        int n = needRow.childCount;
        var r = needRow.rect;
        if (n == 0 || r.width < 10f || r.height < 10f) return;
        float sp = needGrid.spacing.x, aspect = 180f / 130f;
        float best = 0f;
        int bestCols = 1;
        for (int cols = 1; cols <= n; cols++)
        {
            int rows = Mathf.CeilToInt(n / (float)cols);
            float w = (r.width - sp * (cols - 1)) / cols;
            float h = (r.height - sp * (rows - 1)) / rows;
            float c = Mathf.Min(w, h / aspect, 130f);
            if (c > best) { best = c; bestCols = cols; }
        }
        best = Mathf.Floor(best);
        if (needGrid.constraint != GridLayoutGroup.Constraint.FixedColumnCount || needGrid.constraintCount != bestCols ||
            Mathf.Abs(needGrid.cellSize.x - best) > 0.5f)
        {
            needGrid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            needGrid.constraintCount = bestCols;
            needGrid.cellSize = new Vector2(best, Mathf.Floor(best * aspect));
        }
    }
    void ApplyAreas()
    {
        if (needRt == null) return;
        PlaceArea(needRt, needArea);
        PlaceArea(midRt, midArea);
        PlaceArea(resultRt, resultArea);
        PlaceArea(closeRt, closeArea);
        PlaceArea(craftRt, craftArea);
    }

    void MakeCell(RecipeDef r, ItemDef res, bool unl, bool can)
    {
        // shaffof katak: narsa to'g'ridan-to'g'ri qog'oz ustida turadi
        var bg = UiKit.NewImage(r.id, grid, Color.clear, null);
        var b = bg.gameObject.AddComponent<Button>();
        b.targetGraphic = bg;
        var bc = b.colors;
        bc.highlightedColor = new Color(1f, 1f, 1f, 0.08f);
        bc.pressedColor = new Color(0f, 0f, 0f, 0.12f);
        b.colors = bc;
        string id = r.id;
        b.onClick.AddListener(() => OpenPopup(id));

        // o'ng va pastki ingichka chiziq (chetlari biroz qisqa)
        var lr = UiKit.NewImage("LineR", bg.transform, gridLine, null);
        lr.raycastTarget = false;
        UiKit.Place(lr.rectTransform, new Vector2(1f, 0f), Vector2.one, new Vector2(-1f, 8f), new Vector2(1f, -8f));
        var lb = UiKit.NewImage("LineB", bg.transform, gridLine, null);
        lb.raycastTarget = false;
        UiKit.Place(lb.rectTransform, Vector2.zero, new Vector2(1f, 0f), new Vector2(8f, -1f), new Vector2(-8f, 1f));

        var sp = IconDatabase.Item(res.id);
        if (sp != null)
        {
            var img = UiKit.NewImage("Icon", bg.transform, Color.white, sp);
            img.raycastTarget = false;
            img.preserveAspect = true;
            UiKit.Place(img.rectTransform, Vector2.zero, Vector2.one, new Vector2(14f, 14f), new Vector2(-14f, -14f));
            img.color = !unl ? new Color(0.45f, 0.45f, 0.45f, 0.85f) : can ? Color.white : new Color(1f, 1f, 1f, 0.6f);
        }
        else
        {
            var t = InkText("Name", bg.transform, 22, TextAnchor.MiddleCenter);
            UiKit.Place(t.rectTransform, Vector2.zero, Vector2.one, new Vector2(8f, 8f), new Vector2(-8f, -8f));
            t.text = res.name;
        }
        if (r.count > 1)
        {
            var ct = InkText("Count", bg.transform, 24, TextAnchor.UpperRight);
            UiKit.Place(ct.rectTransform, Vector2.zero, Vector2.one, new Vector2(8f, 8f), new Vector2(-12f, -8f));
            ct.text = "x" + r.count;
        }
        if (can)   // yasash mumkin: yashil nuqta
        {
            var dot = UiKit.NewImage("Ready", bg.transform, new Color(0.45f, 0.9f, 0.3f), UiKit.Circle);
            dot.raycastTarget = false;
            UiKit.PlaceFixed(dot.rectTransform, new Vector2(1f, 0f), new Vector2(-22f, 22f), new Vector2(24f, 24f));
        }
        if (!unl)  // yopiq: qulf va daraja
        {
            var lk = UiKit.NewImage("Lock", bg.transform, Color.white, lockSp != null ? lockSp : UiKit.Circle);
            lk.raycastTarget = false;
            lk.preserveAspect = true;
            UiKit.PlaceFixed(lk.rectTransform, new Vector2(1f, 0f), new Vector2(-42f, 46f), new Vector2(62f, 62f));
            if (string.IsNullOrEmpty(r.unlock))
            {
                var lv = UiKit.NewText("Lvl", lk.transform, 26, TextAnchor.MiddleCenter);
                UiKit.Place(lv.rectTransform, Vector2.zero, new Vector2(1f, 0.6f), Vector2.zero, Vector2.zero);
                lv.color = Ink;
                lv.text = r.unlockLevel.ToString();
            }
        }
    }

    void OpenPopup(string id)
    {
        selected = id;
        note = "";
        popup.SetActive(true);
        UpdatePopup(Counts());
    }

    void IngCell(Sprite sp, string name, string countText, Color col)
    {
        var cell = UiKit.NewRect("Ing", needRow);
        var bg = Panel("Bg", cell, cardSp, UiKit.CardColor);
        UiKit.Place(bg.rectTransform, new Vector2(0f, 0.3f), Vector2.one, Vector2.zero, Vector2.zero);
        if (sp != null)
        {
            var img = UiKit.NewImage("Icon", bg.transform, Color.white, sp);
            img.raycastTarget = false;
            img.preserveAspect = true;
            UiKit.Place(img.rectTransform, Vector2.zero, Vector2.one, new Vector2(10f, 10f), new Vector2(-10f, -10f));
        }
        else
        {
            var nt = InkText("Name", bg.transform, 20, TextAnchor.MiddleCenter);
            UiKit.Place(nt.rectTransform, Vector2.zero, Vector2.one, new Vector2(4f, 4f), new Vector2(-4f, -4f));
            nt.text = name;
        }
        var ct = UiKit.NewText("Count", cell, 28, TextAnchor.MiddleCenter);
        UiKit.Place(ct.rectTransform, Vector2.zero, new Vector2(1f, 0.3f), Vector2.zero, Vector2.zero);
        ct.color = col;
        ct.text = countText;
    }

    string Stats(ItemDef d)
    {
        var sb = new StringBuilder();
        switch (d.type)
        {
            case "weapon":
                sb.Append("Zarar: " + Mathf.RoundToInt(d.dmgMin) + "-" + Mathf.RoundToInt(d.dmgMax));
                sb.Append("\nMasofa: " + Mathf.Max(1, d.range));
                sb.Append("\nOchko: " + Mathf.Max(1, d.ap));
                var am = ItemDatabase.Get(d.ammo);
                if (am != null) sb.Append("\nO'q: " + am.name);
                break;
            case "armor":
                if (Inventory.Num(d, "shield") > 0f) sb.Append("Qalqon: " + Mathf.RoundToInt(Inventory.Num(d, "shield")) + "\n");
                if (Inventory.Num(d, "radprot") > 0f) sb.Append("Radiatsiyadan himoya: soatiga -" + Inventory.Num(d, "radprot") + "\n");
                if (Inventory.Num(d, "carry") > 0f) sb.Append("Yuk: +" + Mathf.RoundToInt(Inventory.Num(d, "carry")) + " kg\n");
                sb.Append("Og'irlik: " + d.weight + " kg");
                break;
            case "ammo":
                sb.Append("O'q-dori");
                break;
            case "food":
            case "drink":
            case "med":
                if (d.food > 0f) sb.Append("To'yimlilik: +" + Mathf.RoundToInt(d.food) + "\n");
                if (d.water > 0f) sb.Append("Suv: +" + Mathf.RoundToInt(d.water) + "\n");
                if (d.health != 0f) sb.Append("Sog'liq: " + (d.health > 0f ? "+" : "") + Mathf.RoundToInt(d.health) + "\n");
                if (d.rad != 0f) sb.Append("Radiatsiya: " + (d.rad > 0f ? "+" : "") + Mathf.RoundToInt(d.rad) + "\n");
                break;
            default:
                if (HasTag(d, "fire")) sb.Append("Ovqat pishirish va suv qaynatish uchun olov\nShu joyda yoqiladi");
                else if (HasTag(d, "house"))
                    sb.Append("Uy: dam olish samaraliroq, to'qnashuv bo'lmaydi" +
                              (HasTag(d, "radproof") ? "\nRadiatsiyadan himoya qiladi" : "") + "\nShu joyga quriladi");
                else if (HasTag(d, "structure")) sb.Append("Inshoot\nShu joyga quriladi");
                break;
        }
        return sb.ToString().TrimEnd('\n');
    }

    void UpdatePopup(Dictionary<string, int> counts)
    {
        var r = RecipeDatabase.Get(selected);
        var res = r != null ? ItemDatabase.Get(r.result) : null;
        if (r == null || res == null) { popup.SetActive(false); return; }

        for (int i = needRow.childCount - 1; i >= 0; i--) Destroy(needRow.GetChild(i).gameObject);
        foreach (var ing in r.ingredients)
        {
            int have = Have(ing, counts);
            var sp = IconDatabase.Item(ing.isTag ? TagIcon(ing.key) : ing.key);
            IngCell(sp, IngName(ing), have + "/" + ing.amount, have >= ing.amount ? Good : Bad);
        }
        foreach (var n in r.needs)
        {
            bool ok = NeedOk(n);
            IngCell(IconDatabase.Item(NeedIcon(n)), NeedName(n), ok ? "bor" : "kerak", ok ? Good : Bad);
        }

        timeText.text = FormatTime(r.time);
        resIcon.sprite = IconDatabase.Item(res.id);
        resIcon.enabled = resIcon.sprite != null;
        resName.text = res.name + " x" + r.count;
        string info = Stats(res);
        if (!IsUnlocked(r)) info += (info.Length > 0 ? "\n\n" : "") + "<color=#B02E1F>" + LockReason(r) + "</color>";
        resInfo.text = info;
        craftBtn.interactable = IsUnlocked(r) && CanCraft(r, counts);
    }

    void Rebuild()
    {
        for (int i = grid.childCount - 1; i >= 0; i--) Destroy(grid.GetChild(i).gameObject);
        for (int i = 0; i < catBgs.Count; i++)
            catBgs[i].color = i == cat ? new Color(1f, 0.92f, 0.6f) : (cardSp != null ? new Color(0.82f, 0.78f, 0.7f) : UiKit.CardColor);
        titleText.text = "Ustaxona: " + CatNames[cat];
        levelText.text = Level + "-darajali omon qoluvchi";
        levelNum.text = Level.ToString();

        var counts = Counts();
        int shown = 0;
        foreach (var r in RecipeDatabase.All)
        {
            var res = ItemDatabase.Get(r.result);
            if (res == null) continue;
            if (cat != 0 && CatOf(res) != CatIds[cat]) continue;
            bool unl = IsUnlocked(r);
            if (!unl && r.unlock == "faction") continue;   // fraksiya chizmasi: sotib olinmaguncha ko'rinmaydi
            MakeCell(r, res, unl, unl && CanCraft(r, counts));
            shown++;
        }
        if (shown == 0)
        {
            var t = InkText("Empty", grid, 28, TextAnchor.MiddleCenter);
            t.text = "Bu bo'limda hozircha retsept yo'q";
        }
        if (popup.activeSelf) UpdatePopup(counts);
    }

    void OnAction()
    {
        var r = RecipeDatabase.Get(selected);
        if (r != null) Craft(r);
        lastSig = null;
    }

    void Update()
    {
        if (pendingMsg.Length > 0 && travel != null && !travel.locked)
        {
            travel.SetMessage(travel.Message + "\n" + pendingMsg);
            pendingMsg = "";
        }

        if (root == null) return;
        if (travel != null && travel.locked) open = false;
        if (root.activeSelf != open) root.SetActive(open);
        if (!open)
        {
            if (popup.activeSelf) popup.SetActive(false);
            return;
        }
        if (inventory.IsOpen) inventory.Close();
        ApplyPanel();
        FitGrid();

        bool fire = ground != null && travel != null && ground.FireAt(travel.PlayerCell);
        string sig = inventory.SaveString() + "|" + cat + "|" + Level + "|" + unlocked.Count + "|" + fire;
        if (sig != lastSig)
        {
            lastSig = sig;
            Rebuild();
        }
        popupNote.text = note;
        if (popup.activeSelf) ApplyAreas();
        if (popup.activeSelf) { ApplyAreas(); FitNeed(); }
        foreach (var p in papers) if (p != null && p.color != paperTint) p.color = paperTint;
    }
}