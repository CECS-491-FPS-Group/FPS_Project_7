using UnityEngine;

/// <summary>Seamlessly tiling cloud shadow pattern used as the sun's light cookie.</summary>
public static class CloudShadowTexture
{
    public static Texture2D Build(int size, float cover, float strength)
    {
        Color32[] pixels = new Color32[size * size];
        float threshold = Mathf.Lerp(0.72f, 0.3f, Mathf.Clamp01(cover));

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float u = x / (float)size;
                float v = y / (float)size;
                float n = Noise(u, v, 3) * 0.5f + Noise(u, v, 6) * 0.27f + Noise(u, v, 13) * 0.15f + Noise(u, v, 27) * 0.08f;
                float cloud = Mathf.SmoothStep(threshold - 0.09f, threshold + 0.13f, n);
                byte light = (byte)Mathf.RoundToInt(Mathf.Lerp(1f, 1f - Mathf.Clamp01(strength), cloud) * 255f);
                pixels[y * size + x] = new Color32(light, light, light, 255);
            }
        }

        Texture2D texture = new Texture2D(size, size, TextureFormat.RGB24, true, true)
        {
            name = "Cloud Shadows",
            wrapMode = TextureWrapMode.Repeat,
            filterMode = FilterMode.Trilinear,
            hideFlags = HideFlags.DontSave
        };
        texture.SetPixels32(pixels);
        texture.Apply(true, true);
        return texture;
    }

    static float Noise(float u, float v, int period)
    {
        float x = u * period;
        float y = v * period;
        int x0 = Mathf.FloorToInt(x);
        int y0 = Mathf.FloorToInt(y);
        float fx = x - x0;
        float fy = y - y0;
        fx = fx * fx * (3f - 2f * fx);
        fy = fy * fy * (3f - 2f * fy);

        float a = Lattice(x0, y0, period);
        float b = Lattice(x0 + 1, y0, period);
        float c = Lattice(x0, y0 + 1, period);
        float d = Lattice(x0 + 1, y0 + 1, period);
        return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
    }

    static float Lattice(int x, int y, int period)
    {
        uint h = (uint)(((x % period + period) % period) * 374761393 + ((y % period + period) % period) * 668265263 + period * 2246822519u);
        h = (h ^ (h >> 13)) * 1274126177u;
        h ^= h >> 16;
        return (h & 0xFFFFFF) / 16777215f;
    }
}
