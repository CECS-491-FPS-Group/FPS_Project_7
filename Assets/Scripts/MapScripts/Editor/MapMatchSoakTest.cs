using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Debug = UnityEngine.Debug;

/// <summary>Builds real match maps end to end, chosen by the <see cref="MapDirector"/> exactly as a match chooses them, and checks each
/// one is playable: it passed the filter, built every chunk with no errors, has solid ground under every point of interest, has plenty
/// of clear, dry, walkable spawn spots spread across the map, is closed in by the boundary walls, and builds identically a second time
/// (which is what lets every client build the same map from the recipe). Report: Logs/MapQualitySelfTest/MatchSoakTest.md.
/// Headless: Unity.exe -batchmode -projectPath . -executeMethod MapMatchSoakTest.RunFromCommandLine [-soakMaps 6] -quit</summary>
public static class MapMatchSoakTest
{
    const string ReportPath = "Logs/MapQualitySelfTest/MatchSoakTest.md";
    const int SpawnProbes = 240;
    const int MinimumSpawnSpots = 24;
    const float MaxSpawnSlope = 35f;
    // Opposing teams need room: the two farthest spawn spots must be at least this share of the map's width apart.
    const float MinimumSpawnSpread = 0.5f;

    public sealed class MapResult
    {
        public MapSelection Selection;
        public bool PassedRules;
        public long ChooseMs;
        public long BuildMs;
        public bool Built;
        public int Errors;
        public int Poi;
        public int PoiOnGround;
        public int SpawnSpots;
        public float SpawnSpread;
        public bool Enclosed;
        public int Buildings;
        public int Vegetation;
        public string Signature;
        public bool? Repeatable;
        public List<string> Problems = new List<string>();

        public bool Playable
        {
            get { return Problems.Count == 0; }
        }
    }

    [MenuItem("Tools/Map/Quality/Run Match Map Soak Test")]
    public static void RunMenu()
    {
        Run(4);
        EditorUtility.RevealInFinder(ReportPath);
    }

    public static void RunFromCommandLine()
    {
        int perClimate = 6;
        string[] args = Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (args[i] == "-soakMaps")
            {
                int.TryParse(args[i + 1], out perClimate);
            }
        }

        int exit = 0;
        try
        {
            List<MapResult> results = Run(perClimate);
            exit = results.All(r => r.Playable) ? 0 : 1;
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            exit = 1;
        }
        EditorApplication.Exit(exit);
    }

    public static List<MapResult> Run(int perClimate)
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        MapCaptureTool.Rig rig = MapCaptureTool.CreateRig();
        TerrainGenerator generator = rig.Generator;
        MapDirector.Templates templates = MapDirector.Templates.From(generator);
        ClimateCatalog catalog = ClimateCatalog.Load();
        List<MapResult> results = new List<MapResult>();

        int errors = 0;
        Application.LogCallback onLog = (message, stack, type) =>
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
            {
                errors++;
            }
        };
        Application.logMessageReceived += onLog;
        Stopwatch total = Stopwatch.StartNew();
        try
        {
            foreach (ClimateProfile climate in catalog.climates)
            {
                for (int i = 0; i < perClimate; i++)
                {
                    // Seeded per map so a failure can be reproduced; a real match seeds from MapDirector.NewSeed().
                    System.Random random = new System.Random((int)DeterministicRandom.Hash(MapDirector.StableHash(climate.id), (uint)i, 0x534F414Bu, 0u));
                    MapResult result = new MapResult();

                    Stopwatch timer = Stopwatch.StartNew();
                    result.Selection = MapDirector.ChooseForMatch(climate, templates, new MapDirectorOptions(), random);
                    result.ChooseMs = timer.ElapsedMilliseconds;
                    result.PassedRules = result.Selection.Metrics != null && MapQualityRules.Evaluate(result.Selection.Metrics, climate).Passes;

                    int errorsBefore = errors;
                    timer.Restart();
                    generator.GenerateImmediate(result.Selection.Recipe);
                    result.BuildMs = timer.ElapsedMilliseconds;
                    Physics.SyncTransforms();
                    result.Errors = errors - errorsBefore;
                    Inspect(generator, result);

                    // Repeatability: the first map of each climate is built again from the same recipe and must match exactly.
                    if (i == 0)
                    {
                        generator.Clear();
                        generator.GenerateImmediate(result.Selection.Recipe);
                        Physics.SyncTransforms();
                        result.Repeatable = MapFingerprint.Of(generator) == result.Signature;
                        if (result.Repeatable == false)
                        {
                            result.Problems.Add("a second build of the same recipe differs");
                        }
                    }

                    results.Add(result);
                    Debug.Log("[MapMatchSoakTest] " + result.Selection.Recipe + ": " + (result.Playable ? "playable" : string.Join("; ", result.Problems)) +
                        ", build " + result.BuildMs + " ms");
                }
            }
        }
        finally
        {
            Application.logMessageReceived -= onLog;
            generator.Clear();
        }

        Directory.CreateDirectory(Path.GetDirectoryName(ReportPath));
        File.WriteAllText(ReportPath, Report(results, perClimate, total.Elapsed.TotalSeconds));
        return results;
    }

    static void Inspect(TerrainGenerator generator, MapResult result)
    {
        if (!result.PassedRules)
        {
            result.Problems.Add("the director chose a map that fails the playability filter");
        }
        result.Built = generator.IsGenerated && generator.ActiveWorldSettings != null && generator.Chunks.Count == generator.ActiveWorldSettings.ChunkCount;
        if (!result.Built)
        {
            result.Problems.Add("generation did not finish every chunk");
        }
        if (result.Errors > 0)
        {
            result.Problems.Add(result.Errors + " errors logged while building");
        }

        Rect world = generator.WorldRect;
        float water = generator.WaterLevel;
        float top = (generator.ActiveHeightSettings != null ? generator.ActiveHeightSettings.maxHeight : 200f) + 500f;

        // Every point of interest (where roads and buildings meet) needs solid, dry ground under it.
        Vector2[] pois = generator.Layout != null ? generator.Layout.PointsOfInterest : new Vector2[0];
        result.Poi = pois.Length;
        foreach (Vector2 poi in pois)
        {
            RaycastHit hit;
            if (Physics.Raycast(new Vector3(poi.x, top, poi.y), Vector3.down, out hit, top * 2f) && hit.point.y > water)
            {
                result.PoiOnGround++;
            }
        }
        if (result.PoiOnGround < result.Poi)
        {
            result.Problems.Add((result.Poi - result.PoiOnGround) + " points of interest have no dry ground under them");
        }

        // Spawn spots: dry, not too steep, and with room for a standing player that is not inside a tree, rock or wall.
        DeterministicRandom rng = new DeterministicRandom(0x5350574Eu);
        List<Vector3> spots = new List<Vector3>();
        float minNormalY = Mathf.Cos(MaxSpawnSlope * Mathf.Deg2Rad);
        for (int i = 0; i < SpawnProbes; i++)
        {
            Vector3 probe = new Vector3(Mathf.Lerp(world.xMin + 40f, world.xMax - 40f, rng.NextFloat()), top,
                Mathf.Lerp(world.yMin + 40f, world.yMax - 40f, rng.NextFloat()));
            RaycastHit hit;
            if (!Physics.Raycast(probe, Vector3.down, out hit, top * 2f) || hit.point.y < water + 0.3f || hit.normal.y < minNormalY)
            {
                continue;
            }
            Vector3 feet = hit.point + Vector3.up * 0.55f;
            if (!Physics.CheckCapsule(feet, feet + Vector3.up * 1.1f, 0.35f, ~0, QueryTriggerInteraction.Ignore))
            {
                spots.Add(hit.point);
            }
        }
        result.SpawnSpots = spots.Count;
        float spread = 0f;
        for (int a = 0; a < spots.Count; a++)
        {
            for (int b = a + 1; b < spots.Count; b++)
            {
                spread = Mathf.Max(spread, Vector2.Distance(new Vector2(spots[a].x, spots[a].z), new Vector2(spots[b].x, spots[b].z)));
            }
        }
        result.SpawnSpread = world.width > 0f ? spread / world.width : 0f;
        if (result.SpawnSpots < MinimumSpawnSpots)
        {
            result.Problems.Add("only " + result.SpawnSpots + " clear spawn spots found");
        }
        if (result.SpawnSpread < MinimumSpawnSpread)
        {
            result.Problems.Add("spawn spots are bunched together (" + result.SpawnSpread.ToString("0.00") + " of the map width)");
        }

        // The boundary must stop a player walking off any edge: cast outward at standing height from near each edge.
        Vector3 centre = new Vector3(world.center.x, 0f, world.center.y);
        result.Enclosed = true;
        Vector3[] directions = { Vector3.forward, Vector3.back, Vector3.left, Vector3.right };
        foreach (Vector3 direction in directions)
        {
            float half = Mathf.Abs(direction.x) > 0f ? world.width * 0.5f : world.height * 0.5f;
            Vector3 start = centre + direction * (half - 30f);
            float height;
            start.y = (generator.TrySampleHeight(start, out height) ? Mathf.Max(height, water) : water) + 1.5f;
            if (!Physics.Raycast(start, direction, 200f, ~0, QueryTriggerInteraction.Ignore))
            {
                result.Enclosed = false;
            }
        }
        if (!result.Enclosed)
        {
            result.Problems.Add("a map edge has no boundary wall");
        }

        StructureSpawner structures = generator.GetComponent<StructureSpawner>();
        VegetationSpawner vegetation = generator.GetComponent<VegetationSpawner>();
        result.Buildings = structures != null ? structures.BuildingCount : 0;
        result.Vegetation = vegetation != null ? vegetation.TotalInstances : 0;
        result.Signature = MapFingerprint.Of(generator);
    }

    static string Report(List<MapResult> results, int perClimate, double seconds)
    {
        StringBuilder text = new StringBuilder();
        int playable = results.Count(r => r.Playable);
        text.AppendLine("# Match map soak test\n");
        text.AppendLine(perClimate + " match maps per climate, chosen by the director as in a real match and fully built (terrain, roads, water, " +
            "buildings, vegetation, boundary). " + playable + " of " + results.Count + " playable. Took " + seconds.ToString("0") + " s.\n");
        text.AppendLine("A map is playable when it passed the filter, every chunk built with no errors, every point of interest has dry ground, " +
            "at least " + MinimumSpawnSpots + " of " + SpawnProbes + " random probes found a clear, dry spot under " + MaxSpawnSlope + " degrees, " +
            "the farthest two spots are at least " + MinimumSpawnSpread + " of the map width apart, and all four edges have walls.\n");
        text.AppendLine("| Climate | Playable | Choose ms (avg / max) | Build ms (avg / max) | POI on ground | Spawn spots (min) | Spread (min) | Buildings (avg) | Vegetation (avg) | Same twice |");
        text.AppendLine("|---|---|---|---|---|---|---|---|---|---|");
        foreach (IGrouping<string, MapResult> group in results.GroupBy(r => r.Selection.Recipe.climateId))
        {
            MapResult first = group.First();
            text.AppendLine("| " + group.Key + " | " + group.Count(r => r.Playable) + "/" + group.Count() +
                " | " + group.Average(r => r.ChooseMs).ToString("0") + " / " + group.Max(r => r.ChooseMs) +
                " | " + group.Average(r => r.BuildMs).ToString("0") + " / " + group.Max(r => r.BuildMs) +
                " | " + group.Sum(r => r.PoiOnGround) + "/" + group.Sum(r => r.Poi) +
                " | " + group.Min(r => r.SpawnSpots) + " | " + group.Min(r => r.SpawnSpread).ToString("0.00") +
                " | " + group.Average(r => r.Buildings).ToString("0") + " | " + group.Average(r => r.Vegetation).ToString("0") +
                " | " + (first.Repeatable == true ? "yes" : first.Repeatable == false ? "NO" : "-") + " |");
        }

        List<MapResult> failed = results.FindAll(r => !r.Playable);
        if (failed.Count > 0)
        {
            text.AppendLine("\n## Problems\n");
            foreach (MapResult result in failed)
            {
                text.AppendLine("- " + result.Selection.Recipe + ": " + string.Join("; ", result.Problems));
            }
        }
        return text.ToString();
    }
}
