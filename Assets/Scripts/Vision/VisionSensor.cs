using System.Collections.Generic;
using Game.Combat;
using UnityEngine;

namespace Game.Vision
{
    /// <summary>
    /// Shared sight model for the player and monsters. A target is seen if it is
    /// inside the long focused cone, the short wide peripheral cone, or (while
    /// CloseAwarenessActive) within closeAwarenessRadius in any direction - and
    /// nothing blocks the line from the eyes to the target point.
    /// Both cones are limited to maxLookUpAngle / maxLookDownAngle vertically.
    /// Facing comes from this object's forward.
    ///
    /// The Inspector values are the base. Current gives the sight actually used: the base, scaled by
    /// RangeScale / AngleScale, then changed by every registered IVisionModifier (see VisionModifier).
    /// Effects on sight go in modifiers, so seeing and the player's field-of-view display always agree.
    /// </summary>
    public class VisionSensor : MonoBehaviour
    {
        [Header("Cones")]
        [Tooltip("Full width of the main (focused) vision cone in degrees.")]
        [SerializeField, Range(1f, 360f)] private float viewAngle = 110f;
        [SerializeField] private float viewDistance = 12f;
        [Tooltip("Full width of the peripheral vision cone in degrees. Wider than the main cone but shorter range.")]
        [SerializeField, Range(1f, 360f)] private float peripheralViewAngle = 220f;
        [SerializeField] private float peripheralViewDistance = 5f;
        [Tooltip("How far above eye level the cones reach, in degrees.")]
        [SerializeField, Range(0f, 90f)] private float maxLookUpAngle = 30f;
        [Tooltip("How far below eye level the cones reach, in degrees.")]
        [SerializeField, Range(0f, 90f)] private float maxLookDownAngle = 45f;

        [Header("Close Awareness")]
        [Tooltip("When active, targets this close are noticed in any direction, including behind (m).")]
        [SerializeField] private float closeAwarenessRadius = 3f;
        [Tooltip("Keep close awareness on permanently. Otherwise the owner switches it (e.g. monsters only while chasing).")]
        [SerializeField] private bool closeAwarenessAlwaysOn;

        [Header("Line of Sight")]
        [Tooltip("Height of the eyes above this object's pivot (m).")]
        [SerializeField] private float eyeHeight = 1.6f;
        [Tooltip("Layers that block sight (walls, terrain, props).")]
        [SerializeField] private LayerMask sightBlockingLayers = ~0;
        [Tooltip("Other characters (anything with a HitReceiver, e.g. monsters) don't block sight of the target. Walls and props still do.")]
        [SerializeField] private bool seeThroughCharacters;

        private readonly RaycastHit[] hitBuffer = new RaycastHit[16];
        private readonly List<IVisionModifier> modifiers = new List<IVisionModifier>();

        public bool CloseAwarenessActive { get; set; }
        public Color GizmoColor { get; set; } = Color.yellow;

        /// <summary>
        /// Multiplies the main and peripheral cones' reach (e.g. below 1 against a stealthy target).
        /// Set by the owner; close awareness is not affected.
        /// </summary>
        public float RangeScale { get; set; } = 1f;

        /// <summary>Multiplies the main and peripheral cones' width. Set by the owner; close awareness is not affected.</summary>
        public float AngleScale { get; set; } = 1f;

        public Vector3 EyePosition => transform.position + Vector3.up * eyeHeight;

        /// <summary>Starts applying a modifier to this sensor's sight (after those already added).</summary>
        public void AddModifier(IVisionModifier modifier)
        {
            if (modifier != null && !modifiers.Contains(modifier))
            {
                modifiers.Add(modifier);
            }
        }

        public void RemoveModifier(IVisionModifier modifier)
        {
            modifiers.Remove(modifier);
        }

        /// <summary>The sight in use right now: the Inspector values, RangeScale / AngleScale, then every modifier.</summary>
        public VisionSettings Current
        {
            get
            {
                var vision = new VisionSettings
                {
                    viewAngle = viewAngle * AngleScale,
                    viewDistance = viewDistance * RangeScale,
                    peripheralAngle = peripheralViewAngle * AngleScale,
                    peripheralDistance = peripheralViewDistance * RangeScale,
                    maxLookUpAngle = maxLookUpAngle,
                    maxLookDownAngle = maxLookDownAngle,
                    closeAwarenessRadius = closeAwarenessRadius,
                    closeAwarenessActive = closeAwarenessAlwaysOn || CloseAwarenessActive,
                };
                foreach (IVisionModifier modifier in modifiers)
                {
                    modifier.ModifyVision(ref vision);
                }

                vision.viewAngle = Mathf.Clamp(vision.viewAngle, 0f, 360f);
                vision.peripheralAngle = Mathf.Clamp(vision.peripheralAngle, 0f, 360f);
                vision.viewDistance = Mathf.Max(0f, vision.viewDistance);
                vision.peripheralDistance = Mathf.Max(0f, vision.peripheralDistance);
                vision.maxLookUpAngle = Mathf.Clamp(vision.maxLookUpAngle, 0f, 90f);
                vision.maxLookDownAngle = Mathf.Clamp(vision.maxLookDownAngle, 0f, 90f);
                vision.closeAwarenessRadius = Mathf.Max(0f, vision.closeAwarenessRadius);
                return vision;
            }
        }

        /// <summary>Applies every modifier's look changes to baseLook (for the player's field-of-view display).</summary>
        public FieldOfViewLook ApplyLookModifiers(FieldOfViewLook baseLook)
        {
            foreach (IVisionModifier modifier in modifiers)
            {
                modifier.ModifyLook(ref baseLook);
            }
            baseLook.hiddenBrightness = Mathf.Clamp01(baseLook.hiddenBrightness);
            baseLook.hiddenSaturation = Mathf.Clamp01(baseLook.hiddenSaturation);
            baseLook.peripheralVisibility = Mathf.Clamp01(baseLook.peripheralVisibility);
            return baseLook;
        }

        /// <summary>Can this sensor see the point targetHeight above target's pivot?</summary>
        public bool CanSee(Transform target, float targetHeight)
        {
            if (target == null)
            {
                return false;
            }

            Vector3 eye = EyePosition;
            Vector3 toTarget = target.position + Vector3.up * targetHeight - eye;
            float distance = toTarget.magnitude;
            if (distance < 0.001f)
            {
                return true;
            }

            VisionSettings vision = Current;
            Vector3 flatToTarget = new Vector3(toTarget.x, 0f, toTarget.z);
            float angle = Vector3.Angle(transform.forward, flatToTarget);

            // Positive = target is above eye level.
            float elevation = Mathf.Atan2(toTarget.y, flatToTarget.magnitude) * Mathf.Rad2Deg;
            bool inVerticalRange = elevation <= vision.maxLookUpAngle && elevation >= -vision.maxLookDownAngle;

            bool inMainCone = inVerticalRange && distance <= vision.viewDistance && angle <= vision.viewAngle * 0.5f;
            bool inPeripheral = inVerticalRange && distance <= vision.peripheralDistance && angle <= vision.peripheralAngle * 0.5f;
            bool inCloseAwareness = vision.closeAwarenessActive && flatToTarget.magnitude <= vision.closeAwarenessRadius;

            if (!inMainCone && !inPeripheral && !inCloseAwareness)
            {
                return false;
            }

            return HasLineOfSight(eye, toTarget / distance, distance, target);
        }

        /// <summary>
        /// Ignores the cones, range and facing: is there just an unblocked line from
        /// the eyes to the point targetHeight above target's pivot?
        /// </summary>
        public bool HasLineOfSightTo(Transform target, float targetHeight)
        {
            if (target == null)
            {
                return false;
            }

            Vector3 eye = EyePosition;
            Vector3 toTarget = target.position + Vector3.up * targetHeight - eye;
            float distance = toTarget.magnitude;
            if (distance < 0.001f)
            {
                return true;
            }

            return HasLineOfSight(eye, toTarget / distance, distance, target);
        }

        /// <summary>
        /// How far sight reaches from origin along direction before something blocks it, by the same rules as
        /// line of sight (own body and, with See Through Characters, other characters don't block).
        /// maxDistance if nothing does.
        /// </summary>
        public float SightDistance(Vector3 origin, Vector3 direction, float maxDistance)
        {
            int hitCount = Physics.RaycastNonAlloc(origin, direction, hitBuffer, maxDistance, sightBlockingLayers, QueryTriggerInteraction.Ignore);
            float nearest = maxDistance;
            for (int i = 0; i < hitCount; i++)
            {
                if (hitBuffer[i].distance < nearest && !IsIgnored(hitBuffer[i].transform, null))
                {
                    nearest = hitBuffer[i].distance;
                }
            }
            return nearest;
        }

        private bool HasLineOfSight(Vector3 eye, Vector3 direction, float distance, Transform target)
        {
            int hitCount = Physics.RaycastNonAlloc(eye, direction, hitBuffer, distance, sightBlockingLayers, QueryTriggerInteraction.Ignore);

            // The nearest hit that isn't ignored decides: the target itself means seen, anything else blocks.
            float nearestDistance = float.MaxValue;
            Transform nearest = null;
            for (int i = 0; i < hitCount; i++)
            {
                Transform hitTransform = hitBuffer[i].transform;
                if (IsIgnored(hitTransform, target))
                {
                    continue;
                }

                if (hitBuffer[i].distance < nearestDistance)
                {
                    nearestDistance = hitBuffer[i].distance;
                    nearest = hitTransform;
                }
            }

            return nearest == null || nearest.IsChildOf(target);
        }

        // Hits that never block sight: our own body, and (optionally) other characters standing in the way.
        private bool IsIgnored(Transform hitTransform, Transform target)
        {
            if (hitTransform.IsChildOf(transform))
            {
                return true;
            }
            bool isTarget = target != null && hitTransform.IsChildOf(target);
            return seeThroughCharacters && !isTarget && hitTransform.GetComponentInParent<HitReceiver>() != null;
        }

        private void OnDrawGizmosSelected()
        {
            Vector3 eye = EyePosition;
            Gizmos.color = GizmoColor;
            VisionSettings vision = Current;

            DrawViewCone(eye, vision.viewAngle, vision.viewDistance);
            DrawViewCone(eye, vision.peripheralAngle, vision.peripheralDistance);

            // Up/down limits, drawn straight ahead.
            Vector3 lookUpEdge = Quaternion.AngleAxis(-vision.maxLookUpAngle, transform.right) * transform.forward * vision.viewDistance;
            Vector3 lookDownEdge = Quaternion.AngleAxis(vision.maxLookDownAngle, transform.right) * transform.forward * vision.viewDistance;
            Gizmos.DrawLine(eye, eye + lookUpEdge);
            Gizmos.DrawLine(eye, eye + lookDownEdge);

            if (!Application.isPlaying || vision.closeAwarenessActive)
            {
                DrawViewCone(eye, 360f, vision.closeAwarenessRadius);
            }
        }

        private void DrawViewCone(Vector3 eye, float angle, float distance)
        {
            float halfAngle = angle * 0.5f;
            Vector3 leftEdge = eye + Quaternion.Euler(0f, -halfAngle, 0f) * transform.forward * distance;
            Vector3 rightEdge = eye + Quaternion.Euler(0f, halfAngle, 0f) * transform.forward * distance;

            if (angle < 360f)
            {
                Gizmos.DrawLine(eye, leftEdge);
                Gizmos.DrawLine(eye, rightEdge);
            }

            const int arcSegments = 24;
            Vector3 previous = leftEdge;
            for (int i = 1; i <= arcSegments; i++)
            {
                float segmentAngle = Mathf.Lerp(-halfAngle, halfAngle, i / (float)arcSegments);
                Vector3 next = eye + Quaternion.Euler(0f, segmentAngle, 0f) * transform.forward * distance;
                Gizmos.DrawLine(previous, next);
                previous = next;
            }
        }
    }
}
