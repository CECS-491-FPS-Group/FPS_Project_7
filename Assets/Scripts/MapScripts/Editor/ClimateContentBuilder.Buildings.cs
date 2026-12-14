using UnityEditor;
using UnityEngine;

public static partial class ClimateContentBuilder
{
    /// <summary>Per-climate building character plus the finishing materials every style shares: interior plaster, painted trim, furniture wood, metal and window glass.</summary>
    static void BuildingFinish(BuildingStyle style, bool masonry, float wing, float balcony, float chimney, float roofAccess, float shutters, float furnishing, float commercial)
    {
        style.masonryTrim = masonry;
        style.wingChance = wing;
        style.balconyChance = balcony;
        style.chimneyChance = chimney;
        style.roofAccessChance = roofAccess;
        style.shutterChance = shutters;
        style.furnishing = furnishing;
        style.commercialShare = commercial;
        style.detailTextureScale = 1.5f;

        style.interiorWallMaterial = SurfaceMat("plastered_wall_02", new MatOptions { Grime = 0.1f, NormalStrength = 0.7f, Variant = "Interior" });
        style.trimMaterial = SurfaceMat("plastered_wall_02", new MatOptions { Grime = 0.25f, NormalStrength = 0.4f, Variant = "Trim" });
        style.furnitureMaterial = SurfaceMat("raw_plank_wall", new MatOptions { Grime = 0.05f, NormalStrength = 0.8f, Variant = "Furniture" });
        style.metalMaterial = Mat("Building_Metal", null, null, null, null, new MatOptions { Grime = 0.1f, Roughness = 0.42f });
        style.glassMaterial = GlassMat();
    }

    static Material GlassMat()
    {
        Shader shader = Shader.Find("Custom/BuildingGlass");
        if (shader == null)
        {
            Debug.LogError("Shader Custom/BuildingGlass not found; windows will have no glass.");
            return null;
        }

        string path = MaterialsFolder + "Building_Glass.mat";
        Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            material = new Material(shader);
            AssetDatabase.CreateAsset(material, path);
        }
        material.shader = shader;
        material.enableInstancing = true;
        material.SetColor("_BaseColor", new Color(0.16f, 0.22f, 0.24f, 0.3f));
        material.SetFloat("_Reflectivity", 0.85f);
        material.SetFloat("_Smoothness", 0.93f);
        material.SetFloat("_Dirt", 0.3f);
        material.renderQueue = 3000;
        EditorUtility.SetDirty(material);
        return material;
    }
}
