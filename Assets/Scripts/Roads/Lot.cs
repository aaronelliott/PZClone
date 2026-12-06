using UnityEngine;

namespace Game.Roads
{
    /// <summary>
    /// A building plot beside a road. The transform sits at the middle of the lot's street edge, at
    /// ground height, with +Z pointing toward the street; the lot extends Depth metres back (-Z).
    /// Tick Locked to keep a lot (and its house) when lots are regenerated.
    /// Children: the walkable ground plane (LotGround) and the house, if placed.
    /// </summary>
    [DisallowMultipleComponent]
    public class Lot : MonoBehaviour
    {
        [SerializeField, Min(1f)] private float width = 16f;
        [SerializeField, Min(1f)] private float depth = 48f;
        [Tooltip("The road this lot faces.")]
        [SerializeField] private RoadSegment road;
        [Tooltip("Kept as-is (with its house) when lots are regenerated.")]
        [SerializeField] private bool locked;

        public float Width => width;
        public float Depth => depth;
        public RoadSegment Road => road;
        public bool Locked => locked;

        /// <summary>The house placed on this lot: its first child that isn't the ground plane, if any.</summary>
        public GameObject House
        {
            get
            {
                foreach (Transform child in transform)
                {
                    if (!child.TryGetComponent(out LotGround _)) return child.gameObject;
                }
                return null;
            }
        }

        /// <summary>The lot's walkable ground plane, if it has one.</summary>
        public LotGround Ground => GetComponentInChildren<LotGround>(true);

        public void Init(float lotWidth, float lotDepth, RoadSegment facingRoad)
        {
            width = lotWidth;
            depth = lotDepth;
            road = facingRoad;
        }

        public Vector2[] Quad(float shrink = RoadGeometry.TouchTolerance) =>
            RoadGeometry.LotQuad(transform.position, transform.forward, width, depth, shrink);

        public RoadGeometry.Footprint Footprint()
        {
            var f = new RoadGeometry.Footprint { name = name, context = this };
            f.Add(Quad());
            return f;
        }

#if UNITY_EDITOR
        private void OnDrawGizmos() => Draw(false);
        private void OnDrawGizmosSelected() => Draw(true);

        private void Draw(bool selected)
        {
            Color color = locked ? new Color(0.35f, 0.6f, 1f) : new Color(0.3f, 0.85f, 0.4f);
            Gizmos.matrix = Matrix4x4.TRS(transform.position + Vector3.up * 0.05f, transform.rotation, Vector3.one);
            Vector3 centre = new Vector3(0f, 0f, -depth * 0.5f);
            Vector3 size = new Vector3(width, 0.02f, depth);
            if (selected)
            {
                Gizmos.color = new Color(color.r, color.g, color.b, 0.25f);
                Gizmos.DrawCube(centre, size);
            }
            Gizmos.color = color;
            Gizmos.DrawWireCube(centre, size);
            // Street-edge marker.
            Gizmos.DrawLine(new Vector3(-width * 0.5f, 0f, 0f), new Vector3(width * 0.5f, 0f, 0f));
            Gizmos.DrawLine(Vector3.zero, new Vector3(0f, 0f, 1.5f));
            Gizmos.matrix = Matrix4x4.identity;
        }
#endif
    }
}
