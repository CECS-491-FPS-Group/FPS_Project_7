using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>The rating loop for the map rating scene, at runtime (play mode and builds), driven by MapRatingPanel or any other UI.
///
/// Each round: the policy proposes several maps for a climate (exploring with Thompson sampling), the playability rules drop broken
/// ones, the most informative remaining map is generated, the rater scores the map overall and parameter by parameter, and the answer is
/// saved to the dataset and folded straight into the policy. The next map is drawn from the updated policy, so the system improves with
/// every submission, the reinforcement-learning loop the team asked for. Before showing the answer, the model's own guesses are stored with the
/// rating so the training report can measure how well it predicts raters.
///
/// Scene setup (later): one object with a TerrainGenerator and its companions (as in MapTestScene), plus this component and
/// MapRatingPanel; a camera with FlyCamera. Set generateOnStart off on the generator and MapMatchBootstrap, if present.</summary>
public class MapRatingSession : MonoBehaviour
{
    public const int NotRated = 99;
    public const string RaterKey = "MapRatingSession.Rater";

    public TerrainGenerator generator;
    [Tooltip("Climate id to rate, or empty to balance climates by showing whichever has the fewest ratings.")]
    public string climateFilter = "";
    [Tooltip("Maps proposed by the policy per round; the most informative one that passes the playability rules is shown.")]
    [Range(1, 16)]
    public int candidatesPerRound = 6;
    [Tooltip("Build the first map as soon as the scene starts.")]
    public bool startOnPlay = true;
    [Tooltip("Go to the next map right after a rating is submitted.")]
    public bool autoAdvance = true;

    [Header("Current map (read only)")]
    public MapRecipe recipe;
    public string reason = "";
    public float ruleScore;
    public bool passedRules;
    public List<string> problems = new List<string>();

    [Header("Rating form")]
    [Range(0, 10)]
    public int overall;
    public int good;
    public int[] scores = new int[0];
    public string notes = "";

    /// <summary>Raised after a new map has been chosen and generation has started.</summary>
    public event Action OnMapChosen;
    /// <summary>Raised after a rating is saved, with the saved record.</summary>
    public event Action<MapRatingRecord> OnSubmitted;

    MapPolicy policy;
    MapQualityModel model;
    ClimateProfile climate;
    float[] metrics = new float[0];
    float[] predictedScores = new float[0];
    float predictedOverall;
    float shownAt;
    readonly System.Random random = new System.Random();
    readonly Dictionary<string, int> climateCounts = new Dictionary<string, int>();

    int sessionRatings;
    int sessionGuessed;
    int sessionDirectionRight;

    public ClimateProfile Climate
    {
        get { return climate; }
    }

    public MapPolicy Policy
    {
        get { EnsurePolicy(); return policy; }
    }

    /// <summary>The model's guess for one parameter of the current map (-2..+2), or ParameterFeedback.NoPrediction.</summary>
    public float PredictedScore(MapParam param)
    {
        int index = (int)param;
        return index < predictedScores.Length ? predictedScores[index] : ParameterFeedback.NoPrediction;
    }

    /// <summary>The model's 1 to 10 guess of the overall score, or 0 when the score model is not trained.</summary>
    public float PredictedOverall
    {
        get { return predictedOverall; }
    }

    public int SessionRatings
    {
        get { return sessionRatings; }
    }

    /// <summary>Of this session's off-target parameter scores the model had a guess for: how many it got the direction right.</summary>
    public void SessionAccuracy(out int guessed, out int right)
    {
        guessed = sessionGuessed;
        right = sessionDirectionRight;
    }

    public int RatingsFor(string climateId)
    {
        int count;
        return climateCounts.TryGetValue(climateId ?? "", out count) ? count : 0;
    }

    public string Rater
    {
        get { return PlayerPrefs.GetString(RaterKey, ""); }
        set { PlayerPrefs.SetString(RaterKey, (value ?? "").Trim()); }
    }

    public bool HasMap
    {
        get { return climate != null && !string.IsNullOrEmpty(recipe.climateId); }
    }

    /// <summary>True until the chosen map has finished generating. Ratings and new maps wait for it.</summary>
    public bool IsBuilding
    {
        get { return HasMap && generator != null && !generator.IsGenerated; }
    }

    public bool CanSubmit
    {
        get
        {
            if (!HasMap || IsBuilding || string.IsNullOrEmpty(Rater))
            {
                return false;
            }
            if (overall >= 1 || good != 0)
            {
                return true;
            }
            foreach (int score in scores)
            {
                if (score != NotRated)
                {
                    return true;
                }
            }
            return false;
        }
    }

    void Reset()
    {
        generator = GetComponent<TerrainGenerator>();
    }

    void Awake()
    {
        if (generator == null)
        {
            generator = GetComponent<TerrainGenerator>();
        }
        if (generator != null && startOnPlay)
        {
            generator.generateOnStart = false;
        }
        ResetForm();
    }

    void Start()
    {
        if (startOnPlay && generator != null)
        {
            NextMap();
        }
    }

    /// <summary>Builds the policy from the dataset. In the editor the dataset is the team's committed ratings, which already include
    /// everything the shipped policy learned. In a build the shipped policy is the starting point and local ratings are added on top.</summary>
    void EnsurePolicy()
    {
        if (policy != null)
        {
            return;
        }
        ClimateCatalog catalog = ClimateCatalog.Load();
        List<MapRatingRecord> records = MapRatingDataset.LoadAll();
        if (Application.isEditor)
        {
            policy = MapPolicy.Build(records, catalog);
        }
        else
        {
            MapPolicy shipped = MapPolicy.Load();
            policy = shipped != null ? JsonUtility.FromJson<MapPolicy>(JsonUtility.ToJson(shipped)) : new MapPolicy();
            foreach (MapRatingRecord record in records)
            {
                policy.Observe(record, catalog.Find(record.climateId));
            }
        }

        climateCounts.Clear();
        foreach (MapRatingRecord record in records)
        {
            if (record.HasLabel)
            {
                int count;
                climateCounts.TryGetValue(record.climateId, out count);
                climateCounts[record.climateId] = count + 1;
            }
        }
        model = MapQualityModel.Load();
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

        List<ClimateProfile> fewest = new List<ClimateProfile>();
        int lowest = int.MaxValue;
        foreach (ClimateProfile option in catalog.Selectable())
        {
            int count = RatingsFor(option.id);
            if (count < lowest)
            {
                lowest = count;
                fewest.Clear();
            }
            if (count == lowest)
            {
                fewest.Add(option);
            }
        }
        return fewest[random.Next(fewest.Count)];
    }

    /// <summary>Chooses the next map from the current policy and starts generating it.</summary>
    public void NextMap()
    {
        if (generator == null)
        {
            Debug.LogError("[MapRatingSession] No TerrainGenerator assigned.", this);
            return;
        }
        EnsurePolicy();
        climate = PickClimate();

        // Propose several maps, drop the unplayable ones, and show the one the score model would learn most from: highest predicted
        // score plus uncertainty (upper confidence bound). Without a trained model, the first playable proposal is shown.
        MapDirector.Templates templates = MapDirector.Templates.From(generator);
        bool modelReady = model != null && model.score.IsTrained;
        MapSelection best = null;
        MapSelection bestRejected = null;
        float bestValue = float.MinValue;
        for (int i = 0; i < Mathf.Max(1, candidatesPerRound); i++)
        {
            int seed = random.Next(int.MinValue, int.MaxValue);
            MapRecipe candidate = new MapRecipe(climate.id, seed, policy.Sample(climate, seed, PolicyMode.Explore));
            MapSelection evaluated = MapDirector.Evaluate(climate, candidate, templates, model, modelReady, new MapDirectorOptions { caution = -1f });
            if (evaluated.Source == "rejected")
            {
                if (bestRejected == null || evaluated.RuleScore > bestRejected.RuleScore)
                {
                    bestRejected = evaluated;
                }
                continue;
            }
            float value = modelReady ? evaluated.Score : -i;
            if (value > bestValue)
            {
                bestValue = value;
                best = evaluated;
            }
            if (!modelReady)
            {
                break;
            }
        }

        MapSelection chosen = best ?? bestRejected;
        reason = best != null ? (modelReady ? "policy + model" : "policy") : "policy (all proposals failed the rules)";
        recipe = chosen.Recipe;
        metrics = chosen.Metrics ?? new float[0];
        ruleScore = chosen.RuleScore;
        MapQualityRules.Verdict verdict = MapQualityRules.Evaluate(metrics, climate);
        passedRules = verdict.Passes;
        problems = verdict.Problems;

        predictedScores = policy.PredictScores(climate, recipe.parameters);
        predictedOverall = 0f;
        if (modelReady)
        {
            float mean, std;
            model.PredictScore(climate.id, climate, recipe.parameters, metrics, ruleScore, out mean, out std);
            predictedOverall = model.ToRating(mean);
        }

        ResetForm();
        shownAt = Time.realtimeSinceStartup;
        if (Application.isPlaying)
        {
            generator.Generate(recipe);
        }
        else
        {
            generator.GenerateImmediate(recipe);
        }
        if (OnMapChosen != null)
        {
            OnMapChosen();
        }
    }

    /// <summary>Clears the form for the current map.</summary>
    public void ResetForm()
    {
        overall = 0;
        good = 0;
        notes = "";
        scores = new int[MapParamInfo.Count];
        for (int i = 0; i < scores.Length; i++)
        {
            scores[i] = NotRated;
        }
    }

    /// <summary>Sets one parameter's score (-2..+2), or clears it when the same score is chosen again.</summary>
    public void Rate(MapParam param, int score)
    {
        int index = (int)param;
        if (scores.Length != MapParamInfo.Count)
        {
            ResetForm();
        }
        scores[index] = scores[index] == score ? NotRated : Mathf.Clamp(score, ParameterFeedback.MinScore, ParameterFeedback.MaxScore);
    }

    /// <summary>Saves the rating, updates the policy immediately, and (with autoAdvance) moves to the next map.</summary>
    public MapRatingRecord Submit()
    {
        if (!CanSubmit)
        {
            return null;
        }

        List<ParamScore> given = new List<ParamScore>();
        for (int i = 0; i < scores.Length; i++)
        {
            if (scores[i] != NotRated)
            {
                given.Add(new ParamScore((MapParam)i, scores[i]));
            }
        }

        MapRatingRecord record = new MapRatingRecord
        {
            id = Guid.NewGuid().ToString("N"),
            rater = Rater,
            timestampUtc = DateTime.UtcNow.ToString("o"),
            climateId = recipe.climateId,
            seed = recipe.seed,
            generatorVersion = recipe.generatorVersion,
            source = "session: " + reason,
            parameters = recipe.parameters,
            metrics = metrics,
            ruleScore = ruleScore,
            passedRules = passedRules,
            overall = overall,
            good = good,
            parameterScores = given.ToArray(),
            predictedScores = predictedScores,
            predictedOverall = predictedOverall,
            secondsSpent = Time.realtimeSinceStartup - shownAt,
            notes = notes
        };

        MapRatingDataset.Append(record);

        // Score how the model's guesses did, then let it learn from the answer.
        foreach (ParamScore score in given)
        {
            float guess = PredictedScore(score.param);
            if (score.score != 0 && guess != ParameterFeedback.NoPrediction)
            {
                sessionGuessed++;
                if (Mathf.Sign(guess) == Mathf.Sign(score.score) && Mathf.Abs(guess) >= 0.25f)
                {
                    sessionDirectionRight++;
                }
            }
        }
        policy.Observe(record, climate);
        sessionRatings++;
        int count;
        climateCounts.TryGetValue(record.climateId, out count);
        climateCounts[record.climateId] = count + 1;

        if (OnSubmitted != null)
        {
            OnSubmitted(record);
        }
        if (autoAdvance)
        {
            NextMap();
        }
        return record;
    }

    /// <summary>Removes this rater's last saved rating and rebuilds the policy without it.</summary>
    public bool UndoLast()
    {
        if (!MapRatingDataset.RemoveLast(Rater))
        {
            return false;
        }
        policy = null;
        EnsurePolicy();
        sessionRatings = Mathf.Max(0, sessionRatings - 1);
        return true;
    }

    /// <summary>A viewpoint over the whole map.</summary>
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
