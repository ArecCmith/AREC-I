using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

public class GroundSystem : MonoBehaviour
{
    public TravelController travel;
    public SurvivalStats stats;
    public Inventory inventory;
    public EncounterSystem encounters;
    public PlaceLayer places;
    public RestSystem rest;
    public SpoilageSystem spoilage;
    public CitySystem city;
    public RadiationSystem radiation;
    public WoodcutWindow woodWindow;
    public FishingWindow fishWindow;
    public Camera cam;
    public Material markerMaterial;   // Marker (Sprites/Default)

    [Header("Qidirish")]
    public float searchDays = 0.25f;
    [Header("Daraxt kesish")]
    public int[] woodBiomes = { 2 };   // faqat o'rmon
    public string woodItem = "wood";
    public int woodMin = 3, woodMax = 5;
    public float woodHours = 1f;
    public float woodEnergy = 5f;
    public bool needAxe = true;
    public string axeItem = "axe";
    [Header("Tun")]
    public float startHour = 8f;        // o'yin 08:00 da boshlanadi
    public float nightStart = 20f;
    public float nightEnd = 6f;
    public float nightSearchMul = 2f;   // tunda qidiruv vaqti necha baravar ko'p

    public bool IsNight()
    {
        if (travel == null) return false;
        float h = Mathf.Repeat(startHour + travel.Days * 24f, 24f);
        return h >= nightStart || h < nightEnd;
    }
    [Range(0f, 1f)] public float findChance = 0.85f;
    [Range(0f, 1f)] public float doubleChance = 0.2f;

    [Header("Ovlash va baliqchilik")]
    public float huntDays = 0.1f;
    [Header("Ov oynasi: bir qidiruv narxi")]
    public float huntSearchHours = 1f;
    public float huntSearchEnergy = 5f;

    [Header("Oyna ko'rinishi")]
    public float topOffset = 110f;
    public float bottomOffset = 140f;
    public int columns = 7;
    public Color paperTint = new Color(0.88f, 0.78f, 0.6f, 1f);
    public Color gridLine = new Color(0.35f, 0.25f, 0.15f, 0.45f);
    public Rect huntLeft = new Rect(0.078f, 0.286f, 0.327f, 0.594f);
    public Rect huntMid = new Rect(0.469f, 0.303f, 0.062f, 0.556f);
    public Rect huntRight = new Rect(0.596f, 0.286f, 0.323f, 0.594f);
    public Rect huntExit = new Rect(0.078f, 0.115f, 0.329f, 0.106f);
    public Rect huntButtons = new Rect(0.592f, 0.115f, 0.330f, 0.106f);
    public float fishDays = 0.25f;
    [Range(0f, 1f)] public float fishChance = 0.7f;
    public string fishItem = "fish";
    public string[] rodItems = { "fishing_rod", "homemade_fishing_rod" };   // avval birinchisi ishlatiladi
    public string baitTag = "bait";                                         // xo'rak: aynigan ovqat, yog', qotgan non

    [Header("Olov va quduq")]
    public float campfireHours = 6f;
    public float stoveFireHours = 24f;
    public float wellDays = 0.05f;
    public string coalItem = "coal";
    public int coalPerFire = 5;          // olov o'chganda qoladigan ko'mir

    [Header("Tozalash stansiyasi")]
    public string stationCost = "gasoline:50;activated_charcoal:100;antibiotics:10";
    public string stationOutput = "water_bottle";
    public int stationCount = 100;
    public float stationHours = 1f;

    [Header("Jasadlar")]
    public float corpseRotDays = 3f;
    public float butcherDays = 0.1f;
    public bool showGroundDots = false;   // yerdagi oddiy narsalar uchun xaritada doira chizilsinmi

    [Header("Mashinalar")]
    [Range(0f, 1f)] public float fuelChance = 0.7f;
    public float fuelDays = 0.05f;

    [Header("Issiqxona")]
    public float greenhouseDays = 90f;
    public int seedsPerGreenhouse = 10;
    public int seedsPerFruit = 3;
    public float seedDays = 0.05f;
    public float plantDays = 0.1f;

    static readonly string[] BiomeNames = { "Cho'l", "Dasht", "O'rmon", "Tundra", "Muz" };
    static readonly Color BuildingCard = new Color(0.36f, 0.30f, 0.18f, 1f);

    readonly Dictionary<int, Dictionary<string, int>> ground = new Dictionary<int, Dictionary<string, int>>();
    readonly Dictionary<int, Transform> markers = new Dictionary<int, Transform>();
    readonly Dictionary<int, string> markerKind = new Dictionary<int, string>();
    readonly Dictionary<int, float> markerSize = new Dictionary<int, float>();
    readonly Dictionary<int, float> fireUntil = new Dictionary<int, float>();
    string selectedBuilding;
    GameObject bActionBtn;
    Text bActionText;
    GameObject bTakeBtn;
    readonly Dictionary<string, float> corpseDay = new Dictionary<string, float>();
    float rotTimer;
    Text bTakeText;
    int seedIndex;

    class Planting
    {
        public string seed;
        public int count;
        public float day;
    }
    readonly Dictionary<int, Planting> plantings = new Dictionary<int, Planting>();

    // mashina ichidan topiladigan narsalar (vehicles.csv)
    class VehicleLoot
    {
        public float days = 0.1f;
        public int min, max = 2;
        public List<KeyValuePair<string, float>> loot = new List<KeyValuePair<string, float>>();
    }
    readonly Dictionary<string, VehicleLoot> vehicleLoot = new Dictionary<string, VehicleLoot>();

    bool open;
    string lastSig;
    string note = "";
    GameObject root, fishBtn, woodBtn;
    RectTransform content;
    Text leftTitle;
    GameObject takeAllBtn;
    bool insideMode;   // shahardagi bino ichi ko'rsatilmoqda
    Text titleText, findText, meetText, noteText;
    Text meetHead;
    RectTransform findRow, meetRow, meetView;
    GameObject sepLine;
    RectTransform lootGrid;   // shahardagi bino: topiladigan narsalar 2 x 5
    Text spotText;
    TownFaction facHere;            // o'yinchi turgan fraksiya
    GameObject searchGo, huntGo;    // «Qidirish» va «Ovlash» tugmalari
    Image facImage;                 // o'ng tomonda fraksiya rasmi
    GameObject facBtn;              // «Kirish»
    GameObject tokenBtn;            // halok bo'lgan joy: «Jeton»
    DeathSystem deathRef;
    DeathSystem Death { get { if (deathRef == null) deathRef = FindFirstObjectByType<DeathSystem>(); return deathRef; } }

    public bool IsOpen { get { return open; } }
    public Dictionary<int, Dictionary<string, int>> AllGround { get { return ground; } }

    public void ReplaceOnGround(int cell, string from, string to)
    {
        var c = CellItems(cell, false);
        int n;
        if (c == null || !c.TryGetValue(from, out n)) return;
        c.Remove(from);
        AddToGround(cell, to, n);
    }

    public void Toggle()
    {
        if (!open && FactionMapView.Instance != null && FactionMapView.Instance.InBurnedZone())
        {
            Toast.Show("Bu yer kulga aylangan. Bu yerda hech narsa qilib bo'lmaydi");
            return;
        }
        open = !open;
        lastSig = null;
        note = "";
        if (open && inventory != null) inventory.Close();
    }

    public void Close() { open = false; }

    void Start()
    {
        if (cam == null) cam = Camera.main;
        if (rest != null) rest.HouseAt = HasHouse;
        if (encounters != null) encounters.SafeAt = HasHouse;
        LoadVehicles();
        BuildUi();
        if (woodWindow == null) woodWindow = GetComponent<WoodcutWindow>();
        if (woodWindow == null) woodWindow = gameObject.AddComponent<WoodcutWindow>();
        woodWindow.ground = this;
        if (fishWindow == null) fishWindow = GetComponent<FishingWindow>();
        if (fishWindow == null) fishWindow = gameObject.AddComponent<FishingWindow>();
        fishWindow.ground = this;
        root.SetActive(false);
    }

    public bool Busy()
    {
        return travel == null || travel.locked || travel.IsMoving || (stats != null && stats.IsDead);
    }

    // ---------- uylar va binolar ----------

    static bool HasTag(ItemDef d, string tag)
    {
        if (d == null || string.IsNullOrEmpty(d.tags)) return false;
        foreach (var t in d.tags.Split(';')) if (t.Trim() == tag) return true;
        return false;
    }

    public static bool IsBuilding(ItemDef d)
    {
        return d != null && (d.type == "building" || HasTag(d, "house") || HasTag(d, "structure") ||
                     HasTag(d, "wreck") || TagValue(d, "contents") != null);
    }

    static int Tier(ItemDef d)
    {
        if (d == null || string.IsNullOrEmpty(d.tags)) return 0;
        foreach (var t in d.tags.Split(';'))
        {
            string s = t.Trim();
            int n;
            if (s.StartsWith("tier") && int.TryParse(s.Substring(4), out n)) return n;
        }
        return HasTag(d, "house") ? 1 : 0;
    }

    public ItemDef BestHouse(int cell)
    {
        var c = CellItems(cell, false);
        if (c == null) return null;
        ItemDef best = null;
        int bt = 0;
        foreach (var kv in c)
        {
            var d = ItemDatabase.Get(kv.Key);
            if (!HasTag(d, "house")) continue;
            int t = Tier(d);
            if (t > bt) { bt = t; best = d; }
        }
        return best;
    }

    public bool HasHouse(int cell) { return BestHouse(cell) != null; }

    // Radiatsiya tizimi uchun
    public bool IsRadProtected(int cell)
    {
        var c = CellItems(cell, false);
        if (c == null) return false;
        foreach (var kv in c)
        {
            var d = ItemDatabase.Get(kv.Key);
            if (HasTag(d, "house") && HasTag(d, "radproof")) return true;
        }
        return false;
    }

    // Podval: shu katakdagi ovqat necha baravar sekin buziladi (yo'q bo'lsa 1)
    public float StorageAt(int cell)
    {
        var c = CellItems(cell, false);
        if (c == null) return 1f;
        float best = 1f;
        foreach (var kv in c)
        {
            float v;
            string s = TagValue(ItemDatabase.Get(kv.Key), "storage");
            if (s != null && float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v)) best = Mathf.Max(best, v);
        }
        return best;
    }

    // olov o'chganda ko'mir qoladi
    void CheckFires()
    {
        if (travel == null || fireUntil.Count == 0) return;
        List<int> done = null;
        foreach (var kv in fireUntil)
            if (kv.Value <= travel.Days) { if (done == null) done = new List<int>(); done.Add(kv.Key); }
        if (done == null) return;
        foreach (var cell in done)
        {
            fireUntil.Remove(cell);
            AddToGround(cell, coalItem, coalPerFire);
            if (cell == travel.PlayerCell)
            {
                var cd = ItemDatabase.Get(coalItem);
                note = "Olov o'chdi: " + (cd != null ? cd.name : coalItem) + " x" + coalPerFire + " qoldi";
            }
        }
        lastSig = null;
    }

    // ---------- tozalash stansiyasi ----------
    List<KeyValuePair<string, int>> StationCost()
    {
        var l = new List<KeyValuePair<string, int>>();
        foreach (var p in stationCost.Split(';'))
        {
            var kv = p.Split(':');
            int n;
            if (kv.Length >= 2 && int.TryParse(kv[1], out n)) l.Add(new KeyValuePair<string, int>(kv[0].Trim(), n));
        }
        return l;
    }

    string StationCostText()
    {
        var parts = new List<string>();
        foreach (var kv in StationCost())
        {
            var d = ItemDatabase.Get(kv.Key);
            parts.Add((d != null ? d.name : kv.Key) + " " + inventory.Count(kv.Key) + "/" + kv.Value);
        }
        return string.Join("\n", parts);
    }

    void RunStation()
    {
        foreach (var kv in StationCost())
            if (inventory.Count(kv.Key) < kv.Value) { note = "Material yetarli emas"; return; }
        foreach (var kv in StationCost()) inventory.Remove(kv.Key, kv.Value);
        AddToGround(travel.PlayerCell, stationOutput, stationCount);
        travel.AddDays(stationHours / 24f);
        var o = ItemDatabase.Get(stationOutput);
        note = "Stansiya ishladi: " + (o != null ? o.name : stationOutput) + " x" + stationCount + " (yerda)";
    }

    // ---------- yerdagi narsalar ----------

    Dictionary<string, int> CellItems(int cell, bool create)
    {
        Dictionary<string, int> c;
        if (!ground.TryGetValue(cell, out c) && create)
        {
            c = new Dictionary<string, int>();
            ground[cell] = c;
        }
        return c;
    }

    public bool HasOnGround(int cell, string id)
    {
        var c = CellItems(cell, false);
        int n;
        return c != null && c.TryGetValue(id, out n) && n > 0;
    }

    public void AddToGround(int cell, string id, int n)
    {
        if (n <= 0 || ItemDatabase.Get(id) == null) return;
        var c = CellItems(cell, true);
        int had;
        c.TryGetValue(id, out had);
        c[id] = had + n;
        if (IsCorpse(ItemDatabase.Get(id)) && travel != null) corpseDay[cell + ":" + id] = travel.Days;
        UpdateMarker(cell);
        lastSig = null;
    }

    public void DropFromInventory(string id, int n)
    {
        if (Busy()) return;
        n = Mathf.Min(n, inventory.Count(id));
        if (n <= 0) return;
        inventory.Remove(id, n);
        AddToGround(travel.PlayerCell, id, n);
    }

    void Take(string id)
    {
        var def = ItemDatabase.Get(id);
        if (IsBuilding(def) || IsCorpse(def))
        {
            selectedBuilding = selectedBuilding == id ? null : id;
            lastSig = null;
            return;
        }
        TakeStack(id);
    }

    void TakeStack(string id)
    {
        int cell = travel.PlayerCell;
        var c = CellItems(cell, false);
        int n;
        if (c == null || !c.TryGetValue(id, out n)) return;
        if (IsBuilding(ItemDatabase.Get(id))) return;
        c.Remove(id);
        corpseDay.Remove(cell + ":" + id);
        inventory.Add(id, n);
        if (c.Count == 0) ground.Remove(cell);
        if (selectedBuilding == id) selectedBuilding = null;
        UpdateMarker(cell);
        lastSig = null;
    }

    void TakeAll()
    {
        var c = CellItems(travel.PlayerCell, false);
        if (c == null) return;
        foreach (var id in new List<string>(c.Keys))
            if (!IsBuilding(ItemDatabase.Get(id))) TakeStack(id);
        note = "Narsalar olindi";
    }

    // ---------- olov ----------

    public bool HasStructure(int cell, string id)
    {
        var c = CellItems(cell, false);
        int n;
        return c != null && c.TryGetValue(id, out n) && n > 0;
    }

    public float FireHoursLeft(int cell)
    {
        float u;
        if (travel == null || !fireUntil.TryGetValue(cell, out u)) return 0f;
        return Mathf.Max(0f, (u - travel.Days) * 24f);
    }

    public bool FireAt(int cell) { return FireHoursLeft(cell) > 0f; }

    public void LightFire(int cell)
    {
        float h = HasStructure(cell, "stove") ? stoveFireHours : campfireHours;
        fireUntil[cell] = travel.Days + h / 24f;
        lastSig = null;
    }

    bool TakeWood(int n, string prefer)
    {
        var counts = new Dictionary<string, int>();
        int total = 0;
        foreach (var part in inventory.SaveString().Split(';'))
        {
            string[] kv = part.Split(':');
            int k;
            if (kv.Length >= 2 && int.TryParse(kv[1], out k) && HasTag(ItemDatabase.Get(kv[0]), "wood"))
            {
                counts[kv[0]] = k;
                total += k;
            }
        }
        if (total < n) return false;
        int left = n;
        if (prefer != null && counts.ContainsKey(prefer))
        {
            int t = Mathf.Min(left, counts[prefer]);
            inventory.Remove(prefer, t);
            left -= t;
            counts.Remove(prefer);
        }
        foreach (var kv in counts)
        {
            if (left <= 0) break;
            int t = Mathf.Min(left, kv.Value);
            inventory.Remove(kv.Key, t);
            left -= t;
        }
        return true;
    }

    public bool LightFireFromInventory(string preferWood)
    {
        if (Busy()) return false;
        if (!TakeWood(5, preferWood)) return false;
        LightFire(travel.PlayerCell);
        travel.SetMessage("Olov yoqildi: " + Mathf.RoundToInt(FireHoursLeft(travel.PlayerCell)) + " soat yonadi");
        return true;
    }

    public string FireString()
    {
        var parts = new List<string>();
        foreach (var kv in fireUntil)
            if (travel != null && kv.Value > travel.Days)
                parts.Add(kv.Key + ":" + kv.Value.ToString(CultureInfo.InvariantCulture));
        return string.Join(";", parts);
    }

    public void LoadFire(string s)
    {
        fireUntil.Clear();
        if (string.IsNullOrEmpty(s)) return;
        foreach (var part in s.Split(';'))
        {
            string[] kv = part.Split(':');
            int cell;
            float u;
            if (kv.Length >= 2 && int.TryParse(kv[0], out cell) &&
                float.TryParse(kv[1], NumberStyles.Float, CultureInfo.InvariantCulture, out u))
                fireUntil[cell] = u;
        }
    }
    // ---------- jasadlar va maydalash ----------

    static bool IsCorpse(ItemDef d) { return HasTag(d, "corpse"); }

    class YieldEntry
    {
        public string id;
        public int n;
        public float chance;
    }

    // butcher: "temir:4;akkumulyator:1@50;plate:1@80" (@ = foiz, plate = shu davlat raqami)
    List<YieldEntry> Yields(ItemDef d)
    {
        var res = new List<YieldEntry>();
        if (d == null || string.IsNullOrEmpty(d.butcher)) return res;
        foreach (var part in d.butcher.Split(';'))
        {
            string p = part.Trim();
            if (p.Length == 0) continue;
            float chance = 100f;
            int at = p.IndexOf('@');
            if (at >= 0)
            {
                float.TryParse(p.Substring(at + 1), NumberStyles.Float, CultureInfo.InvariantCulture, out chance);
                p = p.Substring(0, at);
            }
            string[] kv = p.Split(':');
            string id = kv[0].Trim();
            if (id == "plate") id = city != null ? city.CurrentPlateId() : null;
            int n = 1;
            if (kv.Length > 1) int.TryParse(kv[1].Trim(), out n);
            if (id != null && ItemDatabase.Get(id) != null && n > 0)
                res.Add(new YieldEntry { id = id, n = n, chance = chance });
        }
        return res;
    }

    string YieldText(ItemDef d)
    {
        var parts = new List<string>();
        foreach (var y in Yields(d))
            parts.Add(ItemDatabase.Get(y.id).name + " x" + y.n + (y.chance < 100f ? " (" + Mathf.RoundToInt(y.chance) + "%)" : ""));
        return parts.Count > 0 ? string.Join(", ", parts) : "-";
    }

    List<YieldEntry> Roll(ItemDef d)
    {
        var res = new List<YieldEntry>();
        float meat = 1f + AbilityBonus.Get("meat_bonus") / 100f;
        foreach (var y in Yields(d))
        {
            if (Random.value * 100f >= y.chance) continue;
            int n = y.n;
            if (y.id == "raw_meat" || y.id == "mutant_meat") n = Mathf.Max(1, Mathf.RoundToInt(n * meat));
            res.Add(new YieldEntry { id = y.id, n = n, chance = y.chance });
        }
        return res;
    }

    static string RollText(List<YieldEntry> list)
    {
        var parts = new List<string>();
        foreach (var y in list) parts.Add(ItemDatabase.Get(y.id).name + " x" + y.n);
        return parts.Count > 0 ? string.Join(", ", parts) : "hech narsa";
    }

    string ContentsText(ItemDef d)
    {
        var parts = new List<string>();
        string s = TagValue(d, "contents");
        if (s != null)
            foreach (var e in s.Split('|'))
            {
                var kv = e.Split(':');
                var it = ItemDatabase.Get(kv[0].Trim());
                if (it != null) parts.Add(it.name + (kv.Length > 1 ? " " + kv[1].Trim() : ""));
            }
        return parts.Count > 0 ? string.Join(", ", parts) : "-";
    }

    // odam jasadi: qidirilsa narsalari yerga tushadi, jasad yo'qoladi
    void SearchBody(string id)
    {
        int cell = travel.PlayerCell;
        var c = CellItems(cell, false);
        int n;
        if (c == null || !c.TryGetValue(id, out n) || n <= 0) return;
        var d = ItemDatabase.Get(id);
        if (n == 1) { c.Remove(id); selectedBuilding = null; }
        else c[id] = n - 1;
        var got = new List<string>();
        string s = TagValue(d, "contents");
        if (s != null)
            foreach (var e in s.Split('|'))
            {
                var kv = e.Split(':');
                string iid = kv[0].Trim();
                var it = ItemDatabase.Get(iid);
                if (it == null) continue;
                int k = kv.Length > 1 ? RollRange(kv[1]) : 1;
                if (k <= 0) continue;
                AddToGround(cell, iid, k);
                got.Add(it.name + " x" + k);
            }
        travel.AddDays(butcherDays);
        note = d.name + " qidirildi: " + (got.Count > 0 ? string.Join(", ", got) : "hech narsa");
        UpdateMarker(cell);
        lastSig = null;
    }

    static int RollRange(string s)
    {
        s = s.Trim();
        int a, b;
        int dash = s.IndexOf('-');
        if (dash > 0 && int.TryParse(s.Substring(0, dash), out a) && int.TryParse(s.Substring(dash + 1), out b))
            return Random.Range(a, b + 1);
        return int.TryParse(s, out a) ? a : 0;
    }

    void ButcherOnGround(string id)
    {
        int cell = travel.PlayerCell;
        var c = CellItems(cell, false);
        int n;
        if (c == null || !c.TryGetValue(id, out n) || n <= 0) return;
        var d = ItemDatabase.Get(id);
        if (n == 1)
        {
            c.Remove(id);
            corpseDay.Remove(cell + ":" + id);
            selectedBuilding = null;
        }
        else c[id] = n - 1;
        var got = Roll(d);
        foreach (var y in got) AddToGround(cell, y.id, y.n);
        travel.AddDays(butcherDays);
        note = d.name + " maydalandi: " + RollText(got);
        UpdateMarker(cell);
        lastSig = null;
    }

    public string ButcherFromInventory(string id)
    {
        if (Busy() || !inventory.Has(id)) return "Hozir mumkin emas";
        var d = ItemDatabase.Get(id);
        inventory.Remove(id, 1);
        var got = Roll(d);
        foreach (var y in got) inventory.Add(y.id, y.n);
        travel.AddDays(butcherDays);
        return d.name + " maydalandi: " + RollText(got);
    }

    // ---------- mashinalar: yoqilg'i -> qidirish -> maydalash ----------

    void LoadVehicles()
    {
        vehicleLoot.Clear();
        var ta = Resources.Load<TextAsset>("Data/vehicles");
        if (ta == null) { Debug.LogWarning("vehicles.csv topilmadi"); return; }
        var lines = ta.text.Split('\n');
        for (int li = 1; li < lines.Length; li++)
        {
            var c = lines[li].Trim().Split(',');
            if (c.Length < 5) continue;
            var v = new VehicleLoot();
            float.TryParse(c[1], NumberStyles.Float, CultureInfo.InvariantCulture, out v.days);
            int.TryParse(c[2], out v.min);
            int.TryParse(c[3], out v.max);
            foreach (var part in c[4].Split(';'))
            {
                var kv = part.Split(':');
                float ch;
                if (kv.Length >= 2 && float.TryParse(kv[1], NumberStyles.Float, CultureInfo.InvariantCulture, out ch) &&
                    ItemDatabase.Get(kv[0].Trim()) != null)
                    v.loot.Add(new KeyValuePair<string, float>(kv[0].Trim(), ch));
            }
            vehicleLoot[c[0].Trim()] = v;
        }
    }

    VehicleLoot LootOf(ItemDef car)
    {
        string baseId = TagValue(car, "icon") ?? car.id;
        VehicleLoot v;
        return vehicleLoot.TryGetValue(baseId, out v) ? v : null;
    }

    string VehicleLootText(ItemDef car)
    {
        var v = LootOf(car);
        if (v == null || v.loot.Count == 0) return "-";
        var sb = new System.Text.StringBuilder();
        foreach (var kv in v.loot) sb.Append(ItemDatabase.Get(kv.Key).name + "  " + Mathf.RoundToInt(kv.Value) + "%\n");
        sb.Append("Vaqt: " + Mathf.Max(1, Mathf.RoundToInt(v.days * 24f)) + " soat");
        return sb.ToString();
    }

    void TakeFuel(ItemDef car)
    {
        int cell = travel.PlayerCell;
        var c = CellItems(cell, false);
        int n;
        if (c == null || !c.TryGetValue(car.id, out n) || n <= 0) return;
        string empty = TagValue(car, "empty");
        int maxFuel;
        int.TryParse(TagValue(car, "fuel"), out maxFuel);
        if (n == 1) c.Remove(car.id);
        else c[car.id] = n - 1;
        AddToGround(cell, empty, 1);
        int got = Random.value < fuelChance ? Random.Range(1, Mathf.Max(1, maxFuel) + 1) : 0;
        if (got > 0) inventory.Add("fuel", got);
        travel.AddDays(fuelDays);
        selectedBuilding = empty;
        note = got > 0 ? "Yoqilg'i olindi: " + got + " ta" : "Bak bo'sh ekan";
        UpdateMarker(cell);
        lastSig = null;
    }

    void SearchVehicle(ItemDef car)
    {
        int cell = travel.PlayerCell;
        var c = CellItems(cell, false);
        int n;
        if (c == null || !c.TryGetValue(car.id, out n) || n <= 0) return;
        string wreck = TagValue(car, "searched");
        if (n == 1) c.Remove(car.id);
        else c[car.id] = n - 1;
        AddToGround(cell, wreck, 1);

        var v = LootOf(car);
        var found = new List<string>();
        if (v != null)
        {
            foreach (var kv in v.loot) if (Random.value * 100f < kv.Value) found.Add(kv.Key);
            while (found.Count > v.max) found.RemoveAt(Random.Range(0, found.Count));
            int guard = 0;
            while (found.Count < v.min && v.loot.Count > 0 && guard++ < 10)
                found.Add(v.loot[Random.Range(0, v.loot.Count)].Key);
        }
        var names = new List<string>();
        foreach (var id in found)
        {
            AddToGround(cell, id, 1);
            names.Add(ItemDatabase.Get(id).name);
        }
        travel.AddDays(v != null ? v.days : 0.1f);
        selectedBuilding = wreck;
        note = names.Count > 0 ? "Mashinadan topildi: " + string.Join(", ", names) : "Mashina ichi bo'sh ekan";
        UpdateMarker(cell);
        lastSig = null;
    }

    void CheckRot()
    {
        if (travel == null || corpseDay.Count == 0) return;
        var expired = new List<string>();
        foreach (var kv in corpseDay) if (travel.Days - kv.Value > corpseRotDays) expired.Add(kv.Key);
        foreach (var key in expired)
        {
            corpseDay.Remove(key);
            int sep = key.IndexOf(':');
            int cell;
            if (sep < 0 || !int.TryParse(key.Substring(0, sep), out cell)) continue;
            string id = key.Substring(sep + 1);
            var c = CellItems(cell, false);
            if (c == null) continue;
            c.Remove(id);
            if (c.Count == 0) ground.Remove(cell);
            if (selectedBuilding == id && cell == travel.PlayerCell) selectedBuilding = null;
            UpdateMarker(cell);
            lastSig = null;
        }
    }

    public string CorpseString()
    {
        var parts = new List<string>();
        foreach (var kv in corpseDay) parts.Add(kv.Key + "=" + kv.Value.ToString(CultureInfo.InvariantCulture));
        return string.Join(";", parts);
    }

    public void LoadCorpses(string s)
    {
        corpseDay.Clear();
        if (string.IsNullOrEmpty(s)) return;
        foreach (var part in s.Split(';'))
        {
            string[] kv = part.Split('=');
            float day;
            if (kv.Length >= 2 && float.TryParse(kv[1], NumberStyles.Float, CultureInfo.InvariantCulture, out day))
                corpseDay[kv[0]] = day;
        }
    }

    // ---------- urug'lar va issiqxona ----------

    static string TagValue(ItemDef d, string key)
    {
        if (d == null || string.IsNullOrEmpty(d.tags)) return null;
        foreach (var t in d.tags.Split(';'))
        {
            string s = t.Trim();
            if (s.StartsWith(key + "=")) return s.Substring(key.Length + 1);
        }
        return null;
    }

    public bool CanMakeSeeds(ItemDef d)
    {
        string s = TagValue(d, "seed");
        return s != null && ItemDatabase.Get(s) != null;
    }

    public string SeedPreview(ItemDef d)
    {
        var s = ItemDatabase.Get(TagValue(d, "seed"));
        return s != null ? s.name + " x" + seedsPerFruit : "-";
    }

    public string MakeSeeds(string id)
    {
        var d = ItemDatabase.Get(id);
        if (Busy() || d == null || !inventory.Has(id) || !CanMakeSeeds(d)) return "Hozir mumkin emas";
        var s = ItemDatabase.Get(TagValue(d, "seed"));
        inventory.Remove(id, 1);
        inventory.Add(s.id, seedsPerFruit);
        travel.AddDays(seedDays);
        return d.name + " urug'ga aylantirildi: " + s.name + " x" + seedsPerFruit;
    }

    List<string> SeedsInInventory()
    {
        var res = new List<string>();
        foreach (var part in inventory.SaveString().Split(';'))
        {
            string[] kv = part.Split(':');
            if (kv.Length >= 2 && HasTag(ItemDatabase.Get(kv[0]), "seed")) res.Add(kv[0]);
        }
        return res;
    }

    int Capacity(int cell)
    {
        var c = CellItems(cell, false);
        int n;
        return c != null && c.TryGetValue("greenhouse", out n) ? n * seedsPerGreenhouse : 0;
    }

    static int Yield(ItemDef seed)
    {
        int y;
        return int.TryParse(TagValue(seed, "yield"), out y) && y > 0 ? y : 3;
    }

    static string CropName(ItemDef seed)
    {
        var c = ItemDatabase.Get(TagValue(seed, "crop"));
        return c != null ? c.name : "-";
    }

    string GreenhouseStatus(int cell)
    {
        Planting p;
        if (plantings.TryGetValue(cell, out p))
        {
            var sd = ItemDatabase.Get(p.seed);
            float left = greenhouseDays - (travel.Days - p.day);
            int total = p.count * Yield(sd);
            if (left <= 0f) return "Hosil tayyor: " + CropName(sd) + " x" + total;
            return "Ekilgan: " + (sd != null ? sd.name : p.seed) + " x" + p.count +
                   "\nHosilga " + Mathf.CeilToInt(left) + " kun qoldi (" + CropName(sd) + " x" + total + ")";
        }
        var seeds = SeedsInInventory();
        if (seeds.Count == 0)
            return "Bo'sh. Ekish uchun urug' kerak: inventarda mevani bosib, 'Urug' olish' tugmasidan foydalaning.";
        var cur = ItemDatabase.Get(seeds[seedIndex % seeds.Count]);
        return "Bo'sh. Sig'imi: " + Capacity(cell) + " ta urug'.\nTanlangan: " + cur.name +
               " (sizda " + inventory.Count(cur.id) + " ta)\nHosil " + Mathf.RoundToInt(greenhouseDays) + " kunda pishadi.";
    }

    void Plant(int cell)
    {
        var seeds = SeedsInInventory();
        if (seeds.Count == 0) return;
        string sid = seeds[seedIndex % seeds.Count];
        int n = Mathf.Min(inventory.Count(sid), Capacity(cell));
        if (n <= 0) return;
        inventory.Remove(sid, n);
        plantings[cell] = new Planting { seed = sid, count = n, day = travel.Days };
        travel.AddDays(plantDays);
        note = ItemDatabase.Get(sid).name + " x" + n + " ekildi";
    }

    void Harvest(int cell)
    {
        Planting p;
        if (!plantings.TryGetValue(cell, out p)) return;
        var sd = ItemDatabase.Get(p.seed);
        var crop = ItemDatabase.Get(TagValue(sd, "crop"));
        plantings.Remove(cell);
        if (crop == null) return;
        int total = p.count * Yield(sd);
        AddToGround(cell, crop.id, total);
        note = "Hosil yig'ildi: " + crop.name + " x" + total;
    }

    string PlantSig(int cell)
    {
        Planting p;
        if (!plantings.TryGetValue(cell, out p)) return "-";
        return p.seed + Mathf.CeilToInt(greenhouseDays - (travel.Days - p.day));
    }

    public string PlantString()
    {
        var parts = new List<string>();
        foreach (var kv in plantings)
            parts.Add(kv.Key + "|" + kv.Value.seed + "|" + kv.Value.count + "|" + kv.Value.day.ToString(CultureInfo.InvariantCulture));
        return string.Join("~", parts);
    }

    public void LoadPlantings(string s)
    {
        plantings.Clear();
        if (string.IsNullOrEmpty(s)) return;
        foreach (var e in s.Split('~'))
        {
            string[] f = e.Split('|');
            int cell, n;
            float day;
            if (f.Length >= 4 && int.TryParse(f[0], out cell) && int.TryParse(f[2], out n) &&
                float.TryParse(f[3], NumberStyles.Float, CultureInfo.InvariantCulture, out day))
                plantings[cell] = new Planting { seed = f[1], count = n, day = day };
        }
    }
    // ---------- binolar amallari ----------

    string BuildingInfo(string id)
    {
        var d = ItemDatabase.Get(id);
        string n = d != null ? d.name : id;
        string back = "\n\nOrqaga qaytish uchun kartochkani yana bosing.";
        switch (id)
        {
            case "well":
                return n + "\n\nIflos suv olish mumkin (+25 suv, +2 radiatsiya).\nUni yonayotgan olovda qaynatib tozalang (Ustaxona)." + back;
            case "stove":
                return n + "\n\nPechda yoqilgan olov " + stoveFireHours + " soat yonadi (oddiy gulxan " + campfireHours + " soat).\nOlov pishirish va suv qaynatish uchun kerak." + back;
            case "fire":
                return n + "\n\nOlov yana " + Mathf.CeilToInt(FireHoursLeft(travel.PlayerCell)) + " soat yonadi." +
                       "\nUnda ovqat pishirish va suv qaynatish mumkin (Ustaxona)." +
                       "\nOlovni o'zingiz bilan olib yura olmaysiz." + back;
            case "greenhouse":
                return n + "\n\n" + GreenhouseStatus(travel.PlayerCell) + back;
            case "basement":
                return n + "\n\nShu joyda yerga qo'yilgan ovqat " + Mathf.RoundToInt(StorageAt(travel.PlayerCell)) +
                       " baravar sekin buziladi.\nPodvalni ko'chirib bo'lmaydi." + back;
            case "purification_station":
                {
                    var o = ItemDatabase.Get(stationOutput);
                    return n + "\n\nYoqilg'i solinsa, " + stationCount + " ta " + (o != null ? o.name : stationOutput) +
                           " beradi (" + Mathf.RoundToInt(stationHours) + " soat).\nKerak:\n" + StationCostText() +
                           "\nStansiyani ko'chirib bo'lmaydi." + back;
                }
            default:
                if (HasTag(d, "car"))
                {
                    if (TagValue(d, "empty") != null)
                        return n + "\n\n1) Yoqilg'isini oling\n2) Ichini qidiring\n3) Maydalang" + back;
                    if (TagValue(d, "searched") != null)
                        return n + "\n\nIchidan topilishi mumkin:\n" + VehicleLootText(d) + back;
                    return n + "\n\nMaydalasangiz:\n" + YieldText(d) +
                           "\nVaqt: " + Mathf.RoundToInt(butcherDays * 24f) + " soat" + back;
                }
                if (HasTag(d, "wreck"))
                    return n + "\n\nBuzilgan texnika.\nMaydalasangiz: " + YieldText(d) +
                           "\nVaqt: " + Mathf.RoundToInt(butcherDays * 24f) + " soat" + back;
                if (TagValue(d, "contents") != null)
                    return n + "\n\nQidirsangiz topilishi mumkin:\n" + ContentsText(d) + back;
                if (IsCorpse(d))
                {
                    float day;
                    float left = corpseDay.TryGetValue(travel.PlayerCell + ":" + id, out day)
                        ? Mathf.Max(0f, corpseRotDays - (travel.Days - day)) : corpseRotDays;
                    return n + "\n\nMaydalasangiz: " + YieldText(d) +
                           "\nVaqt: " + Mathf.RoundToInt(butcherDays * 24f) + " soat" +
                           "\nChirishiga: " + left.ToString("0.0") + " kun" + back;
                }
                if (HasTag(d, "house"))
                    return n + "\n\n" + (HasTag(d, "radproof") ? "Radiatsiyadan himoya qiladi." : "Radiatsiyadan himoya qilmaydi.") +
                           "\nUyli katakda dam olish samaraliroq va to'qnashuv bo'lmaydi." + back;
                return n + back;
        }
    }

    string BuildingAction(string id)
    {
        switch (id)
        {
            case "well": return "Suv olish";
            case "stove": return "Olov yoqish (5 yog'och)";
            case "fire": return "Yog'och qo'shish (5 yog'och)";
            case "purification_station": return "Yoqilg'i solish";
            case "greenhouse":
                {
                    Planting p;
                    int cell = travel.PlayerCell;
                    if (plantings.TryGetValue(cell, out p))
                        return travel.Days - p.day >= greenhouseDays ? "Hosilni yig'ish" : "";
                    var seeds = SeedsInInventory();
                    if (seeds.Count == 0) return "";
                    return "Ekish: " + ItemDatabase.Get(seeds[seedIndex % seeds.Count]).name;
                }
            default:
                {
                    var d = ItemDatabase.Get(id);
                    if (IsCorpse(d)) return "Maydalash";
                    if (HasTag(d, "wreck")) return "Maydalash";
                    if (TagValue(d, "contents") != null) return "Qidirish";
                    if (HasTag(d, "car"))
                        return TagValue(d, "empty") != null ? "Yoqilg'i olish"
                             : TagValue(d, "searched") != null ? "Qidirish" : "Maydalash";
                    return "";
                }
        }
    }

    void OnSecondAction()
    {
        if (selectedBuilding == null) return;
        if (IsCorpse(ItemDatabase.Get(selectedBuilding))) TakeStack(selectedBuilding);
        else if (selectedBuilding == "purification_station")
        {
            RunStation();
        }
        else if (selectedBuilding == "greenhouse")
            lastSig = null;
    }

    void OnBuildingAction()
    {
        if (Busy() || selectedBuilding == null) { note = "Hozir mumkin emas"; return; }
        if (selectedBuilding == "well")
        {
            inventory.Add("dirty_water", 1);
            travel.AddDays(wellDays);
            note = "Iflos suv olindi (inventarda)";
        }
        else if (selectedBuilding == "fire")
        {
            note = LightFireFromInventory(null) ? "Olovga yog'och qo'shildi" : "5 ta yog'och kerak";
        }
        else if (selectedBuilding == "stove")
        {
            note = LightFireFromInventory(null) ? "Pechda olov yoqildi" : "5 ta yog'och kerak";
        }
        else if (selectedBuilding == "greenhouse")
        {
            int cell = travel.PlayerCell;
            if (plantings.ContainsKey(cell)) Harvest(cell);
            else Plant(cell);
        }
        else if (HasTag(ItemDatabase.Get(selectedBuilding), "car"))
        {
            var cd = ItemDatabase.Get(selectedBuilding);
            if (TagValue(cd, "empty") != null) TakeFuel(cd);
            else if (TagValue(cd, "searched") != null) SearchVehicle(cd);
            else { ButcherOnGround(selectedBuilding); return; }
        }
        else if (HasTag(ItemDatabase.Get(selectedBuilding), "wreck"))
        {
            ButcherOnGround(selectedBuilding);
            return;
        }
        else if (TagValue(ItemDatabase.Get(selectedBuilding), "contents") != null)
        {
            SearchBody(selectedBuilding);
            return;
        }
        else if (IsCorpse(ItemDatabase.Get(selectedBuilding)))
        {
            ButcherOnGround(selectedBuilding);
            return;
        }
        lastSig = null;
    }

    // ---------- xaritadagi belgi ----------

    Sprite IconFor(string key, int cell)
    {
        float lat = cell / 360 + 0.5f - 90f;
        float lon = cell % 360 + 0.5f - 180f;
        var reg = RegionDatabase.At(lat, lon);
        Sprite s = null;
        if (reg != null) s = Resources.Load<Sprite>("Icons/map_" + key + "_" + reg.id);
        if (s == null) s = Resources.Load<Sprite>("Icons/map_" + key);
        return s;
    }

    void UpdateMarker(int cell)
    {
        Dictionary<string, int> c;
        bool has = ground.TryGetValue(cell, out c) && c.Count > 0;
        Transform m;
        bool exists = markers.TryGetValue(cell, out m);

        if (!has)
        {
            if (exists && m != null) Destroy(m.gameObject);
            markers.Remove(cell);
            markerKind.Remove(cell);
            markerSize.Remove(cell);
            return;
        }

        var house = BestHouse(cell);
        if (house == null && !showGroundDots)
        {
            // oddiy narsalar: belgi chizilmaydi (Qidiruv oynasida baribir ko'rinadi)
            if (exists && m != null) Destroy(m.gameObject);
            markers.Remove(cell);
            markerKind.Remove(cell);
            markerSize.Remove(cell);
            return;
        }
        string key = house != null ? house.id : "ground";
        string oldKey;
        if (exists && markerKind.TryGetValue(cell, out oldKey) && oldKey == key) return;
        if (exists && m != null) Destroy(m.gameObject);

        var go = new GameObject("Cell_" + key);
        var sr = go.AddComponent<SpriteRenderer>();
        var icon = IconFor(key, cell);
        int tier = Tier(house);
        if (icon != null)
        {
            sr.sprite = icon;
            sr.color = Color.white;
        }
        else
        {
            sr.sprite = UiKit.Circle;
            sr.color = tier >= 3 ? new Color(0.65f, 0.3f, 0.22f)
                     : tier == 2 ? new Color(0.55f, 0.38f, 0.2f)
                     : tier == 1 ? new Color(0.85f, 0.7f, 0.45f)
                     : new Color(0.78f, 0.72f, 0.55f);
        }
        sr.sortingOrder = house != null ? 9 : 8;
        if (markerMaterial != null) sr.sharedMaterial = markerMaterial;
        go.transform.position = travel.CellWorldPos(cell) + new Vector3(0f, 0f, 0.07f);
        markers[cell] = go.transform;
        markerKind[cell] = key;
        markerSize[cell] = house != null ? 1.3f + 0.2f * tier : 1f;
    }

    // ---------- amallar ----------

    string RegionId()
    {
        var reg = travel.CurrentRegion;
        return reg != null ? reg.id : null;
    }

    void DoSearch()
    {
        if (Busy()) { note = "Hozir mumkin emas"; return; }
        if (city != null && city.HasSpot)
        {
            bool night = IsNight();
            bool ability = AbilityBonus.Get("night_search") > 0f;
            if (night && !ability && !inventory.LampReady)
            {
                note = "Tunda shaharda qidirish uchun chiroq kerak";
                Toast.Show(note);
                return;
            }
            bool wasSearched = city.SpotSearched;
            note = city.SearchSpot();
            if (night && !wasSearched)
            {
                travel.AddDays(searchDays * (nightSearchMul - 1f));   // tunda sekinroq
                if (!ability)
                {
                    string l = inventory.UseLampCharge();
                    if (l != null) note += "\n" + l;
                }
            }
            lastSig = null;
            return;
        }
        int biome = travel.CurrentBiome;
        int cell = travel.PlayerCell;
        int bid = travel.CurrentBiomeId;
        bool road = RoadSystem.Instance != null && RoadSystem.Instance.IsRoadCell(cell);
        float zone = radiation != null ? radiation.ZoneRate(cell) : 0f;
        var found = new List<string>();
        if (BiomeLoot.For(bid, road).Count == 0) note = "Bu yerda hech narsa topilmaydi";
        else
        {
            if (Random.value < findChance)
            {
                int n = Random.value < doubleChance ? 2 : 1;
                if (zone > 0f) n *= 2;   // radioaktiv hududda ikki baravar ko'p
                float fn = n * (1f + AbilityBonus.Get("search_loot") / 100f);   // "O'tloq": faqat biomlarda
                n = Mathf.FloorToInt(fn) + (Random.value < fn - Mathf.Floor(fn) ? 1 : 0);
                for (int i = 0; i < n; i++)
                {
                    string id = BiomeLoot.Roll(bid, road);
                    var d = ItemDatabase.Get(id);
                    if (d == null) continue;
                    AddToGround(cell, id, 1);
                    found.Add(d.name);
                }
            }
            note = found.Count > 0 ? "Topildi: " + string.Join(", ", found) : "Hech narsa topilmadi";
        }
        travel.AddDays(searchDays);
        // uy dam olishda himoya qiladi, qidiruvda emas
        if (zone > 0f && radiation != null && stats != null && IsRadProtected(cell))
        {
            float dose = radiation.NetRate(cell) * searchDays * 24f;
            stats.radiation += dose;
            if (dose > 0f) note += "\nRadiatsiya +" + dose.ToString("0.#");
        }
        if (stats != null) stats.NotifySearched(biome);
    }

    void DoHunt()
    {
        if (Busy() || encounters == null) { note = "Hozir mumkin emas"; return; }
        var e = EncounterDatabase.RandomEncounter(travel.CurrentBiome, RegionId());
        if (e == null) { note = "Bu yerda ov qiladigan hech kim yo'q"; return; }
        travel.AddDays(huntDays);
        note = encounters.StartEncounterById(e.id, null) ? "Iz topdingiz: " + e.name : "Ov natija bermadi";
    }

    public bool CanChopHere()
    {
        if (travel == null || (city != null && city.HasSpot)) return false;
        int id = travel.CurrentBiomeId;
        foreach (var b in woodBiomes) if (b == id) return true;
        return false;
    }

    void DoChop()
    {
        if (Busy()) { note = "Hozir mumkin emas"; return; }
        if (!CanChopHere()) { note = "Bu yerda daraxt yo'q"; return; }
        if (woodWindow != null) woodWindow.Open();
    }

    void DoFish()
    {
        if (Busy()) { note = "Hozir mumkin emas"; return; }
        if (!travel.NearWater(travel.PlayerCell)) { note = "Yaqinda suv yo'q"; return; }
        if (fishWindow != null) { fishWindow.Open(); return; }

        // qarmoq kerak
        string rod = null;
        foreach (var r in rodItems) if (inventory.Has(r)) { rod = r; break; }
        if (rod == null) { note = "Baliq tutish uchun qarmoq kerak"; return; }

        // xo'rak kerak: har urinishga bittadan
        string bait = null;
        foreach (var d in ItemDatabase.All)
            if (HasTag(d, baitTag) && inventory.Has(d.id)) { bait = d.id; break; }
        if (bait == null) { note = "Xo'rak kerak: aynigan ovqat, yog' yoki qotgan non"; return; }
        inventory.Remove(bait, 1);

        int caught = 0;
        if (Random.value < fishChance)
        {
            caught = Random.value < 0.3f ? 2 : 1;
            AddToGround(travel.PlayerCell, fishItem, caught);
        }
        var bd = ItemDatabase.Get(bait);
        note = (caught > 0 ? "Baliq tutdingiz: " + caught + " ta" : "Baliq tutilmadi") +
               " (xo'rak: " + (bd != null ? bd.name : bait) + ")";
        string broken = inventory.UseDurability(rod);
        if (broken != null) note += "\n" + broken;
        travel.AddDays(fishDays);
    }

    // ---------- saqlash ----------

    public string SaveString()
    {
        var parts = new List<string>();
        foreach (var kv in ground)
        {
            if (kv.Value.Count == 0) continue;
            var items = new List<string>();
            foreach (var it in kv.Value) items.Add(it.Key + ":" + it.Value);
            parts.Add(kv.Key + "|" + string.Join(";", items));
        }
        return string.Join("~", parts);
    }

    public void LoadSave(string data)
    {
        foreach (var m in markers.Values) if (m != null) Destroy(m.gameObject);
        markers.Clear();
        markerKind.Clear();
        markerSize.Clear();
        ground.Clear();
        if (string.IsNullOrEmpty(data)) return;
        foreach (var e in data.Split('~'))
        {
            string[] f = e.Split('|');
            if (f.Length < 2) continue;
            int cell;
            if (!int.TryParse(f[0], out cell)) continue;
            foreach (var part in f[1].Split(';'))
            {
                string[] kv = part.Split(':');
                int n;
                if (kv.Length >= 2 && int.TryParse(kv[1], out n)) AddToGround(cell, kv[0], n);
            }
        }
    }

    // ---------- ko'rinish ----------

    static readonly Color Ink = new Color(0.22f, 0.16f, 0.10f, 1f);
    static readonly Color Cream = new Color(0.95f, 0.9f, 0.8f, 1f);
    Sprite parchSp, btnGreenSp, btnLightSp, btnFrameSp, clockSp;
    readonly List<Image> papers = new List<Image>();
    RectTransform panelRt, gridVp;
    GridLayoutGroup gridLayout;

    // ov oynasi
    GameObject huntPopup;
    RectTransform huntRow, hLeftRt, hMidRt, hRightRt, hExitRt, hBtnsRt;
    Text huntInfo, huntEmpty, huntTime, huntCost, huntNoteText;
    Button huntGoBtn;
    EncounterDef huntFound;
    string huntNote = "";

    Image Paper(string n, Transform parent)
    {
        var img = UiKit.NewImage(n, parent, parchSp != null ? paperTint : new Color(0.45f, 0.37f, 0.25f), parchSp);
        if (parchSp != null && parchSp.border != Vector4.zero) img.type = Image.Type.Sliced;
        if (parchSp != null) papers.Add(img);
        return img;
    }

    Text InkText(string n, Transform parent, int size, TextAnchor a)
    {
        var t = UiKit.NewText(n, parent, size, a);
        t.color = parchSp != null ? Ink : UiKit.TextColor;
        return t;
    }

    Image Btn(Transform parent, string label, UnityEngine.Events.UnityAction act, int size, Sprite sp, out Text t)
    {
        Image b;
        t = UiKit.MakeButton(parent, label, act, size, out b);
        if (sp != null)
        {
            b.sprite = sp;
            b.color = Color.white;
            if (sp.border != Vector4.zero) b.type = Image.Type.Sliced;
            t.color = Ink;
        }
        t.fontStyle = FontStyle.Bold;
        var bb = b.GetComponent<Button>();
        var cb = bb.colors;
        cb.disabledColor = new Color(0.55f, 0.55f, 0.55f, 1f);
        bb.colors = cb;
        return b;
    }

    void HeaderBand(Transform paper, string text)
    {
        var band = UiKit.NewImage("Header", paper, new Color(0.29f, 0.2f, 0.13f, 0.92f), null);
        band.raycastTarget = false;
        UiKit.Place(band.rectTransform, new Vector2(0f, 1f), Vector2.one, new Vector2(30f, -100f), new Vector2(-30f, -30f));
        var t = UiKit.NewText("Title", band.transform, 34, TextAnchor.MiddleCenter);
        UiKit.Place(t.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        t.fontStyle = FontStyle.Bold;
        t.color = Cream;
        t.text = text;
    }

    static void PlaceArea(RectTransform rt, Rect r)
    {
        rt.anchorMin = new Vector2(r.xMin, r.yMin);
        rt.anchorMax = new Vector2(r.xMax, r.yMax);
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }

    static string FormatHours(float h)
    {
        int min = Mathf.Max(1, Mathf.RoundToInt(h * 60f));
        return (min / 60) + ":" + (min % 60).ToString("00");
    }

    void BuildUi()
    {
        var bgSp = IconDatabase.Load("Icons/ui_panel_bg");
        parchSp = IconDatabase.Load("Icons/ui_paper_panel") ?? IconDatabase.Load("Icons/ui_parchment");
        btnGreenSp = IconDatabase.Load("Icons/ui_btn_green");
        btnLightSp = IconDatabase.Load("Icons/ui_btn_light");
        btnFrameSp = IconDatabase.Load("Icons/ui_btn_frame");
        clockSp = IconDatabase.Load("Icons/ui_icon_clock");
        var closeSp = IconDatabase.Load("Icons/ui_icon_close");

        var canvas = UiKit.MakeCanvas("GroundUI", 20);
        var panel = UiKit.NewImage("GroundPanel", canvas.transform, bgSp != null ? Color.white : new Color(0.1f, 0.08f, 0.06f, 1f), bgSp);
        root = panel.gameObject;
        panelRt = panel.rectTransform;
        ApplyPanel();

        // chap qog'oz: shu joydagi narsalar
        var left = Paper("Items", panel.transform);
        UiKit.Place(left.rectTransform, Vector2.zero, new Vector2(0.62f, 1f), new Vector2(24f, 24f), new Vector2(-8f, -24f));
        leftTitle = InkText("LeftTitle", left.transform, 36, TextAnchor.MiddleLeft);
        leftTitle.fontStyle = FontStyle.Bold;
        UiKit.Place(leftTitle.rectTransform, new Vector2(0f, 1f), new Vector2(0.6f, 1f), new Vector2(40f, -100f), new Vector2(0f, -30f));
        leftTitle.text = "Shu joyda";
        Text tt;
        var takeAll = Btn(left.transform, "Hammasini olish", TakeAll, 28, btnLightSp, out tt);
        UiKit.Place(takeAll.rectTransform, new Vector2(0.6f, 1f), Vector2.one, new Vector2(0f, -104f), new Vector2(-36f, -30f));
        takeAllBtn = takeAll.gameObject;
        var sep = UiKit.NewImage("Sep", left.transform, gridLine, null);
        sep.raycastTarget = false;
        UiKit.Place(sep.rectTransform, new Vector2(0f, 1f), Vector2.one, new Vector2(36f, -114f), new Vector2(-36f, -112f));

        var sr = left.gameObject.AddComponent<ScrollRect>();
        gridVp = UiKit.NewRect("Viewport", left.transform);
        UiKit.Place(gridVp, Vector2.zero, Vector2.one, new Vector2(36f, 36f), new Vector2(-36f, -120f));
        gridVp.gameObject.AddComponent<RectMask2D>();
        content = UiKit.NewRect("Content", gridVp);
        content.anchorMin = new Vector2(0f, 1f);
        content.anchorMax = new Vector2(1f, 1f);
        content.pivot = new Vector2(0.5f, 1f);
        content.offsetMin = Vector2.zero;
        content.offsetMax = Vector2.zero;
        gridLayout = content.gameObject.AddComponent<GridLayoutGroup>();
        gridLayout.cellSize = new Vector2(160f, 160f);
        gridLayout.spacing = Vector2.zero;
        gridLayout.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
        gridLayout.constraintCount = columns;
        content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        sr.viewport = gridVp;
        sr.content = content;
        sr.horizontal = false;
        sr.vertical = true;
        sr.movementType = ScrollRect.MovementType.Clamped;
        sr.scrollSensitivity = 30f;

        // o'ng qog'oz: ma'lumot va amallar
        var right = Paper("Info", panel.transform);
        UiKit.Place(right.rectTransform, new Vector2(0.62f, 0f), Vector2.one, new Vector2(8f, 24f), new Vector2(-24f, -24f));
        titleText = InkText("Title", right.transform, 34, TextAnchor.MiddleLeft);
        titleText.fontStyle = FontStyle.Bold;
        UiKit.Place(titleText.rectTransform, new Vector2(0f, 1f), Vector2.one, new Vector2(36f, -100f), new Vector2(-140f, -30f));

        var close = UiKit.NewImage("Close", right.transform, btnFrameSp != null ? Color.white : UiKit.ButtonColor, btnFrameSp);
        if (btnFrameSp != null && btnFrameSp.border != Vector4.zero) close.type = Image.Type.Sliced;
        UiKit.PlaceFixed(close.rectTransform, Vector2.one, new Vector2(-78f, -66f), new Vector2(92f, 92f));
        var closeB = close.gameObject.AddComponent<Button>();
        closeB.targetGraphic = close;
        closeB.onClick.AddListener(() => { open = false; huntPopup.SetActive(false); });
        if (closeSp != null)
        {
            var x = UiKit.NewImage("Icon", close.transform, Color.white, closeSp);
            x.raycastTarget = false;
            x.preserveAspect = true;
            UiKit.Place(x.rectTransform, new Vector2(0.2f, 0.2f), new Vector2(0.8f, 0.8f), Vector2.zero, Vector2.zero);
        }
        else
        {
            var x = UiKit.NewText("X", close.transform, 52, TextAnchor.MiddleCenter);
            x.fontStyle = FontStyle.Bold;
            x.color = Cream;
            UiKit.Place(x.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        }

        findText = InkText("Find", right.transform, 26, TextAnchor.UpperLeft);
        UiKit.Place(findText.rectTransform, new Vector2(0f, 0.55f), Vector2.one, new Vector2(36f, 0f), new Vector2(-36f, -118f));
        meetText = InkText("Meet", right.transform, 26, TextAnchor.UpperLeft);
        UiKit.Place(meetText.rectTransform, new Vector2(0f, 0.38f), new Vector2(1f, 0.55f), new Vector2(36f, 0f), new Vector2(-36f, -8f));
        meetText.gameObject.SetActive(false);

        // sarlavha: X yonida ikki qator (biom va "topish mumkin")
        titleText.fontStyle = FontStyle.Normal;
        titleText.supportRichText = true;
        titleText.verticalOverflow = VerticalWrapMode.Overflow;
        UiKit.Place(titleText.rectTransform, new Vector2(0f, 1f), Vector2.one, new Vector2(36f, -116f), new Vector2(-130f, -16f));

        // X tagida: topiladigan narsalar, bitta qator
        findRow = UiKit.NewRect("FindRow", right.transform);
        UiKit.Place(findRow, new Vector2(0f, 1f), Vector2.one, new Vector2(36f, -250f), new Vector2(-36f, -124f));
        var fg = findRow.gameObject.AddComponent<GridLayoutGroup>();
        fg.cellSize = new Vector2(110f, 110f);
        fg.spacing = new Vector2(8f, 0f);
        fg.childAlignment = TextAnchor.MiddleLeft;
        fg.constraint = GridLayoutGroup.Constraint.FixedRowCount;
        fg.constraintCount = 1;

        // shahardagi bino: topiladigan narsalar, 2 qator x 5 ustun
        lootGrid = UiKit.NewRect("LootGrid", right.transform);
        UiKit.Place(lootGrid, new Vector2(0f, 1f), Vector2.one, new Vector2(36f, -370f), new Vector2(-36f, -124f));
        var lg = lootGrid.gameObject.AddComponent<GridLayoutGroup>();
        lg.cellSize = new Vector2(110f, 110f);
        lg.spacing = new Vector2(8f, 8f);
        lg.childAlignment = TextAnchor.UpperLeft;
        lg.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
        lg.constraintCount = 5;
        lootGrid.gameObject.SetActive(false);
        spotText = InkText("SpotInfo", right.transform, 26, TextAnchor.UpperLeft);
        UiKit.Place(spotText.rectTransform, new Vector2(0f, 0.3f), Vector2.one, new Vector2(36f, 0f), new Vector2(-36f, -380f));
        spotText.gameObject.SetActive(false);

        var sepImg = UiKit.NewImage("Sep2", right.transform, gridLine, null);
        sepImg.raycastTarget = false;
        UiKit.Place(sepImg.rectTransform, new Vector2(0f, 1f), Vector2.one, new Vector2(36f, -263f), new Vector2(-36f, -261f));
        sepLine = sepImg.gameObject;

        meetHead = InkText("MeetHead", right.transform, 26, TextAnchor.MiddleLeft);
        UiKit.Place(meetHead.rectTransform, new Vector2(0f, 1f), Vector2.one, new Vector2(36f, -315f), new Vector2(-36f, -270f));

        // raqiblar: qatorda 6 tadan, sig'masa pastga suriladi
        var mv = UiKit.NewImage("MeetView", right.transform, new Color(0f, 0f, 0f, 0.001f), null);
        meetView = mv.rectTransform;
        UiKit.Place(meetView, new Vector2(0f, 0.30f), Vector2.one, new Vector2(36f, 0f), new Vector2(-36f, -320f));
        meetView.gameObject.AddComponent<RectMask2D>();
        meetRow = UiKit.NewRect("MeetRow", meetView);
        meetRow.anchorMin = new Vector2(0f, 1f);
        meetRow.anchorMax = Vector2.one;
        meetRow.pivot = new Vector2(0.5f, 1f);
        meetRow.offsetMin = Vector2.zero;
        meetRow.offsetMax = Vector2.zero;
        var mg = meetRow.gameObject.AddComponent<GridLayoutGroup>();
        mg.cellSize = new Vector2(110f, 110f);
        mg.spacing = new Vector2(8f, 8f);
        mg.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
        mg.constraintCount = 6;
        meetRow.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        var msr = meetView.gameObject.AddComponent<ScrollRect>();
        msr.viewport = meetView;
        msr.content = meetRow;
        msr.horizontal = false;
        msr.vertical = true;
        msr.movementType = ScrollRect.MovementType.Clamped;
        msr.scrollSensitivity = 30f;

        var ba = Btn(right.transform, "", OnBuildingAction, 30, btnGreenSp, out bActionText);
        UiKit.Place(ba.rectTransform, new Vector2(0f, 0.41f), new Vector2(0.58f, 0.51f), new Vector2(36f, 0f), new Vector2(-6f, 0f));
        bActionBtn = ba.gameObject;
        bActionBtn.SetActive(false);
        var bt = Btn(right.transform, "Olish", OnSecondAction, 30, btnLightSp, out bTakeText);
        UiKit.Place(bt.rectTransform, new Vector2(0.58f, 0.41f), new Vector2(1f, 0.51f), new Vector2(6f, 0f), new Vector2(-36f, 0f));
        bTakeBtn = bt.gameObject;
        bTakeBtn.SetActive(false);

        noteText = InkText("Note", right.transform, 24, TextAnchor.MiddleCenter);
        UiKit.Place(noteText.rectTransform, new Vector2(0f, 0.29f), new Vector2(1f, 0.39f), new Vector2(36f, 0f), new Vector2(-36f, 0f));

        Text t1, t2, t3;
        var fb = Btn(right.transform, "Baliqchilik", DoFish, 30, btnLightSp, out t1);
        UiKit.Place(fb.rectTransform, new Vector2(0f, 0.17f), new Vector2(1f, 0.28f), new Vector2(36f, 0f), new Vector2(-36f, -4f));
        fishBtn = fb.gameObject;
        Text t4;
        var wb = Btn(right.transform, "Daraxt kesish", DoChop, 30, btnLightSp, out t4);
        UiKit.Place(wb.rectTransform, new Vector2(0f, 0.17f), new Vector2(1f, 0.28f), new Vector2(36f, 0f), new Vector2(-36f, -4f));
        woodBtn = wb.gameObject;
        Text tA;
        var tkb = Btn(right.transform, "Jeton", OpenToken, 30, btnLightSp, out tA);
        UiKit.Place(tkb.rectTransform, new Vector2(0f, 0.17f), new Vector2(1f, 0.28f), new Vector2(36f, 0f), new Vector2(-36f, -4f));
        tokenBtn = tkb.gameObject;
        tokenBtn.SetActive(false);
        var sb = Btn(right.transform, "Qidirish", DoSearch, 32, btnLightSp, out t2);
        UiKit.Place(sb.rectTransform, Vector2.zero, new Vector2(0.5f, 0.16f), new Vector2(36f, 36f), new Vector2(-6f, 0f));
        var hb = Btn(right.transform, "Ovlash", OpenHunt, 32, btnGreenSp, out t3);
        UiKit.Place(hb.rectTransform, new Vector2(0.5f, 0f), new Vector2(1f, 0.16f), new Vector2(6f, 36f), new Vector2(-36f, 0f));
        searchGo = sb.gameObject;
        huntGo = hb.gameObject;

        // fraksiya: katta rasm va bitta «Kirish» tugmasi
        facImage = UiKit.NewImage("FactionImage", right.transform, Color.white, null);
        facImage.raycastTarget = false;
        facImage.preserveAspect = true;
        UiKit.Place(facImage.rectTransform, new Vector2(0f, 0.18f), Vector2.one, new Vector2(36f, 0f), new Vector2(-36f, -130f));
        facImage.gameObject.SetActive(false);
        Text t5;
        var eb = Btn(right.transform, "Kirish", EnterFaction, 34, btnGreenSp, out t5);
        UiKit.Place(eb.rectTransform, Vector2.zero, new Vector2(1f, 0.16f), new Vector2(36f, 36f), new Vector2(-36f, 0f));
        facBtn = eb.gameObject;
        facBtn.SetActive(false);

        BuildHunt(canvas.transform);
    }

    // ---------- rasmli qatorlar ----------
    RectTransform MakeRow(string n, Transform parent, float y0, float y1)
    {
        var row = UiKit.NewRect(n, parent);
        UiKit.Place(row, new Vector2(0f, y0), new Vector2(1f, y1), new Vector2(36f, 0f), new Vector2(-36f, 0f));
        var g = row.gameObject.AddComponent<GridLayoutGroup>();
        g.cellSize = new Vector2(100f, 100f);
        g.spacing = new Vector2(8f, 0f);
        g.childAlignment = TextAnchor.MiddleLeft;
        g.constraint = GridLayoutGroup.Constraint.FixedRowCount;
        g.constraintCount = 1;
        return row;
    }

    void ClearRow(RectTransform row)
    {
        for (int i = row.childCount - 1; i >= 0; i--) Destroy(row.GetChild(i).gameObject);
    }

    void RowIcon(RectTransform row, Sprite sp, string name)
    {
        var bg = UiKit.NewImage("I", row, new Color(0f, 0f, 0f, 0.06f), null);
        var b = bg.gameObject.AddComponent<Button>();
        b.targetGraphic = bg;
        string n = name;
        b.onClick.AddListener(() => Toast.Show(n));
        if (sp != null)
        {
            var img = UiKit.NewImage("Icon", bg.transform, Color.white, sp);
            img.preserveAspect = true;
            img.raycastTarget = false;
            UiKit.Place(img.rectTransform, Vector2.zero, Vector2.one, new Vector2(6f, 6f), new Vector2(-6f, -6f));
        }
        else
        {
            var t = InkText("N", bg.transform, 18, TextAnchor.MiddleCenter);
            UiKit.Place(t.rectTransform, Vector2.zero, Vector2.one, new Vector2(4f, 4f), new Vector2(-4f, -4f));
            t.text = name;
        }
    }

    // rasmlar qatorga sig'adigan kattalikda
    static void FitRow(RectTransform row)
    {
        if (row == null || !row.gameObject.activeInHierarchy) return;
        var g = row.GetComponent<GridLayoutGroup>();
        int n = Mathf.Max(1, row.childCount);
        var r = row.rect;
        float c = Mathf.Floor(Mathf.Min(r.height, (r.width - g.spacing.x * (n - 1)) / n));
        if (c > 10f && Mathf.Abs(g.cellSize.x - c) > 0.5f) g.cellSize = new Vector2(c, c);
    }

    // ustunlar soni belgilangan katakchalar: kenglikka moslab
    static void FitCols(RectTransform content, RectTransform view, int cols)
    {
        if (content == null || view == null || !view.gameObject.activeInHierarchy) return;
        var g = content.GetComponent<GridLayoutGroup>();
        float c = Mathf.Floor((view.rect.width - g.spacing.x * (cols - 1)) / cols);
        if (c > 10f && Mathf.Abs(g.cellSize.x - c) > 0.5f) g.cellSize = new Vector2(c, c);
    }
    void ApplyPanel()
    {
        if (panelRt == null) return;
        UiKit.Place(panelRt, Vector2.zero, Vector2.one, new Vector2(0f, bottomOffset), new Vector2(0f, -topOffset));
    }

    void FitGrid()
    {
        if (gridLayout == null || gridVp == null || columns <= 0) return;
        int cols = insideMode ? 5 : columns;
        float c = Mathf.Floor(gridVp.rect.width / cols);
        if (insideMode) c = Mathf.Floor(Mathf.Min(c, gridVp.rect.height / 2f));   // 2 qator to'liq ko'rinsin
        if (c > 20f && (Mathf.Abs(gridLayout.cellSize.x - c) > 0.5f || gridLayout.constraintCount != cols))
        {
            gridLayout.cellSize = new Vector2(c, c);
            gridLayout.constraintCount = cols;
        }
    }
    // ---------- ov oynasi ----------

    void BuildHunt(Transform canvas)
    {
        var dim = UiKit.NewImage("HuntPopup", canvas, new Color(0f, 0f, 0f, 0.6f), null);
        huntPopup = dim.gameObject;
        UiKit.Place(dim.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

        var winSp = IconDatabase.Load("Icons/ui_craft_window");
        var holder = UiKit.NewRect("Holder", dim.transform);
        UiKit.Place(holder, new Vector2(0.04f, 0.04f), new Vector2(0.96f, 0.96f), Vector2.zero, Vector2.zero);
        var win = UiKit.NewImage("Window", holder, winSp != null ? Color.white : UiKit.PanelColor, winSp);
        UiKit.Place(win.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        var fit = win.gameObject.AddComponent<AspectRatioFitter>();
        fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
        fit.aspectRatio = winSp != null ? winSp.rect.width / Mathf.Max(1f, winSp.rect.height) : 1.79f;

        // chap: topilgan to'da
        var lp = Paper("Found", win.transform);
        hLeftRt = lp.rectTransform;
        HeaderBand(lp.transform, "Topildi:");
        huntRow = UiKit.NewRect("Row", lp.transform);
        UiKit.Place(huntRow, Vector2.zero, Vector2.one, new Vector2(30f, 30f), new Vector2(-30f, -120f));
        var gl = huntRow.gameObject.AddComponent<GridLayoutGroup>();
        gl.cellSize = new Vector2(130f, 170f);
        gl.spacing = new Vector2(12f, 12f);
        gl.childAlignment = TextAnchor.UpperCenter;
        huntEmpty = InkText("Empty", lp.transform, 28, TextAnchor.MiddleCenter);
        UiKit.Place(huntEmpty.rectTransform, Vector2.zero, Vector2.one, new Vector2(30f, 30f), new Vector2(-30f, -120f));

        // o'rta: bir qidiruv narxi
        hMidRt = UiKit.NewRect("Middle", win.transform);
        var clock = UiKit.NewImage("Clock", hMidRt, Cream, clockSp != null ? clockSp : UiKit.Circle);
        clock.preserveAspect = true;
        clock.raycastTarget = false;
        UiKit.Place(clock.rectTransform, new Vector2(0.05f, 0.66f), new Vector2(0.95f, 0.9f), Vector2.zero, Vector2.zero);
        huntTime = UiKit.NewText("Time", hMidRt, 32, TextAnchor.MiddleCenter);
        huntTime.fontStyle = FontStyle.Bold;
        huntTime.color = Cream;
        huntTime.horizontalOverflow = HorizontalWrapMode.Overflow;
        UiKit.Place(huntTime.rectTransform, new Vector2(0f, 0.55f), new Vector2(1f, 0.65f), Vector2.zero, Vector2.zero);
        var enSp = IconDatabase.Load("Icons/ui_icon_energy");
        var en = UiKit.NewImage("Energy", hMidRt, new Color(1f, 0.85f, 0.4f), enSp != null ? enSp : UiKit.Circle);
        en.preserveAspect = true;
        en.raycastTarget = false;
        UiKit.Place(en.rectTransform, new Vector2(0.1f, 0.34f), new Vector2(0.9f, 0.5f), Vector2.zero, Vector2.zero);
        huntCost = UiKit.NewText("Cost", hMidRt, 32, TextAnchor.MiddleCenter);
        huntCost.fontStyle = FontStyle.Bold;
        huntCost.color = Cream;
        huntCost.horizontalOverflow = HorizontalWrapMode.Overflow;
        UiKit.Place(huntCost.rectTransform, new Vector2(0f, 0.23f), new Vector2(1f, 0.33f), Vector2.zero, Vector2.zero);

        // o'ng: ma'lumot
        var rp = Paper("Details", win.transform);
        hRightRt = rp.rectTransform;
        HeaderBand(rp.transform, "Ma'lumot:");
        huntInfo = InkText("Info", rp.transform, 26, TextAnchor.UpperLeft);
        huntInfo.lineSpacing = 1.1f;
        UiKit.Place(huntInfo.rectTransform, Vector2.zero, Vector2.one, new Vector2(36f, 80f), new Vector2(-36f, -115f));
        huntNoteText = InkText("Note", rp.transform, 26, TextAnchor.MiddleCenter);
        huntNoteText.fontStyle = FontStyle.Bold;
        UiKit.Place(huntNoteText.rectTransform, Vector2.zero, new Vector2(1f, 0f), new Vector2(30f, 24f), new Vector2(-30f, 80f));

        // pastki uyalar: Chiqish | Qidirish + Ovlash
        Text t1, t2, t3;
        var ex = Btn(win.transform, "Chiqish", () => huntPopup.SetActive(false), 36, btnLightSp, out t1);
        hExitRt = ex.rectTransform;
        hBtnsRt = UiKit.NewRect("Buttons", win.transform);
        var se = Btn(hBtnsRt, "Qidirish", HuntSearch, 34, btnLightSp, out t2);
        UiKit.Place(se.rectTransform, Vector2.zero, new Vector2(0.5f, 1f), Vector2.zero, new Vector2(-4f, 0f));
        var go = Btn(hBtnsRt, "Ovlash", HuntGo, 34, btnGreenSp, out t3);
        UiKit.Place(go.rectTransform, new Vector2(0.5f, 0f), Vector2.one, new Vector2(4f, 0f), Vector2.zero);
        huntGoBtn = go.GetComponent<Button>();

        ApplyHunt();
        huntPopup.SetActive(false);
    }

    void ApplyHunt()
    {
        if (hLeftRt == null) return;
        PlaceArea(hLeftRt, huntLeft);
        PlaceArea(hMidRt, huntMid);
        PlaceArea(hRightRt, huntRight);
        PlaceArea(hExitRt, huntExit);
        PlaceArea(hBtnsRt, huntButtons);
    }

    void OpenHunt()
    {
        if (Busy() || encounters == null) { note = "Hozir mumkin emas"; return; }
        huntFound = null;
        huntNote = "";
        huntPopup.SetActive(true);
        RefreshHunt();
    }

    void HuntSearch()
    {
        if (Busy()) huntNote = "Hozir mumkin emas";
        else if (stats != null && stats.energy < huntSearchEnergy) huntNote = "Energiya yetarli emas";
        else
        {
            var e = encounters.RollHuntEncounter();
            if (e == null) huntNote = "Bu yerda ov qiladigan hech kim yo'q";
            else
            {
                if (stats != null) stats.energy = Mathf.Max(0f, stats.energy - huntSearchEnergy);
                travel.AddDays(huntSearchHours / 24f);
                huntFound = e;
                huntNote = "Iz topdingiz!";
            }
        }
        RefreshHunt();
    }

    void HuntGo()
    {
        if (huntFound == null) return;
        if (encounters.StartEncounterById(huntFound.id, null))
        {
            huntFound = null;
            huntPopup.SetActive(false);
            open = false;
        }
        else
        {
            huntNote = "Hozir mumkin emas";
            RefreshHunt();
        }
    }

    void RefreshHunt()
    {
        for (int i = huntRow.childCount - 1; i >= 0; i--) Destroy(huntRow.GetChild(i).gameObject);
        huntTime.text = FormatHours(huntSearchHours);
        huntCost.text = "-" + Mathf.RoundToInt(huntSearchEnergy);
        huntNoteText.text = huntNote;
        huntGoBtn.interactable = huntFound != null;

        if (huntFound == null)
        {
            huntEmpty.gameObject.SetActive(true);
            huntEmpty.text = "Raqib qidirish uchun\n\"Qidirish\" tugmasini bosing";
            var names = new List<string>();
            int biome = Mathf.Clamp(travel.CurrentBiome, 0, 4);
            foreach (var e in EncounterDatabase.Possible(biome, RegionId()))
                foreach (var m in e.members)
                    if (!names.Contains(m.enemy.name)) names.Add(m.enemy.name);
            if (names.Count > 10) names.RemoveRange(10, names.Count - 10);
            huntInfo.text = "Bu yerda uchrashi mumkin:\n" + (names.Count > 0 ? string.Join(", ", names) : "-");
            return;
        }

        huntEmpty.gameObject.SetActive(false);
        var sb = new System.Text.StringBuilder();
        sb.Append("<b>" + huntFound.name + "</b>" + (huntFound.boss ? "  <color=#B02E1F>(BOSS)</color>" : "") + "\n\n");
        float hp = 0f, atk = 0f;
        foreach (var m in huntFound.members)
        {
            var en = m.enemy;
            string key = string.IsNullOrEmpty(en.icon) ? en.id : en.icon;
            var cell = UiKit.NewRect("Enemy", huntRow);
            var sp = IconDatabase.Load("Icons/enemy_" + key);
            if (sp != null)
            {
                var img = UiKit.NewImage("Icon", cell, Color.white, sp);
                img.preserveAspect = true;
                img.raycastTarget = false;
                UiKit.Place(img.rectTransform, new Vector2(0f, 0.25f), Vector2.one, Vector2.zero, Vector2.zero);
            }
            var ct = InkText("Count", cell, 28, TextAnchor.MiddleCenter);
            ct.fontStyle = FontStyle.Bold;
            UiKit.Place(ct.rectTransform, Vector2.zero, new Vector2(1f, 0.25f), Vector2.zero, Vector2.zero);
            ct.text = "x" + m.count;

            sb.Append(en.name + " x" + m.count + "\n");
            sb.Append("   Sog'liq " + Mathf.RoundToInt(en.hp) + ", zarba " + Mathf.RoundToInt(en.attack) +
                      ", himoya " + Mathf.RoundToInt(en.defense) + "\n");
            hp += en.hp * m.count;
            atk += en.attack * m.count;
        }
        sb.Append("\nJami sog'liq: " + Mathf.RoundToInt(hp) + "\nJami zarba: " + Mathf.RoundToInt(atk));
        huntInfo.text = sb.ToString();
    }

    // bo'sh katak (bino ichida 10 tadan kam narsa bo'lsa)
    void MakeEmptySlot()
    {
        var bg = UiKit.NewImage("Empty", content, Color.clear, null);
        bg.raycastTarget = false;
        var lr = UiKit.NewImage("LineR", bg.transform, gridLine, null);
        lr.raycastTarget = false;
        UiKit.Place(lr.rectTransform, new Vector2(1f, 0f), Vector2.one, new Vector2(-1f, 8f), new Vector2(1f, -8f));
        var lb = UiKit.NewImage("LineB", bg.transform, gridLine, null);
        lb.raycastTarget = false;
        UiKit.Place(lb.rectTransform, Vector2.zero, new Vector2(1f, 0f), new Vector2(8f, -1f), new Vector2(-8f, 1f));
    }
    void MakeCard(ItemDef d, int n)
    {
        bool building = IsBuilding(d);
        bool selected = d.id == selectedBuilding;
        // shaffof katak; bino biroz to'qroq, tanlangani sarg'ish
        var bg = UiKit.NewImage(d.id, content,
            selected ? new Color(1f, 0.85f, 0.4f, 0.28f) : building ? new Color(0f, 0f, 0f, 0.07f) : Color.clear, null);
        var b = bg.gameObject.AddComponent<Button>();
        b.targetGraphic = bg;
        var bc = b.colors;
        bc.highlightedColor = new Color(1f, 1f, 1f, 0.9f);
        bc.pressedColor = new Color(0.8f, 0.8f, 0.8f, 1f);
        b.colors = bc;
        string id = d.id;
        b.onClick.AddListener(() => Take(id));

        var lr = UiKit.NewImage("LineR", bg.transform, gridLine, null);
        lr.raycastTarget = false;
        UiKit.Place(lr.rectTransform, new Vector2(1f, 0f), Vector2.one, new Vector2(-1f, 8f), new Vector2(1f, -8f));
        var lb = UiKit.NewImage("LineB", bg.transform, gridLine, null);
        lb.raycastTarget = false;
        UiKit.Place(lb.rectTransform, Vector2.zero, new Vector2(1f, 0f), new Vector2(8f, -1f), new Vector2(-8f, 1f));

        IconDatabase.AddRankBadge(bg.transform, IconDatabase.Rank(d));
        string bodyKey = TagValue(d, "body");
        bool wreck = HasTag(d, "wreck");
        var sprite = bodyKey != null ? IconDatabase.Load("Icons/enemy_" + bodyKey) : IconDatabase.Item(d.id);
        if (sprite != null)
        {
            var img = UiKit.NewImage("Icon", bg.transform, Color.white, sprite);
            img.raycastTarget = false;
            img.preserveAspect = true;
            UiKit.Place(img.rectTransform, Vector2.zero, Vector2.one, new Vector2(12f, 12f), new Vector2(-12f, -32f));
            if (bodyKey != null) img.color = wreck ? new Color(0.45f, 0.42f, 0.4f, 1f) : new Color(0.65f, 0.65f, 0.65f, 1f);
        }
        var cnt = InkText("Count", bg.transform, 24, TextAnchor.UpperRight);
        cnt.fontStyle = FontStyle.Bold;
        UiKit.Place(cnt.rectTransform, Vector2.zero, Vector2.one, new Vector2(8f, 8f), new Vector2(-10f, -6f));
        float left = spoilage != null ? spoilage.GroundLeft(travel.PlayerCell, d.id) : -1f;
        cnt.text = d.id == "fire"
            ? Mathf.CeilToInt(FireHoursLeft(travel.PlayerCell)) + " soat"
                        : (wreck ? "buzilgan  " : bodyKey != null ? "jasad  " : building ? "bino  " : "") + (left >= 0f ? left.ToString("0.0") + "k  " : "") + "x" + n;
        var name = InkText("Name", bg.transform, 22, TextAnchor.MiddleCenter);
        UiKit.Place(name.rectTransform, Vector2.zero, Vector2.one, new Vector2(8f, 6f), new Vector2(-8f, -30f));
        name.text = sprite != null ? "" : d.name;
    }

    void Rebuild()
    {
        for (int i = content.childCount - 1; i >= 0; i--) Destroy(content.GetChild(i).gameObject);

        int cell = travel.PlayerCell;
        var c = CellItems(cell, false);

        // shahardagi tanlangan bino: ichidagi narsalar 2 qator x 5 ustun
        var inside = city != null && city.HasSpot ? city.SpotContents() : null;
        insideMode = inside != null;
        if (facHere != null && !insideMode) { ShowFaction(); return; }
        HideFaction();
        leftTitle.text = insideMode ? "Bino ichida" : "Shu joyda";
        takeAllBtn.SetActive(!insideMode);
        if (insideMode)
        {
            for (int i = 0; i < 10; i++) MakeEmptySlot();   // qidirilmaguncha ichi ko'rinmaydi
        }
        // yonayotgan olov: olib bo'lmaydigan kartochka, birinchi bo'lib turadi
        else if (FireAt(cell))
        {
            var fd = ItemDatabase.Get("fire");
            if (fd != null) MakeCard(fd, 1);
        }
        if (c != null && !insideMode)
        {
            // avval binolar, keyin narsalar
            // avval binolar, keyin narsalar
            foreach (var kv in c)
            {
                var d = ItemDatabase.Get(kv.Key);
                if (IsBuilding(d)) MakeCard(d, kv.Value);
            }
            foreach (var kv in c)
            {
                var d = ItemDatabase.Get(kv.Key);
                if (d != null && !IsBuilding(d)) MakeCard(d, kv.Value);
            }
        }

        int biome = Mathf.Clamp(travel.CurrentBiome, 0, 4);
        var reg = travel.CurrentRegion;
        var place = places != null ? places.CurrentPlace : null;
        string where = place != null ? place.name : (reg != null ? reg.name : BiomeNames[biome]);
        titleText.text = where + ", " + travel.CurrentBiomeName.ToLower();

        var house = BestHouse(cell);
        var status = new List<string>();
        if (FireAt(cell)) status.Add("olov " + Mathf.CeilToInt(FireHoursLeft(cell)) + " soat");
        if (house != null) status.Add(house.name + (IsRadProtected(cell) ? ", radiatsiyadan himoya" : ""));

        // topiladigan narsalar
        bool onRoad = RoadSystem.Instance != null && RoadSystem.Instance.IsRoadCell(cell);
        var findIds = new List<string>();
        foreach (var kv in BiomeLoot.For(travel.CurrentBiomeId, onRoad))
            if (ItemDatabase.Get(kv.Key) != null && !findIds.Contains(kv.Key) && findIds.Count < 8) findIds.Add(kv.Key);
        bool radZone = radiation != null && radiation.ZoneRate(cell) > 0f;
        ClearRow(findRow);
        foreach (var id in findIds) RowIcon(findRow, IconDatabase.Item(id), ItemDatabase.Get(id).name);

        // raqiblar (hammasi, 6 tadan qatorda)
        var enemies = new List<EnemyDef>();
        foreach (var e in EncounterDatabase.Possible(biome, RegionId()))
            foreach (var m in e.members)
                if (m.enemy != null && !enemies.Contains(m.enemy)) enemies.Add(m.enemy);
        meetHead.text = "Bu yerda uchrashi mumkin:" + (enemies.Count == 0 ? " -" : "");
        ClearRow(meetRow);
        foreach (var en in enemies)
        {
            string key = string.IsNullOrEmpty(en.icon) ? en.id : en.icon;
            RowIcon(meetRow, IconDatabase.Load("Icons/enemy_" + key), en.name);
        }

        bool sel = selectedBuilding != null &&
           ((c != null && c.ContainsKey(selectedBuilding)) || (selectedBuilding == "fire" && FireAt(cell)));
        if (!sel) selectedBuilding = null;
        bool spot = !sel && city != null && city.HasSpot;
        bool rows = !sel && !spot;

        // sarlavha: biom nomi, ostida mayda "topish mumkin"
        string head = "<b>" + travel.CurrentBiomeName + "</b>" +
                      (status.Count > 0 ? "  <size=22>(" + string.Join(", ", status) + ")</size>" : "");
        if (rows)
            head += "\n<size=24>Bu yerda topish mumkin" + (radZone && findIds.Count > 0 ? " (radioaktiv: 2 baravar ko'p)" : "") +
                    ":" + (findIds.Count == 0 ? " hech narsa" : "") + "</size>";
        titleText.text = head;

        findRow.gameObject.SetActive(rows);
        sepLine.SetActive(rows);
        meetHead.gameObject.SetActive(rows);
        meetView.gameObject.SetActive(rows);
        findText.gameObject.SetActive(!rows);

        string label = sel ? BuildingAction(selectedBuilding) : "";
        bActionBtn.SetActive(sel && label.Length > 0);
        string second = "";
        if (sel && IsCorpse(ItemDatabase.Get(selectedBuilding))) second = "Olish";
        else if (sel && selectedBuilding == "greenhouse" && !plantings.ContainsKey(cell) && SeedsInInventory().Count > 1) second = "Boshqa urug'";
        bTakeBtn.SetActive(second.Length > 0);
        bTakeText.text = second;
        bActionText.text = label;
        if (sel) findText.text = BuildingInfo(selectedBuilding);
        var loot = spot ? city.SpotLoot() : null;
        lootGrid.gameObject.SetActive(loot != null);
        spotText.gameObject.SetActive(spot);
        if (spot)
        {
            findText.gameObject.SetActive(false);
            titleText.text = "<b>" + city.SpotTitle() + "</b>" +
                             (loot != null ? "\n<size=24>Bu yerda topish mumkin:</size>" : "");
            ClearRow(lootGrid);
            if (loot != null)
                foreach (var id in loot) RowIcon(lootGrid, IconDatabase.Item(id), ItemDatabase.Get(id).name);
            spotText.text = city.SpotInfo();
            spotText.rectTransform.offsetMax = new Vector2(-36f, loot != null ? -380f : -124f);   // mashinada matn yuqoridan
        }
    }

    // fraksiya hududi: chap tomon bo'sh, o'ngda rasm va «Kirish»
    void ShowFaction()
    {
        leftTitle.text = "Shu joyda";
        takeAllBtn.SetActive(false);
        selectedBuilding = null;
        titleText.text = "<b>" + facHere.name + "</b>";
        facImage.sprite = IconDatabase.Load("Icons/" + facHere.banner);
        facImage.gameObject.SetActive(facImage.sprite != null);
        facBtn.SetActive(true);
        findRow.gameObject.SetActive(false);
        sepLine.SetActive(false);
        meetHead.gameObject.SetActive(false);
        meetView.gameObject.SetActive(false);
        findText.gameObject.SetActive(false);
        bActionBtn.SetActive(false);
        bTakeBtn.SetActive(false);
        lootGrid.gameObject.SetActive(false);
        spotText.gameObject.SetActive(false);
        searchGo.SetActive(false);
        huntGo.SetActive(false);
    }

    void HideFaction()
    {
        facImage.gameObject.SetActive(false);
        facBtn.SetActive(false);
        searchGo.SetActive(true);
        huntGo.SetActive(true);
    }

    void OpenToken()
    {
        if (Death == null) return;
        open = false;              // qidiruv oynasi yopiladi, jeton oynasi ochiladi
        Death.OpenTokenHere();
    }

    void EnterFaction()
    {
        var fmv = FactionMapView.Instance;
        if (facHere == null || fmv == null || fmv.window == null) return;
        open = false;
        fmv.window.Open(facHere);
    }

    // 2 qator x 5 ustun: kenglik va balandlikka sig'adigan kattalik
    void FitLoot()
    {
        if (lootGrid == null || !lootGrid.gameObject.activeInHierarchy) return;
        var g = lootGrid.GetComponent<GridLayoutGroup>();
        var r = lootGrid.rect;
        float c = Mathf.Floor(Mathf.Min((r.width - g.spacing.x * 4f) / 5f, (r.height - g.spacing.y) / 2f));
        if (c > 10f && Mathf.Abs(g.cellSize.x - c) > 0.5f) g.cellSize = new Vector2(c, c);
    }

    void Update()
    {
        float s = cam != null ? cam.orthographicSize * 0.03f : 1f;
        foreach (var kv in markers)
        {
            if (kv.Value == null) continue;
            float k;
            markerSize.TryGetValue(kv.Key, out k);
            kv.Value.localScale = Vector3.one * s * (k > 0f ? k : 1f);
        }
        rotTimer += Time.deltaTime;
        if (rotTimer > 1f) { rotTimer = 0f; CheckRot(); CheckFires(); }
        if (root == null || travel == null) return;
        if (travel.locked || (stats != null && stats.IsDead)) open = false;
        if (root.activeSelf != open) root.SetActive(open);
        if (!open)
        {
            if (huntPopup.activeSelf) huntPopup.SetActive(false);
            return;
        }
        if (inventory.IsOpen) inventory.Close();
        ApplyPanel();
        FitGrid();
        foreach (var p in papers) if (p != null && p.color != paperTint) p.color = paperTint;
        if (huntPopup.activeSelf) ApplyHunt();

        facHere = FactionMapView.Instance != null ? FactionMapView.Instance.FactionHere() : null;
        // qop: qidiruv oynasi ochilganda ichidagilar chap tomonga ("Shu joyda") tushadi
        if (open && Death != null && Death.BagHere()) Death.EmptyBagTo(this);
        bool tokOn = facHere == null && Death != null && Death.TokenHere();
        bool fishOn = facHere == null && !tokOn && travel.NearWater(travel.PlayerCell);
        bool woodOn = facHere == null && !tokOn && CanChopHere();
        if (tokenBtn.activeSelf != tokOn) tokenBtn.SetActive(tokOn);
        fishBtn.SetActive(fishOn);
        woodBtn.SetActive(woodOn);
        bool both = fishOn && woodOn;
        var frt = (RectTransform)fishBtn.transform;
        var wrt = (RectTransform)woodBtn.transform;
        frt.anchorMax = new Vector2(both ? 0.5f : 1f, 0.28f);
        frt.offsetMax = new Vector2(both ? -6f : -36f, -4f);
        wrt.anchorMin = new Vector2(both ? 0.5f : 0f, 0.17f);
        wrt.offsetMin = new Vector2(both ? 6f : 36f, 0f);
        string sig = travel.PlayerCell + "|" + SaveString() + "|" + Mathf.CeilToInt(FireHoursLeft(travel.PlayerCell)) + "|" +
             selectedBuilding + "|" + PlantSig(travel.PlayerCell) + "|" + seedIndex + "|" + inventory.SaveString() + "|" + (city != null ? city.SpotSig() : "") + "|" + (facHere != null ? facHere.id : "");
        if (sig != lastSig)
        {
            lastSig = sig;
            Rebuild();
        }
        noteText.text = selectedBuilding != null ? note : "";
        FitRow(findRow);
        FitCols(meetRow, meetView, 6);
        FitLoot();
    }
}
 