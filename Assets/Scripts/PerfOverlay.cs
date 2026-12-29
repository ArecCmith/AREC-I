// Telefonda sinash uchun o'lchagich: FPS, qotishlar, xotira va xatolar.
// Faqat "Development Build" bilan yig'ilgan APK da ishlaydi. Oddiy (reliz) APK da va Unity ichida umuman yo'q.
#if DEVELOPMENT_BUILD && !UNITY_EDITOR
using Unity.Profiling;
using UnityEngine;

public class PerfOverlay : MonoBehaviour
{
    const float Window = 1f;          // FPS shuncha soniyada bir yangilanadi
    const float Hitch = 0.1f;         // shundan uzun kadr qotish hisoblanadi (soniya)

    float time, worst, sinceWorst;
    int frames, hitches, errors;
    float fps, lowFps = 999f;
    string lastError = "";
    string text = "";
    bool small;
    float started;
    ProfilerRecorder mem, cpu, render, setPass, draws;
    double cpuSum, renderSum;
    GUIStyle style;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Create()
    {
        var go = new GameObject("PerfOverlay");
        DontDestroyOnLoad(go);
        go.AddComponent<PerfOverlay>();
    }

    void OnEnable()
    {
        mem = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "System Used Memory");
        cpu = ProfilerRecorder.StartNew(ProfilerCategory.Render, "CPU Main Thread Frame Time");
        render = ProfilerRecorder.StartNew(ProfilerCategory.Render, "CPU Render Thread Frame Time");
        setPass = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count");
        draws = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count");
        Application.logMessageReceived += OnLog;
        started = Time.realtimeSinceStartup;
    }

    void OnDisable()
    {
        mem.Dispose();
        cpu.Dispose();
        render.Dispose();
        setPass.Dispose();
        draws.Dispose();
        UiBlocker.Clear("perf");
        Application.logMessageReceived -= OnLog;
    }

    void OnLog(string message, string stack, LogType type)
    {
        if (type != LogType.Error && type != LogType.Exception && type != LogType.Assert) return;
        errors++;
        string at = "";
        if (!string.IsNullOrEmpty(stack))
        {
            int n = stack.IndexOf('\n');
            at = "\n" + (n > 0 ? stack.Substring(0, n) : stack);
        }
        lastError = message + at;
        if (lastError.Length > 260) lastError = lastError.Substring(0, 260);
    }

    void Update()
    {
        float dt = Time.unscaledDeltaTime;
        time += dt;
        frames++;
        if (cpu.Valid) cpuSum += cpu.LastValue * 1e-6;
        if (render.Valid) renderSum += render.LastValue * 1e-6;
        sinceWorst += dt;
        bool warm = Time.realtimeSinceStartup - started > 5f;   // ishga tushish payti hisobga olinmaydi
        if (warm)
        {
            if (dt > worst) { worst = dt; sinceWorst = 0f; }
            if (dt > Hitch) hitches++;
        }
        if (sinceWorst > 10f) { worst = dt; sinceWorst = 0f; }  // oxirgi 10 soniyadagi eng uzun kadr
        if (time < Window) return;
        fps = frames / time;
        if (warm && fps < lowFps) lowFps = fps;
        string load = "Protsessor " + (cpuSum / frames).ToString("0") + " + " + (renderSum / frames).ToString("0") + " ms, chizish " +
                      (draws.Valid ? draws.LastValue.ToString() : "?") + " / " + (setPass.Valid ? setPass.LastValue.ToString() : "?");
        cpuSum = renderSum = 0;
        time = 0f;
        frames = 0;
        text = small ? "FPS " + fps.ToString("0")
            : "FPS " + fps.ToString("0") + "  (eng past " + (lowFps > 900f ? "-" : lowFps.ToString("0")) + ", chegara " + Application.targetFrameRate + ")" +
              "\nEng uzun kadr: " + (worst * 1000f).ToString("0") + " ms" +
              "\nQotishlar: " + hitches +
              "\n" + load +
              "\nXotira: " + (mem.Valid ? (mem.LastValue / 1048576f).ToString("0") : "?") + " / " + SystemInfo.systemMemorySize + " MB" +
              "\n" + SystemInfo.deviceModel + "\n" + SystemInfo.graphicsDeviceName + ", " + Screen.width + "x" + Screen.height + ", xarita " + Mathf.RoundToInt(MapQuality.Scale * 100f) + "%" +
              (errors > 0 ? "\n<color=#FF7060>Xatolar: " + errors + "\n" + lastError + "</color>" : "\nXatolar: 0");
    }

    void OnGUI()
    {
        float k = Screen.height / 1080f;
        if (style == null)
        {
            style = new GUIStyle(GUI.skin.box) { alignment = TextAnchor.UpperLeft, richText = true, wordWrap = true };
            style.normal.textColor = Color.white;
        }
        style.fontSize = Mathf.RoundToInt(24f * k);
        float w = (small ? 130f : 560f) * k;
        float h = Mathf.Max(44f * k, style.CalcHeight(new GUIContent(text), w));
        var r = new Rect(24f * k + Screen.safeArea.x, 380f * k, w, h);
        UiBlocker.Set("perf", r, 1f);     // ostidagi xarita bosilmasin
        if (GUI.Button(r, text, style)) small = !small;   // bosilsa kichrayadi yoki kattalashadi
    }
}
#endif
