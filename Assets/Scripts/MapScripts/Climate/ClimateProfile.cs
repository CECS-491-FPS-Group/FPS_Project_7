using System;
using UnityEngine;

/// <summary>How the area below the climate's sea level is presented.</summary>
public enum WaterStyle
{
    /// <summary>No water. Sea level is pushed below the terrain so nothing is wet and no bridges are built.</summary>
    None,
    /// <summary>Transparent water surface at sea level.</summary>
    Water,
    /// <summary>Opaque walkable ice sheet at sea level.</summary>
    Ice
}

/// <summary>Sun, sky, fog and colour grading for one climate.</summary>
[Serializable]
public class AtmosphereSettings
{
    [Header("Sun")]
    public Color sunColour = new Color(1f, 0.956f, 0.89f);
    public float sunIntensity = 1.6f;
    [Tooltip("Elevation above the horizon in degrees.")]
    [Range(2f, 89f)]
    public float sunElevation = 42f;
    [Tooltip("Compass direction of the sun in degrees.")]
    [Range(0f, 360f)]
    public float sunAzimuth = 135f;
    public float shadowStrength = 0.9f;
    [Tooltip("Strength of the cloud shadows that drift across the map. 0 for overcast skies.")]
    [Range(0f, 1f)]
    public float cloudShadows = 0.35f;
    [Tooltip("Share of the sky covered by cloud.")]
    [Range(0.1f, 0.9f)]
    public float cloudCover = 0.45f;

    [Header("Sky")]
    [Tooltip("HDRI sky imported as a cubemap. When set it replaces the procedural sky and also drives reflections. Leave empty for the procedural sky.")]
    public Cubemap skyCubemap;
    [Tooltip("Rotation of the HDRI sky around the vertical axis, in degrees.")]
    public float skyRotation;
    public Color skyTint = new Color(0.5f, 0.5f, 0.5f);
    public Color skyGroundColour = new Color(0.37f, 0.35f, 0.34f);
    [Range(0f, 5f)]
    public float atmosphereThickness = 1f;
    [Range(0f, 8f)]
    public float skyExposure = 1.3f;
    [Range(0f, 8f)]
    public float ambientIntensity = 1f;
    [Tooltip("Use the three colours below for ambient light instead of integrating the sky. HDRI skies set this, because integrating them counts the sun twice.")]
    public bool useTrilightAmbient;
    [ColorUsage(false, true)]
    public Color ambientSky = new Color(0.45f, 0.55f, 0.7f);
    [ColorUsage(false, true)]
    public Color ambientEquator = new Color(0.45f, 0.48f, 0.5f);
    [ColorUsage(false, true)]
    public Color ambientGround = new Color(0.2f, 0.18f, 0.15f);

    [Header("Fog")]
    public bool fog = true;
    public Color fogColour = new Color(0.72f, 0.78f, 0.84f);
    [Tooltip("Exponential squared fog density. 0.002 is a light haze, 0.01 is thick.")]
    public float fogDensity = 0.0025f;

    [Header("Colour grading")]
    public float postExposure = 0f;
    [Range(-100f, 100f)]
    public float contrast = 8f;
    [Range(-100f, 100f)]
    public float saturation = 0f;
    [Range(-100f, 100f)]
    public float temperature = 0f;
    public Color colourFilter = Color.white;
    public float bloomIntensity = 0.25f;
    [Range(0f, 1f)]
    public float vignette = 0.18f;

    [Header("Wind")]
    [Tooltip("Sway strength for grass and foliage.")]
    [Range(0f, 2f)]
    public float windStrength = 0.6f;
}

/// <summary>One selectable environment: terrain shape ranges, surfaces, vegetation, water, structures and atmosphere. Players pick a climate; the server picks everything else.</summary>
[CreateAssetMenu(menuName = "Map/Climate Profile")]
public class ClimateProfile : ScriptableObject
{
    [Tooltip("Stable identifier sent over the network and stored in the rating dataset. Do not rename once maps have been rated.")]
    public string id = "hillside";
    public string displayName = "Hillside";
    [TextArea(2, 4)]
    public string description;
    public Color uiColour = new Color(0.45f, 0.65f, 0.35f);
    [Tooltip("Offered to players in the lobby.")]
    public bool selectable = true;
    [Tooltip("Relative chance of being picked when the lobby chooses Random.")]
    [Min(0f)]
    public float randomWeight = 1f;

    [Header("Terrain shape")]
    [Tooltip("Sampling range for each generation parameter. The server picks values inside these ranges for every match.")]
    public ParamRange[] ranges;
    [Tooltip("Remaps normalised height. Flat early keys give plains, steep late keys give peaks.")]
    public AnimationCurve heightCurve = new AnimationCurve(
        new Keyframe(0f, 0f), new Keyframe(0.12f, 0.42f), new Keyframe(0.62f, 0.68f), new Keyframe(1f, 1f));

    [Header("Layout and structures")]
    [Tooltip("Template copied per match; point counts and road settings are overwritten by the sampled parameters.")]
    public LayoutSettings layout;
    public StructureSettings structures;

    [Header("Surfaces")]
    public TerrainSurfaceSet surface;
    public Material roadMaterial;
    [Tooltip("Falls back to the road material when empty.")]
    public Material bridgeMaterial;

    [Header("Water")]
    public WaterStyle waterStyle = WaterStyle.Water;
    public Material waterMaterial;

    [Header("Vegetation")]
    public VegetationSet vegetation;

    [Header("Atmosphere")]
    public AtmosphereSettings atmosphere = new AtmosphereSettings();

    public ParamRange GetRange(MapParam param)
    {
        if (ranges != null)
        {
            for (int i = 0; i < ranges.Length; i++)
            {
                if (ranges[i].param == param)
                {
                    return ranges[i];
                }
            }
        }
        return MapParamInfo.DefaultRange(param);
    }

    public void SetRange(ParamRange range)
    {
        EnsureRanges();
        for (int i = 0; i < ranges.Length; i++)
        {
            if (ranges[i].param == range.param)
            {
                ranges[i] = range;
                return;
            }
        }
    }

    /// <summary>One entry per parameter, in enum order, keeping any values already authored.</summary>
    public void EnsureRanges()
    {
        int count = MapParamInfo.Count;
        if (ranges != null && ranges.Length == count)
        {
            bool ordered = true;
            for (int i = 0; i < count; i++)
            {
                if ((int)ranges[i].param != i)
                {
                    ordered = false;
                    break;
                }
            }
            if (ordered)
            {
                return;
            }
        }

        ParamRange[] rebuilt = new ParamRange[count];
        for (int i = 0; i < count; i++)
        {
            rebuilt[i] = GetRange((MapParam)i);
            rebuilt[i].param = (MapParam)i;
        }
        ranges = rebuilt;
    }

    /// <summary>Height the layout treats as water. Climates without water sink it far below the terrain.</summary>
    public float LayoutSeaLevel(MapParameters parameters)
    {
        return waterStyle == WaterStyle.None ? -1000f : parameters[MapParam.SeaLevel];
    }

    void OnValidate()
    {
        EnsureRanges();
        for (int i = 0; i < ranges.Length; i++)
        {
            ranges[i].max = Mathf.Max(ranges[i].min, ranges[i].max);
        }
        if (string.IsNullOrEmpty(id))
        {
            id = name.ToLowerInvariant().Replace(' ', '-');
        }
    }

    void Reset()
    {
        EnsureRanges();
    }
}
