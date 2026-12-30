using System;
using System.Collections.Generic;

// O'yinchilar jangining qoidalari va kompyuter boshqaruvi. Rasm va internetga bog'liq emas.
// Har navbat bitta yozuv (DTurn): kim yurdi, nima qildi va oxirida hamma qanday holatda qoldi.
// Navbat egasi hisoblaydi, ikkinchi telefon yozuvni aynan qaytaradi. Shuning uchun ikkala ekranda natija bir xil.

[Serializable]
public class DWeapon
{
    public string id = "", name = "Musht", cls = "";
    public float mn = 3f, mx = 5f;
    public int rng = 1, cost = 2, per = 1;
    public bool useAmmo;                    // o'q sanaladi
    public bool gren, launch, anti, flash;
    public float burn, bleed;
    public string am = "";                  // o'q turi: bir xil o'qli qurollar bitta zaxiradan oladi
    public bool cut, heavy;                 // tig'li; texnika zirhidan o'tadi (avtomat, miltiq o'qi)
}

// navbatdan navbatga o'zgaradigan holat
[Serializable]
public class DDyn
{
    public int x, y, ap, stun, burn, bleed, miss;
    public float hp, sh, burnD, bleedD;
    public bool auto;                       // kompyuter boshqaryapti
    public bool began;                      // birinchi navbati o'tdi
    public bool safe;                       // endigina gangigan: ketma-ket gangitib bo'lmaydi
    public List<int> ammo = new List<int>();
    // guruh jangi uchun
    public int poison, cripple, frost, blind, turns, dose;
    public float poisonD, rage = 1f;
    public bool gone;                       // qochdi yoki g'oyib bo'ldi

    public DDyn Copy()
    {
        var d = (DDyn)MemberwiseClone();
        d.ammo = new List<int>(ammo);
        return d;
    }
}

[Serializable]
public class DFighter
{
    public string uid = "", name = "", suit = "";
    public int level = 1, team, apMax = 7, apReg = 2, apStart = 4, move = 3;
    public float max = 100f, shMax;
    public List<DWeapon> w = new List<DWeapon>();
    public DDyn d = new DDyn();
    // guruh jangi uchun
    public string foe = "";                 // raqib turi (enemies.csv); o'yinchida bo'sh
    public bool boss, summoned, safe;       // safe: o'z granatasi o'zinikilarga tegmaydi
    public float start, dodge, acc;         // jang boshidagi sog'lig'i, chap berish va mo'ljal bonuslari
    [NonSerialized] public EnemyDef def;
}

[Serializable]
public class DField
{
    public int v = DuelCore.Version, W = 9, H = 9, biome, field, first;
    public List<int> oc = new List<int>();          // to'siqlar: katak va rasm nomi
    public List<string> oid = new List<string>();
    public List<int> dc = new List<int>();          // bezaklar
    public List<string> did = new List<string>();
}

[Serializable]
public class DHit
{
    public int f;                                   // kimga
    public float dmg, hp, sh;                       // zarar va undan keyingi holat
    public bool stun, burn, bleed, miss, poison, cripple;
    public bool wall;                               // tegmadi: o'q to'siqqa urildi
}

[Serializable]
public class DAct
{
    public string k = "";                           // m yurish, a hujum, s holat (yonish, qon, gangish), g siljitish, n yordamchi, x ketdi
    public List<int> p = new List<int>();           // yurilgan kataklar
    public int u = -1;                              // kim (raqiblar navbatida); -1: navbat egasi
    public int w, c;                                // qurol raqami va nishon katagi
    public string t = "";                           // s uchun: burn, bleed, stun
    public List<DHit> h = new List<DHit>();
    public int o = -1;                              // o'q shu katakdagi to'siqqa tegdi
    public List<int> b = new List<int>();           // shu harakatda buzilgan to'siqlar
}

[Serializable]
public class DTurn
{
    public string id = "";
    public int n, who;
    public bool bot;
    public List<DAct> a = new List<DAct>();
    public List<DDyn> s = new List<DDyn>();
    public List<int> o = new List<int>();           // navbat oxirigacha buzilgan hamma to'siqlar
}

public partial class DuelCore
{
    public const int Version = 3;
    public const int MaxTurns = 60;                 // shundan keyin sog'lig'i ko'prog'i yutadi
    public static float DmgMul = 0.5f;              // jang bir zarbada tugab qolmasin
    public static int SecondAp = 1;                 // ikkinchi bo'lib yurgan boshida shuncha ortiq ochko oladi

    public readonly DField F;
    public readonly List<DFighter> U;
    public readonly bool[] blocked;                 // yurib bo'lmaydi
    public readonly int[] cover;                    // o'qni necha foiz ushlaydi (0: hech narsa yo'q)
    readonly List<int> broken = new List<int>();    // buzilgan to'siqlar
    public static Func<string, int> SceneCover;     // scenery.csv dan
    public static Func<string, bool> SceneWalk;
    readonly Random rnd;

    public int W { get { return F.W; } }
    public int H { get { return F.H; } }

    public DuelCore(DField f, List<DFighter> fighters, int seed)
    {
        F = f;
        U = fighters;
        rnd = new Random(seed);
        blocked = new bool[W * H];
        cover = new int[W * H];
        Lay();
        foreach (var u in fighters) if (u.foe.Length > 0) Raid = true;
        Players = 0;
        while (Players < U.Count && U[Players].foe.Length == 0) Players++;
    }

    // ---------- to'siqlar ----------
    void Lay()
    {
        Array.Clear(blocked, 0, blocked.Length);
        Array.Clear(cover, 0, cover.Length);
        farFor = -1;
        for (int i = 0; i < F.oc.Count; i++)
        {
            int c = F.oc[i];
            if (c < 0 || c >= blocked.Length || broken.Contains(c)) continue;
            string id = i < F.oid.Count ? F.oid[i] : "";
            cover[c] = SceneCover != null ? SceneCover(id) : 25;
            blocked[c] = SceneWalk == null || !SceneWalk(id);
        }
    }

    public List<int> Broken() { return new List<int>(broken); }

    public void SetBroken(List<int> l)
    {
        broken.Clear();
        broken.AddRange(l);
        Lay();
    }

    void Break(int c, DAct a)
    {
        if (cover[c] <= 0) return;
        broken.Add(c);
        cover[c] = 0;
        blocked[c] = false;
        farFor = -1;
        a.b.Add(c);
    }

    void BreakAround(int cell, DAct a)
    {
        for (int dy = -1; dy <= 1; dy++)
            for (int dx = -1; dx <= 1; dx++)
                if (In(cell % W + dx, cell / W + dy)) Break(cell + dy * W + dx, a);
    }

    static bool Bursts(DWeapon w) { return w.gren && w.burn <= 0f && !w.flash; }

    // to'siqni buza oladigan qurol: pulemyot va portlovchilar
    public static bool Breaks(DWeapon w) { return Bursts(w) || w.cls == "mg"; }

    bool Direct(int from, DWeapon w, int cell) { return !w.gren && w.rng > 1 && CDist(from, cell) > 1 && !Flying(cell); }

    // o'q yo'lida turgan to'siqlar
    public List<int> InWay(int who, int wi, int cell)
    {
        int me = Cell(U[who]);
        return Direct(me, U[who].w[wi], cell) ? FireLine.Covers(me, cell, W, cover) : new List<int>();
    }

    // nishonga tegish ehtimoli, foizda
    public int Chance(int who, int wi, int cell)
    {
        var w = U[who].w[wi];
        int me = Cell(U[who]), t = At(cell);
        double p = Direct(me, w, cell) ? FireLine.Pass(me, cell, W, cover) : 1.0;
        if (!w.gren && t >= 0 && U[t].def != null) p *= 1.0 - Math.Max(0.0, Math.Min(100.0, U[t].def.dodge - U[who].acc)) / 100.0;
        return (int)Math.Round(p * 100.0);
    }

    // zarba oldidan: o'q to'siqqa tegdimi, portlash yoki pulemyot nimani buzdi
    bool Walled(int who, int wi, int cell, DAct a)
    {
        var w = U[who].w[wi];
        if (Bursts(w)) BreakAround(cell, a);
        if (At(cell) < 0) { if (Breaks(w)) Break(cell, a); return false; }
        int me = Cell(U[who]);
        if (Direct(me, w, cell)) a.o = FireLine.Stop(me, cell, W, cover, rnd.NextDouble);
        if (a.o >= 0 && Breaks(w)) Break(a.o, a);
        return a.o >= 0;
    }

    // maydon ikkala tomonga teng: to'siqlar markazga nisbatan aks ettirilgan
    public static void Place(DField f, DFighter a, DFighter b)
    {
        a.d.x = f.W / 2; a.d.y = 0;
        b.d.x = f.W - 1 - a.d.x; b.d.y = f.H - 1;
        foreach (var u in new[] { a, b })
        {
            u.d.hp = u.max;
            u.d.sh = u.shMax;
            while (u.d.ammo.Count < u.w.Count) u.d.ammo.Add(0);
        }
    }

    // ---------- kataklar ----------
    public bool In(int x, int y) { return x >= 0 && y >= 0 && x < W && y < H; }
    public int Cell(DFighter u) { return u.d.y * W + u.d.x; }
    public static int Cheb(int x0, int y0, int x1, int y1) { return Math.Max(Math.Abs(x1 - x0), Math.Abs(y1 - y0)); }
    int CDist(int a, int b) { return Cheb(a % W, a / W, b % W, b / W); }

    public int At(int cell)
    {
        for (int i = 0; i < U.Count; i++) if (U[i].d.hp > 0f && Cell(U[i]) == cell) return i;
        return -1;
    }

    public int[] Bfs(int start, out int[] prev)
    {
        int n = W * H;
        var dist = new int[n];
        prev = new int[n];
        for (int i = 0; i < n; i++) { dist[i] = -1; prev[i] = -1; }
        var q = new Queue<int>();
        dist[start] = 0;
        q.Enqueue(start);
        while (q.Count > 0)
        {
            int c = q.Dequeue(), cx = c % W, cy = c / W;
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int x = cx + dx, y = cy + dy, i = y * W + x;
                    if ((dx == 0 && dy == 0) || !In(x, y) || dist[i] >= 0 || blocked[i] || At(i) >= 0) continue;
                    dist[i] = dist[c] + 1;
                    prev[i] = c;
                    q.Enqueue(i);
                }
        }
        return dist;
    }

    public static List<int> Path(int[] prev, int from, int to)
    {
        var p = new List<int>();
        for (int c = to; c != from && c >= 0; c = prev[c]) p.Add(c);
        p.Reverse();
        return p;
    }

    // ---------- navbat ----------
    bool freeUsed;
    public bool FreeMove { get { return !freeUsed; } }
    public int MoveCost { get { return freeUsed ? 1 : 0; } }

    // navbat boshlandi: ochko, yonish va qon ketish. false: bu navbatda yura olmaydi
    public bool Begin(int who, List<DAct> acts)
    {
        var u = U[who];
        var d = u.d;
        freeUsed = false;
        d.ap = Math.Min(u.apMax, d.began ? d.ap + u.apReg : u.apStart + (!Raid && Started() ? SecondAp : 0));
        d.began = true;
        if (d.burn > 0) { d.burn--; Status(who, "burn", d.burnD, acts); }
        if (d.hp > 0f && d.poison > 0) { d.poison--; Status(who, "poison", d.poisonD, acts); }
        if (d.hp > 0f && d.bleed > 0) { d.bleed--; Status(who, "bleed", d.bleedD, acts); }
        if (d.hp <= 0f) return false;
        if (d.stun > 0)
        {
            d.stun--;
            d.safe = true;
            acts.Add(new DAct { k = "s", t = "stun", c = who });
            return false;
        }
        d.safe = false;
        return true;
    }

    // jang allaqachon boshlangan (boshqa kimdir navbat o'ynagan)
    bool Started() { foreach (var u in U) if (u.d.began) return true; return false; }

    void Status(int who, string kind, float dmg, List<DAct> acts)
    {
        var a = new DAct { k = "s", t = kind, c = who };
        a.h.Add(Hurt(who, dmg, Raid));
        acts.Add(a);
    }

    DHit Hurt(int i, float dmg, bool useShield)
    {
        var d = U[i].d;
        float left = dmg;
        if (useShield) { float s = Math.Min(d.sh, left); d.sh -= s; left -= s; }
        d.hp = Math.Max(0f, d.hp - left);
        return new DHit { f = i, dmg = dmg, hp = d.hp, sh = d.sh };
    }

    public string WhyNoMove(int who, int cell, int[] dist)
    {
        var u = U[who];
        if (cell < 0 || dist[cell] <= 0) return "U yerga yo'l yo'q";
        if (dist[cell] > MoveOf(who)) return "Bir yurishda ko'pi bilan " + MoveOf(who) + " katak yurish mumkin";
        if (u.d.ap < MoveCost) return "Ochko yetmaydi: yurish uchun 1 ochko kerak";
        return null;
    }

    public DAct Move(int who, List<int> path)
    {
        var d = U[who].d;
        d.ap -= MoveCost;
        freeUsed = true;
        int to = path[path.Count - 1];
        d.x = to % W;
        d.y = to / W;
        return new DAct { k = "m", p = path };
    }

    public bool HasAmmo(int who, int wi)
    {
        var u = U[who];
        return !u.w[wi].useAmmo || (wi < u.d.ammo.Count && u.d.ammo[wi] >= u.w[wi].per);
    }

    public string WhyNoHit(int who, int wi, int cell)
    {
        var u = U[who];
        var w = u.w[wi];
        int me = Cell(u), dist = CDist(me, cell);
        if (At(cell) < 0 && (cover[cell] <= 0 || !Breaks(w))) return cover[cell] > 0 ? "Buni faqat pulemyot yoki portlovchi qurol buza oladi" : "U yerda nishon yo'q";
        if (Raid) { string no = FoeNo(who, wi, cell); if (no != null) return no; }
        if (dist > w.rng) return "Juda uzoq: " + w.name + " masofasi " + w.rng + " katak";
        if (!HasAmmo(who, wi)) return "O'q yetmaydi";
        if (u.d.ap < w.cost) return "Ochko yetmaydi: zarba uchun " + w.cost + " kerak";
        return null;
    }

    public DAct Attack(int who, int wi, int cell)
    {
        var u = U[who];
        var w = u.w[wi];
        u.d.ap -= w.cost;
        if (w.useAmmo) Spend(u, wi);
        if (Raid) return Strike(who, wi, cell);
        var a = new DAct { k = "a", w = wi, c = cell };
        bool wall = Walled(who, wi, cell, a);
        for (int i = 0; i < U.Count; i++)
        {
            var t = U[i].d;
            if (t.hp <= 0f) continue;
            bool hit = w.gren ? CDist(Cell(U[i]), cell) <= 1 : Cell(U[i]) == cell;
            if (!hit) continue;
            if (wall) { a.h.Add(new DHit { f = i, miss = true, wall = true, hp = t.hp, sh = t.sh }); continue; }
            float raw = w.mn + (float)rnd.NextDouble() * Math.Max(0f, w.mx - w.mn);
            if (w.anti && t.sh > 0f) raw *= 2f;
            raw *= DmgMul;
            var h = Hurt(i, (float)Math.Round(Math.Max(1f, raw)), true);
            if (t.hp > 0f)
            {
                // o'yinchilar gangimaydi: gangish faqat hayvonchalar va oddiy raqiblarga ta'sir qiladi
                if (w.burn > 0f) { t.burn = 2; t.burnD = w.burn; h.burn = true; }
                if (w.bleed > 0f) { t.bleed = 2; t.bleedD = w.bleed; h.bleed = true; }
            }
            a.h.Add(h);
        }
        return a;
    }

    // ---------- holat ----------
    public List<DDyn> Snap()
    {
        var l = new List<DDyn>();
        foreach (var u in U) l.Add(u.d.Copy());
        return l;
    }

    public void Restore(List<DDyn> s)
    {
        while (U.Count > s.Count) U.RemoveAt(U.Count - 1);      // qaytarilgan navbatda chaqirilgan yordamchilar
        for (int i = 0; i < U.Count && i < s.Count; i++) U[i].d = s[i].Copy();
    }

    // boshqa telefondan kelgan bitta harakat (oxirida baribir Restore bilan to'liq tenglashtiriladi)
    public void Apply(int who, DAct a)
    {
        if (a.u >= 0 && a.u < U.Count) who = a.u;
        if ((a.k == "m" || a.k == "g") && a.p.Count > 0 && who >= 0)
        {
            int to = a.p[a.p.Count - 1];
            U[who].d.x = to % W;
            U[who].d.y = to / W;
        }
        if (a.k == "n") AddFoe(a.t, a.c);
        if (a.b.Count > 0) { foreach (int c in a.b) if (!broken.Contains(c)) broken.Add(c); Lay(); }
        if (a.k == "x" && who >= 0) { U[who].d.hp = 0f; U[who].d.gone = true; }
        foreach (var h in a.h)
            if (h.f >= 0 && h.f < U.Count) { U[h.f].d.hp = h.hp; U[h.f].d.sh = h.sh; }
    }

    // yozuv buzilgan yoki soxta bo'lsa, o'yin yiqilmasin
    public bool Valid(DTurn t, int n, int who)
    {
        if (t == null || t.n != n || t.who != who || t.s == null || t.a == null || t.a.Count > (Raid ? 400 : 60)) return false;
        int units = U.Count;
        foreach (var a in t.a) if (a != null && a.k == "n") { if (!Raid || FoeDef(a.t) == null || a.c < 0 || a.c >= W * H) return false; units++; }
        if (t.s.Count != units) return false;
        if (t.o == null || t.o.Count > W * H) return false;
        foreach (int c in t.o) if (c < 0 || c >= W * H) return false;
        foreach (var d in t.s) if (d == null || d.ammo == null || !In(d.x, d.y) || float.IsNaN(d.hp) || float.IsNaN(d.sh)) return false;
        foreach (var a in t.a)
        {
            if (a == null || a.p == null || a.h == null || a.b == null || a.o < -1 || a.o >= W * H) return false;
            foreach (int c in a.b) if (c < 0 || c >= W * H) return false;
            foreach (int c in a.p) if (c < 0 || c >= W * H) return false;
            int by = a.u >= 0 ? a.u : who;
            if (by >= units || (by < 0 && a.k != "n")) return false;
            if (a.k == "a" && (a.c < 0 || a.c >= W * H || (by < Players && (a.w < 0 || a.w >= U[by].w.Count)))) return false;
            foreach (var h in a.h) if (h == null || h.f < 0 || h.f >= units || float.IsNaN(h.hp) || float.IsNaN(h.sh)) return false;
        }
        return true;
    }

    // -1 davom etadi, -2 durang, aks holda yutgan jamoa
    public int Winner(int turn)
    {
        if (Raid) return RaidWinner(turn);
        float s0 = 0f, s1 = 0f;
        foreach (var u in U) if (u.d.hp > 0f) { float k = (u.d.hp + u.d.sh) / Math.Max(1f, u.max + u.shMax); if (u.team == 0) s0 += k; else s1 += k; }
        if (s0 <= 0f && s1 <= 0f) return -2;
        if (s1 <= 0f) return 0;
        if (s0 <= 0f) return 1;
        if (turn < MaxTurns) return -1;
        return Math.Abs(s0 - s1) < 0.001f ? -2 : s0 > s1 ? 0 : 1;
    }

    // ---------- kompyuter ----------
    int Target(int who)
    {
        int best = -1, bd = int.MaxValue;
        for (int i = 0; i < U.Count; i++)
        {
            if (U[i].team == U[who].team || U[i].d.hp <= 0f) continue;
            int d = CDist(Cell(U[who]), Cell(U[i]));
            if (d < bd) { bd = d; best = i; }
        }
        return best;
    }

    float Power(int who, int wi, int target)
    {
        var w = U[who].w[wi];
        return (w.mn + w.mx) * 0.5f * (w.anti && U[target].d.sh > 0f ? 2f : 1f) + w.burn + w.bleed;
    }

    // o'qi bor qurollar ichida bitta ochkoga eng ko'p zarar
    float BestRate(int who, int target)
    {
        float b = 0f;
        for (int i = 0; i < U[who].w.Count; i++)
            if (HasAmmo(who, i)) b = Math.Max(b, Power(who, i, target) / Math.Max(1, U[who].w[i].cost));
        return b;
    }

    int BestRange(int who, int target)
    {
        float b = -1f;
        int r = 1;
        for (int i = 0; i < U[who].w.Count; i++)
        {
            float v = HasAmmo(who, i) ? Power(who, i, target) / Math.Max(1, U[who].w[i].cost) : -1f;
            if (v > b) { b = v; r = U[who].w[i].rng; }
        }
        return r;
    }

    // shu katakdan bitta qurol bilan shu navbatda yetkaza oladigan zarar
    float Worth(int who, int from, int wi, int target, int ap, out int shots)
    {
        shots = 0;
        var u = U[who];
        var w = u.w[wi];
        int to = Cell(U[target]), dist = CDist(from, to);
        if (dist > w.rng || !HasAmmo(who, wi)) return 0f;
        if (w.gren && dist <= 1) return 0f;                                     // o'zini portlatmaydi
        if (w.gren)
            for (int i = 0; i < U.Count; i++)
                if (i != who && U[i].team == u.team && U[i].d.hp > 0f && CDist(Cell(U[i]), to) <= 1) return 0f;    // klandoshini ham
        shots = ap / Math.Max(1, w.cost);
        if (w.useAmmo) shots = Math.Min(shots, u.d.ammo[wi] / Math.Max(1, w.per));
        float one = Power(who, wi, target);
        // kuchli qurolga ochko yig'adi: mushtga bekor sarflab yubormaydi (nishonni tugatadigan bo'lsa, mayli)
        if (one / w.cost < BestRate(who, target) * 0.35f && one * shots * DmgMul < U[target].d.hp + U[target].d.sh) { shots = 0; return 0f; }
        return one * shots * (float)(Direct(from, w, to) ? FireLine.Pass(from, to, W, cover) : 1.0);
    }

    // butun navbat (Begin chaqirilgandan keyin)
    public void Bot(int who, List<DAct> acts)
    {
        if (Raid) { RaidBot(who, acts); return; }
        var u = U[who];
        int t = Target(who);
        if (t < 0) return;
        int me = Cell(u);
        int[] prev;
        var dist = Bfs(me, out prev);

        // eng ko'p zarar yetkaza oladigan katak; teng bo'lsa uzoqroq va to'siq yonidagisi
        int best = me;
        float bs = float.MinValue;
        int want = BestRange(who, t);
        for (int c = 0; c < W * H; c++)
        {
            if (dist[c] < 0 || dist[c] > u.move || (c != me && u.d.ap < MoveCost)) continue;
            float dmg = 0f;
            int far = 1;
            for (int wi = 0; wi < u.w.Count; wi++)
            {
                int shots;
                float v = Worth(who, c, wi, t, u.d.ap - (c != me ? MoveCost : 0), out shots);
                if (v > dmg) { dmg = v; far = u.w[wi].rng; }
            }
            int gap = CDist(c, Cell(U[t]));
            float s = Math.Min(dmg, U[t].d.hp + U[t].d.sh) * 10f;
            if (dmg > 0f) s += far > 1 ? gap * 2f + (Cover(c) ? 3f : 0f) : 0f;
            else s -= Math.Abs(Steps(c, t) - want) * 5f;
            s -= dist[c] * 0.2f;
            if (s > bs) { bs = s; best = c; }
        }
        if (best != me) acts.Add(Move(who, Path(prev, me, best)));

        for (int guard = 0; guard < 12 && U[t].d.hp > 0f && u.d.hp > 0f; guard++)
        {
            int wi = -1;
            float bv = 0f;
            for (int i = 0; i < u.w.Count; i++)
            {
                if (WhyNoHit(who, i, Cell(U[t])) != null) continue;
                int shots;
                float v = Worth(who, Cell(u), i, t, u.d.ap, out shots);
                if (v > bv) { bv = v; wi = i; }
            }
            if (wi < 0) break;
            acts.Add(Attack(who, wi, Cell(U[t])));
        }
    }

    bool Cover(int c)
    {
        for (int dy = -1; dy <= 1; dy++)
            for (int dx = -1; dx <= 1; dx++)
            {
                int x = c % W + dx, y = c / W + dy;
                if (In(x, y) && cover[y * W + x] > 0) return true;
            }
        return false;
    }

    // nishongacha yo'l uzunligi (to'siqlarni aylanib)
    int[] far;
    int farFor = -1;
    int Steps(int c, int target)
    {
        int to = Cell(U[target]);
        if (far == null || farFor != to) { int[] p; far = BfsFree(to, out p); farFor = to; }
        return far[c] < 0 ? 50 : far[c];
    }

    int[] BfsFree(int start, out int[] prev)
    {
        var save = new List<float>();
        foreach (var u in U) { save.Add(u.d.hp); u.d.hp = 0f; }
        var r = Bfs(start, out prev);
        for (int i = 0; i < U.Count; i++) U[i].d.hp = save[i];
        return r;
    }
}
