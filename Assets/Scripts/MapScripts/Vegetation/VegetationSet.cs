using System;
using UnityEngine;

/// <summary>Gameplay role of a vegetation prototype. Trees, bushes and rocks are identical on every machine; detail is cosmetic and scales with graphics settings.</summary>
public enum VegetationKind
{
    Tree,
    Bush,
    Rock,
    Detail
}

public enum VegetationCollider
{
    None,
    /// <summary>Vertical capsule around the trunk.</summary>
    Capsule,
    /// <summary>Box fitted to the renderer bounds.</summary>
    Box,
    /// <summary>Convex hull of the lowest-detail mesh.</summary>
    ConvexMesh
}

/// <summary>One plant or rock and the rules for scattering it.</summary>
[Serializable]
public class VegetationPrototype
{
    public string name = "Prototype";
    public VegetationKind kind = VegetationKind.Tree;
    [Tooltip("Model to scatter. A LODGroup on it is respected; otherwise every renderer is drawn at full detail.")]
    public GameObject prefab;
    [Tooltip("Optional extra variants picked at random per instance.")]
    public GameObject[] variants = new GameObject[0];
    [Tooltip("Generate trees procedurally from this recipe instead of using prefabs.")]
    public TreeRecipe proceduralTree;

    [Header("Density")]
    [Tooltip("Instances per hectare (100 x 100 m) where every rule passes and the cluster mask is full.")]
    [Min(0f)]
    public float densityPerHectare = 20f;
    [Tooltip("Minimum gap between instances of this prototype, in metres.")]
    [Min(0.1f)]
    public float minSpacing = 3f;

    [Header("Clustering")]
    [Tooltip("Size in metres of the noise that groups instances into groves and clearings.")]
    [Min(1f)]
    public float clusterScale = 70f;
    [Tooltip("Fraction of the map the clusters cover. 1 places everywhere the rules allow.")]
    [Range(0f, 1f)]
    public float clusterCoverage = 0.6f;
    [Range(0.01f, 0.5f)]
    public float clusterSoftness = 0.15f;

    [Header("Placement rules")]
    [Tooltip("Normalised terrain height band (0 lowest possible, 1 highest).")]
    public Vector2 heightRange = new Vector2(0f, 1f);
    [Tooltip("Allowed ground slope in degrees.")]
    public Vector2 slopeRange = new Vector2(0f, 30f);
    [Tooltip("Metres the ground must sit above the water line.")]
    public float minAboveWater = 0.8f;
    [Tooltip("Metres from the road centreline beyond the road's half-width that must stay clear.")]
    public float roadClearance = 2.5f;
    [Tooltip("Metres from a building pad edge that must stay clear.")]
    public float plotClearance = 2f;

    [Header("Transform")]
    public Vector2 scaleRange = new Vector2(0.85f, 1.2f);
    [Tooltip("0 keeps the instance upright, 1 aligns it fully to the ground normal.")]
    [Range(0f, 1f)]
    public float alignToGround = 0f;
    [Tooltip("Random lean in degrees, for natural variation.")]
    [Range(0f, 25f)]
    public float randomTilt = 2f;
    [Tooltip("Metres pushed into the ground so roots and rock bases do not float on slopes.")]
    public float sink = 0.15f;

    [Header("Gameplay")]
    public VegetationCollider collider = VegetationCollider.Capsule;
    [Tooltip("Trunk radius in metres at scale 1. 0 estimates it from the model.")]
    public float colliderRadius = 0f;
    [Tooltip("Collider height in metres at scale 1. 0 uses the model height.")]
    public float colliderHeight = 0f;
    [Tooltip("Put this prototype's colliders on the terrain layer so players can stand on it. Good for rocks.")]
    public bool walkable = false;

    [Header("Rendering")]
    public bool castShadows = true;
    [Tooltip("Instances beyond this many metres from the camera are not drawn.")]
    public float drawDistance = 650f;
}

/// <summary>Procedural grass blades drawn around the camera. Never has colliders and never hides players, because its density depends on each player's graphics settings.</summary>
[Serializable]
public class GrassSettings
{
    public bool enabled = true;
    [Tooltip("Blade clumps per square metre at 100% graphics density.")]
    [Range(0f, 12f)]
    public float densityPerSquareMetre = 4f;
    public Color baseColour = new Color(0.16f, 0.24f, 0.07f);
    public Color tipColour = new Color(0.52f, 0.62f, 0.25f);
    [Tooltip("Mixed in by patch noise for dry or flowering areas.")]
    public Color dryColour = new Color(0.62f, 0.56f, 0.3f);
    [Range(0f, 1f)]
    public float dryAmount = 0.3f;
    public Vector2 bladeHeight = new Vector2(0.25f, 0.6f);
    public float bladeWidth = 0.05f;
    [Tooltip("Normalised terrain height band.")]
    public Vector2 heightRange = new Vector2(0f, 0.75f);
    public float maxSlope = 32f;
    public float minAboveWater = 0.6f;
    public float roadClearance = 1f;
    [Tooltip("Metres of noise that alternates grassy patches with bare ground.")]
    public float patchScale = 22f;
    [Range(0f, 1f)]
    public float patchCoverage = 0.75f;
    [Tooltip("Grass is only generated within this distance of the camera.")]
    public float drawDistance = 70f;
}

/// <summary>Everything that grows or lies on the ground in one climate.</summary>
[CreateAssetMenu(menuName = "Map/Vegetation Set")]
public class VegetationSet : ScriptableObject
{
    public VegetationPrototype[] prototypes = new VegetationPrototype[0];
    public GrassSettings grass = new GrassSettings();

    /// <summary>The map parameter that scales a prototype's density for this match.</summary>
    public static MapParam DensityParam(VegetationKind kind)
    {
        switch (kind)
        {
            case VegetationKind.Tree: return MapParam.TreeDensity;
            case VegetationKind.Bush: return MapParam.BushDensity;
            case VegetationKind.Rock: return MapParam.RockDensity;
            default: return MapParam.GrassDensity;
        }
    }
}
