using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

/// <summary>A rater's opinion of one parameter: unset, too low, fine or too high, with an optional 0 to 10 severity.</summary>
public enum ParamVerdict
{
    None = 0,
    TooLow = -1,
    Fine = 1,
    TooHigh = 2
}

[Serializable]
public struct ParamRating
{
    public MapParam param;
    public ParamVerdict verdict;
    [Tooltip("How far off the value is, 0 to 10. Ignored when the verdict is Fine or None.")]
    public float severity;
}

/// <summary>One labelled map. Everything needed to retrain is stored, so the model can be rebuilt without regenerating any map.</summary>
[Serializable]
public sealed class MapRatingRecord
{
    public string id;
    public string rater;
    public string timestampUtc;
    public string climateId;
    public int seed;
    public int generatorVersion;
    /// <summary>Why this map was shown: random, uncertain, promising, anchor or manual.</summary>
    public string source;
    public bool anchor;
    public float[] parameters;
    public float[] metrics;
    public float ruleScore;
    public bool passedRules;

    /// <summary>Overall score from 1 (unplayable) to 10 (excellent). 0 means not given.</summary>
    public float overall;
    /// <summary>1 good, -1 bad, 0 not given.</summary>
    public int good;
    public ParamRating[] parameterRatings = new ParamRating[0];
    /// <summary>Five-point scores per parameter (-2 much too low to +2 much too high). Unrated parameters are simply absent.</summary>
    public ParamScore[] parameterScores = new ParamScore[0];
    /// <summary>What the model expected each parameter's score to be before the rater answered, in MapParam order
    /// (ParameterFeedback.NoPrediction when it had no guess). Comparing these with the answers measures how well the model guesses.</summary>
    public float[] predictedScores = new float[0];
    /// <summary>The model's 1 to 10 guess of the overall score before the rater answered, or 0 when it had none.</summary>
    public float predictedOverall;
    /// <summary>Seconds the rater spent on the map, to spot rushed ratings.</summary>
    public float secondsSpent;
    public string notes;

    public MapRecipe Recipe
    {
        get { return new MapRecipe(climateId, seed, new MapParameters(parameters)); }
    }

    public bool HasLabel
    {
        get { return overall > 0f || good != 0 || parameterScores != null && parameterScores.Length > 0; }
    }
}

/// <summary>Ratings stored as JSON lines, one file per rater, so several people can label in parallel and merge through git without conflicts.</summary>
public static class MapRatingDataset
{
    public const string Folder = "Assets/Terrain Assets/Rating/";
    const string Prefix = "ratings_";

    /// <summary>Where ratings are written: the project folder in the editor (so they are committed and shared), and the player's data
    /// folder in a build, where Assets does not exist. Build ratings are copied into the project with Tools > Map > Quality > Import Build Ratings.</summary>
    public static string ActiveFolder
    {
        get { return Application.isEditor ? Folder : Path.Combine(Application.persistentDataPath, "Rating").Replace('\\', '/') + "/"; }
    }

    public static string FileFor(string rater)
    {
        string safe = string.IsNullOrEmpty(rater) ? "unknown" : rater.Trim().ToLowerInvariant();
        foreach (char c in Path.GetInvalidFileNameChars())
        {
            safe = safe.Replace(c, '_');
        }
        return ActiveFolder + Prefix + safe.Replace(' ', '_') + ".jsonl";
    }

    public static void Append(MapRatingRecord record)
    {
        string path = FileFor(record.rater);
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        File.AppendAllText(path, JsonUtility.ToJson(record) + "\n");
    }

    public static List<MapRatingRecord> LoadAll()
    {
        return LoadAll(ActiveFolder);
    }

    /// <summary>Every record in one folder's rating files.</summary>
    public static List<MapRatingRecord> LoadAll(string folder)
    {
        List<MapRatingRecord> records = new List<MapRatingRecord>();
        if (!Directory.Exists(folder))
        {
            return records;
        }

        foreach (string file in Directory.GetFiles(folder, Prefix + "*.jsonl"))
        {
            foreach (string line in File.ReadAllLines(file))
            {
                if (string.IsNullOrWhiteSpace(line))
                {
                    continue;
                }
                try
                {
                    MapRatingRecord record = JsonUtility.FromJson<MapRatingRecord>(line);
                    if (record != null)
                    {
                        records.Add(record);
                    }
                }
                catch (Exception exception)
                {
                    Debug.LogWarning("[MapRatingDataset] Skipped a malformed line in " + file + ": " + exception.Message);
                }
            }
        }
        return records;
    }

    /// <summary>Removes the last record a rater saved, for an undo button.</summary>
    public static bool RemoveLast(string rater)
    {
        string path = FileFor(rater);
        if (!File.Exists(path))
        {
            return false;
        }

        List<string> lines = new List<string>(File.ReadAllLines(path));
        for (int i = lines.Count - 1; i >= 0; i--)
        {
            if (!string.IsNullOrWhiteSpace(lines[i]))
            {
                lines.RemoveAt(i);
                File.WriteAllLines(path, lines);
                return true;
            }
        }
        return false;
    }
}
