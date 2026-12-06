using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Splines;

namespace Game.Roads
{
    /// <summary>
    /// A road between two junction exits, drawn as a spline. The first and last knots stay locked to
    /// the exits: they sit on the exit points and leave/enter along each exit's direction, and they
    /// follow when a junction is moved or turned. Shape the road by adding knots in between with
    /// the Splines tools. Create one with Tools > Roads > Connect Selected Exits.
    /// </summary>
    [ExecuteAlways, DisallowMultipleComponent, RequireComponent(typeof(SplineContainer))]
    public class RoadSegment : MonoBehaviour
    {
        [Tooltip("Exit the road starts at (the spline's first knot).")]
        [SerializeField] private ConnectionPoint start;
        [Tooltip("Exit the road ends at (the spline's last knot).")]
        [SerializeField] private ConnectionPoint end;
        [Tooltip("How far the road runs straight out of each junction, as a fraction of the distance to the next knot.")]
        [SerializeField, Range(0.1f, 0.6f)] private float endStraightness = 0.33f;

        private SplineContainer container;
        private bool syncing;

        public SplineContainer Container => container != null ? container : container = GetComponent<SplineContainer>();
        public Spline Spline => Container.Spline;
        public ConnectionPoint StartPoint => start;
        public ConnectionPoint EndPoint => end;

        /// <summary>The road's cross-section: the start exit's profile (or the end's if the start has none).</summary>
        public RoadProfile Profile => start != null && start.Profile != null ? start.Profile : end != null ? end.Profile : null;

        public bool Uses(ConnectionPoint point) => point != null && (point == start || point == end);

        /// <summary>Replaces the spline with a two-knot road from <paramref name="from"/> to <paramref name="to"/>.</summary>
        public void Connect(ConnectionPoint from, ConnectionPoint to)
        {
            start = from;
            end = to;
            Spline spline = Spline;
            spline.Clear();
            spline.Add(new BezierKnot(float3.zero), TangentMode.Mirrored);
            spline.Add(new BezierKnot(float3.zero), TangentMode.Mirrored);
            SyncEnds();
        }

        private void OnEnable()
        {
            UnityEngine.Splines.Spline.Changed += OnSplineChanged;
            SyncEnds();
            ApplyMaterials();
        }

        /// <summary>
        /// Sets the road's renderer to its RoadProfile's materials (road, curb, sidewalk). The profile
        /// is the one place the materials are kept; this runs every time the road loads, so the
        /// renderer always matches it. Does nothing if the road has no profile or no renderer yet.
        /// </summary>
        public void ApplyMaterials()
        {
            RoadProfile profile = Profile;
            if (profile == null || !TryGetComponent(out MeshRenderer renderer)) return;

            Material[] wanted = RoadMeshBuilder.GetMaterials(profile);
            Material[] current = renderer.sharedMaterials;
            bool same = current.Length == wanted.Length;
            for (int i = 0; same && i < wanted.Length; i++) same = current[i] == wanted[i];
            if (same) return;

            renderer.sharedMaterials = wanted;
#if UNITY_EDITOR
            if (!Application.isPlaying) UnityEditor.EditorUtility.SetDirty(renderer);
#endif
        }

        private void OnDisable()
        {
            UnityEngine.Splines.Spline.Changed -= OnSplineChanged;
        }

        private void Update()
        {
            // Roads don't move in play; in the editor, keep the ends on their junctions.
            if (!Application.isPlaying) SyncEnds();
        }

        private void OnSplineChanged(Spline changed, int knotIndex, SplineModification modification)
        {
            if (!syncing && !Application.isPlaying && changed == Spline) SyncEnds();
        }

        /// <summary>
        /// Moves the first and last knots onto their exits. Returns true if anything changed.
        /// </summary>
        public bool SyncEnds()
        {
            if (start == null || end == null || Container == null) return false;
            Spline spline = Spline;
            if (spline == null || spline.Count < 2) return false;

            syncing = true;
            try
            {
                int last = spline.Count - 1;
                float3 startLocal = transform.InverseTransformPoint(start.Position);
                float3 endLocal = transform.InverseTransformPoint(end.Position);

                // With no knots in between, each end's tangent is sized from the other end's target.
                float3 afterStart = spline.Count == 2 ? endLocal : spline[1].Position;
                float3 beforeEnd = spline.Count == 2 ? startLocal : spline[last - 1].Position;

                bool changed = SetEndKnot(spline, 0, startLocal, start.Direction, afterStart);
                // The road arrives travelling into the junction: opposite to the exit's outward direction.
                changed |= SetEndKnot(spline, last, endLocal, -end.Direction, beforeEnd);

#if UNITY_EDITOR
                if (changed) UnityEditor.EditorUtility.SetDirty(Container);
#endif
                return changed;
            }
            finally
            {
                syncing = false;
            }
        }

        private bool SetEndKnot(Spline spline, int index, float3 localPos, Vector3 worldTravelDir, float3 neighbour)
        {
            Vector3 dir = transform.InverseTransformDirection(worldTravelDir).normalized;
            Vector3 up = transform.InverseTransformDirection(Vector3.up);
            float length = math.max(0.5f, math.distance(localPos, neighbour) * endStraightness);

            var wanted = new BezierKnot(
                localPos,
                new float3(0f, 0f, -length),
                new float3(0f, 0f, length),
                quaternion.LookRotationSafe(dir, up));

            bool modeOk = spline.GetTangentMode(index) == TangentMode.Mirrored;
            if (modeOk && SameKnot(spline[index], wanted)) return false;

            // Mirrored keeps our tangents as given; Auto modes would recalculate them.
            if (!modeOk) spline.SetTangentMode(index, TangentMode.Mirrored);
            spline.SetKnot(index, wanted);
            return true;
        }

        private static bool SameKnot(BezierKnot a, BezierKnot b)
        {
            return math.distancesq(a.Position, b.Position) < 1e-8f
                && math.distancesq(math.rotate(a.Rotation, a.TangentOut), math.rotate(b.Rotation, b.TangentOut)) < 1e-6f
                && math.distancesq(math.rotate(a.Rotation, a.TangentIn), math.rotate(b.Rotation, b.TangentIn)) < 1e-6f;
        }

#if UNITY_EDITOR
        // Preview of the road's outer edges until the mesh exists.
        private void OnDrawGizmos()
        {
            RoadProfile profile = Profile;
            if (profile == null || Container == null || Spline == null || Spline.Count < 2) return;
            if (TryGetComponent(out MeshFilter mf) && mf.sharedMesh != null && mf.sharedMesh.vertexCount > 0) return;

            float length = Container.CalculateLength();
            int steps = Mathf.Clamp(Mathf.CeilToInt(length), 8, 400);
            float half = profile.HalfWidth;
            Gizmos.color = start == null || end == null ? new Color(0.95f, 0.25f, 0.2f) : new Color(1f, 0.8f, 0.2f);

            Vector3 prevL = default, prevR = default;
            for (int i = 0; i <= steps; i++)
            {
                float t = i / (float)steps;
                Vector3 pos = Container.EvaluatePosition(t);
                Vector3 tan = Container.EvaluateTangent(t);
                tan.y = 0f;
                Vector3 right = tan.sqrMagnitude > 1e-8f ? Vector3.Cross(Vector3.up, tan.normalized) : Vector3.right;
                Vector3 l = pos - right * half + Vector3.up * 0.03f;
                Vector3 r = pos + right * half + Vector3.up * 0.03f;
                if (i > 0)
                {
                    Gizmos.DrawLine(prevL, l);
                    Gizmos.DrawLine(prevR, r);
                }
                prevL = l;
                prevR = r;
            }
        }
#endif
    }
}
