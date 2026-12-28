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
        px = map.GetPixels32();
        W = map.width;
        H = map.height;
    }

    static float Frac(float x) { return x - Mathf.Floor(x); }

    static float Hash21(float x, float y)
    {
        x = Frac(x * 123.34f);
        y = Frac(y * 456.21f);
        float d = x * (x + 45.32f) + y * (y + 45.32f);
        x += d;
        y += d;
        return Frac(x * y);
    }

    static float VNoise(float x, float y)
    {
        float ix = Mathf.Floor(x), iy = Mathf.Floor(y);
        float fx = x - ix, fy = y - iy;
        float a = Hash21(ix, iy), b = Hash21(ix + 1f, iy), c = Hash21(ix, iy + 1f), d = Hash21(ix + 1f, iy + 1f);
        float ux = fx * fx * (3f - 2f * fx), uy = fy * fy * (3f - 2f * fy);
        return Mathf.Lerp(Mathf.Lerp(a, b, ux), Mathf.Lerp(c, d, ux), uy);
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
        float tx = u * W, ty = v * H;
        float wx = tx * 0.35f, wy = ty * 0.35f;
        tx += (VNoise(wx, wy) - 0.5f) * 2f * Warp;
        ty += (VNoise(wx + 17.3f, wy + 17.3f) - 0.5f) * 2f * Warp;
        tx += (VNoise(wx * 4f, wy * 4f) - 0.5f) * 0.6f * Warp;
        ty += (VNoise(wx * 4f + 5.1f, wy * 4f + 5.1f) - 0.5f) * 0.6f * Warp;
        float px0 = tx - 0.5f, py0 = ty - 0.5f;
        int bx = Mathf.FloorToInt(px0), by = Mathf.FloorToInt(py0);
        float fx = px0 - bx, fy = py0 - by;
        float l00 = LandPx(bx, by), l10 = LandPx(bx + 1, by), l01 = LandPx(bx, by + 1), l11 = LandPx(bx + 1, by + 1);
        return Mathf.Lerp(Mathf.Lerp(l00, l10, fx), Mathf.Lerp(l01, l11, fx), fy);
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

    // ekranda quruqlik ko'rinadimi
    public static bool IsLand(float u, float v) { return LandAt(u, v) > 0.45f; }
}