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
    public string notes;

    public MapRecipe Recipe
    {
        get { return new MapRecipe(climateId, seed, new MapParameters(parameters)); }
    }

    public bool HasLabel
    {
        get { return overall > 0f || good != 0; }
    }
}

/// <summary>Ratings stored as JSON lines, one file per rater, so several people can label in parallel and merge through git without conflicts.</summary>
public static class MapRatingDataset
{
    public const string Folder = "Assets/Terrain Assets/Rating/";
    const string Prefix = "ratings_";

    public static string FileFor(string rater)
    {
        string safe = string.IsNullOrEmpty(rater) ? "unknown" : rater.Trim().ToLowerInvariant();
        foreach (char c in Path.GetInvalidFileNameChars())
        {
            safe = safe.Replace(c, '_');
        }
        return Folder + Prefix + safe.Replace(' ', '_') + ".jsonl";
    }

    public static void Append(MapRatingRecord record)
    {
        string path = FileFor(record.rater);
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        File.AppendAllText(path, JsonUtility.ToJson(record) + "\n");
    }

    public static List<MapRatingRecord> LoadAll()
    {
        List<MapRatingRecord> records = new List<MapRatingRecord>();
        if (!Directory.Exists(Folder))
        {
            return records;
        }

        foreach (string file in Directory.GetFiles(Folder, Prefix + "*.jsonl"))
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
