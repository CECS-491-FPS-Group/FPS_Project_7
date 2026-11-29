using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

/// <summary>Where the best-rated maps of one climate sit in parameter space: mean and spread of the top share of maps by overall score.</summary>
[Serializable]
public sealed class ClimateElite
{
    public string climateId;
    public int rated;
    public int elite;
    public float[] mean = new float[0];
    public float[] spread = new float[0];
}

/// <summary>How the policy draws parameters.</summary>
public enum PolicyMode
{
    /// <summary>For rating sessions: Thompson sampling, so values the model is unsure about keep getting tried.</summary>
    Explore,
    /// <summary>For matches: stay near the values raters liked, with enough spread that maps still vary.</summary>
    Exploit
}

/// <summary>The map generator's learned sampling policy: how it chooses the 19 parameters for a climate.
///
/// This is the reinforcement-learning part of the system, in its simplest sound form, a contextual bandit trained from human feedback.
/// The climate is the context, the parameter set is the action and the raters' answers are the reward. Two signals shape the policy:
/// (1) per-parameter five-point scores, which update a Bayesian belief about each parameter's ideal value (ParameterBelief), and
/// (2) overall scores, whose best maps pull parameters without direct feedback toward where good maps were found (the cross-entropy
/// method). Rating sessions draw with Thompson sampling, so exploration falls automatically as beliefs sharpen; matches draw near
/// the learned ideals. Rebuilding from the dataset is exact and takes milliseconds, so the policy can update after every rating.</summary>
[Serializable]
public sealed class MapPolicy
{
    public const string ResourcePath = "MapPolicy";
    public const string AssetPath = "Assets/Terrain Assets/Resources/MapPolicy.json";
    public const int FormatVersion = 1;

    /// <summary>Share of best-rated maps per climate used as the elite set.</summary>
    const float EliteShare = 0.3f;
    /// <summary>Overall ratings needed in a climate before its elite set guides sampling.</summary>
    const int MinimumElite = 10;
    /// <summary>Scores a parameter needs in a climate before matches (not rating sessions) follow what raters liked.</summary>
    public const int MinimumRatingsToSteer = 8;
    /// <summary>Chance per parameter of an entirely random value while exploring, so no region is ever ruled out for good.</summary>
    const float ExploreFloor = 0.1f;

    public int version = FormatVersion;
    public string updatedUtc;
    public int ratingsSeen;
    public ParameterBelief[] beliefs = new ParameterBelief[0];
    public ClimateElite[] elites = new ClimateElite[0];

    [NonSerialized] Dictionary<string, ParameterBelief> lookup;

    static MapPolicy cached;
    static bool loaded;

    /// <summary>The policy trained in the editor and shipped in Resources, or null before the first training.</summary>
    public static MapPolicy Load()
    {
        if (loaded)
        {
            return cached;
        }
        loaded = true;
        TextAsset asset = Resources.Load<TextAsset>(ResourcePath);
        if (asset == null)
        {
            return null;
        }
        try
        {
            MapPolicy policy = JsonUtility.FromJson<MapPolicy>(asset.text);
            cached = policy != null && policy.version == FormatVersion ? policy : null;
        }
        catch (Exception exception)
        {
            Debug.LogWarning("[MapPolicy] Could not read the saved policy: " + exception.Message);
            cached = null;
        }
        return cached;
    }

    public static void Reload()
    {
        loaded = false;
        cached = null;
    }

    /// <summary>A policy learned from every record in <paramref name="records"/>.</summary>
    public static MapPolicy Build(IEnumerable<MapRatingRecord> records, ClimateCatalog catalog)
    {
        MapPolicy policy = new MapPolicy();
        List<MapRatingRecord> list = new List<MapRatingRecord>(records);
        foreach (MapRatingRecord record in list)
        {
            policy.Observe(record, catalog != null ? catalog.Find(record.climateId) : null);
        }
        policy.RebuildElites(list, catalog);
        policy.updatedUtc = DateTime.UtcNow.ToString("o");
        return policy;
    }

    static string Key(string climateId, MapParam param)
    {
        return (climateId ?? "").ToLowerInvariant() + "/" + (int)param;
    }

    void EnsureLookup()
    {
        if (lookup != null)
        {
            return;
        }
        lookup = new Dictionary<string, ParameterBelief>();
        foreach (ParameterBelief belief in beliefs)
        {
            lookup[Key(belief.climateId, belief.param)] = belief;
        }
    }

    /// <summary>The belief for one parameter of one climate, or null when nobody has rated it there yet.</summary>
    public ParameterBelief Find(string climateId, MapParam param)
    {
        EnsureLookup();
        ParameterBelief belief;
        return lookup.TryGetValue(Key(climateId, param), out belief) ? belief : null;
    }

    ParameterBelief GetOrCreate(string climateId, MapParam param)
    {
        ParameterBelief belief = Find(climateId, param);
        if (belief == null)
        {
            belief = ParameterBelief.Create(climateId, param);
            List<ParameterBelief> list = new List<ParameterBelief>(beliefs) { belief };
            beliefs = list.ToArray();
            lookup[Key(climateId, param)] = belief;
        }
        return belief;
    }

    /// <summary>Folds one rating's per-parameter scores into the beliefs. Elites are refreshed separately by RebuildElites.</summary>
    public void Observe(MapRatingRecord record, ClimateProfile climate)
    {
        if (record == null || climate == null || record.parameters == null)
        {
            return;
        }
        foreach (ParamScore score in ParameterFeedback.FromRecord(record))
        {
            int index = (int)score.param;
            if (index < 0 || index >= record.parameters.Length || !ParameterFeedback.IsRateable(climate, score.param))
            {
                continue;
            }
            float normalised = climate.GetRange(score.param).Normalise(record.parameters[index]);
            GetOrCreate(climate.id, score.param).Observe(normalised, score.score);
        }
        ratingsSeen++;
    }

    /// <summary>Recomputes, per climate, where the top-rated maps sit (the cross-entropy method's elite set).</summary>
    public void RebuildElites(List<MapRatingRecord> records, ClimateCatalog catalog)
    {
        Dictionary<string, List<MapRatingRecord>> byClimate = new Dictionary<string, List<MapRatingRecord>>();
        foreach (MapRatingRecord record in records)
        {
            if (record.overall <= 0f || record.parameters == null)
            {
                continue;
            }
            List<MapRatingRecord> list;
            if (!byClimate.TryGetValue(record.climateId, out list))
            {
                list = new List<MapRatingRecord>();
                byClimate[record.climateId] = list;
            }
            list.Add(record);
        }

        List<ClimateElite> result = new List<ClimateElite>();
        foreach (KeyValuePair<string, List<MapRatingRecord>> pair in byClimate)
        {
            ClimateProfile climate = catalog != null ? catalog.Find(pair.Key) : null;
            if (climate == null)
            {
                continue;
            }
            List<MapRatingRecord> sorted = pair.Value;
            sorted.Sort((a, b) => b.overall.CompareTo(a.overall));
            int count = Mathf.Max(1, Mathf.RoundToInt(sorted.Count * EliteShare));
            ClimateElite elite = new ClimateElite
            {
                climateId = climate.id,
                rated = sorted.Count,
                elite = count,
                mean = new float[MapParamInfo.Count],
                spread = new float[MapParamInfo.Count]
            };
            for (int p = 0; p < MapParamInfo.Count; p++)
            {
                ParamRange range = climate.GetRange((MapParam)p);
                float sum = 0f, sumSq = 0f;
                for (int i = 0; i < count; i++)
                {
                    float t = p < sorted[i].parameters.Length ? range.Normalise(sorted[i].parameters[p]) : 0.5f;
                    sum += t;
                    sumSq += t * t;
                }
                float mean = sum / count;
                elite.mean[p] = mean;
                elite.spread[p] = Mathf.Sqrt(Mathf.Max(0f, sumSq / count - mean * mean));
            }
            result.Add(elite);
        }
        elites = result.ToArray();
    }

    /// <summary>True once the climate has enough ratings for the policy to steer real matches. A handful of ratings is enough to
    /// guide rating sessions, but matches keep sampling the whole audited range until a parameter has been rated
    /// <see cref="MinimumRatingsToSteer"/> times, so one person's early opinion cannot narrow every match.</summary>
    public bool CanSteerMatches(string climateId)
    {
        foreach (ParameterBelief belief in beliefs)
        {
            if (belief.ratings >= MinimumRatingsToSteer && string.Equals(belief.climateId, climateId, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }
        ClimateElite elite = EliteFor(climateId);
        return elite != null && elite.rated >= MinimumElite;
    }

    public ClimateElite EliteFor(string climateId)
    {
        foreach (ClimateElite elite in elites)
        {
            if (string.Equals(elite.climateId, climateId, StringComparison.OrdinalIgnoreCase))
            {
                return elite;
            }
        }
        return null;
    }

    /// <summary>Draws a full parameter set for <paramref name="climate"/>, deterministic for a given seed and policy.</summary>
    public MapParameters Sample(ClimateProfile climate, int seed, PolicyMode mode)
    {
        DeterministicRandom rng = new DeterministicRandom(DeterministicRandom.Hash((uint)seed, 0x504F4C49u, (uint)mode, 0u));
        ClimateElite elite = EliteFor(climate.id);
        bool useElite = elite != null && elite.rated >= MinimumElite && elite.mean.Length == MapParamInfo.Count;
        MapParameters parameters = new MapParameters();

        for (int p = 0; p < MapParamInfo.Count; p++)
        {
            MapParam param = (MapParam)p;
            ParamRange range = climate.GetRange(param);
            float t;
            ParameterBelief belief = Find(climate.id, param);

            if (mode == PolicyMode.Explore && rng.NextFloat() < ExploreFloor)
            {
                t = rng.NextFloat();
            }
            else if (belief != null && belief.ratings >= (mode == PolicyMode.Exploit ? MinimumRatingsToSteer : 1))
            {
                t = mode == PolicyMode.Explore
                    ? belief.SampleIdeal(ref rng) + Gaussian(ref rng) * ParameterBelief.Tolerance * 0.5f
                    : belief.Mean + Gaussian(ref rng) * Mathf.Max(belief.Spread, ParameterBelief.Tolerance * 0.6f);
            }
            else if (useElite && rng.NextFloat() < 0.6f)
            {
                t = elite.mean[p] + Gaussian(ref rng) * Mathf.Max(elite.spread[p], 0.1f);
            }
            else
            {
                t = rng.NextFloat();
            }

            parameters[param] = range.Lerp(Mathf.Clamp01(t));
        }
        return parameters;
    }

    /// <summary>The model's guess, per parameter in MapParam order, of how a rater will score these values (-2..+2), or
    /// ParameterFeedback.NoPrediction where it has no ratings to go on. Saved with each rating to measure how good the guesses are.</summary>
    public float[] PredictScores(ClimateProfile climate, float[] parameterValues)
    {
        float[] predictions = new float[MapParamInfo.Count];
        for (int p = 0; p < MapParamInfo.Count; p++)
        {
            MapParam param = (MapParam)p;
            ParameterBelief belief = Find(climate.id, param);
            if (belief == null || belief.ratings == 0 || parameterValues == null || p >= parameterValues.Length || !ParameterFeedback.IsRateable(climate, param))
            {
                predictions[p] = ParameterFeedback.NoPrediction;
                continue;
            }
            predictions[p] = belief.PredictScore(climate.GetRange(param).Normalise(parameterValues[p]));
        }
        return predictions;
    }

    /// <summary>How far a parameter set is from the learned ideals: the mean squared distance in tolerance units over parameters with
    /// confident beliefs. 0 means every value sits on its ideal. Used as an extra input to the score model.</summary>
    public float Mismatch(ClimateProfile climate, float[] parameterValues)
    {
        if (climate == null || parameterValues == null)
        {
            return 0f;
        }
        float sum = 0f;
        float weight = 0f;
        for (int p = 0; p < MapParamInfo.Count && p < parameterValues.Length; p++)
        {
            ParameterBelief belief = Find(climate.id, (MapParam)p);
            if (belief == null || belief.ratings == 0)
            {
                continue;
            }
            float confidence = Mathf.Clamp01(1f - belief.Spread / 0.42f);
            float d = (climate.GetRange((MapParam)p).Normalise(parameterValues[p]) - belief.Mean) / ParameterBelief.Tolerance;
            sum += confidence * d * d;
            weight += confidence;
        }
        return weight > 0f ? sum / weight : 0f;
    }

    /// <summary>Plain-text summary of what has been learned, one line per rated parameter, including ranges raters want widened.</summary>
    public string Describe(ClimateCatalog catalog, int minimumRatings = 3)
    {
        StringBuilder text = new StringBuilder();
        List<ParameterBelief> sorted = new List<ParameterBelief>(beliefs);
        sorted.Sort((a, b) => string.Compare(a.climateId, b.climateId, StringComparison.Ordinal) != 0
            ? string.Compare(a.climateId, b.climateId, StringComparison.Ordinal) : ((int)a.param).CompareTo((int)b.param));

        foreach (ParameterBelief belief in sorted)
        {
            if (belief.ratings < minimumRatings)
            {
                continue;
            }
            ClimateProfile climate = catalog != null ? catalog.Find(belief.climateId) : null;
            ParamRange range = climate != null ? climate.GetRange(belief.param) : MapParamInfo.DefaultRange(belief.param);
            float mean = belief.Mean;
            float spread = belief.Spread;
            float span = range.max - range.min;
            text.Append("- ").Append(belief.climateId).Append(' ').Append(MapParamInfo.Name(belief.param)).Append(": ideal ")
                .Append((range.min + mean * span).ToString("0.###")).Append(" +- ").Append((spread * span).ToString("0.###"))
                .Append(" (range ").Append(range.min.ToString("0.###")).Append(" to ").Append(range.max.ToString("0.###"))
                .Append(", ").Append(belief.ratings).Append(" ratings, ").Append(belief.offTarget).Append(" off target)");
            if (belief.OutsideRange(true) > 0.8f)
            {
                text.Append(" - raters want MORE than the range allows; consider raising the maximum");
            }
            else if (belief.OutsideRange(false) > 0.8f)
            {
                text.Append(" - raters want LESS than the range allows; consider lowering the minimum");
            }
            text.AppendLine();
        }
        return text.ToString();
    }

    static float Gaussian(ref DeterministicRandom rng)
    {
        float u1 = Mathf.Max(1e-7f, rng.NextFloat());
        float u2 = rng.NextFloat();
        return Mathf.Sqrt(-2f * Mathf.Log(u1)) * Mathf.Cos(2f * Mathf.PI * u2);
    }
}
