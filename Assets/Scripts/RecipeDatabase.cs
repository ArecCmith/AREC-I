using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

public class Ingredient
{
    public string key;
    public int amount;
    public bool isTag;   // true: "@wood" = har qanday yog'och
}

public class RecipeDef
{
    public string id, result, unlock, station;
    public string cat = "";      // ustaxona bo'limi (bo'sh bo'lsa, natijaning turiga qarab)
    public int count = 1;
    public int unlockLevel = 1;
    public int order = 9999;     // «Hammasi» va «Chizmalar»dagi o'rni: yangi o'yinchi avval yasay oladiganlari oldinda
    public float time;
    public List<Ingredient> ingredients = new List<Ingredient>();
    public List<string> needs = new List<string>();   // asboblar va stansiyalar: cut, toolkit, fire, stove...
}

public static class RecipeDatabase
{
    static List<RecipeDef> list, byOrder;

    public static IReadOnlyList<RecipeDef> All
    {
        get { Load(); return list; }
    }

    // osonidan qiyiniga (order ustuni); All esa fayldagi tartib, bo'limlar ichida shu ishlatiladi
    public static IReadOnlyList<RecipeDef> ByOrder
    {
        get
        {
            Load();
            if (byOrder == null)
            {
                byOrder = new List<RecipeDef>(list);
                byOrder.Sort((a, b) => a.order != b.order ? a.order.CompareTo(b.order) : list.IndexOf(a).CompareTo(list.IndexOf(b)));
            }
            return byOrder;
        }
    }

    public static RecipeDef Get(string id)
    {
        Load();
        foreach (var r in list) if (r.id == id) return r;
        return null;
    }

    // Shu narsani bittadan yasaydigan retsept (ajratish uchun)
    public static RecipeDef ForResult(string itemId)
    {
        Load();
        foreach (var r in list) if (r.result == itemId && r.count == 1) return r;
        return null;
    }

    public static void Load()
    {
        if (list != null) return;
        list = new List<RecipeDef>();

        var ta = Resources.Load<TextAsset>("Data/recipes");
        if (ta == null)
        {
            Debug.LogError("recipes.csv topilmadi: Assets/Resources/Data/recipes.csv");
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

            var r = new RecipeDef
            {
                id = S(c, map, "id"),
                result = S(c, map, "result"),
                unlock = S(c, map, "unlock"),
                cat = S(c, map, "cat").ToLowerInvariant()
            };
            int n;
            if (int.TryParse(S(c, map, "count"), out n)) r.count = Mathf.Max(1, n);
            if (int.TryParse(S(c, map, "level"), out n)) r.unlockLevel = Mathf.Max(1, n);
            if (int.TryParse(S(c, map, "order"), out n)) r.order = n;
            float t;
            if (float.TryParse(S(c, map, "time"), NumberStyles.Float, CultureInfo.InvariantCulture, out t)) r.time = Mathf.Max(0f, t);
            r.station = S(c, map, "station").ToLowerInvariant();
            foreach (var s in r.station.Split('|')) if (s.Trim().Length > 0) r.needs.Add(s.Trim());

            if (string.IsNullOrEmpty(r.id) || ItemDatabase.Get(r.result) == null)
            {
                Debug.LogWarning("recipes.csv " + (li + 1) + "-qator: id bo'sh yoki natija topilmadi: " + r.result);
                continue;
            }

            foreach (var part in S(c, map, "ingredients").Split(';'))
            {
                string p = part.Trim();
                if (p.Length == 0) continue;
                string[] kv = p.Split(':');
                var ing = new Ingredient { amount = 1 };
                ing.isTag = kv[0].StartsWith("@");
                ing.key = ing.isTag ? kv[0].Substring(1).Trim().ToLowerInvariant() : kv[0].Trim();
                if (kv.Length > 1) int.TryParse(kv[1].Trim(), out ing.amount);
                ing.amount = Mathf.Max(1, ing.amount);
                if (!ing.isTag && ItemDatabase.Get(ing.key) == null)
                {
                    Debug.LogWarning("recipes.csv " + (li + 1) + "-qator: noma'lum material " + ing.key);
                    continue;
                }
                r.ingredients.Add(ing);
            }
            list.Add(r);
        }
        Debug.Log("Retseptlar yuklandi: " + list.Count);
    }

    static string S(string[] c, Dictionary<string, int> m, string key)
    {
        int i;
        return m.TryGetValue(key, out i) && i < c.Length ? c[i].Trim() : "";
    }
}