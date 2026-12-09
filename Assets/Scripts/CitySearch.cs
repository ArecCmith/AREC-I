using System.Collections.Generic;
using System.Text;
using UnityEngine;

// ===== Shaharlar tizimi: bino tanlash, yashil chiziq va qidiruv =====
public class CitySearch
{
    readonly CityInterior interior;
    readonly CityMemory memory;
    public int maxStacks = 10;
    public float carSearchDays = 0.1f;
    public Color highlightColor = new Color(0.55f, 1f, 0.45f, 1f);
    public Color doneColor = new Color(0.7f, 0.7f, 0.7f, 1f);
    public float highlightWidth = 0.004f;

    readonly Material lineMat;
    readonly Font font;
    GameObject highlight;
    TextMesh label;

    public int Selected { get; private set; }

    public CitySearch(CityInterior interior, CityMemory memory)
    {
        this.interior = interior;
        this.memory = memory;
        Selected = -1;
        lineMat = new Material(Shader.Find("Sprites/Default")) { name = "CityHighlightMat" };
        font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
    }

    public void Dispose()
    {
        ClearHighlight();
        if (lineMat != null) Object.Destroy(lineMat);
    }

    string CityId { get { return interior.City != null ? interior.City.id : null; } }

    public CitySpot Cur
    {
        get { return interior.City != null && Selected >= 0 && Selected < interior.spots.Count ? interior.spots[Selected] : null; }
    }

    public bool CurSearched
    {
        get { var s = Cur; return s != null && memory.IsSearched(CityId, s.key); }
    }

    // bosilgan nuqtadagi eng kichik shakl (markazga nisbatan, dunyo birligida)
    public int FindAt(Vector2 local)
    {
        int best = -1;
        float bestA = float.MaxValue;
        for (int i = 0; i < interior.spots.Count; i++)
        {
            var sp = interior.spots[i];
            if (sp.area < bestA && CityInterior.InPoly(sp.poly, local)) { bestA = sp.area; best = i; }
        }
        return best;
    }

    public void Select(int i)
    {
        Selected = i;
        var s = Cur;
        if (s != null && !s.car && !memory.IsSearched(CityId, s.key)) Contents(s);   // birinchi tanlanganda belgilanadi
        ShowHighlight();
    }

    public void Clear()
    {
        Selected = -1;
        ClearHighlight();
    }

    // binoning ichidagisi: birinchi marta tasodifiy belgilanadi, keyin xotiradan
    List<KeyValuePair<string, int>> Contents(CitySpot s)
    {
        var l = memory.GetContents(CityId, s.key);
        // eski (foizli) ro'yxat qolgan bo'lsa va hali qidirilmagan bo'lsa: qaytadan hammasi bilan to'ldiriladi
        bool stale = l != null && s.loot != null && !memory.IsSearched(CityId, s.key) &&
                     l.Count < Mathf.Min(s.loot.Count, maxStacks);
        if (l == null || stale)
        {
            l = Roll(s);
            memory.SetContents(CityId, s.key, l);
        }
        return l;
    }

    List<KeyValuePair<string, int>> Roll(CitySpot s)
    {
        var res = new List<KeyValuePair<string, int>>();
        if (s.loot != null)
        {
            // o'ng oynada ko'rsatilgan hamma narsa topiladi, faqat soni tasodifiy
            foreach (var kv in s.loot)
            {
                if (res.Count >= maxStacks) break;
                if (res.Exists(x => x.Key == kv.Key)) continue;
                var d = ItemDatabase.Get(kv.Key);
                int n = d != null && d.type == "ammo" ? Random.Range(5, 21) : Random.Range(1, 4);
                res.Add(new KeyValuePair<string, int>(kv.Key, n));
            }
        }
        if (s.vehicle != null) res.Add(new KeyValuePair<string, int>(s.vehicle, 1));   // garajdagi mashina qo'shimcha
        return res;
    }

    public string Title()
    {
        var s = Cur;
        return s == null ? "" : s.title;
    }

    public string Sig() { return CityId + ":" + Selected + ":" + CurSearched; }

    public string Info()
    {
        var s = Cur;
        if (s == null) return "";
        if (memory.IsSearched(CityId, s.key)) return "";   // qidirilgan: o'ng oyna bo'sh
        if (s.car)
        {
            var vd = s.vehicle != null ? ItemDatabase.Get(s.vehicle) : null;
            return "Asfaltda tashlab ketilgan " + (vd != null ? vd.name.ToLower() : "mashina") +
                   ".\nQidirsangiz, uni yaqindan ko'rib chiqasiz: yoqilg'i, ichidagi narsalar va ehtiyot qismlar." +
                   "\n\nQidirish vaqti: " + Mathf.Max(1, Mathf.RoundToInt(carSearchDays * 24f)) + " soat";
        }
        return "Qidirish vaqti: " + Mathf.Max(1, Mathf.RoundToInt(s.days * 24f)) + " soat";
    }

    // binodan topilishi mumkin bo'lgan narsalar (ko'pi bilan 10 ta; mashina uchun null)
    public List<string> LootIds()
    {
        var s = Cur;
        if (s == null || s.car || s.loot == null || memory.IsSearched(CityId, s.key)) return null;
        var l = new List<string>();
        foreach (var kv in s.loot) if (l.Count < 10 && !l.Contains(kv.Key)) l.Add(kv.Key);
        return l;
    }

    // qidiruv oynasi uchun (mashina yoki qidirilgan bo'lsa: null)
    public List<KeyValuePair<string, int>> ContentsForUi()
    {
        var s = Cur;
        if (s == null || s.car || memory.IsSearched(CityId, s.key)) return null;
        return Contents(s);
    }

    public string Search(GroundSystem ground, TravelController travel, SurvivalStats stats)
    {
        var s = Cur;
        if (s == null || ground == null || travel == null) return "";
        string city = CityId;
        if (memory.IsSearched(city, s.key)) return "Bu yer allaqachon qidirilgan";
        int cell = travel.PlayerCell;

        if (s.car)
        {
            memory.MarkSearched(city, s.key);
            CityInterior.Dim(s);
            ShowHighlight();
            travel.AddDays(carSearchDays);
            if (s.vehicle == null) return "Mashina juda ezilgan, foydali hech narsa yo'q";
            ground.AddToGround(cell, s.vehicle, 1);
            return ItemDatabase.Get(s.vehicle).name + " topildi! Uni chap jadvalda bosing";
        }

        var list = Contents(s);
        memory.MarkSearched(city, s.key);
        CityInterior.Dim(s);
        ShowHighlight();
        var names = new List<string>();
        foreach (var kv in list)
        {
            var d = ItemDatabase.Get(kv.Key);
            if (d == null) continue;
            ground.AddToGround(cell, kv.Key, kv.Value);
            names.Add(d.name + (kv.Value > 1 ? " x" + kv.Value : ""));
        }
        travel.AddDays(s.days);
        if (stats != null) stats.NotifySearched(travel.CurrentBiome);
        return names.Count > 0 ? "Topildi: " + string.Join(", ", names) : "Bino bo'sh ekan";
    }

    // ---------- yashil belgi ----------

    public void SetVisible(bool on)
    {
        if (highlight != null && highlight.activeSelf != on) highlight.SetActive(on);
    }

    public void ScaleLabel(float s)
    {
        if (label != null) label.transform.localScale = Vector3.one * s;
    }

    void ClearHighlight()
    {
        if (highlight != null) Object.Destroy(highlight);
        highlight = null;
        label = null;
    }

    void ShowHighlight()
    {
        ClearHighlight();
        var s = Cur;
        if (s == null || interior.Root == null) return;
        bool done = memory.IsSearched(CityId, s.key);
        highlight = new GameObject("Highlight");
        highlight.transform.SetParent(interior.Root, false);
        highlight.transform.localPosition = new Vector3(0f, 0f, -0.2f);
        Color col = done ? doneColor : highlightColor;
        CityInterior.LineMesh(highlight.transform, new List<Vector2[]> { s.poly }, interior.R * highlightWidth, col, 8, true, "Outline", lineMat);
        if (font == null) return;
        float top = float.MinValue;
        foreach (var q in s.poly) top = Mathf.Max(top, q.y);
        var go = new GameObject("Title");
        go.transform.SetParent(highlight.transform, false);
        go.transform.localPosition = new Vector3(s.pos.x, top + interior.R * 0.03f, -0.1f);
        var tm = go.AddComponent<TextMesh>();
        tm.text = s.title + (done ? " (qidirilgan)" : "");
        tm.font = font;
        tm.fontSize = 64;
        tm.characterSize = 0.1f;
        tm.anchor = TextAnchor.LowerCenter;
        tm.alignment = TextAlignment.Center;
        tm.color = col;
        var mr = go.GetComponent<MeshRenderer>();
        mr.sharedMaterial = font.material;
        mr.sortingOrder = 10;
        label = tm;
    }
}