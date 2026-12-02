using System.IO;
using UnityEditor;
using UnityEngine;

public class LandMaskTool : EditorWindow
{
    string sourcePath = "D:/Unity/SourceData/world.jpg";
    string outputPath = "Assets/Art/LandMask.png";
    int outWidth = 2048;
    int outHeight = 1024;
    int waterMargin = 20;
    int blurRadius = 6;

    [MenuItem("Tools/Land Mask Maker")]
    static void Open()
    {
        GetWindow<LandMaskTool>("Land Mask Maker");
    }

    void OnGUI()
    {
        EditorGUILayout.LabelField("Quruqlik/dengiz niqobini yaratish", EditorStyles.boldLabel);
        sourcePath = EditorGUILayout.TextField("Source image", sourcePath);
        outputPath = EditorGUILayout.TextField("Output (Assets ichida)", outputPath);
        outWidth = EditorGUILayout.IntField("Output width", outWidth);
        outHeight = EditorGUILayout.IntField("Output height", outHeight);
        waterMargin = EditorGUILayout.IntSlider("Water margin", waterMargin, 0, 80);
        blurRadius = EditorGUILayout.IntSlider("Blur radius", blurRadius, 0, 20);

        if (GUILayout.Button("Generate")) Generate();
    }

    static bool IsWater(Color32 c, int margin)
    {
        // suv: ko'k rang qizildan ancha ustun va juda yorqin emas (qor emas)
        return (c.b - c.r) > margin && c.r < 150;
    }

    void Generate()
    {
        if (!File.Exists(sourcePath))
        {
            Debug.LogError("Fayl topilmadi: " + sourcePath);
            return;
        }
        outWidth = Mathf.Clamp(outWidth, 64, 8192);
        outHeight = Mathf.Clamp(outHeight, 32, 4096);

        var src = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        if (!src.LoadImage(File.ReadAllBytes(sourcePath)))
        {
            Debug.LogError("Rasm o'qilmadi");
            return;
        }
        int sw = src.width, sh = src.height;
        Color32[] sp = src.GetPixels32();
        DestroyImmediate(src);

        float[] land = new float[outWidth * outHeight];
        for (int oy = 0; oy < outHeight; oy++)
        {
            int y0 = oy * sh / outHeight;
            int y1 = Mathf.Max(y0 + 1, (oy + 1) * sh / outHeight);
            for (int ox = 0; ox < outWidth; ox++)
            {
                int x0 = ox * sw / outWidth;
                int x1 = Mathf.Max(x0 + 1, (ox + 1) * sw / outWidth);
                int count = 0, total = 0;
                for (int y = y0; y < y1 && y < sh; y++)
                    for (int x = x0; x < x1 && x < sw; x++)
                    {
                        total++;
                        if (!IsWater(sp[y * sw + x], waterMargin)) count++;
                    }
                land[oy * outWidth + ox] = total > 0 ? (float)count / total : 0f;
            }
        }

        land = BoxBlur(land, outWidth, outHeight, blurRadius);
        land = BoxBlur(land, outWidth, outHeight, blurRadius);

        var outPx = new Color32[land.Length];
        for (int i = 0; i < land.Length; i++)
        {
            byte v = (byte)Mathf.RoundToInt(Mathf.Clamp01(land[i]) * 255f);
            outPx[i] = new Color32(v, v, v, 255);
        }

        var tex = new Texture2D(outWidth, outHeight, TextureFormat.RGBA32, false, true);
        tex.SetPixels32(outPx);
        tex.Apply();
        byte[] png = tex.EncodeToPNG();
        DestroyImmediate(tex);

        string full = Path.GetFullPath(Path.Combine(Application.dataPath, "..", outputPath));
        Directory.CreateDirectory(Path.GetDirectoryName(full));
        File.WriteAllBytes(full, png);
        AssetDatabase.ImportAsset(outputPath, ImportAssetOptions.ForceUpdate);

        var imp = AssetImporter.GetAtPath(outputPath) as TextureImporter;
        if (imp != null)
        {
            imp.sRGBTexture = false;
            imp.mipmapEnabled = false;
            imp.wrapMode = TextureWrapMode.Clamp;
            imp.filterMode = FilterMode.Bilinear;
            imp.textureCompression = TextureImporterCompression.Uncompressed;
            imp.maxTextureSize = 4096;
            imp.SaveAndReimport();
        }
        Debug.Log("Niqob tayyor: " + outputPath);
    }
    static float[] BoxBlur(float[] src, int w, int h, int r)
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
                    sum += src[row + ((x + k) % w + w) % w]; // dunyo chap-o'ngga ulangan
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