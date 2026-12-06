using System.Collections.Generic;
using Game.AI;
using Game.Items;
using Game.Items.UI;
using Game.Level;
using Game.Player;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

namespace Game.EditorTools
{
    /// <summary>
    /// Tools > Items > Set Up Test Content. Safe to run more than once: anything already there is left alone.
    ///   - Item definitions in Assets/Items: Nails (0.1), Plank (1.0) and Bag of Cement (5.0), each with a
    ///     placeholder cube world prefab.
    ///   - The player prefab (the one with PlayerAgentController) gets its own container (Player, 15.0, soft
    ///     limit, not searchable) and the ContainerMenu.
    ///   - Monster prefabs (those with MonsterAI) get a container with a couple of items, searchable once dead.
    ///   - The open scene gets a Kitchen cabinet and a Box, each with a low capacity and some starting items, and a
    ///     Plank on the ground, next to the player's spawn marker (or the Scene view's centre if there isn't one).
    /// </summary>
    public static class ItemTestContentTool
    {
        private const string ItemsFolder = "Assets/Items";
        private const string PrefabsFolder = "Assets/Items/Prefabs";

        [MenuItem("Tools/Items/Set Up Test Content")]
        private static void SetUp()
        {
            var log = new List<string>();

            EnsureFolder("Assets", "Items");
            EnsureFolder(ItemsFolder, "Prefabs");

            ItemDefinition nails = EnsureItem("Nails", "Nails", "A handful of nails.", 0.1f,
                new Vector3(0.12f, 0.05f, 0.08f), log);
            ItemDefinition plank = EnsureItem("Plank", "Plank", "A length of timber.", 1f,
                new Vector3(0.15f, 0.04f, 1f), log);
            ItemDefinition cement = EnsureItem("BagOfCement", "Bag of Cement", "Heavy.", 5f,
                new Vector3(0.45f, 0.18f, 0.3f), log);

            foreach (GameObject prefab in FindPrefabsWith<PlayerAgentController>())
            {
                SetUpPlayer(prefab, log);
            }
            foreach (GameObject prefab in FindPrefabsWith<MonsterAI>())
            {
                SetUpMonster(prefab, nails, plank, log);
            }

            SetUpScene(nails, plank, cement, log);

            AssetDatabase.SaveAssets();
            string summary = log.Count > 0 ? string.Join("\n", log) : "Everything was already set up.";
            Debug.Log("ItemTestContentTool:\n" + summary);
            EditorUtility.DisplayDialog("Item Test Content", summary, "OK");
        }

        // ---------------------------------------------------------------- items

        private static ItemDefinition EnsureItem(string assetName, string displayName, string description,
            float encumbrance, Vector3 size, List<string> log)
        {
            string path = $"{ItemsFolder}/{assetName}.asset";
            var item = AssetDatabase.LoadAssetAtPath<ItemDefinition>(path);
            if (item == null)
            {
                item = ScriptableObject.CreateInstance<ItemDefinition>();
                AssetDatabase.CreateAsset(item, path);
                var so = new SerializedObject(item);
                so.FindProperty("displayName").stringValue = displayName;
                so.FindProperty("description").stringValue = description;
                so.FindProperty("encumbrance").floatValue = encumbrance;
                so.ApplyModifiedPropertiesWithoutUndo();
                log.Add($"Created item {path}");
            }

            var serialized = new SerializedObject(item);
            SerializedProperty prefabProperty = serialized.FindProperty("worldPrefab");
            if (prefabProperty.objectReferenceValue == null)
            {
                prefabProperty.objectReferenceValue = EnsurePlaceholderPrefab(assetName, size, log);
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }
            return item;
        }

        // A grey box of the given size, resting on its base, with a box collider.
        private static GameObject EnsurePlaceholderPrefab(string assetName, Vector3 size, List<string> log)
        {
            string path = $"{PrefabsFolder}/{assetName}_Ground.prefab";
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (existing != null)
            {
                return existing;
            }

            var root = new GameObject(assetName);
            GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.name = "Model";
            cube.transform.SetParent(root.transform, false);
            cube.transform.localScale = size;
            cube.transform.localPosition = new Vector3(0f, size.y * 0.5f, 0f);

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
            log.Add($"Created placeholder {path}");
            return prefab;
        }

        // ---------------------------------------------------------------- characters

        private static void SetUpPlayer(GameObject prefab, List<string> log)
        {
            string path = AssetDatabase.GetAssetPath(prefab);
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                bool changed = false;
                if (root.GetComponent<ContainerComponent>() == null)
                {
                    var container = root.AddComponent<ContainerComponent>();
                    var so = new SerializedObject(container);
                    so.FindProperty("displayName").stringValue = "Player";
                    so.FindProperty("capacity").floatValue = 15f;
                    so.FindProperty("limit").enumValueIndex = (int)ContainerLimit.Soft;
                    so.FindProperty("searchable").boolValue = false;
                    so.ApplyModifiedPropertiesWithoutUndo();
                    changed = true;
                }
                if (root.GetComponent<ContainerMenu>() == null)
                {
                    root.AddComponent<ContainerMenu>();
                    changed = true;
                }
                if (changed)
                {
                    PrefabUtility.SaveAsPrefabAsset(root, path);
                    log.Add($"Added the player's container and ContainerMenu to {path}");
                }
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static void SetUpMonster(GameObject prefab, ItemDefinition first, ItemDefinition second, List<string> log)
        {
            string path = AssetDatabase.GetAssetPath(prefab);
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                if (root.GetComponent<ContainerComponent>() != null)
                {
                    return;
                }
                var container = root.AddComponent<ContainerComponent>();
                var so = new SerializedObject(container);
                so.FindProperty("displayName").stringValue = "Monster";
                so.FindProperty("capacity").floatValue = 8f;
                so.FindProperty("limit").enumValueIndex = (int)ContainerLimit.Hard;
                so.FindProperty("searchable").boolValue = false; // MonsterAI turns it on when the monster dies
                SetStartingItems(so, (first, 3), (second, 1));
                so.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(root, path);
                log.Add($"Added a container to {path}");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        // ---------------------------------------------------------------- scene

        private static void SetUpScene(ItemDefinition nails, ItemDefinition plank, ItemDefinition cement, List<string> log)
        {
            ContainerComponent[] existing = Object.FindObjectsByType<ContainerComponent>(FindObjectsInactive.Include);
            if (existing.Length > 0)
            {
                log.Add("The open scene already has containers; none added.");
                return;
            }

            Transform anchor = null;
            foreach (SpawnMarker marker in Object.FindObjectsByType<SpawnMarker>(FindObjectsInactive.Exclude))
            {
                if (marker.IsPlayer)
                {
                    anchor = marker.transform;
                    break;
                }
            }

            Vector3 origin;
            Vector3 right;
            Vector3 forward;
            if (anchor != null)
            {
                origin = anchor.position;
                right = anchor.right;
                forward = anchor.forward;
            }
            else
            {
                SceneView sceneView = SceneView.lastActiveSceneView;
                origin = sceneView != null ? sceneView.pivot : Vector3.zero;
                right = Vector3.right;
                forward = Vector3.forward;
            }

            var parent = new GameObject("Test Containers");
            Undo.RegisterCreatedObjectUndo(parent, "Item test content");

            CreateContainer(parent.transform, "Kitchen Cabinet", "Kitchen cabinet", 3f,
                origin + right * 2.5f + forward * 1f, new Vector3(1f, 1.8f, 0.5f), (nails, 5), (plank, 2));
            CreateContainer(parent.transform, "Box", "Box", 6f,
                origin - right * 2.5f + forward * 1f, new Vector3(0.6f, 0.6f, 0.6f), (cement, 1), (nails, 3));

            // A plank lying on the ground, to pick up from the Floor.
            GameObject loose = (GameObject)PrefabUtility.InstantiatePrefab(plank.WorldPrefab, parent.transform);
            loose.name = "Loose Plank";
            loose.transform.position = Grounded(origin + forward * 1.2f);
            var ground = loose.AddComponent<GroundItem>();
            var groundSo = new SerializedObject(ground);
            groundSo.FindProperty("item").objectReferenceValue = plank;
            groundSo.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.MarkSceneDirty(parent.scene);
            Selection.activeGameObject = parent;
            log.Add($"Added a Kitchen cabinet, a Box and a loose Plank to the scene near {(anchor != null ? "the player's spawn" : "the Scene view's centre")}. Save the scene to keep them.");
        }

        private static void CreateContainer(Transform parent, string objectName, string displayName, float capacity,
            Vector3 position, Vector3 size, params (ItemDefinition item, int count)[] contents)
        {
            var go = new GameObject(objectName);
            go.transform.SetParent(parent, false);
            go.transform.position = Grounded(position);

            GameObject body = GameObject.CreatePrimitive(PrimitiveType.Cube);
            body.name = "Model";
            body.transform.SetParent(go.transform, false);
            body.transform.localScale = size;
            body.transform.localPosition = new Vector3(0f, size.y * 0.5f, 0f);

            var obstacle = go.AddComponent<NavMeshObstacle>();
            obstacle.shape = NavMeshObstacleShape.Box;
            obstacle.size = size;
            obstacle.center = new Vector3(0f, size.y * 0.5f, 0f);
            obstacle.carving = true;

            var container = go.AddComponent<ContainerComponent>();
            var so = new SerializedObject(container);
            so.FindProperty("displayName").stringValue = displayName;
            so.FindProperty("capacity").floatValue = capacity;
            so.FindProperty("limit").enumValueIndex = (int)ContainerLimit.Hard;
            so.FindProperty("searchable").boolValue = true;
            so.FindProperty("interactRange").floatValue = 1.2f + Mathf.Max(size.x, size.z) * 0.5f;
            SetStartingItems(so, contents);
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetStartingItems(SerializedObject so, params (ItemDefinition item, int count)[] contents)
        {
            SerializedProperty list = so.FindProperty("startingItems");
            list.arraySize = contents.Length;
            for (int i = 0; i < contents.Length; i++)
            {
                SerializedProperty entry = list.GetArrayElementAtIndex(i);
                entry.FindPropertyRelative("item").objectReferenceValue = contents[i].item;
                entry.FindPropertyRelative("count").intValue = contents[i].count;
            }
        }

        // On the NavMesh if there is one nearby, else where it is.
        private static Vector3 Grounded(Vector3 position)
        {
            return NavMesh.SamplePosition(position, out NavMeshHit hit, 2f, NavMesh.AllAreas) ? hit.position : position;
        }

        // ---------------------------------------------------------------- helpers

        private static IEnumerable<GameObject> FindPrefabsWith<T>() where T : Component
        {
            foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets" }))
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
                if (prefab != null && prefab.GetComponent<T>() != null)
                {
                    yield return prefab;
                }
            }
        }

        private static void EnsureFolder(string parent, string folder)
        {
            if (!AssetDatabase.IsValidFolder($"{parent}/{folder}"))
            {
                AssetDatabase.CreateFolder(parent, folder);
            }
        }
    }
}
