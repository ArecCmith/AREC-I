using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UI;

// Inventar oynasi (ui_inventory_window rasmi):
// chapda toifalar, "Hammasini tashlash", yuk; katta katak oyna; sahifalash.
// O'ngda tanlangan narsa: nomi, ma'lumot, amallar, oddiy retseptlar (olovda), ta'mir;
// pastda "Qadash" va "Tashlash". Ikkalasi ham miqdor oynasini (ui_amount_window) ochadi.
public class InventoryPanel : MonoBehaviour
{
    public Inventory inventory;
    public SurvivalStats stats;
    public CraftingSystem crafting;
    public GroundSystem ground;
    public SpoilageSystem spoilage;
    public QuickSlots quick;
    public CitySystem city;

    [Header("Oyna ko'rinishi")]
    public float topOffset = 110f;
    public float bottomOffset = 140f;
    public float leftOffset = 0f;     // chap chetdan ichkariga
    public float rightOffset = 0f;    // o'ng chetdan ichkariga
    public int columns = 7;
    public int rows = 3;
    public Color gridLine = new Color(0.35f, 0.25f, 0.15f, 0.45f);

    [Header("Uyalar (ui_inventory_window rasmiga nisbatan, 0..1)")]
    public Rect[] tabAreas =
    {
        new Rect(0.0952f, 0.7923f, 0.0402f, 0.0714f),
        new Rect(0.1548f, 0.7923f, 0.0402f, 0.0714f),
        new Rect(0.2150f, 0.7923f, 0.0402f, 0.0714f),
        new Rect(0.2753f, 0.7923f, 0.0402f, 0.0714f),
        new Rect(0.3356f, 0.7923f, 0.0402f, 0.0714f),
    };
    public Rect dropAllArea = new Rect(0.3951f, 0.7817f, 0.1280f, 0.0847f);
    public Rect weightArea = new Rect(0.5372f, 0.8003f, 0.0647f, 0.0489f);
    public Rect gridArea = new Rect(0.0818f, 0.2421f, 0.5275f, 0.4696f);
    public Rect prevArea = new Rect(0.2470f, 0.1190f, 0.0335f, 0.0582f);
    public Rect pageArea = new Rect(0.2999f, 0.1230f, 0.0923f, 0.0503f);
    public Rect nextArea = new Rect(0.4107f, 0.1177f, 0.0335f, 0.0595f);
    public Rect titleArea = new Rect(0.6734f, 0.7751f, 0.1897f, 0.0992f);
    public Rect closeArea = new Rect(0.8690f, 0.7963f, 0.0357f, 0.0635f);
    public Rect infoArea = new Rect(0.6771f, 0.6296f, 0.2381f, 0.1376f);
    public Rect lowerArea = new Rect(0.6734f, 0.2275f, 0.2433f, 0.3915f);
    public Rect equipArea = new Rect(0.6734f, 0.2275f, 0.2433f, 0.5397f);
    public Rect pinArea = new Rect(0.6607f, 0.1005f, 0.1265f, 0.0794f);
    public Rect dropArea = new Rect(0.8021f, 0.1005f, 0.1265f, 0.0794f);

    [Header("Miqdor oynasi (ui_amount_window rasmiga nisbatan, 0..1)")]
    public Rect amTitleArea = new Rect(0.3317f, 0.8153f, 0.3366f, 0.0881f);
    public Rect amCloseArea = new Rect(0.8572f, 0.7401f, 0.0447f, 0.0795f);
    public Rect amPaperArea = new Rect(0.1065f, 0.3565f, 0.7869f, 0.3409f);
    public float[] amStepX = { 0.0994f, 0.2358f, 0.3722f, 0.5078f, 0.6442f, 0.7798f };
    public Rect amStepArea = new Rect(0f, 0.2188f, 0.1194f, 0.0952f);   // x amStepX dan olinadi
    public Rect amOkArea = new Rect(0.3849f, 0.0668f, 0.2301f, 0.1136f);

    static readonly string[] TabNames = { "Hammasi", "Ovqat", "Dori", "Jihoz", "Boshqa" };
    static readonly string[] TabIcons = { "all", "food", "pills", "wear", "other" };
    static readonly string[][] TabTypes =
    {
        null,
        new[] { "food", "drink" },
        new[] { "med" },
        new[] { "weapon", "ammo", "armor" },
        new[] { "misc", "building" }
    };
    static readonly int[] Steps = { -10, -5, -1, 1, 5, 10 };
    static readonly Color Ink = new Color(0.22f, 0.16f, 0.10f, 1f);
    static readonly Color Cream = new Color(0.95f, 0.9f, 0.8f, 1f);
    static readonly Color Gold = new Color(1f, 0.85f, 0.45f, 1f);
    static readonly Color SelTint = new Color(1f, 0.85f, 0.4f, 0.35f);

    GameObject root;
    RectTransform panelRt, win, content, gridVp;
    GridLayoutGroup gridLayout;
    Sprite cardSp, btnGreenSp, btnLightSp, lockSp;
    readonly List<Image> tabBgs = new List<Image>();
    readonly List<RectTransform> tabRts = new List<RectTransform>();
    RectTransform dropAllRt, weightRt, prevRt, pageRt, nextRt, titleRt, closeRt, infoRt, equipRt, pinRt, dropRt;
    Text weightText, pageText, detailName, pinText, dropText;
    int tab, page;
    string selectedId;
    string lastSig;

    // Narsa haqidagi ma'lumot va amallar ustuni. Inventarda ham, qidiruv oynasida ham shu ishlatiladi.
    public class DetailView
    {
        public RectTransform rt;
        public bool onGround;       // true: yerdagi narsa (qidiruv oynasi)
        public ItemDef item;
        internal Text info, actionText, salvageText, mergeText, cookCountText, cookLabel, repairLabel;
        internal RectTransform actionRow, cookRow, cookBtnRow, repairRow, repairBtnRow;
        internal readonly List<RectTransform> recipeRows = new List<RectTransform>();
        internal readonly List<RecipeDef> recipes = new List<RecipeDef>();
        // tanlangan retseptdagi sonlar: surgich surilganda yangilanadi
        internal readonly List<Text> needTexts = new List<Text>();
        internal readonly List<Vector2Int> needNums = new List<Vector2Int>();     // x: bor, y: bittasiga kerak
        internal Text resultText;
        internal LayoutElement repairLE;
        internal ScrollRect scroll;
        internal string shownId;
        internal Image takeBg, actionBg, salvageBg, mergeBg;
        internal Slider cookSlider;
        internal int recipeSel;
        public int RecipeSel { get { return recipeSel; } }
    }
    enum Act { Use, Salvage, Merge, Cook, Repair }
    DetailView view;
    string pendingEquip;        // kiyim uyasi bosildi: ikkinchi bosish kutilmoqda
    float pendingEquipAt;

    // ta'mir materiali: orqa fonsiz rasm, ostida alohida qora son
    // fonsiz katak: yirik rasm, tagida qora son (ta'mir materiali va retsept tarkibi)
    Text RepairCell(Transform parent, string iconId, string caption)
    {
        var cell = UiKit.NewRect("Need", parent);
        var sp = IconDatabase.Item(iconId);
        var ic = UiKit.NewImage("Icon", cell, Color.white, sp);
        ic.preserveAspect = true;
        ic.raycastTarget = false;
        ic.enabled = sp != null;
        UiKit.Place(ic.rectTransform, new Vector2(0f, 0.28f), Vector2.one, Vector2.zero, Vector2.zero);
        if (sp == null)
        {
            var d = ItemDatabase.Get(iconId);
            var nt = Label("Name", cell, 14, Ink, TextAnchor.MiddleCenter);
            UiKit.Place(nt.rectTransform, new Vector2(0f, 0.28f), Vector2.one, Vector2.zero, Vector2.zero);
            nt.text = d != null ? d.name : iconId;
        }
        var t = Label("Count", cell, 22, Ink, TextAnchor.MiddleCenter);
        t.fontStyle = FontStyle.Bold;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        UiKit.Place(t.rectTransform, Vector2.zero, new Vector2(1f, 0.25f), Vector2.zero, Vector2.zero);
        t.text = caption;
        return t;
    }

    // retsept qatoridagi katak: kengligi ta'mirdagidek, joy yetmasa torayadi
    Text RecipeCell(Transform row, string iconId, string caption)
    {
        var t = RepairCell(row, iconId, caption);
        var le = t.transform.parent.gameObject.AddComponent<LayoutElement>();
        le.preferredWidth = repairCell.x;
        le.minWidth = 48f;
        return t;
    }
    public Vector2 repairCell = new Vector2(84f, 100f);   // ta'mir materiali katagi

    // jihozlar (narsa tanlanmaganda)
    Image avatarImg;
    static readonly string[] EquipNames = { "Kostyum", "Zirh", "Sumka", "Niqob", "Chiroq", "Transport" };
    readonly Image[] eqIcons = new Image[Inventory.EquipSlots.Length];
    readonly string[] eqIds = new string[Inventory.EquipSlots.Length];

    // miqdor oynasi
    GameObject amRoot;
    RectTransform amWin, amTitleRt, amCloseRt, amPaperRt, amOkRt;
    readonly RectTransform[] amStepRts = new RectTransform[6];
    Text amTitle, amValueText, amOkText;
    Slider amSlider;
    bool amPin;          // true: qadash, false: tashlash
    string amId;

    void Start()
    {
        if (inventory == null)
        {
            Debug.LogError("InventoryPanel: Inventory ulanmagan");
            enabled = false;
            return;
        }
        Build();
        root.SetActive(false);
    }

    // ---------- matnlar ----------

    static Color TypeColor(string type)
    {
        switch (type)
        {
            case "food": return new Color(0.95f, 0.6f, 0.2f);
            case "drink": return new Color(0.3f, 0.6f, 0.95f);
            case "med": return new Color(0.9f, 0.3f, 0.3f);
            case "weapon": return new Color(0.55f, 0.55f, 0.55f);
            case "ammo": return new Color(0.95f, 0.85f, 0.3f);
            case "armor": return new Color(0.6f, 0.45f, 0.3f);
            default: return new Color(0.65f, 0.5f, 0.85f);
        }
    }

    static string ActionLabel(ItemDef d, bool equipped)
    {
        switch (d.type)
        {
            case "food": return "Yeyish";
            case "drink": return "Ichish";
            case "med": return "Davolash";
            case "weapon": return "";
            case "armor": return equipped ? "Yechish" : "Kiyish";
            default:
                if (TagOf(d, "xp") != null) return "O'qish";
                if (d.tags != null && d.tags.Contains("corpse")) return "Maydalash";
                if (d.tags != null && d.tags.Contains("plate")) return "Albomga qo'yish";
                return d.tags != null && d.tags.Contains("wood") ? "Yoqish (5 ta)" : "";
        }
    }

    static string Num(float v) { return v.ToString("0.#"); }
    static string TagOf(ItemDef d, string key)
    {
        if (d == null || string.IsNullOrEmpty(d.tags)) return null;
        foreach (var t in d.tags.Split(';'))
        {
            string s = t.Trim();
            if (s.StartsWith(key + "=")) return s.Substring(key.Length + 1);
        }
        return null;
    }
    static string TagVal(ItemDef d, string key) { return TagOf(d, key); }

    string Info(ItemDef d, bool onGround)
    {
        var sb = new StringBuilder();
        int n = onGround ? ground.CountHere(d.id) : inventory.Count(d.id);
        sb.Append("Soni: " + n + "\nOg'irligi: " + Num(d.weight * n) + " kg\n");
        switch (d.type)
        {
            case "food":
            case "drink":
            case "med":
                if (d.food > 0f) sb.Append("Ovqat +" + Num(d.food) + "  ");
                if (d.water > 0f) sb.Append("Suv +" + Num(d.water) + "  ");
                if (d.health > 0f) sb.Append("Sog'liq +" + Num(d.health));
                if (d.health < 0f) sb.Append("<color=#B02E1F>Sog'liq " + Num(d.health) + "</color>");
                sb.Append("\n");
                break;
            case "weapon":
                sb.Append("Zarar: " + Num(d.dmgMin) + "-" + Num(d.dmgMax) + "   Masofa: " + Mathf.Max(1, d.range) + "   Ochko: " + Mathf.Max(1, d.ap) + "\n");
                if (!string.IsNullOrEmpty(d.ammo))
                {
                    var a = ItemDatabase.Get(d.ammo);
                    sb.Append("O'q: " + (a != null ? a.name : d.ammo) + " (" + inventory.Count(d.ammo) + " ta)\n");
                }
                break;
            case "armor":
                {
                    int si = System.Array.IndexOf(Inventory.EquipSlots, Inventory.SlotOf(d));
                    if (si >= 0) sb.Append("Uya: " + EquipNames[si] + "\n");
                    float sh = Inventory.ShieldOf(d);
                    string sl = Inventory.SlotOf(d);
                    if (sh > 0f && sl == "armor") sb.Append("Qalqon: " + Mathf.CeilToInt(inventory.ArmorLeft(d.id)) + " / " + Mathf.RoundToInt(sh) + "\n");
                    else if (sh > 0f && sl == "suit") sb.Append("Qalqon: " + Mathf.CeilToInt(inventory.SuitMax(d.id)) + " / " + Mathf.RoundToInt(sh) + "\n");
                    string carry = TagOf(d, "carry"), rp = TagOf(d, "radprot");
                    if (carry != null) sb.Append("Yuk +" + carry + " kg\n");
                    if (rp != null) sb.Append("Radiatsiyadan himoya: soatiga -" + rp + "\n");
                    string flt = TagOf(d, "filter");
                    if (flt != null)
                    {
                        var fd = ItemDatabase.Get(flt);
                        sb.Append((fd != null ? fd.name : flt) + " kerak (sizda " + inventory.Count(flt) + " ta)\n");
                    }
                    if (TagOf(d, "charges") != null) sb.Append("Zaryad: " + inventory.LampCharges(d.id) + " / " + TagOf(d, "charges") + "\n");
                    string spd = TagOf(d, "speed");
                    if (spd != null) sb.Append("Tezlik: soatiga " + spd + " km\n");
                    string fuel = TagOf(d, "fuel"), f100 = TagOf(d, "fuel100");
                    if (fuel != null && f100 != null)
                    {
                        var fd = ItemDatabase.Get(fuel);
                        sb.Append("Yoqilg'i: 100 km ga " + f100 + " l " + (fd != null ? fd.name.ToLower() : fuel) + "\n");
                    }
                    if (d.tags != null && d.tags.Contains("fly")) sb.Append("Okean ustidan ucha oladi\n");
                    break;
                }
            default:
                string xp = TagOf(d, "xp");
                if (xp != null) sb.Append("O'qilsa: tajriba +" + xp + "\n");
                break;
        }
        int md = Inventory.MaxDur(d);
        if (md > 0) sb.Append("Chidamlilik: " + inventory.CurrentDur(d.id) + " / " + md + "\n");
        if (d.rad != 0f) sb.Append("Radiatsiya " + (d.rad > 0f ? "+" : "") + Num(d.rad) + "\n");
        float left = spoilage == null ? -1f : onGround ? spoilage.GroundLeft(ground.travel.PlayerCell, d.id) : spoilage.InventoryLeft(d.id);
        if (left >= 0f) sb.Append("Aynishiga: " + left.ToString("0.0") + " kun\n");
        if (onGround)
        {
            int inBag = inventory.Count(d.id);
            if (inBag > 0) sb.Append("Inventarda: " + inBag + " ta\n");
            return sb.ToString().TrimEnd('\n');
        }
        if (inventory.IsEquipped(d.id)) sb.Append("Kiyilgan\n");
        int pin = inventory.Pinned(d.id);
        if (pin >= 0) sb.Append("Qadalgan: " + pin + " ta qoladi\n");
        return sb.ToString().TrimEnd('\n');
    }

    bool InTab(ItemDef d)
    {
        var types = TabTypes[tab];
        if (types == null) return true;
        foreach (var t in types) if (d.type == t) return true;
        return false;
    }

    // ---------- yordamchilar ----------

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

    static RectTransform Click(string n, Transform parent, UnityEngine.Events.UnityAction act)
    {
        var img = UiKit.NewImage(n, parent, new Color(0f, 0f, 0f, 0f), null);   // ko'rinmas, lekin bosiladi
        var b = img.gameObject.AddComponent<Button>();
        b.targetGraphic = img;
        b.onClick.AddListener(act);
        return img.rectTransform;
    }

    static Text ClickLabel(RectTransform rt, string text, int size, Color col)
    {
        var t = Label("Label", rt, size, col, TextAnchor.MiddleCenter);
        t.fontStyle = FontStyle.Bold;
        t.resizeTextForBestFit = true;
        t.resizeTextMinSize = 12;
        t.resizeTextMaxSize = size;
        t.verticalOverflow = VerticalWrapMode.Truncate;
        UiKit.Place(t.rectTransform, Vector2.zero, Vector2.one, new Vector2(6f, 2f), new Vector2(-6f, -2f));
        t.text = text;
        return t;
    }

    // yashil tugma (o'ng pastki qismdagi amallar)
    Text GreenBtn(Transform parent, string label, UnityEngine.Events.UnityAction act, out Image b)
    {
        var t = UiKit.MakeButton(parent, label, act, 26, out b);
        var normal = btnLightSp != null ? btnLightSp : btnGreenSp;
        if (normal != null)
        {
            b.sprite = normal;
            b.color = Color.white;
            if (normal.border != Vector4.zero) b.type = Image.Type.Sliced;
            t.color = Ink;
        }
        if (btnGreenSp != null)   // yashil faqat bosilgan paytda
        {
            var bb = b.GetComponent<Button>();
            bb.transition = Selectable.Transition.SpriteSwap;
            var ss = bb.spriteState;
            ss.pressedSprite = btnGreenSp;
            bb.spriteState = ss;
        }
        t.fontStyle = FontStyle.Bold;
        t.resizeTextForBestFit = true;
        t.resizeTextMinSize = 12;
        t.resizeTextMaxSize = 26;
        var le = b.gameObject.AddComponent<LayoutElement>();
        le.flexibleWidth = 1f;
        le.preferredWidth = 1f;   // rasm o'lchami qatorni egallab olmasin
        le.minWidth = 0f;
        return t;
    }

    static RectTransform Row(string n, Transform parent, float h)
    {
        var rt = UiKit.NewRect(n, parent);
        var le = rt.gameObject.AddComponent<LayoutElement>();
        le.preferredHeight = h;
        le.minHeight = h;
        le.flexibleHeight = 0f;   // bo'sh joy bo'lsa ham qator cho'zilmaydi
        var hl = rt.gameObject.AddComponent<HorizontalLayoutGroup>();
        hl.spacing = 8f;
        hl.childAlignment = TextAnchor.MiddleCenter;
        hl.childControlWidth = true;
        hl.childControlHeight = true;
        hl.childForceExpandWidth = false;
        hl.childForceExpandHeight = true;
        return rt;
    }

    // Surgich: temir ramkali o'yiq, cho'g' rangli to'lgan qismi va jez murvat (Resources/Menu/ui_slider_*)
    static Slider MakeSlider(Transform parent)
    {
        // butun balandlik bo'yicha bosiladi, barmoq bilan surish oson bo'ladi
        var hit = UiKit.NewImage("Slider", parent, new Color(0f, 0f, 0f, 0.001f), null);
        var rt = hit.rectTransform;
        var s = hit.gameObject.AddComponent<Slider>();
        s.transition = Selectable.Transition.None;

        var railSp = SliderPart("ui_slider_rail", 17f);
        var rail = UiKit.NewImage("Track", rt, railSp != null ? Color.white : new Color(0.22f, 0.16f, 0.10f, 0.8f), railSp);
        rail.raycastTarget = false;
        if (railSp != null) rail.type = Image.Type.Sliced;
        UiKit.Place(rail.rectTransform, new Vector2(0f, 0.5f), new Vector2(1f, 0.5f), new Vector2(0f, -17f), new Vector2(0f, 17f));

        var fillArea = UiKit.NewRect("FillArea", rail.transform);
        UiKit.Place(fillArea, Vector2.zero, Vector2.one, new Vector2(9f, 9f), new Vector2(-9f, -9f));
        var fillSp = SliderPart("ui_slider_fill", 0f);
        var fill = UiKit.NewImage("Fill", fillArea, fillSp != null ? Color.white : new Color(0.85f, 0.42f, 0.13f, 1f), fillSp);
        fill.raycastTarget = false;
        UiKit.Place(fill.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

        var handleArea = UiKit.NewRect("HandleArea", rt);
        UiKit.Place(handleArea, Vector2.zero, Vector2.one, new Vector2(24f, 0f), new Vector2(-24f, 0f));
        // Slider tutqichni bo'yiga cho'zadi, shuning uchun murvat uning ichida o'zgarmas o'lchamda turadi
        var handle = UiKit.NewRect("Handle", handleArea);
        handle.sizeDelta = new Vector2(48f, 0f);
        var knobSp = SliderPart("ui_slider_knob", 0f);
        var knob = UiKit.NewImage("Knob", handle, knobSp != null ? Color.white : Gold, knobSp != null ? knobSp : UiKit.Circle);
        knob.raycastTarget = false;
        UiKit.PlaceFixed(knob.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(48f, 48f));

        s.fillRect = fill.rectTransform;
        s.handleRect = handle;
        s.targetGraphic = knob;
        s.direction = Slider.Direction.LeftToRight;
        s.wholeNumbers = true;
        return s;
    }

    static Sprite SliderPart(string name, float edge)
    {
        var tex = Resources.Load<Texture2D>("Menu/" + name);
        if (tex == null) { Debug.LogWarning("Rasm topilmadi: Assets/Resources/Menu/" + name); return null; }
        return Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f, 0,
                             SpriteMeshType.FullRect, new Vector4(edge, edge, edge, edge));
    }

    // ---------- qurish ----------

    void Build()
    {
        var winSp = IconDatabase.Load("Icons/ui/ui_inventory_window") ?? IconDatabase.Load("Icons/ui_inventory_window");
        LoadSprites();
        lockSp = IconDatabase.Load("Icons/ui_icon_lock");
        var closeSp = IconDatabase.Load("Icons/ui_icon_close");
        var arrowSp = IconDatabase.Load("Icons/ui_icon_arrow");

        var canvas = UiKit.MakeCanvas("InventoryUI", 20);
        // eski fon yo'q: panel shaffof, faqat ortidagi xaritani bosishdan himoya qiladi
        var panel = UiKit.NewImage("InventoryPanel", canvas.transform, new Color(0f, 0f, 0f, 0f), null);
        root = panel.gameObject;
        panelRt = panel.rectTransform;
        ApplyPanel();

        var holder = UiKit.NewRect("Holder", panel.transform);
        UiKit.Place(holder, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        var frame = UiKit.NewImage("Window", holder, winSp != null ? Color.white : new Color(0.2f, 0.15f, 0.1f), winSp);
        win = frame.rectTransform;
        UiKit.Place(win, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        // oyna butun ekranga cho'ziladi (nisbat saqlanmaydi)

        // toifalar
        for (int i = 0; i < TabNames.Length; i++)
        {
            int idx = i;
            var rt = Click("Tab" + i, win, () => { tab = idx; page = 0; lastSig = null; });
            var img = rt.GetComponent<Image>();
            var ic = IconDatabase.Load("Icons/ui_cat_" + TabIcons[i]);
            if (ic != null)
            {
                var icon = UiKit.NewImage("Icon", rt, Color.white, ic);
                icon.raycastTarget = false;
                icon.preserveAspect = true;
                UiKit.Place(icon.rectTransform, new Vector2(0.12f, 0.12f), new Vector2(0.88f, 0.88f), Vector2.zero, Vector2.zero);
            }
            else ClickLabel(rt, TabNames[i], 14, Ink);
            tabBgs.Add(img);
            tabRts.Add(rt);
        }
        dropAllRt = Click("DropAll", win, OnDropAll);
        ClickLabel(dropAllRt, "Hammasini\ntashlash", 22, Cream);
        weightRt = UiKit.NewRect("Weight", win);
        weightText = Label("T", weightRt, 22, Cream, TextAnchor.MiddleCenter);
        weightText.fontStyle = FontStyle.Bold;
        weightText.horizontalOverflow = HorizontalWrapMode.Overflow;
        UiKit.Place(weightText.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

        // katak oyna
        gridVp = UiKit.NewRect("Grid", win);
        gridVp.gameObject.AddComponent<RectMask2D>();
        content = UiKit.NewRect("Content", gridVp);
        content.anchorMin = new Vector2(0f, 1f);
        content.anchorMax = new Vector2(1f, 1f);
        content.pivot = new Vector2(0.5f, 1f);
        content.offsetMin = Vector2.zero;
        content.offsetMax = Vector2.zero;
        gridLayout = content.gameObject.AddComponent<GridLayoutGroup>();
        gridLayout.cellSize = new Vector2(120f, 120f);
        gridLayout.spacing = Vector2.zero;
        gridLayout.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
        gridLayout.constraintCount = columns;
        gridLayout.childAlignment = TextAnchor.UpperLeft;   // chap yuqoridan boshlab
        gridLayout.startCorner = GridLayoutGroup.Corner.UpperLeft;
        content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        // sahifalash
        prevRt = Arrow("Prev", arrowSp, true, () => { page--; lastSig = null; });
        nextRt = Arrow("Next", arrowSp, false, () => { page++; lastSig = null; });
        pageRt = UiKit.NewRect("Page", win);
        pageText = Label("T", pageRt, 24, Ink, TextAnchor.MiddleCenter);
        pageText.fontStyle = FontStyle.Bold;
        pageText.horizontalOverflow = HorizontalWrapMode.Overflow;
        UiKit.Place(pageText.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

        // o'ng: sarlavha va yopish
        titleRt = UiKit.NewRect("Title", win);
        detailName = Label("T", titleRt, 30, Ink, TextAnchor.MiddleLeft);
        detailName.fontStyle = FontStyle.Bold;
        detailName.resizeTextForBestFit = true;
        detailName.resizeTextMinSize = 16;
        detailName.resizeTextMaxSize = 30;
        detailName.verticalOverflow = VerticalWrapMode.Truncate;
        UiKit.Place(detailName.rectTransform, Vector2.zero, Vector2.one, new Vector2(10f, 0f), new Vector2(-4f, 0f));
        closeRt = Click("Close", win, () => inventory.Close());
        if (closeSp != null)
        {
            var x = UiKit.NewImage("Icon", closeRt, Ink, closeSp);
            x.raycastTarget = false;
            x.preserveAspect = true;
            UiKit.Place(x.rectTransform, new Vector2(0.18f, 0.18f), new Vector2(0.82f, 0.82f), Vector2.zero, Vector2.zero);
        }
        else ClickLabel(closeRt, "X", 30, Ink);

        // o'ng: ma'lumot va amallar ustuni
        view = MakeView(win, false);
        infoRt = view.rt;

        // jihozlar (narsa tanlanmaganda)
        equipRt = UiKit.NewRect("Equipment", win);
        avatarImg = UiKit.NewImage("Avatar", equipRt, Color.white, null);
        avatarImg.preserveAspect = true;
        avatarImg.raycastTarget = false;
        UiKit.Place(avatarImg.rectTransform, new Vector2(0.25f, 0.02f), new Vector2(0.75f, 0.98f), Vector2.zero, Vector2.zero);
        for (int i = 0; i < EquipNames.Length; i++)
        {
            bool right = i >= 3;
            int row = i % 3;
            float y1 = 0.98f - row * 0.33f;
            EquipSlot(equipRt, i, new Vector2(right ? 0.76f : 0.02f, y1 - 0.3f), new Vector2(right ? 0.98f : 0.24f, y1), EquipNames[i]);
        }

        // pastki tugmalar
        pinRt = Click("Pin", win, () => OpenAmount(true));
        pinText = ClickLabel(pinRt, "Qadash", 28, Cream);
        dropRt = Click("Drop", win, OnDropBtn);
        dropText = ClickLabel(dropRt, "Tashlash", 28, Cream);

        BuildAmount(canvas.transform);
        ApplyAreas();
    }

    void LoadSprites()
    {
        if (cardSp == null) cardSp = IconDatabase.Load("Icons/ui_card");
        if (btnGreenSp == null) btnGreenSp = IconDatabase.Load("Icons/ui_btn_green");
        if (btnLightSp == null) btnLightSp = IconDatabase.Load("Icons/ui_btn_light");
    }

    // ma'lumot, amallar, oddiy retseptlar va ta'mir ustunini yasaydi (joyini chaqirgan oyna beradi)
    public DetailView MakeView(Transform parent, bool onGround)
    {
        LoadSprites();
        var v = new DetailView { onGround = onGround };
        Image btnBg;
        // o'ng: ma'lumot (aylantirsa bo'ladi)
        var infoRt = UiKit.NewRect("Info", parent);
        v.rt = infoRt;
        var isr = infoRt.gameObject.AddComponent<ScrollRect>();
        var ivp = UiKit.NewImage("Viewport", infoRt, new Color(0f, 0f, 0f, 0.001f), null);
        UiKit.Place(ivp.rectTransform, Vector2.zero, Vector2.one, new Vector2(6f, 4f), new Vector2(-6f, -4f));
        ivp.gameObject.AddComponent<RectMask2D>();
        // aylanadigan ustun: ma'lumot, ostida amallar va ta'mir (ketma-ket)
        var infoContent = UiKit.NewRect("Content", ivp.transform);
        infoContent.anchorMin = new Vector2(0f, 1f);
        infoContent.anchorMax = new Vector2(1f, 1f);
        infoContent.pivot = new Vector2(0.5f, 1f);
        infoContent.offsetMin = Vector2.zero;
        infoContent.offsetMax = Vector2.zero;
        var icl = infoContent.gameObject.AddComponent<VerticalLayoutGroup>();
        icl.spacing = 10f;
        icl.childAlignment = TextAnchor.UpperCenter;
        icl.childControlWidth = true;
        icl.childControlHeight = true;
        icl.childForceExpandWidth = true;
        icl.childForceExpandHeight = false;
        infoContent.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        v.info = Label("Info", infoContent, 22, Ink, TextAnchor.UpperLeft);
        v.info.supportRichText = true;
        isr.viewport = ivp.rectTransform;
        isr.content = infoContent;
        isr.scrollSensitivity = 30f;   // aylantirish tezligi
        v.scroll = isr;
        isr.horizontal = false;
        isr.movementType = ScrollRect.MovementType.Clamped;

        // o'ng: pastki qism (amallar, retseptlar, ta'mir)
        var lowerRt = UiKit.NewRect("Lower", infoContent);
        var vl = lowerRt.gameObject.AddComponent<VerticalLayoutGroup>();
        vl.padding = new RectOffset(8, 8, 8, 8);
        vl.spacing = 8f;
        vl.childAlignment = TextAnchor.UpperCenter;
        vl.childControlWidth = true;
        vl.childControlHeight = true;
        vl.childForceExpandWidth = true;
        vl.childForceExpandHeight = false;

        v.actionRow = Row("Actions", lowerRt, 56f);
        if (onGround) GreenBtn(v.actionRow, "Olish", () => { if (v.item != null) ground.TakeItem(v.item.id); }, out v.takeBg);
        v.actionText = GreenBtn(v.actionRow, "", () => Press(v, Act.Use), out v.actionBg);
        v.salvageText = GreenBtn(v.actionRow, "Ajratish", () => Press(v, Act.Salvage), out v.salvageBg);
        v.mergeText = GreenBtn(v.actionRow, "Birlashtirish", () => Press(v, Act.Merge), out v.mergeBg);

        v.recipeRows.Add(Row("Recipe", lowerRt, repairCell.y));     // bitta narsaga bitta retsept

        v.cookRow = Row("Cook", lowerRt, 52f);
        v.cookSlider = MakeSlider(v.cookRow);
        var sle = v.cookSlider.gameObject.AddComponent<LayoutElement>();
        sle.flexibleWidth = 1.5f;
        sle.preferredWidth = 1f;
        v.cookSlider.onValueChanged.AddListener(x => ShowCook(v));
        v.cookCountText = Label("N", v.cookRow, 22, Ink, TextAnchor.MiddleCenter);
        v.cookCountText.fontStyle = FontStyle.Bold;
        v.cookCountText.gameObject.AddComponent<LayoutElement>().preferredWidth = 50f;
        v.cookBtnRow = Row("CookBtn", lowerRt, 52f);
        v.cookLabel = GreenBtn(v.cookBtnRow, "Pishirish", () => Press(v, Act.Cook), out btnBg);

        v.repairRow = UiKit.NewRect("RepairNeeds", lowerRt);
        v.repairLE = v.repairRow.gameObject.AddComponent<LayoutElement>();
        v.repairLE.flexibleHeight = 0f;
        var rg = v.repairRow.gameObject.AddComponent<GridLayoutGroup>();
        rg.cellSize = repairCell;
        rg.spacing = new Vector2(8f, 8f);
        rg.childAlignment = TextAnchor.UpperCenter;
        rg.constraint = GridLayoutGroup.Constraint.Flexible;
        v.repairBtnRow = Row("RepairBtn", lowerRt, 52f);
        v.repairLabel = GreenBtn(v.repairBtnRow, "Ta'mirlash", () => Press(v, Act.Repair), out btnBg);
        return v;
    }

    RectTransform Arrow(string n, Sprite arrowSp, bool flip, UnityEngine.Events.UnityAction act)
    {
        var rt = Click(n, win, act);
        if (arrowSp != null)
        {
            var img = UiKit.NewImage("Icon", rt, Ink, arrowSp);
            img.preserveAspect = true;
            img.raycastTarget = false;
            UiKit.Place(img.rectTransform, new Vector2(0.12f, 0.12f), new Vector2(0.88f, 0.88f), Vector2.zero, Vector2.zero);
            if (flip) img.rectTransform.localScale = new Vector3(-1f, 1f, 1f);
        }
        else ClickLabel(rt, flip ? "<" : ">", 30, Ink);
        return rt;
    }

    void EquipSlot(Transform parent, int idx, Vector2 aMin, Vector2 aMax, string caption)
    {
        var bg = UiKit.NewImage("Slot" + idx, parent, cardSp != null ? Color.white : UiKit.CardColor, cardSp);
        if (cardSp != null && cardSp.border != Vector4.zero) bg.type = Image.Type.Sliced;
        UiKit.Place(bg.rectTransform, aMin, aMax, Vector2.zero, Vector2.zero);
        var b = bg.gameObject.AddComponent<Button>();
        b.targetGraphic = bg;
        b.onClick.AddListener(() =>
        {
            string worn = eqIds[idx];
            if (string.IsNullOrEmpty(worn)) return;
            if (DoubleTap.Hit("eq:" + worn))        // ikki marta: yechiladi
            {
                pendingEquip = null;
                var wd = ItemDatabase.Get(worn);
                if (wd != null && inventory.IsEquipped(worn)) { inventory.ToggleEquip(wd); Toast.Show(wd.name + " yechildi", 1.2f); }
                lastSig = null;
                return;
            }
            pendingEquip = worn;                    // bir marta: biroz kutib, ma'lumoti ochiladi
            pendingEquipAt = Time.unscaledTime + DoubleTap.Gap;
        });
        var ic = UiKit.NewImage("Icon", bg.transform, Color.white, null);
        ic.preserveAspect = true;
        ic.raycastTarget = false;
        UiKit.Place(ic.rectTransform, Vector2.zero, Vector2.one, new Vector2(10f, 10f), new Vector2(-10f, -10f));
        eqIcons[idx] = ic;
        var cap = Label("Cap", bg.transform, 16, Ink, TextAnchor.UpperLeft);
        cap.fontStyle = FontStyle.Bold;
        UiKit.Place(cap.rectTransform, Vector2.zero, Vector2.one, new Vector2(6f, 4f), new Vector2(-4f, -4f));
        cap.text = caption;
    }

    void BuildAmount(Transform canvas)
    {
        var amSp = IconDatabase.Load("Icons/ui/ui_amount_window") ?? IconDatabase.Load("Icons/ui_amount_window");
        var dim = UiKit.NewImage("AmountPopup", canvas, new Color(0f, 0f, 0f, 0.55f), null);
        amRoot = dim.gameObject;
        UiKit.Place(dim.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        var holder = UiKit.NewRect("Holder", dim.transform);
        UiKit.Place(holder, new Vector2(0.18f, 0.15f), new Vector2(0.82f, 0.85f), Vector2.zero, Vector2.zero);
        var frame = UiKit.NewImage("Window", holder, amSp != null ? Color.white : new Color(0.2f, 0.15f, 0.1f), amSp);
        amWin = frame.rectTransform;
        UiKit.Place(amWin, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        var fit = frame.gameObject.AddComponent<AspectRatioFitter>();
        fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
        fit.aspectRatio = amSp != null ? amSp.rect.width / Mathf.Max(1f, amSp.rect.height) : 2f;

        amTitleRt = UiKit.NewRect("Title", amWin);
        amTitle = Label("T", amTitleRt, 32, Gold, TextAnchor.MiddleCenter);
        amTitle.fontStyle = FontStyle.Bold;
        amTitle.horizontalOverflow = HorizontalWrapMode.Overflow;
        UiKit.Place(amTitle.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        amCloseRt = Click("Close", amWin, CloseAmount);
        ClickLabel(amCloseRt, "X", 30, Cream);

        amPaperRt = UiKit.NewRect("Paper", amWin);
        amValueText = Label("Value", amPaperRt, 34, Ink, TextAnchor.MiddleCenter);
        amValueText.fontStyle = FontStyle.Bold;
        amValueText.horizontalOverflow = HorizontalWrapMode.Overflow;
        UiKit.Place(amValueText.rectTransform, new Vector2(0f, 0.55f), Vector2.one, Vector2.zero, Vector2.zero);
        amSlider = MakeSlider(amPaperRt);
        UiKit.Place((RectTransform)amSlider.transform, new Vector2(0.06f, 0.12f), new Vector2(0.94f, 0.48f), Vector2.zero, Vector2.zero);
        amSlider.onValueChanged.AddListener(v => UpdateAmountText());

        for (int i = 0; i < Steps.Length; i++)
        {
            int step = Steps[i];
            amStepRts[i] = Click("Step" + i, amWin, () => { amSlider.value = Mathf.Clamp(amSlider.value + step, amSlider.minValue, amSlider.maxValue); });
            ClickLabel(amStepRts[i], (step > 0 ? "+" : "") + step, 28, Cream);
        }
        amOkRt = Click("Ok", amWin, ConfirmAmount);
        amOkText = ClickLabel(amOkRt, "", 30, Gold);
        amRoot.SetActive(false);
    }

    void ApplyAreas()
    {
        if (win == null) return;
        for (int i = 0; i < tabRts.Count && i < tabAreas.Length; i++) PlaceArea(tabRts[i], tabAreas[i]);
        PlaceArea(dropAllRt, dropAllArea);
        PlaceArea(weightRt, weightArea);
        PlaceArea(gridVp, gridArea);
        PlaceArea(prevRt, prevArea);
        PlaceArea(pageRt, pageArea);
        PlaceArea(nextRt, nextArea);
        PlaceArea(titleRt, titleArea);
        PlaceArea(closeRt, closeArea);
        // ma'lumot va amallar bitta ustunda: sarlavha ostidan o'ng qog'ozning pastigacha
        PlaceArea(infoRt, Rect.MinMaxRect(Mathf.Min(infoArea.xMin, lowerArea.xMin), lowerArea.yMin,
                                          Mathf.Max(infoArea.xMax, lowerArea.xMax), infoArea.yMax));
        PlaceArea(equipRt, equipArea);
        PlaceArea(pinRt, pinArea);
        PlaceArea(dropRt, dropArea);

        PlaceArea(amTitleRt, amTitleArea);
        PlaceArea(amCloseRt, amCloseArea);
        PlaceArea(amPaperRt, amPaperArea);
        for (int i = 0; i < amStepRts.Length && i < amStepX.Length; i++)
            PlaceArea(amStepRts[i], new Rect(amStepX[i], amStepArea.y, amStepArea.width, amStepArea.height));
        PlaceArea(amOkRt, amOkArea);
    }

    void ApplyPanel()
    {
        if (panelRt == null) return;
        UiKit.Place(panelRt, Vector2.zero, Vector2.one, new Vector2(leftOffset, bottomOffset), new Vector2(-rightOffset, -topOffset));   // panellar orasi
    }

    void FitGrid()
    {
        if (gridLayout == null || gridVp == null || columns <= 0) return;
        // kataklar oynani to'liq egallaydi: eni ustunlarga, bo'yi qatorlarga bo'linadi
        float cw = Mathf.Floor(gridVp.rect.width / columns);
        float ch = Mathf.Floor(gridVp.rect.height / Mathf.Max(1, rows));
        if (cw > 20f && ch > 20f &&
            (Mathf.Abs(gridLayout.cellSize.x - cw) > 0.5f || Mathf.Abs(gridLayout.cellSize.y - ch) > 0.5f || gridLayout.constraintCount != columns))
        {
            gridLayout.cellSize = new Vector2(cw, ch);
            gridLayout.constraintCount = columns;
        }
    }

    // ---------- katak oyna ----------

    void Rebuild()
    {
        for (int i = content.childCount - 1; i >= 0; i--) Destroy(content.GetChild(i).gameObject);
        if (selectedId != null && inventory.Count(selectedId) <= 0) selectedId = null;

        var list = new List<ItemDef>();
        foreach (var d in ItemDatabase.All)
            if (inventory.Count(d.id) > 0 && InTab(d)) list.Add(d);
        int per = Mathf.Max(1, columns * rows);
        int pages = Mathf.Max(1, (list.Count + per - 1) / per);
        page = Mathf.Clamp(page, 0, pages - 1);
        for (int i = page * per; i < Mathf.Min(list.Count, (page + 1) * per); i++)
            MakeCard(list[i], inventory.Count(list[i].id));

        prevRt.gameObject.SetActive(pages > 1 && page > 0);
        nextRt.gameObject.SetActive(pages > 1 && page < pages - 1);
        pageText.text = (page + 1) + " / " + pages;

        for (int i = 0; i < tabBgs.Count; i++)
            tabBgs[i].color = i == tab ? SelTint : new Color(0f, 0f, 0f, 0f);

        UpdateDetail();
    }

    void MakeCard(ItemDef d, int n)
    {
        bool equipped = inventory.IsEquipped(d.id);
        bool selected = d.id == selectedId;

        var q = IconDatabase.QualityColor(IconDatabase.Quality(d));
        var bg = UiKit.NewImage(d.id, content, selected ? SelTint : new Color(q.r, q.g, q.b, 0.12f), null);
        var b = bg.gameObject.AddComponent<Button>();
        b.targetGraphic = bg;
        var bc = b.colors;
        bc.highlightedColor = new Color(1f, 1f, 1f, 0.9f);
        bc.pressedColor = new Color(0.8f, 0.8f, 0.8f, 1f);
        b.colors = bc;
        string id = d.id;
        b.onClick.AddListener(() =>
        {
            if (DoubleTap.Hit("inv:" + id)) { DropStack(id); return; }
            selectedId = selectedId == id ? null : id;
            lastSig = null;
        });

        var lr = UiKit.NewImage("LineR", bg.transform, gridLine, null);
        lr.raycastTarget = false;
        UiKit.Place(lr.rectTransform, new Vector2(1f, 0f), Vector2.one, new Vector2(-1f, 8f), new Vector2(1f, -8f));
        var lb = UiKit.NewImage("LineB", bg.transform, gridLine, null);
        lb.raycastTarget = false;
        UiKit.Place(lb.rectTransform, Vector2.zero, new Vector2(1f, 0f), new Vector2(8f, -1f), new Vector2(-8f, 1f));

        var sprite = IconDatabase.Item(d.id);
        if (sprite != null)
        {
            var img = UiKit.NewImage("Icon", bg.transform, Color.white, sprite);
            img.raycastTarget = false;
            img.preserveAspect = true;
            UiKit.Place(img.rectTransform, Vector2.zero, Vector2.one, new Vector2(14f, 14f), new Vector2(-12f, -12f));
        }
        else
        {
            var name = Label("Name", bg.transform, 18, Ink, TextAnchor.MiddleCenter);
            UiKit.Place(name.rectTransform, Vector2.zero, Vector2.one, new Vector2(12f, 24f), new Vector2(-8f, -24f));
            name.text = d.name;
        }

        var strip = UiKit.NewImage("Type", bg.transform, TypeColor(d.type), null);
        strip.raycastTarget = false;
        UiKit.Place(strip.rectTransform, Vector2.zero, new Vector2(0f, 1f), new Vector2(4f, 12f), new Vector2(8f, -12f));
        IconDatabase.AddRankBadge(bg.transform, IconDatabase.Rank(d));

        var count = Label("Count", bg.transform, 24, Ink, TextAnchor.LowerRight);
        count.fontStyle = FontStyle.Bold;
        UiKit.Place(count.rectTransform, Vector2.zero, Vector2.one, new Vector2(8f, 4f), new Vector2(-10f, -4f));
        count.text = n.ToString();

        // qadalgan: qulf va qoldiriladigan soni (pastki o'rtada)
        int pin = inventory.Pinned(d.id);
        if (pin >= 0)
        {
            var lk = UiKit.NewImage("Pin", bg.transform, Ink, lockSp != null ? lockSp : UiKit.Circle);
            lk.preserveAspect = true;
            lk.raycastTarget = false;
            UiKit.PlaceFixed(lk.rectTransform, new Vector2(0.5f, 0f), new Vector2(-12f, 18f), new Vector2(26f, 26f));
            var pt = Label("PinN", bg.transform, 18, Ink, TextAnchor.MiddleLeft);
            pt.fontStyle = FontStyle.Bold;
            pt.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.PlaceFixed(pt.rectTransform, new Vector2(0.5f, 0f), new Vector2(18f, 18f), new Vector2(40f, 26f));
            pt.text = pin.ToString();
        }

        var badges = new List<string>();
        if (equipped) badges.Add("<color=#8A5A14>K</color>");
        float left = spoilage != null ? spoilage.InventoryLeft(d.id) : -1f;
        if (left >= 0f) badges.Add("<color=#B5601A>" + left.ToString("0.#") + "k</color>");
        if (d.rad > 0f) badges.Add("<color=#5E7A12>rad</color>");
        else if (d.rad < 0f) badges.Add("<color=#1F6A94>-rad</color>");
        if (quick != null && QuickSlots.Allowed(d))
        {
            bool on = quick.Has(d.id);
            var ssp = IconDatabase.Load(on ? "Icons/ui_icon_star" : "Icons/ui_icon_star_off");
            var star = UiKit.NewImage("Star", bg.transform,
                on ? new Color(1f, 0.75f, 0.2f) : new Color(0.45f, 0.38f, 0.3f, 0.8f), ssp != null ? ssp : UiKit.Circle);
            star.preserveAspect = true;
            UiKit.PlaceFixed(star.rectTransform, Vector2.zero, new Vector2(30f, 28f), new Vector2(40f, 40f));
            var sb = star.gameObject.AddComponent<Button>();
            sb.targetGraphic = star;
            var item = d;
            sb.onClick.AddListener(() => { inventory.SetNote(quick.Toggle(item)); lastSig = null; });
        }
        if (badges.Count > 0)
        {
            var bt = Label("Badges", bg.transform, 18, Ink, TextAnchor.UpperRight);
            bt.fontStyle = FontStyle.Bold;
            bt.supportRichText = true;
            UiKit.Place(bt.rectTransform, Vector2.zero, Vector2.one, new Vector2(12f, 4f), new Vector2(-8f, -4f));
            bt.text = string.Join(" ", badges);
        }
    }

    // ---------- o'ng oyna ----------

    void UpdateEquip()
    {
        avatarImg.sprite = PlayerPortrait.For(inventory);
        avatarImg.enabled = avatarImg.sprite != null;
        for (int i = 0; i < eqIcons.Length; i++)
        {
            eqIds[i] = inventory.Equipped(Inventory.EquipSlots[i]);
            var sp = string.IsNullOrEmpty(eqIds[i]) ? null : IconDatabase.Item(eqIds[i]);
            eqIcons[i].sprite = sp;
            eqIcons[i].enabled = sp != null;
        }
    }

    static void ClearRow(RectTransform row)
    {
        for (int i = row.childCount - 1; i >= 0; i--) Destroy(row.GetChild(i).gameObject);
    }

    static string TagIcon(string key)
    {
        if (!key.StartsWith("@")) return key;
        switch (key.Substring(1))
        {
            case "wood": return "wood";
            case "metal": return "scrap_metal";
            case "herb": return "healing_leaf";
            case "adhesive": return "glue";
            default: return key.Substring(1);
        }
    }

    void UpdateDetail()
    {
        var d = ItemDatabase.Get(selectedId);
        bool has = d != null;
        equipRt.gameObject.SetActive(!has);
        infoRt.gameObject.SetActive(has);
        pinRt.gameObject.SetActive(has);
        dropRt.gameObject.SetActive(has && ground != null);
        if (!has)
        {
            detailName.text = "Jihozlar";
            UpdateEquip();
            return;
        }

        detailName.text = d.name;
        bool isPlate = d.tags != null && d.tags.Contains("plate");
        dropText.text = isPlate ? "Maydalash" : "Tashlash";
        Fill(view, d);
    }

    // narsa haqidagi ustunni to'ldiradi
    public void Fill(DetailView v, ItemDef d)
    {
        v.item = d;
        v.info.text = Info(d, v.onGround);
        if (v.scroll != null && v.shownId != d.id)
        {
            v.shownId = d.id;
            v.scroll.verticalNormalizedPosition = 1f;
        }
        int have = v.onGround ? ground.CountHere(d.id) + inventory.Count(d.id) : inventory.Count(d.id);

        // amallar qatori
        bool worn = inventory.IsEquipped(d.id);
        string act = ActionLabel(d, worn);
        if (v.onGround && worn) act = "";      // shunaqasi allaqachon kiyilgan
        bool canSeed = ground != null && ground.CanMakeSeeds(d);
        bool canSalvage = canSeed || (crafting != null && crafting.CanSalvage(d));
        string dualTo = TagVal(d, "dual"), dualOf = TagVal(d, "dual_of");
        bool canMerge = AbilityBonus.Get("cowboy") > 0f && dualTo != null && ItemDatabase.Get(dualTo) != null && have >= 2;
        bool canSplit = dualOf != null && ItemDatabase.Get(dualOf) != null;
        v.actionBg.gameObject.SetActive(act.Length > 0);
        v.actionText.text = act;
        v.salvageBg.gameObject.SetActive(canSalvage);
        v.salvageText.text = canSeed ? "Urug' olish" : "Ajratish";
        v.mergeBg.gameObject.SetActive(canMerge || canSplit);
        v.mergeText.text = canSplit ? "Ikkiga ajratish" : "Birlashtirish";
        v.actionRow.gameObject.SetActive(v.onGround || act.Length > 0 || canSalvage || canMerge || canSplit);

        // oddiy retseptlar
        v.recipes.Clear();
        // faqat shu narsa asosiy (birinchi) tarkib bo'lgan retsept: qahvada damlash chiqadi, suvda chiqmaydi
        if (crafting != null)
            foreach (var sr in crafting.SimpleRecipesFor(d, 99))
                if (Uses(sr.ingredients[0], d)) { v.recipes.Add(sr); break; }
        if (v.recipeSel >= v.recipes.Count) v.recipeSel = 0;
        for (int i = 0; i < v.recipeRows.Count; i++)
        {
            var row = v.recipeRows[i];
            ClearRow(row);
            bool on = i < v.recipes.Count;
            row.gameObject.SetActive(on);
            if (!on) continue;
            var r = v.recipes[i];
            int idx = i;
            var sel = UiKit.NewImage("Sel", row, i == v.recipeSel && v.recipes.Count > 1 ? SelTint : new Color(0f, 0f, 0f, 0.001f), null);
            sel.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            UiKit.Place(sel.rectTransform, Vector2.zero, Vector2.one, new Vector2(-4f, -2f), new Vector2(4f, 2f));
            var sb = sel.gameObject.AddComponent<Button>();
            sb.targetGraphic = sel;
            sb.onClick.AddListener(() => { v.recipeSel = idx; Changed(v); });
            bool chosen = i == v.recipeSel;
            if (chosen) { v.needTexts.Clear(); v.needNums.Clear(); }
            foreach (var ing in r.ingredients)
            {
                int has = CountFor(v, ing);
                var nt = RecipeCell(row, TagIcon((ing.isTag ? "@" : "") + ing.key), has + "/" + ing.amount);
                if (chosen) { v.needTexts.Add(nt); v.needNums.Add(new Vector2Int(has, ing.amount)); }
            }
            if (r.needs.Contains("fire")) RecipeCell(row, "fire", crafting.FireHereSig().Length > 0 ? "bor" : "yo'q");
            var arrow = Label("Arrow", row, 34, Ink, TextAnchor.MiddleCenter);
            arrow.fontStyle = FontStyle.Bold;
            arrow.gameObject.AddComponent<LayoutElement>().preferredWidth = 36f;
            arrow.text = "\u2192";
            var rt = RecipeCell(row, r.result, "x" + r.count);
            if (chosen) v.resultText = rt;
        }
        bool cook = v.recipes.Count > 0;
        v.cookBtnRow.gameObject.SetActive(cook);
        v.cookRow.gameObject.SetActive(cook && MaxTimes(v, v.recipes[v.recipeSel]) > 1);     // bittadan ortiq chiqmasa, surgich kerak emas
        if (cook)
        {
            int max = Mathf.Max(1, MaxTimes(v, v.recipes[v.recipeSel]));
            v.cookSlider.minValue = 1;
            v.cookSlider.maxValue = max;
            v.cookSlider.value = Mathf.Clamp(v.cookSlider.value, 1, max);
            v.cookLabel.text = CookName(v.recipes[v.recipeSel].result);
            ShowCook(v);
        }

        // ta'mir
        bool canRepair = inventory.CanRepair(d) && inventory.WearFraction(d) > 0.001f;
        ClearRow(v.repairRow);
        v.repairRow.gameObject.SetActive(canRepair);
        v.repairBtnRow.gameObject.SetActive(canRepair);
        if (canRepair)
        {
            var needs = inventory.RepairNeeds(d);
            foreach (var kv in needs) RepairCell(v.repairRow, TagIcon(kv.Key), kv.Value.x + "/" + kv.Value.y);
            if (v.repairLabel != null) v.repairLabel.text = "Ta'mirlash +" + inventory.RepairPercent(d) + "%";
            // sig'masa keyingi qatorga o'tadi: balandlik qatorlar soniga qarab
            float w = Mathf.Max(repairCell.x, v.rt.rect.width - 40f);   // o'ng qog'ozning kengligi bo'yicha
            int perRow = Mathf.Max(1, Mathf.FloorToInt((w + 8f) / (repairCell.x + 8f)));
            int rows = Mathf.Max(1, Mathf.CeilToInt(needs.Count / (float)perRow));
            v.repairLE.preferredHeight = v.repairLE.minHeight = rows * repairCell.y + (rows - 1) * 8f;
        }
    }

    // surgichdagi songa qarab tarkib va natija sonlari
    static void ShowCook(DetailView v)
    {
        int n = Mathf.RoundToInt(v.cookSlider.value);
        if (v.cookCountText != null) v.cookCountText.text = "x" + n;
        for (int i = 0; i < v.needTexts.Count; i++)
            if (v.needTexts[i] != null) v.needTexts[i].text = v.needNums[i].x + "/" + v.needNums[i].y * n;
        if (v.resultText != null && v.recipeSel < v.recipes.Count) v.resultText.text = "x" + v.recipes[v.recipeSel].count * n;
    }

    static string CookName(string result)
    {
        if (result == "coffee" || result == "tea") return "Damlash";
        if (result == "water_bottle") return "Qaynatish";
        var d = ItemDatabase.Get(result);
        return d != null && d.type == "food" ? "Pishirish" : "Tayyorlash";
    }

    // retsept uchun shu narsadan nechta bor (qidiruv oynasida yerdagilar ham qo'shiladi)
    int CountFor(DetailView v, Ingredient ing)
    {
        int n = 0;
        foreach (var d in ItemDatabase.All)
            if (Uses(ing, d)) n += inventory.Count(d.id) + (v.onGround ? ground.CountHere(d.id) : 0);
        return n;
    }

    // materiallar necha marta yetadi (qidiruv oynasida yerdagilar ham hisobga olinadi)
    int MaxTimes(DetailView v, RecipeDef r)
    {
        if (!v.onGround) return crafting.MaxCraftTimes(r);
        int m = int.MaxValue;
        foreach (var ing in r.ingredients)
        {
            if (ing.amount <= 0) continue;
            m = Mathf.Min(m, CountFor(v, ing) / ing.amount);
        }
        return m == int.MaxValue ? 0 : m;
    }

    static bool Uses(Ingredient ing, ItemDef d)
    {
        return ing.isTag ? Inventory.HasFlag(d, ing.key) : ing.key == d.id;
    }

    void Changed(DetailView v)
    {
        lastSig = null;
        if (v.onGround) ground.Refresh();
    }

    // ---------- amallar ----------

    void Press(DetailView v, Act kind)
    {
        var d = v.item;
        if (d == null) return;
        if (!v.onGround)
        {
            Do(v, d, kind);
            lastSig = null;
            return;
        }

        // yerdagi narsa: keraklisi olinadi, amal bajariladi, ortgani joyiga qaytadi
        var take = new Dictionary<string, int>();
        if (kind == Act.Cook)
        {
            if (v.recipeSel < v.recipes.Count)
                foreach (var ing in v.recipes[v.recipeSel].ingredients)
                    foreach (var it in ItemDatabase.All)
                        if (Uses(ing, it) && ground.CountHere(it.id) > 0) take[it.id] = ground.CountHere(it.id);
        }
        else
        {
            int n = 1;
            if (kind == Act.Use && d.type == "misc" && d.tags != null && d.tags.Contains("wood")) n = 5;
            if (kind == Act.Merge && TagVal(d, "dual_of") == null) n = 2;
            take[d.id] = n;
        }
        inventory.SetNote("");
        if (!ground.WithGround(take, () => Do(v, d, kind))) { Toast.Show("Hozir mumkin emas", 1.5f); return; }
        if (!string.IsNullOrEmpty(inventory.Note)) Toast.Show(inventory.Note, 1.5f);
        Changed(v);
    }

    void Do(DetailView v, ItemDef d, Act kind)
    {
        switch (kind)
        {
            case Act.Use: OnAction(d); break;
            case Act.Salvage: OnSalvage(d); break;
            case Act.Merge: OnMerge(d); break;
            case Act.Repair: inventory.SetNote(inventory.Repair(d)); break;
            case Act.Cook:
                if (crafting == null || v.recipeSel >= v.recipes.Count) break;
                if (crafting.FireHereSig().Length == 0) { inventory.SetNote("Olov kerak: avval olov yoqing"); crafting.CraftTimes(v.recipes[v.recipeSel], 0); break; }
                var res = ItemDatabase.Get(v.recipes[v.recipeSel].result);
                int had = res != null ? inventory.Count(res.id) : 0;
                crafting.CraftTimes(v.recipes[v.recipeSel], Mathf.RoundToInt(v.cookSlider.value));
                int made = res != null ? inventory.Count(res.id) - had : 0;
                inventory.SetNote(made > 0 ? res.name + " x" + made + " tayyorlandi" : "Material yetarli emas");
                break;
        }
    }

    // inventarda ikki marta bosildi: hammasi (qadalgan va kiyilgan bo'lsa ham) yerga tushadi
    void DropStack(string id)
    {
        var d = ItemDatabase.Get(id);
        int n = inventory.Count(id);
        if (ground == null || d == null || n <= 0) return;
        ground.DropFromInventory(id, n);
        bool ok = inventory.Count(id) < n;
        if (ok) selectedId = null;
        Toast.Show(ok ? d.name + " x" + n + " yerga tashlandi" : "Hozir mumkin emas", 1.2f);
        lastSig = null;
    }

    void OnMerge(ItemDef d)
    {
        string dualOf = TagVal(d, "dual_of"), dualTo = TagVal(d, "dual");
        if (dualOf != null && ItemDatabase.Get(dualOf) != null)
        {
            if (inventory.Remove(d.id, 1))
            {
                inventory.Add(dualOf, 2);
                inventory.SetNote(d.name + " ikkiga ajratildi");
                selectedId = dualOf;
            }
        }
        else if (dualTo != null && ItemDatabase.Get(dualTo) != null && AbilityBonus.Get("cowboy") > 0f &&
                 inventory.Count(d.id) >= 2 && inventory.Remove(d.id, 2))
        {
            inventory.Add(dualTo, 1);
            inventory.SetNote("Ikki " + d.name + " birlashtirildi: " + ItemDatabase.Get(dualTo).name);
            selectedId = dualTo;
        }
        lastSig = null;
    }

    void OnSalvage(ItemDef d)
    {
        if (crafting == null) return;
        if (ground != null && ground.CanMakeSeeds(d))
        {
            inventory.SetNote(ground.MakeSeeds(d.id));
            lastSig = null;
            return;
        }
        inventory.SetNote(crafting.Salvage(d));
        lastSig = null;
    }

    void OnAction(ItemDef d)
    {
        if (d.tags != null && d.tags.Contains("plate"))
        {
            inventory.SetNote(city != null ? city.PutInAlbum(d.id) : "");
            lastSig = null;
            return;
        }
        if (d.tags != null && d.tags.Contains("corpse"))
        {
            inventory.SetNote(ground != null ? ground.ButcherFromInventory(d.id) : "");
            lastSig = null;
            return;
        }
        if (d.tags != null && d.tags.Contains("wood") && d.type == "misc")
        {
            bool ok = ground != null && ground.LightFireFromInventory(d.id);
            inventory.SetNote(ok ? "Olov yoqildi" : "Yoqish uchun 5 ta yog'och kerak");
            lastSig = null;
            return;
        }
        inventory.Use(d);
        lastSig = null;
    }

    void OnDropBtn()
    {
        var d = ItemDatabase.Get(selectedId);
        if (d == null) return;
        if (d.tags != null && d.tags.Contains("plate"))
        {
            inventory.SetNote(ground != null ? ground.ButcherFromInventory(d.id) : "");
            lastSig = null;
            return;
        }
        OpenAmount(false);
    }

    // shu narsadan inventarda albatta qoladigani: kiyilgani va qurol uyalaridagilar
    int Reserved(string id)
    {
        int n = inventory.IsEquipped(id) ? 1 : 0;
        for (int i = 0; i < Inventory.SlotCount; i++) if (inventory.SlotId(i) == id) n++;
        return n;
    }

    // qadalgan miqdordan ortig'i va qadalmagan hamma narsa yerga tashlanadi
    void OnDropAll()
    {
        if (ground == null) return;
        int kinds = 0;
        var ids = new List<string>();
        foreach (var d in ItemDatabase.All) if (inventory.Count(d.id) > 0) ids.Add(d.id);
        foreach (var id in ids)
        {
            int have = inventory.Count(id);
            int keep = Mathf.Max(Mathf.Max(0, inventory.Pinned(id)), Reserved(id));
            int drop = have - keep;
            if (drop <= 0) continue;
            ground.DropFromInventory(id, drop);
            if (inventory.Count(id) < have) kinds++;
        }
        string msg = kinds > 0 ? kinds + " xil narsa yerga tashlandi" : "Tashlanadigan narsa yo'q";
        inventory.SetNote(msg);
        if (ground.travel != null) ground.travel.SetMessage(msg);
        lastSig = null;
    }

    // ---------- miqdor oynasi ----------

    void OpenAmount(bool pin)
    {
        var d = ItemDatabase.Get(selectedId);
        if (d == null) return;
        int have = inventory.Count(d.id);
        if (have <= 0) return;
        amPin = pin;
        amId = d.id;
        amTitle.text = d.name;
        amOkText.text = pin ? "Qadash" : "Tashlash";
        amSlider.minValue = pin ? 0 : 1;
        amSlider.maxValue = Mathf.Max(amSlider.minValue, have);
        int cur = inventory.Pinned(d.id);
        amSlider.value = pin ? (cur >= 0 ? Mathf.Min(cur, have) : have) : have;
        UpdateAmountText();
        amRoot.SetActive(true);
    }

    void CloseAmount() { if (amRoot != null) amRoot.SetActive(false); }

    void UpdateAmountText()
    {
        int v = Mathf.RoundToInt(amSlider.value);
        int have = inventory.Count(amId);
        if (amPin)
            amValueText.text = v > 0 ? "Qoldiriladi: " + v + " / " + have : "Qadash olib tashlanadi";
        else
            amValueText.text = "Tashlanadi: " + v + " / " + have;
    }

    void ConfirmAmount()
    {
        int v = Mathf.RoundToInt(amSlider.value);
        var d = ItemDatabase.Get(amId);
        if (d != null)
        {
            if (amPin)
            {
                inventory.SetPin(amId, v > 0 ? v : -1);
                inventory.SetNote(v > 0 ? d.name + ": " + v + " ta qadaldi" : d.name + ": qadash olib tashlandi");
            }
            else if (ground != null)
            {
                int n = Mathf.Min(v, inventory.Count(amId));
                ground.DropFromInventory(amId, n);
                inventory.SetNote(d.name + " x" + n + " yerga tashlandi");
            }
        }
        CloseAmount();
        lastSig = null;
    }

    // ---------- yangilash ----------

    void Update()
    {
        if (root == null) return;
        bool open = inventory.IsOpen;
        if (root.activeSelf != open) root.SetActive(open);
        if (!open) { CloseAmount(); pendingEquip = null; return; }
        if (pendingEquip != null && Time.unscaledTime >= pendingEquipAt)
        {
            selectedId = pendingEquip;
            pendingEquip = null;
            lastSig = null;
        }

        ApplyPanel();
        ApplyAreas();
        FitGrid();

        string spoilSig = "";
        if (spoilage != null)
            foreach (var d in ItemDatabase.All)
            {
                float l = spoilage.InventoryLeft(d.id);
                if (l >= 0f) spoilSig += l.ToString("0.#");
            }
        string sig = inventory.SaveString() + "|" + inventory.SlotsString() + "|" + inventory.EquipString() + "|" + tab + "|" +
                     selectedId + "|" + spoilSig + "|" + (quick != null ? quick.SaveString() : "") + "|" + inventory.WearString() + "|" +
                     page + "|" + inventory.PinsString() + "|" + view.recipeSel + "|" + (crafting != null ? crafting.FireHereSig() : "");
        if (sig != lastSig)
        {
            lastSig = sig;
            Rebuild();
        }

        float w = inventory.TotalWeight;
        weightText.text = string.Format("{0:0}/{1:0}", w, inventory.MaxWeight);
        weightText.color = w > inventory.MaxWeight ? new Color(1f, 0.45f, 0.35f) : Cream;
    }
}

// Ikki marta tez bosishni aniqlaydi. Kataklar har bosishda qayta yasalgani uchun narsa nomi bo'yicha eslab qoladi.
public static class DoubleTap
{
    public const float Gap = 0.35f;
    static string last;
    static float at;

    public static bool Hit(string key)
    {
        bool hit = key == last && Time.unscaledTime - at <= Gap;
        last = hit ? null : key;
        at = Time.unscaledTime;
        return hit;
    }
}
