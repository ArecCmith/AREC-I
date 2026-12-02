using System.Globalization;
using UnityEngine;

public class PetSystem : MonoBehaviour
{
    public TravelController travel;
    public Inventory inventory;
    public EncounterSystem encounters;
    public ProgressionSystem progression;
    public LairSystem lairs;

    [Header("Hayvoncha")]
    public string petFamily = "bear";
    public string petName = "Ayiq bolasi";
    public float baseHp = 50f;
    public float hpPerLevel = 5f;
    public float dmgMin1 = 10f, dmgMax1 = 15f;
    public float dmgMin100 = 250f, dmgMax100 = 300f;
    public int moveRange = 3;
    public float hungerPerBattle = 25f;
    public float xpKillFactor = 0.5f;

    [Header("Sinov uchun")]
    public bool debugGivePet;

    static readonly string[] Meats = { "raw_meat", "cooked_meat", "mutant_meat", "cooked_mutant_meat" };

    bool hasPet;
    int level = 1;
    float xp, hp, hunger, dayAcc;
    bool inBattle;
    string pendingMsg = "";

    public bool HasPet { get { return hasPet; } }
    public string PetName { get { return petName; } }
    public int Level { get { return level; } }
    public float Xp { get { return xp; } }
    public float Hp { get { return hp; } }
    public float Hunger { get { return hunger; } }
    public float XpToNext { get { return progression != null ? progression.XpToNext(level) : 100f + 20f * (level - 1); } }
    public float MaxHp { get { return baseHp + hpPerLevel * (level - 1); } }
    public float DmgMin { get { return Mathf.Lerp(dmgMin1, dmgMin100, Mathf.Clamp01((level - 1) / 99f)); } }
    public float DmgMax { get { return Mathf.Lerp(dmgMax1, dmgMax100, Mathf.Clamp01((level - 1) / 99f)); } }
    public bool CanFight { get { return hasPet && hunger < 100f && hp >= MaxHp * 0.5f; } }

    public string StatusText()
    {
        if (!hasPet) return "";
        if (hp <= 0f) return "yiqilgan";
        if (hunger >= 100f) return "och, jangga chiqa olmaydi";
        if (hp < MaxHp * 0.5f) return "yarador, jangga chiqa olmaydi";
        return "jangga tayyor";
    }

    void Start()
    {
        if (travel != null) travel.TimePassed += OnTimePassed;
        if (encounters != null) encounters.EnemyKilled += OnKill;
    }

    void OnDestroy()
    {
        if (travel != null) travel.TimePassed -= OnTimePassed;
        if (encounters != null) encounters.EnemyKilled -= OnKill;
    }

    void Grant()
    {
        hasPet = true;
        level = 1;
        xp = 0f;
        hp = MaxHp;
        hunger = 0f;
        pendingMsg = "Sizda hayvoncha paydo bo'ldi: " + petName + "! (Profil → Hayvoncha)";
    }

    void Update()
    {
        if (!hasPet && (debugGivePet || (lairs != null && lairs.PetUnlocked(petFamily)))) Grant();
        if (pendingMsg.Length > 0 && travel != null && !travel.locked)
        {
            travel.SetMessage(travel.Message + "\n" + pendingMsg);
            pendingMsg = "";
        }
    }

    // to'q bo'lsa, kuniga 25% tiklanadi va yana och qoladi
    void OnTimePassed(float days, int biome)
    {
        if (!hasPet) return;
        dayAcc += days;
        while (dayAcc >= 1f)
        {
            dayAcc -= 1f;
            if (hp < MaxHp && hunger < 100f)
            {
                hp = Mathf.Min(MaxHp, hp + MaxHp * 0.25f);
                hunger = 100f;
            }
        }
    }

    // ---------- jang ----------

    public void BeginBattle() { inBattle = true; }

    public void EndBattle(float hpLeft)
    {
        inBattle = false;
        hp = Mathf.Clamp(hpLeft, 0f, MaxHp);
        if (hp <= 0f)
        {
            hunger = 100f;
            pendingMsg = petName + " yiqildi. Uni davolang yoki to'yg'izib dam bering";
        }
        else hunger = Mathf.Min(100f, hunger + hungerPerBattle);
    }

    void OnKill(EnemyDef d)
    {
        if (!inBattle || d == null) return;
        xp += d.hp * xpKillFactor;
        while (xp >= XpToNext)
        {
            xp -= XpToNext;
            level++;
            pendingMsg = petName + " " + level + "-darajaga ko'tarildi!";
        }
    }

    // ---------- boqish va davolash ----------

    int FullCost() { return level < 25 ? 1 : level < 50 ? 2 : 3; }

    public int FeedCost()
    {
        if (hunger <= 0f) return 0;
        return Mathf.Max(1, Mathf.CeilToInt(FullCost() * hunger / 100f - 0.001f));
    }

    public int MeatCount()
    {
        int n = 0;
        if (inventory != null) foreach (var m in Meats) n += inventory.Count(m);
        return n;
    }

    public string Feed()
    {
        if (!hasPet || inventory == null) return "";
        int cost = FeedCost();
        if (cost <= 0) return petName + " to'q";
        if (MeatCount() < cost) return "Go'sht yetarli emas: " + cost + " ta kerak";
        int left = cost;
        foreach (var m in Meats)
        {
            int t = Mathf.Min(left, inventory.Count(m));
            if (t > 0) { inventory.Remove(m, t); left -= t; }
            if (left <= 0) break;
        }
        hunger = 0f;
        return petName + " to'yg'izildi (" + cost + " ta go'sht)";
    }

    public string Heal()
    {
        if (!hasPet || inventory == null) return "";
        if (hp >= MaxHp) return petName + " sog'lom";
        foreach (var id in new[] { "medkit", "bandage" })
        {
            if (!inventory.Has(id)) continue;
            var d = ItemDatabase.Get(id);
            inventory.Remove(id, 1);
            hp = Mathf.Min(MaxHp, hp + MaxHp * Mathf.Max(10f, d.health) / 100f);
            return petName + " davolandi: " + d.name + " (ochlik o'zgarmadi)";
        }
        return "Bint yoki aptechka kerak";
    }

    // ---------- saqlash ----------

    public string StateSig() { return hasPet + "|" + level + "|" + Mathf.FloorToInt(xp) + "|" + Mathf.CeilToInt(hp) + "|" + Mathf.RoundToInt(hunger); }

    public string SaveString()
    {
        if (!hasPet) return "";
        return string.Join("|", "1", level.ToString(),
            xp.ToString(CultureInfo.InvariantCulture), hp.ToString(CultureInfo.InvariantCulture),
            hunger.ToString(CultureInfo.InvariantCulture), dayAcc.ToString(CultureInfo.InvariantCulture));
    }

    public void LoadSave(string s)
    {
        hasPet = false;
        if (string.IsNullOrEmpty(s)) return;
        string[] f = s.Split('|');
        if (f.Length < 6 || f[0] != "1") return;
        hasPet = true;
        int.TryParse(f[1], out level);
        level = Mathf.Max(1, level);
        float.TryParse(f[2], NumberStyles.Float, CultureInfo.InvariantCulture, out xp);
        float.TryParse(f[3], NumberStyles.Float, CultureInfo.InvariantCulture, out hp);
        float.TryParse(f[4], NumberStyles.Float, CultureInfo.InvariantCulture, out hunger);
        float.TryParse(f[5], NumberStyles.Float, CultureInfo.InvariantCulture, out dayAcc);
    }
}