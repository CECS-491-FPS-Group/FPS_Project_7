using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>Headless play-mode check of MapTestScene: the match bootstrap picks a map, chunks and vegetation build on worker threads,
/// the player is placed on the ground, and a frame is rendered from the player's camera. Run with
/// Unity.exe -batchmode -projectPath . -executeMethod MapPlayModeCheck.Run   (no -quit; the check exits on its own).</summary>
[InitializeOnLoad]
public static class MapPlayModeCheck
{
    const string ActiveKey = "MapPlayModeCheck.Active";
    const string StartKey = "MapPlayModeCheck.Start";
    const float TimeoutSeconds = 180f;
    static int readyFrames;

    static MapPlayModeCheck()
    {
        if (SessionState.GetBool(ActiveKey, false))
        {
            EditorApplication.update += Tick;
        }
    }

    public static void Run()
    {
        SessionState.SetBool(ActiveKey, true);
        SessionState.SetFloat(StartKey, (float)EditorApplication.timeSinceStartup);
        EditorSceneManager.OpenScene("Assets/Scenes/MapTestScene.unity");
        EditorApplication.update -= Tick;
        EditorApplication.update += Tick;
        EditorApplication.EnterPlaymode();
    }

    static void Tick()
    {
        if (!SessionState.GetBool(ActiveKey, false))
        {
            EditorApplication.update -= Tick;
            return;
        }

        float elapsed = (float)EditorApplication.timeSinceStartup - SessionState.GetFloat(StartKey, 0f);
        if (elapsed > TimeoutSeconds)
        {
            Finish(1, "timed out after " + TimeoutSeconds + " s");
            return;
        }

        if (!EditorApplication.isPlaying)
        {
            return;
        }

        TerrainGenerator generator = Object.FindFirstObjectByType<TerrainGenerator>();
        VegetationSpawner vegetation = generator != null ? generator.GetComponent<VegetationSpawner>() : null;
        TerrainSpawnPlacer placer = Object.FindFirstObjectByType<TerrainSpawnPlacer>();
        if (generator == null || !generator.IsGenerated || vegetation != null && !vegetation.IsComplete || placer != null && !placer.Placed)
        {
            readyFrames = 0;
            return;
        }

        // Let a few frames run so grass and LODs settle around the player.
        if (++readyFrames < 30)
        {
            return;
        }

        Light[] lights = Object.FindObjectsByType<Light>(FindObjectsSortMode.None);
        foreach (Light l in lights)
        {
            Debug.Log("[MapPlayModeCheck] light " + l.name + " type " + l.type + " mode " + l.lightmapBakeType + " intensity " + l.intensity + " colour " + l.color + " enabled " + l.isActiveAndEnabled + " rot " + l.transform.eulerAngles + " culling " + l.cullingMask);
        }
        Debug.Log("[MapPlayModeCheck] ambient " + RenderSettings.ambientMode + " sky " + RenderSettings.ambientSkyColor + " probe " + RenderSettings.ambientProbe[0, 0] + " sun " + (RenderSettings.sun != null ? RenderSettings.sun.name : "none") + " fog " + RenderSettings.fog + " " + RenderSettings.fogDensity);
        Material terrainMaterial = generator.RuntimeMaterial;
        TerrainSurfaceSet surfaceSet = generator.ActiveClimate != null ? generator.ActiveClimate.surface : null;
        MeshRenderer chunkRenderer = generator.Chunks.Count > 0 && generator.Chunks[0].GameObject != null ? generator.Chunks[0].GameObject.GetComponent<MeshRenderer>() : null;
        Debug.Log("[MapPlayModeCheck] climate " + (generator.ActiveClimate != null ? generator.ActiveClimate.id : "none") + " surface " + (surfaceSet != null ? surfaceSet.name + " layers " + surfaceSet.LayerCount : "none") + " chunk material " + (chunkRenderer != null && chunkRenderer.sharedMaterial != null ? chunkRenderer.sharedMaterial.name + " same " + (chunkRenderer.sharedMaterial == terrainMaterial) + " layercount " + chunkRenderer.sharedMaterial.GetFloat("_LayerCount") + " albedo " + chunkRenderer.sharedMaterial.GetTexture("_AlbedoArray") : "none"));
        Debug.Log("[MapPlayModeCheck] terrain material " + (terrainMaterial != null ? terrainMaterial.shader.name + " albedo " + terrainMaterial.GetTexture("_AlbedoArray") + " layers " + terrainMaterial.GetFloat("_LayerCount") : "none") + ", camera " + (Camera.main != null ? Camera.main.name + " far " + Camera.main.farClipPlane + " cull " + Camera.main.cullingMask : "none"));
        Camera camera = Camera.main;
        string shot = Path.GetFullPath("Logs/MapCaptures/playmode_player.jpg");
        Directory.CreateDirectory(Path.GetDirectoryName(shot));
        if (camera != null)
        {
            RenderTexture target = new RenderTexture(1600, 900, 24);
            RenderTexture previousTarget = camera.targetTexture;
            camera.targetTexture = target;
            camera.Render();
            RenderTexture.active = target;
            Texture2D image = new Texture2D(1600, 900, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0);
            image.Apply();
            File.WriteAllBytes(shot, image.EncodeToJPG(88));
            RenderTexture.active = null;
            camera.targetTexture = previousTarget;
            Object.DestroyImmediate(image);
            Object.DestroyImmediate(target);
        }

        float ground;
        Vector3 player = placer != null ? placer.transform.position : Vector3.zero;
        bool onGround = generator.TrySampleHeight(player, out ground) && Mathf.Abs(player.y - ground) < 4f;
        string summary = string.Format(
            "map {0}, ready after {1:0.0} s, {2} vegetation instances ({3} trees), player at {4} ground {5:0.0} ({6}), structures {7}",
            generator.CurrentRecipe, elapsed, vegetation != null ? vegetation.TotalInstances : 0,
            vegetation != null ? vegetation.CountOf(VegetationKind.Tree) : 0, player.ToString("F1"), ground,
            onGround ? "on ground" : "NOT on ground", generator.GetComponent<StructureSpawner>() != null ? generator.GetComponent<StructureSpawner>().BuildingCount : 0);
        Finish(onGround ? 0 : 1, summary);
    }

    static void Finish(int code, string message)
    {
        SessionState.SetBool(ActiveKey, false);
        EditorApplication.update -= Tick;
        Debug.Log("[MapPlayModeCheck] " + (code == 0 ? "PASS " : "FAIL ") + message);
        EditorApplication.Exit(code);
    }
}
