using System.Collections.Generic;
using UnityEngine;

/// <summary>Builds an enterable, furnished building: shell with framed and glazed openings, a stair core, rooms, roof, trim and optional ruin damage. Everything is seeded so every client builds the same thing, and colliders are identical whether or not the building is rendered.</summary>
public static class ProceduralBuilding
{
    static readonly List<int> usedSubs = new List<int>();
    static Material fallbackGlass;

    /// <summary>Footprint is the building's local X (width) and Z (depth) size; +Z is the front with the main door. Draws exactly one value from <paramref name="rng"/>.</summary>
    public static GameObject Build(Transform parent, Vector3 position, float yaw, Vector2 footprint, BuildingStyle style,
        ref DeterministicRandom rng, int layer, bool renders, List<Mesh> createdMeshes)
    {
        GameObject root = new GameObject("Building");
        root.layer = layer;
        root.isStatic = true;
        root.transform.SetParent(parent, false);
        root.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));

        BuildingGenerator generator = new BuildingGenerator(style, rng.NextUInt(), renders);
        generator.Generate(footprint);

        for (int i = 0; i < generator.Solids.Count; i++)
        {
            BoxCollider box = root.AddComponent<BoxCollider>();
            box.center = generator.Solids[i].center;
            box.size = generator.Solids[i].size;
        }

        for (int i = 0; i < generator.Oriented.Count; i++)
        {
            OrientedBox oriented = generator.Oriented[i];
            GameObject piece = new GameObject("Solid");
            piece.layer = layer;
            piece.isStatic = true;
            piece.transform.SetParent(root.transform, false);
            piece.transform.localPosition = oriented.Centre;
            piece.transform.localRotation = oriented.Rotation;
            piece.AddComponent<BoxCollider>().size = oriented.Size;
        }

        BuildingInfo info = root.AddComponent<BuildingInfo>();
        info.frontDoor = generator.FrontDoor;
        info.entry = generator.Entry;
        info.standPoints = generator.StandPoints.ToArray();
        info.doorWidth = generator.DoorWidth;
        info.doorHeight = generator.DoorHeight;
        info.floors = generator.Floors;
        info.ruined = generator.Ruined;

        if (renders)
        {
            Mesh mesh = generator.ToMesh(usedSubs);
            if (createdMeshes != null)
            {
                createdMeshes.Add(mesh);
            }

            Material[] materials = new Material[usedSubs.Count];
            for (int i = 0; i < usedSubs.Count; i++)
            {
                materials[i] = MaterialFor(style, usedSubs[i], generator.WallMaterialIndex);
            }

            root.AddComponent<MeshFilter>().sharedMesh = mesh;
            root.AddComponent<MeshRenderer>().sharedMaterials = materials;
        }

        return root;
    }

    static Material MaterialFor(BuildingStyle style, int sub, int wallIndex)
    {
        Material wall = style.wallMaterials != null && style.wallMaterials.Length > 0 ? style.wallMaterials[Mathf.Min(wallIndex, style.wallMaterials.Length - 1)] : null;
        Material floor = style.floorMaterial != null ? style.floorMaterial : wall;
        Material roof = style.roofMaterial != null ? style.roofMaterial : wall;
        switch (sub)
        {
            case 0: return wall;
            case 1: return floor;
            case 2: return roof;
            case 3: return style.interiorWallMaterial != null ? style.interiorWallMaterial : wall;
            case 4: return style.trimMaterial != null ? style.trimMaterial : floor;
            case 5: return style.furnitureMaterial != null ? style.furnitureMaterial : floor;
            case 6: return style.metalMaterial != null ? style.metalMaterial : roof;
            default: return style.glassMaterial != null ? style.glassMaterial : FallbackGlass(roof);
        }
    }

    static Material FallbackGlass(Material opaque)
    {
        if (fallbackGlass == null)
        {
            Shader shader = Shader.Find("Custom/BuildingGlass");
            if (shader == null)
            {
                return opaque;
            }
            fallbackGlass = new Material(shader) { name = "Building Glass (fallback)", hideFlags = HideFlags.HideAndDontSave };
        }
        return fallbackGlass;
    }
}
