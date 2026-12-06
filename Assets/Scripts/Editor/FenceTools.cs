using System.Collections.Generic;
using System.Linq;
using Game.Roads;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Game.EditorTools
{
    /// <summary>
    /// Fences between neighbouring lots, using the Fence settings on the Level Setup.
    ///   Tools > Roads > Place Fences Between Lots: removes every fence and puts up a fresh set
    ///   (Generate Lots and Rebuild Map do this too).
    /// Two lots are neighbours when a side or back edge of one faces a side or back edge of the other
    /// (roughly parallel, at most FenceMaxGap apart, overlapping along their length). Street edges never
    /// get a fence. Each pair of neighbours gets exactly one fence, down the middle of the gap between
    /// them along the length the two edges share. A fence is a row of FencePrefab segments, squeezed
    /// or stretched slightly so a whole number of them fills the run.
    /// Fences go under a "Fences" object at the top of the scene, one child per pair of lots.
    /// </summary>
    public static class FenceTools
    {
        private const string FencesParentName = "Fences";
        private const float MaxAngle = 20f;       // facing edges may be this far from parallel (curves fan lots out)
        private const float MaxOverlapInto = 0.5f; // edges may cross by this much (touching lots)
        private const float MinRun = 1f;          // shorter shared lengths get no fence

        private struct Edge
        {
            public Vector3 a, b;     // world-space ends
            public Vector3 normal;   // outward, horizontal, unit
        }

        private struct Run
        {
            public Vector3 start, end;
            public float length;
        }

        [MenuItem("Tools/Roads/Place Fences Between Lots")]
        private static void PlaceFences()
        {
            Scene scene = SceneManager.GetActiveScene();
            RoadNetwork network = RoadNetworkEditor.GetOrCreateNetwork(scene);
            if (network.FencePrefab == null)
            {
                Selection.activeGameObject = network.Settings.gameObject;
                EditorUtility.DisplayDialog("Place Fences Between Lots",
                    "Set Fence Prefab on the Level Setup (selected), then try again.", "OK");
                return;
            }

            Undo.IncrementCurrentGroup();
            Undo.SetCurrentGroupName("Place Fences");
            int group = Undo.GetCurrentGroup();
            string summary = PlaceFencesNow(network, scene);
            Undo.CollapseUndoOperations(group);

            Debug.Log($"FenceTools: {summary}");
            SceneView.RepaintAll();
        }

        /// <summary>
        /// Removes every fence and fences every pair of neighbouring lots (no dialog, no undo group of
        /// its own). Returns a one-line summary.
        /// </summary>
        internal static string PlaceFencesNow(RoadNetwork network, Scene scene)
        {
            GameObject existing = scene.GetRootGameObjects().FirstOrDefault(g => g.name == FencesParentName);
            if (existing != null)
            {
                for (int i = existing.transform.childCount - 1; i >= 0; i--)
                    Undo.DestroyObjectImmediate(existing.transform.GetChild(i).gameObject);
            }

            GameObject prefab = network.FencePrefab;
            if (prefab == null) return "no fences: Fence Prefab is empty on the Level Setup.";
            if (!MeasurePrefab(prefab, out Vector3 min, out Vector3 max))
                return $"no fences: {prefab.name} has no renderers to measure.";

            // The prefab's longer horizontal axis is the one the fence runs along.
            bool alongX = max.x - min.x >= max.z - min.z;
            float modelLength = alongX ? max.x - min.x : max.z - min.z;
            float segment = network.FenceSegmentLength;

            Lot[] lots = network.Lots.OrderBy(l => l.name).ToArray();
            Edge[][] edges = lots.Select(EdgesOf).ToArray();
            float maxGap = network.FenceMaxGap;

            Transform parent = null;
            int fences = 0, segments = 0;
            for (int i = 0; i < lots.Length; i++)
            {
                for (int j = i + 1; j < lots.Length; j++)
                {
                    if (!BestRun(edges[i], edges[j], maxGap, out Run run)) continue;

                    if (parent == null) parent = GetOrCreateRoot(scene, FencesParentName);
                    var fence = new GameObject($"Fence {lots[i].name} - {lots[j].name}");
                    Undo.RegisterCreatedObjectUndo(fence, "Place Fences");
                    fence.transform.SetParent(parent, false);

                    segments += BuildRun(fence.transform, prefab, run, segment, modelLength, alongX, min, max);
                    fences++;
                }
            }

            return $"{fences} fences between neighbouring lots ({segments} segments of {prefab.name}).";
        }

        /// <summary>The lot's side and back edges (not the street edge), with outward normals.</summary>
        private static Edge[] EdgesOf(Lot lot)
        {
            Transform t = lot.transform;
            float w = lot.Width * 0.5f, d = lot.Depth;
            Vector3 fl = t.TransformPoint(-w, 0f, 0f), fr = t.TransformPoint(w, 0f, 0f);
            Vector3 bl = t.TransformPoint(-w, 0f, -d), br = t.TransformPoint(w, 0f, -d);
            Vector3 right = Flat(t.right), back = Flat(-t.forward);
            return new[]
            {
                new Edge { a = fl, b = bl, normal = -right },
                new Edge { a = fr, b = br, normal = right },
                new Edge { a = bl, b = br, normal = back },
            };
        }

        /// <summary>The longest stretch where an edge of one lot faces an edge of the other.</summary>
        private static bool BestRun(Edge[] first, Edge[] second, float maxGap, out Run best)
        {
            best = default;
            bool found = false;
            float cosLimit = Mathf.Cos(MaxAngle * Mathf.Deg2Rad);
            foreach (Edge e in first)
            {
                foreach (Edge f in second)
                {
                    if (Vector3.Dot(e.normal, f.normal) > -cosLimit) continue; // not facing each other

                    Vector3 dir = Flat(e.b - e.a);
                    float length = Vector3.Dot(Flat3(e.b - e.a), dir);
                    float t0 = Vector3.Dot(Flat3(f.a - e.a), dir), t1 = Vector3.Dot(Flat3(f.b - e.a), dir);
                    float from = Mathf.Max(0f, Mathf.Min(t0, t1)), to = Mathf.Min(length, Mathf.Max(t0, t1));
                    if (to - from < MinRun) continue;

                    Vector3 p0 = e.a + (e.b - e.a) * (from / length);
                    Vector3 p1 = e.a + (e.b - e.a) * (to / length);
                    // Gap from e out to f's line at each end of the shared stretch.
                    float g0 = GapTo(p0, e.normal, f), g1 = GapTo(p1, e.normal, f);
                    if (Mathf.Min(g0, g1) < -MaxOverlapInto || Mathf.Min(g0, g1) > maxGap) continue;

                    Vector3 q0 = p0 + e.normal * (g0 * 0.5f), q1 = p1 + e.normal * (g1 * 0.5f);
                    // Height: halfway between the two lots' edges.
                    q0.y = (p0.y + PointOn(f, q0).y) * 0.5f;
                    q1.y = (p1.y + PointOn(f, q1).y) * 0.5f;
                    float runLength = Vector3.Distance(q0, q1);
                    if (found && runLength <= best.length) continue;
                    best = new Run { start = q0, end = q1, length = runLength };
                    found = true;
                }
            }
            return found;
        }

        /// <summary>Distance from p, along normal, to the line through edge f (negative: behind p).</summary>
        private static float GapTo(Vector3 p, Vector3 normal, Edge f)
        {
            float denom = Vector3.Dot(normal, -f.normal);
            if (denom < 1e-4f) return float.MaxValue;
            return Vector3.Dot(Flat3(f.a - p), -f.normal) / denom;
        }

        /// <summary>The point on edge f's line nearest p, horizontally.</summary>
        private static Vector3 PointOn(Edge f, Vector3 p)
        {
            Vector3 dir = Flat(f.b - f.a);
            float len = Vector3.Dot(Flat3(f.b - f.a), dir);
            float t = len > 1e-4f ? Mathf.Clamp01(Vector3.Dot(Flat3(p - f.a), dir) / len) : 0f;
            return f.a + (f.b - f.a) * t;
        }

        /// <summary>Lays prefab segments end to end from run.start to run.end. Returns how many.</summary>
        private static int BuildRun(Transform parent, GameObject prefab, Run run, float segment,
                                    float modelLength, bool alongX, Vector3 min, Vector3 max)
        {
            int count = Mathf.Max(1, Mathf.RoundToInt(run.length / segment));
            float each = run.length / count;
            float scale = each / modelLength; // stretch along the run only

            Vector3 dir = Flat(run.end - run.start);
            // Turn the prefab's length axis onto the run direction.
            Quaternion rotation = Quaternion.LookRotation(dir, Vector3.up) *
                                  (alongX ? Quaternion.Euler(0f, -90f, 0f) : Quaternion.identity);

            Vector3 baseScale = prefab.transform.localScale;
            Vector3 localScale = alongX
                ? new Vector3(baseScale.x * scale, baseScale.y, baseScale.z)
                : new Vector3(baseScale.x, baseScale.y, baseScale.z * scale);
            // Measured bounds are in the prefab's own space at its own scale; scale them the same way.
            Vector3 stretch = alongX ? new Vector3(scale, 1f, 1f) : new Vector3(1f, 1f, scale);
            Vector3 sMin = Vector3.Scale(min, stretch), sMax = Vector3.Scale(max, stretch);
            // The model point that should sit on the run: start of its length, middle of its thickness, its base.
            Vector3 anchor = alongX
                ? new Vector3(sMin.x, sMin.y, (sMin.z + sMax.z) * 0.5f)
                : new Vector3((sMin.x + sMax.x) * 0.5f, sMin.y, sMin.z);

            for (int k = 0; k < count; k++)
            {
                Vector3 start = Vector3.Lerp(run.start, run.end, (float)k / count);
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
                Undo.RegisterCreatedObjectUndo(go, "Place Fences");
                go.name = $"{prefab.name} {k + 1:00}";
                Transform t = go.transform;
                t.localScale = localScale;
                t.rotation = rotation * prefab.transform.localRotation;
                t.position = start - rotation * anchor;
            }
            return count;
        }

        /// <summary>Box around the prefab's renderers with the prefab at the origin (its own rotation and scale).</summary>
        private static bool MeasurePrefab(GameObject prefab, out Vector3 min, out Vector3 max)
        {
            min = Vector3.positiveInfinity;
            max = Vector3.negativeInfinity;
            var probe = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            try
            {
                probe.transform.position = Vector3.zero; // keep the prefab's own rotation and scale
                Renderer[] renderers = probe.GetComponentsInChildren<Renderer>();
                if (renderers.Length == 0) return false;
                foreach (Renderer r in renderers)
                {
                    min = Vector3.Min(min, r.bounds.min);
                    max = Vector3.Max(max, r.bounds.max);
                }
                return true;
            }
            finally
            {
                Object.DestroyImmediate(probe);
            }
        }

        private static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v.sqrMagnitude > 1e-8f ? v.normalized : Vector3.forward;
        }

        private static Vector3 Flat3(Vector3 v)
        {
            v.y = 0f;
            return v;
        }

        private static Transform GetOrCreateRoot(Scene scene, string name)
        {
            GameObject root = scene.GetRootGameObjects().FirstOrDefault(g => g.name == name);
            if (root == null)
            {
                root = new GameObject(name);
                Undo.RegisterCreatedObjectUndo(root, $"Create {name}");
                SceneManager.MoveGameObjectToScene(root, scene);
            }
            return root.transform;
        }
    }
}
