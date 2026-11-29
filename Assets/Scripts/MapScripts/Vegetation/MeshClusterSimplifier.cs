using System.Collections.Generic;
using UnityEngine;

/// <summary>Vertex-clustering decimation: snaps vertices to a 3D grid, merges each cell into one vertex and drops collapsed triangles. Crude up close but ideal for distant LODs of rocks, stumps and props that ship with a single high-detail mesh.</summary>
public static class MeshClusterSimplifier
{
    /// <summary>Returns a simplified copy with roughly <paramref name="cellsAcross"/> cells along the mesh's longest side.</summary>
    public static Mesh Simplify(Mesh source, int cellsAcross)
    {
        if (source == null || !source.isReadable)
        {
            return null;
        }

        Vector3[] vertices = source.vertices;
        Vector3[] normals = source.normals;
        Vector2[] uvs = source.uv;
        Color[] colours = source.colors;
        Bounds bounds = source.bounds;
        float longest = Mathf.Max(bounds.size.x, Mathf.Max(bounds.size.y, bounds.size.z));
        float cell = Mathf.Max(longest / Mathf.Max(2, cellsAcross), 1e-6f);

        int[] remap = new int[vertices.Length];
        Dictionary<long, int> clusters = new Dictionary<long, int>();
        List<Vector3> positionSum = new List<Vector3>();
        List<Vector3> normalSum = new List<Vector3>();
        List<int> counts = new List<int>();
        List<Vector2> clusterUv = new List<Vector2>();
        List<Color> clusterColour = new List<Color>();
        bool hasNormals = normals != null && normals.Length == vertices.Length;
        bool hasUv = uvs != null && uvs.Length == vertices.Length;
        bool hasColour = colours != null && colours.Length == vertices.Length;

        for (int i = 0; i < vertices.Length; i++)
        {
            Vector3 p = vertices[i] - bounds.min;
            long key = ((long)Mathf.FloorToInt(p.x / cell) & 0x1FFFFF)
                | (((long)Mathf.FloorToInt(p.y / cell) & 0x1FFFFF) << 21)
                | (((long)Mathf.FloorToInt(p.z / cell) & 0x1FFFFF) << 42);

            int index;
            if (!clusters.TryGetValue(key, out index))
            {
                index = positionSum.Count;
                clusters[key] = index;
                positionSum.Add(Vector3.zero);
                normalSum.Add(Vector3.zero);
                counts.Add(0);
                clusterUv.Add(hasUv ? uvs[i] : Vector2.zero);
                clusterColour.Add(hasColour ? colours[i] : Color.white);
            }

            positionSum[index] += vertices[i];
            if (hasNormals)
            {
                normalSum[index] += normals[i];
            }
            counts[index]++;
            remap[i] = index;
        }

        Vector3[] newVertices = new Vector3[positionSum.Count];
        Vector3[] newNormals = new Vector3[positionSum.Count];
        for (int i = 0; i < newVertices.Length; i++)
        {
            newVertices[i] = positionSum[i] / counts[i];
            newNormals[i] = normalSum[i].sqrMagnitude > 1e-8f ? normalSum[i].normalized : Vector3.up;
        }

        Mesh mesh = new Mesh { name = source.name + " (cluster " + cellsAcross + ")", hideFlags = HideFlags.DontSave };
        mesh.indexFormat = newVertices.Length > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
        mesh.vertices = newVertices;
        mesh.normals = newNormals;
        if (hasUv)
        {
            mesh.SetUVs(0, clusterUv);
        }
        if (hasColour)
        {
            mesh.SetColors(clusterColour);
        }

        mesh.subMeshCount = source.subMeshCount;
        HashSet<long> seen = new HashSet<long>();
        for (int s = 0; s < source.subMeshCount; s++)
        {
            int[] triangles = source.GetTriangles(s);
            List<int> kept = new List<int>(triangles.Length / 4);
            seen.Clear();
            for (int t = 0; t < triangles.Length; t += 3)
            {
                int a = remap[triangles[t]];
                int b = remap[triangles[t + 1]];
                int c = remap[triangles[t + 2]];
                if (a == b || b == c || a == c)
                {
                    continue;
                }

                // Drop exact duplicates, which clustering produces in flat regions.
                int lo = Mathf.Min(a, Mathf.Min(b, c));
                int hi = Mathf.Max(a, Mathf.Max(b, c));
                int mid = a + b + c - lo - hi;
                long key = ((long)lo << 42) ^ ((long)mid << 21) ^ hi;
                if (!seen.Add(key))
                {
                    continue;
                }

                kept.Add(a);
                kept.Add(b);
                kept.Add(c);
            }
            mesh.SetTriangles(kept, s);
        }

        if (hasUv)
        {
            mesh.RecalculateTangents();
        }
        mesh.RecalculateBounds();
        return mesh;
    }
}
