using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// ===== Fraksiyalar: xaritadagi belgi =====
// Joy bir marta tanlanadi va qimirlamaydi: shahar atrofini aylanib, hech bir shahar doirasiga
// va boshqa fraksiyaga tegmaydigan eng yaqin bo'sh joyga qo'yiladi.
// Belgini bosganda: o'yinchi yaqin bo'lsa fraksiya oynasi ochiladi, uzoq bo'lsa o'sha tomonga yuradi.
public class FactionMapView : MonoBehaviour
{
    public TravelController travel;
    public CityMapView mapView;
    public PlaceLayer places;
    public Camera cam;
    public FactionWindow window;

    [Header("Joylashuv (km)")]
    public float emblemKm = 12f;         // belgi radiusi
    public float gapKm = 3f;             // belgi bilan shahar doirasi orasidagi eng kam bo'sh joy
    public float searchMaxKm = 400f;     // bo'sh joy shu masofagacha qidiriladi
    const float MinLand = 0.1f;          // belgining kamida shuncha qismi quruqlikda bo'lsa, joyi o'zgarmaydi
    const float GoodLand = 0.75f;        // suvga tushib qolsa, ko'chiriladigan joyda kamida shuncha quruqlik bo'ladi
    public float cityMatchDeg = 1f;      // fraksiya shu radiusdagi eng yirik shaharga bog'lanadi
    public float nearKm = 120f;          // (endi ishlatilmaydi)
    public float enterKm = 15f;          // o'yinchi belgidan shuncha km ichida bo'lsa fraksiya hududida
    public static FactionMapView Instance { get; private set; }
    public static readonly HashSet<string> Burned = new HashSet<string>();   // yonib ketgan fraksiyalar

    [Header("Ko'rinish")]
    public float emblemMinPx = 28f;      // uzoqlashganda belgi radiusi kamida shuncha piksel
    public int labelFont = 22;
    public int sortingOrder = 6;
    public Color labelColor = new Color(1f, 0.88f, 0.6f, 1f);

    class View
    {
        public TownFaction f;
        public CityInfo city;
        public Transform tr;
        public SpriteRenderer sr;
        public RectTransform label;
        public Text text;
        public Vector3 pos;      // bir marta hisoblanadi
        public float r;          // ekrandagi radius (uzoqda kattalashadi)
        public bool burned;
        public bool asked;       // rasmi so'ralgan
    }

    readonly List<View> views = new List<View>();
    bool loading;
    readonly List<Material> mats = new List<Material>();
    Transform holder, labelRoot;
    float upk;

    // joy tanlashda qaysi tomonlar avval tekshiriladi (gradus): pastki o'ng, pastki chap, o'ng, chap...
    static readonly float[] Preferred = { 315f, 225f, 0f, 180f, 45f, 135f, 270f, 90f };

    void Start()
    {
        Instance = this;
        if (cam == null) cam = Camera.main;
        if (travel == null) travel = FindFirstObjectByType<TravelController>();
        if (mapView == null) mapView = FindFirstObjectByType<CityMapView>();
        if (places == null) places = FindFirstObjectByType<PlaceLayer>();
        if (window == null) window = FindFirstObjectByType<FactionWindow>();
        if (window == null) window = gameObject.AddComponent<FactionWindow>();
        if (travel == null || mapView == null || mapView.mapQuad == null || cam == null)
        {
            Debug.LogError("FactionMapView: Travel, CityMapView (Map Quad) yoki kamera topilmadi");
            enabled = false;
            return;
        }
        upk = mapView.mapQuad.lossyScale.y / (180f * 111f);
        holder = new GameObject("FactionMap").transform;
        labelRoot = UiKit.MakeCanvas("FactionLabels", 6).transform;
        travel.TapHooks.Add(OnTap);
        StartCoroutine(Build());
    }

    void OnDestroy()
    {
        if (travel != null) travel.TapHooks.Remove(OnTap);
        foreach (var m in mats) if (m != null) Destroy(m);
    }

    // shaharlar yuklangandan keyin quriladi
    IEnumerator Build()
    {
        yield return null;
        MapLand.Ensure(travel.biomeIdMap);
        var placed = new List<Vector3>();   // joylangan belgilar: x, y, radius
        var watch = System.Diagnostics.Stopwatch.StartNew();
        foreach (var f in TownFactionDatabase.All)
        {
            if (watch.ElapsedMilliseconds > 12) { yield return null; watch.Restart(); }     // kadrlarga bo'linadi: qotmaydi
            var v = new View { f = f, city = NearestCity(f) };
            v.pos = FindSpot(f, v.city, placed);
            placed.Add(new Vector3(v.pos.x, v.pos.y, emblemKm * upk));

            v.tr = new GameObject("Faction_" + f.id).transform;
            v.tr.SetParent(holder, false);
            v.tr.position = v.pos;
            v.sr = v.tr.gameObject.AddComponent<SpriteRenderer>();
            v.sr.sortingOrder = sortingOrder;      // rasmi ekranga birinchi chiqqanda yuklanadi

            var t = UiKit.NewText("F_" + f.id, labelRoot, labelFont, TextAnchor.UpperCenter);
            t.text = f.name;
            t.color = labelColor;
            t.fontStyle = FontStyle.Bold;
            t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            var shd = t.gameObject.AddComponent<Shadow>();
            shd.effectColor = new Color(0f, 0f, 0f, 0.9f);
            shd.effectDistance = new Vector2(2f, -2f);
            v.text = t;
            v.label = t.rectTransform;
            v.label.sizeDelta = new Vector2(360f, 40f);
            v.label.pivot = new Vector2(0.5f, 1f);
            views.Add(v);
        }
    }

    // bayroq rasmi: orqa fonda, bittadan
    IEnumerator LoadBanner(View v)
    {
        loading = true;
        v.asked = true;
        string path = "Icons/" + v.f.banner;
        var rq = Resources.LoadAsync<Texture2D>(IconIndex.Fix(path));
        yield return rq;
        var sp = IconDatabase.Load(path);
        if (sp == null) Debug.LogWarning("Fraksiya bayrog'i topilmadi: " + path);
        else if (v.sr.sprite == null) SetSprite(v, sp);
        loading = false;
    }

    void SetSprite(View v, Sprite sp)
    {
        var m = new Material(Shader.Find("Sprites/Default")) { name = "Faction_" + v.f.id };   // har bir bayroq o'z materialida
        m.mainTexture = sp.texture;
        mats.Add(m);
        v.sr.sprite = sp;
        v.sr.sharedMaterial = m;
    }

    // radius ichidagi eng yirik shahar (poytaxt, viloyat markazi); bir xil kattalikda bo'lsa eng yaqini
    CityInfo NearestCity(TownFaction f)
    {
        CityInfo best = null;
        float bestScore = float.MaxValue, lim = cityMatchDeg * cityMatchDeg;
        foreach (var c in CityData.All)
        {
            float dy = c.lat - f.lat, dx = (c.lon - f.lon) * Mathf.Cos(f.lat * Mathf.Deg2Rad);
            float d = dx * dx + dy * dy;
            if (d > lim) continue;
            float score = d / (1f + c.size + (c.curated ? 1f : 0f));   // yaqinlik asosiy, kattalik biroz yordam beradi
            if (score < bestScore) { bestScore = score; best = c; }
        }
        return best;
    }

    Vector3 LatLonToWorld(float lat, float lon)
    {
        float u = (lon + 180f) / 360f, v = (lat + 90f) / 180f;
        Vector3 s = mapView.mapQuad.lossyScale, p = mapView.mapQuad.position;
        return new Vector3(p.x + (u - 0.5f) * s.x, p.y + (v - 0.5f) * s.y, -0.4f);
    }

    // shahar atrofini aylana bo'ylab ko'zdan kechiradi: avval eng yaqin halqa, unda avval qulay tomonlar
    Vector3 FindSpot(TownFaction f, CityInfo city, List<Vector3> placed)
    {
        Vector3 c = city != null ? mapView.Center(city) : LatLonToWorld(f.lat, f.lon);
        c.z = -0.4f;
        float own = city != null ? mapView.Radius(city) : 0f;
        float er = emblemKm * upk, gap = gapKm * upk;

        // atrofdagi barcha aholi punktlari (haqiqiy o'lchamda)
        var avoid = new List<Vector3>();
        float degLat = searchMaxKm / 111f + 1f;
        float cosLat = Mathf.Max(0.2f, Mathf.Cos(f.lat * Mathf.Deg2Rad));
        foreach (var oc in CityData.All)
        {
            if (Mathf.Abs(oc.lat - f.lat) > degLat || Mathf.Abs(oc.lon - f.lon) * cosLat > degLat) continue;
            var oz = mapView.Center(oc);
            avoid.Add(new Vector3(oz.x, oz.y, mapView.Radius(oc)));
        }

        // tekshiriladigan burchaklar: avval qulaylari, keyin har 15 gradus
        var angles = new List<float>(Preferred);
        for (float a = 0f; a < 360f; a += 15f) if (!angles.Contains(a)) angles.Add(a);

        float step = er, need = MinLand, bestLand = 0f;
        Vector3 bestPos = c;
        for (float d = own + gap + er; d <= own + searchMaxKm * upk; d += step)
        {
            foreach (float a in angles)
            {
                float rad = a * Mathf.Deg2Rad;
                var p = new Vector3(c.x + Mathf.Cos(rad) * d, c.y + Mathf.Sin(rad) * d, -0.4f);
                if (!Free(p, er, gap, avoid, placed)) continue;
                float land = LandShare(p);
                if (land >= need) return p;
                need = GoodLand;                        // eng qulay joyi suvda ekan: quruqroq joy qidiriladi
                if (land > bestLand) { bestLand = land; bestPos = p; }
            }
        }
        if (bestLand > 0f) return bestPos;
        Debug.LogWarning(f.name + ": atrofda bo'sh joy topilmadi, shahar pastiga qo'yildi");
        return new Vector3(c.x, c.y - own - gap - er, -0.4f);
    }

    float LandShare(Vector3 p)
    {
        Vector3 s = mapView.mapQuad.lossyScale, o = mapView.mapQuad.position;
        return MapLand.Share(((p.y - o.y) / s.y + 0.5f) * 180f - 90f, ((p.x - o.x) / s.x + 0.5f) * 360f - 180f, emblemKm);
    }

    static bool Free(Vector3 p, float er, float gap, List<Vector3> avoid, List<Vector3> placed)
    {
        foreach (var z in avoid)
            if (((Vector2)p - new Vector2(z.x, z.y)).magnitude < z.z + er + gap) return false;
        foreach (var z in placed)
            if (((Vector2)p - new Vector2(z.x, z.y)).magnitude < z.z + er + gap) return false;
        return true;
    }

    void Update()
    {
        if (views.Count == 0 || cam == null) return;
        float half = cam.orthographicSize;
        float px = 2f * half / Mathf.Max(1, Screen.height);
        float mul = places != null ? places.LabelScaleFor(half) : 1f;
        float gapPx = places != null ? places.labelGap : 8f;

        foreach (var v in views)
        {
            if (!v.burned && Burned.Contains(v.f.id)) BurnView(v);
            // joy o'zgarmaydi
            bool world = WorldMapSystem.WorldOpen, show = WorldMapSystem.Shown(WorldMapSystem.Layer.Faction);
            v.r = world ? WorldMapSystem.Px(9f, 24f) * px : Mathf.Max(emblemKm * upk, emblemMinPx * px);
            // dunyo xaritasida shahar rasmi tepada, bayroq pastda turadi: bir-birini yopmaydi
            Vector3 at = world ? v.pos - new Vector3(0f, v.r, 0f) : v.pos;
            if (v.tr.position != at) v.tr.position = at;
            if (v.sr.enabled != show) v.sr.enabled = show;
            if (v.sr.sprite != null)
            {
                var b = v.sr.sprite.bounds.size;
                v.tr.localScale = Vector3.one * (v.r * 2f / Mathf.Max(b.x, b.y, 1e-4f));
            }

            Vector3 bv = cam.WorldToViewportPoint(at - new Vector3(0f, v.r, 0f));
            bool on = show && bv.x > -0.1f && bv.x < 1.1f && bv.y > -0.1f && bv.y < 1.1f;
            if (!on) { MapLabels.Hide(v.text); continue; }
            if (!v.asked && !loading) StartCoroutine(LoadBanner(v));
            v.label.anchorMin = v.label.anchorMax = new Vector2(bv.x, bv.y);
            v.label.anchoredPosition = new Vector2(0f, world ? -2f : -gapPx);
            int fs = world ? WorldMapSystem.FontSize(12, 22) : Mathf.RoundToInt(labelFont * mul);
            if (v.text.fontSize != fs) v.text.fontSize = fs;
            MapLabels.Show(v.text, 6f);
        }
    }

    // belgi ustida ham erkin yuriladi; oyna faqat qidiruv oynasidagi «Kirish» orqali ochiladi
    bool OnTap(Vector3 w)
    {
        return window != null && window.IsOpen;
    }

    void BurnView(View v)
    {
        v.burned = true;
        var sp = IconDatabase.Load("Icons/faction_" + v.f.id + "_burned");
        if (sp != null)
        {
            v.asked = true;
            SetSprite(v, sp);
        }
        else v.sr.color = new Color(0.35f, 0.3f, 0.28f, 1f);
        v.text.text = v.f.name + " (kul)";
    }

    // o'yinchi shu fraksiyaga km dan yaqinmi
    public bool Near(string id, float km)
    {
        if (travel == null) return false;
        Vector2 mp = travel.MarkerPos;
        foreach (var v in views) if (v.f.id == id) return ((Vector2)v.pos - mp).magnitude <= km * upk;
        return false;
    }

    // o'yinchi yonib ketgan fraksiya ustidami
    public bool InBurnedZone()
    {
        if (travel == null) return false;
        Vector2 mp = travel.MarkerPos;
        float lim = enterKm * upk;
        foreach (var v in views) if (v.burned && ((Vector2)v.pos - mp).magnitude <= lim) return true;
        return false;
    }

    // o'yinchi turgan fraksiya (bo'lmasa null)
    public TownFaction FactionHere()
    {
        if (travel == null) return null;
        Vector2 mp = travel.MarkerPos;
        float lim = enterKm * upk;
        foreach (var v in views)
            if (!v.burned && ((Vector2)v.pos - mp).magnitude <= lim) return v.f;
        return null;
    }

    // tranzitda o'yinchi tushadigan joy: belgining pastki cheti
    public bool ArrivalPos(TownFaction f, out Vector3 p)
    {
        foreach (var v in views)
            if (v.f == f)
            {
                p = v.pos + new Vector3(0f, -emblemKm * 0.7f * upk, 0f);
                return true;
            }
        p = Vector3.zero;
        return false;
    }
}