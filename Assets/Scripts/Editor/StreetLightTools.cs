using System.Collections.Generic;
using Game.Roads;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Game.EditorTools
{
    /// <summary>
    /// Tools > Roads > Place Street Lights (Rebuild Map does this too): puts the RoadNetwork's street
    /// light prefab along one side of every road, Street Light Distance apart. The lights stand on the
    /// sidewalk, Street Light Inset back from the curb, turned so the prefab's +Z faces the road.
    /// The leftover length is split between both ends, so the lights sit evenly between junctions; a
    /// road shorter than the distance gets one light in the middle.
    /// Each road's lights go under a "Street Lights" child of the road, so they go when the road does;
    /// placing again replaces them. Undoes in one step.
    /// </summary>
    public static class StreetLightTools
    {
        internal const string LightsChildName = "Street Lights";
        private const float SampleStep = 0.5f; // metres between points when measuring along a road

        [MenuItem("Tools/Roads/Place Street Lights")]
        private static void PlaceMenu()
        {
            Scene scene = SceneManager.GetActiveScene();
            RoadNetwork network = RoadNetworkEditor.GetOrCreateNetwork(scene);
            Undo.IncrementCurrentGroup();
            Undo.SetCurrentGroupName("Place Street Lights");
            int group = Undo.GetCurrentGroup();
            string summary = PlaceNow(network);
            Undo.CollapseUndoOperations(group);
            EditorSceneManager.MarkSceneDirty(scene);
            Debug.Log($"StreetLightTools: {summary}", network);
            SceneView.RepaintAll();
        }

        /// <summary>
        /// Replaces the street lights on every road (no dialog, no undo group of its own).
        /// Returns a one-line summary.
        /// </summary>
        internal static string PlaceNow(RoadNetwork network)
        {
            RoadSegment[] roads = network.Roads;
            foreach (RoadSegment road in roads)
            {
                Transform old = road.transform.Find(LightsChildName);
                if (old != null) Undo.DestroyObjectImmediate(old.gameObject);
            }

            GameObject prefab = network.StreetLightPrefab;
            if (prefab == null) return "no street lights: Street Light Prefab is empty on the Level Setup.";

            int placed = 0, skipped = 0;
            float sideSign = network.StreetLightSide == RoadNetwork.Side.Right ? 1f : -1f;
            foreach (RoadSegment road in roads)
            {
                RoadProfile profile = road.Profile;
                List<Vector3> points = SampleRoad(road, out List<float> distances);
                if (profile == null || points.Count < 2) { skipped++; continue; }

                float length = distances[distances.Count - 1];
                float spacing = network.StreetLightDistance;
                int count = Mathf.Max(1, Mathf.FloorToInt(length / spacing));
                float first = (length - (count - 1) * spacing) * 0.5f;
                if (count == 1) first = length * 0.5f;

                // From the road's centre line to the light: past the asphalt and curb, onto the sidewalk.
                float sidewalkStart = profile.RoadWidth * 0.5f + profile.CurbWidth;
                float offset = sidewalkStart + Mathf.Min(network.StreetLightInset, profile.SidewalkWidth);

                var parent = new GameObject(LightsChildName);
                Undo.RegisterCreatedObjectUndo(parent, "Place Street Lights");
                parent.transform.SetParent(road.transform, false);

                for (int i = 0; i < count; i++)
                {
                    PointAt(points, distances, first + i * spacing, out Vector3 centre, out Vector3 forward);
                    Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;
                    Vector3 outward = right * sideSign;

                    var light = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent.transform);
                    Undo.RegisterCreatedObjectUndo(light, "Place Street Lights");
                    light.transform.SetPositionAndRotation(
                        centre + outward * offset + Vector3.up * profile.CurbHeight,
                        Quaternion.LookRotation(-outward, Vector3.up) * prefab.transform.localRotation);
                    light.name = $"{prefab.name} {i + 1:00}";
                    placed++;
                }
            }

            return $"placed {placed} street lights of {prefab.name} along {roads.Length - skipped} roads, " +
                   $"{network.StreetLightDistance:0.#} m apart on the {network.StreetLightSide.ToString().ToLower()} side" +
                   (skipped > 0 ? $"; skipped {skipped} roads without a profile or a shape" : "") + ".";
        }

        /// <summary>World points along the road's centre line, about SampleStep apart, with the distance to each.</summary>
        private static List<Vector3> SampleRoad(RoadSegment road, out List<float> distances)
        {
            var points = new List<Vector3>();
            distances = new List<float>();
            if (road.Container == null || road.Spline == null || road.Spline.Count < 2) return points;

            float approx = road.Container.CalculateLength();
            int steps = Mathf.Clamp(Mathf.CeilToInt(approx / SampleStep), 8, 4000);
            float total = 0f;
            for (int i = 0; i <= steps; i++)
            {
                Vector3 p = road.Container.EvaluatePosition(i / (float)steps);
                if (i > 0) total += Vector3.Distance(points[points.Count - 1], p);
                points.Add(p);
                distances.Add(total);
            }
            return points;
        }

        /// <summary>The point at a distance along the sampled line, and the flat direction of travel there.</summary>
        private static void PointAt(List<Vector3> points, List<float> distances, float distance,
            out Vector3 position, out Vector3 forward)
        {
            int i = 1;
            while (i < distances.Count - 1 && distances[i] < distance) i++;
            float span = distances[i] - distances[i - 1];
            float t = span > 1e-5f ? Mathf.Clamp01((distance - distances[i - 1]) / span) : 0f;
            position = Vector3.Lerp(points[i - 1], points[i], t);

            forward = points[i] - points[i - 1];
            forward.y = 0f;
            forward = forward.sqrMagnitude > 1e-8f ? forward.normalized : Vector3.forward;
        }
    }
}
