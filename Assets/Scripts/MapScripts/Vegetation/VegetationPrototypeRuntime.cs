using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>One mesh and material drawn for one LOD of a variant.</summary>
public sealed class VegetationRenderPart
{
    public Mesh Mesh;
    public int SubMesh;
    public Material Material;
    public Matrix4x4 Local;
    public bool IdentityLocal;
    public bool CastShadows;
}

/// <summary>One model of a prototype, broken into instanced draws per LOD.</summary>
public sealed class VegetationVariant
{
    public List<VegetationRenderPart>[] Lods;
    /// <summary>Camera distance at which each LOD stops being used, at instance scale 1.</summary>
    public float[] LodDistances;
    public Bounds Bounds;
    public Mesh ColliderMesh;
    /// <summary>Transform of the collider mesh relative to the instance root (imported models are often rotated and scaled inside).</summary>
    public Matrix4x4 ColliderLocal = Matrix4x4.identity;

    public int LodFor(float distance, float scale)
    {
        float scaled = distance / Mathf.Max(0.01f, scale);
        for (int i = 0; i < LodDistances.Length; i++)
        {
            if (scaled <= LodDistances[i])
            {
                return i;
            }
        }
        return -1;
    }
}

/// <summary>Render and collision data extracted from a prototype's prefabs once per match.</summary>
public sealed class VegetationPrototypeRuntime
{
    public readonly VegetationPrototype Source;
    public readonly VegetationVariant[] Variants;
    public readonly float TrunkRadius;
    public readonly float Height;
    public readonly float FootprintRadius;

    static readonly Dictionary<Material, Material> instancedMaterials = new Dictionary<Material, Material>();

    VegetationPrototypeRuntime(VegetationPrototype source, VegetationVariant[] variants, float trunkRadius, float height, float footprint)
    {
        Source = source;
        Variants = variants;
        TrunkRadius = trunkRadius;
        Height = height;
        FootprintRadius = footprint;
    }

    public bool HasRenderData
    {
        get { return Variants.Length > 0; }
    }

    public static VegetationPrototypeRuntime Create(VegetationPrototype prototype, float distanceScale, int seed)
    {
        if (prototype.proceduralTree != null)
        {
            return CreateProcedural(prototype, distanceScale, seed);
        }

        List<GameObject> prefabs = new List<GameObject>();
        if (prototype.prefab != null)
        {
            prefabs.Add(prototype.prefab);
        }
        if (prototype.variants != null)
        {
            for (int i = 0; i < prototype.variants.Length; i++)
            {
                if (prototype.variants[i] != null)
                {
                    prefabs.Add(prototype.variants[i]);
                }
            }
        }

        List<VegetationVariant> variants = new List<VegetationVariant>();
        Bounds combined = new Bounds(Vector3.zero, Vector3.zero);
        bool first = true;

        for (int i = 0; i < prefabs.Count; i++)
        {
            VegetationVariant variant = BuildVariant(prefabs[i], prototype, distanceScale);
            if (variant == null)
            {
                continue;
            }

            variants.Add(variant);
            if (first)
            {
                combined = variant.Bounds;
                first = false;
            }
            else
            {
                combined.Encapsulate(variant.Bounds);
            }
        }

        float height = prototype.colliderHeight > 0f ? prototype.colliderHeight : Mathf.Max(0.2f, combined.max.y);
        float halfWidth = Mathf.Max(combined.extents.x, combined.extents.z);

        float trunk;
        float footprint;
        switch (prototype.kind)
        {
            case VegetationKind.Tree:
                trunk = prototype.colliderRadius > 0f ? prototype.colliderRadius : Mathf.Clamp(height * 0.03f, 0.12f, 0.55f);
                footprint = trunk * 2.2f;
                break;
            case VegetationKind.Rock:
                trunk = prototype.colliderRadius > 0f ? prototype.colliderRadius : halfWidth * 0.8f;
                footprint = Mathf.Max(0.2f, halfWidth * 0.85f);
                break;
            case VegetationKind.Bush:
                trunk = prototype.colliderRadius > 0f ? prototype.colliderRadius : halfWidth * 0.5f;
                footprint = Mathf.Max(0.2f, halfWidth * 0.6f);
                break;
            default:
                trunk = 0.05f;
                footprint = Mathf.Max(0.1f, halfWidth * 0.3f);
                break;
        }

        return new VegetationPrototypeRuntime(prototype, variants.ToArray(), trunk, height, footprint);
    }

    readonly List<Mesh> ownedMeshes = new List<Mesh>();

    /// <summary>Destroys meshes generated for procedural trees.</summary>
    public void Dispose()
    {
        for (int i = 0; i < ownedMeshes.Count; i++)
        {
            GeneratedObjects.Destroy(ownedMeshes[i]);
        }
        ownedMeshes.Clear();
    }

    static VegetationPrototypeRuntime CreateProcedural(VegetationPrototype prototype, float distanceScale, int seed)
    {
        TreeRecipe recipe = prototype.proceduralTree;
        int count = Mathf.Max(1, recipe.variants);
        List<VegetationVariant> variants = new List<VegetationVariant>();
        List<Mesh> meshes = new List<Mesh>();
        float radius = 0f;
        float height = 0f;

        for (int v = 0; v < count; v++)
        {
            ProceduralTreeBuilder.Result built = ProceduralTreeBuilder.Build(recipe, seed, v);
            VegetationVariant variant = new VegetationVariant
            {
                Lods = new List<VegetationRenderPart>[built.Lods.Length],
                LodDistances = new float[built.Lods.Length]
            };

            for (int lod = 0; lod < built.Lods.Length; lod++)
            {
                Mesh mesh = built.Lods[lod];
                meshes.Add(mesh);
                List<VegetationRenderPart> parts = new List<VegetationRenderPart>();
                if (recipe.barkMaterial != null && mesh.GetIndexCount(0) > 0)
                {
                    parts.Add(new VegetationRenderPart { Mesh = mesh, SubMesh = 0, Material = InstancedCopy(recipe.barkMaterial), Local = Matrix4x4.identity, IdentityLocal = true, CastShadows = prototype.castShadows });
                }
                if (recipe.leafMaterial != null && mesh.GetIndexCount(1) > 0)
                {
                    parts.Add(new VegetationRenderPart { Mesh = mesh, SubMesh = 1, Material = InstancedCopy(recipe.leafMaterial), Local = Matrix4x4.identity, IdentityLocal = true, CastShadows = prototype.castShadows });
                }
                variant.Lods[lod] = parts;
            }

            variant.Bounds = built.Lods[0].bounds;
            variant.ColliderMesh = null;
            FillLodDistances(variant, new[] { 0.22f, 0.06f, 0f }, prototype, distanceScale);
            variants.Add(variant);

            radius = Mathf.Max(radius, built.BaseRadius);
            height += built.Height / count;
        }

        float trunk = prototype.colliderRadius > 0f ? prototype.colliderRadius : Mathf.Max(0.08f, radius * 0.9f);
        float colliderHeight = prototype.colliderHeight > 0f ? prototype.colliderHeight : height;
        float footprint = recipe.form == TreeForm.Cactus ? radius * 1.6f : trunk * 2.2f;
        VegetationPrototypeRuntime runtime = new VegetationPrototypeRuntime(prototype, variants.ToArray(), trunk, colliderHeight, footprint);
        runtime.ownedMeshes.AddRange(meshes);
        return runtime;
    }

    static void FillLodDistances(VegetationVariant variant, float[] transitions, VegetationPrototype prototype, float distanceScale)
    {
        Bounds bounds = variant.Bounds;
        float size = Mathf.Max(bounds.size.x, Mathf.Max(bounds.size.y, bounds.size.z));
        float bias = QualitySettings.lodBias * distanceScale;
        float maxDistance = prototype.drawDistance * distanceScale;
        for (int i = 0; i < variant.LodDistances.Length; i++)
        {
            float t = i < transitions.Length ? transitions[i] : 0f;
            float distance = t > 0.0001f ? size / (1.1547f * t) * bias : maxDistance;
            variant.LodDistances[i] = Mathf.Min(distance, maxDistance);
        }
    }

    static VegetationVariant BuildVariant(GameObject prefab, VegetationPrototype prototype, float distanceScale)
    {
        Transform root = prefab.transform;
        Matrix4x4 toRoot = root.worldToLocalMatrix;

        List<Renderer[]> lodRenderers = new List<Renderer[]>();
        List<float> transitions = new List<float>();

        LODGroup group = prefab.GetComponentInChildren<LODGroup>(true);
        if (group != null)
        {
            LOD[] lods = group.GetLODs();
            for (int i = 0; i < lods.Length; i++)
            {
                lodRenderers.Add(lods[i].renderers);
                transitions.Add(lods[i].screenRelativeTransitionHeight);
            }
        }
        else
        {
            lodRenderers.Add(prefab.GetComponentsInChildren<Renderer>(true));
            transitions.Add(0f);
        }

        VegetationVariant variant = new VegetationVariant
        {
            Lods = new List<VegetationRenderPart>[lodRenderers.Count],
            LodDistances = new float[lodRenderers.Count]
        };

        bool hasBounds = false;
        Bounds bounds = new Bounds();
        Mesh lowest = null;
        Matrix4x4 lowestLocal = Matrix4x4.identity;

        for (int lod = 0; lod < lodRenderers.Count; lod++)
        {
            List<VegetationRenderPart> parts = new List<VegetationRenderPart>();
            Renderer[] renderers = lodRenderers[lod];

            for (int r = 0; renderers != null && r < renderers.Length; r++)
            {
                MeshRenderer meshRenderer = renderers[r] as MeshRenderer;
                if (meshRenderer == null)
                {
                    continue;
                }

                MeshFilter filter = meshRenderer.GetComponent<MeshFilter>();
                if (filter == null || filter.sharedMesh == null)
                {
                    continue;
                }

                Mesh mesh = filter.sharedMesh;
                Matrix4x4 local = toRoot * meshRenderer.transform.localToWorldMatrix;
                Material[] materials = meshRenderer.sharedMaterials;

                for (int s = 0; s < mesh.subMeshCount; s++)
                {
                    Material material = s < materials.Length ? materials[s] : materials.Length > 0 ? materials[materials.Length - 1] : null;
                    if (material == null)
                    {
                        continue;
                    }

                    parts.Add(new VegetationRenderPart
                    {
                        Mesh = mesh,
                        SubMesh = s,
                        Material = InstancedCopy(material),
                        Local = local,
                        IdentityLocal = local == Matrix4x4.identity,
                        CastShadows = prototype.castShadows && meshRenderer.shadowCastingMode != ShadowCastingMode.Off
                    });
                }

                Bounds meshBounds = TransformBounds(mesh.bounds, local);
                if (!hasBounds)
                {
                    bounds = meshBounds;
                    hasBounds = true;
                }
                else
                {
                    bounds.Encapsulate(meshBounds);
                }

                lowest = mesh;
                lowestLocal = local;
            }

            variant.Lods[lod] = parts;
        }

        if (!hasBounds)
        {
            return null;
        }

        variant.Bounds = bounds;
        variant.ColliderMesh = lowest;
        variant.ColliderLocal = lowestLocal;

        if (group == null && ShouldGenerateLods(variant.Lods[0]))
        {
            variant = WithGeneratedLods(variant);
            transitions = new List<float> { 0.3f, 0.09f, 0f };
        }

        // Unity's LOD transition is a fraction of screen height. At a 60 degree field of view an object of size S
        // fills fraction h of the screen at distance S / (2 tan(30) h).
        float size = Mathf.Max(bounds.size.x, Mathf.Max(bounds.size.y, bounds.size.z));
        float bias = QualitySettings.lodBias * distanceScale;
        float maxDistance = prototype.drawDistance * distanceScale;
        for (int i = 0; i < transitions.Count; i++)
        {
            float distance = transitions[i] > 0.0001f ? size / (1.1547f * transitions[i]) * bias : maxDistance;
            variant.LodDistances[i] = Mathf.Min(distance, maxDistance);
        }
        variant.LodDistances[transitions.Count - 1] = Mathf.Max(variant.LodDistances[transitions.Count - 1], Mathf.Min(maxDistance, size * 40f));

        return variant;
    }

    static readonly Dictionary<Mesh, Mesh[]> generatedLods = new Dictionary<Mesh, Mesh[]>();

    /// <summary>Opaque single-LOD models above a few thousand vertices get clustered LODs; alpha-cut foliage would lose its shape, so it relies on draw distance instead.</summary>
    static bool ShouldGenerateLods(List<VegetationRenderPart> parts)
    {
        int vertices = 0;
        for (int i = 0; i < parts.Count; i++)
        {
            if (parts[i].Material != null && parts[i].Material.IsKeywordEnabled("_ALPHATEST_ON"))
            {
                return false;
            }
            if (!parts[i].Mesh.isReadable)
            {
                return false;
            }
            vertices += parts[i].Mesh.vertexCount;
        }
        return vertices > 3000;
    }

    static VegetationVariant WithGeneratedLods(VegetationVariant source)
    {
        List<VegetationRenderPart> full = source.Lods[0];
        VegetationVariant variant = new VegetationVariant
        {
            Lods = new List<VegetationRenderPart>[3],
            LodDistances = new float[3],
            Bounds = source.Bounds
        };
        variant.Lods[0] = full;

        for (int lod = 1; lod < 3; lod++)
        {
            List<VegetationRenderPart> parts = new List<VegetationRenderPart>();
            for (int i = 0; i < full.Count; i++)
            {
                VegetationRenderPart part = full[i];
                Mesh[] lods;
                if (!generatedLods.TryGetValue(part.Mesh, out lods) || lods[0] == null)
                {
                    lods = new[] { MeshClusterSimplifier.Simplify(part.Mesh, 28), MeshClusterSimplifier.Simplify(part.Mesh, 11) };
                    generatedLods[part.Mesh] = lods;
                }

                Mesh mesh = lods[lod - 1];
                if (mesh == null)
                {
                    mesh = part.Mesh;
                }

                parts.Add(new VegetationRenderPart
                {
                    Mesh = mesh,
                    SubMesh = part.SubMesh,
                    Material = part.Material,
                    Local = part.Local,
                    IdentityLocal = part.IdentityLocal,
                    CastShadows = part.CastShadows && lod == 1
                });
            }
            variant.Lods[lod] = parts;
        }

        // The coarsest LOD makes the cheapest convex collider.
        variant.ColliderMesh = variant.Lods[2].Count > 0 && variant.Lods[2][0].Mesh != null ? variant.Lods[2][0].Mesh : source.ColliderMesh;
        variant.ColliderLocal = variant.Lods[2].Count > 0 ? variant.Lods[2][0].Local : source.ColliderLocal;
        return variant;
    }

    /// <summary>Instanced drawing needs GPU instancing enabled; imported model materials usually do not have it, so a copy is made once and shared.</summary>
    static Material InstancedCopy(Material material)
    {
        if (material.enableInstancing)
        {
            return material;
        }

        Material copy;
        if (!instancedMaterials.TryGetValue(material, out copy) || copy == null)
        {
            copy = new Material(material) { name = material.name + " (Instanced)", enableInstancing = true, hideFlags = HideFlags.DontSave };
            instancedMaterials[material] = copy;
        }
        return copy;
    }

    static Bounds TransformBounds(Bounds local, Matrix4x4 matrix)
    {
        Vector3 centre = matrix.MultiplyPoint3x4(local.center);
        Vector3 extents = local.extents;
        Vector3 axisX = matrix.MultiplyVector(new Vector3(extents.x, 0f, 0f));
        Vector3 axisY = matrix.MultiplyVector(new Vector3(0f, extents.y, 0f));
        Vector3 axisZ = matrix.MultiplyVector(new Vector3(0f, 0f, extents.z));
        Vector3 size = new Vector3(
            Mathf.Abs(axisX.x) + Mathf.Abs(axisY.x) + Mathf.Abs(axisZ.x),
            Mathf.Abs(axisX.y) + Mathf.Abs(axisY.y) + Mathf.Abs(axisZ.y),
            Mathf.Abs(axisX.z) + Mathf.Abs(axisY.z) + Mathf.Abs(axisZ.z));
        return new Bounds(centre, size * 2f);
    }
}
