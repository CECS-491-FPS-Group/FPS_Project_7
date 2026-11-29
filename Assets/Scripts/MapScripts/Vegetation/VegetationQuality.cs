using System;
using UnityEngine;

/// <summary>Per-player vegetation graphics settings. Only cosmetic detail (grass) changes density; trees, bushes and rocks are fixed per map because they affect cover and line of sight, so only their draw distance scales.</summary>
public static class VegetationQuality
{
    const string DensityKey = "Map.Vegetation.DetailDensity";
    const string DetailDistanceKey = "Map.Vegetation.DetailDistance";
    const string TreeDistanceKey = "Map.Vegetation.TreeDistance";

    /// <summary>Grass density as a fraction of the climate's designed amount. 1 is the intended look.</summary>
    public const float MinDetailDensity = 0f;
    public const float MaxDetailDensity = 1.5f;

    static bool loaded;
    static float detailDensity = 1f;
    static float detailDistanceScale = 1f;
    static float treeDistanceScale = 1f;

    /// <summary>Raised when any value changes, so renderers can rebuild their grass.</summary>
    public static event Action Changed;

    public static float DetailDensity
    {
        get { Load(); return detailDensity; }
        set { Set(ref detailDensity, Mathf.Clamp(value, MinDetailDensity, MaxDetailDensity), DensityKey); }
    }

    /// <summary>Multiplier on grass draw distance.</summary>
    public static float DetailDistanceScale
    {
        get { Load(); return detailDistanceScale; }
        set { Set(ref detailDistanceScale, Mathf.Clamp(value, 0.25f, 2f), DetailDistanceKey); }
    }

    /// <summary>Multiplier on tree, bush and rock draw distance. Cover beyond normal engagement range may fade, but nothing near the player is ever removed.</summary>
    public static float TreeDistanceScale
    {
        get { Load(); return treeDistanceScale; }
        set { Set(ref treeDistanceScale, Mathf.Clamp(value, 0.5f, 1.5f), TreeDistanceKey); }
    }

    /// <summary>Sensible defaults for a Unity quality level, for a settings menu to call.</summary>
    public static void ApplyPreset(int qualityLevel, int levelCount)
    {
        float t = levelCount <= 1 ? 1f : Mathf.Clamp01(qualityLevel / (float)(levelCount - 1));
        DetailDensity = Mathf.Lerp(0.35f, 1.25f, t);
        DetailDistanceScale = Mathf.Lerp(0.6f, 1.4f, t);
        TreeDistanceScale = Mathf.Lerp(0.75f, 1.25f, t);
    }

    static void Load()
    {
        if (loaded)
        {
            return;
        }

        loaded = true;
        detailDensity = PlayerPrefs.GetFloat(DensityKey, 1f);
        detailDistanceScale = PlayerPrefs.GetFloat(DetailDistanceKey, 1f);
        treeDistanceScale = PlayerPrefs.GetFloat(TreeDistanceKey, 1f);
    }

    static void Set(ref float field, float value, string key)
    {
        Load();
        if (Mathf.Approximately(field, value))
        {
            return;
        }

        field = value;
        PlayerPrefs.SetFloat(key, value);

        if (Changed != null)
        {
            Changed();
        }
    }
}
