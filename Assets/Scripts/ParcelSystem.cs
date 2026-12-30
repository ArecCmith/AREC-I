using System;
using System.Collections;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Posilka: yerga tashlangan narsalarni 10 km dan yaqin turgan o'yinchiga jo'natish.
// Kiyiladigan, jangga aloqador narsalar, transport, bino va jasadlar jo'natilmaydi.
//
// Narsa yo'qolmasligi uchun: jo'natilgani avval «jo'natilmoqda» ro'yxatiga yoziladi, internet uzilsa keyin o'zi ketadi,
// baza qabul qilmasa yerga qaytadi. Ikki marta tushmasligi uchun: olingan posilka raqami eslab qolinadi.
// Bazada: parcels/{kimga}/{raqam} = f kimdan, n ismi, s vaqti, i narsalar.
public class ParcelSystem : MonoBehaviour
{
    public const float MaxKm = 10f;
    const int MaxKinds = 40, MaxCount = 9999;
    const float PollNear = 15f, PollFar = 60f;

    // jangga aloqador, lekin turi qurol yoki o'q bo'lmagan narsalar
    static readonly HashSet<string> War = new HashSet<string>
    {
        "dynamite", "poison_dose", "weapon_parts", "primers", "pistol_casing", "auto_casing", "shotgun_casing", "rifle_casing",
        "btr_parts", "tank_parts", "heli_parts"
    };

    public static bool CanSend(ItemDef d)
    {
        if (d == null || d.type == "weapon" || d.type == "ammo" || d.type == "armor" || d.type == "building" || War.Contains(d.id)) return false;
        foreach (var t in (d.tags ?? "").Split(';'))
        {
            string s = t.Trim();
            if (s == "corpse" || s == "wreck" || s == "explosive" || s.StartsWith("body=") || s == "car" || s == "structure") return false;
        }
        return true;
    }

    [Serializable] class Parcel { public string id = "", to = "", owner = "", name = "", items = ""; }
    [Serializable] class Box { public List<Parcel> list = new List<Parcel>(); }
    [Serializable] class Raw { public string f = ""; public string n = ""; public string i = ""; public double s; }

    public static ParcelSystem Instance { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Create()
    {
        if (Instance != null) return;
        var go = new GameObject("ParcelSystem");
        DontDestroyOnLoad(go);
        Instance = go.AddComponent<ParcelSystem>();
    }

    GroundSystem ground;
    Inventory inventory;
    SaveSystem save;
    bool working;
    float nextPoll, nextOut;

    static float Now { get { return Time.realtimeSinceStartup; } }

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

    void OnEnable() { SceneManager.sceneLoaded += OnScene; Find(); }
    void OnDisable() { SceneManager.sceneLoaded -= OnScene; }

    void OnScene(Scene s, LoadSceneMode m)
    {
        StopAllCoroutines();
        working = false;
        Close();
        if (gift != null) Destroy(gift);
        gift = null;
        Find();
    }

    void Find()
    {
        ground = FindFirstObjectByType<GroundSystem>();
        inventory = FindFirstObjectByType<Inventory>();
        save = FindFirstObjectByType<SaveSystem>();
        nextPoll = Now + 8f;
        nextOut = Now + 6f;
    }

    void Update()
    {
        if (ground == null || inventory == null) return;
        if (gift != null && gift.activeSelf == ground.travel.locked) gift.SetActive(!ground.travel.locked);     // jang ustida turmasin
        if (win != null)
        {
            if (ground.Busy() || Input.GetKeyDown(KeyCode.Escape)) Close();
            else if (Now >= nextList) { nextList = Now + 2f; FillPlayers(); }
        }
        if (Preview || working || !CloudSave.SignedIn || Application.internetReachability == NetworkReachability.NotReachable) return;
        if (Now >= nextOut) { nextOut = Now + 20f; if (LoadOut().list.Count > 0) { StartCoroutine(PushOut()); return; } }
        if (Now >= nextPoll && gift == null && !ground.Busy())
        {
            nextPoll = Now + (OnlinePlayers.NearCount > 0 ? PollNear : PollFar);
            StartCoroutine(Poll());
        }
    }

    // ---------- narsalar yozuvi ----------
    static string Pack(Dictionary<string, int> d)
    {
        var l = new List<string>();
        foreach (var kv in d) l.Add(kv.Key + ":" + kv.Value);
        return string.Join(";", l.ToArray());
    }

    static Dictionary<string, int> Unpack(string s)
    {
        var d = new Dictionary<string, int>();
        foreach (var p in (s ?? "").Split(';'))
        {
            var kv = p.Split(':');
            int n;
            if (kv.Length != 2 || !int.TryParse(kv[1], out n) || n <= 0 || n > MaxCount || d.Count >= MaxKinds || d.ContainsKey(kv[0])) continue;
            if (CanSend(ItemDatabase.Get(kv[0]))) d[kv[0]] = n;
        }
        return d;
    }

    void Drop(Dictionary<string, int> d)
    {
        int cell = ground.travel.PlayerCell;
        foreach (var kv in d) ground.AddToGround(cell, kv.Key, kv.Value);
        if (save != null) save.Save(false);
    }

    // ---------- jo'natish ----------
    static Box LoadOut() { return DuelLink.Read<Box>(PlayerPrefs.GetString("parcel_out", "")) ?? new Box(); }
    static void SaveOut(Box b) { PlayerPrefs.SetString("parcel_out", JsonUtility.ToJson(b)); PlayerPrefs.Save(); }

    IEnumerator PushOut()
    {
        working = true;
        string me = CloudSave.UserId;
        foreach (var p in LoadOut().list.ToArray())
        {
            if (p.owner != me) continue;
            string path = "parcels/" + p.to + "/" + p.id;
            string body = "{\"f\":" + DuelLink.Quote(me) + ",\"n\":" + DuelLink.Quote(OnlinePlayers.Clean(GameSettings.PlayerName)) +
                          ",\"i\":" + DuelLink.Quote(p.items) + ",\"s\":{\".sv\":\"timestamp\"}}";
            bool ok = false, refused = false;
            yield return DuelInvites.Ask("PUT", path, body, (o, s) => { ok = o; refused = !o && s.Contains("Permission denied"); });
            if (!ok && refused)
            {
                // oldingi urinish yetib borgan bo'lishi mumkin: o'zimizniki turgan bo'lsa, hammasi joyida
                bool know = false;
                yield return DuelInvites.Ask("GET", path, null, (o, s) => { know = o || s.Contains("Permission denied"); ok = o && s.Trim().StartsWith("{"); });
                if (!know) continue;
            }
            if (!ok && !refused) { Toast.Show("Internet yo'q. Posilka aloqa tiklanganda jo'natiladi", 3f); break; }
            if (!ok) while (ground == null || ground.Busy()) yield return new WaitForSecondsRealtime(1f);
            var left = LoadOut();
            left.list.RemoveAll(x => x.id == p.id);
            SaveOut(left);
            if (ok) Toast.Show("Posilka jo'natildi: " + p.name, 3f);
            else
            {
                Drop(Unpack(p.items));
                Toast.Show("Posilka jo'natilmadi, narsalar yerga qaytdi", 3f);
            }
        }
        working = false;
    }

    void SendNow()
    {
        if (chosen == null) { Toast.Show("Ro'yxatdan o'yinchini tanlang"); return; }
        var d = Selected();
        if (d.Count == 0) { Toast.Show("Jo'natish uchun narsa tanlanmagan"); return; }
        if (ground.Busy()) return;
        if (!Preview && !Near().Exists(o => o.uid == chosen.uid)) { Toast.Show(chosen.name + " uzoqlashib ketdi"); chosen = null; FillPlayers(); return; }
        var p = new Parcel { id = Guid.NewGuid().ToString("N"), to = chosen.uid, owner = Preview ? "" : CloudSave.UserId, name = chosen.name, items = Pack(d) };
        if (!Preview)
        {
            var b = LoadOut();
            b.list.Add(p);
            SaveOut(b);
        }
        ground.RemoveFromGround(d);
        if (save != null) save.Save(false);
        Close();
        nextOut = 0f;
        if (Preview) StartCoroutine(Echo(p));
    }

    // Unity ichida sinov: jo'natilgan posilka 3 soniyadan keyin o'zingizga keladi
    IEnumerator Echo(Parcel p)
    {
        Toast.Show("Posilka jo'natildi: " + p.name);
        yield return new WaitForSecondsRealtime(3f);
        ShowGift("", new Raw { n = p.name, i = p.items });
    }

    // ---------- qabul qilish ----------
    static List<string> Taken() { return new List<string>(PlayerPrefs.GetString("parcel_in", "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)); }

    IEnumerator Poll()
    {
        working = true;
        string text = "", me = CloudSave.UserId;
        yield return DuelInvites.Ask("GET", "parcels/" + me, null, (ok, s) => { if (ok) text = s; else nextPoll = Now + 120f; });
        working = false;
        var taken = Taken();
        string id = null;
        Raw best = null;
        foreach (Match m in OnlinePlayers.Entry.Matches(text))
        {
            string k = m.Groups[1].Value;
            if (taken.Contains(k)) { DuelInvites.Later("DELETE", "parcels/" + me + "/" + k, null, 0f); continue; }
            var r = DuelLink.Read<Raw>("{" + m.Groups[2].Value + "}");
            if (r == null || (best != null && r.s > best.s)) continue;
            best = r;
            id = k;
        }
        if (best != null && !ground.Busy()) ShowGift(id, best);
    }

    GameObject gift;

    void ShowGift(string id, Raw r)
    {
        var d = Unpack(r.i);
        var art = WindowArt.Message;
        Transform p = Window("ParcelGift", 46, art, 900f, out gift);
        var h = Label(p, OnlinePlayers.Clean(r.n) + " sizga posilka jo'natdi", 40);
        art.Put(h.rectTransform, 80f, 72f, 948f, 136f);
        var grid = Grid(p, art, 76f, 240f, 1080f, 554f, 8);
        foreach (var kv in d) Icon(grid, kv.Key, kv.Value, true, null);
        string me = CloudSave.UserId;
        // yopilsa, posilka yo'qolmaydi: bir daqiqadan keyin yana taklif qilinadi
        art.Button(p, "", () => { if (id.Length == 0) Drop(d); Destroy(gift); gift = null; nextPoll = Now + 60f; }, 20, Ink, 1000f, 52f, 1106f, 154f, out Image xb);
        UnityEngine.Events.UnityAction take = () =>
        {
            if (ground.Busy()) return;
            if (id.Length > 0)
            {
                var t = Taken();
                t.Add(id);
                while (t.Count > 60) t.RemoveAt(0);
                PlayerPrefs.SetString("parcel_in", string.Join(",", t.ToArray()));
                PlayerPrefs.Save();
                DuelInvites.Later("DELETE", "parcels/" + me + "/" + id, null, 0f);
            }
            Drop(d);
            Destroy(gift);
            gift = null;
            nextPoll = Now + 2f;
            Toast.Show("Narsalar yoningizda, yerda turibdi", 3f);
        };
        Image tb;
        var tt = UiKit.MakeButton(p, "Olish", take, 34, out tb);
        DuelBattle.Skin(tb, tt, IconDatabase.Load("Icons/ui_btn_green"));
        art.Put(tb.rectTransform, 398f, 632f, 758f, 718f);
    }

    // ---------- jo'natish oynasi ----------
    GameObject win;
    RectTransform itemsRt, playersRt;
    Text playersNote;
    readonly HashSet<string> skip = new HashSet<string>();
    OnlinePlayers.Other chosen;
    float nextList;
    string listSig = "";

    public void Close()
    {
        if (win != null) Destroy(win);
        win = null;
        chosen = null;
    }

    public void Open()
    {
        if (ground == null || ground.Busy() || win != null) return;
        if (!Preview && !CloudSave.SignedIn) { Toast.Show("Posilka uchun Google orqali kiring: Sozlamalar, Akkaunt", 3f); return; }
        if (Sendable().Count == 0) { Toast.Show("Avval jo'natmoqchi bo'lgan narsani yerga tashlang. Qurol, kiyim va transport jo'natilmaydi", 4f); return; }
        skip.Clear();
        chosen = null;
        listSig = "";
        OnlinePlayers.RefreshNow();

        var art = WindowArt.Parcel;
        Transform p = Window("ParcelUI", 34, art, 1300f, out win);
        art.Put(Label(p, "Posilka jo'natish", 44).rectTransform, 325f, 46f, 832f, 108f);
        art.Put(Label(p, "Jo'natiladi (bosilsa, qoladi)", 28).rectTransform, 92f, 190f, 542f, 236f);
        art.Put(Label(p, "10 km gacha o'yinchilar", 28).rectTransform, 758f, 190f, 1066f, 236f);
        itemsRt = Grid(p, art, 62f, 272f, 572f, 596f, 5);
        playersRt = Column(p, art, 728f, 272f, 1096f, 596f);
        playersNote = Label(p, "", 28);
        art.Put(playersNote.rectTransform, 745f, 300f, 1080f, 570f);
        art.Button(p, "Yopish", Close, 34, Cream, 184f, 672f, 448f, 725f, out Image cb);
        art.Button(p, "Jo'natish", SendNow, 34, Cream, 781f, 672f, 1043f, 725f, out Image sb);
        FillItems();
        FillPlayers();
    }

    Dictionary<string, int> Sendable()
    {
        var d = new Dictionary<string, int>();
        foreach (var kv in ground.ItemsHere())
            if (d.Count < MaxKinds && kv.Value > 0 && CanSend(ItemDatabase.Get(kv.Key))) d[kv.Key] = Mathf.Min(kv.Value, MaxCount);
        return d;
    }

    Dictionary<string, int> Selected()
    {
        var d = Sendable();
        foreach (var id in skip) d.Remove(id);
        return d;
    }

    static List<OnlinePlayers.Other> Near()
    {
        if (Preview) return new List<OnlinePlayers.Other> { new OnlinePlayers.Other { uid = "sinov1", name = "Botir (sinov)", level = 14 }, new OnlinePlayers.Other { uid = "sinov2", name = "Malika (sinov)", level = 9 } };
        return OnlinePlayers.Within(MaxKm);
    }

    static void Clear(RectTransform rt)
    {
        for (int i = rt.childCount - 1; i >= 0; i--) Destroy(rt.GetChild(i).gameObject);
    }

    void FillItems()
    {
        Clear(itemsRt);
        foreach (var kv in Sendable())
        {
            string id = kv.Key;
            Icon(itemsRt, id, kv.Value, !skip.Contains(id), () => { if (!skip.Remove(id)) skip.Add(id); FillItems(); });
        }
    }

    void FillPlayers()
    {
        var l = Near();
        string sig = chosen != null ? chosen.uid : "";
        foreach (var o in l) sig += "|" + o.uid + o.name + o.level + ClanSystem.IsMate(o.uid);
        if (sig == listSig) return;
        listSig = sig;
        if (chosen != null && !l.Exists(o => o.uid == chosen.uid)) chosen = null;
        Clear(playersRt);
        playersNote.text = l.Count == 0 ? "Yaqinda hech kim yo'q.\n\nIkkalangiz bir joyda to'xtab turing, ro'yxat bir daqiqagacha yangilanadi" : "";
        foreach (var o in l)
        {
            var who = o;
            bool sel = chosen != null && chosen.uid == o.uid;
            var bg = UiKit.NewImage("P", playersRt, sel ? new Color(0.45f, 0.6f, 0.2f, 0.6f) : new Color(0f, 0f, 0f, 0.1f), null);
            bg.gameObject.AddComponent<LayoutElement>().preferredHeight = 72f;
            var b = bg.gameObject.AddComponent<Button>();
            b.targetGraphic = bg;
            b.onClick.AddListener(() => { chosen = who; FillPlayers(); });
            var t = WindowArt.NameTag(bg.transform, o.name + "   " + o.level, ClanSystem.IsMate(o.uid) || (Preview && o.uid == "sinov1"), 30);
            UiKit.Place(t, Vector2.zero, Vector2.one, new Vector2(18f, 0f), new Vector2(-10f, 0f));
        }
    }

    // ---------- oyna qismlari ----------
    static readonly Color Ink = WindowArt.Ink, Cream = WindowArt.Cream;

    static Transform Window(string name, int order, WindowArt art, float width, out GameObject go)
    {
        go = UiKit.MakeCanvas(name, order).gameObject;
        Canvas.ForceUpdateCanvases();
        var back = UiKit.NewImage("Back", go.transform, new Color(0f, 0f, 0f, 0.6f), null);
        UiKit.Place(back.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        var p = art.Make(back.transform);
        UiKit.PlaceFixed(p.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, art.Size(width));
        return p.transform;
    }

    static Text Label(Transform p, string s, int size)
    {
        var t = UiKit.NewText("T", p, size, TextAnchor.MiddleCenter);
        t.color = Ink;
        t.supportRichText = false;
        t.resizeTextForBestFit = true;
        t.resizeTextMinSize = 14;
        t.resizeTextMaxSize = size;
        t.text = s;
        return t;
    }

    static RectTransform Scroll(Transform p, WindowArt art, float x0, float y0, float x1, float y1)
    {
        var a = UiKit.NewImage("Area", p, new Color(1f, 1f, 1f, 0f), null);
        art.Put(a.rectTransform, x0, y0, x1, y1);
        a.gameObject.AddComponent<RectMask2D>();
        var c = UiKit.NewRect("Content", a.transform);
        c.anchorMin = new Vector2(0f, 1f);
        c.anchorMax = Vector2.one;
        c.pivot = new Vector2(0.5f, 1f);
        c.offsetMin = c.offsetMax = Vector2.zero;
        c.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        var s = a.gameObject.AddComponent<ScrollRect>();
        s.viewport = a.rectTransform;
        s.content = c;
        s.horizontal = false;
        s.movementType = ScrollRect.MovementType.Clamped;
        s.scrollSensitivity = 30f;
        return c;
    }

    static RectTransform Grid(Transform p, WindowArt art, float x0, float y0, float x1, float y1, int cols)
    {
        var c = Scroll(p, art, x0, y0, x1, y1);
        var g = c.gameObject.AddComponent<GridLayoutGroup>();
        float w = ((RectTransform)c.parent).rect.width;
        g.spacing = new Vector2(6f, 6f);
        g.padding = new RectOffset(6, 6, 6, 6);
        float s = Mathf.Floor((w - 12f - 6f * (cols - 1)) / cols);
        g.cellSize = new Vector2(s, s);
        g.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
        g.constraintCount = cols;
        return c;
    }

    static RectTransform Column(Transform p, WindowArt art, float x0, float y0, float x1, float y1)
    {
        var c = Scroll(p, art, x0, y0, x1, y1);
        var v = c.gameObject.AddComponent<VerticalLayoutGroup>();
        v.spacing = 6f;
        v.padding = new RectOffset(6, 6, 6, 6);
        v.childControlWidth = v.childControlHeight = true;
        v.childForceExpandWidth = true;
        v.childForceExpandHeight = false;
        return c;
    }

    static void Icon(RectTransform grid, string id, int n, bool on, UnityEngine.Events.UnityAction act)
    {
        var d = ItemDatabase.Get(id);
        var bg = UiKit.NewImage(id, grid, on ? new Color(0f, 0f, 0f, 0.08f) : new Color(0.5f, 0.1f, 0.05f, 0.15f), null);
        var b = bg.gameObject.AddComponent<Button>();
        b.targetGraphic = bg;
        b.onClick.AddListener(act ?? (() => Toast.Show(d.name)));
        var sp = IconDatabase.Item(id);
        if (sp != null)
        {
            var ic = UiKit.NewImage("I", bg.transform, on ? Color.white : new Color(1f, 1f, 1f, 0.3f), sp);
            ic.preserveAspect = true;
            ic.raycastTarget = false;
            UiKit.Place(ic.rectTransform, Vector2.zero, Vector2.one, new Vector2(10f, 14f), new Vector2(-10f, -10f));
        }
        else
        {
            var nm = Label(bg.transform, d.name, 20);
            UiKit.Place(nm.rectTransform, Vector2.zero, Vector2.one, new Vector2(4f, 20f), new Vector2(-4f, -4f));
        }
        var t = Label(bg.transform, on ? "x" + n : "qoladi", 22);
        t.alignment = TextAnchor.LowerRight;
        UiKit.Place(t.rectTransform, Vector2.zero, Vector2.one, new Vector2(4f, 2f), new Vector2(-6f, -4f));
    }
}
