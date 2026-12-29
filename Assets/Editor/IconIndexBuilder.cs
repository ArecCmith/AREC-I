using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

// Icons ichida rasm qo'shilsa / o'chirilsa / ko'chirilsa ro'yxatni o'zi yangilaydi
public class IconIndexBuilder : AssetPostprocessor
{
    const string Root = "Assets/Resources/Icons";
    const string Out = "Assets/Resources/icon_index.txt";
    static readonly string[] Ext = { ".png", ".jpg", ".jpeg", ".psd", ".tga" };

    static void OnPostprocessAllAssets(string[] imp, string[] del, string[] mov, string[] movFrom)
    {
        if (imp.Concat(del).Concat(mov).Concat(movFrom).Any(p => p.StartsWith(Root)))
            Build();
    }

    [MenuItem("Tools/Ikonkalar/Ro'yxatni yangilash")]
    public static void Build()
    {
        if (!Directory.Exists(Root)) return;
        var sb = new StringBuilder();
        var seen = new Dictionary<string, string>();
        foreach (var f in Directory.GetFiles(Root, "*.*", SearchOption.AllDirectories).OrderBy(x => x))
        {
            string ext = Path.GetExtension(f).ToLower();
            if (!Ext.Contains(ext)) continue;
            string rel = f.Replace('\\', '/').Substring("Assets/Resources/".Length);
            rel = rel.Substring(0, rel.Length - ext.Length);
            string name = rel.Substring(rel.LastIndexOf('/') + 1);
            if (seen.TryGetValue(name, out var other))
                Debug.LogWarning($"Ikonka nomi takrorlangan: {name}  ({other}  va  {rel})");
            seen[name] = rel;
            sb.Append(rel).Append('\n');
        }
        string text = sb.ToString();
        if (File.Exists(Out) && File.ReadAllText(Out) == text) return;
        File.WriteAllText(Out, text);
        AssetDatabase.ImportAsset(Out);
        IconIndex.Reload();
    }
}