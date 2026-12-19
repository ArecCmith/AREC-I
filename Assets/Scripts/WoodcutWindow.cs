using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// Daraxt kesish oynasi (ui_fish_window rasmi, baliq ovi oynasi bilan bir xil tuzilish):
// chap tepada asbob (qo'l / bolta / benzopila), pastda soat va - / +,
// pastki qatorda "asbob = yog'och xN", o'ngda sarf yoki kesilgan yog'och.
public class WoodcutWindow : MonoBehaviour
{
    public GroundSystem ground;

    [Header("Kesish")]
    public int handPerHour = 5;          // qo'l bilan soatiga
    public float energyPerHour = 5f;     // har soat uchun energiya
    public int maxHours = 12;
    public string woodItem = "wood";

    [Header("Oyna uyalari (ui_fish_window rasmiga nisbatan, 0..1)")]
    public Rect toolArea = new Rect(0.2597f, 0.6389f, 0.0848f, 0.1508f);
    public Rect toolPrevArea = new Rect(0.1734f, 0.6759f, 0.0439f, 0.0780f);
    public Rect toolNextArea = new Rect(0.3869f, 0.6759f, 0.0432f, 0.0780f);
    public Rect clockArea = new Rect(0.2597f, 0.3942f, 0.0841f, 0.1508f);
    public Rect minusArea = new Rect(0.1734f, 0.4312f, 0.0439f, 0.0780f);
    public Rect plusArea = new Rect(0.3869f, 0.4312f, 0.0432f, 0.0780f);
    public Rect eqLeftArea = new Rect(0.2418f, 0.1944f, 0.0432f, 0.0767f);
    public Rect eqSignArea = new Rect(0.2850f, 0.1944f, 0.0342f, 0.0767f);
    public Rect eqRightArea = new Rect(0.3192f, 0.1958f, 0.0439f, 0.0754f);
    public Rect resultArea = new Rect(0.5208f, 0.1746f, 0.3542f, 0.6481f);
    public Rect closeArea = new Rect(0.3051f, 0.0635f, 0.1838f, 0.0661f);
    public Rect cutArea = new Rect(0.5089f, 0.0635f, 0.1845f, 0.0661f);

    static readonly Color Ink = new Color(0.25f, 0.17f, 0.10f, 1f);
    static readonly Color Cream = new Color(0.95f, 0.9f, 0.8f, 1f);
    static readonly Color Gold = new Color(1f, 0.85f, 0.45f, 1f);

    GameObject popup;
    RectTransform win, toolRt, toolPrevRt, toolNextRt, clockRt, minusRt, plusRt;
    RectTransform eqLeftRt, eqSignRt, eqRightRt, resultRt, closeRt, cutRt;
    Image toolIcon, eqToolIcon, eqWoodIcon, resultIcon;
    Text toolFallback, eqToolFallback, timeText, eqWoodText, infoText, resultText, cutText;
    readonly List<string> tools = new List<string>();   // "" = qo'l
    int toolIndex;
    int hours = 1;
    int cutTotal;     // shu oyna ochilgandan beri kesilgan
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
        RefreshTools();
        toolIndex = tools.Count - 1;   // eng kuchli asbob oldindan tanlanadi
        hours = 1;
        cutTotal = 0;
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
        lastSig = null;
    }

    // energiya yetadigan eng ko'p soat (kamida 1)
    int MaxHoursNow()
    {
        int byEnergy = Stats != null && energyPerHour > 0f ? Mathf.FloorToInt(Stats.energy / energyPerHour) : maxHours;
        return Mathf.Max(1, Mathf.Min(maxHours, byEnergy));
    }

    void AddHours(int d)
    {
        hours = Mathf.Clamp(hours + d, 1, MaxHoursNow());
        lastSig = null;
    }

    void DoCut()
    {
        var t = Tool;
        string why = Blocked(t);
        if (why != null) { Travel.SetMessage(why); return; }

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
        cutTotal += n;
        Travel.AddDays(done / 24f);
        string msg = null;
        if (done < hours && why != null) msg = done + " soatdan keyin to'xtadi: " + why;
        if (broken != null) msg = msg != null ? msg + ". " + broken : broken;
        if (msg != null) Travel.SetMessage(msg);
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

    RectTransform SymbolBtn(string n, string symbol, UnityEngine.Events.UnityAction act)
    {
        var rt = Click(n, act);
        var t = Label("T", rt, 44, Ink, TextAnchor.MiddleCenter);
        t.fontStyle = FontStyle.Bold;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        UiKit.Place(t.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        t.text = symbol;
        return rt;
    }

    RectTransform Arrow(string n, Sprite arrowSp, bool flip, UnityEngine.Events.UnityAction act)
    {
        if (arrowSp == null) return SymbolBtn(n, flip ? "<" : ">", act);
        var rt = Click(n, act);
        var img = UiKit.NewImage("Icon", rt, Ink, arrowSp);
        img.preserveAspect = true;
        img.raycastTarget = false;
        UiKit.Place(img.rectTransform, new Vector2(0.15f, 0.15f), new Vector2(0.85f, 0.85f), Vector2.zero, Vector2.zero);
        if (flip) img.rectTransform.localScale = new Vector3(-1f, 1f, 1f);
        return rt;
    }

    void Build()
    {
        var winSp = IconDatabase.Load("Icons/ui/ui_fish_window") ?? IconDatabase.Load("Icons/ui_fish_window");
        var arrowSp = IconDatabase.Load("Icons/ui_icon_arrow");
        var clockSp = IconDatabase.Load("Icons/ui_icon_clock");

        var canvas = UiKit.MakeCanvas("WoodUI", 25);
        var dim = UiKit.NewImage("WoodPopup", canvas.transform, new Color(0f, 0f, 0f, 0.6f), null);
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

        // chap tepa: asbob
        toolIcon = SlotIcon("Tool", out toolRt, out toolFallback);
        toolPrevRt = Arrow("ToolPrev", arrowSp, true, () => Step(-1));
        toolNextRt = Arrow("ToolNext", arrowSp, false, () => Step(1));

        // chap past: soat va - / +
        clockRt = UiKit.NewRect("Clock", win);
        var clock = UiKit.NewImage("Icon", clockRt, Color.white, clockSp != null ? clockSp : UiKit.Circle);
        clock.preserveAspect = true;
        clock.raycastTarget = false;
        UiKit.Place(clock.rectTransform, new Vector2(0.15f, 0.38f), new Vector2(0.85f, 0.95f), Vector2.zero, Vector2.zero);
        timeText = Label("Time", clockRt, 30, Ink, TextAnchor.MiddleCenter);
        timeText.fontStyle = FontStyle.Bold;
        timeText.horizontalOverflow = HorizontalWrapMode.Overflow;
        UiKit.Place(timeText.rectTransform, new Vector2(0f, 0.02f), new Vector2(1f, 0.36f), Vector2.zero, Vector2.zero);
        minusRt = SymbolBtn("Minus", "-", () => AddHours(-1));
        plusRt = SymbolBtn("Plus", "+", () => AddHours(1));

        // pastda: asbob = yog'och xN
        eqToolIcon = SlotIcon("EqTool", out eqLeftRt, out eqToolFallback);
        eqSignRt = UiKit.NewRect("EqSign", win);
        var eq = Label("T", eqSignRt, 44, Cream, TextAnchor.MiddleCenter);
        eq.fontStyle = FontStyle.Bold;
        eq.horizontalOverflow = HorizontalWrapMode.Overflow;
        UiKit.Place(eq.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        eq.text = "=";
        Text dummy;
        eqWoodIcon = SlotIcon("EqWood", out eqRightRt, out dummy);
        UiKit.Place(eqWoodIcon.rectTransform, new Vector2(0f, 0.25f), Vector2.one, new Vector2(4f, 0f), new Vector2(-4f, -4f));
        eqWoodText = Label("Count", eqRightRt, 20, Ink, TextAnchor.LowerCenter);
        eqWoodText.fontStyle = FontStyle.Bold;
        eqWoodText.horizontalOverflow = HorizontalWrapMode.Overflow;
        UiKit.Place(eqWoodText.rectTransform, Vector2.zero, new Vector2(1f, 0.32f), Vector2.zero, Vector2.zero);

        // o'ng: oldin sarf, keyin kesilgan yog'och
        resultRt = UiKit.NewRect("Result", win);
        infoText = Label("Info", resultRt, 30, Ink, TextAnchor.MiddleCenter);
        infoText.fontStyle = FontStyle.Bold;
        infoText.lineSpacing = 1.3f;
        UiKit.Place(infoText.rectTransform, Vector2.zero, Vector2.one, new Vector2(20f, 20f), new Vector2(-20f, -20f));
        resultIcon = UiKit.NewImage("Wood", resultRt, Color.white, null);
        resultIcon.preserveAspect = true;
        resultIcon.raycastTarget = false;
        UiKit.Place(resultIcon.rectTransform, new Vector2(0.25f, 0.35f), new Vector2(0.75f, 0.8f), Vector2.zero, Vector2.zero);
        resultText = Label("Count", resultRt, 44, Ink, TextAnchor.MiddleCenter);
        resultText.fontStyle = FontStyle.Bold;
        resultText.horizontalOverflow = HorizontalWrapMode.Overflow;
        UiKit.Place(resultText.rectTransform, new Vector2(0f, 0.18f), new Vector2(1f, 0.33f), Vector2.zero, Vector2.zero);

        // pastki tugmalar
        closeRt = Click("Close", Close);
        var ct = Label("Label", closeRt, 30, Cream, TextAnchor.MiddleCenter);
        ct.fontStyle = FontStyle.Bold;
        UiKit.Place(ct.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        ct.text = "Yopish";
        cutRt = Click("Cut", DoCut);
        cutText = Label("Label", cutRt, 30, Gold, TextAnchor.MiddleCenter);
        cutText.fontStyle = FontStyle.Bold;
        UiKit.Place(cutText.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        cutText.text = "Kesish";

        ApplyAreas();
    }

    void ApplyAreas()
    {
        if (toolRt == null) return;
        PlaceArea(toolRt, toolArea);
        PlaceArea(toolPrevRt, toolPrevArea);
        PlaceArea(toolNextRt, toolNextArea);
        PlaceArea(clockRt, clockArea);
        PlaceArea(minusRt, minusArea);
        PlaceArea(plusRt, plusArea);
        PlaceArea(eqLeftRt, eqLeftArea);
        PlaceArea(eqSignRt, eqSignArea);
        PlaceArea(eqRightRt, eqRightArea);
        PlaceArea(resultRt, resultArea);
        PlaceArea(closeRt, closeArea);
        PlaceArea(cutRt, cutArea);
    }

    void SetToolIcon(Image img, Text fallback, ItemDef t)
    {
        Sprite sp = t != null ? IconDatabase.Item(t.id) : IconDatabase.Load("Icons/ui_icon_hand");
        img.sprite = sp;
        img.enabled = sp != null;
        fallback.text = sp != null ? "" : (t != null ? t.name : "Qo'l");
    }

    void Refresh()
    {
        RefreshTools();
        var t = Tool;
        int ph = PerHour(t);

        SetToolIcon(toolIcon, toolFallback, t);
        SetToolIcon(eqToolIcon, eqToolFallback, t);
        toolPrevRt.gameObject.SetActive(tools.Count > 1);
        toolNextRt.gameObject.SetActive(tools.Count > 1);

        hours = Mathf.Clamp(hours, 1, MaxHoursNow());   // energiya kamaysa, soat ham kamayadi
        timeText.text = hours + ":00";

        var woodSp = IconDatabase.Item(woodItem);
        eqWoodIcon.sprite = woodSp;
        eqWoodIcon.enabled = woodSp != null;
        eqWoodText.text = "x" + ph * hours;

        bool any = cutTotal > 0;
        infoText.gameObject.SetActive(!any);
        resultIcon.gameObject.SetActive(any);
        resultText.gameObject.SetActive(any);
        string why = Blocked(t);
        if (!any)
        {
            var sb = new System.Text.StringBuilder();
            sb.Append("Vaqt: " + hours + " soat\n");
            sb.Append("Energiya: -" + Mathf.RoundToInt(energyPerHour * hours));
            string f = Fuel(t);
            int fph = FuelPerHour(t);
            if (f != null && fph > 0)
            {
                var fd = ItemDatabase.Get(f);
                sb.Append("\n" + (fd != null ? fd.name : f) + ": -" + fph * hours + " (sizda " + Inv.Count(f) + ")");
            }
            if (why != null) sb.Append("\n\n<size=24>" + why + "</size>");
            infoText.text = sb.ToString();
        }
        else
        {
            resultIcon.sprite = woodSp;
            resultIcon.enabled = woodSp != null;
            resultText.text = "x " + cutTotal;
        }
        cutText.color = why == null ? Gold : new Color(0.6f, 0.58f, 0.55f, 1f);
    }

    void Update()
    {
        if (popup == null || !popup.activeSelf) return;
        if (ground == null || !ground.IsOpen || Travel == null || Travel.locked) { Close(); return; }
        ApplyAreas();
        string sig = Inv.SaveString() + "|" + toolIndex + "|" + hours + "|" + cutTotal + "|" +
                     (Stats != null ? Mathf.FloorToInt(Stats.energy) : 0) + "|" + Travel.PlayerCell;
        if (sig != lastSig)
        {
            lastSig = sig;
            Refresh();
        }
    }
}
