using System.Collections;
using UnityEngine;
using UnityEngine.UI;

// Ko'z yumib-ochish effekti: yuqori va pastki "qovoq" ekran o'rtasida yopiladi,
// yopiq paytda ish bajariladi (dam olish, qayta tug'ilish), keyin sekin ochiladi.
// Yopiq paytda o'rtada yozuv ham chiqarish mumkin (masalan, "G'ALABA!").
// Sahnaga qo'shish shart emas: birinchi chaqiruvda o'zi paydo bo'ladi.
public class ScreenBlink : MonoBehaviour
{
    static ScreenBlink inst;

    public float closeTime = 0.35f;   // yumilish
    public float holdTime = 0.25f;    // yopiq turish
    public float openTime = 0.6f;     // ochilish
    public static bool Busy { get; private set; }

    RectTransform top, bottom;
    GameObject canvasGo;
    Text caption;

    // ko'z yumiladi -> atClosed bajariladi -> ko'z ochiladi
    public static void Play(System.Action atClosed)
    {
        Play(atClosed, null, -1f, Color.white);
    }

    // text — yopiq paytda o'rtada chiqadigan yozuv; hold — yopiq turish vaqti (manfiy bo'lsa holdTime)
    public static void Play(System.Action atClosed, string text, float hold, Color textColor)
    {
        if (inst == null)
        {
            var go = new GameObject("ScreenBlink");
            DontDestroyOnLoad(go);
            inst = go.AddComponent<ScreenBlink>();
            inst.Build();
        }
        if (Busy) { if (atClosed != null) atClosed(); return; }
        inst.StartCoroutine(inst.Run(atClosed, text, hold >= 0f ? hold : inst.holdTime, textColor));
    }

    void Build()
    {
        var canvas = UiKit.MakeCanvas("BlinkUI", 1000);   // hamma narsaning ustida
        canvasGo = canvas.gameObject;
        DontDestroyOnLoad(canvasGo);
        top = Lid("Top", canvas.transform, true);
        bottom = Lid("Bottom", canvas.transform, false);
        caption = UiKit.NewText("Caption", canvas.transform, 110, TextAnchor.MiddleCenter);
        caption.fontStyle = FontStyle.Bold;
        caption.raycastTarget = false;
        caption.horizontalOverflow = HorizontalWrapMode.Overflow;
        caption.verticalOverflow = VerticalWrapMode.Overflow;
        var ol = caption.gameObject.AddComponent<Outline>();
        ol.effectColor = new Color(0.35f, 0.2f, 0f, 1f);
        ol.effectDistance = new Vector2(3f, -3f);
        UiKit.Place(caption.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        caption.gameObject.SetActive(false);
        canvasGo.SetActive(false);
    }

    RectTransform Lid(string n, Transform parent, bool isTop)
    {
        var img = UiKit.NewImage(n, parent, Color.black, null);
        img.raycastTarget = true;   // yopiq paytda hech narsa bosilmaydi
        var rt = img.rectTransform;
        rt.anchorMin = new Vector2(0f, isTop ? 1f : 0f);
        rt.anchorMax = new Vector2(1f, isTop ? 1f : 0f);
        rt.pivot = new Vector2(0.5f, isTop ? 1f : 0f);
        rt.anchoredPosition = Vector2.zero;
        rt.sizeDelta = new Vector2(0f, 0f);
        return rt;
    }

    void SetClosed(float k)   // 0 — ochiq, 1 — yopiq
    {
        float h = ((RectTransform)top.parent).rect.height * 0.5f * k + (k >= 1f ? 4f : 0f);
        top.sizeDelta = new Vector2(0f, h);
        bottom.sizeDelta = new Vector2(0f, h);
    }

    void SetCaption(Color c, float a, float scale)
    {
        c.a = a;
        caption.color = c;
        caption.rectTransform.localScale = Vector3.one * scale;
    }

    IEnumerator Run(System.Action atClosed, string text, float hold, Color textColor)
    {
        Busy = true;
        canvasGo.SetActive(true);
        bool hasText = !string.IsNullOrEmpty(text);
        caption.gameObject.SetActive(false);
        for (float t = 0f; t < closeTime; t += Time.unscaledDeltaTime)
        {
            SetClosed(Mathf.SmoothStep(0f, 1f, t / closeTime));
            yield return null;
        }
        SetClosed(1f);
        if (atClosed != null) atClosed();

        if (hasText)
        {
            caption.text = text;
            caption.gameObject.SetActive(true);
            const float fadeIn = 0.3f;
            for (float t = 0f; t < hold; t += Time.unscaledDeltaTime)
            {
                float k = Mathf.Clamp01(t / fadeIn);
                SetCaption(textColor, k, Mathf.Lerp(0.7f, 1f, Mathf.SmoothStep(0f, 1f, k)) + 0.03f * Mathf.Sin(t * 4f));
                yield return null;
            }
        }
        else yield return new WaitForSecondsRealtime(hold);

        for (float t = 0f; t < openTime; t += Time.unscaledDeltaTime)
        {
            float k = t / openTime;
            SetClosed(1f - Mathf.SmoothStep(0f, 1f, k));
            if (hasText) SetCaption(textColor, 1f - Mathf.Clamp01(k * 3f), 1f + 0.15f * k);
            yield return null;
        }
        SetClosed(0f);
        caption.gameObject.SetActive(false);
        canvasGo.SetActive(false);
        Busy = false;
    }
}
