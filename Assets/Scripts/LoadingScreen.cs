using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Yuklanish ekrani: lagerdan shahargacha yo'l to'lib boradi.
// 0-50% — o'rmon (sariq ko'zlar yonib-o'chadi), 50-100% — dasht (qush soyasi uchib o'tadi).
// Pastda kundalik varag'i: Resources/Data/tips.csv dan maslahat va hikoyalar, bosilsa keyingisi chiqadi.
// Rasmlar: Resources/Menu/loading_*. Koordinatalar loading_scene rasmining piksellarida (1344x756, tepadan).
public class LoadingScreen : MonoBehaviour
{
    const float MinSeconds = 5f;        // yo'l kamida shuncha soniyada to'ladi
    const float PicW = 1344f, PicH = 756f;
    static readonly Color Ink = new Color(0.20f, 0.12f, 0.06f, 1f);

    // yo'l chizig'i nuqtalari
    static readonly Vector2[] Line =
    {
        new Vector2(340, 529), new Vector2(450, 533), new Vector2(600, 536), new Vector2(750, 528),
        new Vector2(900, 514), new Vector2(1050, 520), new Vector2(1200, 512), new Vector2(1300, 506)
    };
    // o'rmondagi qorong'i joylar: x, y, kattaligi
    static readonly Vector3[] EyeSpots =
    {
        new Vector3(24, 318, 1.1f), new Vector3(112, 335, 1.3f), new Vector3(186, 322, 0.8f), new Vector3(280, 312, 1.0f),
        new Vector3(343, 372, 1.3f), new Vector3(372, 338, 0.8f), new Vector3(392, 388, 1.0f), new Vector3(414, 318, 0.7f),
        new Vector3(440, 372, 1.3f), new Vector3(497, 345, 0.9f), new Vector3(526, 385, 1.2f), new Vector3(538, 322, 0.8f)
    };

    class Tip { public bool diary; public string icon, title, text; }
    static readonly List<Tip> tips = new List<Tip>();
    static int lastTip = -1;

    RectTransform root, stage, top, bottom, percentRt;
    Image fill, fire, bird, head;
    Text percentText, kindText, titleText, bodyText;
    Image tipIcon;
    CanvasGroup noteGroup;
    Sprite[] fireSp, birdSp;
    Sprite soft;
    float scale = 1f, birdTime = -1f;
    int eyesShown;

    public static void Open(string scene, string title)
    {
        var canvas = UiKit.MakeCanvas("LoadingUI", 1100);
        var sc = canvas.GetComponent<CanvasScaler>();
        sc.referenceResolution = new Vector2(1920f, 1080f);
        sc.matchWidthOrHeight = 1f;     // balandlik doim 1080
        DontDestroyOnLoad(canvas.gameObject);
        var l = canvas.gameObject.AddComponent<LoadingScreen>();
        l.top = UiKit.NewImage("Top", canvas.transform, Color.black, null).rectTransform;
        l.bottom = UiKit.NewImage("Bottom", canvas.transform, Color.black, null).rectTransform;
        l.Lids(0f);
        l.StartCoroutine(l.Run(scene, title));
    }

    // ---------- umumiy oqim ----------
    IEnumerator Run(string scene, string title)
    {
        yield return MoveLids(0f, 1f, 0.55f);
        Build(title);
        root.SetAsFirstSibling();
        var op = SceneManager.LoadSceneAsync(scene);
        op.allowSceneActivation = false;
        yield return null;
        yield return MoveLids(1f, 0f, 0.6f);

        // xarita shu oyna ostida ishga tushadi; o'yin tayyor bo'lmaguncha yo'l 90% dan oshmaydi
        float start = Time.unscaledTime, shown = 0f;
        bool ready = false;
        int frames = 0, calm = 0;
        while (shown < 1f)
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            if (!op.allowSceneActivation && op.progress >= 0.89f && shown > 0.05f) op.allowSceneActivation = true;
            if (op.isDone && !ready)
            {
                // SaveSystem yuklab bo'lsin va kadrlar ravonlashsin
                frames++;
                calm = Time.unscaledDeltaTime < 0.12f ? calm + 1 : 0;
                ready = frames >= 8 && (calm >= 5 || frames >= 120);
            }
            float goal = Mathf.Min((Time.unscaledTime - start) / MinSeconds, ready ? 1f : 0.9f);
            shown = Mathf.MoveTowards(shown, goal, dt * 0.6f);
            Show(shown, dt);
            yield return null;
        }

        // o'yin allaqachon tayyor: ko'z yumiladi va darhol ochiladi
        yield return MoveLids(0f, 1f, 0.4f);
        Destroy(root.gameObject);
        yield return null;
        yield return MoveLids(1f, 0f, 0.7f);
        Destroy(gameObject);
    }

    IEnumerator MoveLids(float a, float b, float sec)
    {
        for (float t = 0f; t < sec; t += Mathf.Min(Time.unscaledDeltaTime, 0.05f)) { Lids(Mathf.Lerp(a, b, t / sec)); yield return null; }
        Lids(b);
    }

    void Lids(float k)      // 0 — ko'z ochiq, 1 — yumiq
    {
        k = Mathf.SmoothStep(0f, 1f, k) * 0.501f;
        UiKit.Place(top, new Vector2(0f, 1f - k), Vector2.one, Vector2.zero, Vector2.zero);
        UiKit.Place(bottom, Vector2.zero, new Vector2(1f, k), Vector2.zero, Vector2.zero);
    }

    // ---------- qurish ----------
    void Build(string title)
    {
        soft = MakeSoft();
        fireSp = Cut("loading_fire", 4, 4);
        birdSp = Cut("loading_bird", 4, 1);

        var back = UiKit.NewImage("Scene", transform, new Color(0.33f, 0.28f, 0.33f, 1f), null);
        root = back.rectTransform;
        UiKit.Place(root, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

        // rasm eni bo'yicha sig'adi (lager va shahar kesilmaydi), pastki cheti ekran pastida
        scale = ((RectTransform)transform).rect.width / PicW;
        stage = UiKit.NewRect("Stage", root);
        stage.anchorMin = stage.anchorMax = stage.pivot = new Vector2(0.5f, 0f);
        stage.sizeDelta = new Vector2(PicW, PicH);
        stage.anchoredPosition = Vector2.zero;
        stage.localScale = new Vector3(scale, scale, 1f);

        Part("Picture", Cut("loading_scene", 1, 1)[0], 0, 0, PicW, PicH);
        fire = Part("Fire", fireSp[0], 205, 440, 145, 112);
        bird = Part("Bird", birdSp[0], 0, 0, 200, 100);
        bird.enabled = false;
        Part("Track", Cut("loading_track", 1, 1)[0], 320, 485, 1000, 80);
        fill = Part("Fill", Cut("loading_fill", 1, 1)[0], 320, 485, 1000, 80);
        fill.type = Image.Type.Filled;
        fill.fillMethod = Image.FillMethod.Horizontal;
        fill.fillOrigin = 0;
        fill.fillAmount = 0f;
        head = Part("Head", soft, 0, 0, 90, 60);

        var name = UiKit.NewText("Title", root, 56, TextAnchor.MiddleCenter);
        UiKit.Place(name.rectTransform, new Vector2(0f, 1f), Vector2.one, new Vector2(0f, -110f), new Vector2(0f, -24f));
        name.text = title;
        name.fontStyle = FontStyle.Bold;
        name.color = new Color(1f, 0.88f, 0.6f, 1f);
        Edge(name, 3f);

        percentText = UiKit.NewText("Percent", root, 40, TextAnchor.MiddleCenter);
        percentText.fontStyle = FontStyle.Bold;
        percentText.color = new Color(1f, 0.88f, 0.6f, 1f);
        Edge(percentText, 2.5f);
        percentRt = percentText.rectTransform;

        BuildNote();
        Show(0f, 0f);
    }

    static void Edge(Text t, float d)
    {
        var o = t.gameObject.AddComponent<Outline>();
        o.effectColor = new Color(0.12f, 0.07f, 0.04f, 0.9f);
        o.effectDistance = new Vector2(d, -d);
    }

    void BuildNote()
    {
        var note = UiKit.NewImage("Note", root, Color.white, Cut("loading_note", 1, 1)[0]);
        UiKit.PlaceFixed(note.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 134f), new Vector2(1040f, 232f));
        var b = note.gameObject.AddComponent<Button>();
        b.transition = Selectable.Transition.None;
        b.onClick.AddListener(() => NextTip());

        var body = UiKit.NewRect("Body", note.transform);
        UiKit.Place(body, Vector2.zero, Vector2.one, new Vector2(44f, 32f), new Vector2(-44f, -30f));
        noteGroup = body.gameObject.AddComponent<CanvasGroup>();

        tipIcon = UiKit.NewImage("Icon", body, Color.white, null);
        tipIcon.preserveAspect = true;
        tipIcon.raycastTarget = false;
        UiKit.Place(tipIcon.rectTransform, Vector2.zero, new Vector2(0f, 1f), Vector2.zero, new Vector2(170f, 0f));

        kindText = NoteText("Kind", body, 24, new Vector2(0f, 0.8f), Vector2.one, FontStyle.Italic);
        kindText.color = new Color(0.55f, 0.22f, 0.08f, 1f);
        titleText = NoteText("Title", body, 38, new Vector2(0f, 0.52f), new Vector2(1f, 0.8f), FontStyle.Bold);
        bodyText = NoteText("Text", body, 30, Vector2.zero, new Vector2(1f, 0.51f), FontStyle.Normal);
        bodyText.alignment = TextAnchor.UpperLeft;

        var hint = NoteText("Hint", body, 22, new Vector2(0f, 0.8f), Vector2.one, FontStyle.Normal);
        hint.alignment = TextAnchor.MiddleRight;
        hint.color = new Color(0.2f, 0.12f, 0.06f, 0.6f);
        hint.text = "Keyingisi uchun teging";

        LoadTips();
        NextTip();
    }

    Text NoteText(string n, Transform parent, int size, Vector2 aMin, Vector2 aMax, FontStyle st)
    {
        var t = UiKit.NewText(n, parent, size, TextAnchor.MiddleLeft);
        UiKit.Place(t.rectTransform, aMin, aMax, new Vector2(200f, 0f), Vector2.zero);
        t.color = Ink;
        t.fontStyle = st;
        t.resizeTextForBestFit = true;
        t.resizeTextMinSize = 16;
        t.resizeTextMaxSize = size;
        return t;
    }

    // ---------- maslahatlar ----------
    static void LoadTips()
    {
        if (tips.Count > 0) return;
        var ta = Resources.Load<TextAsset>("Data/tips");
        if (ta == null) { Debug.LogWarning("tips.csv topilmadi"); return; }
        var rows = ta.text.Split('\n');
        for (int i = 1; i < rows.Length; i++)
        {
            var c = rows[i].Trim().Split(';');
            if (c.Length < 4 || c[0].StartsWith("#")) continue;
            tips.Add(new Tip { diary = c[0].Trim() == "kundalik", icon = c[1].Trim(), title = c[2].Trim(), text = string.Join(";", c, 3, c.Length - 3).Trim() });
        }
    }

    void NextTip()
    {
        if (tips.Count == 0) return;
        // qoida va kundalik navbatma-navbat chiqadi
        bool wantDiary = lastTip >= 0 && lastTip < tips.Count ? !tips[lastTip].diary : Random.value < 0.5f;
        var pool = new List<int>();
        for (int i = 0; i < tips.Count; i++) if (i != lastTip && tips[i].diary == wantDiary) pool.Add(i);
        if (pool.Count == 0) for (int i = 0; i < tips.Count; i++) pool.Add(i);
        lastTip = pool[Random.Range(0, pool.Count)];

        var tip = tips[lastTip];
        kindText.text = tip.diary ? "Omon qoluvchi kundaligidan" : "Foydali maslahat";
        titleText.text = tip.title;
        bodyText.text = tip.text;
        var sp = IconDatabase.Load("Icons/" + tip.icon);
        tipIcon.sprite = sp;
        tipIcon.enabled = sp != null;
        noteGroup.alpha = 0f;
    }

    // ---------- har kadr ----------
    static float LineX(float p) { return p < 0.5f ? Mathf.Lerp(340f, 700f, p * 2f) : Mathf.Lerp(700f, 1300f, p * 2f - 1f); }

    static float LineY(float x)
    {
        for (int i = 0; i + 1 < Line.Length; i++)
            if (x <= Line[i + 1].x) return Mathf.Lerp(Line[i].y, Line[i + 1].y, Mathf.InverseLerp(Line[i].x, Line[i + 1].x, x));
        return Line[Line.Length - 1].y;
    }

    void Show(float p, float dt)
    {
        float x = LineX(p), y = LineY(x), now = Time.unscaledTime;
        fill.fillAmount = p >= 1f ? 1f : (x - 320f) / 1000f;
        float pulse = 1f + 0.15f * Mathf.Sin(now * 9f);
        Center(head, x, y, 90f * pulse, 56f * pulse);
        head.color = new Color(1f, 0.72f, 0.3f, 0.75f);
        fire.sprite = fireSp[(int)(now * 11f) % fireSp.Length];

        percentText.text = Mathf.FloorToInt(p * 100f) + "%";
        float w = PicW * scale;
        UiKit.PlaceFixed(percentRt, new Vector2(0.5f, 0f), new Vector2(x * scale - w * 0.5f, (PicH - y) * scale + 52f), new Vector2(160f, 60f));
        noteGroup.alpha = Mathf.MoveTowards(noteGroup.alpha, 1f, dt * 3f);

        // ko'zlar: chiziq o'rmon bo'ylab o'tgan sari birin-ketin
        while (eyesShown < EyeSpots.Length && p > 0.02f + 0.42f * eyesShown / (EyeSpots.Length - 1f))
            StartCoroutine(Eyes(EyeSpots[eyesShown++]));

        // qush soyasi dasht ustidan
        if (p > 0.55f && birdTime < 0f) birdTime = 0f;
        if (birdTime >= 0f)
        {
            birdTime += dt;
            float k = birdTime / 2.1f;
            bird.enabled = k < 1f;
            if (k < 1f)
            {
                float beat = birdTime % 1.3f;       // bir necha qanot qoqadi, keyin sirpanib uchadi
                bird.sprite = birdSp[beat < 0.85f ? (int)(beat * 11f) % birdSp.Length : 0];
                float s = Mathf.Lerp(0.8f, 0.55f, k);
                Center(bird, Mathf.Lerp(690f, 1270f, k), Mathf.Lerp(478f, 412f, k) + 6f * Mathf.Sin(k * 9f), 200f * s, 128f * s);
                bird.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 6f);
                bird.color = new Color(1f, 1f, 1f, 0.72f * Mathf.Clamp01(k * 8f) * Mathf.Clamp01((1f - k) * 6f));
            }
        }
    }

    // bir juft ko'z: ochiladi, bir marta pirpiraydi, yumilib yo'qoladi
    IEnumerator Eyes(Vector3 spot)
    {
        var im = new Image[4];
        float gap = 5.2f * spot.z, size = 5.4f * spot.z;
        for (int i = 0; i < 4; i++)
        {
            im[i] = Part("Eye", i < 2 ? soft : UiKit.Circle, 0, 0, 1, 1);
            im[i].transform.SetSiblingIndex(1);     // chiziq va qushdan pastda
        }
        for (int i = 2; i < 4; i++) im[i].transform.SetSiblingIndex(4);
        float hold = Random.Range(0.3f, 0.5f), len = hold * 2f + 0.5f;
        for (float t = 0f; t < len; t += Mathf.Min(Time.unscaledDeltaTime, 0.05f))
        {
            float open = Mathf.Clamp01(t / 0.14f) * Mathf.Clamp01((len - t) / 0.14f);
            open *= Mathf.Clamp01(Mathf.Abs(t - (0.18f + hold)) / 0.08f);       // pirpirash
            for (int i = 0; i < 4; i++)
            {
                float x = spot.x + (i % 2 == 0 ? -gap : gap);
                if (i < 2) Center(im[i], x, spot.y, size * 3.4f, size * 3.4f * open);
                else Center(im[i], x, spot.y, size, size * 0.85f * open);
                im[i].color = i < 2 ? new Color(1f, 0.7f, 0.1f, 0.4f * open) : new Color(1f, 0.86f, 0.25f, 1f);
            }
            yield return null;
            if (im[0] == null) yield break;     // oyna yopildi, rasmlar o'chirilgan
        }
        for (int i = 0; i < 4; i++) Destroy(im[i].gameObject);
    }

    // ---------- yordamchi ----------
    Image Part(string n, Sprite sp, float x, float y, float w, float h)
    {
        var img = UiKit.NewImage(n, stage, Color.white, sp);
        img.raycastTarget = false;
        Center(img, x + w * 0.5f, y + h * 0.5f, w, h);
        return img;
    }

    static void Center(Image img, float x, float y, float w, float h)
    {
        var rt = img.rectTransform;
        rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(w, h);
        rt.anchoredPosition = new Vector2(x, -y);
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
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a * a));
            }
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f);
    }
}
