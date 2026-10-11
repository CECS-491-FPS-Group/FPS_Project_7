using System.Collections.Generic;
using UnityEngine;

/// <summary>Generates tree meshes from a <see cref="TreeRecipe"/>. Each mesh has two submeshes: 0 is bark (or cactus skin), 1 is leaves, twigs or fronds. Vertex colour RGB carries tint and crown occlusion; alpha carries wind weight (0 rigid, 1 free).</summary>
public static class ProceduralTreeBuilder
{
    public const int LodCount = 3;

    static readonly float[] CardScale = { 1f, 1.35f, 1.9f };
    static readonly float[] CardShare = { 1f, 0.5f, 0.25f };
    static readonly int[] TrunkSides = { 8, 6, 4 };

    public sealed class Result
    {
        public Mesh[] Lods;
        public float Height;
        public float BaseRadius;
    }

    sealed class Builder
    {
        public readonly List<Vector3> Vertices = new List<Vector3>();
        public readonly List<Vector3> Normals = new List<Vector3>();
        public readonly List<Vector2> Uvs = new List<Vector2>();
        public readonly List<Color> Colours = new List<Color>();
        public readonly List<int> Bark = new List<int>();
        public readonly List<int> Leaves = new List<int>();

        public Mesh ToMesh(string name)
        {
            Mesh mesh = new Mesh { name = name, hideFlags = HideFlags.DontSave };
            mesh.indexFormat = Vertices.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
            mesh.SetVertices(Vertices);
            mesh.SetNormals(Normals);
            mesh.SetUVs(0, Uvs);
            mesh.SetColors(Colours);
            mesh.subMeshCount = 2;
            mesh.SetTriangles(Bark, 0);
            mesh.SetTriangles(Leaves, 1);
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }
    }

    public static Result Build(TreeRecipe recipe, int seed, int variant)
    {
        DeterministicRandom heightRng = new DeterministicRandom(DeterministicRandom.Hash((uint)seed, (uint)variant, 0x54524545u, 0u));
        float height = Mathf.Lerp(recipe.height.x, recipe.height.y, heightRng.NextFloat());
        float scale = height / 15f;
        float baseRadius = recipe.form == TreeForm.Cactus ? recipe.trunkRadius * height / 8f : recipe.trunkRadius * scale;

        Result result = new Result { Lods = new Mesh[LodCount], Height = height, BaseRadius = baseRadius };

        for (int lod = 0; lod < LodCount; lod++)
        {
            // Every LOD restarts from the same seed so coarser LODs keep the silhouette of the detailed one.
            DeterministicRandom rng = new DeterministicRandom(DeterministicRandom.Hash((uint)seed, (uint)variant, 0x54524546u, 0u));
            Builder builder = new Builder();

            switch (recipe.form)
            {
                case TreeForm.Conifer:
                    BuildConifer(builder, recipe, ref rng, height, baseRadius, lod);
                    break;
                case TreeForm.Broadleaf:
                    BuildBroadleaf(builder, recipe, ref rng, height, baseRadius, lod, true);
                    break;
                case TreeForm.Dead:
                    BuildBroadleaf(builder, recipe, ref rng, height, baseRadius, lod, false);
                    break;
                case TreeForm.Palm:
                    BuildPalm(builder, recipe, ref rng, height, baseRadius, lod);
                    break;
                case TreeForm.Cactus:
                    BuildCactus(builder, recipe, ref rng, height, baseRadius, lod);
                    break;
            }

            result.Lods[lod] = builder.ToMesh(recipe.name + " v" + variant + " LOD" + lod);
        }

        return result;
    }

    // ---------------------------------------------------------------- forms

    static void BuildConifer(Builder b, TreeRecipe recipe, ref DeterministicRandom rng, float height, float baseRadius, int lod)
    {
        Vector3 leanDir = RandomHorizontal(ref rng);
        Vector3[] spine = Spine(height, recipe.lean, leanDir, 10);
        Tube(b, spine, baseRadius, baseRadius * recipe.taper, TrunkSides[lod], recipe.barkTile, 0f, 0.25f);

        int whorls = Mathf.Max(1, Mathf.RoundToInt(recipe.branchCount * Mathf.Lerp(1f, 0.6f, lod / 2f)));
        int perWhorl = lod == 0 ? 6 : lod == 1 ? 5 : 4;
        float crownRadius = recipe.crownRadius * height / 15f;
        float golden = 137.5f;

        for (int w = 0; w < whorls; w++)
        {
            float t = Mathf.Lerp(recipe.crownStart, 0.97f, (w + 0.5f) / whorls) + rng.NextFloat(-0.015f, 0.015f);
            float crownT = Mathf.InverseLerp(recipe.crownStart, 1f, t);
            float length = crownRadius * Mathf.Pow(1f - crownT, 0.85f) + 0.35f * height / 15f;
            Vector3 origin = SpinePoint(spine, t);

            for (int k = 0; k < perWhorl; k++)
            {
                float azimuth = (w * golden + k * 360f / perWhorl + rng.NextFloat(-14f, 14f)) * Mathf.Deg2Rad;
                Vector3 horizontal = new Vector3(Mathf.Cos(azimuth), 0f, Mathf.Sin(azimuth));
                float droop = (recipe.droop * 38f + rng.NextFloat(-6f, 6f)) * Mathf.Deg2Rad;
                Vector3 direction = (horizontal * Mathf.Cos(droop) - Vector3.up * Mathf.Sin(droop)).normalized;
                Vector3 tip = origin + direction * length + Vector3.down * (length * length * 0.02f * recipe.droop);

                if (lod == 0)
                {
                    Tube(b, new[] { origin, Vector3.Lerp(origin, tip, 0.5f) + Vector3.up * 0.05f, tip }, baseRadius * 0.12f, 0.01f, 3, recipe.barkTile, 0.35f, 0.8f);
                }

                int cards = Mathf.Max(1, Mathf.RoundToInt(recipe.cardsPerBranch * CardShare[lod] * Mathf.Lerp(0.5f, 1f, 1f - crownT)));
                for (int c = 0; c < cards; c++)
                {
                    float s = Mathf.Lerp(0.25f, 1f, (c + 0.5f) / cards);
                    Vector3 centre = Vector3.Lerp(origin, tip, s);
                    float size = recipe.cardSize * CardScale[lod] * Mathf.Lerp(1f, 0.6f, crownT) * height / 15f;
                    Vector3 side = Vector3.Cross(Vector3.up, direction).normalized;
                    float roll = rng.NextFloat(-25f, 25f);
                    Vector3 planeSide = Quaternion.AngleAxis(roll, direction) * side;
                    Vector3 radial = (centre - SpinePoint(spine, t)).normalized;
                    Vector3 normal = (Vector3.Cross(direction, planeSide).normalized * (Vector3.Dot(Vector3.Cross(direction, planeSide), Vector3.up) < 0 ? -1f : 1f) + radial).normalized;
                    Card(b, centre + direction * size * 0.3f, direction, planeSide, size, size * 0.75f, normal, Tint(recipe, ref rng, Mathf.Lerp(0.7f, 1f, s)), Mathf.Lerp(0.6f, 1f, s));
                }
            }
        }

        // Leader at the very top.
        Vector3 top = spine[spine.Length - 1];
        float leader = recipe.cardSize * CardScale[lod] * 0.8f * height / 15f;
        for (int i = 0; i < 2; i++)
        {
            Vector3 side = Quaternion.Euler(0f, i * 90f, 0f) * Vector3.right;
            Card(b, top + Vector3.down * leader * 0.25f, Vector3.up, side, leader, leader * 0.6f, (side + Vector3.up).normalized, Tint(recipe, ref rng, 1f), 1f);
        }
    }

    static void BuildBroadleaf(Builder b, TreeRecipe recipe, ref DeterministicRandom rng, float height, float baseRadius, int lod, bool leaves)
    {
        Vector3 leanDir = RandomHorizontal(ref rng);
        float crownRadius = recipe.crownRadius * height / 15f;
        float trunkTop = leaves ? 0.82f : 0.9f;
        Vector3[] spine = Spine(height * trunkTop, recipe.lean, leanDir, 8);
        Tube(b, spine, baseRadius, baseRadius * Mathf.Max(recipe.taper, 0.25f), TrunkSides[lod], recipe.barkTile, 0f, 0.2f);

        Vector3 crownCentre = SpinePoint(spine, 1f) + Vector3.up * (crownRadius * 0.15f);
        int branches = Mathf.Max(1, Mathf.RoundToInt(recipe.branchCount * (lod == 2 ? 0.5f : 1f)));
        List<Vector3> tips = new List<Vector3>();

        for (int i = 0; i < branches; i++)
        {
            float t = Mathf.Lerp(recipe.crownStart / trunkTop, 1f, rng.NextFloat());
            t = Mathf.Clamp01(t);
            Vector3 origin = SpinePoint(spine, t);
            Vector3 horizontal = RandomHorizontal(ref rng);
            float rise = Mathf.Lerp(0.35f, 1.1f, rng.NextFloat()) * (1f - recipe.droop * 0.6f);
            Vector3 direction = (horizontal + Vector3.up * rise).normalized;
            float length = crownRadius * Mathf.Lerp(0.65f, 1.05f, rng.NextFloat()) * Mathf.Lerp(1.1f, 0.7f, t);
            Vector3 mid = origin + direction * length * 0.5f + Vector3.up * length * 0.12f;
            Vector3 tip = origin + direction * length + Vector3.down * length * recipe.droop * 0.25f;
            float radius = baseRadius * Mathf.Lerp(0.45f, 0.25f, t);

            Tube(b, new[] { origin, mid, tip }, radius, radius * 0.25f, lod == 0 ? 5 : 4, recipe.barkTile, 0.3f, 0.7f);
            tips.Add(tip);

            if (lod == 0 || !leaves)
            {
                int twigs = leaves ? 2 : 3;
                for (int s = 0; s < twigs; s++)
                {
                    Vector3 from = Vector3.Lerp(mid, tip, rng.NextFloat(0.1f, 0.8f));
                    Vector3 twigDir = (direction + RandomHorizontal(ref rng) * 0.8f + Vector3.up * 0.3f).normalized;
                    Vector3 twigTip = from + twigDir * length * Mathf.Lerp(0.3f, 0.5f, rng.NextFloat());
                    Tube(b, new[] { from, twigTip }, radius * 0.35f, radius * 0.08f, 3, recipe.barkTile, 0.6f, 0.9f);
                    tips.Add(twigTip);
                }
            }
        }

        if (!leaves)
        {
            return;
        }

        // Leaf clusters fill an ellipsoid shell around the branch tips; normals point outward from the crown centre
        // so the crown lights as one soft volume instead of a pile of flat cards.
        int clusters = Mathf.Max(4, Mathf.RoundToInt(branches * recipe.cardsPerBranch * 0.5f * CardShare[lod]));
        Vector3 radii = new Vector3(crownRadius, crownRadius * 0.8f, crownRadius);
        for (int i = 0; i < clusters; i++)
        {
            Vector3 anchor = tips[rng.NextInt(0, tips.Count)];
            Vector3 offset = RandomInsideSphere(ref rng);
            Vector3 position = Vector3.Lerp(anchor, crownCentre + Vector3.Scale(offset.normalized * Mathf.Lerp(0.55f, 1f, offset.magnitude), radii), 0.55f);
            Vector3 outward = (position - crownCentre).normalized;
            float shell = Mathf.Clamp01(Vector3.Scale(position - crownCentre, new Vector3(1f / radii.x, 1f / radii.y, 1f / radii.z)).magnitude);
            float size = recipe.cardSize * CardScale[lod] * Mathf.Lerp(0.85f, 1.15f, rng.NextFloat()) * height / 15f;
            Color tint = Tint(recipe, ref rng, Mathf.Lerp(0.55f, 1f, shell));

            Vector3 axis = RandomOnSphere(ref rng);
            for (int k = 0; k < 2; k++)
            {
                Vector3 along = Vector3.Cross(axis, k == 0 ? Vector3.up : Vector3.right).normalized;
                if (along.sqrMagnitude < 0.01f)
                {
                    along = Vector3.forward;
                }
                Vector3 across = Vector3.Cross(axis, along).normalized;
                Card(b, position, along, across, size, size, (outward * 0.75f + Vector3.up * 0.25f).normalized, tint, 1f);
            }
        }
    }

    static void BuildPalm(Builder b, TreeRecipe recipe, ref DeterministicRandom rng, float height, float baseRadius, int lod)
    {
        Vector3 leanDir = RandomHorizontal(ref rng);
        Vector3[] spine = Spine(height, recipe.lean, leanDir, 14);
        Tube(b, spine, baseRadius * 1.25f, baseRadius * recipe.taper, TrunkSides[lod], recipe.barkTile, 0f, 0.35f);

        Vector3 top = spine[spine.Length - 1];
        int fronds = Mathf.Max(4, Mathf.RoundToInt(recipe.branchCount * (lod == 2 ? 0.6f : 1f)));
        float frondLength = recipe.crownRadius * height / 12f;
        int stations = Mathf.Max(3, Mathf.RoundToInt(recipe.cardsPerBranch * 2f * CardShare[lod]));

        for (int f = 0; f < fronds; f++)
        {
            float azimuth = (f * 360f / fronds + rng.NextFloat(-12f, 12f)) * Mathf.Deg2Rad;
            Vector3 horizontal = new Vector3(Mathf.Cos(azimuth), 0f, Mathf.Sin(azimuth));
            float lift = Mathf.Lerp(0.15f, 0.9f, rng.NextFloat());
            float length = frondLength * Mathf.Lerp(0.8f, 1.1f, rng.NextFloat());
            Vector3 side = Vector3.Cross(Vector3.up, horizontal).normalized;
            Color tint = Tint(recipe, ref rng, 1f);

            Vector3 previous = top;
            for (int s = 1; s <= stations; s++)
            {
                float u = s / (float)stations;
                // Arcs up and out, then falls under its own weight.
                Vector3 point = top + horizontal * (u * length) + Vector3.up * (lift * length * u - (0.55f + recipe.droop) * length * u * u);
                Vector3 along = (point - previous).normalized;
                float leaflet = Mathf.Lerp(0.95f, 0.25f, u) * length * 0.28f * CardScale[lod];
                float width = 0.12f * CardScale[lod] * length / 4f;

                for (int sideSign = -1; sideSign <= 1; sideSign += 2)
                {
                    Vector3 outward = (side * sideSign * 0.85f + along * 0.35f + Vector3.down * 0.35f).normalized;
                    Vector3 across = Vector3.Cross(outward, Vector3.up).normalized;
                    Vector3 centre = Vector3.Lerp(previous, point, 0.5f) + outward * leaflet * 0.5f;
                    Card(b, centre, outward, across, leaflet, width, (Vector3.up + outward * 0.3f).normalized, tint, Mathf.Lerp(0.7f, 1f, u));
                }

                previous = point;
            }
        }
    }

    static void BuildCactus(Builder b, TreeRecipe recipe, ref DeterministicRandom rng, float height, float radius, int lod)
    {
        int sides = lod == 0 ? 28 : lod == 1 ? 16 : 8;
        Vector3[] spine = Spine(height, recipe.lean, RandomHorizontal(ref rng), 8);
        RibbedColumn(b, spine, radius, sides, recipe.barkTile, 0f);

        int arms = Mathf.Clamp(recipe.branchCount, 0, 4);
        float golden = rng.NextFloat() * 360f;
        for (int a = 0; a < arms; a++)
        {
            if (!rng.NextChance(0.8f))
            {
                continue;
            }

            float t = Mathf.Lerp(0.3f, 0.6f, rng.NextFloat());
            Vector3 origin = SpinePoint(spine, t);
            float azimuth = (golden + a * 137.5f) * Mathf.Deg2Rad;
            Vector3 outward = new Vector3(Mathf.Cos(azimuth), 0f, Mathf.Sin(azimuth));
            float reach = radius * Mathf.Lerp(2.2f, 3.2f, rng.NextFloat());
            float climb = height * Mathf.Lerp(0.25f, 0.45f, rng.NextFloat());
            Vector3[] arm =
            {
                origin,
                origin + outward * reach * 0.6f + Vector3.up * radius * 0.2f,
                origin + outward * reach + Vector3.up * radius * 1.2f,
                origin + outward * reach + Vector3.up * climb
            };
            RibbedColumn(b, arm, radius * 0.7f, Mathf.Max(6, sides / 2 + 2), recipe.barkTile, 0.05f);
        }
    }

    // ---------------------------------------------------------------- primitives

    static Vector3[] Spine(float height, float lean, Vector3 leanDir, int segments)
    {
        Vector3[] points = new Vector3[segments + 1];
        for (int i = 0; i <= segments; i++)
        {
            float t = i / (float)segments;
            points[i] = Vector3.up * (height * t) + leanDir * (lean * height * t * t);
        }
        return points;
    }

    static Vector3 SpinePoint(Vector3[] spine, float t)
    {
        float scaled = Mathf.Clamp01(t) * (spine.Length - 1);
        int i = Mathf.Min((int)scaled, spine.Length - 2);
        return Vector3.Lerp(spine[i], spine[i + 1], scaled - i);
    }

    /// <summary>Tapered tube along a polyline, capped at the tip.</summary>
    static void Tube(Builder b, Vector3[] path, float startRadius, float endRadius, int sides, float barkTile, float windStart, float windEnd)
    {
        int rings = path.Length;
        int start = b.Vertices.Count;
        float travelled = 0f;
        Vector3 previousNormal = Vector3.right;

        for (int r = 0; r < rings; r++)
        {
            float t = r / (float)(rings - 1);
            Vector3 tangent = r < rings - 1 ? path[r + 1] - path[r] : path[r] - path[r - 1];
            tangent.Normalize();
            if (r > 0)
            {
                travelled += Vector3.Distance(path[r], path[r - 1]);
            }

            Vector3 normal = Vector3.Cross(tangent, Vector3.Cross(previousNormal, tangent)).normalized;
            if (normal.sqrMagnitude < 0.01f)
            {
                normal = Vector3.Cross(tangent, Vector3.forward).normalized;
            }
            previousNormal = normal;
            Vector3 binormal = Vector3.Cross(tangent, normal);

            float radius = Mathf.Lerp(startRadius, endRadius, t);
            float circumference = 2f * Mathf.PI * Mathf.Max(radius, 0.05f);
            float wind = Mathf.Lerp(windStart, windEnd, t * t);

            for (int s = 0; s <= sides; s++)
            {
                float angle = s / (float)sides * Mathf.PI * 2f;
                Vector3 direction = normal * Mathf.Cos(angle) + binormal * Mathf.Sin(angle);
                b.Vertices.Add(path[r] + direction * radius);
                b.Normals.Add(direction);
                b.Uvs.Add(new Vector2(s / (float)sides * Mathf.Max(1f, Mathf.Round(circumference / barkTile)), travelled / barkTile));
                b.Colours.Add(new Color(1f, 1f, 1f, wind));
            }
        }

        int stride = sides + 1;
        for (int r = 0; r < rings - 1; r++)
        {
            for (int s = 0; s < sides; s++)
            {
                int a = start + r * stride + s;
                int c = a + stride;
                b.Bark.Add(a); b.Bark.Add(c); b.Bark.Add(a + 1);
                b.Bark.Add(a + 1); b.Bark.Add(c); b.Bark.Add(c + 1);
            }
        }
    }

    /// <summary>Cactus column: a tube with vertical ribs and a rounded top.</summary>
    static void RibbedColumn(Builder b, Vector3[] path, float radius, int sides, float tile, float wind)
    {
        const int ribs = 12;
        const int capRings = 4;
        List<Vector3> extended = new List<Vector3>(path);
        Vector3 end = path[path.Length - 1];
        Vector3 endDir = (path[path.Length - 1] - path[path.Length - 2]).normalized;
        int start = b.Vertices.Count;
        int totalRings = path.Length + capRings;
        float travelled = 0f;

        for (int r = 0; r < totalRings; r++)
        {
            Vector3 centre;
            Vector3 tangent;
            float ringRadius = radius;
            if (r < path.Length)
            {
                centre = path[r];
                tangent = r < path.Length - 1 ? (path[r + 1] - path[r]).normalized : endDir;
                if (r > 0)
                {
                    travelled += Vector3.Distance(path[r], path[r - 1]);
                }
            }
            else
            {
                float k = (r - path.Length + 1) / (float)capRings;
                float angle = k * Mathf.PI * 0.5f;
                centre = end + endDir * radius * Mathf.Sin(angle);
                ringRadius = radius * Mathf.Cos(angle);
                tangent = endDir;
                travelled += radius * 0.4f;
            }

            Vector3 normal = Vector3.Cross(tangent, Mathf.Abs(tangent.y) > 0.9f ? Vector3.forward : Vector3.up).normalized;
            Vector3 binormal = Vector3.Cross(tangent, normal);

            for (int s = 0; s <= sides; s++)
            {
                float angle = s / (float)sides * Mathf.PI * 2f;
                float rib = 1f + 0.09f * Mathf.Cos(angle * ribs);
                Vector3 direction = normal * Mathf.Cos(angle) + binormal * Mathf.Sin(angle);
                b.Vertices.Add(centre + direction * ringRadius * rib);
                Vector3 ribNormal = (direction + Vector3.Cross(tangent, direction) * 0.35f * Mathf.Sin(angle * ribs)).normalized;
                b.Normals.Add(ribNormal);
                b.Uvs.Add(new Vector2(s / (float)sides * 3f, travelled / tile));
                float groove = 0.75f + 0.25f * (0.5f + 0.5f * Mathf.Cos(angle * ribs));
                b.Colours.Add(new Color(groove, groove, groove, wind));
            }
        }

        int stride = sides + 1;
        for (int r = 0; r < totalRings - 1; r++)
        {
            for (int s = 0; s < sides; s++)
            {
                int a = start + r * stride + s;
                int c = a + stride;
                b.Bark.Add(a); b.Bark.Add(c); b.Bark.Add(a + 1);
                b.Bark.Add(a + 1); b.Bark.Add(c); b.Bark.Add(c + 1);
            }
        }
    }

    /// <summary>A quad with its V axis along <paramref name="along"/>, drawn double-sided by the foliage shader.</summary>
    static void Card(Builder b, Vector3 centre, Vector3 along, Vector3 across, float length, float width, Vector3 normal, Color tint, float wind)
    {
        Vector3 halfAlong = along.normalized * length * 0.5f;
        Vector3 halfAcross = across.normalized * width * 0.5f;
        int start = b.Vertices.Count;

        b.Vertices.Add(centre - halfAlong - halfAcross);
        b.Vertices.Add(centre - halfAlong + halfAcross);
        b.Vertices.Add(centre + halfAlong + halfAcross);
        b.Vertices.Add(centre + halfAlong - halfAcross);
        b.Uvs.Add(new Vector2(0f, 0f));
        b.Uvs.Add(new Vector2(1f, 0f));
        b.Uvs.Add(new Vector2(1f, 1f));
        b.Uvs.Add(new Vector2(0f, 1f));

        for (int i = 0; i < 4; i++)
        {
            b.Normals.Add(normal);
            float w = i < 2 ? wind * 0.75f : wind;
            b.Colours.Add(new Color(tint.r, tint.g, tint.b, w));
        }

        b.Leaves.Add(start); b.Leaves.Add(start + 1); b.Leaves.Add(start + 2);
        b.Leaves.Add(start); b.Leaves.Add(start + 2); b.Leaves.Add(start + 3);
    }

    static Color Tint(TreeRecipe recipe, ref DeterministicRandom rng, float occlusion)
    {
        float variation = recipe.leafTintVariation;
        float r = 1f + rng.NextFloat(-variation, variation);
        float g = 1f + rng.NextFloat(-variation, variation) * 0.6f;
        float bl = 1f + rng.NextFloat(-variation, variation);
        return new Color(r * occlusion, g * occlusion, bl * occlusion, 1f);
    }

    static Vector3 RandomHorizontal(ref DeterministicRandom rng)
    {
        float angle = rng.NextFloat() * Mathf.PI * 2f;
        return new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
    }

    static Vector3 RandomOnSphere(ref DeterministicRandom rng)
    {
        float z = rng.NextFloat(-1f, 1f);
        float angle = rng.NextFloat() * Mathf.PI * 2f;
        float r = Mathf.Sqrt(1f - z * z);
        return new Vector3(r * Mathf.Cos(angle), z, r * Mathf.Sin(angle));
    }

    static Vector3 RandomInsideSphere(ref DeterministicRandom rng)
    {
        return RandomOnSphere(ref rng) * Mathf.Pow(rng.NextFloat(), 1f / 3f);
    }
}
