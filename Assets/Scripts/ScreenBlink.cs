using System.Collections;
using UnityEngine;
using UnityEngine.UI;

// Ko'z yumib-ochish effekti: yuqori va pastki "qovoq" ekran o'rtasida yopiladi,
// yopiq paytda ish bajariladi (dam olish, qayta tug'ilish), keyin sekin ochiladi.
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

    // ko'z yumiladi -> atClosed bajariladi -> ko'z ochiladi
    public static void Play(System.Action atClosed)
    {
        if (inst == null)
        {
            var go = new GameObject("ScreenBlink");
            DontDestroyOnLoad(go);
            inst = go.AddComponent<ScreenBlink>();
            inst.Build();
        }
        if (Busy) { if (atClosed != null) atClosed(); return; }
        inst.StartCoroutine(inst.Run(atClosed));
    }

    void Build()
    {
        var canvas = UiKit.MakeCanvas("BlinkUI", 1000);   // hamma narsaning ustida
        canvasGo = canvas.gameObject;
        DontDestroyOnLoad(canvasGo);
        top = Lid("Top", canvas.transform, true);
        bottom = Lid("Bottom", canvas.transform, false);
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

    IEnumerator Run(System.Action atClosed)
    {
        Busy = true;
        canvasGo.SetActive(true);
        for (float t = 0f; t < closeTime; t += Time.unscaledDeltaTime)
        {
            SetClosed(Mathf.SmoothStep(0f, 1f, t / closeTime));
            yield return null;
        }
        SetClosed(1f);
        if (atClosed != null) atClosed();
        yield return new WaitForSecondsRealtime(holdTime);
        for (float t = 0f; t < openTime; t += Time.unscaledDeltaTime)
        {
            SetClosed(1f - Mathf.SmoothStep(0f, 1f, t / openTime));
            yield return null;
        }
        SetClosed(0f);
        canvasGo.SetActive(false);
        Busy = false;
    }
}
