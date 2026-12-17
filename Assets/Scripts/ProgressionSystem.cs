using System.Collections;
using UnityEngine;
using UnityEngine.UI;

public class ProgressionSystem : MonoBehaviour
{
    public TravelController travel;
    public SurvivalStats stats;
    public EncounterSystem encounters;
    public PlaceLayer places;

    [Header("Sog'liq")]
    public float baseHealth = 100f;
    [HideInInspector] public float bonusHealthLairs;   // titullardan
    [HideInInspector] public float bonusHealthPlates;  // raqamlardan (keyinroq)

    [Header("Tajriba (XP)")]
    public float xpBase = 100f;          // 1-darajadan 2-darajaga
    public float xpStep = 20f;           // har darajada qancha ko'payadi
    public float xpPerKm = 0.1f;         // 10 km = 1 XP
    public float xpSearch = 5f;
    public float xpKillFactor = 0.5f;    // dushman sog'lig'ining qancha qismi
    public float xpPlaceCleared = 100f;
    public float xpBaseCaptured = 300f;

    [Header("E'lon")]
    public int mainGameLevel = 100;
    public string bannerText = "Asosiy o'yin 100-darajadan keyin boshlanadi";
    public float bannerSeconds = 14f;

    int level = 1;
    float xp;
    float lastKm = -1f;

    Text levelText;
    RectTransform xpFill;
    RectTransform bannerRt;

    public int Level { get { return level; } }
    public float Xp { get { return xp; } }
    public float XpToNext(int l) { return xpBase + xpStep * (l - 1); }

    // har darajada +1, har 5-darajada +2
    public float MaxHealthFor(int l)
    {
        l = Mathf.Max(1, l);
        return baseHealth + (l - 1) + l / 5 + bonusHealthLairs + bonusHealthPlates + AbilityBonus.Get("max_health");
    }

    void Start()
    {
        if (stats != null)
        {
            stats.maxHealth = MaxHealthFor(level);
            stats.Searched += OnSearched;
        }
        if (encounters != null) encounters.EnemyKilled += OnKill;
        if (places != null) places.PlaceCleared += OnPlaceCleared;
        BuildUi();
        StartCoroutine(BannerRoutine());
    }

    void OnDestroy()
    {
        if (stats != null) stats.Searched -= OnSearched;
        if (encounters != null) encounters.EnemyKilled -= OnKill;
        if (places != null) places.PlaceCleared -= OnPlaceCleared;
    }

    void OnSearched(int biome) { AddXp(xpSearch); }
    void OnKill(EnemyDef d) { AddXp(d.hp * xpKillFactor); }
    void OnPlaceCleared(PlaceDef p) { AddXp(p.type == "base" ? xpBaseCaptured : xpPlaceCleared); }

    public void AddXp(float amount)
    {
        if (amount <= 0f || stats == null || stats.IsDead) return;
        xp += amount;
        int gained = 0;
        while (xp >= XpToNext(level))
        {
            xp -= XpToNext(level);
            level++;
            gained++;
        }
        if (gained > 0)
        {
            float oldMax = stats.maxHealth;
            stats.maxHealth = MaxHealthFor(level);
            stats.health = Mathf.Min(stats.maxHealth, stats.health + (stats.maxHealth - oldMax));
            if (travel != null)
                travel.SetMessage(level + "-darajaga ko'tarildingiz! Maksimal sog'liq: " + Mathf.RoundToInt(stats.maxHealth));
        }
    }

    void Update()
    {
        if (travel != null)
        {
            int c;
            float d, km;
            travel.GetSaveData(out c, out d, out km);
            if (lastKm < 0f || km < lastKm) lastKm = km;
            else if (km - lastKm >= 10f)
            {
                float chunks = Mathf.Floor((km - lastKm) / 10f);
                lastKm += chunks * 10f;
                AddXp(chunks * 10f * xpPerKm);
            }
        }
        UpdateUi();
    }

    // --- saqlash ---
    public void LoadSave(int lvl, float x)
    {
        level = Mathf.Max(1, lvl);
        xp = Mathf.Max(0f, x);
        lastKm = -1f;
        if (stats != null) stats.maxHealth = MaxHealthFor(level);
    }

    // --- ko'rinish ---
    void BuildUi()
    {
        var canvas = UiKit.MakeCanvas("ProgressUI", 11);

        levelText = UiKit.NewText("Level", canvas.transform, 28, TextAnchor.MiddleLeft);
        UiKit.Place(levelText.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(30f, -172f), new Vector2(400f, -140f));

        var barBg = UiKit.NewImage("XpBar", canvas.transform, new Color(0f, 0f, 0f, 0.6f), null);
        barBg.raycastTarget = false;
        UiKit.Place(barBg.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(30f, -192f), new Vector2(370f, -182f));
        var fill = UiKit.NewImage("Fill", barBg.transform, new Color(0.85f, 0.65f, 0.25f), null);
        fill.raycastTarget = false;
        UiKit.Place(fill.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        xpFill = fill.rectTransform;

        var banner = UiKit.NewText("Banner", canvas.transform, 34, TextAnchor.MiddleLeft);
        banner.text = bannerText;
        banner.color = new Color(1f, 0.8f, 0.35f);
        banner.horizontalOverflow = HorizontalWrapMode.Overflow;
        var sh = banner.gameObject.AddComponent<Shadow>();
        sh.effectColor = new Color(0f, 0f, 0f, 0.9f);
        sh.effectDistance = new Vector2(2f, -2f);
        bannerRt = banner.rectTransform;
        bannerRt.anchorMin = new Vector2(0f, 1f);
        bannerRt.anchorMax = new Vector2(0f, 1f);
        bannerRt.pivot = new Vector2(0f, 0.5f);
        bannerRt.sizeDelta = new Vector2(1400f, 50f);
        banner.gameObject.SetActive(false);
    }

    void UpdateUi()
    {
        if (levelText == null) return;
        bool dead = stats != null && stats.IsDead;
        bool hide = travel != null && travel.locked && !dead;
        if (levelText.gameObject.activeSelf == hide)
        {
            levelText.gameObject.SetActive(!hide);
            xpFill.parent.gameObject.SetActive(!hide);
        }
        float need = XpToNext(level);
        levelText.text = level + "-daraja   " + Mathf.FloorToInt(xp) + " / " + Mathf.RoundToInt(need) + " XP";
        xpFill.anchorMax = new Vector2(Mathf.Clamp01(xp / need), 1f);
    }

    IEnumerator BannerRoutine()
    {
        yield return new WaitForSeconds(1f);   // saqlangan o'yin yuklanishini kutamiz
        if (level >= mainGameLevel || bannerRt == null) yield break;

        var canvasRt = (RectTransform)bannerRt.parent;
        float w = canvasRt.rect.width;
        bannerRt.gameObject.SetActive(true);
        float t = 0f;
        while (t < bannerSeconds)
        {
            t += Time.deltaTime;
            float x = Mathf.Lerp(w, -bannerRt.sizeDelta.x, t / bannerSeconds);
            bannerRt.anchoredPosition = new Vector2(x, -245f);
            yield return null;
        }
        bannerRt.gameObject.SetActive(false);
    }
}