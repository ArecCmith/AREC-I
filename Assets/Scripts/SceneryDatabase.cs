using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

public class SceneryDef
{
    public string id, name, shape;
    public Color color = Color.gray;
    public float scale = 0.6f;
    public bool blocks;
    public bool walk;       // mayda narsa: ustidan yurib o'tsa bo'ladi
    public int cover;       // o'qni necha foiz ehtimol bilan ushlab qoladi
    public float[] weight = new float[5]; // cho'l, dasht, o'rmon, tundra, muz
    public float[] field = new float[2];  // 0 botqoqlik, 1 radioaktiv botqoqlik
    public List<string> regions = new List<string>(); // bo'sh = hamma joyda
}

public static class SceneryDatabase
{
    static List<SceneryDef> list;

    public static void Load()
    {
        if (list != null) return;
        list = new List<SceneryDef>();

        var ta = Resources.Load<TextAsset>("Data/scenery");
        if (ta == null)
        {
            Debug.LogError("scenery.csv topilmadi: Assets/Resources/Data/scenery.csv");
            return;
        }

        string[] lines = ta.text.Split('\n');
        if (lines.Length < 2) return;
        string[] header = lines[0].Trim().TrimStart('\uFEFF').Split(',');
        var map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < header.Length; i++) map[header[i].Trim()] = i;

        string[] wcols = { "weight_desert", "weight_steppe", "weight_forest", "weight_tundra", "weight_ice" };
        var seen = new HashSet<string>();

        for (int li = 1; li < lines.Length; li++)
        {
            string line = lines[li].Trim();
            if (line.Length == 0 || line.StartsWith("#")) continue;
            string[] c = line.Split(',');

            var s = new SceneryDef
            {
                id = S(c, map, "id"),
                name = S(c, map, "name"),
                shape = S(c, map, "shape").ToLowerInvariant(),
                scale = F(c, map, "scale", li, 0.6f),
                blocks = F(c, map, "blocks", li, 1f) > 0f
            };
            if (string.IsNullOrEmpty(s.id) || !seen.Add(s.id))
            {
                Debug.LogWarning("scenery.csv " + (li + 1) + "-qator: id bo'sh yoki takroriy");
                continue;
            }
            if (string.IsNullOrEmpty(s.name)) s.name = s.id;
            if (s.shape != "round" && s.shape != "square" && s.shape != "tall") s.shape = "round";

            Color col;
            string hex = S(c, map, "color");
            if (hex.Length > 0 && !hex.StartsWith("#")) hex = "#" + hex;
            if (ColorUtility.TryParseHtmlString(hex, out col)) s.color = col;
            else Debug.LogWarning("scenery.csv " + (li + 1) + "-qator: rang noto'g'ri: " + hex);

            s.walk = F(c, map, "walk", li, 0f) > 0f;
            s.cover = s.blocks ? Mathf.Clamp(Mathf.RoundToInt(F(c, map, "cover", li, 25f)), 1, 90) : 0;
            for (int b = 0; b < 5; b++) s.weight[b] = F(c, map, wcols[b], li, 0f);
            s.field[0] = F(c, map, "weight_swamp", li, 0f);
            s.field[1] = F(c, map, "weight_swamp_rad", li, 0f);
            foreach (var rp in S(c, map, "regions").Split(';'))
                if (rp.Trim().Length > 0) s.regions.Add(rp.Trim());

            list.Add(s);
        }
        Debug.Log("Manzara elementlari yuklandi: " + list.Count);
    }

    static string S(string[] c, Dictionary<string, int> m, string key)
    {
        int i;
        return m.TryGetValue(key, out i) && i < c.Length ? c[i].Trim() : "";
    }

    static float F(string[] c, Dictionary<string, int> m, string key, int line, float def)
    {
        string s = S(c, m, key);
        if (s.Length == 0) return def;
        float v;
        if (float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return v;
        Debug.LogWarning("scenery.csv " + (line + 1) + "-qator: '" + key + "' son emas: " + s);
        return def;
    }

    public static SceneryDef Get(string id)
    {
        Load();
        foreach (var s in list) if (s.id == id) return s;
        return null;
    }

    // jang qoidalari (DuelCore) Unity ga bog'liq emas, ma'lumotni shu yerdan oladi
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Link()
    {
        DuelCore.SceneCover = id => { var s = Get(id); return s != null ? Mathf.Max(1, s.cover) : 25; };
        DuelCore.SceneWalk = id => { var s = Get(id); return s != null && s.walk; };
    }

    static bool Allowed(SceneryDef s, string regionId)
    {
        return s.regions.Count == 0 || (regionId != null && s.regions.Contains(regionId));
    }

    // botqoqlik maydoni (field: 1 oddiy, 2 radioaktiv): faqat o'z narsalari. Rasmlari hali yo'q bo'lsa, eskicha
    public static SceneryDef Random(int biome, string regionId, bool blocking, int field)
    {
        Load();
        if (field > 0)
        {
            float sum = 0f;
            var ok = new List<SceneryDef>();
            foreach (var s in list)
                if (s.blocks == blocking && s.field[field - 1] > 0f && IconDatabase.Load("Icons/scn_" + s.id) != null)
                {
                    ok.Add(s);
                    sum += s.field[field - 1];
                }
            float r = UnityEngine.Random.value * sum;
            foreach (var s in ok)
            {
                r -= s.field[field - 1];
                if (r <= 0f) return s;
            }
            if (ok.Count > 0) return ok[ok.Count - 1];
        }
        return Random(biome, regionId, blocking);
    }

    // blocking = true: to'siq, false: bezak
    public static SceneryDef Random(int biome, string regionId, bool blocking)
    {
        Load();
        if (biome < 0 || biome > 4) return null;
        float total = 0f;
        foreach (var s in list)
            if (s.blocks == blocking && Allowed(s, regionId)) total += Mathf.Max(0f, s.weight[biome]);
        if (total <= 0f) return null;

        float r = UnityEngine.Random.value * total;
        SceneryDef last = null;
        foreach (var s in list)
        {
            if (s.blocks != blocking || !Allowed(s, regionId)) continue;
            float w = Mathf.Max(0f, s.weight[biome]);
            if (w <= 0f) continue;
            last = s;
            r -= w;
            if (r <= 0f) return s;
        }
        return last;
    }
}
