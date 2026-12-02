using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

// Tools → Biome Map Maker 2
// world.jpg (rang) + topo.jpg (balandlik) + LandMask (quruqlik) + biome_overrides.csv (cho'llar)
// → BiomeIdMap.png: R = biom, G = balandlik, B = radiatsiya, A = quruqlik
public class BiomeMapTool2 : EditorWindow
{
    string worldPath = @"D:\Unity\SourceData\world.jpg";
    string topoPath = @"D:\Unity\SourceData\topo.jpg";
    string landPath = "Assets/Art/LandMask.png";
    string overridesPath = "Assets/Resources/Data/biome_overrides.csv";
    int outW = 2048, outH = 1024;

    float antarcticLat = -60f;
    float iceLat = 55f;
    float iceBright = 190f;
    float mountainM = 1800f;
    float tundraLat = 58f;
    float forestDark = 0.42f;
    float desertRG = 18f, desertRB = 45f;
    float redSandRB = 65f;
    float sahroBright = 170f, cholBright = 140f;
    float swampMaxM = 450f;
    int coastGap = 4;
    float swampNoise = 0.55f;
    float swampScale = 0.06f;
    float zoneWarp = 6f;

    float radCoverage = 0.2f;   // quruqlikning qancha qismi radioaktiv
    float radScale = 0.008f;    // dog'lar o'lchami (kichikroq = kattaroq dog'lar)
    int radSeed = 7;

    class Zone
    {
        public byte biome;
        public List<Vector2> poly = new List<Vector2>();   // x = lon, y = lat
    }
    readonly List<Zone> zones = new List<Zone>();

    public static readonly string[] Names =
        { "Qutb muzlari", "Tog'lar", "O'rmon", "Botqoqlik", "Tundra", "Dasht", "Quruq yer", "Cho'l", "Sahro" };

    static readonly Color32[] DebugColors =
    {
        new Color32(245, 248, 255, 255),  // muz
        new Color32(115, 110, 105, 255),  // tog'
        new Color32(35, 85, 40, 255),     // o'rmon
        new Color32(60, 120, 105, 255),   // botqoq
        new Color32(150, 165, 140, 255),  // tundra
        new Color32(175, 175, 85, 255),   // dasht
        new Color32(150, 115, 85, 255),   // quruq yer
        new Color32(215, 180, 105, 255),  // cho'l
        new Color32(250, 225, 160, 255)   // sahro
    };

    [MenuItem("Tools/Biome Map Maker 2")]
    static void Open() { GetWindow<BiomeMapTool2>("Biome Map 2"); }

    void OnGUI()
    {
        GUILayout.Label("Manbalar", EditorStyles.boldLabel);
        worldPath = EditorGUILayout.TextField("world.jpg", worldPath);
        topoPath = EditorGUILayout.TextField("topo.jpg", topoPath);
        landPath = EditorGUILayout.TextField("LandMask", landPath);
        outW = EditorGUILayout.IntField("Kenglik (px)", outW);
        outH = EditorGUILayout.IntField("Balandlik (px)", outH);

        GUILayout.Space(8);
        GUILayout.Label("Chegaralar", EditorStyles.boldLabel);
        antarcticLat = EditorGUILayout.FloatField("Antarktida kengligi", antarcticLat);
        iceLat = EditorGUILayout.FloatField("Muz kengligi (yorqin bo'lsa)", iceLat);
        iceBright = EditorGUILayout.FloatField("Muz yorqinligi", iceBright);
        mountainM = EditorGUILayout.FloatField("Tog' balandligi (m)", mountainM);
        tundraLat = EditorGUILayout.FloatField("Tundra kengligi", tundraLat);
        forestDark = EditorGUILayout.Slider("O'rmon qorong'iligi", forestDark, 0.2f, 0.7f);
        desertRG = EditorGUILayout.FloatField("Qum R-G", desertRG);
        desertRB = EditorGUILayout.FloatField("Qum R-B", desertRB);
        redSandRB = EditorGUILayout.FloatField("Qizil qum R-B", redSandRB);
        sahroBright = EditorGUILayout.FloatField("Sahro yorqinligi", sahroBright);
        cholBright = EditorGUILayout.FloatField("Cho'l yorqinligi", cholBright);
        swampMaxM = EditorGUILayout.FloatField("Botqoq maks. balandligi", swampMaxM);
        coastGap = EditorGUILayout.IntField("Qirg'oqdan masofa (px)", coastGap);
        swampNoise = EditorGUILayout.Slider("Botqoq siyrakligi", swampNoise, 0.3f, 0.9f);
        swampScale = EditorGUILayout.FloatField("Botqoq dog' o'lchami", swampScale);
        zoneWarp = EditorGUILayout.FloatField("Zona chetlari egriligi", zoneWarp);

        GUILayout.Space(8);
        GUILayout.Label("Radioaktiv hududlar", EditorStyles.boldLabel);
        radCoverage = EditorGUILayout.Slider("Qamrov (ulush)", radCoverage, 0f, 0.5f);
        radScale = EditorGUILayout.FloatField("Dog' o'lchami", radScale);
        radSeed = EditorGUILayout.IntField("Urug' (seed)", radSeed);

        GUILayout.Space(10);
        if (GUILayout.Button("Yaratish", GUILayout.Height(36))) Generate();
    }

    static Texture2D LoadFile(string path)
    {
        if (!File.Exists(path))
        {
            Debug.LogError("Fayl topilmadi: " + path);
            return null;
        }
        var t = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        t.LoadImage(File.ReadAllBytes(path));
        return t;
    }

    void LoadZones()
    {
        zones.Clear();
        if (!File.Exists(overridesPath)) { Debug.LogWarning("biome_overrides.csv topilmadi"); return; }
        var lines = File.ReadAllLines(overridesPath);
        for (int li = 1; li < lines.Length; li++)
        {
            string line = lines[li].Trim();
            if (line.Length == 0 || line.StartsWith("#")) continue;
            string[] c = line.Split(',');
            if (c.Length < 4) continue;
            var z = new Zone();
            int b;
            if (!int.TryParse(c[2].Trim(), out b)) continue;
            z.biome = (byte)Mathf.Clamp(b, 0, Names.Length - 1);
            foreach (var p in c[3].Split(';'))
            {
                string[] ll = p.Split(':');
                float lat, lon;
                if (ll.Length == 2 &&
                    float.TryParse(ll[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out lat) &&
                    float.TryParse(ll[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out lon))
                    z.poly.Add(new Vector2(lon, lat));
            }
            if (z.poly.Count >= 3) zones.Add(z);
        }
        Debug.Log("Biom zonalari yuklandi: " + zones.Count);
    }

    static bool Inside(List<Vector2> poly, float lon, float lat)
    {
        bool inside = false;
        for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
        {
            var a = poly[i];
            var b = poly[j];
            if ((a.y > lat) != (b.y > lat) && lon < (b.x - a.x) * (lat - a.y) / (b.y - a.y) + a.x)
                inside = !inside;
        }
        return inside;
    }

    void Generate()
    {
        var world = LoadFile(worldPath);
        var topo = LoadFile(topoPath);
        var land = LoadFile(landPath);
        if (world == null || topo == null || land == null) return;
        LoadZones();

        int W = outW, H = outH, N = W * H;
        var isLand = new bool[N];
        for (int py = 0; py < H; py++)
            for (int px = 0; px < W; px++)
                isLand[py * W + px] = land.GetPixelBilinear((px + 0.5f) / W, (py + 0.5f) / H).r > 0.3f;

        // har quruqlik pikselidan dengizgacha masofa (qirg'oq tasmasini chetlab o'tish uchun)
        int maxD = Mathf.Max(1, coastGap);
        var dist = new int[N];
        var q = new Queue<int>();
        for (int i = 0; i < N; i++)
        {
            dist[i] = isLand[i] ? -1 : 0;
            if (!isLand[i]) q.Enqueue(i);
        }
        while (q.Count > 0)
        {
            int c = q.Dequeue();
            if (dist[c] >= maxD) continue;
            int cx = c % W, cy = c / W;
            for (int k = 0; k < 4; k++)
            {
                int nx = cx + (k == 0 ? 1 : k == 1 ? -1 : 0);
                int ny = cy + (k == 2 ? 1 : k == 3 ? -1 : 0);
                if (nx < 0) nx += W;
                if (nx >= W) nx -= W;
                if (ny < 0 || ny >= H) continue;
                int n = ny * W + nx;
                if (dist[n] >= 0) continue;
                dist[n] = dist[c] + 1;
                q.Enqueue(n);
            }
        }

        // 1) biomlar va balandlik
        var idPx = new Color32[N];
        var dbgPx = new Color32[N];
        var counts = new int[Names.Length];
        for (int y = 0; y < H; y++)
        {
            float lat = (y + 0.5f) / H * 180f - 90f;
            for (int x = 0; x < W; x++)
            {
                int i = y * W + x;
                if (!isLand[i])
                {
                    idPx[i] = new Color32(0, 0, 0, 0);
                    dbgPx[i] = new Color32(30, 55, 90, 255);
                    continue;
                }
                float u = (x + 0.5f) / W, v = (y + 0.5f) / H;
                Color col = world.GetPixelBilinear(u, v);
                float elev = topo.GetPixelBilinear(u, v).r * 6400f;
                bool inland = dist[i] < 0;   // qirg'oqdan coastGap pikseldan uzoq

                byte id = Classify(col, elev, lat, inland, x, y);
                if (id == 3 || id == 5 || id == 6 || id == 7 || id == 8)
                {
                    float lon = u * 360f - 180f;
                    // chegarani egri-bugri qilish uchun koordinatani shovqin bilan siljitamiz
                    float n1 = Mathf.PerlinNoise(x * 0.012f + 5.1f, y * 0.012f + 9.7f) - 0.5f;
                    float n2 = Mathf.PerlinNoise(x * 0.012f + 77.3f, y * 0.012f + 41.9f) - 0.5f;
                    float n3 = Mathf.PerlinNoise(x * 0.05f + 13.3f, y * 0.05f + 3.1f) - 0.5f;
                    float wl = lon + (n1 * 2f + n3 * 0.6f) * zoneWarp;
                    float wt = lat + (n2 * 1.4f + n3 * 0.4f) * zoneWarp;
                    foreach (var z in zones)
                        if (Inside(z.poly, wl, wt)) { id = z.biome; break; }
                }

                counts[id]++;
                idPx[i] = new Color32((byte)(id * 16 + 8), (byte)Mathf.Clamp(elev / 6400f * 255f, 0f, 255f), 0, 255);
                dbgPx[i] = DebugColors[id];
            }
        }

        // 2) radioaktiv dog'lar: quruqlikning radCoverage qismi, ko'k kanalga yoziladi (0 = toza, 1..255 = kuchi)
        var radN = new float[N];
        var samples = new List<float>();
        float o = radSeed * 13.7f;
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                int i = y * W + x;
                if (!isLand[i]) continue;
                float n = Mathf.PerlinNoise(x * radScale + o, y * radScale + o) * 0.6f
                        + Mathf.PerlinNoise(x * radScale * 2.7f + o * 2f, y * radScale * 2.7f + o * 2f) * 0.3f
                        + Mathf.PerlinNoise(x * radScale * 6.3f + o * 3f, y * radScale * 6.3f + o * 3f) * 0.1f;
                radN[i] = n;
                if ((i & 7) == 0) samples.Add(n);
            }
        int radCount = 0;
        if (samples.Count > 0 && radCoverage > 0f)
        {
            samples.Sort();
            float thr = samples[Mathf.Clamp((int)((1f - radCoverage) * samples.Count), 0, samples.Count - 1)];
            for (int i = 0; i < N; i++)
            {
                if (!isLand[i] || radN[i] <= thr) continue;
                float t = (radN[i] - thr) / Mathf.Max(1e-4f, 1f - thr);
                var c = idPx[i];
                c.b = (byte)Mathf.Clamp(1 + Mathf.RoundToInt(t * 380f), 1, 255);
                idPx[i] = c;
                dbgPx[i] = Color32.Lerp(dbgPx[i], new Color32(200, 60, 40, 255), 0.6f);
                radCount++;
            }
        }

        // 3) saqlash (radioaktiv ma'lumot yozilgandan keyin)
        Save("Assets/Art/BiomeIdMap.png", W, H, idPx, true);
        Save("Assets/Art/BiomeIdDebug.png", W, H, dbgPx, false);

        var sb = new System.Text.StringBuilder("Biom xaritasi yaratildi. ");
        for (int k = 0; k < Names.Length; k++) sb.Append(Names[k] + ": " + counts[k] + "  ");
        sb.Append(" Radioaktiv piksellar: " + radCount);
        Debug.Log(sb.ToString());
    }

    byte Classify(Color c, float elevM, float lat, bool inland, int x, int y)
    {
        float r = c.r * 255f, g = c.g * 255f, b = c.b * 255f;
        float bright = (r + g + b) / 3f;
        float alat = Mathf.Abs(lat);

        // muz: Antarktida yoki shimolda yorqin oq
        if (lat < antarcticLat || (alat > iceLat && bright > iceBright)) return 0;
        if (elevM > mountainM) return 1;

        bool desert = r - g > desertRG && r - b > desertRB;
        bool dark = bright < forestDark * 255f;
        bool greenish = g >= r - 4f;

        byte id;
        if (desert && !dark)
        {
            if (bright > sahroBright) id = 8;                              // sahro
            else if (bright > cholBright || r - b > redSandRB) id = 7;     // cho'l (qizil qum ham)
            else id = 6;                                                   // quruq yer
        }
        else if (!dark && r - b > redSandRB && r > g + 8f) id = bright > cholBright ? (byte)7 : (byte)6;   // qizil qum
        else if (dark && greenish) id = 2;                                 // o'rmon
        else if (alat > tundraLat) id = 4;                                 // tundra
        else id = 5;                                                       // dasht

        // botqoq: qirg'oqdan ichkarida, past tekisliklarda, dog'-dog'
        if ((id == 2 || id == 4 || id == 5) && inland && elevM < swampMaxM &&
            Mathf.PerlinNoise(x * swampScale + 31.7f, y * swampScale + 11.3f) > swampNoise)
            id = 3;
        return id;
    }

    static void Save(string path, int w, int h, Color32[] px, bool data)
    {
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        tex.SetPixels32(px);
        tex.Apply();
        File.WriteAllBytes(path, tex.EncodeToPNG());
        AssetDatabase.ImportAsset(path);
        var imp = AssetImporter.GetAtPath(path) as TextureImporter;
        if (imp == null) return;
        imp.mipmapEnabled = false;
        imp.textureCompression = TextureImporterCompression.Uncompressed;
        imp.maxTextureSize = 4096;
        if (data)
        {
            imp.isReadable = true;
            imp.sRGBTexture = false;
            imp.filterMode = FilterMode.Point;
            imp.alphaIsTransparency = false;
        }
        imp.SaveAndReimport();
    }
}