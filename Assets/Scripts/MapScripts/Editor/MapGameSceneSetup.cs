using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>Turns the multiplayer game scene's map into a per-match climate map: adds vegetation, atmosphere and <see cref="MapNetworkSync"/>
/// to its TerrainGenerator and turns off the scene's fixed seed. Safe to run again; existing components are kept.
/// Headless: Unity.exe -batchmode -projectPath . -executeMethod MapGameSceneSetup.RunFromCommandLine -quit</summary>
public static class MapGameSceneSetup
{
    public const string GameScenePath = "Assets/Scenes/RoundImplementation.unity";
    const string GrassMaterialPath = "Assets/Terrain Assets/Content/Generated/Materials/Grass.mat";

    [MenuItem("Tools/Map/Network/Set Up Game Scene For Match Maps")]
    public static void Run()
    {
        if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
        {
            return;
        }
        Debug.Log("[MapGameSceneSetup] " + (Apply() ? "Saved " : "Failed on ") + GameScenePath);
    }

    public static void RunFromCommandLine()
    {
        EditorApplication.Exit(Apply() ? 0 : 1);
    }

    static bool Apply()
    {
        EditorSceneManager.OpenScene(GameScenePath, OpenSceneMode.Single);
        TerrainGenerator generator = Object.FindFirstObjectByType<TerrainGenerator>();
        if (generator == null)
        {
            Debug.LogError("[MapGameSceneSetup] No TerrainGenerator in " + GameScenePath);
            return false;
        }

        GameObject host = generator.gameObject;
        generator.generateOnStart = false;
        EditorUtility.SetDirty(generator);

        VegetationSpawner vegetation = GetOrAdd<VegetationSpawner>(host);
        vegetation.terrainGenerator = generator;
        if (vegetation.grassMaterial == null)
        {
            vegetation.grassMaterial = AssetDatabase.LoadAssetAtPath<Material>(GrassMaterialPath);
        }

        ClimateAtmosphere atmosphere = GetOrAdd<ClimateAtmosphere>(host);
        atmosphere.terrainGenerator = generator;

        MapNetworkSync sync = GetOrAdd<MapNetworkSync>(host);
        sync.generator = generator;

        foreach (Component component in new Component[] { vegetation, atmosphere, sync })
        {
            EditorUtility.SetDirty(component);
        }
        return EditorSceneManager.SaveScene(generator.gameObject.scene);
    }

    static T GetOrAdd<T>(GameObject host) where T : Component
    {
        T component = host.GetComponent<T>();
        return component != null ? component : host.AddComponent<T>();
    }
}
