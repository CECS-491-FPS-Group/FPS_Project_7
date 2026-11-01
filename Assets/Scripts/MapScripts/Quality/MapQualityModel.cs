using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>An acceptable value range for one parameter in one climate, learned from raters' too-low / too-high verdicts.</summary>
[Serializable]
public sealed class LearnedRange
{
    public string climateId;
    public MapParam param;
    public float min;
    public float max;
    public int tooLow;
    public int tooHigh;
    public int fine;
}

/// <summary>Per-climate readiness: the model is only trusted for a climate once it has enough labels and beats the rules there.</summary>
[Serializable]
public sealed class ClimateModelStatus
{
    public string climateId;
    public int labels;
    public bool useModel;
}

/// <summary>The trained map-quality model: a forest predicting the rater-debiased score, a forest predicting P(good), a parameters-only
/// forest for cheap pre-screening, and learned parameter ranges. Saved as JSON in Resources so builds and servers load it without Python.</summary>
[Serializable]
public sealed class MapQualityModel
{
    public const string ResourcePath = "MapQualityModel";
    public const int FormatVersion = 1;

    public int version = FormatVersion;
    public string trainedUtc;
    public int samples;
    public bool synthetic;
    public string[] climateIds = new string[0];

    public RandomForest score = new RandomForest();
    public RandomForest goodness = new RandomForest();
    public RandomForest prescreen = new RandomForest();
    /// <summary>Gaussian-process score model, better than the forest with few ratings and with calibrated uncertainty.</summary>
    public GaussianProcess gp = new GaussianProcess();
    /// <summary>Which score model predictions come from: "forest", "gp" or "ensemble" (the average), whichever cross-validated best.</summary>
    public string scoreSource = "forest";

    /// <summary>Mean and spread of debiased scores, to turn predictions back into the 1 to 10 scale.</summary>
    public float scoreMean = 5.5f;
    public float scoreStd = 2f;

    public float scoreSpearman;
    public float forestSpearman;
    public float gpSpearman;
    public float ensembleSpearman;
    public float rulesSpearman;
    public float prescreenSpearman;
    public float goodAuc;

    public LearnedRange[] ranges = new LearnedRange[0];
    public ClimateModelStatus[] climates = new ClimateModelStatus[0];

    static MapQualityModel cached;
    static bool loaded;

    public static MapQualityModel Load()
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
            MapQualityModel model = JsonUtility.FromJson<MapQualityModel>(asset.text);
            cached = model != null && model.version == FormatVersion ? model : null;
        }
        catch (Exception exception)
        {
            Debug.LogWarning("[MapQualityModel] Could not read the saved model: " + exception.Message);
            cached = null;
        }
        return cached;
    }

    /// <summary>Forget the cached model, for example after retraining in the editor.</summary>
    public static void Reload()
    {
        loaded = false;
        cached = null;
    }

    public bool IsUsableFor(string climateId)
    {
        if (!score.IsTrained)
        {
            return false;
        }
        for (int i = 0; i < climates.Length; i++)
        {
            if (string.Equals(climates[i].climateId, climateId, StringComparison.OrdinalIgnoreCase))
            {
                return climates[i].useModel;
            }
        }
        return false;
    }

    public bool PrescreenUsable
    {
        get { return prescreen.IsTrained && prescreenSpearman >= 0.3f; }
    }

    /// <summary>Predicted score on the debiased z scale, with the spread across trees.</summary>
    public void PredictScore(string climateId, ClimateProfile climate, float[] parameters, float[] metrics, float ruleScore, out float mean, out float std)
    {
        float[] row = MapFeatures.Build(climateIds, climateId, climate, parameters, metrics, ruleScore, false);
        PredictRow(row, out mean, out std);
    }

    /// <summary>Score prediction for a feature row already built with MapFeatures, from the model the trainer selected.</summary>
    public void PredictRow(float[] row, out float mean, out float std)
    {
        bool gpReady = gp != null && gp.IsTrained;
        if (scoreSource == "gp" && gpReady)
        {
            gp.Predict(row, out mean, out std);
            return;
        }

        float forestMean, forestStd;
        score.Predict(row, out forestMean, out forestStd);
        if (scoreSource == "ensemble" && gpReady)
        {
            float gpMean, gpStd;
            gp.Predict(row, out gpMean, out gpStd);
            mean = 0.5f * (forestMean + gpMean);
            std = Mathf.Sqrt(0.5f * (forestStd * forestStd + gpStd * gpStd));
            return;
        }
        mean = forestMean;
        std = forestStd;
    }

    public float PredictGood(string climateId, ClimateProfile climate, float[] parameters, float[] metrics, float ruleScore)
    {
        if (!goodness.IsTrained)
        {
            return 1f;
        }
        return goodness.Predict(MapFeatures.Build(climateIds, climateId, climate, parameters, metrics, ruleScore, false));
    }

    public void PredictFromParameters(string climateId, ClimateProfile climate, float[] parameters, out float mean, out float std)
    {
        prescreen.Predict(MapFeatures.Build(climateIds, climateId, climate, parameters, null, 0f, true), out mean, out std);
    }

    /// <summary>The 1 to 10 equivalent of a z-scale prediction.</summary>
    public float ToRating(float z)
    {
        return Mathf.Clamp(scoreMean + z * scoreStd, 1f, 10f);
    }

    /// <summary>The climate's range narrowed by what raters flagged as too low or too high.</summary>
    public ParamRange RangeFor(ClimateProfile climate, MapParam param)
    {
        ParamRange range = climate.GetRange(param);
        for (int i = 0; i < ranges.Length; i++)
        {
            LearnedRange learned = ranges[i];
            if (learned.param == param && string.Equals(learned.climateId, climate.id, StringComparison.OrdinalIgnoreCase))
            {
                float min = Mathf.Clamp(learned.min, range.min, range.max);
                float max = Mathf.Clamp(learned.max, min, range.max);
                return new ParamRange(param, min, max);
            }
        }
        return range;
    }
}
