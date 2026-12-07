using System;
using System.Collections.Generic;
using Game.Interaction;
using Game.Items.UI;
using UnityEngine;

namespace Game.Items
{
    /// <summary>
    /// Puts an ItemContainer on a GameObject: cabinets, boxes, the player and monsters.
    ///
    /// While Searchable, it is an IInteractable like a door: the context action button ("Search Kitchen
    /// cabinet") opens the ContainerMenu of whoever pressed it. Untick Searchable for a container nobody
    /// else may open (the player's own) or not yet (a monster: MonsterAI makes it searchable when it dies).
    /// </summary>
    public class ContainerComponent : MonoBehaviour, IInteractable
    {
        [Serializable]
        public struct StartingItem
        {
            public ItemDefinition item;
            [Min(1)] public int count;
        }

        [Tooltip("Shown in the menu and messages, e.g. \"Kitchen cabinet\".")]
        [SerializeField] private string displayName = "Container";
        [Tooltip("Total encumbrance it holds (steps of 0.1).")]
        [SerializeField, Min(0.1f)] private float capacity = 10f;
        [Tooltip("Hard: refuses items past capacity (world containers, monsters). Soft: takes them anyway (the player, " +
                 "who is slowed instead).")]
        [SerializeField] private ContainerLimit limit = ContainerLimit.Hard;
        [Tooltip("Items it holds when the scene starts.")]
        [SerializeField] private List<StartingItem> startingItems = new List<StartingItem>();

        [Header("Searching")]
        [Tooltip("Whether others can open it with the context action button. Off for the player's own container, and " +
                 "for a monster until it dies.")]
        [SerializeField] private bool searchable = true;
        [Tooltip("Where the searcher must stand near. Defaults to this object.")]
        [SerializeField] private Transform interactionPoint;
        [Tooltip("How close the searcher must be to the interaction point (m, ignoring height).")]
        [SerializeField, Min(0.1f)] private float interactRange = 1.5f;

        private static readonly List<ContainerComponent> searchableContainers = new List<ContainerComponent>();

        /// <summary>Every enabled, searchable container in the scene.</summary>
        public static IReadOnlyList<ContainerComponent> SearchableContainers => searchableContainers;

        /// <summary>Raised when a container becomes searchable or stops being so (e.g. a monster dies).</summary>
        public static event Action OnSearchableContainersChanged;

        private ItemContainer container;

        /// <summary>The items. Created (with the starting items) the first time anything asks, even before Awake.</summary>
        public ItemContainer Container
        {
            get
            {
                if (container == null)
                {
                    CreateContainer();
                }
                return container;
            }
        }

        public string DisplayName => displayName;

        public float InteractRange => interactRange;

        public Vector3 InteractionPosition => interactionPoint != null ? interactionPoint.position : transform.position;

        public bool Searchable
        {
            get => searchable;
            set
            {
                if (searchable == value)
                {
                    return;
                }
                searchable = value;
                UpdateRegistration();
            }
        }

        public string InteractionName => "Search " + displayName;

        private void Awake()
        {
            if (container == null)
            {
                CreateContainer();
            }
        }

        private void CreateContainer()
        {
            capacity = Encumbrances.Round(capacity);
            container = new ItemContainer(displayName, capacity, limit);

            foreach (StartingItem start in startingItems)
            {
                if (start.item == null)
                {
                    continue;
                }
                for (int i = 0; i < Mathf.Max(1, start.count); i++)
                {
                    container.Add(new ItemInstance(start.item));
                }
            }

            if (container.IsOverCapacity)
            {
                Debug.LogWarning($"{name}: starting items ({container.EncumbranceText}) are over capacity.", this);
            }
        }

        private void OnEnable()
        {
            UpdateRegistration();
        }

        private void OnDisable()
        {
            Interactables.Unregister(this);
            if (searchableContainers.Remove(this))
            {
                OnSearchableContainersChanged?.Invoke();
            }
        }

        private void UpdateRegistration()
        {
            if (!isActiveAndEnabled)
            {
                return;
            }

            bool changed;
            if (searchable)
            {
                Interactables.Register(this);
                changed = !searchableContainers.Contains(this);
                if (changed)
                {
                    searchableContainers.Add(this);
                }
            }
            else
            {
                Interactables.Unregister(this);
                changed = searchableContainers.Remove(this);
            }

            if (changed)
            {
                OnSearchableContainersChanged?.Invoke();
            }
        }

        /// <summary>Flat distance from actor to the interaction point.</summary>
        public float DistanceTo(Transform actor)
        {
            Vector3 offset = actor.position - InteractionPosition;
            offset.y = 0f;
            return offset.magnitude;
        }

        public bool IsInReach(Transform actor, float extra = 0f)
        {
            return actor != null && DistanceTo(actor) <= interactRange + extra;
        }

        public bool CanInteract(Transform actor, out float distance)
        {
            distance = DistanceTo(actor);
            return searchable
                && distance <= interactRange
                && !actor.IsChildOf(transform)
                && actor.GetComponentInParent<ContainerMenu>() != null;
        }

        public void Interact(Transform actor)
        {
            ContainerMenu menu = actor.GetComponentInParent<ContainerMenu>();
            if (menu != null)
            {
                menu.Open(this);
            }
        }

        // Clears registrations left over from a previous play session when domain reload is disabled.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnPlay()
        {
            searchableContainers.Clear();
            OnSearchableContainersChanged = null;
        }

        private void OnDrawGizmosSelected()
        {
            if (!searchable)
            {
                return;
            }
            Gizmos.color = new Color(1f, 0.8f, 0.2f, 0.8f);
            Vector3 center = InteractionPosition;
            const int segments = 32;
            Vector3 previous = center + new Vector3(interactRange, 0f, 0f);
            for (int i = 1; i <= segments; i++)
            {
                float a = i / (float)segments * Mathf.PI * 2f;
                Vector3 next = center + new Vector3(Mathf.Cos(a) * interactRange, 0f, Mathf.Sin(a) * interactRange);
                Gizmos.DrawLine(previous, next);
                previous = next;
            }
        }
    }
}
