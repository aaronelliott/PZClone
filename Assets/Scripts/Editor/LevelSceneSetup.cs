using System.IO;
using System.Linq;
using Game.Level;
using Game.Player;
using Game.Rendering;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using UnityEngine.ProBuilder;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace Game.EditorTools
{
    /// <summary>
    /// Gets a scene ready for grey boxing.
    ///   Tools > Level > New Level Scene: makes a new empty scene, saves it where you choose, prepares it.
    ///   Tools > Level > Prepare Current Scene: prepares the open scene, adding only what's missing.
    ///
    /// Preparing gives the scene:
    ///   Main Camera   - iso follow (with the rotate inputs) and the wall cutout
    ///   Directional Light, Global Volume
    ///   Level Setup   - spawns characters at their markers when the scene starts
    ///   Environment   - NavMeshSurface and FloorVisibility; Ground Floor with a 10 x 10 ProBuilder plane
    ///   Agents        - spawned characters go here at runtime
    ///   Spawn         - a Player Spawn marker in the middle of the plane
    /// then bakes the NavMesh and saves the scene.
    /// </summary>
    public static class LevelSceneSetup
    {
        private const string InputActionsPath = "Assets/InputSystem_Actions.inputactions";
        private const string VolumeProfileGuid = "10fc4df2da32a41aaa32d77bc913491c"; // Assets/Settings/SampleSceneProfile.asset
        private const string EnvironmentName = "Environment";
        private const string GroundFloorName = "Ground Floor";
        private const string AgentsName = "Agents";
        private const float PlaneSize = 10f;

        [MenuItem("Tools/Level/New Level Scene")]
        private static void NewLevelScene()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                return;
            }

            string path = EditorUtility.SaveFilePanelInProject("New Level Scene", "NewLevel", "unity", "Where to save the new level scene.", "Assets/Scenes");
            if (string.IsNullOrEmpty(path))
            {
                return;
            }

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            EditorSceneManager.SaveScene(scene, path);
            Prepare(scene);
        }

        [MenuItem("Tools/Level/Prepare Current Scene")]
        private static void PrepareCurrentScene()
        {
            Scene scene = SceneManager.GetActiveScene();
            if (string.IsNullOrEmpty(scene.path))
            {
                // The NavMesh is saved next to the scene, so the scene needs a home first.
                string path = EditorUtility.SaveFilePanelInProject("Save Scene", "NewLevel", "unity", "Save the scene before preparing it.", "Assets/Scenes");
                if (string.IsNullOrEmpty(path) || !EditorSceneManager.SaveScene(scene, path))
                {
                    return;
                }
            }
            Prepare(scene);
        }

        private static void Prepare(Scene scene)
        {
            Undo.IncrementCurrentGroup();
            int undoGroup = Undo.GetCurrentGroup();

            Camera cam = EnsureCamera();
            EnsureLight();
            EnsureVolume();
            EnsureRoot<LevelSetup>("Level Setup");

            GameObject env = EnsureRoot(EnvironmentName);
            NavMeshSurface surface = EnsureNavMeshSurface(env);
            Transform groundFloor = EnsureChild(env.transform, GroundFloorName);
            bool madePlane = EnsurePlane(groundFloor);
            EnsureFloorVisibility(env, groundFloor);

            GameObject agents = EnsureRoot(AgentsName);
            int agentsLayer = LayerMask.NameToLayer("Agents");
            if (agentsLayer >= 0)
            {
                agents.layer = agentsLayer;
            }

            if (GameObject.Find("Spawns") == null)
            {
                EnsureRoot(LevelTools.SpawnParentName);
            }
            EnsurePlayerSpawn(madePlane);

            BakeNavMesh(surface, scene);
            Undo.CollapseUndoOperations(undoGroup);
            Undo.SetCurrentGroupName("Prepare Level Scene");

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Selection.activeGameObject = env;
            Debug.Log($"LevelSceneSetup: '{scene.name}' is ready.", cam);
        }

        // ---------- camera, light, volume ----------

        private static Camera EnsureCamera()
        {
            Camera cam = Camera.main;
            if (cam == null)
            {
                GameObject go = new GameObject("Main Camera") { tag = "MainCamera" };
                Undo.RegisterCreatedObjectUndo(go, "Create camera");
                cam = go.AddComponent<Camera>();
                go.AddComponent<AudioListener>();
                cam.fieldOfView = 25f;
                cam.nearClipPlane = 0.3f;
                cam.farClipPlane = 1000f;
                go.transform.SetPositionAndRotation(new Vector3(-15f, 21f, -15f), Quaternion.Euler(45f, 45f, 0f));
            }
            cam.GetUniversalAdditionalCameraData(); // adds URP's camera data if missing

            if (!cam.TryGetComponent(out IsoCameraFollow follow))
            {
                follow = Undo.AddComponent<IsoCameraFollow>(cam.gameObject);
                SerializedObject so = new SerializedObject(follow);
                so.FindProperty("distance").floatValue = 30f;
                so.FindProperty("rotateLeftAction").objectReferenceValue = FindActionReference("RotateCameraLeft");
                so.FindProperty("rotateRightAction").objectReferenceValue = FindActionReference("RotateCameraRight");
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            if (!cam.TryGetComponent(out WallOcclusionCutout cutout))
            {
                cutout = Undo.AddComponent<WallOcclusionCutout>(cam.gameObject);
                SerializedObject so = new SerializedObject(cutout);
                so.FindProperty("gameCamera").objectReferenceValue = cam;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
            return cam;
        }

        private static InputActionReference FindActionReference(string actionName)
        {
            InputActionReference reference = AssetDatabase.LoadAllAssetsAtPath(InputActionsPath)
                .OfType<InputActionReference>()
                .FirstOrDefault(r => r.action != null && r.action.name == actionName && r.action.actionMap?.name == "Player");
            if (reference == null)
            {
                Debug.LogWarning($"LevelSceneSetup: no '{actionName}' action in {InputActionsPath}; assign it on IsoCameraFollow by hand.");
            }
            return reference;
        }

        private static void EnsureLight()
        {
            if (Object.FindObjectsByType<Light>(FindObjectsInactive.Include).Any(l => l.type == LightType.Directional))
            {
                return;
            }

            GameObject go = new GameObject("Directional Light");
            Undo.RegisterCreatedObjectUndo(go, "Create light");
            go.transform.SetPositionAndRotation(new Vector3(0f, 3f, 0f), Quaternion.Euler(50f, -30f, 0f));
            Light light = go.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 2f;
            light.shadows = LightShadows.Soft;
            light.useColorTemperature = true;
            light.colorTemperature = 5000f;
            RenderSettings.sun = light;
        }

        private static void EnsureVolume()
        {
            if (Object.FindObjectsByType<Volume>(FindObjectsInactive.Include).Any(v => v.isGlobal))
            {
                return;
            }

            GameObject go = new GameObject("Global Volume");
            Undo.RegisterCreatedObjectUndo(go, "Create volume");
            Volume volume = go.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.sharedProfile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(AssetDatabase.GUIDToAssetPath(VolumeProfileGuid));
        }

        // ---------- environment ----------

        private static NavMeshSurface EnsureNavMeshSurface(GameObject env)
        {
            if (env.TryGetComponent(out NavMeshSurface surface))
            {
                return surface;
            }

            surface = Undo.AddComponent<NavMeshSurface>(env);
            surface.agentTypeID = 0; // Humanoid
            surface.collectObjects = CollectObjects.All;
            surface.useGeometry = NavMeshCollectGeometry.RenderMeshes;
            // Characters and dynamic obstacles shouldn't be baked into the walkable surface.
            int mask = ~0;
            foreach (string layer in new[] { "Agents", "NavMeshObstacles" })
            {
                int index = LayerMask.NameToLayer(layer);
                if (index >= 0)
                {
                    mask &= ~(1 << index);
                }
            }
            surface.layerMask = mask;
            return surface;
        }

        private static bool EnsurePlane(Transform groundFloor)
        {
            Renderer[] existing = groundFloor.GetComponentsInChildren<Renderer>(true);
            if (existing.Length > 0)
            {
                // Already has geometry; just make sure nothing is left without a material.
                foreach (Renderer r in existing.Where(r => r.sharedMaterial == null))
                {
                    Undo.RecordObject(r, "Assign material");
                    r.sharedMaterial = BuiltinMaterials.defaultMaterial;
                }
                return false;
            }

            ProBuilderMesh pb = ShapeGenerator.GeneratePlane(PivotLocation.Center, PlaneSize, PlaneSize, 0, 0, Axis.Up);
            pb.gameObject.name = "Plane";
            Undo.RegisterCreatedObjectUndo(pb.gameObject, "Create plane");
            Undo.SetTransformParent(pb.transform, groundFloor, "Create plane");
            pb.transform.localPosition = Vector3.zero;
            pb.GetComponent<MeshRenderer>().sharedMaterial = BuiltinMaterials.defaultMaterial; // the generator leaves it empty
            pb.ToMesh();
            pb.Refresh();

            if (!pb.TryGetComponent(out MeshCollider collider))
            {
                collider = pb.gameObject.AddComponent<MeshCollider>();
            }
            collider.sharedMesh = pb.GetComponent<MeshFilter>().sharedMesh;
            return true;
        }

        private static void EnsureFloorVisibility(GameObject env, Transform groundFloor)
        {
            if (env.GetComponent<FloorVisibility>() != null)
            {
                return;
            }

            FloorVisibility fv = Undo.AddComponent<FloorVisibility>(env);
            SerializedObject so = new SerializedObject(fv);
            SerializedProperty floors = so.FindProperty("floors");
            floors.arraySize = 1;
            floors.GetArrayElementAtIndex(0).FindPropertyRelative("root").objectReferenceValue = groundFloor;
            floors.GetArrayElementAtIndex(0).FindPropertyRelative("elevation").floatValue = 0f;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void EnsurePlayerSpawn(bool centreOnPlane)
        {
            if (Object.FindObjectsByType<SpawnMarker>(FindObjectsInactive.Include).Any(m => m.IsPlayer))
            {
                return;
            }

            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(LevelTools.PlayerPrefabPath);
            if (prefab == null)
            {
                Debug.LogWarning($"LevelSceneSetup: no player prefab at {LevelTools.PlayerPrefabPath}; add a Player Spawn by hand.");
                return;
            }

            Vector3 position = Vector3.zero;
            if (!centreOnPlane && Physics.Raycast(Vector3.up * 50f, Vector3.down, out RaycastHit hit, 200f, ~0, QueryTriggerInteraction.Ignore))
            {
                position = hit.point;
            }
            LevelTools.CreateMarker(prefab, true, position, Quaternion.identity);
        }

        // ---------- NavMesh ----------

        // Bakes and saves the NavMesh as <scene folder>/<scene name>/NavMesh-Environment.asset,
        // where Unity's own NavMeshSurface Bake button puts it.
        internal static void BakeNavMesh(NavMeshSurface surface, Scene scene)
        {
            NavMeshData old = surface.navMeshData;
            surface.BuildNavMesh();
            NavMeshData data = surface.navMeshData;
            if (data == null)
            {
                Debug.LogWarning("LevelSceneSetup: the NavMesh bake produced nothing. Is there walkable geometry under Environment?");
                return;
            }

            string folder = Path.Combine(Path.GetDirectoryName(scene.path), scene.name).Replace('\\', '/');
            if (!AssetDatabase.IsValidFolder(folder))
            {
                AssetDatabase.CreateFolder(Path.GetDirectoryName(scene.path).Replace('\\', '/'), scene.name);
            }

            string assetPath = folder + "/NavMesh-" + surface.gameObject.name + ".asset";
            if (old != null && AssetDatabase.GetAssetPath(old) == assetPath)
            {
                AssetDatabase.DeleteAsset(assetPath);
            }
            AssetDatabase.CreateAsset(data, assetPath);
            AssetDatabase.SaveAssets();

            Undo.RecordObject(surface, "Bake NavMesh");
            surface.navMeshData = data;
            Debug.Log($"LevelSceneSetup: NavMesh baked to {assetPath}.", data);
        }

        // ---------- helpers ----------

        private static GameObject EnsureRoot(string name)
        {
            GameObject go = SceneManager.GetActiveScene().GetRootGameObjects().FirstOrDefault(g => g.name == name);
            if (go == null)
            {
                go = new GameObject(name);
                Undo.RegisterCreatedObjectUndo(go, "Create " + name);
            }
            return go;
        }

        private static T EnsureRoot<T>(string name) where T : Component
        {
            T existing = Object.FindAnyObjectByType<T>(FindObjectsInactive.Include);
            if (existing != null)
            {
                return existing;
            }

            GameObject go = EnsureRoot(name);
            return Undo.AddComponent<T>(go);
        }

        private static Transform EnsureChild(Transform parent, string name)
        {
            Transform child = parent.Find(name);
            if (child == null)
            {
                child = new GameObject(name).transform;
                Undo.RegisterCreatedObjectUndo(child.gameObject, "Create " + name);
                Undo.SetTransformParent(child, parent, "Create " + name);
                child.localPosition = Vector3.zero;
            }
            return child;
        }
    }
}
