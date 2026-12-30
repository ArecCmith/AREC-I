using System.Collections.Generic;
using UnityEngine;

public class EncounterSystem : MonoBehaviour
{
    public TravelController travel;
    public SurvivalStats stats;
    public Inventory inventory;
    public PlaceLayer placeLayer;
    public GroundSystem ground;
    public bool suppressEncounters;
    public System.Func<int, bool> SafeAt;   // uyli katakda tasodifiy to'qnashuv bo'lmaydi
    public GridBattle gridBattle;
    public bool useGridBattle = true;
    public LoadoutWindow loadout;   // jang oldidan qurol tanlash oynasi

    // biomlar: 0 cho'l, 1 dasht, 2 o'rmon, 3 tundra, 4 muz
    [Header("Xavf (kuniga to'qnashuv ehtimoli)")]
    public float[] dangerPerDay = { 0.15f, 0.2f, 0.3f, 0.2f, 0.1f };
    public float minDaysBetween = 2f;
    [Header("Yo'llar")]
    [Range(0f, 2f)] public float roadDangerMul = 0.8f;   // yo'lda umumiy xavf
    [Range(0f, 1f)] public float roadHumanChance = 0.7f; // yo'ldagi to'qnashuvning odamlar bo'lish ehtimoli
                                                         // mintaqa=id1;id2|mintaqa=... ; * = boshqa hamma mintaqalar
    [Header("Mutantlar")]
    [Range(0f, 1f)] public float mutantChance = 0.1f;      // oddiy hududda
    public int huntStrongLevel = 50;     // shu darajadan keyin ovda kuchli raqiblar ham chiqadi
    public float huntEasyPower = 600f;   // undan past: to'daning jami joni+zirhi shundan oshmaydi

    [Header("Raqib darajasi (encounters.csv, level ustuni)")]
    [Range(0f, 1f)] public float normalChance = 0.72f;   // darajaga mos raqib
    [Range(0f, 1f)] public float deadlyChance = 0.08f;   // har qanday, juda kuchlisi ham
    public int harderLevels = 6;                         // "biroz kuchliroq" degani shuncha daraja

    ProgressionSystem progRef;
    int HunterLevel()
    {
        if (progRef == null) progRef = FindFirstObjectByType<ProgressionSystem>();
        return progRef != null ? progRef.Level : 1;
    }

    static float Power(EncounterDef e)
    {
        float p = 0f;
        foreach (var m in e.members) if (m.enemy != null) p += m.count * (m.enemy.hp + m.enemy.shell);
        return p;
    }
    [Range(0f, 1f)] public float radMutantChance = 0.9f;   // radioaktiv hududda
    public string roadEncounters = "";   // yo'l talonchilari hozircha yo'q

    [Header("O'yinchi")]
    public float playerAttack = 10f;
    public float playerDefense = 3f;
    [Range(0f, 1f)] public float fleeChance = 0.5f;
    [Range(0f, 1f)] public float bossFleeFactor = 0.5f;
    [Range(0f, 1f)] public float defendFactor = 0.4f;

    class Unit
    {
        public EnemyDef def;
        public float hp;
    }

    bool pending;
    bool inCombat;
    EncounterDef cur;
    readonly List<Unit> units = new List<Unit>();
    int target;
    float lastEncounterDay = -999f;
    string log = "";

    public bool InCombat { get { return inCombat; } }
    public EncounterDef CurrentEncounter { get { return cur; } }
    public float PlayerDefense
    {
        get { return playerDefense + (inventory != null ? inventory.ArmorDefense : 0f); }
    }
    public System.Action<EnemyDef> EnemyKilled;
    public void ReportKill(EnemyDef d) { if (EnemyKilled != null && d != null) EnemyKilled(d); }
    System.Action<bool> encounterCallback;
    [System.NonSerialized] public bool skipLoadout;     // qurol raqiblar oynasida tanlab bo'lingan
    bool lastWin;

    // Joylar uchun: aniq to'qnashuvni boshlash (g'alaba/yengilishni xabar qiladi)
    public bool StartEncounterById(string id, System.Action<bool> onFinish)
    {
        if (inCombat || pending || stats.IsDead || travel.IsMoving || travel.locked) return false;
        EncounterDef e = null;
        foreach (var x in EncounterDatabase.All)
            if (x.id == id) { e = x; break; }
        if (e == null)
        {
            Debug.LogWarning("To'qnashuv topilmadi: " + id);
            return false;
        }
        cur = e;
        encounterCallback = onFinish;
        lastWin = false;
        pending = true;
        return true;
    }

    void Start()
    {
        if (travel == null || stats == null)
        {
            Debug.LogError("EncounterSystem: Travel yoki Stats ulanmagan");
            enabled = false;
            return;
        }
        EncounterDatabase.Load();
        travel.TimePassed += OnTimePassed;
    }

    void OnDestroy()
    {
        if (travel != null) travel.TimePassed -= OnTimePassed;
        UiBlocker.Clear("combat_panel");
        UiBlocker.Clear("combat_buttons");
    }

    static float Pick(float[] arr, int i)
    {
        if (arr == null || arr.Length == 0) return 0f;
        return arr[Mathf.Clamp(i, 0, arr.Length - 1)];
    }

    void OnTimePassed(float days, int biome)
    {
        if (suppressEncounters || stats.IsDead || inCombat || pending) return;
        if (SafeAt != null && SafeAt(travel.PlayerCell)) return;
        if (travel.Days - lastEncounterDay < minDaysBetween) return;

        bool onRoad = RoadSystem.Instance != null && RoadSystem.Instance.IsRoadCell(travel.PlayerCell);
        float danger = Pick(dangerPerDay, biome) * (onRoad ? roadDangerMul : 1f);
        float p = 1f - Mathf.Pow(1f - Mathf.Clamp01(danger), days);
        if (Random.value >= p) return;

        var reg = travel.CurrentRegion;
        // oilalar uchun: o'yinchi turgan joyning biomi, radiatsiyasi va qori
        RefreshContext();
        EncounterDef e = null;
        var fac = placeLayer != null ? placeLayer.PatrolFactionNear() : null;
        if (fac != null && !string.IsNullOrEmpty(fac.patrol) && Random.value < fac.patrolChance)
        {
            string[] ids = fac.patrol.Split(';');
            string pid = ids[Random.Range(0, ids.Length)].Trim();
            foreach (var x in EncounterDatabase.All)
                if (x.id == pid) { e = x; break; }
        }
        // yo'lda: asosan talonchilar va patrullar (mintaqaga qarab)
        if (e == null && onRoad && Random.value < roadHumanChance)
            e = PickRoadEncounter(reg != null ? reg.id : null);
        if (e == null)
        {
            bool inRad = RadiationSystem.Instance != null && RadiationSystem.Instance.InZone(travel.PlayerCell);
            bool wantMutant = Random.value < (inRad ? radMutantChance : mutantChance);
            string rid = reg != null ? reg.id : null;
            // ko'pincha darajaga mos raqib, ba'zan kuchliroq, kamdan-kam juda xavfli (undan qochish kerak)
            int lv = HunterLevel();
            float luck = Random.value;
            int[] caps = { luck < normalChance ? lv : luck < 1f - deadlyChance ? lv + harderLevels : int.MaxValue, lv + harderLevels, int.MaxValue };
            for (int i = 0; i < caps.Length && e == null; i++)
            {
                EncounterDatabase.SetLevel(lv, caps[i]);
                e = EncounterDatabase.RandomEncounter(biome, rid, wantMutant ? 1 : 0);
                if (e == null) e = EncounterDatabase.RandomEncounter(biome, rid, -1);   // mos mutant bo'lmasa
            }
            ShowLevel();
        }

        cur = e;
        pending = true;
        if (travel.IsMoving) travel.interruptRequested = true;
    }

    // o'yinchi turgan joy: biomi, radiatsiyasi, qori va kengligi (qaysi hayvon uchrashini belgilaydi)
    public void RefreshContext()
    {
        if (travel == null) return;
        bool rad = RadiationSystem.Instance != null && RadiationSystem.Instance.InZone(travel.PlayerCell);
        int sid = travel.SnowBiomeId;
        float lat = travel.PlayerCell / 360 + 0.5f - 90f;
        float snow = SeasonSystem.SnowAt(lat, sid == 1 ? 2500f : 300f, sid, SeasonSystem.DayOfYear);
        EncounterDatabase.SetContext(travel.CurrentBiomeId, rad, snow, lat);
        ShowLevel();
    }

    // "Bu yerda uchrashi mumkin" ro'yxati uchun: darajaga mos va biroz kuchliroqlar
    void ShowLevel() { EncounterDatabase.SetLevel(HunterLevel(), HunterLevel() + harderLevels); }

    // ov uchun: shu joyda uchrashi mumkin bo'lgan bitta to'da (tasodifiy to'qnashuv qoidalari bilan)
    public EncounterDef RollHuntEncounter()
    {
        var reg = travel.CurrentRegion;
        bool inRad = RadiationSystem.Instance != null && RadiationSystem.Instance.InZone(travel.PlayerCell);
        RefreshContext();
        string rid = reg != null ? reg.id : null;
        bool strong = HunterLevel() >= huntStrongLevel;
        bool wantMutant = strong && Random.value < (inRad ? radMutantChance : mutantChance);
        EncounterDef e = null;
        EncounterDatabase.SetLevel(HunterLevel(), HunterLevel());     // ovda raqibni o'zi tanlaydi: faqat darajaga mosi
        for (int i = 0; i < 12; i++)
        {
            var x = EncounterDatabase.RandomEncounter(travel.CurrentBiome, rid, wantMutant ? 1 : 0)
                    ?? EncounterDatabase.RandomEncounter(travel.CurrentBiome, rid, strong ? -1 : 0);
            if (x == null) break;
            if (strong || Power(x) <= huntEasyPower) { e = x; break; }
            if (e == null || Power(x) < Power(e)) e = x;   // yengili topilmasa, eng kuchsizi
        }
        ShowLevel();
        return e;
    }
    Dictionary<string, string[]> roadByRegion;

    EncounterDef PickRoadEncounter(string region)
    {
        if (roadByRegion == null)
        {
            roadByRegion = new Dictionary<string, string[]>();
            if (!string.IsNullOrEmpty(roadEncounters))
                foreach (var part in roadEncounters.Split('|'))
                {
                    int eq = part.IndexOf('=');
                    if (eq <= 0) continue;
                    roadByRegion[part.Substring(0, eq).Trim()] = part.Substring(eq + 1).Split(';');
                }
        }
        string[] ids;
        if ((region == null || !roadByRegion.TryGetValue(region, out ids)) && !roadByRegion.TryGetValue("*", out ids)) return null;
        if (ids == null || ids.Length == 0) return null;
        string rid = ids[Random.Range(0, ids.Length)].Trim();
        foreach (var x in EncounterDatabase.All)
            if (x.id == rid) return x;
        return null;
    }

    void Update()
    {
        if (pending && !travel.IsMoving)
        {
            pending = false;
            if (stats.IsDead) return;
            if (useGridBattle && gridBattle != null)
            {
                travel.locked = true;
                lastEncounterDay = travel.Days;
                travel.SetMessage("Jang!");
                var reg = travel.CurrentRegion;
                var enc = cur;
                int biome = travel.CurrentBiome;
                string rid = reg != null ? reg.id : null;
                bool skip = skipLoadout;
                skipLoadout = false;
                if (loadout != null && !skip) loadout.Open(enc.name, () => gridBattle.Begin(enc, biome, this, rid));
                else gridBattle.Begin(enc, biome, this, rid);
            }
            else
            {
                StartCombat();
            }
        }
    }

       public void GridBattleFinished(string message)
    {
        if (stats.IsDead)
        {
            inCombat = false;
            travel.locked = true;
            travel.SetMessage(message);
            var cb = encounterCallback;
            encounterCallback = null;
            lastWin = false;
            if (cb != null) cb(false);
            return;
        }
        EndCombat(message);
    }

    void StartCombat()
    {
        units.Clear();
        foreach (var mem in cur.members)
            for (int i = 0; i < mem.count; i++)
                units.Add(new Unit { def = mem.enemy, hp = mem.enemy.hp });

        inCombat = true;
        target = 0;
        travel.locked = true;
        lastEncounterDay = travel.Days;
        log = cur.boss ? "BOSS! " + cur.name + " hujum qildi!" : cur.name + " hujum qildi!";
        travel.SetMessage("Jang!");
    }

    int AliveCount()
    {
        int n = 0;
        foreach (var u in units) if (u.hp > 0f) n++;
        return n;
    }

    void FixTarget()
    {
        if (target >= 0 && target < units.Count && units[target].hp > 0f) return;
        for (int i = 0; i < units.Count; i++)
            if (units[i].hp > 0f) { target = i; return; }
    }

    static float Roll(float x)
    {
        return x * Random.Range(0.8f, 1.2f);
    }

    void Attack()
    {
        FixTarget();
        var u = units[target];

        float baseDmg = playerAttack;
        string weaponName = "Hujum";
        if (inventory != null) inventory.GetAttack(out baseDmg, out weaponName);

        float dmg = Mathf.Max(1f, Roll(baseDmg) - u.def.defense);
        u.hp -= dmg;
        log = string.Format("{0}: {1} ga {2:0} zarar.", weaponName, u.def.name, dmg);
        if (u.hp <= 0f) log += "\n" + u.def.name + " o'ldi.";

        if (AliveCount() == 0) { Win(); return; }
        EnemyTurn(false);
    }

    void Defend()
    {
        log = "Siz himoyalandingiz.";
        EnemyTurn(true);
    }

    void Flee()
    {
        float chance = fleeChance * (cur.boss ? bossFleeFactor : 1f);
        if (Random.value < chance)
        {
            EndCombat("Qochib qutuldingiz");
            return;
        }
        log = "Qochib bo'lmadi.";
        EnemyTurn(false);
    }

    void EnemyTurn(bool defending)
    {
        float def = playerDefense + (inventory != null ? inventory.ArmorDefense : 0f);
        float total = 0f;
        foreach (var u in units)
        {
            if (u.hp <= 0f) continue;
            float dmg = Mathf.Max(1f, Roll(u.def.attack) - def);
            if (defending) dmg *= defendFactor;
            total += dmg;
        }
        stats.lastDamageSource = cur.name; stats.Damage(total);
        log += string.Format("\nDushmanlar sizga jami {0:0} zarar berdi.", total);

        if (stats.IsDead)
        {
            inCombat = false;
            log += "\nSiz yengildingiz.";
            travel.SetMessage("Siz halok bo'ldingiz");
        }
    }

    void Win()
    {
        var defs = new List<EnemyDef>();
        foreach (var u in units) defs.Add(u.def);
        EndCombat(GrantLoot(defs));
    }

    public string GrantLoot(List<EnemyDef> defeated)
    {
        lastWin = true;
        float food = 0f, water = 0f;
        var items = new List<string>();
        int corpses = 0;
        foreach (var d in defeated)
        {
            food += d.food;
            water += d.water;
            if (ground != null && !string.IsNullOrEmpty(d.corpse))
            {
                ground.AddToGround(travel.PlayerCell, d.corpse, 1);
                corpses++;
            }
            foreach (var kv in d.loot)
            {
                if (Random.value >= kv.Value) continue;
                var item = ItemDatabase.Get(kv.Key);
                if (item == null || inventory == null) continue;
                inventory.Add(kv.Key, 1);
                items.Add(item.name);
            }
        }
        stats.Loot(food, water);

        string m = string.Format("G'alaba! Ovqat +{0:0}, suv +{1:0}", food, water);
        if (items.Count > 0) m += "\nO'lja: " + string.Join(", ", items);
        if (corpses > 0) m += "\nJasadlar: " + corpses + " ta (Qidirish oynasida)";
        stats.SetNote(m);
        return m;
    }
    // Guruh jangi o'ljasi: jami hamma telefonda bir xil hisoblanadi (seed), o'yinchilar soniga bo'linadi, qoldiq berilmaydi.
    // Hammasi o'yinchi turgan joyga, yerga tushadi
    // fallen: jangda yiqilgan, lekin jamoasi yutgan o'yinchi ulushining yarmini oladi
    public string ShareLoot(List<EnemyDef> defeated, string extra, int people, int seed, bool fallen)
    {
        people = Mathf.Max(1, people);
        var rnd = new System.Random(seed);
        var total = new SortedDictionary<string, int>(System.StringComparer.Ordinal);
        System.Action<string, int> add = (id, n) =>
        {
            if (n <= 0 || ItemDatabase.Get(id) == null) return;
            int had;
            total.TryGetValue(id, out had);
            total[id] = had + n;
        };
        float food = 0f, water = 0f;
        foreach (var d in defeated)
        {
            food += d.food;
            water += d.water;
            if (!string.IsNullOrEmpty(d.corpse)) add(d.corpse, 1);
            foreach (var kv in d.loot) if (rnd.NextDouble() < kv.Value) add(kv.Key, 1);
        }
        foreach (var part in (extra ?? "").Split(';'))
        {
            var kv = part.Split(':');
            if (kv.Length < 2) continue;
            var r = kv[1].Trim().Split('-');
            int a, b;
            if (!int.TryParse(r[0], out a)) continue;
            if (r.Length < 2 || !int.TryParse(r[1], out b)) b = a;
            add(kv[0].Trim(), rnd.Next(a, Mathf.Max(a, b) + 1));
        }
        var got = new List<string>();
        foreach (var kv in total)
        {
            int n = kv.Value / people;
            if (fallen) n /= 2;
            if (n <= 0) continue;
            if (ground != null) ground.AddToGround(travel.PlayerCell, kv.Key, n);
            got.Add(ItemDatabase.Get(kv.Key).name + " x" + n);
        }
        if (!fallen) stats.Loot(food / people, water / people);
        return "G'alaba! " + (people > 1 ? people + " kishiga bo'lindi. " : "") + (got.Count > 0 ? "Ulushingiz: " + string.Join(", ", got.ToArray()) : "Ulushingizga narsa tegmadi");
    }

    void EndCombat(string m)
    {
        inCombat = false;
        travel.locked = false;
        travel.SetMessage(m);
        var cb = encounterCallback;
        encounterCallback = null;
        bool win = lastWin;
        lastWin = false;
        if (cb != null) cb(win);
    }

    void OnGUI()
    {
        if (!inCombat)
        {
            UiBlocker.Clear("combat_panel");
            UiBlocker.Clear("combat_buttons");
            return;
        }

        float scale = Mathf.Max(1f, Screen.dpi / 160f);
        GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
        var label = new GUIStyle(GUI.skin.label) { fontSize = 16, wordWrap = true };
        var small = new GUIStyle(GUI.skin.button) { fontSize = 14 };
        var btn = new GUIStyle(GUI.skin.button) { fontSize = 18 };

        Rect panel = new Rect(10, 420, 320, 320);
        GUI.Box(panel, "");
        UiBlocker.Set("combat_panel", panel, scale);

        GUILayout.BeginArea(new Rect(panel.x + 8, panel.y + 8, panel.width - 16, panel.height - 16));
        GUILayout.Label(cur.name + (cur.boss ? "  (BOSS)" : "") +
                        string.Format("   Maydon: {0}×{1}", cur.gridW, cur.gridH), label);
        GUILayout.Label("Nishonni tanlang:", label);

        var names = new string[units.Count];
        for (int i = 0; i < units.Count; i++)
        {
            var u = units[i];
            names[i] = u.hp > 0f
                ? string.Format("{0} {1:0}/{2:0}", u.def.name, u.hp, u.def.hp)
                : u.def.name + " (o'ldi)";
        }
        target = GUILayout.SelectionGrid(target, names, 2, small);
        FixTarget();

        GUILayout.Label(log, label);
        GUILayout.FlexibleSpace();

        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Hujum", btn, GUILayout.Height(50))) Attack();
        if (inCombat && GUILayout.Button("Himoya", btn, GUILayout.Height(50))) Defend();
        if (inCombat && GUILayout.Button("Qochish", btn, GUILayout.Height(50))) Flee();
        GUILayout.EndHorizontal();
        GUILayout.EndArea();
    }
}
