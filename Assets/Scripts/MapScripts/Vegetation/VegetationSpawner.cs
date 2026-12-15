using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Scatters the climate's trees, bushes and rocks over the generated terrain and draws them with GPU instancing. Placement runs per chunk on worker threads and is identical on every machine; colliders are built everywhere, renderers only on clients.</summary>
[ExecuteAlways]
[DisallowMultipleComponent]
public class VegetationSpawner : MonoBehaviour, IWorldCompanion
{
    public TerrainGenerator terrainGenerator;

    [Tooltip("Material using Custom/Grass. Leave empty to skip grass.")]
    public Material grassMaterial;

    [Tooltip("Draw vegetation in the Scene view cameras as well as game cameras.")]
    public bool drawInSceneView = true;

    [Tooltip("Instances only cast shadows up to this many metres from the camera.")]
    public float shadowDistance = 70f;

    [Tooltip("Rebucket instances when the camera moves this far, in metres.")]
    public float rebucketDistance = 1.5f;

    sealed class PrototypeStore
    {
        public readonly List<VegetationInstance> Instances = new List<VegetationInstance>();
        public readonly List<Matrix4x4> Matrices = new List<Matrix4x4>();
        public readonly List<Vector4> Spheres = new List<Vector4>();
    }

    sealed class CameraBuckets
    {
        public Vector3 Position;
        public Quaternion Rotation;
        public int InstanceVersion = -1;
        public List<Matrix4x4>[][][] Lists;
    }

    VegetationSet set;
    MapParameters parameters;
    VegetationPrototypeRuntime[] runtimes = new VegetationPrototypeRuntime[0];
    VegetationRule[] rules = new VegetationRule[0];
    PrototypeStore[] stores = new PrototypeStore[0];
    readonly Dictionary<Vector2, GameObject> colliderRoots = new Dictionary<Vector2, GameObject>();
    readonly HashSet<Collider> unwalkable = new HashSet<Collider>();
    readonly Dictionary<Camera, CameraBuckets> buckets = new Dictionary<Camera, CameraBuckets>();
    readonly List<Matrix4x4> scratch = new List<Matrix4x4>(1024);
    readonly Plane[] frustum = new Plane[6];
    Transform container;
    GrassField grass;
    int token;
    int instanceVersion;
    int pendingChunks;
    bool subscribed;

    public event Action OnVegetationComplete;

    public bool IsComplete
    {
        get { return pendingChunks == 0; }
    }

    public VegetationSet ActiveSet
    {
        get { return set; }
    }

    /// <summary>Trees and other vegetation that players cannot stand on.</summary>
    public bool IsUnwalkable(Collider collider)
    {
        return unwalkable.Contains(collider);
    }

    public int CountOf(VegetationKind kind)
    {
        int total = 0;
        for (int i = 0; i < runtimes.Length && i < stores.Length; i++)
        {
            if (runtimes[i].Source.kind == kind)
            {
                total += stores[i].Instances.Count;
            }
        }
        return total;
    }

    public int TotalInstances
    {
        get
        {
            int total = 0;
            for (int i = 0; i < stores.Length; i++)
            {
                total += stores[i].Instances.Count;
            }
            return total;
        }
    }

    public GrassField Grass
    {
        get { return grass; }
    }

    /// <summary>The placed instance of a kind (optionally a named prototype) closest to a point. Used by tools that frame vegetation for screenshots.</summary>
    public bool TryFindNearest(VegetationKind kind, string prototypeName, Vector3 point, out VegetationInstance found)
    {
        found = default(VegetationInstance);
        float best = float.MaxValue;
        for (int i = 0; i < runtimes.Length && i < stores.Length; i++)
        {
            VegetationPrototype source = runtimes[i].Source;
            if (source.kind != kind || !string.IsNullOrEmpty(prototypeName) && source.name != prototypeName)
            {
                continue;
            }
            foreach (VegetationInstance instance in stores[i].Instances)
            {
                float distance = (instance.Position - point).sqrMagnitude;
                if (distance < best)
                {
                    best = distance;
                    found = instance;
                }
            }
        }
        return best < float.MaxValue;
    }

    /// <summary>Names of the prototypes in the active set, in draw order.</summary>
    public string[] PrototypeNames()
    {
        string[] names = new string[runtimes.Length];
        for (int i = 0; i < runtimes.Length; i++)
        {
            names[i] = runtimes[i].Source.kind + ":" + runtimes[i].Source.name;
        }
        return names;
    }

    void Awake()
    {
        if (terrainGenerator == null)
        {
            terrainGenerator = GetComponent<TerrainGenerator>();
        }
    }

    void OnEnable()
    {
        if (terrainGenerator == null)
        {
            terrainGenerator = GetComponent<TerrainGenerator>();
        }

        RenderPipelineManager.beginCameraRendering += Draw;
        VegetationQuality.Changed += OnQualityChanged;

        if (Application.isPlaying && terrainGenerator != null && !subscribed)
        {
            terrainGenerator.OnMapResolved += Prepare;
            terrainGenerator.OnChunkHeightMapReady += ScheduleChunk;
            terrainGenerator.OnCleared += Clear;
            subscribed = true;
        }
    }

    void OnDisable()
    {
        RenderPipelineManager.beginCameraRendering -= Draw;
        VegetationQuality.Changed -= OnQualityChanged;

        if (subscribed && terrainGenerator != null)
        {
            terrainGenerator.OnMapResolved -= Prepare;
            terrainGenerator.OnChunkHeightMapReady -= ScheduleChunk;
            terrainGenerator.OnCleared -= Clear;
        }
        subscribed = false;
    }

    void OnDestroy()
    {
        Clear();
    }

    public void RebuildForWorld()
    {
        if (terrainGenerator == null || terrainGenerator.CurrentMap == null)
        {
            Clear();
            return;
        }

        Prepare(terrainGenerator.CurrentMap);

        bool previous = GenerationScheduler.RunSynchronously;
        GenerationScheduler.RunSynchronously = true;
        try
        {
            IReadOnlyList<TerrainChunk> chunks = terrainGenerator.Chunks;
            for (int i = 0; i < chunks.Count; i++)
            {
                if (chunks[i].Heights.values != null)
                {
                    ScheduleChunk(chunks[i]);
                }
            }
        }
        finally
        {
            GenerationScheduler.RunSynchronously = previous;
        }
    }

    public void ClearForWorld()
    {
        Clear();
    }

    void Prepare(ResolvedMap map)
    {
        Clear();

        if (map == null || map.Climate == null || map.Climate.vegetation == null)
        {
            return;
        }

        set = map.Climate.vegetation;
        parameters = map.Parameters;

        float distanceScale = VegetationQuality.TreeDistanceScale;
        VegetationPrototype[] prototypes = set.prototypes ?? new VegetationPrototype[0];

        List<VegetationPrototypeRuntime> runtimeList = new List<VegetationPrototypeRuntime>();
        List<VegetationRule> ruleList = new List<VegetationRule>();
        for (int i = 0; i < prototypes.Length; i++)
        {
            VegetationPrototype prototype = prototypes[i];
            if (prototype == null || (prototype.prefab == null && prototype.proceduralTree == null) || prototype.kind == VegetationKind.Detail && !Renders)
            {
                continue;
            }

            VegetationPrototypeRuntime runtime = VegetationPrototypeRuntime.Create(prototype, distanceScale, map.Seed + i * 7919);
            if (!runtime.HasRenderData)
            {
                Debug.LogWarning("[VegetationSpawner] Prototype '" + prototype.name + "' has no mesh renderers and was skipped.", this);
                continue;
            }

            float multiplier = parameters[VegetationSet.DensityParam(prototype.kind)];
            runtimeList.Add(runtime);
            ruleList.Add(VegetationRule.From(prototype, multiplier, runtime.FootprintRadius, runtime.Variants.Length));
        }

        runtimes = runtimeList.ToArray();
        rules = ruleList.ToArray();
        stores = new PrototypeStore[runtimes.Length];
        for (int i = 0; i < stores.Length; i++)
        {
            stores[i] = new PrototypeStore();
        }

        GameObject host = new GameObject("Vegetation");
        host.transform.SetParent(transform, false);
        container = host.transform;
        GeneratedObjects.MarkTree(host);

        if (Renders && grassMaterial != null && set.grass != null && set.grass.enabled)
        {
            float grassDensity = parameters[MapParam.GrassDensity];
            grass = new GrassField(terrainGenerator, set.grass, grassMaterial, map.Seed, grassDensity, map.HasWater, map.WaterLevel);
        }
    }

    bool Renders
    {
        get { return terrainGenerator == null || terrainGenerator.buildProfile == WorldBuildProfile.Full; }
    }

    void ScheduleChunk(TerrainChunk chunk)
    {
        if (rules.Length == 0 || terrainGenerator == null)
        {
            return;
        }

        HeightMapSettings height = terrainGenerator.ActiveHeightSettings;
        ResolvedMap map = terrainGenerator.CurrentMap;

        VegetationPlacementInput input = new VegetationPlacementInput
        {
            Seed = terrainGenerator.Seed,
            ChunkCoord = chunk.coord,
            ChunkSize = terrainGenerator.MeshWorldSize,
            Sampler = chunk.Sampler,
            SurfaceMask = chunk.Heights.surfaceMask,
            Layout = terrainGenerator.Layout,
            WorldRect = terrainGenerator.WorldRect,
            MinHeight = height.minHeight,
            MaxHeight = height.maxHeight,
            HasWater = map != null && map.HasWater,
            WaterLevel = map != null ? map.WaterLevel : terrainGenerator.WaterLevel,
            Rules = rules
        };

        int jobToken = token;
        pendingChunks++;
        GenerationScheduler.Request(
            () => VegetationPlacement.Place(input),
            resultObject => Apply((VegetationPlacementResult)resultObject, jobToken));
    }

    void Apply(VegetationPlacementResult result, int jobToken)
    {
        if (jobToken != token)
        {
            return;
        }

        pendingChunks = Mathf.Max(0, pendingChunks - 1);

        GameObject colliderRoot = null;

        for (int p = 0; p < result.Instances.Length && p < stores.Length; p++)
        {
            List<VegetationInstance> placed = result.Instances[p];
            if (placed == null || placed.Count == 0)
            {
                continue;
            }

            VegetationPrototypeRuntime runtime = runtimes[p];
            PrototypeStore store = stores[p];

            for (int i = 0; i < placed.Count; i++)
            {
                VegetationInstance instance = placed[i];
                VegetationVariant variant = runtime.Variants[Mathf.Clamp(instance.Variant, 0, runtime.Variants.Length - 1)];
                Matrix4x4 matrix = instance.Matrix;
                Vector3 centre = matrix.MultiplyPoint3x4(variant.Bounds.center);
                float radius = variant.Bounds.extents.magnitude * instance.Scale;

                store.Instances.Add(instance);
                store.Matrices.Add(matrix);
                store.Spheres.Add(new Vector4(centre.x, centre.y, centre.z, radius));
            }

            if (runtime.Source.collider != VegetationCollider.None)
            {
                if (colliderRoot == null)
                {
                    colliderRoot = new GameObject("Vegetation " + result.ChunkCoord.x + "," + result.ChunkCoord.y);
                    colliderRoot.transform.SetParent(container, false);
                }
                BuildColliders(colliderRoot.transform, runtime, placed);
            }
        }

        if (colliderRoot != null)
        {
            colliderRoots[result.ChunkCoord] = colliderRoot;
            GeneratedObjects.MarkTree(colliderRoot);
        }

        instanceVersion++;

        if (pendingChunks == 0 && OnVegetationComplete != null)
        {
            OnVegetationComplete();
        }
    }

    void BuildColliders(Transform parent, VegetationPrototypeRuntime runtime, List<VegetationInstance> placed)
    {
        VegetationPrototype prototype = runtime.Source;
        int layer = prototype.walkable && terrainGenerator != null ? terrainGenerator.terrainLayer : 0;

        for (int i = 0; i < placed.Count; i++)
        {
            VegetationInstance instance = placed[i];
            VegetationVariant variant = runtime.Variants[Mathf.Clamp(instance.Variant, 0, runtime.Variants.Length - 1)];

            GameObject holder = new GameObject(prototype.name);
            holder.layer = layer;
            holder.isStatic = true;
            Transform t = holder.transform;
            t.SetParent(parent, false);
            t.SetPositionAndRotation(instance.Position, instance.Rotation);
            t.localScale = new Vector3(instance.Scale, instance.Scale, instance.Scale);

            switch (prototype.collider)
            {
                case VegetationCollider.Capsule:
                    CapsuleCollider capsule = holder.AddComponent<CapsuleCollider>();
                    capsule.radius = runtime.TrunkRadius;
                    capsule.height = Mathf.Max(runtime.Height, runtime.TrunkRadius * 2f);
                    capsule.center = new Vector3(0f, capsule.height * 0.5f, 0f);
                    Track(prototype, capsule);
                    break;

                case VegetationCollider.Box:
                    BoxCollider box = holder.AddComponent<BoxCollider>();
                    box.center = variant.Bounds.center;
                    box.size = variant.Bounds.size * 0.9f;
                    Track(prototype, box);
                    break;

                case VegetationCollider.ConvexMesh:
                    if (variant.ColliderMesh != null && variant.ColliderMesh.isReadable)
                    {
                        GameObject hull = new GameObject("Hull");
                        hull.layer = layer;
                        hull.isStatic = true;
                        hull.transform.SetParent(t, false);
                        Matrix4x4 local = variant.ColliderLocal;
                        hull.transform.localPosition = local.GetColumn(3);
                        hull.transform.localRotation = local.rotation;
                        hull.transform.localScale = local.lossyScale;
                        MeshCollider meshCollider = hull.AddComponent<MeshCollider>();
                        meshCollider.convex = true;
                        meshCollider.sharedMesh = variant.ColliderMesh;
                        Track(prototype, meshCollider);
                    }
                    else
                    {
                        BoxCollider fallback = holder.AddComponent<BoxCollider>();
                        fallback.center = variant.Bounds.center;
                        fallback.size = variant.Bounds.size * 0.85f;
                        Track(prototype, fallback);
                    }
                    break;
            }
        }
    }

    void Track(VegetationPrototype prototype, Collider collider)
    {
        if (!prototype.walkable)
        {
            unwalkable.Add(collider);
        }
    }

    public void Clear()
    {
        token++;
        for (int i = 0; i < runtimes.Length; i++)
        {
            runtimes[i].Dispose();
        }
        pendingChunks = 0;
        instanceVersion++;

        foreach (KeyValuePair<Vector2, GameObject> entry in colliderRoots)
        {
            GeneratedObjects.Destroy(entry.Value);
        }
        colliderRoots.Clear();
        unwalkable.Clear();

        if (container != null)
        {
            GeneratedObjects.Destroy(container.gameObject);
            container = null;
        }

        if (grass != null)
        {
            grass.Dispose();
            grass = null;
        }

        set = null;
        runtimes = new VegetationPrototypeRuntime[0];
        rules = new VegetationRule[0];
        stores = new PrototypeStore[0];
        buckets.Clear();
    }

    void OnQualityChanged()
    {
        if (grass != null)
        {
            grass.Invalidate();
        }
    }

    void Draw(ScriptableRenderContext context, Camera camera)
    {
        if (!Renders || camera == null)
        {
            return;
        }

        if (camera.cameraType == CameraType.Preview || camera.cameraType == CameraType.Reflection)
        {
            return;
        }

        if (camera.cameraType == CameraType.SceneView && !drawInSceneView)
        {
            return;
        }

        if (stores.Length > 0)
        {
            DrawInstances(camera);
        }

        if (grass != null)
        {
            grass.Draw(camera);
        }
    }

    void DrawInstances(Camera camera)
    {
        CameraBuckets cameraBuckets;
        if (!buckets.TryGetValue(camera, out cameraBuckets))
        {
            cameraBuckets = new CameraBuckets();
            buckets[camera] = cameraBuckets;
        }

        Transform cameraTransform = camera.transform;
        bool moved = (cameraTransform.position - cameraBuckets.Position).sqrMagnitude > rebucketDistance * rebucketDistance
            || Quaternion.Angle(cameraTransform.rotation, cameraBuckets.Rotation) > 2f;

        if (moved || cameraBuckets.InstanceVersion != instanceVersion || cameraBuckets.Lists == null)
        {
            Rebucket(camera, cameraBuckets);
        }

        Bounds worldBounds = WorldBounds();
        int layer = gameObject.layer;

        for (int p = 0; p < runtimes.Length; p++)
        {
            VegetationPrototypeRuntime runtime = runtimes[p];
            for (int v = 0; v < runtime.Variants.Length; v++)
            {
                VegetationVariant variant = runtime.Variants[v];
                for (int lod = 0; lod < variant.Lods.Length; lod++)
                {
                    List<Matrix4x4> matrices = cameraBuckets.Lists[p][v][lod];
                    if (matrices.Count == 0)
                    {
                        continue;
                    }

                    List<VegetationRenderPart> parts = variant.Lods[lod];
                    for (int k = 0; k < parts.Count; k++)
                    {
                        VegetationRenderPart part = parts[k];
                        RenderParams renderParams = new RenderParams(part.Material)
                        {
                            camera = camera,
                            layer = layer,
                            worldBounds = worldBounds,
                            receiveShadows = true,
                            shadowCastingMode = part.CastShadows && lod <= 1 ? ShadowCastingMode.On : ShadowCastingMode.Off
                        };

                        if (part.IdentityLocal)
                        {
                            Graphics.RenderMeshInstanced(renderParams, part.Mesh, part.SubMesh, matrices);
                        }
                        else
                        {
                            scratch.Clear();
                            for (int m = 0; m < matrices.Count; m++)
                            {
                                scratch.Add(matrices[m] * part.Local);
                            }
                            Graphics.RenderMeshInstanced(renderParams, part.Mesh, part.SubMesh, scratch);
                        }
                    }
                }
            }
        }
    }

    void Rebucket(Camera camera, CameraBuckets cameraBuckets)
    {
        if (cameraBuckets.Lists == null || cameraBuckets.Lists.Length != runtimes.Length)
        {
            cameraBuckets.Lists = new List<Matrix4x4>[runtimes.Length][][];
            for (int p = 0; p < runtimes.Length; p++)
            {
                VegetationVariant[] variants = runtimes[p].Variants;
                cameraBuckets.Lists[p] = new List<Matrix4x4>[variants.Length][];
                for (int v = 0; v < variants.Length; v++)
                {
                    cameraBuckets.Lists[p][v] = new List<Matrix4x4>[variants[v].Lods.Length];
                    for (int lod = 0; lod < variants[v].Lods.Length; lod++)
                    {
                        cameraBuckets.Lists[p][v][lod] = new List<Matrix4x4>(256);
                    }
                }
            }
        }

        Transform cameraTransform = camera.transform;
        Vector3 eye = cameraTransform.position;
        cameraBuckets.Position = eye;
        cameraBuckets.Rotation = cameraTransform.rotation;
        cameraBuckets.InstanceVersion = instanceVersion;

        GeometryUtility.CalculateFrustumPlanes(camera, frustum);

        for (int p = 0; p < runtimes.Length; p++)
        {
            VegetationPrototypeRuntime runtime = runtimes[p];
            PrototypeStore store = stores[p];
            List<Matrix4x4>[][] lists = cameraBuckets.Lists[p];

            for (int v = 0; v < lists.Length; v++)
            {
                for (int lod = 0; lod < lists[v].Length; lod++)
                {
                    lists[v][lod].Clear();
                }
            }

            int variantCount = runtime.Variants.Length;
            for (int i = 0; i < store.Instances.Count; i++)
            {
                Vector4 sphere = store.Spheres[i];
                Vector3 centre = new Vector3(sphere.x, sphere.y, sphere.z);
                float distance = Vector3.Distance(eye, centre);

                // Things just outside the view can still throw shadows into it, so the test is padded near the camera.
                float padding = distance < shadowDistance ? 12f : 0f;
                if (!InFrustum(centre, sphere.w + padding))
                {
                    continue;
                }

                VegetationInstance instance = store.Instances[i];
                int variantIndex = Mathf.Clamp(instance.Variant, 0, variantCount - 1);
                int lod = runtime.Variants[variantIndex].LodFor(Mathf.Max(0f, distance - sphere.w), instance.Scale);
                if (lod < 0)
                {
                    continue;
                }

                lists[variantIndex][lod].Add(store.Matrices[i]);
            }
        }
    }

    bool InFrustum(Vector3 centre, float radius)
    {
        for (int i = 0; i < 6; i++)
        {
            if (frustum[i].GetDistanceToPoint(centre) < -radius)
            {
                return false;
            }
        }
        return true;
    }

    Bounds WorldBounds()
    {
        if (terrainGenerator == null)
        {
            return new Bounds(Vector3.zero, Vector3.one * 4000f);
        }

        Rect rect = terrainGenerator.WorldRect;
        return new Bounds(new Vector3(rect.center.x, 0f, rect.center.y), new Vector3(rect.width + 200f, 2000f, rect.height + 200f));
    }
}
