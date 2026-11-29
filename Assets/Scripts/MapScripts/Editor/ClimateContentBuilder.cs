using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>Generates every climate from the CC0 content in Terrain Assets/Content: materials, model prefabs, tree recipes,
/// surface sets, vegetation sets, building styles, layouts, atmospheres and the climate catalog.
/// Re-running it overwrites the generated assets in place (GUIDs are kept), so tuning lives here in reviewable code.</summary>
public static partial class ClimateContentBuilder
{
    const string Content = MapContentImporter.ContentRoot;
    const string Generated = Content + "Generated/";
    const string MaterialsFolder = Generated + "Materials/";
    const string PrefabsFolder = Generated + "Prefabs/";
    const string TreesFolder = Generated + "Trees/";
    const string ClimatesFolder = Generated + "Climates/";
    const string CatalogPath = "Assets/Terrain Assets/Resources/ClimateCatalog.asset";

    const string BaseWorldPath = "Assets/Terrain Assets/New World Settings.asset";
    const string BaseLayoutPath = "Assets/Terrain Assets/New Layout Settings.asset";
    const string BaseStructurePath = "Assets/Terrain Assets/New Structure Settings.asset";
    const string BaseHeightPath = "Assets/Terrain Assets/New Height Map Settings 1.asset";

    static Shader surfaceShader;
    /// <summary>Median sky luminance every HDRI is scaled to.</summary>
    const float SkyTargetLuminance = 0.35f;
    const float OvercastTargetLuminance = 0.95f;
    /// <summary>Ambient fill relative to the measured sky; above 1 because indirect light from the terrain itself is not simulated.</summary>
    const float AmbientScale = 1.6f;
    static readonly Dictionary<string, GameObject[]> prefabCache = new Dictionary<string, GameObject[]>();

    /// <summary>Bakes the foliage card textures and then rebuilds every climate. One entry point for batch mode.</summary>
    [MenuItem("Tools/Map/Content/Bake Foliage And Build All")]
    public static void BakeAndBuildAll()
    {
        FoliageTextureBaker.BakeAll();
        BuildAll();
    }

    [MenuItem("Tools/Map/Content/Build All Climate Content")]
    public static void BuildAll()
    {
        surfaceShader = Shader.Find("Custom/SurfaceARM");
        if (surfaceShader == null)
        {
            throw new InvalidOperationException("Custom/SurfaceARM shader not found.");
        }

        EnsureFolder(MaterialsFolder);
        EnsureFolder(PrefabsFolder);
        EnsureFolder(TreesFolder);
        EnsureFolder(ClimatesFolder);
        EnsureFolder("Assets/Terrain Assets/Resources/");
        prefabCache.Clear();

        List<ClimateProfile> climates = BuildClimates();

        ClimateCatalog catalog = LoadOrCreate<ClimateCatalog>(CatalogPath);
        catalog.climates = climates.ToArray();
        EditorUtility.SetDirty(catalog);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Debug.Log("[ClimateContentBuilder] Built " + climates.Count + " climates into " + Generated + " and " + CatalogPath);
        if (Application.isBatchMode)
        {
            EditorApplication.Exit(0);
        }
    }

    // ------------------------------------------------------------------ assets

    static void EnsureFolder(string folder)
    {
        string path = folder.TrimEnd('/');
        if (AssetDatabase.IsValidFolder(path))
        {
            return;
        }
        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        EnsureFolder(parent + "/");
        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }

    static T LoadOrCreate<T>(string path) where T : ScriptableObject
    {
        T asset = AssetDatabase.LoadAssetAtPath<T>(path);
        if (asset == null)
        {
            asset = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(asset, path);
        }
        return asset;
    }

    static Texture2D Tex(string path)
    {
        Texture2D texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        if (texture == null && File.Exists(path))
        {
            AssetDatabase.ImportAsset(path);
            texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }
        return texture;
    }

    static Texture2D FirstTex(params string[] paths)
    {
        foreach (string path in paths)
        {
            Texture2D texture = Tex(path);
            if (texture != null)
            {
                return texture;
            }
        }
        return null;
    }

    // ------------------------------------------------------------------ materials

    sealed class MatOptions
    {
        public Color Colour = Color.white;
        public Vector2 Tiling = Vector2.one;
        public bool AlphaClip;
        public bool DoubleSided;
        public bool Wind;
        public bool WindFromVertexAlpha = true;
        public float Translucency;
        public float Roughness = 0.8f;
        public float NormalStrength = 1f;
        public float Cutoff = 0.45f;
        public float VertexColour = 1f;
        /// <summary>Weathering amount for Custom/SurfaceARM (buildings).</summary>
        public float Grime;
        /// <summary>Suffix for the material asset name, so two differently tinted materials from one texture set get separate assets.</summary>
        public string Variant;
    }

    static Material Mat(string name, Texture2D albedo, Texture2D normal, Texture2D arm, Texture2D alpha, MatOptions options)
    {
        string path = MaterialsFolder + name + ".mat";
        Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            material = new Material(surfaceShader);
            AssetDatabase.CreateAsset(material, path);
        }
        material.shader = surfaceShader;
        material.enableInstancing = true;

        material.SetTexture("_BaseMap", albedo);
        material.SetTextureScale("_BaseMap", options.Tiling);
        material.SetColor("_BaseColor", options.Colour);
        material.SetTexture("_NormalMap", normal);
        material.SetFloat("_NormalStrength", options.NormalStrength);
        material.SetFloat("_Roughness", options.Roughness);
        material.SetFloat("_VertexColourStrength", options.VertexColour);
        material.SetFloat("_Grime", options.Grime);
        Keyword(material, "_ARMMAP", "_UseARM", arm != null);
        material.SetTexture("_ARMMap", arm);
        Keyword(material, "_ALPHAMAP", "_UseAlphaMap", alpha != null);
        material.SetTexture("_AlphaMap", alpha);
        Keyword(material, "_ALPHATEST_ON", "_AlphaClip", options.AlphaClip);
        material.SetFloat("_Cutoff", options.Cutoff);
        material.SetFloat("_Cull", options.DoubleSided ? 0f : 2f);
        material.SetFloat("_Translucency", options.Translucency);
        Keyword(material, "_WIND", "_Wind", options.Wind);
        material.SetFloat("_WindSource", options.WindFromVertexAlpha ? 1f : 0f);
        material.renderQueue = options.AlphaClip ? 2450 : 2000;
        EditorUtility.SetDirty(material);
        return material;
    }

    static void Keyword(Material material, string keyword, string toggle, bool on)
    {
        material.SetFloat(toggle, on ? 1f : 0f);
        if (on)
        {
            material.EnableKeyword(keyword);
        }
        else
        {
            material.DisableKeyword(keyword);
        }
    }

    /// <summary>Material from a Surfaces/&lt;id&gt; texture set. Set options.Variant when the same textures are also used with a different tint.</summary>
    static Material SurfaceMat(string id, MatOptions options = null)
    {
        options = options ?? new MatOptions();
        string folder = Content + "Surfaces/" + id + "/";
        return Mat("Surface_" + id + VariantSuffix(options), Tex(folder + id + "_diff.jpg"), Tex(folder + id + "_nor.jpg"),
            FirstTex(folder + id + "_arm.jpg", folder + id + "_arm.png"), null, options);
    }

    static string VariantSuffix(MatOptions options)
    {
        return string.IsNullOrEmpty(options.Variant) ? "" : "_" + options.Variant;
    }

    static Material GroundMat(string id, MatOptions options = null)
    {
        options = options ?? new MatOptions();
        string folder = Content + "Ground/" + id + "/";
        return Mat("Ground_" + id + VariantSuffix(options), Tex(folder + id + "_diff.jpg"), Tex(folder + id + "_nor.jpg"),
            FirstTex(folder + id + "_arm.jpg", folder + id + "_arm.png"), null, options);
    }

    /// <summary>Road strips are 2 x half-width metres across (U 0..1) and roadTextureLength metres per V; tiling converts that to the texture's real size.</summary>
    static Material RoadMat(string groundId, float textureMetres, float roadWidth, float roadTextureLength, Color tint)
    {
        MatOptions options = new MatOptions
        {
            Tiling = new Vector2(roadWidth / textureMetres, roadTextureLength / textureMetres),
            Colour = tint
        };
        Material material = GroundMat(groundId, options);
        // One asset per distinct look: climates sharing a road texture keep their own width and tint.
        string path = MaterialsFolder + "Road_" + groundId + "_" + Mathf.RoundToInt(roadWidth) + "m_" + ColorUtility.ToHtmlStringRGB(tint) + ".mat";
        Material road = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (road == null)
        {
            road = new Material(material);
            AssetDatabase.CreateAsset(road, path);
        }
        else
        {
            road.CopyPropertiesFromMaterial(material);
            road.shader = material.shader;
        }
        road.shaderKeywords = material.shaderKeywords;
        road.enableInstancing = true;
        EditorUtility.SetDirty(road);
        return road;
    }

    static Material WaterMat(string name, Color shallow, Color deep, float depthFade, float clarity, float waveScale, float waveStrength)
    {
        string path = MaterialsFolder + "Water_" + name + ".mat";
        Shader shader = Shader.Find("Custom/Water");
        Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            material = new Material(shader);
            AssetDatabase.CreateAsset(material, path);
        }
        material.shader = shader;
        material.SetColor("_ShallowColour", shallow);
        material.SetColor("_DeepColour", deep);
        material.SetFloat("_DepthFade", depthFade);
        material.SetFloat("_Clarity", clarity);
        material.SetFloat("_WaveScale", waveScale);
        material.SetFloat("_WaveStrength", waveStrength);
        EditorUtility.SetDirty(material);
        return material;
    }

    static Material GrassMat()
    {
        string path = MaterialsFolder + "Grass.mat";
        Shader shader = Shader.Find("Custom/Grass");
        Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            material = new Material(shader);
            AssetDatabase.CreateAsset(material, path);
        }
        material.shader = shader;
        material.enableInstancing = true;
        material.SetTexture("_BaseMap", Tex(Content + "Foliage/GrassBlades_albedo.png"));
        material.SetFloat("_Cutoff", 0.4f);
        EditorUtility.SetDirty(material);
        return material;
    }

    // ------------------------------------------------------------------ prefabs from Poly Haven models

    /// <summary>Builds prefabs from a Models/&lt;id&gt; FBX. Sets are split into one prefab per member, recentred and grounded; materials are created from the model's texture maps.</summary>
    static GameObject[] ModelPrefabs(string id, bool split, bool foliage, float roughness = 0.8f)
    {
        GameObject[] cached;
        if (prefabCache.TryGetValue(id, out cached))
        {
            return cached;
        }

        string folder = Content + "Models/" + id + "/";
        string fbxPath = folder + id + ".fbx";
        GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
        if (model == null)
        {
            Debug.LogWarning("[ClimateContentBuilder] Missing model " + fbxPath);
            prefabCache[id] = new GameObject[0];
            return prefabCache[id];
        }

        Dictionary<string, Material> materials = new Dictionary<string, Material>();
        foreach (UnityEngine.Object asset in AssetDatabase.LoadAllAssetsAtPath(fbxPath))
        {
            Material slot = asset as Material;
            if (slot == null || materials.ContainsKey(slot.name))
            {
                continue;
            }
            materials[slot.name] = ModelMaterial(id, slot.name, folder, foliage, roughness);
        }

        // Group the renderable nodes into prefabs.
        List<List<Transform>> groups = new List<List<Transform>>();
        Transform root = model.transform;
        if (root.GetComponent<MeshFilter>() != null || !split)
        {
            groups.Add(new List<Transform> { root });
        }
        else
        {
            Dictionary<string, List<Transform>> byToken = new Dictionary<string, List<Transform>>();
            List<string> order = new List<string>();
            for (int i = 0; i < root.childCount; i++)
            {
                Transform child = root.GetChild(i);
                string token = MemberToken(child.name);
                List<Transform> list;
                if (!byToken.TryGetValue(token, out list))
                {
                    list = new List<Transform>();
                    byToken[token] = list;
                    order.Add(token);
                }
                list.Add(child);
            }
            foreach (string token in order)
            {
                groups.Add(byToken[token]);
            }
        }

        List<GameObject> prefabs = new List<GameObject>();
        for (int g = 0; g < groups.Count; g++)
        {
            string suffix = groups.Count > 1 ? "_" + MemberToken(groups[g][0].name) : "";
            prefabs.Add(BuildPrefab(id + suffix, model, groups[g], materials));
        }

        prefabCache[id] = prefabs.ToArray();
        return prefabCache[id];
    }

    static string MemberToken(string nodeName)
    {
        string name = System.Text.RegularExpressions.Regex.Replace(nodeName, "_LOD\\d+$", "");
        int underscore = name.LastIndexOf('_');
        return underscore >= 0 ? name.Substring(underscore + 1) : name;
    }

    static Material ModelMaterial(string id, string slot, string folder, bool foliage, float roughness)
    {
        string prefix = File.Exists(folder + slot + "_diff_1k.jpg") ? slot : id;
        Texture2D albedo = FirstTex(folder + prefix + "_diff_1k.jpg", folder + prefix + "_diffuse_1k.jpg");
        Texture2D normal = Tex(folder + prefix + "_nor_gl_1k.jpg");
        Texture2D arm = Tex(folder + prefix + "_arm_1k.jpg");
        Texture2D alpha = FirstTex(folder + prefix + "_alpha_1k.png", folder + prefix + "_opacity_1k.png");
        bool clip = alpha != null;

        MatOptions options = new MatOptions
        {
            AlphaClip = clip,
            DoubleSided = clip,
            Translucency = clip && foliage ? 0.3f : 0f,
            Roughness = roughness,
            VertexColour = 0f
        };
        return Mat("Model_" + slot, albedo, normal, arm, alpha, options);
    }

    /// <summary>Copies the group's nodes under a clean root, keeps their rotation and scale, centres them over the origin and puts their lowest point at y = 0.</summary>
    static GameObject BuildPrefab(string name, GameObject model, List<Transform> nodes, Dictionary<string, Material> materials)
    {
        Transform modelRoot = model.transform;
        GameObject root = new GameObject(name);
        LODGroup sourceGroup = model.GetComponent<LODGroup>();

        List<Renderer> created = new List<Renderer>();
        Dictionary<Renderer, Renderer> mapping = new Dictionary<Renderer, Renderer>();

        foreach (Transform node in nodes)
        {
            CopyNode(node, modelRoot, root.transform, materials, created, mapping);
        }

        // Centre and ground using mesh bounds in prefab space.
        Bounds bounds = new Bounds();
        bool any = false;
        foreach (Renderer renderer in created)
        {
            MeshFilter filter = renderer.GetComponent<MeshFilter>();
            if (filter == null || filter.sharedMesh == null)
            {
                continue;
            }
            Matrix4x4 toRoot = root.transform.worldToLocalMatrix * renderer.transform.localToWorldMatrix;
            Bounds b = TransformBounds(filter.sharedMesh.bounds, toRoot);
            if (!any)
            {
                bounds = b;
                any = true;
            }
            else
            {
                bounds.Encapsulate(b);
            }
        }

        Vector3 shift = new Vector3(-bounds.center.x, -bounds.min.y, -bounds.center.z);
        for (int i = 0; i < root.transform.childCount; i++)
        {
            root.transform.GetChild(i).localPosition += shift;
        }

        if (sourceGroup != null)
        {
            LOD[] lods = sourceGroup.GetLODs();
            LOD[] copied = new LOD[lods.Length];
            for (int i = 0; i < lods.Length; i++)
            {
                List<Renderer> renderers = new List<Renderer>();
                foreach (Renderer r in lods[i].renderers)
                {
                    Renderer copy;
                    if (r != null && mapping.TryGetValue(r, out copy))
                    {
                        renderers.Add(copy);
                    }
                }
                copied[i] = new LOD(lods[i].screenRelativeTransitionHeight, renderers.ToArray());
            }
            root.AddComponent<LODGroup>().SetLODs(copied);
        }

        string path = PrefabsFolder + name + ".prefab";
        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
        UnityEngine.Object.DestroyImmediate(root);
        return prefab;
    }

    static void CopyNode(Transform source, Transform modelRoot, Transform parent, Dictionary<string, Material> materials,
        List<Renderer> created, Dictionary<Renderer, Renderer> mapping)
    {
        MeshFilter filter = source.GetComponent<MeshFilter>();
        MeshRenderer renderer = source.GetComponent<MeshRenderer>();

        if (filter != null && renderer != null)
        {
            GameObject copy = new GameObject(source.name);
            copy.transform.SetParent(parent, false);
            Matrix4x4 local = modelRoot.worldToLocalMatrix * source.localToWorldMatrix;
            copy.transform.localPosition = local.GetColumn(3);
            copy.transform.localRotation = local.rotation;
            copy.transform.localScale = local.lossyScale;
            copy.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
            MeshRenderer copyRenderer = copy.AddComponent<MeshRenderer>();

            Material[] slots = renderer.sharedMaterials;
            Material[] assigned = new Material[slots.Length];
            for (int i = 0; i < slots.Length; i++)
            {
                Material material;
                assigned[i] = slots[i] != null && materials.TryGetValue(slots[i].name, out material) ? material : null;
            }
            copyRenderer.sharedMaterials = assigned;
            created.Add(copyRenderer);
            mapping[renderer] = copyRenderer;
        }

        for (int i = 0; i < source.childCount; i++)
        {
            CopyNode(source.GetChild(i), modelRoot, parent, materials, created, mapping);
        }
    }

    static Bounds TransformBounds(Bounds local, Matrix4x4 matrix)
    {
        Vector3 centre = matrix.MultiplyPoint3x4(local.center);
        Vector3 e = local.extents;
        Vector3 x = matrix.MultiplyVector(new Vector3(e.x, 0f, 0f));
        Vector3 y = matrix.MultiplyVector(new Vector3(0f, e.y, 0f));
        Vector3 z = matrix.MultiplyVector(new Vector3(0f, 0f, e.z));
        Vector3 size = new Vector3(
            Mathf.Abs(x.x) + Mathf.Abs(y.x) + Mathf.Abs(z.x),
            Mathf.Abs(x.y) + Mathf.Abs(y.y) + Mathf.Abs(z.y),
            Mathf.Abs(x.z) + Mathf.Abs(y.z) + Mathf.Abs(z.z));
        return new Bounds(centre, size * 2f);
    }

    // ------------------------------------------------------------------ trees

    static Material frondMaterial;
    static Material frondSnowMaterial;
    static Material clusterMaterial;

    static void BuildFoliageMaterials()
    {
        Texture2D frond = Tex(Content + "Foliage/ConiferFrond_albedo.png");
        Texture2D frondNormal = Tex(Content + "Foliage/ConiferFrond_normal.png");
        Texture2D cluster = Tex(Content + "Foliage/BroadleafCluster_albedo.png");
        Texture2D clusterNormal = Tex(Content + "Foliage/BroadleafCluster_normal.png");

        frondMaterial = Mat("Foliage_ConiferFrond", frond, frondNormal, null, null, new MatOptions
        {
            AlphaClip = true, DoubleSided = true, Wind = true, Translucency = 0.25f, Roughness = 0.7f,
            Colour = new Color(0.82f, 0.9f, 0.78f), Cutoff = 0.5f
        });
        frondSnowMaterial = Mat("Foliage_ConiferFrondSnow", frond, frondNormal, null, null, new MatOptions
        {
            AlphaClip = true, DoubleSided = true, Wind = true, Translucency = 0.15f, Roughness = 0.6f,
            Colour = new Color(1.25f, 1.3f, 1.35f), Cutoff = 0.5f
        });
        clusterMaterial = Mat("Foliage_BroadleafCluster", cluster, clusterNormal, null, null, new MatOptions
        {
            AlphaClip = true, DoubleSided = true, Wind = true, Translucency = 0.35f, Roughness = 0.65f,
            Colour = new Color(0.72f, 0.92f, 0.55f), Cutoff = 0.5f
        });
    }

    static Material LeafVariant(string name, Color colour)
    {
        Material material = Mat("Foliage_" + name, clusterMaterial.GetTexture("_BaseMap") as Texture2D,
            clusterMaterial.GetTexture("_NormalMap") as Texture2D, null, null, new MatOptions
            {
                AlphaClip = true, DoubleSided = true, Wind = true, Translucency = 0.35f, Roughness = 0.65f, Colour = colour, Cutoff = 0.5f
            });
        return material;
    }

    static TreeRecipe Tree(string name, TreeForm form, Action<TreeRecipe> configure)
    {
        TreeRecipe recipe = LoadOrCreate<TreeRecipe>(TreesFolder + name + ".asset");
        recipe.form = form;
        configure(recipe);
        EditorUtility.SetDirty(recipe);
        return recipe;
    }

    // ------------------------------------------------------------------ helpers for climate definitions

    static SurfaceLayer Ground(string id, float tile, Action<SurfaceLayer> configure)
    {
        string folder = Content + "Ground/" + id + "/";
        SurfaceLayer layer = new SurfaceLayer
        {
            name = id,
            albedo = Tex(folder + id + "_diff.jpg"),
            normal = Tex(folder + id + "_nor.jpg"),
            arm = FirstTex(folder + id + "_arm.jpg", folder + id + "_arm.png"),
            tileSize = tile,
            // Ground reads matte at terrain scale; wet, snowy and icy layers raise this.
            smoothness = 0.38f,
            normalStrength = 1f
        };
        if (layer.albedo == null)
        {
            Debug.LogWarning("[ClimateContentBuilder] Missing ground texture " + folder + id + "_diff.jpg");
        }
        configure(layer);
        return layer;
    }

    static void Range(ClimateProfile climate, MapParam param, float min, float max)
    {
        climate.SetRange(new ParamRange(param, min, max));
    }

    static VegetationPrototype Proto(string name, VegetationKind kind, float density, float spacing, Action<VegetationPrototype> configure)
    {
        VegetationPrototype prototype = new VegetationPrototype
        {
            name = name,
            kind = kind,
            densityPerHectare = density,
            minSpacing = spacing,
            collider = kind == VegetationKind.Tree ? VegetationCollider.Capsule
                : kind == VegetationKind.Rock ? VegetationCollider.ConvexMesh
                : VegetationCollider.None,
            walkable = kind == VegetationKind.Rock,
            drawDistance = kind == VegetationKind.Tree ? 700f : kind == VegetationKind.Rock ? 450f : 220f
        };
        configure(prototype);
        return prototype;
    }

    static void UsePrefabs(VegetationPrototype prototype, GameObject[] prefabs)
    {
        if (prefabs.Length == 0)
        {
            return;
        }
        prototype.prefab = prefabs[0];
        GameObject[] rest = new GameObject[prefabs.Length - 1];
        Array.Copy(prefabs, 1, rest, 0, rest.Length);
        prototype.variants = rest;
    }

    /// <summary>Points the climate's sun at the sun painted into its HDRI, so shadows match the sky.</summary>
    static void SkyFromHdri(AtmosphereSettings atmosphere, string hdriId, float minElevation, float maxElevation)
    {
        string path = Content + "Skies/" + hdriId + ".hdr";
        atmosphere.skyCubemap = AssetDatabase.LoadAssetAtPath<Cubemap>(path);
        if (atmosphere.skyCubemap == null)
        {
            Debug.LogWarning("[ClimateContentBuilder] Missing sky " + path);
            return;
        }

        HdrSunFinder.SkyInfo sun = HdrSunFinder.Find(path);
        // Unity's lat-long mapping puts u at longitude (0.5 - u) * 2pi measured from +X toward +Z.
        float longitude = (0.5f - sun.U) * Mathf.PI * 2f;
        Vector3 toSun = new Vector3(Mathf.Cos(longitude), 0f, Mathf.Sin(longitude));
        float azimuth = Mathf.Atan2(-toSun.x, -toSun.z) * Mathf.Rad2Deg;
        atmosphere.sunAzimuth = (azimuth + 360f) % 360f;
        atmosphere.sunElevation = Mathf.Clamp(sun.Elevation, minElevation, maxElevation);
        atmosphere.skyRotation = 0f;

        // Poly Haven skies are stored in roughly physical units, so a clear noon sky is several times brighter than an
        // overcast one. Normalising the median sky brightness gives every climate the same ambient level before grading.
        // Overcast skies are the main light source, so they are kept brighter than clear skies whose light comes from the sun.
        float contrastRatio = sun.MedianSky > 0f ? sun.Peak / sun.MedianSky : 100f;
        float target = contrastRatio < 12f ? OvercastTargetLuminance : contrastRatio < 1000f ? (SkyTargetLuminance + OvercastTargetLuminance) * 0.5f : SkyTargetLuminance;
        float exposure = Mathf.Clamp(target / Mathf.Max(sun.MedianSky, 1e-4f), 0.08f, 2.5f);
        atmosphere.skyExposure = exposure;

        // Ambient from the measured sky with the sun masked out. Puresky images have little real ground below the horizon,
        // so the ground term is a dimmed horizon.
        atmosphere.useTrilightAmbient = true;
        atmosphere.ambientSky = sun.Zenith * exposure * AmbientScale;
        atmosphere.ambientEquator = sun.Horizon * exposure * AmbientScale;
        atmosphere.ambientGround = sun.Horizon * exposure * AmbientScale * 0.35f;

        // A weak peak over the median sky means overcast: soften the sun and lean on ambient light.
        float contrast = sun.MedianSky > 0f ? sun.Peak / sun.MedianSky : 100f;
        if (contrast < 12f)
        {
            atmosphere.sunIntensity *= 0.55f;
            atmosphere.shadowStrength = Mathf.Min(atmosphere.shadowStrength, 0.55f);
            atmosphere.ambientIntensity *= 1.25f;
        }

        Debug.Log(string.Format("[ClimateContentBuilder] {0}: sun u={1:F3} elevation={2:F1} -> azimuth {3:F0}, contrast {4:F0}, median sky {5:F3} -> exposure {6:F2}",
            hdriId, sun.U, sun.Elevation, atmosphere.sunAzimuth, contrast, sun.MedianSky, atmosphere.skyExposure));
    }

    static LayoutSettings Layout(string climate, Action<LayoutSettings> configure)
    {
        LayoutSettings template = AssetDatabase.LoadAssetAtPath<LayoutSettings>(BaseLayoutPath);
        string path = ClimatesFolder + climate + "/" + climate + " Layout.asset";
        LayoutSettings layout = AssetDatabase.LoadAssetAtPath<LayoutSettings>(path);
        if (layout == null)
        {
            layout = UnityEngine.Object.Instantiate(template);
            AssetDatabase.CreateAsset(layout, path);
        }
        else
        {
            EditorUtility.CopySerialized(template, layout);
        }
        layout.autoUpdate = false;
        configure(layout);
        EditorUtility.SetDirty(layout);
        return layout;
    }

    static StructureSettings Structures(string climate, BuildingStyle style)
    {
        StructureSettings template = AssetDatabase.LoadAssetAtPath<StructureSettings>(BaseStructurePath);
        StructureSettings structures = LoadOrCreate<StructureSettings>(ClimatesFolder + climate + "/" + climate + " Structures.asset");
        structures.buildingPrefabs = new GameObject[0];
        structures.buildingStyle = style;
        structures.proceduralShare = 1f;
        structures.buildingFootprintFill = 0.85f;
        structures.faceNearestRoad = true;
        if (template != null)
        {
            structures.bridgeStart = template.bridgeStart;
            structures.bridgeMiddle = template.bridgeMiddle;
            structures.bridgeEnd = template.bridgeEnd;
            structures.bridgeMiddleLength = template.bridgeMiddleLength;
            structures.bridgePivotOffset = template.bridgePivotOffset;
        }
        EditorUtility.SetDirty(structures);
        return structures;
    }

    static BuildingStyle Style(string climate, Action<BuildingStyle> configure)
    {
        BuildingStyle style = LoadOrCreate<BuildingStyle>(ClimatesFolder + climate + "/" + climate + " Buildings.asset");
        configure(style);
        EditorUtility.SetDirty(style);
        return style;
    }

    static TerrainSurfaceSet Surface(string climate, Action<TerrainSurfaceSet> configure)
    {
        TerrainSurfaceSet set = LoadOrCreate<TerrainSurfaceSet>(ClimatesFolder + climate + "/" + climate + " Surface.asset");
        configure(set);
        EditorUtility.SetDirty(set);
        return set;
    }

    static VegetationSet Vegetation(string climate, Action<VegetationSet> configure)
    {
        VegetationSet set = LoadOrCreate<VegetationSet>(ClimatesFolder + climate + "/" + climate + " Vegetation.asset");
        set.grass = new GrassSettings();
        configure(set);
        EditorUtility.SetDirty(set);
        return set;
    }

    static ClimateProfile Profile(string folderName, string id, string displayName, Action<ClimateProfile> configure)
    {
        EnsureFolder(ClimatesFolder + folderName + "/");
        ClimateProfile profile = LoadOrCreate<ClimateProfile>(ClimatesFolder + folderName + "/" + folderName + ".asset");
        profile.id = id;
        profile.displayName = displayName;
        profile.ranges = null;
        profile.EnsureRanges();
        profile.atmosphere = new AtmosphereSettings();
        configure(profile);
        EditorUtility.SetDirty(profile);
        return profile;
    }

    static AnimationCurve Curve(params float[] timeValuePairs)
    {
        Keyframe[] keys = new Keyframe[timeValuePairs.Length / 2];
        for (int i = 0; i < keys.Length; i++)
        {
            keys[i] = new Keyframe(timeValuePairs[i * 2], timeValuePairs[i * 2 + 1]);
        }
        AnimationCurve curve = new AnimationCurve(keys);
        for (int i = 0; i < keys.Length; i++)
        {
            AnimationUtility.SetKeyLeftTangentMode(curve, i, AnimationUtility.TangentMode.Auto);
            AnimationUtility.SetKeyRightTangentMode(curve, i, AnimationUtility.TangentMode.Auto);
        }
        return curve;
    }

    static Color Hex(string hex)
    {
        Color colour;
        ColorUtility.TryParseHtmlString(hex, out colour);
        return colour;
    }
}
