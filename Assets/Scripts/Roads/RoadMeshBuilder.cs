using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Splines;

namespace Game.Roads
{
    /// <summary>
    /// Builds a road mesh by sweeping a RoadProfile's cross-section along a RoadSegment's spline.
    /// The mesh is in the segment's local space and has three submeshes, one per
    /// RoadProfile.Surface (road, curb, sidewalk), so each can have its own material.
    /// UVs: V runs along the road (one repeat per TextureLength metres); on the road surface U runs
    /// 0..1 from left curb to right curb, on curbs and sidewalks U is metres / TextureLength.
    /// </summary>
    public static class RoadMeshBuilder
    {
        public const int SubmeshCount = 3;

        /// <summary>A point along the road, in the segment's local space.</summary>
        public struct Frame
        {
            public Vector3 position;
            public Vector3 forward;
            public Vector3 right;
            public float distance;
        }

        /// <summary>A place where one edge of the road runs backwards: the curve is too tight there.</summary>
        public struct Fold
        {
            public Vector3 position;   // segment local space, on the folding edge
            public float distance;     // metres along the road
            public bool leftSide;
        }

        /// <summary>
        /// Samples the road every <paramref name="spacing"/> metres (by real distance, not spline t).
        /// Returns null if the road has no usable spline. <paramref name="up"/> is world up in the
        /// segment's space; frames stay level across the road even if the spline's own up vectors twist.
        /// </summary>
        public static Frame[] Sample(RoadSegment segment, float spacing, out Vector3 up)
        {
            up = segment.transform.InverseTransformDirection(Vector3.up).normalized;
            Spline spline = segment.Spline;
            if (spline == null || spline.Count < 2) return null;

            BuildDistanceTable(spline, out float[] tTable, out float[] dTable);
            float length = dTable[dTable.Length - 1];
            if (length < 0.01f) return null;

            int steps = Mathf.Max(1, Mathf.CeilToInt(length / Mathf.Max(0.1f, spacing)));
            var frames = new Frame[steps + 1];
            for (int k = 0; k <= steps; k++)
            {
                float d = length * k / steps;
                float t = DistanceToT(d, tTable, dTable);
                Vector3 tan = (Vector3)spline.EvaluateTangent(t);
                Vector3 fwd = tan - up * Vector3.Dot(tan, up);
                if (fwd.sqrMagnitude < 1e-10f) fwd = k > 0 ? frames[k - 1].forward : Vector3.forward;
                fwd.Normalize();

                frames[k] = new Frame
                {
                    position = (Vector3)spline.EvaluatePosition(t),
                    forward = fwd,
                    right = Vector3.Cross(up, fwd).normalized,
                    distance = d,
                };
            }
            return frames;
        }

        /// <summary>
        /// On a curve tighter than half the road's width, the inside edge runs backwards and the mesh
        /// folds over itself. Returns the first place that happens on each side.
        /// </summary>
        public static List<Fold> FindFolds(RoadProfile profile, Frame[] frames)
        {
            var folds = new List<Fold>();
            float half = profile.HalfWidth;
            foreach (float side in new[] { -1f, 1f })
            {
                for (int k = 1; k < frames.Length; k++)
                {
                    Vector3 a = frames[k - 1].position + frames[k - 1].right * (side * half);
                    Vector3 b = frames[k].position + frames[k].right * (side * half);
                    if (Vector3.Dot(b - a, frames[k].forward) <= 0f)
                    {
                        folds.Add(new Fold { position = b, distance = frames[k].distance, leftSide = side < 0f });
                        break;
                    }
                }
            }
            return folds;
        }

        public static string Describe(Fold fold, RoadProfile profile) =>
            $"curves too tightly about {fold.distance:0} m along (the {(fold.leftSide ? "left" : "right")} edge folds over); " +
            $"keep curves wider than a {profile.MinCurveRadius:0.#} m radius";

        /// <summary>
        /// Fills <paramref name="mesh"/> with the road. Returns problems worth telling the user about
        /// (empty when the road built cleanly).
        /// </summary>
        public static List<string> Build(RoadSegment segment, Mesh mesh, float spacing = 1f)
        {
            var warnings = new List<string>();
            mesh.Clear();

            RoadProfile profile = segment.Profile;
            if (profile == null) { warnings.Add("has no road profile (its exits have none)"); return warnings; }

            Frame[] frames = Sample(segment, spacing, out Vector3 up);
            if (frames == null) { warnings.Add("has no usable spline (fewer than two knots, or zero length)"); return warnings; }

            foreach (Fold fold in FindFolds(profile, frames)) warnings.Add(Describe(fold, profile));

            List<RoadProfile.Segment> section = profile.BuildCrossSection();
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>[SubmeshCount];
            for (int i = 0; i < SubmeshCount; i++) triangles[i] = new List<int>();

            float texLength = profile.TextureLength;
            float roadHalf = profile.RoadWidth * 0.5f;
            int steps = frames.Length - 1;

            foreach (RoadProfile.Segment s in section)
            {
                int first = vertices.Count;
                Vector2 n2 = s.Normal;
                float u0, u1;
                if (s.surface == RoadProfile.Surface.Road)
                {
                    u0 = (s.start.x + roadHalf) / profile.RoadWidth;
                    u1 = (s.end.x + roadHalf) / profile.RoadWidth;
                }
                else
                {
                    u0 = 0f;
                    u1 = s.Length / texLength;
                }

                // Each cross-section piece gets its own vertices so curb edges stay sharp.
                foreach (Frame f in frames)
                {
                    Vector3 normal = (f.right * n2.x + up * n2.y).normalized;
                    float v = f.distance / texLength;

                    vertices.Add(f.position + f.right * s.start.x + up * s.start.y);
                    vertices.Add(f.position + f.right * s.end.x + up * s.end.y);
                    normals.Add(normal);
                    normals.Add(normal);
                    uvs.Add(new Vector2(u0, v));
                    uvs.Add(new Vector2(u1, v));
                }

                // Quads between consecutive cross-sections, wound clockwise seen from the normal side.
                List<int> tris = triangles[(int)s.surface];
                for (int k = 0; k < steps; k++)
                {
                    int a0 = first + k * 2, a1 = a0 + 1, b0 = a0 + 2, b1 = a0 + 3;
                    tris.Add(a0); tris.Add(b0); tris.Add(a1);
                    tris.Add(a1); tris.Add(b0); tris.Add(b1);
                }
            }

            mesh.indexFormat = vertices.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.subMeshCount = SubmeshCount;
            for (int i = 0; i < SubmeshCount; i++) mesh.SetTriangles(triangles[i], i, false);
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            return warnings;
        }

        /// <summary>The profile's materials in submesh order (road, curb, sidewalk), for the road's MeshRenderer.</summary>
        public static Material[] GetMaterials(RoadProfile profile)
        {
            var materials = new Material[SubmeshCount];
            for (int i = 0; i < SubmeshCount; i++)
                materials[i] = profile != null ? profile.GetMaterial((RoadProfile.Surface)i) : null;
            return materials;
        }

        /// <summary>
        /// Spline t is not proportional to distance, so sample it finely once and look distances up.
        /// </summary>
        private static void BuildDistanceTable(Spline spline, out float[] tTable, out float[] dTable)
        {
            float rough = spline.GetLength();
            int samples = Mathf.Clamp(Mathf.CeilToInt(rough * 4f), 64, 20000);
            tTable = new float[samples + 1];
            dTable = new float[samples + 1];
            Vector3 prev = (Vector3)spline.EvaluatePosition(0f);
            for (int i = 1; i <= samples; i++)
            {
                float t = i / (float)samples;
                Vector3 p = (Vector3)spline.EvaluatePosition(t);
                tTable[i] = t;
                dTable[i] = dTable[i - 1] + Vector3.Distance(prev, p);
                prev = p;
            }
        }

        private static float DistanceToT(float d, float[] tTable, float[] dTable)
        {
            int last = dTable.Length - 1;
            if (d <= 0f) return 0f;
            if (d >= dTable[last]) return 1f;
            int lo = 0, hi = last;
            while (hi - lo > 1)
            {
                int mid = (lo + hi) / 2;
                if (dTable[mid] < d) lo = mid; else hi = mid;
            }
            float span = dTable[hi] - dTable[lo];
            float f = span > 1e-6f ? (d - dTable[lo]) / span : 0f;
            return Mathf.Lerp(tTable[lo], tTable[hi], f);
        }
    }
}
