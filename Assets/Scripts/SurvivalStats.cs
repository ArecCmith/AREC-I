using UnityEngine;

public class SurvivalStats : MonoBehaviour
{
    public TravelController travel;

    [Header("Ko'rsatkichlar")]
    public float maxValue = 100f;
    [HideInInspector] public float bonusFood, bonusWater;   // qobiliyatlardan
    public float MaxFood { get { return maxValue + bonusFood; } }
    public float MaxWater { get { return maxValue + bonusWater; } }
    public float maxHealth = 100f;
    public string lastDamageSource = "";

    [Header("Energiya")]
    public float maxEnergy = 100f;
    public float energy = 100f;
    public float energyPerDay = 30f;
    public float radiation;
    [HideInInspector] public bool resting;
    [HideInInspector] public bool restInHouse;

    [Header("Dam olish")]
    public float restFoodMulOutside = 1.5f;
    public float restFoodMulHouse = 0.5f;
    public float restEnergyPerHourOutside = 6f;
    public float restEnergyPerHourHouse = 10f;
    public float restHealthPerHourOutside = 1f;
    public float restHealthPerHourHouse = 3f;
    public float health = 100f;
    public float food = 80f;
    public float water = 80f;

    [Header("Kunlik sarf")]
    public float foodPerDay = 6f;
    public float waterPerDay = 10f;
    public float drainScale = 1.5f;      // ovqat va suv sarfining umumiy ko'paytmasi
    public float starveDamagePerDay = 15f;
    public float regenPerDay = 5f;

    [Header("Past darajalar uchun yengillik")]
    public int fullDrainLevel = 100;                          // shu darajagacha sarf sekinroq
    [Range(0.1f, 1f)] public float lowLevelDrainMul = 0.5f;   // 0.5 = 2 barobar sekin
    ProgressionSystem progRef;
    float LevelMul()
    {
        if (progRef == null) progRef = FindFirstObjectByType<ProgressionSystem>();
        return progRef != null && progRef.Level < fullDrainLevel ? lowLevelDrainMul : 1f;
    }
    public float lowLevel = 15f;   // shundan past bo'lsa, yo'l to'xtaydi

    // biomlar: 0 cho'l, 1 dasht, 2 o'rmon, 3 tundra, 4 muz
    [Header("Biom koeffitsiyentlari")]
    public float[] foodUse = { 1.0f, 1.0f, 1.0f, 1.3f, 1.6f };
    public float[] waterUse = { 2.2f, 1.0f, 0.9f, 0.8f, 1.0f };

    [Header("Qidirish (maksimal topilma)")]
    public float[] findFood = { 4f, 14f, 22f, 6f, 2f };
    public float[] findWater = { 3f, 12f, 20f, 10f, 8f };
    public float searchDays = 0.25f;

    bool dead;
    string note = "Qidirish tugmasi ovqat va suv topishga yordam beradi";

    public bool IsDead { get { return dead; } }
    public System.Action<int> Searched;
    public void NotifySearched(int biome) { if (Searched != null) Searched(biome); }

    void Start()
    {
        if (travel == null)
        {
            Debug.LogError("SurvivalStats: Travel ulanmagan");
            return;
        }
        travel.TimePassed += OnTimePassed;
        travel.ShouldInterrupt = IsCritical;
    }

    void OnDestroy()
    {
        if (travel != null)
        {
            travel.TimePassed -= OnTimePassed;
            travel.ShouldInterrupt = null;
        }
    }

    static float Pick(float[] arr, int i)
    {
        if (arr == null || arr.Length == 0) return 1f;
        return arr[Mathf.Clamp(i, 0, arr.Length - 1)];
    }

    bool IsCritical()
    {
        return dead || food <= lowLevel || water <= lowLevel || energy <= 0f;
    }

    void OnTimePassed(float days, int biome)
    {
        if (dead) return;

        float mul = (resting ? (restInHouse ? restFoodMulHouse : restFoodMulOutside) : 1f) * LevelMul();
        mul *= drainScale;
        food = Mathf.Max(0f, food - foodPerDay * Pick(foodUse, biome) * mul * days);
        water = Mathf.Max(0f, water - waterPerDay * Pick(waterUse, biome) * mul * days);

        float hours = days * 24f;
        if (resting)
            energy = Mathf.Min(maxEnergy, energy + (restInHouse ? restEnergyPerHourHouse : restEnergyPerHourOutside) * hours);
        else
            energy = Mathf.Max(0f, energy - energyPerDay * LevelMul() * days);

        if (food <= 0f || water <= 0f)
        {
            lastDamageSource = "Ochlik va chanqoq";
            Damage(starveDamagePerDay * days);
        }
        else
        {
            float regen = food > 30f && water > 30f ? regenPerDay * days : 0f;
            if (resting) regen += (restInHouse ? restHealthPerHourHouse : restHealthPerHourOutside) * hours;
            health = Mathf.Min(maxHealth, health + regen);
        }
    }

    // Dam olish oynasida oldindan ko'rsatish uchun
    public void RestPreview(float days, int biome, bool house,
                            out float dFood, out float dWater, out float dEnergy, out float dHealth)
    {
        float mul = (house ? restFoodMulHouse : restFoodMulOutside) * LevelMul() * drainScale;
        float hours = days * 24f;
        dFood = Mathf.Min(food, foodPerDay * Pick(foodUse, biome) * mul * days);
        dWater = Mathf.Min(water, waterPerDay * Pick(waterUse, biome) * mul * days);
        dEnergy = Mathf.Min(maxEnergy - energy, (house ? restEnergyPerHourHouse : restEnergyPerHourOutside) * hours);
        float regen = (house ? restHealthPerHourHouse : restHealthPerHourOutside) * hours
                      + (food > 30f && water > 30f ? regenPerDay * days : 0f);
        dHealth = Mathf.Min(maxHealth - health, regen);
        // ovqat yoki suv dam olish paytida tugasa, qolgan vaqtda sog'liq kamayadi
        float fr = foodPerDay * Pick(foodUse, biome) * mul, wr = waterPerDay * Pick(waterUse, biome) * mul;
        float tEmpty = Mathf.Min(fr > 0f ? food / fr : 1e9f, wr > 0f ? water / wr : 1e9f);
        float starveDays = Mathf.Max(0f, days - tEmpty);
        if (starveDays > 0f) dHealth -= starveDamagePerDay * starveDays;
    }

    public void Damage(float amount)
    {
        if (dead) return;
        health -= amount;
        if (health <= 0f)
        {
            health = 0f;
            dead = true;
            if (travel != null) travel.locked = true;
            note = "Siz halok bo'ldingiz";
        }
    }

    public void Loot(float f, float w)
    {
        food = Mathf.Clamp(food + f, 0f, MaxFood);
        water = Mathf.Clamp(water + w, 0f, MaxWater);
    }

    public void SetNote(string n) { note = n; }
    // --- saqlash va yuklash ---
    public void LoadState(float h, float f, float w, bool isDead)
    {
        health = Mathf.Clamp(h, 0f, maxHealth);
        food = Mathf.Clamp(f, 0f, MaxFood);
        water = Mathf.Clamp(w, 0f, MaxWater);
        dead = isDead || health <= 0f;
        if (travel != null) travel.locked = dead;
        note = dead ? "Siz halok bo'ldingiz" : "O'yin davom ettirildi";
    }
    public void Search()
    {
        if (dead || travel == null || travel.IsMoving || travel.locked) return;

        int biome = travel.CurrentBiome;
        var rng = new System.Random(travel.PlayerCell * 7919 + Mathf.RoundToInt(travel.Days * 100f));
        float f = Pick(findFood, biome) * (0.4f + 0.6f * (float)rng.NextDouble());
        float w = Pick(findWater, biome) * (0.4f + 0.6f * (float)rng.NextDouble());

        Loot(f, w);
        note = string.Format("Topildi: ovqat +{0:0}, suv +{1:0}", f, w);
        travel.AddDays(searchDays);   // vaqt o'tadi, sarf hisoblanadi
        if (Searched != null) Searched(biome);
    }

    public void Restart()
    {
        health = maxHealth;
        food = 80f;
        water = 80f;
        dead = false;
        if (travel != null) travel.locked = false;
        note = "Qaytadan boshladingiz";
    }

    void OnGUI()
    {
        if (!UiBlocker.LegacyGui) return;
        float scale = Mathf.Max(1f, Screen.dpi / 160f);
        GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
        var box = new GUIStyle(GUI.skin.box)
        {
            fontSize = 16,
            alignment = TextAnchor.UpperLeft,
            wordWrap = true
        };
        var btn = new GUIStyle(GUI.skin.button) { fontSize = 18 };
        Rect panel = new Rect(10, 250, 320, 100);
        GUI.Box(panel, string.Format("Sog'liq: {0:0}   Ovqat: {1:0}   Suv: {2:0}\n{3}",
            health, food, water, note), box);
        UiBlocker.Set("survival_panel", panel, scale);

        Rect b = new Rect(10, 360, 170, 50);
        if (dead)
        {
            if (GUI.Button(b, "Qayta boshlash", btn)) Restart();
        }
        else
        {
            GUI.enabled = travel == null || !travel.locked;
            if (GUI.Button(b, "Qidirish", btn)) Search();
            GUI.enabled = true;
        }
        UiBlocker.Set("survival_button", b, scale);
    }
}