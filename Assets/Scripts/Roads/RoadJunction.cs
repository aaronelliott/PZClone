using System.Collections.Generic;
using UnityEngine;

namespace Game.Roads
{
    /// <summary>
    /// A hand-made junction piece (4-way, T, corner...). Roads are splines that run between the
    /// ConnectionPoints on its children. Put it on the prefab root; the pivot should be the
    /// junction's centre at ground height.
    /// </summary>
    [DisallowMultipleComponent]
    public class RoadJunction : MonoBehaviour
    {
        public ConnectionPoint[] ConnectionPoints => GetComponentsInChildren<ConnectionPoint>(true);

        /// <summary>Returns a description of every problem found; empty when the junction is fine.</summary>
        public List<string> Validate()
        {
            var problems = new List<string>();
            ConnectionPoint[] points = ConnectionPoints;
            if (points.Length == 0)
            {
                problems.Add("has no ConnectionPoints");
                return problems;
            }

            Vector2 halfSize = MeasureHalfSize();
            for (int i = 0; i < points.Length; i++)
            {
                ConnectionPoint point = points[i];
                if (!point.Check(transform, out string problem))
                {
                    problems.Add($"{point.name} {problem}");
                }
                else
                {
                    float edge = EdgeWidth(point, halfSize);
                    if (Mathf.Abs(edge - point.Width) > 0.05f)
                        problems.Add($"{point.name}: road profile \"{point.Profile.name}\" is {point.Width:0.##} m wide but the junction edge is {edge:0.##} m");
                }

                for (int j = i + 1; j < points.Length; j++)
                {
                    if (Vector3.Distance(point.Position, points[j].Position) < 0.1f)
                        problems.Add($"{point.name} and {points[j].name} are in the same place");
                }
            }
            return problems;
        }

        /// <summary>Width of the junction's edge at an exit, measured across the exit direction.</summary>
        public float EdgeWidth(ConnectionPoint point) => EdgeWidth(point, MeasureHalfSize());

        private float EdgeWidth(ConnectionPoint point, Vector2 halfSize)
        {
            Vector3 outward = transform.InverseTransformDirection(point.Direction);
            Vector3 across = Vector3.Cross(Vector3.up, outward);
            return 2f * (Mathf.Abs(across.x) * halfSize.x + Mathf.Abs(across.z) * halfSize.y);
        }

        /// <summary>
        /// Half the junction's footprint (x, z) in its own space: from its mesh when one is loaded,
        /// otherwise from how far the exits sit from the centre.
        /// </summary>
        public Vector2 MeasureHalfSize()
        {
            if (TryGetComponent(out MeshFilter mf) && mf.sharedMesh != null)
            {
                Bounds b = mf.sharedMesh.bounds;
                if (b.extents.x > 0.01f && b.extents.z > 0.01f)
                    return new Vector2(b.extents.x, b.extents.z);
            }

            float hx = 0f, hz = 0f;
            foreach (ConnectionPoint p in ConnectionPoints)
            {
                Vector3 local = transform.InverseTransformPoint(p.Position);
                hx = Mathf.Max(hx, Mathf.Abs(local.x));
                hz = Mathf.Max(hz, Mathf.Abs(local.z));
            }
            // A piece with exits on one axis only (a straight) is assumed square.
            if (hx < 0.01f) hx = hz;
            if (hz < 0.01f) hz = hx;
            return new Vector2(hx, hz);
        }
    }
}
