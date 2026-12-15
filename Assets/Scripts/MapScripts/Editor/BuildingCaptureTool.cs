using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;

/// <summary>Builds procedural buildings from every climate's style on a flat plane and renders them from outside and inside, with mesh,
/// collider, determinism and walkability figures per building. Works headless:
/// Unity.exe -batchmode -projectPath . -executeMethod BuildingCaptureTool.Capture -quit [-buildingClimates city,desert] [-buildingCount 3]</summary>
public static class BuildingCaptureTool
{
    const string CatalogPath = "Assets/Terrain Assets/Resources/ClimateCatalog.asset";
    const int Width = 1280;
    const int Height = 720;
    const float BodyRadius = 0.3f;
    const float Cell = 0.2f;

    static readonly Vector2[] Footprints =
    {
        new Vector2(8.5f, 8f), new Vector2(12.5f, 10f), new Vector2(15f, 13f), new Vector2(10f, 14.5f), new Vector2(7.7f, 11f)
    };

    [MenuItem("Tools/Map/Capture Building Screenshots")]
    public static void CaptureMenu()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
        {
            return;
        }
        Run(null, 3);
        EditorUtility.RevealInFinder(OutputFolder());
    }

    public static void Capture()
    {
        string[] args = System.Environment.GetCommandLineArgs();
        string filter = null;
        int count = 3;
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (args[i] == "-buildingClimates")
            {
                filter = args[i + 1];
            }
            else if (args[i] == "-buildingCount")
            {
                int.TryParse(args[i + 1], out count);
            }
        }

        int exit = 0;
        try
        {
            Run(filter, Mathf.Clamp(count, 1, Footprints.Length));
        }
        catch (System.Exception exception)
        {
            Debug.LogException(exception);
            exit = 1;
        }

        if (Application.isBatchMode)
        {
            EditorApplication.Exit(exit);
        }
    }

    static string OutputFolder()
    {
        return Path.GetFullPath(Path.Combine(Application.dataPath, "../Logs/Buildings"));
    }

    static void Run(string filter, int count)
    {
        ClimateCatalog catalog = AssetDatabase.LoadAssetAtPath<ClimateCatalog>(CatalogPath);
        if (catalog == null || catalog.climates == null)
        {
            throw new System.InvalidOperationException("No climate catalog at " + CatalogPath);
        }

        string folder = OutputFolder();
        Directory.CreateDirectory(folder);
        HashSet<string> wanted = null;
        if (!string.IsNullOrEmpty(filter))
        {
            wanted = new HashSet<string>(filter.ToLowerInvariant().Split(','));
        }

        StringBuilder summary = new StringBuilder();
        bool previousAsync = EditorSettings.asyncShaderCompilation;
        EditorSettings.asyncShaderCompilation = false;
        try
        {
            string[] paths = new string[catalog.climates.Length];
            for (int c = 0; c < paths.Length; c++)
            {
                paths[c] = AssetDatabase.GetAssetPath(catalog.climates[c]);
            }

            // Opening a new scene can unload the catalog, so each climate is loaded again by path.
            for (int c = 0; c < paths.Length; c++)
            {
                ClimateProfile climate = AssetDatabase.LoadAssetAtPath<ClimateProfile>(paths[c]);
                if (climate == null || climate.structures == null || climate.structures.buildingStyle == null || wanted != null && !wanted.Contains(climate.id.ToLowerInvariant()))
                {
                    continue;
                }
                CaptureClimate(climate, c, count, folder, summary);
            }
        }
        finally
        {
            EditorSettings.asyncShaderCompilation = previousAsync;
        }

        File.WriteAllText(Path.Combine(folder, "summary.txt"), summary.ToString());
        Debug.Log("[BuildingCapture] wrote " + folder);
    }

    static void CaptureClimate(ClimateProfile climate, int climateIndex, int count, string folder, StringBuilder summary)
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        GameObject sunObject = new GameObject("Sun");
        Light sun = sunObject.AddComponent<Light>();
        sun.type = LightType.Directional;
        sun.shadows = LightShadows.Soft;
        RenderSettings.sun = sun;

        GameObject cameraObject = new GameObject("Capture Camera");
        Camera camera = cameraObject.AddComponent<Camera>();
        camera.fieldOfView = 62f;
        camera.nearClipPlane = 0.08f;
        camera.farClipPlane = 1500f;
        camera.tag = "MainCamera";
        UniversalAdditionalCameraData data = cameraObject.AddComponent<UniversalAdditionalCameraData>();
        data.renderPostProcessing = true;
        data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
        data.antialiasingQuality = AntialiasingQuality.High;

        GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
        ground.name = "Ground";
        ground.transform.position = new Vector3(0f, -0.5f, 0f);
        ground.transform.localScale = new Vector3(400f, 1f, 400f);
        Shader lit = Shader.Find("Universal Render Pipeline/Lit");
        Material groundMaterial = null;
        if (lit != null)
        {
            groundMaterial = new Material(lit);
            groundMaterial.SetColor("_BaseColor", new Color(0.36f, 0.37f, 0.33f));
            groundMaterial.SetFloat("_Smoothness", 0.1f);
            ground.GetComponent<MeshRenderer>().sharedMaterial = groundMaterial;
        }

        ClimateAtmosphere atmosphere = sunObject.AddComponent<ClimateAtmosphere>();
        atmosphere.sun = sun;
        atmosphere.Apply(climate.atmosphere);

        BuildingStyle style = climate.structures.buildingStyle;
        float yaw = climate.atmosphere.sunAzimuth + 180f - 35f;
        List<Mesh> meshes = new List<Mesh>();

        for (int n = 0; n < count; n++)
        {
            Vector2 footprint = Footprints[n % Footprints.Length];
            uint seed = DeterministicRandom.Hash(0xB17D, (uint)climateIndex, (uint)n, 7u);
            string label = climate.id + "_" + (n + 1);

            DeterministicRandom rng = new DeterministicRandom(seed);
            GameObject building = ProceduralBuilding.Build(null, Vector3.zero, yaw, footprint, style, ref rng, 0, true, meshes);
            DeterministicRandom shadowRng = new DeterministicRandom(seed);
            GameObject shadow = ProceduralBuilding.Build(null, new Vector3(0f, 500f, 0f), yaw, footprint, style, ref shadowRng, 0, false, meshes);
            bool deterministic = SameColliders(building, shadow) && rng.NextUInt() == shadowRng.NextUInt();
            Object.DestroyImmediate(shadow);
            Physics.SyncTransforms();

            BuildingInfo info = building.GetComponent<BuildingInfo>();
            MeshFilter filter = building.GetComponent<MeshFilter>();
            Mesh mesh = filter != null ? filter.sharedMesh : null;
            long triangles = 0;
            for (int s = 0; mesh != null && s < mesh.subMeshCount; s++)
            {
                triangles += (long)mesh.GetIndexCount(s) / 3;
            }
            int colliders = building.GetComponentsInChildren<BoxCollider>().Length;
            float storey = Mathf.Max(2.7f, style.floorHeight);
            string walk = Walkability(building.transform, info, footprint, storey);

            string line = string.Format("[BuildingCapture] {0} footprint {1:F1}x{2:F1} floors {3} ruined {4} vertices {5} triangles {6} colliders {7} deterministic {8} {9}",
                label, footprint.x, footprint.y, info.floors, info.ruined, mesh != null ? mesh.vertexCount : 0, triangles, colliders, deterministic, walk);
            Debug.Log(line);
            summary.AppendLine(line);

            Transform root = building.transform;
            float size = Mathf.Max(footprint.x, footprint.y);
            float height = info.floors * storey + 2f;
            Vector3 middle = Vector3.up * height * 0.45f;

            Shot(camera, root.TransformPoint(new Vector3(size * 0.95f, height * 0.75f + 2f, size * 1.15f + 4f)), middle, Path.Combine(folder, label + "_exterior.png"));
            Shot(camera, root.TransformPoint(new Vector3(info.frontDoor.x * 0.5f, 1.7f + height * 0.15f, footprint.y * 0.5f + size * 0.75f + height * 0.6f)),
                root.TransformPoint(new Vector3(0f, height * 0.4f, footprint.y * 0.5f)), Path.Combine(folder, label + "_front.png"));
            Shot(camera, root.TransformPoint(new Vector3(-size * 1.0f, height * 0.6f + 1.5f, -size * 1.05f - 3f)), middle, Path.Combine(folder, label + "_back.png"));

            Vector3 eye = Vector3.up * 1.6f;
            Vector3 doorway = root.TransformPoint(Vector3.Lerp(info.frontDoor, info.entry, 0.3f) + eye);
            Shot(camera, doorway, BestView(doorway, out _), Path.Combine(folder, label + "_ground.png"));

            int levels = Mathf.Min(2, info.floors);
            for (int level = 0; level < levels; level++)
            {
                List<KeyValuePair<float, Vector3>> ranked = new List<KeyValuePair<float, Vector3>>();
                for (int i = 0; i < info.standPoints.Length; i++)
                {
                    Vector3 at = root.TransformPoint(info.standPoints[i] + Vector3.up * (storey * level) + eye);
                    RaycastHit floorHit;
                    if (Physics.CheckSphere(at, 0.3f) || !Physics.Raycast(at, Vector3.down, out floorHit, 2.2f) || floorHit.distance < 1.2f)
                    {
                        continue;
                    }

                    float score;
                    BestView(at, out score);
                    ranked.Add(new KeyValuePair<float, Vector3>(score, at));
                }

                ranked.Sort((a, b) => b.Key.CompareTo(a.Key));
                if (ranked.Count == 0)
                {
                    Debug.LogWarning("[BuildingCapture] " + label + " has no clear camera spot on floor " + level);
                }
                for (int k = 0; k < Mathf.Min(2, ranked.Count); k++)
                {
                    Shot(camera, ranked[k].Value, BestView(ranked[k].Value, out _), Path.Combine(folder, label + (level == 0 ? "_room" : "_upper") + (k + 1) + ".png"));
                }
            }

            Object.DestroyImmediate(building);
        }

        for (int i = 0; i < meshes.Count; i++)
        {
            Object.DestroyImmediate(meshes[i]);
        }
        Object.DestroyImmediate(groundMaterial);
    }

    /// <summary>Looks down the longest sight line that stays inside the building, so interior shots face a room instead of a wall or a window.</summary>
    static Vector3 BestView(Vector3 eye, out float score)
    {
        score = 0f;
        Vector3 best = Vector3.forward;
        for (int i = 0; i < 24; i++)
        {
            float angle = i * Mathf.PI / 12f;
            float total = 0f;
            for (int k = -1; k <= 1; k++)
            {
                float spread = angle + k * 0.3f;
                RaycastHit hit;
                float reach = Physics.Raycast(eye, new Vector3(Mathf.Sin(spread), 0f, Mathf.Cos(spread)), out hit, 9f) ? hit.distance : 9f;
                total += reach >= 8.99f ? 1.5f : Mathf.Min(reach, 6f);
            }

            if (total > score)
            {
                score = total;
                best = new Vector3(Mathf.Sin(angle), -0.12f, Mathf.Cos(angle));
            }
        }
        return eye + best * 3f;
    }

    static bool SameColliders(GameObject a, GameObject b)
    {
        BoxCollider[] first = a.GetComponentsInChildren<BoxCollider>();
        BoxCollider[] second = b.GetComponentsInChildren<BoxCollider>();
        if (first.Length != second.Length)
        {
            return false;
        }

        for (int i = 0; i < first.Length; i++)
        {
            Vector3 centreA = a.transform.InverseTransformPoint(first[i].transform.TransformPoint(first[i].center));
            Vector3 centreB = b.transform.InverseTransformPoint(second[i].transform.TransformPoint(second[i].center));
            if ((centreA - centreB).sqrMagnitude > 1e-6f || (first[i].size - second[i].size).sqrMagnitude > 1e-8f
                || Quaternion.Angle(first[i].transform.localRotation, second[i].transform.localRotation) > 0.01f)
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>Floods the walkable surface from outside the front door with a player-sized capsule and reports what it reaches.</summary>
    static string Walkability(Transform root, BuildingInfo info, Vector2 footprint, float storey)
    {
        HashSet<Vector3Int> seen = new HashSet<Vector3Int>();
        List<Vector3> reached = new List<Vector3>();
        Queue<Vector3> queue = new Queue<Vector3>();
        float limitX = footprint.x * 0.5f + 4f;
        float limitZ = footprint.y * 0.5f + 5f;

        Vector3 start = new Vector3(info.frontDoor.x, 0f, footprint.y * 0.5f + 3f);
        seen.Add(Key(start));
        queue.Enqueue(start);
        reached.Add(start);

        while (queue.Count > 0 && reached.Count < 200000)
        {
            Vector3 point = queue.Dequeue();
            for (int d = 0; d < 4; d++)
            {
                Vector3 next = point + new Vector3(d == 0 ? Cell : d == 1 ? -Cell : 0f, 0f, d == 2 ? Cell : d == 3 ? -Cell : 0f);
                if (Mathf.Abs(next.x) > limitX || Mathf.Abs(next.z) > limitZ)
                {
                    continue;
                }

                RaycastHit hit;
                if (!Physics.Raycast(root.TransformPoint(next + Vector3.up * 0.34f), Vector3.down, out hit, 1f))
                {
                    continue;
                }

                next.y = hit.point.y;
                Vector3 feet = root.TransformPoint(next);
                if (Physics.CheckCapsule(feet + Vector3.up * (0.55f + BodyRadius), feet + Vector3.up * (1.75f - BodyRadius), BodyRadius))
                {
                    continue;
                }

                if (seen.Add(Key(next)))
                {
                    queue.Enqueue(next);
                    reached.Add(next);
                }
            }
        }

        bool entry = Near(reached, info.entry);
        int stand = 0;
        for (int i = 0; i < info.standPoints.Length; i++)
        {
            if (Near(reached, info.standPoints[i]))
            {
                stand++;
            }
        }

        int floors = 0;
        for (int f = 0; f < info.floors; f++)
        {
            float level = info.frontDoor.y + f * storey;
            for (int i = 0; i < reached.Count; i++)
            {
                if (Mathf.Abs(reached[i].y - level) < 0.06f && Mathf.Abs(reached[i].x) < footprint.x * 0.5f && Mathf.Abs(reached[i].z) < footprint.y * 0.5f)
                {
                    floors++;
                    break;
                }
            }
        }

        Vector3 outside = root.TransformPoint(info.frontDoor + new Vector3(0f, 1.5f, 6f));
        Vector3 inside = root.TransformPoint(info.entry + Vector3.up * 1.5f);
        bool flyIn = !Physics.SphereCast(outside, 0.25f, (inside - outside).normalized, out _, (inside - outside).magnitude);

        return string.Format("walk: entry {0}, standPoints {1}/{2}, floors {3}/{4}, flyIn {5}", entry ? "ok" : "BLOCKED", stand, info.standPoints.Length, floors, info.floors, flyIn ? "clear" : "BLOCKED");
    }

    static Vector3Int Key(Vector3 point)
    {
        return new Vector3Int(Mathf.RoundToInt(point.x / Cell), Mathf.RoundToInt(point.y / 0.1f), Mathf.RoundToInt(point.z / Cell));
    }

    static bool Near(List<Vector3> reached, Vector3 target)
    {
        for (int i = 0; i < reached.Count; i++)
        {
            Vector3 delta = reached[i] - target;
            if (Mathf.Abs(delta.x) <= Cell && Mathf.Abs(delta.z) <= Cell && Mathf.Abs(delta.y) < 0.15f)
            {
                return true;
            }
        }
        return false;
    }

    static void Shot(Camera camera, Vector3 position, Vector3 target, string file)
    {
        camera.transform.SetPositionAndRotation(position, Quaternion.LookRotation(target - position, Vector3.up));
        RenderTexture texture = RenderTexture.GetTemporary(Width, Height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        camera.targetTexture = texture;
        for (int i = 0; i < 3; i++)
        {
            camera.Render();
        }

        RenderTexture previous = RenderTexture.active;
        RenderTexture.active = texture;
        Texture2D image = new Texture2D(Width, Height, TextureFormat.RGB24, false);
        image.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
        image.Apply();
        RenderTexture.active = previous;
        camera.targetTexture = null;
        RenderTexture.ReleaseTemporary(texture);

        File.WriteAllBytes(file, image.EncodeToPNG());
        Object.DestroyImmediate(image);
    }
}
