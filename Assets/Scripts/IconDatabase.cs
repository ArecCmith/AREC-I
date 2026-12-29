using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// Ikonkalar: Assets/Resources/Icons/<nom>.png
// tags ichida icon=boshqa_id bo'lsa, o'sha ikonka ishlatiladi; rank=1..3 daraja belgisi
public static class IconDatabase
{
    static readonly Dictionary<string, Sprite> cache = new Dictionary<string, Sprite>();
    static readonly Color Gold = new Color(1f, 0.82f, 0.3f);

    public static string TagValue(ItemDef d, string key)
    {
        if (d == null || string.IsNullOrEmpty(d.tags)) return null;
        foreach (var t in d.tags.Split(';'))
        {
            string s = t.Trim();
            if (s.StartsWith(key + "=")) return s.Substring(key.Length + 1);
        }
        return null;
    }

    public static Sprite Item(string id)
    {
        if (string.IsNullOrEmpty(id)) return null;
        var d = ItemDatabase.Get(id);
        // jasad: o'ldirilgan dushmanning o'z rasmi (brown_bear_big_carcass → enemy_brown_bear_big)
        const string suffix = "_carcass";
        if (d != null && id.EndsWith(suffix) && !string.IsNullOrEmpty(d.tags) && d.tags.Contains("corpse"))
        {
            var e = Load("Icons/enemy_" + id.Substring(0, id.Length - suffix.Length));
            if (e != null) return e;
        }
        string key = TagValue(d, "icon") ?? id;
        var sp = Load("Icons/item_" + key);
        if (sp != null) return sp;
        // jasad va qoldiqlar: raqibning o'z rasmi
        string body = TagValue(d, "body");
        if (body != null)
        {
            var en = EncounterDatabase.GetEnemy(body);
            sp = Load("Icons/enemy_" + (en != null && !string.IsNullOrEmpty(en.icon) ? en.icon : body));
            if (sp != null) return sp;
        }
        return Load("Icons/" + key);   // nomi "item_" siz saqlangan rasm (gold_eagle, dual_pistol)
    }

    public static Sprite Load(string path)
    {
        Sprite s;
        if (cache.TryGetValue(path, out s)) return s;
        string real = IconIndex.Fix(path);
        var tex = Resources.Load<Texture2D>(real);
        s = tex != null ? Trimmed(tex, real) : Resources.Load<Sprite>(real);
        cache[path] = s;
        return s;
    }

    // Rasm atrofidagi shaffof bo'sh joyni kesib tashlaydi
    // Kesish joyi oldindan hisoblangan (icon_trims.txt, IconIndexBuilder yozadi): telefonda piksellar o'qilmaydi
    static Dictionary<string, Rect> trims;

    static bool Known(string path, out Rect r)
    {
        if (trims == null)
        {
            trims = new Dictionary<string, Rect>();
            var ta = Resources.Load<TextAsset>("icon_trims");
            var ci = System.Globalization.CultureInfo.InvariantCulture;
            var ns = System.Globalization.NumberStyles.Float;
            if (ta != null)
                foreach (var line in ta.text.Split('\n'))
                {
                    var c = line.Trim().Split('|');
                    float x, y, w, h;
                    if (c.Length < 6 || !float.TryParse(c[2], ns, ci, out x) || !float.TryParse(c[3], ns, ci, out y) ||
                        !float.TryParse(c[4], ns, ci, out w) || !float.TryParse(c[5], ns, ci, out h)) continue;
                    trims[c[0]] = new Rect(x, y, w, h);
                }
        }
        return trims.TryGetValue(path, out r);
    }

    public static void ReloadTrims() { trims = null; }

    static Sprite Trimmed(Texture2D tex, string path)
    {
        var full = new Rect(0, 0, tex.width, tex.height);
        if (!tex.isReadable)
        {
            Debug.LogWarning("Ikonka chetlari kesilmadi (Read/Write yoqilmagan): " + tex.name);
            return Sprite.Create(tex, full, new Vector2(0.5f, 0.5f), 100f);
        }

        Rect k;
        if (Known(path, out k))
        {
            int x0 = Mathf.Max(0, Mathf.FloorToInt(k.xMin * tex.width) - 2), x1 = Mathf.Min(tex.width, Mathf.CeilToInt(k.xMax * tex.width) + 2);
            int y0 = Mathf.Max(0, Mathf.FloorToInt(k.yMin * tex.height) - 2), y1 = Mathf.Min(tex.height, Mathf.CeilToInt(k.yMax * tex.height) + 2);
            return Sprite.Create(tex, new Rect(x0, y0, x1 - x0, y1 - y0), new Vector2(0.5f, 0.5f), 100f);
        }

        // ro'yxatda yo'q rasm: kichraytirilgan nusxasidan (mip) o'qiladi: 16 marta tez, oyna ochilganda qotmaydi
        int mip = Mathf.Min(2, tex.mipmapCount - 1);
        Color32[] px = tex.GetPixels32(mip);
        int w = Mathf.Max(1, tex.width >> mip), h = Mathf.Max(1, tex.height >> mip);
        int cut = mip > 0 ? 8 : 20;
        int minX = w, minY = h, maxX = -1, maxY = -1;
        for (int y = 0; y < h; y++)
        {
            int row = y * w;
            for (int x = 0; x < w; x++)
            {
                if (px[row + x].a < cut) continue;
                if (x < minX) minX = x;
                if (x > maxX) maxX = x;
                if (y < minY) minY = y;
                if (y > maxY) maxY = y;
            }
        }
        if (maxX < 0) return Sprite.Create(tex, full, new Vector2(0.5f, 0.5f), 100f);

        minX <<= mip;
        minY <<= mip;
        maxX = ((maxX + 1) << mip) - 1;
        maxY = ((maxY + 1) << mip) - 1;
        w = tex.width;
        h = tex.height;
        int pad = mip > 0 ? 0 : 2;
        minX = Mathf.Max(0, minX - pad);
        minY = Mathf.Max(0, minY - pad);
        maxX = Mathf.Min(w - 1, maxX + pad);
        maxY = Mathf.Min(h - 1, maxY + pad);
        var rect = new Rect(minX, minY, maxX - minX + 1, maxY - minY + 1);
        return Sprite.Create(tex, rect, new Vector2(0.5f, 0.5f), 100f);
    }

    // 0 oddiy, 1 katta (1 chiziq), 2 mutant (2 chiziq), 3 boss (yulduz)
    public static int Rank(ItemDef d)
    {
        int r;
        return int.TryParse(TagValue(d, "rank"), out r) ? Mathf.Clamp(r, 0, 3) : 0;
    }

    public static void AddRankBadge(Transform parent, int rank)
    {
        if (rank <= 0) return;
        if (rank >= 3)
        {
            for (int k = 0; k < 2; k++)
            {
                var st = UiKit.NewImage("Rank" + k, parent, Gold, null);
                st.raycastTarget = false;
                UiKit.PlaceFixed(st.rectTransform, new Vector2(0f, 1f), new Vector2(36f, -32f), new Vector2(24f, 24f));
                st.rectTransform.localRotation = Quaternion.Euler(0f, 0f, k * 45f);
                st.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.8f);
            }
            return;
        }
        for (int i = 0; i < rank; i++)
        {
            var s = UiKit.NewImage("Rank" + i, parent, Gold, null);
            s.raycastTarget = false;
            UiKit.PlaceFixed(s.rectTransform, new Vector2(0f, 1f), new Vector2(38f, -22f - i * 13f), new Vector2(36f, 8f));
            s.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.8f);
        }
    }

    // Narsa darajasi: tags ichida quality=2 kabi (bo'lmasa 1)
    public static int Quality(ItemDef d)
    {
        int q;
        return int.TryParse(TagValue(d, "quality"), out q) ? Mathf.Clamp(q, 1, 4) : 1;
    }

    // 1 oddiy, 2 ov, 3 harbiy, 4 noyob
    public static Color QualityColor(int q)
    {
        switch (q)
        {
            case 2: return new Color(0.24f, 0.30f, 0.20f, 1f);
            case 3: return new Color(0.20f, 0.26f, 0.33f, 1f);
            case 4: return new Color(0.32f, 0.20f, 0.34f, 1f);
            default: return new Color(0.22f, 0.22f, 0.22f, 1f);
        }
    }
}
