using Game.Rendering;
using UnityEngine;

namespace Game.Vision
{
    /// <summary>
    /// Hides this object's renderers (and so their shadows) unless the viewer's
    /// VisionSensor can see it. Put this on monsters; the viewer is the player.
    /// Only rendering is affected - colliders, AI and movement keep running.
    /// Also stays hidden while standing on a floor that FloorVisibility is hiding.
    /// </summary>
    public class RevealWhenSeen : MonoBehaviour
    {
        [Tooltip("Whose sight reveals this object. If empty, uses the VisionSensor on the object tagged viewerTag.")]
        [SerializeField] private VisionSensor viewer;
        [SerializeField] private string viewerTag = "Player";
        [Tooltip("Point on this object the viewer must be able to see, above its pivot (m).")]
        [SerializeField] private float aimHeight = 1f;

        private Renderer[] renderers;
        private bool isVisible = true;

        public bool IsVisible => isVisible;

        /// <summary>
        /// When true, any unblocked line from the viewer's eyes reveals this object,
        /// regardless of the viewer's cones or facing. MonsterAI sets this while
        /// chasing or searching, since an active hunter is hard to miss.
        /// </summary>
        public bool RevealOnLineOfSight { get; set; }

        private void Awake()
        {
            renderers = GetComponentsInChildren<Renderer>(true);

            if (viewer == null)
            {
                GameObject found = GameObject.FindGameObjectWithTag(viewerTag);
                viewer = found != null ? found.GetComponent<VisionSensor>() : null;
                if (viewer == null)
                {
                    Debug.LogWarning($"{name}: no viewer VisionSensor assigned and none found on an object tagged '{viewerTag}'. Leaving it visible.", this);
                }
            }
        }

        // LateUpdate so both the viewer and this object have finished moving and turning this frame.
        private void LateUpdate()
        {
            // On a floor that's hidden above the player: hidden, whatever the viewer can see.
            FloorVisibility floors = FloorVisibility.Active;
            if (floors != null && floors.IsHiddenAt(transform.position.y))
            {
                SetVisible(false);
                return;
            }

            if (viewer == null)
            {
                SetVisible(true);
                return;
            }

            bool seen = RevealOnLineOfSight
                ? viewer.HasLineOfSightTo(transform, aimHeight)
                : viewer.CanSee(transform, aimHeight);
            SetVisible(seen);
        }

        private void SetVisible(bool visible)
        {
            if (visible == isVisible)
            {
                return;
            }

            isVisible = visible;
            foreach (Renderer objectRenderer in renderers)
            {
                objectRenderer.enabled = visible;
            }
        }
    }
}
