using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;

/// <summary>Exercises the whole quality pipeline without human labels: real candidate maps are generated and measured, labelled by a
/// hidden synthetic "rater" with per-rater bias and noise, then trained and evaluated exactly as real ratings would be. Proves the
/// pipeline recovers a known signal; it is not a substitute for real ratings and never overwrites the shipped model.</summary>
public static class MapQualitySelfTest
{
    const string OutputFolder = "Logs/MapQualitySelfTest/";

    [MenuItem("Tools/Map/Quality/Run Pipeline Self-Test (synthetic labels)")]
    public static void RunMenu()
    {
        Run(270);
    }

    public static void RunFromCommandLine()
    {
        int exit = 0;
        try
        {
            Run(270);
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            exit = 1;
        }
        EditorApplication.Exit(exit);
    }

    public static void Run(int mapsToLabel)
    {
        ClimateCatalog catalog = ClimateCatalog.Load();
        MapDirector.Templates templates = new MapDirector.Templates
        {
            Mesh = AssetDatabase.LoadAssetAtPath<MeshSettings>("Assets/Terrain Assets/New Mesh Settings 1.asset"),
            World = AssetDatabase.LoadAssetAtPath<WorldSettings>("Assets/Terrain Assets/New World Settings.asset"),
            Height = AssetDatabase.LoadAssetAtPath<HeightMapSettings>("Assets/Terrain Assets/New Height Map Settings 1.asset")
        };

        System.Random random = new System.Random(12345);
        string[] raters = { "synthetic_harsh", "synthetic_fair", "synthetic_generous" };
        float[] bias = { -0.9f, 0f, 0.7f };
        List<MapRatingRecord> records = new List<MapRatingRecord>();
        Stopwatch timer = Stopwatch.StartNew();
        int rejected = 0;

        for (int i = 0; i < mapsToLabel; i++)
        {
            ClimateProfile climate = catalog.climates[i % catalog.climates.Length];
            int seed = random.Next();
            MapRecipe recipe = new MapRecipe(climate.id, seed, MapParameters.Sample(climate, seed));
            MapSelection evaluation = MapDirector.Evaluate(climate, recipe, templates, null, false, null);
            if (evaluation.Source == "rejected")
            {
                rejected++;
            }

            float truth = HiddenQuality(evaluation.Metrics, evaluation.Recipe.parameters, climate);
            int r = random.Next(raters.Length);
            float overall = Mathf.Clamp(Mathf.Round(5.5f + truth * 1.8f + bias[r] + Gaussian(random) * 0.6f), 1f, 10f);

            MapRatingRecord record = new MapRatingRecord
            {
                id = Guid.NewGuid().ToString("N"),
                rater = raters[r],
                timestampUtc = DateTime.UtcNow.ToString("o"),
                climateId = climate.id,
                seed = seed,
                generatorVersion = MapRecipe.CurrentGeneratorVersion,
                source = "synthetic",
                parameters = evaluation.Recipe.parameters,
                metrics = evaluation.Metrics,
                ruleScore = evaluation.RuleScore,
                passedRules = evaluation.Source != "rejected",
                overall = overall,
                good = random.NextDouble() < 0.1 ? (overall >= 6f ? -1 : 1) : (overall >= 6f + bias[r] ? 1 : -1),
                parameterRatings = SyntheticVerdicts(climate, evaluation.Recipe.parameters, random)
            };
            records.Add(record);
        }

        double perMap = timer.Elapsed.TotalMilliseconds / mapsToLabel;

        // Per-climate health: how often random parameters produce a playable map, why they fail, and typical metrics.
        System.Text.StringBuilder health = new System.Text.StringBuilder();
        health.AppendLine("\n## Climate health (random parameters)\n");
        health.AppendLine("| Climate | Pass | Water | Walkable | Largest region | Steep | Sightlines open | Cover/ha | Main failure |");
        health.AppendLine("|---|---|---|---|---|---|---|---|---|");
        foreach (IGrouping<string, MapRatingRecord> group in records.GroupBy(r => r.climateId))
        {
            ClimateProfile climate = catalog.Find(group.Key);
            Dictionary<string, int> reasons = new Dictionary<string, int>();
            foreach (MapRatingRecord record in group)
            {
                foreach (string problem in MapQualityRules.Evaluate(record.metrics, climate).Problems)
                {
                    int count;
                    reasons.TryGetValue(problem, out count);
                    reasons[problem] = count + 1;
                }
            }
            string worst = reasons.Count == 0 ? "-" : reasons.OrderByDescending(p => p.Value).First().Key + " (" + reasons.OrderByDescending(p => p.Value).First().Value + ")";
            Func<MapMetric, string> mean = metric => group.Average(r => r.metrics[(int)metric]).ToString("0.00");
            health.AppendLine("| " + group.Key + " | " + group.Count(r => r.passedRules) + "/" + group.Count() + " | " + mean(MapMetric.WaterFraction) + " | " +
                mean(MapMetric.WalkableFraction) + " | " + mean(MapMetric.LargestRegion) + " | " + mean(MapMetric.SteepFraction) + " | " +
                mean(MapMetric.SightlineOpenness) + " | " + group.Average(r => MapQualityRules.Cover(r.metrics)).ToString("0") + " | " + worst + " |");
        }
        Directory.CreateDirectory(OutputFolder);
        string report = MapQualityTrainer.Train(records, OutputFolder + "SelfTestModel.json", OutputFolder + "SelfTestReport.md", true);

        // Match-time selection cost with the rules, as a server would run it before the model is trained.
        timer.Restart();
        List<string> picks = new List<string>();
        foreach (ClimateProfile climate in catalog.climates)
        {
            MapSelection selection = MapDirector.ChooseForMatch(climate, templates, new MapDirectorOptions(), new System.Random(7));
            picks.Add("- " + climate.id + ": " + selection);
        }
        double perMatch = timer.Elapsed.TotalMilliseconds / catalog.climates.Length;

        string summary = "\n## Timing\n\nEvaluating one candidate (layout and metrics, no meshes): " + perMap.ToString("0") + " ms.\n" +
            "Choosing a match map (24 drawn, 8 evaluated, rules only): " + perMatch.ToString("0") + " ms per climate.\n" +
            "Candidates rejected by the hard filter: " + rejected + " of " + mapsToLabel + ".\n\n## Match picks\n\n" + string.Join("\n", picks) + "\n";
        summary += health.ToString();
        File.AppendAllText(OutputFolder + "SelfTestReport.md", summary);
        Debug.Log("[MapQualitySelfTest]\n" + report + summary);
    }

    /// <summary>Drives the rating station like a person would: open the scene, generate, rate, save, check the file, undo.</summary>
    public static void StationSmokeTest()
    {
        int exit = 0;
        try
        {
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/Scenes/MapRatingScene.unity");
            MapRatingStation station = UnityEngine.Object.FindFirstObjectByType<MapRatingStation>();
            const string rater = "smoke_test";
            string file = MapRatingDataset.FileFor(rater);
            int before = File.Exists(file) ? File.ReadAllLines(file).Length : 0;

            for (int i = 0; i < 3; i++)
            {
                Stopwatch timer = Stopwatch.StartNew();
                station.NextMap();
                long ms = timer.ElapsedMilliseconds;
                VegetationSpawner vegetation = station.generator.GetComponent<VegetationSpawner>();
                Debug.Log(string.Format("[StationSmokeTest] {0} via {1}: built in {2} ms, rules {3} ({4:0.00}), {5} vegetation instances, {6} chunks",
                    station.recipe, station.source, ms, station.passedRules ? "pass" : "fail", station.ruleScore,
                    vegetation != null ? vegetation.TotalInstances : 0, station.generator.Chunks.Count));
            }

            station.overall = 7f;
            station.good = 1;
            station.verdicts[(int)MapParam.TreeDensity].verdict = ParamVerdict.TooLow;
            station.verdicts[(int)MapParam.TreeDensity].severity = 4f;
            station.Save(rater);
            int after = File.ReadAllLines(file).Length;
            MapRatingRecord saved = JsonUtility.FromJson<MapRatingRecord>(File.ReadAllLines(file)[after - 1]);
            bool ok = after == before + 1 && saved.overall == 7f && saved.parameterRatings.Length == 1 && saved.metrics.Length == MapMetricInfo.Count;
            MapRatingDataset.RemoveLast(rater);
            if (File.Exists(file) && File.ReadAllLines(file).Length == 0)
            {
                File.Delete(file);
            }
            Debug.Log("[StationSmokeTest] save round trip " + (ok ? "OK" : "FAILED") + ": " + JsonUtility.ToJson(saved).Substring(0, 160) + "...");
            exit = ok ? 0 : 1;
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            exit = 1;
        }
        EditorApplication.Exit(exit);
    }

    /// <summary>The hidden "truth" the synthetic raters follow. Deliberately different from the rule score so the model has something to learn.</summary>
    static float HiddenQuality(float[] m, float[] p, ClimateProfile climate)
    {
        float cover = m[(int)MapMetric.TreesPerHectare] + m[(int)MapMetric.RocksPerHectare] + m[(int)MapMetric.PlotsPerHectare] * 4f;
        float z = 0f;
        z += -Mathf.Abs(m[(int)MapMetric.SightlineOpenness] - 0.35f) * 4f;
        z += Mathf.Clamp01(cover / 25f) * 1.2f;
        z += -Mathf.Max(0f, m[(int)MapMetric.WaterFraction] - 0.3f) * 5f;
        z += -Mathf.Max(0f, m[(int)MapMetric.SteepFraction] - 0.2f) * 4f;
        z += -m[(int)MapMetric.PoiHeightSpread] * 1.5f;
        z += m[(int)MapMetric.LargestRegion] * 1.5f;
        // Raters in this test dislike the tallest relief in each climate.
        z += -Mathf.Max(0f, climate.GetRange(MapParam.HeightMultiplier).Normalise(p[(int)MapParam.HeightMultiplier]) - 0.75f) * 3f;
        return z - 0.5f;
    }

    static ParamRating[] SyntheticVerdicts(ClimateProfile climate, float[] p, System.Random random)
    {
        float t = climate.GetRange(MapParam.HeightMultiplier).Normalise(p[(int)MapParam.HeightMultiplier]);
        if (t > 0.85f && random.NextDouble() < 0.7)
        {
            return new[] { new ParamRating { param = MapParam.HeightMultiplier, verdict = ParamVerdict.TooHigh, severity = 6f } };
        }
        if (t < 0.4f && random.NextDouble() < 0.3)
        {
            return new[] { new ParamRating { param = MapParam.HeightMultiplier, verdict = ParamVerdict.Fine } };
        }
        return new ParamRating[0];
    }

    static float Gaussian(System.Random random)
    {
        double u1 = 1.0 - random.NextDouble();
        double u2 = random.NextDouble();
        return (float)(Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2));
    }
}
