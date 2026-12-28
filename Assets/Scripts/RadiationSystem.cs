using UnityEngine;
using UnityEngine.UI;

public class RadiationSystem : MonoBehaviour
{
    public TravelController travel;
    public SurvivalStats stats;
    public ProgressionSystem progression;
    public int activeFromLevel = 100;   // radiatsiya shu darajadan keyin ishlaydi
    public bool Active { get { return progression == null || progression.Level >= activeFromLevel; } }
    public GroundSystem ground;
    public GridBattle battle;
    public Inventory inventory;
    public Transform mapQuad;   // BiomeGround
    public static RadiationSystem Instance { get; private set; }

    [Header("Radioaktiv hududlar")]
    public float noiseScale = 0.09f;
    [Range(0f, 1f)] public float threshold = 0.68f;   // kattaroq = kamroq radioaktiv joy
    public float minRate = 0.2f;                      // soatiga
    public float maxRate = 1.0f;
    public float radScale = 10f;   // hududlar radiatsiyasini kuchaytirish (soatiga birlik)

    // kiyim, niqob va qobiliyat himoyasidan keyingi radiatsiya (soatiga)
    public float NetRate(int cell)
    {
        float r = ZoneRate(cell) * radScale;
        if (r <= 0f) return 0f;
        float prot = AbilityBonus.Get("radprot") + AbilityBonus.Get("rad_ignore") + (inventory != null ? inventory.RadProtection : 0f);
        return Mathf.Max(0f, r - prot);
    }
    public int seed = 7;
    public float placeRadiusKm = 80f;

    [Header("Ta'sir")]
    public float startDose = 100f;
    public float stepDose = 50f;
    public float healthPenalty = 25f;
    public float energyPenalty = 25f;
    public int apPenalty = 1;
    public float damagePerHour = 1f;
    public bool showBadge = false;

    float baseEnergy;
    int baseAP;
    float lastRate = -1f;
    Text badge;

    void Start()
    {
        Instance = this;
        if (travel != null && travel.biomeIdMap != null)
        {
            MapLand.Ensure(travel.biomeIdMap);
        }
        baseEnergy = stats != null ? stats.maxEnergy : 100f;
        baseAP = battle != null ? battle.playerAP : 8;
        if (travel != null) travel.TimePassed += OnTimePassed;
        if (showBadge) BuildUi();
    }

    void OnDestroy()
    {
        if (travel != null) travel.TimePassed -= OnTimePassed;
    }

    static float PlaceRate(PlaceDef p)
    {
        if (p.rad >= 0f) return p.rad;
        switch (p.type)
        {
            case "prison": return 0.6f;
            case "base": return 0.5f;
            default: return 0.3f;
        }
    }

    // Shu katakdagi radiatsiya (soatiga)
    public float ZoneRate(int cell)
    {
        if (!Active || travel == null || !travel.IsLandCell(cell)) return 0f;
        int cx = cell % 360, cy = cell / 360;
        float lat = cy + 0.5f - 90f, lon = cx + 0.5f - 180f;

        float rate = 0f;
        var p = PlaceDatabase.Nearest(lat, lon, placeRadiusKm);
        if (p != null) rate = PlaceRate(p);

        rate = Mathf.Max(rate, MapRate(cell));
        return rate;
    }
    // xaritadagi radioaktiv zona (o'yinchi aholi punkti ichida bo'lsa, uning joyiga qarab)
    public float MapRate(int cell)
    {
        if (!Active || travel == null || travel.biomeIdMap == null || mapQuad == null) return 0f;
        Vector3 w;
        if (CitySystem.Instance != null && CitySystem.Instance.HasLocal && cell == travel.PlayerCell) w = CitySystem.Instance.LocalPos;
        else if (cell == travel.PlayerCell) w = travel.MarkerPos;   // o'yinchi turgan aniq nuqta
        else w = travel.CellWorldPos(cell);
        Vector3 s = mapQuad.lossyScale;
        float u = (w.x - (mapQuad.position.x - s.x * 0.5f)) / s.x;
        float v = (w.y - (mapQuad.position.y - s.y * 0.5f)) / s.y;
        if (u < 0f || u >= 1f || v < 0f || v >= 1f) return 0f;
        int b = MapLand.IsLand(u, v) ? MapLand.RadAt(u, v) : 0;     // ekranda ko'rinadigan radioaktiv zona
        if (b == 0) return 0f;
        return Mathf.Lerp(minRate, maxRate, Mathf.Clamp01((b - 1) / 254f));
    }

    public bool InZone(int cell) { return MapRate(cell) > 0f; }

    // 0: ta'sir yo'q; 1: doza 100; 2: 150; 4: 200; 8: 250 ...
    public float Factor()
    {
        if (!Active || stats == null || stats.radiation < startDose) return 0f;
        int k = 1 + Mathf.FloorToInt((stats.radiation - startDose) / stepDose);
        return Mathf.Pow(2f, k - 1);
    }

    bool Protected(int cell)
    {
        return ground != null && ground.IsRadProtected(cell);
    }

    void OnTimePassed(float days, int biome)
    {
        if (!Active || stats == null || stats.IsDead) return;
        float hours = days * 24f;
        int cell = travel.PlayerCell;
        if (!Protected(cell))
        {
            float r = NetRate(cell);
            if (ZoneRate(cell) > 0f && inventory != null) inventory.ConsumeFilter(hours);
            if (r > 0f) stats.radiation += r * hours;
        }
        float f = Factor();
        if (f > 0f)
        {
            stats.lastDamageSource = "Radiatsiya";
            stats.Damage(damagePerHour * f * hours);
        }
    }

    void Update()
    {
        if (stats == null) return;
        float f = Factor();
        float baseHp = progression != null ? progression.MaxHealthFor(progression.Level) : 100f;
        stats.maxHealth = Mathf.Max(1f, baseHp - healthPenalty * f);
        stats.maxEnergy = Mathf.Max(1f, baseEnergy + AbilityBonus.Get("max_energy") - energyPenalty * f);
        if (stats.health > stats.maxHealth) stats.health = stats.maxHealth;
        if (stats.energy > stats.maxEnergy) stats.energy = stats.maxEnergy;
        if (battle != null && !battle.Active) battle.playerAP = Mathf.Max(1, baseAP - Mathf.RoundToInt(apPenalty * f));
        UpdateUi();
    }

    void BuildUi()
    {
        var canvas = UiKit.MakeCanvas("RadiationUI", 11);
        badge = UiKit.NewText("Radiation", canvas.transform, 28, TextAnchor.MiddleLeft);
        UiKit.Place(badge.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(24f, -172f), new Vector2(560f, -130f));
        var sh = badge.gameObject.AddComponent<Shadow>();
        sh.effectColor = new Color(0f, 0f, 0f, 0.9f);
        sh.effectDistance = new Vector2(2f, -2f);
    }

    void UpdateUi()
    {
        if (badge == null || travel == null) return;
        bool hide = (travel.locked && !stats.IsDead) || !Active;
        if (badge.gameObject.activeSelf == hide) badge.gameObject.SetActive(!hide);

        int cell = travel.PlayerCell;
        bool safe = Protected(cell);
        float rate = safe ? 0f : NetRate(cell);
        badge.text = "Radiatsiya: " + Mathf.FloorToInt(stats.radiation) +
                     (rate > 0f ? "   (+" + rate.ToString("0.0") + "/soat)" : safe ? "   (uyda himoya)" : "");
        badge.color = stats.radiation >= startDose ? new Color(1f, 0.35f, 0.3f)
                    : rate > 0f ? new Color(1f, 0.85f, 0.3f)
                    : new Color(0.7f, 0.9f, 0.6f);

        if (rate > 0f && lastRate == 0f) travel.SetMessage("Diqqat: radioaktiv hudud!");
        lastRate = rate;
    }
}
