using System.Linq;
using System.Text;
using Game.Roads;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Game.EditorTools
{
    /// <summary>
    /// Tools > Roads > Rebuild Map (also the Rebuild Map button on the RoadNetwork Inspector):
    /// everything after editing junctions and roads, in one go, for the active scene.
    ///   1. Rebuilds every road mesh and places street lights along the roads.
    ///   2. Validates the road network. On errors it asks whether to carry on.
    ///   3. Replaces every unlocked lot (and its house) with a fresh set, each with a walkable ground
    ///      plane, puts a fence between every pair of neighbouring lots and fills the gaps around
    ///      them with lawn. Locked lots are kept.
    ///   4. Places houses on every lot without one.
    ///   5. Bakes the scene's NavMeshSurface.
    ///   6. Validates again, now including the new lots.
    /// Steps 1-4 undo in one step; the NavMesh bake doesn't undo. The scene is left unsaved.
    /// </summary>
    public static class RebuildMapTool
    {
        private const string Title = "Rebuild Map";

        [MenuItem("Tools/Roads/Rebuild Map", false, 0)]
        private static void RebuildMenu() => Rebuild(RoadNetworkEditor.GetOrCreateNetwork(SceneManager.GetActiveScene()));

        internal static void Rebuild(RoadNetwork network)
        {
            Scene scene = network.gameObject.scene;
            Lot[] replace = network.Lots.Where(l => !l.Locked).ToArray();
            int houses = replace.Count(l => l.House != null);
            if (!EditorUtility.DisplayDialog(Title,
                    "This rebuilds every road mesh, replaces " +
                    (replace.Length == 0 ? "no lots" : $"{replace.Length} unlocked lots" + (houses > 0 ? $" and their {houses} houses" : "")) +
                    ", places houses and rebakes the NavMesh. Locked lots are kept. Continue?",
                    "Rebuild", "Cancel"))
                return;

            var report = new StringBuilder($"RebuildMap: {scene.name}\n");
            bool problems = false;
            try
            {
                Undo.IncrementCurrentGroup();
                Undo.SetCurrentGroupName(Title);
                int group = Undo.GetCurrentGroup();

                EditorUtility.DisplayProgressBar(Title, "Building road meshes", 0.1f);
                report.AppendLine("1. Roads: " + RoadMeshTools.BuildAllNow(out int meshProblems));
                problems |= meshProblems > 0;
                report.AppendLine("   Street lights: " + StreetLightTools.PlaceNow(network));

                EditorUtility.DisplayProgressBar(Title, "Checking the road network", 0.3f);
                var issues = network.Validate();
                int errors = issues.Count(i => i.severity == RoadNetwork.Severity.Error);
                int warnings = issues.Count(i => i.severity == RoadNetwork.Severity.Warning);
                report.AppendLine($"2. Checks: {errors} errors, {warnings} warnings.");
                foreach (var issue in issues.Where(i => i.severity != RoadNetwork.Severity.Info))
                    report.AppendLine($"   [{issue.severity}] {issue.message}");

                if (errors > 0)
                {
                    problems = true;
                    EditorUtility.ClearProgressBar();
                    if (!EditorUtility.DisplayDialog(Title,
                            $"The road network has {errors} errors (listed in the Console and the RoadNetwork Inspector). " +
                            "Lots placed now may be wrong. Continue anyway?", "Continue", "Stop"))
                    {
                        Undo.CollapseUndoOperations(group);
                        report.AppendLine("Stopped before placing lots. Fix the errors and run Rebuild Map again.");
                        Debug.LogError(report.ToString(), network);
                        Selection.activeGameObject = network.gameObject;
                        return;
                    }
                }

                EditorUtility.DisplayProgressBar(Title, "Placing lots", 0.5f);
                report.AppendLine("3. Lots: " + LotTools.GenerateLotsNow(network, scene));

                EditorUtility.DisplayProgressBar(Title, "Placing houses", 0.65f);
                report.AppendLine("4. Houses: " + LotTools.PlaceHousesNow(network, out int skipped));
                problems |= skipped > 0;

                Undo.CollapseUndoOperations(group);

                EditorUtility.DisplayProgressBar(Title, "Baking the NavMesh", 0.8f);
                NavMeshSurface surface = Object.FindObjectsByType<NavMeshSurface>(FindObjectsInactive.Exclude)
                    .FirstOrDefault(s => s.gameObject.scene == scene);
                if (surface == null)
                {
                    problems = true;
                    report.AppendLine("5. NavMesh: skipped, the scene has no NavMeshSurface.");
                }
                else
                {
                    LevelSceneSetup.BakeNavMesh(surface, scene);
                    report.AppendLine($"5. NavMesh: baked on {surface.name}.");
                }

                EditorUtility.DisplayProgressBar(Title, "Checking the result", 0.95f);
                issues = network.Validate();
                int finalErrors = issues.Count(i => i.severity == RoadNetwork.Severity.Error);
                int finalWarnings = issues.Count(i => i.severity == RoadNetwork.Severity.Warning);
                report.AppendLine($"6. Final check: {finalErrors} errors, {finalWarnings} warnings" +
                                  (finalErrors + finalWarnings > 0 ? " (see the RoadNetwork Inspector)." : "."));
                problems |= finalErrors > 0;

                EditorSceneManager.MarkSceneDirty(scene);
                report.Append("Save the scene to keep the changes.");
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }

            if (problems) Debug.LogWarning(report.ToString(), network);
            else Debug.Log(report.ToString(), network);
            SceneView.RepaintAll();
        }
    }
}
