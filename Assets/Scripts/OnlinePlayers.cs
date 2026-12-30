using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Xaritadagi boshqa o'yinchilar: ismi va kichik belgisi (yaqindagilar oq, klandoshlar yashil).
// Faqat Google orqali kirgan va internet bor bo'lsa ishlaydi, aks holda o'yinga hech qanday ta'siri yo'q.
// Firebase Realtime Database: geo/{katak}/{uid} = ism, daraja, joy, vaqt. Katak 6x6 daraja: faqat atrofdagilar o'qiladi.
public class OnlinePlayers : MonoBehaviour
{
    const string Db = "https://arec-survival-default-rtdb.europe-west1.firebasedatabase.app/";
    const int CellDeg = 6;
    const float PollEvery = 30f;        // atrofni o'qish
    const float BeatEvery = 60f;        // joyidan qo'zg'almasa ham "shu yerdaman" deyish
    const float MoveKm = 1f;            // shuncha yurgan bo'lsa, joyi darhol yangilanadi
    const float NearKm = 300f;          // shundan uzoqdagilar ko'rsatilmaydi
    const double OnlineMs = 5 * 60000;  // shuncha vaqt xabar bo'lmasa, chiqib ketgan hisoblanadi
    const float ErrorPause = 300f;
    const int MaxShown = 60;
    const float HideHalfKm = 700f;      // ekran yarmi shundan katta bo'lsa yashiriladi

    static readonly Color NearColor = Color.white;
    static readonly Color ClanColor = new Color(0.45f, 1f, 0.45f, 1f);

    public class Other
    {
        public string uid, name, clan = "";
        public int level;
        public float lat, lon;
        public double seen;             // server vaqti, ms
    }

    class View
    {
        public Other o;
        public float lat, lon;          // ekrandagi joyi: yangi joyga silliq suriladi
        public RectTransform root;
        public Image dot;
        public Text text;
        public bool mate;               // klandosh: xarita uzoqlashganda ham ko'rinadi
    }

    public static OnlinePlayers Instance { get; private set; }
    public static int NearCount { get { return Instance != null ? Instance.views.Count : 0; } }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Create()
    {
        if (Instance != null) return;
        var go = new GameObject("OnlinePlayers");
        DontDestroyOnLoad(go);
        Instance = go.AddComponent<OnlinePlayers>();
    }

    TravelController travel;
    ProgressionSystem prog;
    PlaceLayer places;
    WorldMapSystem worldMap;
    Camera cam;
    Transform canvas;
    readonly Dictionary<string, View> views = new Dictionary<string, View>();
    readonly List<string> gone = new List<string>();
    bool busy;
    float nextRun, lastBeat = -9999f, sentLat = 999f, sentLon = 999f;
    float fastUntil = -1f;              // posilka oynasi ochiq: tez-tez o'qiladi
    double serverOffset;                // server vaqti - telefon vaqti (telefon soati noto'g'ri bo'lsa ham to'g'ri ishlaydi)

    void OnEnable() { SceneManager.sceneLoaded += OnScene; Find(); }
    void OnDisable() { SceneManager.sceneLoaded -= OnScene; }
    void OnScene(Scene s, LoadSceneMode m) { Find(); }

    void Find()
    {
        Clear();
        if (canvas != null) Destroy(canvas.gameObject);
        canvas = null;
        travel = FindFirstObjectByType<TravelController>();
        prog = FindFirstObjectByType<ProgressionSystem>();
        places = FindFirstObjectByType<PlaceLayer>();
        worldMap = FindFirstObjectByType<WorldMapSystem>();
        cam = Camera.main;
        nextRun = Time.realtimeSinceStartup + 5f;       // o'yin yuklanib bo'lsin
        if (travel != null) travel.TapHooks.Insert(0, OnTap);
    }

    // server vaqti, ms (telefon soati noto'g'ri bo'lsa ham to'g'ri)
    public static double ServerNow { get { return PhoneMs() + (Instance != null ? Instance.serverOffset : 0); } }

    static double PhoneMs() { return (DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds; }

    bool Ready { get { return travel != null && travel.mapQuad != null; } }

    void Update()
    {
        if (!Ready) return;
        if (!CloudSave.SignedIn) { if (views.Count > 0) Clear(); return; }
        if (!busy && Time.realtimeSinceStartup >= nextRun && Application.internetReachability != NetworkReachability.NotReachable)
            StartCoroutine(Run());
    }

    // ---------- joylar ----------
    float Upk { get { return travel.mapQuad.lossyScale.y / (180f * 111f); } }

    Vector3 World(float lat, float lon)
    {
        Vector3 s = travel.mapQuad.lossyScale, p = travel.mapQuad.position;
        return new Vector3(p.x + ((lon + 180f) / 360f - 0.5f) * s.x, p.y + ((lat + 90f) / 180f - 0.5f) * s.y, -0.4f);
    }

    void Me(out float lat, out float lon)
    {
        Vector3 s = travel.mapQuad.lossyScale, p = travel.mapQuad.position, w = travel.MarkerPos;
        lon = Mathf.Clamp(((w.x - p.x) / s.x + 0.5f) * 360f - 180f, -180f, 180f);
        lat = Mathf.Clamp(((w.y - p.y) / s.y + 0.5f) * 180f - 90f, -90f, 90f);
    }

    static string CellKey(int cy, int cx)
    {
        int n = 360 / CellDeg;
        return cy + "_" + ((cx % n + n) % n);
    }

    static string CellOf(float lat, float lon) { return CellKey(Mathf.Min(180 / CellDeg - 1, Mathf.FloorToInt((lat + 90f) / CellDeg)), Mathf.FloorToInt((lon + 180f) / CellDeg)); }

    // o'yinchiga eng yaqin 4 ta katak
    static List<string> Around(float lat, float lon)
    {
        float fy = (lat + 90f) / CellDeg - 0.5f, fx = (lon + 180f) / CellDeg - 0.5f;
        int y0 = Mathf.FloorToInt(fy), x0 = Mathf.FloorToInt(fx);
        var l = new List<string>();
        for (int y = y0; y <= y0 + 1; y++)
        {
            if (y < 0 || y >= 180 / CellDeg) continue;
            for (int x = x0; x <= x0 + 1; x++) l.Add(CellKey(y, x));
        }
        return l;
    }

    // ---------- aloqa ----------
    IEnumerator Run()
    {
        busy = true;
        nextRun = Time.realtimeSinceStartup + (Time.realtimeSinceStartup < fastUntil ? 10f : PollEvery);
        string token = null;
        yield return CloudSave.Token(t => token = t);
        string uid = CloudSave.UserId;
        if (token == null || uid.Length == 0 || !Ready) { busy = false; yield break; }

        float lat, lon;
        Me(out lat, out lon);
        string cell = CellOf(lat, lon), old = PlayerPrefs.GetString("geo_cell", "");
        bool failed = false;

        // eski katakdagi yozuv qolib ketmasin
        if (old.Length > 0 && old != cell) yield return Send("DELETE", "geo/" + old + "/" + uid, null, token, (ok, s) => { });

        bool moved = PlaceDatabase.DistanceKm(lat, lon, sentLat, sentLon) >= MoveKm;
        if (moved || old != cell || Time.realtimeSinceStartup - lastBeat > BeatEvery)
        {
            var ci = CultureInfo.InvariantCulture;
            string body = "{\"n\":\"" + Clean(GameSettings.PlayerName) + "\",\"l\":" + Mathf.Max(1, prog != null ? prog.Level : 1) +
                          ",\"x\":" + lat.ToString("0.####", ci) + ",\"y\":" + lon.ToString("0.####", ci) + ",\"t\":{\".sv\":\"timestamp\"}}";
            yield return Send("PUT", "geo/" + cell + "/" + uid, body, token, (ok, s) =>
            {
                failed = !ok;
                if (!ok) return;
                PlayerPrefs.SetString("geo_cell", cell);
                lastBeat = Time.realtimeSinceStartup;
                sentLat = lat;
                sentLon = lon;
                var me = Parse(uid, s);
                if (me != null && me.seen > 0) serverOffset = me.seen - PhoneMs();
            });
        }
        if (failed) { Fail(); yield break; }

        var found = new Dictionary<string, Other>();
        foreach (var c in Around(lat, lon))
        {
            yield return Send("GET", "geo/" + c, null, token, (ok, s) =>
            {
                if (!ok) { failed = true; return; }
                foreach (Match m in Entry.Matches(s))
                {
                    var o = Parse(m.Groups[1].Value, "{" + m.Groups[2].Value + "}");
                    if (o == null || o.uid == uid) continue;
                    if (PhoneMs() + serverOffset - o.seen > OnlineMs) continue;
                    if (PlaceDatabase.DistanceKm(lat, lon, o.lat, o.lon) > NearKm) continue;
                    Other was;
                    if (!found.TryGetValue(o.uid, out was) || was.seen < o.seen) found[o.uid] = o;
                }
            });
            if (failed) break;
        }
        if (failed) { Fail(); yield break; }

        // klandoshlar: qancha uzoqda bo'lsa ham ko'rinadi
        string clan = ClanSystem.ClanId;
        if (clan.Length > 0)
        {
            var ci = CultureInfo.InvariantCulture;
            yield return Send("PUT", "cpos/" + clan + "/" + uid, "{\"x\":" + lat.ToString("0.####", ci) + ",\"y\":" + lon.ToString("0.####", ci) + ",\"t\":{\".sv\":\"timestamp\"}}", token, (ok, s) => { });
            yield return Send("GET", "cpos/" + clan, null, token, (ok, s) =>
            {
                if (!ok) return;
                foreach (Match m in Entry.Matches(s))
                {
                    string id = m.Groups[1].Value;
                    var mate = ClanSystem.Mate(id);
                    if (mate == null || id == uid) continue;
                    var o = Parse(id, "{\"n\":\"" + mate.name + "\",\"l\":" + mate.level + "," + m.Groups[2].Value + "}");
                    if (o == null || PhoneMs() + serverOffset - o.seen > OnlineMs) continue;
                    Other was;
                    if (!found.TryGetValue(id, out was) || was.seen < o.seen) found[id] = o;
                }
            });
        }
        if (Ready) Apply(found, lat, lon);
        busy = false;
    }

    void Fail()
    {
        busy = false;
        nextRun = Time.realtimeSinceStartup + ErrorPause;
        Clear();
    }

    // akkauntdan chiqqanda o'yinchi xaritadan darhol yo'qoladi
    public static void Leave(string token, string uid)
    {
        string cell = PlayerPrefs.GetString("geo_cell", "");
        PlayerPrefs.DeleteKey("geo_cell");
        if (Instance == null) return;
        Instance.Clear();
        Instance.lastBeat = -9999f;
        if (cell.Length > 0 && !string.IsNullOrEmpty(token) && !string.IsNullOrEmpty(uid))
            Instance.StartCoroutine(Send("DELETE", "geo/" + cell + "/" + uid, null, token, (ok, s) => { }));
    }

    public static IEnumerator Send(string method, string path, string body, string token, Action<bool, string> done)
    {
        int mark = path.IndexOf('?');       // path?orderBy=... : tanlab o'qish
        using (var q = new UnityWebRequest(Db + (mark < 0 ? path : path.Substring(0, mark)) + ".json?auth=" + token + (mark < 0 ? "" : "&" + path.Substring(mark + 1)), method))
        {
            q.downloadHandler = new DownloadHandlerBuffer();
            q.timeout = 15;
            if (body != null)
            {
                q.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body));
                q.SetRequestHeader("Content-Type", "application/json");
            }
            yield return q.SendWebRequest();
            bool ok = q.result == UnityWebRequest.Result.Success;
            string text = q.downloadHandler.text ?? "";
            if (!ok) Debug.LogWarning("Online xarita: " + method + " " + q.responseCode + " " + text);     // token yozilmaydi
            done(ok, text);
        }
    }

    // ---------- javobni o'qish ----------
    [Serializable] class Raw { public string n = ""; public int l = 1; public float x; public float y; public double t; public string c = ""; }

    public static readonly Regex Entry = new Regex("\"([A-Za-z0-9_-]{6,64})\"\\s*:\\s*\\{([^{}]*)\\}");

    static Other Parse(string uid, string json)
    {
        Raw r = null;
        try { r = JsonUtility.FromJson<Raw>(json); } catch (Exception) { }
        if (r == null || string.IsNullOrEmpty(r.n)) return null;
        return new Other { uid = uid, name = Clean(r.n), level = Mathf.Max(1, r.l), lat = Mathf.Clamp(r.x, -90f, 90f), lon = Mathf.Clamp(r.y, -180f, 180f), seen = r.t, clan = r.c ?? "" };
    }

    // ismda JSON va oyna yozuvini buzadigan belgilar qolmaydi
    public static string Clean(string s)
    {
        var sb = new StringBuilder();
        foreach (char ch in s ?? "")
            if (!char.IsControl(ch) && "{}\"\\<>".IndexOf(ch) < 0 && sb.Length < 16) sb.Append(ch);
        string r = sb.ToString().Trim();
        return r.Length > 0 ? r : GameSettings.DefaultName;
    }

    // ---------- xaritada ----------
    void Clear()
    {
        foreach (var v in views.Values) if (v.root != null) Destroy(v.root.gameObject);
        views.Clear();
    }

    void Apply(Dictionary<string, Other> found, float lat, float lon)
    {
        gone.Clear();
        foreach (var id in views.Keys) if (!found.ContainsKey(id)) gone.Add(id);
        foreach (var id in gone)
        {
            if (views[id].root != null) Destroy(views[id].root.gameObject);
            views.Remove(id);
        }
        var list = new List<Other>(found.Values);
        list.Sort((a, b) => IsClanmate(a) != IsClanmate(b) ? (IsClanmate(a) ? -1 : 1) : PlaceDatabase.DistanceKm(lat, lon, a.lat, a.lon).CompareTo(PlaceDatabase.DistanceKm(lat, lon, b.lat, b.lon)));
        foreach (var o in list)
        {
            View v;
            if (!views.TryGetValue(o.uid, out v))
            {
                if (views.Count >= MaxShown) break;
                v = Make(o);
                views[o.uid] = v;
            }
            v.o = o;
            v.text.text = o.name + "  " + o.level;
            var col = IsClanmate(o) ? ClanColor : NearColor;
            v.text.color = col;
            v.mate = IsClanmate(o);
            v.dot.color = col;
        }
    }

    // klandoshlar yashil
    static bool IsClanmate(Other o) { return ClanSystem.IsMate(o.uid); }

    // oxirgi daqiqalarda o'yinda bo'lganmi (klandoshlar ro'yxati uchun)
    public static bool IsOnline(string uid) { return Instance != null && Instance.views.ContainsKey(uid); }

    View Make(Other o)
    {
        if (canvas == null) canvas = UiKit.MakeCanvas("OnlineLabels", 7).transform;
        var v = new View { o = o, lat = o.lat, lon = o.lon };
        v.root = UiKit.NewRect("P_" + o.name, canvas);
        v.root.sizeDelta = Vector2.zero;
        var ring = UiKit.NewImage("Ring", v.root, new Color(0.08f, 0.06f, 0.04f, 0.95f), UiKit.Circle);
        ring.raycastTarget = false;
        UiKit.PlaceFixed(ring.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(24f, 24f));
        v.dot = UiKit.NewImage("Dot", v.root, Color.white, UiKit.Circle);
        v.dot.raycastTarget = false;
        UiKit.PlaceFixed(v.dot.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(16f, 16f));
        v.text = UiKit.NewText("Name", v.root, 22, TextAnchor.LowerCenter);
        v.text.supportRichText = false;
        v.text.raycastTarget = false;
        v.text.fontStyle = FontStyle.Bold;
        v.text.horizontalOverflow = HorizontalWrapMode.Overflow;
        v.text.verticalOverflow = VerticalWrapMode.Overflow;
        UiKit.PlaceFixed(v.text.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 32f), new Vector2(320f, 32f));
        var sh = v.text.gameObject.AddComponent<Shadow>();
        sh.effectColor = new Color(0f, 0f, 0f, 0.9f);
        sh.effectDistance = new Vector2(2f, -2f);
        return v;
    }

    // atrofni hoziroq qayta o'qish (posilka oynasi ochilganda)
    public static void RefreshNow() { if (Instance != null) { Instance.lastBeat = -9999f; Instance.nextRun = Mathf.Min(Instance.nextRun, Time.realtimeSinceStartup + 1f); Instance.fastUntil = Time.realtimeSinceStartup + 60f; } }

    // shu masofadagi o'yinchilar, yaqini birinchi
    public static List<Other> Within(float km)
    {
        var l = new List<Other>();
        if (Instance == null || !Instance.Ready) return l;
        float lat, lon;
        Instance.Me(out lat, out lon);
        foreach (var v in Instance.views.Values)
            if (PlaceDatabase.DistanceKm(lat, lon, v.o.lat, v.o.lon) <= km) l.Add(v.o);
        l.Sort((a, b) => PlaceDatabase.DistanceKm(lat, lon, a.lat, a.lon).CompareTo(PlaceDatabase.DistanceKm(lat, lon, b.lat, b.lon)));
        return l;
    }

    // jangga chaqirsa bo'ladiganlar: shu masofadagi har kim va o'yindagi hamma klandoshlar
    public static List<Other> ForRaid(float km)
    {
        var l = Within(km);
        if (Instance == null) return l;
        foreach (var v in Instance.views.Values)
            if (IsClanmate(v.o) && !l.Exists(o => o.uid == v.o.uid)) l.Add(v.o);
        l.Sort((a, b) => IsClanmate(a) != IsClanmate(b) ? (IsClanmate(a) ? -1 : 1) : 0);
        return l;
    }

    // xaritada o'yinchi belgisiga bosildi: uning oynasi ochiladi
    bool OnTap(Vector3 w)
    {
        if (cam == null || DuelInvites.Instance == null) return false;
        Vector2 at = cam.WorldToScreenPoint(w);
        float near = Screen.height * 0.045f;
        View best = null;
        foreach (var v in views.Values)
        {
            if (!v.root.gameObject.activeSelf) continue;
            float d = ((Vector2)cam.WorldToScreenPoint(World(v.lat, v.lon)) - at).magnitude;
            if (d < near) { near = d; best = v; }
        }
        if (best == null) return false;
        DuelInvites.Instance.Card(best.o);
        return true;
    }

    void LateUpdate()
    {
        if (views.Count == 0 || !Ready) return;
        if (cam == null) cam = Camera.main;
        if (cam == null) return;
        bool show = !travel.locked && !(worldMap != null && worldMap.IsOpen), close = cam.orthographicSize / Upk <= HideHalfKm;
        float k = Mathf.Clamp01(Time.deltaTime * 0.6f);
        foreach (var v in views.Values)
        {
            v.lat = Mathf.Lerp(v.lat, v.o.lat, k);
            v.lon = Mathf.Lerp(v.lon, v.o.lon, k);
            Vector3 p = cam.WorldToViewportPoint(World(v.lat, v.lon));
            bool on = show && (close || v.mate) && p.x > -0.05f && p.x < 1.05f && p.y > -0.05f && p.y < 1.05f;
            if (v.root.gameObject.activeSelf != on) v.root.gameObject.SetActive(on);
            if (!on) continue;
            v.root.anchorMin = v.root.anchorMax = new Vector2(p.x, p.y);
            v.root.anchoredPosition = Vector2.zero;
        }
    }
}
