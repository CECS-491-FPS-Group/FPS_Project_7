using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Builds a bounded grid of terrain chunks from a single seed, or from a climate recipe chosen per match.</summary>
public class TerrainGenerator : MonoBehaviour
{
    [Tooltip("Template world settings. Matches generated from a climate use a runtime copy with that match's values applied.")]
    public WorldSettings worldSettings;
    public MeshSettings meshSettings;
    [Tooltip("Template height settings. Matches generated from a climate use a runtime copy with that match's values applied.")]
    public HeightMapSettings heightMapSettings;
    [Tooltip("Legacy height-banded textures, used only when no climate is set.")]
    public TextureData textureSettings;

    [Header("Climate")]
    [Tooltip("Climate used by Generate() and the Random Seed button. Leave empty to use the settings assets above directly.")]
    public ClimateProfile climate;

    [Tooltip("Which entry of detailLevels is used to build MeshColliders. 0 = full detail collider.")]
    public int colliderLODIndex;
    public LODInfo[] detailLevels;

    [Tooltip("Layer assigned to every generated chunk. Must be included in the character controller GroundLayers mask.")]
    public int terrainLayer;

    [Tooltip("Transform used to pick LOD levels. May be assigned at runtime via SetViewer().")]
    public Transform viewer;
    [Tooltip("Template terrain material. A runtime copy is used so play mode never edits the asset.")]
    public Material mapMaterial;

    [Tooltip("ServerOnly skips renderers, materials and non-collider LOD meshes.")]
    public WorldBuildProfile buildProfile = WorldBuildProfile.Full;

    public bool generateOnStart = true;

    const float viewerMoveThresholdForLODUpdate = 25f;
    const float sqrViewerMoveThresholdForLODUpdate = viewerMoveThresholdForLODUpdate * viewerMoveThresholdForLODUpdate;

    readonly Dictionary<Vector2, TerrainChunk> chunks = new Dictionary<Vector2, TerrainChunk>();
    readonly List<TerrainChunk> chunkList = new List<TerrainChunk>();

    Vector2 viewerPositionOld;
    int readyChunkCount;
    bool generating;
    bool forceSynchronous;
    Material runtimeMaterial;

    public event Action<float> OnGenerationProgress;
    /// <summary>Raised after the climate and parameters are resolved and before the layout is built.</summary>
    public event Action<ResolvedMap> OnMapResolved;
    public event Action OnLayoutBuilt;
    /// <summary>Raised once per chunk when its heightmap exists, before its meshes. Vegetation hooks in here.</summary>
    public event Action<TerrainChunk> OnChunkHeightMapReady;
    public event Action OnWorldGenerationComplete;
    /// <summary>Raised when the current world is cleared, so companions can drop what they built for it.</summary>
    public event Action OnCleared;

    public bool IsGenerated { get; private set; }
    public int Seed { get; private set; }
    public WorldLayout Layout { get; private set; }

    public string LayoutSignature
    {
        get
        {
            if (Layout == null) return "none";
            uint hash = 2166136261;
            foreach (Vector3 point in Layout.Roads.Points)
                foreach (float value in new[] { point.x, point.y, point.z })
                    foreach (byte b in BitConverter.GetBytes(value)) hash = unchecked((hash ^ b) * 16777619);
            return $"{hash:x8}/poi={Layout.PointsOfInterest.Length}/plots={Layout.Plots.Length}/bridges={Layout.Bridges.Length}";
        }
    }

    /// <summary>Climate, parameters and runtime settings of the current match. Null when generating from the settings assets directly.</summary>
    public ResolvedMap CurrentMap { get; private set; }

    public MapRecipe CurrentRecipe
    {
        get { return CurrentMap != null ? CurrentMap.Recipe : new MapRecipe(null, Seed, null); }
    }

    /// <summary>World settings in effect for the current match.</summary>
    public WorldSettings ActiveWorldSettings
    {
        get { return CurrentMap != null ? CurrentMap.WorldSettings : worldSettings; }
    }

    /// <summary>Height settings in effect for the current match.</summary>
    public HeightMapSettings ActiveHeightSettings
    {
        get { return CurrentMap != null ? CurrentMap.HeightSettings : heightMapSettings; }
    }

    public ClimateProfile ActiveClimate
    {
        get { return CurrentMap != null ? CurrentMap.Climate : null; }
    }

    public IReadOnlyList<TerrainChunk> Chunks
    {
        get { return chunkList; }
    }

    public Material RuntimeMaterial
    {
        get { return runtimeMaterial; }
    }

    public float MeshWorldSize
    {
        get { return meshSettings != null ? meshSettings.meshWorldSize : 0f; }
    }

    /// <summary>Height the layout treats as water. Climates without water report a value far below the terrain.</summary>
    public float SeaLevel
    {
        get { return ActiveWorldSettings != null ? ActiveWorldSettings.seaLevel : float.NegativeInfinity; }
    }

    /// <summary>Height of the visible water or ice surface, or negative infinity when there is none.</summary>
    public float WaterLevel
    {
        get
        {
            if (CurrentMap != null)
            {
                return CurrentMap.WaterLevel;
            }
            return worldSettings != null ? worldSettings.seaLevel : float.NegativeInfinity;
        }
    }

    public float WorldSize
    {
        get { return ActiveWorldSettings != null ? ActiveWorldSettings.WorldSize(MeshWorldSize) : 0f; }
    }

    public Rect WorldRect
    {
        get { return ActiveWorldSettings != null ? ActiveWorldSettings.WorldRect(MeshWorldSize) : new Rect(); }
    }

    public float GenerationProgress
    {
        get
        {
            int total = ExpectedChunkCount;
            return total == 0 ? 0f : readyChunkCount / (float)total;
        }
    }

    int ExpectedChunkCount
    {
        get { return ActiveWorldSettings != null ? ActiveWorldSettings.ChunkCount : 0; }
    }

    bool RendersTerrain
    {
        get { return buildProfile == WorldBuildProfile.Full; }
    }

    void OnValidate()
    {
        if (detailLevels != null && detailLevels.Length > 0)
        {
            colliderLODIndex = Mathf.Clamp(colliderLODIndex, 0, detailLevels.Length - 1);
        }
    }

    void Start()
    {
        if (generateOnStart)
        {
            Generate();
        }
    }

    void OnDestroy()
    {
        Clear();
        if (runtimeMaterial != null)
        {
            DestroyObject(runtimeMaterial);
            runtimeMaterial = null;
        }
    }

    public void Generate()
    {
        Generate(worldSettings != null ? worldSettings.editorSeed : 0);
    }

    /// <summary>Uses the climate field when set, with parameters sampled from the seed; otherwise the settings assets directly.</summary>
    public void Generate(int seed)
    {
        if (climate != null)
        {
            Generate(new MapRecipe(climate.id, seed, null));
            return;
        }

        GenerateInternal(null, new MapRecipe(null, seed, null));
    }

    /// <summary>Builds exactly the map described by the recipe. This is the entry point for matches.</summary>
    public void Generate(MapRecipe recipe)
    {
        ClimateProfile profile = ResolveClimate(recipe.climateId);
        if (profile == null)
        {
            Debug.LogError("[TerrainGenerator] Unknown climate '" + recipe.climateId + "'. Add it to the ClimateCatalog in a Resources folder.", this);
            return;
        }

        if (recipe.generatorVersion != 0 && recipe.generatorVersion != MapRecipe.CurrentGeneratorVersion)
        {
            Debug.LogWarning("[TerrainGenerator] Recipe was made by generator version " + recipe.generatorVersion +
                " but this build is version " + MapRecipe.CurrentGeneratorVersion + ". Clients may not see the same map as the server.", this);
        }

        GenerateInternal(profile, recipe);
    }

    /// <summary>Generates on the calling thread and returns with the world complete. Used by editor tools and the rating scene outside play mode.</summary>
    public void GenerateImmediate(MapRecipe recipe)
    {
        forceSynchronous = true;
        try
        {
            if (string.IsNullOrEmpty(recipe.climateId))
            {
                GenerateInternal(null, recipe);
            }
            else
            {
                Generate(recipe);
            }
        }
        finally
        {
            forceSynchronous = false;
        }
    }

    ClimateProfile ResolveClimate(string id)
    {
        if (climate != null && string.Equals(climate.id, id, StringComparison.OrdinalIgnoreCase))
        {
            return climate;
        }

        ClimateCatalog catalog = ClimateCatalog.Load();
        return catalog != null ? catalog.Find(id) : null;
    }

    void GenerateInternal(ClimateProfile profile, MapRecipe recipe)
    {
        Clear();

        if (profile != null)
        {
            CurrentMap = ResolvedMap.Create(profile, recipe, worldSettings, heightMapSettings);
        }

        if (!ValidateSettings())
        {
            ReleaseCurrentMap();
            return;
        }

        int seed = recipe.seed;
        Seed = seed;

        if (CurrentMap != null && OnMapResolved != null)
        {
            OnMapResolved(CurrentMap);
        }

        Layout = BuildLayout(seed);
        generating = true;

        WarnIfRuntimeCompanionsMissing();

        if (OnLayoutBuilt != null)
        {
            OnLayoutBuilt();
        }
        IsGenerated = false;
        readyChunkCount = 0;

        if (RendersTerrain)
        {
            ApplySurfaces();
        }

        WorldSettings world = ActiveWorldSettings;
        TerrainChunkConfig config = new TerrainChunkConfig
        {
            heightMapSettings = ActiveHeightSettings,
            meshSettings = meshSettings,
            worldSettings = world,
            detailLevels = detailLevels,
            colliderLODIndex = colliderLODIndex,
            parent = transform,
            material = runtimeMaterial,
            layer = terrainLayer,
            buildProfile = buildProfile,
            seed = seed,
            layout = Layout,
            hideFlags = Application.isPlaying ? HideFlags.None : HideFlags.DontSave
        };

        int min = world.ChunkCoordMin;
        int max = world.ChunkCoordMax;

        for (int y = min; y <= max; y++)
        {
            for (int x = min; x <= max; x++)
            {
                Vector2 coord = new Vector2(x, y);
                TerrainChunk chunk = new TerrainChunk(coord, config, viewer);
                chunk.onHeightMapReady += HandleChunkHeightMapReady;
                chunk.onReady += OnChunkReady;
                chunks.Add(coord, chunk);
                chunkList.Add(chunk);
            }
        }

        bool previous = GenerationScheduler.RunSynchronously;
        GenerationScheduler.RunSynchronously = previous || forceSynchronous || !Application.isPlaying;
        try
        {
            for (int i = 0; i < chunkList.Count; i++)
            {
                chunkList[i].Load();
            }
        }
        finally
        {
            GenerationScheduler.RunSynchronously = previous;
        }

        if (!Application.isPlaying)
        {
            NotifyCompanions(true);
        }
    }

    void ApplySurfaces()
    {
        if (runtimeMaterial == null && mapMaterial != null)
        {
            runtimeMaterial = new Material(mapMaterial)
            {
                name = mapMaterial.name + " (Runtime)",
                hideFlags = HideFlags.DontSave
            };
        }

        if (runtimeMaterial == null)
        {
            return;
        }

        HeightMapSettings height = ActiveHeightSettings;
        ClimateProfile active = ActiveClimate;

        if (active != null && active.surface != null)
        {
            float water = CurrentMap.HasWater ? CurrentMap.WaterLevel : -1000f;
            active.surface.ApplyToMaterial(runtimeMaterial, height.minHeight, height.maxHeight, water);
        }
        else if (textureSettings != null)
        {
            textureSettings.ApplyGlobal(runtimeMaterial, height.minHeight, height.maxHeight, WaterLevel);
        }
    }

    /// <summary>Bridge spans are uncarved on purpose, so without a spawner or deck builder they are gaps over water.</summary>
    void WarnIfRuntimeCompanionsMissing()
    {
        if (Layout == null || Layout.Bridges.Length == 0)
        {
            return;
        }

        bool spawner = GetComponent<StructureSpawner>() != null;
        bool decks = GetComponent<RoadMeshBuilder>() != null;
        if (spawner || decks)
        {
            return;
        }

        Debug.LogError(string.Format(
            "[TerrainGenerator] Layout has {0} bridge span(s) but no StructureSpawner or RoadMeshBuilder on '{1}', so nothing will be built over the water. Run Tools > Map > Set Up Player In Scene, then save the scene.",
            Layout.Bridges.Length, name), this);
    }

    WorldLayout BuildLayout(int seed)
    {
        WorldSettings world = ActiveWorldSettings;
        if (world.layoutSettings == null)
        {
            return null;
        }

        return WorldLayout.Build(seed, world.WorldRect(MeshWorldSize), CreateHeightField(seed), world.layoutSettings, world.seaLevel);
    }

    /// <summary>Unmodified terrain height for the current match at any world position, before roads and pads are carved.</summary>
    public TerrainHeightField CreateHeightField(int seed)
    {
        WorldFalloff falloff = WorldFalloff.From(ActiveWorldSettings, MeshWorldSize);
        return new TerrainHeightField(ActiveHeightSettings, falloff, seed, meshSettings.meshScale);
    }

    public void Clear()
    {
        bool hadWorld = chunkList.Count > 0 || Layout != null;

        for (int i = 0; i < chunkList.Count; i++)
        {
            chunkList[i].Destroy();
        }

        chunks.Clear();
        chunkList.Clear();
        readyChunkCount = 0;
        generating = false;
        IsGenerated = false;
        Layout = null;

        if (hadWorld && OnCleared != null)
        {
            OnCleared();
        }

        if (hadWorld && !Application.isPlaying)
        {
            NotifyCompanions(false);
        }

        ReleaseCurrentMap();
    }

    void ReleaseCurrentMap()
    {
        if (CurrentMap != null)
        {
            CurrentMap.Release();
            CurrentMap = null;
        }
    }

    bool ValidateSettings()
    {
        WorldSettings world = ActiveWorldSettings;
        HeightMapSettings height = ActiveHeightSettings;

        if (world == null || meshSettings == null || height == null)
        {
            Debug.LogError("[TerrainGenerator] worldSettings, meshSettings and heightMapSettings are all required.", this);
            return false;
        }

        if (detailLevels == null || detailLevels.Length == 0)
        {
            Debug.LogError("[TerrainGenerator] detailLevels is empty - no terrain can be generated.", this);
            return false;
        }

        bool hasSurface = (ActiveClimate != null && ActiveClimate.surface != null) || textureSettings != null;
        if (RendersTerrain && (mapMaterial == null || !hasSurface))
        {
            Debug.LogError("[TerrainGenerator] mapMaterial and a climate surface set (or legacy textureSettings) are required unless buildProfile is ServerOnly.", this);
            return false;
        }

        if (world.layoutSettings != null && height.noiseSettings.normalizeMode != Noise.NormalizeMode.Global)
        {
            Debug.LogError("[TerrainGenerator] Roads require normalizeMode Global. Local normalises each chunk against its own range, so the layout's graded road heights will not match the terrain the chunks actually build.", this);
            return false;
        }

        colliderLODIndex = Mathf.Clamp(colliderLODIndex, 0, detailLevels.Length - 1);
        return true;
    }

    void HandleChunkHeightMapReady(TerrainChunk chunk)
    {
        if (OnChunkHeightMapReady != null)
        {
            OnChunkHeightMapReady(chunk);
        }
    }

    void OnChunkReady(TerrainChunk chunk)
    {
        readyChunkCount++;

        if (OnGenerationProgress != null)
        {
            OnGenerationProgress(GenerationProgress);
        }

        if (!generating || readyChunkCount < ExpectedChunkCount)
        {
            return;
        }

        generating = false;
        Physics.SyncTransforms();
        IsGenerated = true;
        Debug.Log($"[Terrain] ready seed={Seed} climate={CurrentRecipe.climateId} profile={buildProfile} layout={LayoutSignature} " +
            $"buildings={GetComponent<StructureSpawner>()?.BuildingCount ?? 0} " +
            $"bridgeVertices={GetComponent<RoadMeshBuilder>()?.BridgeVertexCount ?? 0} seaLevel={SeaLevel}.", this);

        if (OnWorldGenerationComplete != null)
        {
            OnWorldGenerationComplete();
        }
    }

    public void SetViewer(Transform newViewer)
    {
        viewer = newViewer;

        for (int i = 0; i < chunkList.Count; i++)
        {
            chunkList[i].SetViewer(newViewer);
        }

        if (viewer != null)
        {
            viewerPositionOld = new Vector2(viewer.position.x, viewer.position.z);
            UpdateLevelsOfDetail();
        }
    }

    public bool IsColliderReadyAt(Vector3 worldPosition)
    {
        TerrainChunk chunk;
        return TryGetChunkAt(worldPosition, out chunk) && chunk.HasCollider;
    }

    /// <summary>Highest dry surface at a position, including bridge decks and roofs, for server-side placement.</summary>
    public bool TryGetDrySurface(Vector3 worldPosition, out RaycastHit surface)
    {
        surface = default;
        if (!IsGenerated || !IsColliderReadyAt(worldPosition)) return false;
        Collider[] colliders = GetComponentsInChildren<Collider>();
        float high = float.NegativeInfinity, low = float.PositiveInfinity;
        foreach (Collider collider in colliders)
        {
            if (!collider.enabled || collider.isTrigger || !collider.gameObject.activeInHierarchy) continue;
            high = Mathf.Max(high, collider.bounds.max.y);
            low = Mathf.Min(low, collider.bounds.min.y);
        }
        if (float.IsInfinity(high) || float.IsInfinity(low)) return false;
        Ray ray = new Ray(new Vector3(worldPosition.x, high + 1f, worldPosition.z), Vector3.down);
        float nearest = float.PositiveInfinity;
        VegetationSpawner vegetation = GetComponent<VegetationSpawner>();
        foreach (Collider collider in colliders)
        {
            if (!collider.enabled || collider.isTrigger || !collider.gameObject.activeInHierarchy) continue;
            if (vegetation != null && vegetation.IsUnwalkable(collider)) continue;
            if (collider.Raycast(ray, out RaycastHit hit, high - low + 2f) && hit.distance < nearest)
            {
                surface = hit;
                nearest = hit.distance;
            }
        }
        return !float.IsInfinity(nearest) && surface.point.y > SeaLevel + 0.05f;
    }

    public bool TryGetChunkAt(Vector3 worldPosition, out TerrainChunk chunk)
    {
        chunk = null;
        float size = MeshWorldSize;
        if (size <= 0f)
        {
            return false;
        }

        Vector2 coord = new Vector2(
            Mathf.RoundToInt(worldPosition.x / size),
            Mathf.RoundToInt(worldPosition.z / size));

        return chunks.TryGetValue(coord, out chunk);
    }

    /// <summary>Terrain height at a world position, sampled from the heightmap rather than physics.</summary>
    public bool TrySampleHeight(Vector3 worldPosition, out float height)
    {
        height = 0f;

        TerrainChunk chunk;
        if (!TryGetChunkAt(worldPosition, out chunk) || chunk.Heights.values == null)
        {
            return false;
        }

        height = chunk.Sampler.SampleHeight(new Vector2(worldPosition.x, worldPosition.z));
        return true;
    }

    void Update()
    {
        if (!RendersTerrain || viewer == null || chunkList.Count == 0)
        {
            return;
        }

        Vector2 viewerPosition = new Vector2(viewer.position.x, viewer.position.z);
        if ((viewerPositionOld - viewerPosition).sqrMagnitude <= sqrViewerMoveThresholdForLODUpdate)
        {
            return;
        }

        viewerPositionOld = viewerPosition;
        UpdateLevelsOfDetail();
    }

    void UpdateLevelsOfDetail()
    {
        for (int i = 0; i < chunkList.Count; i++)
        {
            chunkList[i].UpdateLevelOfDetail();
        }
    }

    /// <summary>Edit-mode stand-in for the play-mode events, which have no listeners because OnEnable does not run outside play mode.</summary>
    void NotifyCompanions(bool rebuild)
    {
        MonoBehaviour[] behaviours = GetComponents<MonoBehaviour>();
        for (int i = 0; i < behaviours.Length; i++)
        {
            IWorldCompanion companion = behaviours[i] as IWorldCompanion;
            if (companion == null || !behaviours[i].enabled)
            {
                continue;
            }

            if (rebuild)
            {
                companion.RebuildForWorld();
            }
            else
            {
                companion.ClearForWorld();
            }
        }
    }

    static void DestroyObject(UnityEngine.Object target)
    {
        if (Application.isPlaying)
        {
            Destroy(target);
        }
        else
        {
            DestroyImmediate(target);
        }
    }
}

[Serializable]
public struct LODInfo
{
    [Range(0, MeshSettings.numSupportedLODs - 1)]
    public int lod;
    public float visibleDstThreshold;

    public float sqrVisibleDstThreshold
    {
        get { return visibleDstThreshold * visibleDstThreshold; }
    }
}
