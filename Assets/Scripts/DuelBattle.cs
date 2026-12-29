using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Kuch sinashish jangining ekrani: maydon, personajlar, chap va o'ng ustunlar, 30 soniyalik navbat.
// Qoidalar DuelCore da, internet aloqasi DuelLink da. O'yinchining sog'lig'i, o'qi va buyumlariga hech narsa bo'lmaydi.
//
// Navbat: 30 soniya. Hech narsa qilinmasa, navbatni kompyuter o'ynaydi. Ketma-ket ikkinchi marta ham javob bo'lmasa,
// jang oxirigacha kompyuter kutmasdan boshqaradi. Raqibning telefoni o'chib qolsa, uning navbatini bizning telefon o'ynatadi.
public class DuelBattle : MonoBehaviour
{
    public const float TurnSeconds = 30f;
    const float Grace = 15f;            // raqib telefoni 30 soniyadan keyin shuncha vaqtda ham yozmasa, biz o'ynatamiz
    const float AutoWait = 9f;          // kompyuter boshqarayotgan raqib uchun
    const float PollEvery = 1.5f;
    const float LostAfter = 60f;        // shuncha vaqt internet bo'lmasa, jang to'xtaydi

    static readonly Color MoveColor = new Color(0.4f, 1f, 0.4f, 0.35f);
    static readonly Color PaidColor = new Color(0.4f, 1f, 0.4f, 0.15f);
    static readonly Color HitColor = new Color(1f, 0.25f, 0.2f, 0.55f);
    static readonly Color Cream = new Color(0.92f, 0.88f, 0.78f, 1f);
    static readonly Color HpColor = new Color(0.55f, 0.9f, 0.35f);
    static readonly Color DefColor = new Color(0.45f, 0.65f, 1f);
    static readonly Color ApOn = new Color(0.95f, 0.65f, 0.1f);
    static readonly Color ApOff = new Color(0.45f, 0.38f, 0.3f, 0.5f);

    class View
    {
        public Transform tr, hpFill;
        public UnitMotion motion;
        public SpriteRenderer img;
        public GameObject bot;          // bosh o'rnidagi kompyuter belgisi
        public float hp, sh;            // ekranda ko'rsatilayotgan qiymatlar
        public Text hpText, shText;
        public GameObject cardBot;
    }

    static DuelBattle inst;
    public static bool Active { get { return inst != null; } }

    DuelLink link;
    DuelCore core;
    GridBattle field;
    TravelController travel;
    Camera cam;
    MapCameraController camCtrl;
    int me;
    int silent;                         // raqib telefoni ketma-ket necha navbat jim turdi
    readonly List<Canvas> hidden = new List<Canvas>();      // jang paytida yashirilgan oynalar
    readonly List<View> views = new List<View>();
    readonly List<GameObject> marks = new List<GameObject>();
    readonly List<Image> apDots = new List<Image>();
    readonly List<Image> weaponBgs = new List<Image>();
    readonly List<Text> weaponAmmo = new List<Text>();
    readonly List<Image> weaponStrips = new List<Image>();
    GameObject root, ui;
    Text timerText, msgText, turnText;
    Button endBtn;
    Sprite square, circle;
    bool myTurn, busy, ended, acted, closing;
    int weapon;
    int[] reach, prev;
    List<DAct> acts = new List<DAct>();
    float deadline = -1f;
    float leaveAsk = -9f;
    Text leaveText;

    Vector3 camPos;
    float camSize;
    Rect camRect;
    Color camBack;
    bool ctrlOn;

    float Cell1 { get { return field.cellSize; } }
    static float Now { get { return Time.realtimeSinceStartup; } }

    public static void Begin(DuelLink link, DField f, DFighter a, DFighter b, int me)
    {
        if (inst != null) return;
        var g = FindFirstObjectByType<GridBattle>();
        var t = FindFirstObjectByType<TravelController>();
        if (g == null || t == null) return;
        inst = new GameObject("DuelBattle").AddComponent<DuelBattle>();
        inst.link = link;
        inst.field = g;
        inst.travel = t;
        inst.me = me;
        a.team = 0;
        b.team = 1;
        DuelCore.Place(f, a, b);
        inst.core = new DuelCore(f, new List<DFighter> { a, b }, Environment.TickCount);
        t.locked = true;
        ScreenBlink.Play(inst.Build);
        inst.StartCoroutine(inst.Run());
    }

    void OnEnable() { SceneManager.sceneLoaded += OnScene; }
    void OnDisable() { SceneManager.sceneLoaded -= OnScene; }
    void OnScene(Scene s, LoadSceneMode m) { Destroy(gameObject); }     // sahna almashdi: hammasi u bilan ketdi

    void OnDestroy()
    {
        if (link != null) link.Close();
        if (root != null) Destroy(root);
        if (ui != null) Destroy(ui);
        if (inst == this) inst = null;
    }

    // ---------- asosiy oqim ----------
    IEnumerator Run()
    {
        while (root == null) yield return null;
        yield return new WaitForSeconds(1f);
        int n = 0;
        while (core.Winner(n) == -1)
        {
            int who = (core.F.first + n) % core.U.Count;
            var u = core.U[who];
            var before = core.Snap();
            acts = new List<DAct>();
            int shown = 0;
            DTurn theirs = null;
            RefreshHud(who);

            if (who == me)
            {
                bool can = core.Begin(who, acts);
                yield return ShowActs(who, acts, 0);
                shown = acts.Count;
                bool bot = u.d.auto;
                if (can && !bot)
                {
                    yield return Human();
                    shown = acts.Count;
                    bot = !ended && !acted;
                    if (bot) { u.d.miss++; if (u.d.miss >= 2) u.d.auto = true; Say(u.d.auto ? "Endi jangni kompyuter olib boradi" : "Vaqt tugadi: bu navbatni kompyuter o'ynaydi"); }
                    else u.d.miss = 0;
                }
                if (can && bot) { ShowBot(who); core.Bot(who, acts); }
                yield return Send(Pack(n, who, bot), r => theirs = r);
            }
            else
            {
                yield return WaitTheirs(n, who, r => theirs = r);
                if (theirs == null && !closing)
                {
                    // raqibdan javob yo'q: navbatini kompyuter o'ynaydi
                    if (!u.d.auto) { u.d.miss++; if (u.d.miss >= 2 || link.OtherLeft) u.d.auto = true; }
                    if (core.Begin(who, acts)) { ShowBot(who); core.Bot(who, acts); }
                    yield return Send(Pack(n, who, true), r => theirs = r);
                }
            }
            if (closing) yield break;
            deadline = -1f;

            if (theirs != null)
            {
                // yozuv boshqa telefondan keldi: hammasi navbat boshidagi holatdan qayta ko'rsatiladi
                core.Restore(before);
                Snap();
                if (theirs.bot) ShowBot(who);
                yield return ShowActs(who, theirs.a, 0);
                core.Restore(theirs.s);
            }
            else yield return ShowActs(who, acts, shown);
            Snap();
            n++;
            yield return new WaitForSeconds(0.25f);
        }
        Finish(core.Winner(n));
    }

    DTurn Pack(int n, int who, bool bot)
    {
        return new DTurn { id = Guid.NewGuid().ToString("N"), n = n, who = who, bot = bot, a = acts, s = core.Snap() };
    }

    // o'yinchining navbati
    IEnumerator Human()
    {
        ended = acted = false;
        myTurn = true;
        deadline = Now + TurnSeconds;
        Say("Sizning navbatingiz. Yashil katakka bosib yuring, raqibga bosib hujum qiling");
        Refresh();
        while (!ended && (Now < deadline || busy) && !closing) yield return null;
        while (busy) yield return null;
        myTurn = false;
        HideMarks();
    }

    IEnumerator WaitTheirs(int n, int who, Action<DTurn> got)
    {
        var u = core.U[who];
        float start = Now, limit = silent >= 2 ? 2.5f : u.d.auto ? AutoWait : u.d.stun > 0 ? 10f : TurnSeconds + Grace, lastOk = Now;
        deadline = u.d.auto ? -1f : Now + TurnSeconds;
        Say(u.d.auto ? u.name + ": kompyuter o'ynayapti" : u.name + " navbati");
        while (!closing)
        {
            DTurn t = null;
            bool ok = false;
            yield return link.Fetch(n, (good, r) => { ok = good; t = r; });
            if (ok) lastOk = Now;
            if (t != null && core.Valid(t, n, who)) { silent = 0; got(t); yield break; }
            if (link.OtherLeft) limit = Mathf.Min(limit, 1f);
            if (ok && Now - start > limit) { silent++; got(null); yield break; }
            if (Now - lastOk > LostAfter) { Lost(); yield break; }
            if (Now - lastOk > 5f) Say("Internet yo'q. Aloqa kutilmoqda...");
            yield return new WaitForSecondsRealtime(link.Local ? 0.2f : PollEvery);
        }
    }

    // yuborish. got(null): bizniki qabul qilindi; got(t): shu navbatni boshqa telefon allaqachon yozgan
    IEnumerator Send(DTurn mine, Action<DTurn> got)
    {
        float start = Now;
        while (!closing)
        {
            int res = 0;
            DTurn t = null;
            yield return link.Post(mine, (r, other) => { res = r; t = other; });
            if (res == 1) { got(null); yield break; }
            if (res == 2 && t != null && core.Valid(t, mine.n, mine.who)) { got(t); yield break; }
            if (Now - start > LostAfter) { Lost(); yield break; }
            Say("Internet yo'q. Aloqa kutilmoqda...");
            yield return new WaitForSecondsRealtime(2f);
        }
    }

    void Lost() { Toast.Show("Aloqa uzildi. Jang to'xtatildi", 3f); Leave(false); }

    void Finish(int team)
    {
        if (closing) return;
        closing = true;
        myTurn = false;
        bool draw = team == -2, win = !draw && core.U[me].team == team;
        ScreenBlink.Play(Close, draw ? "DURANG" : win ? "G'ALABA!" : "YUTQAZDINGIZ", 1.4f,
                         win ? new Color(1f, 0.82f, 0.25f) : draw ? Color.white : new Color(1f, 0.45f, 0.35f));
        Toast.Show("Kuch sinashish tugadi. Hech narsa sarflanmadi", 4f);
    }

    void Leave(bool tell)
    {
        if (closing) return;
        closing = true;
        if (tell) link.Leave();
        ScreenBlink.Play(Close);
    }

    void Close()
    {
        if (cam != null)
        {
            cam.rect = camRect;
            cam.backgroundColor = camBack;
            cam.transform.position = camPos;
            cam.orthographicSize = camSize;
        }
        if (camCtrl != null) camCtrl.enabled = ctrlOn;
        foreach (var c in hidden) if (c != null) c.enabled = true;
        if (travel != null) travel.locked = false;
        Destroy(gameObject);
    }

    // ---------- o'yinchi harakatlari ----------
    Vector2 downPos;
    float downAt;

    void Update()
    {
        if (root == null || closing) return;
        float left = deadline > 0f ? Mathf.Max(0f, deadline - Now) : -1f;
        timerText.text = left >= 0f ? Mathf.CeilToInt(left).ToString() : "";
        timerText.color = left >= 0f && left < 8f ? new Color(1f, 0.4f, 0.3f) : Cream;
        endBtn.interactable = myTurn && !busy;
        if (leaveText != null && Now - leaveAsk > 3f && leaveText.text != "Chiqish") leaveText.text = "Chiqish";

        if (Input.GetMouseButtonDown(0)) { downPos = Input.mousePosition; downAt = Now; }
        if (Input.GetMouseButtonUp(0) && myTurn && !busy && ((Vector2)Input.mousePosition - downPos).magnitude < 20f && Now - downAt < 0.5f &&
            !UiBlocker.IsOver(Input.mousePosition)) Tap(Input.mousePosition);
    }

    void Tap(Vector2 at)
    {
        Vector3 w = cam.ScreenToWorldPoint(at);
        int vx = Mathf.RoundToInt((w.x - field.origin.x) / Cell1 + (core.W - 1) * 0.5f), vy = Mathf.RoundToInt((w.y - field.origin.y) / Cell1 + (core.H - 1) * 0.5f);
        int x = Flip ? core.W - 1 - vx : vx, y = Flip ? core.H - 1 - vy : vy;
        if (!core.In(x, y)) return;
        int c = y * core.W + x, t = core.At(c);
        if (t == me) return;
        if (t >= 0)
        {
            string why = core.WhyNoHit(me, weapon, c);
            if (why != null) { Say(why); return; }
            StartCoroutine(Do(() => core.Attack(me, weapon, c)));
            return;
        }
        if (core.blocked[c]) { Say("U yerda to'siq bor"); return; }
        string no = core.WhyNoMove(me, c, reach);
        if (no != null) { Say(no); return; }
        var path = DuelCore.Path(prev, core.Cell(core.U[me]), c);
        StartCoroutine(Do(() => core.Move(me, path)));
    }

    IEnumerator Do(Func<DAct> make)
    {
        busy = true;
        acted = true;
        HideMarks();
        var a = make();
        acts.Add(a);
        RefreshHud(me);
        yield return ShowAct(me, a);
        busy = false;
        if (core.Winner(0) != -1) ended = true;
        else Refresh();
    }

    void Refresh()
    {
        reach = core.Bfs(core.Cell(core.U[me]), out prev);
        HideMarks();
        RefreshHud(me);
        if (!myTurn) return;
        int k = 0;
        var u = core.U[me];
        if (u.d.ap >= core.MoveCost)
            for (int c = 0; c < reach.Length; c++)
                if (reach[c] > 0 && reach[c] <= u.move) Mark(k++, c, core.FreeMove ? MoveColor : PaidColor);
        for (int i = 0; i < core.U.Count; i++)
            if (core.U[i].team != u.team && core.U[i].d.hp > 0f && core.WhyNoHit(me, weapon, core.Cell(core.U[i])) == null) Mark(k++, core.Cell(core.U[i]), HitColor);
    }

    void Mark(int k, int c, Color col)
    {
        if (k >= marks.Count) marks.Add(Sprite1("mark", square, col, Vector3.zero, 0.95f, 22, root.transform));
        marks[k].transform.position = Pos(c);
        marks[k].GetComponent<SpriteRenderer>().color = col;
        marks[k].SetActive(true);
    }

    void HideMarks() { foreach (var m in marks) if (m != null) m.SetActive(false); }

    // ---------- harakatlarni ko'rsatish (hisoblamaydi, yozuvdagini ko'rsatadi) ----------
    IEnumerator ShowActs(int who, List<DAct> l, int from)
    {
        for (int i = from; i < l.Count && !closing; i++) yield return ShowAct(who, l[i]);
    }

    IEnumerator ShowAct(int who, DAct a)
    {
        var v = views[who];
        if (a.k == "m")
        {
            foreach (int c in a.p)
            {
                Vector3 from = v.tr.position, to = Pos(c);
                if (v.motion != null && Mathf.Abs(to.x - from.x) > Cell1 * 0.1f) { v.motion.dir = to.x < from.x ? -1 : 1; v.motion.Face(v.motion.dir); }
                yield return Glide(v.tr, from, to, field.walkTime);
            }
            if (v.motion != null) v.motion.dir = 0;
            Faces();
        }
        else if (a.k == "a" && a.w >= 0 && a.w < core.U[who].w.Count)
        {
            var w = core.U[who].w[a.w];
            Vector3 from = v.tr.position, to = Pos(a.c);
            Say(core.U[who].name + ": " + w.name);
            if (w.gren && !w.launch) yield return BattleFx.Throw(from, to, IconDatabase.Item(w.id));
            else if (w.rng > 1) yield return BattleFx.Shot(from, to, w.launch);
            else
            {
                Vector3 mid = Vector3.Lerp(from, to, 0.35f);
                if (v.motion != null) v.motion.strike = true;
                yield return Glide(v.tr, from, mid, field.stepTime);
                yield return Glide(v.tr, mid, from, field.stepTime);
                if (v.motion != null) v.motion.strike = false;
            }
            if (w.gren) BattleFx.Explode(to, Blast(a.c), w.burn > 0f);
            foreach (var h in a.h) Hit(h, w.gren ? to : from);
            yield return new WaitForSeconds(0.45f);
        }
        else if (a.k == "s")
        {
            if (a.t == "stun") BattleFx.Float(v.tr, "Gangigan", BattleFx.StunColor);
            foreach (var h in a.h)
            {
                BattleFx.Float(views[h.f].tr, "-" + Mathf.RoundToInt(h.dmg), a.t == "burn" ? BattleFx.BurnColor : BattleFx.BleedColor);
                SetHp(h.f, h.hp, h.sh);
            }
            yield return new WaitForSeconds(0.5f);
        }
    }

    void Hit(DHit h, Vector3 from)
    {
        var v = views[h.f];
        BattleFx.Impact(v.tr.position, from, h.sh > 0f ? BattleFx.HitKind.Spark : BattleFx.HitKind.Blood);
        BattleFx.Float(v.tr, "-" + Mathf.RoundToInt(h.dmg), BattleFx.DmgColor);
        if (h.stun) BattleFx.Float(v.tr, "Gangidi", BattleFx.StunColor);
        SetHp(h.f, h.hp, h.sh);
    }

    void SetHp(int i, float hp, float sh)
    {
        var v = views[i];
        var u = core.U[i];
        v.hp = hp;
        v.sh = sh;
        float k = Mathf.Clamp01((hp + sh) / Mathf.Max(1f, u.max + u.shMax));
        v.hpFill.localScale = new Vector3(0.76f * Cell1 * k, 0.07f * Cell1, 1f);
        v.hpFill.localPosition = new Vector3(-0.38f * Cell1 * (1f - k), v.hpFill.localPosition.y, 0f);
        v.hpText.text = Mathf.CeilToInt(hp).ToString();
        v.shText.text = Mathf.CeilToInt(sh).ToString();
        if (hp <= 0f && v.tr.gameObject.activeSelf) v.tr.gameObject.SetActive(false);
        if (hp > 0f && !v.tr.gameObject.activeSelf) v.tr.gameObject.SetActive(true);
    }

    // shu navbatni kompyuter o'ynayapti: boshi o'rnida monitor
    void ShowBot(int i) { views[i].bot.SetActive(true); views[i].cardBot.SetActive(true); }

    // ekranni qoidadagi holatga to'liq tenglashtirish
    void Snap()
    {
        for (int i = 0; i < core.U.Count; i++)
        {
            var d = core.U[i].d;
            views[i].tr.position = Pos(core.Cell(core.U[i]));
            SetHp(i, d.hp, d.sh);
            views[i].bot.SetActive(d.auto);
            views[i].cardBot.SetActive(d.auto);
            BattleFx.Marks(views[i].tr, d.stun > 0 && d.hp > 0f, d.burn > 0 && d.hp > 0f, false);
            if (views[i].motion != null) views[i].motion.frozen = d.stun > 0;
        }
        Faces();
        RefreshHud(-1);
    }

    void Faces()
    {
        if (views.Count < 2) return;
        for (int i = 0; i < 2; i++)
        {
            float dx = views[1 - i].tr.position.x - views[i].tr.position.x;
            if (views[i].motion != null && Mathf.Abs(dx) > 0.01f) views[i].motion.Face(dx > 0f ? 1 : -1);
        }
    }

    static IEnumerator Glide(Transform t, Vector3 a, Vector3 b, float time)
    {
        for (float k = 0f; k < time; k += Time.deltaTime) { t.position = Vector3.Lerp(a, b, k / time); yield return null; }
        t.position = b;
    }

    List<Vector3> Blast(int c)
    {
        var l = new List<Vector3>();
        for (int dy = -1; dy <= 1; dy++)
            for (int dx = -1; dx <= 1; dx++)
                if (core.In(c % core.W + dx, c / core.W + dy)) l.Add(Pos(c + dy * core.W + dx));
        return l;
    }

    // ---------- maydon ----------
    bool Flip { get { return me == 1; } }       // har kim o'zini pastda ko'radi

    Vector3 Pos(int c)
    {
        int x = c % core.W, y = c / core.W;
        if (Flip) { x = core.W - 1 - x; y = core.H - 1 - y; }
        return new Vector3(field.origin.x + (x - (core.W - 1) * 0.5f) * Cell1, field.origin.y + (y - (core.H - 1) * 0.5f) * Cell1, 0f);
    }

    GameObject Sprite1(string n, Sprite sp, Color col, Vector3 pos, float scale, int order, Transform parent)
    {
        var go = new GameObject(n);
        go.transform.SetParent(parent, false);
        go.transform.position = pos;
        go.transform.localScale = Vector3.one * scale * Cell1;
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = sp;
        sr.color = col;
        sr.sortingOrder = order;
        if (field.spriteMaterial != null && sp == square) sr.sharedMaterial = field.spriteMaterial;
        return go;
    }

    void Build()
    {
        cam = field.cam != null ? field.cam : Camera.main;
        camCtrl = field.camCtrl;
        camPos = cam.transform.position;
        camSize = cam.orthographicSize;
        camRect = cam.rect;
        camBack = cam.backgroundColor;
        if (camCtrl != null) { ctrlOn = camCtrl.enabled; camCtrl.enabled = false; }

        var tex = new Texture2D(4, 4, TextureFormat.RGBA32, false);
        var px = new Color32[16];
        for (int i = 0; i < 16; i++) px[i] = new Color32(255, 255, 255, 255);
        tex.SetPixels32(px);
        tex.Apply();
        square = Sprite.Create(tex, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 4);
        circle = UiKit.Circle;

        foreach (var c in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
            if (c.isRootCanvas && c.enabled && c.sortingOrder < 40) { c.enabled = false; hidden.Add(c); }

        root = new GameObject("DuelField");
        BattleFx.Setup(root.transform, cam, Cell1);
        float side = field.sideFrac;
        cam.rect = new Rect(side, 0f, 1f - 2f * side, 1f);
        cam.backgroundColor = field.groundTint * 0.8f;
        float aspect = cam.pixelHeight > 0 ? (float)cam.pixelWidth / cam.pixelHeight : 1f;
        cam.orthographicSize = Mathf.Max(core.H * 0.52f, core.W * 0.52f / Mathf.Max(0.1f, aspect)) * Cell1;
        cam.transform.position = new Vector3(field.origin.x, field.origin.y, camPos.z);

        string[] keys = { "desert", "steppe", "forest", "tundra", "ice" };
        var f = core.F;
        Sprite bg = f.field == 2 ? IconDatabase.Load("Icons/battle_bg_swamp_rad") : null;
        if (bg == null && f.field > 0) bg = IconDatabase.Load("Icons/battle_bg_swamp");
        if (bg == null) bg = IconDatabase.Load("Icons/battle_bg_" + keys[Mathf.Clamp(f.biome, 0, 4)]) ?? IconDatabase.Load("Icons/battle_bg");
        if (bg != null)
        {
            var g = Sprite1("ground", bg, Color.white, new Vector3(field.origin.x, field.origin.y, 0f), 1f, 19, root.transform);
            float vh = cam.orthographicSize * 2f, vw = vh * cam.aspect;
            g.transform.localScale = Vector3.one * Mathf.Max(vw / Mathf.Max(bg.bounds.size.x, 1e-4f), vh / Mathf.Max(bg.bounds.size.y, 1e-4f)) * 1.02f;
        }
        for (int i = 0; i < f.oc.Count && i < f.oid.Count; i++) Scenery(f.oid[i], f.oc[i], true);
        for (int i = 0; i < f.dc.Count && i < f.did.Count; i++) Scenery(f.did[i], f.dc[i], false);

        BuildUi(side);
        for (int i = 0; i < core.U.Count; i++) MakeUnit(i);
        Snap();
    }

    void Scenery(string id, int c, bool solid)
    {
        if (c < 0 || c >= core.W * core.H) return;
        var sp = IconDatabase.Load("Icons/scn_" + id);
        if (sp == null) { if (solid) Sprite1(id, circle, new Color(0.35f, 0.3f, 0.22f), Pos(c), 0.8f, 23, root.transform); return; }
        var go = Sprite1(id, sp, Color.white, Pos(c), 1f, solid ? 23 : 21, root.transform);
        if (!solid) go.GetComponent<SpriteRenderer>().color = new Color(0.55f, 0.45f, 0.32f, 0.55f);
        go.transform.localScale = Vector3.one * ((solid ? 1.05f : 0.6f) * Cell1 / Mathf.Max(sp.bounds.size.x, sp.bounds.size.y, 1e-4f));
    }

    void MakeUnit(int i)
    {
        var u = core.U[i];
        var v = views[i];
        var holder = new GameObject("Fighter" + i);
        holder.transform.SetParent(root.transform, false);
        holder.transform.position = Pos(core.Cell(u));
        v.tr = holder.transform;
        var sh = Sprite1("shadow", circle, new Color(0f, 0f, 0f, 0.35f), v.tr.position + new Vector3(0f, -0.38f * Cell1, 0f), 1f, 24, v.tr);
        sh.transform.localScale = new Vector3(0.6f, 0.22f, 1f) * Cell1 / Mathf.Max(circle.bounds.size.x, 1e-4f);
        var sp = (u.suit.Length > 0 ? IconDatabase.Load("Icons/player_" + u.suit) : null) ?? IconDatabase.Load("Icons/player_base") ?? circle;
        var img = Sprite1("img", sp, Color.white, v.tr.position, 1f, 25, v.tr);
        img.transform.localScale = Vector3.one * (1.05f * Cell1 / Mathf.Max(sp.bounds.size.x, sp.bounds.size.y, 1e-4f));
        v.img = img.GetComponent<SpriteRenderer>();
        v.motion = UnitMotion.Add(v.img, UnitMotion.Kind.Human, Cell1, false);

        // kompyuter belgisi personajning boshi o'rnida turadi va u bilan birga qimirlaydi
        var bs = BotIcon();
        v.bot = new GameObject("bot");
        v.bot.transform.SetParent(img.transform, false);
        var br = v.bot.AddComponent<SpriteRenderer>();
        br.sprite = bs;
        br.sortingOrder = 26;
        float size = sp.bounds.size.y * 0.3f;
        v.bot.transform.localScale = Vector3.one * (size / Mathf.Max(bs.bounds.size.y, 1e-4f));
        v.bot.transform.localPosition = new Vector3(0f, sp.bounds.size.y * 0.41f, 0f);

        Vector3 bar = v.tr.position + new Vector3(0f, 0.62f * Cell1, 0f);
        var back = Sprite1("hpBg", square, new Color(0f, 0f, 0f, 0.8f), bar, 1f, 27, v.tr);
        back.transform.localScale = new Vector3(0.8f * Cell1, 0.11f * Cell1, 1f);
        var fill = Sprite1("hpFill", square, i == me ? new Color(0.35f, 0.8f, 0.35f) : new Color(0.9f, 0.2f, 0.2f), bar, 1f, 28, v.tr);
        v.hpFill = fill.transform;
    }

    // monitor belgisi: Icons/ui/ui_icon_bot rasmi bo'lsa o'sha, bo'lmasa kod bilan chiziladi
    static Sprite botSp;
    public static Sprite BotIcon()
    {
        if (botSp != null) return botSp;
        botSp = IconDatabase.Load("Icons/ui_icon_bot");
        if (botSp != null) return botSp;
        const int S = 64;
        var t = new Texture2D(S, S, TextureFormat.RGBA32, false);
        var p = new Color32[S * S];
        Color32 line = new Color32(28, 24, 18, 255), body = new Color32(120, 112, 92, 255), glass = new Color32(24, 44, 34, 255), glow = new Color32(120, 255, 140, 255);
        Action<int, int, int, int, Color32> box = (x0, y0, x1, y1, c) => { for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++) p[y * S + x] = c; };
        box(24, 6, 39, 16, line); box(26, 8, 37, 16, body);         // oyoqchasi
        box(14, 2, 49, 9, line); box(16, 4, 47, 7, body);
        box(3, 14, 60, 61, line); box(6, 17, 57, 58, body);         // qutisi
        box(10, 22, 53, 54, line); box(12, 24, 51, 52, glass);      // ekrani
        box(20, 38, 25, 46, glow); box(38, 38, 43, 46, glow);       // ko'zlari
        box(22, 29, 41, 31, glow);
        t.SetPixels32(p);
        t.Apply();
        botSp = Sprite.Create(t, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), S);
        return botSp;
    }

    // ---------- ustunlar ----------
    static void Rel(RectTransform rt, float x0, float y0, float x1, float y1) { UiKit.Place(rt, new Vector2(x0, y0), new Vector2(x1, y1), Vector2.zero, Vector2.zero); }

    static Text Label(Transform parent, string s, int size, TextAnchor a, Color c)
    {
        var t = UiKit.NewText("T", parent, size, a);
        t.color = c;
        t.fontStyle = FontStyle.Bold;
        t.supportRichText = false;
        t.raycastTarget = false;
        t.text = s;
        t.resizeTextForBestFit = true;
        t.resizeTextMinSize = 12;
        t.resizeTextMaxSize = size;
        var sh = t.gameObject.AddComponent<Shadow>();
        sh.effectColor = new Color(0f, 0f, 0f, 0.8f);
        sh.effectDistance = new Vector2(2f, -2f);
        return t;
    }

    void BuildUi(float side)
    {
        ui = UiKit.MakeCanvas("DuelUI", 18).gameObject;
        var paper = IconDatabase.Load("Icons/ui_paper_panel") ?? IconDatabase.Load("Icons/ui_parchment");
        var tint = new Color(0.88f, 0.78f, 0.6f, 1f);
        var left = UiKit.NewImage("Left", ui.transform, paper != null ? tint : UiKit.PanelColor, paper);
        Rel(left.rectTransform, 0f, 0f, side, 1f);
        var right = UiKit.NewImage("Right", ui.transform, paper != null ? tint : UiKit.PanelColor, paper);
        Rel(right.rectTransform, 1f - side, 0f, 1f, 1f);
        foreach (var p in new[] { left, right }) if (paper != null && paper.border != Vector4.zero) p.type = Image.Type.Sliced;

        views.Clear();
        for (int i = 0; i < core.U.Count; i++) views.Add(new View());
        FighterCard(left.transform, me);
        FighterCard(right.transform, 1 - me);

        // o'z qurollari
        var u = core.U[me];
        int rows = Mathf.Max(4, u.w.Count);
        for (int i = 0; i < u.w.Count; i++) WeaponCard(left.transform, i, 0.76f - i * (0.73f / rows), 0.73f / rows);
        weapon = 0;

        // navbat va soat
        turnText = Label(right.transform, "", 30, TextAnchor.MiddleCenter, new Color(0.22f, 0.16f, 0.10f));
        turnText.GetComponent<Shadow>().enabled = false;
        Rel(turnText.rectTransform, 0.05f, 0.68f, 0.95f, 0.75f);
        var clock = UiKit.NewImage("Clock", right.transform, new Color(0.12f, 0.1f, 0.07f, 0.92f), UiKit.Circle);
        clock.preserveAspect = true;
        Rel(clock.rectTransform, 0.28f, 0.47f, 0.72f, 0.67f);
        timerText = Label(clock.transform, "", 76, TextAnchor.MiddleCenter, Cream);
        Rel(timerText.rectTransform, 0.1f, 0.1f, 0.9f, 0.9f);

        var green = IconDatabase.Load("Icons/ui_btn_green");
        var light = IconDatabase.Load("Icons/ui_btn_light");
        Image eb, lb;
        var et = UiKit.MakeButton(right.transform, "Navbatni tugatish", () => { if (myTurn && !busy) ended = true; }, 32, out eb);
        Skin(eb, et, green);
        Rel(eb.rectTransform, 0.06f, 0.13f, 0.94f, 0.24f);
        endBtn = eb.GetComponent<Button>();
        leaveText = UiKit.MakeButton(right.transform, "Chiqish", () =>
        {
            if (Now - leaveAsk < 3f) { Leave(true); return; }
            leaveAsk = Now;
            leaveText.text = "Yana bosing";
        }, 28, out lb);
        Skin(lb, leaveText, light);
        Rel(lb.rectTransform, 0.2f, 0.03f, 0.8f, 0.11f);

        // xabar: maydon tepasida
        var mb = UiKit.NewImage("Msg", ui.transform, new Color(0.08f, 0.06f, 0.04f, 0.7f), null);
        mb.raycastTarget = false;
        Rel(mb.rectTransform, side + 0.03f, 0.93f, 1f - side - 0.03f, 0.99f);
        msgText = Label(mb.transform, "", 28, TextAnchor.MiddleCenter, Cream);
        Rel(msgText.rectTransform, 0.02f, 0f, 0.98f, 1f);
    }

    public static void Skin(Image b, Text t, Sprite sp)
    {
        if (sp != null)
        {
            b.sprite = sp;
            b.color = Color.white;
            if (sp.border != Vector4.zero) b.type = Image.Type.Sliced;
            t.color = new Color(0.22f, 0.16f, 0.10f, 1f);
        }
        t.fontStyle = FontStyle.Bold;
        var cb = b.GetComponent<Button>().colors;
        cb.disabledColor = new Color(0.55f, 0.55f, 0.55f, 1f);
        b.GetComponent<Button>().colors = cb;
    }

    void FighterCard(Transform parent, int i)
    {
        var u = core.U[i];
        var v = views[i];
        var bg = UiKit.NewImage("Card", parent, new Color(0.13f, 0.11f, 0.08f, 0.93f), null);
        Rel(bg.rectTransform, 0.05f, 0.78f, 0.95f, 0.975f);
        var nm = Label(bg.transform, u.name + "  " + u.level, 28, TextAnchor.MiddleLeft, Cream);
        Rel(nm.rectTransform, 0.05f, 0.72f, 0.95f, 0.98f);
        var ps = (u.suit.Length > 0 ? IconDatabase.Load("Icons/player_front_" + u.suit) ?? IconDatabase.Load("Icons/player_" + u.suit) : null)
                 ?? IconDatabase.Load("Icons/player_front_base") ?? IconDatabase.Load("Icons/player_base");
        var pic = UiKit.NewImage("Pic", bg.transform, Color.white, ps);
        pic.preserveAspect = true;
        pic.raycastTarget = false;
        Rel(pic.rectTransform, 0.03f, 0.04f, 0.35f, 0.72f);
        var bot = UiKit.NewImage("Bot", bg.transform, Color.white, BotIcon());
        bot.preserveAspect = true;
        bot.raycastTarget = false;
        Rel(bot.rectTransform, 0.08f, 0.4f, 0.3f, 0.74f);
        v.cardBot = bot.gameObject;
        v.hpText = Stat(bg.transform, "ui_icon_health", HpColor, 0.45f);
        v.shText = Stat(bg.transform, "ui_icon_shield", DefColor, 0.2f);
        if (i != me) return;
        for (int k = 0; k < u.apMax; k++)
        {
            var dot = UiKit.NewImage("ap", bg.transform, ApOff, UiKit.Circle);
            dot.preserveAspect = true;
            dot.raycastTarget = false;
            Rel(dot.rectTransform, 0.38f + 0.58f * k / u.apMax, 0.04f, 0.38f + 0.58f * (k + 1) / u.apMax, 0.18f);
            apDots.Add(dot);
        }
    }

    Text Stat(Transform parent, string icon, Color c, float y)
    {
        var ic = UiKit.NewImage("I", parent, c, IconDatabase.Load("Icons/" + icon) ?? UiKit.Circle);
        ic.preserveAspect = true;
        ic.raycastTarget = false;
        Rel(ic.rectTransform, 0.37f, y + 0.02f, 0.5f, y + 0.24f);
        var t = Label(parent, "", 32, TextAnchor.MiddleLeft, c);
        Rel(t.rectTransform, 0.53f, y, 0.97f, y + 0.26f);
        return t;
    }

    void WeaponCard(Transform parent, int i, float top, float h)
    {
        var w = core.U[me].w[i];
        var bg = UiKit.NewImage("Weapon" + i, parent, new Color(0.13f, 0.11f, 0.08f, 0.93f), null);
        Rel(bg.rectTransform, 0.05f, top - h + 0.012f, 0.95f, top);
        var b = bg.gameObject.AddComponent<Button>();
        b.targetGraphic = bg;
        b.onClick.AddListener(() => { weapon = i; if (myTurn && !busy) Refresh(); else RefreshHud(-1); });
        weaponBgs.Add(bg);
        var strip = UiKit.NewImage("Strip", bg.transform, new Color(0.45f, 0.95f, 0.3f), null);
        strip.raycastTarget = false;
        Rel(strip.rectTransform, 0f, 0f, 0.02f, 1f);
        weaponStrips.Add(strip);
        var sp = w.id.Length > 0 ? IconDatabase.Item(w.id) : IconDatabase.Load("Icons/ui_icon_melee");
        if (sp != null)
        {
            var ic = UiKit.NewImage("Icon", bg.transform, Color.white, sp);
            ic.preserveAspect = true;
            ic.raycastTarget = false;
            Rel(ic.rectTransform, 0.05f, 0.1f, 0.34f, 0.9f);
        }
        Rel(Label(bg.transform, w.name, 24, TextAnchor.MiddleLeft, Cream).rectTransform, 0.38f, 0.66f, 0.97f, 0.97f);
        Rel(Label(bg.transform, Mathf.RoundToInt(w.mn * DuelCore.DmgMul) + "-" + Mathf.RoundToInt(w.mx * DuelCore.DmgMul) + "   masofa " + w.rng, 22, TextAnchor.MiddleLeft, Cream).rectTransform, 0.38f, 0.36f, 0.97f, 0.64f);
        var am = Label(bg.transform, "", 22, TextAnchor.MiddleLeft, ApOn);
        Rel(am.rectTransform, 0.38f, 0.05f, 0.97f, 0.34f);
        weaponAmmo.Add(am);
    }

    void RefreshHud(int who)
    {
        if (ui == null) return;
        var u = core.U[me];
        for (int i = 0; i < apDots.Count; i++) apDots[i].color = i < u.d.ap ? ApOn : ApOff;
        for (int i = 0; i < weaponBgs.Count; i++)
        {
            weaponStrips[i].enabled = i == weapon;
            weaponAmmo[i].text = u.w[i].cost + " ochko" + (u.w[i].useAmmo ? "   o'q: " + u.d.ammo[i] : "");
            weaponBgs[i].color = i == weapon ? new Color(0.24f, 0.2f, 0.13f, 0.96f) : new Color(0.13f, 0.11f, 0.08f, 0.93f);
        }
        if (who >= 0) turnText.text = who == me ? "Sizning navbatingiz" : core.U[who].name + " navbati";
    }

    void Say(string s) { if (msgText != null) msgText.text = s; }
}
