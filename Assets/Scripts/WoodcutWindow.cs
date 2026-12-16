using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// Daraxt kesish oynasi: asbob tanlash (qo'l / bolta / benzopila) va soat
public class WoodcutWindow : MonoBehaviour
{
    public GroundSystem ground;

    [Header("Kesish")]
    public int handPerHour = 5;          // qo'l bilan soatiga
    public float energyPerHour = 5f;     // har soat uchun energiya
    public int maxHours = 12;
    public string woodItem = "wood";

    [Header("Oyna uyalari (rasmga nisbatan, 0..1)")]
    public Rect toolArea = new Rect(0.100f, 0.474f, 0.283f, 0.370f);
    public Rect prevArea = new Rect(0.078f, 0.292f, 0.043f, 0.079f);
    public Rect nameArea = new Rect(0.167f, 0.292f, 0.150f, 0.079f);
    public Rect nextArea = new Rect(0.362f, 0.292f, 0.042f, 0.079f);
    public Rect midArea = new Rect(0.472f, 0.310f, 0.056f, 0.546f);
    public Rect infoArea = new Rect(0.617f, 0.321f, 0.283f, 0.522f);
    public Rect closeArea = new Rect(0.085f, 0.123f, 0.314f, 0.094f);
    public Rect cutArea = new Rect(0.601f, 0.123f, 0.314f, 0.094f);
    public Color slotColor = new Color(0.27f, 0.21f, 0.16f, 1f);

    static readonly Color Cream = new Color(0.95f, 0.9f, 0.8f, 1f);

    GameObject popup;
    RectTransform toolRt, prevRt, nameRt, nextRt, midRt, infoRt, closeRt, cutRt;
    Image toolIcon;
    Text toolText, nameText, timeText, costText, infoText, noteText;
    Button cutBtn, prevBtn, nextBtn;
    readonly List<string> tools = new List<string>();   // "" = qo'l
    int toolIndex;
    int hours = 1;
    string note = "";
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

    public void Open()
    {
        if (popup == null || Inv == null) return;
        note = "";
        RefreshTools();
        toolIndex = tools.Count - 1;   // eng kuchli asbob oldindan tanlanadi
        hours = 1;
        lastSig = null;
        popup.SetActive(true);
    }

    public void Close() { if (popup != null) popup.SetActive(false); }

    // ---------- mantiq ----------

    void RefreshTools()
    {
        string cur = toolIndex < tools.Count ? tools[toolIndex] : "";
        tools.Clear();
        tools.Add("");
        var list = new List<ItemDef>();
        foreach (var d in ItemDatabase.All)
            if (Inventory.Num(d, "woodhour") > 0f && Inv.Has(d.id)) list.Add(d);
        list.Sort((a, b) => Inventory.Num(a, "woodhour").CompareTo(Inventory.Num(b, "woodhour")));
        foreach (var d in list) tools.Add(d.id);
        int i = tools.IndexOf(cur);
        toolIndex = i >= 0 ? i : Mathf.Clamp(toolIndex, 0, tools.Count - 1);
    }

    ItemDef Tool { get { return toolIndex < tools.Count ? ItemDatabase.Get(tools[toolIndex]) : null; } }

    int PerHour(ItemDef t)
    {
        float b = t == null ? handPerHour : Inventory.Num(t, "woodhour");
        return Mathf.RoundToInt(b * (1f + AbilityBonus.Get("woodcut") / 100f));   // "O'rmonchi"
    }
    string Fuel(ItemDef t) { return t != null ? Inventory.Str(t, "fuel") : null; }
    int FuelPerHour(ItemDef t) { return t != null ? Mathf.RoundToInt(Inventory.Num(t, "fuelhour")) : 0; }

    // bir soat kesishga nima xalaqit beradi (null = hech narsa)
    string Blocked(ItemDef t)
    {
        if (ground == null || ground.Busy()) return "Hozir mumkin emas";
        if (!ground.CanChopHere()) return "Bu yerda daraxt yo'q";
        if (t != null && !Inv.Has(t.id)) return t.name + " yo'q";
        string f = Fuel(t);
        int fph = FuelPerHour(t);
        if (f != null && fph > 0 && Inv.Count(f) < fph)
        {
            var fd = ItemDatabase.Get(f);
            return (fd != null ? fd.name : f) + " yetmaydi";
        }
        if (Stats != null && Stats.energy < energyPerHour) return "Energiya yetarli emas";
        return null;
    }

    void Step(int d)
    {
        if (tools.Count == 0) return;
        toolIndex = (toolIndex + d + tools.Count) % tools.Count;
        note = "";
        lastSig = null;
    }

    void AddHours(int d)
    {
        hours = Mathf.Clamp(hours + d, 1, maxHours);
        note = "";
        lastSig = null;
    }

    void DoCut()
    {
        var t = Tool;
        string why = Blocked(t);
        if (why != null) { note = why; lastSig = null; return; }

        string f = Fuel(t);
        int fph = FuelPerHour(t);
        bool wear = t != null && Inventory.Num(t, "dur") > 0f;
        int done = 0;
        string broken = null;
        for (int h = 0; h < hours; h++)
        {
            why = Blocked(t);
            if (why != null) break;
            if (f != null && fph > 0) Inv.Remove(f, fph);
            if (Stats != null) Stats.energy = Mathf.Max(0f, Stats.energy - energyPerHour);
            if (wear)
            {
                string b = Inv.UseDurability(t.id);
                if (b != null) broken = b;
            }
            done++;
        }

        int n = done * PerHour(t);
        ground.AddToGround(Travel.PlayerCell, woodItem, n);
        Travel.AddDays(done / 24f);
        var w = ItemDatabase.Get(woodItem);
        note = "Daraxt kesildi: " + (w != null ? w.name : woodItem) + " x" + n;
        if (done < hours && why != null) note += "\n" + done + " soatdan keyin to'xtadi: " + why;
        if (broken != null) note += "\n" + broken;
        Travel.SetMessage(note.Replace("\n", ". "));
        RefreshTools();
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

    Image SkinBtn(Transform parent, string label, UnityEngine.Events.UnityAction act, int size, Sprite sp, out Text t)
    {
        Image b;
        t = UiKit.MakeButton(parent, label, act, size, out b);
        if (sp != null)
        {
            b.sprite = sp;
            b.color = Color.white;
            if (sp.border != Vector4.zero) b.type = Image.Type.Sliced;
            t.color = new Color(0.22f, 0.16f, 0.10f, 1f);
        }
        t.fontStyle = FontStyle.Bold;
        var bb = b.GetComponent<Button>();
        var cb = bb.colors;
        cb.disabledColor = new Color(0.55f, 0.55f, 0.55f, 1f);
        bb.colors = cb;
        return b;
    }

    Button ArrowBtn(string n, RectTransform parent, Sprite arrow, bool flip, UnityEngine.Events.UnityAction act)
    {
        var bg = UiKit.NewImage(n, parent, new Color(1f, 1f, 1f, 0.01f), null);
        UiKit.Place(bg.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        var b = bg.gameObject.AddComponent<Button>();
        b.targetGraphic = bg;
        b.onClick.AddListener(act);
        if (arrow != null)
        {
            var img = UiKit.NewImage("Icon", bg.transform, Color.white, arrow);
            img.preserveAspect = true;
            img.raycastTarget = false;
            UiKit.Place(img.rectTransform, new Vector2(0.1f, 0.1f), new Vector2(0.9f, 0.9f), Vector2.zero, Vector2.zero);
            if (flip) img.rectTransform.localScale = new Vector3(-1f, 1f, 1f);
        }
        else
        {
            var t = UiKit.NewText("T", bg.transform, 40, TextAnchor.MiddleCenter);
            UiKit.Place(t.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            t.color = Cream;
            t.text = flip ? "<" : ">";
        }
        return b;
    }

    Text CreamText(string n, Transform parent, int size, TextAnchor a)
    {
        var t = UiKit.NewText(n, parent, size, a);
        t.color = Cream;
        return t;
    }

    void Build()
    {
        var winSp = IconDatabase.Load("Icons/ui_wood_window");
        var arrowSp = IconDatabase.Load("Icons/ui_icon_arrow");
        var clockSp = IconDatabase.Load("Icons/ui_icon_clock");
        var enSp = IconDatabase.Load("Icons/ui_icon_energy");
        var btnGreenSp = IconDatabase.Load("Icons/ui_btn_green");
        var btnLightSp = IconDatabase.Load("Icons/ui_btn_light");
        var btnFrameSp = IconDatabase.Load("Icons/ui_btn_frame");

        var canvas = UiKit.MakeCanvas("WoodUI", 25);
        var dim = UiKit.NewImage("WoodPopup", canvas.transform, new Color(0f, 0f, 0f, 0.6f), null);
        popup = dim.gameObject;
        UiKit.Place(dim.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

        var holder = UiKit.NewRect("Holder", dim.transform);
        UiKit.Place(holder, new Vector2(0.04f, 0.04f), new Vector2(0.96f, 0.96f), Vector2.zero, Vector2.zero);
        var win = UiKit.NewRect("Window", holder);
        UiKit.Place(win, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        var fit = win.gameObject.AddComponent<AspectRatioFitter>();
        fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
        fit.aspectRatio = winSp != null ? winSp.rect.width / Mathf.Max(1f, winSp.rect.height) : 1.78f;

        // uyalar ichi shaffof: orqasiga to'q fon, ustiga ramka
        var back = UiKit.NewImage("Back", win, slotColor, null);
        UiKit.Place(back.rectTransform, new Vector2(0.02f, 0.02f), new Vector2(0.98f, 0.98f), Vector2.zero, Vector2.zero);
        var frame = UiKit.NewImage("Frame", win, winSp != null ? Color.white : new Color(0.2f, 0.15f, 0.1f), winSp);
        UiKit.Place(frame.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

        // chap: asbob rasmi
        toolRt = UiKit.NewRect("Tool", win);
        toolIcon = UiKit.NewImage("Icon", toolRt, Color.white, null);
        toolIcon.preserveAspect = true;
        toolIcon.raycastTarget = false;
        UiKit.Place(toolIcon.rectTransform, Vector2.zero, Vector2.one, new Vector2(20f, 20f), new Vector2(-20f, -20f));
        toolText = CreamText("Name", toolRt, 40, TextAnchor.MiddleCenter);
        toolText.fontStyle = FontStyle.Bold;
        UiKit.Place(toolText.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

        // strelkalar va asbob nomi
        prevRt = UiKit.NewRect("Prev", win);
        prevBtn = ArrowBtn("Btn", prevRt, arrowSp, true, () => Step(-1));
        nextRt = UiKit.NewRect("Next", win);
        nextBtn = ArrowBtn("Btn", nextRt, arrowSp, false, () => Step(1));
        nameRt = UiKit.NewRect("ToolName", win);
        nameText = CreamText("T", nameRt, 28, TextAnchor.MiddleCenter);
        nameText.fontStyle = FontStyle.Bold;
        nameText.resizeTextForBestFit = true;
        nameText.resizeTextMinSize = 14;
        nameText.resizeTextMaxSize = 28;
        UiKit.Place(nameText.rectTransform, Vector2.zero, Vector2.one, new Vector2(6f, 2f), new Vector2(-6f, -2f));

        // o'rta ustun: soat, vaqt, + / -, energiya
        midRt = UiKit.NewRect("Middle", win);
        var clock = UiKit.NewImage("Clock", midRt, Cream, clockSp != null ? clockSp : UiKit.Circle);
        clock.preserveAspect = true;
        clock.raycastTarget = false;
        UiKit.Place(clock.rectTransform, new Vector2(0.08f, 0.82f), new Vector2(0.92f, 0.97f), Vector2.zero, Vector2.zero);
        timeText = CreamText("Time", midRt, 30, TextAnchor.MiddleCenter);
        timeText.fontStyle = FontStyle.Bold;
        timeText.horizontalOverflow = HorizontalWrapMode.Overflow;
        UiKit.Place(timeText.rectTransform, new Vector2(0f, 0.72f), new Vector2(1f, 0.81f), Vector2.zero, Vector2.zero);
        Text pt, mt;
        var plus = SkinBtn(midRt, "+", () => AddHours(1), 44, btnFrameSp, out pt);
        UiKit.Place(plus.rectTransform, new Vector2(0.06f, 0.53f), new Vector2(0.94f, 0.68f), Vector2.zero, Vector2.zero);
        pt.color = Cream;
        var minus = SkinBtn(midRt, "-", () => AddHours(-1), 44, btnFrameSp, out mt);
        UiKit.Place(minus.rectTransform, new Vector2(0.06f, 0.34f), new Vector2(0.94f, 0.49f), Vector2.zero, Vector2.zero);
        mt.color = Cream;
        var en = UiKit.NewImage("Energy", midRt, new Color(1f, 0.85f, 0.4f), enSp != null ? enSp : UiKit.Circle);
        en.preserveAspect = true;
        en.raycastTarget = false;
        UiKit.Place(en.rectTransform, new Vector2(0.12f, 0.15f), new Vector2(0.88f, 0.28f), Vector2.zero, Vector2.zero);
        costText = CreamText("Cost", midRt, 28, TextAnchor.MiddleCenter);
        costText.fontStyle = FontStyle.Bold;
        costText.horizontalOverflow = HorizontalWrapMode.Overflow;
        UiKit.Place(costText.rectTransform, new Vector2(0f, 0.03f), new Vector2(1f, 0.14f), Vector2.zero, Vector2.zero);

        // o'ng: ma'lumot
        infoRt = UiKit.NewRect("Info", win);
        infoText = CreamText("T", infoRt, 26, TextAnchor.UpperLeft);
        infoText.lineSpacing = 1.1f;
        infoText.supportRichText = true;
        UiKit.Place(infoText.rectTransform, Vector2.zero, Vector2.one, new Vector2(22f, 90f), new Vector2(-22f, -20f));
        noteText = CreamText("Note", infoRt, 24, TextAnchor.LowerCenter);
        noteText.color = new Color(1f, 0.82f, 0.45f);
        UiKit.Place(noteText.rectTransform, Vector2.zero, new Vector2(1f, 0f), new Vector2(16f, 12f), new Vector2(-16f, 90f));

        // pastki tugmalar
        Text t1, t2;
        var cl = SkinBtn(win, "Yopish", Close, 36, btnLightSp, out t1);
        closeRt = cl.rectTransform;
        var cu = SkinBtn(win, "Kesish", DoCut, 36, btnGreenSp, out t2);
        cutRt = cu.rectTransform;
        cutBtn = cu.GetComponent<Button>();

        ApplyAreas();
    }

    void ApplyAreas()
    {
        if (toolRt == null) return;
        PlaceArea(toolRt, toolArea);
        PlaceArea(prevRt, prevArea);
        PlaceArea(nameRt, nameArea);
        PlaceArea(nextRt, nextArea);
        PlaceArea(midRt, midArea);
        PlaceArea(infoRt, infoArea);
        PlaceArea(closeRt, closeArea);
        PlaceArea(cutRt, cutArea);
    }

    void Refresh()
    {
        RefreshTools();
        var t = Tool;
        int ph = PerHour(t);
        string tname = t != null ? t.name : "Qo'l";

        Sprite sp = t != null ? IconDatabase.Item(t.id) : IconDatabase.Load("Icons/ui_icon_hand");
        toolIcon.sprite = sp;
        toolIcon.enabled = sp != null;
        toolText.text = sp != null ? "" : tname;
        nameText.text = tname;
        prevBtn.interactable = nextBtn.interactable = tools.Count > 1;

        timeText.text = hours + ":00";
        costText.text = "-" + Mathf.RoundToInt(energyPerHour * hours);

        var sb = new System.Text.StringBuilder();
        sb.Append("<b>" + tname + "</b>\n\n");
        sb.Append("Soatiga: " + ph + " ta yog'och\n");
        sb.Append("Energiya: soatiga -" + Mathf.RoundToInt(energyPerHour) + "\n");
        string f = Fuel(t);
        int fph = FuelPerHour(t);
        if (f != null && fph > 0)
        {
            var fd = ItemDatabase.Get(f);
            sb.Append((fd != null ? fd.name : f) + ": soatiga -" + fph + " (sizda " + Inv.Count(f) + ")\n");
        }
        if (t != null && Inventory.Num(t, "dur") > 0f) sb.Append("Har soatda chidamliligi kamayadi\n");
        sb.Append("\n<b>" + hours + " soatda: " + ph * hours + " ta yog'och</b>\n");
        if (Stats != null) sb.Append("Sizdagi energiya: " + Mathf.FloorToInt(Stats.energy));
        infoText.text = sb.ToString();

        string why = Blocked(t);
        cutBtn.interactable = why == null;
        noteText.text = note.Length > 0 ? note : (why ?? "");
    }

    void Update()
    {
        if (popup == null || !popup.activeSelf) return;
        if (ground == null || !ground.IsOpen || Travel == null || Travel.locked) { Close(); return; }
        ApplyAreas();
        string sig = Inv.SaveString() + "|" + toolIndex + "|" + hours + "|" + note + "|" +
                     (Stats != null ? Mathf.FloorToInt(Stats.energy) : 0) + "|" + Travel.PlayerCell;
        if (sig != lastSig)
        {
            lastSig = sig;
            Refresh();
        }
    }
}