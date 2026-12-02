using UnityEngine;

[ExecuteAlways]
[RequireComponent(typeof(MeshRenderer))]
public class BiomeMaskBuilder : MonoBehaviour
{
    public int maskSize = 256;
    public float noiseScale = 3f;   // niqobdagi dog'lar soni
    public float gain = 3f;         // chegara keskinligi
    [Range(-0.5f, 0.5f)] public float bias = 0f;  // cho'l ulushi (+ ko'proq cho'l)
    public int seed = 1;

    Texture2D mask;
    MaterialPropertyBlock block;

    void OnEnable() { Build(); }
    void OnDisable() { Cleanup(); }

    void OnValidate()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.delayCall += () => { if (this != null) Build(); };
#endif
    }

    void Cleanup()
    {
        if (mask != null)
        {
            if (Application.isPlaying) Destroy(mask); else DestroyImmediate(mask);
        }
    }

    void Build()
    {
        Cleanup();
        int s = Mathf.Clamp(maskSize,16, 2048);
        mask = new Texture2D(s, s, TextureFormat.RGBA32, false, true); // linear
        mask.hideFlags = HideFlags.HideAndDontSave;
        mask.wrapMode = TextureWrapMode.Clamp;
        mask.filterMode = FilterMode.Bilinear;

        float off = 1000f + seed * 37.1f;
        var px = new Color[s * s];
        for (int y = 0; y < s; y++)
        { 
            for (int x = 0; x < s; x++)
            {
                float n = Mathf.PerlinNoise(off + x / (float)s * noiseScale,
                                            off + y / (float)s * noiseScale);
                float m = Mathf.Clamp01((n - 0.5f) * gain + 0.5f + bias);
                px[y * s + x] = new Color(m, m, m, 1f);
            }
        }
        mask.SetPixels(px);
        mask.Apply();

        if (block == null) block = new MaterialPropertyBlock();
        var r = GetComponent<MeshRenderer>();
        r.GetPropertyBlock(block);
        block.SetTexture("_BiomeMap", mask);
        r.SetPropertyBlock(block);
    }
}