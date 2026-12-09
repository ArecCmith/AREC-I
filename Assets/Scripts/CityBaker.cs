using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEditor;
using UnityEngine;

// ===== Shaharlar tizimi: muharrirda bir marta sepish =====
// Tools → Shaharlar → Sepish oynasi → "Hammasini sepish"
// Natija: Assets/Resources/Data/city_world.bytes (o'yin faqat shu fayldan o'qiydi)
public class CityBaker : EditorWindow
{
    static readonly string[] SizeNames = { "Qishloq", "Shaharcha", "Shahar", "Yirik shahar" };
    static readonly int[] Blocks = { 2, 3, 4, 6 };                    // kvartallar: n x n
    static readonly float[] GridSide = { 1.05f, 1.2f, 1.3f, 1.36f };  // kvartallar to'ri eni (radius = 1)
    static readonly float[] CarDensity = { 0.4f, 0.6f, 0.8f, 1f };
    // ekrandagi hajm (oldin Building Scale / Complex Scale da edi) endi sepishda: bino qanday chizilsa, shunday joylanadi
    const float HouseMul = 1.8f;      // uylar va yoqilg'i shoxobchasi
    const float ComplexMul = 2.0f;    // majmualar
    const float BorderKm = 0.0f;     // har bir binoning o'z hududi: atrofidagi bo'sh chegara (km)
    // yo'l bo'yi reja: ko'chalar oralig'i va uy kattaligi (radius = 1): qishloq, shaharcha, shahar, yirik
    static readonly float[] LaneStep = { 0.30f, 0.24f, 0.19f, 0.15f };     // trasaga tik ko'chalar
    static readonly float[] StreetStep = { 0.30f, 0.23f, 0.18f, 0.14f };   // trasaga parallel ko'chalar
    static readonly float[] HouseSize = { 0.12f, 0.10f, 0.085f, 0.07f };

    Texture2D landMap;
    string carModels = "car_sedan:40;car_pickup:25;car_minibus:15;car_truck:10;car_bus:5";
    readonly float[] radiusKm = { 10f, 10f, 18f, 30f };
    float minLandShare = 0.85f;

    class Src { public string id, name, country; public float lat, lon; public int size; public bool curated; }
    class BT { public string id; public float w; public bool village; }
    class CT { public string id; public int minS, maxS; public float w; }
    class Plot { public Vector2 pos, half; public int cls; public string type; }
    class Road { public Vector2 a, b; public bool main; }
    class Car { public Vector2 pos; public float angle; public string model; }

    readonly List<BT> small = new List<BT>(), medium = new List<BT>();
    readonly List<CT> complexes = new List<CT>();
    CT gas;
    readonly List<KeyValuePair<string, float>> cars = new List<KeyValuePair<string, float>>();
    readonly Dictionary<string, int> tableIdx = new Dictionary<string, int>();
    readonly List<string> table = new List<string>();
    bool useLand;
    int moved, dropped;

    [MenuItem("Tools/Shaharlar/Sepish oynasi")]
    static void Open() { GetWindow<CityBaker>("Shaharlar"); }

    void OnGUI()
    {
        EditorGUILayout.LabelField("Barcha shaharlarni bir marta sepish", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox("BiomeIdMap: suvga tushgan shaharlarni surish uchun (Read/Write yoqilgan bo'lsin).", MessageType.None);
        landMap = (Texture2D)EditorGUILayout.ObjectField("BiomeIdMap", landMap, typeof(Texture2D), false);
        carModels = EditorGUILayout.TextField("Mashinalar", carModels);
        for (int i = 0; i < 4; i++) radiusKm[i] = EditorGUILayout.FloatField(SizeNames[i] + " radiusi (km)", radiusKm[i]);
        minLandShare = EditorGUILayout.Slider("Quruqlik ulushi", minLandShare, 0.5f, 1f);
        GUILayout.Space(10);
        if (GUILayout.Button("Hammasini sepish", GUILayout.Height(36))) Bake();
    }

    // ---------- asosiy ish ----------

    void Bake()
    {
        try
        {
            small.Clear(); medium.Clear(); complexes.Clear(); cars.Clear();
            table.Clear(); tableIdx.Clear();
            gas = null;
            moved = dropped = 0;
            LoadBuildings();
            LoadComplexes();
            ParseCars();

            useLand = landMap != null;
            if (useLand)
            {
                if (!landMap.isReadable)
                {
                    EditorUtility.DisplayDialog("Shaharlar", "BiomeIdMap rasmida Read/Write yoqilmagan.", "OK");
                    return;
                }
                MapLand.Ensure(landMap);
            }
            else Debug.LogWarning("BiomeIdMap berilmadi: suvga tushgan shaharlar tekshirilmaydi");

            var src = Gather();
            var layout = new MemoryStream();
            var lw = new BinaryWriter(layout);
            var kept = new List<Src>();
            var offs = new List<int>();
            for (int i = 0; i < src.Count; i++)
            {
                if (i % 500 == 0 && EditorUtility.DisplayCancelableProgressBar("Shaharlar sepilmoqda",
                        src[i].name + "  (" + i + " / " + src.Count + ")", i / (float)src.Count))
                {
                    Debug.Log("Sepish to'xtatildi, fayl yozilmadi");
                    return;
                }
                var s = src[i];
                if (!PlaceOnLand(s)) { dropped++; continue; }
                offs.Add((int)layout.Position);
                Gen(s, new System.Random(Hash(s.id)), lw);
                kept.Add(s);
            }
            lw.Flush();

            string dir = Path.Combine(Application.dataPath, "Resources/Data");
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, "city_world.bytes");
            using (var fw = new BinaryWriter(File.Create(path)))
            {
                fw.Write(CityData.Magic.ToCharArray());
                fw.Write(table.Count);
                foreach (var t in table) fw.Write(t);
                fw.Write(kept.Count);
                for (int i = 0; i < kept.Count; i++)
                {
                    var s = kept[i];
                    fw.Write(s.id);
                    fw.Write(s.name ?? s.id);
                    fw.Write(s.country ?? "");
                    fw.Write(s.lat);
                    fw.Write(s.lon);
                    fw.Write((byte)s.size);
                    fw.Write((byte)(s.curated ? 1 : 0));
                    fw.Write(radiusKm[s.size]);
                    fw.Write(offs[i]);
                }
                fw.Write(layout.ToArray());
            }
            AssetDatabase.Refresh();
            CityData.Reload();

            string msg = "Sepildi: " + kept.Count + " ta aholi punkti (suvdan surildi: " + moved + ", suvda qolgani uchun tashlandi: " +
                         dropped + "). Fayl: " + (new FileInfo(path).Length / 1024) + " KB";
            Debug.Log(msg);
            EditorUtility.DisplayDialog("Shaharlar", msg, "OK");
        }
        finally
        {
            EditorUtility.ClearProgressBar();
        }
    }

    // ---------- manbalar ----------

    List<Src> Gather()
    {
        var res = new List<Src>();
        var seen = new HashSet<string>();
        foreach (var p in PlaceDatabase.All)
            if (p.type == "city" && seen.Add(p.id))
                res.Add(new Src
                {
                    id = p.id,
                    name = p.name,
                    country = p.country,
                    lat = p.lat,
                    lon = p.lon,
                    size = Mathf.Clamp(p.size, 1, 3),
                    curated = true
                });

        var ta = Resources.Load<TextAsset>("Data/settlements");
        if (ta == null) { Debug.LogWarning("settlements.csv topilmadi"); return res; }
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
            string id = c[0].Trim();
            if (id.Length == 0 || !seen.Add(id)) continue;
            res.Add(new Src
            {
                id = id,
                name = c[1].Trim(),
                country = c[5].Trim(),
                lat = lat,
                lon = lon,
                size = Mathf.Clamp(size, 0, 3),
                curated = false
            });
        }
        return res;
    }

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

    void LoadBuildings()
    {
        List<string[]> rows;
        Dictionary<string, int> m;
        if (!ReadCsv("Data/buildings", out rows, out m)) return;
        foreach (var c in rows)
        {
            var t = new BT { id = S(c, m, "id"), w = F(S(c, m, "weight"), 1f), village = S(c, m, "village") == "1" };
            if (t.id.Length == 0) continue;
            if (S(c, m, "kind") == "medium") medium.Add(t); else small.Add(t);
        }
    }

    void LoadComplexes()
    {
        List<string[]> rows;
        Dictionary<string, int> m;
        if (!ReadCsv("Data/complexes", out rows, out m)) return;
        foreach (var c in rows)
        {
            string id = S(c, m, "id");
            if (id.Length == 0 || Resources.Load<Texture2D>(IconIndex.Fix("Icons/cmp_" + id)) == null) continue;   // rasmsiz majmua sepilmaydi
            var t = new CT { id = id, minS = (int)F(S(c, m, "minSize"), 0f), maxS = (int)F(S(c, m, "maxSize"), 3f), w = F(S(c, m, "weight"), 1f) };
            if (S(c, m, "size") == "small") { if (gas == null) gas = t; }
            else complexes.Add(t);
        }
    }

    void ParseCars()
    {
        foreach (var part in carModels.Split(';'))
        {
            var kv = part.Split(':');
            if (kv.Length >= 2) cars.Add(new KeyValuePair<string, float>(kv[0].Trim(), F(kv[1], 1f)));
        }
    }

    int T(string s)
    {
        int i;
        if (tableIdx.TryGetValue(s, out i)) return i;
        i = table.Count;
        table.Add(s);
        tableIdx[s] = i;
        return i;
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
    // ---------- quruqlik ----------

    bool IsLandLL(float lat, float lon)
    {
        float u = (lon + 180f) / 360f, v = (lat + 90f) / 180f;
        if (u < 0f || u >= 1f || v < 0f || v >= 1f) return false;
        return MapLand.IsLand(u, v);
    }

    float LandShare(float lat, float lon, float r)
    {
        int land = IsLandLL(lat, lon) ? 1 : 0, total = 1;
        for (int i = 0; i < 16; i++)
        {
            float a = i * Mathf.PI * 2f / 16f;
            float dx = Mathf.Cos(a), dy = Mathf.Sin(a);
            if (IsLandLL(lat + dy * r, lon + dx * r)) land++;
            if (IsLandLL(lat + dy * r * 0.55f, lon + dx * r * 0.55f)) land++;
            total += 2;
        }
        return land / (float)total;
    }

    // doira suvga chiqib ketsa, quruqlik tomonga suriladi; iloji bo'lmasa false
    bool PlaceOnLand(Src s)
    {
        if (!useLand) return true;
        float rd = radiusKm[s.size] / 111f;
        if (LandShare(s.lat, s.lon, rd) >= minLandShare) return true;
        for (int k = 1; k <= 8; k++)
            for (int j = 0; j < 16; j++)
            {
                float a = j * Mathf.PI * 2f / 16f + k * 0.37f;
                float la = s.lat + Mathf.Sin(a) * rd * 0.35f * k;
                float lo = s.lon + Mathf.Cos(a) * rd * 0.35f * k;
                if (LandShare(la, lo, rd) >= minLandShare)
                {
                    s.lat = la;
                    s.lon = lo;
                    moved++;
                    return true;
                }
            }
        return false;
    }

    // ---------- tanlash ----------

    static string PickB(List<BT> list, bool village, System.Random rnd)
    {
        float total = 0f;
        foreach (var t in list) if (!village || t.village) total += t.w;
        if (total <= 0f) return null;
        float r = (float)rnd.NextDouble() * total;
        foreach (var t in list)
        {
            if (village && !t.village) continue;
            r -= t.w;
            if (r <= 0f) return t.id;
        }
        return null;
    }

    string TypeFor(int cls, bool village, System.Random rnd)
    {
        string id = null;
        if (cls == 0 || village) id = PickB(small, village, rnd);
        else id = PickB(medium, false, rnd) ?? PickB(small, false, rnd);
        return id != null ? "b:" + id : null;
    }

    string PickCar(System.Random rnd)
    {
        float total = 0f;
        foreach (var kv in cars) total += kv.Value;
        if (total <= 0f) return null;
        float r = (float)rnd.NextDouble() * total;
        foreach (var kv in cars) { r -= kv.Value; if (r <= 0f) return kv.Key; }
        return cars[cars.Count - 1].Key;
    }

    static float Margin(bool main) { return (main ? CityData.MainRoadW : CityData.StreetW) * 0.5f + 0.015f; }

    static void AddRect(List<Plot> plots, float x0, float y0, float x1, float y1, int cls, string type)
    {
        if (type == null) return;
        var c = new Vector2((x0 + x1) * 0.5f, (y0 + y1) * 0.5f);
        var h = new Vector2((x1 - x0) * 0.5f * 0.92f, (y1 - y0) * 0.5f * 0.92f);
        if (h.x < 0.01f || h.y < 0.01f) return;
        if (c.magnitude + Mathf.Max(h.x, h.y) > 0.96f) return;   // doiradan chiqmasin
        plots.Add(new Plot { pos = c, half = h, cls = cls, type = type });
    }

    void Split(List<Plot> plots, float x0, float y0, float x1, float y1, int cols, int rows, int cls, bool village, System.Random rnd)
    {
        const float gap = 0.012f;
        float w = (x1 - x0 - gap * (cols - 1)) / cols, h = (y1 - y0 - gap * (rows - 1)) / rows;
        for (int j = 0; j < rows; j++)
            for (int i = 0; i < cols; i++)
            {
                float ax = x0 + i * (w + gap), ay = y0 + j * (h + gap);
                AddRect(plots, ax, ay, ax + w, ay + h, cls, TypeFor(cls, village, rnd));
            }
    }

    static Vector2 Rot(Vector2 v, float deg)
    {
        float a = deg * Mathf.Deg2Rad, c = Mathf.Cos(a), s = Mathf.Sin(a);
        return new Vector2(v.x * c - v.y * s, v.x * s + v.y * c);
    }

    static void WV(BinaryWriter w, Vector2 v)
    {
        w.Write((short)Mathf.Clamp(Mathf.RoundToInt(v.x * CityData.Q), -32767, 32767));
        w.Write((short)Mathf.Clamp(Mathf.RoundToInt(v.y * CityData.Q), -32767, 32767));
    }

    static byte AngleByte(float deg) { return (byte)(Mathf.RoundToInt(Mathf.Repeat(deg, 360f) / 360f * 256f) & 255); }

    // ---------- bitta shaharning rejasi (muqova rasmidagi naqsh) ----------
    // markazda xoch shaklidagi keng ko'chalar, kvartallar va aylanma yo'l;
    // markazdagi kvartallarda majmua va yirik binolar, chetida mayda uylar, aylanma yo'ldan tashqarida ham mayda uylar

    // ---------- tasodifiy reja: bir necha ko'cha, binolar erkin sochilgan ----------

    static float Rand(System.Random r, float a, float b) { return a + (b - a) * (float)r.NextDouble(); }

    static Vector2 Dir(float deg) { float a = deg * Mathf.Deg2Rad; return new Vector2(Mathf.Cos(a), Mathf.Sin(a)); }

    static Vector2 RandIn(System.Random r, float rmax)
    {
        float rr = rmax * Mathf.Sqrt((float)r.NextDouble()), a = (float)r.NextDouble() * Mathf.PI * 2f;
        return new Vector2(Mathf.Cos(a) * rr, Mathf.Sin(a) * rr);
    }

    // p nuqtadan d yo'nalishda doira chetigacha (0.98) bo'lgan masofa
    static float ToEdge(Vector2 p, Vector2 d)
    {
        float b = Vector2.Dot(p, d), c = p.sqrMagnitude - 0.98f * 0.98f;
        return -b + Mathf.Sqrt(Mathf.Max(0f, b * b - c));
    }

    static float SegDist(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(1e-6f, ab.sqrMagnitude));
        return (p - (a + ab * t)).magnitude;
    }

    // shu nuqtaga bino qo'yish mumkinmi: doira ichida, ko'chaga va boshqa binolarning hududiga tegmasin
    static bool PlaceAt(List<Plot> plots, List<Road> roads, Vector2 p, int cls, string type, float h,
                        float mainH, float streetH, float gap)
    {
        if (type == null) return false;
        float fx = Mathf.Abs(p.x) + h, fy = Mathf.Abs(p.y) + h;   // markazdan eng uzoq burchak
        if (fx * fx + fy * fy > 0.96f * 0.96f) return false;       // bino butunlay doira ichida bo'lsin
        foreach (var r in roads)
            if (SegDist(p, r.a, r.b) < h + (r.main ? mainH : streetH) + gap) return false;
        foreach (var o in plots)
            if (Mathf.Abs(p.x - o.pos.x) < h + o.half.x + gap && Mathf.Abs(p.y - o.pos.y) < h + o.half.y + gap) return false;
        plots.Add(new Plot { pos = p, half = new Vector2(h, h), cls = cls, type = type });
        return true;
    }

    // tasodifiy joy izlash
    static bool TryPlace(List<Plot> plots, List<Road> roads, System.Random rnd, int cls, string type, float h,
                         float mainH, float streetH, float gap, int tries)
    {
        if (type == null) return false;
        h *= cls == 2 ? ComplexMul : HouseMul;   // bino haqiqiy chiziladigan hajmda joylanadi
        for (int t = 0; t < tries; t++)
        {
            Vector2 p = RandIn(rnd, Mathf.Max(0.02f, 0.96f - h));   // doira chetlari ham qidiriladi
            if (PlaceAt(plots, roads, p, cls, type, h, mainH, streetH, gap)) return true;
        }
        return false;
    }

    void Gen(Src s, System.Random rnd, BinaryWriter w)
    {
        float R = radiusKm[s.size];
        bool village = s.size == 0;
        float k = 1f / R;                                     // km -> radius birligi
        float mainH = CityData.MainRoadKm * k * 0.5f, streetH = CityData.StreetKm * k * 0.5f;
        float gap = BorderKm * k;                             // har bir binoning o'z hududi: boshqasi bu yerga sepilmaydi
        float theta = 0f;                                     // binolar tik turadi, yo'llar o'zi burilgan
        var roads = new List<Road>();
        var plots = new List<Plot>();
        var carList = new List<Car>();

        // 1) ikki katta ko'cha: biri butun doira bo'ylab, ikkinchisi uni kesib o'tadi yoki T shaklida tutashadi
        float a0 = Rand(rnd, 0f, 180f);
        Vector2 c0 = RandIn(rnd, 0.25f), d0 = Dir(a0);
        roads.Add(new Road { a = c0 - d0 * ToEdge(c0, -d0), b = c0 + d0 * ToEdge(c0, d0), main = true });
        if (!village)   // qishloqda faqat bitta to'g'ri trasa
        {
            Vector2 c1 = c0 + d0 * Rand(rnd, -0.3f, 0.3f), d1 = Dir(a0 + 90f + Rand(rnd, -20f, 20f));
            bool tee = rnd.NextDouble() < 0.35;
            roads.Add(new Road { a = tee ? c1 : c1 - d1 * ToEdge(c1, -d1), b = c1 + d1 * ToEdge(c1, d1), main = true });
        }

        // 2) shoxchalar: ko'chadan tik chiqadi, ko'pincha to'g'ri burchak bilan burilib davom etadi
        int branches = 0;   // shoxcha ko'chalar yo'q, faqat katta ko'chalar
        for (int b = 0; b < branches; b++)
        {
            var from = roads[rnd.Next(roads.Count)];
            Vector2 p = Vector2.Lerp(from.a, from.b, Rand(rnd, 0.2f, 0.8f));
            Vector2 d = (from.b - from.a).normalized;
            Vector2 n = new Vector2(-d.y, d.x) * (rnd.NextDouble() < 0.5 ? -1f : 1f);
            float len = Mathf.Min(Rand(rnd, 0.15f, 0.4f), ToEdge(p, n));
            Vector2 q = p + n * len;
            if (len < 0.08f) continue;
            roads.Add(new Road { a = p, b = q, main = false });
            if (q.magnitude < 0.85f && rnd.NextDouble() < 0.7)
            {
                Vector2 d2 = d * (rnd.NextDouble() < 0.5 ? -1f : 1f);
                Vector2 e = q + d2 * Mathf.Min(Rand(rnd, 0.15f, 0.5f), ToEdge(q, d2));
                roads.Add(new Road { a = q, b = e, main = false });
            }
        }

        // 3) binolar: avval yiriklar (majmualar), keyin aralash uylar, hammasi tasodifiy joyda
        var elig = new List<CT>();
        foreach (var t in complexes) if (s.size >= t.minS && s.size <= t.maxS) elig.Add(t);
        for (int i = elig.Count - 1; i > 0; i--) { int j = rnd.Next(i + 1); var tmp = elig[i]; elig[i] = elig[j]; elig[j] = tmp; }
        int nComplex = village ? 0 : Mathf.Min(elig.Count, rnd.Next(0, 2 + s.size));   // qishloqda majmua yo'q
        for (int i = 0; i < nComplex; i++)
            TryPlace(plots, roads, rnd, 2, "c:" + elig[i].id, 2.2f * k, mainH, streetH, gap, 40);
        if (!village && gas != null && s.size >= gas.minS && s.size <= gas.maxS && rnd.NextDouble() < 0.5)
            TryPlace(plots, roads, rnd, 1, "c:" + gas.id, 1.45f * k, mainH, streetH, gap, 40);

        float houseH = (village ? 0.75f : 0.9f) * k;          // qishloq uylari biroz kichikroq

        // qishloq: avval ko'chalarning ikki tomoniga qator qilib teriladi (Day R kabi)
        if (s.size <= 1)
        {
            float hh = houseH * HouseMul;
            foreach (var r in new List<Road>(roads))
            {
                Vector2 d = r.b - r.a;
                float len = d.magnitude;
                if (len < 0.05f) continue;
                Vector2 dir = d / len, nrm = new Vector2(-dir.y, dir.x);
                float off = (r.main ? mainH : streetH) + hh + gap;
                float step = hh * 2f + gap;
                for (float t = step * 0.5f; t < len; t += step)
                    for (int side = -1; side <= 1; side += 2)
                    {
                        if (rnd.NextDouble() < 0.15) continue;   // ba'zi joylar bo'sh qoladi
                        Vector2 p = r.a + dir * t + nrm * off * side;
                        PlaceAt(plots, roads, p, 0, TypeFor(0, village, rnd), hh, mainH, streetH, gap);
                    }
            }
        }

        // qolgan bo'sh joylarga tasodifiy
        int attempts = Mathf.Clamp(Mathf.RoundToInt(60f * (R / 6f) * (R / 6f)), 400, 3000);
        float fill = 1f;                                      // hamma shahar to'liq to'ldiriladi
        for (int t = 0; t < attempts && plots.Count < 400; t++)
        {
            if (rnd.NextDouble() > fill) continue;
            int cls = !village && rnd.NextDouble() < 0.3 ? 1 : 0;   // qishloqda ko'p qavatli uy yo'q
            float h = cls == 1 ? 1.4f * k : houseH;
            TryPlace(plots, roads, rnd, cls, TypeFor(cls, village, rnd), h, mainH, streetH, gap, 1);
        }

        // 3b) bo'sh qolgan joylar: doira ichini to'r bo'ylab ikki marta aylanib, sig'adigan joyga bino qo'yiladi
        float hs = houseH * HouseMul;
        float cell = hs * 0.6f + gap;                         // mayda qadam: binolar bir-biriga yaqin turadi
        for (int pass = 0; pass < 2 && plots.Count < 400; pass++)
        {
            float off = pass * cell * 0.5f;
            for (float y = -0.96f + off; y <= 0.96f; y += cell)
                for (float x = -0.96f + off; x <= 0.96f; x += cell)
                {
                    if (plots.Count >= 400) break;
                    Vector2 p = new Vector2(x, y) + RandIn(rnd, cell * 0.3f);
                    if (!village && rnd.NextDouble() < 0.3 &&
                        PlaceAt(plots, roads, p, 1, TypeFor(1, false, rnd), 1.4f * k * HouseMul, mainH, streetH, gap)) continue;
                    PlaceAt(plots, roads, p, 0, TypeFor(0, village, rnd), hs, mainH, streetH, gap);
                }
        }

        // 4) mashinalar: ko'chalar bo'ylab

        // 4) mashinalar: ko'chalar bo'ylab
        foreach (var r in roads)
        {
            Vector2 d = r.b - r.a;
            float len = d.magnitude;
            if (len < 0.05f) continue;
            float expect = len / 0.3f * CarDensity[s.size];
            int cnt = (int)expect + (rnd.NextDouble() < expect - (int)expect ? 1 : 0);
            Vector2 dir = d / len, nrm = new Vector2(-dir.y, dir.x);
            float ang = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
            float hw = r.main ? mainH : streetH;
            for (int c = 0; c < cnt && carList.Count < 60; c++)
            {
                float t = 0.08f + 0.84f * (float)rnd.NextDouble();
                float sd = rnd.NextDouble() < 0.5 ? -1f : 1f;
                Vector2 pos = r.a + d * t + nrm * hw * 0.45f * sd;
                if (pos.magnitude > 0.95f) continue;
                string model = PickCar(rnd);
                if (model == null) continue;
                carList.Add(new Car { pos = pos, angle = sd > 0f ? ang : ang + 180f, model = model });
            }
        }

        // burish va yozish (ixcham)
        w.Write(AngleByte(theta));                       // butun shahar burchagi bir marta
        w.Write((ushort)roads.Count);
        foreach (var r in roads)
        {
            WV(w, Rot(r.a, theta));
            WV(w, Rot(r.b, theta));
            w.Write((byte)(r.main ? 1 : 0));
        }
        w.Write((ushort)plots.Count);
        foreach (var pl in plots)
        {
            WV(w, Rot(pl.pos, theta));
            w.Write(HalfByte(pl.half.x));
            w.Write(HalfByte(pl.half.y));
            w.Write((byte)pl.cls);
            w.Write(TypeByte(pl.type));
        }
        w.Write((ushort)carList.Count);
        foreach (var car in carList)
        {
            WV(w, Rot(car.pos, theta));
            w.Write(AngleByte(car.angle + theta));
            w.Write(TypeByte(car.model));
        }
    }

    // kvartalni mayda uylar bilan to'ldiradi (doiradan chiqqanlari AddRect da tashlanadi)
    void Houses(List<Plot> plots, float x0, float y0, float x1, float y1, int size, bool village, System.Random rnd)
    {
        float hs = HouseSize[size];
        int cols = Mathf.Max(1, Mathf.RoundToInt((x1 - x0) / hs));
        int rows = Mathf.Max(1, Mathf.RoundToInt((y1 - y0) / hs));
        Split(plots, x0, y0, x1, y1, cols, rows, 0, village, rnd);
    }

    // uchastka yarim o'lchami (0..0.5) bir baytda
    static byte HalfByte(float h) { return (byte)Mathf.Clamp(Mathf.RoundToInt(h / 0.5f * 255f), 0, 255); }

    // tur va mashina modeli jadval raqami bir baytda (255 tadan oshmasligi kerak)
    byte TypeByte(string s)
    {
        int i = T(s);
        if (i > 255) throw new System.Exception("Bino, majmua va mashina turlari 255 tadan oshib ketdi");
        return (byte)i;
    }
}