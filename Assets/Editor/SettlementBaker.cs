using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEditor;
using UnityEngine;

// Tools → Settlement Baker
// Har bir aholi punktiga yo'llar, uchastkalar va mashinalarni bir marta sepadi → Assets/Resources/Data/layouts.bytes
// Koordinatalar doira radiusiga nisbatan (-1..1)
public static class LayoutGen
{
    public const float Ring = 0.05f;   // doira ramkasi uchun chetdan joy

    public class Slot { public Vector2 p; public byte cls; public bool reserve; public float r; }   // cls: 0 kichik, 1 o'rta, 2 katta
    public class Layout
    {
        public string id;
        public int size;
        public float unit;
        public readonly List<List<Vector2>> roads = new List<List<Vector2>>();
        public readonly List<Slot> slots = new List<Slot>();
        public readonly List<Vector3> cars = new List<Vector3>();   // x, y, burchak
    }

    // qishloq, shaharcha, shahar, yirik shahar
    static readonly int[] MinN = { 8, 15, 30, 60 }, MaxN = { 12, 25, 50, 90 };
    static readonly int[] MinL = { 0, 0, 1, 3 }, MaxL = { 0, 1, 3, 5 };
    static readonly float[] MShare = { 0f, 0.18f, 0.35f, 0.45f };
    static readonly int[] MinRoads = { 1, 1, 2, 2 }, MaxRoads = { 1, 2, 2, 3 };
    static readonly int[] Branches = { 0, 1, 2, 3 }, Cars = { 1, 2, 4, 6 };
    public static float ReserveShare = 0.2f;
    public static bool NoRoads = false;   // sinov uchun: yo'llarsiz sepish

    public static int Hash(string s)
    {
        unchecked
        {
            uint h = 2166136261;
            foreach (char ch in s) { h ^= ch; h *= 16777619; }
            return (int)(h & 0x7fffffff);
        }
    }

    static float Rng(System.Random r, float a, float b) { return a + (float)r.NextDouble() * (b - a); }
    static Vector2 Dir(float deg) { return new Vector2(Mathf.Cos(deg * Mathf.Deg2Rad), Mathf.Sin(deg * Mathf.Deg2Rad)); }

    static float DistSeg(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float t = ab.sqrMagnitude > 0f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude) : 0f;
        return (p - (a + ab * t)).magnitude;
    }
    // yangi yo'l mavjud yo'llarga yonma-yon juda yaqin yuradimi (kesishishlar hisobga olinmaydi)
    static bool TooClose(List<Vector2> road, List<List<Vector2>> others, float gap, int skipStart)
    {
        foreach (var o in others)
        {
            int near = 0;
            for (int i = skipStart; i < road.Count; i++)
            {
                float best = float.MaxValue;
                for (int k = 0; k < o.Count - 1; k++) best = Mathf.Min(best, DistSeg(road[i], o[k], o[k + 1]));
                if (best < gap) near++;
            }
            if (near >= 3) return true;   // kesishishda 1-2 nuqta yaqin bo'ladi, 3 va undan ko'p bo'lsa yonma-yon yuryapti
        }
        return false;
    }

    static List<Vector2> Curve(System.Random rnd, Vector2 a, Vector2 b, float bend, int n)
    {
        Vector2 d = b - a;
        Vector2 perp = new Vector2(-d.y, d.x).normalized;
        Vector2 c1 = a + d * 0.33f + perp * Rng(rnd, -bend, bend);
        Vector2 c2 = a + d * 0.66f + perp * Rng(rnd, -bend, bend);
        var pts = new List<Vector2>();
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)(n - 1), it = 1f - t;
            Vector2 p = it * it * it * a + 3f * it * it * t * c1 + 3f * it * t * t * c2 + t * t * t * b;
            if (p.magnitude > 0.97f) p = p.normalized * 0.97f;
            pts.Add(p);
        }
        return pts;
    }
    // majmua ostida qolgan yo'l qismlarini olib tashlaydi: yo'l majmua devorida tugaydi
    static void TrimRoads(Layout L)
    {
        var result = new List<List<Vector2>>();
        foreach (var rd in L.roads)
        {
            // yo'lni zichroq nuqtalarga bo'lamiz, aniq kesish uchun
            var dense = new List<Vector2>();
            for (int k = 0; k < rd.Count - 1; k++)
                for (int s = 0; s < 4; s++) dense.Add(Vector2.Lerp(rd[k], rd[k + 1], s / 4f));
            dense.Add(rd[rd.Count - 1]);

            var cur = new List<Vector2>();
            foreach (var p in dense)
            {
                bool under = false;
                foreach (var s in L.slots)
                    if (s.cls == 2 && (p - s.p).magnitude < s.r * 0.9f) { under = true; break; }
                if (under)
                {
                    if (cur.Count >= 2) result.Add(cur);
                    cur = new List<Vector2>();
                }
                else cur.Add(p);
            }
            if (cur.Count >= 2) result.Add(cur);
        }
        L.roads.Clear();
        L.roads.AddRange(result);
    }

    static void Place(Layout L, System.Random rnd, int count, byte cls, float fr, bool reserve, float roadHalf)
    {
        float lim = 1f - Ring;
        // katta uchastkaga joy topish qiyinroq, shuning uchun ko'proq urinamiz
        int maxTries = cls == 2 ? count * 1500 + 1500 : count * 120 + 200;
        float roadGap = cls == 2 ? 0.55f : 0.75f;   // majmua yo'lga yaqinroq tura oladi
        for (int i = 0, tries = 0; i < count && tries < maxTries; tries++)
        {
            float maxR = lim - fr;
            if (maxR <= 0f) break;
            float rr = maxR * Mathf.Sqrt((float)rnd.NextDouble());
            float th = (float)rnd.NextDouble() * Mathf.PI * 2f;
            var p = new Vector2(Mathf.Cos(th), Mathf.Sin(th)) * rr;
            // baland binolar yuqoriga chiqib ketmasin
            if ((p + Vector2.up * fr * 1.4f).magnitude > lim) continue;

            bool bad = false;
            if (cls != 2)   // majmualar yo'l ustiga tushishi mumkin (yo'l keyin kesiladi)
                foreach (var rd in L.roads)
                {
                for (int k = 0; k < rd.Count - 1; k++)
                    if (DistSeg(p, rd[k], rd[k + 1]) < roadHalf + fr * roadGap) { bad = true; break; }
                if (bad) break;
            }
            if (bad) continue;
            foreach (var s in L.slots)
                if ((s.p - p).magnitude < (s.r + fr) * 1.05f) { bad = true; break; }
            if (bad) continue;
            L.slots.Add(new Slot { p = p, cls = cls, reserve = reserve, r = fr });
            i++;
        }
    }

    public static Layout Make(string id, int size)
    {
        size = Mathf.Clamp(size, 0, 3);
        var rnd = new System.Random(Hash(id) ^ 0x5bd1e995);
        var L = new Layout { id = id, size = size };

        int n = rnd.Next(MinN[size], MaxN[size] + 1);
        int nl = rnd.Next(MinL[size], MaxL[size] + 1);
        int nm = size == 0 ? (rnd.NextDouble() < 0.5 ? 1 : 0) : Mathf.RoundToInt(n * MShare[size]);
        int ns = Mathf.Max(0, n - nl - nm);
        int nr = Mathf.RoundToInt(n * ReserveShare);
        float u = 1.5f / Mathf.Sqrt(n + nr + nl * 5 + nm);
        L.unit = u;
        float roadHalf = u * 0.18f;

        // yo'llar: bir-biriga parallel bo'lmagan asosiy yo'llar va ulardan ko'ndalang tarmoqlar
        float minGap = roadHalf * 6f + u * 0.6f;   // ikki yo'l orasidagi eng kam masofa (kesishishdan tashqari)
        int nRoads = rnd.Next(MinRoads[size], MaxRoads[size] + 1);
        if (NoRoads) nRoads = 0;
        float a0 = Rng(rnd, 0f, 360f);
        var mainAngles = new List<float>();
        for (int i = 0; i < nRoads; i++)
        {
            for (int tries = 0; tries < 30; tries++)
            {
                float ea = a0 + i * 180f / nRoads + Rng(rnd, -20f, 20f);
                float xa = ea + 180f + Rng(rnd, -30f, 30f);
                float dirAng = Mathf.Atan2(Dir(xa).y - Dir(ea).y, Dir(xa).x - Dir(ea).x) * Mathf.Rad2Deg;
                bool parallel = false;
                foreach (var m in mainAngles)
                {
                    float diff = Mathf.Abs(Mathf.DeltaAngle(dirAng, m));
                    if (diff > 90f) diff = 180f - diff;
                    if (diff < 40f) { parallel = true; break; }
                }
                if (parallel) continue;
                var road = Curve(rnd, Dir(ea) * 0.97f, Dir(xa) * 0.97f, 0.25f, 14);
                if (TooClose(road, L.roads, minGap, 0)) continue;
                L.roads.Add(road);
                mainAngles.Add(dirAng);
                break;
            }
        }
        int mainCount = L.roads.Count;
        for (int i = 0; i < Branches[size] && mainCount > 0; i++)
        {
            for (int tries = 0; tries < 30; tries++)
            {
                var main = L.roads[rnd.Next(mainCount)];
                int k = rnd.Next(3, main.Count - 3);
                Vector2 start = main[k];
                Vector2 along = (main[k + 1] - main[k - 1]).normalized;
                Vector2 side = new Vector2(-along.y, along.x) * (rnd.NextDouble() < 0.5 ? 1f : -1f);
                float ang = Mathf.Atan2(side.y, side.x) * Mathf.Rad2Deg + Rng(rnd, -25f, 25f);
                Vector2 dir = Dir(ang);
                float b = Vector2.Dot(start, dir), c = start.sqrMagnitude - 0.97f * 0.97f;
                float t = -b + Mathf.Sqrt(Mathf.Max(0f, b * b - c));
                if (t < 0.25f) continue;
                var road = Curve(rnd, start, start + dir * t, 0.12f, 8);
                if (TooClose(road, L.roads, minGap, 2)) continue;   // boshidagi 2 nuqta asosiy yo'lga tegib turadi
                L.roads.Add(road);
                break;
            }
        }

        // uchastkalar: avval kattalar, keyin o'rtalar, kichiklar va zaxira
        Place(L, rnd, nl, 2, u * 1.25f, false, roadHalf);
        TrimRoads(L);
        Place(L, rnd, nm, 1, u * 0.6f, false, roadHalf);
        Place(L, rnd, ns, 0, u * 0.42f, false, roadHalf);
        Place(L, rnd, nr, 0, u * 0.42f, true, roadHalf);

        // mashinalar yo'llarda
        for (int i = 0, tries = 0; i < Cars[size] && tries < 100 && L.roads.Count > 0; tries++)
        {
            var rd = L.roads[rnd.Next(L.roads.Count)];
            if (rd.Count < 3) continue;   // juda qisqa yo'l bo'lagi
            int k = rnd.Next(1, rd.Count - 1);
            Vector2 d = (rd[k + 1] - rd[k - 1]).normalized;
            Vector2 perp = new Vector2(-d.y, d.x);
            Vector2 p = rd[k] + perp * roadHalf * 0.4f * (rnd.NextDouble() < 0.5 ? 1f : -1f);
            if (p.magnitude > 1f - Ring - u * 0.2f) continue;
            bool clash = false;
            foreach (var cc in L.cars) if (((Vector2)cc - p).magnitude < u * 0.5f) { clash = true; break; }
            if (clash) continue;
            L.cars.Add(new Vector3(p.x, p.y, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg));
            i++;
        }
        return L;
    }

    // ---------- fayl ----------

    static short Q(float v) { return (short)Mathf.Clamp(Mathf.RoundToInt(v * 30000f), -32000, 32000); }

    public static void Write(BinaryWriter w, Layout L)
    {
        w.Write(L.id);
        w.Write((byte)L.size);
        w.Write(Q(L.unit));
        w.Write((byte)L.roads.Count);
        foreach (var rd in L.roads)
        {
            w.Write((byte)rd.Count);
            foreach (var p in rd) { w.Write(Q(p.x)); w.Write(Q(p.y)); }
        }
        w.Write((ushort)L.slots.Count);
        foreach (var s in L.slots)
        {
            w.Write(Q(s.p.x));
            w.Write(Q(s.p.y));
            w.Write((byte)(s.cls | (s.reserve ? 0x80 : 0)));
        }
        w.Write((byte)L.cars.Count);
        foreach (var c in L.cars)
        {
            w.Write(Q(c.x));
            w.Write(Q(c.y));
            w.Write((byte)Mathf.RoundToInt(Mathf.Repeat(c.z, 360f) / 360f * 255f));
        }
    }
}

public class SettlementBaker : EditorWindow
{
    const string PlacesPath = "Assets/Resources/Data/places.csv";
    const string SettlementsPath = "Assets/Resources/Data/settlements.csv";
    const string OutPath = "Assets/Resources/Data/layouts.bytes";
    static readonly string[] SizeNames = { "Qishloq", "Shaharcha", "Shahar", "Yirik shahar" };

    struct Entry { public string id, name; public int size; }

    List<Entry> entries;
    string previewId = "tashkent";
    LayoutGen.Layout preview;
    string previewName = "";
    float reserve = 0.2f;

    [MenuItem("Tools/Settlement Baker")]
    static void Open() { GetWindow<SettlementBaker>("Aholi punktlari"); }

    void LoadEntries()
    {
        entries = new List<Entry>();
        if (File.Exists(PlacesPath))
        {
            var pl = File.ReadAllLines(PlacesPath);
            var head = pl[0].TrimStart('\uFEFF').Split(',');
            var m = new Dictionary<string, int>();
            for (int i = 0; i < head.Length; i++) m[head[i].Trim()] = i;
            for (int li = 1; li < pl.Length; li++)
            {
                var c = pl[li].Split(',');
                if (c.Length <= m["size"] || c[m["type"]].Trim() != "city") continue;
                int sz;
                int.TryParse(c[m["size"]].Trim(), out sz);
                entries.Add(new Entry { id = c[m["id"]].Trim(), name = c[m["name"]].Trim(), size = Mathf.Clamp(sz, 1, 3) });
            }
        }
        if (File.Exists(SettlementsPath))
        {
            var sl = File.ReadAllLines(SettlementsPath);
            for (int li = 1; li < sl.Length; li++)
            {
                var c = sl[li].Split(',');
                int sz;
                if (c.Length < 6 || !int.TryParse(c[4], out sz)) continue;
                entries.Add(new Entry { id = c[0].Trim(), name = c[1].Trim(), size = Mathf.Clamp(sz, 0, 3) });
            }
        }
    }

    void MakePreview(Entry e)
    {
        LayoutGen.ReserveShare = reserve;
        preview = LayoutGen.Make(e.id, e.size);
        previewName = e.name + " (" + SizeNames[e.size] + ", id: " + e.id + ")";
    }

    void OnGUI()
    {
        if (entries == null) LoadEntries();
        EditorGUILayout.LabelField("Aholi punktlari: " + entries.Count, EditorStyles.boldLabel);
        reserve = EditorGUILayout.Slider("Zaxira uchastkalar", reserve, 0f, 0.4f);
        LayoutGen.NoRoads = EditorGUILayout.Toggle("Yo'llarsiz sinov", LayoutGen.NoRoads);

        GUILayout.Space(6);
        EditorGUILayout.BeginHorizontal();
        previewId = EditorGUILayout.TextField("Id bo'yicha", previewId);
        if (GUILayout.Button("Ko'rsatish", GUILayout.Width(90)))
        {
            var e = entries.Find(x => x.id == previewId.Trim());
            if (e.id != null) MakePreview(e);
            else ShowNotification(new GUIContent("Topilmadi"));
        }
        EditorGUILayout.EndHorizontal();
        EditorGUILayout.BeginHorizontal();
        for (int s = 0; s < 4; s++)
            if (GUILayout.Button("Tasodifiy: " + SizeNames[s]))
            {
                var list = entries.FindAll(x => x.size == s);
                if (list.Count > 0) MakePreview(list[Random.Range(0, list.Count)]);
            }
        EditorGUILayout.EndHorizontal();

        GUILayout.Space(6);
        GUI.backgroundColor = new Color(0.6f, 1f, 0.6f);
        if (GUILayout.Button("Hammasiga sepish (layouts.bytes)", GUILayout.Height(34))) Bake();
        GUI.backgroundColor = Color.white;
        if (GUILayout.Button("Ro'yxatni qayta yuklash")) LoadEntries();

        if (preview == null) return;
        EditorGUILayout.LabelField(previewName + "   uchastkalar: " + preview.slots.Count + ", mashinalar: " + preview.cars.Count);
        Rect area = GUILayoutUtility.GetRect(10f, 10f, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
        float R = Mathf.Min(area.width, area.height) * 0.47f;
        Vector2 c = area.center;
        System.Func<Vector2, Vector3> P = v => new Vector3(c.x + v.x * R, c.y - v.y * R, 0f);

        Handles.color = new Color(0.55f, 0.47f, 0.36f);
        Handles.DrawSolidDisc(new Vector3(c.x, c.y, 0f), Vector3.forward, R);
        Handles.color = new Color(0.85f, 0.8f, 0.68f);
        Handles.DrawWireDisc(new Vector3(c.x, c.y, 0f), Vector3.forward, R);
        Handles.DrawWireDisc(new Vector3(c.x, c.y, 0f), Vector3.forward, R * (1f - LayoutGen.Ring));

        Handles.color = new Color(0.18f, 0.18f, 0.2f);
        float rw = Mathf.Max(2f, preview.unit * 0.36f * R);
        foreach (var rd in preview.roads)
        {
            var pts = new Vector3[rd.Count];
            for (int i = 0; i < rd.Count; i++) pts[i] = P(rd[i]);
            Handles.DrawAAPolyLine(rw, pts);
        }
        foreach (var s in preview.slots)
        {
            Handles.color = s.reserve ? new Color(1f, 1f, 1f, 0.25f)
                          : s.cls == 2 ? new Color(0.85f, 0.35f, 0.3f)
                          : s.cls == 1 ? new Color(0.45f, 0.6f, 0.85f)
                          : new Color(0.9f, 0.8f, 0.45f);
            Handles.DrawSolidDisc(P(s.p), Vector3.forward, s.r * R);
        }
        Handles.color = new Color(0.3f, 0.9f, 0.4f);
        foreach (var car in preview.cars) Handles.DrawSolidDisc(P(car), Vector3.forward, Mathf.Max(2f, preview.unit * 0.12f * R));

        var lbl = new GUIStyle(EditorStyles.miniLabel) { normal = { textColor = Color.white } };
        GUI.Label(new Rect(area.x + 4, area.yMax - 16, 600, 16),
                  "Sariq: kichik bino   Ko'k: ko'p qavatli   Qizil: majmua   Oq: zaxira   Yashil: mashina", lbl);
    }

    void Bake()
    {
        if (entries == null) LoadEntries();
        LayoutGen.ReserveShare = reserve;
        var counts = new int[4];
        long slots = 0;
        using (var ms = new MemoryStream())
        using (var w = new BinaryWriter(ms))
        {
            w.Write('L'); w.Write('A'); w.Write('Y'); w.Write('1');
            w.Write(entries.Count);
            for (int i = 0; i < entries.Count; i++)
            {
                if (i % 500 == 0 && EditorUtility.DisplayCancelableProgressBar("Sepish", entries[i].name, (float)i / entries.Count))
                {
                    EditorUtility.ClearProgressBar();
                    Debug.LogWarning("Sepish to'xtatildi, fayl yozilmadi");
                    return;
                }
                var L = LayoutGen.Make(entries[i].id, entries[i].size);
                LayoutGen.Write(w, L);
                counts[L.size]++;
                slots += L.slots.Count;
            }
            EditorUtility.ClearProgressBar();
            File.WriteAllBytes(OutPath, ms.ToArray());
            Debug.Log("Sepildi: " + entries.Count + " ta (qishloq " + counts[0] + ", shaharcha " + counts[1] + ", shahar " + counts[2] +
                      ", yirik " + counts[3] + "), uchastkalar jami " + slots + ", fayl " + (ms.Length / 1024) + " KB");
        }
        AssetDatabase.ImportAsset(OutPath);
    }
}