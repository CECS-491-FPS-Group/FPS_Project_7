using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>A rater's five-point score for one parameter of one generated map: how far the value is from what they would want, and in
/// which direction. -2 much too low, -1 a bit low, 0 just right, +1 a bit high, +2 much too high.</summary>
[Serializable]
public struct ParamScore
{
    public MapParam param;
    public int score;

    public ParamScore(MapParam param, int score)
    {
        this.param = param;
        this.score = Mathf.Clamp(score, ParameterFeedback.MinScore, ParameterFeedback.MaxScore);
    }
}

/// <summary>Everything about the per-parameter rating scale: labels, player-facing names, groups for the rating form, and conversion of
/// the older too-low / fine / too-high verdicts. A directional score says where the ideal value lies, so each rated parameter teaches the
/// model far more than one overall score per map.</summary>
public static class ParameterFeedback
{
    public const int MinScore = -2;
    public const int MaxScore = 2;

    /// <summary>Stored in a record's predicted scores when the model had no guess for that parameter.</summary>
    public const float NoPrediction = -99f;

    public static readonly string[] ScoreLabels = { "Much too low", "A bit low", "Just right", "A bit high", "Much too high" };
    public static readonly string[] ScoreButtons = { "--", "-", "OK", "+", "++" };

    /// <summary>Groups shown as sections in the rating form, in display order.</summary>
    public static readonly KeyValuePair<string, MapParam[]>[] Groups =
    {
        new KeyValuePair<string, MapParam[]>("Terrain shape", new[]
        {
            MapParam.HeightMultiplier, MapParam.NoiseScale, MapParam.Ridgedness, MapParam.WarpStrength, MapParam.Persistence,
            MapParam.Octaves, MapParam.Lacunarity, MapParam.TerraceSteps, MapParam.TerraceStrength
        }),
        new KeyValuePair<string, MapParam[]>("Water and edges", new[] { MapParam.SeaLevel, MapParam.FalloffStart }),
        new KeyValuePair<string, MapParam[]>("Roads and buildings", new[]
        {
            MapParam.PoiCount, MapParam.ExtraRoadLinks, MapParam.RoadCurveJitter, MapParam.PlotsPerPoi
        }),
        new KeyValuePair<string, MapParam[]>("Vegetation and cover", new[]
        {
            MapParam.TreeDensity, MapParam.BushDensity, MapParam.RockDensity, MapParam.GrassDensity
        })
    };

    static readonly string[] friendlyNames =
    {
        "Landform size", "Detail layers", "Roughness", "Detail spacing", "Height", "Ridges", "Erosion bends", "Terrace steps",
        "Terrace sharpness", "Water level", "Island edge", "Points of interest", "Road loops", "Road curviness", "Buildings per site",
        "Trees", "Bushes", "Rocks", "Grass"
    };

    /// <summary>Short name a player understands, used by the rating form.</summary>
    public static string FriendlyName(MapParam param)
    {
        int index = (int)param;
        return index < friendlyNames.Length ? friendlyNames[index] : MapParamInfo.Name(param);
    }

    public static string Label(int score)
    {
        return ScoreLabels[Mathf.Clamp(score, MinScore, MaxScore) - MinScore];
    }

    /// <summary>Only parameters the climate actually varies are worth rating; a fixed value (for example terraces outside the canyon) cannot be tuned.</summary>
    public static bool IsRateable(ClimateProfile climate, MapParam param)
    {
        ParamRange range = climate != null ? climate.GetRange(param) : MapParamInfo.DefaultRange(param);
        return range.max - range.min > 1e-4f;
    }

    /// <summary>All per-parameter scores in a record. Records saved before the five-point scale existed carry too-low / fine / too-high
    /// verdicts with a 0 to 10 severity; those are converted so every rating ever made still trains the model.</summary>
    public static List<ParamScore> FromRecord(MapRatingRecord record)
    {
        List<ParamScore> scores = new List<ParamScore>();
        bool[] seen = new bool[MapParamInfo.Count];

        if (record.parameterScores != null)
        {
            foreach (ParamScore score in record.parameterScores)
            {
                int index = (int)score.param;
                if (index >= 0 && index < seen.Length && !seen[index])
                {
                    seen[index] = true;
                    scores.Add(new ParamScore(score.param, score.score));
                }
            }
        }

        if (record.parameterRatings != null)
        {
            foreach (ParamRating rating in record.parameterRatings)
            {
                int index = (int)rating.param;
                if (index < 0 || index >= seen.Length || seen[index] || rating.verdict == ParamVerdict.None)
                {
                    continue;
                }
                seen[index] = true;
                int magnitude = rating.severity >= 6f ? 2 : 1;
                int converted = rating.verdict == ParamVerdict.TooLow ? -magnitude : rating.verdict == ParamVerdict.TooHigh ? magnitude : 0;
                scores.Add(new ParamScore(rating.param, converted));
            }
        }
        return scores;
    }
}
