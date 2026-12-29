using UnityEngine;

// Bosish tugma ustida boshlanganini hamma skriptlardan oldin yozib qo'yadi (UiBlocker uchun). O'zi yaratiladi.
[DefaultExecutionOrder(-32000)]
public class UiPressWatcher : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Create()
    {
        var go = new GameObject("UiPressWatcher");
        DontDestroyOnLoad(go);
        go.AddComponent<UiPressWatcher>();
    }

    void Update() { UiBlocker.Watch(); }
}
