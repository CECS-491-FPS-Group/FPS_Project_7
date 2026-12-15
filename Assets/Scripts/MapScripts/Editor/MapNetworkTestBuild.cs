using System.IO;
using FishNet.Managing;
using FishNet.Managing.Object;
using FishNet.Transporting.Tugboat;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>Builds the scene and the small Windows player used to test match maps over a real network connection: a NetworkManager with
/// Tugboat, the map generator with <see cref="MapNetworkSync"/>, and <see cref="MapNetworkTestDriver"/>. Run the player once as host and
/// once or more as clients (see MapNetworkTestDriver for the arguments).
/// Headless: Unity.exe -batchmode -projectPath . -executeMethod MapNetworkTestBuild.BuildFromCommandLine -quit</summary>
public static class MapNetworkTestBuild
{
    public const string ScenePath = "Assets/Scenes/MapNetworkTestScene.unity";
    public const string PlayerPath = "Builds/MapNetworkTest/MapNetworkTest.exe";

    [MenuItem("Tools/Map/Network/Create Network Test Scene")]
    public static void CreateScene()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        MapCaptureTool.Rig rig = MapCaptureTool.CreateRig();
        rig.Root.name = "Map";
        rig.Camera.targetTexture = null;
        FlyCamera fly = rig.Camera.gameObject.AddComponent<FlyCamera>();
        fly.terrainGenerator = rig.Generator;
        MapNetworkSync sync = rig.Generator.gameObject.AddComponent<MapNetworkSync>();
        sync.generator = rig.Generator;

        GameObject network = new GameObject("NetworkManager");
        NetworkManager manager = network.AddComponent<NetworkManager>();
        network.AddComponent<Tugboat>();
        manager.SpawnablePrefabs = AssetDatabase.LoadAssetAtPath<DefaultPrefabObjects>("Assets/DefaultPrefabObjects.asset");
        MapNetworkTestDriver driver = network.AddComponent<MapNetworkTestDriver>();
        driver.sync = sync;

        EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene(), ScenePath);
        Debug.Log("[MapNetworkTestBuild] Created " + ScenePath + ".");
    }

    [MenuItem("Tools/Map/Network/Build Network Test Player")]
    public static bool BuildPlayer()
    {
        if (!File.Exists(ScenePath))
        {
            CreateScene();
        }
        BuildPlayerOptions options = new BuildPlayerOptions
        {
            scenes = new[] { ScenePath },
            locationPathName = PlayerPath,
            target = BuildTarget.StandaloneWindows64,
            options = BuildOptions.Development
        };
        BuildReport report = BuildPipeline.BuildPlayer(options);
        Debug.Log("[MapNetworkTestBuild] " + report.summary.result + " in " + report.summary.totalTime.TotalSeconds.ToString("0") + " s, " +
            (report.summary.totalSize / 1048576f).ToString("0") + " MB, " + report.summary.totalErrors + " errors -> " + PlayerPath);
        return report.summary.result == BuildResult.Succeeded;
    }

    public static void BuildFromCommandLine()
    {
        CreateScene();
        EditorApplication.Exit(BuildPlayer() ? 0 : 1);
    }

    public const string GamePlayerPath = "Builds/MapGameTest/FPS.exe";

    /// <summary>Development build of the whole game (the scenes in Build Settings) for <see cref="MapGameNetworkTest"/>.</summary>
    [MenuItem("Tools/Map/Network/Build Game Test Player")]
    public static bool BuildGamePlayer()
    {
        return BuildGamePlayer(GamePlayerPath);
    }

    static bool BuildGamePlayer(string path)
    {
        BuildPlayerOptions options = new BuildPlayerOptions
        {
            scenes = EditorBuildSettingsScene.GetActiveSceneList(EditorBuildSettings.scenes),
            locationPathName = path,
            target = BuildTarget.StandaloneWindows64,
            options = BuildOptions.Development
        };
        BuildReport report = BuildPipeline.BuildPlayer(options);
        Debug.Log("[MapNetworkTestBuild] " + report.summary.result + " in " + report.summary.totalTime.TotalSeconds.ToString("0") + " s, " +
            (report.summary.totalSize / 1048576f).ToString("0") + " MB, " + report.summary.totalErrors + " errors -> " + path);
        return report.summary.result == BuildResult.Succeeded;
    }

    public static void BuildGameFromCommandLine()
    {
        string[] args = System.Environment.GetCommandLineArgs();
        int index = System.Array.IndexOf(args, "-mapBuildOutput");
        EditorApplication.Exit(BuildGamePlayer(index >= 0 && index < args.Length - 1 ? args[index + 1] : GamePlayerPath) ? 0 : 1);
    }
}
