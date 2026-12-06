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
    /// The lot, house, fence and street light settings used to be on the RoadNetwork and now live on
    /// the Level Setup. When a scene is open in the editor (after a script reload or on opening it),
    /// this copies each RoadNetwork's old values to the scene's Level Setup once, then marks the
    /// RoadNetwork as done and the scene as changed. Lot width and length aren't copied: the Level
    /// Setup already owned those. Scenes without a Level Setup are left alone until one is added.
    /// </summary>
    [InitializeOnLoad]
    internal static class RoadSettingsMigration
    {
        private const string DoneFlag = "settingsMovedToLevelSetup";

        // RoadNetwork field -> Level Setup field.
        private static readonly (string from, string to)[] Fields =
        {
            ("minLotDepth", "minLotLength"),
            ("lotGap", "lotGap"),
            ("lotSetback", "lotSetback"),
            ("cornerClearance", "cornerClearance"),
            ("lotGroundMaterial", "lotGroundMaterial"),
            ("houses", "houses"),
            ("frontYard", "frontYard"),
            ("houseSeed", "houseSeed"),
            ("houseLift", "houseLift"),
            ("fencePrefab", "fencePrefab"),
            ("fenceSegmentLength", "fenceSegmentLength"),
            ("fenceMaxGap", "fenceMaxGap"),
            ("streetLightPrefab", "streetLightPrefab"),
            ("streetLightDistance", "streetLightDistance"),
            ("streetLightSide", "streetLightSide"),
            ("streetLightInset", "streetLightInset"),
        };

        static RoadSettingsMigration()
        {
            EditorApplication.delayCall += MigrateOpenScenes;
            EditorSceneManager.sceneOpened += (scene, _) => Migrate(scene);
        }

        private static void MigrateOpenScenes()
        {
            for (int i = 0; i < SceneManager.sceneCount; i++) Migrate(SceneManager.GetSceneAt(i));
        }

        /// <summary>Also called by the RoadNetwork Inspector right after it adds a Level Setup.</summary>
        internal static void Migrate(Scene scene)
        {
            if (!scene.isLoaded || EditorApplication.isPlayingOrWillChangePlaymode) return;

            RoadNetwork[] networks = Object.FindObjectsByType<RoadNetwork>(FindObjectsInactive.Include)
                .Where(n => n.gameObject.scene == scene).ToArray();
            if (networks.Length == 0) return;
            LevelSetup setup = networks[0].LevelSetup;
            if (setup == null) return;

            foreach (RoadNetwork network in networks)
            {
                var from = new SerializedObject(network);
                SerializedProperty done = from.FindProperty(DoneFlag);
                if (done == null || done.boolValue) continue;

                var to = new SerializedObject(setup);
                foreach ((string a, string b) in Fields)
                {
                    SerializedProperty src = from.FindProperty(a), dst = to.FindProperty(b);
                    if (src == null || dst == null) continue;
                    if (dst.propertyType == SerializedPropertyType.Generic) CopyGeneric(src, dst);
                    else CopyValue(src, dst);
                }
                to.ApplyModifiedProperties();

                done.boolValue = true;
                from.ApplyModifiedProperties();
                EditorSceneManager.MarkSceneDirty(scene);
                Debug.Log($"Moved the lot, house, fence and street light settings of '{network.name}' to the " +
                          $"Level Setup on '{setup.name}' in {scene.name}. Save the scene to keep them there.", setup);
            }
        }

        private static void CopyValue(SerializedProperty src, SerializedProperty dst)
        {
            switch (dst.propertyType)
            {
                case SerializedPropertyType.Float: dst.floatValue = src.floatValue; break;
                case SerializedPropertyType.Integer: dst.intValue = src.intValue; break;
                case SerializedPropertyType.Boolean: dst.boolValue = src.boolValue; break;
                case SerializedPropertyType.Enum: dst.enumValueIndex = src.enumValueIndex; break;
                case SerializedPropertyType.ObjectReference: dst.objectReferenceValue = src.objectReferenceValue; break;
            }
        }

        // The houses list: same element type on both sides, so copy element by element.
        private static void CopyGeneric(SerializedProperty src, SerializedProperty dst)
        {
            if (!src.isArray || !dst.isArray) return;
            dst.arraySize = src.arraySize;
            for (int i = 0; i < src.arraySize; i++)
            {
                SerializedProperty s = src.GetArrayElementAtIndex(i), d = dst.GetArrayElementAtIndex(i);
                foreach (string field in new[] { "prefab", "yaw", "weight" })
                {
                    SerializedProperty sf = s.FindPropertyRelative(field), df = d.FindPropertyRelative(field);
                    if (sf != null && df != null) CopyValue(sf, df);
                }
            }
        }
    }
}
