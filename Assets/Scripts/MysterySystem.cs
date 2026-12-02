using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

// Sirli orol: yuqori o'ng burchakda sun'iy orol chiziladi, mystery.csv dagi narsalar aniq joylarga qo'yiladi
public class MysterySystem : MonoBehaviour
{
    public TravelController travel;
    public Transform mapQuad;        // BiomeGround
    public Material markerMaterial;  // Marker (Sprites/Default)
    public float sizeMul = 1f;
    [Range(0f, 0.3f)] public float minScreenSize = 0.07f;   // uzoqdan ham ekran balandligining shuncha qismidan kichik bo'lmaydi

    [Header("Sun'iy orol (yuqori o'ng burchak)")]
    public float islandLon = 172f;
    public float islandLat = 87.4f;
    public float islandHalfLon = 3f;
    public float islandHalfLat = 1.3f;
    public float islandSeed = 7.3f;

    float W, H, unitsPerKm;
    readonly List<Vector3> placedList = new List<Vector3>();   // x, y, radius
    readonly List<Transform> items = new List<Transform>();
    readonly List<float> baseScale = new List<float>();
    readonly List<float> unitWidth = new List<float>();
    bool shown;

    // boshqa tizimlar xaritani o'qishidan oldin:
    // 84° dan shimoldagi hamma quruqlikni olib tashlab, o'rniga sun'iy orolni chizamiz
    void Awake()
    {
        if (travel == null || travel.biomeIdMap == null) return;
        var tex = travel.biomeIdMap;
        int w = tex.width, h = tex.height;
        var px = tex.GetPixels32();
        int yMin = Mathf.Clamp((int)((travel.mysteryLat + 90f) / 180f * h), 0, h - 1);
        for (int y = yMin; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float lat = (y + 0.5f) / h * 180f - 90f;
                float lon = (x + 0.5f) / w * 360f - 180f;
                float dx = (lon - islandLon) / islandHalfLon, dy = (lat - islandLat) / islandHalfLat;
                float n = Mathf.PerlinNoise(x * 0.09f + islandSeed, y * 0.09f) * 0.6f +
                          Mathf.PerlinNoise(x * 0.3f, y * 0.3f + islandSeed) * 0.25f;
                bool island = dx * dx + dy * dy + (n - 0.42f) < 1f;
                px[y * w + x] = island ? new Color32(8, 20, 0, 255) : new Color32(0, 0, 0, 0);
            }
        tex.SetPixels32(px);
        tex.Apply();
    }

    void Start()
    {
        if (travel == null || mapQuad == null) { Debug.LogError("MysterySystem: Travel yoki Map Quad ulanmagan"); enabled = false; return; }
        MapLand.Ensure(travel.biomeIdMap);
        W = mapQuad.lossyScale.x;
        H = mapQuad.lossyScale.y;
        unitsPerKm = H / (180f * 111f);

        var ta = Resources.Load<TextAsset>("Data/mystery");
        if (ta == null) { Debug.LogWarning("mystery.csv topilmadi"); return; }
        var root = new GameObject("Mystery").transform;
        var ci = CultureInfo.InvariantCulture;
        var lines = ta.text.Split('\n');
        for (int li = 1; li < lines.Length; li++)
        {
            var c = lines[li].Trim().Split(',');
            if (c.Length < 4) continue;
            float lat, lon, km;
            if (!float.TryParse(c[1], NumberStyles.Float, ci, out lat) ||
                !float.TryParse(c[2], NumberStyles.Float, ci, out lon) ||
                !float.TryParse(c[3], NumberStyles.Float, ci, out km)) continue;
            string name = c[0].Trim();
            var sp = LoadSprite(name);
            if (sp == null) { Debug.LogWarning("Sirli orol: rasm topilmadi: " + name); continue; }
            float width = km * unitsPerKm * sizeMul;
            Vector2 p;
            if (!FindLand(lat, lon, width * 0.5f, out p)) { Debug.LogWarning("Sirli orol: joy topilmadi: " + name); continue; }
            placedList.Add(new Vector3(p.x, p.y, width * 0.5f));

            float rlat = (p.y - (mapQuad.position.y - H * 0.5f)) / H * 180f - 90f;
            var go = new GameObject(name);
            go.transform.SetParent(root, false);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sp;
            sr.sortingOrder = 6 + Mathf.RoundToInt((90f - rlat) * 20f);   // pastdagisi doim oldinda
            if (markerMaterial != null) sr.sharedMaterial = new Material(markerMaterial);   // har biriga alohida: Unity birlashtirib adashmasin
            sr.enabled = false;   // birinchi kadrda yoqiladi
            go.transform.position = new Vector3(p.x, p.y, -0.45f);
            float scale = width / Mathf.Max(sp.bounds.size.x, 1e-4f);
            go.transform.localScale = Vector3.one * scale;
            items.Add(go.transform);
            baseScale.Add(scale);
            unitWidth.Add(sp.bounds.size.x);
        }
        Debug.Log("Sirli orol (yangi kod): " + items.Count + " ta narsa qo'yildi");
    }

    // uzoqlashtirganda narsalar juda kichrayib, shakli yo'qolmasin
    void LateUpdate()
    {
        var cam = Camera.main;
        if (cam == null) return;
        float minW = cam.orthographicSize * 2f * minScreenSize;
        for (int i = 0; i < items.Count; i++)
        {
            float s = Mathf.Max(baseScale[i], minW / Mathf.Max(unitWidth[i], 1e-4f));
            if (Mathf.Abs(items[i].localScale.x - s) > s * 0.001f) items[i].localScale = Vector3.one * s;
            if (!shown) items[i].GetComponent<SpriteRenderer>().enabled = true;
        }
        shown = true;
    }

    // asl teksturadan (mipmap bilan) sprite: chetidagi shaffof joy kesiladi
    static Sprite LoadSprite(string name)
    {
        var tex = Resources.Load<Texture2D>("Decor/" + name);
        if (tex == null) return null;
        var rect = new Rect(0, 0, tex.width, tex.height);
        if (tex.isReadable)
        {
            var px = tex.GetPixels32();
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
        return Sprite.Create(tex, rect, new Vector2(0.5f, 0.5f), rect.width);
    }

    Vector2 LatLon(float lat, float lon)
    {
        return new Vector2(mapQuad.position.x + ((lon + 180f) / 360f - 0.5f) * W,
                           mapQuad.position.y + ((lat + 90f) / 180f - 0.5f) * H);
    }

    bool Land(Vector2 p)
    {
        float u = (p.x - (mapQuad.position.x - W * 0.5f)) / W;
        float v = (p.y - (mapQuad.position.y - H * 0.5f)) / H;
        if (u < 0f || u >= 1f || v < 0f || v >= 1f) return false;
        return MapLand.IsLand(u, v);
    }

    bool FitsAt(Vector2 p, float r)
    {
        if (!Land(p)) return false;
        foreach (var o in placedList)   // boshqa narsaga tegib turmasin
            if (((Vector2)o - p).magnitude < (r + o.z) * 0.85f) return false;
        for (int k = 0; k < 6; k++)
        {
            float a = k * Mathf.PI / 3f;
            if (!Land(p + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r * 0.4f)) return false;
        }
        return true;
    }

    // koordinata suvga tushsa, sirli hudud bo'ylab eng yaqin bo'sh quruqlikni qidiramiz
    bool FindLand(float lat, float lon, float r, out Vector2 p)
    {
        float minLat = travel.mysteryLat + 0.2f;
        p = LatLon(lat, lon);
        if (lat >= minLat && FitsAt(p, r)) return true;
        float best = float.MaxValue;
        bool found = false;
        for (float la = minLat; la < 89.98f; la += 0.05f)
            for (float lo = -179.9f; lo < 180f; lo += 0.25f)
            {
                float dLat = la - lat, dLon = lo - lon;
                float d = dLat * dLat + dLon * dLon;
                if (d >= best) continue;
                var q = LatLon(la, lo);
                if (!FitsAt(q, r)) continue;
                best = d;
                p = q;
                found = true;
            }
        return found;
    }
}