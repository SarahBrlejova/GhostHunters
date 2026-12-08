using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

// Build z príkazového riadku:
// Unity.exe -batchmode -quit -projectPath <projekt> -buildTarget Android -executeMethod BuildScript.BuildAndroid
public static class BuildScript
{
    [MenuItem("Build/Build And Run Android")]
    public static void BuildAndroid()
    {
        // Vlastný názov a identifikátor, aby build neprepísal appky spolužiakov na tablete
        PlayerSettings.productName = "Ghost Hunters Sarah";
        PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Android, "com.sarah.ghosthunters");

        // Vlastný keystore (JKS z JDK 8) – debug.keystore z Android Studia má formát, ktorý Gradle v Unity 2021 neprečíta
        PlayerSettings.Android.useCustomKeystore = true;
        PlayerSettings.Android.keystoreName = "sarah.keystore";
        PlayerSettings.Android.keystorePass = "android";
        PlayerSettings.Android.keyaliasName = "sarah";
        PlayerSettings.Android.keyaliasPass = "android";

        var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
        var options = new BuildPlayerOptions
        {
            scenes = scenes,
            locationPathName = "Builds/GhostHunters.apk",
            target = BuildTarget.Android,
            options = BuildOptions.None
        };

        BuildReport report = BuildPipeline.BuildPlayer(options);
        Debug.Log("Build result: " + report.summary.result + ", size: " + report.summary.totalSize);
        if (Application.isBatchMode && report.summary.result != BuildResult.Succeeded)
            EditorApplication.Exit(1);
    }
}
