using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Yuqoridagi AREC > Bosh menyuni o'rnatish: MainMenu sahnasini yaratadi va uni birinchi sahna qiladi.
public class MainMenuSetup : AssetPostprocessor
{
    const string MenuScene = "Assets/Scenes/MainMenu.unity";
    const string GameScene = "Assets/Scenes/MainMap.unity";

    [MenuItem("AREC/Bosh menyuni o'rnatish")]
    static void Install()
    {
        if (EditorApplication.isPlaying) { Debug.LogWarning("Avval Play rejimini to'xtating"); return; }
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var cam = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener));
        cam.tag = "MainCamera";
        var c = cam.GetComponent<Camera>();
        c.clearFlags = CameraClearFlags.SolidColor;
        c.backgroundColor = Color.black;
        c.orthographic = true;
        c.cullingMask = 0;
        new GameObject("MainMenu", typeof(MainMenu));
        EditorSceneManager.SaveScene(scene, MenuScene);

        var list = new List<EditorBuildSettingsScene>
        {
            new EditorBuildSettingsScene(MenuScene, true),
            new EditorBuildSettingsScene(GameScene, true)
        };
        foreach (var s in EditorBuildSettings.scenes)
            if (s.path != MenuScene && s.path != GameScene) list.Add(s);
        EditorBuildSettings.scenes = list.ToArray();
        Debug.Log("Bosh menyu tayyor. Play tugmasini bosing.");
    }

    // Menu papkasidagi rasmlar to'g'ri sozlama bilan import qilinadi
    void OnPreprocessTexture()
    {
        if (!assetPath.Contains("Assets/Resources/Menu/")) return;
        var ti = (TextureImporter)assetImporter;
        ti.textureType = TextureImporterType.Default;
        ti.npotScale = TextureImporterNPOTScale.None;
        ti.alphaIsTransparency = true;
        ti.wrapMode = TextureWrapMode.Clamp;
        ti.maxTextureSize = 2048;
        ti.mipmapEnabled = assetPath.Contains("menu_walk");     // uzoqlashganda jimirlamasin
        ti.textureCompression = TextureImporterCompression.CompressedHQ;
    }
}
