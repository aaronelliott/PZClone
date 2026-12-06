using System.Collections.Generic;
using UnityEngine;

namespace Game.Roads
{
    /// <summary>
    /// Plans lots along both sides of every road. Each side is walked from one end to the other:
    /// a lot is tried at the current spot, kept if it overlaps nothing (roads, junctions, lots already
    /// placed or locked), and the walk moves on by one lot width plus the gap. If something is in the
    /// way at the back, shallower lots are tried down to the minimum depth; if none fits, the walk
    /// moves on 1 m and tries again. Where the road behind is too close for two full lots back to
    /// back, both sides get half the space each (if that is at least the minimum depth). On the inside of a curve lots that would overlap are
    /// skipped; on the outside they fan out with wedge-shaped gaps between them.
    /// </summary>
    public static class LotGenerator
    {
        public struct Placement
        {
            public Vector3 position;     // middle of the lot's street edge
            public Quaternion rotation;  // +Z toward the street
            public float depth;
            public RoadSegment road;
        }

        private const float SampleSpacing = 0.5f;
        private const float DepthStep = 1f;
        private const float RetryStep = 1f;

        /// <param name="keep">Existing lots that stay (locked ones); new lots avoid them.</param>
        public static List<Placement> Plan(RoadNetwork network, IEnumerable<Lot> keep)
        {
            var placements = new List<Placement>();
            RoadSegment[] roads = network.Roads;

            var obstacles = new List<RoadGeometry.Footprint>();
            foreach (RoadJunction j in network.Junctions) obstacles.Add(RoadGeometry.OfJunction(j));
            foreach (RoadSegment r in roads)
            {
                RoadGeometry.Footprint f = RoadGeometry.OfRoad(r);
                if (f != null) obstacles.Add(f);
            }
            var lots = new RoadGeometry.Footprint { name = "lots" };
            foreach (Lot lot in keep) lots.Add(lot.Quad());

            float width = network.LotWidth, depth = network.LotDepth;
            float minDepth = Mathf.Min(network.MinLotDepth, depth);
            foreach (RoadSegment road in roads)
            {
                RoadProfile profile = road.Profile;
                if (profile == null) continue;
                RoadMeshBuilder.Frame[] frames = RoadMeshBuilder.Sample(road, SampleSpacing, out _);
                if (frames == null) continue;

                float length = frames[frames.Length - 1].distance;
                float offset = profile.HalfWidth + network.LotSetback;
                float first = network.CornerClearance + width * 0.5f;
                float last = length - network.CornerClearance - width * 0.5f;

                foreach (float side in new[] { 1f, -1f })
                {
                    for (float d = first; d <= last;)
                    {
                        RoadMeshBuilder.Frame f = frames[Mathf.Clamp(Mathf.RoundToInt(d / SampleSpacing), 0, frames.Length - 1)];
                        Vector3 position = road.transform.TransformPoint(f.position + f.right * (side * offset));
                        Vector3 facing = road.transform.TransformDirection(-f.right * side);
                        facing.y = 0f;
                        if (facing.sqrMagnitude < 1e-6f) { d += RetryStep; continue; }

                        // Full depth first; shallower lots where something is in the way at the back
                        // (typically the back of the lots facing the next street).
                        Vector2[] quad = null;
                        float lotDepth = ShareDepth(obstacles, position, facing, width, depth, minDepth, network);
                        for (; lotDepth >= minDepth - 0.01f; lotDepth -= DepthStep)
                        {
                            Vector2[] q = RoadGeometry.LotQuad(position, facing, width, lotDepth);
                            if (!lots.Overlaps(q) && !obstacles.Exists(o => o.Overlaps(q))) { quad = q; break; }
                        }
                        if (quad == null)
                        {
                            d += RetryStep;
                            continue;
                        }

                        lots.Add(quad);
                        placements.Add(new Placement
                        {
                            position = position,
                            rotation = Quaternion.LookRotation(facing.normalized, Vector3.up),
                            depth = lotDepth,
                            road = road,
                        });
                        d += width + network.LotGap;
                    }
                }
            }
            return placements;
        }

        /// <summary>
        /// The depth to start trying at. When a road (or junction) behind this spot is too close for
        /// two full-depth lots back to back, but close enough that each side could still have a lot of
        /// at least the minimum depth, the space is split in half so the street behind keeps its lots
        /// instead of the first street planned taking all of it.
        /// </summary>
        private static float ShareDepth(List<RoadGeometry.Footprint> obstacles, Vector3 position, Vector3 facing,
                                        float width, float depth, float minDepth, RoadNetwork network)
        {
            // Room needed behind this lot for a full lot facing the other way, plus its setback and the gap.
            float needed = depth * 2f + network.LotGap + network.LotSetback;
            float clear = minDepth;
            for (float probe = minDepth; probe <= needed + 0.01f; probe += DepthStep)
            {
                Vector2[] q = RoadGeometry.LotQuad(position, facing, width, probe);
                if (obstacles.Exists(o => o.Overlaps(q))) break;
                clear = probe;
            }
            if (clear >= needed) return depth;

            float share = Mathf.Floor((clear - network.LotGap - network.LotSetback) * 0.5f);
            return share >= minDepth ? Mathf.Min(depth, share) : depth;
        }
    }
}
