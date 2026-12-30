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

#if UNITY_EDITOR
    [Header("Test: tajriba berish")]
    public float debugXp = 60f;
    public bool debugXpNow;     // belgilansa, debugXp darhol beriladi
#endif

    int level = 1;
    float xp;
    float lastKm = -1f;

    // daraja plastinkasi (Resources/Menu/ui_level_plate, 370x84)
    [Header("Daraja plastinkasi")]
    public Vector2 platePos = new Vector2(24f, -136f);     // chap yuqori burchakdan
    public float plateScale = 1.1f;
    const float PlateW = 370f, PlateH = 84f;

    RectTransform plateRt, xpFill, alertRt;
    Text levelText, xpText, alertText;
    Image flash;
    ProfilePanel profile;
    // ekranda ko'rinib turgan qiymat: haqiqiysiga asta yetib oladi
    int shownLevel = -1;
    float shownXp, gain, gainWait, pop, flashA;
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
    void OnKill(EnemyDef d)
    {
        // qobiq (himoya) ham hisobga olinadi, juda katta qobiq esa kamroq ulush beradi
        AddXp((d.hp + (d.shell > 0f ? Mathf.Pow(d.shell, 0.85f) : 0f)) * xpKillFactor);
    }
    void OnPlaceCleared(PlaceDef p) { AddXp(p.type == "base" ? xpBaseCaptured : xpPlaceCleared); }

    public void AddXp(float amount)
    {
        if (amount <= 0f || stats == null || stats.IsDead) return;
        xp += amount;
        gain += amount;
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
#if UNITY_EDITOR
        if (debugXpNow) { debugXpNow = false; AddXp(debugXp); }
#endif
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
        shownLevel = -1;        // yuklanganda jonlantirmasdan ko'rsatiladi
        gain = 0f;
        if (stats != null) stats.maxHealth = MaxHealthFor(level);
    }

    // --- ko'rinish ---
    void BuildUi()
    {
        var canvas = UiKit.MakeCanvas("ProgressUI", 11);

        var sp = PlateUi.Picture("ui_level_plate");
        var plate = UiKit.NewImage("LevelPlate", canvas.transform, sp != null ? Color.white : new Color(0.2f, 0.15f, 0.1f, 0.9f), sp);
        plateRt = plate.rectTransform;
        plateRt.anchorMin = plateRt.anchorMax = plateRt.pivot = new Vector2(0f, 1f);
        plateRt.sizeDelta = new Vector2(PlateW, PlateH) * plateScale;
        plateRt.anchoredPosition = platePos;
        var btn = plate.gameObject.AddComponent<Button>();
        btn.transition = Selectable.Transition.None;
        btn.onClick.AddListener(OnPlate);

        levelText = PlateText("Level", 17, 16, 54, 52, 34, TextAnchor.MiddleCenter);
        levelText.color = PlateUi.Ink;

        var name = PlateText("Name", 88, 15, 110, 28, 20, TextAnchor.MiddleLeft);
        name.text = "Daraja";
        name.color = new Color(0.95f, 0.89f, 0.77f, 1f);
        xpText = PlateText("Xp", 180, 15, 170, 28, 20, TextAnchor.MiddleRight);
        xpText.color = new Color(1f, 0.82f, 0.48f, 1f);

        var groove = UiKit.NewRect("Groove", plateRt);
        PlateUi.Area(groove, 88, 48, 260, 12, PlateW, PlateH);
        var fillSp = PlateUi.Picture("ui_slider_fill");
        var fill = UiKit.NewImage("Fill", groove, fillSp != null ? Color.white : new Color(0.85f, 0.42f, 0.13f), fillSp);
        fill.raycastTarget = false;
        xpFill = fill.rectTransform;
        UiKit.Place(xpFill, Vector2.zero, new Vector2(0f, 1f), Vector2.zero, Vector2.zero);

        // yangi darajada butun plastinka chaqnaydi
        flash = UiKit.NewImage("Flash", plateRt, new Color(1f, 0.8f, 0.4f, 0f), null);
        flash.raycastTarget = false;
        UiKit.Place(flash.rectTransform, Vector2.zero, Vector2.one, new Vector2(4f, 4f), new Vector2(-4f, -4f));

        // olinmagan medal bor: qizil belgi va soni
        var alert = UiKit.NewImage("Alert", plateRt, new Color(0.78f, 0.15f, 0.09f, 1f), UiKit.Circle);
        alert.raycastTarget = false;
        alertRt = alert.rectTransform;
        UiKit.PlaceFixed(alertRt, Vector2.one, new Vector2(-6f, -6f), new Vector2(34f, 34f));
        alertText = UiKit.NewText("N", alertRt, 22, TextAnchor.MiddleCenter);
        alertText.raycastTarget = false;
        alertText.fontStyle = FontStyle.Bold;
        alertText.color = Color.white;
        UiKit.Place(alertText.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        alertRt.gameObject.SetActive(false);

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

    Text PlateText(string n, float x, float y, float w, float h, int size, TextAnchor al)
    {
        var t = UiKit.NewText(n, plateRt, size, al);
        PlateUi.Area(t.rectTransform, x, y, w, h, PlateW, PlateH);
        t.raycastTarget = false;
        t.fontStyle = FontStyle.Bold;
        t.resizeTextForBestFit = true;
        t.resizeTextMinSize = 12;
        t.resizeTextMaxSize = Mathf.RoundToInt(size * plateScale);
        return t;
    }

    // olinmagan medal bo'lsa tanlov, bo'lmasa profil ochiladi
    void OnPlate()
    {
        var medals = LevelMedalSystem.Instance;
        if (medals != null && medals.PendingCount > 0) { medals.OpenChoice(); return; }
        if (profile == null) profile = FindFirstObjectByType<ProfilePanel>(FindObjectsInactive.Include);
        if (profile != null) profile.OpenProfile();
    }

    void UpdateUi()
    {
        if (plateRt == null) return;
        bool dead = stats != null && stats.IsDead;
        bool hide = travel != null && travel.locked && !dead;
        if (plateRt.gameObject.activeSelf == hide) plateRt.gameObject.SetActive(!hide);

        if (shownLevel < 0) { shownLevel = level; shownXp = xp; }
        // jangda olingan tajriba xaritaga qaytib, ko'z ochilgandan keyin ko'rsatiladi
        if (!hide && !ScreenBlink.Busy) Animate(Time.deltaTime);

        levelText.text = shownLevel.ToString();
        float need = XpToNext(shownLevel);
        xpText.text = Mathf.FloorToInt(shownXp) + " / " + Mathf.RoundToInt(need) + " XP";
        xpFill.anchorMax = new Vector2(Mathf.Clamp01(shownXp / need), 1f);
        levelText.rectTransform.localScale = Vector3.one * (1f + 0.7f * pop);
        flash.color = new Color(1f, 0.8f, 0.4f, 0.75f * flashA);

        int wait = LevelMedalSystem.Instance != null ? LevelMedalSystem.Instance.PendingCount : 0;
        if (alertRt.gameObject.activeSelf != (wait > 0)) alertRt.gameObject.SetActive(wait > 0);
        if (wait > 0)
        {
            alertText.text = wait.ToString();
            alertRt.localScale = Vector3.one * (1f + 0.08f * Mathf.Sin(Time.unscaledTime * 4f));
        }
    }

    void Animate(float dt)
    {
        pop = Mathf.MoveTowards(pop, 0f, dt * 2.2f);
        flashA = Mathf.MoveTowards(flashA, 0f, dt * 1.6f);

        // "+15": yurganda mayda tajribalar yig'ilib, to'xtaganda bitta yozuv bo'lib chiqadi
        gainWait -= dt;
        bool moving = travel != null && travel.IsMoving;
        if (gain >= 1f && gainWait <= 0f && !moving)
        {
            StartCoroutine(FloatGain("+" + Mathf.FloorToInt(gain) + " XP"));
            gain -= Mathf.Floor(gain);
            gainWait = 0.35f;
        }

        float need = XpToNext(shownLevel);
        if (shownLevel < level)
        {
            // bir nechta daraja birdan olinsa, tezroq to'ladi
            shownXp = Mathf.MoveTowards(shownXp, need, need * (1.1f + 1.5f * (level - shownLevel - 1)) * dt);
            if (shownXp >= need)
            {
                shownLevel++;
                shownXp = 0f;
                pop = 1f;
                flashA = 1f;
                if (shownLevel == level) Toast.Show(level + "-daraja!", 1.8f);
            }
        }
        else
        {
            shownLevel = level;
            shownXp = shownXp > xp ? xp : Mathf.MoveTowards(shownXp, xp, Mathf.Max(need * 0.35f, (xp - shownXp) * 2f) * dt);
        }
    }

    // plastinka yonidan ko'tarilib so'nadigan yozuv
    IEnumerator FloatGain(string text)
    {
        var t = UiKit.NewText("Gain", plateRt.parent, 32, TextAnchor.MiddleLeft);
        t.text = text;
        t.raycastTarget = false;
        t.fontStyle = FontStyle.Bold;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        var o = t.gameObject.AddComponent<Outline>();
        o.effectColor = new Color(0.12f, 0.07f, 0.04f, 0.9f);
        o.effectDistance = new Vector2(2f, -2f);
        var rt = t.rectTransform;
        rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
        rt.pivot = new Vector2(0f, 0.5f);
        rt.sizeDelta = new Vector2(220f, 44f);
        Vector2 from = platePos + new Vector2(PlateW * plateScale + 14f, -PlateH * plateScale * 0.7f);
        const float life = 1.4f;
        for (float k = 0f; k < 1f; k += Time.deltaTime / life)
        {
            if (t == null) yield break;
            rt.anchoredPosition = from + new Vector2(0f, 46f * (1f - (1f - k) * (1f - k)));
            t.color = new Color(1f, 0.82f, 0.4f, Mathf.Clamp01(k * 8f) * Mathf.Clamp01((1f - k) * 2.5f));
            yield return null;
        }
        Destroy(t.gameObject);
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
            bannerRt.GetComponent<Text>().enabled = !WorldMapSystem.WorldOpen;      // dunyo xaritasi ustiga chiqmaydi
            t += Time.deltaTime;
            float x = Mathf.Lerp(w, -bannerRt.sizeDelta.x, t / bannerSeconds);
            bannerRt.anchoredPosition = new Vector2(x, -262f);
            yield return null;
        }
        bannerRt.gameObject.SetActive(false);
    }
}