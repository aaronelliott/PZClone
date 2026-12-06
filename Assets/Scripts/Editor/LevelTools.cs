using System.Linq;
using Game.AI;
using Game.Level;
using Game.Player;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Game.EditorTools
{
    /// <summary>
    /// Level-building helpers for spawn markers.
    ///   GameObject > Level > Player Spawn / Monster Spawn: drop a marker at the Scene view's focus point.
    ///   Tools > Level > Convert Characters To Spawn Markers: replace characters placed in the scene
    ///     with markers at the same spots, and make sure the scene has a LevelSetup.
    /// </summary>
    public static class LevelTools
    {
        private const string MonsterPrefabPath = "Assets/Prefabs/MonsterAgent.prefab";
        internal const string PlayerPrefabPath = "Assets/Prefabs/PlayerAgent.prefab";
        internal const string SpawnParentName = "Spawn";
        private const string OldSpawnParentName = "Spawns"; // what earlier scenes called it
        private const string PlayerTag = "Player";

        [MenuItem("GameObject/Level/Player Spawn", false, 10)]
        private static void CreatePlayerSpawn(MenuCommand cmd) => CreateSpawnAtView(PlayerPrefabPath, true, cmd);

        [MenuItem("GameObject/Level/Monster Spawn", false, 11)]
        private static void CreateMonsterSpawn(MenuCommand cmd) => CreateSpawnAtView(MonsterPrefabPath, false, cmd);

        private static void CreateSpawnAtView(string prefabPath, bool isPlayer, MenuCommand cmd)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (prefab == null)
            {
                Debug.LogError($"LevelTools: no prefab at {prefabPath}.");
                return;
            }

            if (isPlayer && Object.FindObjectsByType<SpawnMarker>(FindObjectsInactive.Include).Any(m => m.IsPlayer))
            {
                Debug.LogWarning("LevelTools: the scene already has a player spawn; only one will be used.");
            }

            SceneView view = SceneView.lastActiveSceneView;
            Vector3 pos = view != null ? view.pivot : Vector3.zero;
            // Drop onto whatever is below the view's focus point.
            if (Physics.Raycast(pos + Vector3.up * 50f, Vector3.down, out RaycastHit hit, 200f, ~0, QueryTriggerInteraction.Ignore))
            {
                pos = hit.point;
            }

            SpawnMarker marker = CreateMarker(prefab, isPlayer, pos, Quaternion.identity);
            if (cmd.context is GameObject parent)
            {
                Undo.SetTransformParent(marker.transform, parent.transform, "Parent spawn marker");
            }
            Selection.activeGameObject = marker.gameObject;
        }

        [MenuItem("Tools/Level/Convert Characters To Spawn Markers")]
        private static void ConvertCharacters()
        {
            GameObject[] characters = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include)
                .Select(t => t.gameObject)
                .Where(go => go.scene.IsValid() && PrefabUtility.IsOutermostPrefabInstanceRoot(go))
                .Where(go => go.GetComponent<PlayerAgentController>() != null || go.GetComponent<MonsterAI>() != null)
                .ToArray();

            if (characters.Length == 0)
            {
                Debug.Log("LevelTools: no player or monster prefab instances in the scene to convert.");
            }

            foreach (GameObject go in characters)
            {
                GameObject prefab = PrefabUtility.GetCorrespondingObjectFromSource(go);
                bool isPlayer = go.GetComponent<PlayerAgentController>() != null;

                if (isPlayer)
                {
                    // Changes made only on the scene copy (equipment offsets, inputs, the OcclusionTarget
                    // child...) would be lost once the player is spawned from the prefab, so save them to it.
                    // The tag lets monsters find a spawned player.
                    Undo.RecordObject(go, "Tag player");
                    go.tag = PlayerTag;
                    PrefabUtility.ApplyPrefabInstance(go, InteractionMode.UserAction);
                    Debug.Log($"LevelTools: applied the scene's changes on '{go.name}' to {AssetDatabase.GetAssetPath(prefab)}.", prefab);
                }

                CreateMarker(prefab, isPlayer, go.transform.position, go.transform.rotation);
                Debug.Log($"LevelTools: replaced '{go.name}' with a spawn marker.");
                Undo.DestroyObjectImmediate(go);
            }

            if (Object.FindAnyObjectByType<LevelSetup>() == null)
            {
                GameObject setup = new GameObject("Level Setup");
                Undo.RegisterCreatedObjectUndo(setup, "Create Level Setup");
                setup.AddComponent<LevelSetup>();
                Debug.Log("LevelTools: added a 'Level Setup' object.", setup);
            }

            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            Debug.Log("LevelTools: done. Save the scene to keep the changes.");
        }

        internal static SpawnMarker CreateMarker(GameObject prefab, bool isPlayer, Vector3 position, Quaternion rotation)
        {
            GameObject parent = GameObject.Find(SpawnParentName) ?? GameObject.Find(OldSpawnParentName);
            if (parent == null)
            {
                parent = new GameObject(SpawnParentName);
                Undo.RegisterCreatedObjectUndo(parent, "Create Spawns");
            }

            GameObject go = new GameObject((isPlayer ? "Player Spawn" : "Spawn - " + prefab.name));
            Undo.RegisterCreatedObjectUndo(go, "Create spawn marker");
            go.transform.SetPositionAndRotation(position, rotation);
            Undo.SetTransformParent(go.transform, parent.transform, "Create spawn marker");

            SpawnMarker marker = go.AddComponent<SpawnMarker>();
            SerializedObject so = new SerializedObject(marker);
            so.FindProperty("prefab").objectReferenceValue = prefab;
            so.FindProperty("isPlayer").boolValue = isPlayer;
            so.ApplyModifiedPropertiesWithoutUndo();
            return marker;
        }
    }
}
