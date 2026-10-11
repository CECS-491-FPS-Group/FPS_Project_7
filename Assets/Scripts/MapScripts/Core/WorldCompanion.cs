using UnityEngine;

/// <summary>Implemented by components that build something for the generated world (roads, water, structures, vegetation, atmosphere). In play mode they follow the generator's events; outside play mode the generator calls them directly, because edit-mode scripts receive no OnEnable.</summary>
public interface IWorldCompanion
{
    /// <summary>Rebuild everything for the generator's current world.</summary>
    void RebuildForWorld();

    /// <summary>Remove everything built for the previous world.</summary>
    void ClearForWorld();
}

/// <summary>Helpers for objects created at runtime by the map generator.</summary>
public static class GeneratedObjects
{
    /// <summary>Outside play mode, generated objects must never be written into the scene file, so they are flagged DontSave along with all their children.</summary>
    public static void MarkTree(GameObject root)
    {
        if (root == null || Application.isPlaying)
        {
            return;
        }

        Transform[] transforms = root.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < transforms.Length; i++)
        {
            transforms[i].gameObject.hideFlags |= HideFlags.DontSave;
        }
    }

    public static void Destroy(Object target)
    {
        if (target == null)
        {
            return;
        }

        if (Application.isPlaying)
        {
            Object.Destroy(target);
        }
        else
        {
            Object.DestroyImmediate(target);
        }
    }

    public static TerrainGenerator FindGenerator()
    {
        return Object.FindFirstObjectByType<TerrainGenerator>();
    }
}
