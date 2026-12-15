using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Drives the map rating scene: picks the next map to show (balancing climates and following the active-learning strategy),
/// builds it, and records the rater's verdict to the shared dataset. The inspector (MapRatingStationEditor) is the rating form.
/// Works in edit mode (fly around in the Scene view) and in play mode (FlyCamera on the main camera).</summary>
public class MapRatingStation : MonoBehaviour
{
    public TerrainGenerator generator;
    [Tooltip("Climate to rate. Empty balances across all climates, showing whichever has the fewest labels.")]
    public string climateFilter = "";
    public RatingStrategy strategy = RatingStrategy.Auto;

    [Header("Current map")]
    public MapRecipe recipe;
    public string source;
    public float[] metrics = new float[0];
    public float ruleScore;
    public bool passedRules;
    public List<string> problems = new List<string>();
    public float predictedRating = -1f;
    public float predictionSpread;
    public float predictedGood = -1f;

    [Header("Rating form")]
    [Range(0f, 10f)]
    public float overall;
    public int good;
    public ParamRating[] verdicts = new ParamRating[0];
    [TextArea(2, 5)]
    public string notes = "";

    readonly System.Random random = new System.Random();
    Dictionary<string, int> labelCounts = new Dictionary<string, int>();
    int totalLabels;
    bool countsLoaded;

    public bool HasMap
    {
        get { return generator != null && generator.CurrentMap != null; }
    }

    public int TotalLabels
    {
        get { EnsureCounts(); return totalLabels; }
    }

    public int LabelsFor(string climateId)
    {
        EnsureCounts();
        int count;
        return labelCounts.TryGetValue(climateId, out count) ? count : 0;
    }

    public void RefreshCounts()
    {
        countsLoaded = false;
        EnsureCounts();
    }

    void EnsureCounts()
    {
        if (countsLoaded)
        {
            return;
        }
        countsLoaded = true;
        labelCounts = new Dictionary<string, int>();
        totalLabels = 0;
        foreach (MapRatingRecord record in MapRatingDataset.LoadAll())
        {
            if (!record.HasLabel)
            {
                continue;
            }
            int count;
            labelCounts.TryGetValue(record.climateId, out count);
            labelCounts[record.climateId] = count + 1;
            totalLabels++;
        }
    }

    ClimateProfile PickClimate()
    {
        ClimateCatalog catalog = ClimateCatalog.Load();
        if (!string.IsNullOrEmpty(climateFilter))
        {
            ClimateProfile chosen = catalog.Find(climateFilter);
            if (chosen != null)
            {
                return chosen;
            }
        }

        // Fewest labels first, ties broken at random.
        List<ClimateProfile> options = catalog.Selectable();
        int fewest = int.MaxValue;
        List<ClimateProfile> lowest = new List<ClimateProfile>();
        foreach (ClimateProfile climate in options)
        {
            int count = LabelsFor(climate.id);
            if (count < fewest)
            {
                fewest = count;
                lowest.Clear();
            }
            if (count == fewest)
            {
                lowest.Add(climate);
            }
        }
        return lowest[random.Next(lowest.Count)];
    }

    /// <summary>Chooses and builds the next map, and resets the form.</summary>
    public void NextMap()
    {
        if (generator == null)
        {
            Debug.LogError("[MapRatingStation] No TerrainGenerator assigned.", this);
            return;
        }

        ClimateProfile climate = PickClimate();
        string reason;
        MapSelection selection = MapDirector.SuggestForRating(climate, MapDirector.Templates.From(generator), strategy,
            LabelsFor(climate.id), TotalLabels, random, out reason);
        Show(climate, selection);
    }

    public void Regenerate()
    {
        if (generator != null && !string.IsNullOrEmpty(recipe.climateId))
        {
            generator.GenerateImmediate(recipe);
        }
    }

    /// <summary>Shows a specific recipe, for example one pasted from a match log.</summary>
    public void ShowRecipe(MapRecipe target)
    {
        ClimateProfile climate = ClimateCatalog.Load().Find(target.climateId);
        if (climate == null)
        {
            Debug.LogError("[MapRatingStation] Unknown climate " + target.climateId, this);
            return;
        }
        MapSelection selection = MapDirector.Evaluate(climate, target, MapDirector.Templates.From(generator), MapQualityModel.Load(),
            MapQualityModel.Load() != null, new MapDirectorOptions());
        selection.Source = "manual";
        Show(climate, selection);
    }

    void Show(ClimateProfile climate, MapSelection selection)
    {
        recipe = selection.Recipe;
        source = selection.Source;
        metrics = selection.Metrics ?? new float[0];
        ruleScore = selection.RuleScore;
        MapQualityRules.Verdict rules = MapQualityRules.Evaluate(metrics, climate);
        passedRules = rules.Passes;
        problems = rules.Problems;

        MapQualityModel model = MapQualityModel.Load();
        predictedRating = -1f;
        predictedGood = -1f;
        if (model != null && model.score.IsTrained)
        {
            float mean, std;
            model.PredictScore(climate.id, climate, recipe.parameters, metrics, ruleScore, out mean, out std);
            predictedRating = model.ToRating(mean);
            predictionSpread = std * model.scoreStd;
            predictedGood = model.goodness.IsTrained ? model.PredictGood(climate.id, climate, recipe.parameters, metrics, ruleScore) : -1f;
        }

        ResetForm();
        generator.GenerateImmediate(recipe);
    }

    public void ResetForm()
    {
        overall = 0f;
        good = 0;
        notes = "";
        verdicts = new ParamRating[MapParamInfo.Count];
        for (int i = 0; i < verdicts.Length; i++)
        {
            verdicts[i] = new ParamRating { param = (MapParam)i, verdict = ParamVerdict.None, severity = 5f };
        }
    }

    public bool CanSave
    {
        get { return HasMap && (overall >= 1f || good != 0); }
    }

    /// <summary>Appends the rating to this rater's dataset file and moves on.</summary>
    public void Save(string rater)
    {
        if (!CanSave)
        {
            return;
        }

        List<ParamRating> given = new List<ParamRating>();
        foreach (ParamRating rating in verdicts)
        {
            if (rating.verdict != ParamVerdict.None)
            {
                given.Add(rating);
            }
        }

        MapRatingRecord record = new MapRatingRecord
        {
            id = Guid.NewGuid().ToString("N"),
            rater = string.IsNullOrEmpty(rater) ? "unknown" : rater,
            timestampUtc = DateTime.UtcNow.ToString("o"),
            climateId = recipe.climateId,
            seed = recipe.seed,
            generatorVersion = recipe.generatorVersion,
            source = source,
            anchor = source == "anchor",
            parameters = recipe.parameters,
            metrics = metrics,
            ruleScore = ruleScore,
            passedRules = passedRules,
            overall = overall,
            good = good,
            parameterRatings = given.ToArray(),
            notes = notes
        };

        MapRatingDataset.Append(record);
        int count;
        labelCounts.TryGetValue(record.climateId, out count);
        labelCounts[record.climateId] = count + 1;
        totalLabels++;
    }

    /// <summary>A viewpoint over the whole map, for the overview.</summary>
    public Pose AerialPose()
    {
        Rect world = generator.WorldRect;
        float top = generator.ActiveHeightSettings != null ? generator.ActiveHeightSettings.maxHeight : 60f;
        Vector3 eye = new Vector3(world.xMin + world.width * 0.1f, top + world.width * 0.35f, world.yMin + world.height * 0.1f);
        Vector3 target = new Vector3(world.center.x, top * 0.2f, world.center.y);
        return new Pose(eye, Quaternion.LookRotation(target - eye));
    }

    /// <summary>A random standing spot on dry ground, looking toward the map centre.</summary>
    public Pose GroundPose()
    {
        Rect world = generator.WorldRect;
        for (int attempt = 0; attempt < 200; attempt++)
        {
            Vector3 probe = new Vector3(
                Mathf.Lerp(world.xMin + 60f, world.xMax - 60f, (float)random.NextDouble()), 0f,
                Mathf.Lerp(world.yMin + 60f, world.yMax - 60f, (float)random.NextDouble()));
            float height;
            if (generator.TrySampleHeight(probe, out height) && height > generator.WaterLevel + 0.5f)
            {
                Vector3 eye = new Vector3(probe.x, height + 1.7f, probe.z);
                Vector3 toward = new Vector3(world.center.x, eye.y, world.center.y) - eye;
                return new Pose(eye, Quaternion.LookRotation(toward.sqrMagnitude > 1f ? toward : Vector3.forward));
            }
        }
        return AerialPose();
    }
}
