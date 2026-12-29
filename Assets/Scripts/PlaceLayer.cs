using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

public class PlaceLayer : MonoBehaviour
{
    public TravelController travel;
    public Camera cam;
    public Transform mapQuad;        // BiomeGround (Quad)
    public Material markerMaterial;  // Marker (Sprites/Default)
    public Inventory inventory;
    public SurvivalStats stats;
    public EncounterSystem encounters;

    [Header("Sozlamalar")]
    public float labelMaxCamSize = 14f;
    public float cityDetailCamSize = 1.6f;
    public float placeRadiusKm = 80f;

    [Header("Yozuvlar hajmi (uzoqlashganda kattalashadi)")]
    public float labelRefCamSize = 6f;     // shu masofada yozuv asl hajmda
    public float labelMinScale = 0.6f;     // eng kichik (yaqinlashganda)
    public float labelMaxScale = 1.8f;     // eng katta (uzoqlashganda)
    public float labelGap = 8f;            // shahar chetidan yozuvgacha (piksel)

    public float LabelScaleFor(float camSize)
    {
        return Mathf.Clamp(camSize / Mathf.Max(0.01f, labelRefCamSize), labelMinScale, labelMaxScale);
    }

    [Header("Shahar belgisi hajmi (yaqinlashganda kattalashadi)")]
    public float markerRefCamSize = 6f;    // shu masofada belgi hozirgidek ko'rinadi
    public float markerMinMul = 0.4f;      // uzoqlashganda ekranda eng kamida shuncha
    public float markerMaxMul = 6f;        // yaqinlashganda ekranda eng ko'pi bilan shuncha

    [Header("Joyga kirish")]
    public float citySearchDays = 0.5f;
    public float searchRegenDays = 10f;
    [Range(0f, 1f)] public float citySearchDanger = 0.2f;
    public string cityDangerEncounter = "stray_dogs|dog_pack|cockroaches";

    [Header("Fraksiya bazalari")]
    public float supplyDays = 7f;   // egallangan bazaning omboridan necha kunda bir resurs olinadi

    class Entry
    {
        public PlaceDef def;
        public Transform marker;
        public RectTransform label;
        public Text text;
        public int baseSize;
    }

    class PlaceState
    {
        public int used;
        public float lastDay;
        public bool cleared;
                public float lastSupplyDay = -999f;
    }

    readonly List<Entry> entries = new List<Entry>();
    readonly Dictionary<string, PlaceState> states = new Dictionary<string, PlaceState>();
    PlaceDef current;
    bool started;

    public PlaceDef CurrentPlace { get { return current; } }
    public System.Action<PlaceDef> PlaceCleared;

    void Start()
    {
        if (cam == null) cam = Camera.main;
        if (travel == null || mapQuad == null)
        {
            Debug.LogError("PlaceLayer: Travel yoki Map Quad ulanmagan");
            enabled = false;
            return;
        }
        PlaceDatabase.Load();

        var canvas = UiKit.MakeCanvas("PlaceLabels", 5);
        var holder = new GameObject("PlaceMarkers").transform;

        foreach (var p in PlaceDatabase.All)
        {
            var go = new GameObject(p.name);
            go.transform.SetParent(holder, false);
            go.transform.position = LatLonToWorld(p.lat, p.lon);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = UiKit.Circle;
            sr.color = PlaceColor(p);
            sr.sortingOrder = 9;
            if (markerMaterial != null) sr.sharedMaterial = markerMaterial;

            var t = UiKit.NewText(p.name, canvas.transform, p.size >= 3 ? 28 : 24, TextAnchor.MiddleCenter);
            t.text = p.name;
            t.color = PlaceColor(p);
            var sh = t.gameObject.AddComponent<Shadow>();
            sh.effectColor = new Color(0f, 0f, 0f, 0.9f);
            sh.effectDistance = new Vector2(2f, -2f);
            var rt = t.rectTransform;
            rt.sizeDelta = new Vector2(320f, 40f);
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = false;
            t.alignment = TextAnchor.UpperCenter;
            rt.pivot = new Vector2(0.5f, 1f);   // yozuv nuqtadan pastga qarab

            entries.Add(new Entry { def = p, marker = go.transform, label = rt, text = t, baseSize = t.fontSize });
        }
        started = true;
    }

    static Color TypeColor(string type)
    {
        switch (type)
        {
            case "landmark": return new Color(1f, 0.82f, 0.3f);
            case "prison": return new Color(0.75f, 0.2f, 0.2f);
            default: return new Color(0.96f, 0.93f, 0.8f);
        }
    }
    static Color PlaceColor(PlaceDef p)
    {
        if (p.type == "base")
        {
            var f = FactionDatabase.Get(p.faction);
            if (f != null) return f.color;
        }
        return TypeColor(p.type);
    }
    Vector3 LatLonToWorld(float lat, float lon)
    {
        float u = (lon + 180f) / 360f;
        float v = (lat + 90f) / 180f;
        Vector3 s = mapQuad.lossyScale;
        return new Vector3(mapQuad.position.x + (u - 0.5f) * s.x,
                           mapQuad.position.y + (v - 0.5f) * s.y, -0.5f);
    }

    void Update()
    {
        if (!started) return;
        float size = cam.orthographicSize;
        float lscale = LabelScaleFor(size);

        foreach (var e in entries)
        {
            // belgi xaritaga yopishgan: yaqinlashganda kattalashadi, lekin chegaradan chiqmaydi
            float k = 0.02f + 0.008f * e.def.size;
            float ms = Mathf.Clamp(markerRefCamSize * k, size * k * markerMinMul, size * k * markerMaxMul);
            e.marker.localScale = Vector3.one * ms;

            Vector3 vp = cam.WorldToViewportPoint(e.marker.position);
            bool onScreen = vp.z > 0f && vp.x > -0.05f && vp.x < 1.05f && vp.y > -0.05f && vp.y < 1.05f;
            bool cityDetail = e.def.type == "city" && CitySystem.Instance != null;   // shaharni CitySystem chizadi
            if (e.marker.gameObject.activeSelf == cityDetail) e.marker.gameObject.SetActive(!cityDetail);
            // shahar nomini CityMapView yozadi, bu yerda ikkinchi marta yozilmaydi
            bool show = onScreen && !(e.def.type == "city" && CityMapView.Instance != null && CityMapView.Instance.isActiveAndEnabled);
            if (e.label.gameObject.activeSelf != show) e.label.gameObject.SetActive(show);
            if (show)
            {
                // yozuv joy belgisining (shahar bo'lsa, shahar doirasining) pastida
                Vector3 bottom = e.marker.position - new Vector3(0f, e.marker.localScale.y * 0.5f, 0f);
                Vector3 cc;
                float cr;
                if (e.def.type == "city" && CitySystem.Instance != null && CitySystem.Instance.Circle(e.def.id, out cc, out cr))
                    bottom = new Vector3(cc.x, cc.y - cr, e.marker.position.z);
                Vector3 bv = cam.WorldToViewportPoint(bottom);
                e.label.anchorMin = new Vector2(bv.x, bv.y);
                e.label.anchorMax = new Vector2(bv.x, bv.y);
                int fs = Mathf.RoundToInt(e.baseSize * lscale);
                if (e.text.fontSize != fs) e.text.fontSize = fs;
                e.label.anchoredPosition = new Vector2(0f, -labelGap);
            }
        }

        int cell = travel.PlayerCell;
        float lat = cell / 360 + 0.5f - 90f;
        float lon = cell % 360 + 0.5f - 180f;
        var p = PlaceDatabase.Nearest(lat, lon, placeRadiusKm);
        if (p != current)
        {
            current = p;
            if (p != null)
            {
                string m = "Siz " + p.name + " ga yetib keldingiz";
                if (!string.IsNullOrEmpty(p.landmark))
                    m += ". Diqqatga sazovor joy: " + p.landmark.Replace(";", ", ");
                travel.SetMessage(m);
            }
        }
    }
    // ---------- joy holati ----------

    PlaceState State(PlaceDef p)
    {
        PlaceState s;
        if (!states.TryGetValue(p.id, out s))
        {
            s = new PlaceState();
            states[p.id] = s;
        }
        return s;
    }

    public int MaxSearches(PlaceDef p)
    {
        return p.searches > 0 ? p.searches : p.size * 2 + 1;
    }

    void Regen(PlaceState s)
    {
        if (s.used <= 0 || searchRegenDays <= 0f) return;
        int back = Mathf.FloorToInt((travel.Days - s.lastDay) / searchRegenDays);
        if (back <= 0) return;
        s.used = Mathf.Max(0, s.used - back);
        s.lastDay += back * searchRegenDays;
    }

    public int SearchesLeft(PlaceDef p)
    {
        var s = State(p);
        Regen(s);
        return Mathf.Max(0, MaxSearches(p) - s.used);
    }

    public bool IsCleared(PlaceDef p)
    {
        return State(p).cleared;
    }

    bool Busy()
    {
        return travel.locked || travel.IsMoving || (stats != null && stats.IsDead);
    }

    public string SearchPlace()
    {
        var p = current;
        if (p == null || inventory == null) return "";
        if (Busy()) return "Hozir mumkin emas";
        if (p.type == "prison") return "Qamoqxonada qidirib bo'lmaydi";
        if (SearchesLeft(p) <= 0) return "Bu yerda hozircha boshqa hech narsa qolmagan";

        var s = State(p);
        if (s.used == 0) s.lastDay = travel.Days;
        s.used++;

        var reg = travel.CurrentRegion;
        string regId = reg != null ? reg.id : null;
        int n = Random.Range(1, 2 + p.size);
        var found = new List<string>();
        for (int i = 0; i < n; i++)
        {
            var d = ItemDatabase.RandomForCity(regId);
            if (d == null) continue;
            inventory.Add(d.id, 1);
            found.Add(d.name);
        }
        travel.AddDays(citySearchDays);

        string m = found.Count > 0 ? "Topildi: " + string.Join(", ", found) : "Hech narsa topilmadi";
        if (encounters != null && Random.value < citySearchDanger)
        {
            var opts = cityDangerEncounter.Split('|');
            string pick = opts[Random.Range(0, opts.Length)].Trim();
            if (encounters.StartEncounterById(pick, null))
                m += pick.Contains("dog") ? "\nItlar to'dasi hujum qildi!" : "\nTarakanlar hujum qildi!";
        }
        travel.SetMessage(m);
        return m;
    }

    public string Explore()
    {
        var p = current;
        if (p == null) return "";
        if (Busy()) return "Hozir mumkin emas";
        if (IsCleared(p)) return "Bu yer allaqachon tozalangan";

        if (string.IsNullOrEmpty(p.guard) || encounters == null)
        {
            State(p).cleared = true;
            if (PlaceCleared != null) PlaceCleared(p);
            return GiveReward(p);
        }

        var target = p;
        bool ok = encounters.StartEncounterById(p.guard, win =>
        {
            if (!win) return;
            State(target).cleared = true;
            if (PlaceCleared != null) PlaceCleared(target);
            travel.SetMessage(target.name + (target.type == "base" ? " egallandi! " : " tozalandi! ") + GiveReward(target));
        });
        return ok ? "Jang boshlanmoqda!" : "Hozir jang boshlab bo'lmaydi";
    }

    string GiveReward(PlaceDef p)
    {
        if (string.IsNullOrEmpty(p.reward) || inventory == null) return "";
        var names = new List<string>();
        foreach (var part in p.reward.Split(';'))
        {
            string[] kv = part.Split(':');
            if (kv[0].Trim().Length == 0) continue;
            int n = 1;
            if (kv.Length > 1) int.TryParse(kv[1].Trim(), out n);
            var d = ItemDatabase.Get(kv[0].Trim());
            if (d == null) continue;
            inventory.Add(d.id, n);
            names.Add(d.name + " x" + n);
        }
        return names.Count > 0 ? "Mukofot: " + string.Join(", ", names) : "";
    }

    // ---------- fraksiya bazalari ----------

    public float SupplyReadyIn(PlaceDef p)
    {
        var s = State(p);
        return Mathf.Max(0f, supplyDays - (travel.Days - s.lastSupplyDay));
    }

    public string CollectSupply()
    {
        var p = current;
        if (p == null || p.type != "base") return "";
        if (Busy()) return "Hozir mumkin emas";
        var s = State(p);
        if (!s.cleared) return "Avval bazani egallang";
        float wait = SupplyReadyIn(p);
        if (wait > 0f) return "Ombor hali to'lmagan: " + wait.ToString("0.0") + " kun qoldi";

        s.lastSupplyDay = travel.Days;
        string items = GiveItems(p.reward, 0.5f);
        string m = items.Length > 0 ? "Ombordan olindi: " + items : "Ombor bo'sh";
        travel.SetMessage(m);
        return m;
    }

    string GiveItems(string list, float factor)
    {
        if (string.IsNullOrEmpty(list) || inventory == null) return "";
        var names = new List<string>();
        foreach (var part in list.Split(';'))
        {
            string[] kv = part.Split(':');
            if (kv[0].Trim().Length == 0) continue;
            int n = 1;
            if (kv.Length > 1) int.TryParse(kv[1].Trim(), out n);
            n = Mathf.Max(1, Mathf.RoundToInt(n * factor));
            var d = ItemDatabase.Get(kv[0].Trim());
            if (d == null) continue;
            inventory.Add(d.id, n);
            names.Add(d.name + " x" + n);
        }
        return string.Join(", ", names);
    }

    // Yaqin atrofdagi hali egallanmagan baza fraksiyasi (patrullar uchun)
    public FactionDef PatrolFactionNear()
    {
        int cell = travel.PlayerCell;
        float lat = cell / 360 + 0.5f - 90f;
        float lon = cell % 360 + 0.5f - 180f;
        FactionDef best = null;
        float bestD = float.MaxValue;
        foreach (var p in PlaceDatabase.All)
        {
            if (p.type == "city" && CityMapView.Instance != null && CityMapView.Instance.isActiveAndEnabled) continue;   // shaharlarni CityMapView chizadi
            if (p.type != "base" || string.IsNullOrEmpty(p.faction)) continue;
            if (IsCleared(p)) continue;
            var f = FactionDatabase.Get(p.faction);
            if (f == null) continue;
            float d = PlaceDatabase.DistanceKm(lat, lon, p.lat, p.lon);
            if (d <= f.territoryKm && d < bestD)
            {
                bestD = d;
                best = f;
            }
        }
        return best;
    }

    // ---------- saqlash ----------

    public string SaveString()
    {
        var parts = new List<string>();
        foreach (var kv in states)
        {
            var s = kv.Value;
            if (s.used == 0 && !s.cleared) continue;
            parts.Add(string.Format(CultureInfo.InvariantCulture, "{0}:{1}:{2}:{3}:{4}",
                kv.Key, s.used, s.lastDay, s.cleared ? 1 : 0, s.lastSupplyDay));
        }
        return string.Join(";", parts);
    }

    public void LoadFromSave(string data)
    {
        states.Clear();
        if (string.IsNullOrEmpty(data)) return;
        foreach (var part in data.Split(';'))
        {
            string[] f = part.Split(':');
            if (f.Length < 4) continue;
            var s = new PlaceState();
            int.TryParse(f[1], out s.used);
            float.TryParse(f[2], NumberStyles.Float, CultureInfo.InvariantCulture, out s.lastDay);
            s.cleared = f[3] == "1";
            if (f.Length >= 5)
                float.TryParse(f[4], NumberStyles.Float, CultureInfo.InvariantCulture, out s.lastSupplyDay);
            states[f[0]] = s;
        }
    }
}