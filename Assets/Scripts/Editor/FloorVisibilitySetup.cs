using System.Linq;
using Game.Player;
using Game.Rendering;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Game.EditorTools
{
    /// <summary>
    /// Tools > Floors > Set Up Floor Visibility: adds FloorVisibility to the Environment object, lists
    /// its "... Floor" children bottom to top and points it at the player. Each floor's elevation is
    /// taken from the top of its widest renderer (the floor slab); check them in the Inspector.
    /// Safe to run again; undoable; the scene is marked dirty but not saved.
    /// </summary>
    public static class FloorVisibilitySetup
    {
        private const string EnvironmentName = "Environment";

        [MenuItem("Tools/Floors/Set Up Floor Visibility")]
        private static void SetUp()
        {
            GameObject env = GameObject.Find(EnvironmentName);
            if (env == null)
            {
                Debug.LogError($"FloorVisibilitySetup: no '{EnvironmentName}' object in the scene.");
                return;
            }

            var floorRoots = env.transform.Cast<Transform>()
                .Where(t => t.name.ToLowerInvariant().Contains("floor"))
                .Select(t => (root: t, elevation: SlabTop(t)))
                .OrderBy(f => f.elevation)
                .ToList();
            if (floorRoots.Count < 2)
            {
                Debug.LogError("FloorVisibilitySetup: need at least two children of Environment with 'Floor' in the name.");
                return;
            }

            FloorVisibility fv = env.GetComponent<FloorVisibility>();
            if (fv == null)
            {
                fv = Undo.AddComponent<FloorVisibility>(env);
            }

            SerializedObject so = new SerializedObject(fv);
            SerializedProperty list = so.FindProperty("floors");
            list.arraySize = floorRoots.Count;
            for (int i = 0; i < floorRoots.Count; i++)
            {
                SerializedProperty el = list.GetArrayElementAtIndex(i);
                el.FindPropertyRelative("root").objectReferenceValue = floorRoots[i].root;
                el.FindPropertyRelative("elevation").floatValue = floorRoots[i].elevation;
                Debug.Log($"FloorVisibilitySetup: floor {i} = '{floorRoots[i].root.name}', elevation {floorRoots[i].elevation:0.##}.", floorRoots[i].root);
            }

            Transform player = FindPlayer();
            so.FindProperty("player").objectReferenceValue = player;
            so.ApplyModifiedProperties();
            if (player == null)
            {
                Debug.LogWarning("FloorVisibilitySetup: couldn't find the player. Assign FloorVisibility's Player by hand.", fv);
            }

            EditorSceneManager.MarkSceneDirty(env.scene);
            Selection.activeObject = fv;
            Debug.Log("FloorVisibilitySetup: done. Check the elevations, then save the scene.", fv);
        }

        // Top of the renderer with the largest footprint, i.e. the floor slab.
        private static float SlabTop(Transform root)
        {
            Renderer slab = root.GetComponentsInChildren<Renderer>(true)
                .OrderByDescending(r => r.bounds.size.x * r.bounds.size.z)
                .FirstOrDefault();
            return slab != null ? slab.bounds.max.y : root.position.y;
        }

        private static Transform FindPlayer()
        {
            Camera cam = Camera.main;
            IsoCameraFollow follow = cam != null ? cam.GetComponent<IsoCameraFollow>() : null;
            if (follow != null && new SerializedObject(follow).FindProperty("target").objectReferenceValue is Transform t)
            {
                return t;
            }

            PlayerAgentController controller = Object.FindAnyObjectByType<PlayerAgentController>();
            return controller != null ? controller.transform : null;
        }
    }
}
