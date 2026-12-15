using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;

/// <summary>Builds a throwaway scene, generates climates and renders screenshots from the air and from player height. Works headless:
/// Unity.exe -batchmode -projectPath . -executeMethod MapCaptureTool.CaptureFromCommandLine -captureClimates hillside,desert -captureSeed 1234</summary>
public static class MapCaptureTool
{
    const string MeshSettingsPath = "Assets/Terrain Assets/New Mesh Settings 1.asset";
    const string WorldSettingsPath = "Assets/Terrain Assets/New World Settings.asset";
    const string HeightSettingsPath = "Assets/Terrain Assets/New Height Map Settings 1.asset";
    const string TerrainMaterialPath = "Assets/Materials/Mesh Mat.mat";
    const string RoadMaterialPath = "Assets/Terrain Assets/Road.mat";
    const string WaterMaterialPath = "Assets/Terrain Assets/Water.mat";
    const string GrassMaterialPath = MapContentImporter.ContentRoot + "Generated/Materials/Grass.mat";
    const int Width = 1600;
    const int Height = 900;

    public sealed class Rig
    {
        public GameObject Root;
        public TerrainGenerator Generator;
        public Camera Camera;
        public Light Sun;
    }

    [MenuItem("Tools/Map/Capture Climate Screenshots")]
    public static void CaptureAllMenu()
    {
        CaptureClimates(null, 1234, DefaultOutput());
        EditorUtility.RevealInFinder(DefaultOutput());
    }

    public static void CaptureFromCommandLine()
    {
        string[] args = System.Environment.GetCommandLineArgs();
        string climates = null;
        int seed = 1234;
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (args[i] == "-captureClimates")
            {
                climates = args[i + 1];
            }
            else if (args[i] == "-captureSeed")
            {
                int.TryParse(args[i + 1], out seed);
            }
        }

        int exit = 0;
        try
        {
            CaptureClimates(climates, seed, DefaultOutput());
        }
        catch (System.Exception exception)
        {
            Debug.LogException(exception);
            exit = 1;
        }
        EditorApplication.Exit(exit);
    }

    /// <summary>The match world settings, or the asset named by -mapWorld.</summary>
    static string WorldSettingsFromCommandLine()
    {
        string[] args = System.Environment.GetCommandLineArgs();
        int index = System.Array.IndexOf(args, "-mapWorld");
        return index >= 0 && index + 1 < args.Length ? args[index + 1] : WorldSettingsPath;
    }

    static string DefaultOutput()
    {
        return Path.GetFullPath(Path.Combine(Application.dataPath, "../Logs/MapCaptures"));
    }

    public static void CaptureClimates(string climateFilter, int seed, string outputFolder)
    {
        Directory.CreateDirectory(outputFolder);
        ClimateCatalog catalog = ClimateCatalog.Load();
        if (catalog == null)
        {
            throw new FileNotFoundException("ClimateCatalog not found in a Resources folder. Run Tools > Map > Content > Build All Climate Content.");
        }

        HashSet<string> wanted = null;
        if (!string.IsNullOrEmpty(climateFilter))
        {
            wanted = new HashSet<string>(climateFilter.Split(','));
        }

        bool previousAsync = EditorSettings.asyncShaderCompilation;
        EditorSettings.asyncShaderCompilation = false;
        try
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Rig rig = CreateRig();

            foreach (ClimateProfile climate in catalog.climates)
            {
                if (climate == null || wanted != null && !wanted.Contains(climate.id))
                {
                    continue;
                }

                System.Diagnostics.Stopwatch timer = System.Diagnostics.Stopwatch.StartNew();
                rig.Generator.GenerateImmediate(new MapRecipe(climate.id, seed, null));
                if (System.Environment.CommandLine.Contains("-debugTerrain") && rig.Generator.RuntimeMaterial != null)
                {
                    rig.Generator.RuntimeMaterial.EnableKeyword("_TERRAIN_DEBUG");
                }
                long generationMs = timer.ElapsedMilliseconds;

                VegetationSpawner vegetation = rig.Generator.GetComponent<VegetationSpawner>();
                StructureSpawner structures = rig.Generator.GetComponent<StructureSpawner>();
                Debug.Log(string.Format("[MapCaptureTool] {0} seed {1}: generated in {2} ms, {3} trees, {4} bushes, {5} rocks, {6} buildings",
                    climate.id, seed, generationMs,
                    vegetation != null ? vegetation.CountOf(VegetationKind.Tree) : 0,
                    vegetation != null ? vegetation.CountOf(VegetationKind.Bush) : 0,
                    vegetation != null ? vegetation.CountOf(VegetationKind.Rock) : 0,
                    structures != null ? structures.BuildingCount : 0));

                foreach (KeyValuePair<string, Pose> shot in Shots(rig.Generator, seed))
                {
                    string file = Path.Combine(outputFolder, climate.id + "_" + shot.Key + ".jpg");
                    Render(rig, shot.Value, file);
                }

                if (System.Environment.CommandLine.Contains("-captureCloseups") && vegetation != null)
                {
                    Debug.Log("[MapCaptureTool] " + climate.id + " prototypes: " + string.Join(", ", vegetation.PrototypeNames()));
                    foreach (KeyValuePair<string, Pose> shot in CloseupShots(rig, vegetation))
                    {
                        Render(rig, shot.Value, Path.Combine(outputFolder, climate.id + "_" + shot.Key + ".jpg"));
                    }
                }
            }

            rig.Generator.Clear();
            Object.DestroyImmediate(rig.Root);
        }
        finally
        {
            EditorSettings.asyncShaderCompilation = previousAsync;
        }
    }

    public static Rig CreateRig()
    {
        Rig rig = new Rig();
        rig.Root = new GameObject("Map Capture Rig");

        GameObject sunObject = new GameObject("Sun");
        sunObject.transform.SetParent(rig.Root.transform);
        rig.Sun = sunObject.AddComponent<Light>();
        rig.Sun.type = LightType.Directional;
        rig.Sun.shadows = LightShadows.Soft;
        RenderSettings.sun = rig.Sun;

        GameObject cameraObject = new GameObject("Capture Camera");
        cameraObject.transform.SetParent(rig.Root.transform);
        rig.Camera = cameraObject.AddComponent<Camera>();
        rig.Camera.fieldOfView = 60f;
        rig.Camera.nearClipPlane = 0.2f;
        rig.Camera.farClipPlane = 2500f;
        rig.Camera.tag = "MainCamera";
        UniversalAdditionalCameraData data = cameraObject.AddComponent<UniversalAdditionalCameraData>();
        data.renderPostProcessing = true;
        data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
        data.antialiasingQuality = AntialiasingQuality.High;

        GameObject generatorObject = new GameObject("Map Generator");
        generatorObject.transform.SetParent(rig.Root.transform);
        TerrainGenerator generator = generatorObject.AddComponent<TerrainGenerator>();
        generator.worldSettings = AssetDatabase.LoadAssetAtPath<WorldSettings>(WorldSettingsFromCommandLine());
        generator.meshSettings = AssetDatabase.LoadAssetAtPath<MeshSettings>(MeshSettingsPath);
        generator.heightMapSettings = AssetDatabase.LoadAssetAtPath<HeightMapSettings>(HeightSettingsPath);
        generator.mapMaterial = AssetDatabase.LoadAssetAtPath<Material>(TerrainMaterialPath);
        generator.detailLevels = new[] { new LODInfo { lod = 0, visibleDstThreshold = 250f }, new LODInfo { lod = 1, visibleDstThreshold = 600f } };
        generator.colliderLODIndex = 0;
        generator.terrainLayer = 3;
        generator.generateOnStart = false;
        rig.Generator = generator;

        RoadMeshBuilder roads = generatorObject.AddComponent<RoadMeshBuilder>();
        roads.terrainGenerator = generator;
        roads.roadMaterial = AssetDatabase.LoadAssetAtPath<Material>(RoadMaterialPath);
        WaterSurface water = generatorObject.AddComponent<WaterSurface>();
        water.terrainGenerator = generator;
        water.waterMaterial = AssetDatabase.LoadAssetAtPath<Material>(WaterMaterialPath);
        generatorObject.AddComponent<StructureSpawner>().terrainGenerator = generator;
        generatorObject.AddComponent<WorldBoundary>().terrainGenerator = generator;
        VegetationSpawner vegetation = generatorObject.AddComponent<VegetationSpawner>();
        vegetation.terrainGenerator = generator;
        vegetation.grassMaterial = AssetDatabase.LoadAssetAtPath<Material>(GrassMaterialPath);
        ClimateAtmosphere atmosphere = generatorObject.AddComponent<ClimateAtmosphere>();
        atmosphere.terrainGenerator = generator;
        atmosphere.sun = rig.Sun;

        return rig;
    }

    /// <summary>An overview from the air plus three player-height views: a point of interest, open country and the ground underfoot.</summary>
    public static List<KeyValuePair<string, Pose>> Shots(TerrainGenerator generator, int seed)
    {
        List<KeyValuePair<string, Pose>> shots = new List<KeyValuePair<string, Pose>>();
        Rect world = generator.WorldRect;
        Vector3 centre = new Vector3(world.center.x, 0f, world.center.y);
        float topHeight = generator.ActiveHeightSettings.maxHeight;

        Vector3 aerial = new Vector3(world.xMin + world.width * 0.08f, topHeight + world.width * 0.32f, world.yMin + world.height * 0.08f);
        shots.Add(new KeyValuePair<string, Pose>("aerial", new Pose(aerial, Quaternion.LookRotation(centre + Vector3.up * topHeight * 0.2f - aerial))));

        WorldLayout layout = generator.Layout;
        if (layout != null && layout.PointsOfInterest.Length > 0)
        {
            Vector2 poi = layout.PointsOfInterest[0];
            Vector2 toCentre = (world.center - poi).normalized;
            Vector2 standXZ = poi - toCentre * 35f + new Vector2(-toCentre.y, toCentre.x) * 12f;
            Vector3 stand = Ground(generator, standXZ) + Vector3.up * 1.7f;
            Vector3 target = Ground(generator, poi) + Vector3.up * 3f;
            shots.Add(new KeyValuePair<string, Pose>("poi", new Pose(stand, Quaternion.LookRotation(target - stand))));
        }

        if (layout != null && layout.Roads != null && layout.Roads.RoadCount > 0)
        {
            RoadNetwork roads = layout.Roads;
            Vector3[] points = roads.Points;
            int best = 0;
            int bestCount = 0;
            Dictionary<Vector2Int, int> ends = new Dictionary<Vector2Int, int>();
            Vector3 junction = points[0];
            int junctionDegree = 0;
            for (int road = 0; road < roads.RoadCount; road++)
            {
                int first;
                int count;
                roads.GetRoad(road, out first, out count);
                if (count > bestCount && !roads.IsBridgePoint(first + count / 2))
                {
                    bestCount = count;
                    best = first;
                }
                foreach (int end in new[] { first, first + count - 1 })
                {
                    Vector2Int key = new Vector2Int(Mathf.RoundToInt(points[end].x), Mathf.RoundToInt(points[end].z));
                    int degree;
                    ends.TryGetValue(key, out degree);
                    ends[key] = ++degree;
                    if (degree > junctionDegree)
                    {
                        junctionDegree = degree;
                        junction = points[end];
                    }
                }
            }

            Vector3 on = points[best + bestCount / 2];
            Vector3 ahead = points[Mathf.Min(best + bestCount / 2 + 3, best + bestCount - 1)];
            Vector3 eye = Ground(generator, new Vector2(on.x, on.z)) + Vector3.up * 1.7f;
            shots.Add(new KeyValuePair<string, Pose>("road", new Pose(eye, Quaternion.LookRotation(Ground(generator, new Vector2(ahead.x, ahead.z)) + Vector3.up * 1.2f - eye))));

            Vector3 node = Ground(generator, new Vector2(junction.x, junction.z));
            Vector3 above = node + new Vector3(26f, 24f, -26f);
            shots.Add(new KeyValuePair<string, Pose>("junction", new Pose(above, Quaternion.LookRotation(node - above))));
            Vector3 low = Ground(generator, new Vector2(junction.x - 16f, junction.z - 9f)) + Vector3.up * 1.7f;
            shots.Add(new KeyValuePair<string, Pose>("junction_ground", new Pose(low, Quaternion.LookRotation(node + Vector3.up * 0.5f - low))));
        }

        // Open country: the flattest dry spot well away from roads, looking across the map.
        DeterministicRandom rng = new DeterministicRandom((uint)seed * 31u + 7u);
        Vector2 open = world.center;
        float bestScore = float.MinValue;
        List<int> buffer = new List<int>();
        for (int i = 0; i < 300; i++)
        {
            Vector2 candidate = new Vector2(rng.NextFloat(world.xMin + 120f, world.xMax - 120f), rng.NextFloat(world.yMin + 120f, world.yMax - 120f));
            float height;
            if (!generator.TrySampleHeight(new Vector3(candidate.x, 0f, candidate.y), out height))
            {
                continue;
            }
            if (height < generator.WaterLevel + 1.5f)
            {
                continue;
            }
            float roadDistance = 200f;
            if (layout != null && layout.Roads != null && layout.Roads.SegmentCount > 0)
            {
                RoadSample road = layout.Roads.Sample(candidate, 200f, buffer);
                roadDistance = road.Hit ? road.Distance : 200f;
            }
            float score = Mathf.Min(roadDistance, 80f) - Mathf.Abs(height - topHeight * 0.35f) * 0.5f;
            if (score > bestScore)
            {
                bestScore = score;
                open = candidate;
            }
        }
        Vector3 field = Ground(generator, open) + Vector3.up * 1.7f;
        Vector3 across = Ground(generator, Vector2.Lerp(open, world.center, 0.5f)) + Vector3.up * 4f;
        shots.Add(new KeyValuePair<string, Pose>("field", new Pose(field, Quaternion.LookRotation(across - field))));

        Vector3 down = field + (across - field).normalized * 2f;
        shots.Add(new KeyValuePair<string, Pose>("ground", new Pose(field, Quaternion.LookRotation((Ground(generator, new Vector2(down.x, down.z)) - field).normalized + (across - field).normalized * 0.6f))));

        return shots;
    }

    /// <summary>Close views of the bush, tree and rock nearest the map centre: one with the sun behind the camera, one looking into the sun.</summary>
    public static List<KeyValuePair<string, Pose>> CloseupShots(Rig rig, VegetationSpawner vegetation)
    {
        List<KeyValuePair<string, Pose>> shots = new List<KeyValuePair<string, Pose>>();
        Rect world = rig.Generator.WorldRect;
        Vector3 centre = new Vector3(world.center.x, 0f, world.center.y);
        Vector3 sunForward = rig.Sun.transform.forward;
        Vector3 toSun = new Vector3(-sunForward.x, 0f, -sunForward.z);
        toSun = toSun.sqrMagnitude > 0.0001f ? toSun.normalized : Vector3.forward;

        VegetationKind[] kinds = { VegetationKind.Bush, VegetationKind.Tree, VegetationKind.Rock };
        float[] distances = { 3.2f, 13f, 5f };
        for (int k = 0; k < kinds.Length; k++)
        {
            VegetationInstance instance;
            if (!vegetation.TryFindNearest(kinds[k], null, centre, out instance))
            {
                continue;
            }

            float lookHeight = kinds[k] == VegetationKind.Tree ? 4f : 0.6f;
            Vector3 target = instance.Position + Vector3.up * lookHeight * Mathf.Max(0.5f, instance.Scale);
            string name = kinds[k].ToString().ToLowerInvariant();
            for (int side = 0; side < 2; side++)
            {
                Vector3 offset = (side == 0 ? toSun : -toSun) * distances[k];
                Vector3 eyeXZ = instance.Position + offset;
                Vector3 eye = Ground(rig.Generator, new Vector2(eyeXZ.x, eyeXZ.z)) + Vector3.up * 1.7f;
                shots.Add(new KeyValuePair<string, Pose>(name + (side == 0 ? "_lit" : "_backlit"), new Pose(eye, Quaternion.LookRotation(target - eye))));
            }
        }
        return shots;
    }

    static Vector3 Ground(TerrainGenerator generator, Vector2 xz)
    {
        float height;
        generator.TrySampleHeight(new Vector3(xz.x, 0f, xz.y), out height);
        return new Vector3(xz.x, Mathf.Max(height, generator.WaterLevel), xz.y);
    }

    public static void Render(Rig rig, Pose pose, string file)
    {
        rig.Camera.transform.SetPositionAndRotation(pose.position, pose.rotation);
        RenderTexture target = RenderTexture.GetTemporary(Width, Height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        rig.Camera.targetTexture = target;

        // Several frames so grass cells around the camera fill in and temporal effects settle.
        for (int i = 0; i < 6; i++)
        {
            rig.Camera.Render();
        }

        RenderTexture previous = RenderTexture.active;
        RenderTexture.active = target;
        Texture2D image = new Texture2D(Width, Height, TextureFormat.RGB24, false);
        image.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
        image.Apply();
        RenderTexture.active = previous;
        rig.Camera.targetTexture = null;
        RenderTexture.ReleaseTemporary(target);

        File.WriteAllBytes(file, image.EncodeToJPG(88));
        Object.DestroyImmediate(image);
    }
}
