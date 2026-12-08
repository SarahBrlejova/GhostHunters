using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR.ARFoundation;

// Generates the ghost hunt: the ghost prefab with its glowing aura and the scene.
// Run again from the menu Ghost Hunters > Rebuild Scene after changing anything here.
public static class GhostSetup
{
    const string Root = "Assets/GhostHunt";
    const string TemplateScene = "Assets/Settings/Project Configuration/SampleScene.unity";
    const string ScenePath = "Assets/Scenes/GhostHunters.unity";
    const string GhostModelPath = "Assets/_ARPortal/Prefabs/Worlds/JohnLemon/Ghost.prefab";
    const string ARCoreSettingsPath = "Assets/XR/Settings/AR Core Settings.asset";
    const float GhostHeight = 0.9f;

    [MenuItem("Ghost Hunters/Rebuild Scene")]
    public static void Run()
    {
        AssetDatabase.DeleteAsset(Root);
        AssetDatabase.CreateFolder("Assets", "GhostHunt");

        var ghost = CreateGhostPrefab();
        CreateScene(ghost);
        MakeARCoreOptional();
        GeospatialSetup.Run();

        PlayerSettings.defaultInterfaceOrientation = UIOrientation.Portrait;
        AssetDatabase.SaveAssets();
        Debug.Log("Ghost setup done");
    }

    static Ghost CreateGhostPrefab()
    {
        var root = new GameObject("Ghost");
        var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(GhostModelPath), root.transform);
        foreach (var collider in model.GetComponentsInChildren<Collider>(true))
            Object.DestroyImmediate(collider);
        // The ghost appears off screen; culled animation and stale bounds kept it from ever being drawn
        foreach (var animator in model.GetComponentsInChildren<Animator>(true))
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        foreach (var skinned in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            skinned.updateWhenOffscreen = true;

        var renderers = model.GetComponentsInChildren<Renderer>();
        var bounds = renderers[0].bounds;
        foreach (var r in renderers)
            bounds.Encapsulate(r.bounds);
        float scale = GhostHeight / bounds.size.y;
        model.transform.localScale *= scale;
        // Centre of the ghost at the root, so it floats around its position
        model.transform.localPosition = -bounds.center * scale;

        var aura = new GameObject("Aura").AddComponent<ParticleSystem>();
        aura.transform.SetParent(root.transform, false);
        var main = aura.main;
        main.startLifetime = 1.2f;
        main.startSpeed = 0.05f;
        main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.14f);
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 200;
        var shape = aura.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = GhostHeight * 0.35f;
        var colorOverLifetime = aura.colorOverLifetime;
        colorOverLifetime.enabled = true;
        var gradient = new Gradient();
        gradient.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.3f), new GradientAlphaKey(0f, 1f) });
        colorOverLifetime.color = gradient;
        aura.GetComponent<ParticleSystemRenderer>().sharedMaterial = GlowMaterial();

        var ghost = root.AddComponent<Ghost>();
        ghost.renderers = renderers;
        ghost.aura = aura;

        var prefab = PrefabUtility.SaveAsPrefabAsset(root, Root + "/Ghost.prefab");
        Object.DestroyImmediate(root);
        return prefab.GetComponent<Ghost>();
    }

    static Material GlowMaterial()
    {
        const int size = 64;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f) / size, new Vector2(0.5f, 0.5f)) * 2f;
                tex.SetPixel(x, y, new Color(1, 1, 1, Mathf.Pow(Mathf.Clamp01(1f - d), 2f)));
            }
        string texPath = Root + "/Glow.png";
        File.WriteAllBytes(texPath, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(texPath);
        var importer = (TextureImporter)AssetImporter.GetAtPath(texPath);
        importer.alphaIsTransparency = true;
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.SaveAndReimport();

        // Additive, so the aura glows
        var m = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit"));
        m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(texPath));
        m.SetColor("_BaseColor", Color.white);
        m.SetFloat("_Surface", 1);
        m.SetFloat("_Blend", 2);
        m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        m.SetFloat("_DstBlend", (float)BlendMode.One);
        m.SetFloat("_ZWrite", 0);
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.SetOverrideTag("RenderType", "Transparent");
        m.renderQueue = (int)RenderQueue.Transparent;
        AssetDatabase.CreateAsset(m, Root + "/Glow.mat");
        return m;
    }

    static void CreateScene(Ghost ghostPrefab)
    {
        var scene = EditorSceneManager.OpenScene(TemplateScene, OpenSceneMode.Single);

        var cube = GameObject.Find("Cube");
        if (cube != null)
            Object.DestroyImmediate(cube);

        var origin = Object.FindObjectOfType<ARSessionOrigin>();
        var camera = origin.camera;
        var game = new GameObject("Ghost Hunt");
        var location = game.AddComponent<PlayerLocation>();
        location.arCamera = camera;
        var darkness = game.AddComponent<DarknessMeter>();
        darkness.cameraManager = camera.GetComponent<ARCameraManager>();

        // Sky colour and ground grid, shown only in the simulation where there is no camera image
        var simLook = camera.gameObject.AddComponent<SimLook>();
        simLook.darkness = darkness;
        simLook.ground = CreateSimGround();
        // The back camera image on phones without ARCore
        game.AddComponent<CameraFeed>().arCamera = camera;
        var hunt = game.AddComponent<GhostHuntGame>();
        hunt.arCamera = camera;
        hunt.location = location;
        hunt.darkness = darkness;
        hunt.ghostPrefab = ghostPrefab;

        Directory.CreateDirectory("Assets/Scenes");
        EditorSceneManager.SaveScene(scene, ScenePath);
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
    }

    // A large grid 1.4 m below the camera, roughly where the ground is when holding a phone
    static GameObject CreateSimGround()
    {
        const int size = 128;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, true);
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                bool line = x < 3 || y < 3;
                tex.SetPixel(x, y, line ? new Color(1f, 1f, 1f, 0.55f) : new Color(1f, 1f, 1f, 0.08f));
            }
        string texPath = Root + "/SimGrid.png";
        File.WriteAllBytes(texPath, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(texPath);
        var importer = (TextureImporter)AssetImporter.GetAtPath(texPath);
        importer.alphaIsTransparency = true;
        importer.wrapMode = TextureWrapMode.Repeat;
        importer.SaveAndReimport();

        var m = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
        m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(texPath));
        m.SetTextureScale("_BaseMap", new Vector2(60f, 60f));
        m.SetColor("_BaseColor", Color.white);
        m.SetFloat("_Surface", 1);
        m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        m.SetFloat("_ZWrite", 0);
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.SetOverrideTag("RenderType", "Transparent");
        m.renderQueue = (int)RenderQueue.Transparent - 10;
        AssetDatabase.CreateAsset(m, Root + "/SimGrid.mat");

        var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
        ground.name = "Sim Ground";
        Object.DestroyImmediate(ground.GetComponent<Collider>());
        ground.transform.position = new Vector3(0f, -1.4f, 0f);
        ground.transform.localScale = new Vector3(6f, 1f, 6f);
        ground.GetComponent<MeshRenderer>().sharedMaterial = m;
        ground.SetActive(false);
        return ground;
    }

    // Lets the app start on devices and emulators without ARCore, in the simulation
    static void MakeARCoreOptional()
    {
        var settings = AssetDatabase.LoadMainAssetAtPath(ARCoreSettingsPath);
        if (settings == null)
            return;
        var so = new SerializedObject(settings);
        var requirement = so.FindProperty("m_Requirement");
        if (requirement != null)
        {
            requirement.enumValueIndex = 1; // Optional
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
