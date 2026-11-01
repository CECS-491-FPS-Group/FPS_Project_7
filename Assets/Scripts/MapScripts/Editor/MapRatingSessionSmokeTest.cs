using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>Headless check of the runtime rating loop before the rating scene exists: enters play mode on MapTestScene, adds a
/// MapRatingSession and MapRatingPanel to the map generator, rates two maps (overall score and per-parameter scores), confirms each
/// rating reached the dataset file and the policy, then undoes them. Run with
/// Unity.exe -batchmode -projectPath . -executeMethod MapRatingSessionSmokeTest.Run   (no -quit; the test exits on its own).</summary>
[InitializeOnLoad]
public static class MapRatingSessionSmokeTest
{
    const string ActiveKey = "MapRatingSessionSmokeTest.Active";
    const string StartKey = "MapRatingSessionSmokeTest.Start";
    const string Rater = "session_smoke_test";
    const float TimeoutSeconds = 240f;

    static MapRatingSession session;
    static int submitted;
    static int linesBefore;
    static int waitFrames;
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
            Finish(1, "timed out. " + log);
            return;
        }
        if (!EditorApplication.isPlaying)
        {
            return;
        }

        TerrainGenerator generator = Object.FindFirstObjectByType<TerrainGenerator>();
        if (generator == null)
        {
            return;
        }

        if (session == null)
        {
            // Let the scene's own match map finish first, then take over the generator like the rating scene will.
            if (!generator.IsGenerated)
            {
                return;
            }
            session = generator.gameObject.AddComponent<MapRatingSession>();
            session.startOnPlay = false;
            session.autoAdvance = false;
            session.generator = generator;
            generator.gameObject.AddComponent<MapRatingPanel>();
            session.Rater = Rater;
            string file = MapRatingDataset.FileFor(Rater);
            linesBefore = File.Exists(file) ? File.ReadAllLines(file).Length : 0;
            session.NextMap();
            waitFrames = 0;
            return;
        }

        VegetationSpawner vegetation = generator.GetComponent<VegetationSpawner>();
        if (!generator.IsGenerated || vegetation != null && !vegetation.IsComplete || ++waitFrames < 10)
        {
            return;
        }

        if (submitted < 2)
        {
            ClimateProfile climate = session.Climate;
            int rated = 0;
            foreach (var group in ParameterFeedback.Groups)
            {
                foreach (MapParam param in group.Value)
                {
                    if (ParameterFeedback.IsRateable(climate, param) && rated < 5)
                    {
                        session.Rate(param, rated % 2 == 0 ? -1 : 2);
                        rated++;
                    }
                }
            }
            session.overall = 6 + submitted;
            session.good = 1;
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
        Debug.Log("[MapRatingSessionSmokeTest] " + (code == 0 ? "PASS " : "FAIL ") + message);
        EditorApplication.Exit(code);
    }
}
