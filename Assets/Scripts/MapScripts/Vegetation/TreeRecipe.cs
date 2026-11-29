using UnityEngine;

public enum TreeForm
{
    /// <summary>Pines, firs and spruces: straight trunk, drooping whorls of twig cards narrowing to a spire.</summary>
    Conifer,
    /// <summary>Oaks, birches and similar: forked branches and a rounded crown of leaf-card clusters.</summary>
    Broadleaf,
    /// <summary>Bare, forked branches without leaves.</summary>
    Dead,
    /// <summary>Curved ringed trunk with a crown of fronds.</summary>
    Palm,
    /// <summary>Ribbed columnar cactus with arms.</summary>
    Cactus
}

/// <summary>Parameters for a procedurally generated tree species. Variants are built at load time from the map seed, so no tree meshes are stored in the project.</summary>
[CreateAssetMenu(menuName = "Map/Tree Recipe")]
public class TreeRecipe : ScriptableObject
{
    public TreeForm form = TreeForm.Conifer;
    [Tooltip("Distinct meshes built per match. Instances pick one at random.")]
    [Range(1, 8)]
    public int variants = 4;

    [Header("Trunk")]
    public Vector2 height = new Vector2(12f, 18f);
    [Tooltip("Base radius at the reference height of 15 m; scaled with each variant's height.")]
    public float trunkRadius = 0.3f;
    [Tooltip("Top radius as a fraction of the base.")]
    [Range(0.02f, 1f)]
    public float taper = 0.12f;
    [Tooltip("Sideways bend of the trunk as a fraction of height.")]
    [Range(0f, 0.6f)]
    public float lean = 0.04f;

    [Header("Crown")]
    [Tooltip("Fraction of the height where branches start.")]
    [Range(0f, 0.95f)]
    public float crownStart = 0.3f;
    [Tooltip("Crown radius in metres at the reference height.")]
    public float crownRadius = 3.2f;
    [Tooltip("Whorls (conifer), main branches (broadleaf, dead), fronds (palm) or arms (cactus).")]
    [Range(0, 40)]
    public int branchCount = 14;
    [Tooltip("Leaf or twig cards per branch at full detail.")]
    [Range(0, 40)]
    public int cardsPerBranch = 7;
    [Tooltip("Edge length of one leaf card in metres.")]
    public float cardSize = 1.4f;
    [Tooltip("How far branches droop, 0 level, 1 steeply down.")]
    [Range(0f, 1f)]
    public float droop = 0.25f;

    [Header("Materials")]
    public Material barkMaterial;
    [Tooltip("Custom/Foliage material for leaves, twigs or fronds.")]
    public Material leafMaterial;
    [Tooltip("Metres of bark per texture repeat.")]
    public float barkTile = 2f;
    [Tooltip("Random tint applied per card through vertex colour, for colour variation within a crown.")]
    [Range(0f, 0.5f)]
    public float leafTintVariation = 0.18f;
}
