using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Guruh bo'lib hujum: jangdan oldingi «Raqiblar» oynasi, sheriklarni taklif qilish va jang oxiri.
// Tartib: raqiblar oynasi -> (sheriklar) -> qurol tanlash -> jang. Sherik bo'lmasa, avvalgi yakka jang boshlanadi.
// Taklif qilish mumkin: 10 km ichidagi har kim yoki qayerdaligidan qat'i nazar o'yindagi klandosh. Jami 5 kishi.
// O'lja guruhdagilar soniga bo'linadi, qoldig'i berilmaydi. O'q, zirh va sog'liq haqiqiy sarflanadi.
// Bazada: raids/{id} = a boshliq, s vaqt, e jang turi, r o'lja kaliti, n joy nomi, p/{uid} qatnashchilar,
// go boshlanish paketi, t/{n} navbatlar, q/{uid} chiqib ketganlar, c/{id} jang chati.
public class RaidSystem : MonoBehaviour
{
    public const int MaxParty = 5;
    const float InviteSeconds = 45f, GuestSeconds = 40f, GuestWait = 240f;

    [Serializable] public class GoPack { public int v; public string lair = "", enc = ""; public DField f; public List<DFighter> u = new List<DFighter>(); }
    [Serializable] class RaidRaw { public string a = ""; public string e = ""; public string r = ""; public string n = ""; }
    [Serializable] class GuestRaw { public string n = ""; public int l = 1; public int s; public string w = ""; }

    class Guest { public string uid, name; public int level, state; public float at; public DFighter fighter; }     // 0 taklif, 1 qabul qildi, 2 tayyor, 3 rad etdi, 4 javob bermadi

    public static RaidSystem Instance { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Create()
    {
        if (Instance != null) return;
        var go = new GameObject("RaidSystem");
        DontDestroyOnLoad(go);
        Instance = go.AddComponent<RaidSystem>();
    }

    static bool Preview
    {
        get
        {
#if UNITY_EDITOR
            return !CloudSave.SignedIn;
#else
            return false;
#endif
        }
    }

    static string MyId { get { return Preview ? "men_sinov" : CloudSave.UserId; } }
    static string MyName { get { return OnlinePlayers.Clean(GameSettings.PlayerName); } }
    static float Now { get { return Time.realtimeSinceStartup; } }

    TravelController travel;
    SurvivalStats stats;
    EncounterSystem encounters;
    ProgressionSystem prog;
    LoadoutWindow loadout;

    // boshliq holati
    EncounterDef enc;
    string lairId = "", title = "", raidId = "";
    bool canInvite, guestMode, armed, launching, opening;
    Action onSolo, onCancel;
    Action<bool> onDone;                    // guruh jangi tugadi (in tozalandimi)
    readonly List<Guest> guests = new List<Guest>();
    float nextPoll;
    bool polling;

    void OnEnable() { SceneManager.sceneLoaded += OnScene; Find(); }
    void OnDisable() { SceneManager.sceneLoaded -= OnScene; }

    void OnScene(Scene s, LoadSceneMode m)
    {
        StopAllCoroutines();
        polling = launching = opening = false;
        CloseWindow();
        guests.Clear();
        if (raidId.Length > 0) DuelInvites.Forget("raids/" + raidId, 0f);
        raidId = "";
        enc = null;
        Find();
    }

    void Find()
    {
        travel = FindFirstObjectByType<TravelController>();
        stats = FindFirstObjectByType<SurvivalStats>();
        encounters = FindFirstObjectByType<EncounterSystem>();
        prog = FindFirstObjectByType<ProgressionSystem>();
        loadout = FindFirstObjectByType<LoadoutWindow>();
        DuelCore.FindFoe = EncounterDatabase.GetEnemy;
    }

    int Level { get { return Mathf.Max(1, prog != null ? prog.Level : 1); } }
    int Party { get { int n = 1; foreach (var g in guests) if (g.state <= 2) n++; return n; } }

    // ---------- boshliq: raqiblar oynasi ----------
    // solo: sheriksiz davom etish (qurol tanlash EncounterSystem da ochiladi); done: guruh jangi tugaganda
    public bool Open(EncounterDef e, string name, string lair, Action solo, Action cancel, Action<bool> done)
    {
        if (e == null || win != null || travel == null || travel.locked) return false;
        enc = e;
        title = name;
        lairId = lair ?? "";
        onSolo = solo;
        onCancel = cancel;
        onDone = done;
        canInvite = !GridBattle.AllyActive && (CloudSave.SignedIn || Preview);
        guestMode = false;
        armed = false;
        guests.Clear();
        raidId = "";
        travel.locked = true;
        OnlinePlayers.RefreshNow();
        ShowWindow();
        return true;
    }

    void Cancel()
    {
        CloseWindow();
        DropRaid();
        enc = null;
        if (travel != null) travel.locked = false;
        var c = onCancel;
        onCancel = null;
        if (c != null) c();
    }

    void DropRaid()
    {
        foreach (var g in guests) if (g.state <= 1) DuelInvites.Later("DELETE", "inv/" + g.uid + "/" + MyId, null, 0f);
        if (raidId.Length > 0 && !Preview) DuelInvites.Forget("raids/" + raidId, 0f);
        raidId = "";
        guests.Clear();
    }

    void Go()
    {
        if (launching || opening) return;
        if (Party < 2) { Solo(); return; }
        if (armed || loadout == null) { StartCoroutine(Launch()); return; }     // qurol tanlangan, lekin jang boshlanmay qolgan edi
        root.SetActive(false);
        loadout.Open(enc.name, () => { if (win != null) StartCoroutine(AfterLoadout()); });
    }

    void Solo()
    {
        CloseWindow();
        DropRaid();
        enc = null;
        travel.locked = false;
        encounters.skipLoadout = armed;         // qurol allaqachon tanlangan bo'lsa, qayta so'ralmaydi
        var s = onSolo;
        onSolo = null;
        if (s != null) s();
    }

    string Pending()
    {
        var l = new List<string>();
        foreach (var g in guests) if (g.state < 2) l.Add(g.name + ": " + StateText(g.state));
        return string.Join("\n", l.ToArray());
    }

    // qurol tanlandi: raqiblar oynasiga qaytmasdan jangga kiriladi. Kimdir hali tayyor bo'lmasa, qisqa kutish oynasi chiqadi
    IEnumerator AfterLoadout()
    {
        armed = true;
        dirty = true;
        bool skip = false;
        float end = Now + InviteSeconds;
        while (win != null && !skip && Now < end)
        {
            string who = Pending();
            if (who.Length == 0) break;
            if (box == null) ShowBox("Sheriklar kutilmoqda", "Kutmay boshlash", () => skip = true, "Chekinish", Cancel);
            boxText.text = who + "\n\n" + Mathf.CeilToInt(end - Now);
            yield return null;
        }
        CloseBox();
        if (win == null) yield break;           // chekindi
        bool ready = false;
        foreach (var g in guests) if (g.state == 2) ready = true;
        if (!ready) { Solo(); yield break; }
        yield return Launch();
        if (win != null) root.SetActive(true);  // jang boshlanmadi (internet): qayta urinish uchun
    }

    // ---------- kichik kutish oynasi ----------
    GameObject box;
    Text boxText;

    void CloseBox()
    {
        if (box != null) Destroy(box);
        box = null;
    }

    void ShowBox(string head, string b1, UnityEngine.Events.UnityAction a1, string b2, UnityEngine.Events.UnityAction a2)
    {
        CloseBox();
        var art = WindowArt.Message;
        box = UiKit.MakeCanvas("RaidWait", 31).gameObject;
        var back = UiKit.NewImage("Back", box.transform, new Color(0f, 0f, 0f, 0.6f), null);
        UiKit.Place(back.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        var p = art.Make(back.transform);
        UiKit.PlaceFixed(p.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, art.Size(900f));
        art.Put(Label(p.transform, head, 42, WindowArt.Ink).rectTransform, 80f, 66f, 948f, 142f);
        boxText = Label(p.transform, "", 34, WindowArt.Ink);
        art.Put(boxText.rectTransform, 90f, 240f, 1064f, 554f);
        art.Button(p.transform, "", a2, 20, WindowArt.Ink, 1000f, 52f, 1106f, 154f, out Image xb);
        if (b1 != null) BoxButton(p.transform, b1, a1, "Icons/ui_btn_green", 610f, 1010f);
        BoxButton(p.transform, b2, a2, "Icons/ui_btn_light", b1 != null ? 146f : 398f, b1 != null ? 546f : 758f);
    }

    static void BoxButton(Transform p, string label, UnityEngine.Events.UnityAction act, string skin, float x0, float x1)
    {
        Image bg;
        var t = UiKit.MakeButton(p, label, act, 34, out bg);
        DuelBattle.Skin(bg, t, IconDatabase.Load(skin));
        WindowArt.Message.Put(bg.rectTransform, x0, 632f, x1, 718f);
    }

    static string J(string key, string v) { return DuelLink.Quote(key) + ":" + DuelLink.Quote(v); }
    const string Stamp = "{\".sv\":\"timestamp\"}";

    void Invite(OnlinePlayers.Other o)
    {
        if (Party >= MaxParty) { Toast.Show("Guruh to'ldi: ko'pi bilan " + MaxParty + " kishi"); return; }
        var was = guests.Find(g => g.uid == o.uid);
        if (was != null && was.state <= 2) return;
        if (was != null) guests.Remove(was);
        var n = new Guest { uid = o.uid, name = o.name, level = o.level, at = Now };
        guests.Add(n);
        dirty = true;
        if (Preview) { StartCoroutine(FakeGuest(n)); return; }
        StartCoroutine(InviteRun(n));
    }

    // taklifni qaytarib olish yoki qabul qilgan odamni guruhdan chiqarish
    void Remove(Guest g)
    {
        if (launching || !guests.Remove(g)) return;
        dirty = true;
        Toast.Show(g.name + " guruhdan chiqarildi", 2f);
        if (Preview || raidId.Length == 0) return;
        DuelInvites.Later("DELETE", "raids/" + raidId + "/p/" + g.uid, null, 0f);
        DuelInvites.Later("DELETE", "inv/" + g.uid + "/" + MyId, null, 0f);
    }

    IEnumerator InviteRun(Guest g)
    {
        while (opening) yield return null;
        opening = true;
        bool ok = true;
        string me = MyId;
        if (raidId.Length == 0)
        {
            string id = Guid.NewGuid().ToString("N");
            ok = false;
            PlayerPrefs.SetString("duel_old", "raids/" + id);
            yield return DuelInvites.Ask("PUT", "raids/" + id, "{" + J("a", me) + ",\"s\":" + Stamp + "," + J("e", enc.id) + "," + J("r", lairId.Length > 0 ? lairId : "-") + "," + J("n", title) + "}", (o, s) => ok = o);
            if (win == null || enc == null) { opening = false; if (ok) DuelInvites.Forget("raids/" + id, 0f); yield break; }     // shu orada chekindi
            if (ok) raidId = id;
        }
        if (ok)
        {
            string body = "{\"raids/" + raidId + "/p/" + g.uid + "\":{" + J("n", g.name) + ",\"l\":" + g.level + ",\"s\":0}," +
                          "\"inv/" + g.uid + "/" + me + "\":{" + J("d", raidId) + "," + J("n", MyName) + ",\"l\":" + Level + "," + J("k", "r") + ",\"t\":" + Stamp + "}}";
            yield return DuelInvites.Ask("PATCH", "", body, (o, s) => ok = o);
        }
        opening = false;
        if (win == null) yield break;
        if (!guests.Contains(g))        // yuborilayotganda chiqarib yuborildi
        {
            if (ok && !guests.Exists(x => x.uid == g.uid))
            {
                DuelInvites.Later("DELETE", "raids/" + raidId + "/p/" + g.uid, null, 0f);
                DuelInvites.Later("DELETE", "inv/" + g.uid + "/" + me, null, 0f);
            }
            yield break;
        }
        if (!ok) { guests.Remove(g); Toast.Show("Taklif yuborilmadi. Internetni tekshiring"); }
        dirty = true;
        nextPoll = Now + 1.5f;
    }

    IEnumerator Poll()
    {
        polling = true;
        string text = "";
        bool ok = false;
        yield return DuelInvites.Ask("GET", "raids/" + raidId + "/p", null, (o, s) => { ok = o; text = s; });
        polling = false;
        nextPoll = Now + 2f;
        if (!ok || raidId.Length == 0) yield break;
        var got = Guests(text);
        foreach (var g in guests)
        {
            GuestRaw r;
            if (!got.TryGetValue(g.uid, out r) || g.state > 2) continue;
            int s = Mathf.Clamp(r.s, 0, 3);
            if (s == 0 && Now - g.at > InviteSeconds) { s = 4; DuelInvites.Later("DELETE", "raids/" + raidId + "/p/" + g.uid, null, 0f); }
            if (s == g.state) continue;
            if (s == 2)
            {
                g.fighter = DuelLink.Read<DFighter>(r.w);
                if (!DuelInvites.Fix(g.fighter)) { g.state = 4; dirty = true; Toast.Show(g.name + ": o'yin versiyalari mos emas"); continue; }
                Toast.Show(g.name + " jangga tayyor", 2.5f);
            }
            if (s == 3) Toast.Show(g.name + " rad etdi", 2.5f);
            g.state = s;
            dirty = true;
        }
    }

    // {"uid":{"l":..,"n":"..","s":..,"w":"<ichida qavslar bor matn>"}}
    static Dictionary<string, GuestRaw> Guests(string json)
    {
        var res = new Dictionary<string, GuestRaw>();
        foreach (Match m in Regex.Matches(json ?? "", "\"([A-Za-z0-9_-]{6,64})\"\\s*:\\s*(\\{(?:[^{}\"]|\"(?:[^\"\\\\]|\\\\.)*\")*\\})"))
        {
            var r = DuelLink.Read<GuestRaw>(m.Groups[2].Value);
            if (r != null) res[m.Groups[1].Value] = r;
        }
        return res;
    }

    static string StateText(int s)
    {
        switch (s)
        {
            case 0: return "taklif yuborildi";
            case 1: return "qurol tanlayapti";
            case 2: return "jangga tayyor";
            case 3: return "rad etdi";
            default: return "javob bermadi";
        }
    }

    // ---------- jangni boshlash ----------
    IEnumerator Launch()
    {
        launching = true;
        dirty = true;
        var pack = new GoPack { v = DuelCore.Version, lair = lairId, enc = enc.id };
        var me = DuelInvites.Instance != null ? DuelInvites.Instance.Fighter(MyId) : null;
        if (me == null) { launching = false; yield break; }
        DuelInvites.Fix(me);
        pack.u.Add(me);
        foreach (var g in guests) if (g.state == 2 && g.fighter != null) { g.fighter.uid = g.uid; pack.u.Add(g.fighter); }
        var core = Setup(pack, true);
        bool ok = Preview;
        for (int i = 0; i < 3 && !ok; i++)
            yield return DuelInvites.Ask("PUT", "raids/" + raidId + "/go", DuelLink.Quote(JsonUtility.ToJson(pack)), (o, s) => ok = o || (i > 0 && s.Contains("Permission denied")));     // javobi yo'qolgan birinchi urinish yozib bo'lgan
        launching = false;
        if (!ok) { Toast.Show("Jang boshlanmadi. Internetni tekshiring", 3f); dirty = true; yield break; }
        foreach (var g in guests) if (g.state <= 1) DuelInvites.Later("DELETE", "inv/" + g.uid + "/" + MyId, null, 0f);
        CloseWindow();
        guests.Clear();
        var link = new DuelLink(Preview ? null : "raids/" + raidId, MyId, "", true);
        raidId = "";
        enc = null;
        travel.locked = false;
        DuelBattle.BeginRaid(link, core, 0, Ended);
        endLair = pack.lair;
        endEnc = pack.enc;
        endHost = true;
    }

    // paketdan jang holatini yig'adi; boshliqda maydon va joylar ham shu yerda tanlanadi
    DuelCore Setup(GoPack p, bool fresh)
    {
        var e = EncounterOf(p.enc);
        if (e == null) return null;
        if (fresh)
        {
            bool first = true;
            foreach (var m in e.members)
                for (int i = 0; i < m.count; i++) { p.u.Add(DuelCore.MakeFoe(m.enemy, e.boss && first)); first = false; }
            int foes = 0;
            foreach (var u in p.u) if (u.foe.Length > 0) foes++;
            DuelCore c = null;
            for (int t = 0; t < 30; t++)
            {
                p.f = Field(e, t < 28, p.u.Count);
                c = new DuelCore(p.f, p.u, Environment.TickCount);
                if (c.RoomFor(foes)) break;
            }
            c.PlaceRaid();
            return c;
        }
        foreach (var u in p.u)
        {
            if (u == null || u.d == null || u.d.ammo == null || u.d.x < 0 || u.d.y < 0 || u.d.x >= p.f.W || u.d.y >= p.f.H) return null;
            if (u.foe == null || u.foe.Length == 0) { var keep = u.d.Copy(); if (!DuelInvites.Fix(u)) return null; u.d = keep; continue; }
            u.def = EncounterDatabase.GetEnemy(u.foe);
            if (u.def == null) return null;
        }
        return new DuelCore(p.f, p.u, Environment.TickCount);
    }

    DField Field(EncounterDef e, bool solid, int units)
    {
        int b = Mathf.Clamp(travel.CurrentBiome, 0, 4);
        string region = travel.CurrentRegion != null ? travel.CurrentRegion.id : null;
        bool swamp = travel.CurrentBiomeId == 3 || (e.family != null && e.family.StartsWith("swamp_"));
        int fw = Mathf.Max(9, e.gridW), fh = Mathf.Max(9, e.gridH);
        DuelCore.SizeFor(units, ref fw, ref fh);
        var f = new DField { W = fw, H = fh, biome = b, field = !swamp ? 0 : travel.CurrentRad ? 2 : 1 };
        var g = encounters.gridBattle;
        float dens = g.obstacleDensity.Length > 0 ? g.obstacleDensity[Mathf.Clamp(b, 0, g.obstacleDensity.Length - 1)] : 0.1f;
        for (int c = 0; c < f.W * f.H; c++)
        {
            int x = c % f.W, y = c / f.W;
            if (y <= 1 && Mathf.Abs(x - f.W / 2) <= 2 * DuelCore.Gap(f.W) + 1) continue;
            float r = UnityEngine.Random.value;
            bool block = r < dens;
            if (block && !solid) continue;
            if (!block && r > dens + 0.08f) continue;
            var s = SceneryDatabase.Random(b, region, block, f.field);
            if (s == null) continue;
            (block ? f.oc : f.dc).Add(c);
            (block ? f.oid : f.did).Add(s.id);
        }
        return f;
    }

    static EncounterDef EncounterOf(string id)
    {
        foreach (var x in EncounterDatabase.All) if (x.id == id) return x;
        return null;
    }

    // ---------- mehmon ----------
    int answer;
    float guestEnd;

    public IEnumerator Invited(DuelInvites.InvRaw r, string from)
    {
        if (travel == null || travel.locked || win != null || !Regex.IsMatch(r.d, "^[A-Za-z0-9]{8,40}$")) yield break;
        string path = "raids/" + r.d, me = MyId;
        RaidRaw raw = null;
        yield return DuelInvites.Ask("GET", path, null, (ok, s) => { if (ok) raw = DuelLink.Read<RaidRaw>(s); });
        var e = raw != null ? EncounterOf(raw.e) : null;
        if (e == null || raw.a != from || travel.locked) yield break;
        enc = e;
        title = OnlinePlayers.Clean(r.n) + " sizni jangga chaqirmoqda";
        lairId = raw.r;
        guestMode = true;
        canInvite = armed = false;
        guests.Clear();
        hostName = OnlinePlayers.Clean(r.n);
        hostLevel = Mathf.Max(1, r.l);
        answer = 0;
        guestEnd = Now + GuestSeconds;
        travel.locked = true;
        ShowWindow();
        while (answer == 0 && Now < guestEnd && win != null) yield return null;
        DuelInvites.Later("DELETE", "inv/" + me + "/" + from, null, 0f);
        if (answer != 1)
        {
            DuelInvites.Later("PATCH", path + "/p/" + me, "{\"s\":3}", 0f);
            GuestOut(null);
            yield break;
        }
        bool good = false;
        yield return DuelInvites.Ask("PATCH", path + "/p/" + me, "{\"s\":1}", (ok, s) => good = ok);
        if (!good) { GuestOut("Taklif eskirgan"); yield break; }

        // qurol tanlash
        bool ready = loadout == null;
        root.SetActive(false);
        if (loadout != null) loadout.Open(enc.name, () => ready = true);
        while (!ready) yield return null;
        var f = DuelInvites.Instance.Fighter(me);
        good = false;
        for (int i = 0; i < 3 && !good && f != null; i++)
            yield return DuelInvites.Ask("PATCH", path + "/p/" + me, "{\"s\":2," + J("w", JsonUtility.ToJson(f)) + "}", (ok, s) => good = ok);
        if (!good) { GuestOut("Jang boshlangan yoki bekor qilingan"); yield break; }
        armed = true;
        answer = 0;
        guestEnd = Now + GuestWait;
        ShowBox("Siz tayyorsiz", null, null, "Chiqish", () => answer = 2);
        boxText.text = hostName + " jangni boshlashini kuting";

        GoPack pack = null;
        int misses = 0;
        while (pack == null)
        {
            if (answer == 2 || Now > guestEnd)
            {
                DuelInvites.Later("PATCH", path + "/p/" + me, "{\"s\":3}", 0f);
                GuestOut(null);
                yield break;
            }
            string text = null;
            bool denied = false;
            yield return DuelInvites.Ask("GET", path + "/go", null, (ok, s) => { if (ok) text = s; else denied = s.Contains("Permission denied"); });
            if (denied && ++misses >= 2) { GuestOut("Boshliq sizni guruhdan chiqardi yoki jangni bekor qildi"); yield break; }
            if (text != null) { misses = 0; string t = DuelLink.Unquote(text); if (t.Length > 0) { pack = DuelLink.Read<GoPack>(t); if (pack == null) { GuestOut("Jang ma'lumoti buzuq"); yield break; } } }
            if (pack == null) yield return new WaitForSecondsRealtime(1.5f);
        }
        int my = pack.u != null ? pack.u.FindIndex(u => u != null && u.uid == me) : -1;
        if (my < 0) { GuestOut("Jang sizsiz boshlandi"); yield break; }
        DuelCore core = pack.v == DuelCore.Version && pack.f != null && pack.f.W >= 5 && pack.f.W <= 21 && pack.f.H >= 5 && pack.f.H <= 21 ? Setup(pack, false) : null;
        if (core == null) { GuestOut("O'yin versiyalari mos emas"); yield break; }
        CloseWindow();
        enc = null;
        travel.locked = false;
        endLair = pack.lair;
        endEnc = pack.enc;
        endHost = false;
        DuelBattle.BeginRaid(new DuelLink(path, me, "", false), core, my, Ended);
    }

    void GuestOut(string why)
    {
        CloseWindow();
        enc = null;
        if (travel != null && (stats == null || !stats.IsDead)) travel.locked = false;
        if (why != null) Toast.Show(why, 3f);
    }

    // ---------- jang tugadi ----------
    string endLair = "", endEnc = "";
    bool endHost;

    void Ended(bool win, bool left, DuelCore core, int me, HashSet<int> used)
    {
        var u = core.U[me];
        string note = encounters.gridBattle.ApplyRaid(encounters, u, used, endEnc);
        bool alive = stats == null || !stats.IsDead;
        bool good = win && !left;               // jamoa yutdi va oxirigacha qoldi
        if (good)
        {
            var dead = new List<EnemyDef>();
            for (int i = core.Players; i < core.U.Count; i++)
            {
                var f = core.U[i];
                if (f.d.hp > 0f || f.d.gone || f.def == null) continue;
                if (alive) encounters.ReportKill(f.def);
                if (!f.summoned) dead.Add(f.def);
            }
            var lair = BossLairSystem.Instance != null ? BossLairSystem.Instance.Find(endLair) : null;
            // hamma telefonda jami o'lja bir xil chiqishi uchun: urug' jangning o'zidan olinadi
            int seed = 17;
            foreach (var x in core.U) if (x.foe.Length == 0) foreach (char ch in x.uid) seed = unchecked(seed * 31 + ch);
            foreach (int c in core.F.oc) seed = unchecked(seed * 31 + c);
            note = encounters.ShareLoot(dead, ConvoySystem.LootOf(endLair) ?? (lair != null ? lair.loot : ""), core.Players, seed, !alive) + (note.Length > 0 ? "\n" + note : "");
            Toast.Show(alive ? "G'alaba! O'ljadan ulushingiz Qidirish oynasida, yerda"
                             : "Jamoa g'alaba qildi! Siz yiqildingiz: ulushingizning 50% i shu joyda, yerda qoldi", 5f);
        }
        else if (left) Toast.Show("Jangdan chiqdingiz. O'lja berilmaydi", 3f);
        if (note.Length > 0 && stats != null && alive) stats.SetNote(note);
        var d = onDone;
        onDone = null;
        if (endHost && d != null) d(good);
        var save = FindFirstObjectByType<SaveSystem>();
        if (save != null) save.Save(false);
    }

    // ---------- oyna ----------
    GameObject win, root;
    Transform plate;
    RectTransform foesRt, sideRt;
    Text rightText, okText, warnText, noteText, closeText;
    Button okBtn;
    bool dirty, picking;
    string hostName = "", listSig = "";
    int hostLevel;
    float nextList;

    void CloseWindow()
    {
        CloseBox();
        if (win != null) Destroy(win);
        win = null;
    }

    void Update()
    {
        if (win == null || travel == null) return;
        if (!guestMode)
        {
            if (stats != null && stats.IsDead) { Cancel(); return; }
            if (!Preview && raidId.Length > 0 && !polling && !launching && Now >= nextPoll) StartCoroutine(Poll());
        }
        if (!root.activeSelf) return;
        if (picking && Now >= nextList)
        {
            nextList = Now + 2f;
            string sig = "";
            foreach (var o in Candidates()) sig += o.uid + "|";
            if (sig != listSig) { listSig = sig; dirty = true; }
        }
        if (guestMode && !armed) okText.text = "Qabul qilish (" + Mathf.Max(0, Mathf.CeilToInt(guestEnd - Now)) + ")";
        if (dirty) { dirty = false; Fill(); }
    }

    void ShowWindow()
    {
        var art = WindowArt.Parcel;
        win = UiKit.MakeCanvas("RaidUI", 29).gameObject;
        var back = UiKit.NewImage("Back", win.transform, new Color(0f, 0f, 0f, 0.6f), null);
        root = back.gameObject;
        UiKit.Place(back.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        var p = art.Make(back.transform);
        UiKit.PlaceFixed(p.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, art.Size(1400f));
        plate = p.transform;
        art.Put(Label(plate, title, 40, WindowArt.Ink).rectTransform, 325f, 46f, 832f, 108f);
        art.Put(Label(plate, "Raqiblar", 28, WindowArt.Ink).rectTransform, 92f, 190f, 542f, 236f);
        rightText = Label(plate, "", 28, WindowArt.Ink);
        art.Put(rightText.rectTransform, 758f, 190f, 1066f, 236f);
        foesRt = List(art, 62f, 272f, 572f, 520f, true);
        sideRt = List(art, 728f, 272f, 1096f, 596f, false);
        noteText = Label(plate, "", 26, WindowArt.Ink);
        art.Put(noteText.rectTransform, 745f, 330f, 1080f, 560f);

        // ogohlantirish: sariq undov va qizil yozuv
        var strip = UiKit.NewImage("Warn", plate, new Color(1f, 0.93f, 0.7f, 0.65f), null);
        strip.raycastTarget = false;
        art.Put(strip.rectTransform, 66f, 528f, 568f, 594f);
        var mark = UiKit.NewImage("Mark", strip.transform, new Color(1f, 0.78f, 0.05f), UiKit.Circle);
        mark.preserveAspect = true;
        mark.raycastTarget = false;
        UiKit.Place(mark.rectTransform, new Vector2(0.015f, 0.08f), new Vector2(0.12f, 0.92f), Vector2.zero, Vector2.zero);
        var ex = Label(mark.transform, "!", 46, new Color(0.15f, 0.1f, 0.05f));
        UiKit.Place(ex.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        warnText = Label(strip.transform, "", 25, new Color(0.78f, 0.07f, 0.04f));
        warnText.alignment = TextAnchor.MiddleLeft;
        UiKit.Place(warnText.rectTransform, new Vector2(0.14f, 0.04f), new Vector2(0.99f, 0.96f), Vector2.zero, Vector2.zero);

        closeText = art.Button(plate, "", () =>
        {
            if (picking) { picking = false; dirty = true; }
            else if (guestMode) answer = 2;
            else if (!launching) Cancel();
        }, 32, WindowArt.Cream, 184f, 672f, 448f, 725f, out Image cb);
        okText = art.Button(plate, "", () =>
        {
            if (guestMode) { if (!armed) answer = 1; }
            else Go();
        }, 32, WindowArt.Cream, 781f, 672f, 1043f, 725f, out Image ob);
        okBtn = ob.GetComponent<Button>();
        picking = false;
        listSig = "";
        FillFoes();
        dirty = true;
    }

    void FillFoes()
    {
        foreach (var m in enc.members)
        {
            var bg = UiKit.NewImage("Foe", foesRt, new Color(0f, 0f, 0f, 0.09f), null);
            var b = bg.gameObject.AddComponent<Button>();
            b.targetGraphic = bg;
            var e = m.enemy;
            b.onClick.AddListener(() => Toast.Show(e.name + ": sog'lig'i " + Mathf.RoundToInt(e.hp) + (e.shell > 0f ? ", qobig'i " + Mathf.RoundToInt(e.shell) : ""), 3f));
            var ic = UiKit.NewImage("Icon", bg.transform, Color.white, DuelBattle.FoePicture(e));
            ic.enabled = ic.sprite != null;
            ic.preserveAspect = true;
            ic.raycastTarget = false;
            UiKit.Place(ic.rectTransform, Vector2.zero, Vector2.one, new Vector2(6f, 34f), new Vector2(-6f, -6f));
            var plateBg = UiKit.NewImage("Count", bg.transform, new Color(0.13f, 0.11f, 0.08f, 0.88f), null);
            plateBg.raycastTarget = false;
            UiKit.Place(plateBg.rectTransform, Vector2.one, Vector2.one, new Vector2(-62f, -36f), Vector2.zero);
            var n = Label(plateBg.transform, m.count + " ta", 25, WindowArt.Cream);
            UiKit.Place(n.rectTransform, Vector2.zero, Vector2.one, new Vector2(4f, 2f), new Vector2(-4f, -2f));
            var t = Label(bg.transform, e.name, 21, WindowArt.Ink);
            UiKit.Place(t.rectTransform, Vector2.zero, new Vector2(1f, 0f), new Vector2(3f, 2f), new Vector2(-3f, 34f));
        }
    }

    List<OnlinePlayers.Other> Candidates()
    {
        if (Preview) return new List<OnlinePlayers.Other>
        {
            new OnlinePlayers.Other { uid = "sinov1", name = "Botir", level = 54 }, new OnlinePlayers.Other { uid = "sinov2", name = "Malika", level = 19 },
            new OnlinePlayers.Other { uid = "sinov3", name = "Jasur", level = 12 }, new OnlinePlayers.Other { uid = "sinov4", name = "Anvar", level = 33 }
        };
        return OnlinePlayers.ForRaid(ParcelSystem.MaxKm);
    }

    static bool Mate(string uid) { return ClanSystem.IsMate(uid) || (Preview && (uid == "sinov1" || uid == "sinov2")); }

    void Fill()
    {
        for (int i = sideRt.childCount - 1; i >= 0; i--) { var g = sideRt.GetChild(i).gameObject; g.SetActive(false); Destroy(g); }
        noteText.text = "";
        int n = Party;
        warnText.text = guestMode ? "O'lja jangdagi o'yinchilar soniga bo'linadi!"
            : n > 1 ? "O'lja " + n + " kishiga bo'linadi!" : "Sherik chaqirsangiz, o'lja o'yinchilar soniga bo'linadi!";

        if (picking)
        {
            rightText.text = "Kimni chaqirasiz?";
            closeText.text = "Orqaga";
            okText.text = launching ? "Boshlanmoqda..." : !armed ? "Qurol tanlash" : "Jangni boshlash";
            okBtn.interactable = !launching;
            var l = Candidates();
            foreach (var o in l)
            {
                var who = o;
                var g = guests.Find(x => x.uid == o.uid);
                Row(o.name + "   " + o.level, Mate(o.uid), g != null ? StateText(g.state) : "bosing: taklif qilish", g == null ? 0 : g.state == 2 ? 2 : g.state <= 1 ? 1 : 3, () => Invite(who), g);
            }
            foreach (var g in guests) if (!l.Exists(o => o.uid == g.uid)) Row(g.name + "   " + g.level, Mate(g.uid), StateText(g.state), g.state == 2 ? 2 : 1, null, g);
            if (sideRt.childCount == 0 || l.Count == 0) noteText.text = "10 km ichida o'yinchi yoki o'yinda klandosh yo'q";
            return;
        }
        if (guestMode)
        {
            rightText.text = "Chaqirgan";
            Row(hostName + "   " + hostLevel, false, "guruh boshlig'i", 2, null);
            if (armed) Row(MyName + "   " + Level, false, "tayyor. Boshliq jangni boshlashini kuting", 2, null);
            Plus(false);
            closeText.text = armed ? "Chiqish" : "Rad etish";
            if (armed) okText.text = "Kutilmoqda";
            okBtn.interactable = !armed;
            return;
        }
        rightText.text = "Guruh   " + n + "/" + MaxParty;
        Row(MyName + "   " + Level, false, armed ? "tayyor" : "siz", 2, null);
        foreach (var g in guests)
        {
            if (g.state > 2) continue;
            Row(g.name + "   " + g.level, Mate(g.uid), StateText(g.state), g.state == 2 ? 2 : 1, null, g);
        }
        if (n < MaxParty) Plus(canInvite);
        closeText.text = "Chekinish";
        okText.text = launching ? "Boshlanmoqda..." : !armed ? "Qurol tanlash" : "Jangni boshlash";
        okBtn.interactable = !launching;
    }

    // «+»: sherik chaqirish; mehmonda xira turadi va bosilmaydi
    void Plus(bool on)
    {
        var bg = UiKit.NewImage("Plus", sideRt, on ? new Color(0.35f, 0.55f, 0.15f, 0.4f) : new Color(0f, 0f, 0f, 0.05f), null);
        bg.gameObject.AddComponent<LayoutElement>().preferredHeight = 84f;
        var t = Label(bg.transform, "+", 70, on ? new Color(0.15f, 0.35f, 0.05f) : new Color(0.22f, 0.16f, 0.10f, 0.25f));
        UiKit.Place(t.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        var b = bg.gameObject.AddComponent<Button>();
        b.targetGraphic = bg;
        b.interactable = on;
        b.onClick.AddListener(() => { picking = true; nextList = 0f; OnlinePlayers.RefreshNow(); dirty = true; });
    }

    // look: 0 oddiy, 1 kutilmoqda, 2 tayyor, 3 rad etgan
    // g: chaqirilgan o'yinchi, katagining yuqori burchagida uni chiqarish uchun x turadi
    void Row(string name, bool mate, string state, int look, UnityEngine.Events.UnityAction act, Guest g = null)
    {
        var col = look == 2 ? new Color(0.35f, 0.6f, 0.15f, 0.35f) : look == 1 ? new Color(0.9f, 0.6f, 0.1f, 0.25f) : look == 3 ? new Color(0.6f, 0.1f, 0.05f, 0.18f) : new Color(0f, 0f, 0f, 0.09f);
        var bg = UiKit.NewImage("Row", sideRt, col, null);
        bg.gameObject.AddComponent<LayoutElement>().preferredHeight = 78f;
        if (act != null)
        {
            var b = bg.gameObject.AddComponent<Button>();
            b.targetGraphic = bg;
            b.onClick.AddListener(act);
        }
        var nm = WindowArt.NameTag(bg.transform, name, mate, 28);
        UiKit.Place(nm, new Vector2(0f, 0.45f), Vector2.one, new Vector2(14f, 0f), new Vector2(-8f, -4f));
        var st = Label(bg.transform, state, 21, look == 2 ? new Color(0.12f, 0.35f, 0.05f) : WindowArt.Ink);
        st.alignment = TextAnchor.MiddleLeft;
        UiKit.Place(st.rectTransform, Vector2.zero, new Vector2(1f, 0.45f), new Vector2(14f, 4f), new Vector2(-8f, 0f));
        if (g == null || g.state > 2) return;
        // bosiladigan joyi belgidan kattaroq: barmoq bilan tegish oson
        var hit = UiKit.NewImage("Remove", bg.transform, new Color(1f, 1f, 1f, 0f), null);
        UiKit.PlaceFixed(hit.rectTransform, Vector2.one, new Vector2(-28f, -26f), new Vector2(56f, 52f));
        var x = UiKit.NewImage("X", hit.transform, new Color(0.72f, 0.14f, 0.08f, 0.95f), UiKit.Circle);
        x.raycastTarget = false;
        UiKit.PlaceFixed(x.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(4f, 4f), new Vector2(34f, 34f));
        var xt = Label(x.transform, "\u00d7", 32, Color.white);
        UiKit.Place(xt.rectTransform, Vector2.zero, Vector2.one, new Vector2(0f, 2f), new Vector2(0f, 2f));
        var rb = hit.gameObject.AddComponent<Button>();
        rb.targetGraphic = x;
        rb.onClick.AddListener(() => Remove(g));
    }

    static Text Label(Transform p, string s, int size, Color c)
    {
        var t = UiKit.NewText("T", p, size, TextAnchor.MiddleCenter);
        t.color = c;
        t.supportRichText = false;
        t.resizeTextForBestFit = true;
        t.resizeTextMinSize = 13;
        t.resizeTextMaxSize = size;
        t.text = s;
        return t;
    }

    RectTransform List(WindowArt art, float x0, float y0, float x1, float y1, bool grid)
    {
        var a = UiKit.NewImage("Area", plate, new Color(1f, 1f, 1f, 0f), null);
        art.Put(a.rectTransform, x0, y0, x1, y1);
        a.gameObject.AddComponent<RectMask2D>();
        var c = UiKit.NewRect("Content", a.transform);
        c.anchorMin = new Vector2(0f, 1f);
        c.anchorMax = Vector2.one;
        c.pivot = new Vector2(0.5f, 1f);
        c.offsetMin = c.offsetMax = Vector2.zero;
        if (grid)
        {
            var g = c.gameObject.AddComponent<GridLayoutGroup>();
            float w = (a.rectTransform.rect.width - 12f - 18f) / 4f;
            g.cellSize = new Vector2(Mathf.Floor(w), Mathf.Floor(w * 1.05f));
            g.spacing = new Vector2(6f, 6f);
            g.padding = new RectOffset(6, 6, 6, 6);
            g.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            g.constraintCount = 4;
        }
        else
        {
            var v = c.gameObject.AddComponent<VerticalLayoutGroup>();
            v.spacing = 6f;
            v.padding = new RectOffset(6, 6, 6, 6);
            v.childControlWidth = v.childControlHeight = v.childForceExpandWidth = true;
            v.childForceExpandHeight = false;
        }
        c.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        var s = a.gameObject.AddComponent<ScrollRect>();
        s.viewport = a.rectTransform;
        s.content = c;
        s.horizontal = false;
        s.movementType = ScrollRect.MovementType.Clamped;
        s.scrollSensitivity = 30f;
        return c;
    }

    // Unity ichidagi sinov: sherik 2 soniyadan keyin qabul qiladi, yana 2 soniyadan keyin tayyor bo'ladi
    IEnumerator FakeGuest(Guest g)
    {
        yield return new WaitForSecondsRealtime(2f);
        if (!guests.Contains(g)) yield break;
        g.state = 1;
        dirty = true;
        yield return new WaitForSecondsRealtime(2f);
        if (!guests.Contains(g)) yield break;
        g.fighter = DuelInvites.Instance.Fighter(g.uid);
        g.fighter.name = g.name;
        g.fighter.level = g.level;
        g.fighter.start = g.fighter.max;
        DuelInvites.Fix(g.fighter);
        g.state = 2;
        dirty = true;
        Toast.Show(g.name + " jangga tayyor", 2.5f);
    }
}

// Guruh jangi chati: ekran tepasi o'rtasidagi tugma, yangi xabarlar soni bilan
public class RaidChat : MonoBehaviour
{
    [Serializable] class Raw { public string u = ""; public string n = ""; public string m = ""; public double t; }
    class Msg { public string id, uid, name, text; public double t; }

    DuelLink link;
    string me, myName;
    readonly List<Msg> list = new List<Msg>();
    readonly HashSet<string> ids = new HashSet<string>();
    readonly HashSet<string> party = new HashSet<string>();
    double last;
    int unread;
    bool open, dirty;
    float lastSend = -9f;
    GameObject win;
    Image badge;
    Text badgeText;
    ScrollRect scroll;
    InputField input;

    public void Build(DuelLink link, string me, string name, List<DFighter> units)
    {
        this.link = link;
        this.me = me;
        myName = name;
        foreach (var u in units) if (u.foe.Length == 0) party.Add(u.uid);

        var bg = UiKit.NewImage("ChatButton", transform, new Color(1f, 1f, 1f, 0f), null);
        UiKit.PlaceFixed(bg.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -52f), new Vector2(96f, 92f));
        var b = bg.gameObject.AddComponent<Button>();
        b.targetGraphic = bg;
        b.onClick.AddListener(() => { open = !open; unread = 0; dirty = true; win.SetActive(open); });
        var ic = UiKit.NewImage("Icon", bg.transform, Color.white, WindowArt.Picture("ui_icon_chat") ?? UiKit.Circle);
        ic.preserveAspect = true;
        ic.raycastTarget = false;
        UiKit.Place(ic.rectTransform, Vector2.zero, Vector2.one, new Vector2(4f, 4f), new Vector2(-4f, -4f));
        badge = UiKit.NewImage("Badge", bg.transform, new Color(0.8f, 0.15f, 0.1f), UiKit.Circle);
        badge.raycastTarget = false;
        UiKit.PlaceFixed(badge.rectTransform, Vector2.one, new Vector2(-8f, -10f), new Vector2(40f, 40f));
        badgeText = UiKit.NewText("N", badge.transform, 24, TextAnchor.MiddleCenter);
        UiKit.Place(badgeText.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

        var art = WindowArt.Message;
        var p = art.Make(transform);
        win = p.gameObject;
        var size = art.Size(860f);
        UiKit.PlaceFixed(p.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -106f - size.y * 0.5f), size);
        var t = UiKit.NewText("Title", p.transform, 38, TextAnchor.MiddleCenter);
        t.color = WindowArt.Ink;
        t.text = "Guruh chati";
        art.Put(t.rectTransform, 80f, 66f, 948f, 142f);
        art.Button(p.transform, "", () => { open = false; win.SetActive(false); }, 20, WindowArt.Ink, 1000f, 52f, 1106f, 154f, out Image xb);

        var a = UiKit.NewImage("List", p.transform, new Color(1f, 1f, 1f, 0f), null);
        art.Put(a.rectTransform, 80f, 236f, 1074f, 558f);
        a.gameObject.AddComponent<RectMask2D>();
        var c = UiKit.NewRect("Content", a.transform);
        c.anchorMin = new Vector2(0f, 1f);
        c.anchorMax = Vector2.one;
        c.pivot = new Vector2(0.5f, 1f);
        c.offsetMin = c.offsetMax = Vector2.zero;
        var v = c.gameObject.AddComponent<VerticalLayoutGroup>();
        v.spacing = 6f;
        v.childControlWidth = v.childControlHeight = v.childForceExpandWidth = true;
        v.childForceExpandHeight = false;
        c.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        scroll = a.gameObject.AddComponent<ScrollRect>();
        scroll.viewport = a.rectTransform;
        scroll.content = c;
        scroll.horizontal = false;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 30f;

        var box = UiKit.NewImage("Input", p.transform, new Color(0.93f, 0.86f, 0.72f, 1f), null);
        art.Put(box.rectTransform, 92f, 636f, 800f, 714f);
        var txt = UiKit.NewText("Text", box.transform, 30, TextAnchor.MiddleLeft);
        UiKit.Place(txt.rectTransform, Vector2.zero, Vector2.one, new Vector2(16f, 4f), new Vector2(-10f, -4f));
        txt.color = WindowArt.Ink;
        txt.supportRichText = false;
        txt.horizontalOverflow = HorizontalWrapMode.Overflow;
        input = box.gameObject.AddComponent<InputField>();
        input.textComponent = txt;
        input.targetGraphic = box;
        input.characterLimit = 160;
        Image sb;
        var st = UiKit.MakeButton(p.transform, "Yozish", Submit, 30, out sb);
        DuelBattle.Skin(sb, st, IconDatabase.Load("Icons/ui_btn_green"));
        art.Put(sb.rectTransform, 820f, 632f, 1064f, 718f);
        win.SetActive(false);
        StartCoroutine(Poll());
    }

    void Submit()
    {
        string s = ChatSystem.CleanText(input.text);
        if (s.Length == 0 || Time.realtimeSinceStartup - lastSend < 1.5f) return;
        lastSend = Time.realtimeSinceStartup;
        input.text = "";
        string id = Guid.NewGuid().ToString("N");
        ids.Add(id);
        list.Add(new Msg { id = id, uid = me, name = myName, text = s, t = OnlinePlayers.ServerNow });
        dirty = true;
        if (!link.Local)
            DuelInvites.Later("PUT", link.Root + "/c/" + id, "{\"u\":" + DuelLink.Quote(me) + ",\"n\":" + DuelLink.Quote(myName) + ",\"m\":" + DuelLink.Quote(s) + ",\"t\":{\".sv\":\"timestamp\"}}", 0f);
    }

    IEnumerator Poll()
    {
        while (!link.Local)
        {
            string text = "";
            yield return DuelInvites.Ask("GET", link.Root + "/c?orderBy=%22t%22&limitToLast=30" + (last > 0 ? "&startAt=" + last.ToString("0") : ""), null, (ok, s) => { if (ok) text = s; });
            foreach (Match m in OnlinePlayers.Entry.Matches(text))
            {
                var r = DuelLink.Read<Raw>("{" + m.Groups[2].Value + "}");
                if (r == null) continue;
                last = Math.Max(last, r.t);
                if (!party.Contains(r.u) || ChatSystem.IsBlocked(r.u) || !ids.Add(m.Groups[1].Value)) continue;
                list.Add(new Msg { id = m.Groups[1].Value, uid = r.u, name = OnlinePlayers.Clean(r.n), text = ChatSystem.CleanText(r.m), t = r.t });
                if (!open) unread++;
                dirty = true;
            }
            yield return new WaitForSecondsRealtime(open ? 2f : 4f);
        }
    }

    void Update()
    {
        if (badge == null) return;
        if (badge.gameObject.activeSelf != unread > 0) badge.gameObject.SetActive(unread > 0);
        badgeText.text = unread > 9 ? "9+" : unread.ToString();
        if (!dirty || !open) return;
        dirty = false;
        list.Sort((a, b) => a.t.CompareTo(b.t));
        for (int i = scroll.content.childCount - 1; i >= 0; i--) { var g = scroll.content.GetChild(i); g.SetParent(null, false); Destroy(g.gameObject); }
        foreach (var m in list)
        {
            var t = UiKit.NewText("M", scroll.content, 28, TextAnchor.UpperLeft);
            t.supportRichText = false;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.color = m.uid == me ? new Color(0.2f, 0.35f, 0.1f) : WindowArt.Ink;
            t.text = m.name + ": " + m.text;
        }
        LayoutRebuilder.ForceRebuildLayoutImmediate(scroll.content);
        scroll.verticalNormalizedPosition = 0f;
    }
}
