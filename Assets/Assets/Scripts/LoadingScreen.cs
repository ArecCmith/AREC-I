using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Yuklanish ekrani: ko'z yumiladi, qora ekranda chiziq va maslahat ko'rinadi,
// yangi sahna tayyor bo'lgach ko'z ochiladi. Sahnaga qo'shish shart emas.
public class LoadingScreen : MonoBehaviour
{
    static readonly string[] Tips =
    {
        "Granata tushgan joyi va atrofidagi 8 ta katakka zarar beradi.",
        "Buzilgan qurol zararining yarmini yo'qotadi. Uni vaqtida ta'mirlang.",
        "Suv va ozuqa tugasa, uyqu paytida ham sog'liq kamayadi.",
        "Molotov raqibni yondiradi, granata esa bir raundga gangitadi.",
        "Charchasangiz, dam oling: quvvatsiz uzoqqa bora olmaysiz.",
        "Hayvoncha jangda yordam beradi, lekin portlashdan gangib qoladi."
    };

    RectTransform top, bottom, bar;
    CanvasGroup info;

    public static void Open(string scene, string title)
    {
        var canvas = UiKit.MakeCanvas("LoadingUI", 1100);
        var sc = canvas.GetComponent<CanvasScaler>();
        sc.referenceResolution = new Vector2(1920f, 1080f);
        sc.matchWidthOrHeight = 1f;
        DontDestroyOnLoad(canvas.gameObject);
        var l = canvas.gameObject.AddComponent<LoadingScreen>();
        l.Build(title);
        l.StartCoroutine(l.Run(scene));
    }

    void Build(string title)
    {
        top = UiKit.NewImage("Top", transform, Color.black, null).rectTransform;
        bottom = UiKit.NewImage("Bottom", transform, Color.black, null).rectTransform;
        Lids(0f);

        var rt = UiKit.NewRect("Info", transform);
        UiKit.Place(rt, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        info = rt.gameObject.AddComponent<CanvasGroup>();
        info.alpha = 0f;
        info.blocksRaycasts = false;

        var t = UiKit.NewText("Title", rt, 84, TextAnchor.MiddleCenter);
        UiKit.Place(t.rectTransform, new Vector2(0f, 0.5f), new Vector2(1f, 0.7f), Vector2.zero, Vector2.zero);
        t.text = title;
        t.fontStyle = FontStyle.Bold;
        t.color = new Color(1f, 0.82f, 0.45f, 1f);

        var back = UiKit.NewImage("Bar", rt, new Color(1f, 1f, 1f, 0.14f), null);
        UiKit.Place(back.rectTransform, new Vector2(0.3f, 0.38f), new Vector2(0.7f, 0.38f), new Vector2(0f, -7f), new Vector2(0f, 7f));
        bar = UiKit.NewImage("Fill", back.transform, new Color(0.9f, 0.5f, 0.15f, 1f), null).rectTransform;
        SetBar(0f);

        var tip = UiKit.NewText("Tip", rt, 34, TextAnchor.UpperCenter);
        UiKit.Place(tip.rectTransform, new Vector2(0.12f, 0.14f), new Vector2(0.88f, 0.32f), Vector2.zero, Vector2.zero);
        tip.text = "Bilasizmi? " + Tips[Random.Range(0, Tips.Length)];
        tip.color = new Color(0.85f, 0.8f, 0.7f, 1f);
    }

    void Lids(float k)      // 0 — ochiq, 1 — yopiq
    {
        k = Mathf.SmoothStep(0f, 1f, k) * 0.501f;
        UiKit.Place(top, new Vector2(0f, 1f - k), Vector2.one, Vector2.zero, Vector2.zero);
        UiKit.Place(bottom, Vector2.zero, new Vector2(1f, k), Vector2.zero, Vector2.zero);
    }

    void SetBar(float k) { UiKit.Place(bar, Vector2.zero, new Vector2(Mathf.Clamp01(k), 1f), Vector2.zero, Vector2.zero); }

    IEnumerator Run(string scene)
    {
        for (float t = 0f; t < 0.55f; t += Time.unscaledDeltaTime) { Lids(t / 0.55f); yield return null; }
        Lids(1f);

        var op = SceneManager.LoadSceneAsync(scene);
        op.allowSceneActivation = false;
        float shown = 0f, time = 0f;
        while (shown < 0.89f || time < 1.6f)
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            time += dt;
            info.alpha = Mathf.Clamp01(time / 0.4f);
            shown = Mathf.MoveTowards(shown, op.progress, dt * 0.9f);
            SetBar(shown);
            yield return null;
        }
        op.allowSceneActivation = true;
        while (!op.isDone) yield return null;
        for (int i = 0; i < 6; i++) yield return null;     // SaveSystem o'yinni yuklab olsin
        SetBar(1f);
        yield return new WaitForSecondsRealtime(0.2f);

        for (float t = 0f; t < 0.3f; t += Time.unscaledDeltaTime) { info.alpha = 1f - t / 0.3f; yield return null; }
        info.alpha = 0f;
        for (float t = 0f; t < 0.8f; t += Mathf.Min(Time.unscaledDeltaTime, 0.05f)) { Lids(1f - t / 0.8f); yield return null; }
        Destroy(gameObject);
    }
}
