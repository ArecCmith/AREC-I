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

    static readonly string[] CatIds = { "all", "build", "med", "tools", "weapon", "chem", "wear", "vehicle", "bp" };
    static readonly string[] CatNames = { "Hammasi", "Binolar", "Dorilar", "Asboblar", "Qurollar", "Pishirish va materiallar", "Kiyimlar", "Transport", "Chizmalar" };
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
    Sprite parchSp, frameSp, btnGreenSp, btnLightSp, clockSp, lockSp;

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

    // oddiy retseptlar boshidan ochiq (daraja talab qilinmaydi), maxsuslari chizma topilgandan keyin
    bool IsUnlocked(RecipeDef r) { return string.IsNullOrEmpty(r.unlock) || unlocked.Contains(r.id); }

    string LockReason(RecipeDef r)
    {
        if (string.IsNullOrEmpty(r.unlock)) return r.unlockLevel + "-darajada ochiladi";

        if (r.unlock.StartsWith("boss:"))
        {
            var e = EncounterDatabase.GetEnemy(r.unlock.Substring(5));
            return "Chizma kerak: " + (e != null ? e.name : r.unlock.Substring(5)) + " yengilganda ochiladi";
        }
        switch (r.unlock)   // chizma qayerdan olinadi
        {
            case "faction": return "Chizma kerak: fraksiyalar magazinida sotiladi";
            case "military": return "Chizma kerak: Sharqiy qo'mondonlik bunkerini egallang";
            case "shop": return "Chizma kerak: Sharqiy qo'mondonlik shtabini egallang";
            case "bandit": return "Chizma kerak: Banditlar zavodi ofisini egallang";
        }
        return "Chizma kerak";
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
        foreach (var n in r.needs) if (n.StartsWith("fire")) { TaskSystem.Report("cook"); break; }
        if (HasTag(res, "chop")) TaskSystem.Report("axe");
        if (HasTag(res, "house")) TaskSystem.Report("house");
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

    // ---------- ustaxona oynasi: ui_workshop_window rasmi (joylar rasmga nisbatan, 0..1) ----------
    [Header("Ustaxona oynasi rasmi (ui_workshop_window, 0..1)")]
    public float leftOffset = 0f, rightOffset = 0f;
    public Rect wFrame = new Rect(0.0372f, 0.0410f, 0.9249f, 0.9180f);   // ramkaning o'zi (shaffof hoshiyasiz)
    public Rect[] wCats =
    {
        new Rect(0.1034f, 0.7434f, 0.0506f, 0.0899f), new Rect(0.1890f, 0.7434f, 0.0506f, 0.0899f),
        new Rect(0.1034f, 0.5913f, 0.0506f, 0.0886f), new Rect(0.1890f, 0.5913f, 0.0506f, 0.0886f),
        new Rect(0.1034f, 0.4392f, 0.0506f, 0.0886f), new Rect(0.1890f, 0.4392f, 0.0506f, 0.0886f),
        new Rect(0.1034f, 0.2857f, 0.0506f, 0.0899f), new Rect(0.1890f, 0.2857f, 0.0506f, 0.0899f),
    };
    public Rect wBlueprints = new Rect(0.1027f, 0.1587f, 0.1399f, 0.0661f);   // pastdagi keng uya: «Chizmalar»
    public Rect wLevel = new Rect(0.3385f, 0.7950f, 0.0350f, 0.0648f);
    public Rect wTitle = new Rect(0.3854f, 0.7698f, 0.4732f, 0.1085f);
    public Rect wClose = new Rect(0.8646f, 0.7884f, 0.0461f, 0.0794f);
    public Rect wGrid = new Rect(0.3214f, 0.1138f, 0.5982f, 0.6005f);
    RectTransform winRt;

    void ApplyFrame()
    {
        if (winRt == null || wFrame.width <= 0f || wFrame.height <= 0f) return;
        winRt.anchorMin = new Vector2(-wFrame.x / wFrame.width, -wFrame.y / wFrame.height);
        winRt.anchorMax = new Vector2((1f - wFrame.x) / wFrame.width, (1f - wFrame.y) / wFrame.height);
        winRt.offsetMin = Vector2.zero;
        winRt.offsetMax = Vector2.zero;
    }

    // rasmdagi uya ustida ko'rinmas tugma
    Image SlotButton(string n, Rect r, UnityEngine.Events.UnityAction act)
    {
        var img = UiKit.NewImage(n, winRt, new Color(1f, 1f, 1f, 0f), null);
        PlaceArea(img.rectTransform, r);
        var b = img.gameObject.AddComponent<Button>();
        b.targetGraphic = img;
        b.onClick.AddListener(act);
        return img;
    }

    void Build()
    {
        parchSp = IconDatabase.Load("Icons/ui_paper_panel") ?? IconDatabase.Load("Icons/ui_parchment");
        frameSp = IconDatabase.Load("Icons/ui_frame_dark");
        btnGreenSp = IconDatabase.Load("Icons/ui_btn_green");
        btnLightSp = IconDatabase.Load("Icons/ui_btn_light");
        clockSp = IconDatabase.Load("Icons/ui_icon_clock");
        lockSp = IconDatabase.Load("Icons/ui_icon_lock");
        var winSp = IconDatabase.Load("Icons/ui/ui_workshop_window") ?? IconDatabase.Load("Icons/ui_workshop_window");

        // yuqori va pastki panellar orasida; rasm chetidagi shaffof hoshiya tashqarida qoladi
        var canvas = UiKit.MakeCanvas("CraftUI", 20);
        var panel = UiKit.NewImage("CraftPanel", canvas.transform, new Color(0f, 0f, 0f, 0f), null);
        root = panel.gameObject;
        panelRt = panel.rectTransform;
        ApplyPanel();
        var win = UiKit.NewImage("Window", panel.transform, winSp != null ? Color.white : new Color(0.1f, 0.08f, 0.06f, 1f), winSp);
        win.raycastTarget = false;
        winRt = win.rectTransform;
        ApplyFrame();

        // chap: 8 ta bo'lim uyalari va pastda keng «Chizmalar» uyasi
        for (int i = 0; i < CatIds.Length; i++)
        {
            int idx = i;
            bool wide = CatIds[i] == "bp";
            Rect r = wide ? wBlueprints : (i < wCats.Length ? wCats[i] : wCats[wCats.Length - 1]);
            var slot = SlotButton("Cat" + i, r, () => { cat = idx; lastSig = null; });
            var hi = UiKit.NewImage("Active", slot.transform, new Color(1f, 0.85f, 0.45f, 0f), null);   // tanlangani yorishadi
            hi.raycastTarget = false;
            UiKit.Place(hi.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var ic = wide ? null : IconDatabase.Load("Icons/ui_cat_" + CatIds[i]);
            if (ic != null)
            {
                var img = UiKit.NewImage("Icon", slot.transform, Color.white, ic);
                img.raycastTarget = false;
                img.preserveAspect = true;
                UiKit.Place(img.rectTransform, new Vector2(0.1f, 0.1f), new Vector2(0.9f, 0.9f), Vector2.zero, Vector2.zero);
            }
            else
            {
                var t = UiKit.NewText("Name", slot.transform, wide ? 30 : 22, TextAnchor.MiddleCenter);
                t.color = Ink;
                t.fontStyle = FontStyle.Bold;
                t.raycastTarget = false;
                t.resizeTextForBestFit = true;
                t.resizeTextMinSize = 10;
                t.resizeTextMaxSize = wide ? 30 : 22;
                UiKit.Place(t.rectTransform, Vector2.zero, Vector2.one, new Vector2(4f, 2f), new Vector2(-4f, -2f));
                t.text = CatNames[i];
            }
            catBgs.Add(hi);
        }

        // tepa: daraja raqami (kichik uyada), sarlavha va daraja yozuvi
        var lv = UiKit.NewRect("LevelSlot", winRt);
        PlaceArea(lv, wLevel);
        levelNum = UiKit.NewText("Num", lv, 40, TextAnchor.MiddleCenter);
        levelNum.fontStyle = FontStyle.Bold;
        levelNum.color = new Color(0.20f, 0.38f, 0.14f, 1f);
        levelNum.resizeTextForBestFit = true;
        levelNum.resizeTextMinSize = 10;
        levelNum.resizeTextMaxSize = 40;
        UiKit.Place(levelNum.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

        var ta = UiKit.NewRect("TitleArea", winRt);
        PlaceArea(ta, wTitle);
        titleText = UiKit.NewText("Title", ta, 38, TextAnchor.LowerLeft);
        titleText.fontStyle = FontStyle.Bold;
        titleText.color = Ink;
        titleText.resizeTextForBestFit = true;
        titleText.resizeTextMinSize = 12;
        titleText.resizeTextMaxSize = 38;
        UiKit.Place(titleText.rectTransform, new Vector2(0f, 0.45f), Vector2.one, new Vector2(10f, 0f), new Vector2(-10f, -4f));
        levelText = UiKit.NewText("Level", ta, 28, TextAnchor.UpperLeft);
        levelText.color = new Color(0.25f, 0.45f, 0.15f, 1f);
        levelText.resizeTextForBestFit = true;
        levelText.resizeTextMinSize = 10;
        levelText.resizeTextMaxSize = 28;
        UiKit.Place(levelText.rectTransform, Vector2.zero, new Vector2(1f, 0.45f), new Vector2(10f, 4f), new Vector2(-10f, 0f));

        // rasmdagi «X» ustida yopish tugmasi
        SlotButton("Close", wClose, () => { open = false; popup.SetActive(false); });

        // o'ng: retseptlar kataklari (9 ustun, ko'p bo'lsa skroll)
        var gridBg = UiKit.NewImage("Grid", winRt, new Color(1f, 1f, 1f, 0f), null);   // sudrash uchun
        PlaceArea(gridBg.rectTransform, wGrid);
        var sr = gridBg.gameObject.AddComponent<ScrollRect>();
        gridVp = UiKit.NewRect("Viewport", gridBg.transform);
        UiKit.Place(gridVp, Vector2.zero, Vector2.one, new Vector2(14f, 14f), new Vector2(-14f, -14f));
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
        UiKit.Place(panelRt, Vector2.zero, Vector2.one, new Vector2(leftOffset, bottomOffset), new Vector2(-rightOffset, -topOffset));
        ApplyFrame();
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

    // ---------- yasash oynasi: ui_craft_popup rasmi (joylar rasmga nisbatan, 0..1) ----------
    [Header("Yasash oynasi rasmi (ui_craft_popup, 0..1)")]
    public Rect pFrame = new Rect(0.0372f, 0.0410f, 0.9249f, 0.9180f);
    public Rect pNeedHead = new Rect(0.0997f, 0.7870f, 0.2686f, 0.0741f);
    public Rect pNeed = new Rect(0.0893f, 0.2857f, 0.2879f, 0.4894f);
    public Rect pMid = new Rect(0.4442f, 0.2857f, 0.1124f, 0.5886f);
    public Rect pResHead = new Rect(0.6332f, 0.7870f, 0.2679f, 0.0741f);
    public Rect pResult = new Rect(0.6235f, 0.2857f, 0.2872f, 0.4894f);
    public Rect pClose = new Rect(0.1287f, 0.1058f, 0.2061f, 0.0741f);
    public Rect pMinus = new Rect(0.4062f, 0.1058f, 0.0394f, 0.0741f);
    public Rect pQty = new Rect(0.4643f, 0.1058f, 0.0714f, 0.0741f);
    public Rect pPlus = new Rect(0.5543f, 0.1058f, 0.0394f, 0.0741f);
    public Rect pCraft = new Rect(0.6637f, 0.1058f, 0.2083f, 0.0741f);
    [Range(0.5f, 1f)] public float popupSize = 0.92f;   // ekranga nisbatan
    RectTransform popFrameRt, popWinRt;
    AspectRatioFitter popFit;
    Text qtyText, craftLabel;
    int qty = 1;

    RectTransform PArea(string n, Rect r)
    {
        var rt = UiKit.NewRect(n, popWinRt);
        PlaceArea(rt, r);
        return rt;
    }

    Text PlateText(Transform parent, string s, int size, Color c)
    {
        var t = UiKit.NewText("T", parent, size, TextAnchor.MiddleCenter);
        t.color = c;
        t.fontStyle = FontStyle.Bold;
        t.raycastTarget = false;
        t.resizeTextForBestFit = true;
        t.resizeTextMinSize = 10;
        t.resizeTextMaxSize = size;
        UiKit.Place(t.rectTransform, Vector2.zero, Vector2.one, new Vector2(8f, 2f), new Vector2(-8f, -2f));
        t.text = s;
        return t;
    }

    Button PButton(string n, Rect r, UnityEngine.Events.UnityAction act)
    {
        var img = UiKit.NewImage(n, popWinRt, new Color(1f, 1f, 1f, 0f), null);
        PlaceArea(img.rectTransform, r);
        var b = img.gameObject.AddComponent<Button>();
        b.targetGraphic = img;
        b.onClick.AddListener(act);
        return b;
    }

    void BuildPopup(Transform canvas)
    {
        var cream = new Color(0.95f, 0.9f, 0.8f, 1f);

        var dim = UiKit.NewImage("Popup", canvas, new Color(0f, 0f, 0f, 0.6f), null);
        popup = dim.gameObject;
        UiKit.Place(dim.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

        // oyna: yaxlit rasm, nisbati saqlanadi; shaffof hoshiya tashqarida qoladi
        var winSp = IconDatabase.Load("Icons/ui/ui_craft_popup") ?? IconDatabase.Load("Icons/ui_craft_popup");
        popFrameRt = UiKit.NewRect("Frame", dim.transform);
        popFit = popFrameRt.gameObject.AddComponent<AspectRatioFitter>();
        popFit.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
        float aspect = winSp != null ? winSp.rect.width / Mathf.Max(1f, winSp.rect.height) : 16f / 9f;
        popFit.aspectRatio = aspect * pFrame.width / Mathf.Max(0.01f, pFrame.height);
        var win = UiKit.NewImage("Window", popFrameRt, winSp != null ? Color.white : UiKit.PanelColor, winSp);
        popWinRt = win.rectTransform;
        ApplyAreas();

        // sarlavhalar taxtachalar ustida
        PlateText(PArea("NeedHead", pNeedHead), "Kerak:", 34, Ink);
        PlateText(PArea("ResHead", pResHead), "Natija:", 34, Ink);

        // chap: kerakli materiallar
        needRt = PArea("Need", pNeed);
        needRow = UiKit.NewRect("Row", needRt);
        UiKit.Place(needRow, Vector2.zero, Vector2.one, new Vector2(16f, 12f), new Vector2(-16f, -12f));
        var nl = needRow.gameObject.AddComponent<GridLayoutGroup>();
        nl.cellSize = new Vector2(130f, 180f);
        nl.spacing = new Vector2(12f, 12f);
        nl.childAlignment = TextAnchor.UpperCenter;
        needGrid = nl;

        // o'rta temir ustun: soat, vaqt va strelka
        midRt = PArea("Middle", pMid);
        var clock = UiKit.NewImage("Clock", midRt, cream, clockSp != null ? clockSp : UiKit.Circle);
        clock.preserveAspect = true;
        clock.raycastTarget = false;
        UiKit.Place(clock.rectTransform, new Vector2(0.15f, 0.66f), new Vector2(0.85f, 0.88f), Vector2.zero, Vector2.zero);
        timeText = UiKit.NewText("Time", midRt, 32, TextAnchor.MiddleCenter);
        timeText.fontStyle = FontStyle.Bold;
        timeText.color = cream;
        timeText.resizeTextForBestFit = true;
        timeText.resizeTextMinSize = 10;
        timeText.resizeTextMaxSize = 32;
        UiKit.Place(timeText.rectTransform, new Vector2(0.04f, 0.54f), new Vector2(0.96f, 0.65f), Vector2.zero, Vector2.zero);
        var arrowSp = IconDatabase.Load("Icons/ui_icon_arrow");
        if (arrowSp != null)
        {
            var arrow = UiKit.NewImage("Arrow", midRt, Color.white, arrowSp);
            arrow.preserveAspect = true;
            arrow.raycastTarget = false;
            UiKit.Place(arrow.rectTransform, new Vector2(0.12f, 0.34f), new Vector2(0.88f, 0.52f), Vector2.zero, Vector2.zero);
        }
        else
        {
            var arrow = UiKit.NewText("Arrow", midRt, 70, TextAnchor.MiddleCenter);
            arrow.color = cream;
            UiKit.Place(arrow.rectTransform, new Vector2(0f, 0.34f), new Vector2(1f, 0.52f), Vector2.zero, Vector2.zero);
            arrow.text = "→";
        }
        popupNote = UiKit.NewText("Note", midRt, 22, TextAnchor.MiddleCenter);
        popupNote.color = cream;
        popupNote.resizeTextForBestFit = true;
        popupNote.resizeTextMinSize = 10;
        popupNote.resizeTextMaxSize = 22;
        UiKit.Place(popupNote.rectTransform, new Vector2(0.04f, 0.04f), new Vector2(0.96f, 0.3f), Vector2.zero, Vector2.zero);

        // o'ng: natija (rasm, nomi, xususiyatlari)
        resultRt = PArea("Result", pResult);
        var iconHold = UiKit.NewRect("IconHold", resultRt);
        UiKit.Place(iconHold, new Vector2(0.03f, 0.55f), new Vector2(0.36f, 0.98f), Vector2.zero, Vector2.zero);
        var iconBg = UiKit.NewImage("IconBg", iconHold, UiKit.ItemBack, null);
        var ifit = iconBg.gameObject.AddComponent<AspectRatioFitter>();
        ifit.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
        ifit.aspectRatio = 1f;
        resIcon = UiKit.NewImage("Icon", iconBg.transform, Color.white, null);
        resIcon.preserveAspect = true;
        resIcon.raycastTarget = false;
        UiKit.Place(resIcon.rectTransform, Vector2.zero, Vector2.one, new Vector2(12f, 12f), new Vector2(-12f, -12f));
        resName = InkText("Name", resultRt, 36, TextAnchor.MiddleLeft);
        resName.fontStyle = FontStyle.Bold;
        resName.resizeTextForBestFit = true;
        resName.resizeTextMinSize = 12;
        resName.resizeTextMaxSize = 36;
        UiKit.Place(resName.rectTransform, new Vector2(0.39f, 0.55f), new Vector2(0.98f, 0.98f), Vector2.zero, Vector2.zero);
        resInfo = InkText("Info", resultRt, 28, TextAnchor.UpperLeft);
        resInfo.lineSpacing = 1.1f;
        resInfo.resizeTextForBestFit = true;
        resInfo.resizeTextMinSize = 12;
        resInfo.resizeTextMaxSize = 28;
        UiKit.Place(resInfo.rectTransform, new Vector2(0.03f, 0.02f), new Vector2(0.98f, 0.52f), Vector2.zero, Vector2.zero);

        // pastki qator: Yopish | − son + | Yasash
        PlateText(PButton("Close", pClose, () => popup.SetActive(false)).transform, "Yopish", 36, cream);
        PButton("Minus", pMinus, () => { qty = Mathf.Max(1, qty - 1); UpdatePopup(Counts()); });
        PButton("Plus", pPlus, () => { qty++; UpdatePopup(Counts()); });
        qtyText = PlateText(PArea("Qty", pQty), "1", 36, cream);
        craftBtn = PButton("Craft", pCraft, OnAction);
        craftLabel = PlateText(craftBtn.transform, "Yasash", 36, cream);
    }

    // yasash oynasi ekranga sig'adi, ramka shaffof hoshiyasiz to'ldiradi
    void ApplyAreas()
    {
        if (popFrameRt == null || popWinRt == null || pFrame.width <= 0f || pFrame.height <= 0f) return;
        float m = (1f - popupSize) * 0.5f;
        UiKit.Place(popFrameRt, new Vector2(m, m), new Vector2(1f - m, 1f - m), Vector2.zero, Vector2.zero);
        popWinRt.anchorMin = new Vector2(-pFrame.x / pFrame.width, -pFrame.y / pFrame.height);
        popWinRt.anchorMax = new Vector2((1f - pFrame.x) / pFrame.width, (1f - pFrame.y) / pFrame.height);
        popWinRt.offsetMin = Vector2.zero;
        popWinRt.offsetMax = Vector2.zero;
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
        qty = 1;
        popup.SetActive(true);
        UpdatePopup(Counts());
    }

    void IngCell(Sprite sp, string name, string countText, Color col)
    {
        var cell = UiKit.NewRect("Ing", needRow);
        var bg = UiKit.NewImage("Bg", cell, UiKit.ItemBack, null);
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

        // son: 1 dan material yetadigan maksimal songacha
        int maxQ = Mathf.Max(1, MaxCraftTimes(r));
        qty = Mathf.Clamp(qty, 1, maxQ);
        if (qtyText != null) qtyText.text = qty.ToString();

        for (int i = needRow.childCount - 1; i >= 0; i--) Destroy(needRow.GetChild(i).gameObject);
        foreach (var ing in r.ingredients)
        {
            int have = Have(ing, counts);
            int needN = ing.amount * qty;
            var sp = IconDatabase.Item(ing.isTag ? TagIcon(ing.key) : ing.key);
            IngCell(sp, IngName(ing), have + "/" + needN, have >= needN ? Good : Bad);
        }
        foreach (var n in r.needs)
        {
            bool ok = NeedOk(n);
            IngCell(IconDatabase.Item(NeedIcon(n)), NeedName(n), ok ? "bor" : "kerak", ok ? Good : Bad);
        }

        timeText.text = FormatTime(r.time * qty);
        resIcon.sprite = IconDatabase.Item(res.id);
        resIcon.enabled = resIcon.sprite != null;
        resName.text = res.name + " x" + r.count * qty;
        string info = Stats(res);
        if (!IsUnlocked(r)) info += (info.Length > 0 ? "\n\n" : "") + "<color=#B02E1F>" + LockReason(r) + "</color>";
        resInfo.text = info;
        bool can = IsUnlocked(r) && CanCraft(r, counts) && MaxCraftTimes(r) >= qty;
        craftBtn.interactable = can;
        if (craftLabel != null) craftLabel.color = can ? new Color(0.95f, 0.9f, 0.8f, 1f) : new Color(0.6f, 0.58f, 0.52f, 1f);
    }

    void Rebuild()
    {
        for (int i = grid.childCount - 1; i >= 0; i--) Destroy(grid.GetChild(i).gameObject);
        for (int i = 0; i < catBgs.Count; i++)
            catBgs[i].color = new Color(1f, 0.85f, 0.45f, i == cat ? 0.32f : 0f);
        titleText.text = "Ustaxona: " + CatNames[cat];
        levelText.text = Level + "-darajali omon qoluvchi";
        levelNum.text = Level.ToString();

        var counts = Counts();
        int shown = 0;
        bool mixed = cat == 0 || CatIds[cat] == "bp";   // aralash ro'yxatlar: osonidan qiyiniga
        foreach (var r in mixed ? RecipeDatabase.ByOrder : RecipeDatabase.All)
        {
            var res = ItemDatabase.Get(r.result);
            if (res == null) continue;
            if (CatIds[cat] == "bp") { if (string.IsNullOrEmpty(r.unlock)) continue; }   // faqat chizma bilan ochiladiganlar
            else if (cat != 0 && (r.cat.Length > 0 ? r.cat : CatOf(res)) != CatIds[cat]) continue;
            bool unl = IsUnlocked(r);
            if (!unl && CatIds[cat] != "bp") continue;     // topilmagan chizma faqat «Chizmalar» bo'limida (qulf bilan) ko'rinadi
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
        if (r != null)
        {
            if (qty > 1) CraftTimes(r, qty);
            else Craft(r);
        }
        qty = 1;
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