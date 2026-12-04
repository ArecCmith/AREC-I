using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

// Shahar va qishloqlar: places.csv + settlements.csv, ichki ko'rinish layouts.bytes dan (Settlement Baker)
// Faqat ekranda ko'rinadiganlari yaratiladi
public class CitySystem : MonoBehaviour
{
    public static CitySystem Instance { get; private set; }

    public TravelController travel;
    public SurvivalStats stats;
    public Inventory inventory;
    public PlaceLayer places;
    public GroundSystem ground;
    public EncounterSystem encounters;
    public ProgressionSystem progression;
    public Camera cam;
    public Transform mapQuad;        // BiomeGround (Quad)
    public Material markerMaterial;  // Marker (Sprites/Default)
    public Material snowMaterial;    // DecorSnowMat (binolar qishda oqaradi)
    public Texture2D cityGround;     // Assets/Art/Ground/ground_city

    [Header("O'lchamlar: qishloq, shaharcha, shahar, yirik shahar")]
    public float[] radiusKm = { 6f, 10f, 18f, 30f };
    public float[] showMaxHalfKm = { 120f, 300f, 900f, 100000f };

    [Header("Ko'rinish")]
    public float detailFrac = 0.12f;
    public float labelScale = 0.012f;
    public int maxSpawned = 600;
    public float refreshSeconds = 0.25f;
    public float groundTileKm = 6f;
    public Color groundTint = Color.white;
    public Color ringColor = new Color(0.82f, 0.76f, 0.62f, 1f);
    public Color highlightColor = new Color(0.55f, 1f, 0.45f, 1f);
    public float highlightWidth = 0.004f;   // yashil chiziq qalinligi (shahar radiusiga nisbatan)
    [Range(0.5f, 1f)] public float minLandShare = 0.85f;   // doiraning kamida shuncha qismi quruqlikda bo'lsin

    [Header("Shahar ichida yurish")]
    public float walkBaseDays = 0.01f;
    public float walkDaysPerRadius = 0.03f;

    [Header("Mashinalar")]
    public string carModels = "car_sedan:40;car_pickup:25;car_minibus:15;car_truck:10;car_bus:5";
    public float carSearchDays = 0.1f;
    public int maxStacks = 10;   // binoda eng ko'p necha xil narsa (2 qator x 5)
    // qaysi garajdan qaysi mashina chiqadi (majmua.qism yoki bino), | bilan bir nechta variant
    public string garageVehicles = "hospital.ambulance=car_ambulance;fire_station.depot=car_firetruck;police.garage=car_police;" +
                                   "military.garage=car_army_truck;bank.garage=car_cashvan;factory.garage=car_truck;garage=car_sedan|car_pickup";
    readonly Dictionary<string, string[]> garageMap = new Dictionary<string, string[]>();

    [Header("Albom")]
    public float healthPerPlate = 2f;

    // ---------- ma'lumot turlari ----------

    class BType
    {
        public string id, name, kind;
        public bool village;
        public float weight = 1f, days = 0.2f;
        public int min = 1, max = 2;
        public Color color = Color.gray;
        public List<KeyValuePair<string, float>> loot = new List<KeyValuePair<string, float>>();
        public Sprite sprite;
    }

    class CPart
    {
        public string id, name;
        public float days = 0.2f;
        public int min = 1, max = 2;
        public List<KeyValuePair<string, float>> loot = new List<KeyValuePair<string, float>>();
        public List<Vector2> poly = new List<Vector2>();
    }

    class CType
    {
        public string id, name, size;
        public int minSize, maxSize;
        public float weight = 1f;
        public List<CPart> parts = new List<CPart>();
        public Sprite sprite;
    }

    class Lay
    {
        public int size;
        public float unit;
        public readonly List<Vector2[]> roads = new List<Vector2[]>();
        public readonly List<Vector3> slots = new List<Vector3>();   // x, y, z = sinf (0..2) + 128 zaxira
        public readonly List<Vector3> cars = new List<Vector3>();    // x, y, burchak
    }

    class Settlement
    {
        public string id, name, country;
        public float lat, lon;
        public int size, cell;
        public bool curated;
        public Vector3 center;
        public float radius;
    }

    class Spot
    {
        public int key;
        public string title;
        public bool car;
        public float days;
        public int min, max;
        public List<KeyValuePair<string, float>> loot;
        public Vector2 pos;           // markazga nisbatan
        public Vector2[] poly;        // bosiladigan va yashil chiziq bilan o'raladigan shakl
        public float area;
        public SpriteRenderer sr;     // xiralashtirish uchun (majmua qismlarida yo'q)
        public Color baseColor = Color.white;
        public string vehicle;
        public List<KeyValuePair<string, int>> contents;   // binoning ichidagi narsalar (soni bilan)
    }

    class City
    {
        public Settlement s;
        public Transform root, detail;
        public TextMesh label;
        public bool built;
        public readonly List<Spot> spots = new List<Spot>();
    }

    readonly List<BType> smallTypes = new List<BType>(), mediumTypes = new List<BType>();
    readonly List<CType> complexTypes = new List<CType>();
    CType gasSmall;
    readonly List<KeyValuePair<string, float>> cars = new List<KeyValuePair<string, float>>();
    readonly List<Settlement> all = new List<Settlement>();
    readonly List<Settlement> big = new List<Settlement>();
    readonly Dictionary<int, List<Settlement>> byCell = new Dictionary<int, List<Settlement>>();
    readonly Dictionary<string, Settlement> byId = new Dictionary<string, Settlement>();
    readonly Dictionary<string, City> spawned = new Dictionary<string, City>();
    readonly Dictionary<string, HashSet<int>> searched = new Dictionary<string, HashSet<int>>();
    readonly HashSet<string> album = new HashSet<string>();
    readonly HashSet<string> want = new HashSet<string>();
    readonly List<string> tmpRemove = new List<string>();
    readonly Dictionary<string, int> layOffset = new Dictionary<string, int>();
    byte[] layBytes;
    Color32[] landPx;
    int landW, landH;
    int movedCount, droppedCount;

    City current;
    int spot = -1;
    Settlement pending;
    Vector3 localPos;
    bool hasLocal;
    int autoCell = -1;
    float refreshT;
    float unitsPerKm;
    Sprite square, ringSprite;
    Font font;
    Material groundMat;
    readonly Mesh[] discMesh = new Mesh[4];
    GameObject highlight;
    TextMesh highlightLabel;

    public int Version { get; private set; }
    public bool HasLocal { get { return hasLocal; } }
    public Vector3 LocalPos { get { return localPos; } }

    void Start()
    {
        Instance = this;
        if (cam == null) cam = Camera.main;
        if (travel == null || mapQuad == null)
        {
            Debug.LogError("CitySystem: Travel yoki Map Quad ulanmagan");
            enabled = false;
            return;
        }
        unitsPerKm = mapQuad.lossyScale.y / (180f * 111f);
        square = MakeSquare();
        ringSprite = MakeRing();
        font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (cityGround != null && markerMaterial != null)
        {
            groundMat = new Material(markerMaterial);
            groundMat.mainTexture = cityGround;
            cityGround.wrapMode = TextureWrapMode.Repeat;
        }
        LoadBuildings();
        LoadComplexes();
        ParseList(carModels, cars, true);
        foreach (var part in garageVehicles.Split(';'))
        {
            int eq = part.IndexOf('=');
            if (eq > 0) garageMap[part.Substring(0, eq).Trim()] = part.Substring(eq + 1).Split('|');
        }
        LoadLayouts();
        if (travel.biomeIdMap != null)
        {
            landPx = travel.biomeIdMap.GetPixels32();
            MapLand.Ensure(travel.biomeIdMap);
            landW = travel.biomeIdMap.width;
            landH = travel.biomeIdMap.height;
        }
        LoadSettlements();
        travel.TapHooks.Add(OnTap);
        StartCoroutine(HookSafe());
    }

    // shahar (100 ming+) bor kataklarda tasodifiy to'qnashuv bo'lmaydi
    IEnumerator HookSafe()
    {
        yield return null;
        if (encounters == null) yield break;
        var prev = encounters.SafeAt;
        encounters.SafeAt = cell => (prev != null && prev(cell)) || IsCityCell(cell);
    }

    bool IsCityCell(int cell)
    {
        List<Settlement> l;
        if (!byCell.TryGetValue(cell, out l)) return false;
        foreach (var s in l) if (s.size >= 2) return true;
        return false;
    }

    // ---------- CSV ----------

    static void ParseList(string s, List<KeyValuePair<string, float>> outList, bool itemsOnly)
    {
        outList.Clear();
        if (string.IsNullOrEmpty(s)) return;
        foreach (var part in s.Split(';'))
        {
            string[] kv = part.Split(':');
            float v;
            if (kv.Length >= 2 && float.TryParse(kv[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v) &&
                (!itemsOnly || ItemDatabase.Get(kv[0].Trim()) != null))
                outList.Add(new KeyValuePair<string, float>(kv[0].Trim(), v));
        }
    }

    static bool ReadCsv(string res, out List<string[]> rows, out Dictionary<string, int> map)
    {
        rows = new List<string[]>();
        map = new Dictionary<string, int>(System.StringComparer.OrdinalIgnoreCase);
        var ta = Resources.Load<TextAsset>(res);
        if (ta == null) { Debug.LogWarning(res + ".csv topilmadi"); return false; }
        var lines = ta.text.Split('\n');
        var head = lines[0].Trim().TrimStart('\uFEFF').Split(',');
        for (int i = 0; i < head.Length; i++) map[head[i].Trim()] = i;
        for (int li = 1; li < lines.Length; li++)
        {
            string line = lines[li].Trim();
            if (line.Length == 0 || line.StartsWith("#")) continue;
            rows.Add(line.Split(','));
        }
        return true;
    }

    static string S(string[] c, Dictionary<string, int> m, string key)
    {
        int i;
        return m.TryGetValue(key, out i) && i < c.Length ? c[i].Trim() : "";
    }

    static float F(string s, float def)
    {
        float v;
        return float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : def;
    }

    void LoadBuildings()
    {
        List<string[]> rows;
        Dictionary<string, int> m;
        if (!ReadCsv("Data/buildings", out rows, out m)) return;
        foreach (var c in rows)
        {
            var t = new BType { id = S(c, m, "id"), name = S(c, m, "name"), kind = S(c, m, "kind") };
            if (string.IsNullOrEmpty(t.id)) continue;
            t.village = S(c, m, "village") == "1";
            t.weight = F(S(c, m, "weight"), 1f);
            t.days = F(S(c, m, "days"), 0.2f);
            t.min = (int)F(S(c, m, "min"), 1f);
            t.max = (int)F(S(c, m, "max"), 2f);
            Color col;
            if (ColorUtility.TryParseHtmlString(S(c, m, "color"), out col)) t.color = col;
            ParseList(S(c, m, "loot"), t.loot, true);
            t.sprite = IconDatabase.Load("Icons/bld_" + t.id);
            if (t.kind == "medium") mediumTypes.Add(t); else smallTypes.Add(t);
        }
    }

    void LoadComplexes()
    {
        List<string[]> rows;
        Dictionary<string, int> m;
        if (!ReadCsv("Data/complexes", out rows, out m)) return;
        var byIdC = new Dictionary<string, CType>();
        foreach (var c in rows)
        {
            var t = new CType { id = S(c, m, "id"), name = S(c, m, "name"), size = S(c, m, "size") };
            if (string.IsNullOrEmpty(t.id)) continue;
            t.minSize = (int)F(S(c, m, "minSize"), 0f);
            t.maxSize = (int)F(S(c, m, "maxSize"), 3f);
            t.weight = F(S(c, m, "weight"), 1f);
            var tex = Resources.Load<Texture2D>("Icons/cmp_" + t.id);   // qismlar shakli to'liq rasmga nisbatan, shuning uchun kesilmaydi
            if (tex != null) t.sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), tex.width);
            byIdC[t.id] = t;
            if (t.size == "small") { if (gasSmall == null) gasSmall = t; }
            else complexTypes.Add(t);
        }
        if (ReadCsv("Data/complex_parts", out rows, out m))
            foreach (var c in rows)
            {
                CType t;
                if (!byIdC.TryGetValue(S(c, m, "complex"), out t)) continue;
                var p = new CPart { id = S(c, m, "id"), name = S(c, m, "name") };
                p.days = F(S(c, m, "days"), 0.2f);
                p.min = (int)F(S(c, m, "min"), 1f);
                p.max = (int)F(S(c, m, "max"), 2f);
                ParseList(S(c, m, "loot"), p.loot, true);
                foreach (var pt in S(c, m, "poly").Split(';'))
                {
                    var xy = pt.Split(':');
                    if (xy.Length == 2) p.poly.Add(new Vector2(F(xy[0], 0f), F(xy[1], 0f)));
                }
                if (p.poly.Count >= 3) t.parts.Add(p);
            }
    }
    // ---------- layouts.bytes ----------

    void LoadLayouts()
    {
        var ta = Resources.Load<TextAsset>("Data/layouts");
        if (ta == null) { Debug.LogWarning("layouts.bytes topilmadi (Tools → Settlement Baker → Hammasiga sepish)"); return; }
        layBytes = ta.bytes;
        using (var r = new BinaryReader(new MemoryStream(layBytes)))
        {
            r.ReadChars(4);
            int count = r.ReadInt32();
            for (int i = 0; i < count; i++)
            {
                int off = (int)r.BaseStream.Position;
                string id = r.ReadString();
                layOffset[id] = off;
                r.ReadByte();
                r.ReadInt16();
                int nr = r.ReadByte();
                for (int k = 0; k < nr; k++) { int np = r.ReadByte(); r.BaseStream.Position += np * 4; }
                int ns = r.ReadUInt16();
                r.BaseStream.Position += ns * 5;
                int nc = r.ReadByte();
                r.BaseStream.Position += nc * 5;
            }
        }
        Debug.Log("Shahar rejalari yuklandi: " + layOffset.Count);
    }

    Lay ReadLayout(string id)
    {
        int off;
        if (layBytes == null || !layOffset.TryGetValue(id, out off)) return null;
        var L = new Lay();
        using (var r = new BinaryReader(new MemoryStream(layBytes)))
        {
            r.BaseStream.Position = off;
            r.ReadString();
            L.size = r.ReadByte();
            L.unit = r.ReadInt16() / 30000f;
            int nr = r.ReadByte();
            for (int k = 0; k < nr; k++)
            {
                int np = r.ReadByte();
                var pts = new Vector2[np];
                for (int j = 0; j < np; j++) pts[j] = new Vector2(r.ReadInt16() / 30000f, r.ReadInt16() / 30000f);
                L.roads.Add(pts);
            }
            int ns = r.ReadUInt16();
            for (int k = 0; k < ns; k++)
            {
                float x = r.ReadInt16() / 30000f, y = r.ReadInt16() / 30000f;
                L.slots.Add(new Vector3(x, y, r.ReadByte()));
            }
            int nc = r.ReadByte();
            for (int k = 0; k < nc; k++)
            {
                float x = r.ReadInt16() / 30000f, y = r.ReadInt16() / 30000f;
                L.cars.Add(new Vector3(x, y, r.ReadByte() / 255f * 360f));
            }
        }
        return L;
    }

    // ---------- aholi punktlari ----------

    void LoadSettlements()
    {
        foreach (var p in PlaceDatabase.All)
            if (p.type == "city") Add(p.id, p.name, p.lat, p.lon, Mathf.Clamp(p.size, 1, 3), p.country, true);

        var ta = Resources.Load<TextAsset>("Data/settlements");
        if (ta != null)
        {
            var ci = CultureInfo.InvariantCulture;
            var lines = ta.text.Split('\n');
            for (int li = 1; li < lines.Length; li++)
            {
                var c = lines[li].Trim().Split(',');
                if (c.Length < 6) continue;
                float lat, lon;
                int size;
                if (!float.TryParse(c[2], NumberStyles.Float, ci, out lat) || !float.TryParse(c[3], NumberStyles.Float, ci, out lon) ||
                    !int.TryParse(c[4], out size)) continue;
                Add(c[0], c[1], lat, lon, Mathf.Clamp(size, 0, 3), c[5], false);
            }
        }
        Debug.Log("Aholi punktlari yuklandi: " + all.Count + " (qirg'oqdan surildi: " + movedCount + ", suvda qolgani uchun olib tashlandi: " + droppedCount + ")");
    }

    bool IsLandWorld(Vector2 p)
    {
        if (landPx == null) return true;
        Vector3 s = mapQuad.lossyScale;
        float u = (p.x - (mapQuad.position.x - s.x * 0.5f)) / s.x;
        float v = (p.y - (mapQuad.position.y - s.y * 0.5f)) / s.y;
        if (u < 0f || u >= 1f || v < 0f || v >= 1f) return false;
        return MapLand.IsLand(u, v);
    }

    // doiraning qancha qismi quruqlikda (markaz + ikki halqa)
    float LandShare(Vector2 c, float r)
    {
        int land = 0, total = 0;
        if (IsLandWorld(c)) land++;
        total++;
        for (int i = 0; i < 16; i++)
        {
            float a = i * Mathf.PI * 2f / 16f;
            var d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
            if (IsLandWorld(c + d * r)) land++;
            if (IsLandWorld(c + d * r * 0.55f)) land++;
            total += 2;
        }
        return land / (float)total;
    }

    void Add(string id, string name, float lat, float lon, int size, string country, bool curated)
    {
        if (string.IsNullOrEmpty(id) || byId.ContainsKey(id)) return;
        var s = new Settlement { id = id, name = name, lat = lat, lon = lon, size = size, country = country, curated = curated };
        s.center = LatLonToWorld(lat, lon);
        s.radius = radiusKm[size] * unitsPerKm;

        // doira suvga chiqib ketsa, quruqlik tomonga suramiz
        Vector2 c0 = s.center;
        if (LandShare(c0, s.radius) < minLandShare)
        {
            bool found = false;
            for (int k = 1; k <= 8 && !found; k++)
                for (int j = 0; j < 16 && !found; j++)
                {
                    float a = j * Mathf.PI * 2f / 16f + k * 0.37f;
                    var p = c0 + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * s.radius * 0.35f * k;
                    if (LandShare(p, s.radius) >= minLandShare)
                    {
                        s.center = new Vector3(p.x, p.y, s.center.z);
                        found = true;
                    }
                }
            if (!found) { droppedCount++; return; }
            movedCount++;
            Vector3 qs = mapQuad.lossyScale;
            s.lon = (s.center.x - (mapQuad.position.x - qs.x * 0.5f)) / qs.x * 360f - 180f;
            s.lat = (s.center.y - (mapQuad.position.y - qs.y * 0.5f)) / qs.y * 180f - 90f;
        }

        int cx = Mathf.Clamp(Mathf.FloorToInt(s.lon + 180f), 0, 359);
        int cy = Mathf.Clamp(Mathf.FloorToInt(s.lat + 90f), 0, 179);
        s.cell = cy * 360 + cx;
        all.Add(s);
        byId[id] = s;
        if (size >= 2) big.Add(s);
        List<Settlement> l;
        if (!byCell.TryGetValue(s.cell, out l)) byCell[s.cell] = l = new List<Settlement>();
        l.Add(s);
    }

    static int Hash(string s)
    {
        unchecked
        {
            uint h = 2166136261;
            foreach (char ch in s) { h ^= ch; h *= 16777619; }
            return (int)(h & 0x7fffffff);
        }
    }

    Vector3 LatLonToWorld(float lat, float lon)
    {
        float u = (lon + 180f) / 360f;
        float v = (lat + 90f) / 180f;
        Vector3 s = mapQuad.lossyScale;
        return new Vector3(mapQuad.position.x + (u - 0.5f) * s.x, mapQuad.position.y + (v - 0.5f) * s.y, -0.4f);
    }

    // ---------- yasash yordamchilari ----------

    static Sprite MakeSquare()
    {
        var tex = new Texture2D(4, 4, TextureFormat.RGBA32, false);
        var px = new Color32[16];
        for (int i = 0; i < 16; i++) px[i] = new Color32(255, 255, 255, 255);
        tex.SetPixels32(px);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 4f);
    }

    // doira ramkasi: chetida och halqa, ichki tomonga yumshoq soya
    static Sprite MakeRing()
    {
        int s = 512;
        var tex = new Texture2D(s, s, TextureFormat.RGBA32, false);
        var px = new Color32[s * s];
        float c = (s - 1) * 0.5f;
        for (int y = 0; y < s; y++)
            for (int x = 0; x < s; x++)
            {
                float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c)) / (s * 0.5f);
                byte a = 0, v = 255;
                if (d <= 1f && d >= 0.955f) { a = (byte)(Mathf.Clamp01((1f - d) * 200f) * 255f); v = 255; }
                else if (d < 0.955f && d > 0.9f) { a = (byte)((1f - (0.955f - d) / 0.055f) * 110f); v = 0; }   // ichki soya
                px[y * s + x] = new Color32(v, v, v, a);
            }
        tex.SetPixels32(px);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), s);
    }

    // radiusi 1 bo'lgan doira, UV tuproq teksturasi takrorlanishi uchun km bo'yicha
    Mesh DiscMesh(int size)
    {
        if (discMesh[size] != null) return discMesh[size];
        int n = 64;
        var v = new Vector3[n + 1];
        var uv = new Vector2[n + 1];
        var col = new Color[n + 1];
        var tri = new int[n * 3];
        float tile = radiusKm[size] / Mathf.Max(0.1f, groundTileKm);
        v[0] = Vector3.zero;
        uv[0] = Vector2.zero;
        for (int i = 0; i < n; i++)
        {
            float a = i * Mathf.PI * 2f / n;
            v[i + 1] = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f);
            uv[i + 1] = new Vector2(v[i + 1].x, v[i + 1].y) * tile;
            tri[i * 3] = 0;
            tri[i * 3 + 1] = (i + 1) % n + 1;
            tri[i * 3 + 2] = i + 1;
        }
        for (int i = 0; i <= n; i++) col[i] = groundTint;
        var m = new Mesh { vertices = v, uv = uv, colors = col, triangles = tri };
        m.RecalculateBounds();
        discMesh[size] = m;
        return m;
    }

    SpriteRenderer MakeSR(Transform parent, Sprite sp, Color col, int order, Material mat = null)
    {
        var go = new GameObject("S");
        go.transform.SetParent(parent, false);
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = sp;
        sr.color = col;
        sr.sortingOrder = order;
        if (mat != null) sr.sharedMaterial = mat;
        else if (markerMaterial != null) sr.sharedMaterial = markerMaterial;
        return sr;
    }

    // qalin chiziqlardan iborat mesh (yo'llar va yashil belgi uchun)
    MeshRenderer LineMesh(Transform parent, List<Vector2[]> lines, float width, Color col, int order, bool closed, string name)
    {
        var verts = new List<Vector3>();
        var cols = new List<Color>();
        var tris = new List<int>();
        foreach (var pts in lines)
        {
            int cnt = closed ? pts.Length : pts.Length - 1;
            for (int i = 0; i < cnt; i++)
            {
                Vector2 a = pts[i], b = pts[(i + 1) % pts.Length];
                Vector2 d = (b - a);
                if (d.sqrMagnitude < 1e-12f) continue;
                d.Normalize();
                Vector2 nrm = new Vector2(-d.y, d.x) * width * 0.5f;
                Vector2 a2 = a - d * width * 0.5f, b2 = b + d * width * 0.5f;
                int v0 = verts.Count;
                verts.Add(a2 - nrm); verts.Add(a2 + nrm); verts.Add(b2 + nrm); verts.Add(b2 - nrm);
                for (int k = 0; k < 4; k++) cols.Add(col);
                tris.Add(v0); tris.Add(v0 + 1); tris.Add(v0 + 2);
                tris.Add(v0); tris.Add(v0 + 2); tris.Add(v0 + 3);
            }
        }
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var m = new Mesh();
        m.SetVertices(verts);
        m.SetColors(cols);
        m.SetTriangles(tris, 0);
        m.RecalculateBounds();
        go.AddComponent<MeshFilter>().sharedMesh = m;
        var mr = go.AddComponent<MeshRenderer>();
        if (markerMaterial != null) mr.sharedMaterial = markerMaterial;
        mr.sortingOrder = order;
        return mr;
    }

    // ---------- ko'rinadiganlarni yaratish va o'chirish ----------

    void RefreshSpawned()
    {
        float half = cam.orthographicSize;
        float halfKm = half / unitsPerKm;
        Vector2 c = cam.transform.position;
        float hw = half * cam.aspect * 1.2f, hh = half * 1.2f;
        want.Clear();
        if (current != null) want.Add(current.s.id);

        if (halfKm > showMaxHalfKm[1])
        {
            foreach (var s in big) Consider(s, c, hw, hh, halfKm);
        }
        else
        {
            Vector3 qs = mapQuad.lossyScale;
            float x0 = mapQuad.position.x - qs.x * 0.5f, y0 = mapQuad.position.y - qs.y * 0.5f;
            int lon0 = Mathf.FloorToInt((c.x - hw - x0) / qs.x * 360f) - 1, lon1 = Mathf.FloorToInt((c.x + hw - x0) / qs.x * 360f) + 1;
            int lat0 = Mathf.FloorToInt((c.y - hh - y0) / qs.y * 180f) - 1, lat1 = Mathf.FloorToInt((c.y + hh - y0) / qs.y * 180f) + 1;
            for (int cy = Mathf.Max(0, lat0); cy <= Mathf.Min(179, lat1); cy++)
                for (int cx = Mathf.Max(0, lon0); cx <= Mathf.Min(359, lon1); cx++)
                {
                    List<Settlement> l;
                    if (byCell.TryGetValue(cy * 360 + cx, out l))
                        foreach (var s in l) Consider(s, c, hw, hh, halfKm);
                }
        }

        bool changed = false;
        tmpRemove.Clear();
        foreach (var kv in spawned) if (!want.Contains(kv.Key)) tmpRemove.Add(kv.Key);
        foreach (var id in tmpRemove)
        {
            if (spawned[id].root != null) Destroy(spawned[id].root.gameObject);
            spawned.Remove(id);
            changed = true;
        }
        foreach (var id in want)
            if (!spawned.ContainsKey(id)) { Spawn(byId[id]); changed = true; }
        if (changed) Version++;
    }

    void Consider(Settlement s, Vector2 c, float hw, float hh, float halfKm)
    {
        if (want.Count >= maxSpawned) return;
        if (halfKm > showMaxHalfKm[s.size]) return;
        if (Mathf.Abs(s.center.x - c.x) > hw + s.radius || Mathf.Abs(s.center.y - c.y) > hh + s.radius) return;
        want.Add(s.id);
    }

    void Spawn(Settlement s)
    {
        var city = new City { s = s };
        city.root = new GameObject("City_" + s.id).transform;
        city.root.position = s.center;
        float R = s.radius;

        // tuproq
        if (groundMat != null)
        {
            var g = new GameObject("Ground");
            g.transform.SetParent(city.root, false);
            g.transform.localScale = new Vector3(R, R, 1f);
            g.AddComponent<MeshFilter>().sharedMesh = DiscMesh(s.size);
            var mr = g.AddComponent<MeshRenderer>();
            mr.sharedMaterial = groundMat;
            mr.sortingOrder = 3;
        }
        else
        {
            var bg = MakeSR(city.root, ringSprite, new Color(0.55f, 0.47f, 0.36f), 3);
            bg.sprite = MakeSquare();
            bg.transform.localScale = Vector3.one * R * 2f;
        }
        // ramka
        var ring = MakeSR(city.root, ringSprite, ringColor, 5);
        ring.transform.localScale = Vector3.one * R * 2f;

        if (!s.curated && font != null)   // places.csv shaharlarining nomini PlaceLayer chizadi
        {
            var go = new GameObject("Label");
            go.transform.SetParent(city.root, false);
            go.transform.localPosition = new Vector3(0f, R * 1.05f, -0.1f);
            var tm = go.AddComponent<TextMesh>();
            tm.text = s.name;
            tm.font = font;
            tm.fontSize = 64;
            tm.characterSize = 0.1f;
            tm.anchor = TextAnchor.LowerCenter;
            tm.alignment = TextAlignment.Center;
            tm.color = s.size >= 2 ? new Color(1f, 0.95f, 0.85f) : new Color(0.9f, 0.88f, 0.8f, 0.9f);
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = font.material;
            mr.sortingOrder = 9;
            city.label = tm;
        }
        spawned[s.id] = city;
    }

    // DecorSystem uchun: ekrandagi aholi punktlari atrofi (x, y = markaz, z = radius)
    public void CollectZones(Vector2 c, float hw, float hh, float mul, List<Vector3> outZones)
    {
        outZones.Clear();
        foreach (var city in spawned.Values)
        {
            var s = city.s;
            float r = s.radius * mul;
            if (Mathf.Abs(s.center.x - c.x) < hw + r && Mathf.Abs(s.center.y - c.y) < hh + r)
                outZones.Add(new Vector3(s.center.x, s.center.y, r));
        }
    }
    // ---------- ichki qism: yo'llar, binolar, majmualar, mashinalar ----------
    string VehicleFor(string key, string seed)
    {
        string[] opts;
        if (!garageMap.TryGetValue(key, out opts) || opts.Length == 0) return null;
        string id = opts[(Hash(seed) & 0x7fffffff) % opts.Length].Trim();
        return ItemDatabase.Get(id) != null ? id : null;
    }

    BType PickType(List<BType> list, uint h, bool village)
    {
        float total = 0f;
        foreach (var t in list) if (!village || t.village) total += t.weight;
        if (total <= 0f) return null;
        float r = (h % 10000u) / 10000f * total;
        foreach (var t in list)
        {
            if (village && !t.village) continue;
            r -= t.weight;
            if (r <= 0f) return t;
        }
        return list[list.Count - 1];
    }

    static float PolyArea(Vector2[] p)
    {
        float a = 0f;
        for (int i = 0, j = p.Length - 1; i < p.Length; j = i++) a += (p[j].x + p[i].x) * (p[j].y - p[i].y);
        return Mathf.Abs(a) * 0.5f;
    }

    static bool InPoly(Vector2[] p, Vector2 q)
    {
        bool inside = false;
        for (int i = 0, j = p.Length - 1; i < p.Length; j = i++)
            if ((p[i].y > q.y) != (p[j].y > q.y) && q.x < (p[j].x - p[i].x) * (q.y - p[i].y) / (p[j].y - p[i].y) + p[i].x)
                inside = !inside;
        return inside;
    }

    static Vector2[] Ellipse(Vector2 c, float rx, float ry, int n)
    {
        var p = new Vector2[n];
        for (int i = 0; i < n; i++)
        {
            float a = i * Mathf.PI * 2f / n;
            p[i] = c + new Vector2(Mathf.Cos(a) * rx, Mathf.Sin(a) * ry);
        }
        return p;
    }

    float Z(Vector2 p, float R) { return p.y / Mathf.Max(R, 1e-4f) * 0.01f; }   // pastdagilar oldinda

    void AddBuilding(City c, BType t, Vector2 p, float fr, int key)
    {
        if (t == null) return;
        float R = c.s.radius;
        SpriteRenderer sr;
        if (t.sprite != null)
        {
            sr = MakeSR(c.detail, t.sprite, Color.white, 6, snowMaterial);
            sr.transform.localScale = Vector3.one * (fr * 1.9f / Mathf.Max(t.sprite.bounds.size.x, 1e-4f));
        }
        else
        {
            sr = MakeSR(c.detail, square, t.color, 6);
            sr.transform.localScale = Vector3.one * fr * 1.4f;
        }
        sr.transform.localPosition = new Vector3(p.x, p.y, Z(p, R));
        var poly = Ellipse(p + new Vector2(0f, -fr * 0.35f), fr * 0.95f, fr * 0.55f, 18);
        c.spots.Add(new Spot
        {
            key = key,
            title = t.name,
            days = t.days,
            min = t.min,
            max = t.max,
            loot = t.loot,
            pos = p,
            poly = poly,
            area = PolyArea(poly),
            sr = sr,
            baseColor = sr.color
        });
        c.spots[c.spots.Count - 1].vehicle = VehicleFor(t.id, c.s.id + ":" + key);
    }

    void AddComplex(City c, CType t, Vector2 p, float fr, int slot)
    {
        if (t == null || t.sprite == null) return;
        float R = c.s.radius;
        var sr = MakeSR(c.detail, t.sprite, Color.white, 6, snowMaterial);
        float W = fr * 2.1f;
        float H = W * t.sprite.rect.height / Mathf.Max(1f, t.sprite.rect.width);
        sr.transform.localScale = Vector3.one * W;   // sprite kengligi 1 birlik
        sr.transform.localPosition = new Vector3(p.x, p.y, Z(p, R));
        for (int k = 0; k < t.parts.Count; k++)
        {
            var part = t.parts[k];
            var poly = new Vector2[part.poly.Count];
            for (int i = 0; i < poly.Length; i++)
                poly[i] = p + new Vector2((part.poly[i].x - 0.5f) * W, (0.5f - part.poly[i].y) * H);
            Vector2 cen = Vector2.zero;
            foreach (var q in poly) cen += q;
            cen /= poly.Length;
            c.spots.Add(new Spot
            {
                key = slot * 64 + k + 1,
                title = t.name + " — " + part.name,
                days = part.days,
                min = part.min,
                max = part.max,
                loot = part.loot,
                pos = cen,
                poly = poly,
                area = PolyArea(poly)
            });
            c.spots[c.spots.Count - 1].vehicle = VehicleFor(t.id + "." + part.id, c.s.id + ":" + slot + ":" + k);
        }
    }

    void BuildDetail(City c)
    {
        var s = c.s;
        float R = s.radius;
        c.detail = new GameObject("Detail").transform;
        c.detail.SetParent(c.root, false);
        c.spots.Clear();
        var L = ReadLayout(s.id);
        c.built = true;
        if (L == null) return;

        // yo'llar
        var roads = new List<Vector2[]>();
        foreach (var rd in L.roads)
        {
            var pts = new Vector2[rd.Length];
            for (int i = 0; i < rd.Length; i++) pts[i] = rd[i] * R;
            roads.Add(pts);
        }
        if (roads.Count > 0) LineMesh(c.detail, roads, L.unit * 0.36f * R, new Color(0.2f, 0.2f, 0.21f, 1f), 4, false, "Roads");

        // majmualar: shu o'lchamga mos turlar, aralashtirilgan, har turdan bittadan
        var elig = new List<CType>();
        foreach (var t in complexTypes) if (s.size >= t.minSize && s.size <= t.maxSize && t.sprite != null) elig.Add(t);
        var rnd = new System.Random(Hash(s.id));
        for (int i = elig.Count - 1; i > 0; i--) { int j = rnd.Next(i + 1); var tmp = elig[i]; elig[i] = elig[j]; elig[j] = tmp; }
        int li = 0;
        bool gasUsed = false;
        bool canGas = gasSmall != null && gasSmall.sprite != null && s.size >= gasSmall.minSize && s.size <= gasSmall.maxSize;

        for (int i = 0; i < L.slots.Count; i++)
        {
            var sl = L.slots[i];
            int flags = (int)sl.z;
            if ((flags & 0x80) != 0) continue;   // zaxira
            int cls = flags & 3;
            var p = new Vector2(sl.x, sl.y) * R;
            float fr = (cls == 2 ? 1.25f : cls == 1 ? 0.6f : 0.42f) * L.unit * R;
            uint h = (uint)Hash(s.id + ":" + i);
            int key = i * 64;
            if (cls == 2)
            {
                if (li < elig.Count) AddComplex(c, elig[li++], p, fr, i);
                else AddBuilding(c, PickType(mediumTypes, h, false), p, fr * 0.6f, key);
            }
            else if (cls == 1)
            {
                if (canGas && !gasUsed) { AddComplex(c, gasSmall, p, fr * 1.3f, i); gasUsed = true; }
                else if (s.size == 0) AddBuilding(c, PickType(smallTypes, h, true), p, fr * 0.8f, key);
                else AddBuilding(c, PickType(mediumTypes, h, false), p, fr, key);
            }
            else AddBuilding(c, PickType(smallTypes, h, s.size == 0), p, fr, key);
        }

        // mashinalar
        // mashinalar: har biri oldindan belgilangan fuqaro modeli, o'z rasmida
        var fallbackCar = IconDatabase.Load("Icons/car_spot");
        for (int i = 0; i < L.cars.Count; i++)
        {
            var cp = new Vector2(L.cars[i].x, L.cars[i].y) * R;
            float sz = L.unit * 0.55f * R;
            string model = null;
            if (cars.Count > 0)
            {
                float total = 0f;
                foreach (var kv in cars) total += kv.Value;
                float rr = (Hash(s.id + ":car" + i) % 10000) / 10000f * total;
                foreach (var kv in cars) { rr -= kv.Value; if (rr <= 0f) { model = kv.Key; break; } }
                if (model == null) model = cars[cars.Count - 1].Key;
            }
            var sprite = model != null ? IconDatabase.Item(model) : null;
            if (sprite == null) sprite = fallbackCar;
            SpriteRenderer sr;
            if (sprite != null)
            {
                sr = MakeSR(c.detail, sprite, Color.white, 7, snowMaterial);
                sr.transform.localScale = Vector3.one * (sz / Mathf.Max(sprite.bounds.size.x, 1e-4f));
                float ang = L.cars[i].z * Mathf.Deg2Rad;
                sr.flipX = Mathf.Cos(ang) > 0f;   // rasm chapga qaragan, yo'l o'ngga ketsa ko'zgudek
            }
            else
            {
                sr = MakeSR(c.detail, square, new Color(0.62f, 0.25f, 0.18f), 7);
                sr.transform.localScale = new Vector3(sz, sz * 0.55f, 1f);
            }
            sr.transform.localPosition = new Vector3(cp.x, cp.y, Z(cp, R));
            var poly = Ellipse(cp, sz * 0.6f, sz * 0.4f, 12);
            var md = model != null ? ItemDatabase.Get(model) : null;
            c.spots.Add(new Spot
            {
                key = 100000 + i,
                title = md != null ? md.name : "Mashina",
                car = true,
                vehicle = model,
                pos = cp,
                poly = poly,
                area = PolyArea(poly),
                sr = sr,
                baseColor = sr.color
            });
        }

        HashSet<int> done;
        if (searched.TryGetValue(s.id, out done))
            foreach (var sp in c.spots) if (done.Contains(sp.key)) Dim(sp);
    }

    // ---------- yashil belgi ----------

    void ClearHighlight()
    {
        if (highlight != null) Destroy(highlight);
        highlight = null;
        highlightLabel = null;
    }

    void ShowHighlight(City c, Spot sp, bool done)
    {
        ClearHighlight();
        highlight = new GameObject("Highlight");
        highlight.transform.SetParent(c.root, false);
        highlight.transform.localPosition = new Vector3(0f, 0f, -0.2f);
        float w = c.s.radius * highlightWidth;
        Color col = done ? new Color(0.7f, 0.7f, 0.7f, 1f) : highlightColor;
        LineMesh(highlight.transform, new List<Vector2[]> { sp.poly }, w, col, 8, true, "Outline");
        if (font != null)
        {
            float top = float.MinValue;
            foreach (var q in sp.poly) top = Mathf.Max(top, q.y);
            var go = new GameObject("Title");
            go.transform.SetParent(highlight.transform, false);
            go.transform.localPosition = new Vector3(sp.pos.x, top + c.s.radius * 0.03f, -0.1f);
            var tm = go.AddComponent<TextMesh>();
            tm.text = sp.title + (done ? " (qidirilgan)" : "");
            tm.font = font;
            tm.fontSize = 64;
            tm.characterSize = 0.1f;
            tm.anchor = TextAnchor.LowerCenter;
            tm.alignment = TextAlignment.Center;
            tm.color = col;
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = font.material;
            mr.sortingOrder = 10;
            highlightLabel = tm;
        }
    }

    // ---------- yangilanish ----------

    void Update()
    {
        if (travel == null || cam == null) return;
        refreshT -= Time.deltaTime;
        if (refreshT <= 0f)
        {
            refreshT = refreshSeconds;
            RefreshSpawned();
        }

        float half = cam.orthographicSize;
        float halfKm = half / unitsPerKm;
        foreach (var c in spawned.Values)
        {
            bool det = c.s.radius / half > detailFrac;
            if (det && !c.built) BuildDetail(c);
            if (c.detail != null && c.detail.gameObject.activeSelf != det) c.detail.gameObject.SetActive(det);
            if (c.label != null)
            {
                bool show = !det && halfKm < showMaxHalfKm[c.s.size] * 0.6f;
                if (c.label.gameObject.activeSelf != show) c.label.gameObject.SetActive(show);
                if (show) c.label.transform.localScale = Vector3.one * half * labelScale;
            }
        }
        if (highlight != null)
        {
            bool det = current != null && current.s.radius / half > detailFrac;
            if (highlight.activeSelf != det) highlight.SetActive(det);
            if (highlightLabel != null) highlightLabel.transform.localScale = Vector3.one * half * labelScale;
        }

        if (travel.IsMoving)
        {
            if (current != null || hasLocal)
            {
                current = null;
                spot = -1;
                hasLocal = false;
                ClearHighlight();
                travel.SetMarkerOverride(null);
            }
            return;
        }
        if (stats != null && stats.IsDead) return;

        if (pending != null && travel.PlayerCell == pending.cell)
        {
            var p = pending;
            pending = null;
            autoCell = travel.PlayerCell;
            Enter(p, true);
            return;
        }
        if (current == null && !hasLocal && autoCell != travel.PlayerCell)
        {
            autoCell = travel.PlayerCell;
            List<Settlement> l;
            Settlement best = null;
            if (byCell.TryGetValue(travel.PlayerCell, out l))
                foreach (var s in l) if (s.size >= 2 && (best == null || s.size > best.size)) best = s;
            if (best != null) Enter(best, false);
        }
    }

    void Enter(Settlement s, bool walk)
    {
        Vector3 from = hasLocal ? localPos : travel.CellWorldPos(travel.PlayerCell);
        if (walk)
        {
            float km = ((Vector2)(s.center - from)).magnitude / unitsPerKm;
            if (km > 0.5f) travel.AddDays(km / Mathf.Max(1f, travel.kmPerDay));
        }
        City c;
        if (!spawned.TryGetValue(s.id, out c))
        {
            Spawn(s);
            c = spawned[s.id];
            Version++;
        }
        if (!c.built) BuildDetail(c);
        current = c;
        spot = -1;
        ClearHighlight();
        localPos = s.center;
        hasLocal = true;
        travel.SetMarkerOverride(new Vector3(s.center.x, s.center.y, -1f));
        string kind = s.size == 0 ? "qishloq" : s.size == 1 ? "shaharcha" : "shahar";
        travel.SetMessage(s.name + " (" + kind + "). Yaqinlashtirib, bino yoki mashinani bosing");
    }

    bool OnTap(Vector3 w)
    {
        if (travel.locked || (stats != null && stats.IsDead)) return false;
        float half = cam.orthographicSize;

        // 1) joriy aholi punkti ichida: binolar, majmua qismlari, mashinalar (eng kichik shakl tanlanadi)
        if (current != null)
        {
            var d = (Vector2)(w - current.s.center);
            if (d.magnitude <= current.s.radius)
            {
                if (current.s.radius / half <= detailFrac) return true;
                int best = -1;
                float bestA = float.MaxValue;
                for (int i = 0; i < current.spots.Count; i++)
                {
                    var sp = current.spots[i];
                    if (sp.area < bestA && InPoly(sp.poly, d)) { bestA = sp.area; best = i; }
                }
                if (best < 0 || best == spot) return true;
                Vector2 from = spot >= 0 ? current.spots[spot].pos : Vector2.zero;
                float dist = (current.spots[best].pos - from).magnitude / current.s.radius;
                spot = best;
                var target = current.spots[best];
                localPos = current.s.center + (Vector3)target.pos;
                travel.SetMarkerOverride(new Vector3(localPos.x, localPos.y, -1f));
                travel.AddDays(walkBaseDays + walkDaysPerRadius * dist);
                bool done = Searched(current).Contains(target.key);
                ShowHighlight(current, target, done);
                travel.SetMessage(SpotTitle() + (done ? " (qidirilgan)" : ". Pastdagi «Qidirish» tugmasini bosing"));
                return true;
            }
        }

        // 2) boshqa aholi punktini bosish
        Settlement hit = null;
        float bd = float.MaxValue;
        foreach (var c in spawned.Values)
        {
            float dd = ((Vector2)(w - c.s.center)).magnitude;
            float rr = Mathf.Max(c.s.radius, half * 0.03f);
            if (dd < rr && dd < bd) { bd = dd; hit = c.s; }
        }
        if (hit == null) { pending = null; return false; }
        if (current != null && hit == current.s) return true;
        if (hit.cell == travel.PlayerCell)
        {
            pending = null;
            Enter(hit, true);
            return true;
        }
        pending = hit;
        return false;
    }

    // ---------- qidiruv oynasi uchun ----------

    HashSet<int> Searched(City c)
    {
        HashSet<int> set;
        if (!searched.TryGetValue(c.s.id, out set)) searched[c.s.id] = set = new HashSet<int>();
        return set;
    }

    public bool HasSpot { get { return current != null && spot >= 0 && spot < current.spots.Count; } }
    Spot Cur { get { return HasSpot ? current.spots[spot] : null; } }

    public string SpotTitle()
    {
        var s = Cur;
        return s == null ? "" : current.s.name + ": " + s.title;
    }

    public string SpotSig()
    {
        return current == null ? "-" : current.s.id + ":" + spot + ":" + (HasSpot && Searched(current).Contains(Cur.key));
    }

    public string SpotInfo()
    {
        var s = Cur;
        if (s == null) return "";
        if (Searched(current).Contains(s.key))
            return s.car ? "Bu mashina qidirilgan." : "Bu joy qidirilgan, bu yerda boshqa hech narsa yo'q.";
        if (s.car)
        {
            var vd = s.vehicle != null ? ItemDatabase.Get(s.vehicle) : null;
            return "Asfaltda tashlab ketilgan " + (vd != null ? vd.name.ToLower() : "mashina") +
                   ".\nQidirsangiz, uni yaqindan ko'rib chiqasiz: yoqilg'i, ichidagi narsalar va ehtiyot qismlar." +
                   "\n\nQidirish vaqti: " + Mathf.Max(1, Mathf.RoundToInt(carSearchDays * 24f)) + " soat";
        }
        var sb = new StringBuilder("Ichida:\n");
        foreach (var kv in Contents(s))
        {
            var d = ItemDatabase.Get(kv.Key);
            if (d != null) sb.Append(d.name + (kv.Value > 1 ? "  x" + kv.Value : "") + "\n");
        }
        sb.Append("\nQidirish vaqti: " + Mathf.Max(1, Mathf.RoundToInt(s.days * 24f)) + " soat");
        return sb.ToString();
    }

    // binoning ichidagisi: har safar bir xil chiqadi (shahar va bino bo'yicha)
    List<KeyValuePair<string, int>> Contents(Spot s)
    {
        if (s.contents != null) return s.contents;
        var res = new List<KeyValuePair<string, int>>();
        var rnd = new System.Random(Hash(current.s.id + ":" + s.key));
        foreach (var kv in s.loot)
        {
            if (res.Count >= maxStacks) break;
            if (rnd.NextDouble() * 100.0 >= kv.Value) continue;
            var d = ItemDatabase.Get(kv.Key);
            int n = d != null && d.type == "ammo" ? rnd.Next(5, 21) : rnd.Next(1, 4);
            res.Add(new KeyValuePair<string, int>(kv.Key, n));
        }
        int guard = 0;
        while (res.Count < Mathf.Min(s.min, maxStacks) && s.loot.Count > 0 && guard++ < 20)
        {
            string k = s.loot[rnd.Next(s.loot.Count)].Key;
            if (!res.Exists(x => x.Key == k)) res.Add(new KeyValuePair<string, int>(k, rnd.Next(1, 3)));
        }
        if (s.vehicle != null && res.Count < maxStacks) res.Add(new KeyValuePair<string, int>(s.vehicle, 1));
        s.contents = res;
        return res;
    }

    // qidiruv oynasi uchun: tanlangan binoning ichidagisi (mashina yoki qidirilgan bo'lsa: null)
    public List<KeyValuePair<string, int>> SpotContents()
    {
        var s = Cur;
        if (s == null || s.car || Searched(current).Contains(s.key)) return null;
        return Contents(s);
    }

    public bool SpotSearched { get { return HasSpot && Searched(current).Contains(Cur.key); } }

    string RollCar()
    {
        float r = Random.value * 100f;
        foreach (var kv in cars)
        {
            r -= kv.Value;
            if (r <= 0f) return kv.Key;
        }
        return null;
    }

    void Dim(Spot s)
    {
        if (s.sr != null) s.sr.color = new Color(s.baseColor.r * 0.5f, s.baseColor.g * 0.5f, s.baseColor.b * 0.5f, 1f);
    }

    public string SearchSpot()
    {
        var s = Cur;
        if (s == null || ground == null) return "";
        if (travel.locked || (stats != null && stats.IsDead)) return "Hozir mumkin emas";
        var done = Searched(current);
        if (done.Contains(s.key)) return "Bu yer allaqachon qidirilgan";
        done.Add(s.key);
        Dim(s);
        ShowHighlight(current, s, true);
        int cell = travel.PlayerCell;

                if (s.car)
        {
            travel.AddDays(carSearchDays);
            if (s.vehicle == null) return "Mashina juda ezilgan, foydali hech narsa yo'q";
            ground.AddToGround(cell, s.vehicle, 1);
            return ItemDatabase.Get(s.vehicle).name + " topildi! Uni chap jadvalda bosing";
        }

        var names = new List<string>();
        foreach (var kv in Contents(s))
        {
            ground.AddToGround(cell, kv.Key, kv.Value);
            names.Add(ItemDatabase.Get(kv.Key).name + (kv.Value > 1 ? " x" + kv.Value : ""));
        }
        travel.AddDays(s.days);
        if (stats != null) stats.NotifySearched(travel.CurrentBiome);
        return names.Count > 0 ? "Topildi: " + string.Join(", ", names) : "Bino bo'sh ekan";
    }

    // ---------- raqamlar albomi ----------

    public static string PlateId(string country) { return "plate_" + country; }

    public string CurrentPlateId()
    {
        if (current == null || string.IsNullOrEmpty(current.s.country)) return null;
        string id = PlateId(current.s.country);
        return ItemDatabase.Get(id) != null ? id : null;
    }

    public bool HasPlate(string itemId) { return album.Contains(itemId); }
    public int PlateCount { get { return album.Count; } }

    public List<string> Countries()
    {
        var res = new List<string>();
        foreach (var p in PlaceDatabase.All)
            if (!string.IsNullOrEmpty(p.country) && !res.Contains(p.country)) res.Add(p.country);
        return res;
    }

    public string PutInAlbum(string itemId)
    {
        var d = ItemDatabase.Get(itemId);
        if (d == null || inventory == null || !inventory.Has(itemId)) return "";
        if (album.Contains(itemId)) return "Bu davlat raqami albomda bor. Ortiqchasini maydalab temir olishingiz mumkin";
        inventory.Remove(itemId, 1);
        album.Add(itemId);
        ApplyBonus();
        return d.name + " albomga qo'yildi! Maksimal sog'liq +" + healthPerPlate;
    }

    void ApplyBonus()
    {
        if (progression != null) progression.bonusHealthPlates = healthPerPlate * album.Count;
    }

    // ---------- saqlash ----------

    public string SaveString()
    {
        var parts = new List<string>();
        foreach (var kv in searched)
        {
            if (kv.Value.Count == 0) continue;
            var ids = new List<string>();
            foreach (var i in kv.Value) ids.Add(i.ToString());
            parts.Add(kv.Key + ":" + string.Join(",", ids));
        }
        return string.Join(";", parts) + "|" + string.Join(",", album);
    }

    public void LoadSave(string data)
    {
        searched.Clear();
        album.Clear();
        foreach (var c in spawned.Values) if (c.root != null) Destroy(c.root.gameObject);
        spawned.Clear();
        current = null;
        spot = -1;
        hasLocal = false;
        pending = null;
        autoCell = -1;
        ClearHighlight();
        if (travel != null) travel.SetMarkerOverride(null);
        Version++;

        if (!string.IsNullOrEmpty(data))
        {
            string[] halves = data.Split('|');
            foreach (var part in halves[0].Split(';'))
            {
                int sep = part.IndexOf(':');
                if (sep <= 0) continue;
                var set = new HashSet<int>();
                foreach (var v in part.Substring(sep + 1).Split(','))
                {
                    int i;
                    if (int.TryParse(v, out i)) set.Add(i);
                }
                searched[part.Substring(0, sep)] = set;
            }
            if (halves.Length > 1)
                foreach (var id in halves[1].Split(','))
                    if (id.Length > 0) album.Add(id);
        }
        ApplyBonus();
    }
}