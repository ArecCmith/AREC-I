using System.Collections.Generic;
using UnityEngine;

// "Icons/nom" yo'lini "Icons/papka/nom" ga aylantiradi (icon_index.txt bo'yicha)
public static class IconIndex
{
    static Dictionary<string, string> map;

    public static string Fix(string path)
    {
        if (string.IsNullOrEmpty(path) || !path.StartsWith("Icons/")) return path;
        if (path.IndexOf('/', 6) >= 0) return path;   // papkasi yozilgan yo'l — o'zgartirmaymiz
        if (map == null) Build();
        string name = path.Substring(path.LastIndexOf('/') + 1);
        return map.TryGetValue(name, out var full) ? full : path;
    }

    public static void Reload() { map = null; }

    static void Build()
    {
        map = new Dictionary<string, string>();
        var ta = Resources.Load<TextAsset>("icon_index");
        if (ta == null) return;
        foreach (var line in ta.text.Split('\n'))
        {
            string l = line.Trim();
            if (l.Length == 0) continue;
            map[l.Substring(l.LastIndexOf('/') + 1)] = l;
        }
        Resources.UnloadAsset(ta);
    }
}