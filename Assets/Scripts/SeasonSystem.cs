using UnityEngine;

// Fasllar va qor: sanani shaderlarga uzatadi, har joydagi qor miqdorini hisoblaydi
public class SeasonSystem : MonoBehaviour
{
    public TravelController travel;
    public Texture2D biomeIdMap;   // BiomeIdMap
    public Transform mapQuad;      // BiomeGround

    [Header("Qor kengligi")]
    public float snowLatMin = 32f;    // bundan janubda tekisliklarda qor yo'q
    public float snowLatFull = 45f;   // bundan shimolda to'liq qor

    [Header("Sinov")]
    [Range(-1f, 365f)] public float testDay = -1f;   // -1 = o'yin sanasi, aks holda yilning shu kuni

    public static float DayOfYear { get; private set; }
    static float latMin = 32f, latFull = 45f;
        void Start()
    {
        if (biomeIdMap != null)
        {
            Shader.SetGlobalTexture("_SnowBiomeMap", biomeIdMap);
            Shader.SetGlobalVector("_SnowMapSize", new Vector4(biomeIdMap.width, biomeIdMap.height, 0f, 0f));
        }
    }

    void Update()
    {
        float doy;
        if (testDay >= 0f) doy = testDay;
        else
        {
            var t = GameClock.At(travel != null ? travel.Days : 0f);
            doy = t.DayOfYear - 1 + (float)t.TimeOfDay.TotalHours / 24f;
        }
        DayOfYear = doy;
        latMin = snowLatMin;
        latFull = snowLatFull;
        Shader.SetGlobalFloat("_SnowDay", doy);
        Shader.SetGlobalFloat("_SnowLatMin", snowLatMin);
        Shader.SetGlobalFloat("_SnowLatFull", snowLatFull);
        if (mapQuad != null)
        {
            Vector3 s = mapQuad.lossyScale;
            Shader.SetGlobalVector("_SnowMapRect", new Vector4(mapQuad.position.x - s.x * 0.5f, mapQuad.position.y - s.y * 0.5f, s.x, s.y));
        }
    }

    static float Smooth(float a, float b, float x)
    {
        float t = Mathf.Clamp01((x - a) / (b - a));
        return t * t * (3f - 2f * t);
    }

    // 0 = qor yo'q, 1 = to'liq qor. Ground shader ichida ham xuddi shu hisob bor.
    public static float SnowAt(float lat, float elev, int biomeId, float doy)
    {
        if (biomeId == 0) return 1f;   // qutb muzlari
        float alat = Mathf.Abs(lat);
        float d = lat < 0f ? Mathf.Repeat(doy + 182.5f, 365f) : doy;
        float t = d < 200f ? d + 365f : d;   // iyuldan iyungacha uzluksiz: 1-noyabr = 304, 1-mart = 424

        float mountain = Mathf.Clamp01((t - 304f) / 30f) * (1f - Mathf.Clamp01((t - 455f) / 30f));
        float shift = Mathf.Clamp((55f - alat) * 1.5f, -30f, 20f);   // shimolda erta, janubda kech
        float low = Mathf.Clamp01((t - (334f + shift)) / 30f) * (1f - Mathf.Clamp01((t - (424f - shift)) / 30f));

        float lowAllow = Smooth(latMin, latFull, alat);
        bool isMountain = biomeId == 1 || elev > 1800f;
        float mAllow = isMountain ? Mathf.Lerp(Smooth(3000f, 4500f, elev), 1f, Smooth(22f, 32f, alat)) : 0f;
        return Mathf.Max(mountain * mAllow, low * lowAllow);
    }
}