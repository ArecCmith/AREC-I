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

    Texture2D landMap;
    string carModels = "car_sedan:40;car_pickup:25;car_minibus:15;car_truck:10;car_bus:5";
    readonly float[] radiusKm = { 6f, 10f, 18f, 30f };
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
            if (id.Length == 0 || Resources.Load<Texture2D>("Icons/cmp_" + id) == null) continue;   // rasmsiz majmua sepilmaydi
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

    void Gen(Src s, System.Random rnd, BinaryWriter w)
    {
        int n = Blocks[s.size];
        float S = GridSide[s.size], half = S * 0.5f, p = S / n;
        bool village = s.size == 0;
        float theta = (float)rnd.NextDouble() * 90f;
        var roads = new List<Road>();
        var plots = new List<Plot>();
        var carList = new List<Car>();

        // ko'chalar
        var isMain = new bool[n + 1];
        if (n % 2 == 0) isMain[n / 2] = true;
        else { isMain[(n - 1) / 2] = true; isMain[(n + 1) / 2] = true; }
        for (int k = 0; k <= n; k++)
        {
            float x = -half + k * p;
            float lim = Mathf.Sqrt(Mathf.Max(0f, 0.97f * 0.97f - x * x));
            float e = Mathf.Min(isMain[k] ? 0.97f : half, lim);   // asosiy ko'chalar shahar chetigacha boradi
            roads.Add(new Road { a = new Vector2(x, -e), b = new Vector2(x, e), main = isMain[k] });
            roads.Add(new Road { a = new Vector2(-e, x), b = new Vector2(e, x), main = isMain[k] });
        }

        // majmualar (har turdan bittadan) va yoqilg'i shoxobchasi
        var elig = new List<CT>();
        foreach (var t in complexes) if (s.size >= t.minS && s.size <= t.maxS) elig.Add(t);
        for (int i = elig.Count - 1; i > 0; i--) { int j = rnd.Next(i + 1); var tmp = elig[i]; elig[i] = elig[j]; elig[j] = tmp; }
        int ci = 0;
        bool canGas = gas != null && s.size >= gas.minS && s.size <= gas.maxS;
        int gasBlock = canGas ? rnd.Next(n * n) : -1;

        // kvartallar
        for (int j = 0; j < n; j++)
            for (int i = 0; i < n; i++)
            {
                float x0 = -half + i * p + Margin(isMain[i]), x1 = -half + (i + 1) * p - Margin(isMain[i + 1]);
                float y0 = -half + j * p + Margin(isMain[j]), y1 = -half + (j + 1) * p - Margin(isMain[j + 1]);
                var c = new Vector2((x0 + x1) * 0.5f, (y0 + y1) * 0.5f);
                float dc = Mathf.Max(Mathf.Abs(c.x), Mathf.Abs(c.y)) / half;   // 0 markaz .. 1 chet
                float xm = (x0 + x1) * 0.5f;

                if (j * n + i == gasBlock)
                {
                    AddRect(plots, x0, y0, xm, y1, 1, "c:" + gas.id);
                    Split(plots, xm, y0, x1, y1, 1, 2, 0, village, rnd);
                }
                else if (village)
                    Split(plots, x0, y0, x1, y1, 2, rnd.Next(2) == 0 ? 2 : 3, 0, true, rnd);
                else if (dc < 0.45f)
                {
                    if (ci < elig.Count) AddRect(plots, x0, y0, x1, y1, 2, "c:" + elig[ci++].id);
                    else Split(plots, x0, y0, x1, y1, 2, 1, 1, false, rnd);
                }
                else if (dc < 0.75f)
                {
                    if (s.size >= 2) Split(plots, x0, y0, x1, y1, 2, 1, 1, false, rnd);
                    else
                    {
                        AddRect(plots, x0, y0, xm, y1, 1, TypeFor(1, false, rnd));
                        Split(plots, xm, y0, x1, y1, 1, 2, 0, false, rnd);
                    }
                }
                else Split(plots, x0, y0, x1, y1, 2, 2, 0, false, rnd);
            }

        // aylanma yo'ldan tashqaridagi mayda uylar
        int per = n * 2;
        float seg = S / per, bh = Mathf.Min(0.07f, p * 0.2f), off = half + CityData.StreetW * 0.5f + 0.02f + bh;
        for (int side = 0; side < 4; side++)
            for (int k = 0; k < per; k++)
            {
                if (rnd.NextDouble() < 0.35) continue;
                float t = -half + (k + 0.5f) * seg;
                bool onMain = false;
                for (int m = 0; m <= n; m++) if (isMain[m] && Mathf.Abs(-half + m * p - t) < seg * 0.6f) onMain = true;
                if (onMain) continue;
                Vector2 c = side == 0 ? new Vector2(t, off) : side == 1 ? new Vector2(t, -off) : side == 2 ? new Vector2(off, t) : new Vector2(-off, t);
                Vector2 hv = side < 2 ? new Vector2(seg * 0.4f, bh) : new Vector2(bh, seg * 0.4f);
                AddRect(plots, c.x - hv.x / 0.92f, c.y - hv.y / 0.92f, c.x + hv.x / 0.92f, c.y + hv.y / 0.92f, 0, TypeFor(0, village, rnd));
            }

        // mashinalar: ko'chalar bo'ylab
        foreach (var r in roads)
        {
            Vector2 d = r.b - r.a;
            float len = d.magnitude;
            if (len < 0.05f) continue;
            float expect = len / 0.25f * CarDensity[s.size];
            int cnt = (int)expect + (rnd.NextDouble() < expect - (int)expect ? 1 : 0);
            Vector2 dir = d / len, nrm = new Vector2(-dir.y, dir.x);
            float ang = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
            float hw = (r.main ? CityData.MainRoadW : CityData.StreetW) * 0.5f;
            for (int k = 0; k < cnt && carList.Count < 80; k++)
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

        // burish va yozish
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
            WV(w, pl.half);
            w.Write(AngleByte(theta));
            w.Write((byte)pl.cls);
            w.Write((ushort)T(pl.type));
        }
        w.Write((ushort)carList.Count);
        foreach (var car in carList)
        {
            WV(w, Rot(car.pos, theta));
            w.Write(AngleByte(car.angle + theta));
            w.Write((ushort)T(car.model));
        }
    }
}