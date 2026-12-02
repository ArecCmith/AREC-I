using System.IO;
using UnityEditor;
using UnityEngine;

public class BiomeMapTool : EditorWindow
{
    string sourcePath = "D:/Unity/SourceData/world.jpg";
    string outputPath = "Assets/Art/BiomeMap.png";
    string debugPath = "Assets/Art/BiomeDebug.png";
    int outWidth = 1024;
    int outHeight = 512;
    int blurRadius = 4;

    int waterMargin = 20;
    int iceBrightness = 200;
    int desertRG = 18;
    int desertRB = 45;
    float forestDark = 0.42f;
    float tundraSat = 0.22f;

    const int Biomes = 5; // 0 cho'l, 1 dasht, 2 o'rmon, 3 tundra, 4 muz

    [MenuItem("Tools/Biome Map Maker")]
    static void Open()
    {
        GetWindow<BiomeMapTool>("Biome Map Maker");
    }

    void OnGUI()
    {
        EditorGUILayout.LabelField("Biom xaritasini yaratish", EditorStyles.boldLabel);
        sourcePath = EditorGUILayout.TextField("Source image", sourcePath);
        outputPath = EditorGUILayout.TextField("Biome map (output)", outputPath);
        debugPath = EditorGUILayout.TextField("Debug image (output)", debugPath);
        outWidth = EditorGUILayout.IntField("Output width", outWidth);
        outHeight = EditorGUILayout.IntField("Output height", outHeight);
        blurRadius = EditorGUILayout.IntSlider("Blur radius", blurRadius, 0, 12);

        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Aniqlash sozlamalari", EditorStyles.boldLabel);
        waterMargin = EditorGUILayout.IntSlider("Water margin", waterMargin, 0, 80);
        iceBrightness = EditorGUILayout.IntSlider("Ice brightness", iceBrightness, 150, 250);
        desertRG = EditorGUILayout.IntSlider("Desert R-G", desertRG, 0, 60);
        desertRB = EditorGUILayout.IntSlider("Desert R-B", desertRB, 0, 120);
        forestDark = EditorGUILayout.Slider("Forest darkness", forestDark, 0.2f, 0.7f);
        tundraSat = EditorGUILayout.Slider("Tundra saturation", tundraSat, 0.05f, 0.5f);

        if (GUILayout.Button("Generate")) Generate();
    }

    bool IsWater(Color32 c)
    {
        return (c.b - c.r) > waterMargin && c.r < 150;
    }

    int Classify(Color32 c)
    {
        float r = c.r, g = c.g, b = c.b;
        float mx = Mathf.Max(r, Mathf.Max(g, b));
        float mn = Mathf.Min(r, Mathf.Min(g, b));
        float v = mx / 255f;
        float sat = mx > 0f ? (mx - mn) / mx : 0f;

        if (mx > iceBrightness && sat < 0.12f) return 4;                 // muz, qor
        if (g > r + 8 && g > b + 8) return v < forestDark ? 2 : 1;       // yashil: o'rmon yoki dasht
        if (r > g && g >= b && (r - g) > desertRG && (r - b) > desertRB && v > 0.35f) return 0; // cho'l
        return sat >= tundraSat ? 1 : 3;                                  // olivkali: dasht, kulrang: tundra
    }

    static byte ToByte(float v)
    {
        return (byte)Mathf.RoundToInt(Mathf.Clamp01(v) * 255f);
    }

    void Generate()
    {
        if (!File.Exists(sourcePath))
        {
            Debug.LogError("Fayl topilmadi: " + sourcePath);
            return;
        }
        outWidth = Mathf.Clamp(outWidth, 64, 4096);
        outHeight = Mathf.Clamp(outHeight, 32, 2048);

        var src = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        if (!src.LoadImage(File.ReadAllBytes(sourcePath)))
        {
            Debug.LogError("Rasm o'qilmadi");
            return;
        }
        int sw = src.width, sh = src.height;
        Color32[] sp = src.GetPixels32();
        DestroyImmediate(src);

        int n = outWidth * outHeight;
        float[][] cnt = new float[Biomes][];
        for (int k = 0; k < Biomes; k++) cnt[k] = new float[n];
        float[] landCnt = new float[n];
        float[] landFrac = new float[n];

        for (int oy = 0; oy < outHeight; oy++)
        {
            int y0 = oy * sh / outHeight;
            int y1 = Mathf.Max(y0 + 1, (oy + 1) * sh / outHeight);
            for (int ox = 0; ox < outWidth; ox++)
            {
                int x0 = ox * sw / outWidth;
                int x1 = Mathf.Max(x0 + 1, (ox + 1) * sw / outWidth);
                int total = 0, land = 0;
                int idx = oy * outWidth + ox;
                for (int y = y0; y < y1 && y < sh; y++)
                {
                    for (int x = x0; x < x1 && x < sw; x++)
                    {
                        total++;
                        Color32 c = sp[y * sw + x];
                        if (IsWater(c)) continue;
                        land++;
                        cnt[Classify(c)][idx] += 1f;
                    }
                }
                landCnt[idx] = land;
                landFrac[idx] = total > 0 ? (float)land / total : 0f;
            }
        }

        for (int k = 0; k < Biomes; k++) cnt[k] = Blur2(cnt[k], outWidth, outHeight, blurRadius);
        landCnt = Blur2(landCnt, outWidth, outHeight, blurRadius);
        landFrac = Blur2(landFrac, outWidth, outHeight, blurRadius);

        Color32[] palette =
        {
            new Color32(222, 190, 110, 255), // cho'l
            new Color32(150, 170, 80, 255),  // dasht
            new Color32(40, 100, 45, 255),   // o'rmon
            new Color32(140, 140, 120, 255), // tundra
            new Color32(245, 248, 250, 255)  // muz
        };

        var px = new Color32[n];
        var dbg = new Color32[n];
        float[] w = new float[Biomes];
        for (int i = 0; i < n; i++)
        {
            float lc = landCnt[i];
            if (lc < 1e-3f)
            {
                for (int k = 0; k < Biomes; k++) w[k] = 0f;
                w[1] = 1f; // quruqlik yo'q joyda dasht (ahamiyatsiz)
            }
            else
            {
                for (int k = 0; k < Biomes; k++) w[k] = cnt[k][i] / lc;
            }

            px[i] = new Color32(ToByte(w[0]), ToByte(w[1]), ToByte(w[2]), ToByte(w[3]));

            int best = 0;
            for (int k = 1; k < Biomes; k++) if (w[k] > w[best]) best = k;
            dbg[i] = landFrac[i] < 0.5f ? new Color32(40, 80, 120, 255) : palette[best];
        }

        SavePng(outputPath, px, outWidth, outHeight, true);
        SavePng(debugPath, dbg, outWidth, outHeight, false);
        Debug.Log("Biom xaritasi tayyor: " + outputPath + " va " + debugPath);
    }

    static void SavePng(string assetPath, Color32[] pixels, int w, int h, bool dataTexture)
    {
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false, dataTexture);
        tex.SetPixels32(pixels);
        tex.Apply();
        byte[] png = tex.EncodeToPNG();
        DestroyImmediate(tex);

        string full = Path.GetFullPath(Path.Combine(Application.dataPath, "..", assetPath));
        Directory.CreateDirectory(Path.GetDirectoryName(full));
        File.WriteAllBytes(full, png);
        AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);

        var imp = AssetImporter.GetAtPath(assetPath) as TextureImporter;
        if (imp != null)
        {
            imp.sRGBTexture = !dataTexture;
            imp.mipmapEnabled = false;
            imp.wrapMode = TextureWrapMode.Clamp;
            imp.filterMode = dataTexture ? FilterMode.Bilinear : FilterMode.Point;
            imp.textureCompression = TextureImporterCompression.Uncompressed;
            imp.alphaSource = TextureImporterAlphaSource.FromInput;
            imp.alphaIsTransparency = false;
            imp.maxTextureSize = 4096;
            imp.SaveAndReimport();
        }
    }

    static float[] Blur2(float[] src, int w, int h, int r)
    {
        return Blur(Blur(src, w, h, r), w, h, r);
    }

    static float[] Blur(float[] src, int w, int h, int r)
    {
        if (r <= 0) return src;
        var tmp = new float[src.Length];
        var dst = new float[src.Length];
        float inv = 1f / (2 * r + 1);
        for (int y = 0; y < h; y++)
        {
            int row = y * w;
            for (int x = 0; x < w; x++)
            {
                float sum = 0f;
                for (int k = -r; k <= r; k++)
                    sum += src[row + ((x + k) % w + w) % w];
                tmp[row + x] = sum * inv;
            }
        }
        for (int x = 0; x < w; x++)
        {
            for (int y = 0; y < h; y++)
            {
                float sum = 0f;
                for (int k = -r; k <= r; k++)
                {
                    int yy = Mathf.Clamp(y + k, 0, h - 1);
                    sum += tmp[yy * w + x];
                }
                dst[y * w + x] = sum * inv;
            }
        }
        return dst;
    }
}