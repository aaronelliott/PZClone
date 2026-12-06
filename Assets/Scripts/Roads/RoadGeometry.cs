using System.Collections.Generic;
using UnityEngine;

namespace Game.Roads
{
    /// <summary>
    /// Ground-plane footprints (x, z) of roads, junctions and lots, and overlap tests between them.
    /// Footprints are lists of convex quads. Pass a small <c>shrink</c> so pieces that only touch
    /// along an edge (a road meeting its junction, a lot against the sidewalk) don't count as overlapping.
    /// </summary>
    public static class RoadGeometry
    {
        public const float TouchTolerance = 0.05f;

        public class Footprint
        {
            public string name;
            public Object context;
            public readonly List<Vector2[]> pieces = new List<Vector2[]>();
            public Rect bounds;

            public void Add(Vector2[] quad)
            {
                Rect b = BoundsOf(quad);
                bounds = pieces.Count == 0 ? b : Union(bounds, b);
                pieces.Add(quad);
            }

            public bool Overlaps(Vector2[] quad)
            {
                Rect qb = BoundsOf(quad);
                if (!qb.Overlaps(bounds)) return false;
                foreach (Vector2[] p in pieces)
                {
                    if (qb.Overlaps(BoundsOf(p)) && ConvexOverlap(p, quad)) return true;
                }
                return false;
            }

            public bool Overlaps(Footprint other, out Vector2 where)
            {
                where = default;
                if (!bounds.Overlaps(other.bounds)) return false;
                foreach (Vector2[] p in pieces)
                {
                    Rect pb = BoundsOf(p);
                    if (!pb.Overlaps(other.bounds)) continue;
                    foreach (Vector2[] q in other.pieces)
                    {
                        if (pb.Overlaps(BoundsOf(q)) && ConvexOverlap(p, q))
                        {
                            where = (Centre(p) + Centre(q)) * 0.5f;
                            return true;
                        }
                    }
                }
                return false;
            }
        }

        public static Footprint OfJunction(RoadJunction j, float shrink = TouchTolerance)
        {
            Vector2 half = j.MeasureHalfSize() - Vector2.one * shrink;
            Transform t = j.transform;
            var f = new Footprint { name = j.name, context = j };
            f.Add(new[]
            {
                Ground(t.TransformPoint(new Vector3(-half.x, 0f, -half.y))),
                Ground(t.TransformPoint(new Vector3(-half.x, 0f, half.y))),
                Ground(t.TransformPoint(new Vector3(half.x, 0f, half.y))),
                Ground(t.TransformPoint(new Vector3(half.x, 0f, -half.y))),
            });
            return f;
        }

        /// <summary>The road's full width (sidewalks included) as quads every <paramref name="spacing"/> metres. Null if it can't be sampled.</summary>
        public static Footprint OfRoad(RoadSegment road, float spacing = 2f, float shrink = TouchTolerance)
        {
            RoadProfile profile = road.Profile;
            if (profile == null) return null;
            RoadMeshBuilder.Frame[] frames = RoadMeshBuilder.Sample(road, spacing, out _);
            if (frames == null) return null;

            float half = profile.HalfWidth - shrink;
            Transform t = road.transform;
            var f = new Footprint { name = road.name, context = road };
            for (int k = 1; k < frames.Length; k++)
            {
                RoadMeshBuilder.Frame p = frames[k - 1], q = frames[k];
                f.Add(new[]
                {
                    Ground(t.TransformPoint(p.position - p.right * half)),
                    Ground(t.TransformPoint(q.position - q.right * half)),
                    Ground(t.TransformPoint(q.position + q.right * half)),
                    Ground(t.TransformPoint(p.position + p.right * half)),
                });
            }
            return f;
        }

        /// <summary>
        /// A lot rectangle. <paramref name="frontCentre"/> is the middle of its street edge and
        /// <paramref name="facing"/> points from the lot toward the street; the lot extends
        /// <paramref name="depth"/> metres back from the front edge.
        /// </summary>
        public static Vector2[] LotQuad(Vector3 frontCentre, Vector3 facing, float width, float depth, float shrink = TouchTolerance)
        {
            facing.y = 0f;
            facing.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, facing);
            float hw = width * 0.5f - shrink;
            Vector3 front = frontCentre - facing * shrink;
            Vector3 back = frontCentre - facing * (depth - shrink);
            return new[]
            {
                Ground(front - right * hw),
                Ground(front + right * hw),
                Ground(back + right * hw),
                Ground(back - right * hw),
            };
        }

        /// <summary>Separating-axis test for two convex polygons.</summary>
        public static bool ConvexOverlap(Vector2[] a, Vector2[] b) => !HasSeparatingAxis(a, b) && !HasSeparatingAxis(b, a);

        private static bool HasSeparatingAxis(Vector2[] poly, Vector2[] other)
        {
            for (int i = 0; i < poly.Length; i++)
            {
                Vector2 edge = poly[(i + 1) % poly.Length] - poly[i];
                Vector2 axis = new Vector2(-edge.y, edge.x);
                if (axis.sqrMagnitude < 1e-10f) continue;
                Project(poly, axis, out float minA, out float maxA);
                Project(other, axis, out float minB, out float maxB);
                if (maxA <= minB || maxB <= minA) return true;
            }
            return false;
        }

        private static void Project(Vector2[] poly, Vector2 axis, out float min, out float max)
        {
            min = max = Vector2.Dot(poly[0], axis);
            for (int i = 1; i < poly.Length; i++)
            {
                float d = Vector2.Dot(poly[i], axis);
                if (d < min) min = d; else if (d > max) max = d;
            }
        }

        public static Vector2 Ground(Vector3 p) => new Vector2(p.x, p.z);

        public static Vector2 Centre(Vector2[] poly)
        {
            Vector2 sum = Vector2.zero;
            foreach (Vector2 p in poly) sum += p;
            return sum / poly.Length;
        }

        public static Rect BoundsOf(Vector2[] poly)
        {
            Vector2 min = poly[0], max = poly[0];
            foreach (Vector2 p in poly) { min = Vector2.Min(min, p); max = Vector2.Max(max, p); }
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        public static Rect Union(Rect a, Rect b) =>
            Rect.MinMaxRect(Mathf.Min(a.xMin, b.xMin), Mathf.Min(a.yMin, b.yMin), Mathf.Max(a.xMax, b.xMax), Mathf.Max(a.yMax, b.yMax));
    }
}
