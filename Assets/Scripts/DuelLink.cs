using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Ikki telefon orasidagi aloqa: taklif, javob va navbatlarni yuborish-olish.
// Bazada: inv/{kimga}/{kimdan} — taklif; duels/{id} — jang (a taklif qilgan, g mehmon, t/{n} navbatlar, q chiqib ketgan).
// Har navbat bir marta yoziladi va o'zgartirilmaydi, shuning uchun ikkala telefonda jang bir xil davom etadi.
public class DuelLink
{
    readonly string root, uid, other;       // root: duels/{id} yoki raids/{id}
    readonly bool host;
    public readonly bool Local;             // sinov: internet yo'q, raqibni kompyuter o'ynaydi
    public bool OtherLeft { get; private set; }
    int polls;
    bool closed;

    public DuelLink(string id, string uid, string other, bool host)
    {
        root = id == null ? null : id.IndexOf('/') < 0 ? "duels/" + id : id;
        this.uid = uid;
        this.other = other;
        this.host = host;
        Local = id == null;
        OtherLeft = Local;
    }

    [Serializable] class Str { public string v = ""; }
    public static string Unquote(string json)
    {
        json = (json ?? "").Trim();
        if (!json.StartsWith("\"")) return "";
        try { return JsonUtility.FromJson<Str>("{\"v\":" + json + "}").v ?? ""; } catch (Exception) { return ""; }
    }

    public static string Quote(string s)
    {
        string j = JsonUtility.ToJson(new Str { v = s });       // {"v":"..."}
        return j.Substring(5, j.Length - 6);
    }

    public static T Read<T>(string json) where T : class
    {
        if (string.IsNullOrEmpty(json)) return null;
        try { return JsonUtility.FromJson<T>(json); } catch (Exception) { return null; }
    }

    // got(aloqa bormi, navbat yoki null)
    public IEnumerator Fetch(int n, Action<bool, DTurn> got)
    {
        if (Local) { got(true, null); yield break; }
        bool ok = false;
        string text = "";
        yield return DuelInvites.Ask("GET", root + "/t/" + n, null, (o, s) => { ok = o; text = s; });
        var t = ok ? Read<DTurn>(Unquote(text)) : null;
        if (ok && t == null && !OtherLeft && ++polls % 3 == 0)
        {
            if (other.Length > 0) yield return DuelInvites.Ask("GET", root + "/q/" + other, null, (o, s) => { if (o && s.Trim() == "true") OtherLeft = true; });
            else yield return DuelInvites.Ask("GET", root + "/q", null, (o, s) =>
            {
                if (o) foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(s, "\"([A-Za-z0-9_-]{6,64})\"\\s*:\\s*true")) gone.Add(m.Groups[1].Value);
            });
        }
        got(ok, t);
    }

    // got(1: yozildi, 2: bu navbatni boshqa telefon yozib bo'lgan, 0: aloqa yo'q)
    public IEnumerator Post(DTurn mine, Action<int, DTurn> got)
    {
        if (Local) { got(1, null); yield break; }
        bool ok = false;
        string path = root + "/t/" + mine.n;
        yield return DuelInvites.Ask("PUT", path, Quote(JsonUtility.ToJson(mine)), (o, s) => ok = o);
        if (ok) { got(1, null); yield break; }
        DTurn t = null;
        yield return DuelInvites.Ask("GET", path, null, (o, s) => t = o ? Read<DTurn>(Unquote(s)) : null);
        if (t == null) got(0, null);
        else if (t.id == mine.id) got(1, null);
        else got(2, t);
    }

    readonly HashSet<string> gone = new HashSet<string>();
    public bool Left(string who) { return Local || (other.Length > 0 ? OtherLeft : gone.Contains(who)); }
    public string Root { get { return root; } }
    public void Leave() { if (!Local) DuelInvites.Later("PUT", root + "/q/" + uid, "true", 0f); }

    public void Close()
    {
        if (closed) return;
        closed = true;
        if (!Local && host) DuelInvites.Forget(root, 60f);        // ikkinchi telefon oxirgi navbatni o'qib olsin
    }
}

// Taklif qilish va taklifga javob berish oynalari
public class DuelInvites : MonoBehaviour
{
    const float PollEvery = 8f;
    const float WaitAnswer = 45f;
    const float PopupSeconds = 25f;
    const double FreshMs = 40000;           // bundan eski taklif ko'rsatilmaydi
    const float RefusePause = 180f;         // rad etilgan odam shuncha vaqt qayta bezovta qilmaydi
    const int FieldSize = 9;

    public static DuelInvites Instance { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Create()
    {
        if (Instance != null) return;
        var go = new GameObject("DuelInvites");
        DontDestroyOnLoad(go);
        Instance = go.AddComponent<DuelInvites>();
    }

    TravelController travel;
    SurvivalStats stats;
    EncounterSystem enc;
    GameObject win;
    Text winText;
    bool working, polling, cancel, lockedByMe;
    float nextPoll;
    readonly Dictionary<string, float> refused = new Dictionary<string, float>();
    readonly HashSet<string> seen = new HashSet<string>();

    static string token;
    static float tokenAt = -9999f;
    static string tokenUid = "";

    void OnEnable() { SceneManager.sceneLoaded += OnScene; Find(); }
    void OnDisable() { SceneManager.sceneLoaded -= OnScene; }

    void OnScene(Scene s, LoadSceneMode m)
    {
        StopAllCoroutines();
        working = polling = lockedByMe = false;
        CloseWindow();
        Find();
        CleanOld();
    }

    void Start() { CleanOld(); }

    void Find()
    {
        travel = FindFirstObjectByType<TravelController>();
        stats = FindFirstObjectByType<SurvivalStats>();
        enc = FindFirstObjectByType<EncounterSystem>();
        nextPoll = Time.realtimeSinceStartup + 12f;
    }

    bool Free { get { return travel != null && travel.mapQuad != null && !travel.locked && !DuelBattle.Active && !ScreenBlink.Busy && (stats == null || !stats.IsDead); } }

    void Update()
    {
#if UNITY_EDITOR
        // Unity ichida F9: o'z nusxangiz bilan sinov jangi (raqibni kompyuter o'ynaydi)
        if (Input.GetKeyDown(KeyCode.F9) && Free && !working)
        {
            var a = Fighter("men");
            var b = Fighter("bot");
            if (a != null && b != null)
            {
                b.name = "Sinov raqibi";
                Halt();
                DuelBattle.Begin(new DuelLink(null, "men", "bot", true), MakeField(), a, b, 0);
            }
        }
#endif
#if UNITY_EDITOR
        // Unity ichida F10: jangga taklif oynasi qanday ko'rinishi (o'z personajingiz bilan)
        if (Input.GetKeyDown(KeyCode.F10) && Free && !working && win == null)
        {
            var me = Fighter("men");
            if (me != null) { ShowChallenge(me.name, me.level, me, CloseWindow, CloseWindow); winText.text = "25"; }
        }
#endif
        if (working || polling || !Free || !CloudSave.SignedIn || OnlinePlayers.NearCount == 0 || Time.realtimeSinceStartup < nextPoll) return;
        nextPoll = Time.realtimeSinceStartup + PollEvery;
        StartCoroutine(Poll());
    }

    // ---------- aloqa ----------
    public static IEnumerator Ask(string method, string path, string body, Action<bool, string> done)
    {
        string uid = CloudSave.UserId;
        if (token == null || tokenUid != uid || Time.realtimeSinceStartup - tokenAt > 1500f)
        {
            string got = null;
            yield return CloudSave.Token(t => got = t);
            if (got == null) { done(false, ""); yield break; }
            token = got;
            tokenUid = uid;
            tokenAt = Time.realtimeSinceStartup;
        }
        yield return OnlinePlayers.Send(method, path, body, token, done);
    }

    public static void Later(string method, string path, string body, float after)
    {
        if (Instance != null) Instance.StartCoroutine(Instance.LaterRun(method, path, body, after));
    }

    IEnumerator LaterRun(string method, string path, string body, float after)
    {
        if (after > 0f) yield return new WaitForSecondsRealtime(after);
        yield return Ask(method, path, body, (ok, s) => { });
    }

    // jang yozuvi bazada qolib ketmasin (o'yin yopilsa, keyingi kirishda o'chiriladi)
    public static void Forget(string path, float after)
    {
        if (Instance == null) return;
        Instance.StartCoroutine(Instance.ForgetRun(path, after));
    }

    IEnumerator ForgetRun(string path, float after)
    {
        if (after > 0f) yield return new WaitForSecondsRealtime(after);
        if (path.IndexOf('/') < 0) path = "duels/" + path;
        yield return Ask("DELETE", path, null, (ok, s) => { if (ok && PlayerPrefs.GetString("duel_old", "") == path) PlayerPrefs.DeleteKey("duel_old"); });
    }

    void CleanOld()
    {
        string old = PlayerPrefs.GetString("duel_old", "");
        if (old.Length > 0 && CloudSave.SignedIn) StartCoroutine(ForgetRun(old, 90f));
    }

    // ---------- jangchi va maydon ----------
    public DFighter Fighter(string uid)
    {
        if (enc == null || enc.gridBattle == null) return null;
        var f = enc.gridBattle.MakeFighter(enc);
        f.uid = uid;
        f.name = OnlinePlayers.Clean(GameSettings.PlayerName);
        var p = FindFirstObjectByType<ProgressionSystem>();
        f.level = Mathf.Max(1, p != null ? p.Level : 1);
        return f;
    }

    DField MakeField()
    {
        int bi = Mathf.Clamp(travel.CurrentBiome, 0, 4);
        string region = travel.CurrentRegion != null ? travel.CurrentRegion.id : null;
        int kind = travel.CurrentBiomeId != 3 ? 0 : travel.CurrentRad ? 2 : 1;
        DField f = null;
        for (int attempt = 0; attempt < 30; attempt++)
        {
            f = new DField { W = FieldSize, H = FieldSize, biome = bi, field = kind, first = UnityEngine.Random.Range(0, 2) };
            int n = FieldSize * FieldSize, mid = FieldSize / 2;
            for (int c = 0; c < n / 2; c++)
            {
                int x = c % FieldSize, y = c / FieldSize;
                if (y <= 1 && Mathf.Abs(x - mid) <= 1) continue;
                float r = UnityEngine.Random.value;
                bool solid = r < 0.13f;
                if (!solid && r > 0.2f) continue;
                var s = SceneryDatabase.Random(bi, region, solid, kind);
                if (s == null) continue;
                foreach (int k in new[] { c, n - 1 - c })
                {
                    (solid ? f.oc : f.dc).Add(k);
                    (solid ? f.oid : f.did).Add(s.id);
                }
            }
            // ikkalasi bir-biriga yetib bora oladimi
            var p0 = new DFighter { team = 0 };
            var p1 = new DFighter { team = 1 };
            DuelCore.Place(f, p0, p1);
            p1.d.hp = 0f;
            int[] prev;
            var core = new DuelCore(f, new List<DFighter> { p0, p1 }, 1);
            if (core.Bfs(core.Cell(p0), out prev)[core.Cell(p1)] >= 0) return f;
        }
        f.oc.Clear();
        f.oid.Clear();
        return f;
    }

    // boshqa telefondan kelgan ma'lumot buzuq bo'lsa, o'yin yiqilmasin
    static bool Fix(DField f)
    {
        if (f == null || f.v != DuelCore.Version || f.W != FieldSize || f.H != FieldSize || f.oc == null || f.oid == null || f.dc == null || f.did == null) return false;
        if (f.oc.Count > 60 || f.dc.Count > 80 || f.oc.Count != f.oid.Count || f.dc.Count != f.did.Count) return false;
        f.first = f.first == 1 ? 1 : 0;
        int a = FieldSize / 2, b = FieldSize * FieldSize - 1 - a;
        foreach (int c in f.oc) if (c < 0 || c >= FieldSize * FieldSize || c == a || c == b) return false;
        return true;
    }

    static float Num(float v, float lo, float hi) { return float.IsNaN(v) ? lo : Mathf.Clamp(v, lo, hi); }

    public static bool Fix(DFighter f)
    {
        if (f == null || f.w == null || f.w.Count == 0 || f.w.Count > 8 || f.d == null || f.d.ammo == null) return false;
        f.name = OnlinePlayers.Clean(f.name);
        f.suit = f.suit ?? "";
        f.level = Mathf.Clamp(f.level, 1, 999);
        f.apMax = Mathf.Clamp(f.apMax, 1, 20);
        f.apReg = Mathf.Clamp(f.apReg, 1, 20);
        f.apStart = Mathf.Clamp(f.apStart, 1, 20);
        f.move = Mathf.Clamp(f.move, 1, 8);
        f.max = Num(f.max, 1f, 5000f);
        f.shMax = Num(f.shMax, 0f, 20000f);
        f.foe = "";
        f.def = null;
        f.team = 0;
        f.start = Num(f.start, 0f, f.max);
        f.dodge = Num(f.dodge, 0f, 90f);
        f.acc = Num(f.acc, 0f, 100f);
        var ammo = new List<int>(f.d.ammo);
        f.d = new DDyn { ammo = ammo, dose = Mathf.Clamp(f.d.dose, 0, 999) };
        foreach (var w in f.w)
        {
            if (w == null) return false;
            w.id = w.id ?? "";
            w.am = w.am ?? "";
            w.cls = w.cls ?? "";
            w.name = string.IsNullOrEmpty(w.name) ? "Musht" : w.name.Length > 40 ? w.name.Substring(0, 40) : w.name;
            w.mn = Num(w.mn, 0f, 20000f);
            w.mx = Num(w.mx, w.mn, 20000f);
            w.rng = Mathf.Clamp(w.rng, 1, 20);
            w.cost = Mathf.Clamp(w.cost, 1, 20);
            w.per = Mathf.Clamp(w.per, 1, 999);
            w.burn = Num(w.burn, 0f, 2000f);
            w.bleed = Num(w.bleed, 0f, 2000f);
        }
        return true;
    }

    // ---------- o'yinchini tanlash ----------
    public void Card(OnlinePlayers.Other o)
    {
        if (working || !Free) return;
        ShowWindow(o.name, o.level + "-daraja\n\nKuch sinashish: jangda hech narsa sarflanmaydi, sog'lig'ingizga ham ta'sir qilmaydi",
                   "Kuch sinashish", () => { CloseWindow(); if (Free && !working) StartCoroutine(Invite(o)); },
                   "Xabar yozish", () => { CloseWindow(); if (ChatSystem.Instance != null) ChatSystem.Instance.OpenPrivate(o.uid, o.name, o.level); }, CloseWindow);
    }

    void Lock() { travel.locked = true; lockedByMe = true; }

    // yurib ketayotgan bo'lsa to'xtatadi
    public void Halt()
    {
        if (!travel.IsMoving) return;
        Vector3 s = travel.mapQuad.lossyScale, p = travel.mapQuad.position, w = travel.MarkerPos;
        travel.TeleportWorld(w, ((w.y - p.y) / s.y + 0.5f) * 180f - 90f, ((w.x - p.x) / s.x + 0.5f) * 360f - 180f);
    }

    static string J(string key, string v) { return "\"" + key + "\":" + DuelLink.Quote(v); }

    IEnumerator Invite(OnlinePlayers.Other o)
    {
        working = true;
        cancel = false;
        Halt();
        Lock();
        ShowWindow(o.name, "Taklif yuborilmoqda...", "Bekor qilish", () => cancel = true, null, null, () => cancel = true);
        string me = CloudSave.UserId, id = Guid.NewGuid().ToString("N");
        var a = Fighter(me);
        var f = a != null ? MakeField() : null;
        bool ok = false;
        if (a != null && me.Length > 0)
        {
            PlayerPrefs.SetString("duel_old", "duels/" + id);
            string body = "{" + J("a", me) + "," + J("g", o.uid) + ",\"s\":{\".sv\":\"timestamp\"}," + J("f", JsonUtility.ToJson(f)) + "," + J("pa", JsonUtility.ToJson(a)) + "}";
            yield return Ask("PUT", "duels/" + id, body, (k, s) => ok = k);
            if (ok)
            {
                body = "{" + J("d", id) + "," + J("n", a.name) + ",\"l\":" + a.level + ",\"t\":{\".sv\":\"timestamp\"}}";
                yield return Ask("PUT", "inv/" + o.uid + "/" + me, body, (k, s) => ok = k);
            }
        }
        DFighter b = null;
        string why = ok ? o.name + " javob bermadi" : "Taklif yuborilmadi. Internetni tekshiring";
        float end = Time.realtimeSinceStartup + WaitAnswer;
        bool last = false;
        while (ok && !cancel && b == null)
        {
            string ans = "";
            yield return Ask("GET", "duels/" + id + "/pb", null, (k, s) => { if (k) ans = DuelLink.Unquote(s); });
            if (ans == "no") { why = o.name + " rad etdi"; break; }
            if (ans.Length > 0)
            {
                b = DuelLink.Read<DFighter>(ans);
                if (!Fix(b)) { b = null; why = "O'yin versiyalari mos emas"; break; }
                break;
            }
            if (last) break;
            float left = end - Time.realtimeSinceStartup;
            if (left <= 0f) { last = true; continue; }
            if (winText != null) winText.text = "Javob kutilmoqda: " + Mathf.CeilToInt(left);
            yield return new WaitForSecondsRealtime(2f);
        }
        bool go = false;
        for (int i = 0; i < 3 && b != null && !cancel && !go; i++) yield return Ask("PUT", "duels/" + id + "/go", "true", (k, s) => go = k);
        Later("DELETE", "inv/" + o.uid + "/" + me, null, 0f);
        CloseWindow();
        working = false;
        if (go)
        {
            lockedByMe = false;                 // endi jangning o'zi boshqaradi
            Fix(a);
            DuelBattle.Begin(new DuelLink(id, me, o.uid, true), f, a, b, 0);
            yield break;
        }
        travel.locked = false;
        if (me.Length > 0) Forget("duels/" + id, 0f);
        if (!cancel) Toast.Show(why, 3f);
    }

    // ---------- kelgan taklif ----------
    [Serializable] public class InvRaw { public string d = ""; public string n = ""; public string k = ""; public int l = 1; public double t; }
    [Serializable] class DuelRaw { public string a = ""; public string g = ""; public string f = ""; public string pa = ""; }

    IEnumerator Poll()
    {
        polling = true;
        string me = CloudSave.UserId, text = "";
        yield return Ask("GET", "inv/" + me, null, (ok, s) => { if (ok) text = s; else nextPoll = Time.realtimeSinceStartup + 120f; });
        polling = false;
        InvRaw best = null;
        string from = null;
        foreach (System.Text.RegularExpressions.Match m in OnlinePlayers.Entry.Matches(text))
        {
            string uid = m.Groups[1].Value;
            var r = DuelLink.Read<InvRaw>("{" + m.Groups[2].Value + "}");
            if (r == null || string.IsNullOrEmpty(r.d) || uid == me) continue;
            double age = OnlinePlayers.ServerNow - r.t;
            if (age > FreshMs) { if (seen.Add("x" + r.d)) Later("DELETE", "inv/" + me + "/" + uid, null, 0f); continue; }
            float till;
            // guruh jangiga chiqarib yuborilgan odamni qayta chaqirish mumkin: har taklif vaqti bilan farqlanadi
            if (r.k == "r" ? seen.Contains(r.d + r.t) : seen.Contains(r.d) || (refused.TryGetValue(uid, out till) && Time.realtimeSinceStartup < till)) continue;
            if (best == null || r.t > best.t) { best = r; from = uid; }
        }
        if (best == null || !Free || working || win != null) yield break;
        if (best.k == "r")          // guruh jangiga taklif
        {
            working = true;
            seen.Add(best.d + best.t);
            if (RaidSystem.Instance != null) yield return RaidSystem.Instance.Invited(best, from);
            working = false;
        }
        else yield return Popup(best, from);
    }

    IEnumerator Popup(InvRaw r, string from)
    {
        working = true;
        seen.Add(r.d);
        int answer = 0;
        string name = OnlinePlayers.Clean(r.n);
        // chaqirayotgan o'yinchining jihozlangan personaji jang yozuvidan olinadi
        bool got = false;
        DFighter who = null;
        yield return Ask("GET", "duels/" + r.d + "/pa", null, (ok, s) => { got = ok; if (ok) who = DuelLink.Read<DFighter>(DuelLink.Unquote(s)); });
        if (!got || !Fix(who) || !Free) { working = false; yield break; }       // taklif bekor qilingan
        ShowChallenge(name, Mathf.Max(1, r.l), who, () => answer = 1, () => answer = 2);
        float end = Time.realtimeSinceStartup + PopupSeconds;
        while (answer == 0 && Time.realtimeSinceStartup < end && Free)
        {
            winText.text = Mathf.CeilToInt(end - Time.realtimeSinceStartup).ToString();
            yield return null;
        }
        string me = CloudSave.UserId, path = "duels/" + r.d;
        Later("DELETE", "inv/" + me + "/" + from, null, 0f);
        if (answer != 1 || !Free)
        {
            if (answer == 2) refused[from] = Time.realtimeSinceStartup + RefusePause;
            if (travel != null && answer != 0) Later("PUT", path + "/pb", "\"no\"", 0f);
            CloseWindow();
            working = false;
            yield break;
        }
        Halt();
        Lock();
        ShowWindow(name, "Jang tayyorlanmoqda...", null, null, null, null);
        DuelRaw d = null;
        yield return Ask("GET", path, null, (ok, s) => { if (ok) d = DuelLink.Read<DuelRaw>(s); });
        var f = d != null ? DuelLink.Read<DField>(d.f) : null;
        var a = d != null ? DuelLink.Read<DFighter>(d.pa) : null;
        var b = Fighter(me);
        string why = "Taklif eskirgan";
        bool go = false;
        if (d != null && d.a == from && d.g == me && b != null)
        {
            if (!Fix(f) || !Fix(a))
            {
                why = "O'yin versiyalari mos emas";
                Later("PUT", path + "/pb", "\"no\"", 0f);
            }
            else
            {
                bool sent = false;
                yield return Ask("PUT", path + "/pb", DuelLink.Quote(JsonUtility.ToJson(b)), (ok, s) => sent = ok);
                float till = Time.realtimeSinceStartup + 20f;
                while (sent && !go && Time.realtimeSinceStartup < till)
                {
                    yield return Ask("GET", path + "/go", null, (ok, s) => go = ok && s.Trim() == "true");
                    if (!go) yield return new WaitForSecondsRealtime(1f);
                }
            }
        }
        CloseWindow();
        working = false;
        lockedByMe = false;
        if (go)
        {
            Fix(b);
            DuelBattle.Begin(new DuelLink(r.d, me, from, false), f, a, b, 1);
            yield break;
        }
        travel.locked = false;
        Toast.Show(why, 3f);
    }

    // ---------- oyna ----------
    void CloseWindow()
    {
        if (win != null) Destroy(win);
        win = null;
        winText = null;
    }

    void ShowWindow(string title, string text, string b1, UnityEngine.Events.UnityAction a1, string b2, UnityEngine.Events.UnityAction a2, UnityEngine.Events.UnityAction onX = null, float width = 900f)
    {
        CloseWindow();
        win = UiKit.MakeCanvas("DuelWindow", 60).gameObject;
        var back = UiKit.NewImage("Back", win.transform, new Color(0f, 0f, 0f, 0.55f), null);
        UiKit.Place(back.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        var art = WindowArt.Message;
        var p = art.Make(back.transform);
        UiKit.PlaceFixed(p.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, art.Size(width));
        var t = UiKit.NewText("Title", p.transform, 44, TextAnchor.MiddleCenter);
        t.color = WindowArt.Ink;
        t.fontStyle = FontStyle.Bold;
        t.supportRichText = false;
        t.text = title;
        art.Put(t.rectTransform, 80f, 66f, 948f, 142f);
        winText = UiKit.NewText("Text", p.transform, 34, TextAnchor.MiddleCenter);
        winText.color = WindowArt.Ink;
        winText.supportRichText = false;
        winText.text = text;
        art.Put(winText.rectTransform, 90f, 240f, 1064f, 554f);
        if (onX != null) art.Button(p.transform, "", onX, 20, WindowArt.Ink, 1000f, 52f, 1106f, 154f, out Image xb);
        bool two = b1 != null && b2 != null;
        if (b1 != null) Btn(p.transform, b1, a1, "Icons/ui_btn_green", two ? 610f : 398f, two ? 1010f : 758f);
        if (b2 != null) Btn(p.transform, b2, a2, "Icons/ui_btn_light", 146f, 546f);
    }

    // kim chaqiryapti: chapda jihozlangan personaji, o'ngda darajasi, kuchi va qurollari
    void ShowChallenge(string name, int level, DFighter f, UnityEngine.Events.UnityAction yes, UnityEngine.Events.UnityAction no)
    {
        ShowWindow(name + "   " + level + "-daraja", "", "Qabul qilish", yes, "Rad etish", no, no, 1120f);
        var art = WindowArt.Message;
        Transform p = win.transform.GetChild(0).GetChild(0);

        var front = (f.suit.Length > 0 ? IconDatabase.Load("Icons/player_front_" + f.suit) ?? IconDatabase.Load("Icons/player_" + f.suit) : null)
                    ?? IconDatabase.Load("Icons/player_front_base") ?? IconDatabase.Load("Icons/player_base");
        var shade = UiKit.NewImage("Back", p, new Color(0f, 0f, 0f, 0.1f), null);
        shade.raycastTarget = false;
        art.Put(shade.rectTransform, 82f, 246f, 300f, 548f);
        var pic = UiKit.NewImage("Fighter", p, Color.white, front);
        pic.preserveAspect = true;
        pic.raycastTarget = false;
        art.Put(pic.rectTransform, 88f, 250f, 294f, 544f);

        Line(p, "Sizni kuch sinashishga chaqirmoqda", 34, TextAnchor.MiddleLeft, 330f, 248f, 1070f, 304f);
        Stat(p, "ui_icon_health", new Color(0.75f, 0.12f, 0.08f), Mathf.CeilToInt(f.max), 330f);
        Stat(p, "ui_icon_shield", new Color(0.18f, 0.32f, 0.62f), Mathf.CeilToInt(f.shMax), 560f);
        float x = 330f;
        foreach (var w in f.w)
        {
            if (w.id.Length == 0 || x > 700f) continue;      // musht ko'rsatilmaydi
            var bg = UiKit.NewImage("Weapon", p, new Color(0f, 0f, 0f, 0.1f), null);
            bg.raycastTarget = false;
            art.Put(bg.rectTransform, x, 380f, x + 112f, 492f);
            var ic = UiKit.NewImage("Icon", bg.transform, Color.white, IconDatabase.Item(w.id));
            ic.enabled = ic.sprite != null;
            ic.preserveAspect = true;
            ic.raycastTarget = false;
            UiKit.Place(ic.rectTransform, Vector2.zero, Vector2.one, new Vector2(8f, 8f), new Vector2(-8f, -8f));
            x += 122f;
        }
        Line(p, "Jangda hech narsa sarflanmaydi", 24, TextAnchor.MiddleLeft, 330f, 502f, 900f, 548f);
        winText.fontSize = 60;                                // qolgan soniyalar
        art.Put(winText.rectTransform, 910f, 400f, 1070f, 520f);
    }

    static Text Line(Transform p, string s, int size, TextAnchor a, float x0, float y0, float x1, float y1)
    {
        var t = UiKit.NewText("T", p, size, a);
        t.color = WindowArt.Ink;
        t.supportRichText = false;
        t.resizeTextForBestFit = true;
        t.resizeTextMinSize = 14;
        t.resizeTextMaxSize = size;
        t.text = s;
        WindowArt.Message.Put(t.rectTransform, x0, y0, x1, y1);
        return t;
    }

    static void Stat(Transform p, string icon, Color c, int value, float x)
    {
        var i = UiKit.NewImage("I", p, c, IconDatabase.Load("Icons/" + icon) ?? UiKit.Circle);
        i.preserveAspect = true;
        i.raycastTarget = false;
        WindowArt.Message.Put(i.rectTransform, x, 314f, x + 52f, 366f);
        Line(p, value.ToString(), 36, TextAnchor.MiddleLeft, x + 64f, 312f, x + 220f, 368f);
    }

    static void Btn(Transform parent, string label, UnityEngine.Events.UnityAction act, string skin, float x0, float x1)
    {
        Image bg;
        var t = UiKit.MakeButton(parent, label, act, 34, out bg);
        DuelBattle.Skin(bg, t, IconDatabase.Load(skin));
        WindowArt.Message.Put(bg.rectTransform, x0, 632f, x1, 718f);
    }
}
