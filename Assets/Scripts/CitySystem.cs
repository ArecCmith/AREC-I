using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// ===== Shaharlar tizimi: boshqa tizimlar uchun yagona eshik =====
// GroundSystem, SaveSystem, DecorSystem va boshqalar shahar bilan faqat shu sinf orqali gaplashadi.
// Ichki qismlar: CityData (ma'lumot), CityMapView (xarita), CityInterior (shahar ichi),
// CitySearch (tanlash va qidiruv), CityMemory (xotira), PlateAlbum (raqamlar albomi).
public class CitySystem : MonoBehaviour
{
    public static CitySystem Instance { get; private set; }

    public TravelController travel;
    public SurvivalStats stats;
    public Inventory inventory;
    public PlaceLayer places;
    public GroundSystem ground;
    public EncounterSystem encounters;
    public ProgressionSystem progression;
    public CityMapView mapView;
    public Camera cam;

    [Header("Shahar ichi")]
    public float detailFrac = 0.12f;          // shuncha yaqinlashganda binolarni bosish mumkin
    public float labelScale = 0.012f;
    public float walkBaseDays = 0.01f;
    public float walkDaysPerRadius = 0.03f;
    public int maxStacks = 10;
    public Color highlightColor = new Color(0.55f, 1f, 0.45f, 1f);
    public float highlightWidth = 0.004f;
    public float fingerFrac = 0.03f;     // mashinani bosishda barmoq xatosi (ekran yarmiga nisbatan)

    [Header("Albom")]
    public float healthPerPlate = 2f;

    readonly CityMemory memory = new CityMemory();
    readonly PlateAlbum album = new PlateAlbum();
    CityInterior interior;
    CitySearch search;
    CityInfo current;
    Vector3 localPos;
    bool hasLocal;
    Coroutine building;              // shahar yig'ilayotgan paytdagi ish

    public int Version { get { return mapView != null ? mapView.Version : 0; } }
    public bool HasLocal { get { return hasLocal; } }
    public Vector3 LocalPos { get { return localPos; } }
    public CityInfo Current { get { return current; } }

    void Awake() { Instance = this; }

    void Start()
    {
        if (cam == null) cam = Camera.main;
        if (mapView == null) mapView = FindFirstObjectByType<CityMapView>();
        if (travel == null || mapView == null || cam == null)
        {
            Debug.LogError("CitySystem: Travel, Camera yoki CityMapView topilmadi");
            enabled = false;
            return;
        }
        CityData.Load();
        interior = new CityInterior();
        search = new CitySearch(interior, memory)
        {
            maxStacks = maxStacks,
            highlightColor = highlightColor,
            highlightWidth = highlightWidth
        };
        album.healthPerPlate = healthPerPlate;
        album.Apply(progression);
        travel.TapHooks.Add(OnTap);
        StartCoroutine(HookSafe());
    }

    void OnDestroy()
    {
        if (travel != null) travel.TapHooks.Remove(OnTap);
        if (search != null) search.Dispose();
        if (interior != null) interior.Dispose();
        if (Instance == this) Instance = null;
    }

    // shahar (100 ming+) bor kataklarda tasodifiy to'qnashuv bo'lmaydi
    IEnumerator HookSafe()
    {
        yield return null;
        if (encounters == null) yield break;
        var prev = encounters.SafeAt;
        encounters.SafeAt = cell => (prev != null && prev(cell)) || IsCityCell(cell);
    }

    bool IsCityCell(int cell)
    {
        foreach (var c in CityData.InCell(cell)) if (c.size >= 2) return true;
        return false;
    }

    // ---------- kirish va chiqish ----------

    CityInfo CityAt(Vector2 p, int cell)
    {
        int cx = cell % 360, cy = cell / 360;
        CityInfo best = null;
        float bestD = float.MaxValue;
        for (int dy = -1; dy <= 1; dy++)
            for (int dx = -1; dx <= 1; dx++)
            {
                int y = cy + dy;
                if (y < 0 || y > 179) continue;
                int x = (cx + dx + 360) % 360;
                foreach (var c in CityData.InCell(y * 360 + x))
                {
                    float d = ((Vector2)mapView.Center(c) - p).magnitude;
                    if (d <= mapView.Radius(c) && d < bestD) { best = c; bestD = d; }
                }
            }
        return best;
    }

    void Enter(CityInfo c, Vector2 mp)
    {
        current = c;
        hasLocal = true;
        localPos = new Vector3(mp.x, mp.y, mapView.Center(c).z);
        search.Clear();
        building = StartCoroutine(BuildCity(c, mp));
    }

    // shahar tayyor bo'lguncha xaritadagi muqovasi ko'rinib turadi
    IEnumerator BuildCity(CityInfo c, Vector2 mp)
    {
        Vector3 center = mapView.Center(c);
        var it = interior.Build(c, center, mapView.Radius(c));
        while (it.MoveNext()) yield return it.Current;
        building = null;
        if (current != c || !interior.Ready) yield break;

        foreach (var sp in interior.spots)
            if (memory.IsSearched(c.id, sp.key)) interior.MarkDone(sp);
        mapView.SetInside(c);

        int i = interior.FindAt(mp - (Vector2)center, 0f);
        if (i >= 0)
        {
            search.Select(i);
            travel.SetMessage(search.Title() + (search.CurSearched ? " (qidirilgan)" : ". «Qidirish» tugmasini bosing"));
        }
        else travel.SetMessage(c.name + ": qidirish uchun binoni bosing");
    }

    void Leave()
    {
        if (building != null) StopCoroutine(building);
        building = null;
        if (search != null) search.Clear();
        if (interior != null) interior.Clear();
        if (mapView != null) mapView.SetInside(null);
        current = null;
        hasLocal = false;
        if (travel != null) travel.SetMarkerOverride(null);
    }

    // ---------- har kadr ----------

    void Update()
    {
        if (travel == null || interior == null) return;
        float half = cam.orthographicSize;

        if (current != null && interior.Root != null)
        {
            float sc = mapView.ScaleOf(current);
            if (Mathf.Abs(interior.Root.localScale.x - sc) > 0.0001f) interior.Root.localScale = Vector3.one * sc;
            search.SetVisible(interior.R / half > detailFrac);
            search.ScaleLabel(half * labelScale);
        }

        if (travel.IsMoving)
        {
            if (current != null) Leave();
            return;
        }
        if (stats != null && stats.IsDead) return;

        Vector2 mp = travel.MarkerPos;
        if (current != null)
        {
            if (((Vector2)mapView.Center(current) - mp).magnitude > mapView.Radius(current)) Leave();   // masalan, yuklangandan keyin
            return;
        }
        var c = CityAt(mp, travel.PlayerCell);
        if (c != null) Enter(c, mp);
    }

    // shahar ichida binoni bosish: o'yinchi o'sha binoga boradi
    bool OnTap(Vector3 w)
    {
        if (current == null || !interior.Ready || travel.locked || (stats != null && stats.IsDead)) return false;
        float half = cam.orthographicSize;
        Vector2 center = mapView.Center(current);
        var d = (Vector2)w - center;
        if (d.magnitude > interior.R || interior.R / half <= detailFrac) return false;

        int best = interior.FindAt(d, half * fingerFrac);
        if (best < 0)
        {
            search.Clear();   // bo'sh joy: oddiy yurish
            return false;
        }
        if (best == search.Selected) return true;

        var prev = search.Cur;
        Vector2 from = prev != null ? prev.pos : (Vector2)localPos - center;
        var target = interior.spots[best];
        float dist = (target.pos - from).magnitude / interior.R;
        search.Select(best);
        localPos = new Vector3(center.x + target.pos.x, center.y + target.pos.y, localPos.z);
        travel.SetMarkerOverride(new Vector3(localPos.x, localPos.y, -1f));
        travel.AddDays(walkBaseDays + walkDaysPerRadius * dist);
        travel.SetMessage(search.Title() + (search.CurSearched ? " (qidirilgan)" : ". «Qidirish» tugmasini bosing"));
        return true;
    }

    // ---------- qidiruv oynasi uchun (GroundSystem) ----------

    public bool HasSpot { get { return search != null && search.Cur != null; } }
    // tanlangan bino (yoki uning qismi, mashina) ning o'zgarmas nomi: "shahar#raqam"
    public string SpotKey { get { return HasSpot && current != null ? current.id + "#" + search.Cur.key : null; } }
    public bool SpotIsCar { get { return HasSpot && search.Cur.car; } }
    public string SpotTitle() { return search != null ? search.Title() : ""; }
    public string SpotSig() { return current == null || search == null ? "-" : search.Sig(); }
    public string SpotInfo(float minutes) { return search != null ? search.Info(minutes) : ""; }
    public List<KeyValuePair<string, int>> SpotContents() { return search != null ? search.ContentsForUi() : null; }
    public bool SpotSearched { get { return search != null && search.CurSearched; } }
    public List<string> SpotLoot() { return search != null ? search.LootIds() : null; }

    public string SearchSpot(float days)
    {
        if (search == null || ground == null) return "";
        if (travel.locked || (stats != null && stats.IsDead)) return "Hozir mumkin emas";
        return search.Search(ground, travel, stats, days);
    }

    // ---------- xarita (PlaceLayer, DecorSystem) ----------

    public bool Circle(string id, out Vector3 center, out float radius)
    {
        if (mapView != null) return mapView.Circle(id, out center, out radius);
        center = Vector3.zero;
        radius = 0f;
        return false;
    }

    public void CollectZones(Vector2 c, float hw, float hh, float mul, List<Vector3> outZones)
    {
        if (mapView != null) mapView.CollectZones(c, hw, hh, mul, outZones);
        else outZones.Clear();
    }

    // ---------- raqamlar albomi ----------

    public static string PlateId(string country) { return PlateAlbum.PlateId(country); }

    public string CurrentPlateId()
    {
        if (current == null || string.IsNullOrEmpty(current.country)) return null;
        string id = PlateAlbum.PlateId(current.country);
        return ItemDatabase.Get(id) != null ? id : null;
    }

    public bool HasPlate(string itemId) { return album.Has(itemId); }
    public int PlateCount { get { return album.Count; } }
    public List<string> Countries() { return PlateAlbum.Countries(); }
    public string PutInAlbum(string itemId) { return album.Put(itemId, inventory, progression); }

    // ---------- saqlash ----------

    public string SaveString()
    {
        return "v3;" + memory.Save() + "|" + album.Save();
    }

    public void LoadSave(string data)
    {
        if (current != null) Leave();
        string[] halves = (data ?? "").Split('|');
        if (halves[0].StartsWith("v3")) memory.Load(halves[0].Length > 3 ? halves[0].Substring(3) : "");
        else memory.Clear();   // eski shaharlardagi binolar endi boshqa joyda
        album.Load(halves.Length > 1 ? halves[1] : "", progression);
    }
}