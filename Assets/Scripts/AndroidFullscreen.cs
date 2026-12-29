using UnityEngine;

// Telefonning tepadagi holat qatori va pastdagi tugmalarini yashiradi. Chetdan surilsa, bir zum chiqib, o'zi yo'qoladi.
// Telefonga yig'ilganda o'zi ishlaydi, sahnaga qo'yish shart emas.
public class AndroidFullscreen : MonoBehaviour
{
#if UNITY_ANDROID && !UNITY_EDITOR
    float next;
    int tries;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Create()
    {
        var go = new GameObject("AndroidFullscreen");
        DontDestroyOnLoad(go);
        go.AddComponent<AndroidFullscreen>();
    }

    void Start() { Restart(); }
    void OnApplicationFocus(bool focus) { if (focus) Restart(); }
    void OnApplicationPause(bool paused) { if (!paused) Restart(); }

    void Restart() { tries = 0; next = 0f; }

    // oyna tayyor bo'lguncha bir necha marta, keyin har 3 soniyada bir marta
    void Update()
    {
        if (Time.unscaledTime < next) return;
        next = Time.unscaledTime + (tries++ < 4 ? 0.5f : 3f);
        Hide();
    }

    static void Hide()
    {
        Screen.fullScreen = true;
        try
        {
            using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            {
                var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
                if (activity == null) return;
                activity.Call("runOnUiThread", new AndroidJavaRunnable(() =>
                {
                    try { HideOnUiThread(activity); }
                    catch (System.Exception e) { Debug.LogWarning("Holat qatori yashirilmadi: " + e.Message); }
                    activity.Dispose();
                }));
            }
        }
        catch (System.Exception e) { Debug.LogWarning("Holat qatori yashirilmadi: " + e.Message); }
    }

    static void HideOnUiThread(AndroidJavaObject activity)
    {
        int sdk;
        using (var v = new AndroidJavaClass("android.os.Build$VERSION")) sdk = v.GetStatic<int>("SDK_INT");
        using (var window = activity.Call<AndroidJavaObject>("getWindow"))
        using (var decor = window.Call<AndroidJavaObject>("getDecorView"))
        {
            window.Call("addFlags", 1024);                          // FLAG_FULLSCREEN
            if (sdk >= 30)
            {
                using (var c = decor.Call<AndroidJavaObject>("getWindowInsetsController"))
                using (var type = new AndroidJavaClass("android.view.WindowInsets$Type"))
                {
                    if (c != null)
                    {
                        c.Call("setSystemBarsBehavior", 2);         // surganda vaqtincha chiqadi
                        c.Call("hide", type.CallStatic<int>("systemBars"));
                    }
                }
            }
            decor.Call("setSystemUiVisibility", 5894);              // eski Android uchun ham: to'liq ekran
        }
    }
#endif
}
