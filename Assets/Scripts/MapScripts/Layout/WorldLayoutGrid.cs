using System.Collections.Generic;
using UnityEngine;

/// <summary>Grid road layout for towns and cities: intersections on a jittered grid, streets between neighbours, and building pads lined up along the streets facing them.</summary>
public sealed partial class WorldLayout
{
    static Vector2[] PlaceGrid(ref DeterministicRandom rng, Rect worldBounds, TerrainHeightField field, LayoutSettings settings,
        float shoreHeight, out List<int> edgeFrom, out List<int> edgeTo)
    {
        Rect inner = Rect.MinMaxRect(
            worldBounds.xMin + settings.edgeInset,
            worldBounds.yMin + settings.edgeInset,
            worldBounds.xMax - settings.edgeInset,
            worldBounds.yMax - settings.edgeInset);

        if (inner.width <= 0f || inner.height <= 0f)
        {
            inner = worldBounds;
        }

        int target = Mathf.Max(4, settings.poiCount);
        int columns = Mathf.Max(2, Mathf.RoundToInt(Mathf.Sqrt(target * inner.width / Mathf.Max(1f, inner.height))));
        int rows = Mathf.Max(2, Mathf.CeilToInt(target / (float)columns));
        float cellX = inner.width / columns;
        float cellY = inner.height / rows;

        List<Vector2> points = new List<Vector2>();
        int[,] index = new int[columns, rows];

        for (int y = 0; y < rows; y++)
        {
            for (int x = 0; x < columns; x++)
            {
                Vector2 jitter = new Vector2(rng.NextFloat(-1f, 1f) * cellX, rng.NextFloat(-1f, 1f) * cellY) * settings.gridJitter;
                Vector2 point = new Vector2(inner.xMin + (x + 0.5f) * cellX, inner.yMin + (y + 0.5f) * cellY) + jitter;

                if (field.Height(point) < Mathf.Max(shoreHeight, settings.minPoiHeight))
                {
                    index[x, y] = -1;
                    continue;
                }

                index[x, y] = points.Count;
                points.Add(point);
            }
        }

        // Candidate streets: each intersection to its right and upper neighbour.
        List<int> candidateA = new List<int>();
        List<int> candidateB = new List<int>();
        List<bool> keep = new List<bool>();

        for (int y = 0; y < rows; y++)
        {
            for (int x = 0; x < columns; x++)
            {
                int a = index[x, y];
                if (a < 0)
                {
                    continue;
                }

                if (x + 1 < columns && index[x + 1, y] >= 0)
                {
                    candidateA.Add(a);
                    candidateB.Add(index[x + 1, y]);
                    keep.Add(!rng.NextChance(settings.gridMissingLinks));
                }

                if (y + 1 < rows && index[x, y + 1] >= 0)
                {
                    candidateA.Add(a);
                    candidateB.Add(index[x, y + 1]);
                    keep.Add(!rng.NextChance(settings.gridMissingLinks));
                }
            }
        }

        // Union-find so dropped streets never split the city: a dropped street is restored if it joins two separate parts.
        int[] parent = new int[points.Count];
        for (int i = 0; i < parent.Length; i++)
        {
            parent[i] = i;
        }

        edgeFrom = new List<int>();
        edgeTo = new List<int>();

        for (int pass = 0; pass < 2; pass++)
        {
            for (int e = 0; e < candidateA.Count; e++)
            {
                bool wanted = pass == 0 ? keep[e] : !keep[e];
                if (!wanted)
                {
                    continue;
                }

                int ra = Find(parent, candidateA[e]);
                int rb = Find(parent, candidateB[e]);
                if (pass == 1 && ra == rb)
                {
                    continue;
                }

                parent[ra] = rb;
                edgeFrom.Add(candidateA[e]);
                edgeTo.Add(candidateB[e]);
            }
        }

        if (points.Count < target / 2)
        {
            Debug.LogWarning("[WorldLayout] Grid layout placed " + points.Count + " intersections; much of the grid was under water.");
        }

        return points.ToArray();
    }

    static int Find(int[] parent, int i)
    {
        while (parent[i] != i)
        {
            parent[i] = parent[parent[i]];
            i = parent[i];
        }
        return i;
    }

    /// <summary>Pads placed beside random road points, rotated to the street so buildings form frontages.</summary>
    static BuildingPlot[] PlacePlotsAlongRoads(ref DeterministicRandom rng, int intersectionCount, RoadNetwork roads,
        TerrainHeightField field, LayoutSettings settings, float shoreHeight)
    {
        List<BuildingPlot> plots = new List<BuildingPlot>();
        int target = intersectionCount * settings.plotsPerPoi;
        if (target <= 0 || roads.SegmentCount == 0)
        {
            return plots.ToArray();
        }

        Vector3[] points = roads.Points;
        List<int> roadBuffer = new List<int>(32);
        Vector2[] corners = new Vector2[4];
        float slopeStep = Mathf.Max(1f, settings.plotShoulder);
        int attempts = target * Mathf.Max(4, settings.plotPlacementAttempts / 4);

        for (int attempt = 0; attempt < attempts && plots.Count < target; attempt++)
        {
            int road = rng.NextInt(0, roads.RoadCount);
            int first;
            int count;
            roads.GetRoad(road, out first, out count);
            if (count < 3)
            {
                continue;
            }

            int local = rng.NextInt(1, count - 1);
            int pointIndex = first + local;
            if (roads.IsBridgePoint(pointIndex))
            {
                continue;
            }

            Vector3 previous = points[pointIndex - 1];
            Vector3 next = points[pointIndex + 1];
            Vector2 along = new Vector2(next.x - previous.x, next.z - previous.z);
            if (along.sqrMagnitude < 1e-4f)
            {
                continue;
            }
            along.Normalize();
            Vector2 across = new Vector2(-along.y, along.x) * (rng.NextChance(0.5f) ? 1f : -1f);

            float frontage = rng.NextFloat(settings.plotSizeRange.x, settings.plotSizeRange.y);
            float plotDepth = rng.NextFloat(settings.plotSizeRange.x, settings.plotSizeRange.y);
            float setback = roads.HalfWidth + settings.plotRoadClearance + rng.NextFloat(0f, 2f);

            Vector3 anchor = points[pointIndex];
            Vector2 centre = new Vector2(anchor.x, anchor.z) + across * (setback + plotDepth * 0.5f) + along * rng.NextFloat(-3f, 3f);

            BuildingPlot plot = new BuildingPlot
            {
                Centre = centre,
                HalfExtents = new Vector2(frontage * 0.5f, plotDepth * 0.5f),
                Rotation = Mathf.Atan2(along.y, along.x),
                Shoulder = settings.plotShoulder,
                Height = field.Height(centre)
            };

            if (plot.Height < shoreHeight)
            {
                continue;
            }

            plot.GetCorners(corners);
            bool rejected = false;
            for (int c = 0; c < corners.Length && !rejected; c++)
            {
                if (field.Height(corners[c]) < shoreHeight)
                {
                    rejected = true;
                    break;
                }

                // Every corner, not just the centre, keeps clear of every road.
                RoadSample near = roads.Sample(corners[c], roads.HalfWidth + settings.plotRoadClearance, roadBuffer);
                if (near.Hit && near.Distance < roads.HalfWidth + settings.plotRoadClearance)
                {
                    rejected = true;
                }
            }

            if (rejected || field.SlopeDegrees(centre, slopeStep) > settings.maxPlotSlopeDegrees)
            {
                continue;
            }

            bool overlaps = false;
            for (int i = 0; i < plots.Count; i++)
            {
                if (plot.Overlaps(plots[i], settings.plotSpacing))
                {
                    overlaps = true;
                    break;
                }
            }
            if (overlaps)
            {
                continue;
            }

            RoadSample road2 = roads.Sample(centre, setback + plotDepth + roads.MaxInfluence, roadBuffer);
            if (road2.Hit && !road2.Bridge)
            {
                plot.Height = Mathf.Lerp(plot.Height, road2.Height, 0.6f);
            }

            plots.Add(plot);
        }

        return plots.ToArray();
    }
}
