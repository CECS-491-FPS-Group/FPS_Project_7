using System;
using System.IO;
using UnityEngine;

/// <summary>Reads a Radiance .hdr equirectangular sky, finds the sun, and measures the sky's ambient colours with the sun masked out.
/// Unity's skybox ambient integrates the sun disc too, which floods clear-sky scenes with light, so climates use these colours instead.</summary>
public static class HdrSunFinder
{
    public struct SkyInfo
    {
        /// <summary>Horizontal position of the sun in the image, 0 at the left edge, 1 at the right.</summary>
        public float U;
        /// <summary>Sun elevation above the horizon in degrees.</summary>
        public float Elevation;
        public float Peak;
        public float MedianSky;
        /// <summary>Average linear colour of the sky above 30 degrees, sun excluded.</summary>
        public Color Zenith;
        /// <summary>Average linear colour within 15 degrees of the horizon.</summary>
        public Color Horizon;
        /// <summary>Average linear colour below the horizon.</summary>
        public Color Ground;
    }

    public static SkyInfo Find(string path)
    {
        int width;
        int height;
        float[] rgb = ReadRgb(path, out width, out height);
        float[] luminance = new float[width * height];
        for (int i = 0; i < luminance.Length; i++)
        {
            luminance[i] = 0.2126f * rgb[i * 3] + 0.7152f * rgb[i * 3 + 1] + 0.0722f * rgb[i * 3 + 2];
        }

        int best = -1;
        float bestValue = -1f;
        int radius = Mathf.Max(1, width / 512);
        for (int y = radius; y < height / 2; y++)
        {
            for (int x = 0; x < width; x++)
            {
                float sum = 0f;
                for (int dy = -radius; dy <= radius; dy++)
                {
                    for (int dx = -radius; dx <= radius; dx++)
                    {
                        sum += luminance[(y + dy) * width + (x + dx + width) % width];
                    }
                }
                if (sum > bestValue)
                {
                    bestValue = sum;
                    best = y * width + x;
                }
            }
        }

        float[] sorted = new float[width * (height / 2)];
        Array.Copy(luminance, sorted, sorted.Length);
        Array.Sort(sorted);
        float median = sorted[sorted.Length / 2];
        // Anything above this is the sun or its glare, not sky.
        float clip = Mathf.Max(median * 12f, sorted[(int)(sorted.Length * 0.995f)]);

        int sunX = best % width;
        int sunY = best / width;
        float sunRadius = width * 0.025f;

        Vector3 zenith = Vector3.zero, horizon = Vector3.zero, ground = Vector3.zero;
        float zenithWeight = 0f, horizonWeight = 0f, groundWeight = 0f;

        for (int y = 0; y < height; y++)
        {
            float elevation = 90f - (y + 0.5f) / height * 180f;
            // Rows near the poles cover less solid angle.
            float area = Mathf.Cos(elevation * Mathf.Deg2Rad);
            for (int x = 0; x < width; x++)
            {
                int i = y * width + x;
                int dx = Mathf.Abs(x - sunX);
                dx = Mathf.Min(dx, width - dx);
                if (dx * dx + (y - sunY) * (y - sunY) < sunRadius * sunRadius || luminance[i] > clip)
                {
                    continue;
                }

                Vector3 colour = new Vector3(rgb[i * 3], rgb[i * 3 + 1], rgb[i * 3 + 2]);
                if (elevation > 30f)
                {
                    zenith += colour * area;
                    zenithWeight += area;
                }
                else if (elevation > -15f && elevation < 15f)
                {
                    horizon += colour * area;
                    horizonWeight += area;
                }
                if (elevation < 0f)
                {
                    ground += colour * area;
                    groundWeight += area;
                }
            }
        }

        return new SkyInfo
        {
            U = (sunX + 0.5f) / width,
            Elevation = 90f - (sunY + 0.5f) / height * 180f,
            Peak = luminance[best],
            MedianSky = median,
            Zenith = ToColour(zenith / Mathf.Max(zenithWeight, 1e-4f)),
            Horizon = ToColour(horizon / Mathf.Max(horizonWeight, 1e-4f)),
            Ground = ToColour(ground / Mathf.Max(groundWeight, 1e-4f))
        };
    }

    static Color ToColour(Vector3 v)
    {
        return new Color(v.x, v.y, v.z, 1f);
    }

    static float[] ReadRgb(string path, out int width, out int height)
    {
        byte[] data = File.ReadAllBytes(path);
        int position = 0;

        string line;
        do
        {
            line = ReadLine(data, ref position);
        }
        while (line.Length > 0);

        string[] resolution = ReadLine(data, ref position).Split(' ');
        height = int.Parse(resolution[1]);
        width = int.Parse(resolution[3]);

        float[] rgb = new float[width * height * 3];
        byte[] scanline = new byte[width * 4];

        for (int y = 0; y < height; y++)
        {
            bool rle = data[position] == 2 && data[position + 1] == 2 && (data[position + 2] & 0x80) == 0;
            if (rle)
            {
                position += 4;
                for (int channel = 0; channel < 4; channel++)
                {
                    int x = 0;
                    while (x < width)
                    {
                        int count = data[position++];
                        if (count > 128)
                        {
                            count -= 128;
                            byte value = data[position++];
                            for (int i = 0; i < count; i++)
                            {
                                scanline[(x++) * 4 + channel] = value;
                            }
                        }
                        else
                        {
                            for (int i = 0; i < count; i++)
                            {
                                scanline[(x++) * 4 + channel] = data[position++];
                            }
                        }
                    }
                }
            }
            else
            {
                Array.Copy(data, position, scanline, 0, width * 4);
                position += width * 4;
            }

            for (int x = 0; x < width; x++)
            {
                int e = scanline[x * 4 + 3];
                if (e == 0)
                {
                    continue;
                }
                float f = (float)Math.Pow(2.0, e - 136);
                int o = (y * width + x) * 3;
                rgb[o] = scanline[x * 4] * f;
                rgb[o + 1] = scanline[x * 4 + 1] * f;
                rgb[o + 2] = scanline[x * 4 + 2] * f;
            }
        }

        return rgb;
    }

    static string ReadLine(byte[] data, ref int position)
    {
        int start = position;
        while (position < data.Length && data[position] != '\n')
        {
            position++;
        }
        string line = System.Text.Encoding.ASCII.GetString(data, start, position - start).Trim();
        position++;
        return line;
    }
}
