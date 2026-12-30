using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

// O'yinchining xaritadagi belgilari: 15 xil shakl, 8 xil rang. Belgi o'yinchi turgan joyga chiziladi.
// Oddiy xaritada ham, dunyo xaritasida ham ("Belgilar" uyasi yoqilgan bo'lsa) ko'rinadi.
// Olib tashlash uchun o'yinchi belgidan 10 km ichida turishi kerak.
public class MapMarks : MonoBehaviour
{
    public const int Max = 100;
    public float removeKm = 10f;
    public float sameKm = 1f;               // shuncha yaqindagi eski belgi o'rniga yangisi qo'yiladi

    // tartibini o'zgartirmang: saqlashda raqami yoziladi, yangisi oxiriga qo'shiladi
    static readonly string[] Shapes = { "cross", "tent", "bag", "can", "skull", "flag", "house", "fire", "car", "bullet", "star", "rad", "meat", "flask", "paw" };
    static readonly Color[] Colors =
    {
        Color.white, new Color(0.91f, 0.24f, 0.19f), new Color(0.96f, 0.55f, 0.16f), new Color(0.98f, 0.84f, 0.24f),
        new Color(0.38f, 0.78f, 0.33f), new Color(0.27f, 0.80f, 0.84f), new Color(0.29f, 0.51f, 0.94f), new Color(0.70f, 0.38f, 0.89f)
    };

    class Mark { public float lat, lon; public int shape, color; public SpriteRenderer sr; }

    public static MapMarks Instance { get; private set; }

    readonly List<Mark> marks = new List<Mark>();
    readonly Material[] mats = new Material[Shapes.Length];
    TravelController travel;
    SurvivalStats stats;
    Camera cam;
    GameObject button, win;
    Transform plate, body;

    void Awake() { Instance = this; }

    void OnDestroy()
    {
        foreach (var m in mats) if (m != null) Destroy(m);
        if (Instance == this) Instance = null;
    }

    void Start()
    {
        travel = FindFirstObjectByType<TravelController>();
        stats = FindFirstObjectByType<SurvivalStats>();
        cam = Camera.main;
        if (travel == null || travel.mapQuad == null || cam == null) { enabled = false; return; }
        BuildButton();
        foreach (var m in marks) Draw(m);       // saqlash undan oldin o'qilgan bo'lsa
    }

    // ---------- saqlash ----------
    public string SaveString()
    {
        var ci = CultureInfo.InvariantCulture;
        var l = new List<string>();
        foreach (var m in marks) l.Add(m.lat.ToString(ci) + "|" + m.lon.ToString(ci) + "|" + m.shape + "|" + m.color);
        return string.Join(";", l.ToArray());
    }

    public void LoadSave(string s)
    {
        foreach (var m in marks) if (m.sr != null) Destroy(m.sr.gameObject);
        marks.Clear();
        var ci = CultureInfo.InvariantCulture;
        foreach (var p in (s ?? "").Split(';'))
        {
            var f = p.Split('|');
            var m = new Mark();
            if (f.Length < 4 || marks.Count >= Max ||
                !float.TryParse(f[0], NumberStyles.Float, ci, out m.lat) || !float.TryParse(f[1], NumberStyles.Float, ci, out m.lon) ||
                !int.TryParse(f[2], out m.shape) || !int.TryParse(f[3], out m.color)) continue;
            if (m.shape < 0 || m.shape >= Shapes.Length || m.color < 0 || m.color >= Colors.Length) continue;
            marks.Add(m);
            if (travel != null) Draw(m);
        }
    }

    void Store()
    {
        var save = FindFirstObjectByType<SaveSystem>();
        if (save != null) save.Save(false);
    }

    // ---------- xaritada ----------
    static Sprite Picture(int shape) { return Resources.Load<Sprite>("Icons/xarita/mark_" + Shapes[shape]); }

    void Draw(Mark m)
    {
        var sp = Picture(m.shape);
        if (sp == null) { Debug.LogWarning("Belgi rasmi topilmadi: " + Shapes[m.shape]); return; }
        if (mats[m.shape] == null) mats[m.shape] = new Material(Shader.Find("Sprites/Default")) { name = "Mark_" + Shapes[m.shape], mainTexture = sp.texture };
        Vector3 s = travel.mapQuad.lossyScale, o = travel.mapQuad.position;
        m.sr = new GameObject("Mark_" + Shapes[m.shape]).AddComponent<SpriteRenderer>();
        m.sr.sprite = sp;
        m.sr.color = Colors[m.color];
        m.sr.sharedMaterial = mats[m.shape];
        m.sr.sortingOrder = 9;
        m.sr.transform.position = new Vector3(o.x + ((m.lon + 180f) / 360f - 0.5f) * s.x, o.y + ((m.lat + 90f) / 180f - 0.5f) * s.y, -0.43f);
    }

    float Lat { get { return ((travel.MarkerPos.y - travel.mapQuad.position.y) / travel.mapQuad.lossyScale.y + 0.5f) * 180f - 90f; } }
    float Lon { get { return ((travel.MarkerPos.x - travel.mapQuad.position.x) / travel.mapQuad.lossyScale.x + 0.5f) * 360f - 180f; } }

    // eng yaqin belgi va ungacha masofa
    Mark Nearest(out float km)
    {
        Mark best = null;
        km = float.MaxValue;
        foreach (var m in marks)
        {
            float d = PlaceDatabase.DistanceKm(Lat, Lon, m.lat, m.lon);
            if (d < km) { km = d; best = m; }
        }
        return best;
    }

    void Remove(Mark m)
    {
        if (m.sr != null) Destroy(m.sr.gameObject);
        marks.Remove(m);
    }

    void Add(int shape, int color)
    {
        float km;
        var old = Nearest(out km);
        if (old != null && km <= sameKm) Remove(old);
        if (marks.Count >= Max) { Toast.Show("Belgilar " + Max + " taga yetdi. Avval eskisini olib tashlang", 3f); return; }
        var m = new Mark { lat = Lat, lon = Lon, shape = shape, color = color };
        marks.Add(m);
        Draw(m);
        Close();
        Toast.Show("Belgi qo'yildi", 2f);
        Store();
    }

    void RemoveNear()
    {
        float km;
        var m = Nearest(out km);
        if (m == null) { Toast.Show("Hali birorta belgi qo'ymagansiz", 3f); return; }
        if (km > removeKm)
        {
            Toast.Show("Belgiga " + Mathf.RoundToInt(removeKm) + " km dan yaqin boring. Eng yaqini " + Mathf.CeilToInt(km) + " km uzoqda", 3f);
            return;
        }
        Remove(m);
        Close();
        Toast.Show("Belgi olib tashlandi", 2f);
        Store();
    }

    void Update()
    {
        bool dead = stats != null && stats.IsDead, world = WorldMapSystem.WorldOpen;
        bool show = !world && !travel.locked && !dead;
        if (button.activeSelf != show) button.SetActive(show);
        if (win != null && (dead || travel.locked || Input.GetKeyDown(KeyCode.Escape))) Close();

        bool vis = world ? WorldMapSystem.Shown(WorldMapSystem.Layer.Mark) : !travel.locked;
        float px = 2f * cam.orthographicSize / Mathf.Max(1, Screen.height);
        float size = (world ? WorldMapSystem.Px(22f, 40f) : 46f * Mathf.Max(1f, Screen.height / 1080f)) * px;
        foreach (var m in marks)
        {
            if (m.sr == null) continue;
            if (m.sr.enabled != vis) m.sr.enabled = vis;
            if (vis) m.sr.transform.localScale = Vector3.one * (size / Mathf.Max(m.sr.sprite.bounds.size.x, 1e-4f));
        }
    }

    // ---------- globus va topshiriqlar orasidagi tugma ----------
    void BuildButton()
    {
        var cv = UiKit.MakeCanvas("MarksUI", 12).transform;
        var round = IconDatabase.Load("Icons/ui_round_frame");
        var bg = UiKit.NewImage("Marks", cv, round != null ? Color.white : UiKit.ButtonColor, round != null ? round : UiKit.Circle);
        UiKit.PlaceFixed(bg.rectTransform, Vector2.one, new Vector2(-196f, -181f), new Vector2(96f, 96f));
        var b = bg.gameObject.AddComponent<Button>();
        b.targetGraphic = bg;
        b.onClick.AddListener(Open);
        var ic = Pic(bg.transform, WindowArt.Picture("ui_icon_marks"), Color.white);
        UiKit.Place(ic.rectTransform, Vector2.zero, Vector2.one, new Vector2(13f, 13f), new Vector2(-13f, -13f));
        button = bg.gameObject;
    }

    static Image Pic(Transform p, Sprite sp, Color c)
    {
        var i = UiKit.NewImage("Icon", p, c, sp);
        i.enabled = sp != null;
        i.preserveAspect = true;
        i.raycastTarget = false;
        return i;
    }

    // ---------- oyna ----------
    void Close()
    {
        if (win != null) Destroy(win);
        win = null;
    }

    void Open()
    {
        if (win != null || travel.locked) return;
        var art = WindowArt.Message;
        win = UiKit.MakeCanvas("MarksWindow", 29).gameObject;
        var back = UiKit.NewImage("Back", win.transform, new Color(0f, 0f, 0f, 0.6f), null);
        UiKit.Place(back.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        var p = art.Make(back.transform);
        UiKit.PlaceFixed(p.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, art.Size(1320f));
        plate = p.transform;
        Image xb;
        art.Button(plate, "", Close, 20, WindowArt.Ink, 1000f, 52f, 1106f, 154f, out xb);
        ShowShapes();
    }

    void Clear(string title)
    {
        if (body != null) Destroy(body.gameObject);
        var b = UiKit.NewRect("Body", plate);
        UiKit.Place(b, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        body = b;
        var t = UiKit.NewText("Title", body, 46, TextAnchor.MiddleCenter);
        t.text = title;
        t.color = WindowArt.Ink;
        t.fontStyle = FontStyle.Bold;
        t.resizeTextForBestFit = true;
        t.resizeTextMinSize = 16;
        t.resizeTextMaxSize = 46;
        WindowArt.Message.Put(t.rectTransform, 80f, 66f, 948f, 142f);
    }

    void Cell(int i, int cols, float w, float h, float x0, float y0, Sprite sp, Color c, UnityEngine.Events.UnityAction act)
    {
        float x = x0 + i % cols * w, y = y0 + i / cols * h;
        var bg = UiKit.NewImage("Cell", body, new Color(0.42f, 0.27f, 0.13f, 0.5f), null);
        WindowArt.Message.Put(bg.rectTransform, x + 6f, y + 5f, x + w - 6f, y + h - 5f);
        var b = bg.gameObject.AddComponent<Button>();
        b.targetGraphic = bg;
        b.onClick.AddListener(act);
        var ic = Pic(bg.transform, sp, c);
        UiKit.Place(ic.rectTransform, Vector2.zero, Vector2.one, new Vector2(8f, 8f), new Vector2(-8f, -8f));
    }

    void Btn(string label, bool green, float x0, float x1, UnityEngine.Events.UnityAction act)
    {
        Image bg;
        var t = UiKit.MakeButton(body, label, act, 34, out bg);
        DuelBattle.Skin(bg, t, IconDatabase.Load(green ? "Icons/ui_btn_green" : "Icons/ui_btn_light"));
        WindowArt.Message.Put(bg.rectTransform, x0, 632f, x1, 718f);
    }

    void ShowShapes()
    {
        Clear("Belgi tanlang");
        for (int i = 0; i < Shapes.Length; i++)
        {
            int k = i;
            Cell(i, 5, 186f, 124f, 113f, 238f, Picture(i), Color.white, () => ShowColors(k));
        }
        Btn("Olib tashlash", false, 146f, 546f, RemoveNear);
        Btn("Yopish", false, 610f, 1010f, Close);
    }

    void ShowColors(int shape)
    {
        Clear("Rangini tanlang");
        for (int i = 0; i < Colors.Length; i++)
        {
            int k = i;
            Cell(i, 4, 220f, 178f, 138f, 244f, Picture(shape), Colors[i], () => Add(shape, k));
        }
        Btn("Orqaga", false, 378f, 778f, ShowShapes);
    }
}
