using System.Collections.Generic;
using UnityEngine;

/// <summary>Hand-written judgement of a map from its metrics. The hard filter rejects maps that are broken for play whatever a model says;
/// the rule score is the baseline the learned model must beat, and a model input so it only has to learn what the rules miss.</summary>
public static class MapQualityRules
{
    public struct Verdict
    {
        public bool Passes;
        public float Score;
        public List<string> Problems;
    }

    public static Verdict Evaluate(float[] metrics, ClimateProfile climate)
    {
        Verdict verdict = new Verdict { Passes = true, Problems = new List<string>() };
        bool water = climate == null || climate.waterStyle != WaterStyle.None;

        Require(metrics[(int)MapMetric.WalkableFraction] >= 0.3f, "less than 30% of the map is walkable", ref verdict);
        Require(metrics[(int)MapMetric.LargestRegion] >= 0.8f, "walkable ground is split into islands", ref verdict);
        Require(metrics[(int)MapMetric.PoiCount] >= 3f, "fewer than 3 points of interest", ref verdict);
        Require(metrics[(int)MapMetric.WaterFraction] <= 0.65f, "more than 65% water", ref verdict);
        Require(metrics[(int)MapMetric.SteepFraction] <= 0.45f, "more than 45% of the map is too steep to climb", ref verdict);

        // Soft preferences, each 0..1, combined as a geometric mean so one bad property drags the whole score down.
        List<float> terms = new List<float>
        {
            Ramp(metrics[(int)MapMetric.WalkableFraction], 0.3f, 0.65f),
            Ramp(metrics[(int)MapMetric.LargestRegion], 0.8f, 0.97f),
            Band(metrics[(int)MapMetric.SightlineOpenness], 0.08f, 0.22f, 0.6f, 0.85f),
            Band(Cover(metrics), 1.5f, 5f, 45f, 90f),
            1f - Ramp(metrics[(int)MapMetric.PoiSpacingCV], 0.35f, 0.8f) * 0.8f,
            1f - Ramp(metrics[(int)MapMetric.PoiHeightSpread], 0.2f, 0.5f) * 0.8f,
            1f - Ramp(metrics[(int)MapMetric.SteepFraction], 0.15f, 0.4f) * 0.8f
        };

        if (water)
        {
            terms.Add(Band(metrics[(int)MapMetric.WaterFraction], 0f, 0.04f, 0.35f, 0.6f) * 0.6f + 0.4f);
        }

        float product = 1f;
        for (int i = 0; i < terms.Count; i++)
        {
            product *= Mathf.Clamp(terms[i], 0.02f, 1f);
        }
        verdict.Score = Mathf.Pow(product, 1f / terms.Count);
        return verdict;
    }

    /// <summary>Things that block movement or sight, per hectare of walkable ground.</summary>
    public static float Cover(float[] metrics)
    {
        return metrics[(int)MapMetric.TreesPerHectare] + metrics[(int)MapMetric.RocksPerHectare]
            + metrics[(int)MapMetric.BushesPerHectare] * 0.5f + metrics[(int)MapMetric.PlotsPerHectare] * 4f;
    }

    static void Require(bool condition, string problem, ref Verdict verdict)
    {
        if (!condition)
        {
            verdict.Passes = false;
            verdict.Problems.Add(problem);
        }
    }

    static float Ramp(float value, float from, float to)
    {
        return Mathf.Clamp01((value - from) / Mathf.Max(1e-5f, to - from));
    }

    /// <summary>1 inside [b, c], falling to 0 at a and d.</summary>
    static float Band(float value, float a, float b, float c, float d)
    {
        if (value < b)
        {
            return Ramp(value, a, b);
        }
        if (value > c)
        {
            return 1f - Ramp(value, c, d);
        }
        return 1f;
    }
}
