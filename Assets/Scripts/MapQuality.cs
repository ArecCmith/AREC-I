using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

// Telefonda kadr tezligini ushlab turadi:
// 1) butun ekranni yopadigan oyna ochiqligida orqadagi xarita chizilmaydi;
// 2) videokarta ulgurmasa, xarita sal kichikroq o'lchamda chiziladi (tugma va yozuvlar doim tiniq).
// Topilgan o'lcham eslab qolinadi. O'zi yaratiladi, sahnaga qo'yish shart emas.
public class MapQuality : MonoBehaviour
{
    static MapQuality inst;
    public static float Scale { get; private set; } = 1f;

    Camera cam;
    int mask;
    Color back;
    bool hidden;
    Inventory inventory;
    GroundSystem ground;
    CraftingSystem crafting;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Create()
    {
        if (inst != null) return;
        var go = new GameObject("MapQuality");
        DontDestroyOnLoad(go);
        inst = go.AddComponent<MapQuality>();
    }

    void OnEnable() { SceneManager.sceneLoaded += OnScene; }
    void OnDisable() { SceneManager.sceneLoaded -= OnScene; }

    void OnScene(Scene s, LoadSceneMode m)
    {
        cam = null;
        hidden = false;
        inventory = FindFirstObjectByType<Inventory>();
        ground = FindFirstObjectByType<GroundSystem>();
        crafting = FindFirstObjectByType<CraftingSystem>();
        if (inventory != null) StartSession();
    }

    void Update()
    {
        if (inventory == null) return;          // bosh menyu
        if (cam == null)
        {
            cam = Camera.main;
            if (cam == null) return;
            mask = cam.cullingMask;
            back = cam.backgroundColor;
        }
        bool hide = inventory.IsOpen || (ground != null && ground.IsOpen) || (crafting != null && crafting.IsOpen);
        if (hide != hidden)
        {
            hidden = hide;
            cam.cullingMask = hide ? 0 : mask;
            cam.backgroundColor = hide ? new Color(0.07f, 0.06f, 0.05f, 1f) : back;
            ResetMeasure(0.5f);
        }
#if !UNITY_EDITOR
        Measure();
#endif
    }

    // ---------- o'lchamni moslash ----------

    float skipUntil, sum, before, goodTime;
    int count;
    bool locked;        // kichraytirish foyda bermadi: gap videokartada emas

    static int Q { get { return GameSettings.Quality; } }
    static float Low { get { return Q == 0 ? 0.45f : 0.55f; } }
    static float High { get { return Q == 0 ? 0.6f : Q == 1 ? 0.75f : 1f; } }
    static string Key { get { return "map_scale_" + Q + "_" + GameSettings.Fps; } }

    // sozlama o'zgarganda ham chaqiriladi
    public static void Refresh()
    {
        Apply(PlayerPrefs.GetFloat(Key, Mathf.Clamp(0.7f, Low, High)));
        if (inst != null) { inst.locked = false; inst.ResetMeasure(1f); }
    }

    static void Apply(float s)
    {
        Scale = Mathf.Clamp(s, Low, High);
#if !UNITY_EDITOR
        // Editor'da qo'llanmaydi: aks holda URP asset fayli o'zgarib qoladi
        var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        if (urp != null && Mathf.Abs(urp.renderScale - Scale) > 0.001f) urp.renderScale = Scale;
#endif
    }

    // o'tgan safar bemalol ulgurgan bo'lsa, bir pog'ona tiniqroq qilib ko'radi (ulgurmagan o'lchamga qaytmaydi)
    void StartSession()
    {
        float s = PlayerPrefs.GetFloat(Key, Mathf.Clamp(0.7f, Low, High));
        float cap = PlayerPrefs.GetFloat(Key + "_cap", 9f);
        if (PlayerPrefs.GetInt(Key + "_ok", 0) == 1 && s + 0.1f < cap - 0.01f) s += 0.1f;
        PlayerPrefs.SetInt(Key + "_ok", 0);
        Apply(s);
        locked = false;
        goodTime = 0f;
        before = 0f;
        ResetMeasure(6f);       // yuklanish tugasin
    }

    void ResetMeasure(float wait)
    {
        skipUntil = Time.unscaledTime + wait;
        sum = 0f;
        count = 0;
    }

    void Measure()
    {
        float dt = Time.unscaledDeltaTime;
        if (hidden || locked || dt > 0.25f || Time.unscaledTime < skipUntil) return;
        sum += dt;
        count++;
        if (sum < 1.5f || count < 10) return;

        float avg = sum / count, goal = 1f / Mathf.Max(20, GameSettings.Fps);
        if (before > 0f && avg > before * 0.95f)        // kichraytirdik, lekin tezlashmadi
        {
            locked = true;
            Apply(Scale / 0.85f);
        }
        else if (avg > goal * 1.15f && Scale > Low + 0.01f)
        {
            PlayerPrefs.SetFloat(Key + "_cap", Scale);
            before = avg;
            Apply(Scale * 0.85f);
            PlayerPrefs.SetFloat(Key, Scale);
            goodTime = 0f;
            ResetMeasure(0.7f);
            return;
        }
        else
        {
            before = 0f;
            goodTime = avg < goal * 1.08f ? goodTime + sum : 0f;
            if (goodTime > 60f)
            {
                goodTime = 0f;
                PlayerPrefs.SetFloat(Key, Scale);
                PlayerPrefs.SetInt(Key + "_ok", 1);
            }
        }
        ResetMeasure(0f);
    }
}
