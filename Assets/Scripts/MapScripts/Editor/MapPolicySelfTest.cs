using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>Simulates rating sessions to check that the learning loop works before any human has rated a map.
///
/// Each simulated rater has hidden ideal values for every parameter (one deliberately beyond the climate's range). Two arms rate the
/// same number of maps per climate: the old way (parameters drawn uniformly from the ranges, nothing learned) and the policy (Thompson
/// sampling, updated after every rating exactly as MapRatingSession does). Rounds are compared by the hidden true quality of the maps
/// each arm showed, by how close the learned ideals get to the hidden ones, and by how often the model guesses a score's direction
/// before the rater answers. This proves the mechanics; only human ratings make the result meaningful.</summary>
public static class MapPolicySelfTest
{
    const string OutputFolder = "Logs/MapQualitySelfTest/";
    static readonly string[] Climates = { "hillside", "mountains", "forest" };
    const int Rounds = 80;
    const int ScoresPerMap = 6;

    sealed class Rater
    {
        public float[] Ideal = new float[MapParamInfo.Count];
    }

    [MenuItem("Tools/Map/Quality/Run Learning Loop Self-Test (simulated raters)")]
    public static void RunMenu()
    {
        string report = Run();
        Debug.Log(report);
        EditorUtility.DisplayDialog("Learning loop self-test", "Report written to " + OutputFolder + "PolicySelfTest.md", "OK");
    }

    public static void RunFromCommandLine()
    {
        int exit = 0;
        try
        {
            Debug.Log("[MapPolicySelfTest]\n" + Run());
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            exit = 1;
        }
        EditorApplication.Exit(exit);
    }

    public static string Run()
    {
        ClimateCatalog catalog = ClimateCatalog.Load();
        MapDirector.Templates templates = new MapDirector.Templates
        {
            Mesh = AssetDatabase.LoadAssetAtPath<MeshSettings>("Assets/Terrain Assets/New Mesh Settings 1.asset"),
            World = AssetDatabase.LoadAssetAtPath<WorldSettings>("Assets/Terrain Assets/New World Settings.asset"),
            Height = AssetDatabase.LoadAssetAtPath<HeightMapSettings>("Assets/Terrain Assets/New Height Map Settings 1.asset")
        };

        StringBuilder report = new StringBuilder();
        report.AppendLine("# Learning loop self-test (simulated raters)");
        report.AppendLine();
        report.AppendLine("Run " + DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm") + " UTC. " + Rounds + " maps per climate per arm, " + ScoresPerMap +
            " parameter scores per map. True quality is the hidden rater's noise-free score from 1 to 10.");
        report.AppendLine();
        report.AppendLine("| Climate | Arm | Maps 1-20 | 21-40 | 41-60 | 61-80 | Ideal error at end | Direction guessed (last 40) |");
        report.AppendLine("|---|---|---|---|---|---|---|---|");

        List<MapRatingRecord> allRecords = new List<MapRatingRecord>();
        System.Diagnostics.Stopwatch timer = System.Diagnostics.Stopwatch.StartNew();
        float[] armTotals = new float[2];
        float[] armLate = new float[2];
        List<string> suggestions = new List<string>();

        for (int c = 0; c < Climates.Length; c++)
        {
            ClimateProfile climate = catalog.Find(Climates[c]);
            if (climate == null)
            {
                continue;
            }
            Rater rater = MakeRater(climate, 1000 + c);

            for (int arm = 0; arm < 2; arm++)
            {
                bool learning = arm == 1;
                MapPolicy policy = new MapPolicy();
                System.Random random = new System.Random(77 + c * 10 + arm);
                float[] quality = new float[Rounds];
                int guessed = 0, right = 0;

                for (int round = 0; round < Rounds; round++)
                {
                    int seed = random.Next();
                    MapParameters parameters = learning ? policy.Sample(climate, seed, PolicyMode.Explore) : MapParameters.Sample(climate, seed);
                    MapRecipe recipe = new MapRecipe(climate.id, seed, parameters);
                    MapSelection evaluated = MapDirector.Evaluate(climate, recipe, templates, null, false, null);
                    bool passes = evaluated.Source != "rejected";

                    float truth = TrueQuality(climate, rater, parameters.values, passes);
                    quality[round] = truth;
                    MapRatingRecord record = Rate(climate, rater, recipe, evaluated, truth, random, learning ? "policy" : "uniform");

                    if (learning)
                    {
                        float[] predicted = policy.PredictScores(climate, parameters.values);
                        foreach (ParamScore score in record.parameterScores)
                        {
                            float guess = predicted[(int)score.param];
                            if (round >= Rounds - 40 && score.score != 0 && guess != ParameterFeedback.NoPrediction)
                            {
                                guessed++;
                                if (Mathf.Sign(guess) == Mathf.Sign(score.score) && Mathf.Abs(guess) >= 0.25f)
                                {
                                    right++;
                                }
                            }
                        }
                        record.predictedScores = predicted;
                        policy.Observe(record, climate);
                    }
                    allRecords.Add(record);
                }

                float idealError = learning ? IdealError(policy, climate, rater) : float.NaN;
                Func<int, int, string> block = (from, to) => quality.Skip(from).Take(to - from).Average().ToString("0.00");
                report.AppendLine("| " + climate.id + " | " + (learning ? "learning policy" : "uniform (old)") + " | " + block(0, 20) + " | " + block(20, 40) + " | " +
                    block(40, 60) + " | " + block(60, 80) + " | " + (learning ? idealError.ToString("0.000") : "-") + " | " +
                    (learning && guessed > 0 ? (right * 100f / guessed).ToString("0") + "% of " + guessed : "-") + " |");
                armTotals[arm] += quality.Average();
                armLate[arm] += quality.Skip(Rounds - 20).Average();

                if (learning)
                {
                    foreach (string line in policy.Describe(catalog, 3).Split('\n'))
                    {
                        if (line.Contains("consider"))
                        {
                            suggestions.Add(line.Trim());
                        }
                    }
                }
            }
        }

        int climatesRun = Climates.Length;
        report.AppendLine();
        report.AppendLine("Average true quality over all maps: uniform " + (armTotals[0] / climatesRun).ToString("0.00") + ", learning policy " +
            (armTotals[1] / climatesRun).ToString("0.00") + ". Last 20 maps: uniform " + (armLate[0] / climatesRun).ToString("0.00") + ", learning policy " +
            (armLate[1] / climatesRun).ToString("0.00") + ".");
        report.AppendLine();
        report.AppendLine("Ideal error is the mean distance between learned and hidden ideals, as a share of each parameter's range (0.5 would be no better than guessing the middle of a uniform range).");
        report.AppendLine();
        report.AppendLine("Each simulated rater wants one parameter above its climate's maximum. Range suggestions the policy made:");
        report.AppendLine();
        report.AppendLine(suggestions.Count > 0 ? string.Join("\n", suggestions) : "(none)");
        report.AppendLine();
        report.AppendLine("Simulation took " + timer.Elapsed.TotalSeconds.ToString("0.0") + " s.");
        report.AppendLine();

        // The same records through the full trainer: score models compared, guess replay, learned ideals.
        Directory.CreateDirectory(OutputFolder);
        string training = MapQualityTrainer.Train(allRecords, OutputFolder + "PolicySelfTestModel.json", OutputFolder + "PolicySelfTestTraining.md", true);
        report.AppendLine("## Trainer on the simulated ratings");
        report.AppendLine();
        report.AppendLine(Section(training, "## Score model", "## Per-climate readiness"));
        report.AppendLine(Section(training, "## How well the model guesses", "## Parameter ideals"));

        File.WriteAllText(OutputFolder + "PolicySelfTest.md", report.ToString());
        return report.ToString();
    }

    static string Section(string text, string start, string end)
    {
        int a = text.IndexOf(start, StringComparison.Ordinal);
        if (a < 0)
        {
            return "";
        }
        int b = text.IndexOf(end, a + start.Length, StringComparison.Ordinal);
        return b < 0 ? text.Substring(a) : text.Substring(a, b - a);
    }

    /// <summary>A hidden rater: ideals spread inside the range, plus one parameter they want beyond the maximum.</summary>
    static Rater MakeRater(ClimateProfile climate, int seed)
    {
        System.Random random = new System.Random(seed);
        Rater rater = new Rater();
        List<int> rateable = new List<int>();
        for (int p = 0; p < MapParamInfo.Count; p++)
        {
            rater.Ideal[p] = 0.15f + 0.7f * (float)random.NextDouble();
            if (ParameterFeedback.IsRateable(climate, (MapParam)p))
            {
                rateable.Add(p);
            }
        }
        if (rateable.Count > 0)
        {
            rater.Ideal[rateable[random.Next(rateable.Count)]] = 1.2f;
        }
        return rater;
    }

    /// <summary>The hidden rater's noise-free opinion: 9 at the ideals, falling with squared distance, 3 points lower if the map is unplayable.</summary>
    static float TrueQuality(ClimateProfile climate, Rater rater, float[] values, bool passesRules)
    {
        float sum = 0f;
        int count = 0;
        for (int p = 0; p < MapParamInfo.Count; p++)
        {
            if (!ParameterFeedback.IsRateable(climate, (MapParam)p))
            {
                continue;
            }
            float d = (climate.GetRange((MapParam)p).Normalise(values[p]) - rater.Ideal[p]) / 0.3f;
            sum += d * d;
            count++;
        }
        float quality = 9f - 2.2f * (count > 0 ? sum / count : 0f) - (passesRules ? 0f : 3f);
        return Mathf.Clamp(quality, 1f, 10f);
    }

    static MapRatingRecord Rate(ClimateProfile climate, Rater rater, MapRecipe recipe, MapSelection evaluated, float truth, System.Random random, string source)
    {
        List<int> rateable = Enumerable.Range(0, MapParamInfo.Count).Where(p => ParameterFeedback.IsRateable(climate, (MapParam)p)).OrderBy(p => random.Next()).ToList();
        List<ParamScore> scores = new List<ParamScore>();
        foreach (int p in rateable.Take(ScoresPerMap))
        {
            float t = climate.GetRange((MapParam)p).Normalise(recipe.parameters[p]);
            float z = (t - rater.Ideal[p]) / ParameterBelief.Tolerance + Gaussian(random) * 0.5f;
            int score = z < -1.5f ? -2 : z < -0.5f ? -1 : z <= 0.5f ? 0 : z <= 1.5f ? 1 : 2;
            scores.Add(new ParamScore((MapParam)p, score));
        }

        return new MapRatingRecord
        {
            id = Guid.NewGuid().ToString("N"),
            rater = "simulated_" + climate.id,
            timestampUtc = DateTime.UtcNow.AddSeconds(random.Next(1000000)).ToString("o"),
            climateId = climate.id,
            seed = recipe.seed,
            generatorVersion = recipe.generatorVersion,
            source = source,
            parameters = recipe.parameters,
            metrics = evaluated.Metrics,
            ruleScore = evaluated.RuleScore,
            passedRules = evaluated.Source != "rejected",
            overall = Mathf.Clamp(Mathf.Round(truth + Gaussian(random) * 0.7f), 1f, 10f),
            good = truth >= 6.5f ? 1 : -1,
            parameterScores = scores.ToArray()
        };
    }

    /// <summary>Mean distance between the learned and hidden ideals over the climate's rateable parameters, both clamped to the range.</summary>
    static float IdealError(MapPolicy policy, ClimateProfile climate, Rater rater)
    {
        float sum = 0f;
        int count = 0;
        for (int p = 0; p < MapParamInfo.Count; p++)
        {
            if (!ParameterFeedback.IsRateable(climate, (MapParam)p))
            {
                continue;
            }
            ParameterBelief belief = policy.Find(climate.id, (MapParam)p);
            float learned = belief != null ? belief.Mean : 0.5f;
            sum += Mathf.Abs(Mathf.Clamp01(learned) - Mathf.Clamp01(rater.Ideal[p]));
            count++;
        }
        return count > 0 ? sum / count : 0f;
    }

    static float Gaussian(System.Random random)
    {
        double u1 = 1.0 - random.NextDouble();
        double u2 = random.NextDouble();
        return (float)(Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2));
    }
}
