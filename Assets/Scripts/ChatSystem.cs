using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Chat: ekranning chap chetidagi tugma bosilsa, chapdan 30% kenglikdagi oyna suriladi.
// Uch bo'lim: Global, Klan, Shaxsiy. Chatda faqat yozishiladi, narsa berilmaydi.
// Bazada: chat/g — global, chat/c/{klan} — klan, pm/{uid_uid} — shaxsiy, pmi/{uid} — suhbatlar ro'yxati, blk/{uid} — bloklanganlar,
// rep — shikoyatlar, clast/{uid} — oxirgi xabar vaqti (tez-tez yozib tashlashni qoida to'xtatadi).
public class ChatSystem : MonoBehaviour
{
    public const float Width = 0.3f;        // oyna kengligi (ekranga nisbatan)
    const int MaxText = 160;
    const int Keep = 100;                   // ekranda ko'pi bilan shuncha xabar
    const float LivePoll = 3f;              // ochiq suhbat
    const float InboxOpen = 15f, InboxClosed = 45f;
    const float SendGap = 3f;
    const double GlobalDays = 2, PrivateDays = 30, ClanDays = 7;      // eskirgan xabarlar o'chiriladi

    static readonly Color Ink = new Color(0.22f, 0.16f, 0.10f, 1f);
    static readonly Color Cream = new Color(0.95f, 0.9f, 0.8f, 1f);
    static readonly Color Dark = new Color(0.16f, 0.12f, 0.08f, 0.97f);

    enum Tab { Global, Clan, Private }

    class Msg { public string id, uid, name, text; public int level; public double t; }

    class Channel
    {
        public string path;
        public double last, days;
        public bool loaded, trimmed;
        public readonly List<Msg> list = new List<Msg>();
        public readonly HashSet<string> ids = new HashSet<string>();
    }

    class Talk { public string uid, name, from; public int level; public double t; }

    [Serializable] class RawMsg { public string u = ""; public string n = ""; public string m = ""; public string s = ""; public int l = 1; public double t; }

    public static ChatSystem Instance { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Create()
    {
        if (Instance != null) return;
        var go = new GameObject("ChatSystem");
        DontDestroyOnLoad(go);
        Instance = go.AddComponent<ChatSystem>();
    }

    // Unity ichida Google orqali kirib bo'lmaydi: oyna sinov xabarlari bilan ko'rsatiladi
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
    static bool Online { get { return Application.internetReachability != NetworkReachability.NotReachable; } }

    TravelController travel;
    SurvivalStats stats;
    ProgressionSystem prog;
    Tab tab = Tab.Global;
    bool open, sending, polling, inboxBusy, dirty;
    float nextLive, nextInbox, lastSend = -99f, slide;
    string owner = "";                      // ma'lumotlar qaysi akkauntniki
    string err = "";
    Channel global, clan;
    readonly Dictionary<string, Channel> privates = new Dictionary<string, Channel>();
    readonly List<Talk> talks = new List<Talk>();
    readonly Dictionary<string, string> blocked = new Dictionary<string, string>();
    Talk with;                              // ochiq shaxsiy suhbat

    void OnEnable() { SceneManager.sceneLoaded += OnScene; Find(); }
    void OnDisable() { SceneManager.sceneLoaded -= OnScene; }

    void OnScene(Scene s, LoadSceneMode m)
    {
        StopAllCoroutines();
        sending = polling = inboxBusy = false;
        Find();
    }

    void Find()
    {
        if (canvas != null) Destroy(canvas.gameObject);
        canvas = null;
        open = false;
        slide = 0f;
        travel = FindFirstObjectByType<TravelController>();
        stats = FindFirstObjectByType<SurvivalStats>();
        prog = FindFirstObjectByType<ProgressionSystem>();
        nextInbox = Now + 10f;
    }

    // akkaunt almashdi: eskisining suhbatlari ko'rinmasin
    void CheckOwner()
    {
        string id = CloudSave.SignedIn || Preview ? MyId : "";
        if (id == owner && global != null) return;
        owner = id;
        global = new Channel { path = "chat/g", days = GlobalDays };
        clan = null;
        privates.Clear();
        talks.Clear();
        blocked.Clear();
        with = null;
        dirty = true;
        if (Preview)
        {
            Sample(global, "sinov1", "Botir", 14, "Salom hammaga. Shahar yaqinida ayiqlar ko'payib qolibdi");
            Sample(global, "sinov2", "Malika", 9, "Kimda tuz bor? Yog'ochga almashaman");
            Sample(global, "sinov1", "Botir", 14, "Menda bor, 10 km yaqin kelsangiz posilka qilib jo'nataman");
            talks.Add(new Talk { uid = "sinov2", name = "Malika", level = 9, from = "sinov2", t = OnlinePlayers.ServerNow });
            Sample(PrivateOf("sinov2"), "sinov2", "Malika", 9, "Salom, tuz qoldimi?");
        }
        else if (id.Length > 0) StartCoroutine(LoadBlocked());
    }

    // klanga kirdi, chiqdi yoki almashdi
    void CheckClan()
    {
        string id = ClanSystem.ClanId, path = id.Length > 0 ? "chat/c/" + id : "";
        if (path == (clan != null ? clan.path : "")) return;
        clan = path.Length > 0 ? new Channel { path = path, days = ClanDays } : null;
        if (clan != null && Preview) Sample(clan, "sinov1", "Botir", 54, "Klanga xush kelibsiz!");
        dirty = true;
    }

    int ClanNew()
    {
        if (clan == null) return 0;
        double read = ReadAt(ClanSystem.ClanId);
        int n = 0;
        foreach (var m in clan.list) if (m.uid != MyId && m.t > read && !blocked.ContainsKey(m.uid)) n++;
        return n;
    }

    public void OpenClan()
    {
        tab = Tab.Clan;
        with = null;
        open = true;
        nextLive = 0f;
        toBottom = true;
        dirty = true;
        MarkRead();
    }

    static void Sample(Channel c, string uid, string name, int lv, string text)
    {
        c.list.Add(new Msg { id = Guid.NewGuid().ToString("N"), uid = uid, name = name, level = lv, text = text, t = OnlinePlayers.ServerNow });
        c.loaded = true;
    }

    // ---------- har kadr ----------
    void Update()
    {
        if (travel == null) return;
        CheckOwner();
        CheckClan();
        bool show = !travel.locked && (stats == null || !stats.IsDead);
        if (canvas == null) Build();
        if (canvas.gameObject.activeSelf != show) canvas.gameObject.SetActive(show);
        if (!show) return;
        if (open && Input.GetKeyDown(KeyCode.Escape)) open = false;
        Slide();
        int clanNew = ClanNew() + ClanSystem.Requests, n = Unread() + clanNew;
        badge.gameObject.SetActive(!open && n > 0);
        badgeText.text = n > 9 ? "9+" : n.ToString();
        if (clanNew != shownClanNew) { shownClanNew = clanNew; dirty = true; }
        if (dirty && menuRt == null) { dirty = false; Fill(); }     // menyu ochiq turganda ro'yxat qimirlamaydi

        if (Preview || !CloudSave.SignedIn || !Online) return;
        if (!inboxBusy && Now >= nextInbox) StartCoroutine(LoadInbox());
        if (open && !polling && !sending && Now >= nextLive)
        {
            var c = Current;
            if (c != null) StartCoroutine(Load(c));
        }
    }

    Channel Current { get { return tab == Tab.Global ? global : tab == Tab.Clan ? clan : tab == Tab.Private && with != null ? PrivateOf(with.uid) : null; } }

    static string Pair(string other)
    {
        string me = MyId;
        return string.CompareOrdinal(me, other) < 0 ? me + "_" + other : other + "_" + me;
    }

    Channel PrivateOf(string other)
    {
        Channel c;
        if (!privates.TryGetValue(other, out c)) privates[other] = c = new Channel { path = "pm/" + Pair(other), days = PrivateDays };
        return c;
    }

    // ---------- o'qilmaganlar ----------
    static string ReadKey(string other) { return "chat_read_" + MyId + "_" + other; }

    static double ReadAt(string other)
    {
        double v;
        return double.TryParse(PlayerPrefs.GetString(ReadKey(other), "0"), out v) ? v : 0;
    }

    static bool IsNew(Talk t) { return t.from != MyId && t.t > ReadAt(t.uid); }

    int Unread()
    {
        int n = 0;
        foreach (var t in talks) if (IsNew(t) && !blocked.ContainsKey(t.uid)) n++;
        return n;
    }

    void MarkRead()
    {
        if (!open || tab == Tab.Global || Current == null) return;
        string key = tab == Tab.Clan ? ClanSystem.ClanId : with.uid;
        double t = 0;
        foreach (var m in Current.list) t = Math.Max(t, m.t);
        if (t > ReadAt(key)) PlayerPrefs.SetString(ReadKey(key), t.ToString("0"));
    }

    // ---------- o'qish ----------
    IEnumerator Load(Channel c)
    {
        polling = true;
        string q = c.path + "?orderBy=%22t%22&limitToLast=50" + (c.last > 0 ? "&startAt=" + c.last.ToString("0") : "");
        bool good = false;
        string text = "";
        yield return DuelInvites.Ask("GET", q, null, (ok, s) => { good = ok; text = s; });
        polling = false;
        nextLive = Now + (good ? LivePoll : 15f);
        string was = err;
        err = good ? "" : "Chatga ulanib bo'lmadi. Qayta urinilmoqda...";
        if (good && Merge(c, text)) dirty = true;
        if (good && !c.loaded) { c.loaded = true; dirty = true; }
        if (was != err) dirty = true;
        if (good && c == Current) MarkRead();
        if (good && !c.trimmed) { c.trimmed = true; yield return Trim(c); }
    }

    static bool Merge(Channel c, string json)
    {
        bool any = false;
        foreach (Match m in OnlinePlayers.Entry.Matches(json))
        {
            string id = m.Groups[1].Value;
            if (c.ids.Contains(id)) continue;
            var r = DuelLink.Read<RawMsg>("{" + m.Groups[2].Value + "}");
            if (r == null || string.IsNullOrEmpty(r.u) || string.IsNullOrEmpty(r.m)) continue;
            c.ids.Add(id);
            c.list.Add(new Msg { id = id, uid = r.u, name = OnlinePlayers.Clean(r.n), level = Mathf.Max(1, r.l), text = CleanText(r.m), t = r.t });
            c.last = Math.Max(c.last, r.t);
            any = true;
        }
        if (!any) return false;
        c.list.Sort((a, b) => a.t.CompareTo(b.t));
        if (c.list.Count > Keep) c.list.RemoveRange(0, c.list.Count - Keep);
        return true;
    }

    // eskirgan xabarlarni bazadan o'chiradi (qoidalar faqat eskisini o'chirishga ruxsat beradi)
    IEnumerator Trim(Channel c)
    {
        double before = OnlinePlayers.ServerNow - (c.days * 24 + 1) * 3600000.0;
        string text = "";
        yield return DuelInvites.Ask("GET", c.path + "?orderBy=%22t%22&limitToFirst=30&endAt=" + before.ToString("0"), null, (ok, s) => { if (ok) text = s; });
        var sb = new StringBuilder();
        foreach (Match m in OnlinePlayers.Entry.Matches(text)) sb.Append(sb.Length > 0 ? "," : "").Append("\"").Append(m.Groups[1].Value).Append("\":null");
        if (sb.Length > 0) yield return DuelInvites.Ask("PATCH", c.path, "{" + sb + "}", (ok, s) => { });
    }

    IEnumerator LoadInbox()
    {
        inboxBusy = true;
        bool good = false;
        string text = "";
        yield return DuelInvites.Ask("GET", "pmi/" + MyId, null, (ok, s) => { good = ok; text = s; });
        inboxBusy = false;
        nextInbox = Now + (!good ? 120f : open ? InboxOpen : InboxClosed);
        if (good && clan != null && clan != Current && !polling) StartCoroutine(Load(clan));     // klan chatida yangi xabar bormi
        if (!good) yield break;
        var l = new List<Talk>();
        foreach (Match m in OnlinePlayers.Entry.Matches(text))
        {
            var r = DuelLink.Read<RawMsg>("{" + m.Groups[2].Value + "}");
            if (r == null || string.IsNullOrEmpty(r.n)) continue;
            l.Add(new Talk { uid = m.Groups[1].Value, name = OnlinePlayers.Clean(r.n), level = Mathf.Max(1, r.l), from = r.s, t = r.t });
        }
        l.Sort((a, b) => b.t.CompareTo(a.t));
        bool same = l.Count == talks.Count;
        for (int i = 0; same && i < l.Count; i++) same = l[i].uid == talks[i].uid && l[i].t == talks[i].t;
        if (same) yield break;
        talks.Clear();
        talks.AddRange(l);
        dirty = true;
    }

    IEnumerator LoadBlocked()
    {
        string text = "";
        yield return DuelInvites.Ask("GET", "blk/" + MyId, null, (ok, s) => { if (ok) text = s; });
        foreach (Match m in Regex.Matches(text, "\"([A-Za-z0-9_-]{6,64})\"\\s*:\\s*(\"(?:[^\"\\\\]|\\\\.)*\")"))
            blocked[m.Groups[1].Value] = OnlinePlayers.Clean(DuelLink.Unquote(m.Groups[2].Value));
        dirty = true;
    }

    // ---------- yozish ----------
    public static bool IsBlocked(string uid) { return Instance != null && Instance.blocked.ContainsKey(uid); }

    public static string CleanText(string s)
    {
        var sb = new StringBuilder();
        foreach (char ch in s ?? "")
        {
            if (sb.Length >= MaxText) break;
            char c = ch == '{' || ch == '<' ? '(' : ch == '}' || ch == '>' ? ')' : ch;
            sb.Append(char.IsControl(c) ? ' ' : c);
        }
        return Regex.Replace(sb.ToString(), " {2,}", " ").Trim();
    }

    static string J(string key, string v) { return "\"" + key + "\":" + DuelLink.Quote(v); }
    const string Stamp = "{\".sv\":\"timestamp\"}";

    void Submit()
    {
        string text = CleanText(input.text);
        var c = Current;
        if (text.Length == 0 || c == null || sending) return;
        if (Now - lastSend < SendGap) { Toast.Show("Biroz kuting"); return; }
        lastSend = Now;
        if (Preview)
        {
            Sample(c, MyId, MyName, 1, text);
            input.text = "";
            toBottom = true;
            dirty = true;
            return;
        }
        if (!CloudSave.SignedIn) return;
        StartCoroutine(Send(c, text, tab == Tab.Private ? with : null));
    }

    IEnumerator Send(Channel c, string text, Talk to)
    {
        sending = true;
        sendText.text = "...";
        string me = MyId, name = MyName, lv = ",\"l\":" + Mathf.Max(1, prog != null ? prog.Level : 1);
        // hammasi bitta yozuv: xabar, oxirgi yozgan vaqt va (shaxsiyda) ikkala odamning ro'yxati
        var sb = new StringBuilder("{");
        sb.Append("\"").Append(c.path).Append("/").Append(Guid.NewGuid().ToString("N")).Append("\":{")
          .Append(J("u", me)).Append(",").Append(J("n", name)).Append(lv).Append(",").Append(J("m", text)).Append(",\"t\":").Append(Stamp).Append("},");
        if (to != null)
        {
            sb.Append("\"pmi/").Append(to.uid).Append("/").Append(me).Append("\":{").Append(J("n", name)).Append(lv).Append(",").Append(J("s", me)).Append(",\"t\":").Append(Stamp).Append("},");
            sb.Append("\"pmi/").Append(me).Append("/").Append(to.uid).Append("\":{").Append(J("n", to.name)).Append(",\"l\":").Append(Mathf.Max(1, to.level)).Append(",").Append(J("s", me)).Append(",\"t\":").Append(Stamp).Append("},");
        }
        sb.Append("\"clast/").Append(me).Append("\":").Append(Stamp).Append("}");
        bool good = false;
        string ans = "";
        yield return DuelInvites.Ask("PATCH", "", sb.ToString(), (ok, s) => { good = ok; ans = s; });
        sending = false;
        if (sendText != null) sendText.text = "Yozish";
        if (good)
        {
            if (input != null && CleanText(input.text) == text) input.text = "";
            toBottom = true;
            nextLive = 0f;
            if (to != null) nextInbox = 0f;
        }
        else Toast.Show(ans.Contains("Permission denied") ? "Xabar yuborilmadi: bu o'yinchiga yozib bo'lmaydi yoki juda tez yozyapsiz" : "Xabar yuborilmadi. Internetni tekshiring", 3f);
    }

    // xaritadan yoki global chatdan: shu o'yinchi bilan yozishish
    public void OpenPrivate(string uid, string name, int level)
    {
        if (uid == MyId) return;
        with = null;
        foreach (var t in talks) if (t.uid == uid) with = t;
        if (with == null) with = new Talk { uid = uid, name = name, level = level, from = "", t = 0 };
        tab = Tab.Private;
        open = true;
        nextLive = 0f;
        toBottom = true;
        dirty = true;
        MarkRead();
    }

    void Block(string uid, string name)
    {
        blocked[uid] = name;
        if (!Preview) DuelInvites.Later("PUT", "blk/" + MyId + "/" + uid, DuelLink.Quote(name), 0f);
        if (with != null && with.uid == uid) with = null;
        Toast.Show(name + " bloklandi: xabarlari ko'rinmaydi va sizga yoza olmaydi", 3f);
        dirty = true;
    }

    void Unblock(string uid)
    {
        blocked.Remove(uid);
        if (!Preview) DuelInvites.Later("DELETE", "blk/" + MyId + "/" + uid, null, 0f);
        dirty = true;
    }

    void Report(Msg m)
    {
        if (!Preview)
            DuelInvites.Later("PUT", "rep/" + Guid.NewGuid().ToString("N"),
                "{" + J("b", MyId) + "," + J("u", m.uid) + "," + J("n", m.name) + "," + J("m", m.text) + ",\"t\":" + Stamp + "}", 0f);
        Toast.Show("Shikoyat yuborildi. Rahmat", 3f);
    }

    // akkaunt o'chirilganda suhbatlar ro'yxati va bloklanganlar ham o'chadi
    public static void Forget(string token, string uid)
    {
        ClanSystem.Forget(token);
        if (Instance == null || string.IsNullOrEmpty(token) || string.IsNullOrEmpty(uid)) return;
        foreach (var p in new[] { "pmi/", "blk/" })
            Instance.StartCoroutine(OnlinePlayers.Send("DELETE", p + uid, null, token, (ok, s) => { }));
    }

    // ---------- oyna ----------
    Transform canvas;
    RectTransform panel, handle, body, listRt, menuRt;
    Image badge;
    Text hint, badgeText, headText, emptyText, sendText;
    readonly Text[] tabs = new Text[3];
    readonly Image[] tabMarks = new Image[3];
    Button headBtn;
    readonly Image[] tabBadge = new Image[3];
    readonly Text[] tabBadgeText = new Text[3];
    ScrollRect scroll;
    InputField input;
    Image arrow;
    bool toBottom = true;
    string shownKey = "";
    int shownClanNew;

    void Slide()
    {
        float to = open ? 1f : 0f;
        slide = Mathf.MoveTowards(slide, to, Time.unscaledDeltaTime * 6f);
        var cv = canvas.GetComponent<Canvas>();
        float inset = Screen.safeArea.x / Mathf.Max(0.01f, cv.scaleFactor);
        float w = ((RectTransform)canvas).rect.width * Width + inset;
        float k = Mathf.SmoothStep(0f, 1f, slide);
        panel.sizeDelta = new Vector2(w, 0f);
        panel.anchoredPosition = new Vector2(-w * (1f - k), 0f);
        body.offsetMin = new Vector2(inset, 0f);
        handle.anchoredPosition = new Vector2(Mathf.Lerp(inset, w, k), 0f);
        bool on = slide > 0f;
        if (panel.gameObject.activeSelf != on) panel.gameObject.SetActive(on);
    }

    void Toggle()
    {
        open = !open;
        CloseMenu();
        nextLive = 0f;
        if (open)
        {
            nextInbox = Mathf.Min(nextInbox, Now);
            toBottom = true;
            MarkRead();
        }
        dirty = true;
    }

    static void Rel(RectTransform rt, float x0, float y0, float x1, float y1) { UiKit.Place(rt, new Vector2(x0, y0), new Vector2(x1, y1), Vector2.zero, Vector2.zero); }

    static void Fit(Text t, int min, int max) { t.resizeTextForBestFit = true; t.resizeTextMinSize = min; t.resizeTextMaxSize = max; }

    void Build()
    {
        canvas = UiKit.MakeCanvas("ChatUI", 19).transform;
        var art = WindowArt.Chat;

        var pi = UiKit.NewImage("Panel", canvas, Dark, null);
        panel = pi.rectTransform;
        panel.anchorMin = Vector2.zero;
        panel.anchorMax = new Vector2(0f, 1f);
        panel.pivot = new Vector2(0f, 0.5f);
        body = art.Make(panel).rectTransform;
        UiKit.Place(body, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

        // bo'limlar
        string[] names = { "Global", "Klan", "Shaxsiy" };
        for (int i = 0; i < 3; i++)
        {
            int idx = i;
            float x = 60f + i * 235.3f;
            tabMarks[i] = UiKit.NewImage("Mark", body, new Color(1f, 0.68f, 0.25f, 0.3f), null);
            tabMarks[i].raycastTarget = false;
            art.Put(tabMarks[i].rectTransform, x, 56f, x + 202f, 119f);
            tabs[i] = art.Button(body, names[i], () => { CloseMenu(); tab = (Tab)idx; if (idx == 2) with = null; nextLive = 0f; toBottom = true; dirty = true; MarkRead(); }, 28, Cream,
                                 x, 56f, x + 202f, 119f, out Image tb);
        }
        // «Klan» va «Shaxsiy» burchagida yangilari soni
        for (int i = 1; i < 3; i++)
        {
            tabBadge[i] = UiKit.NewImage("New", tabs[i].transform.parent, new Color(0.8f, 0.15f, 0.1f), UiKit.Circle);
            tabBadge[i].raycastTarget = false;
            UiKit.PlaceFixed(tabBadge[i].rectTransform, Vector2.one, new Vector2(-6f, -4f), new Vector2(34f, 34f));
            tabBadgeText[i] = UiKit.NewText("N", tabBadge[i].transform, 21, TextAnchor.MiddleCenter);
            UiKit.Place(tabBadgeText[i].rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        }

        // suhbat nomi; shaxsiy suhbatda bosilsa, ro'yxatga qaytadi
        headText = art.Button(body, "", () => { CloseMenu(); with = null; dirty = true; if (tab == Tab.Clan && ClanSystem.Instance != null) ClanSystem.Instance.Open(); }, 28, Ink, 90f, 181f, 702f, 229f, out Image hb);
        headText.supportRichText = false;
        headBtn = hb.GetComponent<Button>();

        // xabarlar
        var area = UiKit.NewImage("List", body, new Color(1f, 1f, 1f, 0f), null);
        listRt = area.rectTransform;
        art.Put(listRt, 72f, 268f, 720f, 1018f);
        scroll = area.gameObject.AddComponent<ScrollRect>();
        var vp = UiKit.NewRect("View", listRt);
        UiKit.Place(vp, Vector2.zero, Vector2.one, new Vector2(8f, 6f), new Vector2(-8f, -6f));
        vp.gameObject.AddComponent<RectMask2D>();
        var ct = UiKit.NewRect("Content", vp);
        ct.anchorMin = new Vector2(0f, 1f);
        ct.anchorMax = Vector2.one;
        ct.pivot = new Vector2(0.5f, 1f);
        ct.offsetMin = ct.offsetMax = Vector2.zero;
        var vl = ct.gameObject.AddComponent<VerticalLayoutGroup>();
        vl.spacing = 10f;
        vl.childControlWidth = vl.childControlHeight = true;
        vl.childForceExpandWidth = true;
        vl.childForceExpandHeight = false;
        ct.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        scroll.viewport = vp;
        scroll.content = ct;
        scroll.horizontal = false;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 30f;
        emptyText = UiKit.NewText("Empty", listRt, 28, TextAnchor.MiddleCenter);
        emptyText.color = Ink;
        Rel(emptyText.rectTransform, 0.08f, 0.2f, 0.92f, 0.8f);

        // yozish qatori
        var box = UiKit.NewImage("Input", body, new Color(1f, 1f, 1f, 0f), null);
        art.Put(box.rectTransform, 62f, 1070f, 520f, 1125f);
        var txt = UiKit.NewText("Text", box.transform, 28, TextAnchor.MiddleLeft);
        UiKit.Place(txt.rectTransform, Vector2.zero, Vector2.one, new Vector2(14f, 4f), new Vector2(-10f, -4f));
        txt.color = Ink;
        txt.fontStyle = FontStyle.Normal;
        txt.supportRichText = false;
        txt.horizontalOverflow = HorizontalWrapMode.Overflow;
        var ph = UiKit.NewText("Hint", box.transform, 26, TextAnchor.MiddleLeft);
        UiKit.Place(ph.rectTransform, Vector2.zero, Vector2.one, new Vector2(14f, 4f), new Vector2(-10f, -4f));
        ph.color = new Color(Ink.r, Ink.g, Ink.b, 0.5f);
        ph.fontStyle = FontStyle.Italic;
        hint = ph;
        input = box.gameObject.AddComponent<InputField>();
        input.textComponent = txt;
        input.placeholder = ph;
        input.targetGraphic = box;
        input.characterLimit = MaxText;
        sendText = art.Button(body, "Yozish", Submit, 28, Cream, 552f, 1066f, 734f, 1128f, out Image sb);

        // chap chetdagi tugma
        bool drawn = WindowArt.Picture("ui_icon_chat") != null;
        var hi = UiKit.NewImage("Handle", canvas, drawn ? new Color(1f, 1f, 1f, 0f) : Dark, null);
        handle = hi.rectTransform;
        handle.anchorMin = handle.anchorMax = new Vector2(0f, 0.45f);
        handle.pivot = new Vector2(0f, 0.5f);
        handle.sizeDelta = new Vector2(104f, 104f);
        var hbn = hi.gameObject.AddComponent<Button>();
        hbn.targetGraphic = hi;
        hbn.onClick.AddListener(Toggle);
        arrow = UiKit.NewImage("Icon", handle, Color.white, Icon());
        arrow.preserveAspect = true;
        arrow.raycastTarget = false;
        Rel(arrow.rectTransform, 0.06f, 0.06f, 0.98f, 0.94f);
        badge = UiKit.NewImage("Badge", handle, new Color(0.8f, 0.15f, 0.1f), UiKit.Circle);
        badge.raycastTarget = false;
        UiKit.PlaceFixed(badge.rectTransform, Vector2.one, new Vector2(-12f, -14f), new Vector2(40f, 40f));
        badgeText = UiKit.NewText("N", badge.transform, 24, TextAnchor.MiddleCenter);
        UiKit.Place(badgeText.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        dirty = true;
    }

    // suhbat pufagi: Icons/ui/ui_icon_chat rasmi bo'lsa o'sha, bo'lmasa kod bilan chiziladi
    static Sprite icon;
    static Sprite Icon()
    {
        if (icon != null) return icon;
        icon = WindowArt.Picture("ui_icon_chat");
        if (icon != null) return icon;
        const int S = 96;
        var tex = new Texture2D(S, S, TextureFormat.RGBA32, false);
        var px = new Color32[S * S];
        for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                float dx = Mathf.Max(0f, Mathf.Abs(x - 47.5f) - 26f), dy = Mathf.Max(0f, Mathf.Abs(y - 55f) - 14f);
                float a = Mathf.Clamp01(18.5f - Mathf.Sqrt(dx * dx + dy * dy));
                if (y < 30 && y > 8 && x > 22 && x < 22 + (y - 8) * 1.1f) a = 1f;       // dumi
                bool dot = false;
                for (int i = -1; i <= 1; i++) if ((new Vector2(x - 47.5f - i * 19f, y - 55f)).magnitude < 6f) dot = true;
                var c = dot ? Dark : Cream;
                px[y * S + x] = new Color(c.r, c.g, c.b, a);
            }
        tex.SetPixels32(px);
        tex.Apply();
        icon = Sprite.Create(tex, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), S);
        return icon;
    }

    void Fill()
    {
        CloseMenu();
        if (!open && slide <= 0f) return;
        for (int i = 0; i < 3; i++)
        {
            bool on = (int)tab == i;
            tabMarks[i].enabled = on;
            tabs[i].color = on ? new Color(1f, 0.9f, 0.6f) : new Color(0.78f, 0.74f, 0.66f);
        }
        for (int i = 1; i < 3; i++)
        {
            int n = i == 1 ? shownClanNew : Unread();
            tabBadge[i].gameObject.SetActive(n > 0);
            tabBadgeText[i].text = n > 9 ? "9+" : n.ToString();
        }

        bool signed = CloudSave.SignedIn || Preview;
        var c = signed ? Current : null;
        bool talk = tab == Tab.Private && with != null && signed;
        bool inClan = tab == Tab.Clan && clan != null;
        headBtn.interactable = talk || inClan;
        headText.text = talk ? "<  " + with.name + "  " + with.level : tab == Tab.Global ? "Hamma o'yinchilar" : tab == Tab.Clan ? (inClan ? ClanSystem.ClanName + "  >" : "Klan") : "Yozishmalar";
        input.interactable = c != null;
        hint.text = c != null ? "Xabar..." : signed && tab == Tab.Private ? "Suhbatni tanlang" : "";

        // yangi xabar kelganda: pastda turgan bo'lsa pastda qoladi, tepani o'qiyotgan bo'lsa sakramaydi
        string key = tab + "|" + (with != null ? with.uid : "");
        bool atEnd = toBottom || key != shownKey || scroll.verticalNormalizedPosition < 0.02f || scroll.content.rect.height <= scroll.viewport.rect.height;
        float fromTop = scroll.content.anchoredPosition.y;
        shownKey = key;
        toBottom = false;
        for (int i = scroll.content.childCount - 1; i >= 0; i--)
        {
            var ch = scroll.content.GetChild(i);
            ch.SetParent(null, false);
            Destroy(ch.gameObject);
        }

        string empty = "";
        if (!signed) empty = "Chat uchun Google orqali kiring:\nMenyu, Sozlamalar, Akkaunt";
        else if (tab == Tab.Clan && clan == null)
        {
            var r = Box(new Color(0.45f, 0.6f, 0.2f, 0.4f), () => { if (ClanSystem.Instance != null) ClanSystem.Instance.Open(); });
            Line(r, "Klanlarni ko'rish", 30, Ink, FontStyle.Bold);
            Line(r, "Qo'shilish " + ClanSystem.JoinLevel + "-darajadan, klan ochish " + ClanSystem.CreateLevel + "-darajadan", 23, Ink, FontStyle.Normal);
            empty = "Siz hali klanda emassiz";
        }
        else if (c != null)
        {
            int shown = 0;
            foreach (var m in c.list) if (!blocked.ContainsKey(m.uid)) { Row(m); shown++; }
            if (shown == 0) empty = err.Length > 0 ? err : !c.loaded ? "Yuklanmoqda..." : "Hali xabar yo'q. Birinchi bo'lib yozing";
        }
        else
        {
            foreach (var t in talks) if (!blocked.ContainsKey(t.uid)) TalkRow(t);
            foreach (var kv in blocked) BlockedRow(kv.Key, kv.Value);
            if (scroll.content.childCount == 0) empty = "Shaxsiy yozishmalar yo'q.\nGlobal chatda yoki xaritada o'yinchini bosib, «Xabar yozish»ni tanlang";
            atEnd = false;
            fromTop = 0f;
        }
        emptyText.text = empty;
        LayoutRebuilder.ForceRebuildLayoutImmediate(scroll.content);
        if (atEnd) scroll.verticalNormalizedPosition = 0f;
        else scroll.content.anchoredPosition = new Vector2(0f, fromTop);
    }

    static string Clock(double ms)
    {
        var d = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMilliseconds(Math.Max(0, Math.Min(ms, 4e12))).ToLocalTime();
        return d.Date == DateTime.Now.Date ? d.ToString("HH:mm") : d.ToString("dd.MM HH:mm");
    }

    Text Line(Transform p, string s, int size, Color col, FontStyle st)
    {
        var t = UiKit.NewText("T", p, size, TextAnchor.UpperLeft);
        t.color = col;
        t.fontStyle = st;
        t.supportRichText = false;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.text = s;
        return t;
    }

    RectTransform Box(Color back, UnityEngine.Events.UnityAction act)
    {
        var bg = UiKit.NewImage("Row", scroll.content, back, null);
        var v = bg.gameObject.AddComponent<VerticalLayoutGroup>();
        v.padding = new RectOffset(12, 12, 8, 10);
        v.spacing = 2f;
        v.childControlWidth = v.childControlHeight = true;
        v.childForceExpandWidth = true;
        v.childForceExpandHeight = false;
        if (act != null)
        {
            var b = bg.gameObject.AddComponent<Button>();
            b.targetGraphic = bg;
            b.onClick.AddListener(act);
        }
        return bg.rectTransform;
    }

    void Row(Msg m)
    {
        bool mine = m.uid == MyId;
        UnityEngine.Events.UnityAction act = null;
        if (!mine) act = () => Menu(m);
        var r = Box(mine ? new Color(0.45f, 0.55f, 0.25f, 0.28f) : new Color(0f, 0f, 0f, 0.08f), act);
        Line(r, m.name + "  " + m.level + "    " + Clock(m.t), 21, mine ? new Color(0.2f, 0.35f, 0.1f) : new Color(0.55f, 0.22f, 0.06f), FontStyle.Bold);
        Line(r, m.text, 27, Ink, FontStyle.Normal);
    }

    void TalkRow(Talk t)
    {
        var r = Box(IsNew(t) ? new Color(0.85f, 0.45f, 0.1f, 0.35f) : new Color(0f, 0f, 0f, 0.08f), () => OpenPrivate(t.uid, t.name, t.level));
        Line(r, t.name + "  " + t.level, 30, Ink, FontStyle.Bold);
        Line(r, (IsNew(t) ? "Yangi xabar   " : "") + Clock(t.t), 22, new Color(0.4f, 0.3f, 0.2f), FontStyle.Normal);
    }

    void BlockedRow(string uid, string name)
    {
        var r = Box(new Color(0.5f, 0.1f, 0.05f, 0.15f), () => { Unblock(uid); Toast.Show(name + " blokdan chiqarildi"); });
        Line(r, name, 28, Ink, FontStyle.Bold);
        Line(r, "Bloklangan. Ochish uchun bosing", 22, new Color(0.5f, 0.15f, 0.08f), FontStyle.Normal);
    }

    void CloseMenu()
    {
        if (menuRt != null) Destroy(menuRt.gameObject);
        menuRt = null;
    }

    // xabar bosilganda: yozish, bloklash, shikoyat
    void Menu(Msg m)
    {
        CloseMenu();
        var shade = UiKit.NewImage("Menu", listRt, new Color(0f, 0f, 0f, 0.6f), null);
        menuRt = shade.rectTransform;
        UiKit.Place(menuRt, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        var b = shade.gameObject.AddComponent<Button>();
        b.transition = Selectable.Transition.None;
        b.onClick.AddListener(CloseMenu);
        var t = UiKit.NewText("Name", menuRt, 34, TextAnchor.MiddleCenter);
        t.supportRichText = false;
        t.text = m.name + "  " + m.level;
        UiKit.PlaceFixed(t.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 185f), new Vector2(440f, 60f));
        float y = 110f;
        if (tab != Tab.Private) { Item("Xabar yozish", y, () => OpenPrivate(m.uid, m.name, m.level)); y -= 90f; }
        Item("Shikoyat qilish", y, () => Report(m));
        Item("Bloklash", y - 90f, () => Block(m.uid, m.name));
        Item("Yopish", y - 180f, () => { });
    }

    void Item(string label, float y, Action act)
    {
        var b = PlateUi.Button(menuRt, label, () => { CloseMenu(); act(); }, 30);
        UiKit.PlaceFixed(b.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, y), new Vector2(360f, 78f));
    }
}
