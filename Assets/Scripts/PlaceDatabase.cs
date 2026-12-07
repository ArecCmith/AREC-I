using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

public class PlaceDef
{
    public string id, name, type, landmark, guard, reward, faction, country;
    public int searches;
    public float rad = -1f;   // bo'sh bo'lsa, turiga qarab
    public float lat, lon;
    public int size;
}

public static class PlaceDatabase
{
    static List<PlaceDef> list;

    // vaqtincha o'chirilgan joy turlari (qaytarish uchun turni shu ro'yxatdan olib tashlang)
    public static readonly HashSet<string> Disabled = new HashSet<string> { "landmark", "base", "prison" };

    public static IReadOnlyList<PlaceDef> All
    {
        get { Load(); return list; }
    }

    public static void Load()
    {
        if (list != null) return;
        list = new List<PlaceDef>();

        var ta = Resources.Load<TextAsset>("Data/places");
        if (ta == null)
        {
            Debug.LogError("places.csv topilmadi: Assets/Resources/Data/places.csv");
            return;
        }

        string[] lines = ta.text.Split('\n');
        if (lines.Length < 2) return;
        string[] header = lines[0].Trim().TrimStart('\uFEFF').Split(',');
        var map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < header.Length; i++) map[header[i].Trim()] = i;
        var seen = new HashSet<string>();

        for (int li = 1; li < lines.Length; li++)
        {
            string line = lines[li].Trim();
            if (line.Length == 0 || line.StartsWith("#")) continue;
            string[] c = line.Split(',');

            var p = new PlaceDef
            {
                id = S(c, map, "id"),
                name = S(c, map, "name"),
                type = S(c, map, "type").ToLowerInvariant(),
                landmark = S(c, map, "landmark")
            };
            float lat, lon;
            if (!float.TryParse(S(c, map, "lat"), NumberStyles.Float, CultureInfo.InvariantCulture, out lat) ||
                !float.TryParse(S(c, map, "lon"), NumberStyles.Float, CultureInfo.InvariantCulture, out lon))
            {
                Debug.LogWarning("places.csv " + (li + 1) + "-qator: koordinata noto'g'ri");
                continue;
            }
            p.lat = lat;
            p.lon = lon;
            int size;
            int.TryParse(S(c, map, "size"), out size);
            p.size = Mathf.Clamp(size, 1, 3);
            p.guard = S(c, map, "guard");
            p.reward = S(c, map, "reward");
            p.faction = S(c, map, "faction");
            p.country = S(c, map, "country").ToLowerInvariant();
            float rr;
            if (float.TryParse(S(c, map, "rad"), NumberStyles.Float, CultureInfo.InvariantCulture, out rr)) p.rad = rr;
            int searches;
            if (int.TryParse(S(c, map, "searches"), out searches)) p.searches = searches;

            if (string.IsNullOrEmpty(p.id) || !seen.Add(p.id))
            {
                Debug.LogWarning("places.csv " + (li + 1) + "-qator: id bo'sh yoki takroriy");
                continue;
            }
            if (string.IsNullOrEmpty(p.name)) p.name = p.id;
            if (p.type.Length == 0) p.type = "city";
            if (Disabled.Contains(p.type)) continue;
            if (Disabled.Contains("landmark")) p.landmark = "";   // shaharlardagi diqqatga sazovor joy yozuvi ham
            list.Add(p);
        }
        Debug.Log("Joylar yuklandi: " + list.Count);
    }

    static string S(string[] c, Dictionary<string, int> m, string key)
    {
        int i;
        return m.TryGetValue(key, out i) && i < c.Length ? c[i].Trim() : "";
    }

    public static float DistanceKm(float lat1, float lon1, float lat2, float lon2)
    {
        float dLat = (lat2 - lat1) * 111f;
        float dLon = (lon2 - lon1) * 111f * Mathf.Cos((lat1 + lat2) * 0.5f * Mathf.Deg2Rad);
        return Mathf.Sqrt(dLat * dLat + dLon * dLon);
    }

    // Shu nuqtaga eng yaqin joy (maxKm ichida, bo'lmasa null)
    public static PlaceDef Nearest(float lat, float lon, float maxKm)
    {
        Load();
        PlaceDef best = null;
        float bestD = maxKm;
        foreach (var p in list)
        {
            float d = DistanceKm(lat, lon, p.lat, p.lon);
            if (d <= bestD)
            {
                bestD = d;
                best = p;
            }
        }
        return best;
    }
}