using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// ===== Fraksiyalar: xaritadagi belgi =====
// Belgi shahar doirasi va shahar nomining pastida turadi, ostida fraksiya nomi.
// Belgini bosganda: o'yinchi yaqin bo'lsa fraksiya oynasi ochiladi, uzoq bo'lsa o'sha tomonga yuradi.
public class FactionMapView : MonoBehaviour
{
    public TravelController travel;
    public CityMapView mapView;
    public PlaceLayer places;
    public Camera cam;
    public FactionWindow window;

    [Header("Joylashuv")]
    public float offsetKm = 1f;          // shahar nomidan keyingi bo'sh joy (km)
    public float emblemKm = 12f;         // belgi radiusi (km)
    public float emblemMinPx = 28f;      // uzoqlashganda belgi radiusi kamida shuncha piksel
    public float cityLabelPx = 34f;      // shahar nomi egallaydigan balandlik (piksel)
    public float nearKm = 120f;          // o'yinchi shuncha yaqin bo'lsa oyna ochiladi
    public float cityMatchDeg = 1f;      // fraksiya shu masofadagi eng yaqin shaharga bog'lanadi

    [Header("Ko'rinish")]
    public int labelFont = 22;
    public int sortingOrder = 6;
    public Color labelColor = new Color(1f, 0.88f, 0.6f, 1f);

    class View
    {
        public TownFaction f;
        public CityInfo city;
        public Transform tr;
        public SpriteRenderer sr;
        public RectTransform label;
        public Text text;
        public Vector3 pos;
        public float r;
        public readonly List<Vector3> avoid = new List<Vector3>();   // atrofdagi shaharlar: x, y = markaz, z = radius
    }

    readonly List<View> views = new List<View>();
    readonly List<Material> mats = new List<Material>();
    readonly List<Vector3> zones = new List<Vector3>();
    Transform holder, labelRoot;
    float upk;

    void Start()
    {
        if (cam == null) cam = Camera.main;
        if (travel == null) travel = FindFirstObjectByType<TravelController>();
        if (mapView == null) mapView = FindFirstObjectByType<CityMapView>();
        if (places == null) places = FindFirstObjectByType<PlaceLayer>();
        if (window == null) window = FindFirstObjectByType<FactionWindow>();
        if (window == null) window = gameObject.AddComponent<FactionWindow>();
        if (travel == null || mapView == null || mapView.mapQuad == null || cam == null)
        {
            Debug.LogError("FactionMapView: Travel, CityMapView (Map Quad) yoki kamera topilmadi");
            enabled = false;
            return;
        }
        upk = mapView.mapQuad.lossyScale.y / (180f * 111f);
        holder = new GameObject("FactionMap").transform;
        labelRoot = UiKit.MakeCanvas("FactionLabels", 6).transform;
        travel.TapHooks.Add(OnTap);
        StartCoroutine(Build());
    }

    void OnDestroy()
    {
        if (travel != null) travel.TapHooks.Remove(OnTap);
        foreach (var m in mats) if (m != null) Destroy(m);
    }

    // shaharlar yuklangandan keyin quriladi
    IEnumerator Build()
    {
        yield return null;
        var sh = Shader.Find("Sprites/Default");
        foreach (var f in TownFactionDatabase.All)
        {
            var v = new View { f = f, city = NearestCity(f) };
            // atrofdagi barcha aholi punktlari (ko'rinib turgan-turmaganidan qat'i nazar)
            float cosLat = Mathf.Max(0.2f, Mathf.Cos(f.lat * Mathf.Deg2Rad));
            foreach (var oc in CityData.All)
            {
                if (oc == v.city) continue;
                if (Mathf.Abs(oc.lat - f.lat) > 1.5f || Mathf.Abs(oc.lon - f.lon) * cosLat > 1.5f) continue;
                var oz = mapView.Center(oc);
                v.avoid.Add(new Vector3(oz.x, oz.y, mapView.Radius(oc)));
            }
            v.tr = new GameObject("Faction_" + f.id).transform;
            v.tr.SetParent(holder, false);
            v.sr = v.tr.gameObject.AddComponent<SpriteRenderer>();
            v.sr.sprite = IconDatabase.Load("Icons/" + f.banner);
            v.sr.sortingOrder = sortingOrder;
            if (v.sr.sprite != null)
            {
                var m = new Material(sh) { name = "Faction_" + f.id };   // har bir bayroq o'z materialida
                m.mainTexture = v.sr.sprite.texture;
                v.sr.sharedMaterial = m;
                mats.Add(m);
            }
            else Debug.LogWarning("Fraksiya bayrog'i topilmadi: Icons/" + f.banner);

            var t = UiKit.NewText("F_" + f.id, labelRoot, labelFont, TextAnchor.UpperCenter);
            t.text = f.name;
            t.color = labelColor;
            t.fontStyle = FontStyle.Bold;
            t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            var shd = t.gameObject.AddComponent<Shadow>();
            shd.effectColor = new Color(0f, 0f, 0f, 0.9f);
            shd.effectDistance = new Vector2(2f, -2f);
            v.text = t;
            v.label = t.rectTransform;
            v.label.sizeDelta = new Vector2(360f, 40f);
            v.label.pivot = new Vector2(0.5f, 1f);
            views.Add(v);
        }
    }

    // radius ichidagi eng yirik shahar (poytaxt, viloyat markazi); bir xil kattalikda bo'lsa eng yaqini
    CityInfo NearestCity(TownFaction f)
    {
        CityInfo best = null;
        float bestScore = float.MaxValue, lim = cityMatchDeg * cityMatchDeg;
        foreach (var c in CityData.All)
        {
            float dy = c.lat - f.lat, dx = (c.lon - f.lon) * Mathf.Cos(f.lat * Mathf.Deg2Rad);
            float d = dx * dx + dy * dy;
            if (d > lim) continue;
            float score = d - c.size * 10f - (c.curated ? 5f : 0f);
            if (score < bestScore) { bestScore = score; best = c; }
        }
        return best;
    }

    Vector3 LatLonToWorld(float lat, float lon)
    {
        float u = (lon + 180f) / 360f, v = (lat + 90f) / 180f;
        Vector3 s = mapView.mapQuad.lossyScale, p = mapView.mapQuad.position;
        return new Vector3(p.x + (u - 0.5f) * s.x, p.y + (v - 0.5f) * s.y, -0.4f);
    }

    void Update()
    {
        if (views.Count == 0 || cam == null) return;
        float half = cam.orthographicSize;
        float px = 2f * half / Mathf.Max(1, Screen.height);
        float mul = places != null ? places.LabelScaleFor(half) : 1f;
        float gap = places != null ? places.labelGap : 8f;

        foreach (var v in views)
        {
            Vector3 c;
            float below;
            if (v.city != null)
            {
                c = mapView.Center(v.city);
                below = mapView.Radius(v.city) * mapView.ScaleOf(v.city) + (cityLabelPx * mul + gap) * px;   // doira + shahar nomi
            }
            else
            {
                c = LatLonToWorld(v.f.lat, v.f.lon);
                below = 0f;
            }
            v.r = Mathf.Max(emblemKm * upk, emblemMinPx * px);
            v.pos = new Vector3(c.x, c.y - below - offsetKm * upk - v.r, -0.4f);

            // boshqa shahar doirasiga tushib qolsa, uning (va nomining) ostiga suriladi
            for (int k = 0; k < 4; k++)
            {
                bool moved = false;
                foreach (var z in v.avoid)
                {
                    if (((Vector2)v.pos - new Vector2(z.x, z.y)).magnitude < z.z + v.r)
                    {
                        v.pos.y = z.y - z.z - (cityLabelPx * mul + gap) * px - offsetKm * upk - v.r;
                        moved = true;
                    }
                }
                if (!moved) break;
            }
            v.tr.position = v.pos;
            if (v.sr.sprite != null)
            {
                var b = v.sr.sprite.bounds.size;
                v.tr.localScale = Vector3.one * (v.r * 2f / Mathf.Max(b.x, b.y, 1e-4f));
            }

            Vector3 bv = cam.WorldToViewportPoint(v.pos - new Vector3(0f, v.r, 0f));
            bool on = bv.x > -0.1f && bv.x < 1.1f && bv.y > -0.1f && bv.y < 1.1f;
            if (v.label.gameObject.activeSelf != on) v.label.gameObject.SetActive(on);
            if (!on) continue;
            v.label.anchorMin = v.label.anchorMax = new Vector2(bv.x, bv.y);
            v.label.anchoredPosition = new Vector2(0f, -gap);
            int fs = Mathf.RoundToInt(labelFont * mul);
            if (v.text.fontSize != fs) v.text.fontSize = fs;
        }
    }

    bool OnTap(Vector3 w)
    {
        if (window != null && window.IsOpen) return true;
        foreach (var v in views)
        {
            if (((Vector2)(w - v.pos)).magnitude > v.r) continue;
            if (travel.IsMoving || travel.locked) return false;
            float dist = ((Vector2)(travel.MarkerPos - v.pos)).magnitude;
            if (dist <= nearKm * upk + v.r)
            {
                window.Open(v.f);
                return true;
            }
            Toast.Show(v.f.name + ": avval shu yerga yetib boring");
            return false;   // oddiy yurish: o'yinchi o'sha tomonga boradi
        }
        return false;
    }
}
