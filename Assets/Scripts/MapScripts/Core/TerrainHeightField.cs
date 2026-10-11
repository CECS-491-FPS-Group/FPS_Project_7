using UnityEngine;

/// <summary>Height shaping applied after noise and falloff: the height curve, terracing and the vertical scale. Plain data so worker threads can use it.</summary>
public readonly struct HeightShape
{
    public readonly AnimationCurve Curve;
    public readonly float Multiplier;
    public readonly int TerraceSteps;
    public readonly float TerraceStrength;

    public HeightShape(AnimationCurve curve, float multiplier, int terraceSteps, float terraceStrength)
    {
        Curve = curve;
        Multiplier = multiplier;
        TerraceSteps = Mathf.Max(0, terraceSteps);
        TerraceStrength = Mathf.Clamp01(terraceStrength);
    }

    /// <summary>Copies the curve so each thread evaluates its own instance.</summary>
    public static HeightShape From(HeightMapSettings settings)
    {
        return new HeightShape(new AnimationCurve(settings.heightCurve.keys), settings.heightMultiplier,
            settings.terraceSteps, settings.terraceStrength);
    }
}

/// <summary>Terrain height before any layout carving, queryable at any world position.</summary>
public sealed class TerrainHeightField
{
    readonly NoiseSampler noise;
    readonly WorldFalloff falloff;
    readonly HeightShape shape;
    readonly bool applyFalloff;

    public TerrainHeightField(HeightMapSettings settings, WorldFalloff falloff, int seed, float meshScale)
    {
        noise = NoiseSampler.Create(settings.noiseSettings, seed, meshScale);
        shape = HeightShape.From(settings);
        this.falloff = falloff;
        applyFalloff = settings.useFalloff && falloff.Enabled;
    }

    /// <summary>Shared by the grid generator and the layout so both agree exactly.</summary>
    public static float Combine(float normalisedNoise, float falloffAmount, bool applyFalloff, HeightShape shape)
    {
        float value = applyFalloff ? Mathf.Clamp01(normalisedNoise - falloffAmount) : normalisedNoise;
        value = Terrace(value, shape.TerraceSteps, shape.TerraceStrength);
        return value * shape.Curve.Evaluate(value) * shape.Multiplier;
    }

    /// <summary>Snaps the normalised height towards flat shelves with steep risers between them, which is how mesas and canyon walls read.</summary>
    public static float Terrace(float value, int steps, float strength)
    {
        if (steps <= 0 || strength <= 0f)
        {
            return value;
        }

        float scaled = value * steps;
        float shelf = Mathf.Floor(scaled);
        float within = scaled - shelf;

        // Half-width of the riser; strength 1 gives a near-vertical cliff.
        float riser = Mathf.Lerp(0.5f, 0.06f, strength);
        float t = Mathf.Clamp01((within - (0.5f - riser)) / (2f * riser));
        t = t * t * (3f - 2f * t);

        float terraced = (shelf + t) / steps;
        return Mathf.Lerp(value, terraced, strength);
    }

    public float Height(Vector2 worldXZ)
    {
        float normalised = noise.Evaluate(worldXZ);
        float falloffAmount = applyFalloff ? falloff.Evaluate(worldXZ) : 0f;
        return Combine(normalised, falloffAmount, applyFalloff, shape);
    }

    public float SlopeDegrees(Vector2 worldXZ, float step)
    {
        float dx = Height(worldXZ + new Vector2(step, 0f)) - Height(worldXZ - new Vector2(step, 0f));
        float dz = Height(worldXZ + new Vector2(0f, step)) - Height(worldXZ - new Vector2(0f, step));
        Vector3 normal = new Vector3(-dx, 2f * step, -dz).normalized;
        return Mathf.Acos(Mathf.Clamp01(normal.y)) * Mathf.Rad2Deg;
    }
}
