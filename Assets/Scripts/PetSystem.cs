using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

// Hamrohlar: o'yinchida bir nechta hayvoncha bo'lishi mumkin.
// Har biri o'z bossi(lari) yengilganda beriladi. Jangga odatda 1 ta chiqadi,
// "pet_slots" qobiliyati har biri uchun yana bittadan qo'shadi.
// Eski API (PetName, Hp, Feed, ...) tanlangan hayvoncha uchun ishlaydi.
public class PetSystem : MonoBehaviour
{
    public class PetDef
    {
        public string type, name, icon;
        public float baseHp, hpPerLevel, dmgMin1, dmgMax1, dmgMin100, dmgMax100;
        public int moveRange;
        public string[] unlockAll;   // shu bosslarning hammasi yengilsa beriladi
    }

    public static readonly PetDef[] Defs =
    {
        new PetDef { type = "bear", name = "Ayiq bolasi", icon = "pet_bear_cub",
                     baseHp = 50f, hpPerLevel = 5f, dmgMin1 = 10f, dmgMax1 = 15f, dmgMin100 = 250f, dmgMax100 = 300f, moveRange = 3,
                     unlockAll = new[] { "brown_bear_boss", "grizzly_boss", "polar_bear_boss" } },
        new PetDef { type = "dog", name = "Nemis ovcharkasi", icon = "pet_german_shepherd",
                     baseHp = 40f, hpPerLevel = 4f, dmgMin1 = 12f, dmgMax1 = 18f, dmgMin100 = 220f, dmgMax100 = 280f, moveRange = 4,
                     unlockAll = new[] { "dog_boss" } },
    };

    public class Pet
    {
        public PetDef def;
        public int level = 1;
        public float xp, hp, hunger, dayAcc;
        public bool fight;       // jangga olib chiqiladimi
        public bool inBattle;
        public string Name { get { return def.name; } }
        public float MaxHp { get { return def.baseHp + def.hpPerLevel * (level - 1); } }
        public float DmgMin { get { return Mathf.Lerp(def.dmgMin1, def.dmgMin100, Mathf.Clamp01((level - 1) / 99f)); } }
        public float DmgMax { get { return Mathf.Lerp(def.dmgMax1, def.dmgMax100, Mathf.Clamp01((level - 1) / 99f)); } }
        public int MoveRange { get { return def.moveRange; } }
        public bool CanFight { get { return hunger < 100f && hp >= MaxHp * 0.5f; } }
    }

    public TravelController travel;
    public Inventory inventory;
    public EncounterSystem encounters;
    public ProgressionSystem progression;
    public ProfilePanel profile;

    [Header("Hamrohlar")]
    public float hungerPerBattle = 25f;
    public float xpKillFactor = 0.5f;

    [Header("Sinov uchun")]
    public bool debugGivePet;            // ayiq bolasini beradi
    public bool debugGiveDog;            // ovcharka beradi

    static readonly string[] Meats = { "raw_meat", "cooked_meat", "mutant_meat", "cooked_mutant_meat" };

    readonly List<Pet> pets = new List<Pet>();
    int sel;
    string pendingMsg = "";
    float checkTimer;
    readonly HashSet<string> justKilled = new HashSet<string>();

    public IReadOnlyList<Pet> Pets { get { return pets; } }
    public int SelectedIndex { get { return sel; } }
    public Pet Selected { get { return pets.Count > 0 ? pets[Mathf.Clamp(sel, 0, pets.Count - 1)] : null; } }
    public void Select(int i) { if (pets.Count > 0) sel = Mathf.Clamp(i, 0, pets.Count - 1); }

    // jangga nechta hamroh olib chiqish mumkin
    public int Slots { get { return 1 + Mathf.RoundToInt(AbilityBonus.Get("pet_slots")); } }

    // ---------- eski API: tanlangan hayvoncha ----------
    public bool HasPet { get { return pets.Count > 0; } }
    public string PetName { get { var p = Selected; return p != null ? p.Name : ""; } }
    public int Level { get { var p = Selected; return p != null ? p.level : 1; } }
    public float Xp { get { var p = Selected; return p != null ? p.xp : 0f; } }
    public float Hp { get { var p = Selected; return p != null ? p.hp : 0f; } }
    public float Hunger { get { var p = Selected; return p != null ? p.hunger : 0f; } }
    public float MaxHp { get { var p = Selected; return p != null ? p.MaxHp : 1f; } }
    public float DmgMin { get { var p = Selected; return p != null ? p.DmgMin : 0f; } }
    public float DmgMax { get { var p = Selected; return p != null ? p.DmgMax : 0f; } }
    public float XpToNext { get { return XpToNextOf(Level); } }
    public bool CanFight { get { var p = Selected; return p != null && p.CanFight; } }

    public float XpToNextOf(int lvl) { return progression != null ? progression.XpToNext(lvl) : 100f + 20f * (lvl - 1); }

    public string StatusText() { return StatusOf(Selected); }

    public string StatusOf(Pet p)
    {
        if (p == null) return "";
        if (p.hp <= 0f) return "yiqilgan";
        if (p.hunger >= 100f) return "och, jangga chiqa olmaydi";
        if (p.hp < p.MaxHp * 0.5f) return "yarador, jangga chiqa olmaydi";
        return p.fight ? "jangga tayyor" : "jangga olinmaydi";
    }

    public Sprite Portrait(Pet p)
    {
        if (p == null) return IconDatabase.Load("Icons/ui_icon_pet");
        return IconDatabase.Load("Icons/" + p.def.icon) ?? IconDatabase.Load("Icons/ui_icon_pet");
    }

    void Start()
    {
        if (profile == null) profile = FindFirstObjectByType<ProfilePanel>();
        if (travel != null) travel.TimePassed += OnTimePassed;
        if (encounters != null) encounters.EnemyKilled += OnKill;
    }

    void OnDestroy()
    {
        if (travel != null) travel.TimePassed -= OnTimePassed;
        if (encounters != null) encounters.EnemyKilled -= OnKill;
    }

    Pet Find(string type) { return pets.Find(x => x.def.type == type); }

    void Grant(PetDef d)
    {
        if (Find(d.type) != null) return;
        int fighting = 0;
        foreach (var x in pets) if (x.fight) fighting++;
        var p = new Pet { def = d, level = 1, hunger = 0f, fight = fighting < Slots };
        p.hp = p.MaxHp;
        pets.Add(p);
        sel = pets.Count - 1;
        pendingMsg += (pendingMsg.Length > 0 ? "\n" : "") + "Sizda yangi hamroh paydo bo'ldi: " + d.name + "! (Hamrohlar oynasi)";
    }

    bool Killed(string id)
    {
        if (justKilled.Contains(id)) return true;
        return profile != null && profile.Kills(id) > 0;
    }

    void CheckUnlocks()
    {
        foreach (var d in Defs)
        {
            if (Find(d.type) != null) continue;
            bool all = d.unlockAll.Length > 0;
            foreach (var b in d.unlockAll) if (!Killed(b)) { all = false; break; }
            if (all) Grant(d);
        }
    }

    void Update()
    {
#if UNITY_EDITOR
        // sinov tugmalari faqat Unity muharririda ishlaydi, telefondagi o'yinda yo'q
        if (debugGivePet) { debugGivePet = false; Grant(Defs[0]); }
        if (debugGiveDog) { debugGiveDog = false; Grant(Defs[1]); }
#endif

        bool busy = travel != null && travel.locked;
        if (!busy)
        {
            checkTimer -= Time.deltaTime;
            if (checkTimer <= 0f) { checkTimer = 1f; CheckUnlocks(); }
        }
        if (pendingMsg.Length > 0 && travel != null && !travel.locked)
        {
            travel.SetMessage(travel.Message + "\n" + pendingMsg);
            pendingMsg = "";
        }
    }

    // to'q bo'lsa, kuniga 25% tiklanadi va yana och qoladi
    void OnTimePassed(float days, int biome)
    {
        foreach (var p in pets)
        {
            p.dayAcc += days;
            while (p.dayAcc >= 1f)
            {
                p.dayAcc -= 1f;
                if (p.hp < p.MaxHp && p.hunger < 100f)
                {
                    p.hp = Mathf.Min(p.MaxHp, p.hp + p.MaxHp * 0.25f);
                    p.hunger = 100f;
                }
            }
        }
    }

    // ---------- jangga chiqish ----------

    // jangga chiqadiganlar: belgilangan, jangga yaroqli, o'rinlar soni bo'yicha
    public List<Pet> BattlePets()
    {
        var res = new List<Pet>();
        int slots = Slots;
        foreach (var p in pets)
            if (p.fight && p.CanFight && res.Count < slots) res.Add(p);
        return res;
    }

    // hamrohni jangga olish / qoldirish
    public string ToggleFight(Pet p)
    {
        if (p == null) return "";
        if (p.fight) { p.fight = false; return p.Name + " jangga olinmaydi"; }
        int fighting = 0;
        foreach (var x in pets) if (x.fight) fighting++;
        if (fighting >= Slots)
        {
            if (Slots == 1)
            {
                foreach (var x in pets) x.fight = false;   // bitta o'rin: almashtiramiz
                p.fight = true;
                return p.Name + " endi jangga chiqadi";
            }
            return "Jangga ko'pi bilan " + Slots + " ta hamroh olib chiqish mumkin";
        }
        p.fight = true;
        return p.Name + " jangga chiqadi";
    }

    public void BeginBattle(Pet p) { if (p != null) p.inBattle = true; }

    public void EndBattle(Pet p, float hpLeft)
    {
        if (p == null) return;
        p.inBattle = false;
        p.hp = Mathf.Clamp(hpLeft, 0f, p.MaxHp);
        if (p.hp <= 0f)
        {
            p.hunger = 100f;
            pendingMsg += (pendingMsg.Length > 0 ? "\n" : "") + p.Name + " yiqildi. Uni davolang yoki to'yg'izib dam bering";
        }
        else p.hunger = Mathf.Min(100f, p.hunger + hungerPerBattle);
    }

    void OnKill(EnemyDef d)
    {
        if (d == null) return;
        justKilled.Add(d.id);
        foreach (var p in pets)
        {
            if (!p.inBattle) continue;
            p.xp += d.hp * xpKillFactor;
            while (p.xp >= XpToNextOf(p.level))
            {
                p.xp -= XpToNextOf(p.level);
                p.level++;
                pendingMsg += (pendingMsg.Length > 0 ? "\n" : "") + p.Name + " " + p.level + "-darajaga ko'tarildi!";
            }
        }
    }

    // ---------- boqish va davolash (tanlangan hamroh) ----------

    static int FullCost(Pet p) { return p.level < 25 ? 1 : p.level < 50 ? 2 : 3; }

    public int FeedCost()
    {
        var p = Selected;
        if (p == null || p.hunger <= 0f) return 0;
        return Mathf.Max(1, Mathf.CeilToInt(FullCost(p) * p.hunger / 100f - 0.001f));
    }

    public int MeatCount()
    {
        int n = 0;
        if (inventory != null) foreach (var m in Meats) n += inventory.Count(m);
        return n;
    }

    public string Feed()
    {
        var p = Selected;
        if (p == null || inventory == null) return "";
        int cost = FeedCost();
        if (cost <= 0) return p.Name + " to'q";
        if (MeatCount() < cost) return "Go'sht yetarli emas: " + cost + " ta kerak";
        int left = cost;
        foreach (var m in Meats)
        {
            int t = Mathf.Min(left, inventory.Count(m));
            if (t > 0) { inventory.Remove(m, t); left -= t; }
            if (left <= 0) break;
        }
        p.hunger = 0f;
        return p.Name + " to'yg'izildi (" + cost + " ta go'sht)";
    }

    public string Heal()
    {
        var p = Selected;
        if (p == null || inventory == null) return "";
        if (p.hp >= p.MaxHp) return p.Name + " sog'lom";
        foreach (var id in new[] { "medkit", "bandage" })
        {
            if (!inventory.Has(id)) continue;
            var d = ItemDatabase.Get(id);
            inventory.Remove(id, 1);
            p.hp = Mathf.Min(p.MaxHp, p.hp + p.MaxHp * Mathf.Max(10f, d.health) / 100f);
            return p.Name + " davolandi: " + d.name + " (ochlik o'zgarmadi)";
        }
        return "Bint yoki aptechka kerak";
    }

    // ---------- saqlash ----------
    // v2: "v2#sel#type,level,xp,hp,hunger,dayAcc,fight;type,..."

    public string StateSig()
    {
        var sb = new System.Text.StringBuilder();
        sb.Append(sel).Append('|').Append(Slots);
        foreach (var p in pets)
            sb.Append('|').Append(p.def.type).Append(p.level).Append(':').Append(Mathf.FloorToInt(p.xp))
              .Append(':').Append(Mathf.CeilToInt(p.hp)).Append(':').Append(Mathf.RoundToInt(p.hunger)).Append(p.fight ? 'F' : '-');
        return sb.ToString();
    }

    static string N(float v) { return v.ToString(CultureInfo.InvariantCulture); }

    static float P(string s)
    {
        float v;
        float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v);
        return v;
    }

    public string SaveString()
    {
        if (pets.Count == 0) return "";
        var parts = new List<string>();
        foreach (var p in pets)
            parts.Add(string.Join(",", p.def.type, p.level.ToString(), N(p.xp), N(p.hp), N(p.hunger), N(p.dayAcc), p.fight ? "1" : "0"));
        return "v2#" + sel + "#" + string.Join(";", parts);
    }

    public void LoadSave(string s)
    {
        pets.Clear();
        sel = 0;
        if (string.IsNullOrEmpty(s)) return;

        if (s.StartsWith("v2#"))
        {
            var f = s.Split('#');
            if (f.Length < 3) return;
            int.TryParse(f[1], out sel);
            foreach (var e in f[2].Split(';'))
            {
                var c = e.Split(',');
                if (c.Length < 7) continue;
                PetDef d = null;
                foreach (var x in Defs) if (x.type == c[0]) d = x;
                if (d == null) continue;
                var p = new Pet { def = d };
                int.TryParse(c[1], out p.level);
                p.level = Mathf.Max(1, p.level);
                p.xp = P(c[2]);
                p.hp = P(c[3]);
                p.hunger = P(c[4]);
                p.dayAcc = P(c[5]);
                p.fight = c[6] == "1";
                pets.Add(p);
            }
            sel = Mathf.Clamp(sel, 0, Mathf.Max(0, pets.Count - 1));
            return;
        }

        // eski saqlash: bitta ayiq bolasi "1|level|xp|hp|hunger|dayAcc"
        var o = s.Split('|');
        if (o.Length < 6 || o[0] != "1") return;
        var b = new Pet { def = Defs[0], fight = true };
        int.TryParse(o[1], out b.level);
        b.level = Mathf.Max(1, b.level);
        b.xp = P(o[2]);
        b.hp = P(o[3]);
        b.hunger = P(o[4]);
        b.dayAcc = P(o[5]);
        pets.Add(b);
    }
}
