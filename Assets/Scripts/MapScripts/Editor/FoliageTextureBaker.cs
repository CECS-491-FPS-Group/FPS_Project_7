using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>Builds dense foliage card textures from single CC0 sprites: a conifer frond from Poly Haven's pine twig, and a broadleaf cluster from the island tree's leaves. Fewer, fuller cards look better and draw faster than many sparse ones.</summary>
public static class FoliageTextureBaker
{
    const string SourceFolder = MapContentImporter.ContentRoot + "Foliage/Source/";
    const string OutputFolder = MapContentImporter.ContentRoot + "Foliage/";

    struct Sprite
    {
        public RectInt Rect;
        public bool[] Mask;
    }

    sealed class Canvas
    {
        public readonly int Width;
        public readonly int Height;
        public readonly Color[] Albedo;
        public readonly Vector3[] Normal;

        public Canvas(int width, int height)
        {
            Width = width;
            Height = height;
            Albedo = new Color[width * height];
            Normal = new Vector3[width * height];
            for (int i = 0; i < Normal.Length; i++)
            {
                Normal[i] = Vector3.forward;
                Albedo[i] = new Color(0f, 0f, 0f, 0f);
            }
        }
    }

    [MenuItem("Tools/Map/Content/Bake Foliage Textures")]
    public static void BakeAll()
    {
        BakeConiferFrond();
        BakeBroadleafCluster();
        BakeGrassCard();
        AssetDatabase.Refresh();
        Debug.Log("[FoliageTextureBaker] Wrote conifer frond and broadleaf cluster textures to " + OutputFolder);
    }

    static Texture2D Load(string name)
    {
        Texture2D texture = AssetDatabase.LoadAssetAtPath<Texture2D>(SourceFolder + name);
        if (texture == null)
        {
            throw new FileNotFoundException("Missing foliage source " + SourceFolder + name);
        }
        return texture;
    }

    /// <summary>A central stem with twig copies fanning out both sides, denser and shorter toward the tip, like a spruce or pine branch end.</summary>
    static void BakeConiferFrond()
    {
        Texture2D diffuse = Load("pine_tree_01_twig_diff_1k.jpg");
        Texture2D alpha = Load("pine_tree_01_twig_alpha_1k.png");
        Texture2D normal = Load("pine_tree_01_twig_nor_gl_1k.jpg");

        // The upright twig in the atlas's top-left island. Pixel rows count from the bottom in Unity.
        RectInt search = new RectInt(0, diffuse.height - 470, 262, 470);
        Sprite twig = ExtractLargestEnclosed(alpha, search);

        Canvas canvas = new Canvas(512, 1024);
        DeterministicRandom rng = new DeterministicRandom(0x46524F4Eu);

        // Stem from bottom centre to near the top.
        DrawStem(canvas, new Vector2(256f, 20f), new Vector2(256f, 960f), 3f, new Color(0.24f, 0.18f, 0.12f, 1f));

        // Back layer: shorter, darker twigs at steep angles fill the gaps.
        int pairs = 15;
        for (int layer = 0; layer < 2; layer++)
        {
            for (int i = 0; i < pairs; i++)
            {
                float t = (i + 0.5f + layer * 0.5f) / pairs;
                float y = Mathf.Lerp(50f, 930f, t);
                float length = Mathf.Lerp(250f, 140f, t) * (layer == 0 ? 0.75f : 1f);
                for (int side = -1; side <= 1; side += 2)
                {
                    float angle = side * Mathf.Lerp(60f, 38f, t) * (layer == 0 ? 0.6f : 1f) + rng.NextFloat(-7f, 7f);
                    float shade = layer == 0 ? Lerp(0.6f, 0.75f, rng.NextFloat()) : Lerp(0.85f, 1.05f, rng.NextFloat());
                    Stamp(canvas, diffuse, alpha, normal, twig, new Vector2(256f, y), angle, length, shade);
                }
            }
        }

        // A last twig continues the stem at the tip.
        Stamp(canvas, diffuse, alpha, normal, twig, new Vector2(256f, 820f), 0f, 190f, 1f);

        Save(canvas, OutputFolder + "ConiferFrond");
    }

    /// <summary>Leaves radiating from a few short twigs around a centre, filling most of a square card.</summary>
    static void BakeBroadleafCluster()
    {
        Texture2D diffuse = Load("island_tree_02_leaves_diff_1k.jpg");
        Texture2D alpha = Load("island_tree_02_leaves_alpha_1k.png");
        Texture2D normal = Load("island_tree_02_leaves_nor_gl_1k.jpg");

        List<Sprite> leaves = ExtractAll(alpha, 2500);
        if (leaves.Count == 0)
        {
            throw new System.InvalidOperationException("No leaf sprites found in the island tree leaf atlas.");
        }

        Canvas canvas = new Canvas(1024, 1024);
        DeterministicRandom rng = new DeterministicRandom(0x4C454146u);
        Vector2 centre = new Vector2(512f, 512f);

        for (int t = 0; t < 5; t++)
        {
            float angle = t * 72f + rng.NextFloat(-15f, 15f);
            Vector2 direction = Rotate(Vector2.up, angle);
            DrawStem(canvas, centre, centre + direction * 380f, 3.5f, new Color(0.27f, 0.21f, 0.15f, 1f));
        }

        // Many smaller leaves spread over the whole disc, centre included, so a crown made of these cards reads as foliage rather than
        // as a ring of rosettes.
        int count = 260;
        for (int i = 0; i < count; i++)
        {
            Sprite leaf = leaves[rng.NextInt(0, leaves.Count)];
            float radius = Mathf.Sqrt(rng.NextFloat()) * 370f;
            float theta = rng.NextFloat() * 360f;
            Vector2 anchor = centre + Rotate(Vector2.up, theta) * radius;
            // Leaves point outward with wide scatter; near the centre they point anywhere.
            float scatter = radius < 110f ? 180f : 65f;
            float angle = theta + rng.NextFloat(-scatter, scatter);
            float length = Mathf.Lerp(100f, 160f, rng.NextFloat());
            // Later leaves sit in front, so they are drawn a little brighter.
            float shade = Mathf.Lerp(0.7f, 1.05f, i / (float)count) * Lerp(0.92f, 1.04f, rng.NextFloat());
            Stamp(canvas, diffuse, alpha, normal, leaf, anchor, angle, length, shade);
        }

        Save(canvas, OutputFolder + "BroadleafCluster");
    }

    /// <summary>Many thin, curved, tapering blades in greyscale with alpha. The grass shader colours them per climate, so one texture serves meadow, marsh and desert tufts.</summary>
    static void BakeGrassCard()
    {
        const int width = 512;
        const int height = 512;
        Canvas canvas = new Canvas(width, height);
        DeterministicRandom rng = new DeterministicRandom(0x47524153u);

        int blades = 150;
        for (int i = 0; i < blades; i++)
        {
            // Taller blades toward the middle of the card, short ones at the sides, like a real tuft.
            float baseX = Mathf.Lerp(24f, width - 24f, rng.NextFloat());
            float centreBias = 1f - Mathf.Abs(baseX / width - 0.5f) * 1.2f;
            float bladeHeight = Mathf.Lerp(150f, 480f, rng.NextFloat() * 0.6f + centreBias * 0.4f);
            float baseWidth = Mathf.Lerp(3.5f, 8f, rng.NextFloat());
            float lean = rng.NextFloat(-0.35f, 0.35f) + (baseX / width - 0.5f) * 0.5f;
            float bend = rng.NextFloat(0.1f, 0.5f) * Mathf.Sign(lean == 0f ? 1f : lean);
            float shade = Mathf.Lerp(0.55f, 1f, rng.NextFloat());

            int steps = Mathf.CeilToInt(bladeHeight);
            for (int s = 0; s < steps; s++)
            {
                float t = s / bladeHeight;
                float x = baseX + (lean * t + bend * t * t) * bladeHeight * 0.45f;
                float y = 2f + t * bladeHeight;
                float halfWidth = baseWidth * 0.5f * (1f - t * 0.92f);
                int minX = Mathf.Max(0, Mathf.FloorToInt(x - halfWidth - 1f));
                int maxX = Mathf.Min(width - 1, Mathf.CeilToInt(x + halfWidth + 1f));
                int row = Mathf.Clamp(Mathf.RoundToInt(y), 0, height - 1);

                for (int px = minX; px <= maxX; px++)
                {
                    float d = Mathf.Abs(px + 0.5f - x);
                    if (d > halfWidth + 0.5f)
                    {
                        continue;
                    }

                    // Midrib slightly lighter, edges darker, base in shadow.
                    float rib = 1f - Mathf.Clamp01(d / Mathf.Max(halfWidth, 0.5f)) * 0.35f;
                    float luminance = shade * rib * Mathf.Lerp(0.35f, 1f, Mathf.SmoothStep(0f, 1f, t * 1.4f));
                    int index = row * width + px;
                    if (canvas.Albedo[index].a > 0f && canvas.Albedo[index].r > luminance)
                    {
                        continue;
                    }
                    canvas.Albedo[index] = new Color(luminance, luminance, luminance, 1f);
                }
            }
        }

        Save(canvas, OutputFolder + "GrassBlades");
    }

    static float Lerp(float a, float b, float t)
    {
        return a + (b - a) * t;
    }

    static Vector2 Rotate(Vector2 v, float degrees)
    {
        float r = degrees * Mathf.Deg2Rad;
        float c = Mathf.Cos(r);
        float s = Mathf.Sin(r);
        return new Vector2(v.x * c - v.y * s, v.x * s + v.y * c);
    }

    /// <summary>Copies a sprite so its bottom-centre sits on <paramref name="anchor"/> and it points along <paramref name="angle"/> (0 = up), scaled to <paramref name="length"/> pixels tall. Normals are rotated with the sprite.</summary>
    static void Stamp(Canvas canvas, Texture2D diffuse, Texture2D alpha, Texture2D normal, Sprite sprite, Vector2 anchor, float angle, float length, float brightness)
    {
        RectInt rect = sprite.Rect;
        float scale = length / rect.height;
        float halfWidth = rect.width * 0.5f * scale;
        Vector2 up = Rotate(Vector2.up, angle);
        Vector2 right = Rotate(Vector2.right, angle);
        float cos = Mathf.Cos(angle * Mathf.Deg2Rad);
        float sin = Mathf.Sin(angle * Mathf.Deg2Rad);

        // Destination bounds.
        Vector2[] corners =
        {
            anchor - right * halfWidth,
            anchor + right * halfWidth,
            anchor - right * halfWidth + up * length,
            anchor + right * halfWidth + up * length
        };
        int minX = canvas.Width, minY = canvas.Height, maxX = 0, maxY = 0;
        foreach (Vector2 c in corners)
        {
            minX = Mathf.Min(minX, Mathf.FloorToInt(c.x));
            minY = Mathf.Min(minY, Mathf.FloorToInt(c.y));
            maxX = Mathf.Max(maxX, Mathf.CeilToInt(c.x));
            maxY = Mathf.Max(maxY, Mathf.CeilToInt(c.y));
        }
        minX = Mathf.Max(0, minX);
        minY = Mathf.Max(0, minY);
        maxX = Mathf.Min(canvas.Width - 1, maxX);
        maxY = Mathf.Min(canvas.Height - 1, maxY);

        for (int y = minY; y <= maxY; y++)
        {
            for (int x = minX; x <= maxX; x++)
            {
                Vector2 local = new Vector2(x + 0.5f, y + 0.5f) - anchor;
                float u = Vector2.Dot(local, right) / scale + rect.width * 0.5f;
                float v = Vector2.Dot(local, up) / scale;
                if (u < 0f || v < 0f || u >= rect.width || v >= rect.height)
                {
                    continue;
                }

                int sx = rect.x + Mathf.FloorToInt(u);
                int sy = rect.y + Mathf.FloorToInt(v);
                int maskIndex = (sy - rect.y) * rect.width + (sx - rect.x);
                if (!sprite.Mask[maskIndex])
                {
                    continue;
                }

                float fu = (rect.x + u) / diffuse.width;
                float fv = (rect.y + v) / diffuse.height;
                float a = alpha.GetPixelBilinear(fu, fv).r;
                if (a < 0.55f)
                {
                    continue;
                }

                Color colour = diffuse.GetPixelBilinear(fu, fv) * brightness;
                Color n = normal.GetPixelBilinear(fu, fv);
                Vector2 nxy = new Vector2(n.r * 2f - 1f, n.g * 2f - 1f);
                nxy = new Vector2(nxy.x * cos - nxy.y * sin, nxy.x * sin + nxy.y * cos);
                float nz = Mathf.Sqrt(Mathf.Clamp01(1f - nxy.sqrMagnitude));

                int index = y * canvas.Width + x;
                canvas.Albedo[index] = new Color(colour.r, colour.g, colour.b, 1f);
                canvas.Normal[index] = new Vector3(nxy.x, nxy.y, nz);
            }
        }
    }

    static void DrawStem(Canvas canvas, Vector2 from, Vector2 to, float width, Color colour)
    {
        Vector2 direction = to - from;
        float length = direction.magnitude;
        direction /= length;
        Vector2 side = new Vector2(-direction.y, direction.x);

        int minX = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(from.x, to.x) - width));
        int maxX = Mathf.Min(canvas.Width - 1, Mathf.CeilToInt(Mathf.Max(from.x, to.x) + width));
        int minY = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(from.y, to.y) - width));
        int maxY = Mathf.Min(canvas.Height - 1, Mathf.CeilToInt(Mathf.Max(from.y, to.y) + width));

        for (int y = minY; y <= maxY; y++)
        {
            for (int x = minX; x <= maxX; x++)
            {
                Vector2 p = new Vector2(x + 0.5f, y + 0.5f) - from;
                float along = Vector2.Dot(p, direction);
                if (along < 0f || along > length)
                {
                    continue;
                }

                float taper = Mathf.Lerp(width, width * 0.35f, along / length);
                float across = Vector2.Dot(p, side);
                if (Mathf.Abs(across) > taper)
                {
                    continue;
                }

                int index = y * canvas.Width + x;
                float shade = 0.75f + 0.25f * (1f - Mathf.Abs(across) / taper);
                canvas.Albedo[index] = new Color(colour.r * shade, colour.g * shade, colour.b * shade, 1f);
                canvas.Normal[index] = new Vector3(side.x * across / taper * 0.6f, side.y * across / taper * 0.6f, 0.8f).normalized;
            }
        }
    }

    /// <summary>The largest opaque island inside <paramref name="search"/> that does not touch its border, which separates a sprite from the opaque bark regions around it in an atlas.</summary>
    static Sprite ExtractLargestEnclosed(Texture2D alpha, RectInt search)
    {
        List<Sprite> found = Components(alpha, search, 500, true);
        Sprite best = default(Sprite);
        int bestArea = -1;
        foreach (Sprite sprite in found)
        {
            int area = 0;
            foreach (bool m in sprite.Mask)
            {
                if (m)
                {
                    area++;
                }
            }
            if (area > bestArea)
            {
                bestArea = area;
                best = sprite;
            }
        }

        if (bestArea < 0)
        {
            throw new System.InvalidOperationException("No enclosed sprite found in " + search);
        }
        return best;
    }

    static List<Sprite> ExtractAll(Texture2D alpha, int minArea)
    {
        return Components(alpha, new RectInt(0, 0, alpha.width, alpha.height), minArea, false);
    }

    static List<Sprite> Components(Texture2D alpha, RectInt search, int minArea, bool rejectBorder)
    {
        Color[] pixels = alpha.GetPixels(search.x, search.y, search.width, search.height);
        int w = search.width;
        int h = search.height;
        int[] label = new int[w * h];
        List<Sprite> result = new List<Sprite>();
        Stack<int> stack = new Stack<int>();
        int next = 1;

        for (int start = 0; start < pixels.Length; start++)
        {
            if (label[start] != 0 || pixels[start].r < 0.5f)
            {
                continue;
            }

            List<int> members = new List<int>();
            bool touchesBorder = false;
            stack.Push(start);
            label[start] = next;

            while (stack.Count > 0)
            {
                int i = stack.Pop();
                members.Add(i);
                int x = i % w;
                int y = i / w;
                if (x == 0 || y == 0 || x == w - 1 || y == h - 1)
                {
                    touchesBorder = true;
                }

                for (int d = 0; d < 4; d++)
                {
                    int nx = x + (d == 0 ? 1 : d == 1 ? -1 : 0);
                    int ny = y + (d == 2 ? 1 : d == 3 ? -1 : 0);
                    if (nx < 0 || ny < 0 || nx >= w || ny >= h)
                    {
                        continue;
                    }
                    int ni = ny * w + nx;
                    if (label[ni] == 0 && pixels[ni].r >= 0.5f)
                    {
                        label[ni] = next;
                        stack.Push(ni);
                    }
                }
            }

            int id = next++;
            if (members.Count < minArea || (rejectBorder && touchesBorder))
            {
                continue;
            }

            int minX = w, minY = h, maxX = 0, maxY = 0;
            foreach (int i in members)
            {
                minX = Mathf.Min(minX, i % w);
                maxX = Mathf.Max(maxX, i % w);
                minY = Mathf.Min(minY, i / w);
                maxY = Mathf.Max(maxY, i / w);
            }

            RectInt rect = new RectInt(search.x + minX, search.y + minY, maxX - minX + 1, maxY - minY + 1);
            bool[] mask = new bool[rect.width * rect.height];
            foreach (int i in members)
            {
                int lx = i % w - minX;
                int ly = i / w - minY;
                mask[ly * rect.width + lx] = true;
            }

            // Dilate by one pixel so bilinear edges are not cut off.
            bool[] dilated = (bool[])mask.Clone();
            for (int y = 0; y < rect.height; y++)
            {
                for (int x = 0; x < rect.width; x++)
                {
                    if (mask[y * rect.width + x])
                    {
                        continue;
                    }
                    for (int d = 0; d < 4 && !dilated[y * rect.width + x]; d++)
                    {
                        int nx = x + (d == 0 ? 1 : d == 1 ? -1 : 0);
                        int ny = y + (d == 2 ? 1 : d == 3 ? -1 : 0);
                        if (nx >= 0 && ny >= 0 && nx < rect.width && ny < rect.height && mask[ny * rect.width + nx])
                        {
                            dilated[y * rect.width + x] = true;
                        }
                    }
                }
            }

            result.Add(new Sprite { Rect = rect, Mask = dilated });
        }

        return result;
    }

    /// <summary>Writes albedo with alpha, and a normal map. Transparent pixels take the colour of the nearest opaque one, so mipmaps never bleed black fringes.</summary>
    static void Save(Canvas canvas, string pathWithoutExtension)
    {
        Color[] albedo = canvas.Albedo;
        Color[] padded = (Color[])albedo.Clone();
        for (int pass = 0; pass < 8; pass++)
        {
            Color[] source = (Color[])padded.Clone();
            for (int y = 0; y < canvas.Height; y++)
            {
                for (int x = 0; x < canvas.Width; x++)
                {
                    int i = y * canvas.Width + x;
                    if (source[i].a > 0f)
                    {
                        continue;
                    }

                    Color sum = Color.clear;
                    int n = 0;
                    for (int d = 0; d < 4; d++)
                    {
                        int nx = x + (d == 0 ? 1 : d == 1 ? -1 : 0);
                        int ny = y + (d == 2 ? 1 : d == 3 ? -1 : 0);
                        if (nx < 0 || ny < 0 || nx >= canvas.Width || ny >= canvas.Height)
                        {
                            continue;
                        }
                        Color c = source[ny * canvas.Width + nx];
                        if (c.a > 0f)
                        {
                            sum += c;
                            n++;
                        }
                    }
                    if (n > 0)
                    {
                        Color average = sum / n;
                        padded[i] = new Color(average.r, average.g, average.b, 0.001f);
                    }
                }
            }
        }

        Texture2D albedoTexture = new Texture2D(canvas.Width, canvas.Height, TextureFormat.RGBA32, false);
        Color[] output = new Color[padded.Length];
        for (int i = 0; i < padded.Length; i++)
        {
            int px = i % canvas.Width;
            int py = i / canvas.Width;
            bool border = px < 3 || py < 3 || px >= canvas.Width - 3 || py >= canvas.Height - 3;
            output[i] = new Color(padded[i].r, padded[i].g, padded[i].b, albedo[i].a > 0.5f && !border ? 1f : 0f);
        }
        albedoTexture.SetPixels(output);
        albedoTexture.Apply();
        File.WriteAllBytes(pathWithoutExtension + "_albedo.png", albedoTexture.EncodeToPNG());
        Object.DestroyImmediate(albedoTexture);

        Texture2D normalTexture = new Texture2D(canvas.Width, canvas.Height, TextureFormat.RGBA32, false, true);
        Color[] normals = new Color[canvas.Normal.Length];
        for (int i = 0; i < normals.Length; i++)
        {
            Vector3 n = canvas.Normal[i].normalized;
            normals[i] = new Color(n.x * 0.5f + 0.5f, n.y * 0.5f + 0.5f, n.z * 0.5f + 0.5f, 1f);
        }
        normalTexture.SetPixels(normals);
        normalTexture.Apply();
        File.WriteAllBytes(pathWithoutExtension + "_normal.png", normalTexture.EncodeToPNG());
        Object.DestroyImmediate(normalTexture);
    }
}
