using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

// Tools → Build Roads: shahar va yirik shaharlarni quruqlik bo'ylab yo'llar bilan bog'laydi → Assets/Resources/Data/roads.csv
// Hisobning o'zi RoadNet.cs da: yo'llar kesishmaydi, uchrashsa qo'shiladi.
public static class RoadBuilderTool
{
    const string BiomePath = "Assets/Art/BiomeIdMap.png";
    const string OutPath = "Assets/Resources/Data/roads.csv";
    const int K = 3;        // xaritaning bitta pikseli K x K katak

    [MenuItem("Tools/Build Roads")]
    static void Build()
    {
        if (!File.Exists(BiomePath)) { Debug.LogError("Topilmadi: " + BiomePath); return; }
        var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        tex.LoadImage(File.ReadAllBytes(BiomePath));
        int w = tex.width, h = tex.height, W = w * K, H = h * K;
        Color32[] px = tex.GetPixels32();
        MapLand.Ensure(tex);

        // yurish narxi: suv (ekrandagi qirg'oq bo'yicha) o'tib bo'lmaydi, tog' va qutb qimmat
        var cost = new float[W * H];
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                float k = -1f;
                if (MapLand.IsLand((x + 0.5f) / W, (y + 0.5f) / H))
                {
                    var c = px[y / K * w + x / K];
                    k = 1f;
                    if (c.a >= 128)
                    {
                        int id = c.r / 16;
                        float elev = c.g / 255f * 6400f;
                        k = id == 1 || elev > 2500f ? 6f : elev > 1800f ? 3f : id == 3 ? 2f : id == 0 ? 4f : 1f;
                    }
                }
                cost[y * W + x] = k;
            }

        var cities = new List<RoadNet.City>();
        foreach (var c in CityData.All)
            if (c.size >= 2 || c.curated) cities.Add(new RoadNet.City { lat = c.lat, lon = c.lon, radiusKm = c.radiusKm });

        var net = new RoadNet(W, H, cost) { Progress = t => EditorUtility.DisplayProgressBar("Yo'llar", "Qurilmoqda...", t) };
        List<List<RoadNet.P>> roads;
        try { roads = net.Build(cities); }
        finally { EditorUtility.ClearProgressBar(); Object.DestroyImmediate(tex); }

        var ci = CultureInfo.InvariantCulture;
        var sb = new StringBuilder("a,b,points\n");
        for (int r = 0; r < roads.Count; r++)
        {
            sb.Append(r).Append(",0,");
            for (int i = 0; i < roads[r].Count; i++)
            {
                if (i > 0) sb.Append(';');
                sb.Append(roads[r][i].x.ToString("0.###", ci)).Append(':').Append(roads[r][i].y.ToString("0.###", ci));
            }
            sb.Append('\n');
        }
        File.WriteAllText(OutPath, sb.ToString(), new UTF8Encoding(false));
        AssetDatabase.ImportAsset(OutPath);
        Debug.Log("Yo'llar qurildi: " + roads.Count + " ta chiziq (" + cities.Count + " shahar). " + net.Report);
    }
}
