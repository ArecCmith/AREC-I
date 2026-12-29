using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

// O'yin nomi va ikonkasini bitta bosishda qo'yadi: Tools > O'yin nomi va ikonkasini qo'yish
public static class GameIconSetup
{
    const string Folder = "Assets/Art/Icon/";
    const string GameName = "A.R.E.C. Survival";

    [MenuItem("Tools/O'yin nomi va ikonkasini qo'yish")]
    static void Run()
    {
        var main = Load("icon_512.png");
        var round = Load("icon_round.png");
        var back = Load("icon_background.png");
        var front = Load("icon_foreground.png");
        if (main == null || round == null || back == null || front == null)
        {
            EditorUtility.DisplayDialog("Ikonka", "Rasmlar topilmadi: " + Folder, "OK");
            return;
        }

        PlayerSettings.SetIcons(NamedBuildTarget.Unknown, new[] { main }, IconKind.Any);

        var target = NamedBuildTarget.Android;
        int count = 0;
        foreach (var kind in PlayerSettings.GetSupportedIconKinds(target))
        {
            bool isRound = kind.ToString().ToLowerInvariant().Contains("round");
            var icons = PlayerSettings.GetPlatformIcons(target, kind);
            foreach (var icon in icons)
            {
                if (icon.maxLayerCount >= 2)        // adaptive: orqa fon + oldingi rasm
                {
                    icon.SetTexture(back, 0);
                    icon.SetTexture(front, 1);
                }
                else icon.SetTexture(isRound ? round : main, 0);
                count++;
            }
            PlayerSettings.SetPlatformIcons(target, kind, icons);
        }

        Rename();
        AssetDatabase.SaveAssets();
        Debug.Log("Tayyor: nomi \"" + PlayerSettings.productName + "\", Android ikonkalari " + count + " ta");
        EditorUtility.DisplayDialog("Ikonka", "Nom va ikonka qo'yildi.\nAndroid ikonkalari: " + count + " ta", "OK");
    }

    // Kompyuterdagi saqlanma papkasi o'yin nomiga bog'liq: nom o'zgarsa, eski saqlanma yangi papkaga nusxalanadi
    static void Rename()
    {
        if (PlayerSettings.productName == GameName) return;
        string from = Application.persistentDataPath;
        string to = Path.Combine(Path.GetDirectoryName(from), GameName);
        PlayerSettings.productName = GameName;
        try
        {
            if (!Directory.Exists(from)) return;
            Directory.CreateDirectory(to);
            foreach (var f in Directory.GetFiles(from, "save*"))
            {
                string dst = Path.Combine(to, Path.GetFileName(f));
                if (!File.Exists(dst)) File.Copy(f, dst);
            }
        }
        catch (System.Exception e) { Debug.LogWarning("Saqlanma nusxalanmadi: " + e.Message); }
    }

    static Texture2D Load(string file)
    {
        string path = Folder + file;
        var imp = AssetImporter.GetAtPath(path) as TextureImporter;
        if (imp == null) return null;
        imp.textureType = TextureImporterType.Default;
        imp.mipmapEnabled = false;
        imp.npotScale = TextureImporterNPOTScale.None;
        imp.alphaIsTransparency = true;
        imp.textureCompression = TextureImporterCompression.Uncompressed;
        imp.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }
}
