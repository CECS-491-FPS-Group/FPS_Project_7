using System;
using System.IO;
using UnityEditor;
using UnityEditor.Media;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>Creates the map showcase scene and renders its tour to Recordings/MapRotation.mp4 at 1080p60, drawn at twice that size and scaled down for clean edges. Headless:
/// Unity.exe -batchmode -projectPath . -executeMethod MapShowcaseRecorder.Record   (no -quit; it exits on its own).
/// Optional: -showcaseClimates hillside,desert, -showcaseSeed 7, -showcaseOutput Recordings/Test.mp4 and -showcaseSupersample 1.</summary>
[InitializeOnLoad]
public static class MapShowcaseRecorder
{
    public const string ScenePath = "Assets/Scenes/MapShowcaseScene.unity";
    const string DefaultOutput = "Recordings/MapRotation.mp4";
    const string SoldierModelPath = "Assets/LowPolySoldiers_demo/models/Soldier_demo.FBX";
    const string SoldierControllerPath = "Assets/LowPolySoldiers_demo/SoldierLocomotion.controller";
    const string ActiveKey = "MapShowcaseRecorder.Active";
    const int Width = 1920;
    const int Height = 1080;
    const int FrameRate = 60;

    static MapShowcase showcase;
    static MediaEncoder encoder;
    static RenderTexture target;
    static RenderTexture scaled;
    static Texture2D frame;
    static int frames;
    static string outputPath = DefaultOutput;

    static MapShowcaseRecorder()
    {
        if (SessionState.GetBool(ActiveKey, false))
        {
            EditorApplication.update += Tick;
        }
    }

    [MenuItem("Tools/Map/Showcase/Create Showcase Scene")]
    public static void CreateScene()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        MapCaptureTool.Rig rig = MapCaptureTool.CreateRig();
        rig.Root.name = "Map Showcase";
        // From the air the water has to reach the horizon.
        rig.Generator.GetComponent<WaterSurface>().margin = 3000f;
        rig.Camera.farClipPlane = 4500f;
        MapPatrols patrols = rig.Generator.gameObject.AddComponent<MapPatrols>();
        patrols.soldierModel = AssetDatabase.LoadAssetAtPath<GameObject>(SoldierModelPath);
        patrols.controller = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(SoldierControllerPath);
        rig.Generator.gameObject.AddComponent<MapShowcase>().view = rig.Camera;
        EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene(), ScenePath);
    }

    [MenuItem("Tools/Map/Showcase/Record Map Rotation Video")]
    public static void Record()
    {
        if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
        {
            return;
        }
        CreateScene();
        SessionState.SetBool(ActiveKey, true);
        EditorApplication.update -= Tick;
        EditorApplication.update += Tick;
        EditorApplication.EnterPlaymode();
    }

    static void Tick()
    {
        if (!EditorApplication.isPlaying)
        {
            if (encoder != null)
            {
                Finish();
            }
            return;
        }
        if (encoder == null)
        {
            Begin();
        }
        else if (showcase == null || showcase.Finished)
        {
            Finish();
        }
    }

    static void Begin()
    {
        showcase = UnityEngine.Object.FindFirstObjectByType<MapShowcase>();
        if (showcase == null)
        {
            return;
        }
        showcase.loop = false;
        string climates = Argument("-showcaseClimates");
        if (climates != null)
        {
            showcase.climates = climates.Split(',');
        }
        string seed = Argument("-showcaseSeed");
        if (seed != null)
        {
            showcase.tourSeed = int.Parse(seed);
        }

        outputPath = Argument("-showcaseOutput") ?? DefaultOutput;
        string supersample = Argument("-showcaseSupersample");
        int scale = supersample != null ? Mathf.Clamp(int.Parse(supersample), 1, 2) : 2;

        // A fixed step per rendered frame keeps wind, water and camera at normal speed however long a frame takes.
        Time.captureFramerate = FrameRate;
        Directory.CreateDirectory(Path.GetDirectoryName(outputPath));
        target = new RenderTexture(Width * scale, Height * scale, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        scaled = new RenderTexture(Width, Height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        frame = new Texture2D(Width, Height, TextureFormat.RGBA32, false);
        showcase.view.targetTexture = target;
        showcase.view.enabled = false;
        encoder = new MediaEncoder(outputPath, new VideoTrackEncoderAttributes(new H264EncoderAttributes
        {
            gopSize = 60,
            numConsecutiveBFrames = 2,
            profile = VideoEncodingProfile.H264High
        })
        {
            frameRate = new MediaRational(FrameRate),
            width = Width,
            height = Height,
            targetBitRate = 14000000
        });
        frames = 0;
        showcase.ShotReady += Settle;
        showcase.FrameReady += Capture;
    }

    static void Settle()
    {
        for (int i = 0; i < 8; i++)
        {
            showcase.view.Render();
        }
    }

    static void Capture()
    {
        Canvas.ForceUpdateCanvases();
        showcase.view.Render();
        RenderTexture previous = RenderTexture.active;
        Graphics.Blit(target, scaled);
        RenderTexture.active = scaled;
        frame.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
        frame.Apply();
        RenderTexture.active = previous;
        encoder.AddFrame(frame);
        frames++;
    }

    static void Finish()
    {
        bool finished = showcase != null && showcase.Finished;
        encoder.Dispose();
        encoder = null;
        SessionState.SetBool(ActiveKey, false);
        EditorApplication.update -= Tick;
        Time.captureFramerate = 0;
        Debug.Log("[MapShowcaseRecorder] " + (finished ? "Saved " : "Stopped early: ") + Path.GetFullPath(outputPath) + ", " + frames +
            " frames, " + (frames / (float)FrameRate).ToString("0.0") + " s");
        if (Application.isBatchMode)
        {
            EditorApplication.Exit(finished ? 0 : 1);
            return;
        }
        if (EditorApplication.isPlaying)
        {
            EditorApplication.ExitPlaymode();
        }
        EditorUtility.RevealInFinder(outputPath);
    }

    static string Argument(string name)
    {
        string[] args = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(args, name);
        return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
    }
}
