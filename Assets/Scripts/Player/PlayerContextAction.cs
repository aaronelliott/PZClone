using Game.Interaction;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Game.Player
{
    /// <summary>
    /// On each press of the ContextAction action (gamepad A), interacts with the nearest
    /// IInteractable in reach right now (e.g. a Door the player is standing near); failing that,
    /// climbs the fence the player is facing (PlayerAgentController.TryClimbFence); otherwise
    /// reports that nothing is in reach.
    /// </summary>
    public class PlayerContextAction : MonoBehaviour
    {
        [Tooltip("Button action - InputSystem_Actions > Player/ContextAction (gamepad A).")]
        [SerializeField] private InputActionReference contextAction;

        private PlayerAgentController agentController;

        private void Awake()
        {
            agentController = GetComponent<PlayerAgentController>();
        }

        private void OnEnable()
        {
            if (contextAction == null)
            {
                Debug.LogWarning($"{name}: PlayerContextAction has no Context Action assigned.", this);
                return;
            }
            contextAction.action.Enable();
            contextAction.action.performed += OnContextAction;
        }

        private void OnDisable()
        {
            if (contextAction == null)
            {
                return;
            }
            contextAction.action.performed -= OnContextAction;
            contextAction.action.Disable();
        }

        private void OnContextAction(InputAction.CallbackContext ctx)
        {
            if (agentController != null && agentController.IsClimbing)
            {
                return; // busy climbing
            }
            if (!TryInteract() && (agentController == null || !agentController.TryClimbFence()))
            {
                Debug.Log("Nothing to interact with.", this);
            }
        }

        /// <summary>The input actions asset the context action belongs to (used by menus to find their own actions).</summary>
        public InputActionAsset ActionAsset =>
            contextAction != null && contextAction.action != null ? contextAction.action.actionMap?.asset : null;

        /// <summary>What the button would interact with right now, or null. Handy for an on-screen prompt.</summary>
        public IInteractable AvailableInteractable => Interactables.FindNearest(transform);

        /// <summary>Interacts with the nearest interactable in reach. Returns false if there was none.</summary>
        private bool TryInteract()
        {
            IInteractable interactable = AvailableInteractable;
            if (interactable == null)
            {
                return false;
            }

            interactable.Interact(transform);
            return true;
        }
    }
}
