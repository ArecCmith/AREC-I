using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

// Topshiriqlar oynasi va harbiy karvon topshirig'i. Har o'yinchida o'ziniki.
// 6 o'yin oyida bir karvon bazasidan 1000-5000 km uzoqdagi shaharda to'xtaydi va xabar keladi.
// Qabul qilinmasa, xabar 45 kundan keyin o'chadi. Qabul qilinganda yengil yoki og'iri tanlanadi, joyi xaritada ko'rinadi,
// 3 oydan keyin topshiriq bekor bo'ladi. Karvon joyidan qimirlamaydi.
// Jang tarkibi va o'ljasi: convoys.csv va encounters.csv.
public class ConvoySystem : MonoBehaviour
{
    public const string BaseId = "east";
    public float minKm = 1000f, maxKm = 5000f;      // bazadan shaharagacha
    public float everyDays = 180f;                  // yangi karvon
    public float offerDays = 45f;                   // qabul qilinmagan xabar
    public float acceptedDays = 90f;                // qabul qilingan topshiriq
    public float firstDay = 3f;                     // birinchi xabar (o'yin boshidan)
    public float enterKm = 6f;                      // shuncha yaqinlashsa jang oynasi ochiladi
    public float imageKm = 10f, minPx = 74f;        // xaritadagi rasm kengligi

    class Kind { public string id, loot; public string[] encounters; public int mul = 1; }

    public static ConvoySystem Instance { get; private set; }

    static Dictionary<string, Kind> kinds;

    // guruh jangi uchun: "convoy_heavy" -> o'lja qatori (og'irida yengilining hammasi 75 barobar)
    public static string LootOf(string key)
    {
        Load();
        Kind k;
        if (string.IsNullOrEmpty(key) || !key.StartsWith("convoy_") || !kinds.TryGetValue(key.Substring(7), out k)) return null;
        var l = new List<string>();
        foreach (var p in k.loot.Split(';'))
        {
            var kv = p.Split(':');
            int n;
            if (kv.Length == 2 && int.TryParse(kv[1].Trim(), out n)) l.Add(kv[0].Trim() + ":" + n * k.mul);
        }
        return string.Join(";", l.ToArray());
    }

    static void Load()
    {
        if (kinds != null) return;
        kinds = new Dictionary<string, Kind>();
        var ta = Resources.Load<TextAsset>("Data/convoys");
        if (ta == null) { Debug.LogError("convoys.csv topilmadi"); return; }
        var lines = ta.text.Replace("\r", "").Split('\n');
        for (int i = 1; i < lines.Length; i++)
        {
            var c = lines[i].Split(',');
            if (c.Length < 4 || lines[i].StartsWith("#")) continue;
            var k = new Kind { id = c[0].Trim(), encounters = c[1].Trim().Split('|'), loot = c[2].Trim() };
            int.TryParse(c[3].Trim(), out k.mul);
            k.mul = Mathf.Max(1, k.mul);
            kinds[k.id] = k;
        }
    }

    // ---------- holat ----------
    enum State { None, Offered, Accepted }
    State state = State.None;
    string cityId = "", kind = "";
    int variant;
    bool read;
    float since, next = -1f;                // xabar yoki qabul kuni; keyingi karvon kuni
    bool ready;                             // saqlash o'qib bo'lindi

    TravelController travel;
    SurvivalStats stats;
    EncounterSystem encounters;
    WorldMapSystem worldMap;
    PlaceLayer places;
    Camera cam;

    bool New { get { return state == State.Offered && !read; } }
    CityInfo City { get { return cityId.Length > 0 ? CityData.Get(cityId) : null; } }

    void Awake() { Instance = this; }
    void OnDestroy() { if (Instance == this) Instance = null; }

    void Start()
    {
        travel = FindFirstObjectByType<TravelController>();
        stats = FindFirstObjectByType<SurvivalStats>();
        encounters = FindFirstObjectByType<EncounterSystem>();
        worldMap = FindFirstObjectByType<WorldMapSystem>();
        places = FindFirstObjectByType<PlaceLayer>();
        cam = Camera.main;
        if (travel == null || travel.mapQuad == null) { enabled = false; return; }
        BuildButton();
        PlaceMarker();                      // saqlash undan oldin o'qilgan bo'lsa
        Invoke("Begin", 1.5f);              // saqlash fayli bo'lmasa ham boshlanadi
    }

    void Begin() { ready = true; }

    public string SaveString()
    {
        var ci = CultureInfo.InvariantCulture;
        return (int)state + "|" + cityId + "|" + kind + "|" + variant + "|" + (read ? 1 : 0) + "|" + since.ToString(ci) + "|" + next.ToString(ci);
    }

    public void LoadSave(string s)
    {
        state = State.None;
        cityId = kind = "";
        next = -1f;
        ready = true;
        var p = (s ?? "").Split('|');
        int st;
        if (p.Length < 7 || !int.TryParse(p[0], out st)) return;
        var ci = CultureInfo.InvariantCulture;
        cityId = p[1];
        kind = p[2];
        int.TryParse(p[3], out variant);
        read = p[4] == "1";
        float.TryParse(p[5], NumberStyles.Float, ci, out since);
        float.TryParse(p[6], NumberStyles.Float, ci, out next);
        state = (State)Mathf.Clamp(st, 0, 2);
        if (state != State.None && City == null) state = State.None;
        Load();
        if (state == State.Accepted && !kinds.ContainsKey(kind)) state = State.None;
        PlaceMarker();
    }

    // ---------- yangi karvon ----------
    void Appear()
    {
        var c = PickCity();
        next = travel.Days + (c != null ? everyDays : 5f);
        if (c == null) return;
        cityId = c.id;
        kind = "";
        read = false;
        since = travel.Days;
        state = State.Offered;
        Toast.Show("Yangi topshiriq: harbiy karvon ko'rindi", 3f);
    }

    CityInfo PickCity()
    {
        float lat = 49.1f, lon = 135.75f;
        var b = MilitaryBaseSystem.Find(BaseId);
        if (b != null) { lat = b.lat; lon = b.lon; }
        // avval o'yinchi quruqlikdan yetib bora oladigan shaharlar
        var land = Land(travel.PlayerCell);
        var near = new List<CityInfo>();
        var any = new List<CityInfo>();
        foreach (var c in CityData.All)
        {
            if (c.size < 1) continue;
            float d = PlaceDatabase.DistanceKm(lat, lon, c.lat, c.lon);
            if (d < minKm || d > maxKm) continue;
            if (!MapLand.IsLand((c.lon + 180f) / 360f, (c.lat + 90f) / 180f)) continue;     // karvon suvda turmasin
            any.Add(c);
            if (land.Contains(c.cell)) near.Add(c);
        }
        var l = near.Count > 0 ? near : any;
        return l.Count > 0 ? l[UnityEngine.Random.Range(0, l.Count)] : null;
    }

    HashSet<int> Land(int from)
    {
        const int W = 360, H = 180;
        var seen = new HashSet<int>();
        var q = new Queue<int>();
        if (travel.IsLandCell(from)) { seen.Add(from); q.Enqueue(from); }
        while (q.Count > 0)
        {
            int c = q.Dequeue(), x = c % W, y = c / W;
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int ny = y + dy, n = ny * W + (x + dx + W) % W;
                    if (ny < 0 || ny >= H || !travel.IsLandCell(n) || !seen.Add(n)) continue;
                    q.Enqueue(n);
                }
        }
        return seen;
    }

    void Drop(string why)
    {
        var c = City;
        if (state == State.Accepted && c != null && worldMap != null) worldMap.ClearWaypointAt(c.lat, c.lon);
        state = State.None;
        cityId = kind = "";
        PlaceMarker();
        if (why != null) Toast.Show(why, 3f);
        dirty = true;
    }

    void Accept(string k)
    {
        Load();
        if (state != State.Offered || !kinds.ContainsKey(k)) return;
        kind = k;
        variant = UnityEngine.Random.Range(0, kinds[k].encounters.Length);
        since = travel.Days;
        state = State.Accepted;
        PlaceMarker();
        Pin();
        dirty = true;
        Toast.Show("Topshiriq qabul qilindi. Karvon joyi xaritada belgilandi", 3f);
        var save = FindFirstObjectByType<SaveSystem>();
        if (save != null) save.Save(false);
    }

    void Pin()
    {
        var c = City;
        if (c == null || worldMap == null) return;
        worldMap.SetWaypoint(c.lat, c.lon);
    }

    // ---------- xaritada ----------
    Transform marker;
    SpriteRenderer markerSr;
    Text label;
    bool inside, fighting, hooked;

    float Upk { get { return travel.mapQuad.lossyScale.y / (180f * 111f); } }

    Vector3 World(float lat, float lon)
    {
        Vector3 s = travel.mapQuad.lossyScale, p = travel.mapQuad.position;
        return new Vector3(p.x + ((lon + 180f) / 360f - 0.5f) * s.x, p.y + ((lat + 90f) / 180f - 0.5f) * s.y, -0.42f);
    }

    void PlaceMarker()
    {
        bool on = state == State.Accepted && City != null;
        if (marker == null)
        {
            if (!on || travel == null) return;
            marker = new GameObject("Convoy").transform;
            markerSr = marker.gameObject.AddComponent<SpriteRenderer>();
            markerSr.sortingOrder = 8;
            var cv = UiKit.MakeCanvas("ConvoyLabel", 7).transform;
            label = UiKit.NewText("Label", cv, 22, TextAnchor.UpperCenter);
            label.color = new Color(1f, 0.75f, 0.55f);
            label.fontStyle = FontStyle.Bold;
            label.raycastTarget = false;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            label.verticalOverflow = VerticalWrapMode.Overflow;
            var sh = label.gameObject.AddComponent<Shadow>();
            sh.effectColor = new Color(0f, 0f, 0f, 0.9f);
            sh.effectDistance = new Vector2(2f, -2f);
            label.rectTransform.sizeDelta = new Vector2(420f, 40f);
            label.rectTransform.pivot = new Vector2(0.5f, 1f);
        }
        marker.gameObject.SetActive(on);
        label.gameObject.SetActive(on);
        if (!on) return;
        markerSr.sprite = Picture(kind);
        if (markerSr.sprite != null) markerSr.sharedMaterial = new Material(Shader.Find("Sprites/Default")) { name = "Convoy", mainTexture = markerSr.sprite.texture };     // rasmi boshqasi bilan almashmasin
        label.text = kind == "heavy" ? "Og'ir karvon" : "Yengil karvon";
        marker.position = World(City.lat, City.lon);
        inside = true;                      // yaqinida turgan bo'lsa, oyna o'zi ochilib ketmasin
        armed = false;
    }

    bool armed;

    static Sprite Picture(string k) { return Resources.Load<Sprite>("Icons/xarita/map_convoy_" + (k == "heavy" ? "heavy" : "light")); }

    float PlayerKm() { return ((Vector2)(travel.MarkerPos - marker.position)).magnitude / Upk; }

    void Update()
    {
        if (!hooked) { travel.TapHooks.Add(OnTap); hooked = true; }
        bool dead = stats != null && stats.IsDead, globe = worldMap != null && worldMap.IsOpen;
        bool show = !globe && !travel.locked && !dead;
        if (button.activeSelf != show) button.SetActive(show);
        if (mark.activeSelf != New) mark.SetActive(New);
        if (win != null)
        {
            if (Input.GetKeyDown(KeyCode.Escape) || dead) Close();
            else if (dirty) { dirty = false; Fill(); }
        }
#if UNITY_EDITOR
        // sinash uchun: F8 - xabar darhol keladi; topshiriq qabul qilingan bo'lsa, karvonning yoniga olib boradi
        if (Input.GetKeyDown(KeyCode.F8) && ready && !travel.locked && !travel.IsMoving && !dead)
        {
            if (state == State.None) Appear();
            else if (state == State.Accepted) travel.TeleportWorld(World(City.lat - 0.15f, City.lon), City.lat, City.lon);
        }
#endif
        if (!ready) return;

        float now = travel.Days;
        if (next < 0f) next = Mathf.Max(firstDay, now);
        if (state == State.Offered && now - since > offerDays) Drop(read ? null : "Karvon topshirig'ining muddati o'tdi");
        if (state == State.Accepted && !fighting && now - since > acceptedDays) Drop("Karvon jo'nab ketdi: topshiriq muddati o'tdi");
        if (state == State.None && now >= next && !travel.locked && !dead) Appear();

        if (marker == null || state != State.Accepted) return;
        bool vis = globe ? WorldMapSystem.Shown(WorldMapSystem.Layer.Mark) : !travel.locked;
        if (marker.gameObject.activeSelf != vis) { marker.gameObject.SetActive(vis); label.gameObject.SetActive(vis); }
        if (!vis) return;
        float px = 2f * cam.orthographicSize / Mathf.Max(1, Screen.height);
        float w = globe ? WorldMapSystem.Px(60f, 100f) * px : Mathf.Max(imageKm * Upk, minPx * px * Mathf.Max(1f, Screen.height / 1080f));
        var b = markerSr.sprite != null ? markerSr.sprite.bounds.size : Vector3.one;
        marker.localScale = Vector3.one * (w / Mathf.Max(b.x, 1e-4f));
        Vector3 v = cam.WorldToViewportPoint(marker.position - new Vector3(0f, w * 0.38f, 0f));
        label.rectTransform.anchorMin = label.rectTransform.anchorMax = new Vector2(v.x, v.y);
        label.rectTransform.anchoredPosition = Vector2.zero;
        int fs = Mathf.RoundToInt(22f * (places != null ? Mathf.Clamp(places.LabelScaleFor(cam.orthographicSize), 1f, 1.4f) : 1f));
        if (label.fontSize != fs) label.fontSize = fs;
        if (globe) return;

        // yetib kelganda oyna o'zi ochiladi; chekinsa, karvon ustiga bosib qayta ochadi
        bool close = PlayerKm() <= enterKm;
        if (!close) { inside = false; armed = true; return; }
        if (!inside && armed && !travel.IsMoving && !travel.locked && !dead) { inside = true; Attack(); }
        else if (!inside && armed && travel.IsMoving) travel.interruptRequested = true;    // yo'lda yonidan o'tsa ham to'xtaydi
    }

    // karvon ustiga bosildi: yaqin bo'lsa jang oynasi, uzoq bo'lsa odatdagidek o'sha yoqqa yuradi
    bool OnTap(Vector3 w)
    {
        if (marker == null || state != State.Accepted || !marker.gameObject.activeSelf) return false;
        var s = markerSr.sprite != null ? markerSr.sprite.bounds.size * marker.localScale.x * 0.5f : Vector3.one;
        if (Mathf.Abs(w.x - marker.position.x) > s.x || Mathf.Abs(w.y - marker.position.y) > s.y || PlayerKm() > enterKm) return false;
        if (travel.IsMoving) return false;
        inside = true;
        Attack();
        return true;
    }

    // ---------- jang ----------
    EncounterDef Enc()
    {
        Load();
        var ids = kinds[kind].encounters;
        string id = ids[Mathf.Clamp(variant, 0, ids.Length - 1)];
        foreach (var x in EncounterDatabase.All) if (x.id == id) return x;
        Debug.LogError("Karvon jangi topilmadi: " + id);
        return null;
    }

    void Attack()
    {
        if (fighting || travel.locked || StorySystem.TravelLocked) return;
        var e = Enc();
        if (e == null) return;
        string title = (kind == "heavy" ? "Og'ir karvon" : "Yengil karvon");
        fighting = true;
        if (RaidSystem.Instance != null && RaidSystem.Instance.Open(e, title, "convoy_" + kind, () => Fight(e), () => fighting = false, Raided)) return;
        Fight(e);
    }

    void Fight(EncounterDef e)
    {
        if (!encounters.StartEncounterById(e.id, Fought)) fighting = false;
    }

    void Fought(bool win)
    {
        fighting = false;
        if (!win) return;
        string note = encounters.ShareLoot(new List<EnemyDef>(), LootOf("convoy_" + kind), 1, UnityEngine.Random.Range(1, int.MaxValue), false);
        if (stats != null) stats.SetNote(note);
        Drop("Karvon qo'lga olindi! O'lja Qidirish oynasida, yerda");
        var save = FindFirstObjectByType<SaveSystem>();
        if (save != null) save.Save(false);
    }

    // guruh jangi: o'lja bo'lib berilgan
    void Raided(bool win)
    {
        fighting = false;
        if (win) Drop(null);
    }

    // ---------- globus yonidagi tugma ----------
    GameObject button, mark;

    void BuildButton()
    {
        var cv = UiKit.MakeCanvas("MissionUI", 12).transform;
        var round = IconDatabase.Load("Icons/ui_round_frame");
        var bg = UiKit.NewImage("Missions", cv, round != null ? Color.white : UiKit.ButtonColor, round != null ? round : UiKit.Circle);
        UiKit.PlaceFixed(bg.rectTransform, Vector2.one, new Vector2(-302f, -181f), new Vector2(96f, 96f));     // globus va belgilar tugmasining chap yonida
        var b = bg.gameObject.AddComponent<Button>();
        b.targetGraphic = bg;
        b.onClick.AddListener(Open);
        var ic = UiKit.NewImage("Icon", bg.transform, Color.white, WindowArt.Picture("ui_icon_tasks"));
        ic.enabled = ic.sprite != null;
        ic.preserveAspect = true;
        ic.raycastTarget = false;
        UiKit.Place(ic.rectTransform, Vector2.zero, Vector2.one, new Vector2(13f, 13f), new Vector2(-13f, -13f));
        // yangi topshiriq: belgining o'rtasida undov
        var t = UiKit.NewText("New", bg.transform, 74, TextAnchor.MiddleCenter);
        t.color = new Color(1f, 0.24f, 0.12f);
        t.text = "!";
        t.verticalOverflow = VerticalWrapMode.Overflow;
        UiKit.Place(t.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        var o = t.gameObject.AddComponent<Outline>();
        o.effectColor = new Color(0.1f, 0.05f, 0.02f, 1f);
        o.effectDistance = new Vector2(3f, -3f);
        mark = t.gameObject;
        mark.SetActive(false);
        button = bg.gameObject;
    }

    // ---------- topshiriqlar oynasi ----------
    GameObject win;
    Transform plate, body;
    bool dirty;

    void Close()
    {
        if (win != null) Destroy(win);
        win = null;
    }

    void Open()
    {
        if (win != null || travel.locked) return;
        if (state == State.Offered) read = true;            // o'qildi: undov yo'qoladi, xabar qoladi
        var art = WindowArt.Message;
        win = UiKit.MakeCanvas("MissionWindow", 29).gameObject;
        var back = UiKit.NewImage("Back", win.transform, new Color(0f, 0f, 0f, 0.6f), null);
        UiKit.Place(back.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        var p = art.Make(back.transform);
        UiKit.PlaceFixed(p.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, art.Size(1320f));
        plate = p.transform;
        var t = Text(plate, "Topshiriqlar", 46, TextAnchor.MiddleCenter, 80f, 66f, 948f, 142f);
        t.fontStyle = FontStyle.Bold;
        art.Button(plate, "", Close, 20, WindowArt.Ink, 1000f, 52f, 1106f, 154f, out Image xb);
        Fill();
    }

    Text Text(Transform p, string s, int size, TextAnchor a, float x0, float y0, float x1, float y1)
    {
        var t = UiKit.NewText("T", p, size, a);
        t.color = WindowArt.Ink;
        t.supportRichText = false;
        t.resizeTextForBestFit = true;
        t.resizeTextMinSize = 14;
        t.resizeTextMaxSize = size;
        t.text = s;
        WindowArt.Message.Put(t.rectTransform, x0, y0, x1, y1);
        return t;
    }

    void Btn(string label, bool green, float x0, float x1, UnityEngine.Events.UnityAction act)
    {
        Image bg;
        var t = UiKit.MakeButton(body, label, act, 36, out bg);
        DuelBattle.Skin(bg, t, IconDatabase.Load(green ? "Icons/ui_btn_green" : "Icons/ui_btn_light"));
        WindowArt.Message.Put(bg.rectTransform, x0, 632f, x1, 718f);
    }

    static int DaysLeft(float d) { return Mathf.Max(0, Mathf.CeilToInt(d)); }

    void Fill()
    {
        if (body != null) Destroy(body.gameObject);
        var b = UiKit.NewRect("Body", plate);
        UiKit.Place(b, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        body = b;
        if (state == State.None)
        {
            Text(body, "Hozircha topshiriq yo'q.\n\nYangi topshiriq chiqsa, daftar belgisining o'rtasida undov paydo bo'ladi", 34, TextAnchor.MiddleCenter, 130f, 260f, 1030f, 540f);
            return;
        }
        if (state == State.Offered)
        {
            Text(body, "Harbiy karvon", 40, TextAnchor.MiddleLeft, 92f, 240f, 760f, 290f).fontStyle = FontStyle.Bold;
            Text(body, "Xabar " + DaysLeft(offerDays - (travel.Days - since)) + " kundan keyin o'chadi", 24, TextAnchor.MiddleRight, 700f, 240f, 1066f, 290f);
            Text(body, "Sharqiy qo'mondonlik karvoni bir shaharda to'xtab turibdi. Qaysi biriga hujum qilasiz? Tanlaganingizdan keyin joyi xaritada ko'rsatiladi, " + Mathf.RoundToInt(acceptedDays / 30f) + " oy vaqtingiz bo'ladi.",
                 27, TextAnchor.UpperLeft, 92f, 294f, 1066f, 362f);
            Side("light", "Yengil karvon", "10 tagacha raqib\n2 ta BTR\nO'lja kamroq", 92f);
            Side("heavy", "Og'ir karvon", "15 ta raqib\n3 ta tank, 3 ta BTR\nO'lja 75 barobar ko'p", 588f);
            Btn("Yengil", false, 146f, 546f, () => Accept("light"));
            Btn("Og'ir", true, 610f, 1010f, () => Accept("heavy"));
            return;
        }
        var c = City;
        Pic(kind, 92f, 246f, 430f, 546f);
        float km = c != null ? PlaceDatabase.DistanceKm(c.lat, c.lon, Lat(), Lon()) : 0f;
        Text(body, kind == "heavy" ? "Og'ir harbiy karvon" : "Yengil harbiy karvon", 40, TextAnchor.MiddleLeft, 456f, 246f, 1066f, 300f).fontStyle = FontStyle.Bold;
        Text(body, "Joyi: " + (c != null ? c.name : "-") + "\nMasofa: " + Mathf.RoundToInt(km) + " km\nVaqt: " + DaysLeft(acceptedDays - (travel.Days - since)) + " kun qoldi\n" +
                   (kind == "heavy" ? "15 ta raqib: 3 ta tank, 3 ta BTR" : "10 tagacha raqib: 2 ta BTR"), 32, TextAnchor.UpperLeft, 456f, 308f, 1066f, 488f);
        Text(body, "Yetib borganda sheriklarni ham chaqirishingiz mumkin", 24, TextAnchor.MiddleLeft, 456f, 496f, 1066f, 546f);
        Btn("Xaritada ko'rsatish", true, 378f, 778f, ShowOnMap);
    }

    void Side(string k, string head, string text, float x)
    {
        var bg = UiKit.NewImage("Card", body, new Color(0f, 0f, 0f, 0.08f), null);
        bg.raycastTarget = false;
        WindowArt.Message.Put(bg.rectTransform, x, 372f, x + 478f, 548f);
        Pic(k, x + 8f, 380f, x + 208f, 540f);
        Text(body, head, 30, TextAnchor.MiddleLeft, x + 220f, 378f, x + 470f, 420f).fontStyle = FontStyle.Bold;
        Text(body, text, 25, TextAnchor.UpperLeft, x + 220f, 424f, x + 470f, 544f);
    }

    void Pic(string k, float x0, float y0, float x1, float y1)
    {
        var i = UiKit.NewImage("Pic", body, Color.white, Picture(k));
        i.enabled = i.sprite != null;
        i.preserveAspect = true;
        i.raycastTarget = false;
        WindowArt.Message.Put(i.rectTransform, x0, y0, x1, y1);
    }

    float Lat() { return ((travel.MarkerPos.y - travel.mapQuad.position.y) / travel.mapQuad.lossyScale.y + 0.5f) * 180f - 90f; }
    float Lon() { return ((travel.MarkerPos.x - travel.mapQuad.position.x) / travel.mapQuad.lossyScale.x + 0.5f) * 360f - 180f; }

    // dunyo xaritasi karvon ustida ochiladi
    void ShowOnMap()
    {
        var c = City;
        Close();
        if (c == null || worldMap == null) return;
        if (travel.IsMoving) { Toast.Show("Avval to'xtang"); return; }
        Pin();
        worldMap.Open();
        if (!worldMap.IsOpen) return;
        var p = World(c.lat, c.lon);
        cam.transform.position = new Vector3(p.x, p.y, cam.transform.position.z);
    }
}
