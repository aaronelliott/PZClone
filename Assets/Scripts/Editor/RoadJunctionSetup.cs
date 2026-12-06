using System.Collections.Generic;
using System.Text;
using Game.Roads;
using UnityEditor;
using UnityEngine;

namespace Game.EditorTools
{
    /// <summary>
    /// Brings the junction prefabs in <see cref="Folder"/> in line with the ConnectionPoint convention.
    ///   Tools > Roads > Set Up Junction Prefabs: adds RoadJunction to each root and ConnectionPoint to
    ///     each child named "node..." or "Exit...", turns every exit so +Z points outward from the
    ///     junction centre, gives exits without a road profile the default one (creating it if
    ///     needed), and moves the prefab root's stored position back to 0,0,0.
    ///   Tools > Roads > Validate Junction Prefabs: reports problems without changing anything.
    /// </summary>
    public static class RoadJunctionSetup
    {
        private const string Folder = "Assets/Prefabs/road prefabs";
        private const string DefaultProfilePath = "Assets/Roads/Profiles/Residential Road.asset";
        private static readonly string[] ExitPrefixes = { "node", "exit" };

        [MenuItem("Tools/Roads/Set Up Junction Prefabs")]
        private static void SetUpAll()
        {
            string[] paths = FindPrefabs();
            if (paths.Length == 0)
            {
                Debug.LogWarning($"RoadJunctionSetup: no prefabs found in {Folder}.");
                return;
            }
            if (!EditorUtility.DisplayDialog("Set Up Junction Prefabs",
                    $"This modifies {paths.Length} prefabs in {Folder}. Continue?", "Set up", "Cancel"))
                return;

            var log = new StringBuilder($"RoadJunctionSetup: set up {paths.Length} junction prefabs.\n");
            RoadProfile defaultProfile = GetOrCreateDefaultProfile(paths, log);

            foreach (string path in paths)
            {
                GameObject root = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    List<string> changes = SetUp(root, defaultProfile);
                    PrefabUtility.SaveAsPrefabAsset(root, path);
                    log.AppendLine($"{System.IO.Path.GetFileName(path)}: {(changes.Count == 0 ? "already set up" : string.Join("; ", changes))}");
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(root);
                }
            }
            Debug.Log(log.ToString());
            ValidateAll();
        }

        [MenuItem("Tools/Roads/Validate Junction Prefabs")]
        private static void ValidateAll()
        {
            string[] paths = FindPrefabs();
            var log = new StringBuilder();
            int bad = 0;
            foreach (string path in paths)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                string file = System.IO.Path.GetFileName(path);
                if (!prefab.TryGetComponent(out RoadJunction junction))
                {
                    bad++;
                    log.AppendLine($"{file}: no RoadJunction on the root");
                    continue;
                }

                List<string> problems = junction.Validate();
                string summary = $"{junction.ConnectionPoints.Length} exits";
                float yaw = prefab.transform.localEulerAngles.y;
                if (Mathf.Abs(Mathf.DeltaAngle(yaw, 0f)) > 0.1f)
                    summary += $", root turned {Mathf.DeltaAngle(0f, yaw):0}°";

                if (problems.Count == 0)
                {
                    log.AppendLine($"{file}: OK ({summary})");
                }
                else
                {
                    bad++;
                    log.AppendLine($"{file}: {summary}; {string.Join("; ", problems)}");
                }
            }

            string header = $"RoadJunctionSetup: validated {paths.Length} prefabs, {bad} with problems.\n";
            if (bad == 0) Debug.Log(header + log);
            else Debug.LogWarning(header + log);
        }

        private static string[] FindPrefabs()
        {
            string[] guids = AssetDatabase.FindAssets("t:Prefab", new[] { Folder });
            var paths = new string[guids.Length];
            for (int i = 0; i < guids.Length; i++) paths[i] = AssetDatabase.GUIDToAssetPath(guids[i]);
            System.Array.Sort(paths);
            return paths;
        }

        /// <summary>
        /// Loads the default road profile, or creates it using the junctions' own material as the
        /// road material so the two look the same until real materials are assigned.
        /// </summary>
        private static RoadProfile GetOrCreateDefaultProfile(string[] junctionPaths, StringBuilder log)
        {
            var profile = AssetDatabase.LoadAssetAtPath<RoadProfile>(DefaultProfilePath);
            if (profile != null) return profile;

            Material junctionMaterial = null;
            foreach (string path in junctionPaths)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab.TryGetComponent(out MeshRenderer mr) && mr.sharedMaterial != null)
                {
                    junctionMaterial = mr.sharedMaterial;
                    break;
                }
            }

            EnsureFolder(System.IO.Path.GetDirectoryName(DefaultProfilePath).Replace('\\', '/'));
            profile = ScriptableObject.CreateInstance<RoadProfile>();
            AssetDatabase.CreateAsset(profile, DefaultProfilePath);
            if (junctionMaterial != null)
            {
                var so = new SerializedObject(profile);
                so.FindProperty("roadMaterial").objectReferenceValue = junctionMaterial;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
            AssetDatabase.SaveAssets();
            log.AppendLine($"Created {DefaultProfilePath} ({profile.TotalWidth:0.##} m wide).");
            return profile;
        }

        private static void EnsureFolder(string folder)
        {
            if (AssetDatabase.IsValidFolder(folder)) return;
            string parent = System.IO.Path.GetDirectoryName(folder).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(folder));
        }

        private static bool IsExitName(string name)
        {
            foreach (string prefix in ExitPrefixes)
            {
                if (name.StartsWith(prefix, System.StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        private static List<string> SetUp(GameObject root, RoadProfile defaultProfile)
        {
            var changes = new List<string>();
            Transform rt = root.transform;

            // A prefab root's stored position only matters when the prefab is placed from code;
            // keep it at the origin so it lands where it is asked to.
            if (rt.localPosition != Vector3.zero)
            {
                changes.Add($"root position {rt.localPosition} reset to 0");
                rt.localPosition = Vector3.zero;
            }

            if (!root.TryGetComponent(out RoadJunction _))
            {
                root.AddComponent<RoadJunction>();
                changes.Add("added RoadJunction");
            }

            var exits = new List<Transform>();
            foreach (Transform child in rt)
            {
                if (IsExitName(child.name) || child.GetComponent<ConnectionPoint>() != null)
                    exits.Add(child);
            }
            if (exits.Count == 0) changes.Add("no children named \"node...\" or \"Exit...\" found");

            foreach (Transform exit in exits)
            {
                if (!exit.TryGetComponent(out ConnectionPoint point))
                {
                    point = exit.gameObject.AddComponent<ConnectionPoint>();
                    changes.Add($"{exit.name}: added ConnectionPoint");
                }

                if (point.Profile == null && defaultProfile != null)
                {
                    var so = new SerializedObject(point);
                    so.FindProperty("profile").objectReferenceValue = defaultProfile;
                    so.ApplyModifiedPropertiesWithoutUndo();
                    changes.Add($"{exit.name}: profile set to {defaultProfile.name}");
                }

                Vector3 flat = new Vector3(exit.localPosition.x, 0f, exit.localPosition.z);
                if (flat.magnitude < 0.01f) continue; // reported by validation

                Quaternion wanted = Quaternion.LookRotation(flat.normalized, Vector3.up);
                if (Quaternion.Angle(exit.localRotation, wanted) > 0.5f)
                {
                    changes.Add($"{exit.name}: turned from {exit.localEulerAngles.y:0}° to {wanted.eulerAngles.y:0}°");
                    exit.localRotation = wanted;
                }
            }
            return changes;
        }
    }
}
