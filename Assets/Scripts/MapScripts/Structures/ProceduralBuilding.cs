using System.Collections.Generic;
using UnityEngine;

/// <summary>Builds an enterable building from boxes: walls with door and window openings, floor slabs with a stairwell, solid stairs, a flat or pitched roof, and optional ruin damage. Everything is seeded so every client builds the same thing, and every solid piece gets a box collider.</summary>
public static class ProceduralBuilding
{
    const int WallSub = 0;
    const int FloorSub = 1;
    const int RoofSub = 2;
    const float SlabThickness = 0.22f;
    const float GroundOffset = 0.2f;
    const float StairWidth = 1.25f;
    const float StairRun = 0.3f;
    const float MaxRise = 0.24f;

    struct Opening
    {
        public float Centre;
        public float Width;
        public float Bottom;
        public float Top;
    }

    /// <summary>Footprint is the building's local X (width) and Z (depth) size; +Z is the front with the main door.</summary>
    public static GameObject Build(Transform parent, Vector3 position, float yaw, Vector2 footprint, BuildingStyle style,
        ref DeterministicRandom rng, int layer, bool renders, List<Mesh> createdMeshes)
    {
        GameObject root = new GameObject("Building");
        root.layer = layer;
        root.isStatic = true;
        root.transform.SetParent(parent, false);
        root.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));

        BoxMeshBuilder builder = new BoxMeshBuilder(style.textureScale);
        List<Bounds> colliders = new List<Bounds>();

        float width = Mathf.Max(3f, footprint.x);
        float depth = Mathf.Max(3f, footprint.y);
        float t = style.wallThickness;
        float storey = style.floorHeight;
        float ruin = style.ruin;

        int floors = rng.NextInt(style.floors.x, style.floors.y + 1);
        int steps = Mathf.CeilToInt(storey / MaxRise);
        float stairLength = steps * StairRun;
        bool roomForStairs = depth - 2f * t >= stairLength + 1.6f && width - 2f * t >= StairWidth + 2.5f;
        if (!roomForStairs)
        {
            floors = 1;
        }

        // Foundation sinks into the pad so slight slopes never show a gap.
        AddSolid(builder, colliders, new Vector3(0f, GroundOffset * 0.5f - 0.6f, 0f), new Vector3(width, 1.2f + GroundOffset, depth), WallSub);

        float holeX1 = width * 0.5f - t;
        float holeX0 = holeX1 - StairWidth;
        float holeZ0 = -depth * 0.5f + t + 0.2f;
        float holeZ1 = holeZ0 + stairLength;

        for (int f = 0; f < floors; f++)
        {
            float baseY = GroundOffset + f * storey;
            float damage = ruin <= 0f ? 0f : ruin * (0.35f + 0.65f * (f + 1) / floors);
            bool ground = f == 0;

            BuildWalls(builder, colliders, width, depth, t, baseY, storey, ground, style, damage, ref rng);

            if (f > 0)
            {
                BuildSlab(builder, colliders, width, depth, t, baseY - SlabThickness, true, holeX0, holeX1, holeZ0, holeZ1 + 0.25f, damage, ref rng);
            }

            if (f < floors - 1)
            {
                float rise = storey / steps;
                for (int s = 0; s < steps; s++)
                {
                    float top = baseY + (s + 1) * rise;
                    Vector3 centre = new Vector3((holeX0 + holeX1) * 0.5f, (baseY + top) * 0.5f, holeZ0 + (s + 0.5f) * StairRun);
                    AddSolid(builder, colliders, centre, new Vector3(StairWidth, top - baseY, StairRun), FloorSub);
                }
            }
        }

        float roofY = GroundOffset + floors * storey;
        bool collapsedRoof = ruin > 0f && rng.NextChance(ruin * 0.65f);
        bool gable = !collapsedRoof && ruin < 0.35f && rng.NextChance(style.gableChance);

        if (!collapsedRoof)
        {
            BuildSlab(builder, colliders, width, depth, t, roofY - SlabThickness, false, 0f, 0f, 0f, 0f, ruin * 0.5f, ref rng);
        }

        if (gable)
        {
            BuildGable(builder, root.transform, width, depth, roofY, style, layer);
        }
        else if (!collapsedRoof)
        {
            BuildParapet(builder, colliders, width, depth, t, roofY, ruin, ref rng);
        }

        if (ruin > 0f)
        {
            ScatterRubble(builder, root.transform, width, depth, floors, style, ref rng, layer);
        }

        for (int i = 0; i < colliders.Count; i++)
        {
            BoxCollider box = root.AddComponent<BoxCollider>();
            box.center = colliders[i].center;
            box.size = colliders[i].size;
        }

        if (renders)
        {
            Mesh mesh = builder.ToMesh("Building");
            if (createdMeshes != null)
            {
                createdMeshes.Add(mesh);
            }

            Material wall = style.wallMaterials != null && style.wallMaterials.Length > 0
                ? style.wallMaterials[rng.NextInt(0, style.wallMaterials.Length)]
                : null;
            Material floor = style.floorMaterial != null ? style.floorMaterial : wall;
            Material roof = style.roofMaterial != null ? style.roofMaterial : wall;

            root.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer renderer = root.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = new[] { wall, floor, roof };
        }

        return root;
    }

    static void BuildWalls(BoxMeshBuilder builder, List<Bounds> colliders, float width, float depth, float t, float baseY, float height,
        bool ground, BuildingStyle style, float damage, ref DeterministicRandom rng)
    {
        float halfW = width * 0.5f;
        float halfD = depth * 0.5f;

        // Front and back span the full width; the sides fit between them.
        List<Opening> front = Openings(width, ground, true, style, ref rng);
        List<Opening> back = Openings(width, ground && rng.NextChance(style.backDoorChance), true, style, ref rng);
        List<Opening> left = Openings(depth - 2f * t, false, false, style, ref rng);
        List<Opening> right = Openings(depth - 2f * t, false, false, style, ref rng);

        BuildWall(builder, colliders, new Vector3(-halfW, baseY, halfD - t), Vector3.right, width, height, t, front, damage, ref rng);
        BuildWall(builder, colliders, new Vector3(-halfW, baseY, -halfD), Vector3.right, width, height, t, back, damage, ref rng);
        BuildWall(builder, colliders, new Vector3(-halfW, baseY, -halfD + t), Vector3.forward, depth - 2f * t, height, t, left, damage, ref rng);
        BuildWall(builder, colliders, new Vector3(halfW - t, baseY, -halfD + t), Vector3.forward, depth - 2f * t, height, t, right, damage, ref rng);
    }

    static List<Opening> Openings(float length, bool door, bool allowDoor, BuildingStyle style, ref DeterministicRandom rng)
    {
        List<Opening> openings = new List<Opening>();
        int count = Mathf.FloorToInt((length - 1.2f) / style.windowSpacing);
        float start = (length - count * style.windowSpacing) * 0.5f + style.windowSpacing * 0.5f;
        float doorCentre = length * 0.5f;

        if (door && allowDoor)
        {
            openings.Add(new Opening { Centre = doorCentre, Width = style.doorSize.x, Bottom = 0f, Top = style.doorSize.y });
        }

        for (int i = 0; i < count; i++)
        {
            float centre = start + i * style.windowSpacing;
            bool blank = rng.NextChance(style.blankWindowChance);
            if (blank)
            {
                continue;
            }

            if (door && allowDoor && Mathf.Abs(centre - doorCentre) < (style.doorSize.x + style.windowSize.x) * 0.5f + 0.4f)
            {
                continue;
            }

            openings.Add(new Opening
            {
                Centre = centre,
                Width = style.windowSize.x,
                Bottom = style.windowSill,
                Top = style.windowSill + style.windowSize.y
            });
        }

        openings.Sort((a, b) => a.Centre.CompareTo(b.Centre));
        return openings;
    }

    /// <summary>A wall runs from <paramref name="start"/> along <paramref name="axis"/> with its thickness on the positive side of the other horizontal axis.</summary>
    static void BuildWall(BoxMeshBuilder builder, List<Bounds> colliders, Vector3 start, Vector3 axis, float length, float height, float t,
        List<Opening> openings, float damage, ref DeterministicRandom rng)
    {
        float cursor = 0f;
        for (int i = 0; i <= openings.Count; i++)
        {
            float pierEnd = i < openings.Count ? openings[i].Centre - openings[i].Width * 0.5f : length;
            if (pierEnd - cursor > 0.02f)
            {
                WallPiece(builder, colliders, start, axis, cursor, pierEnd, 0f, height, t, damage, true, ref rng);
            }

            if (i == openings.Count)
            {
                break;
            }

            Opening opening = openings[i];
            float o0 = opening.Centre - opening.Width * 0.5f;
            float o1 = opening.Centre + opening.Width * 0.5f;
            if (opening.Bottom > 0.01f)
            {
                WallPiece(builder, colliders, start, axis, o0, o1, 0f, opening.Bottom, t, damage * 0.5f, false, ref rng);
            }
            if (opening.Top < height - 0.01f)
            {
                WallPiece(builder, colliders, start, axis, o0, o1, opening.Top, height, t, damage, false, ref rng);
            }
            cursor = o1;
        }
    }

    static void WallPiece(BoxMeshBuilder builder, List<Bounds> colliders, Vector3 start, Vector3 axis, float u0, float u1, float v0, float v1,
        float t, float damage, bool pier, ref DeterministicRandom rng)
    {
        if (damage > 0f)
        {
            if (rng.NextChance(damage * 0.3f))
            {
                return;
            }

            if (pier && rng.NextChance(damage * 0.55f))
            {
                v1 = v0 + (v1 - v0) * Mathf.Lerp(0.3f, 0.9f, rng.NextFloat());
            }
        }

        bool alongX = Mathf.Abs(axis.x) > 0.5f;
        float uMid = (u0 + u1) * 0.5f;
        float du = u1 - u0;
        Vector3 centre = start + axis * uMid + Vector3.up * ((v0 + v1) * 0.5f) + (alongX ? Vector3.forward : Vector3.right) * (t * 0.5f);
        Vector3 size = alongX ? new Vector3(du, v1 - v0, t) : new Vector3(t, v1 - v0, du);
        AddSolid(builder, colliders, centre, size, WallSub);
    }

    static void BuildSlab(BoxMeshBuilder builder, List<Bounds> colliders, float width, float depth, float t, float bottom, bool hole,
        float holeX0, float holeX1, float holeZ0, float holeZ1, float damage, ref DeterministicRandom rng)
    {
        float halfW = width * 0.5f - t;
        float halfD = depth * 0.5f - t;
        float y = bottom + SlabThickness * 0.5f;

        if (!hole)
        {
            SlabStrips(builder, colliders, -halfW, halfW, -halfD, halfD, y, damage, ref rng);
            return;
        }

        SlabStrips(builder, colliders, -halfW, holeX0, -halfD, halfD, y, damage, ref rng);
        // The landing at the top of the stairs is never removed, so upper floors stay reachable.
        AddSolid(builder, colliders, new Vector3((holeX0 + holeX1) * 0.5f, y, (holeZ1 + halfD) * 0.5f), new Vector3(holeX1 - holeX0, SlabThickness, halfD - holeZ1), FloorSub);
        if (holeZ0 > -halfD + 0.05f)
        {
            AddSolid(builder, colliders, new Vector3((holeX0 + holeX1) * 0.5f, y, (holeZ0 - halfD) * 0.5f), new Vector3(holeX1 - holeX0, SlabThickness, holeZ0 + halfD), FloorSub);
        }
    }

    static void SlabStrips(BoxMeshBuilder builder, List<Bounds> colliders, float x0, float x1, float z0, float z1, float y, float damage, ref DeterministicRandom rng)
    {
        float span = x1 - x0;
        if (span <= 0.05f)
        {
            return;
        }

        int strips = damage > 0f ? Mathf.Max(1, Mathf.RoundToInt(span / 3f)) : 1;
        float stripWidth = span / strips;
        for (int i = 0; i < strips; i++)
        {
            if (damage > 0f && rng.NextChance(damage * 0.35f))
            {
                continue;
            }

            float a = x0 + i * stripWidth;
            AddSolid(builder, colliders, new Vector3(a + stripWidth * 0.5f, y, (z0 + z1) * 0.5f), new Vector3(stripWidth, SlabThickness, z1 - z0), FloorSub);
        }
    }

    static void BuildParapet(BoxMeshBuilder builder, List<Bounds> colliders, float width, float depth, float t, float roofY, float ruin, ref DeterministicRandom rng)
    {
        const float height = 0.85f;
        List<Opening> none = new List<Opening>();
        float halfW = width * 0.5f;
        float halfD = depth * 0.5f;
        BuildWall(builder, colliders, new Vector3(-halfW, roofY, halfD - t), Vector3.right, width, height, t, none, ruin, ref rng);
        BuildWall(builder, colliders, new Vector3(-halfW, roofY, -halfD), Vector3.right, width, height, t, none, ruin, ref rng);
        BuildWall(builder, colliders, new Vector3(-halfW, roofY, -halfD + t), Vector3.forward, depth - 2f * t, height, t, none, ruin, ref rng);
        BuildWall(builder, colliders, new Vector3(halfW - t, roofY, -halfD + t), Vector3.forward, depth - 2f * t, height, t, none, ruin, ref rng);
    }

    static void BuildGable(BoxMeshBuilder builder, Transform root, float width, float depth, float roofY, BuildingStyle style, int layer)
    {
        const float overhang = 0.35f;
        const float thickness = 0.16f;
        bool ridgeAlongX = width >= depth;
        float span = ridgeAlongX ? depth : width;
        float length = (ridgeAlongX ? width : depth) + overhang * 2f;
        float halfSpan = span * 0.5f + overhang;
        float rise = Mathf.Min(width, depth) * style.gablePitch;
        float slope = Mathf.Sqrt(halfSpan * halfSpan + rise * rise);
        float angle = Mathf.Atan2(rise, halfSpan) * Mathf.Rad2Deg;

        for (int side = -1; side <= 1; side += 2)
        {
            Vector3 centre;
            Quaternion rotation;
            Vector3 size;
            if (ridgeAlongX)
            {
                centre = new Vector3(0f, roofY + rise * 0.5f, side * halfSpan * 0.5f);
                rotation = Quaternion.Euler(side * angle, 0f, 0f);
                size = new Vector3(length, thickness, slope);
            }
            else
            {
                centre = new Vector3(side * halfSpan * 0.5f, roofY + rise * 0.5f, 0f);
                rotation = Quaternion.Euler(0f, 0f, -side * angle);
                size = new Vector3(slope, thickness, length);
            }

            builder.AddBox(Matrix4x4.TRS(centre, rotation, Vector3.one), size, RoofSub);

            GameObject plane = new GameObject("Roof");
            plane.layer = layer;
            plane.isStatic = true;
            plane.transform.SetParent(root, false);
            plane.transform.localPosition = centre;
            plane.transform.localRotation = rotation;
            plane.AddComponent<BoxCollider>().size = size;
        }

        // Gable end triangles close the roof space.
        float hw = width * 0.5f;
        float hd = depth * 0.5f;
        if (ridgeAlongX)
        {
            builder.AddTriangle(new Vector3(-hw, roofY, -hd), new Vector3(-hw, roofY, hd), new Vector3(-hw, roofY + rise, 0f), WallSub);
            builder.AddTriangle(new Vector3(hw, roofY, hd), new Vector3(hw, roofY, -hd), new Vector3(hw, roofY + rise, 0f), WallSub);
        }
        else
        {
            builder.AddTriangle(new Vector3(hw, roofY, -hd), new Vector3(-hw, roofY, -hd), new Vector3(0f, roofY + rise, -hd), WallSub);
            builder.AddTriangle(new Vector3(-hw, roofY, hd), new Vector3(hw, roofY, hd), new Vector3(0f, roofY + rise, hd), WallSub);
        }
    }

    static void ScatterRubble(BoxMeshBuilder builder, Transform root, float width, float depth, int floors, BuildingStyle style, ref DeterministicRandom rng, int layer)
    {
        int count = Mathf.RoundToInt(style.rubblePerFloor * floors * style.ruin);
        for (int i = 0; i < count; i++)
        {
            float size = Mathf.Lerp(0.3f, 1.3f, rng.NextFloat() * rng.NextFloat());
            Vector3 extent = new Vector3(size * Mathf.Lerp(0.7f, 1.6f, rng.NextFloat()), size * Mathf.Lerp(0.35f, 0.8f, rng.NextFloat()), size);

            // Rubble falls mostly outside the walls, some inside.
            float x = (rng.NextFloat() * 2f - 1f) * (width * 0.5f + 2.5f);
            float z = (rng.NextFloat() * 2f - 1f) * (depth * 0.5f + 2.5f);
            Vector3 centre = new Vector3(x, GroundOffset + extent.y * 0.3f, z);
            Quaternion rotation = Quaternion.Euler(rng.NextFloat() * 25f, rng.NextFloat() * 360f, rng.NextFloat() * 25f);

            builder.AddBox(Matrix4x4.TRS(centre, rotation, Vector3.one), extent, WallSub);

            if (size > 0.6f)
            {
                GameObject piece = new GameObject("Rubble");
                piece.layer = layer;
                piece.isStatic = true;
                piece.transform.SetParent(root, false);
                piece.transform.localPosition = centre;
                piece.transform.localRotation = rotation;
                piece.AddComponent<BoxCollider>().size = extent;
            }
        }
    }

    static void AddSolid(BoxMeshBuilder builder, List<Bounds> colliders, Vector3 centre, Vector3 size, int submesh)
    {
        if (size.x <= 0.01f || size.y <= 0.01f || size.z <= 0.01f)
        {
            return;
        }

        builder.AddBox(Matrix4x4.Translate(centre), size, submesh);
        colliders.Add(new Bounds(centre, size));
    }

    /// <summary>Accumulates boxes into a three-submesh mesh with metre-based UVs, so brick and plaster tile at real scale and line up across pieces.</summary>
    sealed class BoxMeshBuilder
    {
        readonly List<Vector3> vertices = new List<Vector3>();
        readonly List<Vector3> normals = new List<Vector3>();
        readonly List<Vector2> uvs = new List<Vector2>();
        readonly List<int>[] triangles = { new List<int>(), new List<int>(), new List<int>() };
        readonly float uvScale;

        static readonly Vector3[] FaceNormals = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };

        public BoxMeshBuilder(float textureScale)
        {
            uvScale = 1f / Mathf.Max(0.25f, textureScale);
        }

        public void AddBox(Matrix4x4 transform, Vector3 size, int submesh)
        {
            Vector3 h = size * 0.5f;
            for (int f = 0; f < FaceNormals.Length; f++)
            {
                Vector3 n = FaceNormals[f];
                Vector3 u = Mathf.Abs(n.y) > 0.5f ? Vector3.right : Vector3.Cross(Vector3.up, n);
                Vector3 v = Vector3.Cross(n, u);
                Vector3 centre = Vector3.Scale(n, h);
                float eu = Mathf.Abs(Vector3.Dot(u, h));
                float ev = Mathf.Abs(Vector3.Dot(v, h));

                Vector3[] corners =
                {
                    centre - u * eu - v * ev,
                    centre - u * eu + v * ev,
                    centre + u * eu + v * ev,
                    centre + u * eu - v * ev
                };

                Vector3 worldNormal = transform.MultiplyVector(n).normalized;
                int start = vertices.Count;
                for (int c = 0; c < 4; c++)
                {
                    Vector3 p = transform.MultiplyPoint3x4(corners[c]);
                    vertices.Add(p);
                    normals.Add(worldNormal);
                    uvs.Add(ProjectUV(p, worldNormal));
                }

                Vector3 a = vertices[start];
                Vector3 b = vertices[start + 1];
                Vector3 c2 = vertices[start + 2];
                bool flip = Vector3.Dot(Vector3.Cross(b - a, c2 - a), worldNormal) < 0f;
                AddQuadIndices(submesh, start, flip);
            }
        }

        public void AddTriangle(Vector3 a, Vector3 b, Vector3 c, int submesh)
        {
            Vector3 normal = Vector3.Cross(b - a, c - a).normalized;
            for (int side = 0; side < 2; side++)
            {
                Vector3 n = side == 0 ? normal : -normal;
                int start = vertices.Count;
                vertices.Add(a);
                vertices.Add(side == 0 ? b : c);
                vertices.Add(side == 0 ? c : b);
                for (int i = 0; i < 3; i++)
                {
                    normals.Add(n);
                    uvs.Add(ProjectUV(vertices[start + i], n));
                }
                triangles[submesh].Add(start);
                triangles[submesh].Add(start + 1);
                triangles[submesh].Add(start + 2);
            }
        }

        Vector2 ProjectUV(Vector3 p, Vector3 n)
        {
            Vector3 a = new Vector3(Mathf.Abs(n.x), Mathf.Abs(n.y), Mathf.Abs(n.z));
            if (a.y >= a.x && a.y >= a.z)
            {
                return new Vector2(p.x, p.z) * uvScale;
            }
            if (a.x >= a.z)
            {
                return new Vector2(p.z, p.y) * uvScale;
            }
            return new Vector2(p.x, p.y) * uvScale;
        }

        void AddQuadIndices(int submesh, int start, bool flip)
        {
            List<int> list = triangles[submesh];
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

        public Mesh ToMesh(string name)
        {
            Mesh mesh = new Mesh { name = name };
            mesh.indexFormat = vertices.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.subMeshCount = 3;
            for (int i = 0; i < 3; i++)
            {
                mesh.SetTriangles(triangles[i], i);
            }
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
