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
    readonly string id, uid, other;
    readonly bool host;
    public readonly bool Local;             // sinov: internet yo'q, raqibni kompyuter o'ynaydi
    public bool OtherLeft { get; private set; }
    int polls;
    bool closed;

    public DuelLink(string id, string uid, string other, bool host)
    {
        this.id = id;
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
        yield return DuelInvites.Ask("GET", "duels/" + id + "/t/" + n, null, (o, s) => { ok = o; text = s; });
        var t = ok ? Read<DTurn>(Unquote(text)) : null;
        if (ok && t == null && !OtherLeft && ++polls % 3 == 0)
            yield return DuelInvites.Ask("GET", "duels/" + id + "/q/" + other, null, (o, s) => { if (o && s.Trim() == "true") OtherLeft = true; });
        got(ok, t);
    }

    // got(1: yozildi, 2: bu navbatni boshqa telefon yozib bo'lgan, 0: aloqa yo'q)
    public IEnumerator Post(DTurn mine, Action<int, DTurn> got)
    {
        if (Local) { got(1, null); yield break; }
        bool ok = false;
        string path = "duels/" + id + "/t/" + mine.n;
        yield return DuelInvites.Ask("PUT", path, Quote(JsonUtility.ToJson(mine)), (o, s) => ok = o);
        if (ok) { got(1, null); yield break; }
        DTurn t = null;
        yield return DuelInvites.Ask("GET", path, null, (o, s) => t = o ? Read<DTurn>(Unquote(s)) : null);
        if (t == null) got(0, null);
        else if (t.id == mine.id) got(1, null);
        else got(2, t);
    }

    public void Leave() { if (!Local) DuelInvites.Later("PUT", "duels/" + id + "/q/" + uid, "true", 0f); }

    public void Close()
    {
        if (closed) return;
        closed = true;
        if (!Local && host) DuelInvites.Forget(id, 60f);        // ikkinchi telefon oxirgi navbatni o'qib olsin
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
    public static void Forget(string id, float after)
    {
        if (Instance == null) return;
        Instance.StartCoroutine(Instance.ForgetRun(id, after));
    }

    IEnumerator ForgetRun(string id, float after)
    {
        if (after > 0f) yield return new WaitForSecondsRealtime(after);
        yield return Ask("DELETE", "duels/" + id, null, (ok, s) => { if (ok && PlayerPrefs.GetString("duel_old", "") == id) PlayerPrefs.DeleteKey("duel_old"); });
    }

    void CleanOld()
    {
        string old = PlayerPrefs.GetString("duel_old", "");
        if (old.Length > 0 && CloudSave.SignedIn) StartCoroutine(ForgetRun(old, 90f));
    }

    // ---------- jangchi va maydon ----------
    DFighter Fighter(string uid)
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

    static bool Fix(DFighter f)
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
        var ammo = new List<int>(f.d.ammo);
        f.d = new DDyn { ammo = ammo };
        foreach (var w in f.w)
        {
            if (w == null) return false;
            w.id = w.id ?? "";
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
        ShowWindow(o.name, o.level + "-daraja\n\nKuch sinashish: jangda hech narsa sarflanmaydi, sog'lig'ingizga ham ta'sir qilmaydi\n\nYopish uchun tashqariga bosing",
                   "Kuch sinashish", () => { CloseWindow(); if (Free && !working) StartCoroutine(Invite(o)); },
                   "Xabar yozish", () => { CloseWindow(); if (ChatSystem.Instance != null) ChatSystem.Instance.OpenPrivate(o.uid, o.name, o.level); });
        // tashqariga bosilsa yopiladi
        var shade = win.transform.GetChild(0).gameObject.AddComponent<Button>();
        shade.transition = Selectable.Transition.None;
        shade.onClick.AddListener(CloseWindow);
        win.transform.GetChild(0).GetChild(0).gameObject.AddComponent<Button>().transition = Selectable.Transition.None;
    }

    void Lock() { travel.locked = true; lockedByMe = true; }

    // yurib ketayotgan bo'lsa to'xtatadi
    void Halt()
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
        ShowWindow(o.name, "Taklif yuborilmoqda...", "Bekor qilish", () => cancel = true, null, null);
        string me = CloudSave.UserId, id = Guid.NewGuid().ToString("N");
        var a = Fighter(me);
        var f = a != null ? MakeField() : null;
        bool ok = false;
        if (a != null && me.Length > 0)
        {
            PlayerPrefs.SetString("duel_old", id);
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
        if (me.Length > 0) Forget(id, 0f);
        if (!cancel) Toast.Show(why, 3f);
    }

    // ---------- kelgan taklif ----------
    [Serializable] class InvRaw { public string d = ""; public string n = ""; public int l = 1; public double t; }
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
            if (seen.Contains(r.d) || (refused.TryGetValue(uid, out till) && Time.realtimeSinceStartup < till)) continue;
            if (best == null || r.t > best.t) { best = r; from = uid; }
        }
        if (best != null && Free && !working && win == null) yield return Popup(best, from);
    }

    IEnumerator Popup(InvRaw r, string from)
    {
        working = true;
        seen.Add(r.d);
        int answer = 0;
        string name = OnlinePlayers.Clean(r.n);
        ShowWindow(name, "", "Qabul qilish", () => answer = 1, "Rad etish", () => answer = 2);
        float end = Time.realtimeSinceStartup + PopupSeconds;
        while (answer == 0 && Time.realtimeSinceStartup < end && Free)
        {
            winText.text = name + " (" + Mathf.Max(1, r.l) + "-daraja) sizni kuch sinashishga chaqirmoqda.\nHech narsa sarflanmaydi.\n\n" + Mathf.CeilToInt(end - Time.realtimeSinceStartup);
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

    void ShowWindow(string title, string text, string b1, UnityEngine.Events.UnityAction a1, string b2, UnityEngine.Events.UnityAction a2)
    {
        CloseWindow();
        win = UiKit.MakeCanvas("DuelWindow", 60).gameObject;
        var back = UiKit.NewImage("Back", win.transform, new Color(0f, 0f, 0f, 0.55f), null);
        UiKit.Place(back.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        var paper = IconDatabase.Load("Icons/ui_paper_panel") ?? IconDatabase.Load("Icons/ui_parchment");
        var p = UiKit.NewImage("Window", back.transform, paper != null ? new Color(0.88f, 0.78f, 0.6f, 1f) : UiKit.PanelColor, paper);
        if (paper != null && paper.border != Vector4.zero) p.type = Image.Type.Sliced;
        UiKit.PlaceFixed(p.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(820f, 520f));
        var ink = paper != null ? new Color(0.22f, 0.16f, 0.10f) : UiKit.TextColor;
        var t = UiKit.NewText("Title", p.transform, 44, TextAnchor.MiddleCenter);
        t.color = ink;
        t.fontStyle = FontStyle.Bold;
        t.supportRichText = false;
        t.text = title;
        UiKit.Place(t.rectTransform, new Vector2(0.08f, 0.8f), new Vector2(0.92f, 0.95f), Vector2.zero, Vector2.zero);
        winText = UiKit.NewText("Text", p.transform, 32, TextAnchor.MiddleCenter);
        winText.color = ink;
        winText.supportRichText = false;
        winText.text = text;
        UiKit.Place(winText.rectTransform, new Vector2(0.08f, 0.3f), new Vector2(0.92f, 0.79f), Vector2.zero, Vector2.zero);
        bool two = b1 != null && b2 != null;
        if (b1 != null) Btn(p.transform, b1, a1, "Icons/ui_btn_green", two ? 0.52f : 0.28f, two ? 0.92f : 0.72f);
        if (b2 != null) Btn(p.transform, b2, a2, "Icons/ui_btn_light", 0.08f, 0.48f);
    }

    static void Btn(Transform parent, string label, UnityEngine.Events.UnityAction act, string skin, float x0, float x1)
    {
        Image bg;
        var t = UiKit.MakeButton(parent, label, act, 34, out bg);
        DuelBattle.Skin(bg, t, IconDatabase.Load(skin));
        UiKit.Place(bg.rectTransform, new Vector2(x0, 0.08f), new Vector2(x1, 0.26f), Vector2.zero, Vector2.zero);
    }
}
