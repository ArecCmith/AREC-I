using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

public class ItemDef
{
    public string id, name, type, ammo;
    public float food, water, health;
    public float dmgMin, dmgMax, defense, weight;
    public int range, ap;
    public float[] find = new float[5]; // cho'l, dasht, o'rmon, tundra, muz
    public float findCity;
    public bool antiArmor;
    public string tags = "";
    public float rad;
    public string butcher = "";
    public List<string> regions = new List<string>(); // bo'sh = hamma joyda
}

public static class ItemDatabase
{
    static Dictionary<string, ItemDef> items;
    static List<ItemDef> list;

    public static IReadOnlyList<ItemDef> All
    {
        get { Load(); return list; }
    }

    public static void Load()
    {
        if (items != null) return;
        items = new Dictionary<string, ItemDef>();
        list = new List<ItemDef>();

        var ta = Resources.Load<TextAsset>("Data/items");
        if (ta == null)
        {
            Debug.LogError("items.csv topilmadi: Assets/Resources/Data/items.csv");
            return;
        }

        string[] lines = ta.text.Split('\n');
        if (lines.Length < 2)
        {
            Debug.LogError("items.csv bo'sh");
            return;
        }

        string[] header = lines[0].Trim().TrimStart('\uFEFF').Split(',');
        var map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < header.Length; i++) map[header[i].Trim()] = i;

        string[] findCols = { "find_desert", "find_steppe", "find_forest", "find_tundra", "find_ice" };

        for (int li = 1; li < lines.Length; li++)
        {
            string line = lines[li].Trim();
            if (line.Length == 0 || line.StartsWith("#")) continue;
            string[] c = line.Split(',');

            var d = new ItemDef
            {
                id = S(c, map, "id"),
                name = S(c, map, "name"),
                type = S(c, map, "type").ToLowerInvariant(),
                ammo = S(c, map, "ammo"),
                food = F(c, map, "food", li),
                water = F(c, map, "water", li),
                health = F(c, map, "health", li),
                dmgMin = F(c, map, "dmgMin", li),
                dmgMax = F(c, map, "dmgMax", li),
                range = Mathf.RoundToInt(F(c, map, "range", li)),
                ap = Mathf.RoundToInt(F(c, map, "ap", li)),
                defense = F(c, map, "defense", li),
                weight = F(c, map, "weight", li)
            };
            for (int b = 0; b < 5; b++) d.find[b] = F(c, map, findCols[b], li);
            d.findCity = F(c, map, "find_city", li);
            d.antiArmor = S(c, map, "tags").ToLowerInvariant().Contains("antiarmor");
            d.tags = S(c, map, "tags").ToLowerInvariant();
            d.rad = F(c, map, "rad", li);
            d.butcher = S(c, map, "butcher");
            foreach (var rp in S(c, map, "regions").Split(';'))
                if (rp.Trim().Length > 0) d.regions.Add(rp.Trim());

            if (string.IsNullOrEmpty(d.id))
            {
                Debug.LogWarning("items.csv " + (li + 1) + "-qator: id bo'sh");
                continue;
            }
            if (items.ContainsKey(d.id))
            {
                Debug.LogWarning("items.csv " + (li + 1) + "-qator: takroriy id " + d.id);
                continue;
            }
            if (string.IsNullOrEmpty(d.name)) d.name = d.id;
            items[d.id] = d;
            list.Add(d);
        }
        Debug.Log("Itemlar yuklandi: " + list.Count);
    }

    static string S(string[] c, Dictionary<string, int> m, string key)
    {
        int i;
        return m.TryGetValue(key, out i) && i < c.Length ? c[i].Trim() : "";
    }

    static float F(string[] c, Dictionary<string, int> m, string key, int line)
    {
        string s = S(c, m, key);
        if (s.Length == 0) return 0f;
        float v;
        if (float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return v;
        Debug.LogWarning("items.csv " + (line + 1) + "-qator: '" + key + "' son emas: " + s);
        return 0f;
    }

    public static ItemDef Get(string id)
    {
        Load();
        if (string.IsNullOrEmpty(id)) return null;
        ItemDef d;
        return items.TryGetValue(id, out d) ? d : null;
    }

    static bool Allowed(ItemDef d, string regionId)
    {
        return d.regions.Count == 0 || (regionId != null && d.regions.Contains(regionId));
    }

    public static ItemDef RandomForBiome(int biome, string regionId = null)
    {
        Load();
        if (biome < 0 || biome > 4) return null;
        float total = 0f;
        foreach (var d in list)
            if (Allowed(d, regionId)) total += Mathf.Max(0f, d.find[biome]);
        if (total <= 0f) return null;
        float r = UnityEngine.Random.value * total;
        ItemDef last = null;
        foreach (var d in list)
        {
            if (!Allowed(d, regionId)) continue;
            float w = Mathf.Max(0f, d.find[biome]);
            if (w <= 0f) continue;
            last = d;
            r -= w;
            if (r <= 0f) return d;
        }
        return last;
    }
    public static ItemDef RandomForCity(string regionId = null)
    {
        Load();
        float total = 0f;
        foreach (var d in list)
            if (Allowed(d, regionId)) total += Mathf.Max(0f, d.findCity);
        if (total <= 0f) return null;
        float r = UnityEngine.Random.value * total;
        ItemDef last = null;
        foreach (var d in list)
        {
            if (!Allowed(d, regionId)) continue;
            float w = Mathf.Max(0f, d.findCity);
            if (w <= 0f) continue;
            last = d;
            r -= w;
            if (r <= 0f) return d;
        }
        return last;
    }
    // Shu biom va hududda topilishi mumkin narsalar (ko'pdan kamga)
    public static List<ItemDef> Findable(int biome, string regionId)
    {
        Load();
        var res = new List<ItemDef>();
        if (biome < 0 || biome > 4) return res;
        foreach (var d in list) if (Allowed(d, regionId) && d.find[biome] > 0f) res.Add(d);
        res.Sort((a, b) => b.find[biome].CompareTo(a.find[biome]));
        return res;
    }
}
