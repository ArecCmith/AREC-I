using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

// Biom bo'yicha qidiruv topilmalari (biome_loot.csv)
public static class BiomeLoot
{
    // TravelController.CurrentBiomeId tartibida
    public static readonly string[] Keys = { "ice", "mountain", "forest", "swamp", "tundra", "steppe", "dry", "desert", "sahara" };
    static Dictionary<string, List<KeyValuePair<string, float>>> table;
    static readonly List<KeyValuePair<string, float>> Empty = new List<KeyValuePair<string, float>>();

    static void Load()
    {
        if (table != null) return;
        table = new Dictionary<string, List<KeyValuePair<string, float>>>();
        var ta = Resources.Load<TextAsset>("Data/biome_loot");
        if (ta == null) { Debug.LogWarning("biome_loot.csv topilmadi"); return; }
        var lines = ta.text.Split('\n');
        for (int i = 1; i < lines.Length; i++)
        {
            var line = lines[i].Trim();
            int comma = line.IndexOf(',');
            if (comma <= 0) continue;
            var list = new List<KeyValuePair<string, float>>();
            foreach (var part in line.Substring(comma + 1).Split(';'))
            {
                var kv = part.Split(':');
                float w;
                if (kv.Length < 2 || !float.TryParse(kv[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out w)) continue;
                if (ItemDatabase.Get(kv[0].Trim()) == null) { Debug.LogWarning("biome_loot.csv: noma'lum narsa " + kv[0]); continue; }
                list.Add(new KeyValuePair<string, float>(kv[0].Trim(), w));
            }
            table[line.Substring(0, comma).Trim()] = list;
        }
    }

    // rad: radioaktiv yerda o'z ro'yxati bor (steppe_rad, forest_rad, swamp_rad)
    public static List<KeyValuePair<string, float>> For(int biomeId, bool road, bool rad)
    {
        Load();
        string key = road ? "road" : (biomeId >= 0 && biomeId < Keys.Length ? Keys[biomeId] : "");
        List<KeyValuePair<string, float>> l;
        if (rad && !road && table.TryGetValue(key + "_rad", out l)) return l;
        return table.TryGetValue(key, out l) ? l : Empty;
    }

    public static string Roll(int biomeId, bool road, bool rad)
    {
        var l = For(biomeId, road, rad);
        float total = 0f;
        foreach (var kv in l) total += kv.Value;
        if (total <= 0f) return null;
        float r = Random.value * total;
        foreach (var kv in l)
        {
            r -= kv.Value;
            if (r <= 0f) return kv.Key;
        }
        return l[l.Count - 1].Key;
    }
}