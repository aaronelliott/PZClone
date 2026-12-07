using System.Collections.Generic;
using UnityEngine;

namespace Game.Items
{
    /// <summary>
    /// An item lying on the ground: the definition's world model, holding the ItemInstance itself, so per-item
    /// values survive being dropped and picked up. The Floor container lists these near the player.
    ///
    /// Dropped items get one automatically (Spawn). To place an item in a scene by hand, put this on its model
    /// and set Item; it makes its own instance at startup.
    ///
    /// Its colliders are made triggers, so ground items don't block sight, shots or the player.
    /// </summary>
    public class GroundItem : MonoBehaviour
    {
        [Tooltip("For items placed in the scene by hand: what this is. Ignored once the item has been set by code.")]
        [SerializeField] private ItemDefinition item;

        private static readonly List<GroundItem> all = new List<GroundItem>();
        private static Transform spawnParent;

        /// <summary>Every ground item in the scene.</summary>
        public static IReadOnlyList<GroundItem> All => all;

        public ItemInstance Item { get; private set; }

        private void Awake()
        {
            if (Item == null && item != null)
            {
                Item = new ItemInstance(item);
            }
            MakeCollidersTriggers(gameObject);
        }

        private void OnEnable()
        {
            all.Add(this);
        }

        private void OnDisable()
        {
            all.Remove(this);
        }

        /// <summary>Puts item on the ground at position as its definition's world model (or a stand-in cube).</summary>
        public static GroundItem Spawn(ItemInstance itemInstance, Vector3 position, Quaternion rotation)
        {
            if (spawnParent == null)
            {
                spawnParent = new GameObject("Ground Items").transform;
            }

            GameObject prefab = itemInstance.Definition.WorldPrefab;
            GameObject model;
            if (prefab != null)
            {
                model = Instantiate(prefab, position, rotation, spawnParent);
            }
            else
            {
                model = GameObject.CreatePrimitive(PrimitiveType.Cube);
                model.transform.SetParent(spawnParent, false);
                model.transform.SetPositionAndRotation(position + Vector3.up * 0.1f, rotation);
                model.transform.localScale = Vector3.one * 0.2f;
            }
            model.name = itemInstance.DisplayName;

            GroundItem ground = model.GetComponent<GroundItem>();
            if (ground == null)
            {
                ground = model.AddComponent<GroundItem>();
            }
            ground.Item = itemInstance;
            MakeCollidersTriggers(model);
            return ground;
        }

        /// <summary>The ground item holding this instance, or null if it isn't on the ground.</summary>
        public static GroundItem Find(ItemInstance itemInstance)
        {
            foreach (GroundItem ground in all)
            {
                if (ground.Item == itemInstance)
                {
                    return ground;
                }
            }
            return null;
        }

        private static void MakeCollidersTriggers(GameObject root)
        {
            foreach (Collider collider in root.GetComponentsInChildren<Collider>(true))
            {
                if (collider is MeshCollider meshCollider && !meshCollider.convex)
                {
                    meshCollider.convex = true; // triggers must be convex
                }
                collider.isTrigger = true;
            }
        }

        // Clears registrations left over from a previous play session when domain reload is disabled.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnPlay()
        {
            all.Clear();
            spawnParent = null;
        }
    }
}
