using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

// Tools → Build Roads
// Shaharlarni (100 ming+) quruqlik bo'ylab yo'llar bilan bog'laydi → Assets/Resources/Data/roads.csv
public static class RoadBuilderTool
{
    const string PlacesPath = "Assets/Resources/Data/places.csv";
    const string SettlementsPath = "Assets/Resources/Data/settlements.csv";
    const string BiomePath = "Assets/Art/BiomeIdMap.png";
    const string OutPath = "Assets/Resources/Data/roads.csv";

    const int Neighbors = 3;        // har bir shahar eng yaqin nechta shahar bilan bog'lanadi
    const float MaxKm = 700f;       // bundan uzoq shaharlar to'g'ridan-to'g'ri bog'lanmaydi
    const float MaxDetour = 2.2f;   // yo'l to'g'ri masofadan shuncha marta uzun bo'lsa, qurilmaydi (masalan, dengiz orti)
    const int BoxMargin = 40;       // yo'l qidirish maydonining chetidan zaxira (piksel)

    struct Node { public float lat, lon; public int px, py; }

    [MenuItem("Tools/Build Roads")]
    static void Build()
    {
        var ci = CultureInfo.InvariantCulture;
        if (!File.Exists(BiomePath)) { Debug.LogError("Topilmadi: " + BiomePath); return; }

        var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        tex.LoadImage(File.ReadAllBytes(BiomePath));
        int W = tex.width, H = tex.height;
        Color32[] px = tex.GetPixels32();

        // yurish narxi: suv o'tib bo'lmaydi, tog' qimmat
        var cost = new float[W * H];
        for (int i = 0; i < px.Length; i++)
        {
            var c = px[i];
            if (c.a < 128) { cost[i] = -1f; continue; }
            int id = c.r / 16;
            float elev = c.g / 255f * 6400f;
            float k = 1f;
            if (id == 1 || elev > 2500f) k = 6f;
            else if (elev > 1800f) k = 3f;
            else if (id == 3) k = 2f;
            else if (id == 0) k = 4f;
            cost[i] = k;
        }

        // shaharlar
        var nodes = new List<Node>();
        if (File.Exists(PlacesPath))
        {
            var pl = File.ReadAllLines(PlacesPath);
            var head = pl[0].TrimStart('\uFEFF').Split(',');
            var m = new Dictionary<string, int>();
            for (int i = 0; i < head.Length; i++) m[head[i].Trim()] = i;
            for (int li = 1; li < pl.Length; li++)
            {
                var c = pl[li].Split(',');
                if (c.Length <= m["lon"] || c[m["type"]].Trim() != "city") continue;
                AddNode(nodes, float.Parse(c[m["lat"]], ci), float.Parse(c[m["lon"]], ci), W, H, cost);
            }
        }
        if (File.Exists(SettlementsPath))
        {
            var sl = File.ReadAllLines(SettlementsPath);
            for (int li = 1; li < sl.Length; li++)
            {
                var c = sl[li].Split(',');
                int size;
                if (c.Length < 6 || !int.TryParse(c[4], out size) || size < 2) continue;
                AddNode(nodes, float.Parse(c[2], ci), float.Parse(c[3], ci), W, H, cost);
            }
        }

        // har bir shaharni eng yaqin qo'shnilari bilan juftlash
        var buckets = new Dictionary<long, List<int>>();
        for (int i = 0; i < nodes.Count; i++)
        {
            long k = BKey(nodes[i].lat, nodes[i].lon);
            List<int> l;
            if (!buckets.TryGetValue(k, out l)) buckets[k] = l = new List<int>();
            l.Add(i);
        }
        var edges = new List<Vector3>();   // a, b, km
        var seen = new HashSet<long>();
        var cand = new List<KeyValuePair<float, int>>();
        for (int i = 0; i < nodes.Count; i++)
        {
            cand.Clear();
            int by = Mathf.FloorToInt((nodes[i].lat + 90f) / 2f), bx = Mathf.FloorToInt((nodes[i].lon + 180f) / 2f);
            int ry = Mathf.CeilToInt(MaxKm / 222f) + 1;
            int rx = Mathf.Min(90, Mathf.CeilToInt(MaxKm / (222f * Mathf.Max(0.15f, Mathf.Cos(nodes[i].lat * Mathf.Deg2Rad)))) + 1);
            for (int y = by - ry; y <= by + ry; y++)
                for (int x = bx - rx; x <= bx + rx; x++)
                {
                    List<int> l;
                    if (!buckets.TryGetValue((long)y * 1000 + x, out l)) continue;
                    foreach (int j in l)
                    {
                        if (j == i) continue;
                        float d = Km(nodes[i], nodes[j]);
                        if (d < MaxKm) cand.Add(new KeyValuePair<float, int>(d, j));
                    }
                }
            cand.Sort((a, b) => a.Key.CompareTo(b.Key));
            for (int n = 0; n < Mathf.Min(Neighbors, cand.Count); n++)
            {
                int j = cand[n].Value;
                long key = (long)Mathf.Min(i, j) * 1000000 + Mathf.Max(i, j);
                if (seen.Add(key)) edges.Add(new Vector3(i, j, cand[n].Key));
            }
        }
        edges.Sort((a, b) => a.z.CompareTo(b.z));   // avval qisqa yo'llar

        var onRoad = new bool[W * H];
        var adj = new List<List<KeyValuePair<int, float>>>();
        for (int i = 0; i < nodes.Count; i++) adj.Add(new List<KeyValuePair<int, float>>());
        int skipped = 0;
        var sb = new StringBuilder("a,b,points\n");
        int ok = 0, fail = 0;
        for (int e = 0; e < edges.Count; e++)
        {
            if (e % 50 == 0 && EditorUtility.DisplayCancelableProgressBar("Yo'llar", ok + " ta yo'l", (float)e / edges.Count)) break;
            int ia = (int)edges[e].x, ib = (int)edges[e].y;
            // allaqachon boshqa yo'llar orqali yaqin masofada bog'langan bo'lsa, ortiqcha yo'l qurmaymiz
            if (Connected(adj, ia, ib, edges[e].z * 1.35f + 20f)) { skipped++; continue; }
            var A = nodes[ia];
            var B = nodes[ib];
            var path = AStar(A.px, A.py, B.px, B.py, W, H, cost, onRoad);
            float pkm = path != null ? PathKm(path, W, H) : 0f;
            if (path == null || pkm > edges[e].z * MaxDetour + 30f) { fail++; continue; }
            adj[ia].Add(new KeyValuePair<int, float>(ib, pkm));
            adj[ib].Add(new KeyValuePair<int, float>(ia, pkm));
            // yo'l va uning yon-atrofini belgilaymiz: keyingi yo'llar yonma-yon emas, aynan shu yo'lga qo'shiladi
            foreach (int p in path)
            {
                int px0 = p % W, py0 = p / W;
                for (int dy = -2; dy <= 2; dy++)
                    for (int dx = -2; dx <= 2; dx++)
                    {
                        int nx = (px0 + dx + W) % W, ny = py0 + dy;
                        if (ny < 0 || ny >= H) continue;
                        onRoad[ny * W + nx] = true;
                    }
            }

            var pts = new List<Vector2>();
            foreach (int p in path) pts.Add(new Vector2(p % W, p / W));
            var simple = Simplify(pts, 0.7f);
            sb.Append((int)edges[e].x).Append(',').Append((int)edges[e].y).Append(',');
            for (int k = 0; k < simple.Count; k++)
            {
                float lon = (simple[k].x + 0.5f) / W * 360f - 180f;
                float lat = (simple[k].y + 0.5f) / H * 180f - 90f;
                if (k > 0) sb.Append(';');
                sb.Append(lat.ToString("0.###", ci)).Append(':').Append(lon.ToString("0.###", ci));
            }
            sb.Append('\n');
            ok++;
        }
        EditorUtility.ClearProgressBar();
        File.WriteAllText(OutPath, sb.ToString(), new UTF8Encoding(false));
        AssetDatabase.ImportAsset(OutPath);
        Debug.Log("Yo'llar qurildi: " + ok + " ta (" + nodes.Count + " shahar), qurib bo'lmadi: " + fail + ", ortiqcha deb o'tkazildi: " + skipped);
    }
    // a va b shaharlar mavjud yo'llar orqali limit km dan qisqa yo'l bilan bog'langanmi
    static bool Connected(List<List<KeyValuePair<int, float>>> adj, int a, int b, float limit)
    {
        var dist = new Dictionary<int, float> { { a, 0f } };
        var hk = new List<float>();
        var hv = new List<int>();
        Push(hk, hv, 0f, a);
        while (hv.Count > 0)
        {
            float dk = hk[0];
            int u = Pop(hk, hv);
            if (u == b) return true;
            float du;
            if (dist.TryGetValue(u, out du) && dk > du) continue;
            foreach (var e in adj[u])
            {
                float nd = dk + e.Value;
                if (nd > limit) continue;
                float old;
                if (dist.TryGetValue(e.Key, out old) && old <= nd) continue;
                dist[e.Key] = nd;
                Push(hk, hv, nd, e.Key);
            }
        }
        return false;
    }

    static long BKey(float lat, float lon) { return (long)Mathf.FloorToInt((lat + 90f) / 2f) * 1000 + Mathf.FloorToInt((lon + 180f) / 2f); }

    static float Km(Node a, Node b)
    {
        float cl = Mathf.Cos((a.lat + b.lat) * 0.5f * Mathf.Deg2Rad);
        float dx = (a.lon - b.lon) * cl * 111f, dy = (a.lat - b.lat) * 111f;
        return Mathf.Sqrt(dx * dx + dy * dy);
    }

    static void AddNode(List<Node> nodes, float lat, float lon, int W, int H, float[] cost)
    {
        int x = Mathf.Clamp((int)((lon + 180f) / 360f * W), 0, W - 1);
        int y = Mathf.Clamp((int)((lat + 90f) / 180f * H), 0, H - 1);
        // qirg'oqdagi shahar suvga tushsa, eng yaqin quruqlikka suramiz
        if (cost[y * W + x] < 0f)
        {
            bool found = false;
            for (int r = 1; r <= 3 && !found; r++)
                for (int dy = -r; dy <= r && !found; dy++)
                    for (int dx = -r; dx <= r && !found; dx++)
                    {
                        int nx = x + dx, ny = y + dy;
                        if (nx < 0 || ny < 0 || nx >= W || ny >= H || cost[ny * W + nx] < 0f) continue;
                        x = nx; y = ny; found = true;
                    }
            if (!found) return;
        }
        nodes.Add(new Node { lat = lat, lon = lon, px = x, py = y });
    }

    static float PathKm(List<int> path, int W, int H)
    {
        float km = 0f;
        for (int i = 1; i < path.Count; i++)
        {
            int ax = path[i - 1] % W, ay = path[i - 1] / W, bx = path[i] % W, by = path[i] / W;
            float lat = (ay + 0.5f) / H * 180f - 90f;
            float dx = (bx - ax) * 360f / W * 111f * Mathf.Cos(lat * Mathf.Deg2Rad), dy = (by - ay) * 180f / H * 111f;
            km += Mathf.Sqrt(dx * dx + dy * dy);
        }
        return km;
    }

    // Kichik maydon ichida A* (8 yo'nalish). Mavjud yo'l bo'ylab yurish arzonroq.
    static List<int> AStar(int sx, int sy, int tx, int ty, int W, int H, float[] cost, bool[] onRoad)
    {
        int x0 = Mathf.Max(0, Mathf.Min(sx, tx) - BoxMargin), x1 = Mathf.Min(W - 1, Mathf.Max(sx, tx) + BoxMargin);
        int y0 = Mathf.Max(0, Mathf.Min(sy, ty) - BoxMargin), y1 = Mathf.Min(H - 1, Mathf.Max(sy, ty) + BoxMargin);
        int bw = x1 - x0 + 1, bh = y1 - y0 + 1, n = bw * bh;
        var g = new float[n];
        var parent = new int[n];
        var closed = new bool[n];
        for (int i = 0; i < n; i++) { g[i] = float.MaxValue; parent[i] = -1; }
        float kmX = 360f / W * 111f, kmY = 180f / H * 111f;

        var heapK = new List<float>();
        var heapV = new List<int>();
        int start = (sy - y0) * bw + (sx - x0), goal = (ty - y0) * bw + (tx - x0);
        g[start] = 0f;
        Push(heapK, heapV, 0f, start);
        while (heapV.Count > 0)
        {
            int cur = Pop(heapK, heapV);
            if (closed[cur]) continue;
            if (cur == goal) break;
            closed[cur] = true;
            int cx = cur % bw, cy = cur / bw;
            float lat = (cy + y0 + 0.5f) / H * 180f - 90f;
            float cosl = Mathf.Max(0.15f, Mathf.Cos(lat * Mathf.Deg2Rad));
            float cc = cost[(cy + y0) * W + cx + x0];
            for (int k = 0; k < 8; k++)
            {
                int dx = k < 3 ? -1 : k < 5 ? 0 : 1;
                int dy = k == 0 || k == 3 || k == 5 ? -1 : k == 1 || k == 6 ? 0 : 1;
                if (dx == 0 && dy == 0) continue;
                int nx = cx + dx, ny = cy + dy;
                if (nx < 0 || ny < 0 || nx >= bw || ny >= bh) continue;
                int ni = ny * bw + nx;
                if (closed[ni]) continue;
                int gi = (ny + y0) * W + nx + x0;
                float nc = cost[gi];
                if (nc < 0f) continue;
                float stepKm = Mathf.Sqrt(dx * dx * kmX * kmX * cosl * cosl + dy * dy * kmY * kmY);
                float c = stepKm * (cc + nc) * 0.5f * (onRoad[gi] ? 0.3f : 1f);
                float ng = g[cur] + c;
                if (ng >= g[ni]) continue;
                g[ni] = ng;
                parent[ni] = cur;
                float hx = (tx - (nx + x0)) * kmX * cosl, hy = (ty - (ny + y0)) * kmY;
                Push(heapK, heapV, ng + Mathf.Sqrt(hx * hx + hy * hy) * 0.3f, ni);
            }
        }
        if (parent[goal] < 0 && goal != start) return null;

        var path = new List<int>();
        for (int p = goal; p >= 0; p = parent[p]) path.Add((p / bw + y0) * W + p % bw + x0);
        path.Reverse();
        return path;
    }

    static void Push(List<float> k, List<int> v, float key, int val)
    {
        k.Add(key); v.Add(val);
        int i = k.Count - 1;
        while (i > 0)
        {
            int p = (i - 1) / 2;
            if (k[p] <= k[i]) break;
            float tk = k[p]; k[p] = k[i]; k[i] = tk;
            int tv = v[p]; v[p] = v[i]; v[i] = tv;
            i = p;
        }
    }

    static int Pop(List<float> k, List<int> v)
    {
        int res = v[0];
        int last = k.Count - 1;
        k[0] = k[last]; v[0] = v[last];
        k.RemoveAt(last); v.RemoveAt(last);
        int i = 0;
        while (true)
        {
            int l = i * 2 + 1, r = l + 1, m = i;
            if (l < k.Count && k[l] < k[m]) m = l;
            if (r < k.Count && k[r] < k[m]) m = r;
            if (m == i) break;
            float tk = k[m]; k[m] = k[i]; k[i] = tk;
            int tv = v[m]; v[m] = v[i]; v[i] = tv;
            i = m;
        }
        return res;
    }

    // Douglas-Peucker: chiziqni soddalashtirish
    static List<Vector2> Simplify(List<Vector2> pts, float tol)
    {
        if (pts.Count < 3) return new List<Vector2>(pts);
        var keep = new bool[pts.Count];
        keep[0] = keep[pts.Count - 1] = true;
        var stack = new Stack<Vector2Int>();
        stack.Push(new Vector2Int(0, pts.Count - 1));
        while (stack.Count > 0)
        {
            var s = stack.Pop();
            float best = -1f;
            int bi = -1;
            Vector2 a = pts[s.x], b = pts[s.y];
            for (int i = s.x + 1; i < s.y; i++)
            {
                float d = DistToSeg(pts[i], a, b);
                if (d > best) { best = d; bi = i; }
            }
            if (bi >= 0 && best > tol)
            {
                keep[bi] = true;
                stack.Push(new Vector2Int(s.x, bi));
                stack.Push(new Vector2Int(bi, s.y));
            }
        }
        var res = new List<Vector2>();
        for (int i = 0; i < pts.Count; i++) if (keep[i]) res.Add(pts[i]);
        return res;
    }

    static float DistToSeg(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float t = ab.sqrMagnitude > 0f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude) : 0f;
        return (p - (a + ab * t)).magnitude;
    }
}