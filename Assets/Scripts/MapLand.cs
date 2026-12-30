using UnityEngine;

// GroundBiomes shaderidagi egri-bugri qirg'oq chizig'ining C# nusxasi.
// Daraxtlar va shaharlar shu orqali ekranda ko'ringan qirg'oqqa aynan moslanadi.
public static class MapLand
{
    public static float Warp = 1.5f;   // GroundMat dagi "Border warp" bilan bir xil bo'lishi kerak

    static Color32[] px;
    static int W, H;

    public static void Ensure(Texture2D map)
    {
        if (px != null || map == null) return;
        Tables();
        px = map.GetPixels32();
        W = map.width;
        H = map.height;
    }

    // ---------- shovqin jadvallari ----------
    // Shader ham, bu yerdagi hisob ham bitta jadvaldan o'qiydi: qirg'oq hamma telefonda aynan bir xil chiqadi.
    const int AW = 768, AH = 384;      // yirik egrilik: butun xaritaga yetadi
    static byte[] nA, nN;              // (AW+1)x(AH+1) va 256x256
    static Texture2D texA, texN;

    static float Frac(float x) { return x - Mathf.Floor(x); }

    static float Hash21(float x, float y)
    {
        // (float) yozuvlari shart: har qurilmada bir xil yaxlitlanadi
        x = Frac((float)(x * 123.34f));
        y = Frac((float)(y * 456.21f));
        float a = (float)(x * (float)(x + 45.32f)), b = (float)(y * (float)(y + 45.32f));
        float d = (float)(a + b);
        return Frac((float)((float)(x + d) * (float)(y + d)));
    }

    // o'yin boshida (Unity ichida esa loyiha ochilganda) jadvallarni yasab, shaderga beradi
#if UNITY_EDITOR
    [UnityEditor.InitializeOnLoadMethod]
    static void InitEditor() { UnityEditor.EditorApplication.delayCall += InitNoise; }
#endif
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void InitNoise()
    {
        Tables();
        if (texA == null)
        {
            var c = new Color32[AW * AH];
            for (int y = 0; y < AH; y++)
                for (int x = 0; x < AW; x++)
                {
                    int i = y * (AW + 1) + x;
                    c[y * AW + x] = new Color32(nA[i], nA[i + 1], nA[i + AW + 1], nA[i + AW + 2]);
                }
            texA = MakeTex("MapNoiseA", AW, AH, c);
        }
        if (texN == null)
        {
            var c = new Color32[65536];
            for (int y = 0; y < 256; y++)
                for (int x = 0; x < 256; x++)
                {
                    int x1 = (x + 1) & 255, y1 = (y + 1) & 255;
                    c[y * 256 + x] = new Color32(nN[y * 256 + x], nN[y * 256 + x1], nN[y1 * 256 + x], nN[y1 * 256 + x1]);
                }
            texN = MakeTex("MapNoiseN", 256, 256, c);
        }
        Shader.SetGlobalTexture("_MapNoiseA", texA);
        Shader.SetGlobalTexture("_MapNoiseN", texN);
    }

    static Texture2D MakeTex(string name, int w, int h, Color32[] c)
    {
        var t = new Texture2D(w, h, TextureFormat.RGBA32, false, true)
        {
            name = name,
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Repeat,
            hideFlags = HideFlags.HideAndDontSave
        };
        t.SetPixels32(c);
        t.Apply(false, true);
        return t;
    }

    static void Tables()
    {
        if (nA != null) return;
        var a = new byte[(AW + 1) * (AH + 1)];
        for (int y = 0; y <= AH; y++)
            for (int x = 0; x <= AW; x++)
                a[y * (AW + 1) + x] = (byte)(Hash21(x, y) * 255f + 0.5f);
        nN = new byte[65536];
        uint s = 12345;
        unchecked
        {
            for (int i = 0; i < nN.Length; i++)
            {
                s = s * 1664525u + 1013904223u;
                nN[i] = (byte)(s >> 24);
            }
        }
        nA = a;
    }

    static float Mix(float a, float b, float c, float d, float fx, float fy)
    {
        float ux = fx * fx * (3f - 2f * fx), uy = fy * fy * (3f - 2f * fy);
        float p = a + (b - a) * ux, q = c + (d - c) * ux;
        return (p + (q - p) * uy) / 255f;
    }

    static float NoiseA(float x, float y)
    {
        int ix = Mathf.FloorToInt(x), iy = Mathf.FloorToInt(y);
        float fx = x - ix, fy = y - iy;
        int i = Mathf.Clamp(iy, 0, AH - 1) * (AW + 1) + Mathf.Clamp(ix, 0, AW - 1);
        return Mix(nA[i], nA[i + 1], nA[i + AW + 1], nA[i + AW + 2], fx, fy);
    }

    static float NoiseN(float x, float y)
    {
        int ix = Mathf.FloorToInt(x), iy = Mathf.FloorToInt(y);
        float fx = x - ix, fy = y - iy;
        int x0 = ix & 255, x1 = (ix + 1) & 255, y0 = (iy & 255) * 256, y1 = ((iy + 1) & 255) * 256;
        return Mix(nN[y0 + x0], nN[y0 + x1], nN[y1 + x0], nN[y1 + x1], fx, fy);
    }

    static float LandPx(int x, int y)
    {
        x = ((x % W) + W) % W;
        y = Mathf.Clamp(y, 0, H - 1);
        return px[y * W + x].a > 127 ? 1f : 0f;
    }

    // 0..1: shu nuqtada quruqlik ulushi (shaderdagi wsum)
    public static float LandAt(float u, float v)
    {
        if (px == null) return 1f;
        float tx, ty;
        Bend(u, v, out tx, out ty);
        float px0 = tx - 0.5f, py0 = ty - 0.5f;
        int bx = Mathf.FloorToInt(px0), by = Mathf.FloorToInt(py0);
        float fx = px0 - bx, fy = py0 - by;
        float l00 = LandPx(bx, by), l10 = LandPx(bx + 1, by), l01 = LandPx(bx, by + 1), l11 = LandPx(bx + 1, by + 1);
        return Mathf.Lerp(Mathf.Lerp(l00, l10, fx), Mathf.Lerp(l01, l11, fx), fy);
    }

    // 1 = botqoqlik, 2 = o'rmon, 0 = qolgan hammasi (dasht)
    public static int Kind(int id) { return id == 3 ? 1 : id == 2 ? 2 : 0; }

    static Color32 Px(int x, int y)
    {
        x = ((x % W) + W) % W;
        return px[Mathf.Clamp(y, 0, H - 1) * W + x];
    }

    // ekranda shu nuqtadagi radiatsiya kuchi (0 = toza)
    public static int RadAt(float u, float v)
    {
        if (px == null) return 0;
        float tx, ty;
        Bend(u, v, out tx, out ty);
        return Px(Mathf.FloorToInt(tx), Mathf.FloorToInt(ty)).b;
    }

    // shaderdagi egri-bugri surilish
    static void Bend(float u, float v, out float tx, out float ty)
    {
        tx = u * W; ty = v * H;
        float wx = tx * 0.35f, wy = ty * 0.35f;
        tx += ((NoiseA(wx, wy) - 0.5f) * 2f + (NoiseN(wx * 4f, wy * 4f) - 0.5f) * 0.6f) * Warp;
        ty += ((NoiseA(wx + 17.3f, wy + 17.3f) - 0.5f) * 2f + (NoiseN(wx * 4f + 5.1f, wy * 4f + 5.1f) - 0.5f) * 0.6f) * Warp;
    }

    // ekranda shu nuqtada qaysi biom ko'rinadi (shaderdagi bilan bir xil egri chegara). Suvda false
    public static bool Biome(float u, float v, out int id, out float elev, out bool rad)
    {
        id = 0; elev = 0f; rad = false;
        if (px == null) return false;
        float tx, ty;
        Bend(u, v, out tx, out ty);
        rad = Px(Mathf.FloorToInt(tx), Mathf.FloorToInt(ty)).b > 0;
        int bx = Mathf.FloorToInt(tx - 0.5f), by = Mathf.FloorToInt(ty - 0.5f);
        float fx = tx - 0.5f - bx, fy = ty - 0.5f - by;
        float w0 = 0f, w1 = 0f, w2 = 0f;
        for (int k = 0; k < 4; k++)
        {
            Color32 c = Px(bx + (k & 1), by + (k >> 1));
            if (c.a < 128) continue;
            float w = ((k & 1) == 1 ? fx : 1f - fx) * ((k >> 1) == 1 ? fy : 1f - fy);
            int kd = Kind(Mathf.Min(c.r / 16, 8));
            if (kd == 1) w1 += w; else if (kd == 2) w2 += w; else w0 += w;
        }
        if (w0 + w1 + w2 <= 0f) return false;
        int kind = w1 > w0 + w2 ? 1 : w2 > w0 ? 2 : 0;
        float best = -1f;
        for (int k = 0; k < 4; k++)
        {
            Color32 c = Px(bx + (k & 1), by + (k >> 1));
            int n = Mathf.Min(c.r / 16, 8);
            if (c.a < 128 || Kind(n) != kind) continue;
            float w = ((k & 1) == 1 ? fx : 1f - fx) * ((k >> 1) == 1 ? fy : 1f - fy);
            if (w > best) { best = w; id = n; elev = c.g / 255f * 6400f; }
        }
        return true;
    }

    // atrof (ru, rv) butunlay bitta biommi: bo'lsa chegarani tekshirish shart emas
    public static bool Uniform(float u, float v, float ru, float rv)
    {
        if (px == null) return true;
        int m = Mathf.CeilToInt(Warp * 1.3f) + 1;
        int x0 = Mathf.FloorToInt((u - ru) * W) - m, x1 = Mathf.CeilToInt((u + ru) * W) + m;
        int y0 = Mathf.FloorToInt((v - rv) * H) - m, y1 = Mathf.CeilToInt((v + rv) * H) + m;
        Color32 f = Px(x0, y0);
        if (f.a < 128) return false;
        int kd = Kind(f.r / 16);
        for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                Color32 c = Px(x, y);
                if (c.a < 128 || Kind(c.r / 16) != kd || (c.b > 0) != (f.b > 0)) return false;
            }
        return true;
    }

    // to'rtburchak hudud: 1 = hammasi quruqlik, -1 = hammasi suv, 0 = aralash (qirg'oq)
    public static int Area(float u0, float v0, float u1, float v1)
    {
        if (px == null) return 1;
        int m = Mathf.CeilToInt(Warp * 1.3f) + 1;   // qirg'oq egri-bugriligi shuncha katakka suriladi
        int x0 = Mathf.FloorToInt(u0 * W) - m, x1 = Mathf.CeilToInt(u1 * W) + m;
        int y0 = Mathf.FloorToInt(v0 * H) - m, y1 = Mathf.CeilToInt(v1 * H) + m;
        bool dry = false, wet = false;
        for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                if (LandPx(x, y) > 0.5f) dry = true; else wet = true;
                if (dry && wet) return 0;
            }
        return dry ? 1 : -1;
    }

    // doira ichida ekranda ko'rinadigan quruqlik ulushi, 0..1 (km: radius)
    public static float Share(float lat, float lon, float km)
    {
        const int N = 8;
        int all = 0, dry = 0;
        float r = km / 111f;
        for (int y = -N; y <= N; y++)
            for (int x = -N; x <= N; x++)
            {
                if (x * x + y * y > N * N) continue;
                all++;
                if (IsLand((lon + r * x / N + 180f) / 360f, (lat + r * y / N + 90f) / 180f)) dry++;
            }
        return (float)dry / all;
    }

    // ekranda quruqlik ko'rinadimi
    public static bool IsLand(float u, float v) { return LandAt(u, v) > 0.45f; }
}