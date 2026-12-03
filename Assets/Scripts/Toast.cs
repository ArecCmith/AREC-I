using UnityEngine;
using UnityEngine.UI;

// Ekran o'rtasida qisqa vaqt ko'rinib, so'nib yo'qoladigan yozuv
public class Toast : MonoBehaviour
{
    static Toast inst;
    Text text;
    CanvasGroup group;
    float until;

    public static void Show(string msg, float seconds = 2.5f)
    {
        if (inst == null)
        {
            var go = new GameObject("Toast");
            inst = go.AddComponent<Toast>();
            inst.Build();
        }
        inst.text.text = msg;
        inst.until = Time.unscaledTime + seconds;
        inst.group.alpha = 1f;
    }

    void Build()
    {
        var canvas = UiKit.MakeCanvas("ToastUI", 40);
        canvas.transform.SetParent(transform, false);
        group = canvas.gameObject.AddComponent<CanvasGroup>();
        group.blocksRaycasts = false;
        group.interactable = false;
        var bg = UiKit.NewImage("Bg", canvas.transform, new Color(0.1f, 0.08f, 0.06f, 0.85f), null);
        bg.raycastTarget = false;
        UiKit.Place(bg.rectTransform, new Vector2(0.3f, 0.44f), new Vector2(0.7f, 0.56f), Vector2.zero, Vector2.zero);
        text = UiKit.NewText("Text", bg.transform, 42, TextAnchor.MiddleCenter);
        text.fontStyle = FontStyle.Bold;
        text.color = new Color(0.95f, 0.9f, 0.8f, 1f);
        UiKit.Place(text.rectTransform, Vector2.zero, Vector2.one, new Vector2(16f, 0f), new Vector2(-16f, 0f));
        group.alpha = 0f;
    }

    void Update()
    {
        if (group != null) group.alpha = Mathf.Clamp01((until - Time.unscaledTime) / 0.5f);
    }
}