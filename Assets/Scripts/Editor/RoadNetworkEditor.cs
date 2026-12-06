using System.Linq;
using System.Text;
using Game.Roads;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Game.EditorTools
{
    /// <summary>
    /// Tools > Roads > Validate Road Network: checks the active scene's roads and junctions, adding a
    /// RoadNetwork to the "Roads" object if it has none. Problems are logged, marked in the Scene view
    /// (red = error, yellow = warning, blue = info) and listed in the RoadNetwork Inspector, where
    /// "Show" selects the object and frames the problem.
    /// </summary>
    [CustomEditor(typeof(RoadNetwork))]
    public class RoadNetworkEditor : Editor
    {
        internal const string RoadsParentName = "Roads";

        [MenuItem("Tools/Roads/Validate Road Network")]
        private static void ValidateMenu()
        {
            RoadNetwork network = GetOrCreateNetwork(SceneManager.GetActiveScene());
            Run(network);
            Selection.activeGameObject = network.gameObject;
        }

        /// <summary>The RoadNetwork on the scene's "Roads" object, creating either if missing.</summary>
        internal static RoadNetwork GetOrCreateNetwork(Scene scene)
        {
            GameObject roads = scene.GetRootGameObjects().FirstOrDefault(g => g.name == RoadsParentName);
            if (roads == null)
            {
                roads = new GameObject(RoadsParentName);
                Undo.RegisterCreatedObjectUndo(roads, "Create Roads");
                SceneManager.MoveGameObjectToScene(roads, scene);
            }
            if (!roads.TryGetComponent(out RoadNetwork network))
                network = Undo.AddComponent<RoadNetwork>(roads);
            return network;
        }

        private static void Run(RoadNetwork network)
        {
            var issues = network.Validate();
            int errors = issues.Count(i => i.severity == RoadNetwork.Severity.Error);
            int warnings = issues.Count(i => i.severity == RoadNetwork.Severity.Warning);
            int infos = issues.Count - errors - warnings;

            var log = new StringBuilder($"RoadNetwork: {network.Junctions.Length} junctions, {network.Roads.Length} roads; " +
                                        $"{errors} errors, {warnings} warnings, {infos} notes.\n");
            foreach (var issue in issues) log.AppendLine($"[{issue.severity}] {issue.message}");

            if (errors > 0) Debug.LogError(log.ToString(), network);
            else if (warnings > 0) Debug.LogWarning(log.ToString(), network);
            else Debug.Log(log.ToString(), network);
            SceneView.RepaintAll();
        }

        public override void OnInspectorGUI()
        {
            var network = (RoadNetwork)target;
            if (network.LevelSetup != null)
            {
                EditorGUILayout.HelpBox("Lot, house, fence and street light settings are on the Level Setup.", MessageType.Info);
                if (GUILayout.Button("Select Level Setup")) Selection.activeGameObject = network.LevelSetup.gameObject;
            }
            else
            {
                EditorGUILayout.HelpBox("This scene has no Level Setup. It holds the lot, house, fence and street " +
                                        "light settings, so Rebuild Map can't run without one.", MessageType.Warning);
                if (GUILayout.Button("Add Level Setup"))
                {
                    var go = new GameObject("Level Setup");
                    Undo.RegisterCreatedObjectUndo(go, "Add Level Setup");
                    SceneManager.MoveGameObjectToScene(go, network.gameObject.scene);
                    Undo.AddComponent<Game.Level.LevelSetup>(go);
                    RoadSettingsMigration.Migrate(network.gameObject.scene);
                    Selection.activeGameObject = go;
                    GUIUtility.ExitGUI();
                }
            }

            EditorGUILayout.Space();
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Validate", GUILayout.Height(28))) Run(network);
            if (GUILayout.Button("Rebuild Map", GUILayout.Height(28)))
            {
                RebuildMapTool.Rebuild(network);
                GUIUtility.ExitGUI(); // the rebuild opens dialogs and changes the scene mid-layout
            }
            if (GUILayout.Button("Clear Level", GUILayout.Height(28)))
            {
                ClearLevelTool.Clear(network.gameObject.scene);
                GUIUtility.ExitGUI();
            }
            EditorGUILayout.EndHorizontal();

            var issues = network.LastIssues;
            if (issues == null || issues.Count == 0)
            {
                EditorGUILayout.HelpBox("No problems found (or not validated since the last script reload).", MessageType.Info);
                return;
            }

            EditorGUILayout.Space();
            foreach (var issue in issues)
            {
                MessageType type = issue.severity == RoadNetwork.Severity.Error ? MessageType.Error
                                 : issue.severity == RoadNetwork.Severity.Warning ? MessageType.Warning
                                 : MessageType.Info;
                EditorGUILayout.BeginHorizontal();
                EditorGUILayout.HelpBox(issue.message, type);
                using (new EditorGUI.DisabledScope(issue.context == null))
                {
                    if (GUILayout.Button("Show", GUILayout.Width(50), GUILayout.ExpandHeight(true)))
                        Show(issue);
                }
                EditorGUILayout.EndHorizontal();
            }
        }

        private static void Show(RoadNetwork.Issue issue)
        {
            Selection.activeObject = issue.context;
            SceneView view = SceneView.lastActiveSceneView;
            if (view != null && issue.position.HasValue)
                view.Frame(new Bounds(issue.position.Value, Vector3.one * 20f), false);
        }
    }
}
