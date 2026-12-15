using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>Makes each climate's parameter ranges reliable: samples many maps from the current ranges, finds the ends of ranges where
/// maps fail the playability filter far more often than average, trims those ends, then checks the trimmed ranges on fresh samples.
/// Only the layout and metrics are built (no meshes), so a full audit takes a minute or two. The report goes to
/// Logs/MapQualitySelfTest/RangeAudit.md with the lines to paste into ClimateContentBuilder.Climates.cs, which is the source of truth.
/// Headless: Unity.exe -batchmode -projectPath . -executeMethod MapRangeAudit.RunFromCommandLine [-applyRanges] -quit</summary>
public static class MapRangeAudit
{
    const string ReportPath = "Logs/MapQualitySelfTest/RangeAudit.md";
    const int Samples = 240;
    const float Bin = 0.2f;
    // A range end is trimmed when its failure rate is at least this many times the climate's, and at least MinimumBinFailRate.
    const float ExcessFactor = 2f;
    const float MinimumBinFailRate = 0.2f;
    const int MinimumBinFailures = 4;
    // Never trim a range to less than this share of its original width, so maps keep their variety.
    const float MinimumKept = 0.6f;
    const float TargetFailRate = 0.02f;
    const float MinimumImprovement = 0.02f;

    struct Sample
    {
        public float[] t;
        public bool passed;
        public string problem;
    }

    public sealed class ClimateResult
    {
        public ClimateProfile Climate;
        public int PassedBefore;
        public int PassedAfter;
        public bool Improved;
        public List<ParamRange> Before = new List<ParamRange>();
        public List<ParamRange> After = new List<ParamRange>();
        public Dictionary<string, int> Problems = new Dictionary<string, int>();
    }

    [MenuItem("Tools/Map/Quality/Audit Parameter Ranges")]
    public static void RunMenu()
    {
        Run(false);
        EditorUtility.RevealInFinder(ReportPath);
    }

    [MenuItem("Tools/Map/Quality/Audit Parameter Ranges And Apply")]
    public static void RunAndApplyMenu()
    {
        Run(true);
        EditorUtility.RevealInFinder(ReportPath);
    }

    public static void RunFromCommandLine()
    {
        int exit = 0;
        try
        {
            Run(Environment.GetCommandLineArgs().Contains("-applyRanges"));
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            exit = 1;
        }
        EditorApplication.Exit(exit);
    }

    public static MapDirector.Templates LoadTemplates()
    {
        return new MapDirector.Templates
        {
            Mesh = AssetDatabase.LoadAssetAtPath<MeshSettings>("Assets/Terrain Assets/New Mesh Settings 1.asset"),
            World = AssetDatabase.LoadAssetAtPath<WorldSettings>("Assets/Terrain Assets/New World Settings.asset"),
            Height = AssetDatabase.LoadAssetAtPath<HeightMapSettings>("Assets/Terrain Assets/New Height Map Settings 1.asset")
        };
    }

    public static List<ClimateResult> Run(bool apply)
    {
        ClimateCatalog catalog = ClimateCatalog.Load();
        MapDirector.Templates templates = LoadTemplates();
        List<ClimateResult> results = new List<ClimateResult>();
        System.Diagnostics.Stopwatch timer = System.Diagnostics.Stopwatch.StartNew();

        foreach (ClimateProfile climate in catalog.climates)
        {
            if (climate == null)
            {
                continue;
            }
            ClimateResult result = new ClimateResult { Climate = climate };
            ParamRange[] original = new ParamRange[MapParamInfo.Count];
            for (int p = 0; p < MapParamInfo.Count; p++)
            {
                original[p] = climate.GetRange((MapParam)p);
                result.Before.Add(original[p]);
            }

            List<Sample> samples = Draw(climate, templates, original, 1000, out result.PassedBefore, result.Problems);
            ParamRange[] trimmed = Trim(samples, original);
            Draw(climate, templates, trimmed, 2000, out result.PassedAfter, null);
            // A trim is kept only when fresh maps confirm it helps; otherwise the failures were noise, not a bad range end.
            result.Improved = result.PassedAfter >= result.PassedBefore + Mathf.CeilToInt(Samples * MinimumImprovement);
            result.After.AddRange(result.Improved ? trimmed : original);
            results.Add(result);

            if (apply && result.Improved)
            {
                foreach (ParamRange range in trimmed)
                {
                    climate.SetRange(range);
                }
                EditorUtility.SetDirty(climate);
            }
            Debug.Log("[MapRangeAudit] " + climate.id + ": " + result.PassedBefore + "/" + Samples + " -> " + result.PassedAfter + "/" + Samples);
        }

        if (apply)
        {
            AssetDatabase.SaveAssets();
        }
        Directory.CreateDirectory(Path.GetDirectoryName(ReportPath));
        File.WriteAllText(ReportPath, Report(results, apply, timer.Elapsed.TotalSeconds));
        return results;
    }

    static List<Sample> Draw(ClimateProfile climate, MapDirector.Templates templates, ParamRange[] ranges, int salt, out int passed,
        Dictionary<string, int> problems)
    {
        List<Sample> samples = new List<Sample>();
        passed = 0;
        for (int i = 0; i < Samples; i++)
        {
            int seed = (int)DeterministicRandom.Hash(MapDirector.StableHash(climate.id), (uint)salt, (uint)i, 0x41554449u);
            DeterministicRandom rng = new DeterministicRandom((uint)seed);
            MapParameters parameters = new MapParameters();
            float[] t = new float[MapParamInfo.Count];
            for (int p = 0; p < MapParamInfo.Count; p++)
            {
                t[p] = rng.NextFloat();
                parameters[(MapParam)p] = ranges[p].Lerp(t[p]);
            }

            MapSelection evaluation = MapDirector.Evaluate(climate, new MapRecipe(climate.id, seed, parameters), templates, null, false, null);
            MapQualityRules.Verdict verdict = MapQualityRules.Evaluate(evaluation.Metrics, climate);
            samples.Add(new Sample { t = t, passed = verdict.Passes, problem = verdict.Passes ? null : verdict.Problems[0] });
            if (verdict.Passes)
            {
                passed++;
            }
            else if (problems != null)
            {
                int count;
                problems.TryGetValue(verdict.Problems[0], out count);
                problems[verdict.Problems[0]] = count + 1;
            }
        }
        return samples;
    }

    /// <summary>Greedily removes the worst 20% end of a range while it clearly concentrates failures. Positions are fractions of the
    /// original range, so the samples drawn from it can be reused as the window shrinks.</summary>
    static ParamRange[] Trim(List<Sample> samples, ParamRange[] original)
    {
        int count = original.Length;
        float[] low = new float[count];
        float[] high = new float[count];
        for (int p = 0; p < count; p++)
        {
            high[p] = 1f;
        }

        for (int round = 0; round < 3 * count; round++)
        {
            List<Sample> inside = samples.FindAll(s => Inside(s, low, high));
            int failures = inside.Count(s => !s.passed);
            if (inside.Count == 0 || failures <= inside.Count * TargetFailRate)
            {
                break;
            }
            float failRate = failures / (float)inside.Count;

            int bestParam = -1;
            bool bestIsLow = false;
            float bestExcess = 0f;
            for (int p = 0; p < count; p++)
            {
                if (original[p].max - original[p].min < 1e-6f || high[p] - low[p] - Bin < MinimumKept - 1e-4f)
                {
                    continue;
                }
                for (int end = 0; end < 2; end++)
                {
                    bool isLow = end == 0;
                    float from = isLow ? low[p] : high[p] - Bin;
                    float to = isLow ? low[p] + Bin : high[p];
                    List<Sample> bin = inside.FindAll(s => s.t[p] >= from && s.t[p] <= to);
                    int binFailures = bin.Count(s => !s.passed);
                    if (bin.Count == 0 || binFailures < MinimumBinFailures)
                    {
                        continue;
                    }
                    float binRate = binFailures / (float)bin.Count;
                    if (binRate < Mathf.Max(failRate * ExcessFactor, MinimumBinFailRate))
                    {
                        continue;
                    }
                    float excess = binFailures - bin.Count * failRate;
                    if (excess > bestExcess)
                    {
                        bestExcess = excess;
                        bestParam = p;
                        bestIsLow = isLow;
                    }
                }
            }

            if (bestParam < 0)
            {
                break;
            }
            if (bestIsLow)
            {
                low[bestParam] += Bin;
            }
            else
            {
                high[bestParam] -= Bin;
            }
        }

        ParamRange[] result = new ParamRange[count];
        for (int p = 0; p < count; p++)
        {
            // Ends that were not trimmed keep their exact values, so applying the audit never adds float noise to the assets.
            ParamRange range = original[p];
            result[p] = new ParamRange(range.param,
                low[p] > 0f ? Round(range.Lerp(low[p]), range) : range.min,
                high[p] < 1f ? Round(range.Lerp(high[p]), range) : range.max);
        }
        return result;
    }

    static bool Inside(Sample sample, float[] low, float[] high)
    {
        for (int p = 0; p < low.Length; p++)
        {
            if (sample.t[p] < low[p] || sample.t[p] > high[p])
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>Whole numbers for integer parameters, three significant decimals otherwise, so the code lines stay readable.</summary>
    static float Round(float value, ParamRange range)
    {
        if (MapParamInfo.IsInteger(range.param))
        {
            return Mathf.Round(value);
        }
        float width = Mathf.Max(range.max - range.min, 1e-4f);
        int decimals = Mathf.Clamp(2 - Mathf.FloorToInt(Mathf.Log10(width)), 0, 6);
        return (float)Math.Round((decimal)value, decimals);
    }

    static string Report(List<ClimateResult> results, bool applied, double seconds)
    {
        StringBuilder text = new StringBuilder();
        text.AppendLine("# Parameter range audit\n");
        text.AppendLine(Samples + " maps per climate from the current ranges, then " + Samples + " fresh maps from the trimmed ranges. " +
            "A map passes when it clears the playability filter. " + (applied ? "Trimmed ranges were applied to the climate assets." : "Nothing was changed.") +
            " Took " + seconds.ToString("0") + " s.\n");
        text.AppendLine("| Climate | Pass before | Pass with trims | Trims kept | Main failure before |");
        text.AppendLine("|---|---|---|---|---|");
        foreach (ClimateResult result in results)
        {
            string main = result.Problems.Count > 0 ? result.Problems.OrderByDescending(p => p.Value).First().Key : "-";
            text.AppendLine("| " + result.Climate.id + " | " + Percent(result.PassedBefore) + " | " + Percent(result.PassedAfter) + " | " +
                (result.Improved ? "yes" : "no") + " | " + main + " |");
        }
        text.AppendLine("\nTrims are kept only when the fresh maps pass at least " + (MinimumImprovement * 100f).ToString("0") +
            " points more often. Maps that still fail are never played: the director keeps drawing until one passes.");

        text.AppendLine("\n## Trimmed ranges\n");
        text.AppendLine("Paste into the matching climate in ClimateContentBuilder.Climates.cs:\n");
        foreach (ClimateResult result in results)
        {
            List<string> lines = new List<string>();
            for (int p = 0; p < result.Before.Count; p++)
            {
                ParamRange before = result.Before[p];
                ParamRange after = result.After[p];
                if (Mathf.Abs(before.min - after.min) > 1e-5f || Mathf.Abs(before.max - after.max) > 1e-5f)
                {
                    lines.Add("            Range(c, MapParam." + before.param + ", " + F(after.min) + ", " + F(after.max) + ");   // was " +
                        F(before.min) + " to " + F(before.max));
                }
            }
            text.AppendLine("**" + result.Climate.id + "**" + (lines.Count == 0 ? ": no change\n" : "\n\n```csharp\n" + string.Join("\n", lines) + "\n```\n"));
        }
        return text.ToString();
    }

    static string Percent(int passed)
    {
        return (100f * passed / Samples).ToString("0") + "%";
    }

    static string F(float value)
    {
        return value.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture) + "f";
    }
}
