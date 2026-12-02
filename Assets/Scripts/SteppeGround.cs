using UnityEngine;

[ExecuteAlways]
[RequireComponent(typeof(SpriteRenderer))]
public class SteppeGround : MonoBehaviour
{
    [Header("Ranglar")]
    public Color baseColor = new Color(0.66f, 0.65f, 0.38f);
    public Color darkColor = new Color(0.52f, 0.54f, 0.30f);
    public Color lightColor = new Color(0.78f, 0.74f, 0.46f);

    [Header("Ko'rinish")]
    public int textureSize = 256;
    public float bigScale = 4f;      // katta dog'lar
    public float fineScale = 28f;    // mayda tuzilma
    [Range(0f, 1f)] public float fineAmount = 0.3f;
    public float contrast = 2.5f;
    public int seed = 1;

    [Header("Maydon")]
    public float tileWorldSize = 4f; // bitta tekstura necha birlikni egallaydi
    public Vector2 areaSize = new Vector2(60f, 60f);

    Texture2D tex;
    Sprite sprite;

    void OnEnable() { Build(); }

    void OnValidate()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.delayCall += () => { if (this != null) Build(); };
#endif
    }

    void OnDisable() { Cleanup(); }

    void Cleanup()
    {
        if (sprite != null) { if (Application.isPlaying) Destroy(sprite); else DestroyImmediate(sprite); }
        if (tex != null) { if (Application.isPlaying) Destroy(tex); else DestroyImmediate(tex); }
    }

    float Perlin(float x, float y)
    {
        float off = 1000f + seed * 37.1f;
        return Mathf.PerlinNoise(x + off, y + off);
    }

    // chetlari bir-biriga ulanadigan (seamless) shovqin
    float Tile(float u, float v, float period)
    {
        float x = u * period, y = v * period;
        float a = Perlin(x, y);
        float b = Perlin(x - period, y);
        float c = Perlin(x - period, y - period);
        float d = Perlin(x, y - period);
        return a * (1 - u) * (1 - v) + b * u * (1 - v) + c * u * v + d * (1 - u) * v;
    }

    void Build()
    {
        Cleanup();
        int s = Mathf.Clamp(textureSize, 16, 2048);
        tex = new Texture2D(s, s, TextureFormat.RGBA32, false);
        tex.hideFlags = HideFlags.HideAndDontSave;
        tex.wrapMode = TextureWrapMode.Repeat;
        tex.filterMode = FilterMode.Bilinear;

        var px = new Color[s * s];
        for (int y = 0; y < s; y++)
        {
            for (int x = 0; x < s; x++)
            {
                float u = x / (float)s, v = y / (float)s;
                float t = Tile(u, v, bigScale) * (1f - fineAmount) + Tile(u, v, fineScale) * fineAmount;
                t = Mathf.Clamp01((t - 0.5f) * contrast + 0.5f);
                Color c = t < 0.5f
                    ? Color.Lerp(darkColor, baseColor, t * 2f)
                    : Color.Lerp(baseColor, lightColor, (t - 0.5f) * 2f);
                px[y * s + x] = c;
            }
        }
        tex.SetPixels(px);
        tex.Apply();

        float ppu = s / tileWorldSize;
        sprite = Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), ppu, 0, SpriteMeshType.FullRect);
        sprite.hideFlags = HideFlags.HideAndDontSave;

        var sr = GetComponent<SpriteRenderer>();
        sr.sprite = sprite;
        sr.drawMode = SpriteDrawMode.Tiled;
        sr.size = areaSize;
    }
}