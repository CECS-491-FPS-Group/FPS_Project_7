using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>Check of the rating scene: enters play mode on MapRatingSessionScene, rates two maps (overall score and per-parameter
/// scores), confirms each rating reached the dataset file and the policy, then undoes them and puts back the saved rater name. Run with
/// Unity.exe -batchmode -projectPath . -executeMethod MapRatingSessionSmokeTest.Run   (no -quit; the test exits on its own).
/// Without -batchmode, add -ratingSceneShots folder to also screenshot the name prompt and the rating form.</summary>
[InitializeOnLoad]
public static class MapRatingSessionSmokeTest
{
    const string ActiveKey = "MapRatingSessionSmokeTest.Active";
    const string StartKey = "MapRatingSessionSmokeTest.Start";
    const string SavedRaterKey = "MapRatingSessionSmokeTest.SavedRater";
    const string Rater = "session_smoke_test";
    const float TimeoutSeconds = 300f;
    const int SettleFrames = 30;

    static MapRatingSession session;
    static int submitted;
    static int linesBefore;
    static int waitFrames;
    static bool promptShot;
    static bool formShot;
    static string log = "";

    static MapRatingSessionSmokeTest()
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
        string saved = PlayerPrefs.GetString(MapRatingSession.RaterKey, "");
        SessionState.SetString(SavedRaterKey, saved == Rater ? "" : saved);
        EditorSceneManager.OpenScene(MapRatingStationEditor.RatingSessionScenePath);
        EditorApplication.update -= Tick;
        EditorApplication.update += Tick;
        EditorApplication.EnterPlaymode();
    }

    static string ShotFolder()
    {
        string[] args = System.Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (args[i] == "-ratingSceneShots")
            {
                return args[i + 1];
            }
        }
        return null;
    }

    static void Shot(string folder, string name)
    {
        Directory.CreateDirectory(folder);
        ScreenCapture.CaptureScreenshot(Path.Combine(folder, name + ".png"));
        waitFrames = 0;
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
            Finish(1, "timed out. " + log);
            return;
        }
        if (!EditorApplication.isPlaying)
        {
            return;
        }
        Application.runInBackground = true;

        if (session == null)
        {
            session = Object.FindFirstObjectByType<MapRatingSession>();
            if (session == null)
            {
                Finish(1, "the scene has no MapRatingSession.");
                return;
            }
            // The scene builds its first map on its own; everything below waits for it, like a person would.
            session.autoAdvance = false;
            session.Rater = "";
            string file = MapRatingDataset.FileFor(Rater);
            linesBefore = File.Exists(file) ? File.ReadAllLines(file).Length : 0;
            waitFrames = 0;
            return;
        }

        TerrainGenerator generator = session.generator;
        VegetationSpawner vegetation = generator.GetComponent<VegetationSpawner>();
        if (session.IsBuilding || !session.HasMap || vegetation != null && !vegetation.IsComplete || ++waitFrames < SettleFrames)
        {
            return;
        }

        string shots = ShotFolder();
        if (shots != null && !promptShot)
        {
            promptShot = true;
            Shot(shots, "1_name_prompt");
            return;
        }
        if (string.IsNullOrEmpty(session.Rater))
        {
            session.Rater = Rater;
            waitFrames = 0;
            return;
        }

        if (submitted < 2)
        {
            Camera view = session.GetComponent<MapRatingPanel>().viewCamera;
            float fromOverview = view != null ? Vector3.Distance(view.transform.position, session.AerialPose().position) : float.MaxValue;
            if (fromOverview > 1f)
            {
                Finish(1, "the camera did not move to the overview of the new map. " + log);
                return;
            }

            ClimateProfile climate = session.Climate;
            int rated = 0;
            foreach (var group in ParameterFeedback.Groups)
            {
                foreach (MapParam param in group.Value)
                {
                    if (ParameterFeedback.IsRateable(climate, param) && rated < 5)
                    {
                        if (session.scores[(int)param] == MapRatingSession.NotRated)
                        {
                            session.Rate(param, rated % 2 == 0 ? -1 : 2);
                        }
                        rated++;
                    }
                }
            }
            session.overall = 6 + submitted;
            session.good = 1;
            if (shots != null && !formShot)
            {
                formShot = true;
                Shot(shots, "2_rating_form");
                return;
            }

            int beliefsBefore = CountRatings(session.Policy, climate);
            MapRatingRecord record = session.Submit();
            int beliefsAfter = CountRatings(session.Policy, climate);
            log += string.Format("map {0}: {1} chunks, rules {2}, {3} parameter scores, policy ratings {4} -> {5}, predicted scores stored {6}. ",
                session.recipe, generator.Chunks.Count, session.passedRules ? "pass" : "fail", record != null ? record.parameterScores.Length : 0,
                beliefsBefore, beliefsAfter, record != null && record.predictedScores.Length == MapParamInfo.Count);
            if (record == null || beliefsAfter != beliefsBefore + rated)
            {
                Finish(1, "submit failed. " + log);
                return;
            }
            submitted++;
            session.NextMap();
            waitFrames = 0;
            return;
        }

        string path = MapRatingDataset.FileFor(Rater);
        int linesAfter = File.Exists(path) ? File.ReadAllLines(path).Length : 0;
        bool saved = linesAfter == linesBefore + 2;
        bool undone = session.UndoLast() && session.UndoLast();
        int linesFinal = File.Exists(path) ? File.ReadAllLines(path).Length : 0;
        if (File.Exists(path) && linesFinal == 0)
        {
            File.Delete(path);
            if (File.Exists(path + ".meta"))
            {
                File.Delete(path + ".meta");
            }
        }
        bool ok = saved && undone && linesFinal == linesBefore;
        Finish(ok ? 0 : 1, (ok ? "" : "dataset mismatch: before " + linesBefore + ", after " + linesAfter + ", final " + linesFinal + ". ") + log);
    }

    static int CountRatings(MapPolicy policy, ClimateProfile climate)
    {
        int total = 0;
        foreach (ParameterBelief belief in policy.beliefs)
        {
            if (belief.climateId == climate.id)
            {
                total += belief.ratings;
            }
        }
        return total;
    }

    static void Finish(int code, string message)
    {
        SessionState.SetBool(ActiveKey, false);
        EditorApplication.update -= Tick;
        session = null;
        PlayerPrefs.SetString(MapRatingSession.RaterKey, SessionState.GetString(SavedRaterKey, ""));
        PlayerPrefs.Save();
        Debug.Log("[MapRatingSessionSmokeTest] " + (code == 0 ? "PASS " : "FAIL ") + message);
        EditorApplication.Exit(code);
    }
}
