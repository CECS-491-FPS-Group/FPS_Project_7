using System;
using UnityEngine;

/// <summary>What the raters' five-point scores say about the ideal value of one parameter in one climate.
///
/// The ideal is unknown, so the belief is a probability over a grid of candidate ideals, in the climate's normalised range (0 = range
/// minimum, 1 = range maximum). The grid reaches past both ends so the model can notice that raters want values the climate does not
/// allow yet. Each score updates the belief with an ordered-probit likelihood (Bayesian ordinal regression): a value rated "much too
/// low" makes ideals well above it likely, "just right" makes ideals near it likely, and so on. Because the update is a sum of log
/// likelihoods, it is exact, order independent and can run after every single rating, which is what lets the sampling policy learn
/// while people are rating.</summary>
[Serializable]
public sealed class ParameterBelief
{
    public const int GridSize = 65;
    public const float GridMin = -0.35f;
    public const float GridMax = 1.35f;

    /// <summary>Normalised distance from the ideal that raters call "a bit" off (one step on the scale).</summary>
    public const float Tolerance = 0.17f;
    /// <summary>Rater noise on the latent scale; larger means single ratings move the belief less.</summary>
    public const float Noise = 0.6f;

    /// <summary>Boundaries between the five answers on the latent scale (distance from the ideal in tolerance units).</summary>
    static readonly float[] Cuts = { -1.5f, -0.5f, 0.5f, 1.5f };

    public string climateId;
    public MapParam param;
    public float[] logPosterior = new float[0];
    public int ratings;
    public int offTarget;

    public static float GridValue(int index)
    {
        return Mathf.Lerp(GridMin, GridMax, index / (float)(GridSize - 1));
    }

    public static ParameterBelief Create(string climateId, MapParam param)
    {
        ParameterBelief belief = new ParameterBelief { climateId = climateId, param = param, logPosterior = new float[GridSize] };
        // Weak prior that the designers' range is roughly right: centred on the range, but wide enough that a few ratings overrule it.
        for (int g = 0; g < GridSize; g++)
        {
            float d = (GridValue(g) - 0.5f) / 0.45f;
            belief.logPosterior[g] = -0.5f * d * d;
        }
        return belief;
    }

    /// <summary>Folds one rating into the belief. <paramref name="normalisedValue"/> is where the rated map's value sat in the range.</summary>
    public void Observe(float normalisedValue, int score, float weight = 1f)
    {
        if (logPosterior == null || logPosterior.Length != GridSize)
        {
            ParameterBelief fresh = Create(climateId, param);
            logPosterior = fresh.logPosterior;
        }

        score = Mathf.Clamp(score, ParameterFeedback.MinScore, ParameterFeedback.MaxScore);
        for (int g = 0; g < GridSize; g++)
        {
            float z = (normalisedValue - GridValue(g)) / Tolerance;
            logPosterior[g] += weight * Mathf.Log(Mathf.Max(ScoreProbability(score, z), 1e-6f));
        }
        ratings++;
        if (score != 0)
        {
            offTarget++;
        }
    }

    /// <summary>P(score | the value sits z tolerances away from the ideal) under the ordered-probit model.</summary>
    public static float ScoreProbability(int score, float z)
    {
        float upper = score >= ParameterFeedback.MaxScore ? float.PositiveInfinity : Cuts[score - ParameterFeedback.MinScore];
        float lower = score <= ParameterFeedback.MinScore ? float.NegativeInfinity : Cuts[score - ParameterFeedback.MinScore - 1];
        return NormalCdf((upper - z) / Noise) - NormalCdf((lower - z) / Noise);
    }

    float[] Weights()
    {
        float[] w = new float[GridSize];
        if (logPosterior == null || logPosterior.Length != GridSize)
        {
            return Create(climateId, param).Weights();
        }
        float max = float.MinValue;
        for (int g = 0; g < GridSize; g++)
        {
            max = Mathf.Max(max, logPosterior[g]);
        }
        float sum = 0f;
        for (int g = 0; g < GridSize; g++)
        {
            w[g] = Mathf.Exp(logPosterior[g] - max);
            sum += w[g];
        }
        for (int g = 0; g < GridSize; g++)
        {
            w[g] /= sum;
        }
        return w;
    }

    /// <summary>Most likely position of the ideal (posterior mean), in normalised range units.</summary>
    public float Mean
    {
        get
        {
            float[] w = Weights();
            float mean = 0f;
            for (int g = 0; g < GridSize; g++)
            {
                mean += w[g] * GridValue(g);
            }
            return mean;
        }
    }

    /// <summary>Uncertainty about the ideal (posterior standard deviation). About 0.42 with no ratings.</summary>
    public float Spread
    {
        get
        {
            float[] w = Weights();
            float mean = Mean;
            float variance = 0f;
            for (int g = 0; g < GridSize; g++)
            {
                float d = GridValue(g) - mean;
                variance += w[g] * d * d;
            }
            return Mathf.Sqrt(variance);
        }
    }

    /// <summary>Probability that the ideal lies above the climate's current maximum (or below its minimum for <paramref name="above"/> false).</summary>
    public float OutsideRange(bool above)
    {
        float[] w = Weights();
        float p = 0f;
        for (int g = 0; g < GridSize; g++)
        {
            float v = GridValue(g);
            if (above ? v > 1f : v < 0f)
            {
                p += w[g];
            }
        }
        return p;
    }

    /// <summary>Expected answer (-2..+2) for a map whose value sits at <paramref name="normalisedValue"/>: the model's guess of the rating.</summary>
    public float PredictScore(float normalisedValue)
    {
        float[] w = Weights();
        float expected = 0f;
        for (int g = 0; g < GridSize; g++)
        {
            if (w[g] < 1e-5f)
            {
                continue;
            }
            float z = (normalisedValue - GridValue(g)) / Tolerance;
            for (int s = ParameterFeedback.MinScore; s <= ParameterFeedback.MaxScore; s++)
            {
                expected += w[g] * s * ScoreProbability(s, z);
            }
        }
        return expected;
    }

    /// <summary>Thompson sampling: one plausible ideal drawn from the belief. Sampling from the belief, rather than always using the
    /// mean, keeps trying values the model is unsure about, which is how the policy explores without being told to.</summary>
    public float SampleIdeal(ref DeterministicRandom rng)
    {
        float[] w = Weights();
        float u = rng.NextFloat();
        float cumulative = 0f;
        for (int g = 0; g < GridSize; g++)
        {
            cumulative += w[g];
            if (u <= cumulative)
            {
                float cell = (GridMax - GridMin) / (GridSize - 1);
                return GridValue(g) + (rng.NextFloat() - 0.5f) * cell;
            }
        }
        return GridValue(GridSize - 1);
    }

    /// <summary>Standard normal CDF (Abramowitz and Stegun 7.1.26, error below 1.5e-7).</summary>
    public static float NormalCdf(float x)
    {
        if (float.IsPositiveInfinity(x))
        {
            return 1f;
        }
        if (float.IsNegativeInfinity(x))
        {
            return 0f;
        }
        double z = Math.Abs(x) / Math.Sqrt(2.0);
        double t = 1.0 / (1.0 + 0.3275911 * z);
        double erf = 1.0 - (((((1.061405429 * t - 1.453152027) * t) + 1.421413741) * t - 0.284496736) * t + 0.254829592) * t * Math.Exp(-z * z);
        return (float)(x >= 0 ? 0.5 * (1.0 + erf) : 0.5 * (1.0 - erf));
    }
}
