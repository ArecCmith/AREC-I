using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// O'yin sozlamalari: telefon xotirasida (PlayerPrefs) saqlanadi va o'yin ochilganda o'zi qo'llanadi.
public static class GameSettings
{
    // ---------- kanallar (havola bo'sh bo'lsa, tugmada "Tez orada" chiqadi) ----------
    public const string TelegramUrl = "https://t.me/arec_survival";
    public const string YouTubeUrl = "";

    public static event Action Changed;     // ovoz tizimi keyin shunga ulanadi

    // ---------- ovoz ----------
    public static bool SoundOn { get { return Get("set_sound", 1) == 1; } set { Set("set_sound", value ? 1 : 0); } }
    public static float Music { get { return PlayerPrefs.GetFloat("set_music", 0.7f); } set { SetF("set_music", value); } }
    public static float Effects { get { return PlayerPrefs.GetFloat("set_effects", 0.9f); } set { SetF("set_effects", value); } }
    public static float Nature { get { return PlayerPrefs.GetFloat("set_nature", 0.6f); } set { SetF("set_nature", value); } }

    // ---------- grafika ----------
    public static int Quality { get { return Mathf.Clamp(Get("set_quality", 2), 0, 2); } set { Set("set_quality", value); } }   // 0 past, 1 o'rta, 2 yuqori
    public static int Fps { get { return Get("set_fps", 30); } set { Set("set_fps", value); } }
    public static bool Shake { get { return Get("set_shake", 1) == 1; } set { Set("set_shake", value ? 1 : 0); } }
    public static bool KeepAwake { get { return Get("set_awake", 0) == 1; } set { Set("set_awake", value ? 1 : 0); } }

    // telefon ekrani ko'tara oladigan eng yuqori chastota (60, 90, 120...)
    static int maxRate;
    public static int MaxRate
    {
        get
        {
            if (maxRate > 0) return maxRate;
#if UNITY_ANDROID && !UNITY_EDITOR
            maxRate = 60;
            try
            {
                using (var up = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var act = up.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var sr = new AndroidJavaClass("com.arec.survival.auth.ScreenRate"))
                    maxRate = Mathf.Max(60, sr.CallStatic<int>("max", act));
            }
            catch (Exception e) { Debug.LogWarning("Ekran chastotasi aniqlanmadi: " + e.Message); }
#else
            maxRate = 120;
#endif
            return maxRate;
        }
    }

    static void SetScreenRate(int hz)
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        try
        {
            using (var up = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            using (var act = up.GetStatic<AndroidJavaObject>("currentActivity"))
            using (var sr = new AndroidJavaClass("com.arec.survival.auth.ScreenRate"))
                sr.CallStatic("set", act, hz);
        }
        catch (Exception e) { Debug.LogWarning("Ekran chastotasi o'zgarmadi: " + e.Message); }
#endif
    }

    // ---------- til ----------
    public static string Language { get { return PlayerPrefs.GetString("set_lang", "uz"); } set { PlayerPrefs.SetString("set_lang", value); Apply(); } }

    // ---------- o'yinchi ----------
    public const string DefaultName = "Omon qoluvchi";
    public static string PlayerName
    {
        get { return PlayerPrefs.GetString("player_name", DefaultName); }
        set
        {
            string n = (value ?? "").Replace("|", "").Replace(";", "").Replace("\n", " ").Trim();
            PlayerPrefs.SetString("player_name", n.Length > 0 ? n : DefaultName);
            Apply();
        }
    }

    // Shu qurilmadagi raqam. Server qo'shilganda haqiqiy akkaunt raqami bilan almashtiriladi.
    public static string PlayerId
    {
        get
        {
            string id = PlayerPrefs.GetString("player_id", "");
            if (id.Length > 0) return id;
            const string abc = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
            var bytes = Guid.NewGuid().ToByteArray();
            for (int i = 0; i < 8; i++) id += (i == 4 ? "-" : "") + abc[bytes[i] % abc.Length];
            PlayerPrefs.SetString("player_id", id);
            PlayerPrefs.Save();
            return id;
        }
    }

    static int Get(string k, int d) { return PlayerPrefs.GetInt(k, d); }
    static void Set(string k, int v) { PlayerPrefs.SetInt(k, v); Apply(); }
    static void SetF(string k, float v) { PlayerPrefs.SetFloat(k, Mathf.Clamp01(v)); Apply(); }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    public static void Apply()
    {
        AudioListener.volume = SoundOn ? 1f : 0f;
        QualitySettings.vSyncCount = 0;         // aks holda kadr tezligi cheklovi ishlamaydi
        Application.targetFrameRate = Fps;
        SetScreenRate(Mathf.Max(60, Fps));
        Screen.sleepTimeout = KeepAwake ? SleepTimeout.NeverSleep : SleepTimeout.SystemSetting;
#if !UNITY_EDITOR
        // past sifatda xarita kichikroq o'lchamda chiziladi, tugma va yozuvlar tiniq qoladi
        // (Editor'da qo'llanmaydi: aks holda URP2D asset fayli o'zgarib qoladi)
        var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        if (urp != null) urp.supportsHDR = false;     // 2D o'yinga kerak emas, telefonda bekorga vaqt oladi
#endif
        MapQuality.Refresh();     // xarita o'lchami shu sifat chegarasida o'zi moslashadi
        if (Changed != null) Changed();
    }
}
