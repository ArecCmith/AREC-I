using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class GridBattle : MonoBehaviour
{
    [Header("Ulanishlar")]
    public Camera cam;
    public MapCameraController camCtrl;
    public Material spriteMaterial;   // Marker (Sprites/Default)

    [Header("Maydon")]
    public Vector2 origin = new Vector2(1000f, 0f);
    public float cellSize = 1f;
    public int playerAP = 7;       // ochko uyalari (maksimal)
    public int startAP = 4;        // jang boshida beriladigan ochko
    public int apRegen = 2;        // har raundda tiklanadigan ochko
    bool firstTurn;
    public int MaxAP { get { return playerAP + Mathf.RoundToInt(AbilityBonus.Get("ap_max")); } }
    int ApRegen { get { return apRegen + Mathf.RoundToInt(AbilityBonus.Get("ap_regen")); } }
    int MoveRange { get { return Mathf.Max(1, moveRange + Mathf.RoundToInt(AbilityBonus.Get("move_range")) - frozen - (crippled > 0 ? 1 : 0)); } }
    float abilityShield;
    public int moveRange = 3;      // bir yurishda ko'pi bilan necha katak (qobiliyatlar oshiradi)
    public Color groundTint = new Color(0.93f, 0.84f, 0.68f, 1f);   // jang maydoni qog'ozi rangi
    [Range(0f, 1f)] public float armorFactor = 0.2f;   // zirhli nishonga oddiy qurol zararining qancha qismi o'tadi
    public float stepTime = 0.12f;
    public float walkTime = 0.2f;    // yurishda bitta katakka ketadigan vaqt (qadam ko'rinishi uchun)
    public float[] obstacleDensity = { 0.08f, 0.10f, 0.18f, 0.10f, 0.08f }; // cho'l, dasht, o'rmon, tundra, muz
    public float[] decorDensity = { 0.05f, 0.12f, 0.10f, 0.06f, 0.03f };
    public float tapMaxMove = 15f;
    public float tapMaxTime = 0.35f;

    class BUnit
    {
        public EnemyDef def;
        public float hp;
        public int x, y;
        public bool boss;
        public Transform tr;
        public Transform hpBg, hpFill;
        public SpriteRenderer img;   // dushman rasmi (bo'lmasa null)
        public UnitMotion motion;    // yurish harakati
        public bool escaped;   // jang maydonidan qochib ketdi
        public int stun;          // necha raund o'tkazib yuboradi
        public int burn;          // necha raund yonadi
        public float burnDmg;
        public int bleed;         // necha raund qon yo'qotadi
        public float bleedDmg;
        public float shell, shellMax;   // qobiq: zarar avval unga tushadi
        public int turns;               // necha marta navbat o'ynadi
        public float rageMul = 1f;      // g'azab ko'paytmasi
        public bool summoned;           // boss chaqirgan (o'lja bermaydi)
        public int poisonR;             // o'yinchining zaharli o'qidan
        public float poisonD;
    }

    static readonly Color[] GroundColors =
    {
        new Color(0.84f, 0.74f, 0.49f),
        new Color(0.62f, 0.64f, 0.35f),
        new Color(0.33f, 0.47f, 0.27f),
        new Color(0.55f, 0.57f, 0.48f),
        new Color(0.88f, 0.92f, 0.96f)
    };

    static readonly string[] BiomeKeys = { "desert", "steppe", "forest", "tundra", "ice" };
    static readonly Color MoveColor = new Color(0.4f, 1f, 0.4f, 0.35f);
    static readonly Color PaidMoveColor = new Color(0.4f, 1f, 0.4f, 0.15f);   // yurish ochko talab qiladi
    static readonly Color HitColor = new Color(1f, 0.25f, 0.2f, 0.55f);
    static readonly Color AimColor = new Color(1f, 0.08f, 0.05f, 0.8f);

    // ---------- holat ----------
    bool active;
    EncounterDef enc;
    EncounterSystem owner;
    int biome;
    int field;                 // 0 oddiy, 1 botqoqlik, 2 radioaktiv botqoqlik
    string regionId;
    int W, H;
    bool[] blocked;
    SceneryDef[] obstacleDef;
    int[] cover;                    // o'qni necha foiz ushlaydi (0: hech narsa yo'q)
    SpriteRenderer[] obstacleSr;
    BUnit aim;                      // nishonga olingan raqib
    int aimCell = -1;               // yoki buziladigan to'siq
    readonly AimMark aimMark = new AimMark();
    SceneryDef[] decorDef;
    int plX, plY, exitX, exitY;
    int ap;
    int blindRounds;            // raqiblar ko'r (yorug'lik granatasi)
    readonly HashSet<string> usedWeapons = new HashSet<string>();   // jangda ishlatilgan qurollar
    readonly List<EnemyDef> pendingKills = new List<EnemyDef>();    // faqat g'alabada hisobga olinadi
    bool luckyUsed;        // "Omadli": jangda bir marta
    bool revengeUsed;      // "Qasos": raundda bir marta
    bool overwatchUsed;    // "Shoshmay tur": raundda bir marta
    public int burnRounds = 2;  // yonish davomiyligi
    public int maxSummoned = 8;      // maydonda bir vaqtda chaqirilganlar chegarasi
    public float poisonShotDmg = 250f;   // zaharli o'q: har raund
    public int poisonShotRounds = 2;
    int poisonRounds;               // o'yinchi zaharlangan raundlar
    float poisonDmg;
    string poisonSource = "";
    int bleedRounds;                // o'yinchi qon yo'qotayotgan raundlar
    float bleedDmg;
    string bleedSource = "";
    int crippled;                   // oyoq singan: shuncha raund yurish -1
    int frozen;                     // muzlash: yurish masofasi kamayadi

    ItemDef SlotDef() { return Inv != null ? Inv.SlotItem(selectedSlot) : null; }

    static bool WTag(ItemDef w, string tag)
    {
        if (w == null || string.IsNullOrEmpty(w.tags)) return false;
        foreach (var t in w.tags.Split(';'))
        {
            string s = t.Trim();
            if (s == tag || s.StartsWith(tag + "=")) return true;
        }
        return false;
    }

    static float WNum(ItemDef w, string key)
    {
        if (w == null || string.IsNullOrEmpty(w.tags)) return 0f;
        foreach (var t in w.tags.Split(';'))
        {
            string s = t.Trim();
            float v;
            if (s.StartsWith(key + "=") && float.TryParse(s.Substring(key.Length + 1),
                System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v)) return v;
        }
        return 0f;
    }
    float armorShield, suitShield, shieldMax;
    bool suitHit;
    public float Shield { get { return armorShield + suitShield + abilityShield; } }
    public float ShieldMax { get { return shieldMax; } }

    // zarba avval zirhga, keyin kostyumga, qolgani sog'liqqa
    float AbsorbShield(float dmg)
    {
        float a = Mathf.Min(armorShield, dmg);
        armorShield -= a;
        dmg -= a;
        if (dmg > 0f && suitShield > 0f)
        {
            float s = Mathf.Min(suitShield, dmg);
            suitShield -= s;
            dmg -= s;
            suitHit = true;
        }
        if (dmg > 0f && abilityShield > 0f)
        {
            float q = Mathf.Min(abilityShield, dmg);
            abilityShield -= q;
            dmg -= q;
        }
        return dmg;
    }
    bool freeMoveUsed;   // shu raunddagi bepul yurish ishlatildimi
    public bool FreeMoveLeft { get { return !freeMoveUsed; } }
    int MoveCost() { return freeMoveUsed ? 1 : 0; }
    bool playerTurn;
    bool busy;
    readonly List<BUnit> units = new List<BUnit>();
    string msg = "";

    // --- hayvoncha ---
    public PetSystem pet;
    class BPet
    {
        public PetSystem.Pet p;
        public int x, y;
        public float hp;
        public Transform tr, hpBg, hpFill;
        public bool moved, attacked;
        public bool ally;          // hikoyadagi Sasha: kompyuter boshqaradi, yengilmaydi
        public int stun;           // portlashdan gangigan: shuncha navbatni o'tkazib yuboradi
    }

    // --- hikoya ittifoqchisi (Sasha) ---
    public static bool AllyActive;
    public static string AllyName = "Sasha";
    public static string AllyIcon = "story_sasha_token";
    public int allyMove = 3, allyRange = 4;
    public float allyDmgMin = 35f, allyDmgMax = 50f;
    readonly List<BPet> pets = new List<BPet>();
    BPet cur;                  // hozir navbatdagi hayvoncha
    bool petPhase;
    int[] petReach, petPrev;
    public bool PetPhase { get { return petPhase; } }

    BPet PetAt(int x, int y)
    {
        foreach (var b in pets) if (b.hp > 0f && b.x == x && b.y == y) return b;
        return null;
    }

    // keyingi tirik hayvoncha (after = null bo'lsa birinchisi)
    BPet NextPet(BPet after)
    {
        int start = after == null ? 0 : pets.IndexOf(after) + 1;
        for (int i = start; i < pets.Count; i++) if (pets[i].hp > 0f && !pets[i].ally && pets[i].stun <= 0) return pets[i];
        return null;
    }

    BPet NearestPet(int x, int y)
    {
        BPet best = null;
        int bd = int.MaxValue;
        foreach (var b in pets)
        {
            if (b.hp <= 0f || b.ally) continue;   // raqiblar Sashaga hujum qilmaydi
            int d = Cheb(x, y, b.x, b.y);
            if (d < bd) { bd = d; best = b; }
        }
        return best;
    }

    GameObject root;
    Transform playerTr;
    Transform groundTr;   // jang maydoni fon rasmi
    SpriteRenderer playerImg;
    UnitMotion playerMotion;
    readonly List<GameObject> highlights = new List<GameObject>();
    int[] reach;
    int[] prev;

    Vector3 savedCamPos;
    float savedSize, savedMinSize, savedMaxSize;
    Vector2 savedMin, savedMax;

    Sprite squareSprite, circleSprite;
    Vector2 downPos;
    float downTime;
    bool wasMulti;
    int selectedSlot;
    public int SelectedSlot
    {
        get { return selectedSlot; }
        set { selectedSlot = Mathf.Clamp(value, 0, Inventory.SlotCount - 1); if (active) RefreshReach(); }
    }

    // --- jang ekrani uchun ---
    public int AP { get { return ap; } }
    public bool PlayerTurn { get { return playerTurn; } }
    public bool Busy { get { return busy; } }
    public string Message { get { return msg; } }
    public EncounterDef Encounter { get { return enc; } }
    public int EnemyCount { get { return units.Count; } }

    public void GetEnemy(int i, out EnemyDef def, out float hp, out bool boss)
    {
        var u = units[i];
        def = u.def;
        hp = u.hp;
        boss = u.boss;
    }
    public float EnemyShell(int i) { return units[i].shell; }
    public bool Active { get { return active; } }

    Inventory Inv { get { return owner != null ? owner.inventory : null; } }
    SurvivalStats Stats { get { return owner != null ? owner.stats : null; } }

    // ---------- boshlash va tugatish ----------

    public void Begin(EncounterDef e, int biomeIndex, EncounterSystem o, string region = null)
    {
        if (active || e == null) return;
        enc = e;
        owner = o;
        selectedSlot = Inv != null ? Inv.FirstSlotIndex() : 0;
        armorShield = suitShield = 0f;
        if (Inv != null) Inv.BattleShield(out armorShield, out suitShield);
        shieldMax = armorShield + suitShield;
        suitHit = false;
        abilityShield = AbilityBonus.Get("shield");
        shieldMax += abilityShield;
        firstTurn = true;
        blindRounds = 0;
        usedWeapons.Clear();
        pendingKills.Clear();
        luckyUsed = false;
        poisonRounds = 0;
        poisonDmg = 0f;
        frozen = 0;
        bleedRounds = 0;
        bleedDmg = 0f;
        crippled = 0;
        biome = Mathf.Clamp(biomeIndex, 0, 4);
        regionId = region;
        var tr = owner != null ? owner.travel : null;
        bool swamp = (tr != null && tr.CurrentBiomeId == 3) || (e.family != null && e.family.StartsWith("swamp_"));
        field = !swamp ? 0 : tr != null && tr.CurrentRad ? 2 : 1;
        W = e.gridW;
        H = e.gridH;
        if (cam == null) cam = Camera.main;
        EnsureSprites();

        float dens = Pick(obstacleDensity, biome, 0.1f);
        bool ok = false;
        for (int attempt = 0; attempt < 20 && !ok; attempt++) ok = Generate(dens);
        if (!ok) Generate(0f);

        PlacePet();
        BuildVisuals();
        SaveCamera();
        FitCamera();

        active = true;
        StartPlayerTurn();
        msg = (enc.boss ? "BOSS jangi! " : "") +
              "Dushmanga bosib hujum qiling, yashil katakka bosib yuring. Sariq katak orqali qochish mumkin.";
    }

    static float Pick(float[] arr, int i, float def)
    {
        if (arr == null || arr.Length == 0) return def;
        return arr[Mathf.Clamp(i, 0, arr.Length - 1)];
    }

    void End(string message)
    {
        victoryPending = false;
        active = false;
        busy = false;
        playerTurn = false;
        StopAllCoroutines();
        if (root != null) Destroy(root);
        root = null;
        playerTr = null;
        playerImg = null;
        playerMotion = null;
        highlights.Clear();
        units.Clear();
        RestoreCamera();
        UiBlocker.Clear("battle_panel");
        if (pet != null) foreach (var b in pets) if (!b.ally) pet.EndBattle(b.p, b.hp);
        pets.Clear();
        cur = null;
        petPhase = false;
        if (Inv != null)
        {
            string wear = Inv.ApplyBattleResult(armorShield, suitShield, suitHit);
            if (wear.Length > 0) message += "\n" + wear;
            foreach (var id in usedWeapons)
            {
                string b = Inv.UseDurability(id);
                if (b != null) message += "\n" + b;
            }
        }
        if (owner != null) owner.GridBattleFinished(message);
    }

    [Header("G'alaba")]
    public float victoryDelay = 1f;     // oxirgi raqib o'lgach effektlar tugashi uchun kutish
    public float victoryHold = 1.3f;    // ko'z yumiq turganda "G'ALABA!" yozuvi turadigan vaqt
    bool victoryPending;

    // oxirgi raqib o'ldi: effektlar tugaydi, ko'z yumiladi, "G'ALABA!" yoziladi, xaritada ochiladi
    void Victory()
    {
        if (victoryPending) return;
        victoryPending = true;
        busy = true;
        playerTurn = false;
        petPhase = false;
        HideReach();
        StartCoroutine(VictoryRoutine());
    }

    IEnumerator VictoryRoutine()
    {
        yield return new WaitForSeconds(victoryDelay);
        ScreenBlink.Play(() => { victoryPending = false; FinishVictory(); }, "G'ALABA!", victoryHold, new Color(1f, 0.82f, 0.25f));
    }

    void FinishVictory()
    {
        var defs = new List<EnemyDef>();
        foreach (var u in units) if (!u.escaped && !u.summoned) defs.Add(u.def);
        if (owner != null) foreach (var k in pendingKills) owner.ReportKill(k);
        pendingKills.Clear();
        string m = owner != null ? owner.GrantLoot(defs) : "G'alaba!";
        End(m);
    }

    // ---------- maydon yaratish ----------

    bool Generate(float dens)
    {
        int n = W * H;
        blocked = new bool[n];
        obstacleDef = new SceneryDef[n];
        cover = new int[n];
        obstacleSr = new SpriteRenderer[n];
        aim = null;
        aimCell = -1;
        decorDef = new SceneryDef[n];
        units.Clear();
        plX = W / 2;
        plY = 0;
        exitX = 0;
        exitY = H / 2;
        // in va yirik bazalarda chiqish o'yinchiga yaqin
        if (enc.boss || enc.id.StartsWith("mil_")) { exitX = Mathf.Max(0, plX - 3); exitY = 0; }

        for (int y = 0; y < H; y++)
        {
            for (int x = 0; x < W; x++)
            {
                if (Mathf.Abs(x - plX) <= 1 && Mathf.Abs(y - plY) <= 1) continue;
                if (x == exitX && y == exitY) continue;
                if (Random.value < dens)
                {
                    var s = SceneryDatabase.Random(biome, regionId, true, field);
                    if (s == null) continue;
                    blocked[y * W + x] = !s.walk;
                    cover[y * W + x] = s.cover;
                    obstacleDef[y * W + x] = s;
                }
            }
        }

        int[] pv;
        int[] d = Bfs(plX, plY, false, out pv);
        if (d[exitY * W + exitX] < 0) return false;

        int topStart = H - Mathf.Max(2, H / 3);
        var free = new List<int>();
        for (int y = topStart; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                int c = y * W + x;
                if (!blocked[c] && d[c] >= 0) free.Add(c);
            }
        for (int i = 0; i < free.Count; i++)
        {
            int j = Random.Range(i, free.Count);
            int t = free[i]; free[i] = free[j]; free[j] = t;
        }

        int needed = 0;
        foreach (var m in enc.members) needed += m.count;
        if (free.Count < needed) return false;

        int k = 0;
        for (int mi = 0; mi < enc.members.Count; mi++)
        {
            var mem = enc.members[mi];
            for (int i = 0; i < mem.count; i++)
            {
                int c = free[k++];
                units.Add(new BUnit
                {
                    def = mem.enemy,
                    hp = mem.enemy.hp,
                    shell = mem.enemy.shell,
                    shellMax = mem.enemy.shell,
                    x = c % W,
                    y = c / W,
                    boss = enc.boss && mi == 0
                });
            }
        }

        // bezaklar (o'tish mumkin, o'qni to'smaydi)
        float decor = Pick(decorDensity, biome, 0.05f);
        for (int c = 0; c < n; c++)
        {
            if (cover[c] > 0) continue;
            if (c == exitY * W + exitX) continue;
            if (Random.value < decor) decorDef[c] = SceneryDatabase.Random(biome, regionId, false, field);
        }
        return true;
    }

    // ---------- katak yordamchilari ----------

    bool In(int x, int y) { return x >= 0 && x < W && y >= 0 && y < H; }

    static int Cheb(int x0, int y0, int x1, int y1)
    {
        return Mathf.Max(Mathf.Abs(x1 - x0), Mathf.Abs(y1 - y0));
    }

    BUnit UnitAt(int x, int y)
    {
        foreach (var u in units)
            if (u.hp > 0f && u.x == x && u.y == y) return u;
        return null;
    }

    int AliveCount()
    {
        int n = 0;
        foreach (var u in units) if (u.hp > 0f) n++;
        return n;
    }

    bool Passable(int x, int y, bool unitsBlock)
    {
        if (!In(x, y)) return false;
        if (blocked[y * W + x]) return false;
        if (unitsBlock && UnitAt(x, y) != null) return false;
        if (unitsBlock && x == plX && y == plY) return false;
        if (unitsBlock && PetAt(x, y) != null) return false;
        return true;
    }

    // qiya yurish: ikki to'siq orasidan ham o'tsa bo'ladi (faqat borilayotgan katak bo'sh bo'lishi kerak)
    bool DiagonalOk(int cx, int cy, int dx, int dy)
    {
        return true;
    }

    // ---------- to'siqlar: o'qni to'xtatmaydi, tegish ehtimolini kamaytiradi ----------

    static double Dice() { return Random.value; }

    // o'q qaysi to'siqqa tegdi (-1: o'tib ketdi)
    int Stop(int x0, int y0, int x1, int y1) { return FireLine.Stop(y0 * W + x0, y1 * W + x1, W, cover, Dice); }

    int EnemyStop(BUnit u, int tx, int ty)
    {
        if (u.def.flying || u.def.explosive || u.def.range <= 1 || Cheb(u.x, u.y, tx, ty) <= 1) return -1;
        return Stop(u.x, u.y, tx, ty);
    }

    void BreakCell(int c, Vector3 from)
    {
        if (cover[c] <= 0) return;
        cover[c] = 0;
        blocked[c] = false;
        obstacleDef[c] = null;
        if (obstacleSr[c] != null) Destroy(obstacleSr[c].gameObject);
        obstacleSr[c] = null;
        BattleFx.Debris(CellPos(c % W, c / W), from);
    }

    void BreakAround(int cx, int cy)
    {
        for (int dy = -1; dy <= 1; dy++)
            for (int dx = -1; dx <= 1; dx++)
                if (In(cx + dx, cy + dy)) BreakCell((cy + dy) * W + cx + dx, CellPos(cx, cy));
    }

    // o'q to'siqqa urildi: pulemyot uni buzadi
    void WallHit(int c, Vector3 from, bool breaks)
    {
        if (breaks) BreakCell(c, from);
        else BattleFx.Ricochet(CellPos(c % W, c / W), from);
    }

    static bool Bursts(ItemDef w) { return WTag(w, "grenade") && WNum(w, "burn") <= 0f && !WTag(w, "flash"); }
    static bool Breaks(ItemDef w) { return Bursts(w) || WClass(w) == "mg"; }

    // hozir otiladigan qurol: o'qi yetmasa musht (null)
    ItemDef ReadyWeapon()
    {
        var w = SlotDef();
        return w != null && !string.IsNullOrEmpty(w.ammo) && (Inv == null || Inv.Count(w.ammo) < AmmoPerShot(w)) ? null : w;
    }

    int[] Bfs(int sx, int sy, bool unitsBlock, out int[] prevOut)
    {
        int n = W * H;
        var dist = new int[n];
        prevOut = new int[n];
        for (int i = 0; i < n; i++) { dist[i] = -1; prevOut[i] = -1; }

        var q = new Queue<int>();
        int s = sy * W + sx;
        dist[s] = 0;
        q.Enqueue(s);
        while (q.Count > 0)
        {
            int c = q.Dequeue();
            int cx = c % W, cy = c / W;
            for (int dy = -1; dy <= 1; dy++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (dx == 0 && dy == 0) continue;
                    int nx = cx + dx, ny = cy + dy;
                    if (!In(nx, ny)) continue;
                    int nIdx = ny * W + nx;
                    if (dist[nIdx] >= 0) continue;
                    if (!Passable(nx, ny, unitsBlock)) continue;
                    if (!DiagonalOk(cx, cy, dx, dy)) continue;
                    dist[nIdx] = dist[c] + 1;
                    prevOut[nIdx] = c;
                    q.Enqueue(nIdx);
                }
            }
        }
        return dist;
    }

    Vector3 CellPos(int x, int y)
    {
        return new Vector3(origin.x + (x - (W - 1) * 0.5f) * cellSize,
                           origin.y + (y - (H - 1) * 0.5f) * cellSize, 0f);
    }

    // qurol turi (class=auto / pistol / sniper) bo'yicha qobiliyat bonuslari
    void ApplyWeaponBonus(ItemDef w, ref float mn, ref float mx, ref int rng)
    {
        if (w == null) return;
        if (Inv != null && Inventory.MaxDur(w) > 0 && Inv.CurrentDur(w.id) == 0) { mn *= 0.5f; mx *= 0.5f; }   // buzilgan qurol
        if (string.IsNullOrEmpty(w.tags)) return;
        string cls = null;
        foreach (var t in w.tags.Split(';'))
        {
            string s = t.Trim();
            if (s.StartsWith("class=")) cls = s.Substring(6);
        }
        if (cls == null) return;
        float k = 1f + AbilityBonus.Get("dmg_" + cls) / 100f;
        mn *= k;
        mx *= k;
        rng += Mathf.RoundToInt(AbilityBonus.Get("range_" + cls));
    }

    // kuch sinashish uchun o'yinchining nusxasi: hozirgi qurollari, zirhi va qobiliyatlari bilan, sog'lig'i to'la
    public DFighter MakeFighter(EncounterSystem o)
    {
        if (!active) owner = o;
        var inv = Inv;
        var f = new DFighter
        {
            apMax = MaxAP,
            apReg = ApRegen,
            apStart = startAP + Mathf.RoundToInt(AbilityBonus.Get("ap_start")),
            move = Mathf.Max(1, moveRange + Mathf.RoundToInt(AbilityBonus.Get("move_range"))),
            max = Stats != null ? Stats.maxHealth : 100f,
            start = Stats != null ? Stats.health : 100f,
            dodge = AbilityBonus.Get("dodge"),
            acc = AbilityBonus.Get("accuracy"),
            safe = AbilityBonus.Get("friendly_safe") > 0f
        };
        DuelCore.ArmorFactor = armorFactor;
        DuelCore.BurnRounds = burnRounds;
        DuelCore.DoseDmg = poisonShotDmg;
        DuelCore.DoseRounds = poisonShotRounds;
        DuelCore.MaxSummoned = maxSummoned;
        DuelCore.FleeHp = fleeHp;
        if (inv != null)
        {
            float armor, suit;
            inv.BattleShield(out armor, out suit);
            f.shMax = armor + suit;
            f.suit = inv.ArmorId ?? "";
            for (int i = 0; i < Inventory.SlotCount; i++)
            {
                var d = inv.SlotItem(i);
                if (d == null) continue;
                string n, ammo;
                float mn, mx;
                int rng, cost;
                inv.GetSlotWeapon(i, out n, out mn, out mx, out rng, out cost, out ammo);
                ApplyWeaponBonus(d, ref mn, ref mx, ref rng);
                f.w.Add(new DWeapon
                {
                    id = d.id, name = d.name, cls = WClass(d) ?? "", mn = mn, mx = mx, rng = Mathf.Max(1, rng), cost = Mathf.Max(1, cost),
                    per = AmmoPerShot(d), useAmmo = !string.IsNullOrEmpty(ammo), gren = WTag(d, "grenade"), launch = WClass(d) == "launcher",
                    anti = d.antiArmor, flash = WTag(d, "flash"), burn = WNum(d, "burn"), bleed = WNum(d, "bleed"),
                    am = ammo ?? "", cut = WTag(d, "cut") || WTag(d, "chop"), heavy = ammo == "auto_ammo" || ammo == "rifle_ammo"
                });
                f.d.ammo.Add(string.IsNullOrEmpty(ammo) ? 0 : Mathf.Min(999, inv.Count(ammo)));
            }
        }
        if (inv != null) f.d.dose = Mathf.Min(999, inv.Count("poison_dose"));
        f.shMax += AbilityBonus.Get("shield");
        raidStart = f.d.Copy();
        f.w.Add(new DWeapon());     // musht doim bor
        f.d.ammo.Add(0);
        return f;
    }

    DDyn raidStart;         // guruh jangi boshidagi o'qlar

    // guruh jangi tugadi: o'q, zirh, qurol chidamliligi va sog'liq haqiqiy sarflanadi
    public string ApplyRaid(EncounterSystem o, DFighter f, HashSet<int> used, string source)
    {
        owner = o;
        var inv = Inv;
        var notes = new List<string>();
        if (inv != null && raidStart != null)
        {
            var done = new HashSet<string>();
            for (int i = 0; i < f.w.Count && i < raidStart.ammo.Count && i < f.d.ammo.Count; i++)
            {
                string am = f.w[i].am;
                if (string.IsNullOrEmpty(am) || !done.Add(am)) continue;
                int spent = Mathf.Min(inv.Count(am), raidStart.ammo[i] - f.d.ammo[i]);
                if (spent > 0) inv.Remove(am, spent);
            }
            int dose = Mathf.Min(inv.Count("poison_dose"), raidStart.dose - f.d.dose);
            if (dose > 0) inv.Remove("poison_dose", dose);

            // zarar avval zirhga, keyin kostyumga tushadi
            float armor, suit;
            inv.BattleShield(out armor, out suit);
            float lost = Mathf.Max(0f, f.shMax - f.d.sh), a = Mathf.Min(armor, lost), s = Mathf.Min(suit, lost - a);
            if (armor + suit > 0f)
            {
                string wear = inv.ApplyBattleResult(armor - a, suit - s, s > 0f);
                if (wear.Length > 0) notes.Add(wear);
            }
            foreach (int i in used)
            {
                if (i < 0 || i >= f.w.Count || f.w[i].id.Length == 0) continue;
                string b = inv.UseDurability(f.w[i].id);
                if (b != null) notes.Add(b);
            }
        }
        raidStart = null;
        var st = Stats;
        if (st != null && !st.IsDead)
        {
            float hurt = f.d.hp <= 0f ? st.health : Mathf.Max(0f, f.start - f.d.hp);
            if (hurt > 0f)
            {
                foreach (var x in EncounterDatabase.All) if (x.id == source) source = x.name;
                st.lastDamageSource = source;
                st.Damage(hurt);
            }
        }
        return string.Join("\n", notes.ToArray());
    }

    // bir otishda sarflanadigan o'q: qurolning ammoPer=N tegi (bo'lmasa 1) + medallar.
    // Kasr yuqoriga yaxlitlanadi: 1.5 -> 2, 2.25 -> 3
    public static int AmmoPerShot(ItemDef w)
    {
        if (w == null) return 1;
        float n = 1f;
        string cls = null;
        if (!string.IsNullOrEmpty(w.tags))
            foreach (var t in w.tags.Split(';'))
            {
                string s = t.Trim();
                if (s.StartsWith("ammoPer="))
                    float.TryParse(s.Substring(8), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out n);
                else if (s.StartsWith("class=")) cls = s.Substring(6);
            }
        if (cls != null)
        {
            n += AbilityBonus.Get("ammo_" + cls);
            n *= 1f + AbilityBonus.Get("ammo_mul_" + cls) / 100f;
        }
        return Mathf.Max(1, Mathf.CeilToInt(n - 0.001f));
    }

    static string WClass(ItemDef w)
    {
        if (w == null || string.IsNullOrEmpty(w.tags)) return null;
        foreach (var t in w.tags.Split(';'))
        {
            string s = t.Trim();
            if (s.StartsWith("class=")) return s.Substring(6);
        }
        return null;
    }

    // raqib zarbadan bo'yin tovladimi ("O'tkir ko'z" kamaytiradi)
    static bool EnemyDodges(BUnit t)
    {
        float ch = t.def.dodge - AbilityBonus.Get("accuracy");
        return ch > 0f && Random.value * 100f < ch;
    }

    // "Omadli": joni 2 dan ko'p bo'lsa, o'ldiradigan zarbadan keyin 1 jon qoladi (jangda bir marta)
    float LuckyClamp(float toHp, ref string note)
    {
        var st = Stats;
        if (st == null || luckyUsed || AbilityBonus.Get("lucky") <= 0f) return toHp;
        if (st.health >= 2f && toHp >= st.health)
        {
            luckyUsed = true;
            note += ". Omad kulib boqdi: 1 jon bilan qoldingiz!";
            return st.health - 1f;
        }
        return toHp;
    }

    // qurol uyalaridan shu turdagi, o'qi yetarli qurol (avtomatik o'qlar uchun)
    ItemDef SlotWeaponOfClass(string cls)
    {
        var inv = Inv;
        if (inv == null) return null;
        for (int i = 0; i < Inventory.SlotCount; i++)
        {
            var w = inv.SlotItem(i);
            if (w == null || WClass(w) != cls) continue;
            if (!string.IsNullOrEmpty(w.ammo) && inv.Count(w.ammo) < AmmoPerShot(w)) continue;
            return w;
        }
        return null;
    }

    bool AutoShotReach(ItemDef w, BUnit t)
    {
        if (w == null || t == null || t.hp <= 0f) return false;
        float mn = w.dmgMin, mx = w.dmgMax;
        int rng = Mathf.Max(1, w.range);
        ApplyWeaponBonus(w, ref mn, ref mx, ref rng);
        int d = Cheb(plX, plY, t.x, t.y);
        if (d > rng) return false;
        if (t.def.flying) return rng > 1;
        return true;
    }

    // "Qasos" va "Shoshmay tur": ochko sarflamaydigan avtomatik o'q (o'q sarflanadi)
    IEnumerator AutoShot(ItemDef w, BUnit t, string medal)
    {
        if (!string.IsNullOrEmpty(w.ammo) && Inv != null) Inv.Remove(w.ammo, AmmoPerShot(w));
        usedWeapons.Add(w.id);
        float mn = w.dmgMin, mx = w.dmgMax;
        int rng = Mathf.Max(1, w.range);
        ApplyWeaponBonus(w, ref mn, ref mx, ref rng);
        int wall = rng > 1 && !t.def.flying && Cheb(plX, plY, t.x, t.y) > 1 ? Stop(plX, plY, t.x, t.y) : -1;
        if (rng > 1) yield return BattleFx.Shot(playerTr.position, wall >= 0 ? CellPos(wall % W, wall / W) : t.tr.position, false);
        else yield return Lunge(playerTr, t.tr.position);
        if (wall >= 0)
        {
            WallHit(wall, playerTr.position, Breaks(w));
            msg = medal + ": o'q tegmadi";
            yield return new WaitForSeconds(0.3f);
            yield break;
        }
        if (EnemyDodges(t))
        {
            if (t.tr != null) BattleFx.Float(t.tr, "Chap berdi", BattleFx.MissColor);
            msg = medal + ": " + t.def.name + " o'qdan bo'yin tovladi";
            yield return new WaitForSeconds(0.3f);
            yield break;
        }
        float raw = Random.Range(mn, mx);
        if (t.def.armored && !w.antiArmor) raw *= armorFactor;
        bool immune = (t.def.antiArmorOnly && !w.antiArmor) || !CanHurt(t, w, w.ammo, false);
        float dmg = immune ? 0f : Mathf.Max(1f, Resist(t, raw - t.def.defense, false));
        if (immune && rng > 1) BattleFx.Ricochet(t.tr.position, playerTr.position);
        else HitUnit(t, dmg);
        if (dmg > 0f) BattleFx.Impact(t.tr.position, playerTr.position, BattleFx.KindOf(t.def));
        msg = string.Format("{0}: {1} {2} ga {3:0} zarar", medal);
        if (t.hp <= 0f)
        {
            t.hp = 0f;
            if (t.tr != null) t.tr.gameObject.SetActive(false);
            pendingKills.Add(t.def);
            msg += ". O'ldi";
        }
        yield return new WaitForSeconds(0.35f);
    }

    // ---------- qurol ----------

    void GetWeapon(out string name, out float mn, out float mx, out int rng, out int cost, out string ammo)
    {
        var inv = Inv;
        if (inv != null)
        {
            inv.GetSlotWeapon(selectedSlot, out name, out mn, out mx, out rng, out cost, out ammo);
            if (ammo == null || inv.Count(ammo) >= AmmoPerShot(inv.SlotItem(selectedSlot))) { ApplyWeaponBonus(inv.SlotItem(selectedSlot), ref mn, ref mx, ref rng); return; }
            name = "Musht (o'q yo'q)";
        }
        else
        {
            name = "Musht";
        }
        mn = 3f;
        mx = 5f;
        rng = 1;
        cost = 2;
        ammo = null;
    }

    bool CanPlayerHit(BUnit u, int rng)
    {
        int d = Cheb(plX, plY, u.x, u.y);
        if (d > rng) return false;
        if (u.def.flying) return rng > 1;   // uchayotganga faqat uzoq masofali qurol yetadi
        return true;
    }

    bool EnemyCanHit(BUnit u)
    {
        int rng = Mathf.Max(1, u.def.range);
        int d = Cheb(u.x, u.y, plX, plY);
        if (d > rng) return false;
        return true;
    }
    void UpdateHpBar(BUnit u)
    {
        if (u.hpFill == null || u.hpBg == null) return;
        bool sh = u.shell > 0f;
        float f = sh ? (u.shellMax > 0f ? Mathf.Clamp01(u.shell / u.shellMax) : 0f)
                     : (u.def.hp > 0f ? Mathf.Clamp01(u.hp / u.def.hp) : 0f);
        var sr = u.hpFill.GetComponent<SpriteRenderer>();
        if (sr != null) sr.color = sh ? new Color(0.55f, 0.72f, 0.88f, 1f) : new Color(0.9f, 0.2f, 0.2f, 1f);
        var s = u.hpFill.localScale;
        s.x = 0.76f * cellSize * f;
        u.hpFill.localScale = s;
        u.hpFill.position = u.hpBg.position + Vector3.left * (0.38f * cellSize * (1f - f));
    }

    // texnika: BTR — avtomat, miltiq, pulemyot o'qi va portlovchi; tank — faqat portlovchi
    bool CanHurt(BUnit t, ItemDef w, string ammo, bool grenade)
    {
        bool boom = grenade && WNum(w, "burn") <= 0f;   // molotov — olov, portlash emas
        if (t.def.bladeProof && !grenade && (WTag(w, "cut") || WTag(w, "chop"))) return false;   // kosaga tig' o'tmaydi
        if (t.def.tankArmor) return boom;
        if (t.def.vehicle) return boom || ammo == "auto_ammo" || ammo == "rifle_ammo";
        return true;
    }

    // qarshilik: resist — har qanday zarar % kamayadi; blast — portlovchidan qo'shimcha %
    static float Resist(BUnit t, float dmg, bool boom)
    {
        if (t.def.resist > 0f) dmg *= Mathf.Clamp01(1f - t.def.resist / 100f);
        if (boom && t.def.blast > 0f) dmg *= 1f + t.def.blast / 100f;
        return dmg;
    }

    // zarar avval qobiqqa, keyin jonga
    void HitUnit(BUnit u, float dmg) { HitUnit(u, dmg, BattleFx.DmgColor); }

    // zarar yozuvi raqib ustida chiqib, yuqoriga ko'tarilib yo'qoladi (rang — zarar turi)
    void HitUnit(BUnit u, float dmg, Color col)
    {
        if (u.tr != null) BattleFx.Float(u.tr, dmg > 0f ? "-" + Mathf.RoundToInt(dmg) : "0", dmg > 0f ? col : BattleFx.MissColor);
        if (u.shell > 0f)
        {
            float s = Mathf.Min(u.shell, dmg);
            u.shell -= s;
            dmg -= s;
        }
        u.hp -= dmg;
        UpdateHpBar(u);
    }

    // raqib zarbasi: oraliqdan tasodifiy, g'azab ko'paytmasi bilan
    float EnemyDamage(BUnit u)
    {
        var d = u.def;
        float raw = d.dmgMax > 0f ? Random.Range(d.dmgMin, d.dmgMax) : d.attack * Random.Range(0.8f, 1.2f);
        return Mathf.Max(1f, raw * u.rageMul);
    }

    List<int> FreeAround(int x, int y)
    {
        var res = new List<int>();
        for (int dy = -1; dy <= 1; dy++)
            for (int dx = -1; dx <= 1; dx++)
            {
                int nx = x + dx, ny = y + dy;
                if (dx == 0 && dy == 0) continue;
                if (!Passable(nx, ny, true)) continue;
                if (PetAt(nx, ny) != null) continue;
                if (nx == exitX && ny == exitY) continue;
                res.Add(ny * W + nx);
            }
        for (int i = 0; i < res.Count; i++) { int j = Random.Range(i, res.Count); int t = res[i]; res[i] = res[j]; res[j] = t; }
        return res;
    }

    // boss yordamchi chaqiradi: yonidagi bo'sh katakka; joy bo'lmasa, bir qadam yurib keyin chaqiradi
    IEnumerator Summon(BUnit boss)
    {
        var def = EncounterDatabase.GetEnemy(boss.def.summonId);
        if (def == null) yield break;
        int alive = 0;
        foreach (var o in units) if (o.summoned && o.hp > 0f) alive++;
        int n = Mathf.Min(boss.def.summonCount, maxSummoned - alive);
        if (n <= 0) yield break;

        var cells = FreeAround(boss.x, boss.y);
        if (cells.Count == 0)
        {
            for (int dy = -1; dy <= 1 && cells.Count == 0; dy++)
                for (int dx = -1; dx <= 1 && cells.Count == 0; dx++)
                {
                    int nx = boss.x + dx, ny = boss.y + dy;
                    if ((dx == 0 && dy == 0) || !Passable(nx, ny, true) || !DiagonalOk(boss.x, boss.y, dx, dy)) continue;
                    int ox = boss.x, oy = boss.y;
                    boss.x = nx;
                    boss.y = ny;
                    var c2 = FreeAround(nx, ny);
                    if (c2.Count > 0) { cells = c2; yield return StepTo(boss.tr, CellPos(nx, ny)); }
                    else { boss.x = ox; boss.y = oy; }
                }
        }

        int made = 0;
        for (int i = 0; i < cells.Count && made < n; i++)
        {
            var nu = new BUnit
            {
                def = def,
                hp = def.hp,
                shell = def.shell,
                shellMax = def.shell,
                x = cells[i] % W,
                y = cells[i] / W,
                summoned = true
            };
            units.Add(nu);
            BuildUnitVisual(nu);
            made++;
        }
        if (made > 0)
        {
            msg = boss.def.name + " yordamga chaqirdi: " + def.name + (made > 1 ? " x" + made : "");
            yield return new WaitForSeconds(0.5f);
        }
    }
    // u: raqib; null bo'lsa, (tx, ty) katakdagi to'siqqa otiladi
    IEnumerator TryAttack(BUnit u, int tx, int ty)
    {
        if (busy) yield break;
        string wName, ammo;
        float mn, mx;
        int rng, cost;
        GetWeapon(out wName, out mn, out mx, out rng, out cost, out ammo);
        var w = ammo != null && Inv != null && Inv.Count(ammo) >= AmmoPerShot(SlotDef()) ? SlotDef() : (ammo == null ? SlotDef() : null);
        int shotAmmo = AmmoPerShot(w);
        bool grenade = WTag(w, "grenade");

        int d = Cheb(plX, plY, tx, ty);
        if (d > rng) { msg = string.Format("Juda uzoq: {0} masofasi {1} katak", wName, rng); yield break; }
        if (u != null && u.def.flying && rng <= 1) { msg = "Uchayotgan nishonga yaqin qurol yetmaydi"; yield break; }
        if (u == null && !Breaks(w)) { msg = "Buni faqat pulemyot yoki portlovchi qurol buza oladi"; yield break; }
        if (ap < cost) { msg = string.Format("Ochko yetmaydi: zarba uchun {0} kerak", cost); yield break; }

        if (ammo != null && (Inv == null || Inv.Count(ammo) < shotAmmo || !Inv.Remove(ammo, shotAmmo)))
        {
            msg = shotAmmo > 1 ? string.Format("O'q yetmaydi: bir otishga {0} ta kerak", shotAmmo) : "O'q tugadi";
            yield break;
        }
        ap -= cost;
        if (w != null) usedWeapons.Add(w.id);

        // ko'rinish: o'q uchadi / granata otiladi / yaqin zarba
        busy = true;
        Vector3 shooterPos = playerTr.position;
        Vector3 aimPos = u != null ? u.tr.position : CellPos(tx, ty);
        int wall = u != null && !grenade && rng > 1 && d > 1 && !u.def.flying ? Stop(plX, plY, tx, ty) : -1;
        bool rocket = WClass(w) == "launcher";
        if (grenade && !rocket)
            yield return BattleFx.Throw(shooterPos, aimPos, IconDatabase.Item(w != null ? w.id : "grenade"));
        else if (rng > 1)
            yield return BattleFx.Shot(shooterPos, wall >= 0 ? CellPos(wall % W, wall / W) : aimPos, rocket);
        else
            yield return Lunge(playerTr, aimPos);
        if (grenade) BattleFx.Explode(aimPos, BlastCells(tx, ty), WNum(w, "burn") > 0f);
        busy = false;
        if (Bursts(w)) BreakAround(tx, ty);
        else if (u == null) BreakCell(ty * W + tx, shooterPos);
        if (wall >= 0) WallHit(wall, shooterPos, Breaks(w));

        // granata: nishon va uning atrofidagi 8 katak
        var targets = new List<BUnit>();
        if (grenade) { foreach (var o in units) if (o.hp > 0f && Cheb(o.x, o.y, tx, ty) <= 1) targets.Add(o); }
        else if (u != null && wall < 0) targets.Add(u);

        bool anti = Inv != null && Inv.SlotAntiArmor(selectedSlot);
        // zaharli o'q: inventarda zahar dozasi bo'lsa, o'qli qurolning har zarbasi 1 ta ishlatadi
        bool poisonShot = ammo != null && Inv != null && Inv.Count("poison_dose") > 0 && Inv.Remove("poison_dose", 1);
        float burn = WNum(w, "burn");
        float bleed = WNum(w, "bleed");
        float total = 0f;
        int killed = 0;
        int dodged = 0;
        foreach (var t in targets)
        {
            if (!grenade && EnemyDodges(t)) { dodged++; if (t.tr != null) BattleFx.Float(t.tr, "Chap berdi", BattleFx.MissColor); continue; }
            float raw = Random.Range(mn, mx);
            if (anti && (t.shell > 0f || t.def.armored)) raw *= 2f;   // zirhteshar: zirh bor paytda +100%
            else if (t.def.armored) raw *= armorFactor;
            bool immune = (t.def.antiArmorOnly && !anti) || !CanHurt(t, w, ammo, grenade);
            float dmg = immune ? 0f : Mathf.Max(1f, Resist(t, raw - t.def.defense, grenade && burn <= 0f));
            if (immune && !grenade && rng > 1) BattleFx.Ricochet(t.tr.position, shooterPos);    // qalqon yoki zirhdan qaytdi
            else HitUnit(t, dmg);
            if (dmg > 0f && t.tr != null) BattleFx.Impact(t.tr.position, grenade ? aimPos : shooterPos, BattleFx.KindOf(t.def));
            if (!immune && poisonShot) { t.poisonR = poisonShotRounds; t.poisonD = poisonShotDmg; }
            total += dmg;
            if (grenade && burn <= 0f && !t.boss) t.stun = Mathf.Max(t.stun, 1);   // Molotov faqat yondiradi; bosslar gangimaydi
            if (!immune && burn > 0f) { t.burn = burnRounds; t.burnDmg = burn; }
            if (!immune && bleed > 0f) { t.bleed = 2; t.bleedDmg = bleed; }
            if (t.hp <= 0f)
            {
                t.hp = 0f;
                if (t.tr != null) t.tr.gameObject.SetActive(false);
                killed++;
                pendingKills.Add(t.def);
            }
        }
        if (WTag(w, "flash")) blindRounds = Mathf.Max(blindRounds, Mathf.RoundToInt(WNum(w, "flash")));

        msg = targets.Count > 1
            ? string.Format("{0}: {1} ta nishonga jami {2:0} zarar", wName, targets.Count, total)
            : wall >= 0 ? wName + ": o'q tegmadi"
            : targets.Count == 0 ? wName + ": to'siq buzildi"
            : string.Format("{0}: {1} ga {2:0} zarar", wName, targets[0].def.name, total);
        if (u != null && wall < 0)
        {
            if (u.def.armored && !anti) msg += " (zirh! zirhteshar qurol kerak)";
            if (u.def.antiArmorOnly && !anti) msg += " (faqat zirhteshar qurol o'tadi!)";
            if (!CanHurt(u, w, ammo, grenade))
                msg += u.def.bladeProof ? " (kosasiga tig' o'tmaydi!)" : u.def.tankArmor ? " (tankka faqat portlovchi o'tadi!)" : " (zirhli texnika: bu qurol o'tmaydi!)";
        }
        if (poisonShot) msg += " (zaharli o'q)";
        if (burn > 0f && targets.Count > 0) msg += ", yonmoqda";
        if (bleed > 0f && targets.Count > 0) msg += ", qon ketmoqda";
        if (blindRounds > 0 && WTag(w, "flash")) msg += ", raqiblar ko'r bo'ldi";
        if (killed > 0) msg += ". O'ldi: " + killed;
        if (dodged > 0) msg = wName + ": " + u.def.name + " bo'yin tovladi, o'q tegmadi";

        // portlash o'zingizga va hayvonchalarga ham tegadi ("Bizniki bu bizniki" bo'lmasa)
        if (grenade && AbilityBonus.Get("friendly_safe") <= 0f)
        {
            foreach (var bp in pets)
            {
                if (bp.ally || bp.hp <= 0f || Cheb(bp.x, bp.y, tx, ty) > 1) continue;
                float pd = Random.Range(mn, mx);
                bp.hp -= pd;
                UpdatePetBar(bp);
                BattleFx.Impact(bp.tr.position, aimPos, BattleFx.HitKind.Blood);
                if (WNum(w, "burn") <= 0f) bp.stun = Mathf.Max(bp.stun, 1);
                msg += ". " + bp.p.Name + " ham jarohatlandi: -" + Mathf.RoundToInt(pd);
                if (bp.hp <= 0f) { bp.hp = 0f; bp.tr.gameObject.SetActive(false); msg += ", yiqildi"; }
            }
            if (Cheb(plX, plY, tx, ty) <= 1)
            {
                float sd = Random.Range(mn, mx);
                string note = "";
                float toHp = LuckyClamp(AbsorbShield(sd), ref note);
                var sst = Stats;
                if (sst != null && toHp > 0f) { sst.lastDamageSource = wName; sst.Damage(toHp); }
                BattleFx.Impact(playerTr.position, aimPos, BattleFx.HitKind.Blood);
                msg += ". Portlash sizga ham tegdi: -" + Mathf.RoundToInt(sd) + note;
                if (sst != null && sst.IsDead) { End("Siz halok bo'ldingiz"); yield break; }
            }
        }

        if (AliveCount() == 0)
        {
            Victory();
            yield break;
        }
        RefreshReach();
    }

    // portlash kataklari: markaz va atrofidagi 8 katak (maydon ichidagilari)
    List<Vector3> BlastCells(int cx, int cy)
    {
        var list = new List<Vector3>();
        for (int dy = -1; dy <= 1; dy++)
            for (int dx = -1; dx <= 1; dx++)
                if (In(cx + dx, cy + dy)) list.Add(CellPos(cx + dx, cy + dy));
        return list;
    }

    // ---------- ko'rinish ----------

    void EnsureSprites()
    {
        if (squareSprite == null)
        {
            var t = new Texture2D(8, 8, TextureFormat.RGBA32, false);
            var pix = new Color32[64];
            for (int i = 0; i < 64; i++) pix[i] = new Color32(255, 255, 255, 255);
            t.SetPixels32(pix);
            t.Apply();
            squareSprite = Sprite.Create(t, new Rect(0, 0, 8, 8), new Vector2(0.5f, 0.5f), 8);
        }
        if (circleSprite == null)
        {
            int s = 64;
            var t = new Texture2D(s, s, TextureFormat.RGBA32, false);
            t.filterMode = FilterMode.Bilinear;
            var pix = new Color32[s * s];
            float c = (s - 1) * 0.5f;
            for (int y = 0; y < s; y++)
                for (int x = 0; x < s; x++)
                {
                    float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c)) / (s * 0.5f);
                    float a = Mathf.Clamp01((1f - d) * 10f);
                    pix[y * s + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
                }
            t.SetPixels32(pix);
            t.Apply();
            circleSprite = Sprite.Create(t, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), s);
        }
    }

    GameObject MakeSprite(string n, Sprite sp, Color col, Vector3 pos, float scale, int order, Transform parent)
    {
        var go = new GameObject(n);
        go.transform.SetParent(parent, false);
        go.transform.position = pos;
        go.transform.localScale = Vector3.one * scale * cellSize;
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = sp;
        sr.color = col;
        sr.sortingOrder = order;
        if (spriteMaterial != null) sr.sharedMaterial = spriteMaterial;
        return go;
    }

    // to'siq yoki bezak: rasmi bo'lsa rasm, bo'lmasa avvalgi shakl
    SpriteRenderer MakeScenery(SceneryDef s, Vector3 pos, int order)
    {
        bool obstacle = order >= 23;
        var sp = IconDatabase.Load("Icons/scn_" + s.id);
        if (sp != null)
        {
            var go = new GameObject(s.name);
            go.transform.SetParent(root.transform, false);
            go.transform.position = pos;
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sp;
            sr.sortingOrder = order;
            // bezaklar xira chizma kabi, to'siqlar aniq
            sr.color = obstacle || s.field[0] + s.field[1] > 0f ? Color.white : new Color(0.55f, 0.45f, 0.32f, 0.55f);
            var b = sp.bounds.size;
            float size = (obstacle ? 1.05f : 0.8f) * cellSize * Mathf.Max(0.6f, s.scale);
            go.transform.localScale = Vector3.one * (size / Mathf.Max(b.x, b.y, 1e-4f));
            return sr;
        }
        bool round = s.shape == "round";
        var g = MakeSprite(s.name, round ? circleSprite : squareSprite, s.color, pos, s.scale, order, root.transform);
        if (s.shape == "tall")
            g.transform.localScale = new Vector3(0.45f * s.scale * cellSize,
                                                 Mathf.Min(0.95f, s.scale * 1.4f) * cellSize, 1f);
        return g.GetComponent<SpriteRenderer>();
    }

    Transform MakeToken(string n, Vector3 pos, Color ring, Color fill, float size)
    {
        var holder = new GameObject(n);
        holder.transform.SetParent(root.transform, false);
        holder.transform.position = pos;
        MakeSprite("ring", circleSprite, ring, pos, 0.85f * size, 24, holder.transform);
        MakeSprite("fill", circleSprite, fill, pos, 0.62f * size, 25, holder.transform);
        return holder.transform;
    }

    void BuildVisuals()
    {
        root = new GameObject("Battle");
        BattleFx.Setup(root.transform, cam, cellSize);
        Color g = GroundColors[biome];
        Sprite fieldSp = field == 2 ? IconDatabase.Load("Icons/battle_bg_swamp_rad") : null;
        if (field > 0 && fieldSp == null) fieldSp = IconDatabase.Load("Icons/battle_bg_swamp");
        var groundSp = fieldSp ?? IconDatabase.Load("Icons/battle_bg_" + BiomeKeys[biome]) ?? IconDatabase.Load("Icons/battle_bg");
        if (groundSp != null)
        {
            // qog'ozga chizilgan yer: kataklar ko'rinmaydi
            var ground = new GameObject("ground");
            ground.transform.SetParent(root.transform, false);
            ground.transform.position = new Vector3(origin.x, origin.y, 0f);
            var gsr = ground.AddComponent<SpriteRenderer>();
            gsr.sprite = groundSp;
            gsr.sortingOrder = 19;
            groundTr = ground.transform;
            var gb = groundSp.bounds.size;
            ground.transform.localScale = new Vector3((W * cellSize + 0.6f) / Mathf.Max(gb.x, 1e-4f),
                                                      (H * cellSize + 0.6f) / Mathf.Max(gb.y, 1e-4f), 1f);
        }
        else
        {
            var bg = MakeSprite("bg", squareSprite, new Color(g.r * 0.55f, g.g * 0.55f, g.b * 0.55f, 1f),
                                new Vector3(origin.x, origin.y, 0f), 1f, 19, root.transform);
            bg.transform.localScale = new Vector3(W * cellSize + 0.2f, H * cellSize + 0.2f, 1f);
        }

        for (int y = 0; y < H; y++)
        {
            for (int x = 0; x < W; x++)
            {
                if (groundSp == null)
                {
                    float v = ((x + y) % 2 == 0) ? 1f : 0.94f;
                    MakeSprite("cell", squareSprite, new Color(g.r * v, g.g * v, g.b * v, 1f),
                               CellPos(x, y), 0.95f, 20, root.transform);
                }
                int c = y * W + x;
                if (decorDef[c] != null) MakeScenery(decorDef[c], CellPos(x, y), 21);
                if (obstacleDef[c] != null) obstacleSr[c] = MakeScenery(obstacleDef[c], CellPos(x, y), 23);
            }
        }

        // chiqish: eshik belgisi
        var exitSp = IconDatabase.Load("Icons/ui_icon_arrow");
        if (exitSp != null)
        {
            var ex = new GameObject("exit");
            ex.transform.SetParent(root.transform, false);
            ex.transform.position = CellPos(exitX, exitY);
            var esr = ex.AddComponent<SpriteRenderer>();
            esr.sprite = exitSp;
            esr.sortingOrder = 22;
            esr.color = new Color(0.45f, 0.3f, 0.15f, 1f);   // qog'oz fonda ko'rinishi uchun to'q jigarrang
            esr.flipX = exitX < W / 2;                         // maydondan tashqariga qaraydi
            var eb = exitSp.bounds.size;
            ex.transform.localScale = Vector3.one * (0.9f * cellSize / Mathf.Max(eb.x, eb.y, 1e-4f));
            MakeSprite("exitGlow", squareSprite, new Color(0.95f, 0.78f, 0.3f, 0.35f), CellPos(exitX, exitY), 0.95f, 21, root.transform);
        }
        else
        {
            MakeSprite("exit", squareSprite, new Color(0.95f, 0.78f, 0.2f, 1f),
                       CellPos(exitX, exitY), 0.95f, 21, root.transform);
        }

        var pSprite = PlayerAvatar.SpriteFor(Inv);
        if (pSprite != null)
        {
            var holder = new GameObject("Player");
            holder.transform.SetParent(root.transform, false);
            holder.transform.position = CellPos(plX, plY);
            var psh = MakeSprite("shadow", circleSprite, new Color(0f, 0f, 0f, 0.35f),
                                 CellPos(plX, plY) + new Vector3(0f, -0.38f * cellSize, 0f), 1f, 24, holder.transform);
            psh.transform.localScale = new Vector3(0.6f, 0.22f, 1f) * cellSize;
            var pimg = new GameObject("img");
            pimg.transform.SetParent(holder.transform, false);
            pimg.transform.position = CellPos(plX, plY);
            playerImg = pimg.AddComponent<SpriteRenderer>();
            playerImg.sprite = pSprite;
            playerImg.sortingOrder = 25;
            var pb = pSprite.bounds.size;
            pimg.transform.localScale = Vector3.one * (1.05f * cellSize / Mathf.Max(pb.x, pb.y, 1e-4f));
            playerMotion = UnitMotion.Add(playerImg, UnitMotion.Kind.Human, cellSize, false);
            playerTr = holder.transform;
        }
        else
        {
            playerTr = MakeToken("Player", CellPos(plX, plY),
                                 Color.white, new Color(0.9f, 0.24f, 0.2f), 1f);
        }

        foreach (var b in pets)
        {
            var sp = b.ally ? IconDatabase.Load("Icons/" + AllyIcon) : (pet != null ? pet.Portrait(b.p) : null);
            if (sp != null)
            {
                var holder = new GameObject(b.ally ? "Ally" : "Pet_" + b.p.def.type);
                holder.transform.SetParent(root.transform, false);
                holder.transform.position = CellPos(b.x, b.y);
                var img = new GameObject("img");
                img.transform.SetParent(holder.transform, false);
                img.transform.position = CellPos(b.x, b.y);
                var isr = img.AddComponent<SpriteRenderer>();
                isr.sprite = sp;
                isr.sortingOrder = 25;
                var sb = sp.bounds.size;
                img.transform.localScale = Vector3.one * (0.95f * cellSize / Mathf.Max(sb.x, sb.y, 1e-4f));
                UnitMotion.Add(isr, b.ally ? UnitMotion.Kind.Human : UnitMotion.Kind.Walk, cellSize, !b.ally);
                b.tr = holder.transform;
            }
            else if (b.ally) b.tr = MakeToken("Ally", CellPos(b.x, b.y), new Color(0.4f, 0.75f, 0.4f), new Color(0.2f, 0.35f, 0.2f), 1f);
            else b.tr = MakeToken("Pet", CellPos(b.x, b.y), new Color(0.85f, 0.65f, 0.3f), new Color(0.45f, 0.3f, 0.15f), 0.9f);
            if (b.ally) continue;   // Sashaning jon chizig'i yo'q
            Vector3 bp = CellPos(b.x, b.y) + new Vector3(0f, 0.46f * cellSize, 0f);
            var pbg = MakeSprite("hpBg", squareSprite, new Color(0f, 0f, 0f, 0.8f), bp, 1f, 26, b.tr);
            pbg.transform.localScale = new Vector3(0.8f * cellSize, 0.11f * cellSize, 1f);
            var pf = MakeSprite("hpFill", squareSprite, new Color(0.35f, 0.8f, 0.35f, 1f), bp, 1f, 27, b.tr);
            pf.transform.localScale = new Vector3(0.76f * cellSize, 0.07f * cellSize, 1f);
            b.hpBg = pbg.transform;
            b.hpFill = pf.transform;
            UpdatePetBar(b);
        }

        foreach (var u in units) BuildUnitVisual(u);
    }

    void BuildUnitVisual(BUnit u)
    {
        {
            Color ring = u.boss ? new Color(0.6f, 0.2f, 0.8f)
               : u.def.flying ? new Color(0.4f, 0.75f, 1f)
               : u.def.armored ? new Color(0.6f, 0.62f, 0.66f)
               : new Color(0.7f, 0.1f, 0.1f);
            var portrait = IconDatabase.Load("Icons/enemy_" + (string.IsNullOrEmpty(u.def.icon) ? u.def.id : u.def.icon));
            if (portrait != null)
            {
                // rasm: ostida och halqa (rangi turini bildiradi), ustida dushmanning o'zi
                var holder = new GameObject(u.def.name);
                holder.transform.SetParent(root.transform, false);
                holder.transform.position = CellPos(u.x, u.y);
                float bs = u.boss ? 1.25f : 1f;
                var img = new GameObject("img");
                img.transform.SetParent(holder.transform, false);
                img.transform.position = CellPos(u.x, u.y);
                var sr = img.AddComponent<SpriteRenderer>();
                sr.sprite = portrait;
                sr.sortingOrder = 25;
                float size = (u.boss ? 1.45f : 1.15f) * cellSize;
                var b = portrait.bounds.size;
                img.transform.localScale = Vector3.one * (size / Mathf.Max(b.x, b.y, 1e-4f));
                u.img = sr;
                u.motion = UnitMotion.Add(sr, UnitMotion.KindOf(u.def), cellSize, UnitMotion.FacesLeft(u.def));
                if (UnitMotion.KindOf(u.def) == UnitMotion.Kind.Fly)
                {
                    // uchuvchining yerdagi soyasi
                    var fsh = MakeSprite("shadow", circleSprite, new Color(0f, 0f, 0f, 0.28f),
                                         CellPos(u.x, u.y) + new Vector3(0f, -0.44f * cellSize, 0f), 1f, 24, holder.transform);
                    fsh.transform.localScale = new Vector3(0.5f, 0.14f, 1f) * cellSize * bs;
                }
                u.tr = holder.transform;
            }
            else
            {
                u.tr = MakeToken(u.def.name, CellPos(u.x, u.y), ring,
                                 new Color(0.2f, 0.12f, 0.1f), u.boss ? 1.15f : 1f);
            }
            Vector3 barPos = CellPos(u.x, u.y) + new Vector3(0f, 0.46f * cellSize, 0f);
            var barBg = MakeSprite("hpBg", squareSprite, new Color(0f, 0f, 0f, 0.8f), barPos, 1f, 26, u.tr);
            barBg.transform.localScale = new Vector3(0.8f * cellSize, 0.11f * cellSize, 1f);
            var fill = MakeSprite("hpFill", squareSprite, new Color(0.9f, 0.2f, 0.2f, 1f), barPos, 1f, 27, u.tr);
            fill.transform.localScale = new Vector3(0.76f * cellSize, 0.07f * cellSize, 1f);
            u.hpBg = barBg.transform;
            u.hpFill = fill.transform;
            UpdateHpBar(u);
        }
    }

    void PlaceHighlight(int idx, Vector3 pos, Color col)
    {
        GameObject h;
        if (idx < highlights.Count) h = highlights[idx];
        else
        {
            h = MakeSprite("highlight", squareSprite, col, Vector3.zero, 0.95f, 22, root.transform);
            highlights.Add(h);
        }
        h.transform.position = pos;
        h.GetComponent<SpriteRenderer>().color = col;
        h.SetActive(true);
    }

    void ShowReach()
    {
        aimMark.Hide();
        if (petPhase) { ShowPetReach(); return; }
        int idx = 0;
        if (playerTurn && !busy)
        {
            for (int c = 0; c < W * H; c++)
            {
                if (reach[c] <= 0 || reach[c] > MoveRange || ap < MoveCost()) continue;
                PlaceHighlight(idx++, CellPos(c % W, c / W), freeMoveUsed ? PaidMoveColor : MoveColor);
            }

            string wn, am;
            float mn, mx;
            int rng, cost;
            GetWeapon(out wn, out mn, out mx, out rng, out cost, out am);
            if (ap >= cost)
            {
                foreach (var u in units)
                    if (u.hp > 0f && CanPlayerHit(u, rng))
                        PlaceHighlight(idx++, CellPos(u.x, u.y), u == aim ? AimColor : HitColor);
            }
            ShowAim(ref idx, rng);
        }
        for (int i = idx; i < highlights.Count; i++) highlights[i].SetActive(false);
    }

    // nishonga olingan raqib: ustida tegish foizi, o'q yo'lidagi to'siqlar qizil
    void ShowAim(ref int idx, int rng)
    {
        if (aim != null && (aim.hp <= 0f || aim.escaped)) aim = null;
        if (aimCell >= 0 && (!blocked[aimCell] || !Breaks(ReadyWeapon()) || Cheb(plX, plY, aimCell % W, aimCell / W) > rng)) aimCell = -1;
        if (aimCell >= 0) { PlaceHighlight(idx++, CellPos(aimCell % W, aimCell / W), AimColor); return; }
        if (aim == null) return;
        int d = Cheb(plX, plY, aim.x, aim.y);
        var red = new List<SpriteRenderer>();
        int pct = -1;
        if (d <= rng && !(aim.def.flying && rng <= 1))
        {
            bool gren = WTag(ReadyWeapon(), "grenade");
            double p = 1.0;
            if (!gren && rng > 1 && d > 1 && !aim.def.flying)
            {
                int a = plY * W + plX, b = aim.y * W + aim.x;
                p = FireLine.Pass(a, b, W, cover);
                foreach (int c in FireLine.Covers(a, b, W, cover))
                {
                    PlaceHighlight(idx++, CellPos(c % W, c / W), AimColor);
                    red.Add(obstacleSr[c]);
                }
            }
            if (!gren) p *= 1.0 - Mathf.Clamp(aim.def.dodge - AbilityBonus.Get("accuracy"), 0f, 100f) / 100.0;
            pct = Mathf.RoundToInt((float)p * 100f);
        }
        aimMark.Show(root != null ? root.transform : null, CellPos(aim.x, aim.y), cellSize, pct, red);
    }

    void HideReach()
    {
        aimMark.Hide();
        foreach (var h in highlights) if (h != null) h.SetActive(false);
    }

    // ---------- kamera ----------

    [Header("Jang ekrani")]
    public float sideFrac = 0.24f;   // chap va o'ng panellar ekranning qancha qismini egallaydi
    [HideInInspector] public Rect viewRect;   // jang maydoni ko'rinadigan deraza (BattleHud o'rnatadi)

    public void SetViewport(Rect r)
    {
        viewRect = r;
        if (active && cam != null) FitCamera();
    }

    Rect savedRect;
    Color savedBg;
    bool savedCtrlEnabled = true;

    void SaveCamera()
    {
        savedCamPos = cam.transform.position;
        savedSize = cam.orthographicSize;
        savedRect = cam.rect;
        savedBg = cam.backgroundColor;
        if (camCtrl != null)
        {
            savedMin = camCtrl.worldMin;
            savedMax = camCtrl.worldMax;
            savedMinSize = camCtrl.minSize;
            savedMaxSize = camCtrl.maxSize;
            savedCtrlEnabled = camCtrl.enabled;
        }
    }

    void FitCamera()
    {
        cam.rect = viewRect.width > 0f ? viewRect : new Rect(sideFrac, 0f, 1f - 2f * sideFrac, 1f);
        cam.backgroundColor = groundTint * 0.8f;
        float aspect = cam.pixelHeight > 0 ? (float)cam.pixelWidth / cam.pixelHeight : 1f;
        float size = Mathf.Max(H * 0.52f, W * 0.52f / Mathf.Max(0.1f, aspect)) * cellSize;
        cam.transform.position = new Vector3(origin.x, origin.y, savedCamPos.z);
        cam.orthographicSize = size;
        if (camCtrl != null) camCtrl.enabled = false;   // jangda kamera qimirlamaydi
                                                        // fon rasmi kamera ko'radigan butun derazani qoplaydi (chetlarda bo'sh joy qolmaydi)
        if (groundTr != null)
        {
            var gsr = groundTr.GetComponent<SpriteRenderer>();
            var gb = gsr.sprite.bounds.size;
            float viewH = cam.orthographicSize * 2f;
            float viewW = viewH * cam.aspect;
            float k = Mathf.Max(viewW / Mathf.Max(gb.x, 1e-4f), viewH / Mathf.Max(gb.y, 1e-4f)) * 1.02f;
            groundTr.localScale = new Vector3(k, k, 1f);
        }
    }

    void RestoreCamera()
    {
        if (cam == null) return;
        cam.rect = savedRect;
        cam.backgroundColor = savedBg;
        cam.transform.position = savedCamPos;
        cam.orthographicSize = savedSize;
        if (camCtrl != null)
        {
            camCtrl.worldMin = savedMin;
            camCtrl.worldMax = savedMax;
            camCtrl.minSize = savedMinSize;
            camCtrl.maxSize = savedMaxSize;
            camCtrl.enabled = savedCtrlEnabled;
        }
    }

    // ---------- navbatlar ----------

    void StartPlayerTurn()
    {
        // jang boshida startAP (+ "Tayyorgarlik"), keyin har raundda tiklanadi; maksimaldan oshgani olib tashlanadi
        ap = firstTurn ? Mathf.Min(MaxAP, startAP + Mathf.RoundToInt(AbilityBonus.Get("ap_start")))
                       : Mathf.Min(MaxAP, ap + ApRegen);
        firstTurn = false;
        revengeUsed = false;
        overwatchUsed = false;
        freeMoveUsed = false;
        playerTurn = true;
        petPhase = false;
        cur = null;
        foreach (var b in pets) { b.moved = false; b.attacked = false; }
        RefreshReach();
    }

    void RefreshReach()
    {
        reach = Bfs(plX, plY, true, out prev);
        ShowReach();
    }

    public void EndTurn()
    {
        if (busy || !playerTurn) return;
        // o'yinchidan keyin har bir hayvoncha navbat bilan yuradi
        var next = NextPet(petPhase ? cur : null);
        if (next != null)
        {
            petPhase = true;
            cur = next;
            cur.moved = false;
            cur.attacked = false;
            RefreshPetReach();
            msg = cur.p.Name + " navbati: bir marta yuring va yonidagi dushmanga bir marta hujum qiling";
            return;
        }
        petPhase = false;
        cur = null;
        foreach (var b in pets) if (!b.ally && b.stun > 0) b.stun--;   // gangigan hayvoncha shu navbatni o'tkazdi
        playerTurn = false;
        HideReach();
        StartCoroutine(EnemyTurn());
    }

    int DistOf(int[] d, BUnit u)
    {
        int v = d[u.y * W + u.x];
        return v < 0 ? int.MaxValue : v;
    }

    [Header("Raqiblar aqli")]
    [Range(0f, 1f)] public float fleeHp = 0.35f;   // qochuvchining sog'lig'i shundan kam bo'lsa qochadi

    // Sasha: eng yaqin raqibga yaqinlashib avtomatdan otadi
    IEnumerator AllyTurn()
    {
        BPet a = null;
        foreach (var b in pets) if (b.ally && b.hp > 0f) { a = b; break; }
        if (a == null) yield break;
        if (a.stun > 0)
        {
            a.stun--;
            msg = AllyName + " o'ziga kela olmayapti";
            yield return new WaitForSeconds(0.4f);
            yield break;
        }
        BUnit target = null;
        int bd = int.MaxValue;
        foreach (var u in units)
        {
            if (u.hp <= 0f || u.escaped) continue;
            int d = Cheb(a.x, a.y, u.x, u.y);
            if (d < bd) { bd = d; target = u; }
        }
        if (target == null) yield break;
        if (!AllyCanShoot(a, target))
        {
            int[] prev;
            var reach = Bfs(a.x, a.y, true, out prev);
            int best = -1, bestScore = int.MaxValue;
            for (int c = 0; c < W * H; c++)
            {
                if (reach[c] <= 0 || reach[c] > allyMove) continue;
                int cx = c % W, cy = c / W;
                if ((cx == exitX && cy == exitY) || (cx == plX && cy == plY) || UnitAt(cx, cy) != null || PetAt(cx, cy) != null) continue;
                int d = Cheb(cx, cy, target.x, target.y);
                bool shot = d <= allyRange;
                int score = (shot ? 0 : 1000) + d * 10 + reach[c];
                if (score < bestScore) { bestScore = score; best = c; }
            }
            if (best >= 0)
            {
                var path = new List<int>();
                int start = a.y * W + a.x;
                for (int k = best; k != start && k >= 0; k = prev[k]) path.Add(k);
                path.Reverse();
                foreach (int c in path)
                {
                    a.x = c % W;
                    a.y = c / W;
                    yield return StepTo(a.tr, CellPos(a.x, a.y));
                }
            }
        }
        if (!AllyCanShoot(a, target)) yield break;
        bool farShot = Cheb(a.x, a.y, target.x, target.y) > 1;
        int wall = farShot && !target.def.flying ? Stop(a.x, a.y, target.x, target.y) : -1;
        if (farShot) yield return BattleFx.Shot(a.tr.position, wall >= 0 ? CellPos(wall % W, wall / W) : target.tr.position, false);
        else yield return Lunge(a.tr, target.tr.position);
        if (wall >= 0)
        {
            WallHit(wall, a.tr.position, false);
            msg = AllyName + ": o'q tegmadi";
            yield return new WaitForSeconds(0.35f);
            yield break;
        }
        float raw = Random.Range(allyDmgMin, allyDmgMax);
        if (target.def.armored) raw *= armorFactor;
        float dmg = target.def.antiArmorOnly ? 0f : Mathf.Max(1f, Resist(target, raw - target.def.defense, false));
        if (dmg <= 0f && farShot) BattleFx.Ricochet(target.tr.position, a.tr.position);
        else HitUnit(target, dmg);
        if (dmg > 0f) BattleFx.Impact(target.tr.position, a.tr.position, BattleFx.KindOf(target.def));
        msg = string.Format("{0}: {1} ga {2:0} zarar", AllyName, target.def.name, dmg);
        if (target.hp <= 0f)
        {
            target.hp = 0f;
            if (target.tr != null) target.tr.gameObject.SetActive(false);
            pendingKills.Add(target.def);
            msg += ". O'ldi";
        }
        yield return new WaitForSeconds(0.35f);
    }

    bool AllyCanShoot(BPet a, BUnit t)
    {
        if (t == null || t.hp <= 0f) return false;
        int d = Cheb(a.x, a.y, t.x, t.y);
        if (d > allyRange) return false;
        return true;
    }

    IEnumerator EnemyTurn()
    {
        busy = true;
        if (AllyActive)
        {
            yield return AllyTurn();
            if (AliveCount() == 0) { busy = false; Victory(); yield break; }
        }
        msg = "Dushmanlar navbati...";
        if (crippled > 0) crippled--;   // o'yinchining bitta navbati o'tdi
        float totalDamage = 0f;
        int[] dummy;
        int[] distP = Bfs(plX, plY, false, out dummy);
        var claimed = new HashSet<int>();   // o'rab oluvchilar egallagan kataklar

        var order = new List<BUnit>();
        foreach (var u in units) if (u.hp > 0f) order.Add(u);
        order.Sort((a, b) => DistOf(distP, a).CompareTo(DistOf(distP, b)));

        foreach (var u in order)
        {
            if (u.hp <= 0f) continue;
            if (u.burn > 0)
            {
                u.burn--;
                HitUnit(u, u.burnDmg, BattleFx.BurnColor);
                msg = u.def.name + " yonmoqda: -" + Mathf.RoundToInt(u.burnDmg);
                if (u.hp <= 0f)
                {
                    u.hp = 0f;
                    if (u.tr != null) u.tr.gameObject.SetActive(false);
                    pendingKills.Add(u.def);
                    continue;
                }
                yield return new WaitForSeconds(0.25f);
            }
            if (u.poisonR > 0)
            {
                u.poisonR--;
                HitUnit(u, u.poisonD, BattleFx.PoisonColor);
                msg = u.def.name + " zaharlangan: -" + Mathf.RoundToInt(u.poisonD);
                if (u.hp <= 0f)
                {
                    u.hp = 0f;
                    if (u.tr != null) u.tr.gameObject.SetActive(false);
                    pendingKills.Add(u.def);
                    continue;
                }
                yield return new WaitForSeconds(0.25f);
            }
            if (u.bleed > 0)
            {
                u.bleed--;
                HitUnit(u, u.bleedDmg, BattleFx.BleedColor);
                msg = u.def.name + " qon yo'qotmoqda: -" + Mathf.RoundToInt(u.bleedDmg);
                if (u.hp <= 0f)
                {
                    u.hp = 0f;
                    if (u.tr != null) u.tr.gameObject.SetActive(false);
                    pendingKills.Add(u.def);
                    continue;
                }
                yield return new WaitForSeconds(0.25f);
            }
            if (u.stun > 0)
            {
                u.stun--;
                msg = u.def.name + " o'ziga kela olmayapti";
                continue;
            }
            // arvoh: o'yinchi navbatidan keyin g'oyib bo'ladi
            if (u.def.ghost)
            {
                u.escaped = true;
                u.hp = 0f;
                if (u.tr != null) u.tr.gameObject.SetActive(false);
                msg = u.def.name + " g'oyib bo'ldi";
                yield return new WaitForSeconds(0.4f);
                continue;
            }
            u.turns++;
            // g'azab: ikkinchi navbatdan boshlab har raund zarar % ga oshadi
            if (u.def.ragePct > 0f && u.turns > 1 && u.turns - 1 <= u.def.rageRounds)
                u.rageMul *= 1f + u.def.ragePct / 100f;
            // boss: har N navbatda o'z oilasidan yordamchi chaqiradi
            if (u.def.summonEvery > 0 && u.turns % u.def.summonEvery == 0)
                yield return Summon(u);

            // qochuvchi (tulki): sog'lig'i kam bo'lsa, chetga yugurib qochadi
            if (u.def.flee && u.hp <= u.def.hp * fleeHp)
            {
                yield return Flee(u);
                if (u.escaped) continue;
            }

            int sx = u.x, sy = u.y;   // "Shoshmay tur" uchun: qimirladimi

            // eng yaqin nishon: o'yinchi yoki hayvoncha
            var tp = NearestPet(u.x, u.y);
            bool toPet = tp != null && Cheb(u.x, u.y, tp.x, tp.y) < Cheb(u.x, u.y, plX, plY);
            int tx = toPet ? tp.x : plX, ty = toPet ? tp.y : plY;
            int[] dist = toPet ? Bfs(tp.x, tp.y, false, out dummy) : distP;

            int steps = Mathf.Max(0, u.def.move);
            if (u.def.kite && !u.def.flying)
            {
                yield return KiteMove(u, tx, ty, steps);
            }
            else if (u.def.flank && !u.def.flying)
            {
                yield return FlankMove(u, tx, ty, steps, claimed);
            }
            else
            {
                while (steps > 0 && !CanHitAt(u, tx, ty))
                {
                    if (u.def.flying)
                    {
                        int bx = u.x, by = u.y, bd = Cheb(u.x, u.y, tx, ty);
                        for (int fy = -1; fy <= 1; fy++)
                            for (int fx = -1; fx <= 1; fx++)
                            {
                                int ax = u.x + fx, ay = u.y + fy;
                                if (!In(ax, ay) || (ax == plX && ay == plY) || PetAt(ax, ay) != null || UnitAt(ax, ay) != null) continue;
                                int ad = Cheb(ax, ay, tx, ty);
                                if (ad < bd) { bd = ad; bx = ax; by = ay; }
                            }
                        if (bx == u.x && by == u.y) break;
                        u.x = bx;
                        u.y = by;
                        yield return StepTo(u.tr, CellPos(u.x, u.y));
                        steps--;
                        continue;
                    }
                    int curD = dist[u.y * W + u.x];
                    if (curD < 0) break;

                    int bestX = -1, bestY = -1, bestD = curD;
                    for (int dy = -1; dy <= 1; dy++)
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            if (dx == 0 && dy == 0) continue;
                            int nx = u.x + dx, ny = u.y + dy;
                            if (!In(nx, ny)) continue;
                            if (!Passable(nx, ny, true)) continue;
                            if (!DiagonalOk(u.x, u.y, dx, dy)) continue;
                            int nd = dist[ny * W + nx];
                            if (nd >= 0 && nd < bestD) { bestD = nd; bestX = nx; bestY = ny; }
                        }
                    if (bestX < 0) break;

                    u.x = bestX;
                    u.y = bestY;
                    yield return StepTo(u.tr, CellPos(u.x, u.y));
                    steps--;
                }
            }

            // "Shoshmay tur": raundda birinchi qimirlagan raqibga snayperdan o'q
            if (!overwatchUsed && (u.x != sx || u.y != sy) && AbilityBonus.Get("overwatch") > 0f)
            {
                var sw = SlotWeaponOfClass("sniper");
                if (sw != null && AutoShotReach(sw, u))
                {
                    overwatchUsed = true;
                    yield return AutoShot(sw, u, "Shoshmay tur");
                    if (u.hp <= 0f) { if (AliveCount() == 0) break; continue; }
                }
            }

            if (!CanHitAt(u, tx, ty)) continue;

            if (toPet)
            {
                bool petPull = u.def.tongue && !tp.ally && Cheb(u.x, u.y, tp.x, tp.y) > 1;
                int wall = EnemyStop(u, tp.x, tp.y);
                yield return EnemyAttackFx(u, tp.x, tp.y, wall >= 0 ? CellPos(wall % W, wall / W) : tp.tr.position);
                if (blastKilledPlayer) { End("Siz halok bo'ldingiz"); yield break; }
                if (AliveCount() == 0) break;
                if (wall >= 0)
                {
                    WallHit(wall, u.tr.position, u.def.Breaker);
                    msg = u.def.name + "ning o'qi tegmadi";
                    continue;
                }
                float pd = EnemyDamage(u);
                tp.hp -= pd;
                UpdatePetBar(tp);
                BattleFx.Impact(tp.tr.position, u.tr.position, BattleFx.HitKind.Blood);
                if (u.def.explosive && !tp.ally) tp.stun = Mathf.Max(tp.stun, 1);   // portlash hayvonchani gangitadi (o'yinchini emas)
                msg = string.Format("{0} {1} ga {2:0} zarar berdi", u.def.name, tp.p.Name, pd);
                if (tp.hp <= 0f)
                {
                    tp.hp = 0f;
                    tp.tr.gameObject.SetActive(false);
                    msg += ". " + tp.p.Name + " yiqildi!";
                }
                else if (petPull)
                {
                    int px, py;
                    if (PullCell(u, tp.x, tp.y, out px, out py))
                    {
                        tp.x = px;
                        tp.y = py;
                        yield return MoveTo(tp.tr, CellPos(px, py));
                        msg += ", o'ziga tortdi";
                    }
                }
            }
            else
            {
                int wall = EnemyStop(u, plX, plY);
                yield return EnemyAttackFx(u, plX, plY, wall >= 0 ? CellPos(wall % W, wall / W) : playerTr.position);
                if (AliveCount() == 0) break;
                if (wall >= 0)
                {
                    WallHit(wall, u.tr.position, u.def.Breaker);
                    msg = u.def.name + "ning o'qi tegmadi";
                    continue;
                }
                if (blindRounds > 0)
                {
                    msg = u.def.name + " ko'r bo'lib, mo'ljalga ola olmadi";
                    continue;
                }
                if (Random.value * 100f < AbilityBonus.Get("dodge"))
                {
                    msg = u.def.name + " zarbasidan bo'yin tovladingiz";
                    continue;
                }
                float dmg = EnemyDamage(u);
                if (u.def.pierce && armorShield + suitShield > 0f) dmg *= 2f;   // zirhteshar: zirh bor paytda +100%
                totalDamage += dmg;
                string luckNote = "";
                float toHp = LuckyClamp(AbsorbShield(dmg), ref luckNote);
                var st = Stats;
                if (st != null && toHp > 0f) { st.lastDamageSource = u.def.name; st.Damage(toHp); }
                if (dmg > 0f) BattleFx.Impact(playerTr.position, u.tr.position, BattleFx.HitKind.Blood);
                msg = string.Format("{0} sizga {1:0} zarar berdi", u.def.name, dmg) + luckNote;
                if (u.def.poisonDmg > 0f)
                {
                    poisonRounds = Mathf.Max(poisonRounds, u.def.poisonRounds);
                    poisonDmg = Mathf.Max(poisonDmg, u.def.poisonDmg);
                    poisonSource = u.def.name;
                    msg += ", zaharlandingiz";
                }
                if (u.def.bleedDmg > 0f)
                {
                    bleedRounds = Mathf.Max(bleedRounds, u.def.bleedRounds);
                    bleedDmg = Mathf.Max(bleedDmg, u.def.bleedDmg);
                    bleedSource = u.def.name;
                    msg += ", qoningiz ketmoqda";
                    BattleFx.Float(playerTr, "Qon ketmoqda", BattleFx.BleedColor);
                }
                if (u.def.crippleRounds > 0)   // har zarbada muddat qaytadan boshlanadi, ustma-ust qo'shilmaydi
                {
                    crippled = u.def.crippleRounds;
                    msg += ", oyog'ingiz sindi (yurish -1, " + crippled + " raund)";
                    BattleFx.Float(playerTr, "Oyoq sindi", BattleFx.StunColor);
                }
                if (u.def.tongue && Cheb(u.x, u.y, plX, plY) > 1)
                {
                    int px, py;
                    if (PullCell(u, plX, plY, out px, out py))
                    {
                        plX = px;
                        plY = py;
                        yield return MoveTo(playerTr, CellPos(plX, plY));
                        distP = Bfs(plX, plY, false, out dummy);
                        msg += ", tili bilan o'ziga tortdi";
                    }
                }
                if (u.def.freeze > frozen)
                {
                    frozen = u.def.freeze;
                    msg += ", muzlab qoldingiz (yurish -" + frozen + ")";
                }
                if (u.def.knockback)   // bir katak orqaga otib yuboradi
                {
                    int kx = plX + (int)Mathf.Sign(plX - u.x) * (plX != u.x ? 1 : 0);
                    int ky = plY + (int)Mathf.Sign(plY - u.y) * (plY != u.y ? 1 : 0);
                    if (In(kx, ky) && !blocked[ky * W + kx] && UnitAt(kx, ky) == null && PetAt(kx, ky) == null && !(kx == exitX && ky == exitY))
                    {
                        plX = kx;
                        plY = ky;
                        yield return MoveTo(playerTr, CellPos(plX, plY));
                        msg += ", orqaga otilib ketdingiz";
                    }
                }

                if (st != null && st.IsDead)
                {
                    yield return new WaitForSeconds(0.6f);
                    End("Siz halok bo'ldingiz");
                    yield break;
                }

                // "Qasos": zarba bergan raqibga to'pponchadan javob (raundda bir marta)
                if (!revengeUsed && AbilityBonus.Get("revenge") > 0f)
                {
                    var pw = SlotWeaponOfClass("pistol");
                    if (pw != null && AutoShotReach(pw, u))
                    {
                        revengeUsed = true;
                        yield return new WaitForSeconds(0.3f);
                        yield return AutoShot(pw, u, "Qasos");
                    }
                }
            }
        }

        if (blindRounds > 0) blindRounds--;
        if (poisonRounds > 0)
        {
            poisonRounds--;
            totalDamage += poisonDmg;
            string pNote = "";
            float pHp = LuckyClamp(AbsorbShield(poisonDmg), ref pNote);
            var pst = Stats;
            if (pst != null && pHp > 0f) { pst.lastDamageSource = poisonSource; pst.Damage(pHp); }
            msg = "Zahar: -" + Mathf.RoundToInt(poisonDmg) + pNote;
            if (poisonRounds == 0) poisonDmg = 0f;
            if (pst != null && pst.IsDead)
            {
                yield return new WaitForSeconds(0.6f);
                End("Siz halok bo'ldingiz");
                yield break;
            }
            yield return new WaitForSeconds(0.3f);
        }
        if (bleedRounds > 0)
        {
            bleedRounds--;
            totalDamage += bleedDmg;
            string bNote = "";
            float bHp = LuckyClamp(AbsorbShield(bleedDmg), ref bNote);
            var bst = Stats;
            if (bst != null && bHp > 0f) { bst.lastDamageSource = bleedSource; bst.Damage(bHp); }
            BattleFx.Float(playerTr, "-" + Mathf.RoundToInt(bleedDmg), BattleFx.BleedColor);
            msg = "Qon yo'qotish: -" + Mathf.RoundToInt(bleedDmg) + bNote;
            if (bleedRounds == 0) bleedDmg = 0f;
            if (bst != null && bst.IsDead)
            {
                yield return new WaitForSeconds(0.6f);
                End("Siz halok bo'ldingiz");
                yield break;
            }
            yield return new WaitForSeconds(0.3f);
        }
        busy = false;
        if (AliveCount() == 0)   // hammasi o'ldi yoki qochib ketdi
        {
            Victory();
            yield break;
        }
        StartPlayerTurn();
        msg = totalDamage > 0f
            ? string.Format("Dushmanlar sizga jami {0:0} zarar berdi. Sizning navbatingiz", totalDamage)
            : "Sizning navbatingiz";
        if (crippled > 0) msg += ". Oyog'ingiz singan: yurish -1 (" + crippled + " raund)";
        if (bleedRounds > 0) msg += ". Qoningiz ketmoqda (" + bleedRounds + " raund)";
    }

    // til tortadigan katak: nishondan raqibga bir qadam yaqin, bo'sh joy
    bool PullCell(BUnit u, int tx, int ty, out int px, out int py)
    {
        px = tx;
        py = ty;
        int now = Cheb(u.x, u.y, tx, ty);
        float best = float.MaxValue;
        for (int dy = -1; dy <= 1; dy++)
            for (int dx = -1; dx <= 1; dx++)
            {
                int nx = tx + dx, ny = ty + dy;
                if ((dx == 0 && dy == 0) || !Passable(nx, ny, true) || (nx == exitX && ny == exitY)) continue;
                if (Cheb(u.x, u.y, nx, ny) >= now) continue;
                float d = (nx - u.x) * (nx - u.x) + (ny - u.y) * (ny - u.y);
                if (d < best) { best = d; px = nx; py = ny; }
            }
        return best < float.MaxValue;
    }

    // qurbaqa tili: cho'zilib nishonga yetadi va qaytib yig'iladi
    IEnumerator TongueFx(Vector3 from, Vector3 to)
    {
        var col = new Color(0.86f, 0.38f, 0.42f, 1f);
        var body = MakeSprite("tongue", squareSprite, col, from, 1f, 40, root.transform);
        var tip = MakeSprite("tongueTip", circleSprite, col, from, 0.2f, 41, root.transform);
        Vector3 dir = to - from;
        float len = new Vector2(dir.x, dir.y).magnitude;
        body.transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg);
        const float reachT = 0.16f, backT = 0.2f;
        for (float t = 0f; t < reachT + backT; t += Time.deltaTime)
        {
            float k = t < reachT ? t / reachT : 1f - (t - reachT) / backT;
            Vector3 end = from + dir * k;
            body.transform.position = (from + end) * 0.5f;
            body.transform.localScale = new Vector3(Mathf.Max(0.01f, len * k), 0.09f * cellSize, 1f);
            tip.transform.position = end;
            yield return null;
        }
        Destroy(body);
        Destroy(tip);
    }

    // ---------- raqiblar aqli ----------

    // prev bo'yicha goal gacha yo'l, ko'pi bilan maxSteps qadam
    IEnumerator MoveAlong(BUnit u, int[] prevArr, int goal, int maxSteps)
    {
        var path = new List<int>();
        int start = u.y * W + u.x;
        for (int k = goal; k != start && k >= 0; k = prevArr[k]) path.Add(k);
        path.Reverse();
        int n = Mathf.Min(maxSteps, path.Count);
        for (int i = 0; i < n; i++)
        {
            u.x = path[i] % W;
            u.y = path[i] / W;
            yield return StepTo(u.tr, CellPos(u.x, u.y));
        }
        StopWalk(u.tr);
    }

    bool OnEdge(int x, int y) { return x == 0 || y == 0 || x == W - 1 || y == H - 1; }

    // yonida to'siq bormi (pana)
    bool Cover(int x, int y)
    {
        for (int dy = -1; dy <= 1; dy++)
            for (int dx = -1; dx <= 1; dx++)
            {
                int nx = x + dx, ny = y + dy;
                if ((dx != 0 || dy != 0) && In(nx, ny) && cover[ny * W + nx] > 0) return true;
            }
        return false;
    }

    // qochish: eng yaqin chetga yuguradi, yetib borsa jangdan chiqib ketadi
    IEnumerator Flee(BUnit u)
    {
        int[] pv;
        int[] d = Bfs(u.x, u.y, true, out pv);
        int best = -1, bd = int.MaxValue;
        for (int c = 0; c < W * H; c++)
        {
            if (d[c] < 0 || !OnEdge(c % W, c / W)) continue;
            if (d[c] < bd) { bd = d[c]; best = c; }
        }
        if (best < 0) yield break;   // qochishga yo'l yo'q: jang qiladi
        if (bd > 0) yield return MoveAlong(u, pv, best, Mathf.Max(1, u.def.move));
        if (OnEdge(u.x, u.y))
        {
            u.escaped = true;
            u.hp = 0f;
            if (u.tr != null) u.tr.gameObject.SetActive(false);
            msg = u.def.name + " qochib ketdi";
        }
    }

    // masofa saqlash: otish masofasida, iloji bo'lsa pana yonida turadi, yaqinlashsangiz uzoqlashadi
    IEnumerator KiteMove(BUnit u, int tx, int ty, int steps)
    {
        int rng = Mathf.Max(1, u.def.range);
        int[] pv;
        int[] d = Bfs(u.x, u.y, true, out pv);
        int here = u.y * W + u.x;
        int best = here;
        float bs = float.MinValue;
        for (int c = 0; c < W * H; c++)
        {
            if (d[c] < 0 || d[c] > steps) continue;
            int x = c % W, y = c / W;
            int dist = Cheb(x, y, tx, ty);
            bool hit = dist <= rng;
            float s = (hit ? 100f : 0f) - Mathf.Abs(dist - rng) * 8f - d[c] * 0.5f + (Cover(x, y) ? 12f : 0f);
            if (dist <= 1 && rng > 1) s -= 40f;   // otuvchi yaqin kelishni yoqtirmaydi
            if (s > bs) { bs = s; best = c; }
        }
        if (best != here) yield return MoveAlong(u, pv, best, steps);
    }

    // o'rab olish: nishon atrofidagi boshqalar egallamagan eng yaqin katakka boradi
    IEnumerator FlankMove(BUnit u, int tx, int ty, int steps, HashSet<int> claimed)
    {
        if (Cheb(u.x, u.y, tx, ty) <= 1) { claimed.Add(u.y * W + u.x); yield break; }
        int[] pv;
        int[] d = Bfs(u.x, u.y, true, out pv);
        int best = -1, bd = int.MaxValue;
        for (int dy = -1; dy <= 1; dy++)
            for (int dx = -1; dx <= 1; dx++)
            {
                if (dx == 0 && dy == 0) continue;
                int x = tx + dx, y = ty + dy;
                if (!In(x, y)) continue;
                int c = y * W + x;
                if (d[c] <= 0 || claimed.Contains(c)) continue;
                if (d[c] < bd) { bd = d[c]; best = c; }
            }
        if (best < 0)   // atrofi band: hech bo'lmasa yaqinroq boradi
        {
            int bc = int.MaxValue;
            for (int c = 0; c < W * H; c++)
            {
                if (d[c] <= 0 || d[c] > steps) continue;
                int cd = Cheb(c % W, c / W, tx, ty);
                if (cd < bc) { bc = cd; best = c; }
            }
            if (best < 0) yield break;
        }
        claimed.Add(best);
        yield return MoveAlong(u, pv, best, steps);
    }

    IEnumerator MovePlayer(List<int> path)
    {
        busy = true;
        HideReach();
        foreach (int c in path)
        {
            plX = c % W;
            plY = c / W;
            yield return StepTo(playerTr, CellPos(plX, plY));
        }
        StopWalk(playerTr);
        busy = false;

        if (plX == exitX && plY == exitY)
        {
            End("Qochib qutuldingiz. Bu jang hisobga olinmadi");
            yield break;
        }
        RefreshReach();
        msg = ap > 0 ? "Keyingi yurish 1 ochko. Hujum qilishingiz yoki navbatni tugatishingiz mumkin"
             : "Ochko tugadi. Navbatni tugating";
    }

    static UnitMotion MotionOf(Transform t) { return t != null ? t.GetComponentInChildren<UnitMotion>() : null; }

    // bitta katak yurish: yurgan tomoniga qaraydi
    IEnumerator StepTo(Transform t, Vector3 to)
    {
        var m = MotionOf(t);
        float dx = to.x - t.position.x;
        if (m != null && Mathf.Abs(dx) > cellSize * 0.1f)
        {
            m.dir = dx < 0f ? -1 : 1;
            m.Face(m.dir);
        }
        return MoveTo(t, to, walkTime);
    }

    static void StopWalk(Transform t)
    {
        var m = MotionOf(t);
        if (m != null) m.dir = 0;
    }

    IEnumerator MoveTo(Transform t, Vector3 to) { return MoveTo(t, to, stepTime); }

    IEnumerator MoveTo(Transform t, Vector3 to, float time)
    {
        Vector3 from = t.position;
        float tm = 0f;
        while (tm < time)
        {
            tm += Time.deltaTime;
            t.position = Vector3.Lerp(from, to, Mathf.Clamp01(tm / time));
            yield return null;
        }
        t.position = to;
    }

    // raqib hujumi ko'rinishi: granatachi granata otadi, uzoqdan otuvchi o'q uzadi, qolganlar tashlanadi
    IEnumerator EnemyAttackFx(BUnit u, int tx, int ty, Vector3 toPos)
    {
        int d = Cheb(u.x, u.y, tx, ty);
        if (u.def.explosive)
        {
            yield return BattleFx.Throw(u.tr.position, toPos, IconDatabase.Item("grenade"));
            BattleFx.Explode(toPos, BlastCells(tx, ty), false);
            BreakAround(tx, ty);
            if (EnemyBlastSplash(u, tx, ty)) yield return new WaitForSeconds(0.6f);
        }
        else if (u.def.tongue && d > 1)
            yield return TongueFx(u.tr.position, toPos);
        else if (u.def.range > 1 && d > 1)
            yield return BattleFx.Shot(u.tr.position, toPos, false);
        else
            yield return Lunge(u.tr, toPos);
    }

    // raqib granatasi: nishon atrofidagi 8 katakdagi hammaga zarar (nishonning o'ziga asosiy kod beradi)
    bool blastKilledPlayer;
    bool EnemyBlastSplash(BUnit u, int tx, int ty)
    {
        blastKilledPlayer = false;
        var notes = new List<string>();
        Vector3 c = CellPos(tx, ty);
        if (!(plX == tx && plY == ty) && Cheb(plX, plY, tx, ty) <= 1)
        {
            float sd = EnemyDamage(u);
            string note = "";
            float toHp = LuckyClamp(AbsorbShield(sd), ref note);
            var st = Stats;
            if (st != null && toHp > 0f) { st.lastDamageSource = u.def.name; st.Damage(toHp); }
            BattleFx.Impact(playerTr.position, c, BattleFx.HitKind.Blood);
            notes.Add("sizga -" + Mathf.RoundToInt(sd) + note);
            if (st != null && st.IsDead) blastKilledPlayer = true;
        }
        foreach (var bp in pets)
        {
            if (bp.hp <= 0f || (bp.x == tx && bp.y == ty) || Cheb(bp.x, bp.y, tx, ty) > 1) continue;
            float pd = EnemyDamage(u);
            bp.hp -= pd;
            UpdatePetBar(bp);
            BattleFx.Impact(bp.tr.position, c, BattleFx.HitKind.Blood);
            if (!bp.ally) bp.stun = Mathf.Max(bp.stun, 1);      // hayvoncha gangiydi, sherik (odam) yo'q
            string pn = bp.ally ? AllyName : bp.p.Name;
            notes.Add(pn + " -" + Mathf.RoundToInt(pd));
            if (bp.hp <= 0f) { bp.hp = 0f; bp.tr.gameObject.SetActive(false); notes.Add(pn + " yiqildi"); }
        }
        foreach (var o in units)
        {
            if (o == u || o.hp <= 0f || o.escaped || Cheb(o.x, o.y, tx, ty) > 1) continue;
            if (!CanHurt(o, null, null, true)) continue;
            float od = Mathf.Max(1f, Resist(o, EnemyDamage(u) - o.def.defense, true));
            HitUnit(o, od);
            if (!o.boss) o.stun = Mathf.Max(o.stun, 1);
            if (o.tr != null) BattleFx.Impact(o.tr.position, c, BattleFx.KindOf(o.def));
            notes.Add(o.def.name + " -" + Mathf.RoundToInt(od));
            if (o.hp <= 0f)
            {
                o.hp = 0f;
                if (o.tr != null) o.tr.gameObject.SetActive(false);
                pendingKills.Add(o.def);
            }
        }
        if (notes.Count == 0) return false;
        msg = u.def.name + " granatasi portladi: " + string.Join(", ", notes.ToArray());
        return true;
    }

    IEnumerator Lunge(Transform t, Vector3 toward)
    {
        Vector3 a = t.position;
        Vector3 b = Vector3.Lerp(a, toward, 0.35f);
        var m = MotionOf(t);
        if (m != null) m.strike = true;
        yield return MoveTo(t, b);
        yield return MoveTo(t, a);
        if (m != null) m.strike = false;
    }
    // ---------- hayvoncha ----------

    // jangga chiqadigan hamrohlar o'yinchi yoniga qo'yiladi
    void PlacePet()
    {
        pets.Clear();
        cur = null;
        petPhase = false;
        int[,] offs = { { 1, 0 }, { -1, 0 }, { 1, 1 }, { -1, 1 }, { 0, 1 }, { 2, 0 }, { -2, 0 }, { 2, 1 }, { -2, 1 }, { 0, 2 } };
        if (AllyActive)   // Sasha o'yinchining yonida turadi
            for (int a = 0; a < offs.GetLength(0); a++)
            {
                int x = plX + offs[a, 0], y = plY + offs[a, 1];
                if (!In(x, y) || blocked[y * W + x] || UnitAt(x, y) != null || PetAt(x, y) != null || (x == exitX && y == exitY)) continue;
                pets.Add(new BPet { ally = true, x = x, y = y, hp = 1f });
                break;
            }
        if (pet == null) return;
        int k = 0;
        foreach (var p in pet.BattlePets())
        {
            for (; k < offs.GetLength(0); k++)
            {
                int x = plX + offs[k, 0], y = plY + offs[k, 1];
                if (!In(x, y) || blocked[y * W + x] || UnitAt(x, y) != null || PetAt(x, y) != null || (x == exitX && y == exitY)) continue;
                pets.Add(new BPet { p = p, x = x, y = y, hp = p.hp });
                pet.BeginBattle(p);
                k++;
                break;
            }
        }
    }

    void UpdatePetBar(BPet b)
    {
        if (b == null || b.hpFill == null || b.hpBg == null) return;
        float f = b.p.MaxHp > 0f ? Mathf.Clamp01(b.hp / b.p.MaxHp) : 0f;
        var s = b.hpFill.localScale;
        s.x = 0.76f * cellSize * f;
        b.hpFill.localScale = s;
        b.hpFill.position = b.hpBg.position + Vector3.left * (0.38f * cellSize * (1f - f));
    }

    bool CanHitAt(BUnit u, int tx, int ty)
    {
        int rng = Mathf.Max(1, u.def.range);
        int d = Cheb(u.x, u.y, tx, ty);
        if (d > rng) return false;
        return true;
    }

    void RefreshPetReach()
    {
        if (cur == null) return;
        petReach = Bfs(cur.x, cur.y, true, out petPrev);
        ShowReach();
    }

    void ShowPetReach()
    {
        int idx = 0;
        if (!busy && cur != null && petReach != null)
        {
            if (!cur.moved)
                for (int c = 0; c < W * H; c++)
                    if (petReach[c] > 0 && petReach[c] <= cur.p.MoveRange)
                        PlaceHighlight(idx++, CellPos(c % W, c / W), MoveColor);
            if (!cur.attacked)
                foreach (var u in units)
                    if (u.hp > 0f && !u.def.flying && Cheb(cur.x, cur.y, u.x, u.y) <= 1)
                        PlaceHighlight(idx++, CellPos(u.x, u.y), HitColor);
        }
        for (int i = idx; i < highlights.Count; i++) highlights[i].SetActive(false);
    }

    void OnPetTap(int cx, int cy)
    {
        if (cur == null) return;
        var target = UnitAt(cx, cy);
        if (target != null)
        {
            if (cur.attacked) { msg = cur.p.Name + " bu navbatda hujum qilib bo'ldi"; return; }
            if (target.def.flying) { msg = cur.p.Name + " uchayotgan nishonga yeta olmaydi"; return; }
            if (Cheb(cur.x, cur.y, cx, cy) > 1) { msg = cur.p.Name + " faqat yonidagi dushmanga hujum qila oladi"; return; }
            PetAttack(target);
            return;
        }
        if (cur.moved) { msg = cur.p.Name + " bu navbatda yurib bo'ldi"; return; }
        int c = cy * W + cx;
        int d = petReach[c];
        if (d <= 0 || d > cur.p.MoveRange) { msg = cur.p.Name + " u yerga yeta olmaydi (" + cur.p.MoveRange + " katakkacha)"; return; }

        var path = new List<int>();
        int start = cur.y * W + cur.x;
        for (int k = c; k != start && k >= 0; k = petPrev[k]) path.Add(k);
        path.Reverse();
        StartCoroutine(MovePet(path));
    }

    IEnumerator MovePet(List<int> path)
    {
        busy = true;
        HideReach();
        foreach (int c in path)
        {
            cur.x = c % W;
            cur.y = c / W;
            yield return StepTo(cur.tr, CellPos(cur.x, cur.y));
        }
        StopWalk(cur.tr);
        busy = false;
        cur.moved = true;
        if (cur.attacked) { EndTurn(); yield break; }
        RefreshPetReach();
        msg = cur.p.Name + " yurdi. Yonidagi dushmanga hujum qiling yoki navbatni tugating";
    }

    void PetAttack(BUnit u)
    {
        float raw = Random.Range(cur.p.DmgMin, cur.p.DmgMax);
        bool weak = u.def.armored;
        if (weak) raw *= armorFactor;
        float dmg = u.def.antiArmorOnly ? 0f : Mathf.Max(1f, Resist(u, raw - u.def.defense, false));
        HitUnit(u, dmg);
        if (dmg > 0f && u.tr != null) BattleFx.Impact(u.tr.position, cur.tr.position, BattleFx.KindOf(u.def));
        cur.attacked = true;
        msg = string.Format("{0}: {1} ga {2:0} zarar", cur.p.Name, u.def.name, dmg) + (weak ? " (zirh!)" : "");
        if (u.hp <= 0f)
        {
            u.hp = 0f;
            if (u.tr != null) u.tr.gameObject.SetActive(false);
            msg += ". " + u.def.name + " o'ldi";
            pendingKills.Add(u.def);
        }
        if (AliveCount() == 0) { Victory(); return; }
        if (cur.moved) { EndTurn(); return; }
        RefreshPetReach();
    }

    // ---------- boshqaruv ----------

    void Update()
    {
        // dushman rasmlari doim o'yinchi tomonga qaraydi (rasmlar o'ngga qaragan)
        if (active)
            foreach (var u in units)
            {
                if (u.motion != null)
                {
                    u.motion.frozen = u.stun > 0;
                    u.motion.Face(plX.CompareTo(u.x));
                }
                if (u.tr != null) BattleFx.Marks(u.tr, u.stun > 0 && u.hp > 0f, u.burn > 0 && u.hp > 0f, u.poisonR > 0 && u.hp > 0f);
            }
        if (active && playerMotion != null)
        {
            // o'yinchi eng yaqin dushmanga qaraydi
            BUnit near = null;
            int best = int.MaxValue;
            foreach (var u in units)
            {
                if (u.hp <= 0f) continue;
                int d = Cheb(plX, plY, u.x, u.y);
                if (d < best) { best = d; near = u; }
            }
            playerMotion.Face(near != null ? near.x.CompareTo(plX) : 0);
        }
        foreach (var bp in pets)
            if (bp.tr != null) BattleFx.Marks(bp.tr, bp.stun > 0 && bp.hp > 0f, false, false);

        if (Input.touchCount >= 2) wasMulti = true;
        if (Input.GetMouseButtonDown(0))
        {
            downPos = Input.mousePosition;
            downTime = Time.time;
            wasMulti = Input.touchCount >= 2;
        }
        if (Input.GetMouseButtonUp(0))
        {
            bool isTap = !wasMulti
                         && ((Vector2)Input.mousePosition - downPos).magnitude < tapMaxMove
                         && Time.time - downTime < tapMaxTime;
            if (isTap && !UiBlocker.IsOver(Input.mousePosition)) OnTap(Input.mousePosition);
        }
    }

    void OnTap(Vector2 screenPos)
    {
        Vector3 w = cam.ScreenToWorldPoint(screenPos);
        int cx = Mathf.RoundToInt((w.x - origin.x) / cellSize + (W - 1) * 0.5f);
        int cy = Mathf.RoundToInt((w.y - origin.y) / cellSize + (H - 1) * 0.5f);
        if (!In(cx, cy)) return;
        if (petPhase) { OnPetTap(cx, cy); return; }
        if (cx == plX && cy == plY) { msg = "Siz shu yerdasiz"; return; }

        var target = UnitAt(cx, cy);
        if (target != null)
        {
            if (aim != target)                          // birinchi bosish: nishonga olish
            {
                aim = target;
                aimCell = -1;
                ShowReach();
                string wn, am;
                float mn, mx;
                int rng, ac;
                GetWeapon(out wn, out mn, out mx, out rng, out ac, out am);
                int far = Cheb(plX, plY, cx, cy);
                msg = far > rng ? string.Format("Juda uzoq: {0} masofasi {1} katak", wn, rng)
                    : ap < ac ? string.Format("Ochko yetmaydi: zarba uchun {0} kerak", ac)
                    : target.def.name + " nishonga olindi. Zarba uchun yana bosing";
                return;
            }
            StartCoroutine(TryAttack(target, cx, cy));
            return;
        }

        int c = cy * W + cx;
        if (blocked[c])
        {
            string what = obstacleDef[c] != null ? obstacleDef[c].name : "To'siq";
            if (!Breaks(ReadyWeapon())) { msg = what + ": buni faqat pulemyot yoki portlovchi qurol buza oladi"; return; }
            if (aimCell != c)
            {
                aimCell = c;
                aim = null;
                ShowReach();
                msg = aimCell < 0 ? what + ": bu qurol u yerga yetmaydi" : what + " nishonga olindi. Buzish uchun yana bosing";
                return;
            }
            StartCoroutine(TryAttack(null, cx, cy));
            return;
        }
        int d = reach[c];
        if (d <= 0) { msg = "U yerga yo'l yo'q"; return; }
        if (d > MoveRange) { msg = "Bir yurishda ko'pi bilan " + MoveRange + " katak yurish mumkin"; return; }
        int cost = MoveCost();
        if (ap < cost) { msg = "Ochko yetmaydi: yurish uchun 1 ochko kerak"; return; }

        var path = new List<int>();
        int start = plY * W + plX;
        for (int k = c; k != start && k >= 0; k = prev[k]) path.Add(k);
        path.Reverse();

        ap -= cost;
        freeMoveUsed = true;
        StartCoroutine(MovePlayer(path));
    }

    void OnGUI()
    {
        if (!UiBlocker.LegacyGui) return;
        if (!active)
        {
            UiBlocker.Clear("battle_panel");
            return;
        }

        float scale = Mathf.Max(1f, Screen.dpi / 160f);
        GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));

        var tag = new GUIStyle(GUI.skin.label) { fontSize = 12, alignment = TextAnchor.MiddleCenter };
        var shadow = new GUIStyle(tag);
        tag.normal.textColor = Color.white;
        shadow.normal.textColor = Color.black;
        foreach (var u in units)
        {
            if (u.hp <= 0f || u.tr == null) continue;
            Vector3 sp = cam.WorldToScreenPoint(u.tr.position + Vector3.up * 0.55f * cellSize);
            float gx = sp.x / scale, gy = (Screen.height - sp.y) / scale;
            string t = string.Format("{0} {1:0}", u.def.name, u.hp);
            GUI.Label(new Rect(gx - 59, gy - 9, 120, 20), t, shadow);
            GUI.Label(new Rect(gx - 60, gy - 10, 120, 20), t, tag);
        }

        string wn, am;
        float mn, mx;
        int rng, cost;
        GetWeapon(out wn, out mn, out mx, out rng, out cost, out am);
        int perShot = AmmoPerShot(Inv != null ? SlotDef() : null);
        string ammoInfo = (am != null && Inv != null) ? ", o'q: " + Inv.Count(am) + (perShot > 1 ? " (otishda " + perShot + ")" : "") : "";
        var st = Stats;

        var label = new GUIStyle(GUI.skin.label) { fontSize = 15, wordWrap = true };
        var btn = new GUIStyle(GUI.skin.button) { fontSize = 18 };
        float sw = Screen.width / scale, sh = Screen.height / scale;
        Rect panel = new Rect(10, sh - 240, Mathf.Min(420f, sw - 20f), 230);
        GUI.Box(panel, "");
        UiBlocker.Set("battle_panel", panel, scale);

        GUILayout.BeginArea(new Rect(panel.x + 8, panel.y + 8, panel.width - 16, panel.height - 16));
        GUILayout.Label(string.Format("{0}{1}   Ochko: {2}/{3}   Sog'liq: {4:0}",
                        enc.name, enc.boss ? " (BOSS)" : "", ap, MaxAP, st != null ? st.health : 0f), label);
        GUILayout.Label(string.Format("Qurol: {0} ({1:0}-{2:0}, masofa {3}, {4} ochko{5})",
            wn, mn, mx, rng, cost, ammoInfo), label);
        GUILayout.Label(msg, label);
        GUILayout.FlexibleSpace();
        if (Inv != null)
        {
            var small = new GUIStyle(GUI.skin.button) { fontSize = 13 };
            GUILayout.BeginHorizontal();
            for (int i = 0; i < Inventory.SlotCount; i++)
            {
                var wd = Inv.SlotItem(i);
                GUI.color = i == selectedSlot ? Color.yellow : Color.white;
                if (GUILayout.Button(wd != null ? wd.name : "Musht", small, GUILayout.Height(36)))
                    SelectedSlot = i;
            }
            GUI.color = Color.white;
            GUILayout.EndHorizontal();
        }
        GUI.enabled = playerTurn && !busy;
        if (GUILayout.Button("Navbatni tugatish", btn, GUILayout.Height(46))) EndTurn();
        GUI.enabled = true;
        GUILayout.EndArea();
    }
}