using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>One ground material and the rules for where it appears.</summary>
[Serializable]
public class SurfaceLayer
{
    public string name = "Layer";

    [Tooltip("Colour map (sRGB, BC7).")]
    [UnityEngine.Serialization.FormerlySerializedAs("albedoHeight")]
    public Texture2D albedo;
    [Tooltip("Tangent-space normal map, OpenGL convention, imported as linear BC5.")]
    public Texture2D normal;
    [Tooltip("Packed map: R ambient occlusion (also used as the blend height), G roughness. Linear BC5.")]
    public Texture2D arm;

    public Color tint = Color.white;
    [Tooltip("Metres covered by one repeat of the texture.")]
    [Min(0.1f)]
    public float tileSize = 4f;
    [Tooltip("Multiplier on smoothness from the roughness map, or the smoothness itself when there is no map.")]
    [Range(0f, 2f)]
    public float smoothness = 1f;
    [Range(0f, 2f)]
    public float normalStrength = 1f;

    [Header("Height band (0 = lowest possible terrain, 1 = highest)")]
    [Range(0f, 1f)]
    public float heightStart = 0f;
    [Range(0f, 1f)]
    public float heightEnd = 1f;
    [Range(0.001f, 0.5f)]
    public float heightBlend = 0.06f;

    [Header("Slope band (degrees)")]
    [Range(0f, 90f)]
    public float slopeStart = 0f;
    [Range(0f, 90f)]
    public float slopeEnd = 90f;
    [Range(0.5f, 30f)]
    public float slopeBlend = 6f;

    [Header("Shore")]
    [Tooltip("When above zero, the layer only appears within this many metres of the water line. Use for beaches and mud banks.")]
    [Min(0f)]
    public float shoreBand = 0f;

    [Header("Patches")]
    [Tooltip("Fraction of the band the layer covers in noise patches. 1 covers the whole band; lower values scatter it in clumps, for dirt patches in a meadow or moss on a forest floor.")]
    [Range(0f, 1f)]
    public float patchCoverage = 1f;
    [Tooltip("Size of the patches in metres.")]
    [Min(1f)]
    public float patchScale = 25f;

    [Header("Breakup")]
    [Tooltip("How strongly world-space noise wobbles this layer's height and slope edges, so boundaries look organic.")]
    [Range(0f, 1f)]
    public float noiseBreakup = 0.35f;
    [Tooltip("Overall weight. Raise to let this layer win where bands overlap.")]
    [Range(0f, 4f)]
    public float strength = 1f;
}

/// <summary>Ground materials and blending rules for one climate. Feeds the Custom/TerrainURP shader.</summary>
[CreateAssetMenu(menuName = "Map/Terrain Surface Set")]
public class TerrainSurfaceSet : ScriptableObject
{
    public const int MaxLayers = 8;

    public SurfaceLayer[] layers = new SurfaceLayer[0];

    [Header("Roads and pads")]
    [Tooltip("Layer painted on carved road shoulders and building pads. -1 disables the paint.")]
    public int roadLayer = -1;
    public Color roadTint = new Color(0.55f, 0.52f, 0.48f);
    [Range(0f, 1f)]
    public float roadTintStrength = 0.2f;
    [Tooltip("Where the road and pad paint starts and becomes solid along the carve mask (0 at the outer shoulder, 1 at the centreline).")]
    public Vector2 roadEdge = new Vector2(0.45f, 0.8f);

    [Header("Road surface")]
    [Tooltip("Painted road width as a share of the graded road bed. Dirt tracks read better narrower than the bed.")]
    [Range(0.4f, 1f)]
    public float roadWidth = 0.72f;
    [Tooltip("Metres of raggedness along the road edge. Low for asphalt, high for dirt tracks.")]
    [Range(0f, 2f)]
    public float roadEdgeNoise = 0.7f;
    [Tooltip("Dashed centre line and solid edge lines. For asphalt.")]
    [Range(0f, 1f)]
    public float roadMarkings = 0f;
    [Tooltip("Two worn wheel lines with ground showing between them. For dirt tracks.")]
    [Range(0f, 1f)]
    public float roadRuts = 0.75f;
    [Tooltip("Metres of worn ground beside the road, tinted with roadTint.")]
    [Range(0f, 6f)]
    public float roadVerge = 2.5f;
    [Range(0f, 1f)]
    public float roadVergeStrength = 0.5f;

    [Header("Grass")]
    [Tooltip("Grass blades take the colour of the first layer so clumps blend into the ground instead of standing out against it.")]
    public bool grassTakesGroundColour = true;

    [Header("Blending")]
    [Tooltip("Height-map contrast used when layers overlap. Small values give crisp, rock-between-grass transitions.")]
    [Range(0.01f, 1f)]
    public float heightBlendDepth = 0.15f;
    [Tooltip("Size in metres of the low-frequency colour variation that hides tiling.")]
    public float macroScale = 140f;
    [Range(0f, 0.5f)]
    public float macroStrength = 0.14f;

    [Header("Shoreline")]
    [Tooltip("Metres above the water line that read as wet: darker and glossier.")]
    public float wetBand = 1.2f;
    [Range(0f, 1f)]
    public float wetness = 0.55f;

    static readonly Dictionary<TerrainSurfaceSet, Texture[]> arrayCache = new Dictionary<TerrainSurfaceSet, Texture[]>();

    static readonly int AlbedoArrayId = Shader.PropertyToID("_AlbedoArray");
    static readonly int NormalArrayId = Shader.PropertyToID("_NormalArray");
    static readonly int MaskArrayId = Shader.PropertyToID("_MaskArray");
    static readonly int LayerCountId = Shader.PropertyToID("_LayerCount");
    static readonly int LayerTintId = Shader.PropertyToID("_LayerTint");
    static readonly int LayerHeightId = Shader.PropertyToID("_LayerHeight");
    static readonly int LayerSlopeId = Shader.PropertyToID("_LayerSlope");
    static readonly int LayerParamsId = Shader.PropertyToID("_LayerParams");
    static readonly int LayerPatchId = Shader.PropertyToID("_LayerPatch");
    static readonly int MinHeightId = Shader.PropertyToID("_MinHeight");
    static readonly int MaxHeightId = Shader.PropertyToID("_MaxHeight");
    static readonly int SeaLevelId = Shader.PropertyToID("_SeaLevel");
    static readonly int RoadLayerId = Shader.PropertyToID("_RoadLayer");
    static readonly int RoadTintId = Shader.PropertyToID("_RoadTint");
    static readonly int GrassGroundId = Shader.PropertyToID("_GrassGround");
    static readonly int RoadShapeId = Shader.PropertyToID("_RoadShape");
    static readonly int RoadStyleId = Shader.PropertyToID("_RoadStyle");
    static readonly int HeightBlendDepthId = Shader.PropertyToID("_HeightBlendDepth");
    static readonly int MacroId = Shader.PropertyToID("_Macro");
    static readonly int WetId = Shader.PropertyToID("_Wet");

    public int LayerCount
    {
        get { return layers == null ? 0 : Mathf.Min(layers.Length, MaxLayers); }
    }

    /// <summary>Pushes textures and rules to the terrain shader. Heights are in world metres for the current match.
    /// Arrays and rules go in as global shader properties: they cannot be declared in the shader's Properties block, and values set on a
    /// material for undeclared properties are dropped by Unity at runtime, which left play-mode terrain untextured. Only one terrain exists at a time.</summary>
    public void ApplyToMaterial(Material material, float minHeight, float maxHeight, float seaLevel, bool global = true)
    {
        if (material == null)
        {
            return;
        }
        target = material;
        asGlobal = global;

        int count = LayerCount;
        Texture[] arrays = GetArrays();
        if (arrays != null)
        {
            SetTexture(AlbedoArrayId, arrays[0]);
            SetTexture(NormalArrayId, arrays[1]);
            SetTexture(MaskArrayId, arrays[2]);
        }

        Vector4[] tint = new Vector4[MaxLayers];
        Vector4[] height = new Vector4[MaxLayers];
        Vector4[] slope = new Vector4[MaxLayers];
        Vector4[] parameters = new Vector4[MaxLayers];
        Vector4[] patches = new Vector4[MaxLayers];

        for (int i = 0; i < count; i++)
        {
            SurfaceLayer layer = layers[i];
            Color linearTint = layer.tint.linear;
            tint[i] = new Vector4(linearTint.r, linearTint.g, linearTint.b, layer.strength);
            height[i] = new Vector4(layer.heightStart, Mathf.Max(layer.heightStart, layer.heightEnd), layer.heightBlend, layer.shoreBand);
            slope[i] = new Vector4(layer.slopeStart, Mathf.Max(layer.slopeStart, layer.slopeEnd), layer.slopeBlend, layer.noiseBreakup);
            parameters[i] = new Vector4(1f / Mathf.Max(0.1f, layer.tileSize), layer.smoothness, layer.normalStrength, 0f);
            patches[i] = new Vector4(1f / Mathf.Max(1f, layer.patchScale), layer.patchCoverage, i * 37.17f, 0f);
        }

        SetFloat(LayerCountId, count);
        SetVectorArray(LayerTintId, tint);
        SetVectorArray(LayerHeightId, height);
        SetVectorArray(LayerSlopeId, slope);
        SetVectorArray(LayerParamsId, parameters);
        SetVectorArray(LayerPatchId, patches);
        SetFloat(MinHeightId, minHeight);
        SetFloat(MaxHeightId, Mathf.Max(minHeight + 0.01f, maxHeight));
        SetFloat(SeaLevelId, seaLevel);
        SetFloat(RoadLayerId, roadLayer >= 0 && roadLayer < count ? roadLayer : -1);
        Color road = roadTint.linear;
        SetVector(RoadTintId, new Vector4(road.r, road.g, road.b, roadTintStrength));
        SetVector(RoadShapeId, new Vector4(roadWidth, roadEdgeNoise, roadVerge, roadVergeStrength));
        SetVector(RoadStyleId, new Vector4(roadMarkings, roadRuts, 0f, 0f));

        Color ground = count > 0 ? AverageColour(layers[0].albedo) * layers[0].tint.linear : Color.clear;
        Shader.SetGlobalVector(GrassGroundId, new Vector4(ground.r, ground.g, ground.b, count > 0 && grassTakesGroundColour ? 0.85f : 0f));
        material.SetFloat("_RoadEdgeStart", roadEdge.x);
        material.SetFloat("_RoadEdgeEnd", Mathf.Max(roadEdge.x + 0.01f, roadEdge.y));
        SetFloat(HeightBlendDepthId, heightBlendDepth);
        SetVector(MacroId, new Vector4(1f / Mathf.Max(1f, macroScale), macroStrength, 0f, 0f));
        SetVector(WetId, new Vector4(wetBand, wetness, 0f, 0f));
    }

    Material target;
    bool asGlobal;

    static readonly Dictionary<Texture, Color> averages = new Dictionary<Texture, Color>();

    /// <summary>Linear average of a texture, read from its smallest mip.</summary>
    static Color AverageColour(Texture texture)
    {
        Color average;
        if (texture == null)
        {
            return Color.gray;
        }
        if (averages.TryGetValue(texture, out average))
        {
            return average;
        }

        RenderTexture target = RenderTexture.GetTemporary(1, 1, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
        RenderTexture previous = RenderTexture.active;
        Graphics.Blit(texture, target);
        RenderTexture.active = target;
        Texture2D pixel = new Texture2D(1, 1, TextureFormat.RGBA32, false, true);
        pixel.ReadPixels(new Rect(0, 0, 1, 1), 0, 0);
        pixel.Apply();
        average = pixel.GetPixel(0, 0);
        RenderTexture.active = previous;
        RenderTexture.ReleaseTemporary(target);
        if (Application.isPlaying) Destroy(pixel); else DestroyImmediate(pixel);

        averages[texture] = average;
        return average;
    }

    void SetTexture(int id, Texture value) { if (asGlobal) Shader.SetGlobalTexture(id, value); else target.SetTexture(id, value); }
    void SetFloat(int id, float value) { if (asGlobal) Shader.SetGlobalFloat(id, value); else target.SetFloat(id, value); }
    void SetVector(int id, Vector4 value) { if (asGlobal) Shader.SetGlobalVector(id, value); else target.SetVector(id, value); }
    void SetVectorArray(int id, Vector4[] value) { if (asGlobal) Shader.SetGlobalVectorArray(id, value); else target.SetVectorArray(id, value); }

    /// <summary>Albedo-height and normal arrays, built once per set and reused across matches.</summary>
    public Texture[] GetArrays()
    {
        Texture[] arrays;
        if (arrayCache.TryGetValue(this, out arrays) && arrays.Length == 3 && arrays[0] != null && arrays[1] != null && arrays[2] != null)
        {
            return arrays;
        }

        int count = LayerCount;
        if (count == 0)
        {
            return null;
        }

        Texture2D[] albedo = new Texture2D[count];
        Texture2D[] normals = new Texture2D[count];
        Texture2D[] masks = new Texture2D[count];
        for (int i = 0; i < count; i++)
        {
            albedo[i] = layers[i].albedo;
            normals[i] = layers[i].normal;
            masks[i] = layers[i].arm;
        }

        arrays = new[]
        {
            TextureArrayBuilder.Build(name + " Albedo", albedo, false, TextureArrayBuilder.Fallback.Grey),
            TextureArrayBuilder.Build(name + " Normal", normals, true, TextureArrayBuilder.Fallback.FlatNormal),
            TextureArrayBuilder.Build(name + " Mask", masks, true, TextureArrayBuilder.Fallback.Mask)
        };
        arrayCache[this] = arrays;
        return arrays;
    }

    /// <summary>Drops cached arrays, for example after textures are re-imported in the editor.</summary>
    public void ReleaseArrays()
    {
        Texture[] arrays;
        if (arrayCache.TryGetValue(this, out arrays))
        {
            for (int i = 0; i < arrays.Length; i++)
            {
                if (arrays[i] != null)
                {
                    if (Application.isPlaying)
                    {
                        Destroy(arrays[i]);
                    }
                    else
                    {
                        DestroyImmediate(arrays[i]);
                    }
                }
            }
            arrayCache.Remove(this);
        }
    }

    void OnValidate()
    {
        ReleaseArrays();
    }
}
