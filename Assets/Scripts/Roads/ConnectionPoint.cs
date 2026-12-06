using System.Collections.Generic;
using UnityEngine;

namespace Game.Roads
{
    /// <summary>
    /// One exit of a road junction: the point where a road spline attaches.
    /// Convention: the transform sits at the centre of the road end, at ground height, and its
    /// blue (+Z) axis points outward, along the direction a road leaves the junction.
    /// A road attached here is built with this exit's RoadProfile.
    /// Green gizmo = looks right; red = see the label (or run Tools > Roads > Validate Junction Prefabs).
    /// </summary>
    [DisallowMultipleComponent]
    public class ConnectionPoint : MonoBehaviour
    {
        [Tooltip("The road type that attaches here. Sets the road's width, curbs, sidewalks and materials.")]
        [SerializeField] private RoadProfile profile;

        public RoadProfile Profile => profile;
        public float Width => profile != null ? profile.TotalWidth : 0f;
        public RoadJunction Junction => GetComponentInParent<RoadJunction>();
        public Vector3 Position => transform.position;

        /// <summary>World-space direction a road leaves in, flattened onto the ground.</summary>
        public Vector3 Direction
        {
            get
            {
                Vector3 f = transform.forward;
                f.y = 0f;
                return f.sqrMagnitude > 1e-6f ? f.normalized : Vector3.forward;
            }
        }

        /// <summary>
        /// Checks the node against the convention. "Outward" means pointing away from the junction's
        /// pivot, which holds for exits on the edge of a junction centred on its pivot.
        /// </summary>
        public bool Check(Transform junctionRoot, out string problem)
        {
            problem = null;
            if (junctionRoot == null) { problem = "not inside a RoadJunction"; return false; }

            Vector3 local = junctionRoot.InverseTransformPoint(transform.position);
            Vector3 flat = new Vector3(local.x, 0f, local.z);

            if (profile == null) problem = "has no road profile";
            else if (Mathf.Abs(local.y) > 0.01f) problem = $"sits {local.y:0.##} m off the junction's ground height";
            else if (flat.magnitude < 0.01f) problem = "sits at the junction's centre, so its outward direction is unknown";
            else if (Vector3.Dot(transform.up, junctionRoot.up) < 0.999f) problem = "is tilted; it should only be turned around Y";
            else if (Vector3.Dot(transform.forward, junctionRoot.TransformDirection(flat.normalized)) < 0.99f)
                problem = "+Z does not point outward";

            return problem == null;
        }

#if UNITY_EDITOR
        private void OnDrawGizmos()
        {
            RoadJunction junction = Junction;
            bool ok = Check(junction != null ? junction.transform : null, out string problem);
            Color color = ok ? new Color(0.2f, 0.9f, 0.3f) : new Color(0.95f, 0.25f, 0.2f);

            Vector3 p = transform.position + Vector3.up * 0.02f;
            Vector3 fwd = transform.forward;
            Vector3 right = transform.right;
            Vector3 up = transform.up;
            Gizmos.color = color;

            // The road's cross-section where it meets the junction.
            if (profile != null)
            {
                List<RoadProfile.Segment> section = profile.BuildCrossSection();
                foreach (RoadProfile.Segment s in section)
                {
                    Gizmos.DrawLine(p + right * s.start.x + up * s.start.y, p + right * s.end.x + up * s.end.y);
                }
            }

            // Outward arrow.
            float arrow = Mathf.Max(1.5f, Width * 0.25f);
            Vector3 tip = p + fwd * arrow;
            Gizmos.DrawLine(p, tip);
            Gizmos.DrawLine(tip, tip - fwd * 0.5f + right * 0.35f);
            Gizmos.DrawLine(tip, tip - fwd * 0.5f - right * 0.35f);
            Gizmos.DrawSphere(p, 0.2f);

            if (!ok)
            {
                UnityEditor.Handles.color = color;
                UnityEditor.Handles.Label(tip + Vector3.up * 0.5f, $"{name}: {problem}");
            }
        }
#endif
    }
}
