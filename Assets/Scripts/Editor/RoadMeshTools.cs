using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Game.Roads;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Splines;

namespace Game.EditorTools
{
    /// <summary>
    /// Road mesh generation in the editor.
    ///   Tools > Roads > Build Road Meshes: rebuilds every road in the open scenes and deletes mesh
    ///     assets no road uses any more.
    ///   Tools > Roads > Auto Rebuild Road Meshes (on by default): rebuilds a road shortly after its
    ///     spline changes (editing knots, moving a junction) or its road profile is edited.
    /// Meshes are saved as assets next to the scene, in &lt;scene folder&gt;/&lt;scene name&gt;/Roads/, the
    /// same place the NavMesh bake is stored. Rebake the NavMesh after changing roads.
    /// </summary>
    [InitializeOnLoad]
    public static class RoadMeshTools
    {
        private const string AutoRebuildPref = "Game.Roads.AutoRebuildMeshes";
        private const string AutoRebuildMenu = "Tools/Roads/Auto Rebuild Road Meshes";
        private const double RebuildDelay = 0.2; // seconds after the last change

        private static readonly HashSet<RoadSegment> Pending = new HashSet<RoadSegment>();
        private static readonly Dictionary<RoadSegment, string> LastWarnings = new Dictionary<RoadSegment, string>();
        private static double lastChangeTime;

        private static bool AutoRebuild
        {
            get => EditorPrefs.GetBool(AutoRebuildPref, true);
            set => EditorPrefs.SetBool(AutoRebuildPref, value);
        }

        static RoadMeshTools()
        {
            Spline.Changed += OnSplineChanged;
            RoadProfile.Changed += OnProfileChanged;
            EditorApplication.update += Tick;
        }

        // ---------- menu ----------

        [MenuItem("Tools/Roads/Build Road Meshes")]
        private static void BuildAll()
        {
            string report = BuildAllNow(out int withProblems);
            report = $"RoadMeshTools: {report}\nRebake the NavMesh to include the changes.";
            if (withProblems == 0) Debug.Log(report);
            else Debug.LogWarning(report);
        }

        /// <summary>
        /// Rebuilds every road mesh in the open scenes and deletes unused mesh assets. Returns a
        /// summary (one line, then a line per road with problems).
        /// </summary>
        internal static string BuildAllNow(out int withProblems)
        {
            RoadSegment[] roads = Object.FindObjectsByType<RoadSegment>(FindObjectsInactive.Include);
            var log = new StringBuilder();
            withProblems = 0;
            foreach (RoadSegment road in roads)
            {
                List<string> warnings = Rebuild(road, logWarnings: false);
                if (warnings.Count > 0)
                {
                    withProblems++;
                    log.AppendLine($"{road.name}: {string.Join("; ", warnings)}");
                }
            }

            int deleted = DeleteUnusedMeshes(roads);
            AssetDatabase.SaveAssets();

            return $"built {roads.Length} road meshes, {withProblems} with problems" +
                   (deleted > 0 ? $", deleted {deleted} unused mesh assets" : "") + "." +
                   (log.Length > 0 ? "\n" + log.ToString().TrimEnd() : "");
        }

        [MenuItem(AutoRebuildMenu)]
        private static void ToggleAutoRebuild() => AutoRebuild = !AutoRebuild;

        [MenuItem(AutoRebuildMenu, true)]
        private static bool ToggleAutoRebuildValidate()
        {
            Menu.SetChecked(AutoRebuildMenu, AutoRebuild);
            return true;
        }

        // ---------- automatic rebuilds ----------

        private static void OnSplineChanged(Spline spline, int knotIndex, SplineModification modification)
        {
            if (!AutoRebuild || EditorApplication.isPlayingOrWillChangePlaymode) return;
            foreach (RoadSegment road in Object.FindObjectsByType<RoadSegment>(FindObjectsInactive.Include))
            {
                if (road.Spline == spline) Queue(road);
            }
        }

        private static void OnProfileChanged(RoadProfile profile)
        {
            if (!AutoRebuild || EditorApplication.isPlayingOrWillChangePlaymode) return;
            foreach (RoadSegment road in Object.FindObjectsByType<RoadSegment>(FindObjectsInactive.Include))
            {
                if (road.Profile == profile) Queue(road);
            }
        }

        private static void Queue(RoadSegment road)
        {
            Pending.Add(road);
            lastChangeTime = EditorApplication.timeSinceStartup;
        }

        private static void Tick()
        {
            if (Pending.Count == 0 || EditorApplication.timeSinceStartup - lastChangeTime < RebuildDelay) return;
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling) return;

            RoadSegment[] roads = Pending.ToArray();
            Pending.Clear();
            foreach (RoadSegment road in roads)
            {
                if (road != null) Rebuild(road, logWarnings: true);
            }
        }

        // ---------- building ----------

        private static List<string> Rebuild(RoadSegment road, bool logWarnings)
        {
            // Roads inside prefab assets or scenes that haven't been loaded are left alone.
            if (EditorUtility.IsPersistent(road) || !road.gameObject.scene.IsValid()) return new List<string>();

            road.SyncEnds();
            GameObject go = road.gameObject;
            bool addedComponents = false;
            if (!go.TryGetComponent(out MeshFilter filter)) { filter = go.AddComponent<MeshFilter>(); addedComponents = true; }
            if (!go.TryGetComponent(out MeshRenderer renderer)) { renderer = go.AddComponent<MeshRenderer>(); addedComponents = true; }
            if (!go.TryGetComponent(out MeshCollider collider)) { collider = go.AddComponent<MeshCollider>(); addedComponents = true; }

            Mesh mesh = GetOrCreateMeshAsset(road, filter);
            List<string> warnings = RoadMeshBuilder.Build(road, mesh);
            EditorUtility.SetDirty(mesh);
            AssetDatabase.SaveAssetIfDirty(mesh);

            filter.sharedMesh = mesh;
            collider.sharedMesh = null; // force the collider to re-cook
            collider.sharedMesh = mesh;
            // Materials come from the road profile; without one, leave the renderer's materials alone
            // rather than clearing them.
            if (road.Profile != null)
            {
                Material[] materials = RoadMeshBuilder.GetMaterials(road.Profile);
                if (!renderer.sharedMaterials.SequenceEqual(materials))
                {
                    renderer.sharedMaterials = materials;
                    addedComponents = true;
                }
            }

            if (addedComponents)
            {
                EditorUtility.SetDirty(go);
                EditorSceneManager.MarkSceneDirty(go.scene);
            }

            // Log a road's problems once, not on every rebuild while it is being dragged.
            string summary = string.Join("; ", warnings);
            LastWarnings.TryGetValue(road, out string previous);
            if (logWarnings && warnings.Count > 0 && summary != previous)
                Debug.LogWarning($"RoadMeshTools: {road.name} {summary}", road);
            LastWarnings[road] = summary;
            return warnings;
        }

        /// <summary>
        /// The road's existing mesh asset, or a new one if it has none, or shares one with another
        /// road (which happens after duplicating a road).
        /// </summary>
        private static Mesh GetOrCreateMeshAsset(RoadSegment road, MeshFilter filter)
        {
            Mesh mesh = filter.sharedMesh;
            bool usable = mesh != null && AssetDatabase.Contains(mesh) && !SharedWithAnotherRoad(road, mesh);
            if (usable) return mesh;

            string folder = MeshFolder(road.gameObject.scene);
            EnsureFolder(folder);
            string path = AssetDatabase.GenerateUniqueAssetPath($"{folder}/{SafeFileName(road.name)}.asset");
            mesh = new Mesh { name = road.name };
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }

        private static bool SharedWithAnotherRoad(RoadSegment road, Mesh mesh)
        {
            foreach (RoadSegment other in Object.FindObjectsByType<RoadSegment>(FindObjectsInactive.Include))
            {
                if (other != road && other.TryGetComponent(out MeshFilter f) && f.sharedMesh == mesh) return true;
            }
            return false;
        }

        /// <summary>Deletes mesh assets in each open scene's road folder that no road uses.</summary>
        private static int DeleteUnusedMeshes(RoadSegment[] roads)
        {
            var used = new HashSet<string>();
            foreach (RoadSegment road in roads)
            {
                if (road.TryGetComponent(out MeshFilter f) && f.sharedMesh != null)
                    used.Add(AssetDatabase.GetAssetPath(f.sharedMesh));
            }

            int deleted = 0;
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                string folder = MeshFolder(SceneManager.GetSceneAt(i));
                if (!AssetDatabase.IsValidFolder(folder)) continue;
                foreach (string guid in AssetDatabase.FindAssets("t:Mesh", new[] { folder }))
                {
                    string path = AssetDatabase.GUIDToAssetPath(guid);
                    if (!used.Contains(path) && AssetDatabase.DeleteAsset(path)) deleted++;
                }
            }
            return deleted;
        }

        private static string MeshFolder(Scene scene)
        {
            if (string.IsNullOrEmpty(scene.path)) return "Assets/Roads/Unsaved Scene Meshes";
            string dir = Path.GetDirectoryName(scene.path).Replace('\\', '/');
            return $"{dir}/{Path.GetFileNameWithoutExtension(scene.path)}/Roads";
        }

        private static void EnsureFolder(string folder)
        {
            if (AssetDatabase.IsValidFolder(folder)) return;
            string parent = Path.GetDirectoryName(folder).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(folder));
        }

        private static string SafeFileName(string name)
        {
            var sb = new StringBuilder(name.Length);
            foreach (char c in name)
                sb.Append(c == '/' || c == '\\' || Path.GetInvalidFileNameChars().Contains(c) ? '_' : c);
            return sb.ToString().Trim();
        }
    }
}
