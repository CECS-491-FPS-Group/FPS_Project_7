using UnityEngine;

/// <summary>Runtime copies of the settings assets with one match's parameters applied. The originals are never modified, so the project's assets stay clean and every match starts from the same templates.</summary>
public sealed class ResolvedMap
{
    public readonly ClimateProfile Climate;
    public readonly MapRecipe Recipe;
    public readonly MapParameters Parameters;
    public readonly HeightMapSettings HeightSettings;
    public readonly WorldSettings WorldSettings;
    public readonly LayoutSettings LayoutSettings;

    /// <summary>Height of the visible water or ice surface, or negative infinity when the climate has none.</summary>
    public readonly float WaterLevel;

    ResolvedMap(ClimateProfile climate, MapRecipe recipe, MapParameters parameters, HeightMapSettings height,
        WorldSettings world, LayoutSettings layout, float waterLevel)
    {
        Climate = climate;
        Recipe = recipe;
        Parameters = parameters;
        HeightSettings = height;
        WorldSettings = world;
        LayoutSettings = layout;
        WaterLevel = waterLevel;
    }

    public int Seed
    {
        get { return Recipe.seed; }
    }

    public bool HasWater
    {
        get { return Climate == null || Climate.waterStyle != WaterStyle.None; }
    }

    public static ResolvedMap Create(ClimateProfile climate, MapRecipe recipe, WorldSettings baseWorld, HeightMapSettings baseHeight)
    {
        MapParameters parameters = recipe.ResolveParameters(climate);
        if (!recipe.HasParameters)
        {
            recipe.parameters = (float[])parameters.values.Clone();
        }

        HeightMapSettings height = ScriptableObject.CreateInstance<HeightMapSettings>();
        height.name = "Runtime Height (" + recipe + ")";
        height.hideFlags = HideFlags.DontSave;
        height.noiseSettings = CopyNoise(baseHeight != null ? baseHeight.noiseSettings : null);
        height.noiseSettings.normalizeMode = Noise.NormalizeMode.Global;
        height.noiseSettings.scale = Mathf.Max(1f, parameters[MapParam.NoiseScale]);
        height.noiseSettings.octaves = Mathf.Clamp(parameters.Int(MapParam.Octaves), 1, 10);
        height.noiseSettings.persistance = Mathf.Clamp01(parameters[MapParam.Persistence]);
        height.noiseSettings.lacunarity = Mathf.Max(1f, parameters[MapParam.Lacunarity]);
        height.noiseSettings.ridgedness = Mathf.Clamp01(parameters[MapParam.Ridgedness]);
        height.noiseSettings.warpStrength = Mathf.Max(0f, parameters[MapParam.WarpStrength]);
        height.noiseSettings.seed = recipe.seed;
        height.useFalloff = true;
        height.heightMultiplier = Mathf.Max(1f, parameters[MapParam.HeightMultiplier]);
        height.terraceSteps = Mathf.Max(0, parameters.Int(MapParam.TerraceSteps));
        height.terraceStrength = Mathf.Clamp01(parameters[MapParam.TerraceStrength]);

        AnimationCurve curve = climate != null && climate.heightCurve != null && climate.heightCurve.length > 0
            ? climate.heightCurve
            : baseHeight != null ? baseHeight.heightCurve : AnimationCurve.Linear(0f, 0f, 1f, 1f);
        height.heightCurve = new AnimationCurve(curve.keys);

        WorldSettings world = baseWorld != null ? Object.Instantiate(baseWorld) : ScriptableObject.CreateInstance<WorldSettings>();
        world.name = "Runtime World (" + recipe + ")";
        world.hideFlags = HideFlags.DontSave;
        world.editorSeed = recipe.seed;
        world.useFalloff = true;
        world.falloffStart = Mathf.Clamp(parameters[MapParam.FalloffStart], 0.05f, 0.95f);
        world.falloffEnd = Mathf.Max(world.falloffEnd, world.falloffStart + 0.05f);
        world.seaLevel = climate != null ? climate.LayoutSeaLevel(parameters) : parameters[MapParam.SeaLevel];

        LayoutSettings template = climate != null && climate.layout != null ? climate.layout : baseWorld != null ? baseWorld.layoutSettings : null;
        LayoutSettings layout = null;
        if (template != null)
        {
            layout = Object.Instantiate(template);
            layout.name = "Runtime Layout (" + recipe + ")";
            layout.hideFlags = HideFlags.DontSave;
            // Climates are tuned for a ReferenceGridSize world; smaller worlds get proportionally fewer, closer points of interest.
            float scale = Mathf.Min(1f, world.gridSize / (float)WorldSettings.ReferenceGridSize);
            int pois = parameters.Int(MapParam.PoiCount);
            layout.poiCount = scale < 1f ? Mathf.Max(Mathf.Min(pois, 4), Mathf.RoundToInt(pois * scale)) : Mathf.Max(2, pois);
            layout.minPoiSpacing *= scale;
            layout.edgeInset *= scale;
            layout.extraRoadLinks = Mathf.Max(0, parameters.Int(MapParam.ExtraRoadLinks));
            layout.roadCurveJitter = Mathf.Clamp(parameters[MapParam.RoadCurveJitter], 0f, 0.5f);
            layout.plotsPerPoi = Mathf.Max(0, parameters.Int(MapParam.PlotsPerPoi));
        }
        world.layoutSettings = layout;

        if (climate != null && climate.structures != null)
        {
            world.structureSettings = climate.structures;
        }

        float waterLevel = climate == null || climate.waterStyle != WaterStyle.None
            ? parameters[MapParam.SeaLevel]
            : float.NegativeInfinity;

        return new ResolvedMap(climate, recipe, parameters, height, world, layout, waterLevel);
    }

    static NoiseSettings CopyNoise(NoiseSettings source)
    {
        NoiseSettings copy = new NoiseSettings();
        if (source != null)
        {
            copy.normalizeMode = source.normalizeMode;
            copy.scale = source.scale;
            copy.octaves = source.octaves;
            copy.persistance = source.persistance;
            copy.lacunarity = source.lacunarity;
            copy.ridgedness = source.ridgedness;
            copy.warpStrength = source.warpStrength;
            copy.warpScale = source.warpScale;
            copy.seed = source.seed;
            copy.offset = source.offset;
        }
        return copy;
    }

    /// <summary>Destroys the runtime copies. The templates they came from are untouched.</summary>
    public void Release()
    {
        DestroyObject(HeightSettings);
        DestroyObject(LayoutSettings);
        DestroyObject(WorldSettings);
    }

    static void DestroyObject(Object target)
    {
        if (target == null)
        {
            return;
        }

        if (Application.isPlaying)
        {
            Object.Destroy(target);
        }
        else
        {
            Object.DestroyImmediate(target);
        }
    }
}
