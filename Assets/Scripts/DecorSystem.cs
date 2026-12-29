using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

// Daraxt, buta, tosh, tog' kabi narsalarni biom va balandlik bo'yicha ekran atrofiga sepadi.
// Tezlik uchun: hamma narsa bitta umumiy rasmdan (Resources/Decor/decor_atlas) bitta mesh bo'lib chiziladi,
// hisoblangan kataklar eslab qolinadi va hisob bir necha kadrga bo'linadi: xarita surilganda qotmaydi.
public class DecorSystem : MonoBehaviour
{
    public TravelController travel;
    public Camera cam;
    public Transform mapQuad;        // BiomeGround
    public Material spriteMaterial;  // Marker (Sprites/Default)
    public Material snowMaterial;    // DecorSnowMat (qishda qor bilan qoplanadi)

    [Header("Ko'rinish")]
    public float baseSpacingKm = 6f;
    public float pointsPerHalfScreen = 22f;
    public float maxVisibleHalfKm = 260f;
    public int maxSprites = 2200;
    public float sizeMul = 1.4f;
    public int sortingOrder = 3;
    public float cityClear = 1.15f;   // shahar radiusidan necha marta keng joyda narsa bo'lmaydi
    public float coastMarginKm = 12f;   // qirg'oqdan shuncha km ichkarida narsa bo'lmaydi
    public float budgetMs = 3f;         // bir kadrda sepish hisobiga ko'pi bilan shuncha vaqt

    // muz, tog', o'rmon, botqoq, tundra, dasht, quruq yer, cho'l, sahro (1 dan katta = bir nuqtaga bir nechta)
    public float[] biomeDensity = { 0.05f, 1.6f, 0.85f, 0.45f, 0.25f, 0.3f, 0.12f, 0.15f, 0.02f };

    [Header("Tog'lar va adirlar")]
    public float hillDensity = 0.5f;
    public float hillMinM = 900f, hillMaxM = 1800f;
    public float peakGrow = 0.6f;   // eng baland joylarda cho'qqilar shuncha marta yiriklashadi
    [Header("Botqoq")]
    public float swampIslandKm = 18f;                        // orolchalar guruhining o'lchami
    [Range(0f, 1f)] public float swampIslandAmount = 0.3f;   // botqoqning qancha qismi orolcha
    [Range(0f, 1f)] public float radSwampDensity = 0.25f;   // radioaktiv botqoqdagi narsalar zichligi
    [Header("Sirli orol (mystery.csv)")]
    public float mysterySizeMul = 1f;

    class Entry
    {
        public Rect uv, quad;      // atlasdagi joyi; tayanch nuqtaga nisbatan o'rni (balandlik = 1)
        public float weight, size, minLon, maxLon, minElev, maxElev;
    }

    struct Item
    {
        public Entry e;
        public Vector2 pos;
        public float size;
        public bool flip;
    }

    const int HillTable = 9;
    readonly List<Entry>[] table = new List<Entry>[20];
    readonly Dictionary<string, Sprite> sprites = new Dictionary<string, Sprite>();
    static readonly Item[] Nothing = new Item[0];
    readonly Dictionary<long, Item[]> cells = new Dictionary<long, Item[]>();   // hisoblab bo'lingan kataklar
    readonly List<Item> cellItems = new List<Item>();
    readonly List<Item> drawn = new List<Item>();
    readonly List<Vector3> verts = new List<Vector3>();
    readonly List<Vector2> uvs = new List<Vector2>();
    readonly List<int> tris = new List<int>();
    readonly System.Diagnostics.Stopwatch watch = new System.Diagnostics.Stopwatch();
    Mesh mesh;
    MeshRenderer mr;
    Material mat;
    int ci0, ci1, cj0, cj1, curI, curJ;      // hozir sepilayotgan hudud va kelgan joyi
    bool working;
    float unitsPerKm;
    Vector2 lastCenter = new Vector2(99999f, 99999f);
    float lastSpacing = -1f, lastHalf = -1f;
    readonly List<Vector3> cityZones = new List<Vector3>();   // x, y = markaz, z = radius
    readonly List<Vector3> nearZones = new List<Vector3>();
    int lastCityVer = -1;

    void Start()
    {
        if (cam == null) cam = Camera.main;
        Texture2D idMap = travel != null ? travel.biomeIdMap : null;
        if (idMap == null || mapQuad == null)
        {
            Debug.LogWarning("DecorSystem: Biome Id Map yoki Map Quad yo'q");
            enabled = false;
            return;
        }
        MapLand.Ensure(idMap);
        unitsPerKm = mapQuad.lossyScale.y / (180f * 111f);
        for (int i = 0; i < table.Length; i++) table[i] = new List<Entry>();
        LoadTable();

        var atlas = Resources.Load<Texture2D>("Decor/decor_atlas");
        if (atlas == null) { Debug.LogWarning("DecorSystem: Resources/Decor/decor_atlas topilmadi"); enabled = false; return; }
        var src = snowMaterial != null ? snowMaterial : spriteMaterial;
        mat = new Material(src) { name = "DecorMat", mainTexture = atlas };
        var go = new GameObject("Decor");
        mesh = new Mesh { name = "Decor", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
        mesh.MarkDynamic();
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        mr.sortingOrder = sortingOrder;
        mr.enabled = false;
    }

    void OnDestroy()
    {
        if (mesh != null) Destroy(mesh);
        if (mat != null) Destroy(mat);
    }

    // decor_atlas_rects.txt: nom, atlasdagi o'rni (piksel), tayanch nuqtaga nisbatan o'rni
    Dictionary<string, Entry> LoadAtlas()
    {
        var res = new Dictionary<string, Entry>();
        var ta = Resources.Load<TextAsset>("Decor/decor_atlas_rects");
        if (ta == null) return res;
        const float w = 4096f, h = 1024f;
        foreach (var line in ta.text.Split('\n'))
        {
            var c = line.Trim().Split(',');
            if (c.Length < 9) continue;
            res[c[0]] = new Entry
            {
                uv = new Rect(F(c[1], 0f) / w, F(c[2], 0f) / h, F(c[3], 0f) / w, F(c[4], 0f) / h),
                quad = new Rect(F(c[5], 0f), F(c[6], 0f), F(c[7], 0f), F(c[8], 0f))
            };
        }
        return res;
    }

    void LoadTable()
    {
        var ta = Resources.Load<TextAsset>("Data/decor");
        if (ta == null) { Debug.LogWarning("decor.csv topilmadi"); return; }
        var atlasRects = LoadAtlas();
        var missing = new HashSet<string>();
        int count = 0;
        var lines = ta.text.Split('\n');
        for (int li = 1; li < lines.Length; li++)
        {
            string line = lines[li].Trim();
            if (line.Length == 0 || line.StartsWith("#")) continue;
            string[] c = line.Split(',');
            if (c.Length < 4) continue;
            int b;
            if (!int.TryParse(c[0].Trim(), out b) || b < 0 || b >= table.Length) continue;
            Entry a;
            if (!atlasRects.TryGetValue(c[1].Trim(), out a)) { missing.Add(c[1].Trim()); continue; }
            var e = new Entry { uv = a.uv, quad = a.quad };
            e.weight = F(c[2], 1f);
            e.size = F(c[3], 1f);
            e.minLon = c.Length > 4 ? F(c[4], -180f) : -180f;
            e.maxLon = c.Length > 5 ? F(c[5], 180f) : 180f;
            e.minElev = c.Length > 6 ? F(c[6], 0f) : 0f;
            e.maxElev = c.Length > 7 ? F(c[7], 9000f) : 9000f;
            table[b].Add(e);
            count++;
        }
        Debug.Log("Manzara narsalari: " + count + (missing.Count > 0 ? ", atlasda yo'q: " + string.Join(", ", missing) : ""));
    }

    static float F(string s, float def)
    {
        float v;
        return float.TryParse(s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : def;
    }

    // Rasm chetidagi shaffof joyni kesadi, pastki qismini tayanch nuqta qiladi, balandligi 1 birlik
    Sprite LoadDecor(string name)
    {
        Sprite s;
        if (sprites.TryGetValue(name, out s)) return s;
        var tex = Resources.Load<Texture2D>("Decor/" + name);
        if (tex == null) { sprites[name] = null; return null; }
        var rect = new Rect(0, 0, tex.width, tex.height);
        if (tex.isReadable)
        {
            Color32[] px = tex.GetPixels32();
            int w = tex.width, h = tex.height, minX = w, minY = h, maxX = -1, maxY = -1;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    if (px[y * w + x].a < 25) continue;
                    if (x < minX) minX = x;
                    if (x > maxX) maxX = x;
                    if (y < minY) minY = y;
                    if (y > maxY) maxY = y;
                }
            if (maxX >= 0) rect = new Rect(minX, minY, maxX - minX + 1, maxY - minY + 1);
        }
        s = Sprite.Create(tex, rect, new Vector2(0.5f, 0.12f), rect.height);
        sprites[name] = s;
        return s;
    }
    // ---------- sirli orol: bir marta, aniq joylarga ----------

    readonly List<Vector3> mysteryPlaced = new List<Vector3>();   // x, y, radius

    Vector2 LatLonWorld(float lat, float lon)
    {
        Vector3 s = mapQuad.lossyScale;
        return new Vector2(mapQuad.position.x + ((lon + 180f) / 360f - 0.5f) * s.x,
                           mapQuad.position.y + ((lat + 90f) / 180f - 0.5f) * s.y);
    }

    bool MysteryFits(Vector2 p, float r)
    {
        if (!LandWorld(p)) return false;
        foreach (var o in mysteryPlaced)
            if (((Vector2)o - p).magnitude < (r + o.z) * 0.85f) return false;
        for (int k = 0; k < 6; k++)
        {
            float a = k * Mathf.PI / 3f;
            if (!LandWorld(p + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r * 0.4f)) return false;
        }
        return true;
    }

    bool MysteryLand(float lat, float lon, float r, out Vector2 p)
    {
        float minLat = (travel != null ? travel.mysteryLat : 84f) + 0.2f;
        p = LatLonWorld(lat, lon);
        if (lat >= minLat && MysteryFits(p, r)) return true;
        float best = float.MaxValue;
        bool found = false;
        for (float la = minLat; la < 89.98f; la += 0.05f)
            for (float lo = -179.9f; lo < 180f; lo += 0.25f)
            {
                float dLat = la - lat, dLon = lo - lon;
                float d = dLat * dLat + dLon * dLon;
                if (d >= best) continue;
                var q = LatLonWorld(la, lo);
                if (!MysteryFits(q, r)) continue;
                best = d;
                p = q;
                found = true;
            }
        return found;
    }

    void PlaceMystery()
    {
        var ta = Resources.Load<TextAsset>("Data/mystery");
        if (ta == null) return;
        var holder = new GameObject("MysteryDecor").transform;
        int placed = 0;
        var lines = ta.text.Split('\n');
        for (int li = 1; li < lines.Length; li++)
        {
            var c = lines[li].Trim().Split(',');
            if (c.Length < 4) continue;
            float lat = F(c[1], 999f), lon = F(c[2], 999f), km = F(c[3], 30f);
            if (lat > 90f) continue;
            var sp = LoadDecor(c[0].Trim());
            if (sp == null) { Debug.LogWarning("Sirli orol: rasm topilmadi: " + c[0]); continue; }
            float width = km * unitsPerKm * mysterySizeMul;
            float scale = width / Mathf.Max(sp.bounds.size.x, 1e-4f);
            Vector2 p;
            if (!MysteryLand(lat, lon, width * 0.5f, out p)) { Debug.LogWarning("Sirli orol: joy topilmadi: " + c[0]); continue; }
            mysteryPlaced.Add(new Vector3(p.x, p.y, width * 0.5f));

            var go = new GameObject(c[0].Trim());
            go.transform.SetParent(holder, false);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sp;
            sr.sortingOrder = sortingOrder;
            if (spriteMaterial != null) sr.sharedMaterial = spriteMaterial;
            go.transform.position = new Vector3(p.x, p.y, -0.5f + p.y * 0.0001f);   // oddiy bezaklar kabi
            go.transform.localScale = Vector3.one * scale;
            placed++;
        }
        Debug.Log("Sirli orol: " + placed + " ta narsa qo'yildi (DecorSystem)");
    }

    static uint Hash(int x, int y, int z)
    {
        unchecked
        {
            uint h = (uint)x * 73856093u ^ (uint)y * 19349663u ^ (uint)z * 83492791u;
            h ^= h >> 13;
            h *= 0x5bd1e995u;
            h ^= h >> 15;
            return h;
        }
    }

    static float Rand(uint h, int k)
    {
        unchecked
        {
            uint v = h + (uint)k * 0x9E3779B9u;
            v ^= v >> 16;
            v *= 0x7feb352du;
            v ^= v >> 15;
            v *= 0x846ca68bu;
            v ^= v >> 16;
            return (v & 0xFFFFFF) / 16777216f;
        }
    }

    bool BiomeAtWorld(Vector2 p, out int id, out float lon, out float elev)
    {
        id = 0;
        lon = 0f;
        elev = 0f;
        Vector3 s = mapQuad.lossyScale;
        float u = (p.x - (mapQuad.position.x - s.x * 0.5f)) / s.x;
        float v = (p.y - (mapQuad.position.y - s.y * 0.5f)) / s.y;
        if (u < 0f || u >= 1f || v < 0f || v >= 1f) return false;
        lon = u * 360f - 180f;
        return MapLand.Biome(u, v, out id, out elev, out radHere);
    }
    // atrofda (r radiusda) suv bormi
    bool LandWorld(Vector2 p)
    {
        Vector3 s = mapQuad.lossyScale;
        float u = (p.x - (mapQuad.position.x - s.x * 0.5f)) / s.x;
        float v = (p.y - (mapQuad.position.y - s.y * 0.5f)) / s.y;
        if (u < 0f || u >= 1f || v < 0f || v >= 1f) return false;
        return MapLand.IsLand(u, v);
    }

    // shu nuqta yoki uning atrofi (r radiusda) ekranda suv bo'lib ko'rinadimi
    bool NearWater(Vector2 q, float r)
    {
        if (!LandWorld(q)) return true;
        for (int k = 0; k < 8; k++)
        {
            float a = k * Mathf.PI * 0.25f;
            if (!LandWorld(q + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r)) return true;
        }
        return false;
    }
    bool radHere;   // oxirgi BiomeAtWorld so'ragan joy radioaktivmi

    // narsa turgan joy (atrofi bilan) o'z biomida va quruqlikdami
    bool FitsBiome(Vector2 q, int id, float size, bool moved)
    {
        Vector3 s = mapQuad.lossyScale;
        float u = (q.x - mapQuad.position.x) / s.x + 0.5f, v = (q.y - mapQuad.position.y) / s.y + 0.5f;
        float water = coastMarginKm * unitsPerKm + size * 0.5f;
        int kind = MapLand.Kind(id), id2;
        float elev;
        bool rad2;
        if (moved && (!MapLand.Biome(u, v, out id2, out elev, out rad2) || MapLand.Kind(id2) != kind || rad2 != radHere)) return false;
        if (MapLand.Uniform(u, v, water / s.x, water / s.y)) return true;
        if (NearWater(q, water)) return false;
        float r = size * 0.35f + 2f * unitsPerKm;      // tanasi va ildizi botqoq chetiga ham tegmasin
        for (int k = 0; k < 8; k++)
        {
            float a = k * Mathf.PI * 0.25f;
            if (MapLand.Biome(u + Mathf.Cos(a) * r / s.x, v + Mathf.Sin(a) * r / s.y, out id2, out elev, out rad2)
                && (MapLand.Kind(id2) == 1) != (kind == 1)) return false;
        }
        return true;
    }

    Entry Pick(int t, float lon, float elev, float r)
    {
        var list = table[t];
        float total = 0f;
        foreach (var e in list)
            if (lon >= e.minLon && lon <= e.maxLon && elev >= e.minElev && elev <= e.maxElev) total += e.weight;
        if (total <= 0f) return null;
        float x = r * total;
        foreach (var e in list)
        {
            if (lon < e.minLon || lon > e.maxLon || elev < e.minElev || elev > e.maxElev) continue;
            x -= e.weight;
            if (x <= 0f) return e;
        }
        return null;
    }

    void LateUpdate()
    {
        float half = cam.orthographicSize;
        float halfKm = half / unitsPerKm;
        if (halfKm > maxVisibleHalfKm)
        {
            if (mr.enabled) mr.enabled = false;
            working = false;
            lastSpacing = -1f;
            return;
        }

        float spacingKm = baseSpacingKm;
        int level = 0;
        while (halfKm / spacingKm > pointsPerHalfScreen) { spacingKm *= 2f; level++; }
        float sp = spacingKm * unitsPerKm;
        Vector2 c = cam.transform.position;
        int cityVer = CitySystem.Instance != null ? CitySystem.Instance.Version : 0;
        bool scale = !Mathf.Approximately(sp, lastSpacing);
        if (scale || cityVer != lastCityVer || (c - lastCenter).magnitude > sp * 1.2f || Mathf.Abs(half - lastHalf) > half * 0.1f)
        {
            if (scale || cells.Count > 20000) cells.Clear();
            lastCityVer = cityVer;
            lastSpacing = sp;
            lastCenter = c;
            lastHalf = half;
            float hw = half * cam.aspect * 1.12f + sp * 2.5f, hh = half * 1.12f + sp * 2.5f;
            ci0 = Mathf.FloorToInt((c.x - hw) / sp);
            ci1 = Mathf.CeilToInt((c.x + hw) / sp);
            cj0 = Mathf.FloorToInt((c.y - hh) / sp);
            cj1 = Mathf.CeilToInt((c.y + hh) / sp);
            curI = ci0;
            curJ = cj0;
            working = true;
            if (CitySystem.Instance != null) CitySystem.Instance.CollectZones(c, hw, hh, cityClear, nearZones);
            else nearZones.Clear();
        }
        if (!working) return;

        // yangi kataklar: vaqt tugasa, qolgani keyingi kadrda. Tayyor bo'lguncha oldingi manzara turadi
        watch.Restart();
        float limit = mr.enabled ? budgetMs : budgetMs * 5f;
        for (; curJ <= cj1; curJ++, curI = ci0)
            for (; curI <= ci1; curI++)
            {
                long key = ((long)curJ << 32) ^ (uint)curI;
                if (cells.ContainsKey(key)) continue;
                cells[key] = MakeCell(curI, curJ, level, sp);
                if (watch.Elapsed.TotalMilliseconds > limit) { curI++; return; }
            }
        working = false;
        BuildMesh();
    }

    // bitta katakdagi narsalar. Shaharlar bu yerda hisobga olinmaydi: ular ekranga kirib-chiqib turadi
    Item[] MakeCell(int i, int j, int level, float sp)
    {
        uint h = Hash(i, j, level);
        var p = new Vector2((i + 0.5f + (Rand(h, 1) - 0.5f) * 0.9f) * sp,
                            (j + 0.5f + (Rand(h, 2) - 0.5f) * 0.9f) * sp);
        int id;
        float lon, elev;
        if (!BiomeAtWorld(p, out id, out lon, out elev)) return Nothing;
        Vector3 qs = mapQuad.lossyScale;
        float lat = ((p.y - (mapQuad.position.y - qs.y * 0.5f)) / qs.y) * 180f - 90f;
        if (travel != null && lat >= travel.mysteryLat) return Nothing;   // sirli hududga oddiy narsalar sepilmaydi

        // to'plar va ochiq joylar (km bo'yicha shovqin, zoom'ga bog'liq emas)
        float kx = p.x / unitsPerKm, ky = p.y / unitsPerKm;
        float noise = Mathf.Lerp(0.35f, 1.35f, Mathf.PerlinNoise(kx / 60f + 3.3f, ky / 60f + 7.7f));
        int t = id;
        float d = biomeDensity[id] * noise;

        // adirlar: baland, lekin tog' bo'lmagan joylar
        if (id != 0 && id != 1 && elev >= hillMinM && elev < hillMaxM && table[HillTable].Count > 0)
        {
            t = HillTable;
            d = hillDensity * noise;
        }
        if (id == 1) d = biomeDensity[1] * Mathf.Lerp(0.8f, 1.2f, noise);   // tog'lar doim zich
        // botqoq: narsalar faqat orolchalarda to'planadi, orasi bo'sh suv
        if (id == 3)
        {
            float isl = Mathf.PerlinNoise(kx / swampIslandKm + 11.1f, ky / swampIslandKm + 4.4f);
            d = isl > 1f - swampIslandAmount ? biomeDensity[3] * 3f : biomeDensity[3] * 0.06f;
        }
        // radioaktiv hudud: o'z narsalari (10 + biom)
        if (radHere)
        {
            int rt = 10 + t;
            if (rt < table.Length && table[rt].Count > 0) t = rt;
            if (t == 13) d *= radSwampDensity;   // radioaktiv botqoq: deyarli bo'sh qizil suv
        }

        int n = Mathf.FloorToInt(d) + (Rand(h, 3) < d - Mathf.Floor(d) ? 1 : 0);
        if (n <= 0) return Nothing;
        cellItems.Clear();
        for (int k = 0; k < n; k++)
        {
            Vector2 q = p;
            if (k > 0) q += new Vector2(Rand(h, 10 + k) - 0.5f, Rand(h, 15 + k) - 0.5f) * sp * 0.9f;
            Entry e = Pick(t, lon, elev, Rand(h, 20 + k));
            if (e == null) continue;
            float size = sp * e.size * sizeMul * Mathf.Lerp(0.8f, 1.2f, Rand(h, 30 + k));
            if (t == 1 || t == 11) size *= 1f + peakGrow * Mathf.Clamp01((elev - 1800f) / 3000f);
            if (RoadSystem.Instance != null && RoadSystem.Instance.NearRoad(q, size * 0.4f)) continue;
            if (!FitsBiome(q, id, size, k > 0)) continue;
            cellItems.Add(new Item { e = e, pos = q, size = size, flip = Rand(h, 6 + k) > 0.5f });
        }
        return cellItems.Count > 0 ? cellItems.ToArray() : Nothing;
    }

    // shahar va qishloqlar: narsaning o'zi ham (o'lchami bilan) ichiga kirmasin
    bool InCity(Vector2 q, float size)
    {
        float reach = size * 0.6f;
        foreach (var z in nearZones)
        {
            float lim = z.z + reach;
            if ((q.x - z.x) * (q.x - z.x) + (q.y - z.y) * (q.y - z.y) < lim * lim) return true;
        }
        return false;
    }

    static readonly System.Comparison<Item> TopFirst = (a, b) => b.pos.y.CompareTo(a.pos.y);

    void BuildMesh()
    {
        drawn.Clear();
        for (int j = cj0; j <= cj1; j++)
            for (int i = ci0; i <= ci1; i++)
            {
                Item[] list;
                if (!cells.TryGetValue(((long)j << 32) ^ (uint)i, out list)) continue;
                foreach (var it in list)
                    if (drawn.Count < maxSprites && !InCity(it.pos, it.size)) drawn.Add(it);
            }
        drawn.Sort(TopFirst);      // pastdagilar oldinda chiziladi

        verts.Clear();
        uvs.Clear();
        tris.Clear();
        const float z = -0.5f;
        foreach (var it in drawn)
        {
            var r = it.e.quad;
            float x0 = r.xMin * it.size, x1 = r.xMax * it.size;
            if (it.flip) { x0 = -x0; x1 = -x1; }
            x0 += it.pos.x;
            x1 += it.pos.x;
            float y0 = it.pos.y + r.yMin * it.size, y1 = it.pos.y + r.yMax * it.size;
            int v = verts.Count;
            verts.Add(new Vector3(x0, y0, z));
            verts.Add(new Vector3(x0, y1, z));
            verts.Add(new Vector3(x1, y1, z));
            verts.Add(new Vector3(x1, y0, z));
            var u = it.e.uv;
            uvs.Add(new Vector2(u.xMin, u.yMin));
            uvs.Add(new Vector2(u.xMin, u.yMax));
            uvs.Add(new Vector2(u.xMax, u.yMax));
            uvs.Add(new Vector2(u.xMax, u.yMin));
            tris.Add(v); tris.Add(v + 1); tris.Add(v + 2);
            tris.Add(v); tris.Add(v + 2); tris.Add(v + 3);
        }
        mesh.Clear();
        mesh.SetVertices(verts);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(tris, 0, false);
        mesh.bounds = new Bounds(new Vector3(lastCenter.x, lastCenter.y, z), new Vector3(1000f, 1000f, 10f));
        if (!mr.enabled) mr.enabled = true;
    }
}
