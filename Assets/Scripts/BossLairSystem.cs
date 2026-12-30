using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

// ===== Boss inlari =====
// Har boss uchun bitta yaxlit dumaloq rasm (boss_lairs.csv). Oddiy xaritada doim ko'rinadi, globusda yo'q.
// Inga kirilsa: boss va oilasi bilan jang. G'alaba: o'lja yerga tushadi, birinchi marta — titul.
// Kubok (kalla) va qobiliyat profil tizimi orqali avtomatik beriladi. Belgilangan kundan keyin in qayta tiklanadi.
public class BossLairSystem : MonoBehaviour
{
    public class Lair
    {
        public string id, name, encounter, image, title, loot;
        public float lat, lon, radiusKm, respawnDays;
        public Vector3 pos;
        public float clearedDay = -1f;   // oxirgi g'alaba kuni (-1: hali yengilmagan)
        public bool everCleared;         // titul olinganmi
        public Transform tr;
        public SpriteRenderer sr;
        public RectTransform label;
        public Text labelText;
        public bool asked;               // rasmi so'ralgan
    }

    public TravelController travel;
    public CityMapView mapView;
    public PlaceLayer places;
    public Camera cam;
    public EncounterSystem encounters;
    public GroundSystem ground;
    public SurvivalStats stats;
    public WorldMapSystem worldMap;

    [Header("Ko'rinish")]
    public float minPx = 26f;                    // uzoqlashganda rasm radiusi kamida shuncha piksel
    public int sortingOrder = 5;
    [Range(0.3f, 1f)] public float enterFrac = 0.85f;   // rasm radiusining shu qismiga kirilsa jang
    public Color clearedTint = new Color(0.45f, 0.45f, 0.45f, 1f);
    public int labelFont = 22;
    public Color labelColor = new Color(1f, 0.55f, 0.45f, 1f);

    public static BossLairSystem Instance { get; private set; }

    readonly List<Lair> lairs = new List<Lair>();
    readonly List<Material> mats = new List<Material>();
    float upk;
    bool built;
    Lair battleLair;
    string lastInside;
    Vector3 lastSafe;
    bool hasSafe;

    public IReadOnlyList<Lair> Lairs { get { return lairs; } }
    public System.Action<string, bool> BattleEnded;   // (in id, g'alaba) — hikoya kuzatadi
    public Lair Find(string id) { foreach (var l in lairs) if (l.id == id) return l; return null; }

    void Awake()
    {
        Instance = this;
        LoadData();
    }

    void Start()
    {
        if (cam == null) cam = Camera.main;
        if (travel == null) travel = FindFirstObjectByType<TravelController>();
        if (mapView == null) mapView = FindFirstObjectByType<CityMapView>();
        if (places == null) places = FindFirstObjectByType<PlaceLayer>();
        if (encounters == null) encounters = FindFirstObjectByType<EncounterSystem>();
        if (ground == null) ground = FindFirstObjectByType<GroundSystem>();
        if (stats == null) stats = FindFirstObjectByType<SurvivalStats>();
        if (worldMap == null) worldMap = FindFirstObjectByType<WorldMapSystem>();
        if (travel == null || mapView == null || mapView.mapQuad == null || cam == null)
        {
            Debug.LogError("BossLairSystem: Travel, CityMapView (Map Quad) yoki kamera topilmadi");
            enabled = false;
            return;
        }
        upk = mapView.mapQuad.lossyScale.y / (180f * 111f);
        Build();
    }

    void OnDestroy()
    {
        foreach (var m in mats) if (m != null) Destroy(m);
        if (Instance == this) Instance = null;
    }

    // ---------- ma'lumot ----------

    void LoadData()
    {
        lairs.Clear();
        var ta = Resources.Load<TextAsset>("Data/boss_lairs");
        if (ta == null) { Debug.LogWarning("boss_lairs.csv topilmadi"); return; }
        var lines = ta.text.Replace("\r", "").Split('\n');
        if (lines.Length < 2) return;
        var head = lines[0].Split(',');
        var m = new Dictionary<string, int>();
        for (int i = 0; i < head.Length; i++) m[head[i].Trim()] = i;
        for (int i = 1; i < lines.Length; i++)
        {
            string line = lines[i];
            if (line.Trim().Length == 0 || line.StartsWith("#")) continue;
            var c = line.Split(',');
            var l = new Lair
            {
                id = S(c, m, "id"),
                name = S(c, m, "name"),
                encounter = S(c, m, "encounter"),
                image = S(c, m, "image"),
                title = S(c, m, "title"),
                loot = S(c, m, "loot"),
                lat = F(c, m, "lat", 0f),
                lon = F(c, m, "lon", 0f),
                radiusKm = F(c, m, "radiusKm", 15f),
                respawnDays = F(c, m, "respawnDays", 365f)
            };
            if (l.id.Length > 0) lairs.Add(l);
        }
    }

    static string S(string[] c, Dictionary<string, int> m, string k)
    {
        int i;
        return m.TryGetValue(k, out i) && i < c.Length ? c[i].Trim() : "";
    }

    static float F(string[] c, Dictionary<string, int> m, string k, float def)
    {
        float v;
        return float.TryParse(S(c, m, k), NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : def;
    }

    // ---------- xaritaga chizish ----------

    Vector3 LatLonToWorld(float la, float lo)
    {
        float u = (lo + 180f) / 360f, v = (la + 90f) / 180f;
        Vector3 s = mapView.mapQuad.lossyScale, p = mapView.mapQuad.position;
        return new Vector3(p.x + (u - 0.5f) * s.x, p.y + (v - 0.5f) * s.y, -0.4f);
    }

    void Build()
    {
        var canvas = UiKit.MakeCanvas("BossLairLabels", 6).transform;
        foreach (var l in lairs)
        {
            l.pos = LatLonToWorld(l.lat, l.lon);
            l.tr = new GameObject("Lair_" + l.id).transform;
            l.tr.position = l.pos;
            var img = new GameObject("Image").transform;
            img.SetParent(l.tr, false);
            l.sr = img.gameObject.AddComponent<SpriteRenderer>();
            l.sr.sortingOrder = sortingOrder;      // rasmi ekranga birinchi chiqqanda yuklanadi

            l.labelText = UiKit.NewText("LairLabel_" + l.id, canvas, labelFont, TextAnchor.UpperCenter);
            l.labelText.text = l.name;
            l.labelText.color = labelColor;
            l.labelText.fontStyle = FontStyle.Bold;
            l.labelText.raycastTarget = false;
            l.labelText.horizontalOverflow = HorizontalWrapMode.Overflow;
            l.labelText.verticalOverflow = VerticalWrapMode.Overflow;
            var shd = l.labelText.gameObject.AddComponent<Shadow>();
            shd.effectColor = new Color(0f, 0f, 0f, 0.9f);
            shd.effectDistance = new Vector2(2f, -2f);
            l.label = l.labelText.rectTransform;
            l.label.sizeDelta = new Vector2(420f, 40f);
            l.label.pivot = new Vector2(0.5f, 1f);
        }
        built = true;
    }

    // in rasmi: orqa fonda, bittadan
    System.Collections.IEnumerator LoadImage(Lair l)
    {
        loading = true;
        l.asked = true;
        yield return Resources.LoadAsync<Texture2D>(IconIndex.Fix(l.image));
        var sp = IconDatabase.Load(l.image);
        if (sp != null)
        {
            var b = sp.bounds.size;
            l.sr.transform.localScale = Vector3.one * (2f / Mathf.Max(b.x, b.y, 1e-4f));
            var mt = new Material(Shader.Find("Sprites/Default")) { name = "Lair_" + l.id };
            mt.mainTexture = sp.texture;
            l.sr.sharedMaterial = mt;
            l.sr.sprite = sp;
            mats.Add(mt);
        }
        else Debug.LogWarning("In rasmi topilmadi: " + l.image);
        loading = false;
    }

    bool loading;

    public bool IsCleared(Lair l)
    {
        return l.clearedDay >= 0f && travel != null && travel.Days - l.clearedDay < l.respawnDays;
    }

    void Update()
    {
        if (!built) return;
        bool globe = worldMap != null && worldMap.IsOpen;
        float half = cam.orthographicSize;
        float px = 2f * half / Mathf.Max(1, Screen.height);
        float mul = places != null ? places.LabelScaleFor(half) : 1f;

        foreach (var l in lairs)
        {
            // dunyo xaritasida faqat yaqinlashganda va uyasi yoqilgan bo'lsa
            bool show = !globe || (WorldMapSystem.Near && WorldMapSystem.Shown(WorldMapSystem.Layer.Lair));
            if (l.tr.gameObject.activeSelf != show) l.tr.gameObject.SetActive(show);
            float r = globe ? WorldMapSystem.Px(12f, 28f) * px : Mathf.Max(l.radiusKm * upk, minPx * px);
            l.tr.localScale = new Vector3(r, r, 1f);
            Color want = IsCleared(l) ? clearedTint : Color.white;
            if (l.sr.color != want) l.sr.color = want;

            Vector3 bv = cam.WorldToViewportPoint(l.pos - new Vector3(0f, r, 0f));
            bool on = show && bv.x > -0.1f && bv.x < 1.1f && bv.y > -0.1f && bv.y < 1.1f;
            if (!on) { MapLabels.Hide(l.labelText); continue; }
            if (!l.asked && !loading) StartCoroutine(LoadImage(l));
            l.label.anchorMin = l.label.anchorMax = new Vector2(bv.x, bv.y);
            l.label.anchoredPosition = new Vector2(0f, places != null ? -places.labelGap : -8f);
            int fs = globe ? WorldMapSystem.FontSize(13, 22) : Mathf.RoundToInt(labelFont * mul);
            if (l.labelText.fontSize != fs) l.labelText.fontSize = fs;
            MapLabels.Show(l.labelText, 7f);
        }

        // inga kirish
        Vector3 mp = travel.MarkerPos;
        Lair inside = null;
        foreach (var l in lairs)
        {
            if (IsCleared(l)) continue;
            if (((Vector2)(mp - l.pos)).magnitude <= l.radiusKm * enterFrac * upk) { inside = l; break; }
        }
        if (inside == null)
        {
            lastSafe = mp;
            hasSafe = true;
            lastInside = null;
            return;
        }
        if (inside.id != lastInside)
        {
            lastInside = inside.id;
            Enter(inside);
        }
    }

    // ---------- jang ----------

    void Enter(Lair l)
    {
        if (battleLair != null || encounters == null) return;
        if (travel.IsMoving) travel.TeleportWorld(travel.MarkerPos, l.lat, l.lon);
        battleLair = l;
        // avval raqiblar oynasi: yakka yoki sheriklar bilan
        EncounterDef enc = null;
        foreach (var x in EncounterDatabase.All) if (x.id == l.encounter) { enc = x; break; }
        if (RaidSystem.Instance != null && RaidSystem.Instance.Open(enc, l.name, l.id, () => StartFight(l), () => OnBattleEnd(false), OnRaidEnd)) return;
        StartFight(l);
    }

    void StartFight(Lair l)
    {
        Toast.Show(l.name + ". Jang!");
        if (encounters.StartEncounterById(l.encounter, OnBattleEnd)) return;
        battleLair = null;
        PushBack(l);
    }

    // guruh jangi: o'lja allaqachon bo'lingan
    void OnRaidEnd(bool win) { shared = true; OnBattleEnd(win); shared = false; }
    bool shared;

    void OnBattleEnd(bool win)
    {
        var l = battleLair;
        battleLair = null;
        if (l == null) return;
        if (BattleEnded != null) BattleEnded(l.id, win);
        if (!win)
        {
            if (stats == null || !stats.IsDead) PushBack(l);
            return;
        }
        bool first = !l.everCleared;
        l.clearedDay = travel.Days;
        l.everCleared = true;
        string m = l.name + " tozalandi!";
        if (first && !string.IsNullOrEmpty(l.title)) m += "\nYangi titul: " + l.title;
        if (!shared)
        {
            m += GiveLoot(l);
            if (stats != null) stats.SetNote(m);
            Toast.Show(l.name + " tozalandi! O'lja Qidirish oynasida", 4f);
        }
        else if (first && !string.IsNullOrEmpty(l.title)) Toast.Show("Yangi titul: " + l.title, 4f);
        var save = FindFirstObjectByType<SaveSystem>();
        if (save != null) save.Save(false);
    }

    string GiveLoot(Lair l)
    {
        if (string.IsNullOrEmpty(l.loot) || ground == null) return "";
        var got = new List<string>();
        foreach (var entry in l.loot.Split(';'))
        {
            var kv = entry.Split(':');
            if (kv.Length < 2) continue;
            string id = kv[0].Trim();
            var item = ItemDatabase.Get(id);
            if (item == null) { Debug.LogWarning("In o'ljasi: buyum topilmadi: " + id); continue; }
            int n = RollCount(kv[1]);
            if (n <= 0) continue;
            ground.AddToGround(travel.PlayerCell, id, n);
            got.Add(item.name + " x" + n);
        }
        return got.Count > 0 ? "\nO'lja: " + string.Join(", ", got) : "";
    }

    static int RollCount(string s)
    {
        s = s.Trim();
        int a, b;
        int dash = s.IndexOf('-');
        if (dash > 0 && int.TryParse(s.Substring(0, dash), out a) && int.TryParse(s.Substring(dash + 1), out b))
            return Random.Range(a, b + 1);
        return int.TryParse(s, out a) ? a : 0;
    }

    // qochdi yoki yengildi: in tashqarisidagi oxirgi joyga
    void PushBack(Lair l)
    {
        if (!hasSafe) return;
        travel.TeleportWorld(lastSafe, l.lat, l.lon);
    }

    // ---------- titullar ----------
    public List<string> Titles()
    {
        var res = new List<string>();
        foreach (var l in lairs) if (l.everCleared && !string.IsNullOrEmpty(l.title)) res.Add(l.title);
        return res;
    }

    // ---------- saqlash: "id:kun:1|id:kun:0" ----------
    public string SaveString()
    {
        var parts = new List<string>();
        foreach (var l in lairs)
            if (l.everCleared || l.clearedDay >= 0f)
                parts.Add(l.id + ":" + l.clearedDay.ToString(CultureInfo.InvariantCulture) + ":" + (l.everCleared ? "1" : "0"));
        return string.Join("|", parts);
    }

    public void LoadSave(string s)
    {
        foreach (var l in lairs) { l.clearedDay = -1f; l.everCleared = false; }
        if (string.IsNullOrEmpty(s)) return;
        foreach (var p in s.Split('|'))
        {
            var kv = p.Split(':');
            if (kv.Length < 3) continue;
            var l = lairs.Find(x => x.id == kv[0]);
            if (l == null) continue;
            float.TryParse(kv[1], NumberStyles.Float, CultureInfo.InvariantCulture, out l.clearedDay);
            l.everCleared = kv[2] == "1";
        }
    }
}
