using System.Collections.Generic;
using UnityEngine;

namespace Game.Interaction
{
    /// <summary>
    /// Something the player can use with the context action button (gamepad A), e.g. a door
    /// they're standing next to. Implementers register with Interactables while enabled:
    ///
    ///     private void OnEnable()  => Interactables.Register(this);
    ///     private void OnDisable() => Interactables.Unregister(this);
    ///
    /// When several are in reach, the player uses the nearest one.
    /// </summary>
    public interface IInteractable
    {
        /// <summary>Short description of what interacting would do right now, e.g. "Open door".</summary>
        string InteractionName { get; }

        /// <summary>
        /// Can actor interact with this right now? If so, distance is how far away it is, used to pick
        /// the nearest when several are in reach.
        /// </summary>
        bool CanInteract(Transform actor, out float distance);

        void Interact(Transform actor);
    }

    /// <summary>Every enabled interactable in the scene.</summary>
    public static class Interactables
    {
        private static readonly List<IInteractable> all = new List<IInteractable>();

        public static void Register(IInteractable interactable)
        {
            if (!all.Contains(interactable))
            {
                all.Add(interactable);
            }
        }

        public static void Unregister(IInteractable interactable)
        {
            all.Remove(interactable);
        }

        /// <summary>The nearest interactable actor can use right now, or null if there are none.</summary>
        public static IInteractable FindNearest(Transform actor)
        {
            IInteractable best = null;
            float bestDistance = float.MaxValue;
            foreach (IInteractable interactable in all)
            {
                if (interactable.CanInteract(actor, out float distance) && distance < bestDistance)
                {
                    best = interactable;
                    bestDistance = distance;
                }
            }
            return best;
        }

        // Clears registrations left over from a previous play session when domain reload is disabled.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnPlay()
        {
            all.Clear();
        }
    }
}
