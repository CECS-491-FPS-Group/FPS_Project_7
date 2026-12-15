using System;
using UnityEngine;

/// <summary>Every number a match's map is generated from besides the seed. The order is part of the network and dataset format: append new entries at the end only.</summary>
public enum MapParam
{
    NoiseScale,
    Octaves,
    Persistence,
    Lacunarity,
    HeightMultiplier,
    Ridgedness,
    WarpStrength,
    TerraceSteps,
    TerraceStrength,
    SeaLevel,
    FalloffStart,
    PoiCount,
    ExtraRoadLinks,
    RoadCurveJitter,
    PlotsPerPoi,
    TreeDensity,
    BushDensity,
    RockDensity,
    GrassDensity
}

/// <summary>Names, descriptions and integer flags for <see cref="MapParam"/>.</summary>
public static class MapParamInfo
{
    public static readonly int Count = Enum.GetValues(typeof(MapParam)).Length;

    static readonly string[] names = Enum.GetNames(typeof(MapParam));

    static readonly string[] descriptions =
    {
        "Horizontal size of the main landforms in noise units. Larger means broader hills.",
        "Layers of noise detail. More octaves add smaller bumps.",
        "How much each extra octave contributes. Higher is rougher.",
        "Frequency step between octaves. Higher packs detail tighter.",
        "Vertical scale in metres. Higher means taller relief.",
        "0 is rolling, 1 is sharp ridged crests.",
        "Domain warp strength. Higher bends landforms into eroded shapes.",
        "Number of flat shelves for mesa terrain. 0 is off.",
        "How steep the risers between shelves are.",
        "Water surface height in metres.",
        "Distance from the centre where the edge starts sinking, as a fraction of the half-width.",
        "Number of points of interest the road network connects.",
        "Extra road links beyond the spanning tree, which create loops.",
        "How much roads wander sideways.",
        "Building pads attempted around each point of interest.",
        "Multiplier on the climate's tree density.",
        "Multiplier on the climate's bush density.",
        "Multiplier on the climate's rock density.",
        "Multiplier on the climate's grass density. Visual only, scaled again by graphics settings."
    };

    public static string Name(MapParam param)
    {
        return names[(int)param];
    }

    public static string Description(MapParam param)
    {
        int index = (int)param;
        return index < descriptions.Length ? descriptions[index] : string.Empty;
    }

    public static bool IsInteger(MapParam param)
    {
        return param == MapParam.Octaves || param == MapParam.TerraceSteps || param == MapParam.PoiCount
            || param == MapParam.ExtraRoadLinks || param == MapParam.PlotsPerPoi;
    }

    /// <summary>Range used when a climate does not specify one. These match the hillside tuning the project shipped with.</summary>
    public static ParamRange DefaultRange(MapParam param)
    {
        switch (param)
        {
            case MapParam.NoiseScale: return new ParamRange(param, 100f, 150f);
            case MapParam.Octaves: return new ParamRange(param, 4f, 5f);
            case MapParam.Persistence: return new ParamRange(param, 0.3f, 0.42f);
            case MapParam.Lacunarity: return new ParamRange(param, 2.6f, 3.2f);
            case MapParam.HeightMultiplier: return new ParamRange(param, 45f, 60f);
            case MapParam.Ridgedness: return new ParamRange(param, 0f, 0.15f);
            case MapParam.WarpStrength: return new ParamRange(param, 0f, 30f);
            case MapParam.TerraceSteps: return new ParamRange(param, 0f, 0f);
            case MapParam.TerraceStrength: return new ParamRange(param, 0f, 0f);
            case MapParam.SeaLevel: return new ParamRange(param, 4f, 8f);
            case MapParam.FalloffStart: return new ParamRange(param, 0.5f, 0.62f);
            case MapParam.PoiCount: return new ParamRange(param, 7f, 9f);
            case MapParam.ExtraRoadLinks: return new ParamRange(param, 1f, 3f);
            case MapParam.RoadCurveJitter: return new ParamRange(param, 0.12f, 0.22f);
            case MapParam.PlotsPerPoi: return new ParamRange(param, 6f, 10f);
            default: return new ParamRange(param, 0.8f, 1.2f);
        }
    }
}

/// <summary>Inclusive range a climate samples one parameter from.</summary>
[Serializable]
public struct ParamRange
{
    public MapParam param;
    public float min;
    public float max;

    public ParamRange(MapParam param, float min, float max)
    {
        this.param = param;
        this.min = min;
        this.max = Mathf.Max(min, max);
    }

    public float Lerp(float t)
    {
        float value = Mathf.Lerp(min, Mathf.Max(min, max), t);
        return MapParamInfo.IsInteger(param) ? Mathf.Round(value) : value;
    }

    public float Clamp(float value)
    {
        return Mathf.Clamp(value, min, Mathf.Max(min, max));
    }

    /// <summary>0 at min, 1 at max; 0.5 when the range is a single value.</summary>
    public float Normalise(float value)
    {
        float span = max - min;
        return span <= 1e-6f ? 0.5f : Mathf.Clamp01((value - min) / span);
    }
}

/// <summary>One concrete value per <see cref="MapParam"/>.</summary>
[Serializable]
public sealed class MapParameters
{
    public float[] values;

    public MapParameters()
    {
        values = new float[MapParamInfo.Count];
    }

    public MapParameters(float[] source) : this()
    {
        if (source != null)
        {
            Array.Copy(source, values, Mathf.Min(source.Length, values.Length));
        }
    }

    public float this[MapParam param]
    {
        get { return values[(int)param]; }
        set { values[(int)param] = value; }
    }

    public int Int(MapParam param)
    {
        return Mathf.RoundToInt(values[(int)param]);
    }

    public MapParameters Clone()
    {
        return new MapParameters(values);
    }

    /// <summary>Uniform sample of every parameter within the climate's ranges, driven only by the seed.</summary>
    public static MapParameters Sample(ClimateProfile climate, int seed)
    {
        DeterministicRandom rng = new DeterministicRandom(DeterministicRandom.Hash((uint)seed, 0x50415241u, 0u, 0u));
        MapParameters result = new MapParameters();

        for (int i = 0; i < MapParamInfo.Count; i++)
        {
            ParamRange range = climate != null ? climate.GetRange((MapParam)i) : MapParamInfo.DefaultRange((MapParam)i);
            result.values[i] = range.Lerp(rng.NextFloat());
        }

        return result;
    }

    public override string ToString()
    {
        System.Text.StringBuilder builder = new System.Text.StringBuilder();
        for (int i = 0; i < values.Length; i++)
        {
            if (i > 0)
            {
                builder.Append(", ");
            }
            builder.Append(MapParamInfo.Name((MapParam)i)).Append('=').Append(values[i].ToString("0.###"));
        }
        return builder.ToString();
    }
}

/// <summary>Everything a client needs to rebuild the exact map the server chose. Small enough to send in one network message.</summary>
[Serializable]
public struct MapRecipe
{
    /// <summary>Bump when a change to the generator would make the same recipe produce a different map.</summary>
    public const int CurrentGeneratorVersion = 1;

    public string climateId;
    public int seed;
    public float[] parameters;
    public int generatorVersion;

    public MapRecipe(string climateId, int seed, MapParameters parameters)
    {
        this.climateId = climateId;
        this.seed = seed;
        this.parameters = parameters != null ? (float[])parameters.values.Clone() : null;
        generatorVersion = CurrentGeneratorVersion;
    }

    public bool HasParameters
    {
        get { return parameters != null && parameters.Length > 0; }
    }

    /// <summary>The explicit parameters when present, otherwise the deterministic sample for the seed.</summary>
    public MapParameters ResolveParameters(ClimateProfile climate)
    {
        return HasParameters ? new MapParameters(parameters) : MapParameters.Sample(climate, seed);
    }

    public override string ToString()
    {
        return climateId + " #" + seed;
    }
}
