using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Procedural grass clumps generated in small cells around the camera. Purely cosmetic: no colliders, and density follows each player's graphics setting.</summary>
public sealed class GrassField
{
    const float CellSize = 8f;
    const int MaxCellsPerFrame = 48;
    const int MaxInstancesPerCell = 640;

    sealed class Cell
    {
        public Matrix4x4[] Matrices;
        public Vector3 Centre;
        public int Stamp;
    }

    readonly TerrainGenerator generator;
    readonly GrassSettings settings;
    readonly Material material;
    readonly int seed;
    readonly float densityMultiplier;
    readonly bool hasWater;
    readonly float waterLevel;
    readonly Mesh clump;
    readonly Dictionary<long, Cell> cells = new Dictionary<long, Cell>();
    readonly List<Matrix4x4> visible = new List<Matrix4x4>(16384);
    readonly List<long> evict = new List<long>();
    readonly Plane[] frustum = new Plane[6];
    readonly Vector2 patchOffset;
    readonly List<int> roadBuffer = new List<int>(16);

    Vector3 lastEye = new Vector3(float.MaxValue, 0f, 0f);
    Quaternion lastRotation;
    int frame;
    bool dirty = true;

    static readonly int BaseColourId = Shader.PropertyToID("_BaseColour");
    static readonly int TipColourId = Shader.PropertyToID("_TipColour");
    static readonly int DryColourId = Shader.PropertyToID("_DryColour");
    static readonly int GrassParamsId = Shader.PropertyToID("_GrassParams");
    static readonly int WindId = Shader.PropertyToID("_Wind");

    public GrassField(TerrainGenerator generator, GrassSettings settings, Material template, int seed, float densityMultiplier, bool hasWater, float waterLevel)
    {
        this.generator = generator;
        this.settings = settings;
        this.seed = seed;
        this.densityMultiplier = Mathf.Max(0f, densityMultiplier);
        this.hasWater = hasWater;
        this.waterLevel = waterLevel;

        material = new Material(template) { name = template.name + " (Runtime)", enableInstancing = true, hideFlags = HideFlags.DontSave };
        material.SetColor(BaseColourId, settings.baseColour);
        material.SetColor(TipColourId, settings.tipColour);
        material.SetColor(DryColourId, settings.dryColour);

        ClimateProfile climate = generator.ActiveClimate;
        float wind = climate != null ? climate.atmosphere.windStrength : 0.6f;
        material.SetVector(WindId, new Vector4(wind, 1.3f, 0.12f, 0f));

        DeterministicRandom rng = new DeterministicRandom(DeterministicRandom.Hash((uint)seed, 0x47524153u, 0u, 0u));
        patchOffset = new Vector2(rng.NextInt(-50000, 50000), rng.NextInt(-50000, 50000));

        clump = BuildClumpMesh(seed);
    }

    public int VisibleInstances
    {
        get { return visible.Count; }
    }

    float DrawDistance
    {
        get { return settings.drawDistance * VegetationQuality.DetailDistanceScale; }
    }

    float Density
    {
        get { return settings.densityPerSquareMetre * densityMultiplier * VegetationQuality.DetailDensity; }
    }

    /// <summary>Drops every cell, for example after the density setting changed.</summary>
    public void Invalidate()
    {
        cells.Clear();
        dirty = true;
    }

    public void Dispose()
    {
        cells.Clear();
        visible.Clear();
        GeneratedObjects.Destroy(material);
        GeneratedObjects.Destroy(clump);
    }

    public void Draw(Camera camera)
    {
        if (Density <= 0.001f || generator == null || !generator.IsGenerated && generator.Chunks.Count == 0)
        {
            return;
        }

        Transform cameraTransform = camera.transform;
        Vector3 eye = cameraTransform.position;
        float distance = DrawDistance;

        frame++;
        bool moved = (eye - lastEye).sqrMagnitude > 1f || Quaternion.Angle(cameraTransform.rotation, lastRotation) > 3f;
        int created = EnsureCells(eye, distance);

        if (moved || created > 0 || dirty)
        {
            lastEye = eye;
            lastRotation = cameraTransform.rotation;
            dirty = false;
            Collect(camera, eye, distance);
        }

        if (visible.Count == 0)
        {
            return;
        }

        material.SetVector(GrassParamsId, new Vector4(distance * 0.7f, distance, settings.patchScale, settings.dryAmount));

        RenderParams renderParams = new RenderParams(material)
        {
            camera = camera,
            shadowCastingMode = ShadowCastingMode.Off,
            receiveShadows = true,
            worldBounds = new Bounds(eye, Vector3.one * (distance * 2f + 20f))
        };
        Graphics.RenderMeshInstanced(renderParams, clump, 0, visible);
    }

    int EnsureCells(Vector3 eye, float distance)
    {
        int radius = Mathf.CeilToInt(distance / CellSize);
        int centreX = Mathf.FloorToInt(eye.x / CellSize);
        int centreZ = Mathf.FloorToInt(eye.z / CellSize);
        float limit = (distance + CellSize) * (distance + CellSize);
        int created = 0;

        // Nearest cells first, so the area around the player fills in before the distance.
        for (int ring = 0; ring <= radius && created < MaxCellsPerFrame; ring++)
        {
            for (int z = -ring; z <= ring && created < MaxCellsPerFrame; z++)
            {
                for (int x = -ring; x <= ring && created < MaxCellsPerFrame; x++)
                {
                    if (Mathf.Abs(x) != ring && Mathf.Abs(z) != ring)
                    {
                        continue;
                    }

                    int cx = centreX + x;
                    int cz = centreZ + z;
                    float dx = (cx + 0.5f) * CellSize - eye.x;
                    float dz = (cz + 0.5f) * CellSize - eye.z;
                    if (dx * dx + dz * dz > limit)
                    {
                        continue;
                    }

                    long key = ((long)cx << 32) ^ (uint)cz;
                    Cell cell;
                    if (cells.TryGetValue(key, out cell))
                    {
                        cell.Stamp = frame;
                        continue;
                    }

                    cells[key] = BuildCell(cx, cz);
                    created++;
                }
            }
        }

        if ((frame & 31) == 0)
        {
            float evictLimit = (distance * 1.4f + CellSize) * (distance * 1.4f + CellSize);
            evict.Clear();
            foreach (KeyValuePair<long, Cell> entry in cells)
            {
                Vector3 offset = entry.Value.Centre - eye;
                if (offset.x * offset.x + offset.z * offset.z > evictLimit)
                {
                    evict.Add(entry.Key);
                }
            }
            for (int i = 0; i < evict.Count; i++)
            {
                cells.Remove(evict[i]);
            }
        }

        return created;
    }

    Cell BuildCell(int cx, int cz)
    {
        Cell cell = new Cell { Centre = new Vector3((cx + 0.5f) * CellSize, 0f, (cz + 0.5f) * CellSize), Stamp = frame };

        int target = Mathf.Min(MaxInstancesPerCell, Mathf.RoundToInt(Density * CellSize * CellSize));
        if (target <= 0)
        {
            cell.Matrices = new Matrix4x4[0];
            return cell;
        }

        HeightMapSettings heightSettings = generator.ActiveHeightSettings;
        float minHeight = heightSettings.minHeight;
        float span = Mathf.Max(0.01f, heightSettings.maxHeight - minHeight);
        Rect world = generator.WorldRect;
        WorldLayout layout = generator.Layout;
        RoadNetwork roads = layout != null ? layout.Roads : null;

        List<Matrix4x4> matrices = new List<Matrix4x4>(target);
        DeterministicRandom rng = new DeterministicRandom(DeterministicRandom.Hash((uint)seed, (uint)cx, (uint)cz, 0x47525353u));

        TerrainChunk chunk = null;
        float sumY = 0f;

        for (int i = 0; i < target; i++)
        {
            Vector2 p = new Vector2((cx + rng.NextFloat()) * CellSize, (cz + rng.NextFloat()) * CellSize);
            float yaw = rng.NextFloat() * 360f;
            float sizeRoll = rng.NextFloat();
            float keep = rng.NextFloat();

            if (!world.Contains(p))
            {
                continue;
            }

            float patch = Mathf.PerlinNoise(p.x / settings.patchScale + patchOffset.x, p.y / settings.patchScale + patchOffset.y);
            patch = Mathf.Clamp01((patch - 0.5f) / 0.2f * 0.5f + 0.5f);
            float patchMask = Mathf.Clamp01((patch - (1f - settings.patchCoverage)) * 6f + 0.5f);
            if (keep > patchMask)
            {
                continue;
            }

            Vector3 position3 = new Vector3(p.x, 0f, p.y);
            if (chunk == null || !chunk.Sampler.Contains(p))
            {
                if (!generator.TryGetChunkAt(position3, out chunk) || chunk.Heights.values == null)
                {
                    chunk = null;
                    continue;
                }
            }

            HeightMapSampler sampler = chunk.Sampler;
            float height = sampler.SampleHeight(p);
            if (hasWater && height < waterLevel + settings.minAboveWater)
            {
                continue;
            }

            float h01 = (height - minHeight) / span;
            if (h01 < settings.heightRange.x || h01 > settings.heightRange.y)
            {
                continue;
            }

            Vector3 normal = sampler.SampleNormal(p);
            if (Mathf.Acos(Mathf.Clamp01(normal.y)) * Mathf.Rad2Deg > settings.maxSlope)
            {
                continue;
            }

            float[,] mask = chunk.Heights.surfaceMask;
            if (mask != null)
            {
                Vector2 index = sampler.WorldToIndex(p);
                int ix = Mathf.Clamp(Mathf.RoundToInt(index.x), 0, mask.GetLength(0) - 1);
                int iy = Mathf.Clamp(Mathf.RoundToInt(index.y), 0, mask.GetLength(1) - 1);
                if (mask[ix, iy] > 0.05f)
                {
                    continue;
                }
            }

            if (roads != null && roads.SegmentCount > 0 && settings.roadClearance > 0f)
            {
                float clearance = roads.HalfWidth + settings.roadClearance;
                RoadSample road = roads.Sample(p, clearance, roadBuffer);
                if (road.Hit && road.Distance < clearance)
                {
                    continue;
                }
            }

            float bladeHeight = Mathf.Lerp(settings.bladeHeight.x, settings.bladeHeight.y, sizeRoll);
            // Cards keep the texture's aspect, so a taller tuft is also a wider one.
            float width = bladeHeight * Mathf.Lerp(1.1f, 1.5f, keep);
            Quaternion rotation = Quaternion.FromToRotation(Vector3.up, Vector3.Slerp(Vector3.up, normal, 0.5f)) * Quaternion.Euler(0f, yaw, 0f);
            matrices.Add(Matrix4x4.TRS(new Vector3(p.x, height - 0.06f, p.y), rotation, new Vector3(width, bladeHeight, width)));
            sumY += height;
        }

        cell.Matrices = matrices.ToArray();
        if (matrices.Count > 0)
        {
            cell.Centre.y = sumY / matrices.Count;
        }
        return cell;
    }

    void Collect(Camera camera, Vector3 eye, float distance)
    {
        visible.Clear();
        GeometryUtility.CalculateFrustumPlanes(camera, frustum);
        float limit = (distance + CellSize) * (distance + CellSize);
        float cellRadius = CellSize * 0.75f + 1f;

        foreach (KeyValuePair<long, Cell> entry in cells)
        {
            Cell cell = entry.Value;
            if (cell.Matrices.Length == 0)
            {
                continue;
            }

            Vector3 offset = cell.Centre - eye;
            if (offset.x * offset.x + offset.z * offset.z > limit)
            {
                continue;
            }

            bool inside = true;
            for (int i = 0; i < 6; i++)
            {
                if (frustum[i].GetDistanceToPoint(cell.Centre) < -cellRadius)
                {
                    inside = false;
                    break;
                }
            }

            if (inside)
            {
                visible.AddRange(cell.Matrices);
            }
        }
    }

    /// <summary>Three crossed cards one unit tall and 0.75 wide, textured with many thin blades. UV.y runs from the root (0) to the tips (1).</summary>
    static Mesh BuildClumpMesh(int seed)
    {
        List<Vector3> vertices = new List<Vector3>();
        List<Vector3> normals = new List<Vector3>();
        List<Vector2> uvs = new List<Vector2>();
        List<int> triangles = new List<int>();
        DeterministicRandom rng = new DeterministicRandom(DeterministicRandom.Hash((uint)seed, 0x434C554Du, 0u, 0u));
        float start = rng.NextFloat() * 60f;

        for (int c = 0; c < 3; c++)
        {
            float angle = (start + c * 60f) * Mathf.Deg2Rad;
            Vector3 across = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * 0.375f;
            Vector3 facing = Vector3.Cross(across.normalized, Vector3.up);
            Vector3 lean = facing * rng.NextFloat(-0.08f, 0.08f);
            Vector3 normal = (Vector3.up * 0.7f + facing * 0.3f).normalized;
            int first = vertices.Count;

            vertices.Add(-across + Vector3.down * 0.04f);
            vertices.Add(across + Vector3.down * 0.04f);
            vertices.Add(across + Vector3.up + lean);
            vertices.Add(-across + Vector3.up + lean);
            uvs.Add(new Vector2(0f, 0f));
            uvs.Add(new Vector2(1f, 0f));
            uvs.Add(new Vector2(1f, 1f));
            uvs.Add(new Vector2(0f, 1f));
            for (int i = 0; i < 4; i++)
            {
                normals.Add(normal);
            }

            triangles.Add(first); triangles.Add(first + 2); triangles.Add(first + 1);
            triangles.Add(first); triangles.Add(first + 3); triangles.Add(first + 2);
        }

        Mesh mesh = new Mesh { name = "Grass Clump", hideFlags = HideFlags.DontSave };
        mesh.SetVertices(vertices);
        mesh.SetNormals(normals);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(triangles, 0);
        mesh.bounds = new Bounds(new Vector3(0f, 0.5f, 0f), new Vector3(1.2f, 1.2f, 1.2f));
        return mesh;
    }
}
