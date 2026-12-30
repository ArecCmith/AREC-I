using System;
using System.Collections.Generic;

// Guruh jangi qoidalari: 5 kishigacha o'yinchi raqiblar to'dasiga qarshi.
// Avval o'yinchilar navbat bilan, keyin hamma raqiblar birdaniga (bitta yozuvda, who = -1) yuradi.
// Raqiblar qoidalari GridBattle dagi yakka jang bilan bir xil: qobiq, zirh, zahar, qon, g'azab, yordamchi chaqirish va hokazo.
public partial class DuelCore
{
    public readonly bool Raid;
    public readonly int Players;                    // ro'yxat boshida o'yinchilar turadi
    public const int RaidMaxTurns = 400;
    public static float ArmorFactor = 0.2f;         // zirhli nishonga oddiy qurol zararining qismi
    public static int BurnRounds = 2, DoseRounds = 2, MaxSummoned = 8;
    public static float DoseDmg = 250f, FleeHp = 0.35f;
    public static Func<string, EnemyDef> FindFoe;   // enemies.csv dan

    static EnemyDef FoeDef(string id) { return FindFoe != null && !string.IsNullOrEmpty(id) ? FindFoe(id) : null; }

    public static DFighter MakeFoe(EnemyDef e, bool boss)
    {
        var f = new DFighter { foe = e.id, name = e.name, team = 1, boss = boss, max = e.hp, start = e.hp, shMax = e.shell, move = e.move, def = e };
        f.d.hp = e.hp;
        f.d.sh = e.shell;
        return f;
    }

    void AddFoe(string id, int cell)
    {
        var f = MakeFoe(FoeDef(id), false);
        f.summoned = true;
        f.d.x = cell % W;
        f.d.y = cell / W;
        U.Add(f);
    }

    // o'yinchilar pastki qatorda yonma-yon, raqiblar yuqori uchdan birida
    public void PlaceRaid()
    {
        int[] side = { 0, -1, 1, -2, 2 };
        int gap = Gap(W);
        for (int i = 0; i < Players; i++)
        {
            var u = U[i];
            u.d.x = Math.Max(0, Math.Min(W - 1, W / 2 + side[i % 5] * gap));
            u.d.y = 0;
            u.d.hp = u.start > 0f ? Math.Min(u.start, u.max) : u.max;
            u.d.sh = u.shMax;
            while (u.d.ammo.Count < u.w.Count) u.d.ammo.Add(0);
        }
        int[] prev;
        var dist = Free(() => Bfs(W / 2, out prev));
        var free = new List<int>();
        for (int c = (H - Math.Max(2, H / 3)) * W; c < W * H; c++) if (!blocked[c] && dist[c] >= 0) free.Add(c);
        Shuffle(free);
        Spread(free, U.Count - Players);
        for (int i = Players; i < U.Count; i++)
        {
            int c = free[(i - Players) % free.Count];
            U[i].d.x = c % W;
            U[i].d.y = c / W;
        }
    }

    // keng maydonda sheriklar orasida bir katakdan bo'sh joy qoladi
    public static int Gap(int w) { return w >= 17 ? 2 : 1; }

    // raqiblar yonma-yon tiqilib qolmasin: avval bir-biriga tegmaydigan kataklar olinadi
    void Spread(List<int> free, int need)
    {
        var a = new List<int>();
        var rest = new List<int>();
        foreach (int c in free)
        {
            bool near = a.Count >= need;
            for (int i = 0; i < a.Count && !near; i++) near = Math.Abs(a[i] % W - c % W) <= 1 && Math.Abs(a[i] / W - c / W) <= 1;
            (near ? rest : a).Add(c);
        }
        free.Clear();
        free.AddRange(a);
        free.AddRange(rest);
    }

    // jangchilar soniga qarab maydon: 20 kishilik jangga 21x18
    public static void SizeFor(int units, ref int w, ref int h)
    {
        int a = units >= 16 ? 21 : units >= 11 ? 19 : units >= 8 ? 17 : 0, b = units >= 16 ? 18 : units >= 11 ? 17 : units >= 8 ? 15 : 0;
        w = Math.Max(w, a);
        h = Math.Max(h, b);
    }

    // raqiblar uchun yetarli joy bormi va hamma bir-biriga yetib bora oladimi
    public bool RoomFor(int foes)
    {
        int[] prev;
        var dist = Free(() => Bfs(W / 2, out prev));
        int n = 0;
        for (int c = (H - Math.Max(2, H / 3)) * W; c < W * H; c++) if (!blocked[c] && dist[c] >= 0) n++;
        for (int dx = -2; dx <= 2; dx++) { int x = W / 2 + dx * Gap(W); if (x >= 0 && x < W && dist[x] < 0) return false; }
        return n >= foes;
    }

    void Shuffle(List<int> l) { for (int i = 0; i < l.Count; i++) { int j = rnd.Next(i, l.Count), t = l[i]; l[i] = l[j]; l[j] = t; } }

    // odamlar va raqiblar yo'lni to'smaydigan hisob
    T Free<T>(Func<T> f)
    {
        var save = new List<float>();
        foreach (var u in U) { save.Add(u.d.hp); u.d.hp = 0f; }
        T r = f();
        for (int i = 0; i < save.Count; i++) U[i].d.hp = save[i];
        return r;
    }

    // ---------- navbat ----------
    public int FirstTurn() { return Next(-1); }

    // who dan keyin kim yuradi: tirik o'yinchi yoki raqiblar (-1). Hamma telefonda holat bir xil, demak navbat ham
    public int Next(int who)
    {
        for (int i = who + 1; i < Players; i++) if (U[i].d.hp > 0f) return i;
        return -1;
    }

    int RaidWinner(int turn)
    {
        bool us = false, them = false;
        foreach (var u in U) if (u.d.hp > 0f) { if (u.team == 0) us = true; else them = true; }
        if (!us) return 1;
        if (!them) return 0;
        return turn >= RaidMaxTurns ? 1 : -1;
    }

    public int MoveOf(int who)
    {
        var u = U[who];
        return Raid ? Math.Max(1, u.move - u.d.frost - (u.d.cripple > 0 ? 1 : 0)) : u.move;
    }

    bool Flying(int cell)
    {
        if (!Raid) return false;
        int t = At(cell);
        return t >= 0 && U[t].def != null && U[t].def.flying;
    }

    void Spend(DFighter u, int wi)
    {
        string am = u.w[wi].am;
        int per = u.w[wi].per;
        for (int i = 0; i < u.w.Count; i++)
            if (i == wi || (am.Length > 0 && u.w[i].am == am)) u.d.ammo[i] = Math.Max(0, u.d.ammo[i] - per);
    }

    // ---------- o'yinchi zarbasi ----------
    string FoeNo(int who, int wi, int cell)
    {
        if (U[who].w[wi].rng <= 1 && Flying(cell)) return "Uchayotgan nishonga yaqin qurol yetmaydi";
        return null;
    }

    static bool Boom(DWeapon w) { return w.gren && w.burn <= 0f; }

    static bool CanHurt(EnemyDef e, DWeapon w)
    {
        if (e.Stops(w.anti, Boom(w) && !w.flash)) return false;
        if (e.bladeProof && !w.gren && w.cut) return false;
        if (e.tankArmor) return Boom(w);
        if (e.vehicle) return Boom(w) || w.heavy;
        return true;
    }

    static float Resist(EnemyDef e, float dmg, bool boom)
    {
        if (e.resist > 0f) dmg *= Math.Max(0f, 1f - e.resist / 100f);
        if (boom && e.blast > 0f) dmg *= 1f + e.blast / 100f;
        return dmg;
    }

    float ToFoe(DFighter t, DWeapon w, float raw)
    {
        if (!CanHurt(t.def, w)) return 0f;
        if (w.anti && (t.d.sh > 0f || t.def.armored)) raw *= 2f;
        else if (t.def.armored) raw *= ArmorFactor;
        return Math.Max(1f, Resist(t.def, raw - t.def.defense, Boom(w)));
    }

    float Roll(float a, float b) { return a + (float)rnd.NextDouble() * Math.Max(0f, b - a); }

    DAct Strike(int who, int wi, int cell)
    {
        var u = U[who];
        var w = u.w[wi];
        var a = new DAct { k = "a", w = wi, c = cell };
        bool dose = w.useAmmo && u.d.dose > 0;
        if (dose) u.d.dose--;
        int n = U.Count;
        bool wall = Walled(who, wi, cell, a);
        for (int i = 0; i < n; i++)
        {
            var t = U[i];
            if (t.d.hp <= 0f) continue;
            if (w.gren ? CDist(Cell(t), cell) > 1 : Cell(t) != cell) continue;
            if (wall) { a.h.Add(new DHit { f = i, miss = true, wall = true, hp = t.d.hp, sh = t.d.sh }); continue; }
            if (t.def == null)
            {
                if (u.safe) continue;                               // granata o'zinikilarga ham tegadi
                a.h.Add(Hurt(i, (float)Math.Round(Roll(w.mn, w.mx)), true));
                continue;
            }
            if (!w.gren && rnd.NextDouble() * 100.0 < t.def.dodge - u.acc) { a.h.Add(new DHit { f = i, miss = true, hp = t.d.hp, sh = t.d.sh }); continue; }
            float dmg = (float)Math.Round(ToFoe(t, w, Roll(w.mn, w.mx)));
            var h = Hurt(i, dmg, true);
            if (t.d.hp > 0f)
            {
                if (Boom(w) && !t.boss) { t.d.stun = Math.Max(t.d.stun, 1); h.stun = true; }
                if (dmg > 0f && dose) { t.d.poison = DoseRounds; t.d.poisonD = DoseDmg; h.poison = true; }
                if (dmg > 0f && w.burn > 0f) { t.d.burn = BurnRounds; t.d.burnD = w.burn; h.burn = true; }
                if (dmg > 0f && w.bleed > 0f) { t.d.bleed = 2; t.d.bleedD = w.bleed; h.bleed = true; }
            }
            a.h.Add(h);
        }
        if (w.flash) foreach (var t in U) if (t.def != null && t.d.hp > 0f) t.d.blind = Math.Max(t.d.blind, 2);
        return a;
    }

    // ---------- raqiblar navbati ----------
    bool AnyPlayer() { for (int i = 0; i < Players; i++) if (U[i].d.hp > 0f) return true; return false; }
    bool AnyFoe() { for (int i = Players; i < U.Count; i++) if (U[i].d.hp > 0f) return true; return false; }

    int NearPlayer(int cell)
    {
        int best = -1, bd = int.MaxValue;
        for (int i = 0; i < Players; i++)
        {
            if (U[i].d.hp <= 0f) continue;
            int d = CDist(cell, Cell(U[i]));
            if (d < bd) { bd = d; best = i; }
        }
        return best;
    }

    bool Empty(int x, int y) { return In(x, y) && !blocked[y * W + x] && At(y * W + x) < 0; }

    void MoveFoe(int i, List<int> path, List<DAct> acts)
    {
        if (path.Count == 0) return;
        int to = path[path.Count - 1];
        U[i].d.x = to % W;
        U[i].d.y = to / W;
        acts.Add(new DAct { k = "m", u = i, p = path });
    }

    bool FoeReach(DFighter u, int from, int to)
    {
        return CDist(from, to) <= Math.Max(1, u.def.range);
    }

    bool Tick(int i, string kind, ref int rounds, float dmg, List<DAct> acts)
    {
        if (rounds <= 0) return true;
        rounds--;
        var a = new DAct { k = "s", t = kind, u = i, c = i };
        a.h.Add(Hurt(i, dmg, true));
        acts.Add(a);
        return U[i].d.hp > 0f;
    }

    public void Foes(List<DAct> acts)
    {
        for (int i = 0; i < Players; i++) if (U[i].d.cripple > 0) U[i].d.cripple--;
        var order = new List<int>();
        for (int i = Players; i < U.Count; i++) if (U[i].d.hp > 0f) order.Add(i);
        var near = new Dictionary<int, int>();
        foreach (int i in order) near[i] = CDist(Cell(U[i]), Cell(U[NearPlayer(Cell(U[i]))]));
        order.Sort((a, b) => near[a] != near[b] ? near[a].CompareTo(near[b]) : a.CompareTo(b));
        var claimed = new HashSet<int>();

        foreach (int i in order)
        {
            var u = U[i];
            var d = u.d;
            var e = u.def;
            if (d.hp <= 0f) continue;
            if (!AnyPlayer()) break;
            if (!Tick(i, "burn", ref d.burn, d.burnD, acts) || !Tick(i, "poison", ref d.poison, d.poisonD, acts) || !Tick(i, "bleed", ref d.bleed, d.bleedD, acts)) continue;
            if (d.stun > 0) { d.stun--; acts.Add(new DAct { k = "s", t = "stun", u = i, c = i }); continue; }
            if (e.ghost) { d.hp = 0f; d.gone = true; acts.Add(new DAct { k = "x", u = i }); continue; }
            d.turns++;
            if (e.ragePct > 0f && d.turns > 1 && d.turns - 1 <= e.rageRounds) d.rage *= 1f + e.ragePct / 100f;
            if (e.summonEvery > 0 && d.turns % e.summonEvery == 0) Summon(i, acts);
            if (e.flee && d.hp <= u.max * FleeHp && RunAway(i, acts)) continue;

            int t = NearPlayer(Cell(u));
            int goal = Cell(U[t]);
            if (e.kite && !e.flying) Kite(i, goal, acts);
            else if (e.flank && !e.flying) Flank(i, goal, claimed, acts);
            else Approach(i, goal, acts);

            // yo'lda boshqasi yaqinroq qolgan bo'lishi mumkin
            if (!FoeReach(u, Cell(u), goal))
                for (int k = 0; k < Players; k++) if (U[k].d.hp > 0f && FoeReach(u, Cell(u), Cell(U[k]))) { t = k; goal = Cell(U[k]); break; }
            if (FoeReach(u, Cell(u), goal)) Bite(i, t, acts);
            if (!AnyFoe()) break;
        }
        for (int i = Players; i < U.Count; i++) if (U[i].d.blind > 0) U[i].d.blind--;
    }

    void Approach(int i, int goal, List<DAct> acts)
    {
        var u = U[i];
        int[] prev;
        var dist = Free(() => Bfs(goal, out prev));
        var path = new List<int>();
        int cur = Cell(u);
        for (int s = 0; s < Math.Max(0, u.def.move) && !FoeReach(u, cur, goal); s++)
        {
            int best = -1, bd = u.def.flying ? CDist(cur, goal) : dist[cur];
            if (bd < 0) break;
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int x = cur % W + dx, y = cur / W + dy, c = y * W + x;
                    if (!In(x, y) || c == cur || At(c) >= 0 || (blocked[c] && !u.def.flying)) continue;
                    int nd = u.def.flying ? CDist(c, goal) : dist[c];
                    if (nd >= 0 && nd < bd) { bd = nd; best = c; }
                }
            if (best < 0) break;
            path.Add(best);
            cur = best;
        }
        MoveFoe(i, path, acts);
    }

    void Kite(int i, int goal, List<DAct> acts)
    {
        var u = U[i];
        int here = Cell(u), rng = Math.Max(1, u.def.range), best = here;
        int[] prev;
        var d = Bfs(here, out prev);
        float bs = float.MinValue;
        for (int c = 0; c < W * H; c++)
        {
            if (d[c] < 0 || d[c] > u.def.move) continue;
            int dist = CDist(c, goal);
            bool hit = dist <= rng;
            float s = (hit ? 100f : 0f) - Math.Abs(dist - rng) * 8f - d[c] * 0.5f + (Cover(c) ? 12f : 0f);
            if (dist <= 1 && rng > 1) s -= 40f;
            if (s > bs) { bs = s; best = c; }
        }
        if (best != here) MoveFoe(i, Path(prev, here, best), acts);
    }

    void Flank(int i, int goal, HashSet<int> claimed, List<DAct> acts)
    {
        var u = U[i];
        int here = Cell(u);
        if (CDist(here, goal) <= 1) { claimed.Add(here); return; }
        int[] prev;
        var d = Bfs(here, out prev);
        int best = -1, bd = int.MaxValue;
        for (int c = 0; c < W * H; c++)
            if (d[c] > 0 && CDist(c, goal) == 1 && !claimed.Contains(c) && d[c] < bd) { bd = d[c]; best = c; }
        if (best < 0)
        {
            bd = int.MaxValue;
            for (int c = 0; c < W * H; c++)
                if (d[c] > 0 && d[c] <= u.def.move && CDist(c, goal) < bd) { bd = CDist(c, goal); best = c; }
            if (best < 0) return;
        }
        claimed.Add(best);
        var p = Path(prev, here, best);
        if (p.Count > u.def.move) p.RemoveRange(u.def.move, p.Count - u.def.move);
        MoveFoe(i, p, acts);
    }

    bool RunAway(int i, List<DAct> acts)
    {
        var u = U[i];
        int here = Cell(u), best = -1, bd = int.MaxValue;
        int[] prev;
        var d = Bfs(here, out prev);
        for (int c = 0; c < W * H; c++)
        {
            int x = c % W, y = c / W;
            if (d[c] < 0 || (x > 0 && y > 0 && x < W - 1 && y < H - 1)) continue;
            if (d[c] < bd) { bd = d[c]; best = c; }
        }
        if (best < 0) return false;
        int steps = Math.Max(1, u.def.move);
        if (bd > 0)
        {
            var p = Path(prev, here, best);
            if (p.Count > steps) p.RemoveRange(steps, p.Count - steps);
            MoveFoe(i, p, acts);
        }
        if (bd > steps) return false;
        u.d.hp = 0f;
        u.d.gone = true;
        acts.Add(new DAct { k = "x", u = i });
        return true;
    }

    void Summon(int i, List<DAct> acts)
    {
        var e = U[i].def;
        if (FoeDef(e.summonId) == null) return;
        int alive = 0;
        foreach (var o in U) if (o.summoned && o.d.hp > 0f) alive++;
        int n = Math.Min(e.summonCount, MaxSummoned - alive);
        var cells = new List<int>();
        for (int r = 1; r <= 2 && cells.Count < n; r++)
            for (int dy = -r; dy <= r; dy++)
                for (int dx = -r; dx <= r; dx++)
                {
                    int x = U[i].d.x + dx, y = U[i].d.y + dy;
                    if (Math.Max(Math.Abs(dx), Math.Abs(dy)) == r && Empty(x, y)) cells.Add(y * W + x);
                }
        for (int k = 0; k < cells.Count && k < n; k++)
        {
            AddFoe(e.summonId, cells[k]);
            acts.Add(new DAct { k = "n", u = i, t = e.summonId, c = cells[k] });
        }
    }

    float FoeDmg(DFighter u)
    {
        var e = u.def;
        float raw = e.dmgMax > 0f ? Roll(e.dmgMin, e.dmgMax) : e.attack * Roll(0.8f, 1.2f);
        return Math.Max(1f, raw * u.d.rage);
    }

    void Bite(int i, int t, List<DAct> acts)
    {
        var u = U[i];
        var e = u.def;
        var p = U[t];
        int goal = Cell(p), from = Cell(u);
        var a = new DAct { k = "a", u = i, w = -1, c = goal };
        acts.Add(a);
        if (e.explosive) BreakAround(goal, a);
        else if (!e.flying && e.range > 1 && CDist(from, goal) > 1)
        {
            a.o = FireLine.Stop(from, goal, W, cover, rnd.NextDouble);
            if (a.o >= 0)
            {
                if (e.Breaker) Break(a.o, a);
                a.h.Add(new DHit { f = t, miss = true, wall = true, hp = p.d.hp, sh = p.d.sh });
                return;
            }
        }
        if (e.explosive)
            for (int k = 0; k < U.Count; k++)
            {
                var o = U[k];
                if (k == t || k == i || o.d.hp <= 0f || CDist(Cell(o), goal) > 1) continue;
                if (o.def == null) a.h.Add(Hurt(k, (float)Math.Round(FoeDmg(u)), true));
                else if (!o.def.Stops(false, true))
                {
                    var h = Hurt(k, (float)Math.Round(Math.Max(1f, Resist(o.def, FoeDmg(u) - o.def.defense, true))), true);
                    if (!o.boss && o.d.hp > 0f) { o.d.stun = Math.Max(o.d.stun, 1); h.stun = true; }
                    a.h.Add(h);
                }
            }
        if (u.d.blind > 0 || rnd.NextDouble() * 100.0 < p.dodge) { a.h.Add(new DHit { f = t, miss = true, hp = p.d.hp, sh = p.d.sh }); return; }
        float dmg = FoeDmg(u);
        if (e.pierce && p.d.sh > 0f) dmg *= 2f;
        var hit = Hurt(t, (float)Math.Round(dmg), true);
        a.h.Add(hit);
        if (p.d.hp <= 0f) return;
        if (e.poisonDmg > 0f) { p.d.poison = Math.Max(p.d.poison, e.poisonRounds); p.d.poisonD = Math.Max(p.d.poisonD, e.poisonDmg); hit.poison = true; }
        if (e.bleedDmg > 0f) { p.d.bleed = Math.Max(p.d.bleed, e.bleedRounds); p.d.bleedD = Math.Max(p.d.bleedD, e.bleedDmg); hit.bleed = true; }
        if (e.crippleRounds > 0) { p.d.cripple = e.crippleRounds; hit.cripple = true; }
        if (e.freeze > p.d.frost) p.d.frost = e.freeze;

        int now = CDist(from, goal), to = -1;
        if (e.tongue && now > 1)
        {
            int bd = int.MaxValue;
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int x = p.d.x + dx, y = p.d.y + dy;
                    if (!Empty(x, y) || Cheb(u.d.x, u.d.y, x, y) >= now) continue;
                    int q = (x - u.d.x) * (x - u.d.x) + (y - u.d.y) * (y - u.d.y);
                    if (q < bd) { bd = q; to = y * W + x; }
                }
        }
        else if (e.knockback)
        {
            int x = p.d.x + Math.Sign(p.d.x - u.d.x), y = p.d.y + Math.Sign(p.d.y - u.d.y);
            if (Empty(x, y)) to = y * W + x;
        }
        if (to < 0) return;
        p.d.x = to % W;
        p.d.y = to / W;
        acts.Add(new DAct { k = "g", u = t, p = new List<int> { to } });
    }

    // ---------- kompyuter boshqargan o'yinchi ----------
    float Expect(int who, int wi, int t)
    {
        var w = U[who].w[wi];
        var f = U[t];
        float one = ToFoe(f, w, (w.mn + w.mx) * 0.5f);
        if (one <= 0f) return 0f;
        one *= 1f - (w.gren ? 0f : Math.Max(0f, Math.Min(100f, f.def.dodge - U[who].acc)) / 100f);
        return one + w.burn + w.bleed;
    }

    float RaidWorth(int who, int from, int wi, int t, int ap)
    {
        var u = U[who];
        var w = u.w[wi];
        int to = Cell(U[t]), dist = CDist(from, to);
        if (dist > w.rng || !HasAmmo(who, wi) || w.cost > ap) return 0f;
        if (w.rng <= 1 && U[t].def.flying) return 0f;
        if (w.gren && !u.safe)
        {
            if (dist <= 1) return 0f;
            for (int i = 0; i < Players; i++) if (i != who && U[i].d.hp > 0f && CDist(Cell(U[i]), to) <= 1) return 0f;
        }
        int shots = ap / Math.Max(1, w.cost);
        if (w.useAmmo) shots = Math.Min(shots, u.d.ammo[wi] / Math.Max(1, w.per));
        float left = U[t].d.hp + U[t].d.sh, one = Expect(who, wi, t) * (float)(Direct(from, w, to) ? FireLine.Pass(from, to, W, cover) : 1.0), v = Math.Min(left, one * shots);
        if (w.gren)
            for (int i = Players; i < U.Count; i++)
                if (i != t && U[i].d.hp > 0f && CDist(Cell(U[i]), to) <= 1) v += Math.Min(U[i].d.hp + U[i].d.sh, Expect(who, wi, i) * shots);
        if (one * shots >= left) v *= 1.4f;                         // tugatib qo'yish afzal
        return v;
    }

    float BestShot(int who, int from, int ap, out int wi, out int target)
    {
        wi = target = -1;
        float best = 0f;
        for (int i = 0; i < U[who].w.Count; i++)
            for (int t = Players; t < U.Count; t++)
            {
                if (U[t].d.hp <= 0f) continue;
                float v = RaidWorth(who, from, i, t, ap);
                if (v > best) { best = v; wi = i; target = t; }
            }
        return best;
    }

    void RaidBot(int who, List<DAct> acts)
    {
        var u = U[who];
        int me = Cell(u), best = me, near = -1, nd = int.MaxValue;
        for (int t = Players; t < U.Count; t++)
            if (U[t].d.hp > 0f && CDist(me, Cell(U[t])) < nd) { nd = CDist(me, Cell(U[t])); near = t; }
        if (near < 0) return;
        int[] prev;
        var dist = Bfs(me, out prev);
        int[] pf;
        var far = Free(() => Bfs(Cell(U[near]), out pf));
        int move = MoveOf(who);
        float bs = float.MinValue;
        int wi, target;
        float unit = 1f;
        foreach (var w in u.w) unit = Math.Max(unit, (w.mn + w.mx) * 0.02f);
        for (int c = 0; c < W * H; c++)
        {
            if (dist[c] < 0 || dist[c] > move || (c != me && u.d.ap < MoveCost)) continue;
            float v = BestShot(who, c, u.d.ap - (c != me ? MoveCost : 0), out wi, out target);
            int crowd = 0, gap = int.MaxValue;
            for (int t = Players; t < U.Count; t++)
                if (U[t].d.hp > 0f) { int g = CDist(c, Cell(U[t])); gap = Math.Min(gap, g); if (g <= 1) crowd++; }
            float s = v > 0f ? 1000f * unit + v + (Math.Min(gap, 4) - crowd * 2f) * unit : -Math.Max(0, far[c] < 0 ? 50 : far[c]) * unit;
            s -= dist[c] * 0.1f * unit;
            if (s > bs) { bs = s; best = c; }
        }
        if (best != me) acts.Add(Move(who, Path(prev, me, best)));
        for (int guard = 0; guard < 15 && u.d.hp > 0f && AnyFoe(); guard++)
        {
            if (BestShot(who, Cell(u), u.d.ap, out wi, out target) <= 0f || WhyNoHit(who, wi, Cell(U[target])) != null) break;
            acts.Add(Attack(who, wi, Cell(U[target])));
        }
    }
}
