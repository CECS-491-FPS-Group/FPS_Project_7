using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>Unit test of map generation. Builds a map from a climate and a seed, checks every stage of the result (heights, surface layers,
/// edge falloff, roads, vegetation, buildings), saves pictures of it, and confirms that another seed gives a different map and the same
/// seed the same map. Run with
/// Unity.exe -batchmode -projectPath . -executeMethod MapLogicTest.Run -mapClimate forest -mapSeeds 42,99</summary>
public static class MapLogicTest
{
    const int Grid = 96;
    static int errors;
    static int checks;
    static int failures;

    public static void Run()
    {
        string climateId = "forest";
        string seedList = "42,99";
        string output = Path.GetFullPath("Logs/MapTests/MapLogic");
        string[] args = Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length - 1; i++)
        {
            switch (args[i])
            {
                case "-mapClimate": climateId = args[i + 1]; break;
                case "-mapSeeds": seedList = args[i + 1]; break;
                case "-mapTestOutput": output = Path.GetFullPath(args[i + 1]); break;
            }
        }

        int exit = 1;
        try
        {
            List<int> seeds = new List<int>();
            foreach (string seed in seedList.Split(','))
            {
                seeds.Add(int.Parse(seed));
            }
            exit = Test(climateId, seeds, output) ? 0 : 1;
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
        }
        EditorApplication.Exit(exit);
    }

    static bool Test(string climateId, List<int> seeds, string output)
    {
        Directory.CreateDirectory(output);
        checks = 0;
        failures = 0;
        bool previousAsync = EditorSettings.asyncShaderCompilation;
        EditorSettings.asyncShaderCompilation = false;
        Application.logMessageReceived += CountErrors;
        try
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            MapCaptureTool.Rig rig = MapCaptureTool.CreateRig();
            TerrainGenerator generator = rig.Generator;
            List<float[]> heights = new List<float[]>();
            List<string> fingerprints = new List<string>();

            foreach (int seed in seeds)
            {
                Debug.Log("[MapLogicTest] INPUT  climate=" + climateId + " seed=" + seed + "  ->  TerrainGenerator.Generate(new MapRecipe(\"" + climateId + "\", " + seed + "))");
                errors = 0;
                System.Diagnostics.Stopwatch timer = System.Diagnostics.Stopwatch.StartNew();
                generator.GenerateImmediate(new MapRecipe(climateId, seed, null));
                bool built = MapFingerprint.IsComplete(generator);
                Check("generation", built && errors == 0, "finished in " + timer.ElapsedMilliseconds + " ms, " + errors + " errors");
                if (!built)
                {
                    continue;
                }

                float[] grid = Inspect(generator);
                heights.Add(grid);
                fingerprints.Add(MapFingerprint.Of(generator));

                string name = climateId + "_seed" + seed;
                foreach (KeyValuePair<string, Pose> shot in MapCaptureTool.Shots(generator, seed))
                {
                    if (shot.Key == "aerial" || shot.Key == "field")
                    {
                        MapCaptureTool.Render(rig, shot.Value, Path.Combine(output, name + "_" + shot.Key + ".jpg"));
                    }
                }
                RenderTopDown(rig, Path.Combine(output, name + "_top.jpg"));
                Debug.Log("[MapLogicTest] OUTPUT map " + generator.CurrentRecipe + ", fingerprint " + fingerprints[fingerprints.Count - 1] + ", pictures " + name + "_*.jpg");
            }

            for (int i = 1; i < heights.Count; i++)
            {
                float difference = 0f;
                for (int k = 0; k < heights[0].Length; k++)
                {
                    difference += Mathf.Abs(heights[0][k] - heights[i][k]);
                }
                difference /= heights[0].Length;
                Check("seed " + seeds[0] + " vs seed " + seeds[i], fingerprints[0] != fingerprints[i] && difference > 0.5f,
                    "fingerprints " + fingerprints[0] + " and " + fingerprints[i] + ", heights differ by " + difference.ToString("0.0") + " m on average");
            }

            if (fingerprints.Count > 0)
            {
                generator.GenerateImmediate(new MapRecipe(climateId, seeds[0], null));
                string again = MapFingerprint.Of(generator);
                Check("seed " + seeds[0] + " repeated", again == fingerprints[0], "fingerprint " + again + " both times");
            }

            generator.Clear();
            UnityEngine.Object.DestroyImmediate(rig.Root);
        }
        finally
        {
            Application.logMessageReceived -= CountErrors;
            EditorSettings.asyncShaderCompilation = previousAsync;
        }

        Debug.Log("[MapLogicTest] " + (failures == 0 && checks > 0 ? "PASS " : "FAIL ") + (checks - failures) + "/" + checks + " checks, climate " + climateId +
            ", seeds " + string.Join(", ", seeds));
        return failures == 0 && checks > 0;
    }

    static float[] Inspect(TerrainGenerator generator)
    {
        Rect world = generator.WorldRect;
        int side = Grid + 1;
        float[] grid = new float[side * side];
        float min = float.MaxValue;
        float max = float.MinValue;
        double sum = 0;
        for (int y = 0; y < side; y++)
        {
            for (int x = 0; x < side; x++)
            {
                float height;
                generator.TrySampleHeight(new Vector3(world.xMin + world.width * x / Grid, 0f, world.yMin + world.height * y / Grid), out height);
                grid[y * side + x] = height;
                min = Mathf.Min(min, height);
                max = Mathf.Max(max, height);
                sum += height;
            }
        }
        float mean = (float)(sum / grid.Length);
        double variance = 0;
        int nonZero = 0;
        foreach (float height in grid)
        {
            variance += (height - mean) * (height - mean);
            if (Mathf.Abs(height) > 0.01f)
            {
                nonZero++;
            }
        }
        float deviation = Mathf.Sqrt((float)(variance / grid.Length));
        Check("1 heightmap", max - min > 1f && deviation > 0.5f, generator.Chunks.Count + " chunks, heights " + min.ToString("0.0") + " m to " + max.ToString("0.0") +
            " m, standard deviation " + deviation.ToString("0.0") + " m, " + (100f * nonZero / grid.Length).ToString("0") + "% of samples non-zero");

        float water = generator.WaterLevel;
        float edgeMax = float.MinValue;
        int edgeCount = 0;
        int edgeLow = 0;
        float interiorMax = float.MinValue;
        float lowLimit = Mathf.Max(water, min + 0.02f * (max - min));
        for (int y = 0; y < side; y++)
        {
            for (int x = 0; x < side; x++)
            {
                float height = grid[y * side + x];
                if (x == 0 || y == 0 || x == Grid || y == Grid)
                {
                    edgeCount++;
                    edgeMax = Mathf.Max(edgeMax, height);
                    if (height <= lowLimit)
                    {
                        edgeLow++;
                    }
                }
                else if (x > Grid / 4 && x < 3 * Grid / 4 && y > Grid / 4 && y < 3 * Grid / 4)
                {
                    interiorMax = Mathf.Max(interiorMax, height);
                }
            }
        }
        Check("  falloff", edgeLow == edgeCount && interiorMax > edgeMax, edgeLow + "/" + edgeCount + " edge samples at the lowest level (highest edge " + edgeMax.ToString("0.0") +
            " m, water level " + water.ToString("0.0") + " m), interior rises to " + interiorMax.ToString("0.0") + " m");

        TerrainSurfaceSet surface = generator.ActiveClimate != null ? generator.ActiveClimate.surface : null;
        HeightMapSettings heightSettings = generator.ActiveHeightSettings;
        if (surface != null && surface.LayerCount > 0)
        {
            int[] area = new int[surface.LayerCount];
            int land = 0;
            float step = world.width / Grid;
            for (int y = 1; y < Grid; y++)
            {
                for (int x = 1; x < Grid; x++)
                {
                    float height = grid[y * side + x];
                    if (height <= water)
                    {
                        continue;
                    }
                    float dx = (grid[y * side + x + 1] - grid[y * side + x - 1]) / (2f * step);
                    float dz = (grid[(y + 1) * side + x] - grid[(y - 1) * side + x]) / (2f * step);
                    float slope = Mathf.Atan(Mathf.Sqrt(dx * dx + dz * dz)) * Mathf.Rad2Deg;
                    float h01 = Mathf.Clamp01((height - heightSettings.minHeight) / Mathf.Max(heightSettings.maxHeight - heightSettings.minHeight, 0.01f));
                    int best = 0;
                    float bestWeight = 0f;
                    for (int i = 0; i < surface.LayerCount; i++)
                    {
                        SurfaceLayer layer = surface.layers[i];
                        bool applies = h01 >= layer.heightStart && h01 <= layer.heightEnd && slope >= layer.slopeStart && slope <= layer.slopeEnd &&
                            (layer.shoreBand <= 0f || height - water < layer.shoreBand);
                        float weight = applies ? layer.strength * layer.patchCoverage : 0f;
                        if (weight > bestWeight)
                        {
                            bestWeight = weight;
                            best = i;
                        }
                    }
                    area[best]++;
                    land++;
                }
            }
            List<string> painted = new List<string>();
            for (int i = 0; i < area.Length; i++)
            {
                if (land > 0 && area[i] * 100f / land >= 1f)
                {
                    painted.Add(surface.layers[i].name + " " + (area[i] * 100f / land).ToString("0") + "%");
                }
            }
            Check("2 texturing", painted.Count >= 2, surface.LayerCount + " surface layers, dominant layer by height and slope: " + string.Join(", ", painted));
        }
        else
        {
            Check("2 texturing", false, "the climate has no surface set");
        }

        WorldLayout layout = generator.Layout;
        int roads = layout != null && layout.Roads != null ? layout.Roads.RoadCount : 0;
        Check("3 roads", roads > 0, roads + " roads, " + (layout != null && layout.Roads != null ? layout.Roads.SegmentCount : 0) + " segments, " +
            (layout != null ? layout.PointsOfInterest.Length : 0) + " points of interest, " + (layout != null ? layout.Bridges.Length : 0) + " bridges");

        VegetationSpawner vegetation = generator.GetComponent<VegetationSpawner>();
        int trees = vegetation != null ? vegetation.CountOf(VegetationKind.Tree) : 0;
        int bushes = vegetation != null ? vegetation.CountOf(VegetationKind.Bush) : 0;
        int rocks = vegetation != null ? vegetation.CountOf(VegetationKind.Rock) : 0;
        Check("4 vegetation", trees + bushes > 0, trees + " trees, " + bushes + " bushes");

        StructureSpawner structures = generator.GetComponent<StructureSpawner>();
        int buildings = structures != null ? structures.BuildingCount : 0;
        Check("5 buildings", buildings > 0, buildings + " buildings on " + (layout != null ? layout.Plots.Length : 0) + " plots");
        Check("6 objects", rocks > 0 && vegetation.TotalInstances > 0, rocks + " rocks, " + vegetation.TotalInstances + " placed objects in total");
        return grid;
    }

    static void RenderTopDown(MapCaptureTool.Rig rig, string file)
    {
        Rect world = rig.Generator.WorldRect;
        float height = rig.Generator.ActiveHeightSettings.maxHeight + world.height * 0.66f;
        MapCaptureTool.Render(rig, new Pose(new Vector3(world.center.x, height, world.center.y), Quaternion.Euler(90f, 0f, 0f)), file);
    }

    static void Check(string name, bool passed, string detail)
    {
        checks++;
        if (!passed)
        {
            failures++;
        }
        Debug.Log("[MapLogicTest] " + (passed ? "PASS " : "FAIL ") + name + ": " + detail);
    }

    static void CountErrors(string condition, string stackTrace, LogType type)
    {
        if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
        {
            errors++;
        }
    }
}
