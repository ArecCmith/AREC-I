using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

public class RegionDef
{
    public string id, name;
    public int priority;
    public List<Vector2> poly = new List<Vector2>(); // x = uzunlik, y = kenglik
    public float minLat, maxLat, minLon, maxLon;
}

public static class RegionDatabase
{
    static List<RegionDef> regions;
    static Dictionary<string, RegionDef> byId;

    public static IReadOnlyList<RegionDef> All
    {
        get { Load(); return regions; }
    }

    public static RegionDef Get(string id)
    {
        Load();
        RegionDef r;
        return id != null && byId.TryGetValue(id, out r) ? r : null;
    }

    public static void Load()
    {
        if (regions != null) return;
        regions = new List<RegionDef>();
        byId = new Dictionary<string, RegionDef>();

        var ta = Resources.Load<TextAsset>("Data/regions");
        if (ta == null)
        {
            Debug.LogError("regions.csv topilmadi: Assets/Resources/Data/regions.csv");
            return;
        }

        string[] lines = ta.text.Split('\n');
        if (lines.Length < 2) return;
        string[] header = lines[0].Trim().TrimStart('\uFEFF').Split(',');
        var map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < header.Length; i++) map[header[i].Trim()] = i;

        for (int li = 1; li < lines.Length; li++)
        {
            string line = lines[li].Trim();
            if (line.Length == 0 || line.StartsWith("#")) continue;
            string[] c = line.Split(',');

            var r = new RegionDef { id = S(c, map, "id"), name = S(c, map, "name") };
            int pr;
            int.TryParse(S(c, map, "priority"), out pr);
            r.priority = pr;

            if (string.IsNullOrEmpty(r.id) || byId.ContainsKey(r.id))
            {
                Debug.LogWarning("regions.csv " + (li + 1) + "-qator: id bo'sh yoki takroriy");
                continue;
            }
            if (string.IsNullOrEmpty(r.name)) r.name = r.id;

            bool bad = false;
            foreach (var part in S(c, map, "polygon").Split(';'))
            {
                string p = part.Trim();
                if (p.Length == 0) continue;
                string[] ll = p.Split(':');
                float lat, lon;
                if (ll.Length < 2
                    || !float.TryParse(ll[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out lat)
                    || !float.TryParse(ll[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out lon))
                {
                    Debug.LogWarning("regions.csv " + (li + 1) + "-qator: noto'g'ri nuqta " + p);
                    bad = true;
                    continue;
                }
                r.poly.Add(new Vector2(lon, lat));
            }
            if (r.poly.Count < 3)
            {
                Debug.LogWarning("regions.csv " + (li + 1) + "-qator: chegarada kamida 3 nuqta bo'lishi kerak");
                continue;
            }
            if (bad) Debug.LogWarning("regions.csv " + (li + 1) + "-qator: ba'zi nuqtalar o'tkazib yuborildi");

            r.minLat = r.maxLat = r.poly[0].y;
            r.minLon = r.maxLon = r.poly[0].x;
            foreach (var v in r.poly)
            {
                r.minLat = Mathf.Min(r.minLat, v.y);
                r.maxLat = Mathf.Max(r.maxLat, v.y);
                r.minLon = Mathf.Min(r.minLon, v.x);
                r.maxLon = Mathf.Max(r.maxLon, v.x);
            }
            regions.Add(r);
            byId[r.id] = r;
        }
        Debug.Log("Hududlar yuklandi: " + regions.Count);
    }

    static string S(string[] c, Dictionary<string, int> m, string key)
    {
        int i;
        return m.TryGetValue(key, out i) && i < c.Length ? c[i].Trim() : "";
    }

    static bool Inside(RegionDef r, float lat, float lon)
    {
        if (lat < r.minLat || lat > r.maxLat || lon < r.minLon || lon > r.maxLon) return false;
        bool inside = false;
        var p = r.poly;
        for (int i = 0, j = p.Count - 1; i < p.Count; j = i++)
        {
            if ((p[i].y > lat) != (p[j].y > lat) &&
                lon < (p[j].x - p[i].x) * (lat - p[i].y) / (p[j].y - p[i].y) + p[i].x)
                inside = !inside;
        }
        return inside;
    }

    // Shu nuqtadagi hudud (bo'lmasa null)
    public static RegionDef At(float lat, float lon)
    {
        Load();
        RegionDef best = null;
        foreach (var r in regions)
        {
            if (!Inside(r, lat, lon)) continue;
            if (best == null || r.priority > best.priority) best = r;
        }
        return best;
    }
}
