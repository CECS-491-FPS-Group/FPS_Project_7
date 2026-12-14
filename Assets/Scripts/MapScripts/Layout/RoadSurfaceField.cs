using System.Collections.Generic;
using UnityEngine;

/// <summary>Rasterises the road network into a world-space texture the terrain shader paints roads from, so the road is the ground itself and can never sink into it.
/// R is metres to the nearest centreline with junctions filleted together, G the signed offset across the road, B the dash phase along it, and A fades lane detail out near junctions.</summary>
public static class RoadSurfaceField
{
    public const float MaxDistance = 16f;
    public const float DashPeriod = 9f;

    const float FilletRadius = 4.5f;
    const float JunctionScale = 1.35f;
    const float MarkingClearStart = 9f;
    const float MarkingClearEnd = 15f;

    public static Texture2D Build(WorldLayout layout, Rect world, int resolution)
    {
        RoadNetwork roads = layout.Roads;
        int size = resolution;
        int count = size * size;
        float texel = world.width / size;
        float halfWidth = roads.HalfWidth;

        float[] distance = new float[count];
        float[] second = new float[count];
        float[] lateral = new float[count];
        float[] phase = new float[count];
        float[] roadDistance = new float[count];
        float[] roadLateral = new float[count];
        float[] roadArc = new float[count];
        List<int> touched = new List<int>(1 << 16);

        for (int i = 0; i < count; i++)
        {
            distance[i] = float.MaxValue;
            second[i] = float.MaxValue;
            roadDistance[i] = float.MaxValue;
            phase[i] = 1f;
        }

        Vector3[] points = roads.Points;
        List<Vector2> ends = new List<Vector2>();

        for (int road = 0; road < roads.RoadCount; road++)
        {
            int first;
            int pointCount;
            roads.GetRoad(road, out first, out pointCount);
            if (pointCount < 2)
            {
                continue;
            }

            ends.Add(new Vector2(points[first].x, points[first].z));
            ends.Add(new Vector2(points[first + pointCount - 1].x, points[first + pointCount - 1].z));

            float arc = 0f;
            touched.Clear();

            for (int i = 0; i < pointCount - 1; i++)
            {
                Vector2 a = new Vector2(points[first + i].x, points[first + i].z);
                Vector2 b = new Vector2(points[first + i + 1].x, points[first + i + 1].z);
                Vector2 delta = b - a;
                float length = delta.magnitude;
                if (length < 1e-4f)
                {
                    continue;
                }

                // Decks carry the road over water; the lake bed under them stays unpainted.
                if (roads.IsBridgePoint(first + i) && roads.IsBridgePoint(first + i + 1))
                {
                    arc += length;
                    continue;
                }

                Vector2 direction = delta / length;
                int x0 = Mathf.Max(0, Mathf.FloorToInt((Mathf.Min(a.x, b.x) - MaxDistance - world.xMin) / texel));
                int x1 = Mathf.Min(size - 1, Mathf.CeilToInt((Mathf.Max(a.x, b.x) + MaxDistance - world.xMin) / texel));
                int y0 = Mathf.Max(0, Mathf.FloorToInt((Mathf.Min(a.y, b.y) - MaxDistance - world.yMin) / texel));
                int y1 = Mathf.Min(size - 1, Mathf.CeilToInt((Mathf.Max(a.y, b.y) + MaxDistance - world.yMin) / texel));

                for (int y = y0; y <= y1; y++)
                {
                    float pz = world.yMin + (y + 0.5f) * texel - a.y;
                    int row = y * size;

                    for (int x = x0; x <= x1; x++)
                    {
                        float px = world.xMin + (x + 0.5f) * texel - a.x;
                        float along = Mathf.Clamp(px * direction.x + pz * direction.y, 0f, length);
                        float cx = px - direction.x * along;
                        float cz = pz - direction.y * along;
                        float d = Mathf.Sqrt(cx * cx + cz * cz);
                        if (d > MaxDistance)
                        {
                            continue;
                        }

                        int index = row + x;
                        float current = roadDistance[index];
                        if (d < current)
                        {
                            if (current == float.MaxValue)
                            {
                                touched.Add(index);
                            }
                            roadDistance[index] = d;
                            roadLateral[index] = direction.x * pz - direction.y * px;
                            roadArc[index] = arc + along;
                        }
                    }
                }

                arc += length;
            }

            for (int i = 0; i < touched.Count; i++)
            {
                int index = touched[i];
                float d = roadDistance[index];
                roadDistance[index] = float.MaxValue;

                float nearest = distance[index];
                if (nearest == float.MaxValue)
                {
                    distance[index] = d;
                    lateral[index] = roadLateral[index];
                    phase[index] = Mathf.Cos(roadArc[index] * (2f * Mathf.PI / DashPeriod));
                    continue;
                }

                if (d < nearest)
                {
                    second[index] = Mathf.Min(second[index], nearest);
                    lateral[index] = roadLateral[index];
                    phase[index] = Mathf.Cos(roadArc[index] * (2f * Mathf.PI / DashPeriod));
                }
                else
                {
                    second[index] = Mathf.Min(second[index], d);
                }

                distance[index] = SmoothMin(nearest, d, FilletRadius);
            }
        }

        List<Vector2> nodes = new List<Vector2>();
        List<int> degree = new List<int>();
        for (int i = 0; i < ends.Count; i++)
        {
            int match = -1;
            for (int n = 0; n < nodes.Count; n++)
            {
                if ((nodes[n] - ends[i]).sqrMagnitude < 1f)
                {
                    match = n;
                    break;
                }
            }

            if (match < 0)
            {
                nodes.Add(ends[i]);
                degree.Add(1);
            }
            else
            {
                degree[match]++;
            }
        }

        float[] nodeDistance = new float[count];
        for (int i = 0; i < count; i++)
        {
            nodeDistance[i] = float.MaxValue;
        }

        float plaza = halfWidth * (JunctionScale - 1f);
        float reach = MarkingClearEnd + 1f;

        for (int n = 0; n < nodes.Count; n++)
        {
            Vector2 node = nodes[n];
            bool widen = degree[n] > 2;
            int x0 = Mathf.Max(0, Mathf.FloorToInt((node.x - reach - world.xMin) / texel));
            int x1 = Mathf.Min(size - 1, Mathf.CeilToInt((node.x + reach - world.xMin) / texel));
            int y0 = Mathf.Max(0, Mathf.FloorToInt((node.y - reach - world.yMin) / texel));
            int y1 = Mathf.Min(size - 1, Mathf.CeilToInt((node.y + reach - world.yMin) / texel));

            for (int y = y0; y <= y1; y++)
            {
                float pz = world.yMin + (y + 0.5f) * texel - node.y;
                for (int x = x0; x <= x1; x++)
                {
                    float px = world.xMin + (x + 0.5f) * texel - node.x;
                    float d = Mathf.Sqrt(px * px + pz * pz);
                    int index = y * size + x;
                    nodeDistance[index] = Mathf.Min(nodeDistance[index], d);

                    if (widen && distance[index] != float.MaxValue)
                    {
                        distance[index] = SmoothMin(distance[index], Mathf.Max(0f, d - plaza), FilletRadius * 0.5f);
                    }
                }
            }
        }

        ushort[] pixels = new ushort[count * 4];
        for (int i = 0; i < count; i++)
        {
            float d = Mathf.Min(distance[i], MaxDistance);
            float marking = Mathf.InverseLerp(MarkingClearStart, MarkingClearEnd, nodeDistance[i]);
            marking *= Mathf.InverseLerp(halfWidth * 2f, halfWidth * 2f + 3f, second[i]);

            int o = i * 4;
            pixels[o] = Mathf.FloatToHalf(d);
            pixels[o + 1] = Mathf.FloatToHalf(Mathf.Clamp(lateral[i], -MaxDistance, MaxDistance));
            pixels[o + 2] = Mathf.FloatToHalf(phase[i]);
            pixels[o + 3] = Mathf.FloatToHalf(marking);
        }

        Texture2D texture = new Texture2D(size, size, TextureFormat.RGBAHalf, false, true)
        {
            name = "Road Surface Field",
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear,
            hideFlags = HideFlags.DontSave
        };
        texture.SetPixelData(pixels, 0);
        texture.Apply(false, true);
        return texture;
    }

    static float SmoothMin(float a, float b, float k)
    {
        float h = Mathf.Max(k - Mathf.Abs(a - b), 0f) / k;
        return Mathf.Min(a, b) - h * h * k * 0.25f;
    }
}
