using UnityEngine;

namespace Game.Roads
{
    /// <summary>
    /// Marks a lot's walkable ground plane: a child of the Lot, built by the lot tools. It covers the
    /// lot plus the strip between the lot and the sidewalk, and half the gap to each neighbouring lot,
    /// so the player can walk from the sidewalk across the lot. It has a renderer (so the NavMesh bake
    /// sees it) and a collider. Houses sit on top of it.
    /// </summary>
    [DisallowMultipleComponent]
    public class LotGround : MonoBehaviour
    {
    }
}
