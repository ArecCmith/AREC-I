using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

public class EnemyDef
{
    public string id, name, weapon, corpse, icon;
    public float hp, attack, defense, food, water;
    public int move, range;
    public bool armored, flying;
    public bool flee, kite, flank;   // aql: qochadi, masofa saqlaydi, o'rab oladi
    public float dmgMin, dmgMax, shell;                // zarar oralig'i va qobiq (himoya)
    public float poisonDmg; public int poisonRounds;   // zaharlash
    public float ragePct; public int rageRounds;       // g'azab: har raund zarar % ga oshadi
    public string summonId; public int summonEvery, summonCount;   // yordamchi chaqirish
    public int freeze;
    public float dodge;             // zarbadan bo'yin tovlash, % (dodge=50)
    public bool antiArmorOnly;      // faqat zirhteshar qurol zarar beradi
    public bool ghost;              // arvoh: bir navbatdan keyin g'oyib bo'ladi
    public bool pierce;             // zirhteshar: o'yinchida zirh bo'lsa +100%
    public bool vehicle;            // BTR: faqat avtomat, miltiq, pulemyot va portlovchi o'tadi
    public bool tankArmor;          // tank: faqat portlovchi o'tadi
    public bool explosive;          // granata otadi: to'siq ortidan ham yetadi
    // qalqon yoki qobiq bu quroldan to'liq saqlaydimi: zirhteshar teshadi, portlovchi esa blast belgisi bor raqibga (qalqonli bandit) o'tadi
    public bool Stops(bool anti, bool boom) { return antiArmorOnly && !anti && !(boom && blast > 0f); }
    // pulemyot va zambarak: o'qi to'siqqa tegsa, uni buzadi
    public bool Breaker { get { return weapon != null && (weapon == "RPK" || weapon == "To'p" || weapon.Contains("ulemyot")); } }
    public float resist;            // har qanday zarar shuncha % kamayadi (resist=50)
    public float blast;             // portlovchidan qo'shimcha zarar % (blast=100)
    public bool tongue;             // qurbaqa: tili bilan o'ziga bir katak tortadi
    public bool bladeProof;         // toshbaqa: pichoq va bolta (cut, chop) zarar bermaydi
    public float bleedDmg; public int bleedRounds;     // qon yo'qotish: har raund shuncha
    public int crippleRounds;       // oyoqni sindiradi: shuncha raund yurish -1
    public bool knockback;          // zarbasi o'yinchini bir katak orqaga otadi
    public List<KeyValuePair<string, float>> loot = new List<KeyValuePair<string, float>>();
}

public class EncounterMember
{
    public EnemyDef enemy;
    public int count;
}

public class EncounterDef
{
    public string id, name;
    public List<EncounterMember> members = new List<EncounterMember>();
    public int gridW, gridH;
    public bool boss;
    public bool mutant;
    public string family;   // families.csv dagi oila (bo'sh = cheklovsiz)
    public float[] weight = new float[5]; // cho'l, dasht, o'rmon, tundra, muz
    public int level = 1;   // shu darajadan boshlab tasodifan uchraydi (level ustuni)
    public float swamp;     // botqoqlik uchun alohida vazn (weight_swamp)
    public List<string> regions = new List<string>(); // bo'sh hamma joyda
}

public static class EncounterDatabase
{
    static Dictionary<string, EnemyDef> enemies;
    static List<EncounterDef> encounters;
    // ---------- Oilalar (families.csv): qayerda va qaysi sharoitda uchraydi ----------

    public class FamilyDef
    {
        public string id;
        public readonly HashSet<int> biomes = new HashSet<int>();   // bo'sh = hamma biom (0..8)
        public int rad;              // 0 farqi yo'q, 1 faqat radioaktiv zona, 2 radioaktiv zona yoki biomes
        public int snow;             // 0 farqi yo'q, 1 faqat qorli joy, -1 faqat qorsiz joy
        public float snowMul = 1f;   // qorli joyda uchrash ko'paytmasi
        public float latMax;         // ekvatordan shu kenglikkacha (0 = cheklovsiz)
    }

    static Dictionary<string, FamilyDef> families;
    static int ctxBiomeId = -1;
    static bool ctxRad;
    static float ctxSnow, ctxLat;

    // EncounterSystem o'yinchi turgan joyni xabar qiladi
    public static void SetContext(int biomeId, bool inRad, float snow, float lat = 0f)
    {
        ctxBiomeId = biomeId;
        ctxRad = inRad;
        ctxSnow = snow;
        ctxLat = lat;
    }

    static void LoadFamilies()
    {
        if (Resources.Load<TextAsset>("Data/families") == null) return;   // jadval bo'lmasa, cheklovsiz
        List<string[]> rows;
        Dictionary<string, int> m;
        if (!ReadTable("Data/families", out rows, out m)) return;
        for (int r = 0; r < rows.Count; r++)
        {
            var c = rows[r];
            if (c == null) continue;
            int line = r + 2;
            var f = new FamilyDef { id = S(c, m, "id") };
            if (string.IsNullOrEmpty(f.id)) continue;
            foreach (var part in S(c, m, "biomes").Split(';'))
            {
                int b;
                if (int.TryParse(part.Trim(), out b)) f.biomes.Add(b);
            }
            f.rad = Mathf.RoundToInt(F(c, m, "rad", "families.csv", line));
            f.snow = Mathf.RoundToInt(F(c, m, "snow", "families.csv", line));
            f.snowMul = F(c, m, "snowMul", "families.csv", line, 1f);
            f.latMax = F(c, m, "latMax", "families.csv", line);
            families[f.id] = f;
        }
    }

    // oila qoidasiga ko'ra shu joyda uchrash ko'paytmasi (0 = uchramaydi)
    static float FamilyMul(EncounterDef e)
    {
        FamilyDef f;
        if (string.IsNullOrEmpty(e.family) || families == null || !families.TryGetValue(e.family, out f)) return 1f;
        if (f.latMax > 0f && Mathf.Abs(ctxLat) > f.latMax) return 0f;
        bool inList = f.biomes.Count > 0 && f.biomes.Contains(ctxBiomeId);
        if (f.rad == 1 && !ctxRad) return 0f;
        if (f.rad == 2) { if (!ctxRad && !inList) return 0f; }
        else if (f.biomes.Count > 0 && !inList) return 0f;
        bool snowy = ctxSnow > 0.4f;
        if (f.snow == 1 && !snowy) return 0f;
        if (f.snow == -1 && snowy) return 0f;
        return snowy ? f.snowMul : 1f;
    }

    public static IReadOnlyList<EncounterDef> All
    {
        get { Load(); return encounters; }
    }

    public static EnemyDef GetEnemy(string id)
    {
        Load();
        EnemyDef d;
        return id != null && enemies.TryGetValue(id, out d) ? d : null;
    }

    public static void Load()
    {
        if (enemies != null) return;
        enemies = new Dictionary<string, EnemyDef>();
        encounters = new List<EncounterDef>();
        families = new Dictionary<string, FamilyDef>();
        LoadEnemies();
        LoadFamilies();
        LoadEncounters();
        Debug.Log("Dushmanlar: " + enemies.Count + ", to'qnashuvlar: " + encounters.Count + ", oilalar: " + families.Count);
    }

    // ---------- CSV yordamchilari ----------

    static bool ReadTable(string res, out List<string[]> rows, out Dictionary<string, int> map)
    {
        rows = new List<string[]>();
        map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var ta = Resources.Load<TextAsset>(res);
        if (ta == null)
        {
            Debug.LogError(res + ".csv topilmadi (Assets/Resources/" + res + ".csv)");
            return false;
        }
        string[] lines = ta.text.Split('\n');
        if (lines.Length < 2)
        {
            Debug.LogError(res + ".csv bo'sh");
            return false;
        }
        string[] header = lines[0].Trim().TrimStart('\uFEFF').Split(',');
        for (int i = 0; i < header.Length; i++) map[header[i].Trim()] = i;
        for (int li = 1; li < lines.Length; li++)
        {
            string line = lines[li].Trim();
            if (line.Length == 0 || line.StartsWith("#")) { rows.Add(null); continue; }
            rows.Add(line.Split(','));
        }
        return true;
    }

    static string S(string[] c, Dictionary<string, int> m, string key)
    {
        int i;
        return m.TryGetValue(key, out i) && i < c.Length ? c[i].Trim() : "";
    }

    static float Num(string[] p, int i, float def = 0f)
    {
        float v;
        return i < p.Length && float.TryParse(p[i].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : def;
    }

    static float F(string[] c, Dictionary<string, int> m, string key, string file, int line, float def = 0f)
    {
        string s = S(c, m, key);
        if (s.Length == 0) return def;
        float v;
        if (float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return v;
        Debug.LogWarning(file + " " + line + "-qator: '" + key + "' son emas: " + s);
        return def;
    }

    // ---------- Dushmanlar ----------

    static void LoadEnemies()
    {
        List<string[]> rows;
        Dictionary<string, int> m;
        if (!ReadTable("Data/enemies", out rows, out m)) return;

        for (int r = 0; r < rows.Count; r++)
        {
            var c = rows[r];
            if (c == null) continue;
            int line = r + 2;
            var d = new EnemyDef
            {
                id = S(c, m, "id"),
                name = S(c, m, "name"),
                hp = F(c, m, "hp", "enemies.csv", line, 10f),
                attack = F(c, m, "attack", "enemies.csv", line),
                defense = F(c, m, "defense", "enemies.csv", line),
                move = Mathf.RoundToInt(F(c, m, "move", "enemies.csv", line, 2f)),
                range = Mathf.RoundToInt(F(c, m, "range", "enemies.csv", line, 1f)),
                food = F(c, m, "food", "enemies.csv", line),
                water = F(c, m, "water", "enemies.csv", line)
            };
            if (string.IsNullOrEmpty(d.id))
            {
                Debug.LogWarning("enemies.csv " + line + "-qator: id bo'sh");
                continue;
            }
            if (enemies.ContainsKey(d.id))
            {
                Debug.LogWarning("enemies.csv " + line + "-qator: takroriy id " + d.id);
                continue;
            }
            if (string.IsNullOrEmpty(d.name)) d.name = d.id;
            d.weapon = S(c, m, "weapon");
            d.corpse = S(c, m, "corpse");
            d.icon = S(c, m, "icon");   // bo'sh bo'lsa, rasm nomi dushman id si bilan bir xil
            string traits = S(c, m, "traits").ToLowerInvariant();
            d.armored = traits.Contains("armored");
            d.flying = traits.Contains("flying");
            d.flee = traits.Contains("flee");
            d.kite = traits.Contains("kite");
            d.flank = traits.Contains("flank");
            d.dmgMin = F(c, m, "dmgMin", "enemies.csv", line);
            d.dmgMax = F(c, m, "dmgMax", "enemies.csv", line);
            d.shell = F(c, m, "shell", "enemies.csv", line);
            d.antiArmorOnly = traits.Contains("antiarmor_only");
            d.ghost = traits.Contains("ghost");
            d.pierce = traits.Contains("pierce");
            d.vehicle = traits.Contains("vehicle");
            d.tankArmor = traits.Contains("tank_armor");
            d.explosive = traits.Contains("explosive");
            d.tongue = traits.Contains("tongue");
            d.bladeProof = traits.Contains("bladeproof");
            d.knockback = traits.Contains("knockback");
            foreach (var tpart in traits.Split(';'))
            {
                string[] kv = tpart.Trim().Split('=');
                if (kv.Length < 2) continue;
                string[] p = kv[1].Split(':');
                switch (kv[0].Trim())
                {
                    case "poison": d.poisonDmg = Num(p, 0); d.poisonRounds = (int)Num(p, 1, 2f); break;
                    case "bleed": d.bleedDmg = Num(p, 0); d.bleedRounds = (int)Num(p, 1, 2f); break;
                    case "cripple": d.crippleRounds = (int)Num(p, 0, 3f); break;
                    case "rage": d.ragePct = Num(p, 0); d.rageRounds = (int)Num(p, 1, 5f); break;
                    case "summon": d.summonId = p[0].Trim(); d.summonEvery = (int)Num(p, 1, 2f); d.summonCount = (int)Num(p, 2, 1f); break;
                    case "freeze": d.freeze = (int)Num(p, 0, 1f); break;
                    case "dodge": d.dodge = Num(p, 0); break;
                    case "resist": d.resist = Num(p, 0); break;
                    case "blast": d.blast = Num(p, 0); break;
                }
            }

            string loot = S(c, m, "loot");
            if (loot.Length > 0)
            {
                foreach (var part in loot.Split(';'))
                {
                    string[] kv = part.Split(':');
                    if (kv[0].Trim().Length == 0) continue;
                    float ch = 1f;
                    if (kv.Length > 1 && !float.TryParse(kv[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out ch))
                    {
                        Debug.LogWarning("enemies.csv " + line + "-qator: loot ehtimoli noto'g'ri: " + part);
                        ch = 0f;
                    }
                    d.loot.Add(new KeyValuePair<string, float>(kv[0].Trim(), ch));
                }
            }
            enemies[d.id] = d;
        }
    }

    // ---------- To'qnashuvlar ----------

    static void LoadEncounters()
    {
        List<string[]> rows;
        Dictionary<string, int> m;
        if (!ReadTable("Data/encounters", out rows, out m)) return;

        string[] wcols = { "weight_desert", "weight_steppe", "weight_forest", "weight_tundra", "weight_ice" };
        var seen = new HashSet<string>();

        for (int r = 0; r < rows.Count; r++)
        {
            var c = rows[r];
            if (c == null) continue;
            int line = r + 2;
            var e = new EncounterDef
            {
                id = S(c, m, "id"),
                name = S(c, m, "name"),
                gridW = Mathf.Clamp(Mathf.RoundToInt(F(c, m, "gridW", "encounters.csv", line, 7f)), 5, 21),
                gridH = Mathf.Clamp(Mathf.RoundToInt(F(c, m, "gridH", "encounters.csv", line, 7f)), 5, 21),
                boss = F(c, m, "boss", "encounters.csv", line) > 0f,
                mutant = F(c, m, "mutant", "encounters.csv", line) > 0f,
                family = S(c, m, "family")
            };
            for (int b = 0; b < 5; b++) e.weight[b] = F(c, m, wcols[b], "encounters.csv", line);
            e.swamp = F(c, m, "weight_swamp", "encounters.csv", line);
            e.level = Mathf.Max(1, Mathf.RoundToInt(F(c, m, "level", "encounters.csv", line, 1f)));
            foreach (var rp in S(c, m, "regions").Split(';'))
                if (rp.Trim().Length > 0)
                    e.regions.Add(rp.Trim());

            if (string.IsNullOrEmpty(e.id) || !seen.Add(e.id))
            {
                Debug.LogWarning("encounters.csv " + line + "-qator: id bo'sh yoki takroriy");
                continue;
            }
            if (string.IsNullOrEmpty(e.name)) e.name = e.id;

            foreach (var part in S(c, m, "enemies").Split(';'))
            {
                string p = part.Trim();
                if (p.Length == 0) continue;
                string[] kv = p.Split('*');
                int count = 1;
                if (kv.Length > 1) int.TryParse(kv[1].Trim(), out count);
                EnemyDef ed;
                if (!enemies.TryGetValue(kv[0].Trim(), out ed))
                {
                    Debug.LogWarning("encounters.csv " + line + "-qator: noma'lum dushman " + kv[0]);
                    continue;
                }
                e.members.Add(new EncounterMember { enemy = ed, count = Mathf.Max(1, count) });
            }
            if (e.members.Count == 0)
            {
                Debug.LogWarning("encounters.csv " + line + "-qator: dushman yo'q, o'tkazib yuborildi");
                continue;
            }
            encounters.Add(e);
        }
    }

    // o'yinchi darajasi va shu safar chiqishi mumkin bo'lgan eng kuchli raqib darajasi
    static int playerLevel = 1, levelCap = int.MaxValue;
    public static void SetLevel(int now, int cap) { playerLevel = Mathf.Max(1, now); levelCap = Mathf.Max(playerLevel, cap); }

    static bool Allowed(EncounterDef e, string regionId)
    {
        return e.level <= levelCap && (e.regions.Count == 0 || (regionId != null && e.regions.Contains(regionId)));
    }

    // shu joydagi uchrash vazni: botqoqlikda o'z ustuni ishlatiladi (biome 2 = o'rmon guruhi)
    static float Weight(EncounterDef e, int biome)
    {
        float w = biome == 2 && ctxBiomeId == 3 ? e.swamp : e.weight[biome];
        if (w <= 0f) return 0f;
        w *= FamilyMul(e);
        if (playerLevel - e.level > 12) w *= 0.35f;      // endi juda oson bo'lganlari kamroq uchraydi
        return w > 0f && HasArt(e) ? w : 0f;
    }

    // rasmi hali qo'yilmagan yangi botqoqlik hayvonlari o'yinda chiqmaydi
    static readonly Dictionary<string, bool> art = new Dictionary<string, bool>();
    static bool HasArt(EncounterDef e)
    {
        if (e.family == null || !e.family.StartsWith("swamp_")) return true;
        bool ok;
        if (art.TryGetValue(e.id, out ok)) return ok;
        ok = true;
        foreach (var m in e.members)
            if (IconDatabase.Load("Icons/enemy_" + (string.IsNullOrEmpty(m.enemy.icon) ? m.enemy.id : m.enemy.icon)) == null) ok = false;
        art[e.id] = ok;
        return ok;
    }

    // mutantMode: -1 hammasi, 0 faqat oddiy, 1 faqat mutantlar
    static bool ModeOk(EncounterDef e, int mode)
    {
        return mode < 0 || (mode == 1) == e.mutant;
    }

    public static EncounterDef RandomEncounter(int biome, string regionId = null, int mutantMode = -1)
    {
        Load();
        if (biome < 0 || biome > 4) return null;
        float total = 0f;
        foreach (var e in encounters)
            if (Allowed(e, regionId) && ModeOk(e, mutantMode)) total += Weight(e, biome);
        if (total <= 0f) return null;
        float r = UnityEngine.Random.value * total;
        EncounterDef last = null;
        foreach (var e in encounters)
        {
            if (!Allowed(e, regionId) || !ModeOk(e, mutantMode)) continue;
            float w = Weight(e, biome);
            if (w <= 0f) continue;
            last = e;
            r -= w;
            if (r <= 0f) return e;
        }
        return last;
    }

    // Shu biom va hududda uchrashi mumkin to'qnashuvlar
    public static List<EncounterDef> Possible(int biome, string regionId)
    {
        Load();
        var res = new List<EncounterDef>();
        if (biome < 0 || biome > 4) return res;
        foreach (var e in encounters)
            if (Allowed(e, regionId) && Weight(e, biome) > 0f) res.Add(e);
        return res;
    }
}