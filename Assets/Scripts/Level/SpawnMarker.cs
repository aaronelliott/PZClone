using UnityEngine;

namespace Game.Level
{
    /// <summary>
    /// Marks where LevelSetup spawns a character when the scene starts. Place it on the floor (the
    /// marker's position is the character's feet) and turn it to set the facing. Draws only in the
    /// editor; it has no effect at runtime other than being read by LevelSetup.
    /// </summary>
    public class SpawnMarker : MonoBehaviour
    {
        [Tooltip("Prefab to spawn here.")]
        [SerializeField] private GameObject prefab;
        [Tooltip("The player's spawn. Exactly one marker in the scene should have this ticked.")]
        [SerializeField] private bool isPlayer;

        public GameObject Prefab => prefab;
        public bool IsPlayer => isPlayer;

#if UNITY_EDITOR
        private void OnDrawGizmos()
        {
            Color color = prefab == null ? Color.yellow : isPlayer ? new Color(0.2f, 0.9f, 0.3f) : new Color(0.95f, 0.25f, 0.2f);
            Gizmos.color = color;
            Vector3 feet = transform.position;
            Gizmos.DrawWireCube(feet + Vector3.up, new Vector3(0.8f, 2f, 0.8f));
            Gizmos.DrawWireSphere(feet, 0.4f);

            // Facing arrow.
            Vector3 fwd = transform.forward;
            Vector3 tip = feet + Vector3.up * 0.05f + fwd * 1.2f;
            Gizmos.DrawLine(feet + Vector3.up * 0.05f, tip);
            Gizmos.DrawLine(tip, tip - fwd * 0.3f + transform.right * 0.2f);
            Gizmos.DrawLine(tip, tip - fwd * 0.3f - transform.right * 0.2f);

            string label = prefab == null ? "Spawn (no prefab)" : (isPlayer ? "Player: " : "") + prefab.name;
            UnityEditor.Handles.color = color;
            UnityEditor.Handles.Label(feet + Vector3.up * 2.3f, label);
        }
#endif
    }
}
