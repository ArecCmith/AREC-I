using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// Xaritadagi nomlar bir-birini yopmasligi uchun: ustma-ust tushsa, muhimrog'i (yirik shahar) qoladi,
// yaqinlashganda qolganlari ham chiqadi. Shahar, fraksiya va in nomlari shu yerdan o'tadi.
public static class MapLabels
{
    class Item
    {
        public Text text;
        public Canvas canvas;
        public float prio;
        public int frame, id;
        public bool ok;
    }

    const float Every = 0.15f;      // shuncha soniyada bir qayta tekshiriladi
    const float GapX = 1.6f, GapY = 1.1f;       // nomlar orasidagi bo'sh joy (harf balandligiga nisbatan)
    static readonly Dictionary<Text, Item> items = new Dictionary<Text, Item>();
    static readonly List<Item> live = new List<Item>();
    static readonly List<Rect> taken = new List<Rect>();
    static readonly List<Text> dead = new List<Text>();
    static readonly System.Comparison<Item> ByPrio = (a, b) =>
    {
        int c = b.prio.CompareTo(a.prio);
        return c != 0 ? c : a.id.CompareTo(b.id);
    };
    static float next;

    // ekrandan tashqarida yoki kerak emas
    public static void Hide(Text t)
    {
        if (t.gameObject.activeSelf) t.gameObject.SetActive(false);
    }

    // joyi va o'lchami qo'yilgandan keyin har kadr chaqiriladi
    public static void Show(Text t, float prio)
    {
        Item it;
        if (!items.TryGetValue(t, out it))
        {
            it = new Item { text = t, canvas = t.transform.parent.GetComponentInParent<Canvas>(), id = t.GetInstanceID() };
            items[t] = it;
            next = Mathf.Min(next, Time.unscaledTime + 0.03f);
        }
        it.prio = prio;
        it.frame = Time.frameCount;
        if (Time.unscaledTime >= next || next > Time.unscaledTime + 1f)
        {
            next = Time.unscaledTime + Every;
            Solve();
        }
        if (t.gameObject.activeSelf != it.ok) t.gameObject.SetActive(it.ok);
    }

    static void Solve()
    {
        live.Clear();
        dead.Clear();
        taken.Clear();
        int f = Time.frameCount;
        foreach (var kv in items)
        {
            if (kv.Key == null) { dead.Add(kv.Key); continue; }
            if (kv.Value.frame >= f - 1) live.Add(kv.Value);
            else kv.Value.ok = false;
        }
        foreach (var t in dead) items.Remove(t);
        live.Sort(ByPrio);

        foreach (var it in live)
        {
            var rt = it.text.rectTransform;
            float s = it.canvas != null ? it.canvas.scaleFactor : 1f;
            float fs = it.text.fontSize * s;
            float w = it.text.text.Length * fs * 0.56f + fs * GapX, h = fs * (1.15f + GapY);
            float x = rt.anchorMin.x * Screen.width + rt.anchoredPosition.x * s, y = rt.anchorMin.y * Screen.height + rt.anchoredPosition.y * s;
            float k = it.ok ? 0.88f : 1f;       // ko'rinib turgani osonlikcha yo'qolmaydi: miltillamaydi
            var r = new Rect(x - w * k * 0.5f, y - fs * 0.575f - h * k * 0.5f, w * k, h * k);
            bool free = true;
            for (int i = 0; i < taken.Count && free; i++) if (taken[i].Overlaps(r)) free = false;
            it.ok = free;
            if (free) taken.Add(r);
        }
    }
}
