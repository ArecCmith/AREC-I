using UnityEngine;

public class WorldInfoProbe : MonoBehaviour
{
    public Camera cam;
    public Transform mapQuad;     // BiomeGround (Quad)
    public Texture2D landMap;     // LandMask
    public Texture2D biomeMap;    // BiomeMap
    public float tapMaxMove = 15f;    // piksel
    public float tapMaxTime = 0.35f;  // soniya

    string info = "Xaritaga bosing";
    Vector2 downPos;
    float downTime;

    static readonly string[] BiomeNames = { "Cho'l", "Dasht", "O'rmon", "Tundra", "Muz" };

    void Update()
    {
        if (Input.GetMouseButtonDown(0))
        {
            downPos = Input.mousePosition;
            downTime = Time.time;
        }
        if (Input.GetMouseButtonUp(0))
        {
            bool isTap = ((Vector2)Input.mousePosition - downPos).magnitude < tapMaxMove
                         && Time.time - downTime < tapMaxTime;
            if (isTap) Probe(Input.mousePosition);
        }
    }

    void Probe(Vector2 screenPos)
    {
        if (cam == null || mapQuad == null || landMap == null || biomeMap == null)
        {
            info = "Sozlash to'liq emas";
            return;
        }

        Vector3 w = cam.ScreenToWorldPoint(screenPos);
        Vector3 s = mapQuad.lossyScale;
        float u = (w.x - (mapQuad.position.x - s.x * 0.5f)) / s.x;
        float v = (w.y - (mapQuad.position.y - s.y * 0.5f)) / s.y;

        if (u < 0f || u > 1f || v < 0f || v > 1f)
        {
            info = "Xarita tashqarisi";
            return;
        }

        float lon = u * 360f - 180f;
        float lat = v * 180f - 90f;
        bool land = landMap.GetPixelBilinear(u, v).r > 0.5f;

        string biome = "Dengiz";
        if (land)
        {
            Color c = biomeMap.GetPixelBilinear(u, v);
            float[] wgt = { c.r, c.g, c.b, c.a, Mathf.Clamp01(1f - (c.r + c.g + c.b + c.a)) };
            int best = 0;
            for (int i = 1; i < 5; i++)
                if (wgt[i] > wgt[best]) best = i;
            biome = BiomeNames[best];
        }

        var region = RegionDatabase.At(lat, lon);
        info = string.Format("Kenglik: {0:0.0}°   Uzunlik: {1:0.0}°\n{2}\nBiom: {3}\nHudud: {4}",
            lat, lon, land ? "Quruqlik" : "Dengiz", biome, region != null ? region.name : "—");
    }

    void OnGUI()
    {
        if (!UiBlocker.LegacyGui) return;
        float scale = Mathf.Max(1f, Screen.dpi / 160f);
        GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
        var style = new GUIStyle(GUI.skin.box)
        {
            fontSize = 16,
            alignment = TextAnchor.UpperLeft,
            wordWrap = true
        };
        GUI.Box(new Rect(10, 10, 300, 100), info, style);
    }
}
