using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>Trains the map-quality model from the rating dataset and writes a report. Pipeline (see Docs/MapQualityResearch.md):
/// rater z-scoring, random-forest regressor on debiased scores, random-forest classifier on the good/bad flag, a parameters-only forest
/// for pre-screening, grouped 5-fold cross-validation with a simulated best-of-8 pick, learned parameter ranges, per-climate switch-over.</summary>
public static class MapQualityTrainer
{
    public const string ModelPath = "Assets/Terrain Assets/Resources/MapQualityModel.json";
    public const string ReportPath = MapRatingDataset.Folder + "TrainingReport.md";
    const int MinimumTotalLabels = 150;
    const int MinimumClimateLabels = 30;

    sealed class Row
    {
        public MapRatingRecord Record;
        public ClimateProfile Climate;
        public string Group;
        public float Target;
        public float[] Features;
        public float[] ParameterFeatures;
    }

    [MenuItem("Tools/Map/Quality/Train Model From Ratings")]
    public static void TrainMenu()
    {
        string report = Train(MapRatingDataset.LoadAll(), ModelPath, ReportPath, false);
        Debug.Log(report);
        EditorUtility.DisplayDialog("Map Quality", "Training finished. Report written to " + ReportPath, "OK");
    }

    public static void TrainFromCommandLine()
    {
        int exit = 0;
        try
        {
            Debug.Log(Train(MapRatingDataset.LoadAll(), ModelPath, ReportPath, false));
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            exit = 1;
        }
        EditorApplication.Exit(exit);
    }

    public static string Train(List<MapRatingRecord> records, string modelPath, string reportPath, bool synthetic)
    {
        ClimateCatalog catalog = ClimateCatalog.Load();
        string[] climateIds = catalog.climates.Where(c => c != null).Select(c => c.id).ToArray();
        StringBuilder report = new StringBuilder();
        report.AppendLine("# Map quality model training report");
        report.AppendLine();
        report.AppendLine("Trained " + DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm") + " UTC" + (synthetic ? " on SYNTHETIC labels (pipeline self-test, not human ratings)." : "."));
        report.AppendLine();

        List<Row> rows = BuildRows(records, catalog, climateIds);
        report.AppendLine("Labelled maps: " + rows.Count + " (from " + records.Count + " records, " + rows.Select(r => r.Record.rater).Distinct().Count() + " raters).");
        report.AppendLine();
        report.AppendLine("| Climate | Labels |");
        report.AppendLine("|---|---|");
        foreach (string id in climateIds)
        {
            report.AppendLine("| " + id + " | " + rows.Count(r => r.Record.climateId == id) + " |");
        }
        report.AppendLine();

        MapQualityModel model = new MapQualityModel
        {
            trainedUtc = DateTime.UtcNow.ToString("o"),
            samples = rows.Count,
            synthetic = synthetic,
            climateIds = climateIds
        };

        if (rows.Count < 20)
        {
            report.AppendLine("Too few labels to train (need at least 20). The game keeps using the rule score.");
            model.ranges = LearnRanges(records, catalog, report).ToArray();
            TrainPolicy(records, catalog, Path.Combine(Path.GetDirectoryName(modelPath), "MapPolicy.json"), report);
            Save(model, modelPath, report, reportPath);
            return report.ToString();
        }

        float[][] x = rows.Select(r => r.Features).ToArray();
        float[] y = rows.Select(r => r.Target).ToArray();
        float[] rules = rows.Select(r => r.Record.ruleScore).ToArray();
        model.scoreMean = rows.Average(r => r.Record.overall);
        model.scoreStd = Mathf.Max(0.5f, StdDev(rows.Select(r => r.Record.overall).ToArray()));

        // Cross-validated predictions, grouped so the same map never sits in train and test. Three score models compete: the random
        // forest, a Gaussian process (better with few labels) and their average; the best cross-validated one is used in the game.
        float[] outOfBag;
        model.score = RandomForest.Train(x, y, false, RandomForest.Options.Regression(x[0].Length), out outOfBag);
        float[] relevance = Relevance(model.score.FeatureImportance());
        float[] forestCv = CrossValidate(rows, x, y, false, 5);
        float[] gpCv = CrossValidateGp(rows, x, y, relevance, 5);
        float[] ensembleCv = forestCv.Select((v, i) => 0.5f * (v + gpCv[i])).ToArray();
        model.forestSpearman = Spearman(forestCv, y);
        model.gpSpearman = Spearman(gpCv, y);
        model.ensembleSpearman = Spearman(ensembleCv, y);
        model.rulesSpearman = Spearman(rules, y);
        model.gp = GaussianProcess.Train(x, y, relevance);

        float[] crossValidated = forestCv;
        model.scoreSource = "forest";
        model.scoreSpearman = model.forestSpearman;
        if (model.gpSpearman > model.scoreSpearman)
        {
            crossValidated = gpCv;
            model.scoreSource = "gp";
            model.scoreSpearman = model.gpSpearman;
        }
        if (model.ensembleSpearman > model.scoreSpearman)
        {
            crossValidated = ensembleCv;
            model.scoreSource = "ensemble";
            model.scoreSpearman = model.ensembleSpearman;
        }

        report.AppendLine("## Score model (rater-normalised scores)");
        report.AppendLine();
        report.AppendLine("| Score model | Spearman (5-fold, grouped by map) |");
        report.AppendLine("|---|---|");
        report.AppendLine("| Random forest | " + model.forestSpearman.ToString("0.000") + " |");
        report.AppendLine("| Gaussian process (length " + model.gp.lengthScale.ToString("0.00") + ", noise share " +
            (model.gp.noiseVariance / Mathf.Max(1e-4f, model.gp.noiseVariance + model.gp.signalVariance)).ToString("0.00") + ") | " + model.gpSpearman.ToString("0.000") + " |");
        report.AppendLine("| Average of both | " + model.ensembleSpearman.ToString("0.000") + " |");
        report.AppendLine("| Hand-written rules | " + model.rulesSpearman.ToString("0.000") + " |");
        report.AppendLine();
        report.AppendLine("Used in game: " + model.scoreSource + ".");
        report.AppendLine();
        report.AppendLine("| Measure | Model | Rules |");
        report.AppendLine("|---|---|---|");
        BestOfN(rows, crossValidated, rules, y, report);
        report.AppendLine();

        // Good/bad classifier, when both classes are present.
        int goods = rows.Count(r => r.Record.good > 0);
        int bads = rows.Count(r => r.Record.good < 0);
        if (goods >= 8 && bads >= 8)
        {
            List<Row> flagged = rows.Where(r => r.Record.good != 0).ToList();
            float[][] fx = flagged.Select(r => r.Features).ToArray();
            float[] fy = flagged.Select(r => r.Record.good > 0 ? 1f : 0f).ToArray();
            float[] cv = CrossValidate(flagged, fx, fy, true, 5);
            model.goodAuc = Auc(cv, fy);
            float[] unused;
            model.goodness = RandomForest.Train(fx, fy, true, RandomForest.Options.Classification(fx[0].Length), out unused);
            report.AppendLine("Good/bad classifier: " + goods + " good, " + bads + " bad, cross-validated ROC-AUC " + model.goodAuc.ToString("0.000") + ".");
        }
        else
        {
            report.AppendLine("Good/bad classifier skipped: needs at least 8 good and 8 bad flags (have " + goods + " and " + bads + ").");
        }
        report.AppendLine();

        float[][] px = rows.Select(r => r.ParameterFeatures).ToArray();
        float[] prescreenCv = CrossValidate(rows, px, y, false, 5, true);
        model.prescreenSpearman = Spearman(prescreenCv, y);
        model.prescreen = RandomForest.Train(px, y, false, RandomForest.Options.Regression(px[0].Length), out outOfBag);
        report.AppendLine("Parameters-only pre-screen: Spearman " + model.prescreenSpearman.ToString("0.000") +
            (model.prescreenSpearman >= 0.3f ? " (used to pick which candidates to evaluate)." : " (below 0.3, so candidates are evaluated in random order)."));
        report.AppendLine();

        // Per-climate switch from rules to the model.
        report.AppendLine("## Per-climate readiness");
        report.AppendLine();
        report.AppendLine("| Climate | Labels | Model Spearman | Rules Spearman | Uses model |");
        report.AppendLine("|---|---|---|---|---|");
        List<ClimateModelStatus> statuses = new List<ClimateModelStatus>();
        foreach (string id in climateIds)
        {
            int[] idx = Enumerable.Range(0, rows.Count).Where(i => rows[i].Record.climateId == id).ToArray();
            float modelRho = idx.Length >= 5 ? Spearman(idx.Select(i => crossValidated[i]).ToArray(), idx.Select(i => y[i]).ToArray()) : 0f;
            float rulesRho = idx.Length >= 5 ? Spearman(idx.Select(i => rules[i]).ToArray(), idx.Select(i => y[i]).ToArray()) : 0f;
            bool use = rows.Count >= MinimumTotalLabels && idx.Length >= MinimumClimateLabels && modelRho > rulesRho;
            statuses.Add(new ClimateModelStatus { climateId = id, labels = idx.Length, useModel = use });
            report.AppendLine("| " + id + " | " + idx.Length + " | " + modelRho.ToString("0.00") + " | " + rulesRho.ToString("0.00") + " | " + (use ? "yes" : "no") + " |");
        }
        model.climates = statuses.ToArray();
        report.AppendLine();
        report.AppendLine("A climate switches to the model at " + MinimumTotalLabels + " labels in total and " + MinimumClimateLabels +
            " in that climate, once the model ranks maps better than the rules in cross-validation. Until then the rules choose, inside the learned ranges.");
        report.AppendLine();

        // What the ratings depend on.
        string[] names = MapFeatures.Names(climateIds, false);
        float[] importance = model.score.FeatureImportance();
        report.AppendLine("## Most influential inputs");
        report.AppendLine();
        foreach (int i in Enumerable.Range(0, importance.Length).OrderByDescending(i => importance[i]).Take(12))
        {
            report.AppendLine("- " + names[i] + ": " + (importance[i] * 100f).ToString("0.0") + "%");
        }
        report.AppendLine();

        model.ranges = LearnRanges(records, catalog, report).ToArray();
        TrainPolicy(records, catalog, Path.Combine(Path.GetDirectoryName(modelPath), "MapPolicy.json"), report);
        Save(model, modelPath, report, reportPath);
        return report.ToString();
    }

    static List<Row> BuildRows(List<MapRatingRecord> records, ClimateCatalog catalog, string[] climateIds)
    {
        List<MapRatingRecord> labelled = records.Where(r => r.overall > 0f && r.metrics != null && r.metrics.Length > 0).ToList();
        List<Row> rows = new List<Row>();
        if (labelled.Count == 0)
        {
            return rows;
        }

        // Each rater's scores are standardised, shrunk toward the global mean and spread when a rater has few ratings,
        // which removes "harsh" and "generous" raters without trusting a handful of labels too much.
        float globalMean = labelled.Average(r => r.overall);
        float globalStd = Mathf.Max(0.5f, StdDev(labelled.Select(r => r.overall).ToArray()));
        Dictionary<string, float[]> raterStats = new Dictionary<string, float[]>();
        foreach (IGrouping<string, MapRatingRecord> group in labelled.GroupBy(r => r.rater ?? ""))
        {
            float[] scores = group.Select(r => r.overall).ToArray();
            float weight = scores.Length / (scores.Length + 10f);
            float mean = Mathf.Lerp(globalMean, scores.Average(), weight);
            float std = Mathf.Lerp(globalStd, Mathf.Max(0.5f, StdDev(scores)), weight);
            raterStats[group.Key] = new[] { mean, std };
        }

        foreach (MapRatingRecord record in labelled)
        {
            ClimateProfile climate = catalog.Find(record.climateId);
            float[] stats = raterStats[record.rater ?? ""];
            rows.Add(new Row
            {
                Record = record,
                Climate = climate,
                Group = record.climateId + ":" + record.seed + ":" + string.Join(",", record.parameters.Select(v => v.ToString("0.###"))),
                Target = (record.overall - stats[0]) / stats[1],
                Features = MapFeatures.Build(climateIds, record.climateId, climate, record.parameters, record.metrics, record.ruleScore, false),
                ParameterFeatures = MapFeatures.Build(climateIds, record.climateId, climate, record.parameters, null, 0f, true)
            });
        }
        return rows;
    }

    static float[] CrossValidate(List<Row> rows, float[][] x, float[] y, bool classify, int folds, bool parametersOnly = false)
    {
        // Folds are assigned per map group, so ratings of the same map stay together.
        List<string> groups = rows.Select(r => r.Group).Distinct().ToList();
        System.Random random = new System.Random(17);
        Dictionary<string, int> fold = groups.OrderBy(g => random.Next()).Select((g, i) => new { g, i }).ToDictionary(p => p.g, p => p.i % folds);
        float[] predictions = new float[rows.Count];

        for (int f = 0; f < folds; f++)
        {
            List<int> train = new List<int>();
            List<int> test = new List<int>();
            for (int i = 0; i < rows.Count; i++)
            {
                (fold[rows[i].Group] == f ? test : train).Add(i);
            }
            if (train.Count < 5 || test.Count == 0)
            {
                continue;
            }

            RandomForest.Options options = classify ? RandomForest.Options.Classification(x[0].Length) : RandomForest.Options.Regression(x[0].Length);
            options.Trees = 120;
            options.Seed = 100 + f;
            float[] unused;
            RandomForest forest = RandomForest.Train(train.Select(i => x[i]).ToArray(), train.Select(i => y[i]).ToArray(), classify, options, out unused);
            foreach (int i in test)
            {
                predictions[i] = forest.Predict(x[i]);
            }
        }
        return predictions;
    }

    /// <summary>The decision the model is for: from 8 random maps of one climate, pick one. Compares the score of the pick by model, by rules and at random.</summary>
    static void BestOfN(List<Row> rows, float[] model, float[] rules, float[] y, StringBuilder report)
    {
        const int pickFrom = 8;
        const int trials = 3000;
        System.Random random = new System.Random(5);
        double modelSum = 0, rulesSum = 0, randomSum = 0, bestSum = 0;
        int done = 0, modelGood = 0, rulesGood = 0, randomGood = 0, withFlags = 0;

        List<IGrouping<string, int>> byClimate = Enumerable.Range(0, rows.Count).GroupBy(i => rows[i].Record.climateId).Where(g => g.Count() >= pickFrom).ToList();
        if (byClimate.Count == 0)
        {
            report.AppendLine("| Best-of-8 pick | needs 8 labels in one climate | |");
            return;
        }

        for (int t = 0; t < trials; t++)
        {
            int[] pool = byClimate[random.Next(byClimate.Count)].ToArray();
            int[] draw = pool.OrderBy(i => random.Next()).Take(pickFrom).ToArray();
            int byModel = draw.OrderByDescending(i => model[i]).First();
            int byRules = draw.OrderByDescending(i => rules[i]).First();
            int byRandom = draw[random.Next(draw.Length)];
            modelSum += y[byModel];
            rulesSum += y[byRules];
            randomSum += y[byRandom];
            bestSum += draw.Max(i => y[i]);
            done++;

            if (draw.All(i => rows[i].Record.good != 0))
            {
                withFlags++;
                modelGood += rows[byModel].Record.good > 0 ? 1 : 0;
                rulesGood += rows[byRules].Record.good > 0 ? 1 : 0;
                randomGood += rows[byRandom].Record.good > 0 ? 1 : 0;
            }
        }

        report.AppendLine("| Best-of-8: mean score of the pick (z) | " + (modelSum / done).ToString("0.00") + " | " + (rulesSum / done).ToString("0.00") + " (random " + (randomSum / done).ToString("0.00") + ") |");
        report.AppendLine("| Best-of-8: regret vs the best of the 8 (z) | " + ((bestSum - modelSum) / done).ToString("0.00") + " | " + ((bestSum - rulesSum) / done).ToString("0.00") + " |");
        if (withFlags > 0)
        {
            report.AppendLine("| Best-of-8: pick rated good | " + (modelGood * 100f / withFlags).ToString("0") + "% | " + (rulesGood * 100f / withFlags).ToString("0") + "% (random " + (randomGood * 100f / withFlags).ToString("0") + "%) |");
        }
    }

    /// <summary>Per climate and parameter: the highest value anyone called too low and the lowest anyone called too high bound the acceptable range.</summary>
    static List<LearnedRange> LearnRanges(List<MapRatingRecord> records, ClimateCatalog catalog, StringBuilder report)
    {
        List<LearnedRange> ranges = new List<LearnedRange>();
        report.AppendLine("## Learned parameter ranges");
        report.AppendLine();
        int lines = 0;

        foreach (IGrouping<string, MapRatingRecord> climateGroup in records.GroupBy(r => r.climateId))
        {
            ClimateProfile climate = catalog.Find(climateGroup.Key);
            if (climate == null)
            {
                continue;
            }

            for (int p = 0; p < MapParamInfo.Count; p++)
            {
                MapParam param = (MapParam)p;
                List<float> low = new List<float>(), high = new List<float>(), fine = new List<float>();
                foreach (MapRatingRecord record in climateGroup)
                {
                    if (record.parameterRatings == null || record.parameters == null || p >= record.parameters.Length)
                    {
                        continue;
                    }
                    foreach (ParamRating rating in record.parameterRatings)
                    {
                        if (rating.param != param)
                        {
                            continue;
                        }
                        float value = record.parameters[p];
                        if (rating.verdict == ParamVerdict.TooLow) low.Add(value);
                        else if (rating.verdict == ParamVerdict.TooHigh) high.Add(value);
                        else if (rating.verdict == ParamVerdict.Fine) fine.Add(value);
                    }
                }

                if (low.Count + high.Count < 2)
                {
                    continue;
                }

                ParamRange original = climate.GetRange(param);
                float min = low.Count > 0 ? Mathf.Max(original.min, low.Max()) : original.min;
                float max = high.Count > 0 ? Mathf.Min(original.max, high.Min()) : original.max;

                // Conflicting verdicts (someone's "too low" above someone's "too high") leave the range alone.
                if (min >= max)
                {
                    report.AppendLine("- " + climate.id + " " + MapParamInfo.Name(param) + ": verdicts conflict, range unchanged.");
                    continue;
                }

                ranges.Add(new LearnedRange { climateId = climate.id, param = param, min = min, max = max, tooLow = low.Count, tooHigh = high.Count, fine = fine.Count });
                report.AppendLine("- " + climate.id + " " + MapParamInfo.Name(param) + ": " + original.min.ToString("0.###") + " to " + original.max.ToString("0.###") +
                    " narrowed to " + min.ToString("0.###") + " to " + max.ToString("0.###") + " (" + low.Count + " too low, " + high.Count + " too high, " + fine.Count + " fine).");
                lines++;
            }
        }

        if (lines == 0)
        {
            report.AppendLine("No parameter has two or more too-low or too-high verdicts yet.");
        }
        report.AppendLine();
        return ranges;
    }

    /// <summary>Relevance weight per input for the Gaussian process: the forest's importance, rescaled so an average input weighs 1.</summary>
    static float[] Relevance(float[] importance)
    {
        float[] weights = new float[importance.Length];
        for (int i = 0; i < importance.Length; i++)
        {
            weights[i] = Mathf.Clamp(importance[i] * importance.Length, 0.05f, 4f);
        }
        return weights;
    }

    static float[] CrossValidateGp(List<Row> rows, float[][] x, float[] y, float[] relevance, int folds)
    {
        List<string> groups = rows.Select(r => r.Group).Distinct().ToList();
        System.Random random = new System.Random(17);
        Dictionary<string, int> fold = groups.OrderBy(g => random.Next()).Select((g, i) => new { g, i }).ToDictionary(p => p.g, p => p.i % folds);
        float[] predictions = new float[rows.Count];

        for (int f = 0; f < folds; f++)
        {
            List<int> train = new List<int>();
            List<int> test = new List<int>();
            for (int i = 0; i < rows.Count; i++)
            {
                (fold[rows[i].Group] == f ? test : train).Add(i);
            }
            if (train.Count < 5 || test.Count == 0)
            {
                continue;
            }
            GaussianProcess gp = GaussianProcess.Train(train.Select(i => x[i]).ToArray(), train.Select(i => y[i]).ToArray(), relevance, 100 + f);
            foreach (int i in test)
            {
                float mean, std;
                gp.Predict(x[i], out mean, out std);
                predictions[i] = mean;
            }
        }
        return predictions;
    }

    /// <summary>Builds the sampling policy from every rating, saves it, and reports what it learned and how well it guesses.</summary>
    public static MapPolicy TrainPolicy(List<MapRatingRecord> records, ClimateCatalog catalog, string policyPath, StringBuilder report)
    {
        GuessReplay(records, catalog, report);

        MapPolicy policy = MapPolicy.Build(records, catalog);
        report.AppendLine("## Parameter ideals learned from per-parameter scores");
        report.AppendLine();
        string learned = policy.Describe(catalog);
        report.AppendLine(string.IsNullOrEmpty(learned) ? "No parameter has three or more scores in one climate yet." : learned);
        report.AppendLine("Rating sessions draw new maps with Thompson sampling from these beliefs; matches draw near the ideals.");
        report.AppendLine();

        Directory.CreateDirectory(Path.GetDirectoryName(policyPath));
        File.WriteAllText(policyPath, JsonUtility.ToJson(policy));
        MapPolicy.Reload();
        return policy;
    }

    /// <summary>Replays the ratings in the order they were made. Before each rating is folded in, the policy guesses every parameter
    /// score the rater gave, using only earlier ratings. This is the honest measure of how well the model guesses what raters think,
    /// and the trend from the first half to the second half shows it learning.</summary>
    public static void GuessReplay(List<MapRatingRecord> records, ClimateCatalog catalog, StringBuilder report)
    {
        List<MapRatingRecord> ordered = records.OrderBy(r => r.timestampUtc ?? "").ToList();
        MapPolicy policy = new MapPolicy();
        int[] guessed = new int[2], sameDirection = new int[2], offTarget = new int[2];
        double[] error = new double[2], baselineError = new double[2];

        for (int i = 0; i < ordered.Count; i++)
        {
            MapRatingRecord record = ordered[i];
            ClimateProfile climate = catalog.Find(record.climateId);
            if (climate == null || record.parameters == null)
            {
                continue;
            }
            int half = i < ordered.Count / 2 ? 0 : 1;
            float[] predicted = policy.PredictScores(climate, record.parameters);
            foreach (ParamScore actual in ParameterFeedback.FromRecord(record))
            {
                float guess = predicted[(int)actual.param];
                if (guess == ParameterFeedback.NoPrediction)
                {
                    continue;
                }
                guessed[half]++;
                error[half] += Mathf.Abs(guess - actual.score);
                baselineError[half] += Mathf.Abs(actual.score);
                if (actual.score != 0)
                {
                    offTarget[half]++;
                    if (Mathf.Sign(guess) == Mathf.Sign(actual.score) && Mathf.Abs(guess) >= 0.25f)
                    {
                        sameDirection[half]++;
                    }
                }
            }
            policy.Observe(record, climate);
        }

        report.AppendLine("## How well the model guesses per-parameter scores");
        report.AppendLine();
        if (guessed[0] + guessed[1] == 0)
        {
            report.AppendLine("No per-parameter scores yet. Rate maps in a rating session to start.");
            report.AppendLine();
            return;
        }
        report.AppendLine("Each score is guessed from earlier ratings only, before the rater's answer is seen.");
        report.AppendLine();
        report.AppendLine("| Ratings | Scores guessed | Mean error (model) | Mean error (always guess \"just right\") | Direction right when off target |");
        report.AppendLine("|---|---|---|---|---|");
        string[] labels = { "First half", "Second half" };
        for (int h = 0; h < 2; h++)
        {
            if (guessed[h] == 0)
            {
                continue;
            }
            report.AppendLine("| " + labels[h] + " | " + guessed[h] + " | " + (error[h] / guessed[h]).ToString("0.00") + " | " +
                (baselineError[h] / guessed[h]).ToString("0.00") + " | " + (offTarget[h] > 0 ? (sameDirection[h] * 100f / offTarget[h]).ToString("0") + "%" : "-") + " |");
        }
        report.AppendLine();
    }

    static void Save(MapQualityModel model, string modelPath, StringBuilder report, string reportPath)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(modelPath));
        File.WriteAllText(modelPath, JsonUtility.ToJson(model));
        Directory.CreateDirectory(Path.GetDirectoryName(reportPath));
        File.WriteAllText(reportPath, report.ToString());
        AssetDatabase.Refresh();
        MapQualityModel.Reload();
    }

    // ------------------------------------------------------------------ statistics

    public static float Spearman(float[] a, float[] b)
    {
        if (a.Length < 3)
        {
            return 0f;
        }
        return Pearson(Ranks(a), Ranks(b));
    }

    static float[] Ranks(float[] values)
    {
        int[] order = Enumerable.Range(0, values.Length).OrderBy(i => values[i]).ToArray();
        float[] ranks = new float[values.Length];
        int k = 0;
        while (k < order.Length)
        {
            int end = k;
            while (end + 1 < order.Length && values[order[end + 1]] == values[order[k]])
            {
                end++;
            }
            float rank = (k + end) * 0.5f;
            for (int j = k; j <= end; j++)
            {
                ranks[order[j]] = rank;
            }
            k = end + 1;
        }
        return ranks;
    }

    static float Pearson(float[] a, float[] b)
    {
        double ma = a.Average(), mb = b.Average(), sab = 0, saa = 0, sbb = 0;
        for (int i = 0; i < a.Length; i++)
        {
            sab += (a[i] - ma) * (b[i] - mb);
            saa += (a[i] - ma) * (a[i] - ma);
            sbb += (b[i] - mb) * (b[i] - mb);
        }
        return saa <= 0 || sbb <= 0 ? 0f : (float)(sab / Math.Sqrt(saa * sbb));
    }

    /// <summary>Probability that a random positive outranks a random negative (Mann-Whitney).</summary>
    static float Auc(float[] scores, float[] labels)
    {
        float[] ranks = Ranks(scores);
        double positiveRanks = 0;
        int positives = 0, negatives = 0;
        for (int i = 0; i < labels.Length; i++)
        {
            if (labels[i] > 0.5f)
            {
                positiveRanks += ranks[i] + 1;
                positives++;
            }
            else
            {
                negatives++;
            }
        }
        if (positives == 0 || negatives == 0)
        {
            return 0.5f;
        }
        return (float)((positiveRanks - positives * (positives + 1) / 2.0) / (positives * (double)negatives));
    }

    static float StdDev(float[] values)
    {
        if (values.Length < 2)
        {
            return 0f;
        }
        double mean = values.Average();
        double sum = values.Sum(v => (v - mean) * (v - mean));
        return (float)Math.Sqrt(sum / (values.Length - 1));
    }
}
