using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

/// <summary>Settings for choosing a match map.</summary>
[Serializable]
public sealed class MapDirectorOptions
{
    [Tooltip("Random parameter sets drawn per match.")]
    public int candidates = 24;
    [Tooltip("How many of those are fully evaluated (layout and metrics).")]
    public int evaluated = 8;
    [Tooltip("Pessimism when ranking by the model: mean minus this many standard deviations.")]
    public float caution = 0.5f;
    [Tooltip("Maps the model thinks are less likely than this to be rated good are dropped when any alternative remains.")]
    public float minimumGoodProbability = 0.6f;
    [Tooltip("Pick at random among maps within this distance of the best, so matches stay varied and the model is not over-trusted.")]
    public float nearBest = 0.25f;
    [Tooltip("Sample inside the parameter ranges raters have flagged as acceptable.")]
    public bool useLearnedRanges = true;
    [Tooltip("If no evaluated candidate passes the playability filter, up to this many plain samples are tried until one does.")]
    public int rescueAttempts = 64;
}

/// <summary>What the director did, for logs and the rating tool.</summary>
public sealed class MapSelection
{
    public MapRecipe Recipe;
    public bool UsedModel;
    public float Score;
    public float Uncertainty;
    public float GoodProbability = -1f;
    public float RuleScore;
    public int Evaluated;
    public int Rejected;
    public string Source;
    public float[] Metrics;

    public override string ToString()
    {
        StringBuilder text = new StringBuilder();
        text.Append(Recipe).Append(" via ").Append(UsedModel ? "model" : "rules");
        text.Append(" score ").Append(Score.ToString("0.00"));
        if (UsedModel)
        {
            text.Append(" +- ").Append(Uncertainty.ToString("0.00")).Append(" P(good) ").Append(GoodProbability.ToString("0.00"));
        }
        text.Append(", evaluated ").Append(Evaluated).Append(", rejected ").Append(Rejected);
        return text.ToString();
    }
}

public enum RatingStrategy
{
    /// <summary>Space-filling for a climate's first labels, then the research mix: 20% random, 40% most uncertain, 40% most promising.</summary>
    Auto,
    Random,
    Uncertain,
    Promising,
    Anchor
}

/// <summary>Picks the map for each match: many random candidates, a hard playability filter, then the learned model (or the rules until
/// the model is ready) to choose among the good ones. Every match gets a fresh random seed, so maps never repeat.</summary>
public static class MapDirector
{
    /// <summary>Generator settings the director needs to evaluate candidates without building any meshes.</summary>
    public struct Templates
    {
        public MeshSettings Mesh;
        public WorldSettings World;
        public HeightMapSettings Height;

        public static Templates From(TerrainGenerator generator)
        {
            return new Templates { Mesh = generator.meshSettings, World = generator.worldSettings, Height = generator.heightMapSettings };
        }
    }

    static readonly int[] Primes = { 2, 3, 5, 7, 11, 13, 17, 19, 23, 29, 31, 37, 41, 43, 47, 53, 59, 61, 67, 71, 73, 79, 83, 89 };

    /// <summary>A fresh seed nobody can predict, for a new match.</summary>
    public static int NewSeed()
    {
        byte[] bytes = Guid.NewGuid().ToByteArray();
        return BitConverter.ToInt32(bytes, 0) ^ BitConverter.ToInt32(bytes, 4) ^ Environment.TickCount;
    }

    public static MapParameters SampleParameters(ClimateProfile climate, int seed, MapQualityModel model, bool useLearnedRanges)
    {
        // Once raters have shaped the policy for this climate with enough ratings, matches draw near the values they liked.
        MapPolicy policy = useLearnedRanges ? MapPolicy.Load() : null;
        if (policy != null && policy.CanSteerMatches(climate.id))
        {
            return policy.Sample(climate, seed, PolicyMode.Exploit);
        }

        DeterministicRandom rng = new DeterministicRandom(DeterministicRandom.Hash((uint)seed, 0x50415241u, 0u, 0u));
        MapParameters parameters = new MapParameters();
        for (int i = 0; i < MapParamInfo.Count; i++)
        {
            MapParam param = (MapParam)i;
            ParamRange range = useLearnedRanges && model != null ? model.RangeFor(climate, param) : climate.GetRange(param);
            parameters[param] = range.Lerp(rng.NextFloat());
        }
        return parameters;
    }

    /// <summary>Halton point <paramref name="index"/> mapped into the climate's ranges: an even spread for the first labels of a climate.</summary>
    public static MapParameters SpaceFilling(ClimateProfile climate, int index)
    {
        MapParameters parameters = new MapParameters();
        for (int i = 0; i < MapParamInfo.Count; i++)
        {
            parameters[(MapParam)i] = climate.GetRange((MapParam)i).Lerp(Halton(index + 1, Primes[i % Primes.Length]));
        }
        return parameters;
    }

    static float Halton(int index, int radix)
    {
        float result = 0f;
        float fraction = 1f / radix;
        while (index > 0)
        {
            result += (index % radix) * fraction;
            index /= radix;
            fraction /= radix;
        }
        return result;
    }

    /// <summary>The map for a match in <paramref name="climate"/>.</summary>
    public static MapSelection ChooseForMatch(ClimateProfile climate, Templates templates, MapDirectorOptions options, System.Random random)
    {
        options = options ?? new MapDirectorOptions();
        MapQualityModel model = MapQualityModel.Load();
        bool useModel = model != null && model.IsUsableFor(climate.id);

        // Draw candidates, then keep the most promising few for full evaluation.
        List<MapRecipe> pool = new List<MapRecipe>();
        List<float> prescore = new List<float>();
        for (int i = 0; i < Mathf.Max(1, options.candidates); i++)
        {
            int seed = random.Next(int.MinValue, int.MaxValue);
            MapParameters parameters = SampleParameters(climate, seed, model, options.useLearnedRanges);
            pool.Add(new MapRecipe(climate.id, seed, parameters));

            float mean = 0f, std = 0f;
            if (useModel && model.PrescreenUsable)
            {
                model.PredictFromParameters(climate.id, climate, parameters.values, out mean, out std);
            }
            prescore.Add(mean - std * options.caution);
        }

        List<int> order = new List<int>();
        for (int i = 0; i < pool.Count; i++)
        {
            order.Add(i);
        }
        if (useModel && model.PrescreenUsable)
        {
            order.Sort((a, b) => prescore[b].CompareTo(prescore[a]));
        }

        List<MapSelection> passed = new List<MapSelection>();
        MapSelection fallback = null;
        int rejected = 0;
        int evaluated = 0;

        for (int k = 0; k < order.Count && evaluated < Mathf.Max(1, options.evaluated); k++)
        {
            MapRecipe recipe = pool[order[k]];
            MapSelection selection = Evaluate(climate, recipe, templates, model, useModel, options);
            evaluated++;

            if (selection == null)
            {
                rejected++;
                continue;
            }

            if (fallback == null || selection.RuleScore > fallback.RuleScore)
            {
                fallback = selection;
            }

            if (selection.Source == "rejected")
            {
                rejected++;
                continue;
            }
            passed.Add(selection);
        }

        // A match never gets a map that failed the filter. If every candidate failed (the learned policy can steer into a bad corner),
        // keep drawing plain samples from the climate's audited ranges, where almost every map passes, until one does.
        for (int attempt = 0; passed.Count == 0 && attempt < Mathf.Max(0, options.rescueAttempts); attempt++)
        {
            int seed = random.Next(int.MinValue, int.MaxValue);
            MapSelection rescue = Evaluate(climate, new MapRecipe(climate.id, seed, SampleParameters(climate, seed, null, false)), templates,
                model, useModel, options);
            evaluated++;
            if (rescue.Source == "rejected")
            {
                rejected++;
                continue;
            }
            passed.Add(rescue);
        }

        MapSelection chosen = Pick(passed, useModel, options, random) ?? fallback;
        if (chosen == null)
        {
            // Nothing could even be evaluated; fall back to a plain seeded map.
            int seed = random.Next();
            chosen = new MapSelection { Recipe = new MapRecipe(climate.id, seed, SampleParameters(climate, seed, null, false)), Source = "unevaluated" };
        }

        chosen.Evaluated = evaluated;
        chosen.Rejected = rejected;
        if (passed.Count == 0)
        {
            Debug.LogError("[MapDirector] No map in " + climate.id + " passed the playability filter after " + evaluated +
                " tries; using the best by rules. Run Tools > Map > Quality > Audit Parameter Ranges.");
        }
        return chosen;
    }

    /// <summary>Builds the layout and metrics for one recipe and scores it. Returns a selection marked "rejected" when it fails the hard filter.</summary>
    public static MapSelection Evaluate(ClimateProfile climate, MapRecipe recipe, Templates templates, MapQualityModel model, bool useModel, MapDirectorOptions options)
    {
        using (MapCandidate candidate = MapCandidate.Build(climate, recipe, templates.Mesh, templates.World, templates.Height))
        {
            float[] metrics = MapMetrics.Compute(candidate);
            MapQualityRules.Verdict rules = MapQualityRules.Evaluate(metrics, climate);
            MapSelection selection = new MapSelection
            {
                Recipe = candidate.Recipe,
                Metrics = metrics,
                RuleScore = rules.Score,
                Score = rules.Score,
                Source = rules.Passes ? "passed" : "rejected"
            };

            if (useModel && model != null)
            {
                float mean, std;
                model.PredictScore(climate.id, climate, candidate.Parameters.values, metrics, rules.Score, out mean, out std);
                selection.UsedModel = true;
                selection.Score = mean - std * (options != null ? options.caution : 0.5f);
                selection.Uncertainty = std;
                selection.GoodProbability = model.PredictGood(climate.id, climate, candidate.Parameters.values, metrics, rules.Score);
            }
            return selection;
        }
    }

    static MapSelection Pick(List<MapSelection> passed, bool useModel, MapDirectorOptions options, System.Random random)
    {
        if (passed.Count == 0)
        {
            return null;
        }

        List<MapSelection> eligible = passed;
        if (useModel)
        {
            List<MapSelection> likelyGood = passed.FindAll(s => s.GoodProbability >= options.minimumGoodProbability);
            if (likelyGood.Count > 0)
            {
                eligible = likelyGood;
            }
        }

        float best = float.MinValue;
        foreach (MapSelection s in eligible)
        {
            best = Mathf.Max(best, s.Score);
        }

        // Model scores are in rater z-units; rule scores are 0..1, so the tolerance is scaled down for them.
        float tolerance = useModel ? options.nearBest : options.nearBest * 0.2f;
        List<MapSelection> near = eligible.FindAll(s => s.Score >= best - tolerance);
        return near[random.Next(near.Count)];
    }

    /// <summary>Chooses the next map to show a rater. Space-filling for a climate's first 30 labels, then a mix that teaches the model fastest:
    /// some random maps (an unbiased test set), some it is most unsure about, some it predicts are best.</summary>
    public static MapSelection SuggestForRating(ClimateProfile climate, Templates templates, RatingStrategy strategy, int labelsInClimate,
        int totalLabels, System.Random random, out string reason)
    {
        MapQualityModel model = MapQualityModel.Load();
        bool modelReady = model != null && model.score.IsTrained;

        if (strategy == RatingStrategy.Anchor || strategy == RatingStrategy.Auto && totalLabels > 0 && totalLabels % 10 == 9)
        {
            // Anchor maps are the same for every rater, so agreement between raters can be measured.
            int anchor = random.Next(5);
            int seed = (int)DeterministicRandom.Hash(0x414E4348u, StableHash(climate.id), (uint)anchor, 0u);
            reason = "anchor";
            return Wrap(climate, templates, new MapRecipe(climate.id, seed, MapParameters.Sample(climate, seed)), model, modelReady, "anchor");
        }

        if (strategy == RatingStrategy.Auto && (labelsInClimate < 30 || !modelReady))
        {
            int seed = random.Next();
            MapParameters parameters = SpaceFilling(climate, labelsInClimate + random.Next(3));
            reason = "space-filling";
            return Wrap(climate, templates, new MapRecipe(climate.id, seed, parameters), model, modelReady, "space-filling");
        }

        RatingStrategy pick = strategy;
        if (strategy == RatingStrategy.Auto)
        {
            double roll = random.NextDouble();
            pick = roll < 0.2 ? RatingStrategy.Random : roll < 0.6 ? RatingStrategy.Uncertain : RatingStrategy.Promising;
        }

        if (pick == RatingStrategy.Random || !modelReady)
        {
            int seed = random.Next();
            reason = "random";
            return Wrap(climate, templates, new MapRecipe(climate.id, seed, MapParameters.Sample(climate, seed)), model, modelReady, "random");
        }

        // Rank a pool by the parameters-only model, then evaluate the few best fully.
        List<MapRecipe> pool = new List<MapRecipe>();
        List<float> rank = new List<float>();
        for (int i = 0; i < 120; i++)
        {
            int seed = random.Next();
            MapParameters parameters = MapParameters.Sample(climate, seed);
            float mean, std;
            model.PredictFromParameters(climate.id, climate, parameters.values, out mean, out std);
            pool.Add(new MapRecipe(climate.id, seed, parameters));
            rank.Add(pick == RatingStrategy.Uncertain ? std : mean + std);
        }

        int bestIndex = 0;
        for (int i = 1; i < rank.Count; i++)
        {
            if (rank[i] > rank[bestIndex])
            {
                bestIndex = i;
            }
        }

        reason = pick == RatingStrategy.Uncertain ? "uncertain" : "promising";
        return Wrap(climate, templates, pool[bestIndex], model, modelReady, reason);
    }

    /// <summary>FNV-1a over the characters; string.GetHashCode is not guaranteed to match between machines.</summary>
    public static uint StableHash(string text)
    {
        uint hash = 2166136261u;
        foreach (char c in text ?? string.Empty)
        {
            hash = (hash ^ c) * 16777619u;
        }
        return hash;
    }

    static MapSelection Wrap(ClimateProfile climate, Templates templates, MapRecipe recipe, MapQualityModel model, bool modelReady, string source)
    {
        MapSelection selection = Evaluate(climate, recipe, templates, model, modelReady, new MapDirectorOptions());
        selection.Source = source;
        return selection;
    }
}
