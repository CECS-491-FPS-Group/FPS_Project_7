using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>The rating form. Generate a map, look around (Scene view in edit mode, or Play with the fly camera), score it, optionally
/// flag parameters as too low or too high, then save. Ratings go to Terrain Assets/Rating/ratings_&lt;rater&gt;.jsonl.</summary>
[CustomEditor(typeof(MapRatingStation))]
public class MapRatingStationEditor : Editor
{
    const string RaterKey = "MapRating.Rater";
    static bool showParameters = true;
    static bool showMetrics;
    static readonly string[] VerdictLabels = { "No verdict", "Too low", "Fine", "Too high" };
    static readonly ParamVerdict[] VerdictValues = { ParamVerdict.None, ParamVerdict.TooLow, ParamVerdict.Fine, ParamVerdict.TooHigh };

    public override void OnInspectorGUI()
    {
        MapRatingStation station = (MapRatingStation)target;
        serializedObject.Update();

        EditorGUILayout.PropertyField(serializedObject.FindProperty("generator"));

        // Rater ---------------------------------------------------------------------------------------
        EditorGUILayout.Space();
        string rater = EditorPrefs.GetString(RaterKey, "");
        string updated = EditorGUILayout.TextField(new GUIContent("Your name", "Ratings are saved per rater so several people can label in parallel."), rater);
        if (updated != rater)
        {
            EditorPrefs.SetString(RaterKey, updated.Trim());
        }
        if (string.IsNullOrEmpty(updated))
        {
            EditorGUILayout.HelpBox("Enter your name before rating. It keeps your ratings in your own file and lets training correct for harsh or generous raters.", MessageType.Warning);
        }

        // Dataset -------------------------------------------------------------------------------------
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Dataset", EditorStyles.boldLabel);
        ClimateCatalog catalog = ClimateCatalog.Load();
        if (catalog != null)
        {
            System.Text.StringBuilder counts = new System.Text.StringBuilder();
            foreach (ClimateProfile climate in catalog.climates)
            {
                if (climate != null)
                {
                    counts.Append(climate.displayName).Append(' ').Append(station.LabelsFor(climate.id)).Append("   ");
                }
            }
            EditorGUILayout.LabelField("Labelled maps: " + station.TotalLabels, EditorStyles.miniBoldLabel);
            EditorGUILayout.LabelField(counts.ToString(), EditorStyles.wordWrappedMiniLabel);
        }
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Train model now"))
            {
                MapQualityTrainer.TrainMenu();
                station.RefreshCounts();
            }
            if (GUILayout.Button("Open report") && File.Exists(MapQualityTrainer.ReportPath))
            {
                EditorUtility.OpenWithDefaultApp(MapQualityTrainer.ReportPath);
            }
            if (GUILayout.Button("Refresh counts"))
            {
                station.RefreshCounts();
            }
        }

        // Next map ------------------------------------------------------------------------------------
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Next map", EditorStyles.boldLabel);
        DrawClimatePopup(station, catalog);
        EditorGUILayout.PropertyField(serializedObject.FindProperty("strategy"),
            new GUIContent("Strategy", "Auto spreads the first labels evenly, then mixes random, uncertain and promising maps, with an anchor map every 10th so rater agreement can be measured."));
        serializedObject.ApplyModifiedProperties();

        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Generate next map", GUILayout.Height(28)))
            {
                Undo.RecordObject(station, "Next Map");
                station.NextMap();
                FrameScene(station, station.AerialPose());
                MarkDirty(station);
            }
            GUI.enabled = station.HasMap;
            if (GUILayout.Button("Rebuild", GUILayout.Height(28), GUILayout.Width(70)))
            {
                station.Regenerate();
            }
            GUI.enabled = true;
        }

        if (!station.HasMap)
        {
            EditorGUILayout.HelpBox("Generate a map to start. In edit mode, fly around in the Scene view; in play mode, use the Game view (right mouse to look, WASD, Q/E, Shift, G to stand on the ground).", MessageType.Info);
            return;
        }

        // Current map ---------------------------------------------------------------------------------
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Current map", EditorStyles.boldLabel);
        EditorGUILayout.LabelField(station.recipe.climateId + "   seed " + station.recipe.seed + "   (" + station.source + ")");
        EditorGUILayout.LabelField("Rules", (station.passedRules ? "pass" : "FAIL") + ", score " + station.ruleScore.ToString("0.00"));
        foreach (string problem in station.problems)
        {
            EditorGUILayout.LabelField("   - " + problem, EditorStyles.miniLabel);
        }
        if (station.predictedRating >= 0f)
        {
            EditorGUILayout.LabelField("Model predicts", station.predictedRating.ToString("0.0") + " +- " + station.predictionSpread.ToString("0.0") +
                (station.predictedGood >= 0f ? ", P(good) " + station.predictedGood.ToString("0.00") : "") + "  (rate honestly; this is what you are correcting)");
        }

        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Overview"))
            {
                FrameScene(station, station.AerialPose());
            }
            if (GUILayout.Button("Random ground spot"))
            {
                FrameScene(station, station.GroundPose());
            }
            if (GUILayout.Button("Copy recipe"))
            {
                EditorGUIUtility.systemCopyBuffer = JsonUtility.ToJson(station.recipe);
            }
        }

        showMetrics = EditorGUILayout.Foldout(showMetrics, "Measured metrics", true);
        if (showMetrics && station.metrics != null)
        {
            for (int i = 0; i < station.metrics.Length && i < MapMetricInfo.Count; i++)
            {
                EditorGUILayout.LabelField(new GUIContent(MapMetricInfo.Name((MapMetric)i), MapMetricInfo.Describe((MapMetric)i)), new GUIContent(station.metrics[i].ToString("0.###")));
            }
        }

        // Rating --------------------------------------------------------------------------------------
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Your rating", EditorStyles.boldLabel);
        Undo.RecordObject(station, "Rate Map");
        station.overall = EditorGUILayout.IntSlider(new GUIContent("Overall (1-10)", "1 unplayable, 5 average, 10 excellent. Leave at 0 to give only a good/bad flag."), Mathf.RoundToInt(station.overall), 0, 10);

        using (new EditorGUILayout.HorizontalScope())
        {
            EditorGUILayout.PrefixLabel(new GUIContent("Would you play it?", "Your own threshold: would you be happy to get this map in a match?"));
            Color previous = GUI.backgroundColor;
            GUI.backgroundColor = station.good > 0 ? new Color(0.5f, 1f, 0.5f) : previous;
            if (GUILayout.Button("Good"))
            {
                station.good = station.good > 0 ? 0 : 1;
            }
            GUI.backgroundColor = station.good < 0 ? new Color(1f, 0.55f, 0.5f) : previous;
            if (GUILayout.Button("Bad"))
            {
                station.good = station.good < 0 ? 0 : -1;
            }
            GUI.backgroundColor = previous;
        }

        showParameters = EditorGUILayout.Foldout(showParameters, "Per-parameter verdicts (optional)", true);
        if (showParameters)
        {
            EditorGUILayout.HelpBox("Only mark parameters you have an opinion on. Too low / too high narrows the range future maps are drawn from.", MessageType.None);
            ClimateProfile climate = catalog != null ? catalog.Find(station.recipe.climateId) : null;
            if (station.verdicts == null || station.verdicts.Length != MapParamInfo.Count)
            {
                station.ResetForm();
            }

            for (int i = 0; i < MapParamInfo.Count; i++)
            {
                MapParam param = (MapParam)i;
                ParamRange range = climate != null ? climate.GetRange(param) : MapParamInfo.DefaultRange(param);
                if (range.max - range.min < 1e-4f)
                {
                    continue;
                }

                float value = station.recipe.parameters != null && i < station.recipe.parameters.Length ? station.recipe.parameters[i] : 0f;
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField(new GUIContent(MapParamInfo.Name(param), MapParamInfo.Description(param)), GUILayout.Width(130));
                    Rect bar = GUILayoutUtility.GetRect(60, 16, GUILayout.ExpandWidth(true));
                    EditorGUI.ProgressBar(bar, range.Normalise(value), value.ToString("0.##") + "  (" + range.min.ToString("0.##") + "-" + range.max.ToString("0.##") + ")");
                    int current = System.Array.IndexOf(VerdictValues, station.verdicts[i].verdict);
                    int chosen = EditorGUILayout.Popup(Mathf.Max(0, current), VerdictLabels, GUILayout.Width(90));
                    station.verdicts[i].verdict = VerdictValues[chosen];
                }
                if (station.verdicts[i].verdict == ParamVerdict.TooLow || station.verdicts[i].verdict == ParamVerdict.TooHigh)
                {
                    station.verdicts[i].severity = EditorGUILayout.Slider("      how far off (0-10)", station.verdicts[i].severity, 0f, 10f);
                }
            }
        }

        station.notes = EditorGUILayout.TextField("Notes", station.notes);

        EditorGUILayout.Space();
        using (new EditorGUILayout.HorizontalScope())
        {
            GUI.enabled = station.CanSave && !string.IsNullOrEmpty(EditorPrefs.GetString(RaterKey, ""));
            if (GUILayout.Button("Save rating and next", GUILayout.Height(32)))
            {
                station.Save(EditorPrefs.GetString(RaterKey, ""));
                station.NextMap();
                FrameScene(station, station.AerialPose());
                MarkDirty(station);
            }
            GUI.enabled = true;
            if (GUILayout.Button("Skip", GUILayout.Height(32), GUILayout.Width(60)))
            {
                station.NextMap();
                FrameScene(station, station.AerialPose());
            }
            if (GUILayout.Button("Undo last save", GUILayout.Height(32), GUILayout.Width(110)))
            {
                if (MapRatingDataset.RemoveLast(EditorPrefs.GetString(RaterKey, "")))
                {
                    station.RefreshCounts();
                }
            }
        }
    }

    static void DrawClimatePopup(MapRatingStation station, ClimateCatalog catalog)
    {
        if (catalog == null)
        {
            EditorGUILayout.HelpBox("No ClimateCatalog in a Resources folder. Run Tools > Map > Content > Build All Climate Content.", MessageType.Error);
            return;
        }

        string[] labels = new string[catalog.climates.Length + 1];
        labels[0] = "Balance all climates";
        int selected = 0;
        for (int i = 0; i < catalog.climates.Length; i++)
        {
            labels[i + 1] = catalog.climates[i].displayName;
            if (catalog.climates[i].id == station.climateFilter)
            {
                selected = i + 1;
            }
        }
        int choice = EditorGUILayout.Popup("Climate", selected, labels);
        station.climateFilter = choice == 0 ? "" : catalog.climates[choice - 1].id;
    }

    static void FrameScene(MapRatingStation station, Pose pose)
    {
        if (Application.isPlaying)
        {
            FlyCamera fly = Object.FindFirstObjectByType<FlyCamera>();
            if (fly != null)
            {
                fly.LookFrom(pose.position, pose.position + pose.rotation * Vector3.forward * 100f);
            }
            return;
        }

        SceneView view = SceneView.lastActiveSceneView;
        if (view != null)
        {
            view.cameraSettings.farClip = 4000f;
            GameObject marker = new GameObject("View") { hideFlags = HideFlags.HideAndDontSave };
            marker.transform.SetPositionAndRotation(pose.position, pose.rotation);
            view.AlignViewToObject(marker.transform);
            Object.DestroyImmediate(marker);
            view.Repaint();
        }
    }

    public const string RatingSessionScenePath = "Assets/Scenes/MapRatingSessionScene.unity";

    static void MarkDirty(MapRatingStation station)
    {
        if (!Application.isPlaying)
        {
            EditorSceneManager.MarkSceneDirty(station.gameObject.scene);
        }
    }

    [MenuItem("Tools/Map/Quality/Create Map Rating Scene")]
    public static void CreateRatingScene()
    {
        const string path = "Assets/Scenes/MapRatingScene.unity";
        if (File.Exists(path) && !Application.isBatchMode &&
            !EditorUtility.DisplayDialog("Map Rating Scene", path + " exists. Replace it?", "Replace", "Cancel"))
        {
            return;
        }

        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        MapCaptureTool.Rig rig = MapCaptureTool.CreateRig();
        rig.Root.name = "Map Rating";
        rig.Camera.targetTexture = null;
        FlyCamera fly = rig.Camera.gameObject.AddComponent<FlyCamera>();
        fly.terrainGenerator = rig.Generator;
        MapRatingStation station = rig.Root.AddComponent<MapRatingStation>();
        station.generator = rig.Generator;
        station.ResetForm();

        EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene(), path);
        Selection.activeObject = station;
        Debug.Log("[MapRatingStation] Created " + path + ". Select 'Map Rating' and press Generate next map.");
    }

    /// <summary>Builds the scene for the runtime rating session. Press Play in it to rate maps. Also works headless:
    /// Unity.exe -batchmode -projectPath . -executeMethod MapRatingStationEditor.CreateRatingSessionScene -quit</summary>
    [MenuItem("Tools/Map/Quality/Create Rating Session Scene")]
    public static void CreateRatingSessionScene()
    {
        if (File.Exists(RatingSessionScenePath) && !Application.isBatchMode &&
            !EditorUtility.DisplayDialog("Rating Session Scene", RatingSessionScenePath + " exists. Replace it?", "Replace", "Cancel"))
        {
            return;
        }

        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        MapCaptureTool.Rig rig = MapCaptureTool.CreateRig();
        rig.Root.name = "Map Rating Session";
        rig.Camera.targetTexture = null;
        FlyCamera fly = rig.Camera.gameObject.AddComponent<FlyCamera>();
        fly.terrainGenerator = rig.Generator;
        MapRatingSession session = rig.Generator.gameObject.AddComponent<MapRatingSession>();
        session.generator = rig.Generator;
        MapRatingPanel panel = rig.Generator.gameObject.AddComponent<MapRatingPanel>();
        panel.session = session;
        panel.viewCamera = rig.Camera;

        EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene(), RatingSessionScenePath);
        Selection.activeObject = session;
        Debug.Log("[MapRatingSession] Created " + RatingSessionScenePath + ". Press Play to rate maps.");
    }
}
