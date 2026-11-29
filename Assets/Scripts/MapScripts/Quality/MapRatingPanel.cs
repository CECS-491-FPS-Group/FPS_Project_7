using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>On-screen rating form for MapRatingSession, drawn with Unity's immediate-mode GUI so the rating scene needs no canvas,
/// prefab or layout work. Score the map from 1 to 10, mark it good or bad, and score any parameter from "much too low" (--) to
/// "much too high" (++); OK means just right. Parameters the climate keeps fixed are not shown.
///
/// Keys: Tab hides the panel, Enter submits, N skips to a new map, 1 is the overview camera, 2 a random spot on the ground.
/// The model's own guesses stay hidden while rating so they cannot sway the answer; they can be revealed with "Show model guesses".</summary>
[RequireComponent(typeof(MapRatingSession))]
public class MapRatingPanel : MonoBehaviour
{
    const float HazeAboveTerrain = 60f;
    // With exponential squared fog, density * distance = 0.54 hides a quarter of what is at that distance.
    const float OverviewHaze = 0.54f;

    public MapRatingSession session;
    [Tooltip("Camera moved by the Overview and Ground buttons. Defaults to the main camera.")]
    public Camera viewCamera;
    public bool visible = true;
    [Tooltip("Show what the model expected for each parameter before you answer. Off by default so it cannot bias the rating.")]
    public bool showModelGuesses;
    [Tooltip("Move the camera to the overview whenever a new map is chosen, so the rater starts from the same view on every map.")]
    public bool overviewOnNewMap = true;
    public float width = 430f;

    Vector2 scroll;
    string raterDraft = "";
    string lastMessage = "";
    string tooltipText = "";
    GUIStyle selected;
    GUIStyle small;
    GUIStyle header;

    void Reset()
    {
        session = GetComponent<MapRatingSession>();
    }

    void Awake()
    {
        if (session == null)
        {
            session = GetComponent<MapRatingSession>();
        }
        if (viewCamera == null)
        {
            viewCamera = Camera.main;
        }
        session.OnSubmitted += record => lastMessage = "Saved. " + session.SessionRatings + " rated this session.";
        session.OnMapChosen += OnMapChosen;
    }

    void Start()
    {
        raterDraft = session.Rater;
    }

    void OnMapChosen()
    {
        GUIUtility.keyboardControl = 0;
        scroll = Vector2.zero;
        if (overviewOnNewMap)
        {
            MoveCamera(session.AerialPose());
        }
    }

    /// <summary>A climate's fog is set for someone standing on the map. From the overview, thick fog would hide the map being rated, so
    /// high above the terrain it is thinned to a light haze at the map centre. The far ocean still fades out.</summary>
    void UpdateFog()
    {
        if (viewCamera == null || !session.HasMap || session.generator == null || session.generator.ActiveHeightSettings == null)
        {
            return;
        }
        float density = session.Climate.atmosphere.fogDensity;
        Vector3 eye = viewCamera.transform.position;
        if (eye.y > session.generator.ActiveHeightSettings.maxHeight + HazeAboveTerrain)
        {
            Vector2 centre = session.generator.WorldRect.center;
            density = Mathf.Min(density, OverviewHaze / Vector3.Distance(eye, new Vector3(centre.x, 0f, centre.y)));
        }
        RenderSettings.fogDensity = density;
    }

    void Update()
    {
        UpdateFog();

        Keyboard keyboard = Keyboard.current;
        if (keyboard == null)
        {
            return;
        }
        if (keyboard.tabKey.wasPressedThisFrame)
        {
            visible = !visible;
        }
        // While a text box (name or notes) has focus, keys are typing, not shortcuts.
        if (GUIUtility.keyboardControl != 0)
        {
            return;
        }
        if (keyboard.digit1Key.wasPressedThisFrame && session.HasMap)
        {
            MoveCamera(session.AerialPose());
        }
        if (keyboard.digit2Key.wasPressedThisFrame && session.HasMap)
        {
            MoveCamera(session.GroundPose());
        }
        if (keyboard.nKey.wasPressedThisFrame && !string.IsNullOrEmpty(session.Rater) && !session.IsBuilding)
        {
            session.NextMap();
        }
        if ((keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame) && session.CanSubmit)
        {
            session.Submit();
        }
    }

    void MoveCamera(Pose pose)
    {
        if (viewCamera != null)
        {
            // FlyCamera keeps its own yaw and pitch and reads them back when re-enabled, so looking around continues from the new view.
            FlyCamera fly = viewCamera.GetComponent<FlyCamera>();
            if (fly != null)
            {
                fly.enabled = false;
            }
            viewCamera.transform.SetPositionAndRotation(pose.position, pose.rotation);
            if (fly != null)
            {
                fly.enabled = true;
            }
        }
    }

    void EnsureStyles()
    {
        if (selected != null)
        {
            return;
        }
        selected = new GUIStyle(GUI.skin.button) { fontStyle = FontStyle.Bold };
        selected.normal.textColor = new Color(1f, 0.85f, 0.3f);
        selected.hover.textColor = selected.normal.textColor;
        small = new GUIStyle(GUI.skin.label) { fontSize = 11, wordWrap = true };
        header = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, fontSize = 13 };
    }

    void OnGUI()
    {
        if (!visible || session == null)
        {
            return;
        }
        EnsureStyles();

        // A click anywhere takes focus off a text box (a text box that was clicked takes it back), so the shortcut keys work again.
        // Tab is the hide key here, so stop it from also moving focus into the notes box.
        Event current = Event.current;
        if (current.type == EventType.MouseDown)
        {
            GUIUtility.keyboardControl = 0;
        }
        else if (current.type == EventType.KeyDown && (current.keyCode == KeyCode.Tab || current.character == '\t'))
        {
            current.Use();
        }

        GUILayout.BeginArea(new Rect(10f, 10f, width, Screen.height - 20f), GUI.skin.box);
        scroll = GUILayout.BeginScrollView(scroll);

        if (string.IsNullOrEmpty(session.Rater))
        {
            DrawRaterPrompt();
        }
        else if (!session.HasMap)
        {
            GUILayout.Label("No map yet.", header);
            if (GUILayout.Button("Generate a map", GUILayout.Height(28f)))
            {
                session.NextMap();
            }
        }
        else
        {
            DrawMapInfo();
            DrawOverall();
            DrawParameters();
            DrawFooter();
        }

        GUILayout.EndScrollView();
        GUILayout.EndArea();
    }

    void DrawRaterPrompt()
    {
        GUILayout.Label("Map rating", header);
        GUILayout.Label("Enter your name. Your ratings go to your own file, and training corrects for harsh or generous raters.", small);
        raterDraft = GUILayout.TextField(raterDraft ?? "");
        GUI.enabled = !string.IsNullOrEmpty(raterDraft.Trim());
        if (GUILayout.Button("Start rating", GUILayout.Height(28f)))
        {
            session.Rater = raterDraft;
            GUIUtility.keyboardControl = 0;
            if (!session.HasMap)
            {
                session.NextMap();
            }
        }
        GUI.enabled = true;
    }

    void DrawMapInfo()
    {
        ClimateProfile climate = session.Climate;
        GUILayout.Label((climate != null ? climate.displayName : session.recipe.climateId) + "  #" + session.recipe.seed, header);
        GUILayout.Label("Rater: " + session.Rater + "   Rated in this climate: " + session.RatingsFor(session.recipe.climateId) +
            "   Chosen by: " + session.reason, small);
        if (session.IsBuilding)
        {
            GUILayout.Label("Building map... " + Mathf.RoundToInt(session.generator.GenerationProgress * 100f) + "%", header);
        }
        GUILayout.Label("Playability rules: " + (session.passedRules ? "pass" : "FAIL") + " (" + session.ruleScore.ToString("0.00") + ")" +
            (session.problems.Count > 0 ? " - " + string.Join("; ", session.problems) : ""), small);

        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Overview (1)"))
        {
            MoveCamera(session.AerialPose());
        }
        if (GUILayout.Button("Ground spot (2)"))
        {
            MoveCamera(session.GroundPose());
        }
        GUILayout.EndHorizontal();
        GUILayout.Label("Fly: hold right mouse to look, WASD to move, Q/E down/up, Shift fast, G to stand on the ground.", small);
        GUILayout.Space(6f);
    }

    void DrawOverall()
    {
        GUILayout.Label("Overall, how good is this map to play on?", header);
        GUILayout.BeginHorizontal();
        for (int value = 1; value <= 10; value++)
        {
            if (GUILayout.Button(value.ToString(), session.overall == value ? selected : GUI.skin.button, GUILayout.Width(36f)))
            {
                session.overall = session.overall == value ? 0 : value;
            }
        }
        GUILayout.EndHorizontal();

        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Good", session.good > 0 ? selected : GUI.skin.button))
        {
            session.good = session.good > 0 ? 0 : 1;
        }
        if (GUILayout.Button("Bad", session.good < 0 ? selected : GUI.skin.button))
        {
            session.good = session.good < 0 ? 0 : -1;
        }
        GUILayout.EndHorizontal();

        if (showModelGuesses && session.PredictedOverall > 0f)
        {
            GUILayout.Label("Model expects about " + session.PredictedOverall.ToString("0.0") + " / 10.", small);
        }
        GUILayout.Space(6f);
    }

    void DrawParameters()
    {
        GUILayout.Label("Each parameter: too low, just right (OK) or too high? Skip any you have no opinion on.", small);
        ClimateProfile climate = session.Climate;
        foreach (var group in ParameterFeedback.Groups)
        {
            bool any = false;
            foreach (MapParam param in group.Value)
            {
                if (ParameterFeedback.IsRateable(climate, param))
                {
                    any = true;
                    break;
                }
            }
            if (!any)
            {
                continue;
            }

            GUILayout.Label(group.Key, header);
            foreach (MapParam param in group.Value)
            {
                if (ParameterFeedback.IsRateable(climate, param))
                {
                    DrawParameter(climate, param);
                }
            }
        }
        GUILayout.Space(6f);
    }

    void DrawParameter(ClimateProfile climate, MapParam param)
    {
        int index = (int)param;
        float value = session.recipe.parameters != null && index < session.recipe.parameters.Length ? session.recipe.parameters[index] : 0f;
        ParamRange range = climate.GetRange(param);

        GUILayout.BeginHorizontal();
        GUILayout.Label(new GUIContent(ParameterFeedback.FriendlyName(param),
            MapParamInfo.Description(param) + "\nValue " + value.ToString("0.###") + " in " + range.min.ToString("0.###") + " to " + range.max.ToString("0.###")),
            GUILayout.Width(130f));
        for (int score = ParameterFeedback.MinScore; score <= ParameterFeedback.MaxScore; score++)
        {
            bool isSelected = session.scores.Length > index && session.scores[index] == score;
            string label = ParameterFeedback.ScoreButtons[score - ParameterFeedback.MinScore];
            if (GUILayout.Button(new GUIContent(label, ParameterFeedback.Label(score)), isSelected ? selected : GUI.skin.button, GUILayout.Width(44f)))
            {
                session.Rate(param, score);
            }
        }
        GUILayout.EndHorizontal();

        if (showModelGuesses)
        {
            float guess = session.PredictedScore(param);
            if (guess != ParameterFeedback.NoPrediction)
            {
                GUILayout.Label("    model guess: " + ParameterFeedback.Label(Mathf.RoundToInt(guess)) + " (" + guess.ToString("+0.0;-0.0;0.0") + ")", small);
            }
        }
    }

    void DrawFooter()
    {
        GUILayout.Label("Notes (optional)", small);
        session.notes = GUILayout.TextArea(session.notes ?? "", GUILayout.Height(40f));

        GUILayout.BeginHorizontal();
        GUI.enabled = session.CanSubmit;
        if (GUILayout.Button("Submit and next (Enter)", GUILayout.Height(30f)))
        {
            session.Submit();
        }
        GUI.enabled = !session.IsBuilding;
        if (GUILayout.Button("Skip (N)", GUILayout.Height(30f), GUILayout.Width(80f)))
        {
            session.NextMap();
        }
        GUI.enabled = true;
        if (GUILayout.Button("Undo last", GUILayout.Height(30f), GUILayout.Width(80f)))
        {
            lastMessage = session.UndoLast() ? "Removed your last rating." : "Nothing to undo.";
        }
        GUILayout.EndHorizontal();

        GUILayout.BeginHorizontal();
        showModelGuesses = GUILayout.Toggle(showModelGuesses, "Show model guesses");
        if (GUILayout.Button("Change name", GUILayout.Width(100f)))
        {
            raterDraft = "";
            session.Rater = "";
        }
        GUILayout.EndHorizontal();

        // By default the session spreads ratings across all climates. Staying on one lets a rater see the model learn it within a few maps.
        bool staying = !string.IsNullOrEmpty(session.climateFilter);
        if (GUILayout.Toggle(staying, "Stay on this climate") != staying)
        {
            session.climateFilter = staying ? "" : session.recipe.climateId;
        }

        int guessed, right;
        session.SessionAccuracy(out guessed, out right);
        if (guessed > 0)
        {
            GUILayout.Label("This session the model guessed the direction of " + right + " of " + guessed + " off-target parameters before you answered.", small);
        }
        if (!string.IsNullOrEmpty(lastMessage))
        {
            GUILayout.Label(lastMessage, small);
        }
        // GUI.tooltip only changes during repaint, after the layout pass has already counted the controls. Show the last repaint's value
        // in a label that is always there, or the two passes disagree and Unity throws on every frame.
        GUILayout.Label(tooltipText, small);
        if (Event.current.type == EventType.Repaint)
        {
            tooltipText = GUI.tooltip ?? "";
        }
        GUILayout.Label("Tab hides this panel.", small);
    }
}
