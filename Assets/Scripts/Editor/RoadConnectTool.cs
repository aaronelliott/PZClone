using System.Collections.Generic;
using System.Linq;
using Game.Rendering;
using Game.Roads;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Splines;

namespace Game.EditorTools
{
    /// <summary>
    /// Tools > Roads > Connect Selected Exits: creates a RoadSegment (a spline road) between two
    /// junction exits. Select either
    ///   - two exits (the "Exit ..." children of junctions), or
    ///   - two junctions: the closest pair of free exits that face each other is used, or
    ///   - one exit and one junction.
    /// The road goes under a "Roads" object at the top of the scene. Each exit takes one road.
    /// First it deletes any road missing the exit at either end (e.g. after a junction was deleted),
    /// so the exits those roads still held are free again, along with the lots (and houses) facing
    /// those roads or roads already deleted, the fences beside those lots, and any building left
    /// without a lot (a house prefab not under a remaining lot). Undoes in one step
    /// with the new road.
    /// </summary>
    public static class RoadConnectTool
    {
        private const string Title = "Connect Selected Exits";

        [MenuItem("Tools/Roads/Connect Selected Exits")]
        private static void ConnectSelected()
        {
            GameObject[] selected = Selection.gameObjects;
            if (selected.Length != 2)
            {
                EditorUtility.DisplayDialog(Title, "Select two exits, two junctions, or one of each.", "OK");
                return;
            }

            Undo.IncrementCurrentGroup();
            Undo.SetCurrentGroupName(Title);
            int group = Undo.GetCurrentGroup();

            // A road whose junction at either end was deleted still holds the exit at its other end,
            // which would then read as taken. Remove those roads first.
            RemoveBrokenRoads();

            var used = new HashSet<ConnectionPoint>();
            foreach (RoadSegment road in Object.FindObjectsByType<RoadSegment>(FindObjectsInactive.Include))
            {
                if (road.StartPoint != null) used.Add(road.StartPoint);
                if (road.EndPoint != null) used.Add(road.EndPoint);
            }

            if (!TryGetCandidates(selected[0], used, out List<ConnectionPoint> a, out string error) ||
                !TryGetCandidates(selected[1], used, out List<ConnectionPoint> b, out error))
            {
                EditorUtility.DisplayDialog(Title, error, "OK");
                return;
            }

            if (!TryPickPair(a, b, out ConnectionPoint from, out ConnectionPoint to, out error))
            {
                EditorUtility.DisplayDialog(Title, error, "OK");
                return;
            }

            if (from.Profile != to.Profile)
            {
                Debug.LogWarning($"RoadConnectTool: {Describe(from)} and {Describe(to)} use different road profiles; " +
                                 $"the road uses {(from.Profile != null ? from.Profile.name : "none")}.");
            }

            RoadSegment segment = CreateRoad(from, to);
            Undo.CollapseUndoOperations(group);
            Selection.activeGameObject = segment.gameObject;

            RoadProfile profile = segment.Profile;
            float gap = Vector3.Distance(from.Position, to.Position);
            if (profile != null && gap < profile.TotalWidth)
            {
                Debug.LogWarning($"RoadConnectTool: {segment.name} is only {gap:0.#} m long, less than the road's " +
                                 $"{profile.TotalWidth:0.#} m width. Move the junctions further apart.", segment);
            }
        }

        /// <summary>
        /// Deletes every road that is missing the exit at either end (its junction, or just the exit,
        /// was deleted), every lot facing such a road or a road that no longer exists (with its house and
        /// ground), the fences beside those lots, and every building not on a remaining lot.
        /// Undoable. Returns how many roads were removed.
        /// </summary>
        internal static int RemoveBrokenRoads()
        {
            var broken = Object.FindObjectsByType<RoadSegment>(FindObjectsInactive.Include)
                .Where(r => r != null && (r.StartPoint == null || r.EndPoint == null))
                .ToList();

            // Lots facing a broken road, or a road that's already gone (deleted by hand), go too, with
            // their houses and ground (children of the lot). Locked lots included: their road is gone.
            var brokenSet = new HashSet<RoadSegment>(broken);
            List<Lot> lots = Object.FindObjectsByType<Lot>(FindObjectsInactive.Include)
                .Where(l => l != null && (l.Road == null || brokenSet.Contains(l.Road)))
                .ToList();
            var lotNames = new HashSet<string>(lots.Select(l => l.name));
            List<GameObject> fences = FencesTouching(lotNames);

            // Buildings that won't be on a lot afterwards: the ones on the lots going now, plus any
            // already left without one (moved out of their lot, or their lot deleted by hand).
            var lotSet = new HashSet<Lot>(lots);
            List<GameObject> buildings = FindBuildings()
                .Where(b => { Lot lot = b.GetComponentInParent<Lot>(true); return lot == null || lotSet.Contains(lot); })
                .ToList();
            int orphanBuildings = buildings.Count(b => b.GetComponentInParent<Lot>(true) == null);
            foreach (GameObject b in buildings.Where(b => b.GetComponentInParent<Lot>(true) == null))
                Debug.Log($"RoadConnectTool: removed building {b.name}, which wasn't on any lot.", b);

            foreach (RoadSegment road in broken)
            {
                string end = road.StartPoint == null && road.EndPoint == null ? "both ends"
                           : road.StartPoint == null ? "its start" : "its end";
                Debug.Log($"RoadConnectTool: removed {road.name}, whose exit at {end} no longer exists.");
            }

            // Collect everything first, then delete; deleting a parent takes its children along.
            var targets = broken.Select(r => DestroyableRoot(r.gameObject))
                .Concat(lots.Select(l => DestroyableRoot(l.gameObject)))
                .Concat(fences)
                .Concat(buildings)
                .Where(go => go != null)
                .Distinct()
                .ToList();
            foreach (GameObject go in targets)
            {
                if (go != null) Undo.DestroyObjectImmediate(go);
            }

            if (broken.Count + lots.Count + orphanBuildings > 0)
                Debug.LogWarning($"RoadConnectTool: removed {broken.Count} roads left without an exit at both ends, " +
                                 $"{lots.Count} lots along missing roads, {buildings.Count - orphanBuildings} buildings on those lots, " +
                                 $"{orphanBuildings} buildings that weren't on any lot and {fences.Count} fences next to the removed lots. " +
                                 "Run Rebuild Map to lay out lots, fences and the NavMesh again.");
            return broken.Count;
        }

        /// <summary>
        /// Fences next to any of the named lots. Fence Tools names each one "Fence {lot} - {lot}" and
        /// puts it under the "Fences" object.
        /// </summary>
        private static List<GameObject> FencesTouching(HashSet<string> lotNames)
        {
            var result = new List<GameObject>();
            if (lotNames.Count == 0) return result;

            foreach (Transform fence in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include)
                         .Where(t => t != null && t.parent != null && t.parent.parent == null && t.parent.name == "Fences"))
            {
                if (!fence.name.StartsWith("Fence ")) continue;
                string[] ends = fence.name.Substring("Fence ".Length).Split(new[] { " - " }, System.StringSplitOptions.None);
                if (ends.Any(lotNames.Contains)) result.Add(fence.gameObject);
            }
            return result;
        }

        /// <summary>
        /// Every building in the open scenes, as its whole prefab instance: instances of the houses on
        /// a RoadNetwork's Houses list, and any other prefab instance with FloorLevel parts (a roof or
        /// upper floor). Floors built straight into the scene (not prefabs) aren't counted.
        /// </summary>
        private static List<GameObject> FindBuildings()
        {
            var housePrefabs = new HashSet<GameObject>(
                Object.FindObjectsByType<RoadNetwork>(FindObjectsInactive.Include)
                    .Where(n => n != null)
                    .SelectMany(n => n.Houses)
                    .Where(h => h != null && h.prefab != null)
                    .Select(h => h.prefab));

            var result = new HashSet<GameObject>();
            foreach (Transform t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include))
            {
                if (t == null || !PrefabUtility.IsOutermostPrefabInstanceRoot(t.gameObject)) continue;
                GameObject source = PrefabUtility.GetCorrespondingObjectFromOriginalSource(t.gameObject);
                if (housePrefabs.Contains(source) || t.GetComponentInChildren<FloorLevel>(true) != null)
                    result.Add(t.gameObject);
            }
            return result.ToList();
        }

        private static GameObject DestroyableRoot(GameObject go) =>
            PrefabUtility.IsPartOfPrefabInstance(go) ? PrefabUtility.GetOutermostPrefabInstanceRoot(go) : go;

        [MenuItem("Tools/Roads/Connect Selected Exits", true)]
        private static bool ConnectSelectedValidate() => Selection.gameObjects.Length == 2;

        /// <summary>The free exits a selected object stands for: itself if it is an exit, or all of a junction's free exits.</summary>
        private static bool TryGetCandidates(GameObject go, HashSet<ConnectionPoint> used,
            out List<ConnectionPoint> candidates, out string error)
        {
            candidates = new List<ConnectionPoint>();
            error = null;

            if (go.TryGetComponent(out ConnectionPoint exit))
            {
                if (used.Contains(exit))
                {
                    error = $"{Describe(exit)} already has a road.";
                    return false;
                }
                candidates.Add(exit);
                return true;
            }

            RoadJunction junction = go.GetComponentInParent<RoadJunction>();
            if (junction == null)
            {
                error = $"{go.name} is not a junction or a junction exit.";
                return false;
            }

            candidates.AddRange(junction.ConnectionPoints.Where(p => !used.Contains(p)));
            if (candidates.Count == 0)
            {
                error = $"Every exit on {junction.name} already has a road.";
                return false;
            }
            return true;
        }

        /// <summary>
        /// The closest pair whose exits both point toward the other one. Falls back to the closest
        /// pair when no pair faces each other, so the user can still connect awkward layouts.
        /// </summary>
        private static bool TryPickPair(List<ConnectionPoint> a, List<ConnectionPoint> b,
            out ConnectionPoint from, out ConnectionPoint to, out string error)
        {
            from = to = null;
            error = null;
            float bestFacing = float.MaxValue, bestAny = float.MaxValue;
            ConnectionPoint anyFrom = null, anyTo = null;

            foreach (ConnectionPoint p in a)
            {
                foreach (ConnectionPoint q in b)
                {
                    if (p.Junction != null && p.Junction == q.Junction) continue;

                    Vector3 pq = q.Position - p.Position;
                    pq.y = 0f;
                    float d = pq.magnitude;
                    if (d < bestAny) { bestAny = d; anyFrom = p; anyTo = q; }

                    bool facing = d > 0.01f && Vector3.Dot(p.Direction, pq / d) > 0f && Vector3.Dot(q.Direction, -pq / d) > 0f;
                    if (facing && d < bestFacing) { bestFacing = d; from = p; to = q; }
                }
            }

            if (from == null)
            {
                from = anyFrom;
                to = anyTo;
                if (from != null)
                    Debug.LogWarning($"RoadConnectTool: no free exits face each other; connected the closest pair, {Describe(from)} and {Describe(to)}. The road may loop back on itself.");
            }

            if (from == null) error = "Both selections are on the same junction. Pick exits on two different junctions.";
            return from != null;
        }

        private static RoadSegment CreateRoad(ConnectionPoint from, ConnectionPoint to)
        {
            Transform parent = GetOrCreateRoadsParent(from.gameObject.scene);

            var go = new GameObject($"Road {Describe(from)} - {Describe(to)}");
            Undo.RegisterCreatedObjectUndo(go, "Connect road");
            go.transform.SetParent(parent, false);

            var container = go.AddComponent<SplineContainer>();
            if (container.Spline == null) container.AddSpline();
            var segment = go.AddComponent<RoadSegment>();
            segment.Connect(from, to);
            EditorUtility.SetDirty(container);
            EditorUtility.SetDirty(segment);
            return segment;
        }

        private static Transform GetOrCreateRoadsParent(Scene scene) =>
            RoadNetworkEditor.GetOrCreateNetwork(scene).transform;

        private static string Describe(ConnectionPoint p)
        {
            RoadJunction j = p.Junction;
            return j != null ? $"{j.name}/{p.name}" : p.name;
        }
    }
}
