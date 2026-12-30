using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Klanlar. Qo'shilish 10-darajadan, ochish 50-darajadan, ko'pi bilan 30 kishi.
// Boshliq tanlaydi: hamma kira oladi yoki ruxsat bilan. Yordamchi so'rovlarni qabul qiladi va oddiy a'zolarni chiqara oladi.
// Bazada: cinfo/{klan} — nomi, boshlig'i, soni; cmem/{klan}/{uid} — a'zolar; cuser/{uid} — kim qaysi klanda;
// creq/{klan}/{uid} — so'rovlar; cname/{nom} — nomlar takrorlanmasin; cpos/{klan}/{uid} — klandoshlar joyi.
// Har amal bitta yozuvda bajariladi: yo hammasi o'tadi, yo hech biri. Shartlarni Firebase qoidalari ham tekshiradi.
public class ClanSystem : MonoBehaviour
{
    public const int JoinLevel = 10, CreateLevel = 50, MaxMembers = 30;

    public class Clan { public string id, name = "", key = "", about = "", owner = ""; public int mode, count; public double made; }
    public class Member { public string uid, name; public int level, role; public double since; }     // role: 0 a'zo, 1 yordamchi, 2 boshliq

    [Serializable] class RawClan { public string n = ""; public string k = ""; public string d = ""; public string o = ""; public int m; public int c; public double t; }
    [Serializable] class RawMember { public string n = ""; public int l = 1; public int r; public double t; }

    public static ClanSystem Instance { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Create()
    {
        if (Instance != null) return;
        var go = new GameObject("ClanSystem");
        DontDestroyOnLoad(go);
        Instance = go.AddComponent<ClanSystem>();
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

    // ---------- boshqa tizimlar uchun ----------
    public static string ClanId { get { return Instance != null && Instance.mine != null ? Instance.mine.id : ""; } }
    public static string ClanName { get { return Instance != null && Instance.mine != null ? Instance.mine.name : ""; } }
    public static bool IsMate(string uid) { return Instance != null && Instance.mine != null && Instance.members.ContainsKey(uid); }
    public static Member Mate(string uid) { Member m; return Instance != null && Instance.members.TryGetValue(uid, out m) ? m : null; }
    public static int Requests { get { return Instance != null && Instance.MyRole >= 1 ? Instance.requests.Count : 0; } }

    static string MyId { get { return Preview ? "men_sinov" : CloudSave.UserId; } }
    static string MyName { get { return OnlinePlayers.Clean(GameSettings.PlayerName); } }
    static float Now { get { return Time.realtimeSinceStartup; } }
    int MyLevel { get { return Mathf.Max(Preview ? CreateLevel : 1, prog != null ? prog.Level : 1); } }     // Unity ichidagi sinovda hammasi ochiq
    int MyRole { get { Member m; return mine != null && members.TryGetValue(MyId, out m) ? m.role : 0; } }

    ProgressionSystem prog;
    TravelController travel;
    SurvivalStats stats;
    Clan mine;
    readonly Dictionary<string, Member> members = new Dictionary<string, Member>();
    readonly Dictionary<string, Member> requests = new Dictionary<string, Member>();
    readonly HashSet<string> asked = new HashSet<string>();         // so'rov yuborilgan klanlar
    string owner = null;
    bool loading, acting, known, nameSent;
    float nextLoad;

    void OnEnable() { SceneManager.sceneLoaded += OnScene; Find(); }
    void OnDisable() { SceneManager.sceneLoaded -= OnScene; }

    void OnScene(Scene s, LoadSceneMode m)
    {
        StopAllCoroutines();
        loading = acting = searching = false;
        Close();
        Find();
    }

    void Find()
    {
        prog = FindFirstObjectByType<ProgressionSystem>();
        travel = FindFirstObjectByType<TravelController>();
        stats = FindFirstObjectByType<SurvivalStats>();
        nextLoad = Now + 7f;
    }

    void Update()
    {
        if (travel == null) return;
        string id = CloudSave.SignedIn || Preview ? MyId : "";
        if (id != owner)
        {
            owner = id;
            mine = null;
            known = Preview;
            nameSent = false;
            members.Clear();
            requests.Clear();
            asked.Clear();
            found.Clear();
            Tell();
        }
        if (win != null)
        {
            if (travel.locked || (stats != null && stats.IsDead) || Input.GetKeyDown(KeyCode.Escape)) Close();
            else if (dirty) { dirty = false; Fill(); }
        }
        if (Preview || id.Length == 0 || loading || acting || Now < nextLoad || Application.internetReachability == NetworkReachability.NotReachable) return;
        StartCoroutine(Load());
    }

    void Tell() { dirty = true; }

    // ---------- o'qish ----------
    static IEnumerator Get(string path, Action<bool, string> done) { return DuelInvites.Ask("GET", path, null, done); }

    IEnumerator Load()
    {
        loading = true;
        bool ok = false;
        string text = "";
        yield return Get("cuser/" + MyId, (o, s) => { ok = o; text = s; });
        if (!ok) { loading = false; nextLoad = Now + 120f; yield break; }
        string id = DuelLink.Unquote(text);
        if (id.Length == 0)
        {
            bool had = mine != null;
            mine = null;
            members.Clear();
            requests.Clear();
            if (had) Toast.Show("Siz endi klanda emassiz", 3f);
            if (had || !known) Tell();
            known = true;
            loading = false;
            nextLoad = Now + (win != null || asked.Count > 0 ? 20f : 90f);
            yield break;
        }
        RawClan rc = null;
        yield return Get("cinfo/" + id, (o, s) => { ok = o; if (o) rc = DuelLink.Read<RawClan>(s); });
        string mem = "";
        if (ok) yield return Get("cmem/" + id, (o, s) => { ok = o; mem = s; });
        if (!ok || rc == null || string.IsNullOrEmpty(rc.n)) { loading = false; nextLoad = Now + 60f; yield break; }
        bool joined = mine == null && known;
        mine = Info(id, rc);
        ReadMembers(mem, members);
        requests.Clear();
        if (MyRole >= 1)
        {
            string rq = "";
            yield return Get("creq/" + id, (o, s) => { if (o) rq = s; });
            ReadMembers(rq, requests);
            foreach (var k in new List<string>(requests.Keys)) if (members.ContainsKey(k)) requests.Remove(k);
        }
        asked.Clear();
        known = true;
        loading = false;
        nextLoad = Now + (win != null ? 15f : 90f);
        if (joined) Toast.Show("Siz «" + mine.name + "» klanidasiz", 3f);
        Tell();

        // ismim yoki darajam o'zgargan bo'lsa, ro'yxatda ham yangilanadi
        Member me;
        if (!nameSent && members.TryGetValue(MyId, out me))
        {
            nameSent = true;
            if (me.name != MyName || me.level != MyLevel)
                DuelInvites.Later("PATCH", "cmem/" + id + "/" + MyId, "{" + J("n", MyName) + ",\"l\":" + MyLevel + "}", 0f);
        }
    }

    static Clan Info(string id, RawClan r)
    {
        return new Clan { id = id, name = CleanText(r.n, 16), key = r.k ?? "", about = CleanText(r.d, 80), owner = r.o ?? "", mode = r.m, count = Mathf.Clamp(r.c, 0, MaxMembers), made = r.t };
    }

    static void ReadMembers(string json, Dictionary<string, Member> to)
    {
        to.Clear();
        foreach (Match m in OnlinePlayers.Entry.Matches(json ?? ""))
        {
            var r = DuelLink.Read<RawMember>("{" + m.Groups[2].Value + "}");
            if (r == null || string.IsNullOrEmpty(r.n)) continue;
            string u = m.Groups[1].Value;
            to[u] = new Member { uid = u, name = OnlinePlayers.Clean(r.n), level = Mathf.Max(1, r.l), role = Mathf.Clamp(r.r, 0, 2), since = r.t };
        }
    }

    // ---------- yozuv ----------
    const string Stamp = "{\".sv\":\"timestamp\"}";
    static string J(string key, string v) { return DuelLink.Quote(key) + ":" + DuelLink.Quote(v); }
    static string Null(string path) { return DuelLink.Quote(path) + ":null"; }
    static string Row(string name, int level, int role) { return "{" + J("n", name) + ",\"l\":" + level + (role >= 0 ? ",\"r\":" + role : "") + ",\"t\":" + Stamp + "}"; }

    static string CleanText(string s, int max)
    {
        var sb = new StringBuilder();
        foreach (char ch in s ?? "")
            if (!char.IsControl(ch) && "{}\"\\<>".IndexOf(ch) < 0 && sb.Length < max) sb.Append(ch);
        return Regex.Replace(sb.ToString(), " {2,}", " ").Trim();
    }

    // qidirish va takrorlanmaslik uchun: faqat harf va raqam, kichik harflarda
    static string KeyOf(string name)
    {
        var sb = new StringBuilder();
        foreach (char ch in name.ToLowerInvariant()) if (char.IsLetterOrDigit(ch)) sb.Append(ch);
        return sb.ToString();
    }

    // bitta amal: baza qabul qilsa local() shu zahoti ekranda ham bajariladi, keyin ro'yxat qayta o'qiladi
    void Do(string body, string done, string denied, Action local)
    {
        if (acting) return;
        if (Preview) { local(); Toast.Show(done, 3f); Tell(); return; }
        StartCoroutine(DoRun(body, done, denied, local));
    }

    IEnumerator DoRun(string body, string done, string denied, Action local)
    {
        acting = true;
        while (loading) yield return null;
        bool ok = false;
        string ans = "";
        yield return DuelInvites.Ask("PATCH", "", body, (o, s) => { ok = o; ans = s; });
        acting = false;
        nextLoad = Now + 1f;
        if (!ok && mine == null && win != null) Find(findText);      // sonlar yangilansin
        if (ok) { local(); Toast.Show(done, 3f); }
        else Toast.Show(ans.Contains("Permission denied") ? denied : "Amal bajarilmadi. Internetni tekshiring", 4f);
        Tell();
    }

    string Count(Clan c, int delta) { return "\"cinfo/" + c.id + "/c\":" + (c.count + delta); }

    void Found(string name, string about, int mode)
    {
        name = CleanText(name, 16);
        about = CleanText(about, 80);
        string key = KeyOf(name);
        if (MyLevel < CreateLevel) { Toast.Show("Klan ochish " + CreateLevel + "-darajada ochiladi"); return; }
        if (key.Length < 3) { Toast.Show("Klan nomi kamida 3 ta harfdan iborat bo'lsin"); return; }
        string id = Guid.NewGuid().ToString("N"), me = MyId;
        var c = new Clan { id = id, name = name, key = key, about = about, owner = me, mode = mode, count = 1 };
        string body = "{\"cinfo/" + id + "\":{" + J("n", name) + "," + J("k", key) + "," + J("d", about) + "," + J("o", me) + ",\"m\":" + mode + ",\"c\":1,\"t\":" + Stamp + "}," +
                      "\"cmem/" + id + "/" + me + "\":" + Row(MyName, MyLevel, 2) + "," + J("cuser/" + me, id) + "," + J("cname/" + key, id) + "}";
        Do(body, "«" + name + "» klani ochildi", "Klan ochilmadi: bunday nom band bo'lishi mumkin", () =>
        {
            mine = c;
            members.Clear();
            members[me] = new Member { uid = me, name = MyName, level = MyLevel, role = 2 };
            page = Page.Main;
        });
    }

    void Join(Clan c)
    {
        if (MyLevel < JoinLevel) { Toast.Show("Klanga qo'shilish " + JoinLevel + "-darajada ochiladi"); return; }
        string me = MyId;
        if (c.mode == 1)
        {
            if (asked.Contains(c.id)) { Toast.Show("So'rov yuborilgan. Boshliq javobini kuting"); return; }
            Do("{\"creq/" + c.id + "/" + me + "\":" + Row(MyName, MyLevel, -1) + "}", "So'rov yuborildi", "So'rov qabul qilinmadi", () => asked.Add(c.id));
            return;
        }
        Do("{\"cmem/" + c.id + "/" + me + "\":" + Row(MyName, MyLevel, 0) + "," + J("cuser/" + me, c.id) + "," + Count(c, 1) + "}",
           "Siz «" + c.name + "» klanidasiz", "Qo'shilib bo'lmadi: klan to'lgan yoki yopilgan. Qayta urinib ko'ring", () =>
           {
               c.count++;
               mine = c;
               members.Clear();
               members[me] = new Member { uid = me, name = MyName, level = MyLevel };
               if (Preview) SampleMembers();
               known = true;
           });
    }

    void Answer(Member r, bool yes)
    {
        string path = "creq/" + mine.id + "/" + r.uid;
        if (!yes) { Do("{" + Null(path) + "}", "So'rov rad etildi", "Amal bajarilmadi", () => requests.Remove(r.uid)); return; }
        if (mine.count >= MaxMembers) { Toast.Show("Klan to'lgan: " + MaxMembers + " kishi"); return; }
        Do("{\"cmem/" + mine.id + "/" + r.uid + "\":" + Row(r.name, r.level, 0) + "," + J("cuser/" + r.uid, mine.id) + "," + Null(path) + "," + Count(mine, 1) + "}",
           r.name + " klanga qo'shildi", "Qo'shib bo'lmadi: u boshqa klanga kirgan bo'lishi mumkin", () =>
           {
               requests.Remove(r.uid);
               members[r.uid] = new Member { uid = r.uid, name = r.name, level = r.level };
               mine.count++;
           });
    }

    void Kick(Member m)
    {
        Do("{" + Null("cmem/" + mine.id + "/" + m.uid) + "," + Null("cuser/" + m.uid) + "," + Null("cpos/" + mine.id + "/" + m.uid) + "," + Count(mine, -1) + "}",
           m.name + " klandan chiqarildi", "Amal bajarilmadi", () => { members.Remove(m.uid); mine.count--; chosen = null; });
    }

    void SetRole(Member m, int role)
    {
        Do("{\"cmem/" + mine.id + "/" + m.uid + "/r\":" + role + "}", role == 1 ? m.name + " endi yordamchi" : m.name + " endi oddiy a'zo", "Amal bajarilmadi", () => m.role = role);
    }

    void GiveLead(Member m)
    {
        string me = MyId;
        Do("{\"cmem/" + mine.id + "/" + m.uid + "/r\":2,\"cmem/" + mine.id + "/" + me + "/r\":1," + J("cinfo/" + mine.id + "/o", m.uid) + "}",
           m.name + " endi klan boshlig'i", "Amal bajarilmadi", () => { m.role = 2; members[me].role = 1; mine.owner = m.uid; });
    }

    void SetMode(int mode)
    {
        Do("{\"cinfo/" + mine.id + "/m\":" + mode + "}", mode == 1 ? "Endi klanga ruxsat bilan kiriladi" : "Endi klanga hamma kira oladi", "Amal bajarilmadi", () => mine.mode = mode);
    }

    // boshliq ketsa, o'rniga kim qoladi: avval yordamchi, keyin eng eski a'zo
    Member Heir()
    {
        Member best = null;
        foreach (var m in members.Values)
            if (m.uid != MyId && (best == null || m.role > best.role || (m.role == best.role && m.since < best.since))) best = m;
        return best;
    }

    string LeaveBody()
    {
        string me = MyId, c = mine.id;
        string common = Null("cmem/" + c + "/" + me) + "," + Null("cuser/" + me) + "," + Null("cpos/" + c + "/" + me);
        if (MyRole < 2) return "{" + common + "," + Count(mine, -1) + "}";
        var h = Heir();
        if (h == null) return "{" + common + "," + Null("cinfo/" + c) + "," + Null("cname/" + mine.key) + "," + Null("creq/" + c) + "," + Null("chat/c/" + c) + "}";     // oxirgi odam: klan yopiladi
        return "{" + common + "," + Count(mine, -1) + ",\"cmem/" + c + "/" + h.uid + "/r\":2," + J("cinfo/" + c + "/o", h.uid) + "}";
    }

    void Leave()
    {
        Do(LeaveBody(), "Klandan chiqdingiz", "Amal bajarilmadi. Qayta urinib ko'ring", () => { mine = null; members.Clear(); requests.Clear(); chosen = null; });
    }

    // akkaunt o'chirilganda klandan ham chiqadi
    public static void Forget(string token)
    {
        var s = Instance;
        if (s == null || s.mine == null || Preview) return;
        s.StartCoroutine(OnlinePlayers.Send("PATCH", "", s.LeaveBody(), token, (ok, t) => { }));
        s.mine = null;
        s.members.Clear();
    }

    // ---------- klanlar ro'yxati ----------
    readonly List<Clan> found = new List<Clan>();
    bool searching;
    string findText = "";

    IEnumerator Search(string text)
    {
        searching = true;
        string key = KeyOf(text);
        string q = key.Length > 0
            ? "cinfo?orderBy=%22k%22&startAt=" + Uri.EscapeDataString("\"" + key + "\"") + "&endAt=" + Uri.EscapeDataString("\"" + key + "\uf8ff\"") + "&limitToFirst=40"
            : "cinfo?orderBy=%22c%22&endAt=" + (MaxMembers - 1) + "&limitToLast=40";
        bool ok = false;
        string ans = "";
        yield return Get(q, (o, s) => { ok = o; ans = s; });
        searching = false;
        found.Clear();
        foreach (Match m in OnlinePlayers.Entry.Matches(ans))
        {
            var r = DuelLink.Read<RawClan>("{" + m.Groups[2].Value + "}");
            if (r != null && !string.IsNullOrEmpty(r.n)) found.Add(Info(m.Groups[1].Value, r));
        }
        found.Sort((a, b) => b.count.CompareTo(a.count));
        if (pick != null) pick = found.Find(c => c.id == pick.id);
        findNote = !ok ? "Ulanib bo'lmadi. Internetni tekshiring" : found.Count == 0 ? (key.Length > 0 ? "Bunday klan topilmadi" : "Hali klanlar yo'q") : "";
        dirty = true;
    }

    void Find(string text)
    {
        findText = text;
        if (Preview)
        {
            found.Clear();
            string k = KeyOf(text);
            string[] n = { "Cho'l bo'rilari", "Shimol qalqoni", "Yolg'iz ovchilar" };
            for (int i = 0; i < 3; i++)
                if (KeyOf(n[i]).StartsWith(k)) found.Add(new Clan { id = "klan" + i, name = n[i], key = KeyOf(n[i]), about = "Birga ov qilamiz, bir-birimizga yordam beramiz", owner = "sinov1", mode = i % 2, count = 3 + i * 7 });
            findNote = found.Count == 0 ? "Bunday klan topilmadi" : "";
            dirty = true;
            return;
        }
        if (!searching) StartCoroutine(Search(text));
    }

    void SampleMembers()
    {
        members["sinov1"] = new Member { uid = "sinov1", name = "Botir", level = 54, role = 1 };
        members["sinov2"] = new Member { uid = "sinov2", name = "Malika", level = 19, role = 0 };
        members[MyId].role = 2;         // sinovda boshliq bo'lib ko'rish uchun
        requests["sinov3"] = new Member { uid = "sinov3", name = "Jasur", level = 12 };
    }

    // ---------- oyna ----------
    enum Page { Main, Create }
    Page page = Page.Main;
    GameObject win;
    Transform root;
    RectTransform listRt, infoRt;
    Text titleText, leftText, rightText, okText, noteText;
    InputField findInput;
    Button okBtn;
    Action okAct;
    bool dirty, sure;
    Clan pick;
    string chosen, findNote = "", newName = "", newAbout = "";
    int newMode;

    public void Close()
    {
        if (win != null) Destroy(win);
        win = null;
    }

    public void Open()
    {
        if (win != null || travel == null || travel.locked) return;
        if (!CloudSave.SignedIn && !Preview) { Toast.Show("Klan uchun Google orqali kiring: Sozlamalar, Akkaunt", 3f); return; }
        page = Page.Main;
        pick = null;
        chosen = null;
        sure = false;
        nextLoad = Mathf.Min(nextLoad, Now + 0.5f);

        var art = WindowArt.Parcel;
        win = UiKit.MakeCanvas("ClanUI", 34).gameObject;
        var back = UiKit.NewImage("Back", win.transform, new Color(0f, 0f, 0f, 0.6f), null);
        UiKit.Place(back.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        var p = art.Make(back.transform);
        UiKit.PlaceFixed(p.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, art.Size(1380f));
        root = p.transform;
        titleText = Label(root, 44, TextAnchor.MiddleCenter);
        art.Put(titleText.rectTransform, 325f, 46f, 832f, 108f);
        leftText = Label(root, 28, TextAnchor.MiddleCenter);
        art.Put(leftText.rectTransform, 92f, 190f, 542f, 236f);
        rightText = Label(root, 28, TextAnchor.MiddleCenter);
        art.Put(rightText.rectTransform, 758f, 190f, 1066f, 236f);
        listRt = Column(art, 62f, 272f, 572f, 596f);
        infoRt = Column(art, 728f, 272f, 1096f, 596f);
        noteText = Label(root, 28, TextAnchor.MiddleCenter);
        art.Put(noteText.rectTransform, 90f, 330f, 544f, 540f);
        findInput = MakeInput(root, "Nomi bo'yicha qidirish", 16, 28, s => Find(s));
        art.Put((RectTransform)findInput.transform, 86f, 188f, 548f, 238f);
        art.Button(root, "Yopish", () => { if (page == Page.Create) { page = Page.Main; dirty = true; } else Close(); }, 34, WindowArt.Cream, 184f, 672f, 448f, 725f, out Image cb);
        closeText = cb.GetComponentInChildren<Text>();
        okText = art.Button(root, "", () => { if (okAct != null && !acting) okAct(); }, 32, WindowArt.Cream, 781f, 672f, 1043f, 725f, out Image ob);
        okBtn = ob.GetComponent<Button>();
        if (mine == null) Find("");
        dirty = true;
    }
    Text closeText;

    static readonly Color Soft = new Color(0f, 0f, 0f, 0.09f), Sel = new Color(0.45f, 0.6f, 0.2f, 0.5f);

    void Ok(string label, Action act)
    {
        okText.text = label;
        okAct = act;
        okBtn.interactable = act != null;
    }

    void Fill()
    {
        // yozilayotgan matn yo'qolmasin: oyna qayta chizilganda qiymatlar o'zgaruvchilardan olinadi
        Clear(listRt);
        Clear(infoRt);
        noteText.text = "";
        bool inside = mine != null;
        findInput.gameObject.SetActive(!inside);
        leftText.gameObject.SetActive(inside);
        closeText.text = !inside && page == Page.Create ? "Orqaga" : "Yopish";
        if (inside) FillMine();
        else FillFind();
    }

    void FillFind()
    {
        titleText.text = "Klanlar";
        noteText.text = searching && found.Count == 0 ? "Qidirilmoqda..." : findNote;
        foreach (var c in found)
        {
            var k = c;
            var r = Item(listRt, pick != null && pick.id == c.id ? Sel : Soft, () => { pick = k; page = Page.Main; dirty = true; });
            Line(r, c.name, 30, true);
            Line(r, c.count + "/" + MaxMembers + "     " + (c.mode == 1 ? "ruxsat bilan" : "hamma kira oladi"), 23, false);
        }

        if (page == Page.Create)
        {
            rightText.text = "Yangi klan";
            Edit("Klan nomi", newName, 16, s => newName = s);
            Edit("Klan haqida", newAbout, 80, s => newAbout = s);
            Item2(newMode == 0 ? "Kirish: hamma kira oladi" : "Kirish: ruxsat bilan", () => { newMode = 1 - newMode; dirty = true; });
            Ok("Klan ochish", () => Found(newName, newAbout, newMode));
            return;
        }
        if (pick != null)
        {
            rightText.text = pick.name;
            Line(infoRt, pick.count + "/" + MaxMembers + " kishi", 28, true);
            Line(infoRt, pick.mode == 1 ? "Boshliq ruxsati bilan kiriladi" : "Hamma kira oladi", 26, false);
            if (pick.about.Length > 0) Line(infoRt, pick.about, 26, false);
            if (MyLevel < JoinLevel) Line(infoRt, "Klanga qo'shilish " + JoinLevel + "-darajada ochiladi", 26, true);
            bool full = pick.count >= MaxMembers, sent = asked.Contains(pick.id);
            Ok(full ? "Joy yo'q" : pick.mode == 0 ? "Qo'shilish" : sent ? "Yuborilgan" : "So'rov yuborish", full || sent || MyLevel < JoinLevel ? (Action)null : () => Join(pick));
            return;
        }
        rightText.text = "Klan";
        Line(infoRt, "Klandoshlar xaritada yashil rangda ko'rinadi va o'z chatiga ega bo'ladi.", 26, false);
        Line(infoRt, "Qo'shilish: " + JoinLevel + "-daraja\nKlan ochish: " + CreateLevel + "-daraja\nKo'pi bilan " + MaxMembers + " kishi", 26, true);
        Ok("Klan ochish", MyLevel >= CreateLevel ? () => { page = Page.Create; dirty = true; } : (Action)null);
    }

    static string RoleName(int r) { return r == 2 ? "boshliq" : r == 1 ? "yordamchi" : "a'zo"; }

    void FillMine()
    {
        titleText.text = mine.name;
        leftText.text = "A'zolar   " + members.Count + "/" + MaxMembers;
        var l = new List<Member>(members.Values);
        l.Sort((a, b) => a.role != b.role ? b.role.CompareTo(a.role) : b.level.CompareTo(a.level));
        foreach (var m in l)
        {
            var who = m;
            bool on = m.uid == MyId || OnlinePlayers.IsOnline(m.uid);
            var r = Item(listRt, chosen == m.uid ? Sel : Soft, () => { chosen = chosen == who.uid ? null : who.uid; sure = false; dirty = true; });
            Line(r, m.name + "   " + m.level + (m.uid == MyId ? "   (siz)" : ""), 30, true);
            Line(r, RoleName(m.role) + (on ? "     o'yinda" : ""), 23, false);
        }

        int my = MyRole;
        Member c;
        if (chosen != null && chosen != MyId && members.TryGetValue(chosen, out c))
        {
            rightText.text = c.name;
            Item2("Xabar yozish", () => { Close(); if (ChatSystem.Instance != null) ChatSystem.Instance.OpenPrivate(c.uid, c.name, c.level); });
            if (my == 2) Item2(c.role == 1 ? "Yordamchilikdan olish" : "Yordamchi qilish", () => SetRole(c, c.role == 1 ? 0 : 1));
            if (my == 2) Sure("Boshliqlikni berish", () => GiveLead(c));
            if (my > c.role) Sure("Klandan chiqarish", () => Kick(c));
            Ok("Orqaga", () => { chosen = null; dirty = true; });
            return;
        }
        rightText.text = requests.Count > 0 && my >= 1 ? "So'rovlar: " + requests.Count : "Klan haqida";
        if (my >= 1)
            foreach (var q in new List<Member>(requests.Values))
            {
                var who = q;
                var r = Item(infoRt, new Color(0.85f, 0.5f, 0.1f, 0.25f), null);
                Line(r, q.name + "   " + q.level, 28, true);
                var row = UiKit.NewRect("Row", r);
                var h = row.gameObject.AddComponent<HorizontalLayoutGroup>();
                h.spacing = 8f;
                h.childControlWidth = h.childControlHeight = h.childForceExpandWidth = h.childForceExpandHeight = true;
                row.gameObject.AddComponent<LayoutElement>().preferredHeight = 60f;
                Small(row, "Rad etish", () => Answer(who, false));
                Small(row, "Qabul qilish", () => Answer(who, true));
            }
        if (mine.about.Length > 0) Line(infoRt, mine.about, 26, false);
        string mode = mine.mode == 1 ? "Kirish: ruxsat bilan" : "Kirish: hamma kira oladi";
        if (my == 2) Item2(mode + "\n(o'zgartirish)", () => SetMode(1 - mine.mode));
        else Line(infoRt, mode, 26, false);
        var heir = my == 2 ? Heir() : null;
        if (my == 2) Line(infoRt, heir != null ? "Siz chiqsangiz, boshliq: " + heir.name : "Siz chiqsangiz, klan yopiladi", 23, false);
        Sure("Klandan chiqish", Leave);
        Ok("Klan chati", () => { Close(); if (ChatSystem.Instance != null) ChatSystem.Instance.OpenClan(); });
    }

    // qaytarib bo'lmaydigan amal: ikki marta bosiladi
    string sureFor = "";
    void Sure(string label, Action act)
    {
        bool armed = sure && sureFor == label;
        Item2(armed ? "Aniqmi? Yana bosing" : label, () =>
        {
            if (sure && sureFor == label) { sure = false; act(); }
            else { sure = true; sureFor = label; }
            dirty = true;
        }, armed ? new Color(0.75f, 0.15f, 0.08f, 0.45f) : Soft);
    }

    // ---------- oyna qismlari ----------
    static void Clear(RectTransform rt)
    {
        for (int i = rt.childCount - 1; i >= 0; i--)
        {
            var g = rt.GetChild(i).gameObject;
            g.SetActive(false);
            Destroy(g);
        }
    }

    static Text Label(Transform p, int size, TextAnchor a)
    {
        var t = UiKit.NewText("T", p, size, a);
        t.color = WindowArt.Ink;
        t.supportRichText = false;
        t.resizeTextForBestFit = true;
        t.resizeTextMinSize = 14;
        t.resizeTextMaxSize = size;
        return t;
    }

    static void Line(Transform p, string s, int size, bool bold)
    {
        var t = UiKit.NewText("T", p, size, TextAnchor.UpperLeft);
        t.color = WindowArt.Ink;
        t.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
        t.supportRichText = false;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.text = s;
    }

    static void Vertical(GameObject g, int side, int top, float gap)
    {
        var v = g.AddComponent<VerticalLayoutGroup>();
        v.padding = new RectOffset(side, side, top, top);
        v.spacing = gap;
        v.childControlWidth = v.childControlHeight = v.childForceExpandWidth = true;
        v.childForceExpandHeight = false;
    }

    static Transform Item(RectTransform list, Color back, UnityEngine.Events.UnityAction act)
    {
        var bg = UiKit.NewImage("Item", list, back, null);
        Vertical(bg.gameObject, 14, 9, 2f);
        if (act != null)
        {
            var b = bg.gameObject.AddComponent<Button>();
            b.targetGraphic = bg;
            b.onClick.AddListener(act);
        }
        return bg.transform;
    }

    void Item2(string label, UnityEngine.Events.UnityAction act) { Item2(label, act, new Color(0f, 0f, 0f, 0.14f)); }

    void Item2(string label, UnityEngine.Events.UnityAction act, Color back)
    {
        var bg = UiKit.NewImage("Action", infoRt, back, null);
        bg.gameObject.AddComponent<LayoutElement>().preferredHeight = 70f;
        var b = bg.gameObject.AddComponent<Button>();
        b.targetGraphic = bg;
        b.onClick.AddListener(act);
        var t = Label(bg.transform, 27, TextAnchor.MiddleCenter);
        t.text = label;
        UiKit.Place(t.rectTransform, Vector2.zero, Vector2.one, new Vector2(8f, 4f), new Vector2(-8f, -4f));
    }

    static void Small(Transform row, string label, UnityEngine.Events.UnityAction act)
    {
        Image bg;
        var t = UiKit.MakeButton(row, label, act, 24, out bg);
        DuelBattle.Skin(bg, t, IconDatabase.Load(label == "Rad etish" ? "Icons/ui_btn_light" : "Icons/ui_btn_green"));
        t.resizeTextForBestFit = true;
        t.resizeTextMinSize = 12;
        t.resizeTextMaxSize = 24;
    }

    void Edit(string hint, string value, int max, Action<string> set)
    {
        var bg = UiKit.NewImage("Edit", infoRt, new Color(1f, 0.97f, 0.88f, 0.75f), null);
        bg.gameObject.AddComponent<LayoutElement>().preferredHeight = 72f;
        var i = MakeInput(bg.transform, hint, max, 28, null);
        UiKit.Place((RectTransform)i.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        i.text = value;
        i.onValueChanged.AddListener(s => set(s));
    }

    static InputField MakeInput(Transform p, string hint, int max, int size, Action<string> end)
    {
        var box = UiKit.NewImage("Input", p, new Color(1f, 1f, 1f, 0f), null);
        var txt = UiKit.NewText("Text", box.transform, size, TextAnchor.MiddleLeft);
        UiKit.Place(txt.rectTransform, Vector2.zero, Vector2.one, new Vector2(16f, 2f), new Vector2(-10f, -2f));
        txt.color = WindowArt.Ink;
        txt.supportRichText = false;
        txt.horizontalOverflow = HorizontalWrapMode.Overflow;
        var ph = UiKit.NewText("Hint", box.transform, size - 2, TextAnchor.MiddleLeft);
        UiKit.Place(ph.rectTransform, Vector2.zero, Vector2.one, new Vector2(16f, 2f), new Vector2(-10f, -2f));
        ph.color = new Color(0.22f, 0.16f, 0.10f, 0.55f);
        ph.fontStyle = FontStyle.Italic;
        ph.text = hint;
        var i = box.gameObject.AddComponent<InputField>();
        i.textComponent = txt;
        i.placeholder = ph;
        i.targetGraphic = box;
        i.characterLimit = max;
        if (end != null) i.onEndEdit.AddListener(s => end(s));
        return i;
    }

    RectTransform Column(WindowArt art, float x0, float y0, float x1, float y1)
    {
        var a = UiKit.NewImage("Area", root, new Color(1f, 1f, 1f, 0f), null);
        art.Put(a.rectTransform, x0, y0, x1, y1);
        a.gameObject.AddComponent<RectMask2D>();
        var c = UiKit.NewRect("Content", a.transform);
        c.anchorMin = new Vector2(0f, 1f);
        c.anchorMax = Vector2.one;
        c.pivot = new Vector2(0.5f, 1f);
        c.offsetMin = c.offsetMax = Vector2.zero;
        Vertical(c.gameObject, 6, 6, 8f);
        c.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        var s = a.gameObject.AddComponent<ScrollRect>();
        s.viewport = a.rectTransform;
        s.content = c;
        s.horizontal = false;
        s.movementType = ScrollRect.MovementType.Clamped;
        s.scrollSensitivity = 30f;
        return c;
    }
}
