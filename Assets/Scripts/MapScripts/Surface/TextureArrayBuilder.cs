using UnityEngine;
using UnityEngine.Experimental.Rendering;

/// <summary>Builds a texture array from individual layer textures without reading them on the CPU. Matching textures are copied block-for-block on the GPU; mismatched ones are blitted into a render texture array instead.</summary>
public static class TextureArrayBuilder
{
    public enum Fallback
    {
        Grey,
        FlatNormal,
        /// <summary>Full occlusion and mid roughness: (1, 0.8).</summary>
        Mask
    }

    public static Texture Build(string name, Texture2D[] sources, bool linear, Fallback fallback)
    {
        Texture2D reference = null;
        for (int i = 0; i < sources.Length; i++)
        {
            if (sources[i] != null)
            {
                reference = sources[i];
                break;
            }
        }

        if (reference == null)
        {
            return SolidArray(name, sources.Length, fallback);
        }

        if (CanCopy(sources, reference))
        {
            return CopyArray(name, sources, reference, fallback);
        }

        Debug.LogWarning("[TextureArrayBuilder] " + name + ": layer textures differ in size or format, so the array is built by blitting. Run Tools > Map > Fix Terrain Texture Imports to restore the fast path.");
        return BlitArray(name, sources, reference, linear, fallback);
    }

    static bool CanCopy(Texture2D[] sources, Texture2D reference)
    {
        if (SystemInfo.copyTextureSupport == UnityEngine.Rendering.CopyTextureSupport.None)
        {
            return false;
        }

        for (int i = 0; i < sources.Length; i++)
        {
            Texture2D source = sources[i];
            if (source == null)
            {
                continue;
            }

            if (source.width != reference.width || source.height != reference.height
                || source.graphicsFormat != reference.graphicsFormat || source.mipmapCount != reference.mipmapCount)
            {
                return false;
            }
        }
        return true;
    }

    static Texture CopyArray(string name, Texture2D[] sources, Texture2D reference, Fallback fallback)
    {
        int mips = reference.mipmapCount;
        TextureCreationFlags flags = mips > 1 ? TextureCreationFlags.MipChain : TextureCreationFlags.None;
        Texture2DArray array = new Texture2DArray(reference.width, reference.height, sources.Length, reference.graphicsFormat, flags, mips, new MipmapLimitDescriptor(true, reference.mipmapLimitGroup));
        array.name = name;
        array.wrapMode = TextureWrapMode.Repeat;
        array.filterMode = FilterMode.Trilinear;
        array.anisoLevel = 8;

        // Empty slots get a neutral placeholder written on the CPU first; real layers are then copied on the GPU on top.
        bool wroteCpuData = false;
        for (int i = 0; i < sources.Length; i++)
        {
            if (sources[i] == null)
            {
                wroteCpuData |= FillPlaceholder(array, i, reference.graphicsFormat, mips, fallback);
            }
        }
        if (wroteCpuData)
        {
            array.Apply(false, true);
        }

        for (int i = 0; i < sources.Length; i++)
        {
            Texture2D source = sources[i] != null ? sources[i] : (wroteCpuData ? null : reference);
            if (source != null)
            {
                Graphics.CopyTexture(source, 0, array, i);
            }
        }

        return array;
    }

    /// <summary>A flat normal is easy to encode directly for BC5 and uncompressed formats; anything else falls back to copying the reference layer.</summary>
    static bool FillPlaceholder(Texture2DArray array, int slice, GraphicsFormat format, int mips, Fallback fallback)
    {
        if (fallback != Fallback.FlatNormal)
        {
            return false;
        }

        int width = array.width;
        int height = array.height;

        if (format == GraphicsFormat.RG_BC5_UNorm)
        {
            for (int mip = 0; mip < mips; mip++)
            {
                int blocksX = Mathf.Max(1, ((width >> mip) + 3) / 4);
                int blocksY = Mathf.Max(1, ((height >> mip) + 3) / 4);
                byte[] data = new byte[blocksX * blocksY * 16];
                for (int b = 0; b < data.Length; b += 8)
                {
                    data[b] = 128;
                    data[b + 1] = 128;
                }
                array.SetPixelData(data, mip, slice);
            }
            return true;
        }

        if (format == GraphicsFormat.R8G8B8A8_UNorm)
        {
            for (int mip = 0; mip < mips; mip++)
            {
                int pixels = Mathf.Max(1, width >> mip) * Mathf.Max(1, height >> mip);
                Color32[] data = new Color32[pixels];
                for (int p = 0; p < pixels; p++)
                {
                    data[p] = new Color32(128, 128, 255, 255);
                }
                array.SetPixelData(data, mip, slice);
            }
            return true;
        }

        return false;
    }

    static Texture BlitArray(string name, Texture2D[] sources, Texture2D reference, bool linear, Fallback fallback)
    {
        int size = Mathf.Min(2048, Mathf.Max(reference.width, reference.height));
        RenderTextureDescriptor descriptor = new RenderTextureDescriptor(size, size, RenderTextureFormat.ARGB32, 0)
        {
            dimension = UnityEngine.Rendering.TextureDimension.Tex2DArray,
            volumeDepth = sources.Length,
            useMipMap = true,
            autoGenerateMips = false,
            sRGB = !linear
        };

        RenderTexture array = new RenderTexture(descriptor)
        {
            name = name,
            wrapMode = TextureWrapMode.Repeat,
            filterMode = FilterMode.Trilinear,
            anisoLevel = 8
        };
        array.Create();

        Texture2D placeholder = SolidTexture(fallback);
        for (int i = 0; i < sources.Length; i++)
        {
            Graphics.Blit(sources[i] != null ? (Texture)sources[i] : placeholder, array, 0, i);
        }
        array.GenerateMips();
        Object.DestroyImmediate(placeholder);
        return array;
    }

    static Texture SolidArray(string name, int depth, Fallback fallback)
    {
        Texture2DArray array = new Texture2DArray(4, 4, Mathf.Max(1, depth), TextureFormat.RGBA32, false, fallback != Fallback.Grey);
        array.name = name;
        Color32 colour = fallback == Fallback.FlatNormal ? new Color32(128, 128, 255, 255) : fallback == Fallback.Mask ? new Color32(255, 204, 0, 255) : new Color32(128, 128, 128, 128);
        Color32[] pixels = new Color32[16];
        for (int i = 0; i < pixels.Length; i++)
        {
            pixels[i] = colour;
        }
        for (int slice = 0; slice < array.depth; slice++)
        {
            array.SetPixels32(pixels, slice);
        }
        array.Apply(false, true);
        return array;
    }

    static Texture2D SolidTexture(Fallback fallback)
    {
        Texture2D texture = new Texture2D(4, 4, TextureFormat.RGBA32, false, fallback != Fallback.Grey);
        Color32 colour = fallback == Fallback.FlatNormal ? new Color32(128, 128, 255, 255) : fallback == Fallback.Mask ? new Color32(255, 204, 0, 255) : new Color32(128, 128, 128, 128);
        Color32[] pixels = new Color32[16];
        for (int i = 0; i < pixels.Length; i++)
        {
            pixels[i] = colour;
        }
        texture.SetPixels32(pixels);
        texture.Apply(false, false);
        return texture;
    }
}
