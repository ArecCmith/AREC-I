using System.IO;
using UnityEditor;
using UnityEngine;

// Tools → Build Ground Array
// Assets/Art/Ground/ground_*.png → chokisiz qilib, bitta GroundArray (4x4, Texture2DArray) ga yig'adi
public static class GroundArrayTool
{
    const string Folder = "Assets/Art/Ground/";
    const string OutPath = "Assets/Art/Ground/GroundArray.png";
    const int T = 1024;
    const int Grid = 4;   // 4x4 = 16 qavat

    // 0 muz, 1 tog', 2 o'rmon, 3 botqoq, 4 tundra, 5 dasht, 6 quruq yer, 7 cho'l, 8 sahro,
    // 9 zanglagan tuproq, 10 kul, 11 zaharli botqoq, 12 qoraygan tosh
    static readonly string[] Order =
        { "ice", "mountain", "forest", "swamp", "tundra", "steppe", "barren", "desert", "sahro",
          "rad_soil", "rad_ash", "rad_swamp", "rad_rock" };

    // rang sozlamasi: Sat = to'yinganlik (1 o'zgarmas), Mul = ko'paytiruvchi
    static readonly float[] Sat = { 1f, 0.35f, 1f, 0.75f, 1f, 1f, 1f, 1f, 1f, 1f, 1f, 1f, 1f };
    static readonly Color[] Mul =
    {
        Color.white,
        new Color(0.80f, 0.77f, 0.72f),   // tog'
        Color.white,
        new Color(1.25f, 1.25f, 1.2f),    // botqoq
        Color.white, Color.white, Color.white, Color.white, Color.white,
        Color.white, Color.white, Color.white, Color.white
    };

    // radioaktiv rasm hali yo'q bo'lsa: shu oddiy teksturadan bo'yab yasaladi
    static readonly string[] FallbackSrc = { null, null, null, null, null, null, null, null, null, "steppe", "forest", "swamp", "mountain" };
    static readonly float[] FallbackSat = { 1f, 1f, 1f, 1f, 1f, 1f, 1f, 1f, 1f, 0.8f, 0.2f, 0.6f, 0.4f };
    static readonly Color[] FallbackMul =
    {
        Color.white, Color.white, Color.white, Color.white, Color.white, Color.white, Color.white, Color.white, Color.white,
                new Color(1.05f, 0.92f, 0.8f),    // zang: yumshoq, dashtga yaqin
        new Color(0.55f, 0.53f, 0.52f),   // kul
                new Color(1.5f, 0.45f, 0.38f),    // qizil suv
        new Color(0.75f, 0.58f, 0.52f)    // qoraygan tosh
    };

    [MenuItem("Tools/Build Ground Array")]
    static void Build()
    {
        int AW = T * Grid;
        var atlas = new Color32[AW * AW];
        for (int i = 0; i < Order.Length; i++)
        {
            string path = Folder + "ground_" + Order[i] + ".png";
            float sat = Sat[i];
            Color mul = Mul[i];
            if (!File.Exists(path))
            {
                if (FallbackSrc[i] == null) { Debug.LogError("Topilmadi: " + path); EditorUtility.ClearProgressBar(); return; }
                Debug.LogWarning(path + " yo'q, vaqtincha ground_" + FallbackSrc[i] + " dan bo'yab yasaldi");
                path = Folder + "ground_" + FallbackSrc[i] + ".png";
                sat = FallbackSat[i];
                mul = FallbackMul[i];
            }
            var src = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            src.LoadImage(File.ReadAllBytes(path));
            Color32[] tile = MakeTile(src, sat, mul);
            int col = i % Grid, rowTop = i / Grid;
            int ox = col * T, oy = (Grid - 1 - rowTop) * T;
            for (int y = 0; y < T; y++)
                System.Array.Copy(tile, y * T, atlas, (oy + y) * AW + ox, T);
            EditorUtility.DisplayProgressBar("Ground Array", Order[i], (i + 1f) / Order.Length);
        }
        EditorUtility.ClearProgressBar();

        var tex = new Texture2D(AW, AW, TextureFormat.RGBA32, false);
        tex.SetPixels32(atlas);
        tex.Apply();
        File.WriteAllBytes(OutPath, tex.EncodeToPNG());
        AssetDatabase.ImportAsset(OutPath);

        var imp = (TextureImporter)AssetImporter.GetAtPath(OutPath);
        var s = new TextureImporterSettings();
        imp.ReadTextureSettings(s);
        s.textureType = TextureImporterType.Default;
        s.textureShape = TextureImporterShape.Texture2DArray;
        s.flipbookColumns = Grid;
        s.flipbookRows = Grid;
        s.wrapMode = TextureWrapMode.Repeat;
        s.mipmapEnabled = true;
        s.filterMode = FilterMode.Trilinear;
        s.sRGBTexture = true;
        imp.SetTextureSettings(s);
        imp.maxTextureSize = 4096;
        imp.SaveAndReimport();
        Debug.Log("GroundArray tayyor: " + OutPath);
    }

    // Pastki tasmani kesadi, 1024x1024 ga keltiradi, rangni sozlaydi va chetlarini chokisiz qiladi
    static Color32[] MakeTile(Texture2D src, float sat, Color mul)
    {
        int w = src.width, h = src.height;
        int s = Mathf.Min(w, Mathf.RoundToInt(h * 0.88f));
        float x0 = (w - s) * 0.5f;
        float y0 = h - s;
        var a = new Color[T * T];
        for (int y = 0; y < T; y++)
            for (int x = 0; x < T; x++)
            {
                float u = (x0 + (x + 0.5f) * s / T) / w;
                float v = (y0 + (y + 0.5f) * s / T) / h;
                Color c = src.GetPixelBilinear(u, v);
                float g = c.r * 0.3f + c.g * 0.59f + c.b * 0.11f;
                c = Color.Lerp(new Color(g, g, g), c, sat) * mul;
                c.a = 1f;
                a[y * T + x] = c;
            }

        var outPx = new Color32[T * T];
        int half = T / 2;
        for (int y = 0; y < T; y++)
        {
            float ey = 1f - Mathf.Abs(2f * (y + 0.5f) / T - 1f);
            for (int x = 0; x < T; x++)
            {
                float ex = 1f - Mathf.Abs(2f * (x + 0.5f) / T - 1f);
                float m = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(Mathf.Min(ex, ey) * 3f));
                Color A = a[y * T + x];
                Color B = a[((y + half) % T) * T + (x + half) % T];
                outPx[y * T + x] = Color.Lerp(B, A, m);
            }
        }
        return outPx;
    }
}