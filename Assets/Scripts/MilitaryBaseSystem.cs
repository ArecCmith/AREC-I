using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using static MilitaryBaseSystem;

// ===== Harbiy baza: Sharqiy qo'mondonlik =====
// Xaritada bitta yaxlit dumaloq rasm. Markazda shtab, atrofida qismlar (halqa bo'laklari).
// Egallanmagan qismga kirilsa jang boshlanadi; egallangan qism xiralashadi va undan erkin o'tiladi.
// Shtabga faqat biror qism orqali yetib boriladi.
public class MilitaryBaseSystem : MonoBehaviour
{
    [System.Serializable]
    public class Part
    {
        public string id;
        public string name;
        public string encounter;         // encounters.csv dagi jang
        public float fromDeg, toDeg;     // shimoldan soat yo'nalishida
        [TextArea(1, 4)] public string loot;     // "id:son;id:min-max" — egallanganda bir marta
        public string unlock;                    // ochiladigan chizmalar: "r_svd|r_aek"
    }

    public TravelController travel;
    public CityMapView mapView;
    public PlaceLayer places;
    public Camera cam;

    [Header("Joylashuv")]
    public string id = "east";           // saqlash uchun nom (har bazada boshqa)
    public string hqName = "Shtab";      // markaziy qism nomi
    public string baseName = "Sharqiy qo'mondonlik";
    public string image = "Icons/harbiy_baza_sharq";
    public float lat = 49.10f;
    public float lon = 135.75f;
    public float radiusKm = 50f;
    [Range(0.1f, 0.6f)] public float hqFrac = 0.32f;     // shtab doirasi (rasm radiusiga nisbatan)
    [Range(0.7f, 1f)] public float outerFrac = 0.96f;    // qismlar shu yergacha (chetdagi hoshiya kirmaydi)

    [Header("Ko'rinish")]
    public float minPx = 40f;            // uzoqlashganda rasm radiusi kamida shuncha piksel
    public int sortingOrder = 5;
    public Color dimColor = new Color(0.12f, 0.12f, 0.12f, 0.62f);
    public int labelFont = 24;
    public Color labelColor = new Color(1f, 0.75f, 0.55f, 1f);

    [Header("Qismlar")]
    public string hqEncounter = "mil_hq";
public List<Part> parts = new List<Part>
    {
        new Part { id = "bunker", name = "Bunker", encounter = "mil_bunker", fromDeg = 331f, toDeg = 27f,
                   loot = "", unlock = "r_svd|r_grenade|r_flash_grenade|r_military_armor|r_aek" },
        new Part { id = "motorpool", name = "Avto turargoh", encounter = "mil_motorpool", fromDeg = 27f, toDeg = 90f,
                   loot = "btr_parts:10;tank_parts:10;mil_truck:1" },
        new Part { id = "workshop", name = "Ustaxona", encounter = "mil_workshop", fromDeg = 90f, toDeg = 132f,
                   loot = "tools:50-100;weapon_parts:50-100;screws:50-100;nails:50-100;wire_coil:50-100;spring:50-100;duct_tape:50-100;electrode:50-100;gasoline:1000000;diesel:1000000" },
        new Part { id = "warehouse", name = "Omborxona", encounter = "mil_warehouse", fromDeg = 132f, toDeg = 180f,
                   loot = "apple:50;apple_juice:50;cheese:25;canned_meat:25;condensed_milk:25;chocolate:25;dried_fish:25;dried_meat:25;pickles:25;stew:25" },
        new Part { id = "hospital", name = "Shifoxona", encounter = "mil_hospital", fromDeg = 180f, toDeg = 224f,
                   loot = "bandage:50;antirad:25;water_bottle:50;antibiotics:25;medkit:15;gas_filter:10;gas_mask:5;activated_charcoal:100;med_spirit:25" },
        new Part { id = "barracks", name = "Kazarma", encounter = "mil_barracks", fromDeg = 224f, toDeg = 270f,
                   loot = "rag:1000;soda:100;sugar:100;alcohol:100;ak74:5" },
        new Part { id = "range", name = "O'quv maydoni", encounter = "mil_range", fromDeg = 270f, toDeg = 331f,
                   loot = "ak74:5;svd:5;rpk:5;grenade:50;auto_ammo:500;rifle_ammo:500;rocket:25;flash_grenade:25;military_armor:5;shotgun_ammo:100" },
    };
[TextArea(1, 4)] public string hqLoot = "an94:1";
public string hqUnlock = "r_rocket";

public EncounterSystem encounters;
public CraftingSystem crafting;
public GroundSystem ground;
public SurvivalStats stats;
string battleZone;        // hozir qaysi qism uchun jang ketyapti

public const string HQ = "hq";
    public static MilitaryBaseSystem Instance { get; private set; }

    // qism egallanganda yoki kirilganda (3-bosqichda jang shu yerga ulanadi)
    public System.Action<string> OnEnterZone;

    readonly HashSet<string> captured = new HashSet<string>();
    readonly Dictionary<string, GameObject> dims = new Dictionary<string, GameObject>();
    readonly List<Material> mats = new List<Material>();
    Transform root;
    SpriteRenderer sr;
    RectTransform label;
    Text labelText;
    Vector3 center;
    float upk;
    bool built;
    string lastZone;          // o'yinchi oldingi kadrda qaysi zonada edi
    Vector3 lastSafe;         // dushman zonasidan tashqaridagi oxirgi joy
    bool hasSafe;

    public static readonly List<MilitaryBaseSystem> All = new List<MilitaryBaseSystem>();
    public static MilitaryBaseSystem Find(string baseId)
    {
        foreach (var b in All) if (b != null && b.id == baseId) return b;
        return null;
    }

    void Awake()
    {
        All.Add(this);
        if (Instance == null || id == "east") Instance = this;
    }

    void Start()
    {
        if (cam == null) cam = Camera.main;
        if (travel == null) travel = FindFirstObjectByType<TravelController>();
        if (mapView == null) mapView = FindFirstObjectByType<CityMapView>();
        if (places == null) places = FindFirstObjectByType<PlaceLayer>();
        if (encounters == null) encounters = FindFirstObjectByType<EncounterSystem>();
        if (crafting == null) crafting = FindFirstObjectByType<CraftingSystem>();
        if (ground == null) ground = FindFirstObjectByType<GroundSystem>();
        if (stats == null) stats = FindFirstObjectByType<SurvivalStats>();
        if (travel == null || mapView == null || mapView.mapQuad == null || cam == null)
        {
            Debug.LogError("MilitaryBaseSystem: Travel, CityMapView (Map Quad) yoki kamera topilmadi");
            enabled = false;
            return;
        }
        upk = mapView.mapQuad.lossyScale.y / (180f * 111f);
        Build();
    }

    void OnDestroy()
    {
        foreach (var m in mats) if (m != null) Destroy(m);
        All.Remove(this);
        if (Instance == this) Instance = null;
    }

    Vector3 LatLonToWorld(float la, float lo)
    {
        float u = (lo + 180f) / 360f, v = (la + 90f) / 180f;
        Vector3 s = mapView.mapQuad.lossyScale, p = mapView.mapQuad.position;
        return new Vector3(p.x + (u - 0.5f) * s.x, p.y + (v - 0.5f) * s.y, -0.4f);
    }

    void Build()
    {
        center = LatLonToWorld(lat, lon);
        root = new GameObject("Base_" + id).transform;
        root.position = center;

        // asosiy rasm: radiusi 1 birlik qilib o'lchanadi, keyin root bilan kattalashadi
        var img = new GameObject("Image").transform;
        img.SetParent(root, false);
        sr = img.gameObject.AddComponent<SpriteRenderer>();
        sr.sprite = IconDatabase.Load(image);
        sr.sortingOrder = sortingOrder;
        var sh = Shader.Find("Sprites/Default");
        if (sr.sprite != null)
        {
            var b = sr.sprite.bounds.size;
            img.localScale = Vector3.one * (2f / Mathf.Max(b.x, b.y, 1e-4f));
            var m = new Material(sh) { name = "MilitaryBase" };
            m.mainTexture = sr.sprite.texture;
            sr.sharedMaterial = m;
            mats.Add(m);
        }
        else Debug.LogWarning("Harbiy baza rasmi topilmadi: " + image);

        // egallangan qism ustidagi xira qatlam
        var dm = new Material(sh) { name = "MilitaryBaseDim" };
        mats.Add(dm);
        foreach (var p in parts) dims[p.id] = MakeSector(p.id, hqFrac, outerFrac, p.fromDeg, p.toDeg, dm);
        dims[HQ] = MakeSector(HQ, 0f, hqFrac, 0f, 360f, dm);

        // nomi
        var canvas = UiKit.MakeCanvas("MilitaryBaseLabel", 6).transform;
        labelText = UiKit.NewText("MB_Label", canvas, labelFont, TextAnchor.UpperCenter);
        labelText.text = baseName;
        labelText.color = labelColor;
        labelText.fontStyle = FontStyle.Bold;
        labelText.raycastTarget = false;
        labelText.horizontalOverflow = HorizontalWrapMode.Overflow;
        labelText.verticalOverflow = VerticalWrapMode.Overflow;
        var shd = labelText.gameObject.AddComponent<Shadow>();
        shd.effectColor = new Color(0f, 0f, 0f, 0.9f);
        shd.effectDistance = new Vector2(2f, -2f);
        label = labelText.rectTransform;
        label.sizeDelta = new Vector2(420f, 40f);
        label.pivot = new Vector2(0.5f, 1f);
        built = true;
        RefreshDims();
    }

    // halqa bo'lagi (radiuslar 0..1, burchaklar shimoldan soat yo'nalishida)
    GameObject MakeSector(string id, float r0, float r1, float a0, float a1, Material m)
    {
        if (a1 <= a0) a1 += 360f;
        int seg = Mathf.Max(8, Mathf.CeilToInt((a1 - a0) / 3f));
        var verts = new List<Vector3>();
        var cols = new List<Color>();
        var tris = new List<int>();
        for (int i = 0; i <= seg; i++)
        {
            float a = Mathf.Lerp(a0, a1, i / (float)seg) * Mathf.Deg2Rad;
            var dir = new Vector3(Mathf.Sin(a), Mathf.Cos(a), 0f);
            verts.Add(dir * r0);
            verts.Add(dir * r1);
            cols.Add(dimColor);
            cols.Add(dimColor);
            if (i < seg)
            {
                int k = i * 2;
                tris.AddRange(new[] { k, k + 1, k + 3, k, k + 3, k + 2 });
            }
        }
        var mesh = new Mesh { name = "Sector_" + id };
        mesh.SetVertices(verts);
        mesh.SetColors(cols);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateBounds();

        var go = new GameObject("Dim_" + id);
        go.transform.SetParent(root, false);
        go.transform.localPosition = new Vector3(0f, 0f, -0.01f);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = m;
        mr.sortingOrder = sortingOrder + 1;
        go.SetActive(false);
        return go;
    }
    void RefreshDims()
    {
        if (!built) return;
        foreach (var kv in dims) kv.Value.SetActive(captured.Contains(kv.Key));
    }

    // ---------- zonalar ----------

    // nuqta qaysi zonada: null (bazadan tashqari), "hq" yoki qism id si
    public string ZoneAt(Vector3 w)
    {
        if (!built) return null;
        Vector2 d = (Vector2)(w - center);
        float km = d.magnitude / upk;
        if (km > radiusKm * outerFrac) return null;
        if (km <= radiusKm * hqFrac) return HQ;
        float ang = Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg;
        if (ang < 0f) ang += 360f;
        foreach (var p in parts)
        {
            bool inside = p.fromDeg <= p.toDeg ? (ang >= p.fromDeg && ang < p.toDeg) : (ang >= p.fromDeg || ang < p.toDeg);
            if (inside) return p.id;
        }
        return null;
    }

    public bool IsCaptured(string zone) { return zone != null && captured.Contains(zone); }

    public string ZoneName(string zone)
    {
        if (zone == HQ) return hqName;
        var p = parts.Find(x => x.id == zone);
        return p != null ? p.name : zone;
    }

    public string EncounterOf(string zone)
    {
        if (zone == HQ) return hqEncounter;
        var p = parts.Find(x => x.id == zone);
        return p != null ? p.encounter : null;
    }

    public void Capture(string zone)
    {
        if (string.IsNullOrEmpty(zone) || !captured.Add(zone)) return;
        RefreshDims();
    }

    // o'yinchini dushman zonasidan oldingi xavfsiz joyga qaytaradi
    public void PushBack()
    {
        if (!hasSafe) return;   // xavfsiz joy hali yo'q: qayta-qayta urinmaymiz
        travel.TeleportWorld(lastSafe, lat, lon);
        lastZone = ZoneAt(lastSafe);
    }

    void Update()
    {
        if (!built) return;
        UpdateView();

        Vector3 mp = travel.MarkerPos;
        string zone = ZoneAt(mp);
        bool hostile = zone != null && !captured.Contains(zone);
        if (!hostile)
        {
            lastSafe = mp;
            hasSafe = true;
        }
        else if (zone != lastZone)
        {
            lastZone = zone;
            EnterHostile(zone);
            return;
        }
        lastZone = zone;
    }

    void EnterHostile(string zone)
    {
        if (OnEnterZone != null) { OnEnterZone(zone); return; }
        if (battleZone != null) return;
        string enc = EncounterOf(zone);
        if (encounters == null || string.IsNullOrEmpty(enc))
        {
            Toast.Show(baseName + ": " + ZoneName(zone) + " qo'riqlanmoqda");
            PushBack();
            return;
        }
        // yo'lni shu joyda to'xtatamiz, keyin jang
        if (travel.IsMoving) travel.TeleportWorld(travel.MarkerPos, lat, lon);
        battleZone = zone;
        Toast.Show(baseName + ": " + ZoneName(zone) + ". Jang!");
        if (!encounters.StartEncounterById(enc, OnBattleEnd))
        {
            battleZone = null;
            PushBack();
        }
    }

    void OnBattleEnd(bool win)
    {
        string zone = battleZone;
        battleZone = null;
        if (zone == null) return;
        if (win)
        {
            Capture(zone);
            GiveReward(zone);
            if (SaveSystemExists()) FindFirstObjectByType<SaveSystem>().Save(false);
        }
        else if (stats == null || !stats.IsDead) PushBack();   // qochdi yoki yengildi: tashqariga
    }

    static bool SaveSystemExists() { return FindFirstObjectByType<SaveSystem>() != null; }

    // egallanganda bir marta: buyumlar yerga (Qidirish oynasi), chizmalar ochiladi
    void GiveReward(string zone)
    {
        string loot, unlock;
        if (zone == HQ) { loot = hqLoot; unlock = hqUnlock; }
        else
        {
            var p = parts.Find(x => x.id == zone);
            if (p == null) return;
            loot = p.loot;
            unlock = p.unlock;
        }
        var got = new List<string>();
        if (!string.IsNullOrEmpty(loot))
            foreach (var entry in loot.Split(';'))
            {
                var kv = entry.Split(':');
                if (kv.Length < 2) continue;
                string id = kv[0].Trim();
                var item = ItemDatabase.Get(id);
                if (item == null) { Debug.LogWarning("Baza o'ljasi: buyum topilmadi: " + id); continue; }
                int n = RollCount(kv[1]);
                if (n <= 0 || ground == null) continue;
                ground.AddToGround(travel.PlayerCell, id, n);
                got.Add(item.name + " x" + n);
            }
        if (!string.IsNullOrEmpty(unlock) && crafting != null)
            foreach (var r in unlock.Split('|'))
            {
                string rid = r.Trim();
                if (rid.Length == 0) continue;
                crafting.UnlockRecipe(rid);
                var rd = RecipeDatabase.Get(rid);
                var res = rd != null ? ItemDatabase.Get(rd.result) : null;
                got.Add("chizma: " + (res != null ? res.name : rid));
            }
        string m = ZoneName(zone) + " egallandi!";
        if (got.Count > 0) m += "\n" + string.Join(", ", got);
        if (stats != null) stats.SetNote(m);
        Toast.Show(ZoneName(zone) + " egallandi! O'lja Qidirish oynasida", 4f);
    }

    // "50" yoki "50-100"
    static int RollCount(string s)
    {
        s = s.Trim();
        int a, b;
        int dash = s.IndexOf('-');
        if (dash > 0 && int.TryParse(s.Substring(0, dash), out a) && int.TryParse(s.Substring(dash + 1), out b))
            return Random.Range(a, b + 1);
        return int.TryParse(s, out a) ? a : 0;
    }

    void UpdateView()
    {
        float half = cam.orthographicSize;
        float px = 2f * half / Mathf.Max(1, Screen.height);
        bool world = WorldMapSystem.WorldOpen, show = !world || (WorldMapSystem.Near && WorldMapSystem.Shown(WorldMapSystem.Layer.Base));
        if (root.gameObject.activeSelf != show) root.gameObject.SetActive(show);
        float r = world ? WorldMapSystem.Px(16f, 38f) * px : Mathf.Max(radiusKm * upk, minPx * px);
        root.localScale = new Vector3(r, r, 1f);

        Vector3 bv = cam.WorldToViewportPoint(center - new Vector3(0f, r, 0f));
        bool on = show && bv.x > -0.1f && bv.x < 1.1f && bv.y > -0.1f && bv.y < 1.1f;
        if (label.gameObject.activeSelf != on) label.gameObject.SetActive(on);
        if (!on) return;
        float mul = places != null ? places.LabelScaleFor(half) : 1f;
        label.anchorMin = label.anchorMax = new Vector2(bv.x, bv.y);
        label.anchoredPosition = new Vector2(0f, places != null ? -places.labelGap : -8f);
        int fs = world ? WorldMapSystem.FontSize(14, 24) : Mathf.RoundToInt(labelFont * mul);
        if (labelText.fontSize != fs) labelText.fontSize = fs;
    }

    // ---------- saqlash ----------
    public string SaveString() { return string.Join("|", captured); }

    public void LoadSave(string s)
    {
        captured.Clear();
        if (!string.IsNullOrEmpty(s))
            foreach (var z in s.Split('|')) if (z.Length > 0) captured.Add(z);
        RefreshDims();
    }
}