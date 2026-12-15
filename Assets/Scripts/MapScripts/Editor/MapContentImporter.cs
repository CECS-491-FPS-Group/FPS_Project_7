using UnityEditor;
using UnityEngine;

/// <summary>Import settings for everything under Terrain Assets/Content, chosen by folder and file suffix so they never drift.
/// Ground layer maps must all share one size and format, because the terrain builds its texture arrays by copying them block-for-block on the GPU.</summary>
public class MapContentImporter : AssetPostprocessor
{
    // Bumping this reimports every asset this postprocessor touches.
    public override uint GetVersion()
    {
        return 2;
    }

    public const string ContentRoot = "Assets/Terrain Assets/Content/";
    const int GroundSize = 1024;

    void OnPreprocessTexture()
    {
        if (!assetPath.StartsWith(ContentRoot))
        {
            return;
        }

        TextureImporter importer = (TextureImporter)assetImporter;
        string file = System.IO.Path.GetFileNameWithoutExtension(assetPath).ToLowerInvariant();
        string folder = assetPath.Substring(ContentRoot.Length);

        if (folder.StartsWith("Skies/"))
        {
            importer.textureType = TextureImporterType.Default;
            importer.textureShape = TextureImporterShape.TextureCube;
            importer.generateCubemap = TextureImporterGenerateCubemap.Cylindrical;
            // The sky doubles as the reflection source. Glossy convolution prefilters each mip for its roughness; with plain
            // box-filtered mips the sun stays a tiny, extremely bright spot and rough ground flickers with white glints.
            TextureImporterSettings cubeSettings = new TextureImporterSettings();
            importer.ReadTextureSettings(cubeSettings);
            cubeSettings.cubemapConvolution = TextureImporterCubemapConvolution.Specular;
            cubeSettings.seamlessCubemap = true;
            importer.SetTextureSettings(cubeSettings);
            importer.sRGBTexture = false;
            importer.mipmapEnabled = true;
            importer.maxTextureSize = 2048;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            return;
        }

        if (folder.StartsWith("Foliage/Source/"))
        {
            // Sources for the foliage baker only; never referenced at runtime.
            importer.textureType = TextureImporterType.Default;
            importer.isReadable = true;
            importer.sRGBTexture = !file.Contains("_nor") && !file.Contains("_arm") && !file.Contains("_alpha");
            importer.mipmapEnabled = false;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.maxTextureSize = 1024;
            return;
        }

        bool ground = folder.StartsWith("Ground/");
        importer.wrapMode = TextureWrapMode.Repeat;
        importer.anisoLevel = 8;
        importer.mipmapEnabled = true;
        importer.maxTextureSize = ground ? GroundSize : 1024;
        importer.npotScale = TextureImporterNPOTScale.ToNearest;

        if (file.EndsWith("_nor") || file.Contains("_nor_gl") || file.EndsWith("_normal"))
        {
            if (ground)
            {
                // Read as raw RG by the terrain shader, so it stays a plain linear texture in BC5.
                importer.textureType = TextureImporterType.Default;
                importer.sRGBTexture = false;
                SetStandaloneFormat(importer, TextureImporterFormat.BC5);
            }
            else
            {
                importer.textureType = TextureImporterType.NormalMap;
            }
            return;
        }

        if (file.EndsWith("_arm"))
        {
            importer.textureType = TextureImporterType.Default;
            importer.sRGBTexture = false;
            if (ground)
            {
                SetStandaloneFormat(importer, TextureImporterFormat.BC5);
            }
            return;
        }

        if (file.EndsWith("_alpha") || file.EndsWith("_opacity"))
        {
            importer.textureType = TextureImporterType.SingleChannel;
            TextureImporterSettings settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            settings.singleChannelComponent = TextureImporterSingleChannelComponent.Red;
            importer.SetTextureSettings(settings);
            importer.sRGBTexture = false;
            importer.mipmapEnabled = true;
            return;
        }

        importer.textureType = TextureImporterType.Default;
        // The grass card is a greyscale shading mask that Custom/Grass multiplies with its own colours, so it is read as linear data.
        importer.sRGBTexture = !file.StartsWith("grassblades");
        importer.alphaSource = file.EndsWith("_albedo") ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
        importer.alphaIsTransparency = file.EndsWith("_albedo");
        if (ground)
        {
            SetStandaloneFormat(importer, TextureImporterFormat.BC7);
        }
        else
        {
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
        }
    }

    void OnPreprocessModel()
    {
        if (!assetPath.StartsWith(ContentRoot))
        {
            return;
        }

        ModelImporter importer = (ModelImporter)assetImporter;
        // Readable so convex rock colliders can be built at runtime. Embedded materials are remapped to project materials by the content builder.
        importer.isReadable = true;
        importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
        importer.importAnimation = false;
        importer.importCameras = false;
        importer.importLights = false;
        importer.animationType = ModelImporterAnimationType.None;
        importer.meshCompression = ModelImporterMeshCompression.Low;
    }

    static void SetStandaloneFormat(TextureImporter importer, TextureImporterFormat format)
    {
        importer.textureCompression = TextureImporterCompression.CompressedHQ;
        TextureImporterPlatformSettings platform = importer.GetPlatformTextureSettings("Standalone");
        platform.overridden = true;
        platform.format = format;
        platform.maxTextureSize = GroundSize;
        platform.compressionQuality = 100;
        importer.SetPlatformTextureSettings(platform);
    }
}
