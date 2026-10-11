using UnityEngine;

/// <summary>How procedural buildings look in one climate: storeys, openings, roof shape, damage and materials.</summary>
[CreateAssetMenu(menuName = "Map/Building Style")]
public class BuildingStyle : ScriptableObject
{
    [Header("Massing")]
    [Tooltip("Inclusive range of storeys.")]
    public Vector2Int floors = new Vector2Int(1, 2);
    [Min(2.4f)]
    public float floorHeight = 3f;
    [Min(0.1f)]
    public float wallThickness = 0.25f;
    [Tooltip("Chance of a pitched roof instead of a flat roof with a parapet.")]
    [Range(0f, 1f)]
    public float gableChance = 0.6f;
    [Tooltip("Ridge height of a pitched roof as a fraction of the shorter footprint side.")]
    [Range(0.1f, 0.8f)]
    public float gablePitch = 0.35f;

    [Header("Openings")]
    [Tooltip("Metres between window centres along a wall.")]
    [Min(1.5f)]
    public float windowSpacing = 3.2f;
    public Vector2 windowSize = new Vector2(1.2f, 1.3f);
    public float windowSill = 0.9f;
    public Vector2 doorSize = new Vector2(1.3f, 2.2f);
    [Tooltip("Chance that a window slot is left as solid wall.")]
    [Range(0f, 1f)]
    public float blankWindowChance = 0.15f;
    [Tooltip("Chance of a second door at the back.")]
    [Range(0f, 1f)]
    public float backDoorChance = 0.5f;

    [Header("Damage")]
    [Tooltip("0 builds intact buildings, 1 builds shells with missing walls, floors and roofs.")]
    [Range(0f, 1f)]
    public float ruin = 0f;
    [Tooltip("Rubble blocks scattered around a ruined building per storey.")]
    [Range(0, 30)]
    public int rubblePerFloor = 6;

    [Header("Materials")]
    [Tooltip("One is picked per building.")]
    public Material[] wallMaterials = new Material[0];
    public Material floorMaterial;
    public Material roofMaterial;
    [Tooltip("Used for rubble; falls back to the wall material.")]
    public Material rubbleMaterial;
    [Tooltip("Metres covered by one texture repeat on walls and floors.")]
    [Min(0.25f)]
    public float textureScale = 2.5f;

    void OnValidate()
    {
        floors.x = Mathf.Max(1, floors.x);
        floors.y = Mathf.Max(floors.x, floors.y);
    }
}
