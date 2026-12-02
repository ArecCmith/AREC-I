using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

// Rasmi yo'q narsalar va dushmanlar ro'yxati (Tools → Missing Icons)
public static class MissingIconsTool
{
    const string Dir = "Assets/Resources/Icons/";

    [MenuItem("Tools/Missing Icons")]
    static void Run()
    {
        ItemDatabase.Load();
        EncounterDatabase.Load();

        var items = new List<string>();
        foreach (var d in ItemDatabase.All)
        {
            string key = IconDatabase.TagValue(d, "icon") ?? d.id;
            bool fromEnemy = d.id.EndsWith("_carcass") &&
                 File.Exists(Dir + "enemy_" + d.id.Substring(0, d.id.Length - 8) + ".png");
            if (!fromEnemy && !File.Exists(Dir + "item_" + key + ".png")) items.Add(d.id + "  (" + d.name + ", " + d.type + ")");
        }

        var enemies = new List<string>();
        var seen = new HashSet<string>();
        foreach (var e in EncounterDatabase.All)
            foreach (var m in e.members)
                if (seen.Add(m.enemy.id) && !File.Exists(Dir + "enemy_" + (string.IsNullOrEmpty(m.enemy.icon) ? m.enemy.id : m.enemy.icon) + ".png"))
                    enemies.Add(m.enemy.id + "  (" + m.enemy.name + ")");

        var sb = new StringBuilder();
        sb.AppendLine("RASMI YO'Q NARSALAR: " + items.Count);
        foreach (var s in items) sb.AppendLine("  item_" + s);
        sb.AppendLine();
        sb.AppendLine("RASMI YO'Q DUSHMANLAR: " + enemies.Count);
        foreach (var s in enemies) sb.AppendLine("  enemy_" + s);

        File.WriteAllText("MissingIcons.txt", sb.ToString());
        Debug.Log("Rasmi yo'q: narsalar " + items.Count + ", dushmanlar " + enemies.Count +
                  ". To'liq ro'yxat loyiha papkasida: MissingIcons.txt");
    }
}