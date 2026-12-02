using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

public class LairDef
{
    public string id, name, encounter, boss, family, title;
    public float lat, lon;
}

public class LairState
{
    public bool discovered, seen;
    public int kills;
    public float firstDay = -1f, lastDay = -1f;
    public string firstDate = "";
}

public class LairSystem : MonoBehaviour
{
    public TravelController travel;
    public SurvivalStats stats;
    public EncounterSystem encounters;
    public ProgressionSystem progression;
    public Camera cam;
    public Material markerMaterial;   // Marker (Sprites/Default)

    public float discoverKm = 100f;
    public float enterKm = 60f;
    public float respawnDays = 365f;
    public float healthPerTitle = 3f;

    readonly List<LairDef> lairs = new List<LairDef>();
    readonly Dictionary<string, LairState> states = new Dictionary<string, LairState>();
    readonly Dictionary<string, Transform> markers = new Dictionary<string, Transform>();

    GameObject enterBtn, panel;
    Text panelTitle, panelText;
    Button attackBtn;
    LairDef nearLair;
    float checkTimer;
    string pendingMsg = "";

    public IReadOnlyList<LairDef> Lairs { get { return lairs; } }

    public LairState State(string id)
    {
        LairState s;
        if (!states.TryGetValue(id, out s)) { s = new LairState(); states[id] = s; }
        return s;
    }

    public int NewMaps
    {
        get
        {
            int n = 0;
            foreach (var l in lairs) { var s = State(l.id); if (s.discovered && !s.seen) n++; }
            return n;
        }
    }

    public void MarkMapsSeen()
    {
        foreach (var l in lairs) { var s = State(l.id); if (s.discovered) s.seen = true; }
    }

    public int TotalTitles()
    {
        int n = 0;
        foreach (var l in lairs) if (State(l.id).kills > 0) n++;
        return n;
    }

    public int FamilyCount(string family)
    {
        int n = 0;
        foreach (var l in lairs) if (l.family == family) n++;
        return n;
    }

    public int FamilyTitles(string family)
    {
        int n = 0;
        foreach (var l in lairs) if (l.family == family && State(l.id).kills > 0) n++;
        return n;
    }

    public bool PetUnlocked(string family)
    {
        int total = FamilyCount(family);
        return total > 0 && FamilyTitles(family) == total;
    }

    public bool BossAvailable(LairDef l)
    {
        var s = State(l.id);
        return s.lastDay < 0f || travel.Days - s.lastDay >= respawnDays;
    }

    public float DaysToRespawn(LairDef l)
    {
        var s = State(l.id);
        return s.lastDay < 0f ? 0f : Mathf.Max(0f, respawnDays - (travel.Days - s.lastDay));
    }

    static int CellOf(LairDef l)
    {
        int x = Mathf.Clamp(Mathf.FloorToInt(l.lon + 180f), 0, 359);
        int y = Mathf.Clamp(Mathf.FloorToInt(l.lat + 90f), 0, 179);
        return y * 360 + x;
    }

    float DistanceKm(LairDef l)
    {
        int cell = travel.PlayerCell;
        float lat = cell / 360 + 0.5f - 90f;
        float lon = cell % 360 + 0.5f - 180f;
        return PlaceDatabase.DistanceKm(lat, lon, l.lat, l.lon);
    }

    public void ShowOnMap(LairDef l)
    {
        if (cam == null || travel == null) return;
        var p = travel.CellWorldPos(CellOf(l));
        cam.transform.position = new Vector3(p.x, p.y, cam.transform.position.z);
    }

    void Start()
    {
        if (cam == null) cam = Camera.main;
        Load();
        BuildUi();
    }

    void Load()
    {
        var ta = Resources.Load<TextAsset>("Data/lairs");
        if (ta == null)
        {
            Debug.LogError("lairs.csv topilmadi: Assets/Resources/Data/lairs.csv");
            return;
        }
        string[] lines = ta.text.Split('\n');
        if (lines.Length < 2) return;
        string[] header = lines[0].Trim().TrimStart('\uFEFF').Split(',');
        var map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < header.Length; i++) map[header[i].Trim()] = i;

        for (int li = 1; li < lines.Length; li++)
        {
            string line = lines[li].Trim();
            if (line.Length == 0 || line.StartsWith("#")) continue;
            string[] c = line.Split(',');
            var l = new LairDef
            {
                id = S(c, map, "id"),
                name = S(c, map, "name"),
                encounter = S(c, map, "encounter"),
                boss = S(c, map, "boss"),
                family = S(c, map, "family"),
                title = S(c, map, "title")
            };
            float.TryParse(S(c, map, "lat"), NumberStyles.Float, CultureInfo.InvariantCulture, out l.lat);
            float.TryParse(S(c, map, "lon"), NumberStyles.Float, CultureInfo.InvariantCulture, out l.lon);
            if (!string.IsNullOrEmpty(l.id)) lairs.Add(l);
        }
        Debug.Log("Inlar yuklandi: " + lairs.Count);
    }

    static string S(string[] c, Dictionary<string, int> m, string key)
    {
        int i;
        return m.TryGetValue(key, out i) && i < c.Length ? c[i].Trim() : "";
    }

    void ApplyBonus()
    {
        if (progression != null) progression.bonusHealthLairs = healthPerTitle * TotalTitles();
    }

    void ShowMarker(LairDef l)
    {
        if (markers.ContainsKey(l.id)) return;
        var go = new GameObject("Lair_" + l.id);
        var sr = go.AddComponent<SpriteRenderer>();
        var icon = IconDatabase.Load("Icons/map_lair_" + l.id);
        sr.sprite = icon != null ? icon : UiKit.Circle;
        sr.color = icon != null ? Color.white : new Color(0.55f, 0.15f, 0.1f);
        sr.sortingOrder = 9;
        if (markerMaterial != null) sr.sharedMaterial = markerMaterial;
        go.transform.position = travel.CellWorldPos(CellOf(l)) + new Vector3(0f, 0f, 0.06f);
        markers[l.id] = go.transform;
    }
    // ---------- jang ----------

    void OnAttack()
    {
        var l = nearLair;
        if (l == null || encounters == null) return;
        if (!BossAvailable(l)) return;
        panel.SetActive(false);
        encounters.StartEncounterById(l.encounter, win => OnBattleEnd(l, win));
    }

    void OnBattleEnd(LairDef l, bool win)
    {
        if (!win) return;
        var s = State(l.id);
        s.kills++;
        s.lastDay = travel.Days;
        if (s.kills == 1)
        {
            s.firstDay = travel.Days;
            s.firstDate = DateTime.Now.ToString("yyyy-MM-dd");
            ApplyBonus();
            pendingMsg = "Yangi titul: " + l.title + "! Maksimal sog'liq +" + healthPerTitle;
            if (PetUnlocked(l.family)) pendingMsg += "\nBu oiladagi barcha titullar to'plandi! Mukofot: hayvoncha";
        }
        else pendingMsg = l.name + " bossi " + s.kills + "-marta yengildi";
    }

    // ---------- yangilanish ----------

    void Update()
    {
        if (travel == null || stats == null) return;

        float sc = cam != null ? cam.orthographicSize * 0.045f : 1f;
        foreach (var m in markers.Values) if (m != null) m.localScale = Vector3.one * sc;

        if (pendingMsg.Length > 0 && !travel.locked)
        {
            travel.SetMessage(travel.Message + "\n" + pendingMsg);
            pendingMsg = "";
        }

        checkTimer += Time.deltaTime;
        if (checkTimer > 0.5f)
        {
            checkTimer = 0f;
            nearLair = null;
            foreach (var l in lairs)
            {
                float d = DistanceKm(l);
                var s = State(l.id);
                if (!s.discovered && d <= discoverKm)
                {
                    s.discovered = true;
                    s.seen = false;
                    ShowMarker(l);
                    travel.SetMessage("Yangi xarita topildi: " + l.name + "! (Profil → Xaritalar)");
                }
                if (s.discovered && d <= enterKm) nearLair = l;
            }
        }

        bool can = nearLair != null && !travel.locked && !travel.IsMoving && !stats.IsDead;
        if (enterBtn.activeSelf != can) enterBtn.SetActive(can);
        if (!can && panel.activeSelf) panel.SetActive(false);
        if (panel.activeSelf) UpdatePanel();
    }

    void UpdatePanel()
    {
        var l = nearLair;
        if (l == null) return;
        var s = State(l.id);
        var boss = EncounterDatabase.GetEnemy(l.boss);
        panelTitle.text = l.name;
        string t = boss != null
            ? "Boss: " + boss.name + "\nSog'liq: " + boss.hp + ", hujum: " + boss.attack + ", himoya: " + boss.defense + "\nUning atrofida ayiqlar to'dasi bor.\n\n"
            : "";
        if (s.kills == 0) t += "Birinchi g'alaba uchun: titul \"" + l.title + "\" va maksimal sog'liq +" + healthPerTitle;
        else if (BossAvailable(l)) t += "Boss qaytdi. Siz uni " + s.kills + " marta yenggansiz.";
        else t += "Siz bossni " + s.kills + " marta yenggansiz.\nBoss qaytishiga " + Mathf.CeilToInt(DaysToRespawn(l)) + " kun qoldi.";
        panelText.text = t;
        attackBtn.interactable = BossAvailable(l);
    }

    void BuildUi()
    {
        var canvas = UiKit.MakeCanvas("LairUI", 19);

        Image eb;
        UiKit.MakeButton(canvas.transform, "Inga\nkirish", () => panel.SetActive(true), 30, out eb);
        UiKit.PlaceFixed(eb.rectTransform, Vector2.zero, new Vector2(120f, 240f), new Vector2(190f, 130f));
        eb.color = new Color(0.45f, 0.15f, 0.1f, 0.95f);
        enterBtn = eb.gameObject;
        enterBtn.SetActive(false);

        var p = UiKit.NewImage("LairPanel", canvas.transform, UiKit.PanelColor, null);
        UiKit.PlaceFixed(p.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(960f, 560f));
        panel = p.gameObject;

        panelTitle = UiKit.NewText("Title", p.transform, 42, TextAnchor.MiddleCenter);
        UiKit.Place(panelTitle.rectTransform, new Vector2(0f, 1f), Vector2.one, new Vector2(20f, -80f), new Vector2(-20f, -10f));
        panelText = UiKit.NewText("Info", p.transform, 30, TextAnchor.UpperLeft);
        UiKit.Place(panelText.rectTransform, Vector2.zero, Vector2.one, new Vector2(40f, 130f), new Vector2(-40f, -95f));

        Image ab, cb;
        UiKit.MakeButton(p.transform, "Hujum qilish", OnAttack, 34, out ab);
        UiKit.Place(ab.rectTransform, Vector2.zero, new Vector2(0.5f, 0f), new Vector2(30f, 24f), new Vector2(-10f, 110f));
        attackBtn = ab.GetComponent<Button>();
        UiKit.MakeButton(p.transform, "Orqaga", () => panel.SetActive(false), 34, out cb);
        UiKit.Place(cb.rectTransform, new Vector2(0.5f, 0f), new Vector2(1f, 0f), new Vector2(10f, 24f), new Vector2(-30f, 110f));
        panel.SetActive(false);
    }

    // ---------- saqlash ----------

    public string SaveString()
    {
        var parts = new List<string>();
        foreach (var kv in states)
        {
            var s = kv.Value;
            parts.Add(kv.Key + "|" + (s.discovered ? 1 : 0) + "|" + (s.seen ? 1 : 0) + "|" + s.kills + "|" +
                      s.firstDay.ToString(CultureInfo.InvariantCulture) + "|" + s.lastDay.ToString(CultureInfo.InvariantCulture) + "|" + s.firstDate);
        }
        return string.Join("~", parts);
    }

    public void LoadSave(string data)
    {
        states.Clear();
        foreach (var m in markers.Values) if (m != null) Destroy(m.gameObject);
        markers.Clear();
        if (!string.IsNullOrEmpty(data))
        {
            foreach (var e in data.Split('~'))
            {
                string[] f = e.Split('|');
                if (f.Length < 7) continue;
                var s = State(f[0]);
                s.discovered = f[1] == "1";
                s.seen = f[2] == "1";
                int.TryParse(f[3], out s.kills);
                float.TryParse(f[4], NumberStyles.Float, CultureInfo.InvariantCulture, out s.firstDay);
                float.TryParse(f[5], NumberStyles.Float, CultureInfo.InvariantCulture, out s.lastDay);
                s.firstDate = f[6];
            }
        }
        foreach (var l in lairs) if (State(l.id).discovered) ShowMarker(l);
        ApplyBonus();
    }
}