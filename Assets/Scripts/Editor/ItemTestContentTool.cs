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
    ///   - Weapons: hand-model and ground prefabs for the Baseball bat and Shotgun definitions, built from the FBX
    ///     files in Assets/Imported Models (only filled in where a definition has none). The bat goes on the ground
    ///     next to the player's spawn and the shotgun into the Box's starting items.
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

            WeaponDefinition bat = EnsureWeapon("BaseballBat", "Baseball bat", "Assets/Imported Models/baseball_bat.fbx",
                Quaternion.identity, Vector3.one, log);
            WeaponDefinition shotgun = EnsureWeapon("Shotgun", "Shotgun", "Assets/Imported Models/shotgun.fbx",
                new Quaternion(-0.0000000858979f, -0.458725f, -1.4738207e-14f, 0.88857824f), Vector3.one * 1.55f, log);

            SetUpScene(nails, plank, cement, log);
            SetUpWeaponsInScene(bat, shotgun, log);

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

        // ---------------------------------------------------------------- weapons

        // The weapon definition (a bare one, with a warning, if it is missing) with its hand model and ground prefab
        // filled in from the FBX where empty. modelRotation and modelScale place the FBX inside the hand model, the
        // way it sat in the player prefab before weapons became items.
        private static WeaponDefinition EnsureWeapon(string assetName, string displayName, string modelPath,
            Quaternion modelRotation, Vector3 modelScale, List<string> log)
        {
            string path = $"{ItemsFolder}/{assetName}.asset";
            var weapon = AssetDatabase.LoadAssetAtPath<WeaponDefinition>(path);
            if (weapon == null)
            {
                weapon = ScriptableObject.CreateInstance<WeaponDefinition>();
                AssetDatabase.CreateAsset(weapon, path);
                var so = new SerializedObject(weapon);
                so.FindProperty("displayName").stringValue = displayName;
                so.ApplyModifiedPropertiesWithoutUndo();
                Debug.LogWarning($"ItemTestContentTool: {path} was missing; created a bare one. Fill in its stance, " +
                                 "moves and attachment before using it.", weapon);
                log.Add($"Created a bare weapon {path} (needs its stance, moves and attachment)");
            }

            var model = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
            if (model == null)
            {
                log.Add($"No model at {modelPath}; {displayName} has no prefabs.");
                return weapon;
            }

            var serialized = new SerializedObject(weapon);
            SerializedProperty hand = serialized.FindProperty("handModel");
            if (hand.objectReferenceValue == null)
            {
                hand.objectReferenceValue = EnsureHandModel(assetName, model, modelRotation, modelScale, log);
            }
            SerializedProperty world = serialized.FindProperty("worldPrefab");
            if (world.objectReferenceValue == null)
            {
                world.objectReferenceValue = EnsureWeaponGroundPrefab(assetName, model, modelRotation, modelScale, log);
            }
            serialized.ApplyModifiedPropertiesWithoutUndo();
            return weapon;
        }

        // An empty root (what PlayerEquipment attaches) holding the FBX.
        private static GameObject EnsureHandModel(string assetName, GameObject model, Quaternion rotation, Vector3 scale,
            List<string> log)
        {
            string path = $"{PrefabsFolder}/{assetName}_Hand.prefab";
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (existing != null)
            {
                return existing;
            }

            var root = new GameObject(assetName);
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(model, root.transform);
            instance.transform.localPosition = Vector3.zero;
            instance.transform.localRotation = rotation;
            instance.transform.localScale = scale;

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
            log.Add($"Created hand model {path}");
            return prefab;
        }

        // The FBX lying flat (longest side horizontal), resting on y = 0 and centred, with a box collider around it.
        private static GameObject EnsureWeaponGroundPrefab(string assetName, GameObject model, Quaternion rotation,
            Vector3 scale, List<string> log)
        {
            string path = $"{PrefabsFolder}/{assetName}_Ground.prefab";
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (existing != null)
            {
                return existing;
            }

            var root = new GameObject(assetName);
            var pivot = new GameObject("Model");
            pivot.transform.SetParent(root.transform, false);
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(model, pivot.transform);
            instance.transform.localPosition = Vector3.zero;
            instance.transform.localRotation = rotation;
            instance.transform.localScale = scale;

            Bounds bounds = RendererBounds(root);
            if (bounds.size.y > bounds.size.x && bounds.size.y > bounds.size.z)
            {
                pivot.transform.localRotation = Quaternion.Euler(90f, 0f, 0f) * pivot.transform.localRotation;
                bounds = RendererBounds(root);
            }
            pivot.transform.localPosition -= new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
            bounds = RendererBounds(root);

            var collider = root.AddComponent<BoxCollider>();
            collider.center = bounds.center;
            collider.size = bounds.size;

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
            log.Add($"Created ground prefab {path}");
            return prefab;
        }

        // World bounds of every renderer under root (root sits at the origin, so these are its local bounds too).
        private static Bounds RendererBounds(GameObject root)
        {
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0)
            {
                return new Bounds(root.transform.position, Vector3.one * 0.1f);
            }
            Bounds bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++)
            {
                bounds.Encapsulate(renderers[i].bounds);
            }
            return bounds;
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

            bool atSpawn = GetSceneAnchor(out Vector3 origin, out Vector3 right, out Vector3 forward);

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
            log.Add($"Added a Kitchen cabinet, a Box and a loose Plank to the scene near {(atSpawn ? "the player's spawn" : "the Scene view's centre")}. Save the scene to keep them.");
        }

        // The bat on the ground beside the spawn and the shotgun in the Box. Each is skipped if already there.
        private static void SetUpWeaponsInScene(WeaponDefinition bat, WeaponDefinition shotgun, List<string> log)
        {
            if (bat != null && bat.WorldPrefab != null && !SceneHasGroundItem(bat))
            {
                bool atSpawn = GetSceneAnchor(out Vector3 origin, out Vector3 right, out Vector3 forward);
                var loose = (GameObject)PrefabUtility.InstantiatePrefab(bat.WorldPrefab);
                loose.name = "Loose Baseball Bat";
                loose.transform.position = Grounded(origin + forward * 1.2f + right * 1f);
                loose.transform.rotation = Quaternion.LookRotation(right, Vector3.up);
                var ground = loose.AddComponent<GroundItem>();
                var groundSo = new SerializedObject(ground);
                groundSo.FindProperty("item").objectReferenceValue = bat;
                groundSo.ApplyModifiedPropertiesWithoutUndo();
                Undo.RegisterCreatedObjectUndo(loose, "Item test content");
                EditorSceneManager.MarkSceneDirty(loose.scene);
                log.Add($"Put a Baseball bat on the ground near {(atSpawn ? "the player's spawn" : "the Scene view's centre")}. Save the scene to keep it.");
            }

            if (shotgun == null)
            {
                return;
            }
            ContainerComponent box = null;
            foreach (ContainerComponent container in Object.FindObjectsByType<ContainerComponent>(FindObjectsInactive.Include))
            {
                if (container.gameObject.scene.IsValid() && container.DisplayName == "Box")
                {
                    box = container;
                    break;
                }
            }
            if (box == null)
            {
                log.Add("No container called Box in the open scene; the Shotgun wasn't placed.");
                return;
            }

            var so = new SerializedObject(box);
            SerializedProperty list = so.FindProperty("startingItems");
            for (int i = 0; i < list.arraySize; i++)
            {
                if (list.GetArrayElementAtIndex(i).FindPropertyRelative("item").objectReferenceValue == shotgun)
                {
                    return;
                }
            }
            list.arraySize++;
            SerializedProperty entry = list.GetArrayElementAtIndex(list.arraySize - 1);
            entry.FindPropertyRelative("item").objectReferenceValue = shotgun;
            entry.FindPropertyRelative("count").intValue = 1;
            so.ApplyModifiedProperties();
            EditorSceneManager.MarkSceneDirty(box.gameObject.scene);
            log.Add($"Added a Shotgun to {box.name}'s starting items. Save the scene to keep it.");
        }

        private static bool SceneHasGroundItem(ItemDefinition definition)
        {
            foreach (GroundItem ground in Object.FindObjectsByType<GroundItem>(FindObjectsInactive.Include))
            {
                if (new SerializedObject(ground).FindProperty("item").objectReferenceValue == definition)
                {
                    return true;
                }
            }
            return false;
        }

        // The player's spawn marker if there is one (returns true), else the Scene view's centre.
        private static bool GetSceneAnchor(out Vector3 origin, out Vector3 right, out Vector3 forward)
        {
            foreach (SpawnMarker marker in Object.FindObjectsByType<SpawnMarker>(FindObjectsInactive.Exclude))
            {
                if (marker.IsPlayer)
                {
                    origin = marker.transform.position;
                    right = marker.transform.right;
                    forward = marker.transform.forward;
                    return true;
                }
            }
            SceneView sceneView = SceneView.lastActiveSceneView;
            origin = sceneView != null ? sceneView.pivot : Vector3.zero;
            right = Vector3.right;
            forward = Vector3.forward;
            return false;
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
