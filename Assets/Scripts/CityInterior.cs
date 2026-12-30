using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

// bino, majmua qismi yoki mashina: bosiladigan va qidiriladigan joy
public class CitySpot
{
    public int key;
    public string title;
    public bool car;
    public string vehicle;                          // garajdagi yoki ko'chadagi mashina (item id)
    public string vehicle2;                         // ko'chadagi mashina: ba'zan yonida yana bittasi topiladi
    public List<KeyValuePair<string, int>> loot;    // narsa va eng ko'p soni (0 = odatdagi)
    public Vector2 pos;                             // shahar markaziga nisbatan (dunyo birligida)
    public Vector2[] poly;                          // bosiladigan shakl (markazga nisbatan)
    public float area;
    public float front;                             // kichigi oldinda turadi (binoning yerdagi y joyi)
    public SpriteRenderer sr, shadow;
    public CityArt art, doneArt;
    public CityShape shape;
    public bool done;
}

// ===== Shaharlar tizimi: shahar ichi =====
// O'yinchi turgan bitta shaharni uning raqamidan yig'adi: yer, yo'llar, binolar, mashinalar, bezaklar.
// Joylash alohida oqimda hisoblanadi (CityScatter), rasmlar orqa fonda yuklanadi. Chiqqanda hammasi o'chiriladi.
public class CityInterior
{
    const int GroundOrder = 3, ShadowOrder = 4, LowOrder = 5, HighOrder = 6;
    const float Depth = 0.05f;      // oldinma-ketin turish uchun z oralig'i
    public const int CarKeyBase = 100000;

    public CityInfo City { get; private set; }
    public Transform Root { get; private set; }
    public float R { get; private set; }            // shahar radiusi (dunyo birligida)
    public bool Ready { get; private set; }         // chizilib bo'ldi
    public readonly List<CitySpot> spots = new List<CitySpot>();

    readonly Material mat;
    readonly Material groundMat;
    readonly Dictionary<string, Texture2D> textures = new Dictionary<string, Texture2D>();
    readonly Dictionary<string, Material> texMats = new Dictionary<string, Material>();
    readonly Dictionary<string, Sprite> sprites = new Dictionary<string, Sprite>();
    readonly List<Mesh> meshes = new List<Mesh>();
    Texture2D roadTex;
    float S;        // 1 metr necha dunyo birligi
    CityPlan plan;
    int build;      // eski yuklash natijasi yangi shaharga tushmasligi uchun

    public CityInterior()
    {
        mat = new Material(Shader.Find("Sprites/Default")) { name = "CityInteriorMat" };
        var sh = Resources.Load<Shader>("City/CityGround");
        if (sh == null) { Debug.LogError("City/CityGround.shader topilmadi"); return; }
        groundMat = new Material(sh) { name = "CityGroundMat" };
        groundMat.SetTexture("_Grass", Resources.Load<Texture2D>("City/ground_grass"));
        groundMat.SetTexture("_Dirt", Resources.Load<Texture2D>("City/ground_dirt"));
        groundMat.SetTexture("_Asphalt", Resources.Load<Texture2D>("City/ground_asphalt"));
        groundMat.SetTexture("_Noise", Resources.Load<Texture2D>("City/ground_noise"));
    }

    public void Dispose()
    {
        Clear();
        if (mat != null) Object.Destroy(mat);
        if (groundMat != null) Object.Destroy(groundMat);
    }

    // shahar nomidan raqam: har bir o'yinchida bir xil shahar
    static uint Hash(string s)
    {
        unchecked
        {
            uint h = 2166136261;
            foreach (char ch in s) { h ^= ch; h *= 16777619; }
            return h;
        }
    }

    const int SecondCar = 25;       // ikkinchi mashina topilish ehtimoli, %

    static string PickVehicle(List<KeyValuePair<string, int>> l, string seed)
    {
        if (l == null || l.Count == 0) return null;
        int total = 0;
        foreach (var kv in l) total += Mathf.Max(0, kv.Value);
        if (total <= 0) return null;
        int r = (int)(Hash(seed) % (uint)total);
        foreach (var kv in l)
        {
            r -= Mathf.Max(0, kv.Value);
            if (r < 0) return kv.Key == "-" ? null : kv.Key;
        }
        return null;
    }

    // ---------- qurish ----------

    // CitySystem coroutine sifatida ishga tushiradi. Tugaganda Ready = true
    public IEnumerator Build(CityInfo c, Vector3 center, float radius)
    {
        Clear();
        int my = build;
        City = c;
        R = radius;
        if (!CityAtlas.Ready || groundMat == null) yield break;

        var art = CityAtlas.Art;
        var mix = CityAtlas.Mix;
        uint seed = Hash(c.id);
        int size = c.size;
        var task = Task.Run(() => CityScatter.Make(size, seed, art, mix));
        while (!task.IsCompleted) yield return null;
        if (my != build) yield break;
        if (task.IsFaulted) { Debug.LogException(task.Exception); yield break; }
        plan = task.Result;

        // kerakli rasmlar
        var need = new HashSet<string>();
        foreach (var b in plan.buildings) Need(b.key, need);
        foreach (var b in plan.cars) Need(b.key, need);
        foreach (var b in plan.decor) Need(b.key, need);
        var reqs = new List<KeyValuePair<string, ResourceRequest>>();
        foreach (var n in need) reqs.Add(new KeyValuePair<string, ResourceRequest>(n, Resources.LoadAsync<Texture2D>("City/" + n)));
        foreach (var q in reqs)
        {
            while (!q.Value.isDone) yield return null;
            if (my != build) yield break;
            var t = q.Value.asset as Texture2D;
            if (t == null) Debug.LogWarning("Shahar rasmi topilmadi: City/" + q.Key);
            else textures[q.Key] = t;
        }

        S = R / plan.R;
        Root = new GameObject("Interior_" + c.id).transform;
        Root.position = new Vector3(center.x, center.y, -0.45f);
        Ground(seed);
        Marks();
        for (int i = 0; i < plan.buildings.Count; i++) AddBuilding(plan.buildings[i], i);
        for (int i = 0; i < plan.cars.Count; i++) AddCar(plan.cars[i], i);
        AddDecor();
        Ready = true;
    }

    static void Need(string key, HashSet<string> to)
    {
        CityArt a;
        if (!CityAtlas.Art.TryGetValue(key, out a)) return;
        to.Add(a.tex);
        to.Add(a.shadowTex);
    }

    public void Clear()
    {
        build++;
        Ready = false;
        if (Root != null) { Root.gameObject.SetActive(false); Object.Destroy(Root.gameObject); }
        Root = null;
        spots.Clear();
        plan = null;
        City = null;
        foreach (var m in meshes) if (m != null) Object.Destroy(m);
        meshes.Clear();
        foreach (var s in sprites.Values) if (s != null) Object.Destroy(s);
        sprites.Clear();
        foreach (var m in texMats.Values) if (m != null) Object.Destroy(m);
        texMats.Clear();
        foreach (var t in textures.Values) if (t != null) Resources.UnloadAsset(t);   // xotira bo'shaydi
        textures.Clear();
        if (roadTex != null) Object.Destroy(roadTex);
        roadTex = null;
    }

    // yerdagi metr -> dunyo birligi (shahar markaziga nisbatan)
    Vector2 W(float x, float y) { return new Vector2(x * S, y * CityScatter.Sin33 * S); }
    float Z(float y) { return y / plan.RY * Depth; }    // pastdagilar oldinda

    // ---------- yer va yo'llar ----------

    void Ground(uint seed)
    {
        roadTex = new Texture2D(plan.gw, plan.gh, TextureFormat.RGBA32, false, true)
        {
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear
        };
        var px = new Color32[plan.gw * plan.gh];
        for (int i = 0; i < px.Length; i++) px[i] = new Color32(plan.road[i * 2], plan.road[i * 2 + 1], 0, 255);
        roadTex.SetPixels32(px);
        roadTex.Apply(false, true);
        groundMat.SetTexture("_Road", roadTex);
        groundMat.SetVector("_City", new Vector4(plan.R, plan.RY, CityScatter.Sin33, (seed % 997) / 997f));

        float e = plan.R * 1.05f, w = e * S;
        var m = new Mesh
        {
            vertices = new[] { new Vector3(-w, -w, 0f), new Vector3(-w, w, 0f), new Vector3(w, w, 0f), new Vector3(w, -w, 0f) },
            uv = new[] { new Vector2(-e, -e), new Vector2(-e, e), new Vector2(e, e), new Vector2(e, -e) },
            triangles = new[] { 0, 1, 2, 0, 2, 3 }
        };
        m.RecalculateBounds();
        MeshGo("Ground", m, groundMat, GroundOrder, 0f);
    }

    // yo'l o'rtasidagi uzuq oq chiziqlar
    void Marks()
    {
        var q = new Quads();
        var col = new Color(0.72f, 0.69f, 0.59f, 0.6f);
        foreach (var r in plan.roads)
        {
            if (r.w < 5f) continue;
            float along = 0f;
            for (int i = 0; i + 1 < r.pts.Count; i++)
            {
                CityPt a = r.pts[i], b = r.pts[i + 1];
                float dx = b.x - a.x, dy = b.y - a.y, len = Mathf.Sqrt(dx * dx + dy * dy);
                bool on = along % 6f < 2.6f;
                along += len;
                if (!on || len < 0.01f) continue;
                if (new Vector2(a.x, a.y * CityScatter.Sin33).magnitude > plan.R * 0.94f) continue;
                float nx = -dy / len * 0.13f, ny = dx / len * 0.13f;
                q.Add(W(a.x - nx, a.y - ny), W(a.x + nx, a.y + ny), W(b.x + nx, b.y + ny), W(b.x - nx, b.y - ny), col);
            }
        }
        if (q.Count > 0) MeshGo("Marks", q.Make(meshes), mat, GroundOrder, -0.001f);
    }

    MeshRenderer MeshGo(string name, Mesh m, Material material, int order, float z)
    {
        if (!meshes.Contains(m)) meshes.Add(m);
        var go = new GameObject(name);
        go.transform.SetParent(Root, false);
        go.transform.localPosition = new Vector3(0f, 0f, z);
        go.AddComponent<MeshFilter>().sharedMesh = m;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = material;
        mr.sortingOrder = order;
        return mr;
    }

    // ---------- rasmlar ----------

    Sprite SpriteOf(CityArt a, bool shadow)
    {
        string k = shadow ? a.key + "#s" : a.key;
        Sprite s;
        if (sprites.TryGetValue(k, out s)) return s;
        Texture2D t;
        if (textures.TryGetValue(shadow ? a.shadowTex : a.tex, out t))
        {
            Rect r = shadow ? a.shadowRect : a.rect;
            Vector2 p = shadow ? a.shadowPivot : a.pivot;
            s = Sprite.Create(t, r, new Vector2(p.x / r.width, p.y / r.height), shadow ? a.ppu * 0.5f : a.ppu, 0, SpriteMeshType.FullRect);
        }
        sprites[k] = s;
        return s;
    }

    // har bir rasm uchun alohida material: Unity har xil rasmlarni aralashtirib yubormasligi uchun
    Material MatFor(string tex)
    {
        Material m;
        if (texMats.TryGetValue(tex, out m)) return m;
        m = new Material(mat) { name = "City_" + tex };
        Texture2D t;
        if (textures.TryGetValue(tex, out t)) m.mainTexture = t;
        texMats[tex] = m;
        return m;
    }

    SpriteRenderer SR(CityArt a, bool shadow, CityItem it, int order)
    {
        var go = new GameObject(shadow ? "soya" : a.key);
        go.transform.SetParent(Root, false);
        Vector2 p = W(it.x, it.y);
        go.transform.localPosition = new Vector3(p.x, p.y, Z(it.y));
        go.transform.localScale = new Vector3(S * it.scale, S * it.scale, 1f);
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = SpriteOf(a, shadow);
        sr.sharedMaterial = MatFor(shadow ? a.shadowTex : a.tex);
        sr.sortingOrder = order;
        return sr;
    }

    // ---------- binolar va mashinalar ----------

    void AddBuilding(CityItem it, int index)
    {
        CityArt a;
        if (!CityAtlas.Art.TryGetValue(it.key, out a)) return;
        SR(a, true, it, ShadowOrder);
        var sr = SR(a, false, it, HighOrder);
        foreach (var sh in a.shapes)
        {
            var l = CityAtlas.Loot(it.id, sh.part);
            if (l == null) { Debug.LogWarning("city_loot.csv da yo'q: " + it.id + "," + sh.part); continue; }
            var s = NewSpot(it, sh.outline);
            s.key = index * 64 + sh.part;
            s.title = l.part.Length > 0 ? l.title + " — " + l.part : l.title;
            s.loot = l.items;
            s.vehicle = PickVehicle(l.vehicles, City.id + ":" + index + ":" + sh.part);
            s.sr = sr;
            s.art = a;
            s.shape = sh.part > 0 ? sh : null;
            spots.Add(s);
        }
    }

    void AddCar(CityItem it, int index)
    {
        CityArt a, done;
        if (!CityAtlas.Art.TryGetValue(it.key, out a)) return;
        CityAtlas.Art.TryGetValue(it.id + "_" + it.variant + "_w" + it.dir, out done);
        var md = ItemDatabase.Get(it.id);
        var s = NewSpot(it, a.shapes[0].outline, it.scale);
        s.key = CarKeyBase + index;
        s.title = "Tashlandiq mashina";
        s.car = true;
        s.vehicle = md != null ? it.id : null;
        // ko'rinib turgan mashina aynan topilishi shart emas: ro'yxatdan tasodifiy, 4 martadan 1 marta ikkita
        var street = CityAtlas.Loot("street_car", 0);
        if (street != null && street.vehicles.Count > 0)
        {
            string seed = City.id + ":car:" + index;
            s.vehicle = PickVehicle(street.vehicles, seed);
            if (Hash(seed + ":second?") % 100 < SecondCar) s.vehicle2 = PickVehicle(street.vehicles, seed + ":second");
        }
        s.shadow = SR(a, true, it, ShadowOrder);
        s.sr = SR(a, false, it, HighOrder);
        s.art = a;
        s.doneArt = done;
        spots.Add(s);
    }

    CitySpot NewSpot(CityItem it, Vector2[] shape, float k = 1f)
    {
        Vector2 c = W(it.x, it.y);
        var poly = new Vector2[shape.Length];
        Vector2 lo = new Vector2(float.MaxValue, float.MaxValue), hi = new Vector2(float.MinValue, float.MinValue);
        for (int i = 0; i < poly.Length; i++)
        {
            poly[i] = new Vector2(c.x + shape[i].x * S * k, c.y + shape[i].y * S * k);
            lo = Vector2.Min(lo, poly[i]);
            hi = Vector2.Max(hi, poly[i]);
        }
        return new CitySpot { pos = (lo + hi) * 0.5f, poly = poly, area = PolyArea(poly), front = it.y };
    }

    // bosilgan joydagi eng oldingi bino, uning ichida esa eng kichik qism.
    // Mashinalar kichik: barmoq biroz chetga tushsa ham tanlanadi (finger = dunyo birligida)
    public int FindAt(Vector2 p, float finger)
    {
        int best = -1;
        for (int i = 0; i < spots.Count; i++)
        {
            var s = spots[i];
            if (!InPoly(s.poly, p)) continue;
            if (best < 0 || s.front < spots[best].front || (s.front == spots[best].front && s.area < spots[best].area)) best = i;
        }
        if (best >= 0) return best;
        float bd = finger;
        for (int i = 0; i < spots.Count; i++)
        {
            if (!spots[i].car) continue;
            float d = (spots[i].pos - p).magnitude;
            if (d < bd) { bd = d; best = i; }
        }
        return best;
    }

    // qidirilgan joy: bino yoki qism qorayadi, mashinaning eshik va kapoti ochiladi
    public void MarkDone(CitySpot s)
    {
        if (s == null || s.done || Root == null) return;
        s.done = true;
        if (s.car)
        {
            if (s.doneArt != null)
            {
                if (s.sr != null) s.sr.sprite = SpriteOf(s.doneArt, false);
                if (s.shadow != null) s.shadow.sprite = SpriteOf(s.doneArt, true);
            }
            if (s.sr != null) s.sr.color = new Color(0.8f, 0.8f, 0.8f, 1f);
            return;
        }
        if (s.sr == null) return;
        if (s.shape == null) { s.sr.color = new Color(0.5f, 0.5f, 0.5f, 1f); return; }

        // qism: binoning o'z rasmidan shu qism kesib olinib, ustiga yarim qora qilib qo'yiladi
        Texture2D t;
        if (!textures.TryGetValue(s.art.tex, out t)) return;
        var f = s.shape.fill;
        var v = new Vector3[f.Length];
        var uv = new Vector2[f.Length];
        var cols = new Color[f.Length];
        for (int i = 0; i < f.Length; i++)
        {
            v[i] = new Vector3(f[i].x, f[i].y, 0f);
            uv[i] = new Vector2((s.art.rect.x + s.art.pivot.x + f[i].x * s.art.ppu) / t.width,
                                (s.art.rect.y + s.art.pivot.y + f[i].y * s.art.ppu) / t.height);
            cols[i] = new Color(0f, 0f, 0f, 0.5f);
        }
        var m = new Mesh { vertices = v, uv = uv, colors = cols, triangles = Triangles(f) };
        m.RecalculateBounds();
        var mr = MeshGo("qidirilgan", m, MatFor(s.art.tex), HighOrder, 0f);
        var p = s.sr.transform.localPosition;
        mr.transform.localPosition = new Vector3(p.x, p.y, p.z - 0.000003f);
        mr.transform.localScale = s.sr.transform.localScale;
    }

    // ---------- bezaklar (faqat ko'rinish uchun, bosilmaydi) ----------

    void AddDecor()
    {
        var low = new List<CityItem>();
        var shadows = new Quads();
        foreach (var d in plan.decor)
        {
            CityArt a;
            if (!CityAtlas.Art.TryGetValue(d.key, out a)) continue;
            shadows.AddSprite(this, a, true, d);
            if (d.id == "tree" || d.id == "lamp" || d.id == "pole") SR(a, false, d, HighOrder);   // baland: binolar bilan oldinma-ketin
            else low.Add(d);
        }
        low.Sort((p, q) => q.y.CompareTo(p.y));
        var bodies = new Quads();
        foreach (var d in low) bodies.AddSprite(this, CityAtlas.Art[d.key], false, d);
        if (shadows.Count > 0) MeshGo("DecorShadows", shadows.Make(meshes), MatFor("decor"), ShadowOrder, 0f);
        if (bodies.Count > 0) MeshGo("Decor", bodies.Make(meshes), MatFor("decor"), LowOrder, 0f);
    }

    // ko'p mayda rasm bitta meshda: telefon uchun yengil
    class Quads
    {
        readonly List<Vector3> v = new List<Vector3>();
        readonly List<Vector2> uv = new List<Vector2>();
        readonly List<Color> c = new List<Color>();
        readonly List<int> t = new List<int>();
        public int Count { get { return v.Count; } }

        public void Add(Vector2 a, Vector2 b, Vector2 d, Vector2 e, Color col)
        {
            int n = v.Count;
            v.Add(a); v.Add(b); v.Add(d); v.Add(e);
            for (int i = 0; i < 4; i++) { c.Add(col); uv.Add(Vector2.one * 0.5f); }
            t.Add(n); t.Add(n + 1); t.Add(n + 2); t.Add(n); t.Add(n + 2); t.Add(n + 3);
        }

        public void AddSprite(CityInterior o, CityArt a, bool shadow, CityItem it)
        {
            Texture2D tex;
            if (!o.textures.TryGetValue(a.tex, out tex)) return;
            Rect r = shadow ? a.shadowRect : a.rect;
            Vector2 p = shadow ? a.shadowPivot : a.pivot, w = o.W(it.x, it.y);
            float k = o.S * it.scale / (shadow ? a.ppu * 0.5f : a.ppu);
            float x0 = w.x - p.x * k, y0 = w.y - p.y * k, x1 = x0 + r.width * k, y1 = y0 + r.height * k;
            int n = v.Count;
            Add(new Vector2(x0, y0), new Vector2(x0, y1), new Vector2(x1, y1), new Vector2(x1, y0), Color.white);
            float u0 = r.x / tex.width, u1 = (r.x + r.width) / tex.width, v0 = r.y / tex.height, v1 = (r.y + r.height) / tex.height;
            uv[n] = new Vector2(u0, v0); uv[n + 1] = new Vector2(u0, v1); uv[n + 2] = new Vector2(u1, v1); uv[n + 3] = new Vector2(u1, v0);
        }

        public Mesh Make(List<Mesh> owner)
        {
            var m = new Mesh();
            if (v.Count > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            m.SetVertices(v);
            m.SetUVs(0, uv);
            m.SetColors(c);
            m.SetTriangles(t, 0);
            m.RecalculateBounds();
            owner.Add(m);
            return m;
        }
    }

    // ---------- yordamchilar ----------

    // ko'pburchakni uchburchaklarga bo'ladi
    public static int[] Triangles(Vector2[] p)
    {
        var idx = new List<int>();
        float a = 0f;
        for (int i = 0, j = p.Length - 1; i < p.Length; j = i++) a += p[j].x * p[i].y - p[i].x * p[j].y;
        for (int i = 0; i < p.Length; i++) idx.Add(a > 0f ? i : p.Length - 1 - i);
        var tri = new List<int>();
        int guard = p.Length * p.Length;
        while (idx.Count > 3 && guard-- > 0)
        {
            bool cut = false;
            for (int i = 0; i < idx.Count && !cut; i++)
            {
                int i0 = idx[(i + idx.Count - 1) % idx.Count], i1 = idx[i], i2 = idx[(i + 1) % idx.Count];
                if (Cross(p[i0], p[i1], p[i2]) <= 0f) continue;
                bool ok = true;
                foreach (int k in idx)
                {
                    if (k == i0 || k == i1 || k == i2) continue;
                    if (Cross(p[i0], p[i1], p[k]) > 0f && Cross(p[i1], p[i2], p[k]) > 0f && Cross(p[i2], p[i0], p[k]) > 0f) { ok = false; break; }
                }
                if (!ok) continue;
                tri.Add(i0); tri.Add(i1); tri.Add(i2);
                idx.RemoveAt(i);
                cut = true;
            }
            if (!cut) idx.RemoveAt(0);
        }
        if (idx.Count == 3) tri.AddRange(idx);
        return tri.ToArray();
    }

    static float Cross(Vector2 a, Vector2 b, Vector2 c) { return (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x); }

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
                float len = d.magnitude;
                if (len < 1e-7f) continue;
                d /= len;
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
