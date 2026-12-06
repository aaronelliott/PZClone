using UnityEngine;

namespace Game.Vision
{
    /// <summary>
    /// A VisionSensor's sight after every modifier: what CanSee uses and what the player's field-of-view
    /// display draws. Angles are full cone widths in degrees, distances in metres.
    /// </summary>
    public struct VisionSettings
    {
        public float viewAngle;
        public float viewDistance;
        public float peripheralAngle;
        public float peripheralDistance;
        public float maxLookUpAngle;
        public float maxLookDownAngle;
        public float closeAwarenessRadius;
        public bool closeAwarenessActive;
    }

    /// <summary>
    /// How the field-of-view display shows what the player can't see. Only the player's display uses it.
    /// </summary>
    [System.Serializable]
    public struct FieldOfViewLook
    {
        [Tooltip("Brightness of what the player can't see (0 = black, 1 = unchanged).")]
        [Range(0f, 1f)] public float hiddenBrightness;
        [Tooltip("Colour left in what the player can't see (0 = grey, 1 = full colour).")]
        [Range(0f, 1f)] public float hiddenSaturation;
        [Tooltip("How visible the peripheral-only area is (0 = as hidden, 1 = as clear as the main cone).")]
        [Range(0f, 1f)] public float peripheralVisibility;
    }

    /// <summary>
    /// Something that changes a VisionSensor's sight while it is registered with it: darkness, panic, a
    /// flashlight, being dazed... Modifiers run in the order they were added, each seeing the result of the
    /// ones before. Derive from VisionModifier for a component that registers itself.
    /// </summary>
    public interface IVisionModifier
    {
        /// <summary>Change the sight used for seeing (cones, ranges, close awareness).</summary>
        void ModifyVision(ref VisionSettings vision);

        /// <summary>Change how the player's field-of-view display shows hidden areas. Ignored for monsters.</summary>
        void ModifyLook(ref FieldOfViewLook look);
    }

    /// <summary>
    /// Base for vision effects as components: put one on the character (or a child) and it applies to that
    /// character's VisionSensor while enabled. Override ModifyVision and/or ModifyLook, e.g.
    ///
    ///     public override void ModifyVision(ref VisionSettings v) { v.viewDistance *= 0.5f; }
    /// </summary>
    public abstract class VisionModifier : MonoBehaviour, IVisionModifier
    {
        private VisionSensor sensor;

        protected virtual void OnEnable()
        {
            sensor = GetComponentInParent<VisionSensor>();
            if (sensor != null)
            {
                sensor.AddModifier(this);
            }
            else
            {
                Debug.LogWarning($"{name}: {GetType().Name} has no VisionSensor on this object or a parent, so it does nothing.", this);
            }
        }

        protected virtual void OnDisable()
        {
            if (sensor != null)
            {
                sensor.RemoveModifier(this);
                sensor = null;
            }
        }

        public virtual void ModifyVision(ref VisionSettings vision) { }

        public virtual void ModifyLook(ref FieldOfViewLook look) { }
    }
}
