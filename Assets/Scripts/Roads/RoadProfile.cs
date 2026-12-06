using System;
using System.Collections.Generic;
using UnityEngine;

namespace Game.Roads
{
    /// <summary>
    /// The cross-section of a road type: asphalt, curbs and sidewalks, plus their materials.
    /// Junction exits and the road mesh builder both read it, so a road always matches the
    /// junction it attaches to. Create one with Assets > Create > Roads > Road Profile.
    ///
    ///   sidewalk  curb          road           curb  sidewalk
    ///   ________  __                            __  ________
    ///           |_| |__________________________| |_|          ← curbHeight
    ///   |&lt;----------------------- TotalWidth -----------------------&gt;|
    /// </summary>
    [CreateAssetMenu(menuName = "Roads/Road Profile", fileName = "Road Profile")]
    public class RoadProfile : ScriptableObject
    {
        public enum Surface { Road = 0, Curb = 1, Sidewalk = 2 }

        /// <summary>
        /// One straight piece of the cross-section. X is sideways (right is +X when looking along
        /// the road), Y is up, in metres from the road's centre line at road height. Segments run
        /// left to right, so the surface's normal is (-dy, dx): up for flat parts, and toward the
        /// outside of the step for vertical ones.
        /// </summary>
        [Serializable]
        public struct Segment
        {
            public Vector2 start;
            public Vector2 end;
            public Surface surface;

            public Segment(Vector2 start, Vector2 end, Surface surface)
            {
                this.start = start;
                this.end = end;
                this.surface = surface;
            }

            public float Length => Vector2.Distance(start, end);
            public Vector2 Normal => new Vector2(-(end.y - start.y), end.x - start.x).normalized;
        }

        [Header("Cross-section (metres)")]
        [Tooltip("Asphalt width, curb face to curb face.")]
        [SerializeField, Min(1f)] private float roadWidth = 8f;
        [Tooltip("Width of the curb stone on each side.")]
        [SerializeField, Min(0f)] private float curbWidth = 0.2f;
        [Tooltip("How far the curb and sidewalk sit above the road.")]
        [SerializeField, Min(0f)] private float curbHeight = 0.15f;
        [Tooltip("Sidewalk width on each side, not counting the curb.")]
        [SerializeField, Min(0f)] private float sidewalkWidth = 1.8f;

        [Header("Materials")]
        [SerializeField] private Material roadMaterial;
        [SerializeField] private Material curbMaterial;
        [SerializeField] private Material sidewalkMaterial;

        [Header("Texturing")]
        [Tooltip("Metres of road per repeat of the textures along the road.")]
        [SerializeField, Min(0.1f)] private float textureLength = 8f;

#if UNITY_EDITOR
        /// <summary>Raised when a profile is edited in the Inspector, so roads using it can rebuild.</summary>
        public static event Action<RoadProfile> Changed;
        private void OnValidate() => Changed?.Invoke(this);
#endif

        public float RoadWidth => roadWidth;
        public float CurbWidth => curbWidth;
        public float CurbHeight => curbHeight;
        public float SidewalkWidth => sidewalkWidth;
        public float TextureLength => textureLength;

        /// <summary>Full width, outer sidewalk edge to outer sidewalk edge.</summary>
        public float TotalWidth => roadWidth + 2f * (curbWidth + sidewalkWidth);
        public float HalfWidth => TotalWidth * 0.5f;

        /// <summary>
        /// The tightest curve (radius at the centre line) this road can follow before the inside
        /// edge folds over itself.
        /// </summary>
        public float MinCurveRadius => HalfWidth;

        public Material GetMaterial(Surface surface)
        {
            switch (surface)
            {
                case Surface.Curb: return curbMaterial != null ? curbMaterial : roadMaterial;
                case Surface.Sidewalk: return sidewalkMaterial != null ? sidewalkMaterial : roadMaterial;
                default: return roadMaterial;
            }
        }

        /// <summary>The cross-section from the left outer edge to the right outer edge.</summary>
        public List<Segment> BuildCrossSection()
        {
            float r = roadWidth * 0.5f;    // curb face
            float c = r + curbWidth;       // curb back / sidewalk start
            float o = c + sidewalkWidth;   // outer edge
            float h = curbHeight;

            var segments = new List<Segment>();
            // Left side, outside in.
            Add(segments, new Vector2(-o, 0f), new Vector2(-o, h), Surface.Sidewalk);
            Add(segments, new Vector2(-o, h), new Vector2(-c, h), Surface.Sidewalk);
            Add(segments, new Vector2(-c, h), new Vector2(-r, h), Surface.Curb);
            Add(segments, new Vector2(-r, h), new Vector2(-r, 0f), Surface.Curb);
            // Road.
            Add(segments, new Vector2(-r, 0f), new Vector2(r, 0f), Surface.Road);
            // Right side, inside out.
            Add(segments, new Vector2(r, 0f), new Vector2(r, h), Surface.Curb);
            Add(segments, new Vector2(r, h), new Vector2(c, h), Surface.Curb);
            Add(segments, new Vector2(c, h), new Vector2(o, h), Surface.Sidewalk);
            Add(segments, new Vector2(o, h), new Vector2(o, 0f), Surface.Sidewalk);
            return segments;
        }

        private static void Add(List<Segment> list, Vector2 a, Vector2 b, Surface surface)
        {
            if ((b - a).sqrMagnitude > 1e-8f) list.Add(new Segment(a, b, surface));
        }
    }
}
