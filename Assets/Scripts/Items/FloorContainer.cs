using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace Game.Items
{
    /// <summary>
    /// The ground around someone, as a container called "Floor", as in PZ. It has no limit and stores nothing:
    /// Refresh lists every GroundItem within Radius of the centre. Adding an item drops it (it appears at the
    /// centre's feet as its world model); removing one picks it up (its world model goes away).
    /// </summary>
    public class FloorContainer : ItemContainer
    {
        // Dropped items are scattered within this distance of the feet, and kept at least MinSpacing apart.
        private const float ScatterRadius = 0.45f;
        private const float MinSpacing = 0.22f;
        private const int PlacementAttempts = 12;
        // Items further above or below than this are on another storey, not this Floor.
        private const float MaxHeightDifference = 1.2f;

        private readonly Transform center;

        public FloorContainer(Transform center, float radius) : base("Floor", float.PositiveInfinity, ContainerLimit.None)
        {
            this.center = center;
            Radius = radius;
        }

        /// <summary>How far from the centre ground items count as on this Floor (m, ignoring height).</summary>
        public float Radius { get; set; }

        /// <summary>Re-reads the ground items in reach. Call when the Floor is shown.</summary>
        public void Refresh()
        {
            var nearby = new List<(ItemInstance item, float distance)>();
            foreach (GroundItem ground in GroundItem.All)
            {
                if (ground == null || ground.Item == null)
                {
                    continue;
                }
                Vector3 position = ground.transform.position;
                float distance = FlatDistance(position, center.position);
                if (distance <= Radius && Mathf.Abs(position.y - center.position.y) <= MaxHeightDifference)
                {
                    nearby.Add((ground.Item, distance));
                }
            }
            nearby.Sort((a, b) => a.distance.CompareTo(b.distance));

            var items = new List<ItemInstance>(nearby.Count);
            foreach (var entry in nearby)
            {
                items.Add(entry.item);
            }
            SetContentsSilently(items);
        }

        protected override void OnItemAdded(ItemInstance item)
        {
            float yaw = Random.Range(0f, 360f);
            GroundItem.Spawn(item, FindDropPoint(), Quaternion.Euler(0f, yaw, 0f));
        }

        protected override void OnItemRemoved(ItemInstance item)
        {
            GroundItem ground = GroundItem.Find(item);
            if (ground != null)
            {
                ground.gameObject.SetActive(false); // leaves GroundItem.All now; Destroy waits for the end of the frame
                Object.Destroy(ground.gameObject);
            }
        }

        // A spot near the feet, on the NavMesh surface, not right on top of another ground item.
        private Vector3 FindDropPoint()
        {
            Vector3 feet = center.position;
            Vector3 best = feet;
            float bestClearance = -1f;

            for (int i = 0; i < PlacementAttempts; i++)
            {
                Vector2 offset = Random.insideUnitCircle * ScatterRadius;
                Vector3 candidate = feet + new Vector3(offset.x, 0f, offset.y);
                if (NavMesh.SamplePosition(candidate, out NavMeshHit hit, 0.75f, NavMesh.AllAreas))
                {
                    candidate = hit.position;
                }
                else
                {
                    candidate.y = feet.y;
                }

                float clearance = ClearanceFromGroundItems(candidate);
                if (clearance >= MinSpacing)
                {
                    return candidate;
                }
                if (clearance > bestClearance)
                {
                    bestClearance = clearance;
                    best = candidate;
                }
            }
            return best;
        }

        private static float ClearanceFromGroundItems(Vector3 point)
        {
            float nearest = float.MaxValue;
            foreach (GroundItem ground in GroundItem.All)
            {
                if (ground != null)
                {
                    nearest = Mathf.Min(nearest, FlatDistance(ground.transform.position, point));
                }
            }
            return nearest;
        }

        private static float FlatDistance(Vector3 a, Vector3 b)
        {
            a.y = 0f;
            b.y = 0f;
            return Vector3.Distance(a, b);
        }
    }
}
