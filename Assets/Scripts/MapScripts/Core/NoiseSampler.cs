using UnityEngine;

/// <summary>Evaluates the terrain noise at an arbitrary world position rather than on a chunk grid.</summary>
public struct NoiseSampler
{
    readonly Vector2[] octaveOffsets;
    readonly int octaves;
    readonly float scale;
    readonly float persistance;
    readonly float lacunarity;
    readonly float maxPossibleHeight;
    readonly float meshScale;
    readonly float ridgedness;
    readonly float warpStrength;
    readonly float warpScale;
    readonly Vector2 warpOffsetX;
    readonly Vector2 warpOffsetZ;

    NoiseSampler(Vector2[] octaveOffsets, NoiseSettings settings, float maxPossibleHeight, float meshScale, Vector2 warpOffsetX, Vector2 warpOffsetZ)
    {
        this.octaveOffsets = octaveOffsets;
        this.maxPossibleHeight = maxPossibleHeight;
        this.meshScale = meshScale;
        this.warpOffsetX = warpOffsetX;
        this.warpOffsetZ = warpOffsetZ;
        octaves = settings.octaves;
        scale = settings.scale;
        persistance = settings.persistance;
        lacunarity = settings.lacunarity;
        ridgedness = Mathf.Clamp01(settings.ridgedness);
        warpStrength = Mathf.Max(0f, settings.warpStrength);
        warpScale = Mathf.Max(0.01f, settings.warpScale);
    }

    /// <summary>Offsets are drawn in the same order as the grid generator so a given seed produces the same octave offsets either way. Warp offsets are drawn last so adding warp never moves the octaves.</summary>
    public static NoiseSampler Create(NoiseSettings settings, int seed, float meshScale)
    {
        DeterministicRandom prng = new DeterministicRandom((uint)seed);
        Vector2[] offsets = new Vector2[settings.octaves];

        float maxPossibleHeight = 0f;
        float amplitude = 1f;

        for (int i = 0; i < settings.octaves; i++)
        {
            offsets[i] = new Vector2(
                prng.NextInt(-100000, 100000) + settings.offset.x,
                prng.NextInt(-100000, 100000) - settings.offset.y);

            maxPossibleHeight += amplitude;
            amplitude *= settings.persistance;
        }

        Vector2 warpX = new Vector2(prng.NextInt(-100000, 100000), prng.NextInt(-100000, 100000));
        Vector2 warpZ = new Vector2(prng.NextInt(-100000, 100000), prng.NextInt(-100000, 100000));

        return new NoiseSampler(offsets, settings, maxPossibleHeight, meshScale, warpX, warpZ);
    }

    /// <summary>Un-normalised fBm sum, matching the grid generator's inner loop.</summary>
    public float EvaluateRaw(Vector2 worldXZ)
    {
        // World position expressed in the noise's own units.
        float px = worldXZ.x / meshScale - 0.5f;
        float pz = -worldXZ.y / meshScale - 0.5f;

        // Domain warp: bends the sample position by a slow noise field, which turns round blobs into
        // eroded-looking ridges and valleys.
        if (warpStrength > 0f)
        {
            float wx = Mathf.PerlinNoise((px + warpOffsetX.x) / warpScale, (pz + warpOffsetX.y) / warpScale) * 2f - 1f;
            float wz = Mathf.PerlinNoise((px + warpOffsetZ.x) / warpScale, (pz + warpOffsetZ.y) / warpScale) * 2f - 1f;
            px += wx * warpStrength;
            pz += wz * warpStrength;
        }

        float amplitude = 1f;
        float frequency = 1f;
        float noiseHeight = 0f;

        for (int i = 0; i < octaves; i++)
        {
            float sampleX = (px + octaveOffsets[i].x) / scale * frequency;
            float sampleY = (pz + octaveOffsets[i].y) / scale * frequency;

            float n = Mathf.PerlinNoise(sampleX, sampleY) * 2f - 1f;

            if (ridgedness > 0f)
            {
                // Ridged noise folds the signal at zero, giving sharp crests: mountain ridges and dune lines.
                float ridge = 1f - Mathf.Abs(n);
                ridge = ridge * ridge * 2f - 1f;
                n = n + (ridge - n) * ridgedness;
            }

            noiseHeight += n * amplitude;

            amplitude *= persistance;
            frequency *= lacunarity;
        }

        return noiseHeight;
    }

    public float NormalizeGlobal(float raw)
    {
        return Mathf.Max(0f, (raw + 1f) / (maxPossibleHeight / 0.9f));
    }

    public float Evaluate(Vector2 worldXZ)
    {
        return NormalizeGlobal(EvaluateRaw(worldXZ));
    }
}
