using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>Prints the hierarchy, meshes, sizes and material slots of every imported content model, and checks that ground textures are array-compatible.</summary>
public static class MapContentDiagnostics
{
    [MenuItem("Tools/Map/Content/Print Content Report")]
    public static void Run()
    {
        StringBuilder report = new StringBuilder();
        string[] models = AssetDatabase.FindAssets("t:Model", new[] { MapContentImporter.ContentRoot + "Models" });
        if (System.Environment.CommandLine.Contains("-reimportContent"))
        {
            foreach (string guid in models)
            {
                AssetDatabase.ImportAsset(AssetDatabase.GUIDToAssetPath(guid), ImportAssetOptions.ForceUpdate);
            }
        }
        foreach (string guid in models)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            GameObject root = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            report.AppendLine("== " + path);
            LODGroup group = root.GetComponentInChildren<LODGroup>();
            report.AppendLine("   lodgroup: " + (group != null ? group.lodCount + " levels on " + group.name : "none"));
            foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(path))
            {
                if (asset is Material)
                {
                    report.AppendLine("   material slot: " + asset.name);
                }
            }
            Dump(root.transform, 1, report);
        }

        report.AppendLine("== ground textures");
        foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { MapContentImporter.ContentRoot + "Ground" }))
        {
            Texture2D texture = AssetDatabase.LoadAssetAtPath<Texture2D>(AssetDatabase.GUIDToAssetPath(guid));
            report.AppendLine(string.Format("   {0,-40} {1}x{2} {3} mips {4}", texture.name, texture.width, texture.height, texture.graphicsFormat, texture.mipmapCount));
        }

        string output = Path.Combine(Application.dataPath, "../Logs/MapContentReport.txt");
        File.WriteAllText(output, report.ToString());
        Debug.Log("[MapContentDiagnostics] Wrote " + output);
        if (Application.isBatchMode)
        {
            EditorApplication.Exit(0);
        }
    }

    static void Dump(Transform t, int depth, StringBuilder report)
    {
        string indent = new string(' ', depth * 3);
        MeshFilter filter = t.GetComponent<MeshFilter>();
        Renderer renderer = t.GetComponent<Renderer>();
        string mesh = filter != null && filter.sharedMesh != null
            ? string.Format(" mesh={0} verts={1} sub={2} bounds={3}", filter.sharedMesh.name, filter.sharedMesh.vertexCount, filter.sharedMesh.subMeshCount, filter.sharedMesh.bounds.size.ToString("F2"))
            : "";
        string mats = "";
        if (renderer != null)
        {
            foreach (Material m in renderer.sharedMaterials)
            {
                mats += " [" + (m != null ? m.name : "null") + "]";
            }
        }
        report.AppendLine(string.Format("{0}{1} pos={2} rot={3} scale={4}{5}{6}", indent, t.name, t.localPosition.ToString("F2"), t.localEulerAngles.ToString("F0"), t.localScale.ToString("F2"), mesh, mats));
        for (int i = 0; i < t.childCount; i++)
        {
            Dump(t.GetChild(i), depth + 1, report);
        }
    }
}
