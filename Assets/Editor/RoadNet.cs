using System;
using System.Collections.Generic;

// Yo'llar tarmog'ini quradi (Tools → Build Roads chaqiradi).
// Yo'llar bir-birini kesib o'tmaydi: uchrashsa qo'shiladi. Natija: chorrahalar orasidagi silliq chiziqlar.
public class RoadNet
{
    public struct P { public double x, y; public P(double a, double b) { x = a; y = b; } }
    public class City { public double lat, lon, radiusKm; public int cell; public P pos; }
    class Link { public int a, b; public List<P> pts; public bool dead; public List<P> flat; }

    public const int Neighbors = 3;         // har bir shahar eng yaqin nechta shahar bilan bog'lanadi
    public const double MaxKm = 700;        // bundan uzoq shaharlar to'g'ridan-to'g'ri bog'lanmaydi
    public const double MaxDetour = 2.2;    // yo'l to'g'ri masofadan shuncha marta uzun bo'lsa, qurilmaydi
    const int Margin = 110;                 // qidiruv maydonining zaxirasi (katak)
    static readonly int[] DX = { 1, 1, 0, -1, -1, -1, 0, 1 }, DY = { 0, 1, 1, 1, 0, -1, -1, -1 };

    readonly int W, H;
    readonly float[] cost;                  // manfiy = suv
    readonly byte[] mask, near, town;
    readonly float[] g;
    readonly int[] from, stamp, closed;
    int run;
    public Action<float> Progress;
    public string Report = "";

    public RoadNet(int w, int h, float[] cost)
    {
        W = w; H = h; this.cost = cost;
        int n = w * h;
        mask = new byte[n]; near = new byte[n]; town = new byte[n];
        g = new float[n]; from = new int[n]; stamp = new int[n]; closed = new int[n];
    }

    double LatOf(double y) { return y / H * 180.0 - 90.0; }
    double LonOf(double x) { return x / W * 360.0 - 180.0; }
    double KmX(double y) { return 360.0 / W * 111.0 * Math.Max(0.15, Math.Cos(LatOf(y) * Math.PI / 180.0)); }
    double KmY { get { return 180.0 / H * 111.0; } }
    bool Land(P p)
    {
        int x = (int)Math.Floor(p.x), y = (int)Math.Floor(p.y);
        return x >= 0 && y >= 0 && x < W && y < H && cost[y * W + x] >= 0f;
    }

    static double Km(City a, City b)
    {
        double cl = Math.Cos((a.lat + b.lat) * 0.5 * Math.PI / 180.0);
        double dx = (a.lon - b.lon) * cl * 111.0, dy = (a.lat - b.lat) * 111.0;
        return Math.Sqrt(dx * dx + dy * dy);
    }

    // qaytadi: har bir yo'l — (lat, lon) nuqtalar
    public List<List<P>> Build(List<City> all)
    {
        var cities = new List<City>();
        var used = new HashSet<int>();
        foreach (var c in all)
        {
            c.pos = new P((c.lon + 180.0) / 360.0 * W, (c.lat + 90.0) / 180.0 * H);
            int cell = Snap(c.pos);
            if (cell < 0 || !used.Add(cell)) continue;
            c.cell = cell;
            cities.Add(c);
        }
        foreach (var c in cities)       // shahar ichida yo'llar bemalol yaqinlashadi
        {
            int cx = c.cell % W, cy = c.cell / W;
            double r = c.radiusKm + 14.0;
            int ry = (int)(r / KmY) + 1, rx = (int)(r / KmX(cy)) + 1;
            for (int y = Math.Max(0, cy - ry); y <= Math.Min(H - 1, cy + ry); y++)
                for (int x = Math.Max(0, cx - rx); x <= Math.Min(W - 1, cx + rx); x++)
                {
                    double dx = (x - cx) * KmX(cy), dy = (y - cy) * KmY;
                    if (dx * dx + dy * dy <= r * r) town[y * W + x] = 1;
                }
        }

        var edges = Pairs(cities);
        var adj = new List<List<KeyValuePair<int, double>>>();
        foreach (var c in cities) adj.Add(new List<KeyValuePair<int, double>>());
        int ok = 0, fail = 0, skip = 0;
        for (int e = 0; e < edges.Count; e++)
        {
            if (Progress != null && e % 50 == 0) Progress(e / (float)edges.Count);
            int a = edges[e].Item1, b = edges[e].Item2;
            double km = edges[e].Item3;
            if (Connected(adj, a, b, km * 1.35 + 20.0)) { skip++; continue; }
            var path = Find(cities[a].cell, cities[b].cell);
            double pk = path != null ? PathKm(path) : 0;
            if (path == null || pk > km * MaxDetour + 30.0) { fail++; continue; }
            adj[a].Add(new KeyValuePair<int, double>(b, pk));
            adj[b].Add(new KeyValuePair<int, double>(a, pk));
            Mark(path);
            ok++;
        }
        Report = "yo'l " + ok + ", bo'lmadi " + fail + ", ortiqcha " + skip;
        return Trace(cities);
    }

    int Snap(P p)
    {
        int x = Math.Max(0, Math.Min(W - 1, (int)p.x)), y = Math.Max(0, Math.Min(H - 1, (int)p.y));
        for (int r = 0; r <= 9; r++)
        {
            int best = -1; double bd = 1e9;
            for (int dy = -r; dy <= r; dy++)
                for (int dx = -r; dx <= r; dx++)
                {
                    if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != r) continue;
                    int nx = x + dx, ny = y + dy;
                    if (nx < 1 || ny < 1 || nx >= W - 1 || ny >= H - 1 || cost[ny * W + nx] < 0f) continue;
                    double d = dx * dx + dy * dy;
                    if (d < bd) { bd = d; best = ny * W + nx; }
                }
            if (best >= 0) return best;
        }
        return -1;
    }

    List<Tuple<int, int, double>> Pairs(List<City> c)
    {
        var buckets = new Dictionary<int, List<int>>();
        for (int i = 0; i < c.Count; i++)
        {
            int k = Key(c[i].lat, c[i].lon);
            List<int> l;
            if (!buckets.TryGetValue(k, out l)) buckets[k] = l = new List<int>();
            l.Add(i);
        }
        var res = new List<Tuple<int, int, double>>();
        var seen = new HashSet<long>();
        for (int i = 0; i < c.Count; i++)
        {
            var cand = new List<KeyValuePair<double, int>>();
            int by = (int)Math.Floor((c[i].lat + 90) / 2), bx = (int)Math.Floor((c[i].lon + 180) / 2);
            int ry = (int)(MaxKm / 222) + 2, rx = Math.Min(90, (int)(MaxKm / (222 * Math.Max(0.15, Math.Cos(c[i].lat * Math.PI / 180)))) + 2);
            for (int y = by - ry; y <= by + ry; y++)
                for (int x = bx - rx; x <= bx + rx; x++)
                {
                    List<int> l;
                    if (!buckets.TryGetValue(y * 1000 + x, out l)) continue;
                    foreach (int j in l)
                    {
                        if (j == i) continue;
                        double d = Km(c[i], c[j]);
                        if (d < MaxKm) cand.Add(new KeyValuePair<double, int>(d, j));
                    }
                }
            cand.Sort((p, q) => { int r = p.Key.CompareTo(q.Key); return r != 0 ? r : p.Value.CompareTo(q.Value); });
            for (int n = 0; n < Math.Min(Neighbors, cand.Count); n++)
            {
                int j = cand[n].Value;
                if (seen.Add((long)Math.Min(i, j) * 1000000 + Math.Max(i, j))) res.Add(Tuple.Create(i, j, cand[n].Key));
            }
        }
        res.Sort((p, q) => { int r = p.Item3.CompareTo(q.Item3); return r != 0 ? r : p.Item1 != q.Item1 ? p.Item1.CompareTo(q.Item1) : p.Item2.CompareTo(q.Item2); });
        return res;
    }

    static int Key(double lat, double lon) { return (int)Math.Floor((lat + 90) / 2) * 1000 + (int)Math.Floor((lon + 180) / 2); }

    static bool Connected(List<List<KeyValuePair<int, double>>> adj, int a, int b, double limit)
    {
        var dist = new Dictionary<int, double> { { a, 0 } };
        var heap = new Heap();
        heap.Push(0f, a);
        while (heap.Count > 0)
        {
            float dk; int u = heap.Pop(out dk);
            if (u == b) return true;
            if (dk > dist[u] + 0.01) continue;
            foreach (var e in adj[u])
            {
                double nd = dist[u] + e.Value, old;
                if (nd > limit || (dist.TryGetValue(e.Key, out old) && old <= nd)) continue;
                dist[e.Key] = nd;
                heap.Push((float)nd, e.Key);
            }
        }
        return false;
    }

    // tabiiy egilish uchun mayin shovqin
    static float Noise(int x, int y)
    {
        const int S = 11;
        int ix = x / S, iy = y / S;
        float fx = x % S / (float)S, fy = y % S / (float)S;
        fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
        float a = Rnd(ix, iy), b = Rnd(ix + 1, iy), c = Rnd(ix, iy + 1), d = Rnd(ix + 1, iy + 1);
        return (a + (b - a) * fx) * (1 - fy) + (c + (d - c) * fx) * fy;
    }

    static float Rnd(int x, int y)
    {
        unchecked
        {
            uint h = (uint)x * 374761393u + (uint)y * 668265263u;
            h = (h ^ (h >> 13)) * 1274126177u;
            return ((h ^ (h >> 16)) & 0xffff) / 65535f;
        }
    }

    // A*: bor yo'l bo'ylab yurish arzon, yo'lning yonidan parallel yurish qimmat, boshqa yo'lni kesib o'tish mumkin emas
    List<int> Find(int s, int t)
    {
        run++;
        int sx = s % W, sy = s / W, tx = t % W, ty = t / W;
        int x0 = Math.Max(1, Math.Min(sx, tx) - Margin), x1 = Math.Min(W - 2, Math.Max(sx, tx) + Margin);
        int y0 = Math.Max(1, Math.Min(sy, ty) - Margin), y1 = Math.Min(H - 2, Math.Max(sy, ty) + Margin);
        double ky = KmY;
        var heap = new Heap();
        g[s] = 0; from[s] = -1; stamp[s] = run;
        heap.Push(0, s);
        while (heap.Count > 0)
        {
            float k;
            int c = heap.Pop(out k);
            if (closed[c] == run) continue;
            closed[c] = run;
            if (c == t) break;
            int cx = c % W, cy = c / W;
            double kx = KmX(cy);
            float cc = cost[c];
            for (int d = 0; d < 8; d++)
            {
                int nx = cx + DX[d], ny = cy + DY[d];
                if (nx < x0 || ny < y0 || nx > x1 || ny > y1) continue;
                int n = ny * W + nx;
                if (closed[n] == run || cost[n] < 0f) continue;
                bool on = (mask[c] >> d & 1) != 0;
                if (!on && (d & 1) == 1)
                {
                    int q = cy * W + nx;                    // shu katakchaning ikkinchi diagonali band bo'lsa — kesishish
                    int od = DX[d] > 0 ? (DY[d] > 0 ? 3 : 5) : (DY[d] > 0 ? 1 : 7);
                    if ((mask[q] >> od & 1) != 0) continue;
                    if (cost[q] < 0f || cost[ny * W + cx] < 0f) continue;       // suv burchagidan sakramaydi
                }
                double dx = DX[d] * kx, dy = DY[d] * ky;
                double m = on ? 0.35 : mask[c] != 0 && mask[n] != 0 ? 4.0 : near[n] != 0 && town[n] == 0 ? 2.6 : 1.0;
                double v = Math.Sqrt(dx * dx + dy * dy) * (cc + cost[n]) * 0.5 * (0.75 + 0.9 * Noise(nx, ny)) * m;
                float ng = (float)(g[c] + v);
                if (stamp[n] == run && ng >= g[n]) continue;
                stamp[n] = run; g[n] = ng; from[n] = c;
                double hx = (tx - nx) * kx, hy = (ty - ny) * ky;
                heap.Push(ng + (float)(Math.Sqrt(hx * hx + hy * hy) * 0.25), n);
            }
        }
        if (stamp[t] != run) return null;
        var path = new List<int>();
        for (int p = t; p >= 0; p = from[p]) path.Add(p);
        path.Reverse();
        return path;
    }

    double PathKm(List<int> p)
    {
        double km = 0;
        for (int i = 1; i < p.Count; i++)
        {
            double dx = (p[i] % W - p[i - 1] % W) * KmX(p[i] / W), dy = (p[i] / W - p[i - 1] / W) * KmY;
            km += Math.Sqrt(dx * dx + dy * dy);
        }
        return km;
    }

    void Mark(List<int> p)
    {
        for (int i = 0; i < p.Count; i++)
        {
            int x = p[i] % W, y = p[i] / W;
            if (i > 0)
            {
                int dx = x - p[i - 1] % W, dy = y - p[i - 1] / W;
                for (int d = 0; d < 8; d++)
                    if (DX[d] == dx && DY[d] == dy) { mask[p[i - 1]] |= (byte)(1 << d); mask[p[i]] |= (byte)(1 << (d + 4) % 8); }
            }
            int rx = (int)Math.Round(3 * KmY / KmX(y));
            for (int yy = Math.Max(0, y - 3); yy <= Math.Min(H - 1, y + 3); yy++)
                for (int xx = Math.Max(0, x - rx); xx <= Math.Min(W - 1, x + rx); xx++) near[yy * W + xx] = 1;
        }
    }

    // ---------- tarmoqni chiziqlarga ajratish ----------

    static int Bits(byte b) { int n = 0; while (b != 0) { n += b & 1; b >>= 1; } return n; }

    List<List<P>> Trace(List<City> cities)
    {
        var cityAt = new Dictionary<int, City>();
        foreach (var c in cities) cityAt[c.cell] = c;
        var id = new Dictionary<int, int>();
        var pos = new List<P>();
        var isCity = new List<City>();
        for (int i = 0; i < mask.Length; i++)
        {
            if (mask[i] == 0 || (Bits(mask[i]) == 2 && !cityAt.ContainsKey(i))) continue;
            City c;
            cityAt.TryGetValue(i, out c);
            id[i] = pos.Count;
            pos.Add(c != null ? c.pos : new P(i % W + 0.5, i / W + 0.5));
            isCity.Add(c);
        }
        var links = new List<Link>();
        var done = new HashSet<long>();
        foreach (var kv in id)
            for (int d0 = 0; d0 < 8; d0++)
            {
                if ((mask[kv.Key] >> d0 & 1) == 0 || !done.Add((long)kv.Key * 8 + d0)) continue;
                var l = new Link { a = kv.Value, pts = new List<P>() };
                int c = kv.Key, d = d0;
                l.pts.Add(new P(c % W + 0.5, c / W + 0.5));
                while (true)
                {
                    c += DY[d] * W + DX[d];
                    l.pts.Add(new P(c % W + 0.5, c / W + 0.5));
                    int back = (d + 4) % 8, end;
                    if (id.TryGetValue(c, out end)) { l.b = end; done.Add((long)c * 8 + back); break; }
                    for (int k = 0; k < 8; k++) if (k != back && (mask[c] >> k & 1) != 0) { d = k; break; }
                }
                links.Add(l);
            }

        // juda yaqin chorrahalar bittaga birlashadi
        var root = new int[pos.Count];
        for (int i = 0; i < root.Length; i++) root[i] = i;
        Func<int, int> R = null;
        R = i => root[i] == i ? i : root[i] = R(root[i]);
        links.Sort((p, q) => p.pts.Count.CompareTo(q.pts.Count));
        foreach (var l in links)
        {
            int a = R(l.a), b = R(l.b);
            if (a == b || Len(l.pts) > 3.2) continue;
            if (isCity[a] != null && isCity[b] != null) continue;
            if (isCity[b] != null) { int t = a; a = b; b = t; }
            if (isCity[a] == null) { var m = new P((pos[a].x + pos[b].x) / 2, (pos[a].y + pos[b].y) / 2); if (Land(m)) pos[a] = m; }
            root[b] = a;
        }
        foreach (var l in links) { l.a = R(l.a); l.b = R(l.b); if (l.a == l.b) l.dead = true; }

        // deyarli bir xil ikkita yo'ldan biri qoladi
        var byPair = new Dictionary<long, List<Link>>();
        foreach (var l in links)
        {
            if (l.dead) continue;
            long k = (long)Math.Min(l.a, l.b) * 10000000 + Math.Max(l.a, l.b);
            List<Link> o;
            if (!byPair.TryGetValue(k, out o)) byPair[k] = o = new List<Link>();
            foreach (var x in o) if (Apart(l.pts, x.pts) < 5.0) { l.dead = true; break; }
            if (!l.dead) o.Add(l);
        }

        var live = links.FindAll(l => !l.dead);
        foreach (var l in live) Shape(l, pos, isCity, 0.8, 2);
        for (int pass = 0; pass < 4; pass++)            // silliqlash kesishtirib qo'ygan joylar asliga yaqinroq chiziladi
        {
            var bad = Crossing(live);
            Report += "; kesishish " + bad.Count;
            if (bad.Count == 0) break;
            foreach (var l in bad) Shape(l, pos, isCity, pass == 0 ? 0.4 : 0.15, pass == 0 ? 1 : 0);
        }

        var res = new List<List<P>>();
        foreach (var l in live)
        {
            var o = new List<P>();
            foreach (var p in l.flat) o.Add(new P(LatOf(p.y), LonOf(p.x)));
            res.Add(o);
        }
        return res;
    }

    static double Len(List<P> p)
    {
        double s = 0;
        for (int i = 1; i < p.Count; i++) s += Dist(p[i], p[i - 1]);
        return s;
    }

    static double Dist(P a, P b) { double x = a.x - b.x, y = a.y - b.y; return Math.Sqrt(x * x + y * y); }

    static double Apart(List<P> a, List<P> b)
    {
        double m = 0;
        foreach (var p in a) { double d = 1e9; foreach (var q in b) d = Math.Min(d, Dist(p, q)); m = Math.Max(m, d); }
        return m;
    }

    void Shape(Link l, List<P> pos, List<City> isCity, double tol, int rounds)
    {
        P a = pos[l.a], b = pos[l.b];
        double ra = isCity[l.a] != null ? Math.Max(1.6, isCity[l.a].radiusKm / KmY * 0.7) : 1.7;
        double rb = isCity[l.b] != null ? Math.Max(1.6, isCity[l.b].radiusKm / KmY * 0.7) : 1.7;
        var p = new List<P> { a };
        for (int i = 1; i < l.pts.Count - 1; i++) if (Dist(l.pts[i], a) > ra && Dist(l.pts[i], b) > rb) p.Add(l.pts[i]);
        p.Add(b);
        var q = Simplify(p, tol);
        for (int r = 0; r < rounds; r++) q = Chaikin(q);
        q = Simplify(q, 0.07);
        for (int i = 1; i < q.Count && rounds > 0; i++)          // silliq chiziq suvga chiqsa, asl holati qoladi
        {
            int n = (int)(Dist(q[i], q[i - 1]) * 3) + 1;
            for (int k = 0; k <= n; k++)
            {
                double t = k / (double)n;
                var s = new P(q[i - 1].x + (q[i].x - q[i - 1].x) * t, q[i - 1].y + (q[i].y - q[i - 1].y) * t);
                if (Land(s) || Dist(s, a) < 3 || Dist(s, b) < 3) continue;
                q = tol > 0.3 ? Simplify(Chaikin(Simplify(p, 0.25)), 0.07) : Simplify(p, 0.1);
                l.flat = q;
                return;
            }
        }
        l.flat = q;
    }

    static List<P> Chaikin(List<P> p)
    {
        if (p.Count < 3) return p;
        var r = new List<P> { p[0] };
        for (int i = 0; i + 1 < p.Count; i++)
        {
            P a = p[i], b = p[i + 1];
            if (i > 0) r.Add(new P(a.x * 0.75 + b.x * 0.25, a.y * 0.75 + b.y * 0.25));
            if (i + 2 < p.Count) r.Add(new P(a.x * 0.25 + b.x * 0.75, a.y * 0.25 + b.y * 0.75));
        }
        r.Add(p[p.Count - 1]);
        return r;
    }

    static List<P> Simplify(List<P> p, double tol)
    {
        if (p.Count < 3) return p;
        var keep = new bool[p.Count];
        keep[0] = keep[p.Count - 1] = true;
        var st = new Stack<KeyValuePair<int, int>>();
        st.Push(new KeyValuePair<int, int>(0, p.Count - 1));
        while (st.Count > 0)
        {
            var s = st.Pop();
            double best = -1; int bi = -1;
            for (int i = s.Key + 1; i < s.Value; i++)
            {
                double d = ToSeg(p[i], p[s.Key], p[s.Value]);
                if (d > best) { best = d; bi = i; }
            }
            if (best <= tol) continue;
            keep[bi] = true;
            st.Push(new KeyValuePair<int, int>(s.Key, bi));
            st.Push(new KeyValuePair<int, int>(bi, s.Value));
        }
        var r = new List<P>();
        for (int i = 0; i < p.Count; i++) if (keep[i]) r.Add(p[i]);
        return r;
    }

    static double ToSeg(P p, P a, P b)
    {
        double x = b.x - a.x, y = b.y - a.y, l = x * x + y * y;
        double t = l > 0 ? Math.Max(0, Math.Min(1, ((p.x - a.x) * x + (p.y - a.y) * y) / l)) : 0;
        return Dist(p, new P(a.x + x * t, a.y + y * t));
    }

    static double Side(P a, P b, P c) { return (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x); }

    static HashSet<Link> Crossing(List<Link> links)
    {
        var grid = new Dictionary<long, List<KeyValuePair<Link, int>>>();
        var bad = new HashSet<Link>();
        foreach (var l in links)
            for (int i = 0; i + 1 < l.flat.Count; i++)
            {
                P a = l.flat[i], b = l.flat[i + 1];
                for (int y = (int)Math.Min(a.y, b.y) / 16; y <= (int)Math.Max(a.y, b.y) / 16; y++)
                    for (int x = (int)Math.Min(a.x, b.x) / 16; x <= (int)Math.Max(a.x, b.x) / 16; x++)
                    {
                        List<KeyValuePair<Link, int>> o;
                        long k = (long)y * 100000 + x;
                        if (!grid.TryGetValue(k, out o)) grid[k] = o = new List<KeyValuePair<Link, int>>();
                        foreach (var e in o)
                        {
                            if (e.Key == l) continue;
                            P c = e.Key.flat[e.Value], d = e.Key.flat[e.Value + 1];
                            if (Side(a, b, c) * Side(a, b, d) < -1e-9 && Side(c, d, a) * Side(c, d, b) < -1e-9) { bad.Add(l); bad.Add(e.Key); }
                        }
                        o.Add(new KeyValuePair<Link, int>(l, i));
                    }
            }
        return bad;
    }

    class Heap
    {
        readonly List<float> k = new List<float>();
        readonly List<int> v = new List<int>();
        public int Count { get { return k.Count; } }
        public void Push(float key, int val)
        {
            k.Add(key); v.Add(val);
            int i = k.Count - 1;
            while (i > 0 && k[(i - 1) / 2] > k[i]) { Swap(i, (i - 1) / 2); i = (i - 1) / 2; }
        }
        public int Pop(out float key)
        {
            key = k[0];
            int res = v[0], n = k.Count - 1;
            k[0] = k[n]; v[0] = v[n];
            k.RemoveAt(n); v.RemoveAt(n);
            for (int i = 0; ; )
            {
                int l = i * 2 + 1, m = i;
                if (l < n && k[l] < k[m]) m = l;
                if (l + 1 < n && k[l + 1] < k[m]) m = l + 1;
                if (m == i) break;
                Swap(i, m);
                i = m;
            }
            return res;
        }
        void Swap(int a, int b) { float t = k[a]; k[a] = k[b]; k[b] = t; int s = v[a]; v[a] = v[b]; v[b] = s; }
    }
}
