using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Game.EditorTools
{
    /// <summary>
    /// Sight (VisionSensor line of sight, and the player's field-of-view display) is blocked by colliders,
    /// but house models come without any, so walls don't block sight.
    ///   Tools > Vision > Add Sight Colliders To Selected Prefabs: select house prefabs in the Project
    ///   window and run it. Every mesh in each prefab that has no collider gets a MeshCollider of the same
    ///   mesh. Meshes inside nested prefabs (doors, windows) are left to their own prefab, so a window
    ///   without a collider stays see-through and a door blocks sight only if its prefab has a collider.
    /// Prefabs already done are skipped mesh by mesh, so running it twice changes nothing. Placed houses
    /// pick the colliders up from their prefab. There is no undo: put a collider back with Remove Component.
    /// </summary>
    public static class SightColliderTools
    {
        private const string MenuPath = "Tools/Vision/Add Sight Colliders To Selected Prefabs";

        [MenuItem(MenuPath)]
        private static void AddSightColliders()
        {
            List<string> paths = SelectedPrefabPaths();
            var report = new List<string>();
            int total = 0;

            foreach (string path in paths)
            {
                GameObject root = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    int added = 0;
                    foreach (MeshFilter filter in root.GetComponentsInChildren<MeshFilter>(true))
                    {
                        if (filter.sharedMesh == null || filter.GetComponent<Collider>() != null)
                        {
                            continue;
                        }
                        if (PrefabUtility.IsPartOfPrefabInstance(filter.gameObject))
                        {
                            continue; // a nested prefab (door, window): its own prefab decides
                        }

                        var meshCollider = filter.gameObject.AddComponent<MeshCollider>();
                        meshCollider.sharedMesh = filter.sharedMesh;
                        added++;
                    }

                    if (added > 0)
                    {
                        PrefabUtility.SaveAsPrefabAsset(root, path);
                    }
                    report.Add($"{System.IO.Path.GetFileNameWithoutExtension(path)}: {added}");
                    total += added;
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(root);
                }
            }

            string summary = $"Added {total} sight colliders to {paths.Count} prefabs ({string.Join(", ", report)}).";
            Debug.Log($"SightColliderTools: {summary}");
            EditorUtility.DisplayDialog("Add Sight Colliders", summary, "OK");
        }

        [MenuItem(MenuPath, true)]
        private static bool AddSightCollidersValidate() => SelectedPrefabPaths().Count > 0;

        private static List<string> SelectedPrefabPaths()
        {
            return Selection.objects
                .Select(AssetDatabase.GetAssetPath)
                .Where(p => !string.IsNullOrEmpty(p) && p.EndsWith(".prefab"))
                .Distinct()
                .ToList();
        }
    }
}
