using UnityEngine;

/// <summary>Flat water or ice sheet at the match's water level, extended past the grid so the horizon reads as water rather than a hard edge.</summary>
[DisallowMultipleComponent]
public class WaterSurface : MonoBehaviour, IWorldCompanion
{
    public TerrainGenerator terrainGenerator;
    [Tooltip("Used when the climate does not supply its own water material.")]
    public Material waterMaterial;

    [Tooltip("How far past the world edge the plane extends.")]
    public float margin = 400f;

    [Tooltip("Metres of water per texture repeat.")]
    public float textureLength = 20f;

    [Tooltip("Thickness of the walkable ice collider.")]
    public float iceThickness = 0.5f;

    public bool rebuildOnLayout = true;

    Transform container;
    Mesh mesh;

    void Awake()
    {
        if (terrainGenerator == null)
        {
            terrainGenerator = GeneratedObjects.FindGenerator();
        }
    }

    void OnEnable()
    {
        if (terrainGenerator != null && rebuildOnLayout)
        {
            terrainGenerator.OnLayoutBuilt += Build;
            terrainGenerator.OnCleared += Clear;
        }
    }

    void OnDisable()
    {
        if (terrainGenerator != null)
        {
            terrainGenerator.OnLayoutBuilt -= Build;
            terrainGenerator.OnCleared -= Clear;
        }
    }

    void OnDestroy()
    {
        Clear();
    }

    void Start()
    {
        if (terrainGenerator != null && terrainGenerator.Layout != null)
        {
            Build();
        }
    }

    public void RebuildForWorld()
    {
        Build();
    }

    public void ClearForWorld()
    {
        Clear();
    }

    public void Build()
    {
        Clear();

        if (terrainGenerator == null || terrainGenerator.ActiveWorldSettings == null || terrainGenerator.MeshWorldSize <= 0f)
        {
            return;
        }

        ClimateProfile climate = terrainGenerator.ActiveClimate;
        WaterStyle style = climate != null ? climate.waterStyle : WaterStyle.Water;
        float level = terrainGenerator.WaterLevel;

        if (style == WaterStyle.None || float.IsInfinity(level))
        {
            return;
        }

        bool renders = terrainGenerator.buildProfile == WorldBuildProfile.Full;
        bool ice = style == WaterStyle.Ice;

        // Plain water is purely visual, so a server has nothing to build.
        if (!renders && !ice)
        {
            return;
        }

        Rect world = terrainGenerator.WorldRect;
        Rect rect = Rect.MinMaxRect(world.xMin - margin, world.yMin - margin, world.xMax + margin, world.yMax + margin);

        GameObject host = new GameObject(ice ? "Ice" : "Water");
        host.transform.SetParent(transform, false);
        container = host.transform;

        if (renders)
        {
            float repeat = Mathf.Max(1f, textureLength);
            mesh = new Mesh { name = host.name };
            mesh.vertices = new[]
            {
                new Vector3(rect.xMin, level, rect.yMin),
                new Vector3(rect.xMin, level, rect.yMax),
                new Vector3(rect.xMax, level, rect.yMax),
                new Vector3(rect.xMax, level, rect.yMin)
            };
            mesh.uv = new[]
            {
                new Vector2(0f, 0f),
                new Vector2(0f, rect.height / repeat),
                new Vector2(rect.width / repeat, rect.height / repeat),
                new Vector2(rect.width / repeat, 0f)
            };
            mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();

            host.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer renderer = host.AddComponent<MeshRenderer>();
            Material material = climate != null && climate.waterMaterial != null ? climate.waterMaterial : waterMaterial;
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ice ? UnityEngine.Rendering.ShadowCastingMode.Off : UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = ice;
        }

        if (ice)
        {
            host.layer = terrainGenerator.terrainLayer;
            BoxCollider box = host.AddComponent<BoxCollider>();
            box.center = new Vector3(world.center.x, level - iceThickness * 0.5f, world.center.y);
            box.size = new Vector3(world.width, iceThickness, world.height);
        }

        GeneratedObjects.MarkTree(host);
    }

    public void Clear()
    {
        if (container != null)
        {
            GeneratedObjects.Destroy(container.gameObject);
            container = null;
        }

        if (mesh != null)
        {
            GeneratedObjects.Destroy(mesh);
            mesh = null;
        }
    }
}
