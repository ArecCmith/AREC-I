using UnityEngine;
using UnityEngine.UI;

// Dam olish oynasi (ui_rest_window rasmi): chapda joy sahnasi (tabiat / chodir / uy),
// o'rtada 1–24 soatlik spidometr (strelka −/+ bilan silliq yuradi), o'ngda natija.
// Cheklov yo'q: energiya to'lsa ham vaqt o'tkazish uchun uxlash mumkin; ovqat/suv tugasa sog'liq kamayadi.
public class RestSystem : MonoBehaviour
{
    public TravelController travel;
    public SurvivalStats stats;
    public EncounterSystem encounters;

    public int maxRestHours = 24;   // spidometr 1..24
    public int autoRestHours = 8;
    public int defaultHours = 8;

    // GroundSystem ulaydi: shu katakda uy bormi va qaysi biri eng yaxshisi
    public System.Func<int, bool> HouseAt;
    public System.Func<int, ItemDef> BestHouseAt;

    [Header("Joylar (ui_rest_window rasmiga nisbatan, 0..1)")]
    public Rect rFrame = new Rect(0.0372f, 0.0410f, 0.9249f, 0.9180f);
    public Rect rPlaceHead = new Rect(0.0990f, 0.7870f, 0.2128f, 0.0741f);
    public Rect rPlacePic = new Rect(0.0930f, 0.2857f, 0.2247f, 0.4868f);
    public Rect rResultHead = new Rect(0.6875f, 0.7870f, 0.2128f, 0.0741f);
    public Rect rResult = new Rect(0.6801f, 0.2857f, 0.2277f, 0.4868f);
    public Rect rHours = new Rect(0.4613f, 0.4974f, 0.0744f, 0.0344f);
    public Rect rMinus = new Rect(0.4412f, 0.3320f, 0.0432f, 0.0767f);
    public Rect rPlus = new Rect(0.5156f, 0.3320f, 0.0439f, 0.0767f);
    public Rect rCancel = new Rect(0.1004f, 0.1058f, 0.2009f, 0.0741f);
    public Rect rOk = new Rect(0.6994f, 0.1058f, 0.2024f, 0.0741f);

    [Header("Spidometr")]
    public Vector2 gaugePivot = new Vector2(0.4993f, 0.5516f);   // strelka o'qi (rasmga nisbatan)
    public float needleLength = 0.1085f;                         // rasm balandligiga nisbatan
    public float angleAt12 = 90f;                                // 12 soat: tepada
    public float degPerHour = 9f;                                // 1 soat = 9 gradus (1 — chapda, 24 — o'ngda)
    public float needleSpeed = 10f;
    [Range(0.5f, 1f)] public float windowSize = 0.9f;

    static readonly Color Ink = new Color(0.22f, 0.16f, 0.10f, 1f);
    static readonly Color Cream = new Color(0.95f, 0.9f, 0.8f, 1f);

    bool open;
    int hours;
    float needleHours;
    GameObject root;
    RectTransform frameRt, winRt, needleRt;
    Text hoursText, placeTitle, resultText;
    Image placePic;
    Sprite openSp, tentSp, houseSp;

    public void Open()
    {
        if (travel == null || stats == null || stats.IsDead || travel.locked || travel.IsMoving) return;
        open = true;
        hours = Mathf.Clamp(defaultHours, 1, Mathf.Max(1, maxRestHours));
        needleHours = hours;
    }

    public void Close() { open = false; }

    void Start()
    {
        BuildUi();
        root.SetActive(false);
    }

    bool InHouse()
    {
        return HouseAt != null && travel != null && HouseAt(travel.PlayerCell);
    }

    // 0 — ochiq joy, 1 — chodir, 2 — uy
    int PlaceKind()
    {
        if (!InHouse()) return 0;
        var h = BestHouseAt != null ? BestHouseAt(travel.PlayerCell) : null;
        if (h != null && (h.id == "tent" || (h.tags != null && h.tags.Contains("tier1")))) return 1;
        return 2;
    }

    public void DoRest(int hrs, bool forced)
    {
        if (travel == null || stats == null || stats.IsDead || travel.locked || travel.IsMoving) return;
        bool house = InHouse();
        float e0 = stats.energy, h0 = stats.health, f0 = stats.food, w0 = stats.water;

        stats.resting = true;
        stats.restInHouse = house;
        if (encounters != null) encounters.suppressEncounters = true;
        travel.AddDays(hrs / 24f);
        if (encounters != null) encounters.suppressEncounters = false;
        stats.resting = false;
        stats.restInHouse = false;

        float dh = stats.health - h0;
        string m = (forced ? "Charchadingiz. " : "") + hrs + " soat dam oldingiz" + (house ? " (uyda)" : "") +
                   ": energiya +" + Mathf.RoundToInt(stats.energy - e0) +
                   ", sog'liq " + (dh >= 0f ? "+" : "") + Mathf.RoundToInt(dh) +
                   ", ovqat -" + Mathf.RoundToInt(f0 - stats.food) +
                   ", suv -" + Mathf.RoundToInt(w0 - stats.water);
        travel.SetMessage(m);
        open = false;
        if (!forced) TaskSystem.Report("rest");
    }

    void Update()
    {
        if (travel == null || stats == null || root == null) return;

        // energiya tugasa, majburiy dam olish
        if (stats.energy <= 0f && !stats.IsDead && !travel.locked && !travel.IsMoving && !ScreenBlink.Busy)
            ScreenBlink.Play(() => DoRest(autoRestHours, true));

        if (travel.locked || stats.IsDead) open = false;
        if (root.activeSelf != open) root.SetActive(open);
        if (!open) return;

        ApplyFrame();

        // strelka mashinadagidek silliq yuradi
        needleHours = Mathf.MoveTowards(needleHours, hours, needleSpeed * Time.unscaledDeltaTime);
        PlaceNeedle();
        hoursText.text = hours + " soat";

        int kind = PlaceKind();
        placeTitle.text = kind == 2 ? "Uyda" : kind == 1 ? "Chodirda" : "Tabiat qo'ynida";
        var sp = kind == 2 ? houseSp : kind == 1 ? tentSp : openSp;
        placePic.sprite = sp;
        placePic.enabled = sp != null;

        bool house = kind > 0;
        float df, dw, de, dh;
        stats.RestPreview(hours / 24f, travel.CurrentBiome, house, out df, out dw, out de, out dh);
        resultText.text =
            "Energiya:  " + Signed(de) + "\n" +
            "Sog'liq:  " + Signed(dh) + "\n" +
            "Ovqat:  " + Signed(-df) + "\n" +
            "Suv:  " + Signed(-dw) +
            (dh < 0f ? "\n\n<size=22><color=#8E2A1C>Ovqat yoki suv yetmaydi: sog'liq kamayadi</color></size>" : "");
    }

    static string Signed(float v)
    {
        int n = Mathf.RoundToInt(v);
        string col = n > 0 ? "#2F6A1F" : n < 0 ? "#A2311F" : "#3A2A17";
        return "<color=" + col + ">" + (n > 0 ? "+" : "") + n + "</color>";
    }

    // ---------- ko'rinish ----------

    static void PlaceArea(RectTransform rt, Rect r)
    {
        rt.anchorMin = new Vector2(r.xMin, r.yMin);
        rt.anchorMax = new Vector2(r.xMax, r.yMax);
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }

    RectTransform Area(string n, Rect r)
    {
        var rt = UiKit.NewRect(n, winRt);
        PlaceArea(rt, r);
        return rt;
    }

    Text AreaText(string n, Rect r, int size, Color c, TextAnchor a)
    {
        var t = UiKit.NewText(n, Area(n, r), size, a);
        t.color = c;
        t.fontStyle = FontStyle.Bold;
        t.raycastTarget = false;
        t.resizeTextForBestFit = true;
        t.resizeTextMinSize = 10;
        t.resizeTextMaxSize = size;
        UiKit.Place(t.rectTransform, Vector2.zero, Vector2.one, new Vector2(8f, 2f), new Vector2(-8f, -2f));
        return t;
    }

    // rasmdagi tugma ustida ko'rinmas bosiladigan joy
    Image HitArea(string n, Rect r, UnityEngine.Events.UnityAction act)
    {
        var img = UiKit.NewImage(n, winRt, new Color(1f, 1f, 1f, 0f), null);
        PlaceArea(img.rectTransform, r);
        var b = img.gameObject.AddComponent<Button>();
        b.targetGraphic = img;
        b.onClick.AddListener(act);
        return img;
    }

    void ApplyFrame()
    {
        if (frameRt == null || winRt == null || rFrame.width <= 0f || rFrame.height <= 0f) return;
        float m = (1f - windowSize) * 0.5f;
        UiKit.Place(frameRt, new Vector2(m, m), new Vector2(1f - m, 1f - m), Vector2.zero, Vector2.zero);
        winRt.anchorMin = new Vector2(-rFrame.x / rFrame.width, -rFrame.y / rFrame.height);
        winRt.anchorMax = new Vector2((1f - rFrame.x) / rFrame.width, (1f - rFrame.y) / rFrame.height);
        winRt.offsetMin = Vector2.zero;
        winRt.offsetMax = Vector2.zero;
    }

    void PlaceNeedle()
    {
        if (needleRt == null) return;
        float h = winRt.rect.height * needleLength;
        needleRt.sizeDelta = new Vector2(h * 0.25f, h);
        float ang = angleAt12 - (needleHours - 12f) * degPerHour;   // matematik burchak (0 — o'ngga)
        needleRt.localRotation = Quaternion.Euler(0f, 0f, ang - 90f);    // strelka rasmi tepaga qaragan
    }

    void BuildUi()
    {
        var winSp = IconDatabase.Load("Icons/ui/ui_rest_window") ?? IconDatabase.Load("Icons/ui_rest_window");
        var needleSp = IconDatabase.Load("Icons/ui/ui_rest_needle") ?? IconDatabase.Load("Icons/ui_rest_needle");
        openSp = IconDatabase.Load("Icons/ui/rest_open") ?? IconDatabase.Load("Icons/rest_open");
        tentSp = IconDatabase.Load("Icons/ui/rest_tent") ?? IconDatabase.Load("Icons/rest_tent");
        houseSp = IconDatabase.Load("Icons/ui/rest_house") ?? IconDatabase.Load("Icons/rest_house");

        var canvas = UiKit.MakeCanvas("RestUI", 21);
        var dim = UiKit.NewImage("Rest", canvas.transform, new Color(0f, 0f, 0f, 0.55f), null);
        root = dim.gameObject;
        UiKit.Place(dim.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

        frameRt = UiKit.NewRect("Frame", dim.transform);
        var fit = frameRt.gameObject.AddComponent<AspectRatioFitter>();
        fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
        float aspect = winSp != null ? winSp.rect.width / Mathf.Max(1f, winSp.rect.height) : 16f / 9f;
        fit.aspectRatio = aspect * rFrame.width / Mathf.Max(0.01f, rFrame.height);
        var win = UiKit.NewImage("Window", frameRt, winSp != null ? Color.white : UiKit.PanelColor, winSp);
        win.raycastTarget = true;   // orqadagi xarita bosilmasin
        winRt = win.rectTransform;
        ApplyFrame();

        // chap: joy sahnasi
        placeTitle = AreaText("PlaceTitle", rPlaceHead, 32, Ink, TextAnchor.MiddleCenter);
        var picArea = Area("PlacePic", rPlacePic);
        placePic = UiKit.NewImage("Pic", picArea, Color.white, null);
        placePic.preserveAspect = true;
        placePic.raycastTarget = false;
        UiKit.Place(placePic.rectTransform, Vector2.zero, Vector2.one, new Vector2(6f, 6f), new Vector2(-6f, -6f));

        // o'rta: strelka va soat
        var pivotRt = UiKit.NewRect("NeedlePivot", winRt);
        pivotRt.anchorMin = pivotRt.anchorMax = gaugePivot;
        pivotRt.sizeDelta = Vector2.zero;
        if (needleSp != null)
        {
            var nd = UiKit.NewImage("Needle", pivotRt, Color.white, needleSp);
            nd.preserveAspect = true;
            nd.raycastTarget = false;
            needleRt = nd.rectTransform;
        }
        else
        {
            var nd = UiKit.NewImage("Needle", pivotRt, new Color(0.7f, 0.15f, 0.1f, 1f), null);
            nd.raycastTarget = false;
            needleRt = nd.rectTransform;
        }
        needleRt.anchorMin = needleRt.anchorMax = new Vector2(0.5f, 0.5f);
        needleRt.pivot = new Vector2(0.5f, 0.04f);   // asosi o'qda
        needleRt.anchoredPosition = Vector2.zero;
        pivotRt.SetAsLastSibling();
        hoursText = AreaText("Hours", rHours, 24, Ink, TextAnchor.MiddleCenter);

        HitArea("Minus", rMinus, () => { hours = Mathf.Max(1, hours - 1); });
        HitArea("Plus", rPlus, () => { hours = Mathf.Min(Mathf.Max(1, maxRestHours), hours + 1); });

        // o'ng: natija
        AreaText("ResultTitle", rResultHead, 32, Ink, TextAnchor.MiddleCenter).text = "Natija";
        var ra = Area("Result", rResult);
        resultText = UiKit.NewText("Text", ra, 32, TextAnchor.UpperLeft);
        resultText.color = Ink;
        resultText.supportRichText = true;
        resultText.lineSpacing = 1.3f;
        resultText.raycastTarget = false;
        resultText.resizeTextForBestFit = true;
        resultText.resizeTextMinSize = 12;
        resultText.resizeTextMaxSize = 32;
        UiKit.Place(resultText.rectTransform, Vector2.zero, Vector2.one, new Vector2(22f, 14f), new Vector2(-16f, -14f));

        // pastki tugmalar
        var c = HitArea("Cancel", rCancel, () => open = false);
        var ct = UiKit.NewText("T", c.transform, 32, TextAnchor.MiddleCenter);
        ct.color = Cream;
        ct.fontStyle = FontStyle.Bold;
        ct.raycastTarget = false;
        UiKit.Place(ct.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        ct.text = "Bekor qilish";
        var o = HitArea("Ok", rOk, () => { open = false; int h = hours; ScreenBlink.Play(() => DoRest(h, false)); });
        var ot = UiKit.NewText("T", o.transform, 32, TextAnchor.MiddleCenter);
        ot.color = Cream;
        ot.fontStyle = FontStyle.Bold;
        ot.raycastTarget = false;
        UiKit.Place(ot.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        ot.text = "Dam olish";
    }
}
