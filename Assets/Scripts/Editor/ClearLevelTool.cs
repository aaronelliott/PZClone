using System.Collections.Generic;
using System.Linq;
using Game.Level;
using Game.Rendering;
using Game.Roads;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Game.EditorTools
{
    /// <summary>
    /// Tools > Roads > Clear Level (also the Clear Level button on the RoadNetwork Inspector): removes
    /// everything the road tools build from the active scene, so a new map can be laid out:
    ///   - every junction, road and lot (locked lots too), wherever they are in the hierarchy;
    ///   - every building: anything on a lot, any instance of a house on the Level Setup's Houses list,
    ///     and any other house prefab with FloorLevel parts (moved off its lot or placed by hand);
    ///   - every fence (instances of the Level Setup's fence prefab), and the "Lots", "Fences" and
    ///     "Lawn Fill" objects with everything under them;
    ///   - everything under the "Roads" object;
    ///   - the scene's NavMesh.
    /// Kept: the "Roads" object with its RoadNetwork, and anything holding the NavMeshSurface,
    /// FloorVisibility, LevelSetup or spawn markers (Environment and its Ground Floor, Level Setup, Spawn),
    /// plus lights, camera and volume.
    /// Works however the scene got into its current state: objects deleted by hand, lots whose house
    /// was removed, houses left without a lot. Undoes in one step (rebake the NavMesh after an undo).
    /// Road mesh assets stay on disk; the next Rebuild Map deletes the ones no road uses.
    /// The scene is left unsaved.
    /// </summary>
    public static class ClearLevelTool
    {
        private const string Title = "Clear Level";
        private static readonly string[] GeneratedRoots = { "Lots", "Fences", "Lawn Fill" };

        [MenuItem("Tools/Roads/Clear Level", false, 1)]
        private static void ClearMenu() => Clear(SceneManager.GetActiveScene());

        internal static void Clear(Scene scene)
        {
            RoadNetwork network = InScene<RoadNetwork>(scene).FirstOrDefault();
            RoadJunction[] junctions = InScene<RoadJunction>(scene);
            RoadSegment[] roads = InScene<RoadSegment>(scene);
            Lot[] lots = InScene<Lot>(scene);
            GameObject[] buildings = FindBuildings(scene, network, lots);
            GameObject[] fences = FindPrefabInstances(scene, network != null && network.LevelSetup != null ? new[] { network.FencePrefab } : new GameObject[0]);

            var targets = new HashSet<GameObject>();
            foreach (Component c in junctions.Cast<Component>().Concat(roads).Concat(lots))
                targets.Add(DestroyableRoot(c.gameObject));
            targets.UnionWith(buildings);
            targets.UnionWith(fences);
            targets.UnionWith(scene.GetRootGameObjects().Where(g => GeneratedRoots.Contains(g.name)));
            if (network != null)
            {
                foreach (Transform child in network.transform)
                    targets.Add(DestroyableRoot(child.gameObject));
            }

            // Never delete what holds the level's own setup, even if a junction or house sits under it.
            var keep = new List<GameObject>();
            targets.RemoveWhere(go =>
            {
                bool protectedObject = go == null || HoldsLevelSetup(go);
                if (go != null && protectedObject) keep.Add(go);
                return protectedObject;
            });

            // Work out the list before deleting anything: deleting a parent takes its children with it,
            // so only the topmost objects are deleted.
            List<GameObject> toDelete = targets
                .Where(go => !targets.Any(other => other != go && go.transform.IsChildOf(other.transform)))
                .ToList();

            NavMeshSurface[] surfaces = InScene<NavMeshSurface>(scene).Where(s => s.navMeshData != null).ToArray();
            if (toDelete.Count == 0 && surfaces.Length == 0)
            {
                EditorUtility.DisplayDialog(Title, "The level is already empty.", "OK");
                return;
            }

            int locked = lots.Count(l => l.Locked);
            string message = $"This removes {junctions.Length} junctions, {roads.Length} roads, {lots.Length} lots, " +
                             $"{buildings.Length} buildings and everything else the road tools built, and clears the NavMesh." +
                             (locked > 0 ? $"\n\n{locked} of the lots are locked and will be removed too." : "") +
                             "\n\nThe Level Setup's settings are kept. You can undo this. Continue?";
            if (!EditorUtility.DisplayDialog(Title, message, "Clear", "Cancel"))
                return;

            Undo.IncrementCurrentGroup();
            Undo.SetCurrentGroupName(Title);
            int group = Undo.GetCurrentGroup();

            int removed = 0;
            foreach (GameObject go in toDelete)
            {
                if (go == null) continue; // already gone
                Undo.DestroyObjectImmediate(go);
                removed++;
            }

            foreach (NavMeshSurface surface in surfaces)
            {
                if (surface == null) continue;
                Undo.RecordObject(surface, Title);
                surface.RemoveData();
                surface.navMeshData = null;
            }

            Undo.CollapseUndoOperations(group);
            EditorSceneManager.MarkSceneDirty(scene);

            Debug.Log($"ClearLevel: {scene.name}: removed {junctions.Length} junctions, {roads.Length} roads, {lots.Length} lots, " +
                      $"{buildings.Length} buildings and {fences.Length} fences ({removed} objects at the top of what was deleted). " +
                      (surfaces.Length > 0 ? "NavMesh cleared; Rebuild Map bakes a new one. " : "") +
                      "Save the scene to keep the changes, or Undo to bring everything back.");
            foreach (GameObject go in keep)
                Debug.LogWarning($"ClearLevel: kept '{go.name}' because it holds part of the level setup " +
                                 "(RoadNetwork, NavMeshSurface, FloorVisibility, LevelSetup or a spawn). Delete what's left in it by hand.", go);
            SceneView.RepaintAll();
        }

        /// <summary>
        /// Every building in the scene: whatever sits on a lot (other than its ground plane), instances
        /// of the RoadNetwork's house prefabs, and objects with FloorLevel parts, each as the whole
        /// prefab instance or topmost object that makes up the building.
        /// </summary>
        private static GameObject[] FindBuildings(Scene scene, RoadNetwork network, Lot[] lots)
        {
            var result = new HashSet<GameObject>();

            foreach (Lot lot in lots)
            {
                foreach (Transform child in lot.transform)
                {
                    if (!child.TryGetComponent(out LotGround _))
                        result.Add(DestroyableRoot(child.gameObject));
                }
            }

            if (network != null && network.LevelSetup != null)
                result.UnionWith(FindPrefabInstances(scene, network.Houses.Where(h => h != null).Select(h => h.prefab)));

            // Any other house prefab placed in the scene (moved off its lot, or no longer on the Houses
            // list). Only prefab instances: a FloorLevel on a hand-built floor of the scene itself
            // (e.g. under Environment) isn't a building to remove.
            foreach (FloorLevel part in InScene<FloorLevel>(scene))
            {
                if (PrefabUtility.IsPartOfPrefabInstance(part.gameObject))
                    result.Add(PrefabUtility.GetOutermostPrefabInstanceRoot(part.gameObject));
            }

            result.RemoveWhere(go => go == null);
            return result.ToArray();
        }

        /// <summary>Outermost scene instances of any of the given prefabs.</summary>
        private static GameObject[] FindPrefabInstances(Scene scene, IEnumerable<GameObject> prefabs)
        {
            var sources = new HashSet<GameObject>(prefabs.Where(p => p != null));
            if (sources.Count == 0) return new GameObject[0];

            return InScene<Transform>(scene)
                .Select(t => t.gameObject)
                .Where(PrefabUtility.IsOutermostPrefabInstanceRoot)
                .Where(go => sources.Contains(PrefabUtility.GetCorrespondingObjectFromOriginalSource(go)))
                .ToArray();
        }

        private static bool HoldsLevelSetup(GameObject go) =>
            go.GetComponentInChildren<RoadNetwork>(true) != null ||
            go.GetComponentInChildren<NavMeshSurface>(true) != null ||
            go.GetComponentInChildren<FloorVisibility>(true) != null ||
            go.GetComponentInChildren<LevelSetup>(true) != null ||
            go.GetComponentInChildren<SpawnMarker>(true) != null;

        /// <summary>Live components of this type in the scene; deleted objects and other scenes are left out.</summary>
        private static T[] InScene<T>(Scene scene) where T : Component =>
            Object.FindObjectsByType<T>(FindObjectsInactive.Include)
                .Where(c => c != null && c.gameObject.scene == scene)
                .ToArray();

        /// <summary>The object itself, or the whole prefab instance it belongs to (Unity won't delete part of one).</summary>
        private static GameObject DestroyableRoot(GameObject go) =>
            PrefabUtility.IsPartOfPrefabInstance(go) ? PrefabUtility.GetOutermostPrefabInstanceRoot(go) : go;
    }
}
