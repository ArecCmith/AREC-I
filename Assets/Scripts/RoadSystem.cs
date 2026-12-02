using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

// Shaharlarni bog'lovchi yo'llar: faqat ekrandagilari chiziladi, yo'l bor kataklarda tezroq yuriladi
public class RoadSystem : MonoBehaviour
{
    public static RoadSystem Instance { get; private set; }

    public Camera cam;
    public Transform mapQuad;       // BiomeGround
    public Material material;       // Marker (Sprites/Default)

    [Header("O'yin")]
    public float speedMul = 1.5f;   // yo'l bor katakda yurish shuncha marta tez

    [Header("Ko'rinish")]
    public float widthKm = 2.5f;
    public float minScreenWidth = 0.005f;   // uzoqdan ham ko'rinishi uchun eng kam qalinlik (ekran ulushi)
    public float maxVisibleHalfKm = 1500f;
    public Color asphalt = new Color(0.16f, 0.16f, 0.17f, 1f);
    public Color snowy = new Color(0.62f, 0.64f, 0.67f, 1f);
    public int sortingOrder = 2;

    class Road
    {
        public Vector2[] pts;
        public float[] lats;
        public Rect box;
    }

    readonly List<Road> roads = new List<Road>();
    readonly HashSet<int> roadCells = new HashSet<int>();
    readonly Dictionary<int, List<Vector4>> segByCell = new Dictionary<int, List<Vector4>>();
    readonly List<Vector3> verts = new List<Vector3>();
    readonly List<Color> cols = new List<Color>();
    readonly List<int> tris = new List<int>();

    Mesh mesh;
    MeshRenderer mr;
    float unitsPerKm;
    float curWidth;
    Vector2 lastCenter = new Vector2(99999f, 99999f);
    float lastHalf = -1f, lastDoy = -100f;

    void Awake()
    {
        Instance = this;
        if (mapQuad == null) return;
        unitsPerKm = mapQuad.lossyScale.y / (180f * 111f);
        Load();
    }

    void Start()
    {
        if (cam == null) cam = Camera.main;
        var go = new GameObject("Roads");
        go.transform.position = Vector3.zero;
        mesh = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        mr = go.AddComponent<MeshRenderer>();
        if (material != null) mr.sharedMaterial = material;
        mr.sortingOrder = sortingOrder;
    }

    Vector2 ToWorld(float lat, float lon)
    {
        Vector3 s = mapQuad.lossyScale;
        return new Vector2(mapQuad.position.x + ((lon + 180f) / 360f - 0.5f) * s.x,
                           mapQuad.position.y + ((lat + 90f) / 180f - 0.5f) * s.y);
    }

    static int CellOf(float lat, float lon)
    {
        int cx = Mathf.Clamp(Mathf.FloorToInt(lon + 180f), 0, 359);
        int cy = Mathf.Clamp(Mathf.FloorToInt(lat + 90f), 0, 179);
        return cy * 360 + cx;
    }

    void Load()
    {
        var ta = Resources.Load<TextAsset>("Data/roads");
        if (ta == null) { Debug.LogWarning("roads.csv topilmadi (Tools → Build Roads)"); return; }
        var ci = CultureInfo.InvariantCulture;
        var lines = ta.text.Split('\n');
        for (int li = 1; li < lines.Length; li++)
        {
            var c = lines[li].Trim().Split(',');
            if (c.Length < 3) continue;
            var parts = c[2].Split(';');
            var pts = new List<Vector2>();
            var lats = new List<float>();
            var lons = new List<float>();
            foreach (var p in parts)
            {
                var ll = p.Split(':');
                float lat, lon;
                if (ll.Length == 2 && float.TryParse(ll[0], NumberStyles.Float, ci, out lat) && float.TryParse(ll[1], NumberStyles.Float, ci, out lon))
                {
                    pts.Add(ToWorld(lat, lon));
                    lats.Add(lat);
                    lons.Add(lon);
                }
            }
            if (pts.Count < 2) continue;
            var r = new Road { pts = pts.ToArray(), lats = lats.ToArray() };
            float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
            foreach (var p in pts)
            {
                minX = Mathf.Min(minX, p.x); maxX = Mathf.Max(maxX, p.x);
                minY = Mathf.Min(minY, p.y); maxY = Mathf.Max(maxY, p.y);
            }
            r.box = Rect.MinMaxRect(minX, minY, maxX, maxY);
            roads.Add(r);

            // yo'l o'tgan kataklar (har 0.25° da tekshiramiz)
            for (int i = 0; i < pts.Count - 1; i++)
            {
                float dLat = lats[i + 1] - lats[i], dLon = lons[i + 1] - lons[i];
                int steps = Mathf.Max(1, Mathf.CeilToInt(Mathf.Max(Mathf.Abs(dLat), Mathf.Abs(dLon)) / 0.25f));
                var seg = new Vector4(pts[i].x, pts[i].y, pts[i + 1].x, pts[i + 1].y);
                int lastCell = -1;
                for (int s = 0; s <= steps; s++)
                {
                    float t = (float)s / steps;
                    int cell = CellOf(lats[i] + dLat * t, lons[i] + dLon * t);
                    roadCells.Add(cell);
                    if (cell == lastCell) continue;
                    lastCell = cell;
                    List<Vector4> l;
                    if (!segByCell.TryGetValue(cell, out l)) segByCell[cell] = l = new List<Vector4>();
                    l.Add(seg);
                }
            }
        }
        Debug.Log("Yo'llar yuklandi: " + roads.Count + ", yo'l o'tgan kataklar: " + roadCells.Count);
    }

    public bool IsRoadCell(int cell) { return roadCells.Contains(cell); }

    // DecorSystem uchun: nuqta yo'lga r masofadan yaqinmi
    public bool NearRoad(Vector2 q, float r)
    {
        if (segByCell.Count == 0) return false;
        Vector3 s = mapQuad.lossyScale;
        float lon = (q.x - (mapQuad.position.x - s.x * 0.5f)) / s.x * 360f - 180f;
        float lat = (q.y - (mapQuad.position.y - s.y * 0.5f)) / s.y * 180f - 90f;
        float lim = r + curWidth * 0.5f;
        int cx = Mathf.FloorToInt(lon + 180f), cy = Mathf.FloorToInt(lat + 90f);
        for (int y = cy - 1; y <= cy + 1; y++)
            for (int x = cx - 1; x <= cx + 1; x++)
            {
                if (y < 0 || y > 179 || x < 0 || x > 359) continue;
                List<Vector4> l;
                if (!segByCell.TryGetValue(y * 360 + x, out l)) continue;
                foreach (var g in l)
                {
                    Vector2 a = new Vector2(g.x, g.y), b = new Vector2(g.z, g.w), ab = b - a;
                    float t = ab.sqrMagnitude > 0f ? Mathf.Clamp01(Vector2.Dot(q - a, ab) / ab.sqrMagnitude) : 0f;
                    if ((q - (a + ab * t)).sqrMagnitude < lim * lim) return true;
                }
            }
        return false;
    }

    void LateUpdate()
    {
        if (mesh == null || cam == null) return;
        float half = cam.orthographicSize;
        float halfKm = half / unitsPerKm;
        if (halfKm > maxVisibleHalfKm)
        {
            if (mr.enabled) mr.enabled = false;
            return;
        }
        if (!mr.enabled) mr.enabled = true;

        Vector2 c = cam.transform.position;
        float doy = SeasonSystem.DayOfYear;
        float hw = half * cam.aspect * 1.3f, hh = half * 1.3f;
        if ((c - lastCenter).magnitude < Mathf.Min(hw, hh) * 0.25f && Mathf.Abs(half - lastHalf) < half * 0.1f &&
            Mathf.Abs(doy - lastDoy) < 0.5f) return;
        lastCenter = c;
        lastHalf = half;
        lastDoy = doy;

        float w = Mathf.Max(widthKm * unitsPerKm, half * minScreenWidth);
        curWidth = w;
        var view = new Rect(c.x - hw * 1.5f, c.y - hh * 1.5f, hw * 3f, hh * 3f);
        verts.Clear();
        cols.Clear();
        tris.Clear();
        foreach (var r in roads)
        {
            if (!r.box.Overlaps(view)) continue;
            for (int i = 0; i < r.pts.Length - 1; i++)
            {
                Vector2 a = r.pts[i], b = r.pts[i + 1];
                if (Mathf.Max(a.x, b.x) < view.xMin || Mathf.Min(a.x, b.x) > view.xMax ||
                    Mathf.Max(a.y, b.y) < view.yMin || Mathf.Min(a.y, b.y) > view.yMax) continue;
                Vector2 dir = (b - a).normalized;
                Vector2 n = new Vector2(-dir.y, dir.x) * w * 0.5f;
                Vector2 a2 = a - dir * w * 0.5f, b2 = b + dir * w * 0.5f;   // bo'g'inlar orasida bo'shliq qolmasin
                float snow = SeasonSystem.SnowAt((r.lats[i] + r.lats[i + 1]) * 0.5f, 0f, 5, doy);
                Color col = Color.Lerp(asphalt, snowy, snow * 0.8f);
                int v0 = verts.Count;
                verts.Add(new Vector3(a2.x - n.x, a2.y - n.y, -0.3f));
                verts.Add(new Vector3(a2.x + n.x, a2.y + n.y, -0.3f));
                verts.Add(new Vector3(b2.x + n.x, b2.y + n.y, -0.3f));
                verts.Add(new Vector3(b2.x - n.x, b2.y - n.y, -0.3f));
                for (int k = 0; k < 4; k++) cols.Add(col);
                tris.Add(v0); tris.Add(v0 + 1); tris.Add(v0 + 2);
                tris.Add(v0); tris.Add(v0 + 2); tris.Add(v0 + 3);
            }
        }
        mesh.Clear();
        mesh.SetVertices(verts);
        mesh.SetColors(cols);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateBounds();
    }
}