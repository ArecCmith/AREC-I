using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

// bino, majmua qismi yoki mashina: bosiladigan va qidiriladigan joy
public class CitySpot
{
    public int key;
    public string title;
    public bool car;
    public string vehicle;           // garajdagi yoki ko'chadagi mashina (item id)
    public float days;
    public int min, max;
    public List<KeyValuePair<string, float>> loot;
    public Vector2 pos;              // shahar markaziga nisbatan (dunyo birligida)
    public Vector2[] poly;           // bosiladigan shakl (markazga nisbatan)
    public float area;
    public SpriteRenderer sr;
    public Color baseColor = Color.white;
}

// ===== Shaharlar tizimi: shahar ichi =====
// Faqat o'yinchi turgan bitta shaharni city_world.bytes dagi tayyor rejadan chizadi.
// Chiqib ketganda hammasi o'chiriladi. O'z materiallari bor.
public class CityInterior
{
    class BType
    {
        public string id, name;
        public float days = 0.2f;
        public int min = 1, max = 2;
        public Color color = Color.gray;
        public Sprite sprite;
        public int parts = 1;   // 2 = chap va o'ng korpus, alohida qidiriladi
        public Sprite spriteL, spriteR;   // ikki korpusli binoning chap va o'ng yarmi
        public readonly List<KeyValuePair<string, float>> loot = new List<KeyValuePair<string, float>>();
    }

    class CPart
    {
        public string id, name;
        public float days = 0.2f;
        public int min = 1, max = 2;
        public readonly List<KeyValuePair<string, float>> loot = new List<KeyValuePair<string, float>>();
        public readonly List<Vector2> poly = new List<Vector2>();
    }

    class CType
    {
        public string id, name;
        public Sprite sprite;
        public readonly List<CPart> parts = new List<CPart>();
    }

    static Dictionary<string, BType> btypes;
    static Dictionary<string, CType> ctypes;

    public CityInfo City { get; private set; }
    public Transform Root { get; private set; }
    public float R { get; private set; }
    public readonly List<CitySpot> spots = new List<CitySpot>();

    public Color roadColor = new Color(0.2f, 0.2f, 0.21f, 1f);
    public Color groundTint = Color.white;
    public Color groundNoTex = new Color(0.55f, 0.47f, 0.36f, 1f);
    public float groundTileKm = 6f;
    public float carSize = 0.045f;   // radiusga nisbatan
    public float buildingScale = 1.1f;   // oddiy binolar: uchastkaga nisbatan
    public float complexScale = 1.0f;    // majmualar: kvartalga nisbatan (1 = kvartalni to'liq egallaydi)
    public float complexAngleOffset = 0f;   // majmua rasmiga qo'shimcha burilish (gradus)
    public float decorPerKm2 = 0.25f;       // bezak zichligi (1 km² ga)
    public float decorKm = 1.4f;            // bezakning eng katta tomoni (km)
    public int decorMax = 250;              // bitta shaharda eng ko'pi

    // shahar bezaklari va nisbiy kattaligi
    static readonly string[] DecorPaths =
    {
        "Icons/cdecor_rubble", "Icons/cdecor_trash", "Icons/cdecor_barricade", "Icons/cdecor_bushes",
        "Icons/cdecor_crater", "Icons/cdecor_lamp", "Decor/decor_deadtree", "Decor/decor_stump", "Decor/decor_drybush"
    };
    static readonly float[] DecorSize = { 1.1f, 0.9f, 1.0f, 1.0f, 1.2f, 1.0f, 1.3f, 0.6f, 0.8f };
    static Sprite[] decorSprites;
    readonly List<Vector3> blockers = new List<Vector3>();   // bino, majmua, mashina: x, y, radius

    readonly Dictionary<string, string[]> garageMap = new Dictionary<string, string[]>();
    readonly Material mat, groundMat, baseMat;
    readonly Dictionary<Texture, Material> texMats = new Dictionary<Texture, Material>();
    readonly float baseFill = 1f;   // asos rasmda tuproq doirasi rasm eniga nisbatan qancha
    readonly Sprite square, carFallback;
    Mesh disc;

    public CityInterior(Texture2D cityGround, string garageVehicles)
    {
        mat = new Material(Shader.Find("Sprites/Default")) { name = "CityInteriorMat" };
        if (cityGround != null)
        {
            groundMat = new Material(mat) { name = "CityGroundMat" };
            groundMat.mainTexture = cityGround;
            cityGround.wrapMode = TextureWrapMode.Repeat;
        }
        var baseTex = Resources.Load<Texture2D>(IconIndex.Fix("Icons/city_base"));   // butun shahar uchun bitta yaxlit rasm
        if (baseTex != null)
        {
            baseMat = new Material(mat) { name = "CityBaseMat" };
            baseMat.mainTexture = baseTex;
            baseTex.wrapMode = TextureWrapMode.Clamp;
            baseFill = OpaqueFill(baseTex);
        }
        square = MakeSquare();
        carFallback = IconDatabase.Load("Icons/car_spot");
        if (!string.IsNullOrEmpty(garageVehicles))
            foreach (var part in garageVehicles.Split(';'))
            {
                int eq = part.IndexOf('=');
                if (eq > 0) garageMap[part.Substring(0, eq).Trim()] = part.Substring(eq + 1).Split('|');
            }
        LoadTypes();
    }

    public void Dispose()
    {
        Clear();
        if (mat != null) Object.Destroy(mat);
        if (groundMat != null) Object.Destroy(groundMat);
        if (baseMat != null) Object.Destroy(baseMat);
        foreach (var m in texMats.Values) if (m != null) Object.Destroy(m);
        texMats.Clear();
    }

    // ---------- turlar ----------

    static bool ReadCsv(string res, out List<string[]> rows, out Dictionary<string, int> map)
    {
        rows = new List<string[]>();
        map = new Dictionary<string, int>(System.StringComparer.OrdinalIgnoreCase);
        var ta = Resources.Load<TextAsset>(res);
        if (ta == null) { Debug.LogWarning(res + " topilmadi"); return false; }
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

    static void ParseList(string s, List<KeyValuePair<string, float>> outList)
    {
        outList.Clear();
        if (string.IsNullOrEmpty(s)) return;
        foreach (var part in s.Split(';'))
        {
            string[] kv = part.Split(':');
            float v;
            if (kv.Length >= 2 && float.TryParse(kv[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v) &&
                ItemDatabase.Get(kv[0].Trim()) != null)
                outList.Add(new KeyValuePair<string, float>(kv[0].Trim(), v));
        }
    }

    static void LoadTypes()
    {
        if (btypes != null) return;
        btypes = new Dictionary<string, BType>();
        ctypes = new Dictionary<string, CType>();
        List<string[]> rows;
        Dictionary<string, int> m;

        if (ReadCsv("Data/buildings", out rows, out m))
            foreach (var c in rows)
            {
                var t = new BType { id = S(c, m, "id"), name = S(c, m, "name") };
                if (t.id.Length == 0) continue;
                t.days = F(S(c, m, "days"), 0.2f);
                t.min = (int)F(S(c, m, "min"), 1f);
                t.max = (int)F(S(c, m, "max"), 2f);
                Color col;
                if (ColorUtility.TryParseHtmlString(S(c, m, "color"), out col)) t.color = col;
                ParseList(S(c, m, "loot"), t.loot);
                t.parts = Mathf.Clamp((int)F(S(c, m, "parts"), 1f), 1, 2);
                t.sprite = IconDatabase.Load("Icons/bld_" + t.id);
                if (t.parts >= 2 && t.sprite != null)
                {
                    var r = t.sprite.rect;
                    float hw = r.width * 0.5f, ppu = t.sprite.pixelsPerUnit;
                    // ikkala yarmi ham o'rtadagi chiziqdan boshlanadi: birga qo'yilganda yaxlit rasm
                    t.spriteL = Sprite.Create(t.sprite.texture, new Rect(r.x, r.y, hw, r.height), new Vector2(1f, 0.5f), ppu);
                    t.spriteR = Sprite.Create(t.sprite.texture, new Rect(r.x + hw, r.y, hw, r.height), new Vector2(0f, 0.5f), ppu);
                }
                btypes[t.id] = t;
            }

        if (ReadCsv("Data/complexes", out rows, out m))
            foreach (var c in rows)
            {
                var t = new CType { id = S(c, m, "id"), name = S(c, m, "name") };
                if (t.id.Length == 0) continue;
                var tex = Resources.Load<Texture2D>(IconIndex.Fix("Icons/cmp_" + t.id));   // qismlar shakli to'liq rasmga nisbatan
                if (tex != null) t.sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), tex.width);
                ctypes[t.id] = t;
            }

        if (ReadCsv("Data/complex_parts", out rows, out m))
            foreach (var c in rows)
            {
                CType t;
                if (!ctypes.TryGetValue(S(c, m, "complex"), out t)) continue;
                var p = new CPart { id = S(c, m, "id"), name = S(c, m, "name") };
                p.days = F(S(c, m, "days"), 0.2f);
                p.min = (int)F(S(c, m, "min"), 1f);
                p.max = (int)F(S(c, m, "max"), 2f);
                ParseList(S(c, m, "loot"), p.loot);
                foreach (var pt in S(c, m, "poly").Split(';'))
                {
                    var xy = pt.Split(':');
                    if (xy.Length == 2) p.poly.Add(new Vector2(F(xy[0], 0f), F(xy[1], 0f)));
                }
                if (p.poly.Count >= 3) t.parts.Add(p);
            }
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

    string Vehicle(string key, string seed)
    {
        string[] opts;
        if (!garageMap.TryGetValue(key, out opts) || opts.Length == 0) return null;
        string id = opts[Hash(seed) % opts.Length].Trim();
        return ItemDatabase.Get(id) != null ? id : null;
    }
    // ---------- qurish va o'chirish ----------

    public void Build(CityInfo c, Vector3 center, float radius)
    {
        Clear();
        City = c;
        R = radius;
        Root = new GameObject("Interior_" + c.id).transform;
        Root.position = new Vector3(center.x, center.y, -0.45f);
        var L = CityData.ReadLayout(c);
        if (L == null) return;

        // tuproq
        bool whole = baseMat != null;
        disc = MakeDisc(c.radiusKm, whole || groundMat != null ? groundTint : groundNoTex, whole);
        var g = new GameObject("Ground");
        g.transform.SetParent(Root, false);
        g.transform.localScale = new Vector3(R, R, 1f);
        g.AddComponent<MeshFilter>().sharedMesh = disc;
        var gr = g.AddComponent<MeshRenderer>();
        gr.sharedMaterial = whole ? baseMat : groundMat != null ? groundMat : mat;
        gr.sortingOrder = 3;

        // asfalt ko'chalar
        var mains = new List<Vector2[]>();
        var streets = new List<Vector2[]>();
        foreach (var r in L.roads) (r.main ? mains : streets).Add(new[] { r.a * R, r.b * R });
        float kmToWorld = R / Mathf.Max(0.1f, c.radiusKm);
        if (streets.Count > 0) LineMesh(Root, streets, CityData.StreetKm * kmToWorld, roadColor, 4, false, "Streets", mat);
        if (mains.Count > 0) LineMesh(Root, mains, CityData.MainRoadKm * kmToWorld, roadColor, 4, false, "MainRoads", mat);

        foreach (var p in L.plots)
        {
            if (p.type.StartsWith("b:")) AddBuilding(c, p);
            else if (p.type.StartsWith("c:")) AddComplex(c, p);
        }
        foreach (var car in L.cars) AddCar(car);
        AddDecor(c, mains, streets, kmToWorld);
    }

    public void Clear()
    {
        if (Root != null) Object.Destroy(Root.gameObject);
        Root = null;
        spots.Clear();
        blockers.Clear();
        if (disc != null) Object.Destroy(disc);
        disc = null;
        City = null;
    }

    float Z(Vector2 p) { return p.y / Mathf.Max(R, 1e-4f) * 0.01f; }   // pastdagilar oldinda

    // uchastkaning kichik tomoni (rasm shu kattalikka moslanadi)
    static float Fit(CityPlot p, Vector2 half)
    {
        return 2f * Mathf.Min(half.x, half.y);
    }

    // burchakni -45..45 oralig'iga keltiradi (kvadrat kvartal uchun 90° da bir xil)
    static float Snap90(float a) { return Mathf.Repeat(a + 45f, 90f) - 45f; }

    static Vector2 Rot(Vector2 v, float deg)
    {
        float a = deg * Mathf.Deg2Rad, c = Mathf.Cos(a), s = Mathf.Sin(a);
        return new Vector2(v.x * c - v.y * s, v.x * s + v.y * c);
    }
    SpriteRenderer SR(Sprite sp, Color col, int order)
    {
        var go = new GameObject("S");
        go.transform.SetParent(Root, false);
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = sp;
        sr.color = col;
        sr.sortingOrder = order;
        sr.sharedMaterial = MatFor(sp);
        return sr;
    }

    // har bir rasm uchun alohida material: Unity har xil rasmlarni bitta rasm qilib chizib yubormasligi uchun
    Material MatFor(Sprite sp)
    {
        if (sp == null || sp.texture == null) return mat;
        Material m;
        if (!texMats.TryGetValue(sp.texture, out m))
        {
            m = new Material(mat) { name = "City_" + sp.texture.name };
            m.mainTexture = sp.texture;
            texMats[sp.texture] = m;
        }
        return m;
    }

    // rasm o'rtasidagi qatordan shaffof bo'lmagan doira chetini topadi (1 = rasm chetigacha)
    static float OpaqueFill(Texture2D t)
    {
        if (t == null || !t.isReadable) return 1f;
        int w = t.width, y = t.height / 2;
        for (int x = 0; x < w / 2; x++)
            if (t.GetPixel(x, y).a > 0.08f)
                return Mathf.Clamp((w * 0.5f - x) / (w * 0.5f), 0.5f, 1f);
        return 1f;
    }
    void AddBuilding(CityInfo c, CityPlot p)
    {
        BType t;
        if (!btypes.TryGetValue(p.type.Substring(2), out t)) return;
        Vector2 pos = p.pos * R, half = p.half * R;
        float box = Fit(p, half);
        var sp = t.sprite != null ? t.sprite : square;
        var sr = SR(sp, t.sprite != null ? Color.white : t.color, 6);
        var b = sp.bounds.size;
        sr.transform.localScale = Vector3.one * (box * buildingScale / Mathf.Max(b.x, b.y, 1e-4f));
        sr.transform.localPosition = new Vector3(pos.x, pos.y, Z(pos));
        blockers.Add(new Vector3(pos.x, pos.y, box * buildingScale * 0.6f));

        // eniga uzun bino
        if (t.parts >= 2)
        {
            // rasm ikki yarmga: har bir korpus qidirilganda faqat o'z yarmi hiralashadi
            SpriteRenderer srR = null;
            if (t.spriteL != null)
            {
                sr.sprite = t.spriteL;
                srR = SR(t.spriteR, Color.white, 6);
                srR.transform.localScale = sr.transform.localScale;
                srR.transform.localPosition = sr.transform.localPosition;
            }
            Vector2 hh = new Vector2(half.x * 0.5f, half.y);
            string[] side = { "chap korpus", "o'ng korpus" };
            for (int k = 0; k < 2; k++)
            {
                Vector2 c2 = pos + Rot(new Vector2((k == 0 ? -1f : 1f) * hh.x, 0f), p.angle);
                var pl = RotRect(c2, hh, p.angle);
                spots.Add(new CitySpot
                {
                    key = p.key * 64 + 1 + k,
                    title = t.name + " — " + side[k],
                    days = t.days,
                    min = t.min,
                    max = t.max,
                    loot = t.loot,
                    pos = c2,
                    poly = pl,
                    area = PolyArea(pl),
                    sr = t.spriteL != null ? (k == 0 ? sr : srR) : null,
                    baseColor = Color.white
                });
            }
            return;
        }

        var poly = RotRect(pos, half, p.angle);
        spots.Add(new CitySpot
        {
            key = p.key * 64,
            title = t.name,
            days = t.days,
            min = t.min,
            max = t.max,
            loot = t.loot,
            pos = pos,
            poly = poly,
            area = PolyArea(poly),
            sr = sr,
            baseColor = sr.color,
            vehicle = Vehicle(t.id, c.id + ":" + p.key)
        });
    }

    void AddComplex(CityInfo c, CityPlot p)
    {
        CType t;
        if (!ctypes.TryGetValue(p.type.Substring(2), out t) || t.sprite == null) return;
        Vector2 pos = p.pos * R, half = p.half * R;
        float box = Fit(p, half);
        float lim = box * complexScale;
        float W = lim, H = W * t.sprite.rect.height / Mathf.Max(1f, t.sprite.rect.width);
        if (H > lim) { W *= lim / H; H = lim; }
        var sr = SR(t.sprite, Color.white, 6);
        sr.transform.localScale = Vector3.one * W;   // sprite eni 1 birlik
        blockers.Add(new Vector3(pos.x, pos.y, Mathf.Max(W, H) * 0.55f));
        sr.transform.localPosition = new Vector3(pos.x, pos.y, Z(pos));
        float rot = Snap90(p.angle + complexAngleOffset);   // kvartal bilan bir tomonga, eng kichik burilish
        sr.transform.localRotation = Quaternion.Euler(0f, 0f, rot);
        for (int k = 0; k < t.parts.Count; k++)
        {
            var part = t.parts[k];
            var poly = new Vector2[part.poly.Count];
            for (int i = 0; i < poly.Length; i++)
                poly[i] = pos + Rot(new Vector2((part.poly[i].x - 0.5f) * W, (0.5f - part.poly[i].y) * H), rot);
            Vector2 cen = Vector2.zero;
            foreach (var q in poly) cen += q;
            cen /= poly.Length;
            spots.Add(new CitySpot
            {
                key = p.key * 64 + k + 1,
                title = t.name + " — " + part.name,
                days = part.days,
                min = part.min,
                max = part.max,
                loot = part.loot,
                pos = cen,
                poly = poly,
                area = PolyArea(poly),
                vehicle = Vehicle(t.id + "." + part.id, c.id + ":" + p.key + ":" + k)
            });
        }
    }

    void AddCar(CityCar car)
    {
        var md = ItemDatabase.Get(car.model);
        var sp = md != null ? IconDatabase.Item(car.model) : null;
        if (sp == null) sp = carFallback;
        Vector2 pos = car.pos * R;
        float sz = CityData.CarKm * R / Mathf.Max(0.1f, City.radiusKm);
        SpriteRenderer sr;
        if (sp != null)
        {
            sr = SR(sp, Color.white, 7);
            sr.transform.localScale = Vector3.one * (sz / Mathf.Max(sp.bounds.size.x, 1e-4f));
            sr.flipX = Mathf.Cos(car.angle * Mathf.Deg2Rad) > 0f;   // rasm chapga qaragan
        }
        else
        {
            sr = SR(square, new Color(0.62f, 0.25f, 0.18f), 7);
            sr.transform.localScale = new Vector3(sz, sz * 0.55f, 1f);
        }
        sr.transform.localPosition = new Vector3(pos.x, pos.y, Z(pos));
        blockers.Add(new Vector3(pos.x, pos.y, sz * 0.6f));
        var poly = Ellipse(pos, sz * 0.6f, sz * 0.4f, 12);
        spots.Add(new CitySpot
        {
            key = car.key,
            title = md != null ? md.name : "Mashina",
            car = true,
            vehicle = md != null ? car.model : null,
            pos = pos,
            poly = poly,
            area = PolyArea(poly),
            sr = sr,
            baseColor = sr.color
        });
    }

    // ---------- bezaklar (faqat ko'rinish uchun, bosilmaydi) ----------
    // har bir shaharda bir xil joyda chiqadi: tasodif shahar nomidan olinadi
    void AddDecor(CityInfo c, List<Vector2[]> mains, List<Vector2[]> streets, float kmToWorld)
    {
        if (decorSprites == null)
        {
            decorSprites = new Sprite[DecorPaths.Length];
            for (int i = 0; i < DecorPaths.Length; i++) decorSprites[i] = IconDatabase.Load(DecorPaths[i]);
        }
        var rnd = new System.Random(Hash(c.id) ^ 0x5bd1e995);
        float areaKm2 = Mathf.PI * c.radiusKm * c.radiusKm;
        int want = Mathf.Min(decorMax, Mathf.RoundToInt(areaKm2 * decorPerKm2));
        float mainH = CityData.MainRoadKm * kmToWorld * 0.5f, streetH = CityData.StreetKm * kmToWorld * 0.5f;
        var placed = new List<Vector3>();
        for (int t = 0; t < want * 6 && placed.Count < want; t++)
        {
            int k = rnd.Next(decorSprites.Length);
            var sp = decorSprites[k];
            float size = decorKm * DecorSize[k] * kmToWorld;
            float r = size * 0.5f;
            float rr = Mathf.Max(0f, R * 0.95f - r) * Mathf.Sqrt((float)rnd.NextDouble());
            float a = (float)rnd.NextDouble() * Mathf.PI * 2f;
            bool flip = rnd.NextDouble() < 0.5;
            if (sp == null) continue;
            var p = new Vector2(Mathf.Cos(a) * rr, Mathf.Sin(a) * rr);
            if (!DecorFree(p, r, mains, mainH, streets, streetH, placed)) continue;
            var sr = SR(sp, Color.white, 5);
            var b = sp.bounds.size;
            sr.transform.localScale = Vector3.one * (size / Mathf.Max(b.x, b.y, 1e-4f));
            sr.transform.localPosition = new Vector3(p.x, p.y, Z(p) + 0.001f);
            sr.flipX = flip;
            placed.Add(new Vector3(p.x, p.y, r));
        }
    }

    bool DecorFree(Vector2 p, float r, List<Vector2[]> mains, float mainH, List<Vector2[]> streets, float streetH, List<Vector3> placed)
    {
        foreach (var o in blockers) if ((new Vector2(o.x, o.y) - p).magnitude < o.z + r) return false;
        foreach (var l in mains) if (SegDist(p, l[0], l[1]) < mainH + r) return false;
        foreach (var l in streets) if (SegDist(p, l[0], l[1]) < streetH + r) return false;
        foreach (var o in placed) if ((new Vector2(o.x, o.y) - p).magnitude < o.z + r) return false;
        return true;
    }

    static float SegDist(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(1e-12f, ab.sqrMagnitude));
        return (p - (a + ab * t)).magnitude;
    }

    public static void Dim(CitySpot s)
    {
        if (s != null && s.sr != null)
            s.sr.color = new Color(s.baseColor.r * 0.5f, s.baseColor.g * 0.5f, s.baseColor.b * 0.5f, 1f);
    }

    // ---------- yordamchilar ----------

    static Sprite MakeSquare()
    {
        var tex = new Texture2D(4, 4, TextureFormat.RGBA32, false);
        var px = new Color32[16];
        for (int i = 0; i < 16; i++) px[i] = new Color32(255, 255, 255, 255);
        tex.SetPixels32(px);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 4f);
    }

    Mesh MakeDisc(float radiusKm, Color col, bool whole)
    {
        int n = 64;
        var v = new Vector3[n + 1];
        var uv = new Vector2[n + 1];
        var cols = new Color[n + 1];
        var tri = new int[n * 3];
        float tile = radiusKm / Mathf.Max(0.1f, groundTileKm);
        v[0] = Vector3.zero;
        uv[0] = whole ? new Vector2(0.5f, 0.5f) : Vector2.zero;
        for (int i = 0; i < n; i++)
        {
            float a = i * Mathf.PI * 2f / n;
            v[i + 1] = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f);
            uv[i + 1] = whole ? new Vector2(v[i + 1].x * 0.5f * baseFill + 0.5f, v[i + 1].y * 0.5f * baseFill + 0.5f)   // rasmdagi doira shahar doirasiga
      : new Vector2(v[i + 1].x, v[i + 1].y) * tile;                       // eski tuproq takrorlanadi
            tri[i * 3] = 0;
            tri[i * 3 + 1] = (i + 1) % n + 1;
            tri[i * 3 + 2] = i + 1;
        }
        for (int i = 0; i <= n; i++) cols[i] = col;
        var m = new Mesh { vertices = v, uv = uv, colors = cols, triangles = tri };
        m.RecalculateBounds();
        return m;
    }

    public static MeshRenderer LineMesh(Transform parent, List<Vector2[]> lines, float width, Color col, int order, bool closed, string name, Material m)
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
                Vector2 d = b - a;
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
        var mesh = new Mesh();
        mesh.SetVertices(verts);
        mesh.SetColors(cols);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateBounds();
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = m;
        mr.sortingOrder = order;
        return mr;
    }

    public static Vector2[] RotRect(Vector2 c, Vector2 half, float deg)
    {
        float a = deg * Mathf.Deg2Rad, cs = Mathf.Cos(a), sn = Mathf.Sin(a);
        var p = new Vector2[4];
        Vector2[] k = { new Vector2(-1, -1), new Vector2(1, -1), new Vector2(1, 1), new Vector2(-1, 1) };
        for (int i = 0; i < 4; i++)
        {
            float x = k[i].x * half.x, y = k[i].y * half.y;
            p[i] = c + new Vector2(x * cs - y * sn, x * sn + y * cs);
        }
        return p;
    }

    public static Vector2[] Ellipse(Vector2 c, float rx, float ry, int n)
    {
        var p = new Vector2[n];
        for (int i = 0; i < n; i++)
        {
            float a = i * Mathf.PI * 2f / n;
            p[i] = c + new Vector2(Mathf.Cos(a) * rx, Mathf.Sin(a) * ry);
        }
        return p;
    }

    public static float PolyArea(Vector2[] p)
    {
        float a = 0f;
        for (int i = 0, j = p.Length - 1; i < p.Length; j = i++) a += (p[j].x + p[i].x) * (p[j].y - p[i].y);
        return Mathf.Abs(a) * 0.5f;
    }

    public static bool InPoly(Vector2[] p, Vector2 q)
    {
        bool inside = false;
        for (int i = 0, j = p.Length - 1; i < p.Length; j = i++)
            if ((p[i].y > q.y) != (p[j].y > q.y) && q.x < (p[j].x - p[i].x) * (q.y - p[i].y) / (p[j].y - p[i].y) + p[i].x)
                inside = !inside;
        return inside;
    }
}