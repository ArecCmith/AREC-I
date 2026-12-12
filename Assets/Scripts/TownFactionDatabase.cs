using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

// ===== Fraksiyalar: ma'lumot (Assets/Resources/Data/town_factions.csv) =====
// shop: "buyum:narx" yoki "bp:retsept_id:narx" (chizma), ';' bilan ajratiladi
// neighbors: qo'shni davlatlar kodlari, '|' bilan (tranzit faqat shularga)
public class TownShopEntry
{
    public string item;      // oddiy narsa
    public string recipe;    // chizma (retsept id)
    public int price;
}

public class TownFaction
{
    public string id, name, country, banner;
    public float lat, lon;
    public float repair = 40f;    // bitta buyumni to'liq ta'mirlash narxi (o'q)
    public float heal = 0.5f;     // 1 sog'liq narxi
    public float rad = 1f;        // 1 radiatsiya narxi
    public float transit = 8f;    // har 100 km narxi
    public readonly HashSet<string> neighbors = new HashSet<string>();
    public readonly HashSet<string> seaNeighbors = new HashSet<string>();   // "~kod": dengiz orqali
    public readonly List<TownShopEntry> shop = new List<TownShopEntry>();
}

public static class TownFactionDatabase
{
    static List<TownFaction> all;

    public static List<TownFaction> All
    {
        get
        {
            if (all == null) Load();
            return all;
        }
    }

    public static TownFaction Get(string id)
    {
        foreach (var f in All) if (f.id == id) return f;
        return null;
    }

    public static void Load()
    {
        all = new List<TownFaction>();
        var ta = Resources.Load<TextAsset>("Data/town_factions");
        if (ta == null) { Debug.LogWarning("town_factions.csv topilmadi"); return; }
        var lines = ta.text.Split('\n');
        var head = lines[0].Trim().TrimStart('﻿').Split(',');
        var m = new Dictionary<string, int>(System.StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < head.Length; i++) m[head[i].Trim()] = i;

        for (int li = 1; li < lines.Length; li++)
        {
            string line = lines[li].Trim();
            if (line.Length == 0 || line.StartsWith("#")) continue;
            var c = line.Split(',');
            var f = new TownFaction
            {
                id = S(c, m, "id"),
                name = S(c, m, "name"),
                country = S(c, m, "country").ToUpperInvariant(),
                banner = S(c, m, "banner")
            };
            if (f.id.Length == 0) continue;
            f.lat = F(S(c, m, "lat"), 0f);
            f.lon = F(S(c, m, "lon"), 0f);
            f.repair = F(S(c, m, "repair"), f.repair);
            f.heal = F(S(c, m, "heal"), f.heal);
            f.rad = F(S(c, m, "rad"), f.rad);
            f.transit = F(S(c, m, "transit"), f.transit);
            foreach (var n in S(c, m, "neighbors").Split('|'))
            {
                string k = n.Trim().ToUpperInvariant();
                if (k.Length == 0) continue;
                if (k.StartsWith("~")) f.seaNeighbors.Add(k.Substring(1));
                else f.neighbors.Add(k);
            }
            foreach (var part in S(c, m, "shop").Split(';'))
            {
                var kv = part.Trim().Split(':');
                int price;
                if (kv.Length == 3 && kv[0].Trim() == "bp" && int.TryParse(kv[2].Trim(), out price))
                    f.shop.Add(new TownShopEntry { recipe = kv[1].Trim(), price = price });
                else if (kv.Length == 2 && int.TryParse(kv[1].Trim(), out price))
                    f.shop.Add(new TownShopEntry { item = kv[0].Trim(), price = price });
            }
            all.Add(f);
        }
    }

    static string S(string[] c, Dictionary<string, int> m, string key)
    {
        int i;
        return m.TryGetValue(key, out i) && i < c.Length ? c[i].Trim() : "";
    }

    static float F(string s, float def)
    {
        float v;
        return float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : def;
    }

    // ikki nuqta orasidagi masofa (km)
    public static float DistanceKm(float lat1, float lon1, float lat2, float lon2)
    {
        float d2r = Mathf.Deg2Rad;
        float dLat = (lat2 - lat1) * d2r, dLon = (lon2 - lon1) * d2r;
        float a = Mathf.Sin(dLat / 2f) * Mathf.Sin(dLat / 2f) +
                  Mathf.Cos(lat1 * d2r) * Mathf.Cos(lat2 * d2r) * Mathf.Sin(dLon / 2f) * Mathf.Sin(dLon / 2f);
        return 6371f * 2f * Mathf.Atan2(Mathf.Sqrt(a), Mathf.Sqrt(1f - a));
    }
}
