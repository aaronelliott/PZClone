using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Game.Rendering
{
    /// <summary>
    /// Hides building floors above the player so they don't block the view.
    ///
    /// Floors are listed bottom to top, each a root object plus the height of its walking surface.
    /// The player is on the highest floor whose elevation their feet have reached. Floors at or below
    /// that are fully shown. On higher floors a renderer stays visible only if its bottom is within
    /// stepAllowance of the player's feet, so the stairs they're about to climb appear as they reach
    /// them while the slab, walls and props up there stay hidden until they arrive.
    ///
    /// Buildings that aren't under a floor root (houses placed on lots) mark their upper parts with a
    /// FloorLevel component instead; those renderers are handled the same way, on the floor it names.
    ///
    /// With "Only When Indoors" on, upper parts hide only while the player is inside them: each floor
    /// root and each FloorLevel has a footprint (the ground area its meshes cover, measured in their
    /// own space so turned buildings work), and its parts hide only while the player's feet are within
    /// that footprint. Outdoors every roof and upper floor stays visible; inside a house only that
    /// house's roof or upper floors disappear.
    ///
    /// Roofs (FloorLevel objects tagged "Roof") hide whenever the player is inside their footprint,
    /// on any floor, regardless of height.
    ///
    /// Only renderers are switched; colliders keep working so agents can still walk up there.
    /// </summary>
    public class FloorVisibility : MonoBehaviour
    {
        [Serializable]
        public class Floor
        {
            [Tooltip("Parent of everything on this floor.")]
            public Transform root;
            [Tooltip("World height of this floor's walking surface.")]
            public float elevation;
        }

        [Tooltip("Whose feet decide the current floor (the player's root, which sits at their feet).")]
        [SerializeField] private Transform player;
        [Tooltip("Bottom to top.")]
        [SerializeField] private List<Floor> floors = new List<Floor>();
        [Tooltip("The player counts as on a floor once their feet are within this distance below its elevation.")]
        [SerializeField, Min(0f)] private float floorSnap = 0.5f;
        [Tooltip("On a higher floor, pieces whose bottom is no more than this above the player's feet stay " +
                 "visible (e.g. the next flight of stairs).")]
        [SerializeField, Min(0f)] private float stepAllowance = 1.5f;
        [Tooltip("Hidden floors still cast shadows, so lighting below doesn't change when they hide.")]
        [SerializeField] private bool hiddenFloorsCastShadows = true;
        [Tooltip("Hide a building's upper floors and roof only while the player is inside it (under its footprint). " +
                 "Off: hide every upper floor above the player wherever they are.")]
        [SerializeField] private bool onlyWhenIndoors = true;
        [Tooltip("Shrinks each footprint by this much on every side, so standing just under the eaves outside " +
                 "doesn't count as indoors.")]
        [SerializeField, Min(0f)] private float indoorMargin = 0.3f;

        private class Entry
        {
            public Renderer renderer;
            public Group group;
            public int floor;
            public float bottom;
            public ShadowCastingMode shadowMode;
            public bool wasEnabled;
            public bool hidden;
        }

        /// <summary>The parts registered together (one floor root or one FloorLevel), and the ground they cover.</summary>
        private class Group
        {
            public readonly List<Renderer> areas = new List<Renderer>();
            public bool playerInside;
            /// <summary>A roof: hidden whenever the player is inside its footprint, on any floor.</summary>
            public bool isRoof;
        }

        private readonly List<Entry> entries = new List<Entry>();
        private readonly List<Group> groups = new List<Group>();
        private readonly HashSet<Renderer> registered = new HashSet<Renderer>();

        /// <summary>True while the player is inside the footprint of at least one building's upper parts.</summary>
        public bool PlayerIndoors { get; private set; }

        /// <summary>Index into the floors list of the floor the player is on, or -1 with no player.</summary>
        public int CurrentFloor { get; private set; } = -1;

        /// <summary>Whose feet decide the current floor. Set at runtime by LevelSetup.</summary>
        public Transform Player
        {
            get => player;
            set => player = value;
        }

        /// <summary>The enabled FloorVisibility in the scene, if any. Characters ask it whether to hide.</summary>
        public static FloorVisibility Active { get; private set; }

        /// <summary>
        /// True if something standing at this world height is on a floor that's hidden right now, so a
        /// character there should be hidden too. Uses the same rule as the floor's own pieces.
        /// </summary>
        public bool IsHiddenAt(float feetHeight)
        {
            if (player == null)
            {
                return false;
            }

            if (onlyWhenIndoors && !PlayerIndoors)
            {
                return false;
            }

            float playerFeet = player.position.y;
            return FloorAt(feetHeight) > FloorAt(playerFeet) && feetHeight > playerFeet + stepAllowance;
        }

        // Highest floor whose elevation this height has reached (within floorSnap).
        private int FloorAt(float y)
        {
            for (int i = floors.Count - 1; i > 0; i--)
            {
                if (y >= floors[i].elevation - floorSnap)
                {
                    return i;
                }
            }
            return 0;
        }

        private void OnEnable()
        {
            Active = this;
        }

        private void Awake()
        {
            for (int i = 0; i < floors.Count; i++)
            {
                if (floors[i].root == null)
                {
                    continue;
                }

                AddRenderers(floors[i].root, i);
            }

            // Buildings outside the floor roots (e.g. houses on lots) mark their floors with FloorLevel.
            foreach (FloorLevel level in FindObjectsByType<FloorLevel>(FindObjectsInactive.Include))
            {
                if (level.gameObject.scene == gameObject.scene)
                {
                    Register(level);
                }
            }
        }

        /// <summary>
        /// Adds a FloorLevel's renderers, on its floor. Safe to call more than once; renderers already
        /// handled (through a floor root or an earlier call) are skipped.
        /// </summary>
        public void Register(FloorLevel level)
        {
            if (level != null)
            {
                AddRenderers(level.transform, level.Level, level.IsRoof);
            }
        }

        private void AddRenderers(Transform root, int floor, bool isRoof = false)
        {
            var group = new Group { isRoof = isRoof };
            foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
            {
                if (!registered.Add(r))
                {
                    continue;
                }

                group.areas.Add(r);
                entries.Add(new Entry
                {
                    renderer = r,
                    group = group,
                    floor = floor,
                    bottom = r.bounds.min.y,
                    shadowMode = r.shadowCastingMode,
                    wasEnabled = r.enabled,
                });
            }

            if (group.areas.Count > 0)
            {
                groups.Add(group);
            }
        }

        private void LateUpdate()
        {
            if (player == null)
            {
                return;
            }

            Vector3 feetPosition = player.position;
            float feet = feetPosition.y;
            CurrentFloor = FloorAt(feet);

            PlayerIndoors = false;
            foreach (Group g in groups)
            {
                g.playerInside = IsUnder(g, feetPosition);
                PlayerIndoors |= g.playerInside;
            }

            foreach (Entry e in entries)
            {
                bool above = e.floor > CurrentFloor && e.bottom > feet + stepAllowance;
                bool hide = e.group.isRoof
                    ? e.group.playerInside || (above && !onlyWhenIndoors)
                    : above && (!onlyWhenIndoors || e.group.playerInside);
                SetHidden(e, hide);
            }
        }

        /// <summary>
        /// True if the point is within the ground area covered by any of the group's meshes, measured in
        /// each mesh's own space (so a turned building's footprint stays tight) and shrunk by indoorMargin.
        /// Height is ignored: the floor/roof is above the player by definition.
        /// </summary>
        private bool IsUnder(Group g, Vector3 point)
        {
            foreach (Renderer r in g.areas)
            {
                if (r == null)
                {
                    continue;
                }

                Transform t = r.transform;
                Vector3 local = t.InverseTransformPoint(point);
                Bounds b = r.localBounds;
                Vector3 scale = t.lossyScale;

                // Test the two mesh axes that lie flat; the third points up (meshes imported from
                // Blender are sometimes turned so their own Z is up).
                Vector3 up = t.InverseTransformDirection(Vector3.up);
                int vertical = Mathf.Abs(up.x) > Mathf.Abs(up.y)
                    ? (Mathf.Abs(up.x) > Mathf.Abs(up.z) ? 0 : 2)
                    : (Mathf.Abs(up.y) > Mathf.Abs(up.z) ? 1 : 2);

                bool inside = true;
                for (int axis = 0; axis < 3 && inside; axis++)
                {
                    if (axis == vertical)
                    {
                        continue;
                    }
                    float margin = indoorMargin / Mathf.Max(Mathf.Abs(scale[axis]), 1e-4f);
                    inside = local[axis] > b.min[axis] + margin && local[axis] < b.max[axis] - margin;
                }
                if (inside)
                {
                    return true;
                }
            }
            return false;
        }

        private void OnDisable()
        {
            if (Active == this)
            {
                Active = null;
            }

            foreach (Entry e in entries)
            {
                SetHidden(e, false);
            }
        }

        private void SetHidden(Entry e, bool hide)
        {
            if (e.hidden == hide || e.renderer == null)
            {
                return;
            }

            e.hidden = hide;
            if (hiddenFloorsCastShadows && e.shadowMode != ShadowCastingMode.Off)
            {
                // Leave enabled but draw only into shadow maps.
                e.renderer.shadowCastingMode = hide ? ShadowCastingMode.ShadowsOnly : e.shadowMode;
            }
            else
            {
                e.renderer.enabled = !hide && e.wasEnabled;
            }
        }
    }
}
