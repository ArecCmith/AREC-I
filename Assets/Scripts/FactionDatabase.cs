using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

public class FactionDef
{
    public string id, name, patrol, description;
    public Color color = Color.gray;
    public float territoryKm = 300f;
    public float patrolChance = 0.6f;
}

public static class FactionDatabase
{
    static Dictionary<string, FactionDef> byId;
    static List<FactionDef> list;

    public static IReadOnlyList<FactionDef> All
    {
        get { Load(); return list; }
    }

    public static FactionDef Get(string id)
    {
        Load();
        FactionDef f;
        return id != null && byId.TryGetValue(id, out f) ? f : null;
    }

    public static void Load()
    {
        if (list != null) return;
        list = new List<FactionDef>();
        byId = new Dictionary<string, FactionDef>();

        var ta = Resources.Load<TextAsset>("Data/factions");
        if (ta == null)
        {
            Debug.LogError("factions.csv topilmadi: Assets/Resources/Data/factions.csv");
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

            var f = new FactionDef
            {
                id = S(c, map, "id"),
                name = S(c, map, "name"),
                patrol = S(c, map, "patrol"),
                description = S(c, map, "description")
            };
            if (string.IsNullOrEmpty(f.id) || byId.ContainsKey(f.id))
            {
                Debug.LogWarning("factions.csv " + (li + 1) + "-qator: id bo'sh yoki takroriy");
                continue;
            }
            if (string.IsNullOrEmpty(f.name)) f.name = f.id;

            Color col;
            string hex = S(c, map, "color");
            if (hex.Length > 0 && !hex.StartsWith("#")) hex = "#" + hex;
            if (ColorUtility.TryParseHtmlString(hex, out col)) f.color = col;

            float v;
            if (float.TryParse(S(c, map, "territoryKm"), NumberStyles.Float, CultureInfo.InvariantCulture, out v)) f.territoryKm = v;
            if (float.TryParse(S(c, map, "patrolChance"), NumberStyles.Float, CultureInfo.InvariantCulture, out v)) f.patrolChance = Mathf.Clamp01(v);

            list.Add(f);
            byId[f.id] = f;
        }
        Debug.Log("Fraksiyalar yuklandi: " + list.Count);
    }

    static string S(string[] c, Dictionary<string, int> m, string key)
    {
        int i;
        return m.TryGetValue(key, out i) && i < c.Length ? c[i].Trim() : "";
    }
}