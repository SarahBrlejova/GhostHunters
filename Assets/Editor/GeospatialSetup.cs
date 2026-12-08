using System.IO;
using Google.XR.ARCoreExtensions;
using Google.XR.ARCoreExtensions.Internal;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.XR.ARFoundation;

// Adds the optional precise mode (Google Geospatial) to the Ghost Hunters scene:
// ARCore Extensions with the API key, the Earth and anchor managers and the Gradle setup.
// Batch: Unity.exe -batchmode -quit -projectPath <projekt> -executeMethod GeospatialSetup.Run
public static class GeospatialSetup
{
    const string ScenePath = "Assets/Scenes/GhostHunters.unity";
    const string ConfigPath = "Assets/Geospatial/ARCoreExtensionsConfig.asset";
    // The Google Cloud API key is kept out of git, in GeospatialApiKey.txt next to the Assets folder
    const string ApiKeyFile = "GeospatialApiKey.txt";

    [MenuItem("Ghost Hunters/Setup Geospatial")]
    public static void Run()
    {
        ProjectSettings();
        GradleFiles();
        Scene();
        AssetDatabase.SaveAssets();
        Debug.Log("Geospatial setup done");
    }

    static void ProjectSettings()
    {
        var settings = ARCoreExtensionsProjectSettings.Instance;
        settings.AndroidAuthenticationStrategySetting = AndroidAuthenticationStrategy.ApiKey;
        if (File.Exists(ApiKeyFile))
            settings.AndroidCloudServicesApiKey = File.ReadAllText(ApiKeyFile).Trim();
        else
            Debug.LogWarning("Missing " + ApiKeyFile + " with the Google Cloud API key, the precise mode will not work");
        settings.GeospatialEnabled = true;
        settings.Save();
    }

    // ARCore Extensions wants custom Gradle templates and the Google location library
    static void GradleFiles()
    {
        string unityTemplates = Path.Combine(EditorApplication.applicationContentsPath,
            "PlaybackEngines/AndroidPlayer/Tools/GradleTemplates");
        string target = "Assets/Plugins/Android";
        Directory.CreateDirectory(target);

        string main = File.ReadAllText(Path.Combine(unityTemplates, "mainTemplate.gradle"));
        if (!main.Contains("play-services-location"))
            main = main.Replace("**DEPS**}", "    implementation 'com.google.android.gms:play-services-location:18.0.0'\n**DEPS**}");
        File.WriteAllText(Path.Combine(target, "mainTemplate.gradle"), main);
        File.Copy(Path.Combine(unityTemplates, "launcherTemplate.gradle"), Path.Combine(target, "launcherTemplate.gradle"), true);

        string properties = File.ReadAllText(Path.Combine(unityTemplates, "gradleTemplate.properties"));
        if (!properties.Contains("android.useAndroidX"))
            properties = properties.TrimEnd() + "\nandroid.useAndroidX=true\nandroid.enableJetifier=true\n";
        File.WriteAllText(Path.Combine(target, "gradleTemplate.properties"), properties);

        // The check in ARCore Extensions needs a Gradle path; Unity's own Gradle is fine
        if (string.IsNullOrEmpty(EditorPrefs.GetString("GradlePath")))
            EditorPrefs.SetString("GradlePath", Path.Combine(EditorApplication.applicationContentsPath,
                "PlaybackEngines/AndroidPlayer/Tools/gradle"));
        AssetDatabase.Refresh();
    }

    static void Scene()
    {
        var config = AssetDatabase.LoadAssetAtPath<ARCoreExtensionsConfig>(ConfigPath);
        if (config == null)
        {
            if (!AssetDatabase.IsValidFolder("Assets/Geospatial"))
                AssetDatabase.CreateFolder("Assets", "Geospatial");
            config = ScriptableObject.CreateInstance<ARCoreExtensionsConfig>();
            AssetDatabase.CreateAsset(config, ConfigPath);
        }
        // Enabled here so the build includes everything; the game turns it off until chosen
        config.GeospatialMode = GeospatialMode.Enabled;
        EditorUtility.SetDirty(config);

        var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        var session = Object.FindObjectOfType<ARSession>();
        var origin = Object.FindObjectOfType<ARSessionOrigin>();
        var cameraManager = origin.camera.GetComponent<ARCameraManager>();

        var extensions = Object.FindObjectOfType<ARCoreExtensions>();
        if (extensions == null)
            extensions = new GameObject("ARCore Extensions").AddComponent<ARCoreExtensions>();
        extensions.Session = session;
        extensions.SessionOrigin = origin;
        extensions.CameraManager = cameraManager;
        extensions.ARCoreExtensionsConfig = config;

        var earth = origin.GetComponent<AREarthManager>();
        if (earth == null)
            earth = origin.gameObject.AddComponent<AREarthManager>();
        var anchors = origin.GetComponent<ARAnchorManager>();
        if (anchors == null)
            anchors = origin.gameObject.AddComponent<ARAnchorManager>();

        var game = Object.FindObjectOfType<GhostHuntGame>();
        var precise = game.GetComponent<GeoPrecise>();
        if (precise == null)
            precise = game.gameObject.AddComponent<GeoPrecise>();
        precise.extensions = extensions;
        precise.earth = earth;
        precise.anchors = anchors;
        game.precise = precise;
        game.location.precise = precise;

        EditorUtility.SetDirty(extensions);
        EditorUtility.SetDirty(precise);
        EditorUtility.SetDirty(game);
        EditorUtility.SetDirty(game.location);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
    }
}
