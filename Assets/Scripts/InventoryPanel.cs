using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UI;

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
    public int columns = 7;
    public int rows = 3;
    public Color paperTint = new Color(0.88f, 0.78f, 0.6f, 1f);
    public Color gridLine = new Color(0.35f, 0.25f, 0.15f, 0.45f);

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
    static readonly Color Ink = new Color(0.22f, 0.16f, 0.10f, 1f);
    static readonly Color Cream = new Color(0.95f, 0.9f, 0.8f, 1f);
    const float Pad = 36f;

    GameObject root;
    RectTransform content, panelRt, gridVp;
    GridLayoutGroup gridLayout;
    Text weightText, detailName, detailInfo, noteText, actionText, salvageText;
    Image actionBg, salvageBg, dropBg, detailIcon, detailIconBg;
    Button actionButton;
    readonly List<Image> tabBgs = new List<Image>();
    readonly List<Image> papers = new List<Image>();
    Sprite parchSp, cardSp, btnGreenSp, btnLightSp, btnFrameSp;
    int tab;
    int page;
    Image prevBtn, nextBtn;
    Text pageText;
    static readonly Color ArrowOn = new Color(0.45f, 0.3f, 0.15f, 1f);
    static readonly Color ArrowOff = new Color(0.45f, 0.3f, 0.15f, 0.25f);
    string selectedId;
    string lastSig;
    GameObject equipBox;
    RectTransform infoBox;
    Image repairBg;
    Button repairButton;
    Image mergeBg;     // "Kavboy": to'pponchalarni birlashtirish / ajratish
    Text mergeText;
    Image avatarImg;
    static readonly string[] EquipNames = { "Kostyum", "Zirh", "Sumka", "Niqob", "Chiroq", "Transport" };
    readonly Image[] eqIcons = new Image[Inventory.EquipSlots.Length];
    readonly string[] eqIds = new string[Inventory.EquipSlots.Length];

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

    string Info(ItemDef d)
    {
        var sb = new StringBuilder();
        switch (d.type)
        {
            case "food":
            case "drink":
            case "med":
                if (d.food > 0f) sb.Append("Ovqat +" + Num(d.food) + "\n");
                if (d.water > 0f) sb.Append("Suv +" + Num(d.water) + "\n");
                if (d.health > 0f) sb.Append("Sog'liq +" + Num(d.health) + "\n");
                if (d.health < 0f) sb.Append("<color=#B02E1F>Sog'liq " + Num(d.health) + "</color>\n");
                break;
            case "weapon":
                sb.Append("Zarar: " + Num(d.dmgMin) + "-" + Num(d.dmgMax) + "\n");
                sb.Append("Masofa: " + Mathf.Max(1, d.range) + " katak\n");
                sb.Append("Narxi: " + Mathf.Max(1, d.ap) + " ochko\n");
                sb.Append("<i>Jang oldidan tanlanadi</i>\n");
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
                    if (TagOf(d, "charges") != null) sb.Append("Zaryad: " + inventory.LampCharges(d.id) + " / " + TagOf(d, "charges") + " (1 bino = 1 zaryad)\n");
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
            case "ammo":
                sb.Append("O'q-dori\n");
                break;
            default:
                string xp = TagOf(d, "xp");
                sb.Append(xp != null ? "O'qilsa: tajriba +" + xp + "\n" : "Turli narsa\n");
                break;
        }
        int md = Inventory.MaxDur(d);
        if (md > 0) sb.Append("Chidamlilik: " + inventory.CurrentDur(d.id) + " / " + md + (inventory.Count(d.id) > 1 ? " (eng eskisi)" : "") + "\n");
        if (d.rad != 0f) sb.Append("Radiatsiya " + (d.rad > 0f ? "+" : "") + Num(d.rad) + "\n");
        sb.Append("Og'irlik: " + Num(d.weight) + " kg");
        return sb.ToString();
    }

    bool InTab(ItemDef d)
    {
        var types = TabTypes[tab];
        if (types == null) return true;
        foreach (var t in types)
            if (d.type == t) return true;
        return false;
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

    Text Btn(Transform parent, string label, UnityEngine.Events.UnityAction act, int size, Sprite sp, out Image b)
    {
        var t = UiKit.MakeButton(parent, label, act, size, out b);
        if (sp != null)
        {
            b.sprite = sp;
            b.color = Color.white;
            if (sp.border != Vector4.zero) b.type = Image.Type.Sliced;
            t.color = Ink;
        }
        t.fontStyle = FontStyle.Bold;
        var bb = b.GetComponent<Button>();
        var cb = bb.colors;
        cb.disabledColor = new Color(0.55f, 0.55f, 0.55f, 1f);
        bb.colors = cb;
        return t;
    }

    void Build()
    {
        var bgSp = IconDatabase.Load("Icons/ui_panel_bg");
        parchSp = IconDatabase.Load("Icons/ui_paper_panel") ?? IconDatabase.Load("Icons/ui_parchment");
        cardSp = IconDatabase.Load("Icons/ui_card");
        btnGreenSp = IconDatabase.Load("Icons/ui_btn_green");
        btnLightSp = IconDatabase.Load("Icons/ui_btn_light");
        btnFrameSp = IconDatabase.Load("Icons/ui_btn_frame");
        var closeSp = IconDatabase.Load("Icons/ui_icon_close");

        var canvas = UiKit.MakeCanvas("InventoryUI", 20);
        var panel = UiKit.NewImage("InventoryPanel", canvas.transform, bgSp != null ? Color.white : new Color(0.1f, 0.08f, 0.06f, 1f), bgSp);
        root = panel.gameObject;
        panelRt = panel.rectTransform;
        ApplyPanel();

        // tepa: bo'limlar (kichik, chapda) va o'ngda yuk
        var tabs = Paper("Tabs", panel.transform);
        UiKit.Place(tabs.rectTransform, new Vector2(0f, 1f), new Vector2(0.65f, 1f), new Vector2(24f, -114f), new Vector2(-8f, -24f));
        var tabRow = UiKit.NewRect("TabRow", tabs.transform);
        UiKit.Place(tabRow, Vector2.zero, new Vector2(0.7f, 1f), new Vector2(22f, 12f), new Vector2(0f, -12f));
        var hl = tabRow.gameObject.AddComponent<HorizontalLayoutGroup>();
        hl.spacing = 10f;
        hl.childControlWidth = true;
        hl.childControlHeight = true;
        hl.childForceExpandWidth = false;
        hl.childForceExpandHeight = true;
        hl.childAlignment = TextAnchor.MiddleLeft;
        for (int i = 0; i < TabNames.Length; i++)
        {
            var cb = UiKit.NewImage("Tab" + i, tabRow, cardSp != null ? Color.white : UiKit.CardColor, cardSp);
            if (cardSp != null && cardSp.border != Vector4.zero) cb.type = Image.Type.Sliced;
            cb.gameObject.AddComponent<LayoutElement>().preferredWidth = 66f;
            var b = cb.gameObject.AddComponent<Button>();
            b.targetGraphic = cb;
            int idx = i;
            b.onClick.AddListener(() => { tab = idx; page = 0; lastSig = null; });
            var ic = IconDatabase.Load("Icons/ui_cat_" + TabIcons[i]);
            if (ic != null)
            {
                var img = UiKit.NewImage("Icon", cb.transform, Color.white, ic);
                img.raycastTarget = false;
                img.preserveAspect = true;
                UiKit.Place(img.rectTransform, new Vector2(0.12f, 0.12f), new Vector2(0.88f, 0.88f), Vector2.zero, Vector2.zero);
            }
            else
            {
                var t = InkText("Name", cb.transform, 16, TextAnchor.MiddleCenter);
                UiKit.Place(t.rectTransform, Vector2.zero, Vector2.one, new Vector2(2f, 2f), new Vector2(-2f, -2f));
                t.text = TabNames[i];
            }
            tabBgs.Add(cb);
        }
        weightText = InkText("Weight", tabs.transform, 28, TextAnchor.MiddleRight);
        weightText.fontStyle = FontStyle.Bold;
        UiKit.Place(weightText.rectTransform, new Vector2(0.6f, 0f), Vector2.one, Vector2.zero, new Vector2(-30f, 0f));

        // chap: narsalar
        var items = Paper("Items", panel.transform);
        UiKit.Place(items.rectTransform, Vector2.zero, new Vector2(0.65f, 1f), new Vector2(24f, 24f), new Vector2(-8f, -124f));
        var sr = items.gameObject.AddComponent<ScrollRect>();
        gridVp = UiKit.NewRect("Viewport", items.transform);
        UiKit.Place(gridVp, Vector2.zero, Vector2.one, new Vector2(Pad, 96f), new Vector2(-Pad, -Pad));
        gridVp.gameObject.AddComponent<RectMask2D>();
        content = UiKit.NewRect("Content", gridVp);
        content.anchorMin = new Vector2(0f, 1f);
        content.anchorMax = new Vector2(1f, 1f);
        content.pivot = new Vector2(0.5f, 1f);
        content.offsetMin = Vector2.zero;
        content.offsetMax = Vector2.zero;
        gridLayout = content.gameObject.AddComponent<GridLayoutGroup>();
        gridLayout.cellSize = new Vector2(170f, 170f);
        gridLayout.spacing = Vector2.zero;
        gridLayout.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
        gridLayout.constraintCount = columns;
        content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        sr.viewport = gridVp;
        sr.content = content;
        sr.horizontal = false;
        sr.vertical = false;
        sr.movementType = ScrollRect.MovementType.Clamped;
        sr.scrollSensitivity = 30f;

        // o'ng: ma'lumot
        var detail = Paper("Detail", panel.transform);
        UiKit.Place(detail.rectTransform, new Vector2(0.65f, 0f), Vector2.one, new Vector2(8f, 24f), new Vector2(-24f, -24f));

        detailName = InkText("Name", detail.transform, 36, TextAnchor.MiddleLeft);
        detailName.fontStyle = FontStyle.Bold;
        UiKit.Place(detailName.rectTransform, new Vector2(0f, 1f), Vector2.one, new Vector2(Pad, -110f), new Vector2(-140f, -30f));

        var close = UiKit.NewImage("Close", detail.transform, btnFrameSp != null ? Color.white : UiKit.ButtonColor, btnFrameSp);
        if (btnFrameSp != null && btnFrameSp.border != Vector4.zero) close.type = Image.Type.Sliced;
        UiKit.PlaceFixed(close.rectTransform, Vector2.one, new Vector2(-78f, -70f), new Vector2(92f, 92f));
        var closeB = close.gameObject.AddComponent<Button>();
        closeB.targetGraphic = close;
        closeB.onClick.AddListener(() => inventory.Close());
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

        var sep = UiKit.NewImage("Sep", detail.transform, gridLine, null);
        sep.raycastTarget = false;
        UiKit.Place(sep.rectTransform, new Vector2(0f, 1f), Vector2.one, new Vector2(Pad, -124f), new Vector2(-Pad, -122f));

        detailIconBg = UiKit.NewImage("IconBg", detail.transform, cardSp != null ? Color.white : UiKit.CardColor, cardSp);
        if (cardSp != null && cardSp.border != Vector4.zero) detailIconBg.type = Image.Type.Sliced;
        detailIconBg.raycastTarget = false;
        UiKit.PlaceFixed(detailIconBg.rectTransform, new Vector2(0f, 1f), new Vector2(Pad + 85f, -215f), new Vector2(170f, 170f));
        detailIcon = UiKit.NewImage("BigIcon", detailIconBg.transform, Color.white, null);
        detailIcon.raycastTarget = false;
        detailIcon.preserveAspect = true;
        UiKit.Place(detailIcon.rectTransform, Vector2.zero, Vector2.one, new Vector2(12f, 12f), new Vector2(-12f, -12f));

        infoBox = UiKit.NewRect("InfoScroll", detail.transform);
        UiKit.Place(infoBox, Vector2.zero, Vector2.one, new Vector2(Pad + 190f, 290f), new Vector2(-Pad, -130f));
        var isr = infoBox.gameObject.AddComponent<ScrollRect>();
        var ivp = UiKit.NewImage("Viewport", infoBox, new Color(0f, 0f, 0f, 0.001f), null);
        UiKit.Place(ivp.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        ivp.gameObject.AddComponent<RectMask2D>();
        detailInfo = InkText("Info", ivp.transform, 28, TextAnchor.UpperLeft);
        detailInfo.lineSpacing = 1.1f;
        detailInfo.verticalOverflow = VerticalWrapMode.Overflow;
        var irt = detailInfo.rectTransform;
        irt.anchorMin = new Vector2(0f, 1f);
        irt.anchorMax = new Vector2(1f, 1f);
        irt.pivot = new Vector2(0.5f, 1f);
        irt.offsetMin = Vector2.zero;
        irt.offsetMax = Vector2.zero;
        detailInfo.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        isr.viewport = ivp.rectTransform;
        isr.content = irt;
        isr.horizontal = false;
        isr.movementType = ScrollRect.MovementType.Clamped;
        // sahifalash: pastki burchaklarda strelkalar, o'rtada sahifa raqami
        var arrowSp = IconDatabase.Load("Icons/ui_icon_arrow");
        prevBtn = PageArrow(items.transform, arrowSp, true);
        nextBtn = PageArrow(items.transform, arrowSp, false);
        pageText = InkText("Page", items.transform, 28, TextAnchor.MiddleCenter);
        pageText.fontStyle = FontStyle.Bold;
        UiKit.Place(pageText.rectTransform, new Vector2(0.35f, 0f), new Vector2(0.65f, 0f), new Vector2(0f, 26f), new Vector2(0f, 86f));

        noteText = InkText("Note", detail.transform, 26, TextAnchor.MiddleCenter);
        noteText.fontStyle = FontStyle.Bold;
        UiKit.Place(noteText.rectTransform, Vector2.zero, new Vector2(1f, 0f), new Vector2(Pad, 220f), new Vector2(-Pad, 285f));

        Image tmp;
        Btn(detail.transform, "Tashlash", OnDrop, 30, btnLightSp, out tmp);
        dropBg = tmp;
        UiKit.Place(dropBg.rectTransform, Vector2.zero, new Vector2(1f, 0f), new Vector2(Pad, 128f), new Vector2(-Pad, 212f));
        actionText = Btn(detail.transform, "", OnAction, 34, btnGreenSp, out actionBg);
        UiKit.Place(actionBg.rectTransform, Vector2.zero, new Vector2(1f, 0f), new Vector2(Pad, 30f), new Vector2(-Pad, 118f));
        salvageText = Btn(detail.transform, "Ajratish", OnSalvage, 32, btnLightSp, out salvageBg);
        UiKit.Place(salvageBg.rectTransform, new Vector2(0.5f, 0f), new Vector2(1f, 0f), new Vector2(6f, 30f), new Vector2(-Pad, 118f));
        actionButton = actionBg.GetComponent<Button>();
        Text rt;
        rt = Btn(detail.transform, "Ta'mirlash", OnRepair, 30, btnGreenSp, out repairBg);
        UiKit.Place(repairBg.rectTransform, Vector2.zero, new Vector2(1f, 0f), new Vector2(Pad, 222f), new Vector2(-Pad, 300f));
        repairButton = repairBg.GetComponent<Button>();
        repairBg.gameObject.SetActive(false);
        mergeText = Btn(detail.transform, "Birlashtirish", OnMerge, 30, btnGreenSp, out mergeBg);
        UiKit.Place(mergeBg.rectTransform, Vector2.zero, new Vector2(1f, 0f), new Vector2(Pad, 222f), new Vector2(-Pad, 300f));
        mergeBg.gameObject.SetActive(false);
        // narsa tanlanmaganda: qahramon va uning jihozlari (faqat ko'rish uchun)
        var eq = UiKit.NewRect("Equipment", detail.transform);
        equipBox = eq.gameObject;
        UiKit.Place(eq, Vector2.zero, Vector2.one, new Vector2(Pad, Pad), new Vector2(-Pad, -130f));
        avatarImg = UiKit.NewImage("Avatar", eq, Color.white, null);
        avatarImg.preserveAspect = true;
        avatarImg.raycastTarget = false;
        UiKit.Place(avatarImg.rectTransform, new Vector2(0.25f, 0.02f), new Vector2(0.75f, 0.98f), Vector2.zero, Vector2.zero);
        for (int i = 0; i < EquipNames.Length; i++)
        {
            bool right = i >= 3;
            int row = i % 3;
            float y1 = 0.98f - row * 0.33f;
            EquipSlot(eq, i, new Vector2(right ? 0.78f : 0f, y1 - 0.3f), new Vector2(right ? 1f : 0.22f, y1), EquipNames[i]);
        }
    }
    Image PageArrow(Transform parent, Sprite sp, bool left)
    {
        var img = UiKit.NewImage(left ? "Prev" : "Next", parent, ArrowOn, sp != null ? sp : UiKit.Circle);
        img.preserveAspect = true;
        UiKit.PlaceFixed(img.rectTransform, left ? Vector2.zero : new Vector2(1f, 0f), new Vector2(left ? 80f : -80f, 56f), new Vector2(96f, 64f));
        if (left) img.rectTransform.localScale = new Vector3(-1f, 1f, 1f);   // chapga qaragan strelka
        var b = img.gameObject.AddComponent<Button>();
        b.targetGraphic = img;
        b.onClick.AddListener(() => { page += left ? -1 : 1; lastSig = null; });
        return img;
    }
    void EquipSlot(Transform parent, int idx, Vector2 aMin, Vector2 aMax, string caption)
    {
        var bg = UiKit.NewImage("Slot" + idx, parent, cardSp != null ? Color.white : UiKit.CardColor, cardSp);
        if (cardSp != null && cardSp.border != Vector4.zero) bg.type = Image.Type.Sliced;
        UiKit.Place(bg.rectTransform, aMin, aMax, Vector2.zero, Vector2.zero);
        var b = bg.gameObject.AddComponent<Button>();
        b.targetGraphic = bg;
        b.onClick.AddListener(() => { if (eqIds[idx] != null) { selectedId = eqIds[idx]; lastSig = null; } });
        var ic = UiKit.NewImage("Icon", bg.transform, Color.white, null);
        ic.preserveAspect = true;
        ic.raycastTarget = false;
        UiKit.Place(ic.rectTransform, Vector2.zero, Vector2.one, new Vector2(12f, 12f), new Vector2(-12f, -12f));
        eqIcons[idx] = ic;
        var cap = InkText("Cap", bg.transform, 20, TextAnchor.UpperLeft);
        cap.fontStyle = FontStyle.Bold;
        UiKit.Place(cap.rectTransform, Vector2.zero, Vector2.one, new Vector2(8f, 4f), new Vector2(-4f, -6f));
        cap.text = caption;
    }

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

    void ApplyPanel()
    {
        if (panelRt == null) return;
        UiKit.Place(panelRt, Vector2.zero, Vector2.one, new Vector2(0f, bottomOffset), new Vector2(0f, -topOffset));
    }

    void FitGrid()
    {
        if (gridLayout == null || gridVp == null || columns <= 0) return;
        float c = Mathf.Floor(Mathf.Min(gridVp.rect.width / columns, gridVp.rect.height / Mathf.Max(1, rows)));
        if (c > 20f && (Mathf.Abs(gridLayout.cellSize.x - c) > 0.5f || gridLayout.constraintCount != columns))
        {
            gridLayout.cellSize = new Vector2(c, c);
            gridLayout.constraintCount = columns;
        }
    }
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

        prevBtn.gameObject.SetActive(pages > 1);
        nextBtn.gameObject.SetActive(pages > 1);
        prevBtn.color = page > 0 ? ArrowOn : ArrowOff;
        nextBtn.color = page < pages - 1 ? ArrowOn : ArrowOff;
        prevBtn.GetComponent<Button>().interactable = page > 0;
        nextBtn.GetComponent<Button>().interactable = page < pages - 1;
        pageText.text = pages > 1 ? (page + 1) + " / " + pages : "";

        for (int i = 0; i < tabBgs.Count; i++)
            tabBgs[i].color = i == tab ? new Color(1f, 0.92f, 0.6f) : (cardSp != null ? new Color(0.82f, 0.78f, 0.7f) : UiKit.CardColor);

        UpdateDetail();
    }

    void MakeCard(ItemDef d, int n)
    {
        bool equipped = inventory.IsEquipped(d.id);   // tanlangan qurollar inventarda ko'rinmaydi
        bool selected = d.id == selectedId;

        // shaffof katak: sifat juda yengil tus bilan, tanlangani sarg'ish
        var q = IconDatabase.QualityColor(IconDatabase.Quality(d));
        var bg = UiKit.NewImage(d.id, content, selected ? new Color(1f, 0.85f, 0.4f, 0.3f) : new Color(q.r, q.g, q.b, 0.12f), null);
        var b = bg.gameObject.AddComponent<Button>();
        b.targetGraphic = bg;
        var bc = b.colors;
        bc.highlightedColor = new Color(1f, 1f, 1f, 0.9f);
        bc.pressedColor = new Color(0.8f, 0.8f, 0.8f, 1f);
        b.colors = bc;
        string id = d.id;
        b.onClick.AddListener(() => { selectedId = selectedId == id ? null : id; lastSig = null; });

        // kataklar orasidagi ingichka chiziqlar
        var lr = UiKit.NewImage("LineR", bg.transform, gridLine, null);
        lr.raycastTarget = false;
        UiKit.Place(lr.rectTransform, new Vector2(1f, 0f), Vector2.one, new Vector2(-1f, 8f), new Vector2(1f, -8f));
        var lb = UiKit.NewImage("LineB", bg.transform, gridLine, null);
        lb.raycastTarget = false;
        UiKit.Place(lb.rectTransform, Vector2.zero, new Vector2(1f, 0f), new Vector2(8f, -1f), new Vector2(-8f, 1f));

        // rasm yoki nomi
        var sprite = IconDatabase.Item(d.id);
        if (sprite != null)
        {
            var img = UiKit.NewImage("Icon", bg.transform, Color.white, sprite);
            img.raycastTarget = false;
            img.preserveAspect = true;
            UiKit.Place(img.rectTransform, Vector2.zero, Vector2.one, new Vector2(16f, 16f), new Vector2(-14f, -14f));
        }
        else
        {
            var name = InkText("Name", bg.transform, 22, TextAnchor.MiddleCenter);
            UiKit.Place(name.rectTransform, Vector2.zero, Vector2.one, new Vector2(16f, 30f), new Vector2(-10f, -30f));
            name.text = d.name;
        }

        // chap chetda tur rangi (ingichka)
        var strip = UiKit.NewImage("Type", bg.transform, TypeColor(d.type), null);
        strip.raycastTarget = false;
        UiKit.Place(strip.rectTransform, Vector2.zero, new Vector2(0f, 1f), new Vector2(5f, 14f), new Vector2(9f, -14f));
        IconDatabase.AddRankBadge(bg.transform, IconDatabase.Rank(d));

        // soni (pastki o'ngda)
        var count = InkText("Count", bg.transform, 28, TextAnchor.LowerRight);
        count.fontStyle = FontStyle.Bold;
        UiKit.Place(count.rectTransform, Vector2.zero, Vector2.one, new Vector2(8f, 6f), new Vector2(-12f, -6f));
        count.text = n.ToString();

        // belgilar (yuqori o'ngda): J jangda, K kiyilgan, aynish muddati, radiatsiya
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
            UiKit.PlaceFixed(star.rectTransform, Vector2.zero, new Vector2(36f, 34f), new Vector2(46f, 46f));
            var sb = star.gameObject.AddComponent<Button>();
            sb.targetGraphic = star;
            var item = d;
            sb.onClick.AddListener(() => { inventory.SetNote(quick.Toggle(item)); lastSig = null; });
        }
        if (badges.Count > 0)
        {
            var bt = InkText("Badges", bg.transform, 22, TextAnchor.UpperRight);
            bt.fontStyle = FontStyle.Bold;
            UiKit.Place(bt.rectTransform, Vector2.zero, Vector2.one, new Vector2(14f, 6f), new Vector2(-10f, -6f));
            bt.text = string.Join(" ", badges);
        }
    }

    void UpdateDetail()
    {
        var d = ItemDatabase.Get(selectedId);
        if (d == null)
        {
            detailName.text = "Jihozlar";
            detailInfo.text = "";
            detailIconBg.gameObject.SetActive(false);
            actionBg.gameObject.SetActive(false);
            salvageBg.gameObject.SetActive(false);
            dropBg.gameObject.SetActive(false);
            repairBg.gameObject.SetActive(false);
            equipBox.SetActive(true);
            UpdateEquip();
            return;
        }
        equipBox.SetActive(false);
        bool equipped = inventory.IsEquipped(d.id);   // tanlangan qurollar inventarda ko'rinmaydi
        string act = ActionLabel(d, equipped);
        bool isPlate = d.tags != null && d.tags.Contains("plate");
        bool canSeed = ground != null && ground.CanMakeSeeds(d);
        bool canSalvage = isPlate || canSeed || (crafting != null && crafting.CanSalvage(d));
        salvageText.text = isPlate ? "Maydalash" : canSeed ? "Urug' olish" : "Ajratish";

        var sprite = IconDatabase.Item(d.id);
        detailIcon.sprite = sprite;
        detailIconBg.gameObject.SetActive(sprite != null);
        bool canRepair = inventory.CanRepair(d);
        string dualTo = TagVal(d, "dual"), dualOf = TagVal(d, "dual_of");
        bool canMerge = AbilityBonus.Get("cowboy") > 0f && dualTo != null && ItemDatabase.Get(dualTo) != null && inventory.Count(d.id) >= 2;
        bool canSplit = dualOf != null && ItemDatabase.Get(dualOf) != null;   // ajratish medalsiz ham mumkin
        bool showMerge = !canRepair && (canMerge || canSplit);
        mergeBg.gameObject.SetActive(showMerge);
        if (showMerge) mergeText.text = canSplit ? "Ikkiga ajratish" : "Birlashtirish";
        infoBox.offsetMin = new Vector2(sprite != null ? Pad + 190f : Pad, canRepair || showMerge ? 310f : 290f);
        repairBg.gameObject.SetActive(canRepair);
        if (canRepair) repairButton.interactable = inventory.WearFraction(d) > 0.001f;

        detailName.text = d.name;
        string info = Info(d);
        float left = spoilage != null ? spoilage.InventoryLeft(d.id) : -1f;
        if (left >= 0f) info += "\nAynishiga: " + left.ToString("0.0") + " kun";
        if (equipped) info += "\nKiyilgan";
        if (isPlate)
            info += "\n\nMaydalansa: Temir parchasi x1" +
                    (city != null && city.HasPlate(d.id) ? "\nBu davlat raqami albomda bor" : "\nAlbomga qo'ysangiz: maks. sog'liq +" + (city != null ? city.healthPerPlate : 2f));
        else if (canSeed) info += "\n\nUrug' olinsa: " + ground.SeedPreview(d);
        else if (canSalvage) info += "\n\nAjratilsa: " + crafting.SalvagePreview(d);
        if (canRepair) info += "\n\nTa'mir: " + inventory.RepairPreview(d);
        if (showMerge && canSplit) info += "\n\nAjratilsa: " + ItemDatabase.Get(dualOf).name + " x2";
        else if (showMerge) info += "\n\nIkkitasi birlashsa: " + ItemDatabase.Get(dualTo).name;
        detailInfo.text = info;

        actionBg.gameObject.SetActive(act.Length > 0);
        actionText.text = act;
        actionButton.interactable = true;

        // amal va ajratish bitta qatorda; ajratish bo'lmasa, amal butun qatorni egallaydi
        salvageBg.gameObject.SetActive(canSalvage);
        var art = actionBg.rectTransform;
        art.anchorMax = new Vector2(canSalvage && act.Length > 0 ? 0.5f : 1f, 0f);
        art.offsetMax = new Vector2(canSalvage && act.Length > 0 ? -6f : -Pad, 118f);
        var srt = salvageBg.rectTransform;
        srt.anchorMin = new Vector2(act.Length > 0 ? 0.5f : 0f, 0f);
        srt.offsetMin = new Vector2(act.Length > 0 ? 6f : Pad, 30f);
        dropBg.gameObject.SetActive(ground != null);
    }

    static string TagVal(ItemDef d, string key)
    {
        if (d == null || string.IsNullOrEmpty(d.tags)) return null;
        foreach (var t in d.tags.Split(';'))
        {
            var kv = t.Trim().Split('=');
            if (kv.Length == 2 && kv[0].Trim() == key) return kv[1].Trim();
        }
        return null;
    }

    // "Kavboy": ikki bir xil to'pponcha -> qo'shaloq; qo'shaloq -> ikkita oddiy
    void OnMerge()
    {
        var d = ItemDatabase.Get(selectedId);
        if (d == null) return;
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

    void OnRepair()
    {
        var d = ItemDatabase.Get(selectedId);
        if (d != null) inventory.SetNote(inventory.Repair(d));
        lastSig = null;
    }
    void OnDrop()
    {
        var d = ItemDatabase.Get(selectedId);
        if (d != null && d.tags != null && d.tags.Contains("plate"))
        {
            inventory.SetNote(ground != null ? ground.ButcherFromInventory(d.id) : "");
            lastSig = null;
            return;
        }
        if (d == null || ground == null) return;
        int n = inventory.Count(d.id);
        ground.DropFromInventory(d.id, n);
        inventory.SetNote(d.name + " x" + n + " yerga tashlandi");
        lastSig = null;
    }

    void OnSalvage()
    {
        var d = ItemDatabase.Get(selectedId);
        if (d == null || crafting == null) return;
        if (ground != null && ground.CanMakeSeeds(d))
        {
            inventory.SetNote(ground.MakeSeeds(d.id));
            lastSig = null;
            return;
        }
        inventory.SetNote(crafting.Salvage(d));
        lastSig = null;
    }

    void OnAction()
    {
        var d = ItemDatabase.Get(selectedId);
        if (d == null) return;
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

    void Update()
    {
        if (root == null) return;
        bool open = inventory.IsOpen;
        if (root.activeSelf != open) root.SetActive(open);
        if (!open) return;

        ApplyPanel();
        FitGrid();
        foreach (var p in papers) if (p != null && p.color != paperTint) p.color = paperTint;

        string spoilSig = "";
        if (spoilage != null)
            foreach (var d in ItemDatabase.All)
            {
                float l = spoilage.InventoryLeft(d.id);
                if (l >= 0f) spoilSig += l.ToString("0.#");
            }
        string sig = inventory.SaveString() + "|" + inventory.SlotsString() + "|" + inventory.EquipString() + "|" + tab + "|" + selectedId + "|" + spoilSig + "|" + (quick != null ? quick.SaveString() : "") + "|" + inventory.WearString() + "|" + page;
        if (sig != lastSig)
        {
            lastSig = sig;
            Rebuild();
        }

        float w = inventory.TotalWeight;
        weightText.text = string.Format("{0:0.0} / {1:0} kg", w, inventory.MaxWeight);
        weightText.color = w > inventory.MaxWeight ? new Color(0.69f, 0.18f, 0.12f) : (parchSp != null ? Ink : UiKit.TextColor);
        noteText.text = "";   // amallar haqida yozuvlar hozircha ko'rsatilmaydi
    }
}