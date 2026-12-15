using System.Collections.Generic;
using UnityEngine;

/// <summary>Every climate the game ships with. Lives in a Resources folder so the server, the lobby and the rating tool all find the same list.</summary>
[CreateAssetMenu(menuName = "Map/Climate Catalog")]
public class ClimateCatalog : ScriptableObject
{
    public const string ResourcePath = "ClimateCatalog";

    public ClimateProfile[] climates;

    static ClimateCatalog cached;

    public static ClimateCatalog Load()
    {
        if (cached == null)
        {
            cached = Resources.Load<ClimateCatalog>(ResourcePath);
        }
        return cached;
    }

    public ClimateProfile Find(string id)
    {
        if (climates == null || string.IsNullOrEmpty(id))
        {
            return null;
        }

        for (int i = 0; i < climates.Length; i++)
        {
            if (climates[i] != null && string.Equals(climates[i].id, id, System.StringComparison.OrdinalIgnoreCase))
            {
                return climates[i];
            }
        }
        return null;
    }

    public List<ClimateProfile> Selectable()
    {
        List<ClimateProfile> result = new List<ClimateProfile>();
        if (climates == null)
        {
            return result;
        }

        for (int i = 0; i < climates.Length; i++)
        {
            if (climates[i] != null && climates[i].selectable)
            {
                result.Add(climates[i]);
            }
        }
        return result;
    }

    /// <summary>Weighted random pick among selectable climates.</summary>
    public ClimateProfile PickRandom(ref DeterministicRandom rng)
    {
        List<ClimateProfile> options = Selectable();
        if (options.Count == 0)
        {
            return null;
        }

        float total = 0f;
        for (int i = 0; i < options.Count; i++)
        {
            total += Mathf.Max(0f, options[i].randomWeight);
        }

        if (total <= 0f)
        {
            return options[rng.NextInt(0, options.Count)];
        }

        float roll = rng.NextFloat() * total;
        for (int i = 0; i < options.Count; i++)
        {
            roll -= Mathf.Max(0f, options[i].randomWeight);
            if (roll <= 0f)
            {
                return options[i];
            }
        }
        return options[options.Count - 1];
    }
}
