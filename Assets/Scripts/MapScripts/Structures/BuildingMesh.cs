using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

public struct OrientedBox
{
    public Vector3 Centre;
    public Quaternion Rotation;
    public Vector3 Size;
}

/// <summary>Collects boxes, cylinders and prisms into one mesh with a submesh per material, metre-based UVs and vertex colours.</summary>
public sealed class BuildingMesh
{
    public const int SubCount = 8;
    public const int PosX = 0, NegX = 1, PosY = 2, NegY = 3, PosZ = 4, NegZ = 5;

    static readonly Vector3[] FaceNormals = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };

    readonly List<Vector3> vertices = new List<Vector3>(8192);
    readonly List<Vector3> normals = new List<Vector3>(8192);
    readonly List<Vector2> uvs = new List<Vector2>(8192);
    readonly List<Color32> colours = new List<Color32>(8192);
    readonly List<int>[] triangles = new List<int>[SubCount];
    readonly float[] uvScale = new float[SubCount];
    readonly int[] faceSub = new int[6];
    readonly Color32[] faceColour = new Color32[6];
    readonly bool enabled;

    public int VertexCount { get { return vertices.Count; } }

    public int TriangleCount
    {
        get
        {
            int total = 0;
            for (int i = 0; i < SubCount; i++)
            {
                total += triangles[i].Count / 3;
            }
            return total;
        }
    }

    public BuildingMesh(bool enabled, float structuralTextureScale, float detailTextureScale)
    {
        this.enabled = enabled;
        for (int i = 0; i < SubCount; i++)
        {
            triangles[i] = new List<int>();
            uvScale[i] = 1f / Mathf.Max(0.25f, i < 4 ? structuralTextureScale : detailTextureScale);
        }
        uvScale[SubCount - 1] = 1f;
    }

    public void Paint(int sub, Color32 colour)
    {
        for (int i = 0; i < 6; i++)
        {
            faceSub[i] = sub;
            faceColour[i] = colour;
        }
    }

    public void Face(int face, int sub, Color32 colour)
    {
        faceSub[face] = sub;
        faceColour[face] = colour;
    }

    public void Hide(int face)
    {
        faceSub[face] = -1;
    }

    public static int FaceOf(Vector3 direction)
    {
        int best = 0;
        float bestDot = float.MinValue;
        for (int i = 0; i < 6; i++)
        {
            float dot = Vector3.Dot(FaceNormals[i], direction);
            if (dot > bestDot)
            {
                bestDot = dot;
                best = i;
            }
        }
        return best;
    }

    public void Box(Vector3 centre, Vector3 size, int sub, Color32 colour)
    {
        Paint(sub, colour);
        Box(Matrix4x4.Translate(centre), size, false);
    }

    public void Box(Matrix4x4 transform, Vector3 size, int sub, Color32 colour, bool localUV = false)
    {
        Paint(sub, colour);
        Box(transform, size, localUV);
    }

    /// <summary>Emits a box using the face materials set by Paint and Face. Local UVs follow the box's own axes, for sloped pieces such as roof planes.</summary>
    public void Box(Matrix4x4 transform, Vector3 size, bool localUV)
    {
        if (!enabled)
        {
            return;
        }

        Vector3 h = size * 0.5f;
        Vector2 offset = new Vector2(transform.m03 + transform.m23, transform.m13);
        for (int f = 0; f < 6; f++)
        {
            int sub = faceSub[f];
            if (sub < 0)
            {
                continue;
            }

            Vector3 n = FaceNormals[f];
            Vector3 u = Mathf.Abs(n.y) > 0.5f ? Vector3.right : Vector3.Cross(Vector3.up, n);
            Vector3 v = Vector3.Cross(n, u);
            Vector3 centre = Vector3.Scale(n, h);
            float eu = Mathf.Abs(Vector3.Dot(u, h));
            float ev = Mathf.Abs(Vector3.Dot(v, h));
            Vector3 worldNormal = transform.MultiplyVector(n).normalized;
            float scale = uvScale[sub];
            int start = vertices.Count;

            for (int c = 0; c < 4; c++)
            {
                float su = c == 0 || c == 1 ? -eu : eu;
                float sv = c == 0 || c == 3 ? -ev : ev;
                Vector3 p = transform.MultiplyPoint3x4(centre + u * su + v * sv);
                vertices.Add(p);
                normals.Add(worldNormal);
                colours.Add(faceColour[f]);
                uvs.Add(localUV ? (new Vector2(su, sv) + offset) * scale : ProjectUV(p, worldNormal) * scale);
            }

            AddQuadIndices(sub, start, worldNormal);
        }
    }

    public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 facing, int sub, Color32 colour)
    {
        if (!enabled)
        {
            return;
        }

        Vector3 normal = Vector3.Cross(b - a, c - a).normalized;
        if (Vector3.Dot(normal, facing) < 0f)
        {
            normal = -normal;
        }

        int start = vertices.Count;
        float scale = uvScale[sub];
        AddVertex(a, normal, colour, scale);
        AddVertex(b, normal, colour, scale);
        AddVertex(c, normal, colour, scale);
        AddVertex(d, normal, colour, scale);
        AddQuadIndices(sub, start, normal);
    }

    public void Triangle(Vector3 a, Vector3 b, Vector3 c, Vector3 facing, int sub, Color32 colour)
    {
        if (!enabled)
        {
            return;
        }

        Vector3 normal = Vector3.Cross(b - a, c - a).normalized;
        bool flip = Vector3.Dot(normal, facing) < 0f;
        if (flip)
        {
            normal = -normal;
        }

        int start = vertices.Count;
        float scale = uvScale[sub];
        AddVertex(a, normal, colour, scale);
        AddVertex(flip ? c : b, normal, colour, scale);
        AddVertex(flip ? b : c, normal, colour, scale);
        List<int> list = triangles[sub];
        list.Add(start);
        list.Add(start + 1);
        list.Add(start + 2);
    }

    /// <summary>A triangular prism: the triangle a, b, c swept along extrude. The far triangle can take a different material.</summary>
    public void Prism(Vector3 a, Vector3 b, Vector3 c, Vector3 extrude, int sub, Color32 colour, int farSub, Color32 farColour)
    {
        Vector3 centroid = (a + b + c) / 3f + extrude * 0.5f;
        Triangle(a, b, c, -extrude, sub, colour);
        Triangle(a + extrude, b + extrude, c + extrude, extrude, farSub, farColour);
        Quad(a, b, b + extrude, a + extrude, (a + b) * 0.5f + extrude * 0.5f - centroid, sub, colour);
        Quad(b, c, c + extrude, b + extrude, (b + c) * 0.5f + extrude * 0.5f - centroid, sub, colour);
        Quad(c, a, a + extrude, c + extrude, (c + a) * 0.5f + extrude * 0.5f - centroid, sub, colour);
    }

    /// <summary>A capped cylinder along the transform's Y axis, centred on its origin.</summary>
    public void Cylinder(Matrix4x4 transform, float radius, float height, int sides, int sub, Color32 colour)
    {
        if (!enabled)
        {
            return;
        }

        float scale = uvScale[sub];
        float half = height * 0.5f;
        List<int> list = triangles[sub];
        Vector3 axis = transform.MultiplyVector(Vector3.up).normalized;

        for (int i = 0; i < sides; i++)
        {
            float a0 = Mathf.PI * 2f * i / sides;
            float a1 = Mathf.PI * 2f * (i + 1) / sides;
            Vector3 d0 = new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0));
            Vector3 d1 = new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1));
            Vector3 n0 = transform.MultiplyVector(d0).normalized;
            Vector3 n1 = transform.MultiplyVector(d1).normalized;
            Vector3 b0 = transform.MultiplyPoint3x4(d0 * radius - Vector3.up * half);
            Vector3 b1 = transform.MultiplyPoint3x4(d1 * radius - Vector3.up * half);
            Vector3 t0 = transform.MultiplyPoint3x4(d0 * radius + Vector3.up * half);
            Vector3 t1 = transform.MultiplyPoint3x4(d1 * radius + Vector3.up * half);
            float u0 = radius * a0;
            float u1 = radius * a1;

            int start = vertices.Count;
            AddVertex(b0, n0, colour, new Vector2(u0, -half) * scale);
            AddVertex(t0, n0, colour, new Vector2(u0, half) * scale);
            AddVertex(t1, n1, colour, new Vector2(u1, half) * scale);
            AddVertex(b1, n1, colour, new Vector2(u1, -half) * scale);
            AddQuadIndices(sub, start, (n0 + n1).normalized);

            Vector3 top = transform.MultiplyPoint3x4(Vector3.up * half);
            Vector3 bottom = transform.MultiplyPoint3x4(-Vector3.up * half);
            Triangle(top, t0, t1, axis, sub, colour);
            Triangle(bottom, b0, b1, -axis, sub, colour);
        }
    }

    void AddVertex(Vector3 p, Vector3 normal, Color32 colour, float scale)
    {
        AddVertex(p, normal, colour, ProjectUV(p, normal) * scale);
    }

    void AddVertex(Vector3 p, Vector3 normal, Color32 colour, Vector2 uv)
    {
        vertices.Add(p);
        normals.Add(normal);
        colours.Add(colour);
        uvs.Add(uv);
    }

    static Vector2 ProjectUV(Vector3 p, Vector3 n)
    {
        float ax = Mathf.Abs(n.x);
        float ay = Mathf.Abs(n.y);
        float az = Mathf.Abs(n.z);
        if (ay >= ax && ay >= az)
        {
            return new Vector2(p.x, p.z);
        }
        if (ax >= az)
        {
            return new Vector2(p.z, p.y);
        }
        return new Vector2(p.x, p.y);
    }

    void AddQuadIndices(int sub, int start, Vector3 normal)
    {
        Vector3 a = vertices[start];
        Vector3 b = vertices[start + 1];
        Vector3 c = vertices[start + 2];
        bool flip = Vector3.Dot(Vector3.Cross(b - a, c - a), normal) < 0f;
        List<int> list = triangles[sub];
        if (flip)
        {
            list.Add(start); list.Add(start + 2); list.Add(start + 1);
            list.Add(start); list.Add(start + 3); list.Add(start + 2);
        }
        else
        {
            list.Add(start); list.Add(start + 1); list.Add(start + 2);
            list.Add(start); list.Add(start + 2); list.Add(start + 3);
        }
    }

    /// <summary>Builds the mesh with one submesh per material actually used; usedSubs receives their indices in submesh order.</summary>
    public Mesh ToMesh(string name, List<int> usedSubs)
    {
        Mesh mesh = new Mesh { name = name };
        mesh.indexFormat = vertices.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
        mesh.SetVertices(vertices);
        mesh.SetNormals(normals);
        mesh.SetUVs(0, uvs);
        mesh.SetColors(colours);

        usedSubs.Clear();
        for (int i = 0; i < SubCount; i++)
        {
            if (triangles[i].Count > 0)
            {
                usedSubs.Add(i);
            }
        }

        mesh.subMeshCount = usedSubs.Count;
        for (int i = 0; i < usedSubs.Count; i++)
        {
            mesh.SetTriangles(triangles[usedSubs[i]], i);
        }

        mesh.RecalculateTangents();
        mesh.RecalculateBounds();
        return mesh;
    }
}
