using System;
using System.Collections.Generic;

// ===== Shaharlar tizimi: sepish =====
// Shahar raqamidan (seed) yo'llar, binolar, mashinalar va bezaklarni joylaydi.
// Bitta shahar har safar bir xil chiqadi. Unity obyektlariga tegmaydi, shuning uchun alohida oqimda ishlaydi.
// O'lchov: metr. x o'ngga, y shimolga (yer tekisligida). Ekranda y * Sin33 bo'lib ko'rinadi.
public struct CityPt
{
    public float x, y;
    public CityPt(float x, float y) { this.x = x; this.y = y; }
}

public class CityStreet { public List<CityPt> pts; public float w; public bool Dirt { get { return w < 4f; } } }

public class CityItem
{
    public string key;      // rasm nomi (CityAtlas)
    public string id;       // bino yoki mashina nomi
    public int variant, dir;
    public float x, y, scale = 1f;
}

public class CityPlan
{
    public int size;
    public float R, RY;     // shahar radiusi: x va y bo'yicha (yerda)
    public string mode;
    public readonly List<CityStreet> roads = new List<CityStreet>();
    public readonly List<CityItem> buildings = new List<CityItem>();
    public readonly List<CityItem> cars = new List<CityItem>();
    public readonly List<CityItem> decor = new List<CityItem>();
    public int gw, gh;      // yo'lgacha masofa xaritasi: 1 katak = 1 metr
    public byte[] road;     // 2 baytdan: masofa (-5..8 metr), tuproq yo'l belgisi
    public readonly List<string> missed = new List<string>();
}

public class CityScatter
{
    public const float Sin33 = 0.544639f;
    public const float DistMin = -5f, DistSpan = 13f;

    class Cfg { public float R; public int n, nb, cars; public string[] modes; }
    static readonly Cfg[] Sizes =
    {
        new Cfg { R = 66f, n = 30, nb = 0, cars = 3, modes = new[] { "sparse" } },
        new Cfg { R = 105f, n = 52, nb = 2, cars = 8, modes = new[] { "organic", "organic", "organic", "sparse", "sparse" } },
        new Cfg { R = 150f, n = 84, nb = 4, cars = 14, modes = new[] { "organic", "organic", "organic", "organic", "organic", "sparse", "sparse", "sparse", "grid", "grid" } },
        new Cfg { R = 200f, n = 125, nb = 8, cars = 24, modes = new[] { "organic", "organic", "organic", "organic", "organic", "grid", "grid", "grid", "sparse", "sparse" } }
    };
    static readonly HashSet<string> Tall = new HashSet<string>
    {
        "block_b", "apartment6_2", "apartment3_2", "multi_a", "multi_b", "ruin_a", "ruin_b", "office", "unfinished",
        "burned_a", "polyclinic", "cinema", "library2", "car_dealer", "restaurant2"
    };
    static readonly string[] CarIds = { "car_sedan", "car_pickup", "car_minibus", "car_truck", "car_bus" };
    static readonly float[] CarW = { 45f, 22f, 15f, 11f, 7f };
    static readonly int[] CarVariants = { 5, 3, 3, 2, 2 };

    public static float RadiusM(int size) { return Sizes[Math.Max(0, Math.Min(3, size))].R; }

    // ---------- tasodif (hamma qurilmada bir xil) ----------
    uint st;
    float F() { st ^= st << 13; st ^= st >> 17; st ^= st << 5; return (st >> 8) / 16777216f; }
    float U(float a, float b) { return a + (b - a) * F(); }
    int I(int n) { return Math.Min(n - 1, (int)(F() * n)); }
    float Sign() { return F() < 0.5f ? -1f : 1f; }
    float Gauss(float s)
    {
        double u = Math.Max(1e-7, F()), v = F();
        return (float)(Math.Sqrt(-2.0 * Math.Log(u)) * Math.Cos(2.0 * Math.PI * v)) * s;
    }
    static float Sin(float a) { return (float)Math.Sin(a); }
    static float Cos(float a) { return (float)Math.Cos(a); }
    static float Hyp(float x, float y) { return (float)Math.Sqrt(x * x + y * y); }

    readonly Dictionary<string, CityArt> art;
    readonly List<CityMix> mix;
    readonly CityPlan P = new CityPlan();
    readonly Cfg cfg;
    readonly float R, RY;
    readonly int size;

    readonly List<CityPt[]> foot = new List<CityPt[]>();     // binolar asosi
    readonly List<int> cellsOf = new List<int>();            // har bir binoning ko'rinadigan kataklari soni
    readonly int G;
    readonly short[] occ;                                    // ekrandagi band kataklar (1 metr)
    float[] dist;

    CityScatter(int size, uint seed, Dictionary<string, CityArt> art, List<CityMix> mix, string mode)
    {
        this.size = Math.Max(0, Math.Min(3, size));
        this.art = art;
        this.mix = mix;
        cfg = Sizes[this.size];
        R = cfg.R;
        RY = R / Sin33;
        st = seed * 2654435761u ^ 0x9E3779B9u;
        if (st == 0) st = 1;
        for (int i = 0; i < 8; i++) F();
        G = (int)(2.2f * R);
        occ = new short[G * G];
        P.size = this.size;
        P.R = R;
        P.RY = RY;
        P.mode = mode ?? cfg.modes[I(cfg.modes.Length)];
    }

    public static CityPlan Make(int size, uint seed, Dictionary<string, CityArt> art, List<CityMix> mix, string mode = null)
    {
        var s = new CityScatter(size, seed, art, mix, mode);
        s.MainRoad();
        s.Complexes();
        s.Streets();
        s.Distances();
        s.Fill();
        s.Cars();
        s.Decor();
        s.Grow();
        return s.P;
    }

    // ---------- shakllar ----------
    float Ell(CityPt p) { return Hyp(p.x / R, p.y / RY); }

    static CityPt[] Corners(CityArt m, float x, float y, float g)
    {
        float c = Cos(m.ang), s = Sin(m.ang), x0 = m.x0 - g, x1 = m.x1 + g, y0 = m.y0 - g, y1 = m.y1 + g;
        return new[]
        {
            new CityPt(x + x0 * c - y0 * s, y + x0 * s + y0 * c), new CityPt(x + x1 * c - y0 * s, y + x1 * s + y0 * c),
            new CityPt(x + x1 * c - y1 * s, y + x1 * s + y1 * c), new CityPt(x + x0 * c - y1 * s, y + x0 * s + y1 * c)
        };
    }

    static CityPt[] Box(CityPt p, float h)
    {
        return new[] { new CityPt(p.x - h, p.y - h), new CityPt(p.x + h, p.y - h), new CityPt(p.x + h, p.y + h), new CityPt(p.x - h, p.y + h) };
    }

    static bool Axis(CityPt[] A, CityPt[] B, CityPt[] Q)
    {
        for (int i = 0; i < 2; i++)
        {
            float ex = Q[i + 1].x - Q[i].x, ey = Q[i + 1].y - Q[i].y;
            float a0 = float.MaxValue, a1 = float.MinValue, b0 = float.MaxValue, b1 = float.MinValue;
            for (int k = 0; k < 4; k++)
            {
                float a = A[k].x * ex + A[k].y * ey, b = B[k].x * ex + B[k].y * ey;
                if (a < a0) a0 = a; if (a > a1) a1 = a;
                if (b < b0) b0 = b; if (b > b1) b1 = b;
            }
            if (a1 < b0 || b1 < a0) return false;
        }
        return true;
    }
    static bool Hit(CityPt[] A, CityPt[] B) { return Axis(A, B, A) && Axis(A, B, B); }
    bool HitFoot(CityPt[] A) { foreach (var f in foot) if (Hit(A, f)) return true; return false; }

    // ---------- yo'llar ----------
    List<CityPt> Curve(CityPt p, float a, float len, float wob)
    {
        var o = new List<CityPt> { p };
        float d = 0f;
        for (int i = 0; i < (int)(len / 6f); i++)
        {
            d = d * 0.8f + Gauss(wob);
            a += d;
            p = new CityPt(p.x + Cos(a) * 6f, p.y + Sin(a) * 6f);
            o.Add(p);
            if (Ell(p) > 1.12f) break;
        }
        return o;
    }

    void MainRoad()
    {
        float a = U(0.45f, 1.1f) * Sign();
        var c = new CityPt(U(-0.12f, 0.12f) * R, U(-0.12f, 0.12f) * RY);
        if (P.mode == "grid") return;
        var l = Curve(c, a, 900f, 0.03f);
        l.Reverse();
        var l2 = Curve(c, a + (float)Math.PI, 900f, 0.03f);
        l2.RemoveAt(0);
        l.AddRange(l2);
        P.roads.Add(new CityStreet { pts = l, w = size == 0 ? 6f : 8.5f });
    }

    static float Area(CityArt m) { return m.rect.width * m.rect.height; }

    // yirik binolar: asosiy yo'l yaqinida, bir-biridan uzoqroq
    void Complexes()
    {
        var all = new List<string>();
        foreach (var m in mix) if (m.complex && m.w[size] > 0f && art.ContainsKey("cmp_" + m.id)) all.Add(m.id);
        var pick = new List<string>();
        while (pick.Count < cfg.nb && all.Count > 0) { int i = I(all.Count); pick.Add(all[i]); all.RemoveAt(i); }
        pick.Sort((p, q) => { int c = Area(art["cmp_" + q]).CompareTo(Area(art["cmp_" + p])); return c != 0 ? c : string.CompareOrdinal(p, q); });
        foreach (var t in pick)
        {
            var m = art["cmp_" + t];
            float best = float.MaxValue, bx = 0f, by = 0f;
            for (int k = 0; k < 2500 && !(k > 900 && best < float.MaxValue); k++)
            {
                float q = (float)Math.Sqrt(F()) * 0.8f, th = U(0f, 6.2832f), x = R * q * Cos(th), y = RY * q * Sin(th);
                var C = Corners(m, x, y, 4f);
                bool ok = true;
                foreach (var p in C) if (Ell(p) > 0.95f) { ok = false; break; }
                if (!ok || HitFoot(C)) continue;
                float d = 0f;
                if (P.roads.Count > 0)
                {
                    var l = P.roads[0].pts;
                    d = float.MaxValue;
                    float reach = Hyp(m.x1 - m.x0, m.y1 - m.y0) * 0.5f + 20f;
                    for (int i = 0; i < l.Count && ok; i++)
                    {
                        float dd = Hyp(x - l[i].x, y - l[i].y);
                        d = Math.Min(d, dd);
                        if (i % 2 == 0 && dd < reach && Hit(C, Box(l[i], 7f))) ok = false;
                    }
                }
                if (!ok) continue;
                float near = 0f;
                foreach (var b in P.buildings) near = Math.Max(near, 170f - Hyp(x - b.x, (y - b.y) * 0.8f));
                float cost = d * 0.7f + near * 0.6f + F() * 30f;
                if (cost < best) { best = cost; bx = x; by = y; }
            }
            if (best == float.MaxValue || !Put("cmp_" + t, t, bx, by, true, 0f, 1f)) P.missed.Add(t);
        }
    }

    void Streets()
    {
        if (P.mode == "grid")
        {
            const float q = 0.70710678f;
            for (int s = 0; s < 2; s++)
            {
                float dx = q, dy = s == 0 ? q : -q, o = -RY * 1.2f + U(0f, 30f);
                for (int k = 0; o < RY * 1.2f; k++)
                {
                    float nx = -dy, ny = dx, a0 = -900f, a1 = 900f;
                    if (F() >= 0.6f) { if (F() < 0.5f) a1 = U(-20f, 70f); else a0 = U(-70f, 20f); }
                    var l = new List<CityPt>();
                    for (float t = a0; t < a1; t += 6f)
                    {
                        var p = new CityPt(nx * o + dx * t, ny * o + dy * t);
                        if (Ell(p) < 1.12f) l.Add(p);
                    }
                    if (l.Count > 4) P.roads.Add(new CityStreet { pts = l, w = k % 2 == 0 ? 7.5f : 5.5f });
                    o += U(66f, 96f);
                }
            }
        }
        else
        {
            float mx = P.mode == "sparse" ? 0.035f * R + 1f : 0.085f * R;
            for (int t = 0; P.roads.Count < mx && t < 700; t++)
            {
                var src = P.roads[I(Math.Min(5, P.roads.Count))].pts;
                if (src.Count < 6) continue;
                int i = 2 + I(src.Count - 4);
                var p = src[i];
                if (Ell(p) > 0.85f) continue;
                float a = (float)Math.Atan2(src[i + 1].y - src[i - 1].y, src[i + 1].x - src[i - 1].x) + Sign() * U(1.1f, 2f);
                var c = Curve(p, a, U(110f, R * 2.6f), 0.032f);
                int end = c.Count;
                for (int j = 1; j < c.Count && end == c.Count; j++)
                {
                    float lim = j > 10 ? 30f : 20f;
                    if (j >= 8)
                        foreach (var r in P.roads)
                        {
                            foreach (var z in r.pts) if (Math.Abs(z.x - c[j].x) < lim && Hyp(c[j].x - z.x, c[j].y - z.y) < lim) { end = j; break; }
                            if (end < c.Count) break;
                        }
                    if (end == c.Count && HitFoot(Box(c[j], 5f))) end = j;
                }
                if (end < 11) continue;
                if (end < c.Count) c.RemoveRange(end, c.Count - end);
                P.roads.Add(new CityStreet { pts = c, w = P.roads.Count < Math.Max(4f, mx * 0.6f) ? 6f : 3.6f });
            }
        }

        // silliqlash va majmualar joyidan kesib tashlash
        var res = new List<CityStreet>();
        foreach (var r in P.roads)
        {
            var l = r.pts;
            for (int pass = 0; pass < 2; pass++)
            {
                var n = new List<CityPt> { l[0] };
                for (int i = 0; i + 1 < l.Count; i++)
                {
                    CityPt a = l[i], b = l[i + 1];
                    n.Add(new CityPt((a.x * 3f + b.x) / 4f, (a.y * 3f + b.y) / 4f));
                    n.Add(new CityPt((a.x + b.x * 3f) / 4f, (a.y + b.y * 3f) / 4f));
                }
                n.Add(l[l.Count - 1]);
                l = n;
            }
            var cur = new List<CityPt>();
            for (int i = 0; i <= l.Count; i++)
            {
                if (i == l.Count || HitFoot(Box(l[i], r.w * 0.5f + 2f)))
                {
                    if (cur.Count > 12) res.Add(new CityStreet { pts = cur, w = r.w });
                    cur = new List<CityPt>();
                }
                else cur.Add(l[i]);
            }
        }
        P.roads.Clear();
        P.roads.AddRange(res);
    }

    // har bir metrda eng yaqin yo'l chetigacha masofa (yo'l ichida manfiy)
    void Distances()
    {
        int W = P.gw = (int)(2.2f * R), H = P.gh = (int)(2.2f * RY);
        dist = new float[W * H];
        P.road = new byte[W * H * 2];
        for (int i = 0; i < dist.Length; i++) dist[i] = DistMin + DistSpan;
        foreach (var r in P.roads)
            for (int k = 0; k + 1 < r.pts.Count; k++)
            {
                CityPt a = r.pts[k], b = r.pts[k + 1];
                float ax = a.x + 1.1f * R, ay = a.y + 1.1f * RY, bx = b.x + 1.1f * R, by = b.y + 1.1f * RY, reach = r.w * 0.5f + 8f;
                int x0 = Math.Max(0, (int)(Math.Min(ax, bx) - reach)), x1 = Math.Min(W - 1, (int)(Math.Max(ax, bx) + reach));
                int y0 = Math.Max(0, (int)(Math.Min(ay, by) - reach)), y1 = Math.Min(H - 1, (int)(Math.Max(ay, by) + reach));
                float dx = bx - ax, dy = by - ay, q = 1f / Math.Max(1e-6f, dx * dx + dy * dy);
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                    {
                        float px = x + 0.5f - ax, py = y + 0.5f - ay, t = (px * dx + py * dy) * q;
                        t = t < 0f ? 0f : t > 1f ? 1f : t;
                        px -= dx * t;
                        py -= dy * t;
                        float d = Hyp(px, py) - r.w * 0.5f;
                        int i = y * W + x;
                        if (d >= dist[i]) continue;
                        dist[i] = d;
                        P.road[i * 2 + 1] = r.Dirt ? (byte)255 : (byte)0;
                    }
            }
        for (int i = 0; i < dist.Length; i++)
            P.road[i * 2] = (byte)Math.Max(0f, Math.Min(255f, (dist[i] - DistMin) / DistSpan * 255f + 0.5f));
    }

    float RoadDist(float x, float y)
    {
        float fx = x + 1.1f * R - 0.5f, fy = y + 1.1f * RY - 0.5f;
        int i = (int)Math.Floor(fx), j = (int)Math.Floor(fy);
        if (i < 0 || j < 0 || i + 1 >= P.gw || j + 1 >= P.gh) return -9f;
        fx -= i;
        fy -= j;
        int k = j * P.gw + i;
        return (dist[k] * (1f - fx) + dist[k + 1] * fx) * (1f - fy) + (dist[k + P.gw] * (1f - fx) + dist[k + P.gw + 1] * fx) * fy;
    }

    // ---------- binolar ----------
    bool Put(string key, string id, float x, float y, bool force, float gap, float lim)
    {
        CityArt m;
        if (!art.TryGetValue(key, out m)) return false;
        if (!force)
        {
            var C = Corners(m, x, y, gap);
            for (int i = 0; i < 4; i++)
            {
                CityPt a = C[i], b = C[(i + 1) % 4];
                for (int t = 0; t < 7; t++)
                {
                    var p = new CityPt(a.x + (b.x - a.x) * t / 7f, a.y + (b.y - a.y) * t / 7f);
                    if (Ell(p) > 0.97f || RoadDist(p.x, p.y) < 0.6f) return false;
                }
            }
            if (RoadDist(x, y) < 1f || HitFoot(C)) return false;
        }
        int ox = (int)Math.Round(x + G * 0.5f) - m.mpx, oy = (int)Math.Round(-y * Sin33 + G * 0.5f) - m.mpy;
        if (ox < 0 || oy < 0 || ox + m.mw > G || oy + m.mh > G) return false;
        int hid = 0;
        float rl = R * 0.985f;
        var seen = new Dictionary<int, int>();
        foreach (int c in m.mask)
        {
            int cx = ox + c % m.mw, cy = oy + c / m.mw;
            if (!force && Hyp(cx - G * 0.5f, cy - G * 0.5f) > rl) return false;
            int o = occ[cy * G + cx];
            if (o == 0) continue;
            hid++;
            int v;
            seen.TryGetValue(o, out v);
            seen[o] = v + 1;
        }
        if (hid > lim * m.mask.Length) return false;
        foreach (var kv in seen) if (kv.Value > lim * cellsOf[kv.Key - 1]) return false;
        P.buildings.Add(new CityItem { key = key, id = id, x = x, y = y });
        foot.Add(Corners(m, x, y, 0f));
        cellsOf.Add(m.mask.Length);
        short n = (short)P.buildings.Count;
        foreach (int c in m.mask)
        {
            int i = (oy + c / m.mw) * G + ox + c % m.mw;
            if (occ[i] == 0) occ[i] = n;
        }
        return true;
    }

    // yo'l yo'nalishiga mos tomoni bilan
    string Side(string t, float a) { return "bld_" + t + ((Sin(2f * a) > 0f) == (F() < 0.85f) ? "_a" : "_b"); }

    struct Spot { public CityPt p; public float a, side, w, k; }

    void Fill()
    {
        var cand = new List<Spot>();
        foreach (var r in P.roads)
            for (int i = 2; i < r.pts.Count - 2; i += 2)
            {
                if (Ell(r.pts[i]) >= 0.98f) continue;
                float a = (float)Math.Atan2(r.pts[i + 2].y - r.pts[i - 2].y, r.pts[i + 2].x - r.pts[i - 2].x);
                cand.Add(new Spot { p = r.pts[i], a = a, side = 1f, w = r.w });
                cand.Add(new Spot { p = r.pts[i], a = a, side = -1f, w = r.w });
            }

        bool bigFuel = false;
        foreach (var b in P.buildings) if (b.id == "gas_big") bigFuel = true;
        var list = new List<KeyValuePair<string, float>>();
        var few = new HashSet<string>();
        foreach (var m in mix)
        {
            float w = m.w[size];
            if (m.complex || w <= 0f || !art.ContainsKey("bld_" + m.id + "_a")) continue;
            if (w < 5f) few.Add(m.id);
            int n = w < 1f ? (F() < w ? 1 : 0) : Math.Max(m.must ? 1 : 0, (int)Math.Round(w * U(0.6f, 1.4f)));
            if (m.id == "gas_small" && bigFuel) n = 0;
            float area = Area(art["bld_" + m.id + "_a"]);
            // zarur binolar (dorixona, oziq-ovqat, yoqilg'i) birinchi bo'lib joy oladi
            for (int i = 0; i < n; i++) list.Add(new KeyValuePair<string, float>(m.id, area * U(0.8f, 1.2f) + (m.must && i == 0 ? 1e9f : 0f)));
        }
        list.Sort((p, q) => { int c = q.Value.CompareTo(p.Value); return c != 0 ? c : string.CompareOrdinal(p.Key, q.Key); });

        var pick = new List<Spot>();
        foreach (var kv in list)
        {
            if (P.buildings.Count >= cfg.n + 12) break;
            string t = kv.Key;
            float cen = Tall.Contains(t) ? 0.9f : few.Contains(t) ? 0.1f : -0.5f;
            pick.Clear();
            for (int i = 0; i < 160 && cand.Count > 0; i++)
            {
                var c = cand[I(cand.Count)];
                c.k = F() + cen * Ell(c.p);
                pick.Add(c);
            }
            pick.Sort((p, q) => p.k.CompareTo(q.k));
            bool ok = false;
            for (int i = 0; i < pick.Count && i < 130 && !ok; i++)
            {
                var c = pick[i];
                string key = Side(t, c.a);
                var m = art[key];
                float o = c.w * 0.5f + (m.y1 - m.y0) * 0.5f * U(1f, 1.25f) + U(2f, 6f);
                ok = Put(key, t, c.p.x - Sin(c.a) * o * c.side, c.p.y + Cos(c.a) * o * c.side, false, U(3f, 5.5f), 0.03f);
            }
            for (int i = 0; i < 120 && !ok; i++) ok = PutRandom(t, U(3f, 6f));
            if (!ok) P.missed.Add(t);
        }
        for (int k = 0; k < 1500 && P.buildings.Count < cfg.n; k++) PutRandom(F() < 0.5f ? "yard_house" : "brick_house2", U(4f, 8f));
    }

    bool PutRandom(string t, float gap)
    {
        float q = (float)Math.Sqrt(F()) * 0.93f, th = U(0f, 6.2832f);
        return Put(Side(t, U(0f, 3f)), t, R * q * Cos(th), RY * q * Sin(th), false, gap, 0.03f);
    }

    // ---------- mashinalar: ko'chada va yo'l chetida ----------
    void Cars()
    {
        var good = new List<CityStreet>();
        foreach (var r in P.roads) if (!r.Dirt && r.pts.Count > 24) good.Add(r);
        if (good.Count == 0) return;
        int want = Math.Max(1, (int)Math.Round(cfg.cars * U(0.6f, 1.4f)));
        var boxes = new List<CityPt[]>();
        for (int t = 0; t < want * 30 && P.cars.Count < want; t++)
        {
            float s = U(0f, 100f);
            int c = 0;
            while (c < CarW.Length - 1 && s >= CarW[c]) s -= CarW[c++];
            int v = I(CarVariants[c]);
            var road = good[I(good.Count)];
            int i = 8 + I(road.pts.Count - 16);
            CityPt p = road.pts[i], n = road.pts[i + 1];
            float a = (float)Math.Atan2(n.y - p.y, n.x - p.x), lane = road.w * 0.25f;
            if (F() < 0.5f) a += (float)Math.PI;
            bool parked = F() < 0.3f;
            if (parked) lane = road.w * 0.5f + 2.2f;
            float x = p.x + Sin(a) * lane, y = p.y - Cos(a) * lane;
            int dir = (int)Math.Round((a + Gauss(0.25f)) / (Math.PI / 4.0)) & 7;
            string key = CarIds[c] + "_" + v + "_n" + dir;
            CityArt m;
            if (!art.TryGetValue(key, out m) || Ell(new CityPt(x, y)) > 0.93f) continue;
            var C = Corners(m, x, y, 0.6f);
            if (HitFoot(C)) continue;
            bool ok = true;
            foreach (var b in boxes) if (Hit(b, C)) { ok = false; break; }
            // bino orqasida qolib ketmasin
            for (int dy = -1; dy <= 2 && ok; dy++)
                for (int dx = -2; dx <= 2; dx++)
                {
                    int cx = (int)(x + G * 0.5f) + dx, cy = (int)(-y * Sin33 + G * 0.5f) - dy;
                    if (cx < 0 || cy < 0 || cx >= G || cy >= G || occ[cy * G + cx] != 0) { ok = false; break; }
                }
            if (!ok) continue;
            boxes.Add(Corners(m, x, y, 1.2f));
            P.cars.Add(new CityItem { key = key, id = CarIds[c], variant = v, dir = dir, x = x, y = y });
        }
        foot.AddRange(boxes);
    }

    // mashinalar telefonda ko'rinarli bo'lishi uchun haqiqiysidan kattaroq chiziladi (faqat rasmi: joylari o'zgarmaydi).
    // Bino yoki boshqa mashinaga tegib qoladigan bo'lsa, sig'gunicha kichrayadi
    static readonly float[] CarGrow = { 1.85f, 1.75f, 1.75f, 1.5f, 1.35f };     // sedan, pikap, mikroavtobus, yuk, avtobus

    static CityPt[] Scaled(CityArt m, CityItem it, float k)
    {
        var c = Corners(m, 0f, 0f, 0f);
        for (int i = 0; i < 4; i++) c[i] = new CityPt(it.x + c[i].x * k, it.y + c[i].y * k);
        return c;
    }

    void Grow()
    {
        var walls = new List<CityPt[]>();
        CityArt m;
        foreach (var b in P.buildings) if (art.TryGetValue(b.key, out m)) walls.Add(Corners(m, b.x, b.y, 0f));
        foreach (var it in P.cars)
        {
            m = art[it.key];
            float k = CarGrow[Math.Max(0, Array.IndexOf(CarIds, it.id))];
            for (; k > 1f; k -= 0.05f)
            {
                var C = Scaled(m, it, k);
                bool ok = true;
                foreach (var w in walls) if (Hit(w, C)) { ok = false; break; }
                for (int i = 0; i < P.cars.Count && ok; i++)
                {
                    var o = P.cars[i];
                    if (o != it && Hit(Scaled(art[o.key], o, o.scale), C)) ok = false;
                }
                if (ok) break;
            }
            it.scale = Math.Max(1f, k);
        }
    }

    // ---------- bezaklar ----------
    bool Free(float x, float y, float g)
    {
        var p = new CityPt(x, y);
        return RoadDist(x, y) >= g && Ell(p) <= 0.97f && !HitFoot(Box(p, g));
    }

    void Sow(string k, int kinds, float count, float g, bool vary)
    {
        for (int i = 0; i < (int)count; i++)
        {
            float q = (float)Math.Sqrt(F()) * 0.96f, th = U(0f, 6.2832f), x = R * q * Cos(th), y = RY * q * Sin(th);
            int v = I(kinds);
            float sc = vary ? U(0.8f, 1.15f) : 1f;
            if (Free(x, y, g)) P.decor.Add(new CityItem { key = "dec_" + k + v, id = k, x = x, y = y, scale = sc });
        }
    }

    void Decor()
    {
        float A = R * R * 3.14f / Sin33;
        Sow("tree", 6, A / 900f, 1.5f, true);
        Sow("bush", 4, A / 330f, 0.8f, true);
        Sow("grass", 4, A / 60f, 0.4f, true);
        Sow("rubble", 3, A / 2600f, 1f, false);
        Sow("junk", 4, A / 3200f, 1.2f, false);
        Sow("stump", 1, A / 6000f, 1.5f, false);
        foreach (var r in P.roads)
        {
            if (r.w < 5f) continue;
            for (int i = 8; i < r.pts.Count - 8; i += 56)
            {
                CityPt p = r.pts[i], n = r.pts[i + 1];
                float a = (float)Math.Atan2(n.y - p.y, n.x - p.x), sd = i / 56 % 2 == 1 ? 1f : -1f;
                float x = p.x - Sin(a) * (r.w * 0.5f + 1.2f) * sd, y = p.y + Cos(a) * (r.w * 0.5f + 1.2f) * sd;
                int v = I(2);
                if (Free(x, y, 0.5f) && F() < 0.75f)
                    P.decor.Add(new CityItem { key = (r.w > 6f ? "dec_lamp" : "dec_pole") + v, id = r.w > 6f ? "lamp" : "pole", x = x, y = y });
            }
        }
    }
}
