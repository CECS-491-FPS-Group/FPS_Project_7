using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Measured properties of a generated map. The order is part of the rating dataset format: append new metrics at the end only.</summary>
public enum MapMetric
{
    WaterFraction,
    WalkableFraction,
    FlatFraction,
    SteepFraction,
    MeanSlope,
    Relief,
    Ruggedness,
    LargestRegion,
    PoiCount,
    PoiSpacingCV,
    PoiHeightSpread,
    RoadKm,
    BridgeCount,
    BridgeLength,
    PlotsPerHectare,
    TreesPerHectare,
    RocksPerHectare,
    BushesPerHectare,
    TerrainLineOfSight,
    SightlineOpenness
}

public static class MapMetricInfo
{
    public static readonly int Count = Enum.GetValues(typeof(MapMetric)).Length;
    static readonly string[] names = Enum.GetNames(typeof(MapMetric));

    public static string Name(MapMetric metric)
    {
        return names[(int)metric];
    }

    public static string Describe(MapMetric metric)
    {
        switch (metric)
        {
            case MapMetric.WaterFraction: return "Share of the map under water or ice.";
            case MapMetric.WalkableFraction: return "Share of the map that is dry and under 40 degrees.";
            case MapMetric.FlatFraction: return "Share of the map under 10 degrees.";
            case MapMetric.SteepFraction: return "Share of the map over 40 degrees.";
            case MapMetric.MeanSlope: return "Average slope in degrees.";
            case MapMetric.Relief: return "Height difference between the 10th and 90th percentile, in metres.";
            case MapMetric.Ruggedness: return "Average local height curvature; high means bumpy ground.";
            case MapMetric.LargestRegion: return "Share of walkable ground in the largest connected walkable region.";
            case MapMetric.PoiCount: return "Points of interest placed.";
            case MapMetric.PoiSpacingCV: return "Spread of nearest-neighbour distances between points of interest; 0 is perfectly even.";
            case MapMetric.PoiHeightSpread: return "Height spread of points of interest as a fraction of relief; high means some sit far above others.";
            case MapMetric.RoadKm: return "Total road length in kilometres.";
            case MapMetric.BridgeCount: return "Bridge spans over water.";
            case MapMetric.BridgeLength: return "Total bridge length in metres.";
            case MapMetric.PlotsPerHectare: return "Building pads per hectare of walkable ground.";
            case MapMetric.TreesPerHectare: return "Expected trees per hectare of walkable ground.";
            case MapMetric.RocksPerHectare: return "Expected rocks per hectare of walkable ground.";
            case MapMetric.BushesPerHectare: return "Expected bushes per hectare of walkable ground.";
            case MapMetric.TerrainLineOfSight: return "Share of 30 to 250 m sightlines between walkable points that the terrain alone leaves clear.";
            case MapMetric.SightlineOpenness: return "Share of those sightlines also expected to be clear of trees, rocks and buildings.";
            default: return string.Empty;
        }
    }
}

/// <summary>Everything about one candidate map needed to measure it, built without any meshes so the server can evaluate many candidates quickly.</summary>
public sealed class MapCandidate : IDisposable
{
    public readonly ClimateProfile Climate;
    public readonly MapRecipe Recipe;
    public readonly ResolvedMap Map;
    public readonly TerrainHeightField Field;
    public readonly WorldLayout Layout;
    public readonly Rect WorldRect;
    public readonly float MeshScale;

    MapCandidate(ClimateProfile climate, MapRecipe recipe, ResolvedMap map, TerrainHeightField field, WorldLayout layout, Rect worldRect, float meshScale)
    {
        Climate = climate;
        Recipe = recipe;
        Map = map;
        Field = field;
        Layout = layout;
        WorldRect = worldRect;
        MeshScale = meshScale;
    }

    public MapParameters Parameters
    {
        get { return Map.Parameters; }
    }

    public static MapCandidate Build(ClimateProfile climate, MapRecipe recipe, MeshSettings mesh, WorldSettings baseWorld, HeightMapSettings baseHeight)
    {
        ResolvedMap map = ResolvedMap.Create(climate, recipe, baseWorld, baseHeight);
        float meshWorldSize = mesh.meshWorldSize;
        Rect worldRect = map.WorldSettings.WorldRect(meshWorldSize);
        WorldFalloff falloff = WorldFalloff.From(map.WorldSettings, meshWorldSize);
        TerrainHeightField field = new TerrainHeightField(map.HeightSettings, falloff, recipe.seed, mesh.meshScale);
        WorldLayout layout = map.LayoutSettings != null
            ? WorldLayout.Build(recipe.seed, worldRect, field, map.LayoutSettings, map.WorldSettings.seaLevel)
            : null;
        return new MapCandidate(climate, map.Recipe, map, field, layout, worldRect, mesh.meshScale);
    }

    public void Dispose()
    {
        Map.Release();
    }
}

/// <summary>Computes <see cref="MapMetric"/> values on a coarse grid over the height field.</summary>
public static class MapMetrics
{
    public const int GridSize = 96;
    const float WalkableSlope = 40f;
    const float EyeHeight = 1.7f;
    const int SightlineSamples = 240;

    public static float[] Compute(MapCandidate candidate)
    {
        float[] metrics = new float[MapMetricInfo.Count];
        Rect rect = candidate.WorldRect;
        TerrainHeightField field = candidate.Field;
        ResolvedMap map = candidate.Map;
        bool hasWater = map.HasWater;
        float water = map.WaterLevel;

        int n = GridSize;
        float cellX = rect.width / n;
        float cellY = rect.height / n;
        float[] heights = new float[(n + 1) * (n + 1)];
        for (int y = 0; y <= n; y++)
        {
            for (int x = 0; x <= n; x++)
            {
                heights[y * (n + 1) + x] = field.Height(new Vector2(rect.xMin + x * cellX, rect.yMin + y * cellY));
            }
        }

        bool[] walkable = new bool[n * n];
        float[] slopes = new float[n * n];
        List<float> sortedHeights = new List<float>(n * n);
        int wet = 0, walk = 0, flat = 0, steep = 0;
        double slopeSum = 0, curvatureSum = 0;

        for (int y = 0; y < n; y++)
        {
            for (int x = 0; x < n; x++)
            {
                float h00 = heights[y * (n + 1) + x];
                float h10 = heights[y * (n + 1) + x + 1];
                float h01 = heights[(y + 1) * (n + 1) + x];
                float h11 = heights[(y + 1) * (n + 1) + x + 1];
                float h = (h00 + h10 + h01 + h11) * 0.25f;
                float dx = ((h10 - h00) + (h11 - h01)) * 0.5f / cellX;
                float dz = ((h01 - h00) + (h11 - h10)) * 0.5f / cellY;
                float slope = Mathf.Atan(Mathf.Sqrt(dx * dx + dz * dz)) * Mathf.Rad2Deg;
                int i = y * n + x;
                slopes[i] = slope;
                sortedHeights.Add(h);
                slopeSum += slope;
                curvatureSum += Mathf.Abs(h00 + h11 - h10 - h01);

                bool isWet = hasWater && h < water;
                if (isWet)
                {
                    wet++;
                }
                if (slope < 10f && !isWet)
                {
                    flat++;
                }
                if (slope > WalkableSlope)
                {
                    steep++;
                }
                if (!isWet && slope <= WalkableSlope)
                {
                    walkable[i] = true;
                    walk++;
                }
            }
        }

        int cells = n * n;
        sortedHeights.Sort();
        float p10 = sortedHeights[cells / 10];
        float p90 = sortedHeights[cells * 9 / 10];

        metrics[(int)MapMetric.WaterFraction] = wet / (float)cells;
        metrics[(int)MapMetric.WalkableFraction] = walk / (float)cells;
        metrics[(int)MapMetric.FlatFraction] = flat / (float)cells;
        metrics[(int)MapMetric.SteepFraction] = steep / (float)cells;
        metrics[(int)MapMetric.MeanSlope] = (float)(slopeSum / cells);
        metrics[(int)MapMetric.Relief] = p90 - p10;
        metrics[(int)MapMetric.Ruggedness] = (float)(curvatureSum / cells);
        // Bridges join islands, so their decks count as walkable for connectivity.
        bool[] connected = (bool[])walkable.Clone();
        MarkBridges(candidate, connected, n, cellX, cellY);
        metrics[(int)MapMetric.LargestRegion] = walk == 0 ? 0f : Mathf.Min(1f, LargestComponent(connected, n) / (float)walk);

        float walkableHectares = Mathf.Max(0.01f, walk * cellX * cellY / 10000f);
        MeasureLayout(candidate, metrics, walkableHectares, p90 - p10);

        float[] cover = EstimateVegetation(candidate, heights, slopes, walkable, n, cellX, cellY);
        metrics[(int)MapMetric.TreesPerHectare] = cover[0];
        metrics[(int)MapMetric.RocksPerHectare] = cover[1];
        metrics[(int)MapMetric.BushesPerHectare] = cover[2];

        MeasureSightlines(candidate, heights, walkable, n, cellX, cellY, metrics);
        return metrics;
    }

    static void MarkBridges(MapCandidate candidate, bool[] cells, int n, float cellX, float cellY)
    {
        WorldLayout layout = candidate.Layout;
        if (layout == null || layout.Roads == null)
        {
            return;
        }

        Rect rect = candidate.WorldRect;
        Vector3[] points = layout.Roads.Points;
        for (int b = 0; b < layout.Bridges.Length; b++)
        {
            BridgeSpan span = layout.Bridges[b];
            int first = Mathf.Max(0, span.FirstPoint - 1);
            int last = Mathf.Min(points.Length - 1, span.LastPoint + 1);
            for (int p = first; p < last; p++)
            {
                Vector3 a = points[p];
                Vector3 c = points[p + 1];
                int steps = Mathf.CeilToInt(Vector3.Distance(a, c) / (Mathf.Min(cellX, cellY) * 0.5f)) + 1;
                for (int s = 0; s <= steps; s++)
                {
                    Vector3 q = Vector3.Lerp(a, c, s / (float)steps);
                    int x = Mathf.Clamp(Mathf.FloorToInt((q.x - rect.xMin) / cellX), 0, n - 1);
                    int y = Mathf.Clamp(Mathf.FloorToInt((q.z - rect.yMin) / cellY), 0, n - 1);
                    cells[y * n + x] = true;
                }
            }
        }
    }

    static int LargestComponent(bool[] walkable, int n)
    {
        int[] label = new int[walkable.Length];
        Stack<int> stack = new Stack<int>();
        int best = 0;
        int next = 1;
        for (int start = 0; start < walkable.Length; start++)
        {
            if (!walkable[start] || label[start] != 0)
            {
                continue;
            }

            int size = 0;
            stack.Push(start);
            label[start] = next;
            while (stack.Count > 0)
            {
                int i = stack.Pop();
                size++;
                int x = i % n;
                int y = i / n;
                if (x > 0) Visit(i - 1);
                if (x < n - 1) Visit(i + 1);
                if (y > 0) Visit(i - n);
                if (y < n - 1) Visit(i + n);
            }
            best = Mathf.Max(best, size);
            next++;

            void Visit(int j)
            {
                if (walkable[j] && label[j] == 0)
                {
                    label[j] = next;
                    stack.Push(j);
                }
            }
        }
        return best;
    }

    static void MeasureLayout(MapCandidate candidate, float[] metrics, float walkableHectares, float relief)
    {
        WorldLayout layout = candidate.Layout;
        if (layout == null)
        {
            return;
        }

        Vector2[] pois = layout.PointsOfInterest;
        metrics[(int)MapMetric.PoiCount] = pois.Length;

        if (pois.Length >= 2)
        {
            float[] nearest = new float[pois.Length];
            float[] poiHeights = new float[pois.Length];
            for (int i = 0; i < pois.Length; i++)
            {
                float best = float.MaxValue;
                for (int j = 0; j < pois.Length; j++)
                {
                    if (i != j)
                    {
                        best = Mathf.Min(best, Vector2.Distance(pois[i], pois[j]));
                    }
                }
                nearest[i] = best;
                poiHeights[i] = candidate.Field.Height(pois[i]);
            }
            metrics[(int)MapMetric.PoiSpacingCV] = StdDev(nearest) / Mathf.Max(1f, Mean(nearest));
            metrics[(int)MapMetric.PoiHeightSpread] = StdDev(poiHeights) / Mathf.Max(1f, relief);
        }

        RoadNetwork roads = layout.Roads;
        if (roads != null)
        {
            float length = 0f;
            for (int s = 0; s < roads.SegmentCount; s++)
            {
                Vector3 a, b;
                roads.GetSegment(s, out a, out b);
                length += Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));
            }
            metrics[(int)MapMetric.RoadKm] = length / 1000f;
        }

        float bridgeLength = 0f;
        for (int i = 0; i < layout.Bridges.Length; i++)
        {
            bridgeLength += layout.Bridges[i].Length;
        }
        metrics[(int)MapMetric.BridgeCount] = layout.Bridges.Length;
        metrics[(int)MapMetric.BridgeLength] = bridgeLength;
        metrics[(int)MapMetric.PlotsPerHectare] = layout.Plots.Length / walkableHectares;
    }

    /// <summary>Expected trees, rocks and bushes per hectare of walkable ground, from the same rules the spawner uses (height, slope, water, clusters).</summary>
    static float[] EstimateVegetation(MapCandidate candidate, float[] heights, float[] slopes, bool[] walkable, int n, float cellX, float cellY)
    {
        float[] totals = new float[3];
        VegetationSet set = candidate.Climate != null ? candidate.Climate.vegetation : null;
        if (set == null || set.prototypes == null)
        {
            return totals;
        }

        HeightMapSettings heightSettings = candidate.Map.HeightSettings;
        float minHeight = heightSettings.minHeight;
        float span = Mathf.Max(0.01f, heightSettings.maxHeight - minHeight);
        Rect rect = candidate.WorldRect;
        int walkCount = 0;
        for (int i = 0; i < walkable.Length; i++)
        {
            if (walkable[i])
            {
                walkCount++;
            }
        }
        if (walkCount == 0)
        {
            return totals;
        }

        for (int p = 0; p < set.prototypes.Length; p++)
        {
            VegetationPrototype prototype = set.prototypes[p];
            if (prototype == null || prototype.kind == VegetationKind.Detail)
            {
                continue;
            }

            int bucket = prototype.kind == VegetationKind.Tree ? 0 : prototype.kind == VegetationKind.Rock ? 1 : 2;
            // The spawner never packs instances closer than their spacing, which caps density.
            float density = Mathf.Min(prototype.densityPerHectare * candidate.Parameters[VegetationSet.DensityParam(prototype.kind)],
                10000f / Mathf.Max(0.1f, prototype.minSpacing * prototype.minSpacing));
            VegetationRule rule = VegetationRule.From(prototype, 1f, 1f, 1);
            Vector2 offset = new Vector2(p * 977f, p * 613f);
            double sum = 0;

            // Every other cell is plenty for an average.
            for (int y = 0; y < n; y += 2)
            {
                for (int x = 0; x < n; x += 2)
                {
                    int i = y * n + x;
                    if (!walkable[i])
                    {
                        continue;
                    }

                    float h = heights[y * (n + 1) + x];
                    float h01 = (h - minHeight) / span;
                    if (h01 < rule.HeightRange.x || h01 > rule.HeightRange.y)
                    {
                        continue;
                    }
                    if (slopes[i] < rule.SlopeRange.x || slopes[i] > rule.SlopeRange.y)
                    {
                        continue;
                    }
                    if (candidate.Map.HasWater && h < candidate.Map.WaterLevel + rule.MinAboveWater)
                    {
                        continue;
                    }

                    Vector2 world = new Vector2(rect.xMin + (x + 0.5f) * cellX, rect.yMin + (y + 0.5f) * cellY);
                    sum += VegetationPlacement.ClusterMask(world, rule, offset);
                }
            }

            totals[bucket] += (float)(density * sum / Mathf.Max(1, walkCount / 4f));
        }

        return totals;
    }

    /// <summary>Random sightlines between walkable points: how many the terrain leaves open, and how many are also expected to clear vegetation and buildings.</summary>
    static void MeasureSightlines(MapCandidate candidate, float[] heights, bool[] walkable, int n, float cellX, float cellY, float[] metrics)
    {
        List<int> open = new List<int>();
        for (int i = 0; i < walkable.Length; i++)
        {
            if (walkable[i])
            {
                open.Add(i);
            }
        }
        if (open.Count < 2)
        {
            return;
        }

        Rect rect = candidate.WorldRect;
        DeterministicRandom rng = new DeterministicRandom(DeterministicRandom.Hash((uint)candidate.Recipe.seed, 0x4C4F5321u, 0u, 0u));

        // Obstacles per square metre and their typical blocking width, for a Poisson estimate of a clear line.
        float trees = metrics[(int)MapMetric.TreesPerHectare] / 10000f;
        float rocks = metrics[(int)MapMetric.RocksPerHectare] / 10000f;
        float bushes = metrics[(int)MapMetric.BushesPerHectare] / 10000f;
        float plots = metrics[(int)MapMetric.PlotsPerHectare] / 10000f;
        float blockingPerMetre = trees * 1.2f + rocks * 2f + bushes * 0.8f + plots * 12f;

        int tested = 0;
        int terrainClear = 0;
        double clearProbability = 0;

        for (int attempt = 0; attempt < SightlineSamples * 4 && tested < SightlineSamples; attempt++)
        {
            int a = open[rng.NextInt(0, open.Count)];
            int b = open[rng.NextInt(0, open.Count)];
            Vector2 pa = new Vector2(rect.xMin + (a % n + 0.5f) * cellX, rect.yMin + (a / n + 0.5f) * cellY);
            Vector2 pb = new Vector2(rect.xMin + (b % n + 0.5f) * cellX, rect.yMin + (b / n + 0.5f) * cellY);
            float distance = Vector2.Distance(pa, pb);
            if (distance < 30f || distance > 250f)
            {
                continue;
            }

            tested++;
            float ha = Sample(heights, n, rect, cellX, cellY, pa) + EyeHeight;
            float hb = Sample(heights, n, rect, cellX, cellY, pb) + EyeHeight;
            int steps = Mathf.CeilToInt(distance / 4f);
            bool blocked = false;
            for (int s = 1; s < steps; s++)
            {
                float t = s / (float)steps;
                Vector2 p = Vector2.Lerp(pa, pb, t);
                if (Sample(heights, n, rect, cellX, cellY, p) > Mathf.Lerp(ha, hb, t) - 0.3f)
                {
                    blocked = true;
                    break;
                }
            }

            if (!blocked)
            {
                terrainClear++;
                clearProbability += Math.Exp(-blockingPerMetre * distance);
            }
        }

        if (tested > 0)
        {
            metrics[(int)MapMetric.TerrainLineOfSight] = terrainClear / (float)tested;
            metrics[(int)MapMetric.SightlineOpenness] = (float)(clearProbability / tested);
        }
    }

    static float Sample(float[] heights, int n, Rect rect, float cellX, float cellY, Vector2 world)
    {
        float fx = Mathf.Clamp((world.x - rect.xMin) / cellX, 0f, n - 0.001f);
        float fy = Mathf.Clamp((world.y - rect.yMin) / cellY, 0f, n - 0.001f);
        int x = (int)fx;
        int y = (int)fy;
        float tx = fx - x;
        float ty = fy - y;
        int w = n + 1;
        float a = Mathf.Lerp(heights[y * w + x], heights[y * w + x + 1], tx);
        float b = Mathf.Lerp(heights[(y + 1) * w + x], heights[(y + 1) * w + x + 1], tx);
        return Mathf.Lerp(a, b, ty);
    }

    static float Mean(float[] values)
    {
        float sum = 0f;
        for (int i = 0; i < values.Length; i++)
        {
            sum += values[i];
        }
        return values.Length == 0 ? 0f : sum / values.Length;
    }

    static float StdDev(float[] values)
    {
        float mean = Mean(values);
        float sum = 0f;
        for (int i = 0; i < values.Length; i++)
        {
            sum += (values[i] - mean) * (values[i] - mean);
        }
        return values.Length < 2 ? 0f : Mathf.Sqrt(sum / (values.Length - 1));
    }
}
