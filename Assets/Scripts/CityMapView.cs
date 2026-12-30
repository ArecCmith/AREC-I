using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// ===== Shaharlar tizimi: xaritadagi ko'rinish =====
// Har bir shahar: muqova rasmi + ramka + nom. Shahar ichi bu yerda chizilmaydi.
// O'z materialini yaratadi, boshqa tizimlar bilan bo'lishmaydi.
public class CityMapView : MonoBehaviour
{
    public static CityMapView Instance { get; private set; }

    public Camera cam;
    public Transform mapQuad;            // BiomeGround (Quad)
    public PlaceLayer places;            // nom hajmi sozlamalari (Label Ref/Min/Max, Gap)
    public WorldMapSystem worldMap;      // globus xaritasi: ochiq bo'lsa faqat yirik shaharlar va poytaxtlar

    [Header("Qachongacha ko'rinadi (ekran yarmi, km): qishloq, shaharcha, shahar, yirik")]
    public float[] showMaxHalfKm = { 200f, 600f, 2500f, 100000f };
    public int maxShown = 600;
    public float refreshSeconds = 0.25f;

    [Header("Ko'rinish")]
    public float cityMinPx = 6f;         // uzoqda doira radiusi kamida shuncha piksel (+2 har o'lchamga)
    public Color ringColor = new Color(0.82f, 0.76f, 0.62f, 1f);
    public Color emptyColor = new Color(0.55f, 0.47f, 0.36f, 1f);   // muqova rasmi bo'lmasa
    public int villageFont = 20;
    public int coverOrder = 4, ringOrder = 5;

    class View
    {
        public CityInfo c;
        public Transform root;
        public SpriteRenderer cover, ring;
        public SpriteRenderer mini;      // dunyo xaritasidagi kichik shahar rasmi
        public RectTransform label;
        public Text text;
        public Vector3 center;
        public float radius;
    }

    readonly Dictionary<int, View> shown = new Dictionary<int, View>();
    readonly HashSet<int> want = new HashSet<int>();
    readonly List<int> tmp = new List<int>();
    readonly List<CityInfo> big = new List<CityInfo>();
    Material mat;
    Sprite coverSp, ringSp, discSp;
    Transform holder, labelRoot;
    float unitsPerKm, refreshT;
    int insideIndex = -1;
    readonly HashSet<int> capitals = new HashSet<int>();
    bool lastWorld, lastCities = true;

    public float UnitsPerKm { get { return unitsPerKm; } }
    public int Version { get; private set; }

    void Awake() { Instance = this; }

    void Start()
    {
        if (cam == null) cam = Camera.main;
        if (places == null) places = FindFirstObjectByType<PlaceLayer>();
        if (mapQuad == null)
        {
            Debug.LogError("CityMapView: Map Quad ulanmagan");
            enabled = false;
            return;
        }
        unitsPerKm = mapQuad.lossyScale.y / (180f * 111f);
        var sh = Shader.Find("Sprites/Default");
        mat = new Material(sh) { name = "CityMapMat" };
        coverSp = IconDatabase.Load("Icons/city_cover");   // shaffof hoshiyasi kesiladi: doira shahar chegarasiga to'liq teng
        ringSp = MakeCircle(false);
        discSp = MakeCircle(true);
        holder = new GameObject("CityMap").transform;
        labelRoot = UiKit.MakeCanvas("CityLabels", 5).transform;

        if (worldMap == null) worldMap = FindFirstObjectByType<WorldMapSystem>();
        LoadCapitals();
        foreach (var c in CityData.All) if (c.size >= 2 || c.curated || capitals.Contains(c.index)) big.Add(c);
        big.Sort((a, b) => b.size.CompareTo(a.size));   // uzoqdan avval yiriklar
        Thin(3.4f, 0);
        Thin(1.8f, 1);
    }

    // dunyo xaritasidagi yirik shaharlar: ustma-ust tushmasligi uchun siyraklashtiriladi (0: avval chiqadi, 1: yana yaqinlashganda)
    readonly Dictionary<int, int> worldBig = new Dictionary<int, int>();

    void Thin(float gapDeg, int tier)
    {
        foreach (var c in CityData.All)         // ro'yxat boshida aholisi ko'plari turadi
        {
            if (c.size < 3 || capitals.Contains(c.index) || worldBig.ContainsKey(c.index)) continue;
            bool free = true;
            foreach (var o in big)
            {
                if (!capitals.Contains(o.index) && !worldBig.ContainsKey(o.index)) continue;
                float dx = o.lon - c.lon, dy = o.lat - c.lat;
                if (dx * dx + dy * dy < gapDeg * gapDeg) { free = false; break; }
            }
            if (free) worldBig[c.index] = tier;
        }
    }

    // capitals.csv: har bir poytaxt koordinatasiga eng yaqin eng yirik shahar poytaxt hisoblanadi
    void LoadCapitals()
    {
        capitals.Clear();
        var ta = Resources.Load<TextAsset>("Data/capitals");
        if (ta == null) return;
        var ci = System.Globalization.CultureInfo.InvariantCulture;
        var lines = ta.text.Split('\n');
        for (int li = 1; li < lines.Length; li++)
        {
            var p = lines[li].Trim().Split(',');
            float lat, lon;
            if (p.Length < 3 || !float.TryParse(p[1], System.Globalization.NumberStyles.Float, ci, out lat) ||
                !float.TryParse(p[2], System.Globalization.NumberStyles.Float, ci, out lon)) continue;
            CityInfo best = null;
            float bestScore = float.MaxValue, cosLat = Mathf.Max(0.2f, Mathf.Cos(lat * Mathf.Deg2Rad));
            foreach (var c in CityData.All)
            {
                float dy = c.lat - lat, dx = (c.lon - lon) * cosLat;
                float d = dx * dx + dy * dy;
                if (d > 0.8f * 0.8f) continue;
                float score = d - c.size * 10f - (c.curated ? 5f : 0f);
                if (score < bestScore) { bestScore = score; best = c; }
            }
            if (best != null) capitals.Add(best.index);
        }
    }

    void OnDestroy()
    {
        if (mat != null) Destroy(mat);
        if (Instance == this) Instance = null;
    }

    // ---------- boshqa tizimlar uchun ----------

    public Vector3 Center(CityInfo c)
    {
        float u = (c.lon + 180f) / 360f, v = (c.lat + 90f) / 180f;
        Vector3 s = mapQuad.lossyScale;
        return new Vector3(mapQuad.position.x + (u - 0.5f) * s.x, mapQuad.position.y + (v - 0.5f) * s.y, -0.4f);
    }

    public float Radius(CityInfo c) { return c.radiusKm * unitsPerKm; }

    // uzoqlashganda doira kattalashtirilgan bo'lsa, shu ko'paytma (shahar ichi ham shunga moslashadi)
    public float ScaleOf(CityInfo c)
    {
        View v;
        return c != null && shown.TryGetValue(c.index, out v) && v.root != null ? v.root.localScale.x : 1f;
    }

    // o'yinchi shu shahar ichida: muqova yashiriladi (null = hech qaysi)
    public void SetInside(CityInfo c)
    {
        insideIndex = c != null ? c.index : -1;
        refreshT = 0f;
    }

    // ekrandagi doira (uzoqda kattalashtirilgani bilan)
    public bool Circle(string id, out Vector3 center, out float radius)
    {
        var c = CityData.Get(id);
        View v;
        if (c != null && shown.TryGetValue(c.index, out v))
        {
            center = v.center;
            radius = v.radius * v.root.localScale.x;
            return true;
        }
        center = Vector3.zero;
        radius = 0f;
        return false;
    }

    // DecorSystem uchun: ekrandagi shaharlar atrofi (x, y = markaz, z = radius)
    public void CollectZones(Vector2 c, float hw, float hh, float mul, List<Vector3> outZones)
    {
        outZones.Clear();
        foreach (var v in shown.Values)
        {
            float r = v.radius * mul;
            if (Mathf.Abs(v.center.x - c.x) < hw + r && Mathf.Abs(v.center.y - c.y) < hh + r)
                outZones.Add(new Vector3(v.center.x, v.center.y, r));
        }
    }

    // ---------- qaysilar ko'rinadi ----------

    void Refresh()
    {
        float half = cam.orthographicSize, halfKm = half / unitsPerKm;
        Vector2 cc = cam.transform.position;
        float hw = half * cam.aspect * 1.2f, hh = half * 1.2f;
        want.Clear();
        if (insideIndex >= 0) want.Add(insideIndex);

        if (halfKm > showMaxHalfKm[1])
        {
            foreach (var c in big) Consider(c, cc, hw, hh, halfKm);
        }
        else
        {
            Vector3 qs = mapQuad.lossyScale;
            float x0 = mapQuad.position.x - qs.x * 0.5f, y0 = mapQuad.position.y - qs.y * 0.5f;
            int lon0 = Mathf.FloorToInt((cc.x - hw - x0) / qs.x * 360f) - 1, lon1 = Mathf.FloorToInt((cc.x + hw - x0) / qs.x * 360f) + 1;
            int lat0 = Mathf.FloorToInt((cc.y - hh - y0) / qs.y * 180f) - 1, lat1 = Mathf.FloorToInt((cc.y + hh - y0) / qs.y * 180f) + 1;
            for (int cy = Mathf.Max(0, lat0); cy <= Mathf.Min(179, lat1); cy++)
                for (int cx = Mathf.Max(0, lon0); cx <= Mathf.Min(359, lon1); cx++)
                    foreach (var c in CityData.InCell(cy * 360 + cx)) Consider(c, cc, hw, hh, halfKm);
        }

        bool changed = false;
        tmp.Clear();
        foreach (var kv in shown) if (!want.Contains(kv.Key)) tmp.Add(kv.Key);
        foreach (int k in tmp)
        {
            Despawn(shown[k]);
            shown.Remove(k);
            changed = true;
        }
        foreach (int k in want)
            if (!shown.ContainsKey(k)) { shown[k] = Spawn(CityData.All[k]); changed = true; }
        if (changed) Version++;
    }

    void Consider(CityInfo c, Vector2 cc, float hw, float hh, float halfKm)
    {
        if (want.Count >= maxShown) return;
        if (worldMap != null && worldMap.IsOpen)
        {
            // dunyo xaritasi: uzoqdan faqat poytaxtlar, yaqinroqdan yirik shaharlar ham
            if (!WorldMapSystem.Shown(WorldMapSystem.Layer.City)) return;
            int tier;
            if (!capitals.Contains(c.index) && !(WorldMapSystem.Near && worldBig.TryGetValue(c.index, out tier) && (tier == 0 || halfKm < 3300f))) return;
        }
        else if (!c.curated && halfKm > showMaxHalfKm[c.size]) return;
        Vector3 p = Center(c);
        float r = Radius(c) + hh * 0.05f;
        if (Mathf.Abs(p.x - cc.x) > hw + r || Mathf.Abs(p.y - cc.y) > hh + r) return;
        want.Add(c.index);
    }

    // ---------- yaratish ----------

    SpriteRenderer SR(Transform parent, Sprite sp, Color col, int order)
    {
        var go = new GameObject("S");
        go.transform.SetParent(parent, false);
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = sp;
        sr.color = col;
        sr.sortingOrder = order;
        sr.sharedMaterial = mat;
        return sr;
    }

    View Spawn(CityInfo c)
    {
        var v = new View { c = c, center = Center(c), radius = Radius(c) };
        v.root = new GameObject("City_" + c.id).transform;
        v.root.SetParent(holder, false);
        v.root.position = v.center;

        if (coverSp != null)
        {
            v.cover = SR(v.root, coverSp, Color.white, coverOrder);
            v.cover.transform.localScale = Vector3.one * (v.radius * 2f / Mathf.Max(coverSp.bounds.size.x, 1e-4f));
        }
        else
        {
            v.cover = SR(v.root, discSp, emptyColor, coverOrder);
            v.cover.transform.localScale = Vector3.one * v.radius * 2f;
        }
        v.ring = SR(v.root, ringSp, ringColor, ringOrder);
        v.ring.transform.localScale = Vector3.one * v.radius * 2f;

        var t = UiKit.NewText(c.name, labelRoot, villageFont + 2 * c.size + (c.curated ? 2 : 0), TextAnchor.UpperCenter);
        t.text = c.name;
        t.color = c.size >= 2 ? new Color(1f, 0.95f, 0.85f) : new Color(0.9f, 0.88f, 0.8f, 0.95f);
        t.raycastTarget = false;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        var shd = t.gameObject.AddComponent<Shadow>();
        shd.effectColor = new Color(0f, 0f, 0f, 0.9f);
        shd.effectDistance = new Vector2(2f, -2f);
        v.text = t;
        v.label = t.rectTransform;
        v.label.sizeDelta = new Vector2(320f, 40f);
        v.label.pivot = new Vector2(0.5f, 1f);
        v.label.gameObject.SetActive(false);
        return v;
    }

    // dunyo xaritasida shahar o'rnida kichik vayrona shahar rasmi turadi
    readonly Dictionary<Sprite, Material> miniMats = new Dictionary<Sprite, Material>();
    Sprite capSp, bigSp;

    float Mini(View v, bool capital, float px)
    {
        if (v.mini == null)
        {
            if (capSp == null) { capSp = Resources.Load<Sprite>("Icons/xarita/map_city_capital"); bigSp = Resources.Load<Sprite>("Icons/xarita/map_city_big"); }
            var sp = capital ? capSp : bigSp;
            if (sp == null) return 0f;
            v.mini = new GameObject("Mini").AddComponent<SpriteRenderer>();
            v.mini.transform.SetParent(holder, false);
            v.mini.sprite = sp;
            v.mini.sortingOrder = 7;
            Material m;
            if (!miniMats.TryGetValue(sp, out m)) miniMats[sp] = m = new Material(Shader.Find("Sprites/Default")) { name = sp.name, mainTexture = sp.texture };
            v.mini.sharedMaterial = m;
        }
        if (!v.mini.enabled) v.mini.enabled = true;
        float h = (capital ? WorldMapSystem.Px(17f, 46f) : WorldMapSystem.Px(12f, 34f)) * px;
        v.mini.transform.localScale = Vector3.one * (h / Mathf.Max(v.mini.sprite.bounds.size.y, 1e-4f));
        v.mini.transform.position = v.center + new Vector3(0f, h * 0.5f, 0f);
        return h;
    }

    static void Despawn(View v)
    {
        if (v.root != null) Destroy(v.root.gameObject);
        if (v.mini != null) Destroy(v.mini.gameObject);
        if (v.label != null) Destroy(v.label.gameObject);
    }

    // ramka (halqa) yoki to'liq doira, 1 birlik eni
    static Sprite MakeCircle(bool filled)
    {
        int s = filled ? 128 : 512;
        var tex = new Texture2D(s, s, TextureFormat.RGBA32, false);
        var px = new Color32[s * s];
        float c = (s - 1) * 0.5f;
        for (int y = 0; y < s; y++)
            for (int x = 0; x < s; x++)
            {
                float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c)) / (s * 0.5f);
                byte a = 0, v = 255;
                if (filled) a = (byte)(Mathf.Clamp01((1f - d) * 60f) * 255f);
                else if (d <= 1f && d >= 0.955f) a = (byte)(Mathf.Clamp01((1f - d) * 200f) * 255f);
                else if (d < 0.955f && d > 0.9f) { a = (byte)((1f - (0.955f - d) / 0.055f) * 110f); v = 0; }
                px[y * s + x] = new Color32(v, v, v, a);
            }
        tex.SetPixels32(px);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), s);
    }

    // ---------- har kadr ----------

    void Update()
    {
        if (cam == null || mapQuad == null) return;
        bool world = worldMap != null && worldMap.IsOpen;
        bool cities = WorldMapSystem.Shown(WorldMapSystem.Layer.City);
        if (world != lastWorld || cities != lastCities) { lastWorld = world; lastCities = cities; refreshT = 0f; }
        refreshT -= Time.deltaTime;
        if (refreshT <= 0f)
        {
            refreshT = refreshSeconds;
            Refresh();
        }

        float half = cam.orthographicSize;
        float px = 2f * half / Mathf.Max(1, Screen.height);
        float mul = places != null ? places.LabelScaleFor(half) : 1f;
        float gap = places != null ? places.labelGap : 8f;
        foreach (var v in shown.Values)
        {
            float minR = (cityMinPx + 2f * v.c.size) * px;
            float sc = Mathf.Max(1f, minR / v.radius);
            if (Mathf.Abs(v.root.localScale.x - sc) > 0.0001f) v.root.localScale = Vector3.one * sc;

            bool inside = v.c.index == insideIndex;
            if (v.cover.enabled == (inside || world)) v.cover.enabled = !(inside || world);
            if (v.ring.enabled == world) v.ring.enabled = !world;

            if (world)
            {
                bool cap = capitals.Contains(v.c.index);
                float h = Mini(v, cap, px);
                Vector3 tv = cam.WorldToViewportPoint(v.center + new Vector3(0f, h, 0f));
                bool vis = WorldMapSystem.Shown(WorldMapSystem.Layer.City) && tv.x > -0.05f && tv.x < 1.05f && tv.y > -0.05f && tv.y < 1.05f;
                if (!vis) { MapLabels.Hide(v.text); continue; }
                int ws = cap ? WorldMapSystem.FontSize(15, 27) : WorldMapSystem.FontSize(13, 23);
                if (v.text.fontSize != ws) v.text.fontSize = ws;
                v.label.anchorMin = v.label.anchorMax = new Vector2(tv.x, tv.y);
                v.label.anchoredPosition = new Vector2(0f, ws * 1.25f);         // nomi rasmining tepasida: pastida fraksiya bayrog'i
                MapLabels.Show(v.text, v.c.size + (cap ? 10f : 0f));
                continue;
            }
            if (v.mini != null && v.mini.enabled) v.mini.enabled = false;

            Vector3 bv = cam.WorldToViewportPoint(v.center - new Vector3(0f, v.radius * sc, 0f));
            bool on = bv.x > -0.1f && bv.x < 1.1f && bv.y > -0.1f && bv.y < 1.1f;
            if (!on) { MapLabels.Hide(v.text); continue; }
            v.label.anchorMin = v.label.anchorMax = new Vector2(bv.x, bv.y);
            v.label.anchoredPosition = new Vector2(0f, -gap);
            int fs = Mathf.RoundToInt((villageFont + 2 * v.c.size + (v.c.curated ? 2 : 0)) * mul);
            if (v.text.fontSize != fs) v.text.fontSize = fs;

            // ustma-ust tushsa: poytaxt va yirik shaharlar qoladi, keyin inlar, fraksiyalar, mayda joylar
            float prio = v.c.size + v.c.radiusKm * 0.001f;
            if (inside) prio += 20f;
            else if (v.c.curated || capitals.Contains(v.c.index)) prio += 10f;
            else if (v.c.size >= 3) prio += 5f;
            MapLabels.Show(v.text, prio);
        }
    }
}