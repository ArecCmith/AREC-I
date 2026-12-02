using System.Collections.Generic;
using UnityEngine;

// Tezkor panelga qo'yilgan narsalar (ko'pi bilan 4 ta)
public class QuickSlots : MonoBehaviour
{
    public const int Max = 4;
    readonly List<string> ids = new List<string>();

    public IReadOnlyList<string> Ids { get { return ids; } }

    public static bool Allowed(ItemDef d)
    {
        return d != null && (d.type == "food" || d.type == "drink" || d.type == "med");
    }

    public bool Has(string id) { return ids.Contains(id); }

    public string Toggle(ItemDef d)
    {
        if (!Allowed(d)) return "";
        if (ids.Remove(d.id)) return d.name + " tezkor paneldan olindi";
        if (ids.Count >= Max) return "Tezkor panelda faqat " + Max + " ta joy bor";
        ids.Add(d.id);
        return d.name + " tezkor panelga qo'yildi";
    }

    public string SaveString() { return string.Join(",", ids); }

    public void LoadSave(string s)
    {
        ids.Clear();
        if (string.IsNullOrEmpty(s)) return;
        foreach (var id in s.Split(','))
            if (ids.Count < Max && Allowed(ItemDatabase.Get(id)) && !ids.Contains(id)) ids.Add(id);
    }
}
