using System;
using UnityEngine;

/// <summary>A short fingerprint of a built world: heights on a grid, the road network, points of interest, plots, bridges, buildings and
/// vegetation. Two builds of one recipe give the same fingerprint, so comparing fingerprints proves every player is on the same map.
/// Values are rounded to centimetres before hashing so it measures the map, not float noise.</summary>
public static class MapFingerprint
{
    const int Grid = 32;

    public static string Of(TerrainGenerator generator)
    {
        uint hash = 2166136261u;
        Action<float> add = value =>
        {
            int bits = BitConverter.ToInt32(BitConverter.GetBytes(Mathf.Round(value * 100f) / 100f), 0);
            for (int k = 0; k < 4; k++)
            {
                hash = (hash ^ (uint)((bits >> (8 * k)) & 0xFF)) * 16777619u;
            }
        };

        Rect world = generator.WorldRect;
        for (int y = 0; y <= Grid; y++)
        {
            for (int x = 0; x <= Grid; x++)
            {
                float height;
                generator.TrySampleHeight(new Vector3(world.xMin + world.width * x / Grid, 0f, world.yMin + world.height * y / Grid), out height);
                add(height);
            }
        }

        WorldLayout layout = generator.Layout;
        if (layout != null)
        {
            foreach (Vector3 point in layout.Roads.Points)
            {
                add(point.x);
                add(point.y);
                add(point.z);
            }
            foreach (Vector2 poi in layout.PointsOfInterest)
            {
                add(poi.x);
                add(poi.y);
            }
            add(layout.Plots.Length);
            add(layout.Bridges.Length);
        }

        StructureSpawner structures = generator.GetComponent<StructureSpawner>();
        VegetationSpawner vegetation = generator.GetComponent<VegetationSpawner>();
        add(structures != null ? structures.BuildingCount : 0);
        add(vegetation != null ? vegetation.TotalInstances : 0);
        return hash.ToString("x8");
    }

    /// <summary>True once the world and everything placed on it (vegetation finishes a little after the terrain) is complete.</summary>
    public static bool IsComplete(TerrainGenerator generator)
    {
        VegetationSpawner vegetation = generator.GetComponent<VegetationSpawner>();
        return generator.IsGenerated && (vegetation == null || !vegetation.enabled || vegetation.IsComplete);
    }
}
