using UnityEngine;

namespace Game.Rendering
{
    /// <summary>
    /// Marks part of a building as belonging to a floor, for FloorVisibility. Use it on buildings that
    /// aren't under one of the scene's floor roots, such as houses placed on lots: put it on the roof
    /// object (or an upper storey) with Level 1, and its renderers hide and show with the second floor.
    ///
    /// Level is an index into FloorVisibility's floors (0 = ground floor). The player's current floor
    /// still comes from the scene's floor elevations, and a piece hides only when it is on a higher
    /// floor than the player and its bottom is more than the step allowance above their feet.
    /// </summary>
    [DisallowMultipleComponent]
    public class FloorLevel : MonoBehaviour
    {
        [Tooltip("Floor this object and its children belong to: 0 = ground floor, 1 = second floor (roofs), ...")]
        [SerializeField, Min(0)] private int level = 1;

        public int Level => level;

        /// <summary>
        /// Roofs (objects tagged "Roof") hide whenever the player is inside the building's footprint,
        /// whatever floor they're on; a roof should never block the view from indoors.
        /// </summary>
        public bool IsRoof => CompareTag("Roof");

        // Objects created after FloorVisibility starts (spawned at runtime) register themselves.
        private void Start()
        {
            if (FloorVisibility.Active != null) FloorVisibility.Active.Register(this);
        }
    }
}
