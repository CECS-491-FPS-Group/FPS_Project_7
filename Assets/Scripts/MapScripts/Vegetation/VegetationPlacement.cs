using System.Collections.Generic;
using UnityEngine;

/// <summary>One placed plant or rock.</summary>
public struct VegetationInstance
{
    public Vector3 Position;
    public Quaternion Rotation;
    public float Scale;
    public int Variant;

    public Matrix4x4 Matrix
    {
        get { return Matrix4x4.TRS(Position, Rotation, new Vector3(Scale, Scale, Scale)); }
    }
}

/// <summary>Plain-data copy of a prototype's scatter rules, safe to read from worker threads.</summary>
public struct VegetationRule
{
    public float DensityPerHectare;
    public float MinSpacing;
    public float ClusterScale;
    public float ClusterCoverage;
    public float ClusterSoftness;
    public Vector2 HeightRange;
    public Vector2 SlopeRange;
    public float MinAboveWater;
    public float RoadClearance;
    public float PlotClearance;
    public Vector2 ScaleRange;
    public float AlignToGround;
    public float RandomTilt;
    public float Sink;
    /// <summary>Radius kept clear around each instance at scale 1, so trunks and boulders do not interpenetrate.</summary>
    public float FootprintRadius;
    public int VariantCount;

    public static VegetationRule From(VegetationPrototype prototype, float densityMultiplier, float footprintRadius, int variantCount)
    {
        return new VegetationRule
        {
            DensityPerHectare = Mathf.Max(0f, prototype.densityPerHectare * densityMultiplier),
            MinSpacing = Mathf.Max(0.1f, prototype.minSpacing),
            ClusterScale = Mathf.Max(1f, prototype.clusterScale),
            ClusterCoverage = Mathf.Clamp01(prototype.clusterCoverage),
            ClusterSoftness = Mathf.Clamp(prototype.clusterSoftness, 0.01f, 0.5f),
            HeightRange = prototype.heightRange,
            SlopeRange = prototype.slopeRange,
            MinAboveWater = prototype.minAboveWater,
            RoadClearance = Mathf.Max(0f, prototype.roadClearance),
            PlotClearance = Mathf.Max(0f, prototype.plotClearance),
            ScaleRange = new Vector2(Mathf.Max(0.01f, prototype.scaleRange.x), Mathf.Max(prototype.scaleRange.x, prototype.scaleRange.y)),
            AlignToGround = Mathf.Clamp01(prototype.alignToGround),
            RandomTilt = Mathf.Max(0f, prototype.randomTilt),
            Sink = prototype.sink,
            FootprintRadius = Mathf.Max(0.05f, footprintRadius),
            VariantCount = Mathf.Max(1, variantCount)
        };
    }
}

/// <summary>Everything one chunk's placement job reads. Built on the main thread, then only read.</summary>
public sealed class VegetationPlacementInput
{
    public int Seed;
    public Vector2 ChunkCoord;
    public float ChunkSize;
    public HeightMapSampler Sampler;
    public float[,] SurfaceMask;
    public WorldLayout Layout;
    public Rect WorldRect;
    public float MinHeight;
    public float MaxHeight;
    public bool HasWater;
    public float WaterLevel;
    public VegetationRule[] Rules;
}

public sealed class VegetationPlacementResult
{
    public Vector2 ChunkCoord;
    public List<VegetationInstance>[] Instances;
}

/// <summary>Deterministic scatter. Candidates sit on a world-aligned grid whose cells are seeded individually, so the outcome does not depend on chunk order, thread timing or which machine runs it.</summary>
public static class VegetationPlacement
{
    const float OccupancyCellSize = 4f;
    const float EdgeMargin = 3f;

    public static VegetationPlacementResult Place(VegetationPlacementInput input)
    {
        VegetationPlacementResult result = new VegetationPlacementResult
        {
            ChunkCoord = input.ChunkCoord,
            Instances = new List<VegetationInstance>[input.Rules.Length]
        };

        float half = input.ChunkSize * 0.5f;
        Vector2 centre = input.ChunkCoord * input.ChunkSize;
        Rect chunkRect = Rect.MinMaxRect(centre.x - half, centre.y - half, centre.x + half, centre.y + half);
        Rect allowed = Rect.MinMaxRect(input.WorldRect.xMin + EdgeMargin, input.WorldRect.yMin + EdgeMargin,
            input.WorldRect.xMax - EdgeMargin, input.WorldRect.yMax - EdgeMargin);

        Dictionary<long, List<Vector3>> occupancy = new Dictionary<long, List<Vector3>>();
        float maxRadius = 0f;
        List<int> roadBuffer = new List<int>(32);
        List<int> plotBuffer = new List<int>(16);
        float heightSpan = Mathf.Max(0.01f, input.MaxHeight - input.MinHeight);

        for (int r = 0; r < input.Rules.Length; r++)
        {
            VegetationRule rule = input.Rules[r];
            List<VegetationInstance> placed = new List<VegetationInstance>();
            result.Instances[r] = placed;

            if (rule.DensityPerHectare <= 0f)
            {
                continue;
            }

            // One candidate per cell. The cell is never smaller than the spacing; acceptance probability makes up the density.
            float cell = Mathf.Max(rule.MinSpacing, Mathf.Sqrt(10000f / rule.DensityPerHectare));
            float acceptance = Mathf.Clamp01(rule.DensityPerHectare * cell * cell / 10000f);

            int minX = Mathf.FloorToInt(chunkRect.xMin / cell);
            int maxX = Mathf.FloorToInt(chunkRect.xMax / cell);
            int minY = Mathf.FloorToInt(chunkRect.yMin / cell);
            int maxY = Mathf.FloorToInt(chunkRect.yMax / cell);

            Vector2 clusterOffset = ClusterOffset(input.Seed, r);

            for (int cy = minY; cy <= maxY; cy++)
            {
                for (int cx = minX; cx <= maxX; cx++)
                {
                    DeterministicRandom rng = new DeterministicRandom(
                        DeterministicRandom.Hash((uint)input.Seed, (uint)cx, (uint)cy, 0x56454700u + (uint)r));

                    Vector2 world = new Vector2(
                        (cx + 0.1f + rng.NextFloat() * 0.8f) * cell,
                        (cy + 0.1f + rng.NextFloat() * 0.8f) * cell);

                    // Each world cell belongs to exactly one chunk: the one containing its candidate.
                    if (world.x < chunkRect.xMin || world.x >= chunkRect.xMax || world.y < chunkRect.yMin || world.y >= chunkRect.yMax)
                    {
                        continue;
                    }

                    float roll = rng.NextFloat();
                    float scaleRoll = rng.NextFloat();
                    float yawRoll = rng.NextFloat();
                    float tiltRoll = rng.NextFloat();
                    float tiltDirection = rng.NextFloat();
                    int variant = rng.NextInt(0, rule.VariantCount);

                    if (!allowed.Contains(world))
                    {
                        continue;
                    }

                    float cluster = ClusterMask(world, rule, clusterOffset);
                    if (roll > acceptance * cluster)
                    {
                        continue;
                    }

                    float height = input.Sampler.SampleHeight(world);
                    if (input.HasWater && height < input.WaterLevel + rule.MinAboveWater)
                    {
                        continue;
                    }

                    float h01 = (height - input.MinHeight) / heightSpan;
                    if (h01 < rule.HeightRange.x || h01 > rule.HeightRange.y)
                    {
                        continue;
                    }

                    Vector3 normal = input.Sampler.SampleNormal(world);
                    float slope = Mathf.Acos(Mathf.Clamp01(normal.y)) * Mathf.Rad2Deg;
                    if (slope < rule.SlopeRange.x || slope > rule.SlopeRange.y)
                    {
                        continue;
                    }

                    if (SurfaceMaskAt(input, world) > 0.02f)
                    {
                        continue;
                    }

                    float scale = Mathf.Lerp(rule.ScaleRange.x, rule.ScaleRange.y, scaleRoll * scaleRoll);
                    float radius = rule.FootprintRadius * scale;

                    if (!ClearOfLayout(input.Layout, world, radius, rule, roadBuffer, plotBuffer))
                    {
                        continue;
                    }

                    if (Overlaps(occupancy, world, radius, maxRadius))
                    {
                        continue;
                    }

                    Quaternion rotation = BuildRotation(normal, rule, yawRoll, tiltRoll, tiltDirection);
                    Vector3 position = new Vector3(world.x, height - rule.Sink * scale, world.y);

                    placed.Add(new VegetationInstance { Position = position, Rotation = rotation, Scale = scale, Variant = variant });
                    Occupy(occupancy, world, radius);
                    maxRadius = Mathf.Max(maxRadius, radius);
                }
            }
        }

        return result;
    }

    static Vector2 ClusterOffset(int seed, int rule)
    {
        DeterministicRandom rng = new DeterministicRandom(DeterministicRandom.Hash((uint)seed, 0x434C5553u, (uint)rule, 0u));
        return new Vector2(rng.NextInt(-50000, 50000), rng.NextInt(-50000, 50000));
    }

    /// <summary>Groves and clearings: 1 inside a cluster, 0 in the gaps, soft in between.</summary>
    public static float ClusterMask(Vector2 world, VegetationRule rule, Vector2 offset)
    {
        if (rule.ClusterCoverage >= 0.999f)
        {
            return 1f;
        }

        float n = Mathf.PerlinNoise(world.x / rule.ClusterScale + offset.x, world.y / rule.ClusterScale + offset.y) * 0.7f
                + Mathf.PerlinNoise(world.x / (rule.ClusterScale * 0.37f) + offset.y, world.y / (rule.ClusterScale * 0.37f) + offset.x) * 0.3f;

        // Two Perlin octaves cluster tightly around 0.5; spreading them out makes coverage mean the fraction of ground covered.
        n = Mathf.Clamp01((n - 0.5f) / 0.16f * 0.5f + 0.5f);
        float threshold = 1f - rule.ClusterCoverage;
        float t = Mathf.Clamp01((n - (threshold - rule.ClusterSoftness)) / (2f * rule.ClusterSoftness));
        return t * t * (3f - 2f * t);
    }

    static float SurfaceMaskAt(VegetationPlacementInput input, Vector2 world)
    {
        float[,] mask = input.SurfaceMask;
        if (mask == null)
        {
            return 0f;
        }

        Vector2 index = input.Sampler.WorldToIndex(world);
        int size = mask.GetLength(0);
        int x = Mathf.Clamp(Mathf.RoundToInt(index.x), 0, size - 1);
        int y = Mathf.Clamp(Mathf.RoundToInt(index.y), 0, mask.GetLength(1) - 1);
        return mask[x, y];
    }

    static bool ClearOfLayout(WorldLayout layout, Vector2 world, float radius, VegetationRule rule, List<int> roadBuffer, List<int> plotBuffer)
    {
        if (layout == null)
        {
            return true;
        }

        RoadNetwork roads = layout.Roads;
        if (roads != null && roads.SegmentCount > 0)
        {
            float clearance = roads.HalfWidth + rule.RoadClearance + radius;
            RoadSample road = roads.Sample(world, clearance, roadBuffer);
            if (road.Hit && road.Distance < clearance)
            {
                return false;
            }
        }

        BuildingPlot[] plots = layout.Plots;
        if (plots != null && plots.Length > 0)
        {
            float clearance = rule.PlotClearance + radius;
            layout.PlotGrid.Query(world, clearance, plotBuffer);
            for (int i = 0; i < plotBuffer.Count; i++)
            {
                if (plots[plotBuffer[i]].DistanceOutside(world) < clearance)
                {
                    return false;
                }
            }
        }

        return true;
    }

    static Quaternion BuildRotation(Vector3 normal, VegetationRule rule, float yawRoll, float tiltRoll, float tiltDirection)
    {
        Quaternion yaw = Quaternion.Euler(0f, yawRoll * 360f, 0f);
        Quaternion lean = Quaternion.AngleAxis(tiltRoll * rule.RandomTilt, Quaternion.Euler(0f, tiltDirection * 360f, 0f) * Vector3.right);
        Vector3 up = Vector3.Slerp(Vector3.up, normal, rule.AlignToGround);
        Quaternion align = Quaternion.FromToRotation(Vector3.up, up);
        return align * lean * yaw;
    }

    static long CellKey(int x, int y)
    {
        return ((long)x << 32) ^ (uint)y;
    }

    static bool Overlaps(Dictionary<long, List<Vector3>> occupancy, Vector2 world, float radius, float maxRadius)
    {
        int cx = Mathf.FloorToInt(world.x / OccupancyCellSize);
        int cy = Mathf.FloorToInt(world.y / OccupancyCellSize);
        int reach = 1 + Mathf.CeilToInt((radius + maxRadius) / OccupancyCellSize);

        for (int y = cy - reach; y <= cy + reach; y++)
        {
            for (int x = cx - reach; x <= cx + reach; x++)
            {
                List<Vector3> entries;
                if (!occupancy.TryGetValue(CellKey(x, y), out entries))
                {
                    continue;
                }

                for (int i = 0; i < entries.Count; i++)
                {
                    Vector3 other = entries[i];
                    float dx = other.x - world.x;
                    float dz = other.y - world.y;
                    float limit = other.z + radius;
                    if (dx * dx + dz * dz < limit * limit)
                    {
                        return true;
                    }
                }
            }
        }
        return false;
    }

    static void Occupy(Dictionary<long, List<Vector3>> occupancy, Vector2 world, float radius)
    {
        long key = CellKey(Mathf.FloorToInt(world.x / OccupancyCellSize), Mathf.FloorToInt(world.y / OccupancyCellSize));
        List<Vector3> entries;
        if (!occupancy.TryGetValue(key, out entries))
        {
            entries = new List<Vector3>(4);
            occupancy[key] = entries;
        }
        entries.Add(new Vector3(world.x, world.y, radius));
    }
}
