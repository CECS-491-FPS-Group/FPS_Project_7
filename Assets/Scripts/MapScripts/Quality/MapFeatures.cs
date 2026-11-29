using System.Collections.Generic;
using UnityEngine;

/// <summary>Turns a map's climate, parameters and metrics into the numeric row the model reads.
/// Layout: climate one-hot, raw parameters, parameters normalised to the climate's range, metrics, rule score.
/// The parameters-only layout drops the metrics and rule score so candidates can be pre-screened before any terrain is evaluated.</summary>
public static class MapFeatures
{
    public static string[] Names(IList<string> climateIds, bool parametersOnly)
    {
        List<string> names = new List<string>();
        for (int i = 0; i < climateIds.Count; i++)
        {
            names.Add("climate:" + climateIds[i]);
        }
        for (int i = 0; i < MapParamInfo.Count; i++)
        {
            names.Add("param:" + MapParamInfo.Name((MapParam)i));
        }
        for (int i = 0; i < MapParamInfo.Count; i++)
        {
            names.Add("range:" + MapParamInfo.Name((MapParam)i));
        }
        if (!parametersOnly)
        {
            for (int i = 0; i < MapMetricInfo.Count; i++)
            {
                names.Add("metric:" + MapMetricInfo.Name((MapMetric)i));
            }
            names.Add("rules:score");
        }
        return names.ToArray();
    }

    public static float[] Build(IList<string> climateIds, string climateId, ClimateProfile climate, float[] parameters, float[] metrics, float ruleScore, bool parametersOnly)
    {
        int count = climateIds.Count + MapParamInfo.Count * 2 + (parametersOnly ? 0 : MapMetricInfo.Count + 1);
        float[] row = new float[count];
        int o = 0;

        for (int i = 0; i < climateIds.Count; i++)
        {
            row[o++] = string.Equals(climateIds[i], climateId, System.StringComparison.OrdinalIgnoreCase) ? 1f : 0f;
        }

        for (int i = 0; i < MapParamInfo.Count; i++)
        {
            row[o++] = parameters != null && i < parameters.Length ? parameters[i] : 0f;
        }

        // Where a value sits inside its climate's allowed range, which means the same thing in every climate.
        for (int i = 0; i < MapParamInfo.Count; i++)
        {
            float value = parameters != null && i < parameters.Length ? parameters[i] : 0f;
            ParamRange range = climate != null ? climate.GetRange((MapParam)i) : MapParamInfo.DefaultRange((MapParam)i);
            row[o++] = range.Normalise(value);
        }

        if (!parametersOnly)
        {
            for (int i = 0; i < MapMetricInfo.Count; i++)
            {
                row[o++] = metrics != null && i < metrics.Length ? metrics[i] : 0f;
            }
            row[o++] = ruleScore;
        }

        return row;
    }
}
