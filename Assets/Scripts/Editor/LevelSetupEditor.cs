using System.Collections.Generic;
using System.Linq;
using Game.Level;
using Game.Roads;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Game.EditorTools
{
    /// <summary>
    /// Level Setup Inspector: under the settings, checks the lot width and length against the houses
    /// on the Houses list. Warns when no house fits a lot of that size, and lists any
    /// house that doesn't fit (it won't be placed). A house fits when, turned by its Yaw, it is no
    /// wider than the lot and its depth plus the front yard is no more than the lot's
    /// length (the same rule Place Houses On Lots uses).
    /// </summary>
    [CustomEditor(typeof(LevelSetup))]
    public class LevelSetupEditor : Editor
    {
        // Measured house sizes (width along the street, depth back from it), per prefab and yaw.
        private static readonly Dictionary<(GameObject, float), Vector2?> Sizes = new Dictionary<(GameObject, float), Vector2?>();

        [InitializeOnLoadMethod]
        private static void ClearCacheOnAssetChange() => EditorApplication.projectChanged += Sizes.Clear;

        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();

            var setup = (LevelSetup)target;
            List<RoadNetwork.HouseOption> houses = setup.Houses.Where(h => h != null && h.prefab != null).ToList();
            if (houses.Count == 0) return;

            float width = setup.LotWidth, length = setup.LotLength, yard = setup.FrontYard;
            var tooBig = new List<string>();
            float needWidth = float.MaxValue, needLength = float.MaxValue;
            int fits = 0, measured = 0;
            foreach (RoadNetwork.HouseOption house in houses)
            {
                Vector2? size = Measure(house);
                if (size == null) continue;
                measured++;

                Vector2 s = size.Value;
                needWidth = Mathf.Min(needWidth, s.x);
                needLength = Mathf.Min(needLength, s.y + yard);
                if (s.x <= width + 0.01f && s.y + yard <= length + 0.01f) fits++;
                else tooBig.Add($"{house.prefab.name} needs {s.x:0.#} x {s.y + yard:0.#} m");
            }
            if (measured == 0) return;

            EditorGUILayout.Space();
            if (fits == 0)
            {
                EditorGUILayout.HelpBox(
                    $"No house fits a {width:0.#} x {length:0.#} m lot, so no houses will be placed.\n" +
                    $"The smallest any house needs is {needWidth:0.#} m wide and {needLength:0.#} m long " +
                    $"(including the {yard:0.#} m front yard).\n" + string.Join("\n", tooBig),
                    MessageType.Warning);
            }
            else if (tooBig.Count > 0)
            {
                EditorGUILayout.HelpBox(
                    $"{tooBig.Count} of {measured} houses don't fit a {width:0.#} x {length:0.#} m lot and won't be placed:\n" +
                    string.Join("\n", tooBig), MessageType.Info);
            }
            else
            {
                EditorGUILayout.HelpBox($"All {measured} houses fit a {width:0.#} x {length:0.#} m lot.", MessageType.None);
            }
        }

        /// <summary>
        /// The house's footprint as placed on a lot: x = width along the street, y = depth back from it.
        /// Null if it has no renderers.
        /// </summary>
        private static Vector2? Measure(RoadNetwork.HouseOption house)
        {
            var key = (house.prefab, house.yaw);
            if (Sizes.TryGetValue(key, out Vector2? cached)) return cached;

            Vector2? result = null;
            // Measured in a hidden preview scene, so the open scene isn't touched or marked changed.
            Scene preview = EditorSceneManager.NewPreviewScene();
            try
            {
                var probe = (GameObject)PrefabUtility.InstantiatePrefab(house.prefab, preview);
                // Turned as Place Houses On Lots turns it, on a lot at the origin facing +Z.
                probe.transform.SetPositionAndRotation(Vector3.zero,
                    Quaternion.Euler(0f, house.yaw, 0f) * house.prefab.transform.localRotation);
                Renderer[] renderers = probe.GetComponentsInChildren<Renderer>();
                if (renderers.Length > 0)
                {
                    Bounds b = renderers[0].bounds;
                    foreach (Renderer r in renderers) b.Encapsulate(r.bounds);
                    result = new Vector2(b.size.x, b.size.z);
                }
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(preview);
            }

            Sizes[key] = result;
            return result;
        }
    }
}
