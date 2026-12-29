using System;
using System.IO;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Sozlamalar oynasi: bosh menyudan ham, o'yin ichidan ham SettingsWindow.Open() bilan ochiladi.
// Rasm: Resources/Menu/settings_window (1300x760). Sahnaga qo'shish shart emas.
public class SettingsWindow : MonoBehaviour
{
    static readonly string[] Tabs = { "Ovoz", "Grafika", "Til", "Akkaunt", "Kontaktlar" };
    static int tab;
    static SettingsWindow inst;

    const float PicW = 1300f, PicH = 760f;
    const string MenuScene = "MainMenu";

    Action closed;
    RectTransform body;
    Image[] tabImgs;
    bool askDelete, accountPage, askAccount;

    public static bool IsOpen { get { return inst != null; } }

    public static void Open(Action onClosed)
    {
        if (inst != null) return;
        var canvas = UiKit.MakeCanvas("SettingsUI", 900);
        PlateUi.Scale(canvas);
        inst = canvas.gameObject.AddComponent<SettingsWindow>();
        inst.closed = onClosed;
        inst.Build();
        CloudSave.Changed += inst.OnCloud;
    }

    // akkaunt holati o'zgardi: faqat akkaunt bo'limi ochiq bo'lsa yangilanadi
    void OnCloud()
    {
        if (this == null || tab != 3 || body == null) return;
        if (nameInput != null && nameInput.isFocused) return;    // ism yozilayotganda xalaqit bermasin
        Fill();
    }
    InputField nameInput;

    public void Close()
    {
        PlayerPrefs.Save();
        inst = null;
        Destroy(gameObject);
        if (closed != null) closed();
    }

    void OnDestroy() { CloudSave.Changed -= OnCloud; if (inst == this) inst = null; }

    void Update() { if (Input.GetKeyDown(KeyCode.Escape)) Close(); }

    // ---------- qurish ----------
    void Build()
    {
        var back = UiKit.NewImage("Back", transform, new Color(0f, 0f, 0f, 0.65f), null);
        UiKit.Place(back.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

        var sp = PlateUi.Picture("settings_window");
        var win = UiKit.NewImage("Window", back.transform, sp != null ? Color.white : UiKit.PanelColor, sp);
        float w = ((RectTransform)transform).rect.width;
        float k = Mathf.Min(1.3f, w * 0.96f / PicW);
        UiKit.PlaceFixed(win.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(PicW, PicH) * k);

        var title = UiKit.NewText("Title", win.transform, 50, TextAnchor.MiddleCenter);
        PlateUi.Area(title.rectTransform, 430, 22, 440, 68, PicW, PicH);
        title.text = "Sozlamalar";
        title.fontStyle = FontStyle.Bold;

        var closeSp = IconDatabase.Load("Icons/ui_icon_close");
        Image x;
        var xt = UiKit.MakeButton(win.transform, closeSp != null ? "" : "X", Close, 44, out x);
        if (closeSp != null) { x.sprite = closeSp; x.color = Color.white; x.preserveAspect = true; }
        PlateUi.Area(x.rectTransform, 1188, 54, 60, 60, PicW, PicH);
        xt.raycastTarget = false;

        tabImgs = new Image[Tabs.Length];
        for (int i = 0; i < Tabs.Length; i++)
        {
            int id = i;
            tabImgs[i] = PlateUi.Button(win.transform, Tabs[i], () => { tab = id; askDelete = accountPage = askAccount = false; Fill(); }, 38);
            PlateUi.Area(tabImgs[i].rectTransform, 68, 164 + i * 106, 238, 94, PicW, PicH);
        }

        body = UiKit.NewRect("Body", win.transform);
        PlateUi.Area(body, 392, 156, 820, 540, PicW, PicH);
        Fill();
    }

    void Fill()
    {
        for (int i = body.childCount - 1; i >= 0; i--) Destroy(body.GetChild(i).gameObject);
        for (int i = 0; i < tabImgs.Length; i++) tabImgs[i].color = i == tab ? PlateUi.Chosen : Color.white;
        if (tab == 0) FillSound();
        else if (tab == 1) FillGraphics();
        else if (tab == 2) FillLanguage();
        else if (tab == 3) FillAccount();
        else FillContacts();
    }

    // ---------- bo'limlar ----------
    void FillSound()
    {
        Row("Umumiy ovoz", 0, new[] { "Yoqilgan", "O'chirilgan" }, GameSettings.SoundOn ? 0 : 1, i => GameSettings.SoundOn = i == 0);
        Slide("Musiqa", 1, GameSettings.Music, v => GameSettings.Music = v);
        Slide("Effektlar (o'q, portlash)", 2, GameSettings.Effects, v => GameSettings.Effects = v);
        Slide("Tabiat (shamol, yomg'ir)", 3, GameSettings.Nature, v => GameSettings.Nature = v);
    }

    void FillGraphics()
    {
        Row("Sifat", 0, new[] { "Past", "O'rta", "Yuqori" }, GameSettings.Quality, i => GameSettings.Quality = i);
        // faqat telefon ekrani ko'tara oladiganlari chiqadi
        var rates = new System.Collections.Generic.List<int> { 30, 60 };
        foreach (int hz in new[] { 90, 120 }) if (GameSettings.MaxRate >= hz - 1) rates.Add(hz);
        Row("Kadr tezligi", 1, rates.ConvertAll(hz => hz.ToString()).ToArray(), Mathf.Max(0, rates.IndexOf(GameSettings.Fps)), i => GameSettings.Fps = rates[i]);
        Row("Ekran titrashi", 2, new[] { "Yoqilgan", "O'chirilgan" }, GameSettings.Shake ? 0 : 1, i => GameSettings.Shake = i == 0);
        Row("Ekran o'chmasin", 3, new[] { "Ha", "Yo'q" }, GameSettings.KeepAwake ? 0 : 1, i => GameSettings.KeepAwake = i == 0);
        Note("Past sifat va 30 kadr batareyani tejaydi. Telefon qizisa, shularni tanlang.");
    }

    void FillLanguage()
    {
        // tarjimasi tayyor bo'lgan til uchun ready = true qilinadi
        string[] codes = { "uz", "ru", "en" };
        string[] names = { "O'zbekcha", "Русский", "English" };
        bool[] ready = { true, false, false };
        for (int i = 0; i < codes.Length; i++)
        {
            string code = codes[i];
            float y = 1f - i * 0.23f;
            UnityAction act = null;
            if (ready[i]) act = () => { GameSettings.Language = code; Fill(); };
            var b = PlateUi.Button(body, names[i], act, 42);
            UiKit.Place(b.rectTransform, new Vector2(0f, y - 0.2f), new Vector2(0.5f, y), Vector2.zero, Vector2.zero);
            b.color = !ready[i] ? PlateUi.Dim : GameSettings.Language == code ? PlateUi.Chosen : Color.white;
            b.GetComponent<Button>().interactable = ready[i];
            var t = Label(!ready[i] ? "Tez orada" : GameSettings.Language == code ? "Tanlangan" : "", 34, new Vector2(0.55f, y - 0.2f), new Vector2(1f, y));
            t.color = ready[i] ? PlateUi.Accent : PlateUi.Faded;
        }
    }

    void FillAccount()
    {
        if (accountPage) { FillGoogle(); return; }
        // ism
        Label("O'yinchi ismi", 38, new Vector2(0f, 0.82f), new Vector2(0.4f, 1f)).fontStyle = FontStyle.Bold;
        var box = UiKit.NewImage("Name", body, new Color(1f, 1f, 1f, 0.35f), null);
        UiKit.Place(box.rectTransform, new Vector2(0.42f, 0.84f), new Vector2(1f, 0.98f), Vector2.zero, Vector2.zero);
        var line = UiKit.NewImage("Line", box.transform, PlateUi.Accent, null);
        line.raycastTarget = false;
        UiKit.Place(line.rectTransform, Vector2.zero, new Vector2(1f, 0f), Vector2.zero, new Vector2(0f, 4f));
        var txt = UiKit.NewText("Text", box.transform, 38, TextAnchor.MiddleLeft);
        UiKit.Place(txt.rectTransform, Vector2.zero, Vector2.one, new Vector2(16f, 4f), new Vector2(-16f, -2f));
        txt.color = PlateUi.Ink;
        txt.supportRichText = false;
        var input = box.gameObject.AddComponent<InputField>();
        input.textComponent = txt;
        input.targetGraphic = box;
        input.characterLimit = 16;
        nameInput = input;
        input.text = GameSettings.PlayerName;
        input.onEndEdit.AddListener(s => { GameSettings.PlayerName = s; input.text = GameSettings.PlayerName; });

        // raqam
        Label("ID raqam", 38, new Vector2(0f, 0.63f), new Vector2(0.4f, 0.8f)).fontStyle = FontStyle.Bold;
        Label(GameSettings.PlayerId, 38, new Vector2(0.42f, 0.63f), new Vector2(0.72f, 0.8f));
        Text copyText = null;
        var copy = PlateUi.Button(body, "Nusxalash", () =>
        {
            GUIUtility.systemCopyBuffer = GameSettings.PlayerId;
            if (copyText != null) copyText.text = "Olindi";
        }, 30);
        copyText = copy.GetComponentInChildren<Text>();
        UiKit.Place(copy.rectTransform, new Vector2(0.73f, 0.64f), new Vector2(1f, 0.79f), Vector2.zero, Vector2.zero);

        // Google
        Label("Google akkaunt", 38, new Vector2(0f, 0.43f), new Vector2(0.4f, 0.61f)).fontStyle = FontStyle.Bold;
        bool inGoogle = CloudSave.SignedIn;
        var g = PlateUi.Button(body, inGoogle ? "Akkaunt sozlamasi" : "Google orqali kirish", () =>
        {
            if (CloudSave.SignedIn) { accountPage = true; Fill(); }
            else if (CloudSave.Instance != null) CloudSave.Instance.SignIn();
        }, 34);
        UiKit.Place(g.rectTransform, new Vector2(0.42f, 0.45f), new Vector2(0.72f, 0.61f), Vector2.zero, Vector2.zero);
        g.GetComponent<Button>().interactable = inGoogle || !CloudSave.Busy;
        var gs = Label(CloudSave.Status.Length > 0 ? CloudSave.Status : inGoogle ? CloudSave.Email : "Kirsangiz, o'yin bulutda ham saqlanadi", 26, new Vector2(0.735f, 0.43f), new Vector2(1f, 0.62f));
        gs.color = PlateUi.Faded;

        // saqlangan o'yin
        Label("Saqlangan o'yin", 38, new Vector2(0f, 0.22f), new Vector2(0.4f, 0.4f)).fontStyle = FontStyle.Bold;
        string info = SaveInfo();
        Label(info ?? "Yo'q", 32, new Vector2(0.42f, 0.22f), new Vector2(1f, 0.4f));
        if (info == null) return;
        if (SceneManager.GetActiveScene().name != MenuScene)
        {
            Note("Saqlangan o'yinni faqat bosh menyudagi sozlamalardan o'chirish mumkin.");
            return;
        }
        if (!askDelete)
        {
            var d = PlateUi.Button(body, "O'yinni o'chirish", () => { askDelete = true; Fill(); }, 34);
            UiKit.Place(d.rectTransform, new Vector2(0.42f, 0f), new Vector2(0.8f, 0.18f), Vector2.zero, Vector2.zero);
            return;
        }
        var q = Label("Butunlay o'chadi. Ishonchingiz komilmi?", 34, new Vector2(0f, 0f), new Vector2(0.52f, 0.18f));
        q.color = PlateUi.Accent;
        var yes = PlateUi.Button(body, "O'chirish", () => { DeleteSave(); askDelete = false; Fill(); }, 32);
        UiKit.Place(yes.rectTransform, new Vector2(0.53f, 0f), new Vector2(0.76f, 0.18f), Vector2.zero, Vector2.zero);
        var no = PlateUi.Button(body, "Bekor", () => { askDelete = false; Fill(); }, 32);
        UiKit.Place(no.rectTransform, new Vector2(0.77f, 0f), new Vector2(1f, 0.18f), Vector2.zero, Vector2.zero);
    }

    // Google akkaunt sahifasi
    void FillGoogle()
    {
        if (!CloudSave.SignedIn) { accountPage = askAccount = false; FillAccount(); return; }
        var cloud = CloudSave.Instance;
        Label("Google akkaunt", 38, new Vector2(0f, 0.82f), new Vector2(0.4f, 1f)).fontStyle = FontStyle.Bold;
        Label(CloudSave.Email, 36, new Vector2(0.42f, 0.82f), new Vector2(1f, 1f));
        Label("Bulut", 38, new Vector2(0f, 0.63f), new Vector2(0.4f, 0.8f)).fontStyle = FontStyle.Bold;
        Label(CloudSave.Status, 32, new Vector2(0.42f, 0.63f), new Vector2(1f, 0.8f)).color = PlateUi.Accent;

        if (askAccount)
        {
            Label("Akkaunt va bulutdagi o'yin butunlay o'chadi. Telefondagi o'yin qoladi. Tasdiqlash uchun Google orqali yana bir marta kirish so'raladi.",
                  32, new Vector2(0f, 0.3f), new Vector2(1f, 0.58f));
            var yes = PlateUi.Button(body, "Ha, o'chirish", () => { askAccount = false; cloud.DeleteAccount(); Fill(); }, 32);
            UiKit.Place(yes.rectTransform, new Vector2(0f, 0.06f), new Vector2(0.48f, 0.24f), Vector2.zero, Vector2.zero);
            var no = PlateUi.Button(body, "Bekor", () => { askAccount = false; Fill(); }, 32);
            UiKit.Place(no.rectTransform, new Vector2(0.52f, 0.06f), new Vector2(1f, 0.24f), Vector2.zero, Vector2.zero);
            return;
        }
        bool free = !CloudSave.Busy;
        Cell("Hozir saqlash", 0f, 0.4f, free, CloudSave.Flush);
        Cell("Akkauntdan chiqish", 0.52f, 0.4f, free, () => { cloud.SignOut(); accountPage = false; Fill(); });
        Cell("Akkauntni o'chirish", 0f, 0.18f, free, () => { askAccount = true; Fill(); });
        Cell("Orqaga", 0.52f, 0.18f, true, () => { accountPage = false; Fill(); });
    }

    void Cell(string label, float x, float y, bool on, UnityAction act)
    {
        var b = PlateUi.Button(body, label, act, 32);
        UiKit.Place(b.rectTransform, new Vector2(x, y), new Vector2(x + 0.48f, y + 0.18f), Vector2.zero, Vector2.zero);
        b.GetComponent<Button>().interactable = on;
        if (!on) b.color = PlateUi.Dim;
    }

    void FillContacts()
    {
        Contact("Telegram", "Yangiliklar, e'lonlar va savol-javob", GameSettings.TelegramUrl, 0.98f);
        Contact("YouTube", "Videolar va yangilanishlar sharhi", GameSettings.YouTubeUrl, 0.66f);
        Note("Kanallarimizga qo'shiling: o'yindagi yangiliklarni birinchi bo'lib bilasiz.\nO'yin versiyasi: " + Application.version);
    }

    void Contact(string name, string about, string url, float top)
    {
        bool ready = !string.IsNullOrEmpty(url);
        UnityAction act = null;
        if (ready) act = () => Application.OpenURL(url);
        var b = PlateUi.Button(body, name, act, 44);
        UiKit.Place(b.rectTransform, new Vector2(0f, top - 0.24f), new Vector2(0.42f, top), Vector2.zero, Vector2.zero);
        b.GetComponent<Button>().interactable = ready;
        if (!ready) b.color = PlateUi.Dim;
        Label(about, 34, new Vector2(0.46f, top - 0.14f), new Vector2(1f, top));
        var s = Label(ready ? "Ochish uchun bosing" : "Tez orada", 28, new Vector2(0.46f, top - 0.24f), new Vector2(1f, top - 0.13f));
        s.color = ready ? PlateUi.Accent : PlateUi.Faded;
    }

    // ---------- saqlash fayli ----------
    static string SavePath { get { return Path.Combine(Application.persistentDataPath, "save.json"); } }

    static string SaveInfo()
    {
        try
        {
            if (!File.Exists(SavePath)) return null;
            var d = JsonUtility.FromJson<SaveData>(File.ReadAllText(SavePath));
            return d == null ? "Fayl buzilgan" : d.level + "-daraja, " + (Mathf.FloorToInt(d.days) + 1) + "-kun. Saqlangan: " + d.savedAt;
        }
        catch (Exception e) { Debug.LogWarning("Saqlash faylini o'qib bo'lmadi: " + e.Message); return "Fayl buzilgan"; }
    }

    static void DeleteSave()
    {
        CloudSave.NoteDeleted();
        try { if (File.Exists(SavePath)) File.Delete(SavePath); }
        catch (Exception e) { Debug.LogWarning("Saqlashni o'chirib bo'lmadi: " + e.Message); }
    }

    // ---------- qatorlar ----------
    Text Label(string s, int size, Vector2 aMin, Vector2 aMax)
    {
        var t = UiKit.NewText("Label", body, size, TextAnchor.MiddleLeft);
        UiKit.Place(t.rectTransform, aMin, aMax, Vector2.zero, Vector2.zero);
        t.text = s;
        t.color = PlateUi.Ink;
        t.resizeTextForBestFit = true;
        t.resizeTextMinSize = 16;
        t.resizeTextMaxSize = size;
        return t;
    }

    void Note(string s)
    {
        var t = Label(s, 28, Vector2.zero, new Vector2(1f, 0.14f));
        t.color = PlateUi.Faded;
    }

    static float Top(int row) { return 1f - row * 0.21f; }

    void Row(string label, int row, string[] names, int cur, Action<int> set)
    {
        float top = Top(row), low = top - 0.18f;
        Label(label, 38, new Vector2(0f, low), new Vector2(0.38f, top)).fontStyle = FontStyle.Bold;
        float w = 0.61f / names.Length;
        for (int i = 0; i < names.Length; i++)
        {
            int id = i;
            var b = PlateUi.Button(body, names[i], () => { set(id); Fill(); }, 32);
            float x = 0.39f + i * w;
            UiKit.Place(b.rectTransform, new Vector2(x, low), new Vector2(x + w - 0.01f, top), Vector2.zero, Vector2.zero);
            b.color = i == cur ? PlateUi.Chosen : PlateUi.Dim;
        }
    }

    void Slide(string label, int row, float value, Action<float> set)
    {
        float top = Top(row) - 0.02f, low = top - 0.18f;
        Label(label, 36, new Vector2(0f, low), new Vector2(0.38f, top)).fontStyle = FontStyle.Bold;
        var pct = Label(Mathf.RoundToInt(value * 100f) + "%", 34, new Vector2(0.9f, low), new Vector2(1f, top));
        pct.alignment = TextAnchor.MiddleRight;

        // bosish qulay bo'lishi uchun ko'rinmas keng maydon
        var hit = UiKit.NewImage("Slider", body, Color.clear, null);
        UiKit.Place(hit.rectTransform, new Vector2(0.4f, low), new Vector2(0.88f, top), Vector2.zero, Vector2.zero);
        var rail = UiKit.NewImage("Rail", hit.transform, new Color(0.25f, 0.17f, 0.1f, 0.9f), null);
        rail.raycastTarget = false;
        UiKit.Place(rail.rectTransform, new Vector2(0f, 0.5f), new Vector2(1f, 0.5f), new Vector2(0f, -9f), new Vector2(0f, 9f));
        var fill = UiKit.NewImage("Fill", rail.transform, new Color(0.85f, 0.42f, 0.13f, 1f), null);
        fill.raycastTarget = false;
        UiKit.Place(fill.rectTransform, Vector2.zero, Vector2.one, new Vector2(3f, 3f), new Vector2(-3f, -3f));
        var knob = UiKit.NewImage("Knob", hit.transform, new Color(0.35f, 0.2f, 0.1f, 1f), UiKit.Circle);
        knob.raycastTarget = false;
        UiKit.PlaceFixed(knob.rectTransform, new Vector2(0f, 0.5f), Vector2.zero, new Vector2(46f, 46f));
        var core = UiKit.NewImage("Core", knob.transform, new Color(0.95f, 0.75f, 0.4f, 1f), UiKit.Circle);
        core.raycastTarget = false;
        UiKit.Place(core.rectTransform, Vector2.zero, Vector2.one, new Vector2(11f, 11f), new Vector2(-11f, -11f));

        var s = hit.gameObject.AddComponent<Slider>();
        s.transition = Selectable.Transition.None;
        s.fillRect = fill.rectTransform;
        s.minValue = 0f;
        s.maxValue = 1f;
        s.value = value;
        UnityAction<float> place = v =>
        {
            knob.rectTransform.anchorMin = knob.rectTransform.anchorMax = new Vector2(v, 0.5f);
            pct.text = Mathf.RoundToInt(v * 100f) + "%";
        };
        place(value);
        s.onValueChanged.AddListener(v => { place(v); set(v); });
    }
}

// Yangi uslubdagi oynalar uchun umumiy qismlar
public static class PlateUi
{
    public static readonly Color Ink = new Color(0.20f, 0.12f, 0.06f, 1f);
    public static readonly Color Accent = new Color(0.60f, 0.22f, 0.06f, 1f);
    public static readonly Color Faded = new Color(0.36f, 0.26f, 0.16f, 0.95f);
    public static readonly Color Chosen = new Color(1f, 0.82f, 0.48f, 1f);     // tanlangan tugma
    public static readonly Color Dim = new Color(0.74f, 0.74f, 0.74f, 1f);

    // balandlik doim 1080 birlik
    public static void Scale(Canvas canvas)
    {
        var sc = canvas.GetComponent<CanvasScaler>();
        sc.referenceResolution = new Vector2(1920f, 1080f);
        sc.matchWidthOrHeight = 1f;
        Canvas.ForceUpdateCanvases();
    }

    // Resources/Menu dagi rasm
    public static Sprite Picture(string name)
    {
        var tex = Resources.Load<Texture2D>("Menu/" + name);
        if (tex == null) { Debug.LogError("Rasm topilmadi: Assets/Resources/Menu/" + name); return null; }
        return Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
    }

    // rasm piksellari (tepadan) bo'yicha joy
    public static void Area(RectTransform rt, float x, float y, float w, float h, float pw, float ph)
    {
        UiKit.Place(rt, new Vector2(x / pw, 1f - (y + h) / ph), new Vector2((x + w) / pw, 1f - y / ph), Vector2.zero, Vector2.zero);
    }

    // och tugma: faqat bosilganda yashil
    public static Image Button(Transform parent, string label, UnityAction act, int size)
    {
        var light = IconDatabase.Load("Icons/ui_btn_light");
        var green = IconDatabase.Load("Icons/ui_btn_green");
        Image img;
        var t = UiKit.MakeButton(parent, label, act, size, out img);
        img.sprite = light;
        img.color = light != null ? Color.white : UiKit.ButtonColor;
        if (green != null)
        {
            var b = img.GetComponent<Button>();
            b.transition = Selectable.Transition.SpriteSwap;
            var st = b.spriteState;
            st.pressedSprite = green;
            b.spriteState = st;
        }
        t.color = light != null ? Ink : UiKit.TextColor;
        t.fontStyle = FontStyle.Bold;
        t.resizeTextForBestFit = true;
        t.resizeTextMinSize = 14;
        t.resizeTextMaxSize = size;
        UiKit.Place(t.rectTransform, new Vector2(0.08f, 0.14f), new Vector2(0.92f, 0.86f), Vector2.zero, Vector2.zero);
        return img;
    }
}
