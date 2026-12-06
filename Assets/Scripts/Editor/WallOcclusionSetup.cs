using System.Linq;
using Game.Player;
using Game.Rendering;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Game.EditorTools
{
    /// <summary>
    /// One-click scene wiring for the wall cutout: Tools > Wall Occlusion > Set Up Scene.
    /// Creates Assets/Materials/Wall.mat from the WallCutout shader graph, puts it on the wall
    /// renderers, adds WallOcclusionCutout to the main camera and gives it a chest-height target
    /// under the player. Safe to run again; everything is undoable. The scene is marked dirty
    /// but not saved.
    /// </summary>
    public static class WallOcclusionSetup
    {
        private const string ShaderPath = "Assets/Shaders/WallCutout.shadergraph";
        private const string MaterialPath = "Assets/Materials/Wall.mat";
        private const string TargetName = "OcclusionTarget";
        private const float ChestHeight = 1.1f;

        // Objects whose own renderer gets the Wall material. Children (e.g. the door) are left alone.
        private static readonly string[] WallObjectNames = { "Wall", "Arch" };

        private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        [MenuItem("Tools/Wall Occlusion/Set Up Scene")]
        private static void SetUpScene()
        {
            Shader shader = AssetDatabase.LoadAssetAtPath<Shader>(ShaderPath);
            if (shader == null)
            {
                Debug.LogError($"WallOcclusionSetup: no shader at {ShaderPath}. Has the shader graph imported without errors?");
                return;
            }

            Renderer[] walls = Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include)
                .Where(r => WallObjectNames.Contains(r.gameObject.name) && r.gameObject.scene.IsValid())
                .ToArray();

            Material wallMat = GetOrCreateMaterial(shader, walls.Length > 0 ? walls[0].sharedMaterial : null);

            foreach (Renderer r in walls)
            {
                Undo.RecordObject(r, "Assign Wall material");
                r.sharedMaterials = Enumerable.Repeat(wallMat, Mathf.Max(1, r.sharedMaterials.Length)).ToArray();
                Debug.Log($"WallOcclusionSetup: Wall material assigned to '{r.name}'.", r);
            }
            if (walls.Length == 0)
            {
                Debug.LogWarning("WallOcclusionSetup: no renderers named " + string.Join(" / ", WallObjectNames) + " found. Assign Wall.mat by hand.");
            }

            Camera cam = Camera.main;
            if (cam == null)
            {
                Debug.LogError("WallOcclusionSetup: no camera tagged MainCamera in the scene.");
                return;
            }

            WallOcclusionCutout cutout = cam.GetComponent<WallOcclusionCutout>();
            if (cutout == null)
            {
                cutout = Undo.AddComponent<WallOcclusionCutout>(cam.gameObject);
            }

            Transform player = FindPlayer(cam);
            if (player == null)
            {
                if (Object.FindAnyObjectByType<Game.Level.LevelSetup>() != null)
                {
                    Debug.Log("WallOcclusionSetup: no player in the scene; Level Setup will connect the spawned player at runtime.", cutout);
                }
                else
                {
                    Debug.LogWarning("WallOcclusionSetup: couldn't find the player. Assign WallOcclusionCutout's Target by hand.", cutout);
                }
            }
            else
            {
                Transform chest = player.Find(TargetName);
                if (chest == null)
                {
                    GameObject go = new GameObject(TargetName);
                    Undo.RegisterCreatedObjectUndo(go, "Create occlusion target");
                    Undo.SetTransformParent(go.transform, player, "Create occlusion target");
                    go.transform.localPosition = new Vector3(0f, ChestHeight, 0f);
                    go.transform.localRotation = Quaternion.identity;
                    chest = go.transform;
                }

                SerializedObject so = new SerializedObject(cutout);
                so.FindProperty("target").objectReferenceValue = chest;
                so.FindProperty("gameCamera").objectReferenceValue = cam;
                so.ApplyModifiedProperties();
            }

            EditorSceneManager.MarkSceneDirty(cam.gameObject.scene);
            Selection.activeObject = cutout;
            Debug.Log("WallOcclusionSetup: done. Save the scene to keep the changes.", cutout);
        }

        /// <summary>
        /// Puts the Wall material on every renderer in the selection (children included), so those
        /// walls can be cut away when they hide the player.
        /// </summary>
        [MenuItem("Tools/Wall Occlusion/Use Wall Material On Selection")]
        private static void UseWallMaterialOnSelection()
        {
            Shader shader = AssetDatabase.LoadAssetAtPath<Shader>(ShaderPath);
            if (shader == null)
            {
                Debug.LogError($"WallOcclusionSetup: no shader at {ShaderPath}.");
                return;
            }

            Renderer[] renderers = Selection.gameObjects
                .SelectMany(go => go.GetComponentsInChildren<Renderer>(true))
                .Distinct()
                .ToArray();
            if (renderers.Length == 0)
            {
                Debug.LogWarning("WallOcclusionSetup: select the wall objects first.");
                return;
            }

            Material wallMat = GetOrCreateMaterial(shader, renderers[0].sharedMaterial);
            foreach (Renderer r in renderers)
            {
                Undo.RecordObject(r, "Use Wall material");
                r.sharedMaterials = Enumerable.Repeat(wallMat, Mathf.Max(1, r.sharedMaterials.Length)).ToArray();
            }
            EditorSceneManager.MarkSceneDirty(renderers[0].gameObject.scene);
            Debug.Log($"WallOcclusionSetup: Wall material on {renderers.Length} renderer(s): " +
                      string.Join(", ", renderers.Select(r => r.name)) + ".");
        }

        [MenuItem("Tools/Wall Occlusion/Use Wall Material On Selection", true)]
        private static bool HasSelection() => Selection.gameObjects.Length > 0;

        private static Material GetOrCreateMaterial(Shader shader, Material copyFrom)
        {
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (mat != null)
            {
                if (mat.shader != shader)
                {
                    Undo.RecordObject(mat, "Set Wall shader");
                    mat.shader = shader;
                }
                return mat;
            }

            mat = new Material(shader) { name = "Wall" };
            // Keep the walls looking as they did: carry over the old material's texture and colour.
            if (copyFrom != null && copyFrom != mat)
            {
                if (copyFrom.HasProperty(BaseMapId))
                {
                    mat.SetTexture(BaseMapId, copyFrom.GetTexture(BaseMapId));
                    mat.SetTextureScale(BaseMapId, copyFrom.GetTextureScale(BaseMapId));
                    mat.SetTextureOffset(BaseMapId, copyFrom.GetTextureOffset(BaseMapId));
                }
                else if (copyFrom.mainTexture != null)
                {
                    mat.SetTexture(BaseMapId, copyFrom.mainTexture);
                }

                if (copyFrom.HasProperty(BaseColorId))
                {
                    mat.SetColor(BaseColorId, copyFrom.GetColor(BaseColorId));
                }
                else if (copyFrom.HasProperty("_Color"))
                {
                    mat.SetColor(BaseColorId, copyFrom.color);
                }
            }

            AssetDatabase.CreateAsset(mat, MaterialPath);
            AssetDatabase.SaveAssets();
            Debug.Log($"WallOcclusionSetup: created {MaterialPath}.", mat);
            return mat;
        }

        // The player is whatever the iso camera follows; fall back to a PlayerAgentController in the scene.
        private static Transform FindPlayer(Camera cam)
        {
            IsoCameraFollow follow = cam.GetComponent<IsoCameraFollow>();
            if (follow != null)
            {
                Object t = new SerializedObject(follow).FindProperty("target").objectReferenceValue;
                if (t is Transform tr)
                {
                    return tr;
                }
            }

            PlayerAgentController controller = Object.FindAnyObjectByType<PlayerAgentController>();
            return controller != null ? controller.transform : null;
        }
    }
}
