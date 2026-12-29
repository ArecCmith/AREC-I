using System.IO;
using UnityEditor.Android;
using UnityEngine;

// APK yig'ilayotganda Google kirish oynasi uchun kerakli kutubxonalarni o'zi qo'shadi.
// Qo'shimcha plagin va Gradle shablonlari kerak emas. Birinchi yig'ishda internet kerak: kutubxonalar yuklab olinadi.
public class GoogleLoginGradle : IPostGenerateGradleAndroidProject
{
    const string Mark = "// AREC: Google kirish";
    static readonly string[] Libs =
    {
        "androidx.credentials:credentials:1.3.0",
        "androidx.credentials:credentials-play-services-auth:1.3.0",
        "com.google.android.libraries.identity.googleid:googleid:1.1.1"
    };

    public int callbackOrder { get { return 100; } }

    // path — unityLibrary papkasi
    public void OnPostGenerateGradleAndroidProject(string path)
    {
        string gradle = Path.Combine(path, "build.gradle");
        if (!File.Exists(gradle)) { Debug.LogError("build.gradle topilmadi, Google kirish ishlamaydi: " + gradle); return; }
        string s = File.ReadAllText(gradle);
        if (!s.Contains(Mark))
        {
            s += "\n" + Mark + "\ndependencies {\n";
            foreach (var l in Libs) s += "    implementation '" + l + "'\n";
            File.WriteAllText(gradle, s + "}\n");
        }

        string props = Path.Combine(Path.Combine(path, ".."), "gradle.properties");
        string p = File.Exists(props) ? File.ReadAllText(props) : "";
        if (!p.Contains("android.useAndroidX")) File.WriteAllText(props, p.TrimEnd() + "\nandroid.useAndroidX=true\n");
    }
}
