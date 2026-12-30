using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

// Yerda qolgan narsalar belgisi: narsa tashlangan yoki jangdan keyin o'lja qolgan aniq joyda turadi.
// Narsalarning o'zi GroundSystem da (katak bo'yicha), bu yerda faqat qaysi narsa qayerda qolgani va xaritadagi rasmi.
// Hammasi olinsa yoki chirib yo'qolsa, belgi ham o'chadi.
public class GroundPiles : MonoBehaviour
{
    public float pileKm = 3f;                               // yaqinda: haqiqiy balandligi, km
    [Range(0.01f, 0.15f)] public float minScreen = 0.045f;  // uzoqda: ekran balandligining kamida shuncha qismi
    public float hideHalfKm = 2500f;                        // ekran yarmi shundan katta bo'lsa yashiriladi
    public float mergeKm = 5f;                              // shu masofadagi narsalar bitta belgiga yig'iladi
    public int sortingOrder = 7;
    public string image = "Icons/map_pile";                 // rasm hali bo'lmasa, sumka rasmi turadi
    public string fallback = "Icons/item_bag";

    class Spot
    {
        public float lat, lon;
        public readonly HashSet<string> ids = new HashSet<string>();
        public Transform tr;
    }

    TravelController travel;
    Camera cam;
    Material mat;
    Sprite sp;
    readonly Dictionary<int, List<Spot>> spots = new Dictionary<int, List<Spot>>();

    public System.Func<int> HereKey;        // o'yinchi turgan bino ro'yxatining raqami
    public float cityPileKm = 1f, cityHideHalfKm = 30f;     // binodagi narsalar belgisi: kichik va faqat yaqinda

    public void Init(TravelController t, Camera c) { travel = t; cam = c; }

    bool Ready { get { return travel != null && travel.mapQuad != null; } }
    float Upk { get { return travel.mapQuad.lossyScale.y / (180f * 111f); } }

    Vector3 World(float lat, float lon)
    {
        Vector3 s = travel.mapQuad.lossyScale, p = travel.mapQuad.position;
        return new Vector3(p.x + ((lon + 180f) / 360f - 0.5f) * s.x, p.y + ((lat + 90f) / 180f - 0.5f) * s.y, -0.41f);
    }

    void LatLon(Vector3 w, out float lat, out float lon)
    {
        Vector3 s = travel.mapQuad.lossyScale, p = travel.mapQuad.position;
        lon = ((w.x - p.x) / s.x + 0.5f) * 360f - 180f;
        lat = ((w.y - p.y) / s.y + 0.5f) * 180f - 90f;
    }

    // narsa yerga tushdi. keep: narsa oldindan shu yerda edi (amaldan qaytgan qoldiq), joyi o'zgarmaydi
    public void Note(int cell, string id, bool keep)
    {
        if (!Ready) return;
        List<Spot> l;
        if (!spots.TryGetValue(cell, out l)) spots[cell] = l = new List<Spot>();
        bool spot = cell >= GroundSystem.SpotBase;                  // shahar binosi
        bool here = spot ? HereKey != null && HereKey() == cell : cell == travel.PlayerCell;
        if (spot && !here) return;                                  // joyi saqlashda yozilgan
        if (keep || !here)
            foreach (var s in l) if (s.ids.Contains(id)) return;
        if (!here && l.Count > 0) { l[0].ids.Add(id); return; }

        float lat, lon;
        LatLon(here ? travel.MarkerPos : travel.CellWorldPos(cell), out lat, out lon);
        foreach (var s in l)
            if (PlaceDatabase.DistanceKm(lat, lon, s.lat, s.lon) <= mergeKm) { s.ids.Add(id); return; }
        var n = new Spot { lat = lat, lon = lon };
        n.ids.Add(id);
        l.Add(n);
    }

    public void Rename(int cell, string from, string to)
    {
        List<Spot> l;
        if (!spots.TryGetValue(cell, out l)) return;
        foreach (var s in l) if (s.ids.Remove(from)) s.ids.Add(to);
    }

    // shu narsa turgan joy (uy belgisi qurilgan joyida tursin)
    public bool PosOf(int cell, string id, out Vector3 pos)
    {
        pos = Vector3.zero;
        List<Spot> l;
        if (!Ready || !spots.TryGetValue(cell, out l)) return false;
        foreach (var s in l)
            if (s.ids.Contains(id)) { pos = World(s.lat, s.lon); return true; }
        return false;
    }

    // yerda yo'q narsalar ro'yxatdan chiqadi, bo'shagan joy belgisi o'chadi
    public void Sync(int cell, Dictionary<string, int> items, string houseId)
    {
        List<Spot> l;
        if (!spots.TryGetValue(cell, out l)) return;
        for (int i = l.Count - 1; i >= 0; i--)
        {
            var s = l[i];
            s.ids.RemoveWhere(id => items == null || !items.ContainsKey(id));
            if (s.ids.Count == 0)
            {
                if (s.tr != null) Destroy(s.tr.gameObject);
                l.RemoveAt(i);
                continue;
            }
            bool house = houseId != null && s.ids.Contains(houseId);   // uyning o'z belgisi bor
            if (house && s.tr != null) { Destroy(s.tr.gameObject); s.tr = null; }
            if (!house && s.tr == null && Ready) s.tr = Make(s);
        }
        if (l.Count == 0) spots.Remove(cell);
    }

    Transform Make(Spot s)
    {
        if (sp == null) sp = IconDatabase.Load(image) ?? IconDatabase.Load(fallback) ?? UiKit.Circle;
        if (mat == null) mat = new Material(Shader.Find("Sprites/Default")) { name = "GroundPile", mainTexture = sp.texture };
        var go = new GameObject("Pile");
        go.transform.SetParent(transform, false);
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = sp;
        sr.sharedMaterial = mat;
        sr.sortingOrder = sortingOrder;
        go.transform.position = World(s.lat, s.lon);
        return go.transform;
    }

    void LateUpdate()
    {
        if (spots.Count == 0 || !Ready || sp == null) return;
        if (cam == null) cam = Camera.main;
        if (cam == null) return;
        float half = cam.orthographicSize;
        bool show = half / Upk <= hideHalfKm;
        float h = Mathf.Max(pileKm * Upk, half * 2f * minScreen);
        float k = h / Mathf.Max(sp.bounds.size.y, 1e-4f);
        bool showCity = half / Upk <= cityHideHalfKm;
        float kc = Mathf.Max(cityPileKm * Upk, half * 2f * minScreen * 0.7f) / Mathf.Max(sp.bounds.size.y, 1e-4f);
        foreach (var kv in spots)
        {
            bool inCity = kv.Key >= GroundSystem.SpotBase, on = inCity ? showCity : show;
            float size = inCity ? kc : k;
            foreach (var s in kv.Value)
            {
                if (s.tr == null) continue;
                if (s.tr.gameObject.activeSelf != on) s.tr.gameObject.SetActive(on);
                if (on && Mathf.Abs(s.tr.localScale.x - size) > size * 0.001f) s.tr.localScale = new Vector3(size, size, 1f);
            }
        }
    }

    void OnDestroy() { if (mat != null) Destroy(mat); }

    // ---------- saqlash: "lat,lon,narsa,narsa;lat,lon,narsa" ----------

    public string SaveCell(int cell)
    {
        List<Spot> l;
        if (!spots.TryGetValue(cell, out l)) return "";
        var ci = CultureInfo.InvariantCulture;
        var parts = new List<string>();
        foreach (var s in l)
            parts.Add(s.lat.ToString("0.#####", ci) + "," + s.lon.ToString("0.#####", ci) + "," + string.Join(",", s.ids));
        return string.Join(";", parts);
    }

    public void LoadCell(int cell, string data)
    {
        if (string.IsNullOrEmpty(data)) return;
        var l = new List<Spot>();
        foreach (var part in data.Split(';'))
        {
            var f = part.Split(',');
            float lat, lon;
            if (f.Length < 3 || !float.TryParse(f[0], NumberStyles.Float, CultureInfo.InvariantCulture, out lat) ||
                !float.TryParse(f[1], NumberStyles.Float, CultureInfo.InvariantCulture, out lon)) continue;
            var s = new Spot { lat = lat, lon = lon };
            for (int i = 2; i < f.Length; i++) if (f[i].Length > 0) s.ids.Add(f[i]);
            if (s.ids.Count > 0) l.Add(s);
        }
        if (l.Count > 0) spots[cell] = l;
    }

    public void Clear()
    {
        foreach (var l in spots.Values)
            foreach (var s in l) if (s.tr != null) Destroy(s.tr.gameObject);
        spots.Clear();
    }
}
