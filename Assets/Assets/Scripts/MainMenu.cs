using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Bosh menyu (MainMenu sahnasi). Chapda tugmalar, o'ngda gulxan yonidagi sahna.
// Davom etish / Yangi o'yin: odam turib, qurol va sumkasini olib shaharga ketadi, keyin xarita yuklanadi.
// Chiqish: odam sumkasini boshiga qo'yib yotadi, ekran qorayadi, o'yin yopiladi.
// Rasmlar: Assets/Resources/Menu. Sahna koordinatalari menu_scene rasmining piksellarida (1344x756, tepadan).
public class MainMenu : MonoBehaviour
{
    public string gameScene = "MainMap";
    public string gameTitle = "A.R.E.C Survival";

    [Header("Harakat vaqti (soniya)")]
    public float goSeconds = 9.6f;      // shuncha vaqtdan keyin ko'z yumiladi
    public float restSeconds = 5.4f;    // shuncha vaqtdan keyin ekran qorayadi

    const float PicW = 1344f, PicH = 756f, ManScale = 1.27f, RestScale = 1.09f;
    static readonly Color Ink = new Color(0.20f, 0.12f, 0.06f, 1f);

    // turish holatlari: boshlanish vaqti va oyoq joyi
    static readonly float[] UpTime = { 0.45f, 1.0f, 1.4f, 1.85f, 2.45f, 3.05f, 3.6f, 4.05f };
    static readonly Vector2[] UpPos =
    {
        new Vector2(665, 690), new Vector2(690, 690), new Vector2(700, 690), new Vector2(705, 690),
        new Vector2(700, 702), new Vector2(712, 690), new Vector2(712, 690), new Vector2(714, 702)
    };
    const float WalkStart = 4.4f;
    // yurish yo'li: x — sahnadagi joy, y — oyoq balandligi (uzoqlashgan sari kichrayadi)
    static readonly Vector2[] Road =
    {
        new Vector2(737, 702), new Vector2(729, 650), new Vector2(720, 600), new Vector2(722, 520), new Vector2(745, 470),
        new Vector2(800, 445), new Vector2(880, 425), new Vector2(930, 405), new Vector2(890, 385), new Vector2(860, 372)
    };
    static readonly float[] RestTime = { 0.3f, 1.5f, 2.6f, 3.6f };
    static readonly Vector2[] RestPos = { new Vector2(331, 715), new Vector2(185, 718), new Vector2(165, 735), new Vector2(165, 738) };

    RectTransform canvasRt, column, area, stage;
    CanvasGroup columnGroup;
    Image sceneImg, bagImg, rifleImg, fireImg, shadowImg, glowImg, manA, manB, fadeImg;
    Sprite[] upSp, walkSp, restSp, fireSp;
    Sprite soft, btnLight, btnGreen;
    GameObject continueBtn, skipBtn;
    float hide;             // 0 — menyu ko'rinadi, 1 — sahna to'liq ekranda
    bool busy, skip;

    // ---------- saqlash fayli ----------
    static string SavePath { get { return Path.Combine(Application.persistentDataPath, "save.json"); } }
    static bool HasSave { get { return File.Exists(SavePath); } }

    static SaveData ReadSave()
    {
        try { return HasSave ? JsonUtility.FromJson<SaveData>(File.ReadAllText(SavePath)) : null; }
        catch (Exception e) { Debug.LogWarning("Saqlash faylini o'qib bo'lmadi: " + e.Message); return null; }
    }

    // ---------- sozlamalar ----------
    static int Fps { get { return PlayerPrefs.GetInt("set_fps", 30); } set { PlayerPrefs.SetInt("set_fps", value); } }
    static bool KeepAwake { get { return PlayerPrefs.GetInt("set_awake", 0) == 1; } set { PlayerPrefs.SetInt("set_awake", value ? 1 : 0); } }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void ApplySettings()
    {
        Application.targetFrameRate = Fps;
        Screen.sleepTimeout = KeepAwake ? SleepTimeout.NeverSleep : SleepTimeout.SystemSetting;
    }

    // ---------- qurish ----------
    void Start()
    {
        Time.timeScale = 1f;
        if (FindFirstObjectByType<EventSystem>() == null)
            new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));

        var canvas = UiKit.MakeCanvas("MainMenuUI", 0);
        var sc = canvas.GetComponent<CanvasScaler>();
        sc.referenceResolution = new Vector2(1920f, 1080f);
        sc.matchWidthOrHeight = 1f;     // balandlik doim 1080
        canvasRt = (RectTransform)canvas.transform;

        var black = UiKit.NewImage("Black", canvasRt, Color.black, null);
        Fill(black.rectTransform);

        btnLight = IconDatabase.Load("Icons/ui_btn_light");
        btnGreen = IconDatabase.Load("Icons/ui_btn_green");
        soft = MakeSoft();
        upSp = Cut("menu_up", 4, 2);
        walkSp = Cut("menu_walk", 8, 2);
        restSp = Cut("menu_rest", 2, 2);
        fireSp = Cut("menu_fire", 4, 4);

        BuildScene();
        BuildColumn();

        skipBtn = Tap("Skip", canvasRt, () => skip = true).gameObject;
        Fill((RectTransform)skipBtn.transform);
        skipBtn.SetActive(false);

        fadeImg = UiKit.NewImage("Fade", canvasRt, Color.black, null);
        Fill(fadeImg.rectTransform);
        fadeImg.raycastTarget = false;
        Layout();
        StartCoroutine(FadeIn());
    }

    IEnumerator FadeIn()
    {
        for (float t = 0f; t < 0.8f; t += Time.unscaledDeltaTime)
        {
            fadeImg.color = new Color(0f, 0f, 0f, 1f - t / 0.8f);
            yield return null;
        }
        fadeImg.color = Color.clear;
    }

    void BuildScene()
    {
        area = UiKit.NewRect("Scene", canvasRt);
        area.gameObject.AddComponent<RectMask2D>();
        stage = UiKit.NewRect("Stage", area);
        stage.sizeDelta = new Vector2(PicW, PicH);

        Full("menu_bg");
        sceneImg = Full("menu_scene");
        rifleImg = Part("menu_rifle", 460, 475, 180, 250);
        bagImg = Part("menu_bag", 570, 560, 160, 160);
        shadowImg = Piece("Shadow", soft);
        shadowImg.color = new Color(0f, 0f, 0f, 0.4f);
        manA = Piece("ManA", null);
        manB = Piece("ManB", null);
        fireImg = Part("menu_fire", 745, 405, 235, 205);
        glowImg = Piece("Glow", soft);
        Put(glowImg, soft, new Vector2(0.5f, 0.5f), 865, 540, 1f);
        glowImg.rectTransform.sizeDelta = new Vector2(620, 340);

        rifleImg.enabled = bagImg.enabled = shadowImg.enabled = manA.enabled = manB.enabled = false;

        for (int i = 0; i < 12; i++) StartCoroutine(Spark(i * 0.23f));
        for (int i = 0; i < 5; i++) StartCoroutine(Smoke(1100, 262, i * 1.6f));
        for (int i = 0; i < 4; i++) StartCoroutine(Smoke(1160, 290, i * 2.1f + 0.7f));
    }

    void BuildColumn()
    {
        var panel = UiKit.NewImage("Column", canvasRt, Color.white, Whole("menu_panel"));
        column = panel.rectTransform;
        columnGroup = panel.gameObject.AddComponent<CanvasGroup>();

        var title = UiKit.NewText("Title", column, 52, TextAnchor.MiddleCenter);
        Area(title.rectTransform, 90, 72, 316, 57, 496, 842);
        title.text = gameTitle;
        title.color = Ink;
        title.fontStyle = FontStyle.Bold;
        title.resizeTextForBestFit = true;
        title.resizeTextMinSize = 20;
        title.resizeTextMaxSize = 60;

        var box = UiKit.NewRect("Buttons", column);
        Area(box, 80, 140, 336, 630, 496, 842);
        var lay = box.gameObject.AddComponent<VerticalLayoutGroup>();
        lay.childAlignment = TextAnchor.MiddleCenter;
        lay.childControlWidth = lay.childControlHeight = true;
        lay.childForceExpandWidth = true;
        lay.childForceExpandHeight = false;
        lay.spacing = 18f;

        continueBtn = MenuButton(box, "Davom etish", () => StartGame(false));
        MenuButton(box, "Yangi o'yin", () => { if (HasSave) OpenConfirm(); else StartGame(true); });
        MenuButton(box, "Sozlamalar", OpenSettings);
        MenuButton(box, "Yutuqlar", OpenAwards);
        MenuButton(box, "Chiqish", () => { if (!busy) StartCoroutine(ExitRun()); });
        continueBtn.SetActive(HasSave);

        var ver = UiKit.NewText("Version", canvasRt, 26, TextAnchor.LowerRight);
        UiKit.Place(ver.rectTransform, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-320f, 14f), new Vector2(-24f, 60f));
        ver.text = "v" + Application.version;
        ver.color = new Color(1f, 0.95f, 0.85f, 0.6f);
    }

    GameObject MenuButton(Transform parent, string label, UnityEngine.Events.UnityAction act)
    {
        var img = PlateButton(parent, label, act, 44);
        var le = img.gameObject.AddComponent<LayoutElement>();
        le.preferredHeight = 118f;
        return img.gameObject;
    }

    Image PlateButton(Transform parent, string label, UnityEngine.Events.UnityAction act, int size)
    {
        Image img;
        var t = UiKit.MakeButton(parent, label, act, size, out img);
        img.sprite = btnLight;
        img.color = btnLight != null ? Color.white : UiKit.ButtonColor;
        if (btnGreen != null)
        {
            var b = img.GetComponent<Button>();
            b.transition = Selectable.Transition.SpriteSwap;
            var st = b.spriteState;
            st.pressedSprite = btnGreen;
            b.spriteState = st;
        }
        t.color = btnLight != null ? Ink : UiKit.TextColor;
        t.fontStyle = FontStyle.Bold;
        t.resizeTextForBestFit = true;
        t.resizeTextMinSize = 16;
        t.resizeTextMaxSize = size;
        UiKit.Place(t.rectTransform, new Vector2(0.09f, 0.14f), new Vector2(0.91f, 0.86f), Vector2.zero, Vector2.zero);
        return img;
    }

    // ---------- joylash ----------
    void Layout()
    {
        float w = canvasRt.rect.width, h = canvasRt.rect.height;
        float colW = Mathf.Min(620f, w * 0.29f);
        float k = Mathf.SmoothStep(0f, 1f, hide);
        UiKit.Place(column, Vector2.zero, new Vector2(0f, 1f), new Vector2(-colW * k, 0f), new Vector2(colW - colW * k, 0f));
        UiKit.Place(area, Vector2.zero, Vector2.one, new Vector2((colW - 4f) * (1f - k), 0f), Vector2.zero);

        float aw = w - (colW - 4f) * (1f - k);
        float s = Mathf.Max(aw / PicW, h / PicH);
        stage.anchorMin = stage.anchorMax = stage.pivot = new Vector2(0.5f, 0f);    // pastki chet doim ko'rinadi
        stage.localScale = new Vector3(s, s, 1f);
        // odam va shahar markazga yaqin tursin
        float shift = Mathf.Clamp((PicW * 0.5f - 715f) * s, -(PicW * s - aw) * 0.5f, (PicW * s - aw) * 0.5f);
        stage.anchoredPosition = new Vector2(shift, 0f);
    }

    void Update()
    {
        Layout();
        fireImg.sprite = fireSp[(int)(Time.time * 11f) % fireSp.Length];
        float g = 0.13f + 0.03f * Mathf.Sin(Time.time * 7f) + 0.03f * Mathf.PerlinNoise(Time.time * 4f, 0f);
        glowImg.color = new Color(1f, 0.55f, 0.18f, g);
        if (Input.GetKeyDown(KeyCode.Escape) && popup != null) ClosePopup();
    }

    static void Fill(RectTransform rt) { UiKit.Place(rt, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero); }

    // rasm piksellari (tepadan) bo'yicha joy
    static void Area(RectTransform rt, float x, float y, float w, float h, float pw, float ph)
    {
        UiKit.Place(rt, new Vector2(x / pw, 1f - (y + h) / ph), new Vector2((x + w) / pw, 1f - y / ph), Vector2.zero, Vector2.zero);
    }

    Image Full(string pic)
    {
        var img = UiKit.NewImage(pic, stage, Color.white, Whole(pic));
        img.raycastTarget = false;
        Fill(img.rectTransform);
        return img;
    }

    Image Part(string pic, float x, float y, float w, float h)
    {
        var img = UiKit.NewImage(pic, stage, Color.white, pic == "menu_fire" ? fireSp[0] : Whole(pic));
        img.raycastTarget = false;
        Area(img.rectTransform, x, y, w, h, PicW, PicH);
        return img;
    }

    Image Piece(string n, Sprite sp)
    {
        var img = UiKit.NewImage(n, stage, Color.white, sp);
        img.raycastTarget = false;
        return img;
    }

    // rasmni sahnaning (x, y) nuqtasiga qo'yadi; pivot — rasmdagi tayanch nuqta (0..1, pastdan)
    static void Put(Image img, Sprite sp, Vector2 pivot, float x, float y, float s)
    {
        img.enabled = true;
        img.sprite = sp;
        var rt = img.rectTransform;
        rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
        rt.pivot = pivot;
        if (sp != null) rt.sizeDelta = new Vector2(sp.rect.width, sp.rect.height);
        rt.anchoredPosition = new Vector2(x, -y);
        rt.localScale = new Vector3(s, s, 1f);
    }

    static Sprite Whole(string pic)
    {
        var a = Cut(pic, 1, 1);
        return a.Length > 0 ? a[0] : null;
    }

    static Sprite[] Cut(string pic, int cols, int rows)
    {
        var res = new Sprite[cols * rows];
        var tex = Resources.Load<Texture2D>("Menu/" + pic);
        if (tex == null) { Debug.LogError("Rasm topilmadi: Assets/Resources/Menu/" + pic); return res; }
        float w = tex.width / (float)cols, h = tex.height / (float)rows;
        for (int i = 0; i < res.Length; i++)
            res[i] = Sprite.Create(tex, new Rect(i % cols * w, tex.height - (i / cols + 1) * h, w, h), new Vector2(0.5f, 0.5f), 100f,
                                   0, SpriteMeshType.FullRect);
        return res;
    }

    static Sprite MakeSoft()
    {
        const int n = 64;
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                float a = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a * a * (3f - 2f * a)));
            }
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f);
    }

    // ---------- uchqun va tutun ----------
    IEnumerator Spark(float delay)
    {
        var img = Piece("Spark", UiKit.Circle);
        img.enabled = false;
        yield return new WaitForSeconds(delay);
        while (true)
        {
            float life = UnityEngine.Random.Range(1.2f, 2.6f), x = 868f + UnityEngine.Random.Range(-28f, 28f);
            float up = UnityEngine.Random.Range(110f, 230f), sway = UnityEngine.Random.Range(8f, 26f), ph = UnityEngine.Random.value * 6f;
            float size = UnityEngine.Random.Range(2.2f, 4.2f);
            for (float t = 0f; t < life; t += Time.deltaTime)
            {
                float k = t / life;
                Put(img, UiKit.Circle, new Vector2(0.5f, 0.5f), x + Mathf.Sin(ph + k * 7f) * sway * k + 14f * k, 505f - up * k, 1f);
                img.rectTransform.sizeDelta = Vector2.one * size * (1f - 0.6f * k);
                img.color = new Color(1f, Mathf.Lerp(0.85f, 0.4f, k), 0.2f, (1f - k) * Mathf.Clamp01(k * 8f));
                yield return null;
            }
            img.enabled = false;
            yield return new WaitForSeconds(UnityEngine.Random.Range(0f, 0.9f));
        }
    }

    IEnumerator Smoke(float x, float y, float delay)
    {
        var img = Piece("Smoke", soft);
        img.transform.SetSiblingIndex(sceneImg.transform.GetSiblingIndex() + 1);
        img.enabled = false;
        yield return new WaitForSeconds(delay);
        while (true)
        {
            float life = 8f, wob = UnityEngine.Random.Range(-8f, 8f);
            for (float t = 0f; t < life; t += Time.deltaTime)
            {
                float k = t / life;
                Put(img, soft, new Vector2(0.5f, 0.5f), x + 70f * k + wob * Mathf.Sin(k * 5f), y - 95f * k, 1f);
                img.rectTransform.sizeDelta = new Vector2(24f + 80f * k, 20f + 60f * k);
                img.color = new Color(0.32f, 0.27f, 0.30f, 0.30f * Mathf.Sin(Mathf.PI * Mathf.Sqrt(k)));
                yield return null;
            }
        }
    }

    // ---------- harakatlar ----------
    static float Ease(float k) { k = Mathf.Clamp01(k); return k * k * (3f - 2f * k); }

    // eski holat ustiga yangisi chiqadi, keyin eskisi so'nadi
    static void Blend(Image old, Image cur, float r)
    {
        cur.color = new Color(1f, 1f, 1f, Ease(r / 0.6f));
        old.color = new Color(1f, 1f, 1f, 1f - Ease((r - 0.5f) / 0.5f));
        old.enabled = r < 1f;
    }

    void Shadow(float x, float y, float w, float h, float a)
    {
        Put(shadowImg, soft, new Vector2(0.5f, 0.5f), x, y, 1f);
        shadowImg.rectTransform.sizeDelta = new Vector2(w, h);
        shadowImg.color = new Color(0f, 0f, 0f, a);
    }

    void PoseUp(Image img, int i) { Put(img, upSp[i], new Vector2(170f / 340f, 10f / 450f), UpPos[i].x, UpPos[i].y, ManScale); }
    void PoseRest(Image img, int i) { Put(img, restSp[i], new Vector2(10f / 600f, 10f / 390f), RestPos[i].x, RestPos[i].y, RestScale); }

    static int Index(float[] times, float t)
    {
        int i = -1;
        while (i + 1 < times.Length && times[i + 1] <= t) i++;
        return i;
    }

    static float RoadX(float y)
    {
        for (int i = 0; i + 1 < Road.Length; i++)
            if (y >= Road[i + 1].y)
                return Mathf.Lerp(Road[i + 1].x, Road[i].x, Mathf.InverseLerp(Road[i + 1].y, Road[i].y, y));
        return Road[Road.Length - 1].x;
    }

    void GoFrame(float t)
    {
        int i = Index(UpTime, t);
        if (i < 0) return;
        if (t < WalkStart)
        {
            float r = (t - UpTime[i]) / 0.13f;
            PoseUp(manA, i);
            bagImg.enabled = i < 4;
            if (i == 0)
            {
                manB.enabled = false;
                manA.color = new Color(1f, 1f, 1f, Ease(r));
                sceneImg.color = new Color(1f, 1f, 1f, 1f - Ease(r));
            }
            else
            {
                sceneImg.enabled = false;
                PoseUp(manB, i - 1);
                Blend(manB, manA, r);
                if (i == 4) bagImg.enabled = r < 0.6f;
            }
            Shadow(UpPos[i].x - 25f, UpPos[i].y - 8f, 260f, 44f, 0.4f * Ease(t - UpTime[0]));
            return;
        }

        // yurish: qadam bosib o'tilgan masofaga bog'langan, oyoq sirpanmaydi
        sceneImg.enabled = bagImg.enabled = false;
        float u = t - WalkStart;
        float dist = 0.47f * (u > 0.6f ? u - 0.3f : u * u / 1.2f);
        float d = 1f + dist;
        float y = 345f + 357f / d, s = ManScale / d, x = RoadX(y);
        int f = (int)Mathf.Repeat((0.3f + dist / 0.41f) * walkSp.Length, walkSp.Length) % walkSp.Length;
        Put(manA, walkSp[f], new Vector2(108f / 230f, 15f / 460f), x, y, s);
        PoseUp(manB, UpTime.Length - 1);
        Blend(manB, manA, u / 0.15f);
        Shadow(x + 4f * s, y - 6f * s, 230f * s, 38f * s, 0.4f);

        // gulxandan o'tgach, odam alanganing orqasida qoladi
        bool behind = y < 585f;
        int fireAt = fireImg.transform.GetSiblingIndex(), manAt = manA.transform.GetSiblingIndex();
        if (!behind && manAt < fireAt) { manB.transform.SetAsLastSibling(); manA.transform.SetAsLastSibling(); }
        if (behind && manAt > fireAt) { manA.transform.SetSiblingIndex(fireAt); }
    }

    void RestFrame(float t)
    {
        int i = Index(RestTime, t);
        if (i < 0) return;
        float r = (t - RestTime[i]) / 0.22f;
        rifleImg.enabled = true;
        PoseRest(manA, i);
        if (i == 0)
        {
            manA.color = new Color(1f, 1f, 1f, Ease(r));
            sceneImg.color = new Color(1f, 1f, 1f, 1f - Ease(r));
        }
        else
        {
            sceneImg.enabled = false;
            PoseRest(manB, i - 1);
            Blend(manB, manA, r);
        }
        if (i == RestTime.Length - 1)   // yotganda sekin nafas oladi
            manA.rectTransform.localScale = new Vector3(RestScale, RestScale * (1f + 0.008f * Mathf.Sin((t - RestTime[i]) * 2.6f)), 1f);
        float w = i == 0 ? 330f : i == 1 ? 480f : 600f;
        Shadow(RestPos[i].x + w * 0.5f, RestPos[i].y - 14f, w * 1.1f, 60f, 0.4f * Ease(t - RestTime[0]));
    }

    IEnumerator PlayScene(System.Action<float> frame, float length)
    {
        busy = true;
        skip = false;
        columnGroup.interactable = columnGroup.blocksRaycasts = false;
        // odam doim alanganing oldida boshlaydi
        manB.transform.SetAsLastSibling();
        manA.transform.SetAsLastSibling();
        skipBtn.SetActive(true);
        for (float t = 0f; t < length && !skip; t += Mathf.Min(Time.deltaTime, 0.05f))
        {
            hide = Mathf.Clamp01(t / 0.7f);
            columnGroup.alpha = 1f - hide;
            frame(t);
            yield return null;
        }
    }

    void StartGame(bool fresh)
    {
        if (busy) return;
        if (!Application.CanStreamedLevelBeLoaded(gameScene))
        {
            Debug.LogError(gameScene + " sahnasi Build Profiles ro'yxatida yo'q. Yuqoridan AREC > Bosh menyuni o'rnatish ni bosing.");
            return;
        }
        busy = true;
        StartCoroutine(GoRun(fresh));
    }

    IEnumerator GoRun(bool fresh)
    {
        ClosePopup();
        yield return PlayScene(GoFrame, goSeconds);
        if (fresh)
        {
            try { if (HasSave) File.Delete(SavePath); }
            catch (Exception e) { Debug.LogWarning("Eski saqlashni o'chirib bo'lmadi: " + e.Message); }
        }
        LoadingScreen.Open(gameScene, gameTitle);
        // shu payt odam yurishda davom etadi (ko'z yumilib bo'lguncha)
        if (!skip) for (float t = goSeconds; ; t += Time.deltaTime) { GoFrame(t); yield return null; }
    }

    IEnumerator ExitRun()
    {
        busy = true;
        ClosePopup();
        yield return PlayScene(RestFrame, restSeconds);
        fadeImg.transform.SetAsLastSibling();
        float len = skip ? 0.4f : 1.4f;
        for (float t = 0f; t < len; t += Time.deltaTime)
        {
            if (!skip) RestFrame(restSeconds + t);
            fadeImg.color = new Color(0f, 0f, 0f, Ease(t / len));
            yield return null;
        }
        fadeImg.color = Color.black;
        PlayerPrefs.Save();
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    // ---------- oynalar (ui_medal_window rasmi, 1280x800) ----------
    GameObject popup;

    void ClosePopup()
    {
        if (popup != null) Destroy(popup);
        popup = null;
    }

    // body — pergament qismi; leftLabel null bo'lsa, chap tugma bo'lmaydi
    RectTransform OpenPopup(string title, string leftLabel, UnityEngine.Events.UnityAction left, string rightLabel, UnityEngine.Events.UnityAction right)
    {
        ClosePopup();
        var back = UiKit.NewImage("Popup", canvasRt, new Color(0f, 0f, 0f, 0.6f), null);
        Fill(back.rectTransform);
        popup = back.gameObject;

        var sp = Resources.Load<Sprite>("Icons/ui/ui_medal_window");
        var win = UiKit.NewImage("Window", back.transform, sp != null ? Color.white : UiKit.PanelColor, sp);
        UiKit.PlaceFixed(win.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1408f, 880f));

        var t = UiKit.NewText("Title", win.transform, 48, TextAnchor.MiddleCenter);
        Area(t.rectTransform, 420, 66, 440, 74, 1280, 800);
        t.text = title;
        t.fontStyle = FontStyle.Bold;

        if (leftLabel != null) BottomButton(win.transform, 293, leftLabel, left);
        BottomButton(win.transform, 660, rightLabel, right);

        var body = UiKit.NewRect("Body", win.transform);
        Area(body, 190, 215, 900, 385, 1280, 800);
        return body;
    }

    void BottomButton(Transform win, float x, string label, UnityEngine.Events.UnityAction act)
    {
        var b = PlateButton(win, label, act, 38);
        Area(b.rectTransform, x, 632, 330, 92, 1280, 800);
    }

    Text Line(Transform parent, string s, int size, TextAnchor al, float yMin, float yMax)
    {
        var t = UiKit.NewText("Line", parent, size, al);
        UiKit.Place(t.rectTransform, new Vector2(0f, yMin), new Vector2(1f, yMax), Vector2.zero, Vector2.zero);
        t.text = s;
        t.color = Ink;
        return t;
    }

    void OpenConfirm()
    {
        var body = OpenPopup("Yangi o'yin", "Bekor qilish", ClosePopup, "Ha, boshlash", () => StartGame(true));
        var d = ReadSave();
        string info = d != null ? "Saqlangan o'yin: " + d.level + "-daraja, " + (Mathf.FloorToInt(d.days) + 1) + "-kun\n\n" : "";
        Line(body, info + "Yangi o'yin boshlansa, eski o'yin butunlay o'chadi.\nIshonchingiz komilmi?", 42, TextAnchor.MiddleCenter, 0f, 1f);
    }

    void OpenSettings()
    {
        var body = OpenPopup("Sozlamalar", null, null, "Yopish", () => { PlayerPrefs.Save(); ClosePopup(); });
        Option(body, "Kadr tezligi", 0.55f, new[] { "30", "60" }, Fps >= 60 ? 1 : 0, i => Fps = i == 1 ? 60 : 30);
        Option(body, "Ekran o'chmasin", 0.15f, new[] { "Yo'q", "Ha" }, KeepAwake ? 1 : 0, i => KeepAwake = i == 1);
    }

    void Option(RectTransform body, string label, float y, string[] names, int cur, System.Action<int> set)
    {
        var t = Line(body, label, 42, TextAnchor.MiddleLeft, y, y + 0.28f);
        t.rectTransform.anchorMax = new Vector2(0.45f, y + 0.28f);
        for (int i = 0; i < names.Length; i++)
        {
            int id = i;
            var b = PlateButton(body, names[i], () => { set(id); ApplySettings(); OpenSettings(); }, 38);
            float x = 0.48f + i * 0.26f;
            UiKit.Place(b.rectTransform, new Vector2(x, y), new Vector2(x + 0.25f, y + 0.28f), Vector2.zero, Vector2.zero);
            if (i == cur) b.color = new Color(1f, 0.85f, 0.55f, 1f);      // tanlangani sarg'ish
            else b.color = new Color(0.75f, 0.75f, 0.75f, 1f);
        }
    }

    void OpenAwards()
    {
        var body = OpenPopup("Yutuqlar", null, null, "Yopish", ClosePopup);
        var d = ReadSave();
        if (d == null)
        {
            Line(body, "Hozircha yutuqlar yo'q.\nO'yinni boshlang!", 42, TextAnchor.MiddleCenter, 0f, 1f);
            return;
        }
        Line(body, d.level + "-daraja      " + (Mathf.FloorToInt(d.days) + 1) + "-kun      " + Mathf.RoundToInt(d.km) + " km yurilgan",
             36, TextAnchor.MiddleCenter, 0.86f, 1f);

        var view = UiKit.NewImage("View", body, new Color(1f, 1f, 1f, 0f), null);
        UiKit.Place(view.rectTransform, Vector2.zero, new Vector2(1f, 0.84f), Vector2.zero, Vector2.zero);
        view.gameObject.AddComponent<RectMask2D>();
        var content = UiKit.NewRect("Content", view.transform);
        content.anchorMin = new Vector2(0f, 1f);
        content.anchorMax = content.pivot = Vector2.one;
        content.offsetMin = content.offsetMax = Vector2.zero;
        var grid = content.gameObject.AddComponent<GridLayoutGroup>();
        grid.cellSize = new Vector2(150f, 170f);
        grid.spacing = new Vector2(12f, 12f);
        grid.childAlignment = TextAnchor.UpperCenter;
        content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        var scroll = view.gameObject.AddComponent<ScrollRect>();
        scroll.content = content;
        scroll.horizontal = false;
        scroll.scrollSensitivity = 30f;

        int n = 0;
        // kuboklar: "id:soni;id:soni"
        foreach (var part in (d.trophies ?? "").Split(';'))
        {
            var kv = part.Split(':');
            if (kv.Length < 2 || kv[0].Trim().Length == 0) continue;
            string id = kv[0].Trim();
            Award(content, IconDatabase.Load("Icons/trophy_" + id) ?? IconDatabase.Load("Icons/enemy_" + id), "x" + kv[1].Trim());
            n++;
        }
        // medallar: "daraja|id,id,id|..."
        var ms = (d.levelMedals ?? "").Split('|');
        if (ms.Length > 1)
            foreach (var id in ms[1].Split(','))
            {
                var m = LevelMedalSystem.Get(id.Trim());
                if (m == null) continue;
                Award(content, IconDatabase.Load("Icons/medal_" + m.icon) ?? IconDatabase.Load("Icons/medal_" + m.tier), m.name);
                n++;
            }
        if (n == 0) Line(body, "Kubok va medallar hali yo'q", 38, TextAnchor.MiddleCenter, 0.2f, 0.7f);
    }

    void Award(Transform parent, Sprite sp, string label)
    {
        var cell = UiKit.NewRect("Award", parent);
        var img = UiKit.NewImage("Icon", cell, sp != null ? Color.white : Color.clear, sp);
        img.preserveAspect = true;
        img.raycastTarget = false;
        UiKit.Place(img.rectTransform, new Vector2(0f, 0.3f), Vector2.one, Vector2.zero, Vector2.zero);
        var t = Line(cell, label, 24, TextAnchor.UpperCenter, 0f, 0.3f);
        t.resizeTextForBestFit = true;
        t.resizeTextMinSize = 14;
        t.resizeTextMaxSize = 24;
    }

    Button Tap(string n, Transform parent, UnityEngine.Events.UnityAction act)
    {
        var img = UiKit.NewImage(n, parent, Color.clear, null);
        var b = img.gameObject.AddComponent<Button>();
        b.transition = Selectable.Transition.None;
        b.onClick.AddListener(act);
        return b;
    }
}
