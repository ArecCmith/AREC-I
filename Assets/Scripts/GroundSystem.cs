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
    // har qanday qidiruv (bino, mashina, jasad, tabiat, ov izi) shuncha o'yin daqiqasi oladi
    public const float SearchMinutes = 15f, NightMinutes = 30f, NightAbilityMinutes = 25f;     // oxirgisi: "Tunda qidirish" qobiliyati bilan

    public float SearchNow { get { return !IsNight() ? SearchMinutes : AbilityBonus.Get("night_search") > 0f ? NightAbilityMinutes : NightMinutes; } }
    float SearchDaysNow { get { return SearchNow / 1440f; } }

    // ---------- bo'shab qoladigan joylar (faqat shu oyna uchun) ----------
    public readonly WildMemory Wild = new WildMemory();
    int Today { get { return Mathf.FloorToInt(travel.Days + startHour / 24f); } }      // yarim tunda yangi kun

    // o'yinchi turgan joy, km da
    Vector2 KmPos
    {
        get
        {
            Vector3 s = travel.mapQuad.lossyScale, p = travel.MarkerPos - travel.mapQuad.position;
            return new Vector2(p.x / s.x * 360f * 111f, p.y / s.y * 180f * 111f);
        }
    }

    bool WildEmpty(char kind)
    {
        if (travel == null || travel.mapQuad == null) return false;
        var k = KmPos;
        return Wild.Empty(kind, k.x, k.y, Today);
    }

    void WildAdd(char kind, Vector2 km, int day) { Wild.Add(kind, km.x, km.y, day); lastSig = null; }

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
    public float huntSearchEnergy = 5f;

    [Header("Oyna ko'rinishi")]
    public float topOffset = 110f;
    public float bottomOffset = 140f;
    public int columns = 9;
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
    int shownPile = -1;                     // oynada qaysi joyning narsalari turibdi
    string selectedItem;                    // tanlangan oddiy narsa: o'ngda ma'lumoti va amallari
    InventoryPanel invPanel;
    InventoryPanel.DetailView itemView;
    RectTransform rightRt;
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
    GameObject takeAllBtn, parcelBtn;       // «Posilka jo'natish»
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
        Piles.Rename(cell, from, to);
        keepSpot = true;
        AddAt(cell, to, n);
        keepSpot = false;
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
        if (rest != null) { rest.HouseAt = HasHouse; rest.BestHouseAt = BestHouse; }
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
            AddAt(cell, coalItem, coalPerFire);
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

    // xaritada narsa qolgan joy belgilari
    GroundPiles piles;
    bool keepSpot, loadingSave;
    GroundPiles Piles
    {
        get
        {
            if (piles == null)
            {
                piles = new GameObject("GroundPiles").AddComponent<GroundPiles>();
                piles.Init(travel, cam);
                piles.HereKey = () => Here;
            }
            return piles;
        }
    }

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

    // ---------- shahar binolari ----------
    // Yerdagi narsalar katta katak (1 gradus) bo'yicha saqlanadi. Shaharda esa har bino, uning har qismi va har mashinaning
    // o'z ro'yxati bor: bankdan chiqqan narsa boshqa binoda ko'rinmaydi. Bunday ro'yxat raqami SpotBase dan katta bo'ladi.
    public const int SpotBase = 1 << 30;

    // o'yinchi hozir qaysi ro'yxat ustida turibdi
    public int Here
    {
        get
        {
            string k = city != null ? city.SpotKey : null;
            if (k == null) return travel.PlayerCell;
            uint h = 2166136261;
            unchecked { foreach (char ch in k) h = (h ^ ch) * 16777619; }
            return SpotBase | (int)(h & (SpotBase - 1));
        }
    }

    public void AddToGround(int cell, string id, int n)
    {
        // o'yinchi binoda turgan bo'lsa, narsa shu binoda qoladi; qurilgan inshootlar (uy, pech...) esa joyning o'zida
        if (travel != null && cell == travel.PlayerCell)
        {
            var d = ItemDatabase.Get(id);
            bool movable = d != null && (HasTag(d, "car") || HasTag(d, "wreck") || TagValue(d, "contents") != null || IsCorpse(d));
            if (d != null && (movable || !IsBuilding(d))) cell = Here;
        }
        AddAt(cell, id, n);
    }

    void AddAt(int cell, string id, int n)
    {
        if (n <= 0 || ItemDatabase.Get(id) == null) return;
        var c = CellItems(cell, true);
        int had;
        c.TryGetValue(id, out had);
        c[id] = had + n;
        if (loadingSave) return;      // yuklashda belgi katak to'liq o'qilgach qo'yiladi
        Piles.Note(cell, id, keepSpot);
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

    // bir marta bosilsa tanlanadi, ikki marta bosilsa inventarga olinadi (bino olinmaydi)
    void Take(string id)
    {
        var def = ItemDatabase.Get(id);
        if (DoubleTap.Hit("gr:" + id))
        {
            if (!IsBuilding(def)) TakeItem(id);
            return;
        }
        if (IsBuilding(def) || IsCorpse(def))
        {
            selectedItem = null;
            selectedBuilding = selectedBuilding == id ? null : id;
        }
        else
        {
            selectedBuilding = null;
            selectedItem = selectedItem == id ? null : id;
        }
        lastSig = null;
    }

    public void TakeItem(string id)
    {
        int n = CountHere(id);
        if (n <= 0) return;
        TakeStack(id);
        if (selectedItem == id) selectedItem = null;
        var d = ItemDatabase.Get(id);
        if (d != null) Toast.Show(d.name + " x" + n + " olindi", 1.2f);
    }

    public void Refresh() { lastSig = null; }

    // o'yinchi turgan joyda shu narsadan nechta bor
    public int CountHere(string id)
    {
        var c = CellItems(Here, false);
        int n;
        return c != null && c.TryGetValue(id, out n) ? n : 0;
    }

    // Yerdagi narsa bilan amal: "take" dagilar vaqtincha inventarga o'tadi, amal bajariladi,
    // ishlatilmay qolgani yerga qaytadi. Kiyilgan narsa inventarda qoladi.
    public bool WithGround(Dictionary<string, int> take, System.Action act)
    {
        if (Busy()) return false;
        int cell = Here;
        var before = new Dictionary<string, int>();
        var worn = new HashSet<string>();       // amaldan oldin ham kiyilgan bo'lganlar
        var c = CellItems(cell, false);
        if (c == null) return false;
        foreach (var kv in take)
        {
            int n = Mathf.Min(kv.Value, CountHere(kv.Key));
            before[kv.Key] = inventory.Count(kv.Key);
            if (inventory.IsEquipped(kv.Key)) worn.Add(kv.Key);
            if (n <= 0) continue;
            if (c[kv.Key] == n) c.Remove(kv.Key); else c[kv.Key] -= n;
            inventory.Add(kv.Key, n);
        }
        act();
        foreach (var kv in before)
        {
            int left = inventory.Count(kv.Key) - kv.Value;
            if (left <= 0 || (inventory.IsEquipped(kv.Key) && !worn.Contains(kv.Key))) continue;
            inventory.Remove(kv.Key, left);
            keepSpot = true;
            AddToGround(cell, kv.Key, left);
            keepSpot = false;
        }
        c = CellItems(cell, false);
        if (c != null && c.Count == 0) ground.Remove(cell);
        UpdateMarker(cell);
        lastSig = null;
        return true;
    }

    // tanlangan narsa ma'lumotini o'ng qog'ozda ko'rsatadi
    void ShowItem(ItemDef d)
    {
        if (itemView == null)
        {
            if (invPanel == null) invPanel = FindFirstObjectByType<InventoryPanel>(FindObjectsInactive.Include);
            if (invPanel == null || rightRt == null) return;
            itemView = invPanel.MakeView(rightRt, true);
            Stretch(itemView.rt, 0.02f, 0.02f, 0.98f, 0.83f);
        }
        itemView.rt.gameObject.SetActive(true);
        invPanel.Fill(itemView, d);
    }

    // posilka uchun: o'yinchi turgan joydagi narsalar
    public Dictionary<string, int> ItemsHere()
    {
        var c = CellItems(Here, false);
        return c != null ? new Dictionary<string, int>(c) : new Dictionary<string, int>();
    }

    public void RemoveFromGround(Dictionary<string, int> take)
    {
        int cell = Here;
        var c = CellItems(cell, false);
        if (c == null) return;
        foreach (var kv in take)
        {
            int n;
            if (!c.TryGetValue(kv.Key, out n)) continue;
            if (n <= kv.Value) c.Remove(kv.Key); else c[kv.Key] = n - kv.Value;
            if (selectedItem == kv.Key) selectedItem = null;
        }
        if (c.Count == 0) ground.Remove(cell);
        UpdateMarker(cell);
        lastSig = null;
    }

    void TakeStack(string id)
    {
        int cell = Here;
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
        var c = CellItems(Here, false);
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
        TaskSystem.Report("fire");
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
        int cell = Here;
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
        travel.AddDays(SearchDaysNow);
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
        int cell = Here;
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
        sb.Append("Vaqt: " + Mathf.RoundToInt(SearchNow) + " daqiqa");
        return sb.ToString();
    }

    void TakeFuel(ItemDef car)
    {
        int cell = Here;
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
        int cell = Here;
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
        travel.AddDays(SearchDaysNow);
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
            if (selectedBuilding == id && cell == Here) selectedBuilding = null;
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
        AddAt(cell, crop.id, total);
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
                    float left = corpseDay.TryGetValue(Here + ":" + id, out day)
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
        var home = has ? BestHouse(cell) : null;
        Piles.Sync(cell, has ? c : null, home != null ? home.id : null);
        if (cell >= SpotBase) return;       // bino ichi: xaritada alohida belgisi yo'q

        if (!has)
        {
            if (exists && m != null) Destroy(m.gameObject);
            markers.Remove(cell);
            markerKind.Remove(cell);
            markerSize.Remove(cell);
            return;
        }

        var house = home;
        if (house == null && !showGroundDots)
        {
            // oddiy narsalar belgisini GroundPiles chizadi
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
        Vector3 at;
        if (house != null && Piles.PosOf(cell, house.id, out at)) go.transform.position = new Vector3(at.x, at.y, travel.CellWorldPos(cell).z + 0.07f);
        else go.transform.position = travel.CellWorldPos(cell) + new Vector3(0f, 0f, 0.07f);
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
            var shownHere = city.SpotLoot();
            note = city.SearchSpot(SearchDaysNow);
            if (!wasSearched) TryRare(travel.PlayerCell, shownHere);
            if (night && !wasSearched)
            {
                if (!ability)
                {
                    string l = inventory.UseLampCharge();
                    if (l != null) note += "\n" + l;
                }
            }
            lastSig = null;
            return;
        }
        if (WildEmpty(WildMemory.Items))
        {
            note = "Bu atrofda hech narsa qolmadi. Boshqa joyga boring";
            Toast.Show(note, 3f);
            return;
        }
        WildAdd(WildMemory.Items, KmPos, Today);
        int biome = travel.CurrentBiome;
        int cell = travel.PlayerCell;
        int bid = travel.CurrentBiomeId;
        bool road = RoadSystem.Instance != null && RoadSystem.Instance.IsRoadCell(cell);
        float zone = radiation != null ? radiation.ZoneRate(cell) : 0f;
        var found = new List<string>();
        bool radGround = travel.CurrentRad;
        if (BiomeLoot.For(bid, road, radGround).Count == 0) note = "Bu yerda hech narsa topilmaydi";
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
                    string id = BiomeLoot.Roll(bid, road, radGround);
                    var d = ItemDatabase.Get(id);
                    if (d == null) continue;
                    AddToGround(cell, id, 1);
                    found.Add(d.name);
                }
            }
            note = found.Count > 0 ? "Topildi: " + string.Join(", ", found) : "Hech narsa topilmadi";
        }
        var listed = new List<string>();
        foreach (var kv in BiomeLoot.For(bid, road, radGround)) listed.Add(kv.Key);
        TryRare(cell, listed);
        float spent = SearchDaysNow;
        travel.AddDays(spent);
        // uy dam olishda himoya qiladi, qidiruvda emas
        if (zone > 0f && radiation != null && stats != null && IsRadProtected(cell))
        {
            float dose = radiation.NetRate(cell) * spent * 24f;
            stats.radiation += dose;
            if (dose > 0f) note += "\nRadiatsiya +" + dose.ToString("0.#");
        }
        if (stats != null) stats.NotifySearched(biome);
    }

    // ---------- kutilmagan topilma: oynada rasmi yo'q narsa ----------
    // Kuniga ko'pi bilan bitta. Qimmat narsa kamroq uchraydi (rare_finds.csv: value - narxi)
    [Range(0f, 1f)] public float rareChance = 0.1f;
    class Rare { public string id; public float weight; public int min, max; }
    static List<Rare> rares;

    static List<Rare> Rares()
    {
        if (rares != null) return rares;
        rares = new List<Rare>();
        var ta = Resources.Load<TextAsset>("Data/rare_finds");
        if (ta == null) { Debug.LogWarning("rare_finds.csv topilmadi"); return rares; }
        var lines = ta.text.Split('\n');
        for (int i = 1; i < lines.Length; i++)
        {
            var c = lines[i].Trim().Split(',');
            float v;
            var r = new Rare();
            if (c.Length < 4 || c[0].StartsWith("#") || ItemDatabase.Get(c[0].Trim()) == null ||
                !float.TryParse(c[1], NumberStyles.Float, CultureInfo.InvariantCulture, out v) || !int.TryParse(c[2], out r.min) || !int.TryParse(c[3], out r.max)) continue;
            r.id = c[0].Trim();
            r.min = Mathf.Max(1, r.min);
            r.max = Mathf.Max(r.min, r.max);
            r.weight = Mathf.Pow(Mathf.Max(5f, v * (r.min + r.max) * 0.5f), -0.7f);
            rares.Add(r);
        }
        return rares;
    }

    void TryRare(int cell, List<string> shown)
    {
        if (Wild.rareDay == Today || Random.value >= rareChance) return;
        float sum = 0f;
        foreach (var r in Rares()) if (shown == null || !shown.Contains(r.id)) sum += r.weight;
        float x = Random.value * sum;
        Rare got = null;
        foreach (var r in Rares())
        {
            if (shown != null && shown.Contains(r.id)) continue;
            got = r;
            x -= r.weight;
            if (x <= 0f) break;
        }
        if (got == null) return;
        Wild.rareDay = Today;
        int n = Random.Range(got.min, got.max + 1);
        AddToGround(cell, got.id, n);
        Toast.Show("Kutilmagan topilma: " + ItemDatabase.Get(got.id).name + (n > 1 ? " x" + n : ""), 3f);
        lastSig = null;
    }

    void DoHunt()
    {
        if (Busy() || encounters == null) { note = "Hozir mumkin emas"; return; }
        if (WildEmpty(WildMemory.Animals)) { note = "Bu atrofda ov qiladigan hech kim qolmadi"; return; }
        encounters.RefreshContext();
        var e = EncounterDatabase.RandomEncounter(travel.CurrentBiome, RegionId());
        if (e == null) { note = "Bu yerda ov qiladigan hech kim yo'q"; return; }
        travel.AddDays(huntDays);
        note = encounters.StartEncounterById(e.id, HuntDone()) ? "Iz topdingiz: " + e.name : "Ov natija bermadi";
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
            string where = Piles.SaveCell(kv.Key);
            parts.Add(kv.Key + "|" + string.Join(";", items) + (where.Length > 0 ? "|" + where : ""));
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
        Piles.Clear();
        if (string.IsNullOrEmpty(data)) return;
        foreach (var e in data.Split('~'))
        {
            string[] f = e.Split('|');
            if (f.Length < 2) continue;
            int cell;
            if (!int.TryParse(f[0], out cell)) continue;
            loadingSave = true;
            foreach (var part in f[1].Split(';'))
            {
                string[] kv = part.Split(':');
                int n;
                if (kv.Length < 2 || !int.TryParse(kv[1], out n)) continue;
                AddAt(cell, kv[0], n);
                var def = ItemDatabase.Get(kv[0]);
                if (n > 0 && IsCorpse(def)) corpseDay[cell + ":" + kv[0]] = travel != null ? travel.Days : 0f;
            }
            loadingSave = false;
            if (f.Length > 2) Piles.LoadCell(cell, f[2]);
            var items = CellItems(cell, false);
            if (items != null)
            {
                foreach (var id in new List<string>(items.Keys)) Piles.Note(cell, id, true);   // eski saqlash: joyi yozilmagan
                UpdateMarker(cell);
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
        if (btnGreenSp != null)   // yashil faqat bosilgan paytda
        {
            if (sp == btnGreenSp && btnLightSp != null)
            {
                b.sprite = btnLightSp;
                b.type = btnLightSp.border != Vector4.zero ? Image.Type.Sliced : Image.Type.Simple;
            }
            bb.transition = Selectable.Transition.SpriteSwap;
            var ss = bb.spriteState;
            ss.pressedSprite = btnGreenSp;
            bb.spriteState = ss;
        }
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

    // ---------- qidiruv oynasi: ui_search_window rasmi ----------
    [Header("Qidiruv oynasi (ui_search_window rasmiga nisbatan, 0..1)")]
    public float leftOffset = 0f;     // chap chetdan ichkariga
    public float rightOffset = 0f;    // o'ng chetdan ichkariga
    public Rect sLeftTitle = new Rect(0.0930f, 0.7884f, 0.3906f, 0.0794f);
    public Rect sTakeAll = new Rect(0.4918f, 0.7989f, 0.1101f, 0.0595f);
    public Rect sParcel = new Rect(0.3300f, 0.7989f, 0.1500f, 0.0595f);
    public Rect sGrid = new Rect(0.0811f, 0.1138f, 0.5305f, 0.5992f);
    public Rect sTitle = new Rect(0.6793f, 0.7910f, 0.1778f, 0.0794f);
    public Rect sClose = new Rect(0.8668f, 0.7923f, 0.0417f, 0.0741f);
    public Rect sRight = new Rect(0.6689f, 0.2222f, 0.2515f, 0.6601f);
    public Rect sButtons = new Rect(0.6622f, 0.0992f, 0.2664f, 0.0820f);
    [Range(0.1f, 0.5f)] public float buttonWidth = 0.23f;   // bitta tugma kengligi (tugmalar qatoriga nisbatan)
    public int enemyColumns = 7;
    RectTransform btnBar;
    Text findHead;
    [Tooltip("Rasm ichida ramkaning o'zi qayerda (shaffof hoshiyasiz)")]
    public Rect sFrame = new Rect(0.0357f, 0.0397f, 0.9278f, 0.9220f);
    RectTransform winRt;

    // rasm chetidagi shaffof hoshiya panel tashqarisiga chiqadi: ramka panellar orasini to'liq egallaydi
    void ApplyFrame()
    {
        if (winRt == null || sFrame.width <= 0f || sFrame.height <= 0f) return;
        winRt.anchorMin = new Vector2(-sFrame.x / sFrame.width, -sFrame.y / sFrame.height);
        winRt.anchorMax = new Vector2((1f - sFrame.x) / sFrame.width, (1f - sFrame.y) / sFrame.height);
        winRt.offsetMin = Vector2.zero;
        winRt.offsetMax = Vector2.zero;
    }

    RectTransform Area(string n, Transform parent, Rect r)
    {
        var rt = UiKit.NewRect(n, parent);
        PlaceArea(rt, r);
        return rt;
    }

    static void Stretch(RectTransform rt, float x0, float y0, float x1, float y1)
    {
        UiKit.Place(rt, new Vector2(x0, y0), new Vector2(x1, y1), Vector2.zero, Vector2.zero);
    }

    static void BestFit(Text t, int min, int max)
    {
        t.resizeTextForBestFit = true;
        t.resizeTextMinSize = min;
        t.resizeTextMaxSize = max;
    }

    // rasmdagi joy ustida ko'rinmas tugma va yozuv
    GameObject OverlayButton(Transform parent, Rect r, string label, UnityEngine.Events.UnityAction act, int size)
    {
        var img = UiKit.NewImage(label.Length > 0 ? label : "Close", parent, new Color(1f, 1f, 1f, 0f), null);
        PlaceArea(img.rectTransform, r);
        var b = img.gameObject.AddComponent<Button>();
        b.targetGraphic = img;
        b.onClick.AddListener(act);
        if (label.Length > 0)
        {
            var t = UiKit.NewText("T", img.transform, size, TextAnchor.MiddleCenter);
            UiKit.Place(t.rectTransform, Vector2.zero, Vector2.one, new Vector2(6f, 2f), new Vector2(-6f, -2f));
            t.color = Cream;
            t.fontStyle = FontStyle.Bold;
            t.raycastTarget = false;
            BestFit(t, 12, size);
            t.text = label;
        }
        return img.gameObject;
    }

    // pastki qatordagi tugma: kengligi Update'da beriladi, kam bo'lsa markazga yig'iladi
    GameObject BarButton(Transform bar, string label, UnityEngine.Events.UnityAction act, Sprite sp)
    {
        Text t;
        var b = Btn(bar, label, act, 24, sp, out t);
        BestFit(t, 12, 24);
        b.gameObject.AddComponent<LayoutElement>().preferredWidth = 100f;
        return b.gameObject;
    }

    Text RightText(string n, Transform parent, int size, TextAnchor a)
    {
        var t = UiKit.NewText(n, parent, size, a);
        t.color = Ink;
        return t;
    }

    void BuildUi()
    {
        var winSp = IconDatabase.Load("Icons/ui/ui_search_window") ?? IconDatabase.Load("Icons/ui_search_window");
        parchSp = IconDatabase.Load("Icons/ui_paper_panel") ?? IconDatabase.Load("Icons/ui_parchment");
        btnGreenSp = IconDatabase.Load("Icons/ui_btn_green");
        btnLightSp = IconDatabase.Load("Icons/ui_btn_light");
        btnFrameSp = IconDatabase.Load("Icons/ui_btn_frame");
        clockSp = IconDatabase.Load("Icons/ui_icon_clock");

        var canvas = UiKit.MakeCanvas("GroundUI", 20);
        var panel = UiKit.NewImage("GroundPanel", canvas.transform, new Color(0f, 0f, 0f, 0f), null);
        root = panel.gameObject;
        panelRt = panel.rectTransform;
        ApplyPanel();
        var win = UiKit.NewImage("Window", panel.transform, winSp != null ? Color.white : new Color(0.1f, 0.08f, 0.06f, 1f), winSp);
        win.raycastTarget = false;
        winRt = win.rectTransform;
        ApplyFrame();
        var pt = win.transform;

        // chap: sarlavha, «Hammasini olish», narsalar katagi
        var lta = Area("LeftTitleArea", pt, sLeftTitle);
        leftTitle = RightText("LeftTitle", lta, 34, TextAnchor.MiddleLeft);
        leftTitle.fontStyle = FontStyle.Bold;
        BestFit(leftTitle, 14, 34);
        UiKit.Place(leftTitle.rectTransform, Vector2.zero, Vector2.one, new Vector2(18f, 0f), new Vector2(-8f, 0f));
        leftTitle.text = "Shu joyda";
        takeAllBtn = OverlayButton(pt, sTakeAll, "Hammasini olish", TakeAll, 24);
        Text pl;
        var pb = Btn(pt, "Posilka jo'natish", () => { if (ParcelSystem.Instance != null) ParcelSystem.Instance.Open(); }, 24, btnLightSp, out pl);
        PlaceArea(pb.rectTransform, sParcel);
        BestFit(pl, 12, 24);
        parcelBtn = pb.gameObject;

        var gridImg = UiKit.NewImage("GridArea", pt, new Color(1f, 1f, 1f, 0f), null);   // sudrash uchun
        PlaceArea(gridImg.rectTransform, sGrid);
        var sr = gridImg.gameObject.AddComponent<ScrollRect>();
        gridVp = UiKit.NewRect("Viewport", gridImg.transform);
        UiKit.Place(gridVp, Vector2.zero, Vector2.one, new Vector2(14f, 14f), new Vector2(-14f, -14f));
        gridVp.gameObject.AddComponent<RectMask2D>();
        content = UiKit.NewRect("Content", gridVp);
        content.anchorMin = new Vector2(0f, 1f);
        content.anchorMax = new Vector2(1f, 1f);
        content.pivot = new Vector2(0.5f, 1f);
        content.offsetMin = Vector2.zero;
        content.offsetMax = Vector2.zero;
        gridLayout = content.gameObject.AddComponent<GridLayoutGroup>();
        gridLayout.cellSize = new Vector2(100f, 100f);
        gridLayout.spacing = Vector2.zero;
        gridLayout.childAlignment = TextAnchor.UpperLeft;
        gridLayout.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
        gridLayout.constraintCount = columns;
        content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        sr.viewport = gridVp;
        sr.content = content;
        sr.horizontal = false;
        sr.vertical = true;
        sr.movementType = ScrollRect.MovementType.Clamped;
        sr.scrollSensitivity = 30f;

        // o'ng: sarlavha va yopish
        var ta = Area("TitleArea", pt, sTitle);
        titleText = RightText("Title", ta, 30, TextAnchor.MiddleLeft);
        titleText.supportRichText = true;
        BestFit(titleText, 12, 30);
        UiKit.Place(titleText.rectTransform, Vector2.zero, Vector2.one, new Vector2(12f, 2f), new Vector2(-8f, -2f));
        OverlayButton(pt, sClose, "", () => { open = false; huntPopup.SetActive(false); }, 10);

        // o'ng qog'oz ichi (y: 1 = tepa, 0 = past)
        var right = Area("Info", pt, sRight);
        rightRt = right;

        findText = RightText("Find", right, 24, TextAnchor.UpperLeft);   // tanlangan bino haqida
        Stretch(findText.rectTransform, 0.04f, 0.36f, 0.96f, 0.82f);
        meetText = RightText("Meet", right, 24, TextAnchor.UpperLeft);
        Stretch(meetText.rectTransform, 0.04f, 0.30f, 0.96f, 0.36f);
        meetText.gameObject.SetActive(false);

        findHead = RightText("FindHead", right, 22, TextAnchor.MiddleLeft);
        findHead.supportRichText = true;
        BestFit(findHead, 12, 22);
        Stretch(findHead.rectTransform, 0.04f, 0.76f, 0.96f, 0.824f);

        findRow = UiKit.NewRect("FindRow", right);
        Stretch(findRow, 0.04f, 0.635f, 0.96f, 0.755f);
        var fg = findRow.gameObject.AddComponent<GridLayoutGroup>();
        fg.cellSize = new Vector2(60f, 60f);
        fg.spacing = new Vector2(6f, 0f);
        fg.childAlignment = TextAnchor.MiddleLeft;
        fg.constraint = GridLayoutGroup.Constraint.FixedRowCount;
        fg.constraintCount = 1;

        // shahardagi bino: topiladigan narsalar, 2 qator x 5 ustun
        lootGrid = UiKit.NewRect("LootGrid", right);
        Stretch(lootGrid, 0.04f, 0.42f, 0.96f, 0.755f);
        var lg = lootGrid.gameObject.AddComponent<GridLayoutGroup>();
        lg.cellSize = new Vector2(60f, 60f);
        lg.spacing = new Vector2(6f, 6f);
        lg.childAlignment = TextAnchor.UpperLeft;
        lg.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
        lg.constraintCount = 5;
        lootGrid.gameObject.SetActive(false);
        spotText = RightText("SpotInfo", right, 22, TextAnchor.UpperLeft);
        Stretch(spotText.rectTransform, 0.04f, 0.04f, 0.96f, 0.40f);
        spotText.gameObject.SetActive(false);

        sepLine = UiKit.NewRect("Sep", right).gameObject;   // chiziq rasmning o'zida bor

        meetHead = RightText("MeetHead", right, 22, TextAnchor.MiddleLeft);
        BestFit(meetHead, 12, 22);
        Stretch(meetHead.rectTransform, 0.04f, 0.55f, 0.96f, 0.605f);

        // raqiblar: sig'masa pastga aylantiriladi
        var mv = UiKit.NewImage("MeetView", right, new Color(0f, 0f, 0f, 0.001f), null);
        meetView = mv.rectTransform;
        Stretch(meetView, 0.04f, 0.09f, 0.96f, 0.545f);
        meetView.gameObject.AddComponent<RectMask2D>();
        meetRow = UiKit.NewRect("MeetRow", meetView);
        meetRow.anchorMin = new Vector2(0f, 1f);
        meetRow.anchorMax = Vector2.one;
        meetRow.pivot = new Vector2(0.5f, 1f);
        meetRow.offsetMin = Vector2.zero;
        meetRow.offsetMax = Vector2.zero;
        var mg = meetRow.gameObject.AddComponent<GridLayoutGroup>();
        mg.cellSize = new Vector2(60f, 60f);
        mg.spacing = new Vector2(6f, 6f);
        mg.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
        mg.constraintCount = enemyColumns;
        meetRow.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        var msr = meetView.gameObject.AddComponent<ScrollRect>();
        msr.viewport = meetView;
        msr.content = meetRow;
        msr.horizontal = false;
        msr.vertical = true;
        msr.movementType = ScrollRect.MovementType.Clamped;
        msr.scrollSensitivity = 30f;

        // tanlangan bino amallari
        var ba = Btn(right, "", OnBuildingAction, 24, btnGreenSp, out bActionText);
        Stretch(ba.rectTransform, 0.04f, 0.24f, 0.55f, 0.34f);
        BestFit(bActionText, 12, 24);
        bActionBtn = ba.gameObject;
        bActionBtn.SetActive(false);
        var bt = Btn(right, "Olish", OnSecondAction, 24, btnLightSp, out bTakeText);
        Stretch(bt.rectTransform, 0.57f, 0.24f, 0.96f, 0.34f);
        BestFit(bTakeText, 12, 24);
        bTakeBtn = bt.gameObject;
        bTakeBtn.SetActive(false);

        noteText = RightText("Note", right, 22, TextAnchor.MiddleCenter);
        Stretch(noteText.rectTransform, 0.04f, 0.08f, 0.96f, 0.23f);

        // fraksiya: katta rasm
        facImage = UiKit.NewImage("FactionImage", right, Color.white, null);
        facImage.raycastTarget = false;
        facImage.preserveAspect = true;
        Stretch(facImage.rectTransform, 0.04f, 0.04f, 0.96f, 0.82f);
        facImage.gameObject.SetActive(false);

        // pastki tugmalar qatori: bir xil kattalikda, markazga yig'iladi
        btnBar = Area("Buttons", pt, sButtons);
        var hl = btnBar.gameObject.AddComponent<HorizontalLayoutGroup>();
        hl.childAlignment = TextAnchor.MiddleCenter;
        hl.spacing = 6f;
        hl.padding = new RectOffset(8, 8, 6, 6);
        hl.childControlWidth = true;
        hl.childControlHeight = true;
        hl.childForceExpandWidth = false;
        hl.childForceExpandHeight = true;
        tokenBtn = BarButton(btnBar, "Jeton", OpenToken, btnLightSp);
        fishBtn = BarButton(btnBar, "Baliqchilik", DoFish, btnLightSp);
        woodBtn = BarButton(btnBar, "Daraxt kesish", DoChop, btnLightSp);
        searchGo = BarButton(btnBar, "Qidirish", DoSearch, btnLightSp);
        huntGo = BarButton(btnBar, "Ovlash", OpenHunt, btnLightSp);
        facBtn = BarButton(btnBar, "Kirish", EnterFaction, btnGreenSp);
        tokenBtn.SetActive(false);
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
        var bg = UiKit.NewImage("I", row, UiKit.ItemBack, null);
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
        UiKit.Place(panelRt, Vector2.zero, Vector2.one, new Vector2(leftOffset, bottomOffset), new Vector2(-rightOffset, -topOffset));
    }

    // Panjara qog'ozni to'liq egallaydi va hamma holatda bir xil: bino ichida ham, qidirilgandan keyin ham
    int gridRows = 5, cellsMade;

    void FitGrid()
    {
        if (gridLayout == null || gridVp == null || columns <= 0) return;
        float w = gridVp.rect.width / columns, h = gridVp.rect.height;
        if (w < 20f || h < 20f) return;
        int rows = Mathf.Max(1, Mathf.RoundToInt(h / w));
        var size = new Vector2(w, h / rows);
        if (rows != gridRows) { gridRows = rows; lastSig = null; }
        if ((gridLayout.cellSize - size).sqrMagnitude > 0.01f || gridLayout.constraintCount != columns)
        {
            gridLayout.cellSize = size;
            gridLayout.constraintCount = columns;
        }
    }

    // katak chiziqlari uzluksiz: har katak o'ng va pastki chizig'ini, chetdagilari tashqi chiziqni ham chizadi
    void CellLines(Transform cell)
    {
        int i = cellsMade++;
        const float T = 2f;
        CellLine(cell, new Vector2(1f, 0f), Vector2.one, new Vector2(-T, 0f), Vector2.zero);
        CellLine(cell, Vector2.zero, new Vector2(1f, 0f), Vector2.zero, new Vector2(-T, T));
        if (i % columns == 0) CellLine(cell, Vector2.zero, new Vector2(0f, 1f), new Vector2(0f, T), new Vector2(T, 0f));
        if (i < columns) CellLine(cell, new Vector2(0f, 1f), Vector2.one, new Vector2(i == 0 ? T : 0f, -T), new Vector2(-T, 0f));
    }

    void CellLine(Transform cell, Vector2 aMin, Vector2 aMax, Vector2 oMin, Vector2 oMax)
    {
        var l = UiKit.NewImage("Line", cell, gridLine, null);
        l.raycastTarget = false;
        UiKit.Place(l.rectTransform, aMin, aMax, oMin, oMax);
    }

    // qolgan joy bo'sh kataklar bilan to'ldiriladi
    void FillGrid()
    {
        int total = Mathf.Max(columns * gridRows, (cellsMade + columns - 1) / columns * columns);
        while (cellsMade < total) MakeEmptySlot();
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
        else if (WildEmpty(WildMemory.Animals)) huntNote = "Bu atrofda hech kim qolmadi. Boshqa joyga boring";
        else if (stats != null && stats.energy < huntSearchEnergy) huntNote = "Energiya yetarli emas";
        else
        {
            var e = encounters.RollHuntEncounter();
            if (e == null) huntNote = "Bu yerda ov qiladigan hech kim yo'q";
            else
            {
                if (stats != null) stats.energy = Mathf.Max(0f, stats.energy - huntSearchEnergy);
                travel.AddDays(SearchDaysNow);
                huntFound = e;
                huntNote = "Iz topdingiz!";
            }
        }
        RefreshHunt();
    }

    // ov jangi tugadi: faqat o'ldirgan bo'lsa shu kun hisobga olinadi
    System.Action<bool> HuntDone()
    {
        var km = KmPos;
        int day = Today;
        return win => { if (win) WildAdd(WildMemory.Animals, km, day); };
    }

    void HuntGo()
    {
        if (huntFound == null) return;
        if (encounters.StartEncounterById(huntFound.id, HuntDone()))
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
        huntTime.text = FormatHours(SearchNow / 60f);
        huntCost.text = "-" + Mathf.RoundToInt(huntSearchEnergy);
        huntNoteText.text = huntNote;
        huntGoBtn.interactable = huntFound != null;

        if (huntFound == null)
        {
            huntEmpty.gameObject.SetActive(true);
            huntEmpty.text = "Raqib qidirish uchun\n\"Qidirish\" tugmasini bosing";
            var names = new List<string>();
            int biome = Mathf.Clamp(travel.CurrentBiome, 0, 4);
            if (encounters != null) encounters.RefreshContext();
            if (!WildEmpty(WildMemory.Animals))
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

    // bo'sh katak
    void MakeEmptySlot()
    {
        var bg = UiKit.NewImage("Empty", content, Color.clear, null);
        bg.raycastTarget = false;
        CellLines(bg.transform);
    }
    void MakeCard(ItemDef d, int n)
    {
        bool building = IsBuilding(d);
        bool selected = d.id == selectedBuilding || d.id == selectedItem;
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

        CellLines(bg.transform);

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
        float left = spoilage != null ? spoilage.GroundLeft(Here, d.id) : -1f;
        cnt.text = d.id == "fire"
            ? Mathf.CeilToInt(FireHoursLeft(travel.PlayerCell)) + " soat"
                        : (wreck ? "buzilgan  " : bodyKey != null ? "jasad  " : building ? "bino  " : "") + (left >= 0f ? left.ToString("0.0") + "k  " : "") + "x" + n;
        var name = InkText("Name", bg.transform, 22, TextAnchor.MiddleCenter);
        UiKit.Place(name.rectTransform, Vector2.zero, Vector2.one, new Vector2(8f, 6f), new Vector2(-8f, -30f));
        name.text = sprite != null ? "" : d.name;
    }

    // shu joydagi narsalar o'zgarganini bilish uchun (butun dunyodagini emas: tez ishlaydi)
    readonly System.Text.StringBuilder pileSb = new System.Text.StringBuilder();
    string PileSig()
    {
        pileSb.Length = 0;
        var c = CellItems(Here, false);
        if (c != null) foreach (var kv in c) pileSb.Append(kv.Key).Append(':').Append(kv.Value).Append(';');
        return pileSb.ToString();
    }

    void Rebuild()
    {
        cellsMade = 0;
        for (int i = content.childCount - 1; i >= 0; i--) Destroy(content.GetChild(i).gameObject);

        int cell = travel.PlayerCell;
        int here = Here;
        if (here != shownPile)          // boshqa joyga o'tildi: oldingi tanlov bekor
        {
            shownPile = here;
            selectedBuilding = null;
            selectedItem = null;
        }
        var c = CellItems(here, false);
        bool inSpot = city != null && city.HasSpot;     // shahardagi bino (yoki mashina) ustida

        // shahardagi tanlangan bino: qidirilgandan keyin narsalar shu kataklarga tushadi
        var inside = city != null && city.HasSpot ? city.SpotContents() : null;
        insideMode = inside != null;
        if (facHere != null && !inSpot) { ShowFaction(); FillGrid(); return; }
        HideFaction();
        huntGo.SetActive(!inSpot);          // bino ichida ov qilinmaydi
        leftTitle.text = inSpot && !city.SpotIsCar ? "Bino ichida" : "Shu joyda";
        takeAllBtn.SetActive(!insideMode);
        parcelBtn.SetActive(!insideMode);
        // bino ichi qidirilmaguncha ko'rinmaydi: faqat bo'sh kataklar
        // yonayotgan olov: olib bo'lmaydigan kartochka, birinchi bo'lib turadi
        if (!inSpot && FireAt(cell))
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
        FillGrid();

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
        bool noItems = WildEmpty(WildMemory.Items), noAnimals = WildEmpty(WildMemory.Animals);      // qidirilaverib bo'shagan joy
        if (!noItems)
        foreach (var kv in BiomeLoot.For(travel.CurrentBiomeId, onRoad, travel.CurrentRad))
            if (ItemDatabase.Get(kv.Key) != null && !findIds.Contains(kv.Key) && findIds.Count < 8) findIds.Add(kv.Key);
        bool radZone = radiation != null && radiation.ZoneRate(cell) > 0f;
        ClearRow(findRow);
        foreach (var id in findIds) RowIcon(findRow, IconDatabase.Item(id), ItemDatabase.Get(id).name);

        // raqiblar (hammasi, 6 tadan qatorda)
        var enemies = new List<EnemyDef>();
        if (encounters != null) encounters.RefreshContext();
        if (!noAnimals)
        foreach (var e in EncounterDatabase.Possible(biome, RegionId()))
            foreach (var m in e.members)
                if (m.enemy != null && !enemies.Contains(m.enemy)) enemies.Add(m.enemy);
        meetHead.text = "Bu yerda uchrashi mumkin:" + (noAnimals ? " hech kim qolmadi" : enemies.Count == 0 ? " -" : "");
        ClearRow(meetRow);
        foreach (var en in enemies)
        {
            string key = string.IsNullOrEmpty(en.icon) ? en.id : en.icon;
            RowIcon(meetRow, IconDatabase.Load("Icons/enemy_" + key), en.name);
        }

        bool sel = selectedBuilding != null &&
           ((c != null && c.ContainsKey(selectedBuilding)) || (selectedBuilding == "fire" && !inSpot && FireAt(cell)));
        if (!sel) selectedBuilding = null;
        if (selectedItem != null && (insideMode || c == null || !c.ContainsKey(selectedItem))) selectedItem = null;
        var itemDef = selectedItem != null ? ItemDatabase.Get(selectedItem) : null;
        bool spot = !sel && itemDef == null && city != null && city.HasSpot;
        bool rows = !sel && !spot && itemDef == null;

        // sarlavha: biom nomi (holat qavsda), "topish mumkin" alohida qatorda
        titleText.text = "<b>" + travel.CurrentBiomeName + "</b>" +
                         (status.Count > 0 ? " (" + string.Join(", ", status) + ")" : "");
        findHead.text = "Bu yerda topish mumkin" + (radZone && findIds.Count > 0 ? " (radioaktiv: 2 baravar ko'p)" : "") +
                        ":" + (noItems ? " hech narsa qolmadi" : findIds.Count == 0 ? " hech narsa" : "");
        findHead.gameObject.SetActive(rows);

        findRow.gameObject.SetActive(rows);
        sepLine.SetActive(rows);
        meetHead.gameObject.SetActive(rows);
        meetView.gameObject.SetActive(rows);
        findText.gameObject.SetActive(!rows && itemDef == null);

        string label = sel ? BuildingAction(selectedBuilding) : "";
        bActionBtn.SetActive(sel && label.Length > 0);
        string second = "";
        if (sel && IsCorpse(ItemDatabase.Get(selectedBuilding))) second = "Olish";
        else if (sel && selectedBuilding == "greenhouse" && !plantings.ContainsKey(cell) && SeedsInInventory().Count > 1) second = "Boshqa urug'";
        bTakeBtn.SetActive(second.Length > 0);
        bTakeText.text = second;
        bActionText.text = label;
        if (sel) findText.text = BuildingInfo(selectedBuilding);
        if (sel && inSpot) titleText.text = "<b>" + city.SpotTitle() + "</b>";      // biom emas, binoning nomi
        var loot = spot ? city.SpotLoot() : null;
        lootGrid.gameObject.SetActive(loot != null);
        spotText.gameObject.SetActive(spot);
        if (spot)
        {
            findText.gameObject.SetActive(false);
            titleText.text = "<b>" + city.SpotTitle() + "</b>";
            findHead.text = "Bu yerda topish mumkin:";
            findHead.gameObject.SetActive(loot != null);
            ClearRow(lootGrid);
            if (loot != null)
                foreach (var id in loot) RowIcon(lootGrid, IconDatabase.Item(id), ItemDatabase.Get(id).name);
            spotText.text = city.SpotInfo(SearchNow);
            spotText.rectTransform.anchorMax = new Vector2(0.96f, loot != null ? 0.40f : 0.82f);   // mashinada matn yuqoridan
        }
        if (itemDef != null)
        {
            titleText.text = "<b>" + itemDef.name + "</b>";
            ShowItem(itemDef);
        }
        else if (itemView != null) itemView.rt.gameObject.SetActive(false);
    }

    // fraksiya hududi: chap tomon bo'sh, o'ngda rasm va «Kirish»
    void ShowFaction()
    {
        leftTitle.text = "Shu joyda";
        takeAllBtn.SetActive(false);
        parcelBtn.SetActive(false);
        selectedBuilding = null;
        selectedItem = null;
        if (itemView != null) itemView.rt.gameObject.SetActive(false);
        titleText.text = "<b>" + facHere.name + "</b>";
        facImage.sprite = IconDatabase.Load("Icons/" + facHere.banner);
        facImage.gameObject.SetActive(facImage.sprite != null);
        facBtn.SetActive(true);
        findRow.gameObject.SetActive(false);
        findHead.gameObject.SetActive(false);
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
        ApplyFrame();
        FitGrid();
        foreach (var p in papers) if (p != null && p.color != paperTint) p.color = paperTint;
        if (huntPopup.activeSelf) ApplyHunt();

        facHere = FactionMapView.Instance != null ? FactionMapView.Instance.FactionHere() : null;
        // qop: qidiruv oynasi ochilganda ichidagilar chap tomonga ("Shu joyda") tushadi
        if (open && Death != null && Death.BagHere()) Death.EmptyBagTo(this);
        bool tokOn = facHere == null && Death != null && Death.TokenHere();
        bool fishOn = facHere == null && !tokOn && !(city != null && city.HasSpot) && travel.NearWater(travel.PlayerCell);
        bool woodOn = facHere == null && !tokOn && !(city != null && city.HasSpot) && CanChopHere();
        if (tokenBtn.activeSelf != tokOn) tokenBtn.SetActive(tokOn);
        fishBtn.SetActive(fishOn);
        woodBtn.SetActive(woodOn);
        float bw = Mathf.Floor(btnBar.rect.width * buttonWidth);   // tugmalar kattaligi o'zgarmaydi
        foreach (Transform ch in btnBar)
        {
            var le = ch.GetComponent<LayoutElement>();
            if (le != null && Mathf.Abs(le.preferredWidth - bw) > 0.5f) le.preferredWidth = bw;
        }
        string sig = Here + "|" + PileSig() + "|" + Mathf.CeilToInt(FireHoursLeft(travel.PlayerCell)) + "|" +
             selectedBuilding + "|" + PlantSig(travel.PlayerCell) + "|" + seedIndex + "|" + inventory.SaveString() + "|" + (city != null ? city.SpotSig() : "") + (IsNight() ? "n" : "d") + (WildEmpty(WildMemory.Items) ? "0" : "1") + (WildEmpty(WildMemory.Animals) ? "0" : "1") + "|" + (facHere != null ? facHere.id : "") + "|" + selectedItem;
        if (selectedItem != null)
            sig += "|" + inventory.EquipString() + "|" + inventory.WearString() + "|" + (itemView != null ? itemView.RecipeSel : 0);
        if (sig != lastSig)
        {
            lastSig = sig;
            Rebuild();
        }
        noteText.text = selectedBuilding != null ? note : "";
        FitRow(findRow);
        FitCols(meetRow, meetView, enemyColumns);
        FitLoot();
    }
}
