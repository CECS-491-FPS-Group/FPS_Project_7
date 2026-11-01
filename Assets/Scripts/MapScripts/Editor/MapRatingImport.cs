using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>Brings ratings made in a player build into the project. Builds cannot write to Assets, so MapRatingSession saves to the
/// player's data folder; this merges those files into Assets/Terrain Assets/Rating, skipping any record already present (by id).</summary>
public static class MapRatingImport
{
    [MenuItem("Tools/Map/Quality/Import Build Ratings")]
    public static void ImportMenu()
    {
        string folder = Path.Combine(Application.persistentDataPath, "Rating");
        string chosen = EditorUtility.OpenFolderPanel("Folder with ratings_*.jsonl from a build", Directory.Exists(folder) ? folder : Application.persistentDataPath, "");
        if (string.IsNullOrEmpty(chosen))
        {
            return;
        }
        int added = Import(chosen);
        EditorUtility.DisplayDialog("Map Ratings", added + " new ratings imported into " + MapRatingDataset.Folder + ".", "OK");
    }

    /// <summary>Copies every record from <paramref name="sourceFolder"/> that the project does not have yet. Returns how many were added.</summary>
    public static int Import(string sourceFolder)
    {
        HashSet<string> known = new HashSet<string>(MapRatingDataset.LoadAll(MapRatingDataset.Folder).Select(r => r.id));
        int added = 0;
        foreach (MapRatingRecord record in MapRatingDataset.LoadAll(sourceFolder.Replace('\\', '/') + "/"))
        {
            if (record == null || string.IsNullOrEmpty(record.id) || known.Contains(record.id))
            {
                continue;
            }
            string path = MapRatingDataset.Folder + Path.GetFileName(MapRatingDataset.FileFor(record.rater));
            Directory.CreateDirectory(MapRatingDataset.Folder);
            File.AppendAllText(path, JsonUtility.ToJson(record) + "\n");
            known.Add(record.id);
            added++;
        }
        AssetDatabase.Refresh();
        return added;
    }
}
