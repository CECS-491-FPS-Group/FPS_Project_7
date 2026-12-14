using UnityEngine;

/// <summary>How procedural buildings look in one climate: storeys, openings, roof shape, trim, interiors, damage and materials.</summary>
[CreateAssetMenu(menuName = "Map/Building Style")]
public class BuildingStyle : ScriptableObject
{
    [Header("Massing")]
    [Tooltip("Inclusive range of storeys. Narrow footprints get fewer so buildings never look like tall slabs.")]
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
    [Tooltip("Chance that a wide plot gets a single-storey side wing.")]
    [Range(0f, 1f)]
    public float wingChance = 0.6f;
    [Tooltip("Chance of a balcony over the front door on buildings with an upper floor.")]
    [Range(0f, 1f)]
    public float balconyChance = 0.4f;
    [Tooltip("Chance of a chimney on a pitched roof.")]
    [Range(0f, 1f)]
    public float chimneyChance = 0.6f;
    [Tooltip("Chance that the stairs continue to a flat roof through a bulkhead.")]
    [Range(0f, 1f)]
    public float roofAccessChance = 0.6f;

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
    [Tooltip("Chance that a building's windows get shutters.")]
    [Range(0f, 1f)]
    public float shutterChance = 0.35f;

    [Header("Trim and interior")]
    [Tooltip("Masonry buildings get wall-coloured bands, sills and parapet caps instead of painted timber trim and corner boards.")]
    public bool masonryTrim;
    [Tooltip("One is picked per building for timber trim, doors and shutters.")]
    public Color[] trimTints =
    {
        new Color(0.93f, 0.91f, 0.85f),
        new Color(0.4f, 0.28f, 0.2f),
        new Color(0.33f, 0.44f, 0.36f),
        new Color(0.37f, 0.46f, 0.55f),
        new Color(0.55f, 0.23f, 0.18f)
    };
    [Tooltip("One is picked per building for interior walls.")]
    public Color[] interiorTints =
    {
        new Color(0.95f, 0.93f, 0.87f),
        new Color(0.86f, 0.9f, 0.88f),
        new Color(0.94f, 0.87f, 0.76f),
        new Color(0.85f, 0.86f, 0.9f)
    };
    [Tooltip("0 leaves rooms empty, 1 fills them with as much furniture as fits.")]
    [Range(0f, 1f)]
    public float furnishing = 1f;
    [Tooltip("Share of rooms fitted out as shops and offices instead of homes.")]
    [Range(0f, 1f)]
    public float commercialShare;

    [Header("Damage")]
    [Tooltip("0 builds intact buildings. Higher values break glass, board windows, stain walls, topple furniture and collapse a corner or part of the roof.")]
    [Range(0f, 1f)]
    public float ruin = 0f;
    [Tooltip("Loose rubble blocks around a ruined building per storey, on top of the pile under a collapsed corner.")]
    [Range(0, 30)]
    public int rubblePerFloor = 6;

    [Header("Materials")]
    [Tooltip("One is picked per building.")]
    public Material[] wallMaterials = new Material[0];
    public Material floorMaterial;
    public Material roofMaterial;
    [Tooltip("Used for rubble; falls back to the wall material.")]
    public Material rubbleMaterial;
    [Tooltip("Interior walls and ceilings; falls back to the wall material.")]
    public Material interiorWallMaterial;
    [Tooltip("Window and door frames, doors, fascias; falls back to the floor material.")]
    public Material trimMaterial;
    [Tooltip("Furniture and roof timbers; falls back to the floor material.")]
    public Material furnitureMaterial;
    [Tooltip("Rooftop plant, shelving, appliances; falls back to the roof material.")]
    public Material metalMaterial;
    [Tooltip("Window panes. Leave empty for unglazed openings.")]
    public Material glassMaterial;
    [Tooltip("Metres covered by one texture repeat on walls and floors.")]
    [Min(0.25f)]
    public float textureScale = 2.5f;
    [Tooltip("Metres covered by one texture repeat on trim and furniture.")]
    [Min(0.25f)]
    public float detailTextureScale = 1.5f;

    void OnValidate()
    {
        floors.x = Mathf.Max(1, floors.x);
        floors.y = Mathf.Max(floors.x, floors.y);
    }
}
