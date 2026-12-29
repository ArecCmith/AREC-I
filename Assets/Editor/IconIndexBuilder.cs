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
        var files = new List<KeyValuePair<string, string>>();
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
            files.Add(new KeyValuePair<string, string>(rel, f));
        }
        Trims(files);
        string text = sb.ToString();
        if (File.Exists(Out) && File.ReadAllText(Out) == text) return;
        File.WriteAllText(Out, text);
        AssetDatabase.ImportAsset(Out);
        IconIndex.Reload();
    }

    // Har rasmning shaffof chetsiz qismi: nom|fayl hajmi|x|y|eni|bo'yi (0..1, pastki chapdan).
    // Faqat yangi yoki o'zgargan (hajmi boshqa) rasmlar qayta o'qiladi. Telefonda bu ish qilinmaydi: o'yin tez ochiladi.
    const string TrimOut = "Assets/Resources/icon_trims.txt";

    static void Trims(List<KeyValuePair<string, string>> files)
    {
        var old = new Dictionary<string, string>();
        if (File.Exists(TrimOut))
            foreach (var line in File.ReadAllLines(TrimOut))
            {
                var c = line.Split('|');
                if (c.Length >= 6) old[c[0] + "|" + c[1]] = line;
            }
        var sb = new StringBuilder();
        foreach (var kv in files)
        {
            string ext = Path.GetExtension(kv.Value).ToLower();
            if (ext != ".png" && ext != ".jpg" && ext != ".jpeg") continue;
            string key = kv.Key + "|" + new FileInfo(kv.Value).Length, line;
            sb.Append(old.TryGetValue(key, out line) ? line : key + "|" + Measure(kv.Value)).Append('\n');
        }
        string text = sb.ToString();
        if (File.Exists(TrimOut) && File.ReadAllText(TrimOut).Replace("\r", "") == text) return;
        File.WriteAllText(TrimOut, text);
        AssetDatabase.ImportAsset(TrimOut);
        IconDatabase.ReloadTrims();
    }

    static string Measure(string file)
    {
        var t = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        t.LoadImage(File.ReadAllBytes(file));
        int w = t.width, h = t.height, x0 = w, y0 = h, x1 = -1, y1 = -1;
        var px = t.GetPixels32();
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                if (px[y * w + x].a < 20) continue;
                if (x < x0) x0 = x;
                if (x > x1) x1 = x;
                if (y < y0) y0 = y;
                if (y > y1) y1 = y;
            }
        Object.DestroyImmediate(t);
        if (x1 < 0) { x0 = y0 = 0; x1 = w - 1; y1 = h - 1; }
        return string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0:F5}|{1:F5}|{2:F5}|{3:F5}",
                             x0 / (double)w, y0 / (double)h, (x1 - x0 + 1) / (double)w, (y1 - y0 + 1) / (double)h);
    }
}