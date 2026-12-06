using UnityEngine;
using UnityEngine.InputSystem;

namespace Game.Player
{
    /// <summary>
    /// Fixed-angle follow camera. Looks down at the target from pitchAngle
    /// degrees, at distance metres along that line of sight, and smoothly
    /// pans to keep the target centred. The rotate actions orbit the camera
    /// around the target in 90 degree steps so the world on screen turns
    /// counter-clockwise (left) or clockwise (right).
    /// </summary>
    public class IsoCameraFollow : MonoBehaviour
    {
        [SerializeField] private Transform target;
        [Tooltip("Degrees below horizontal. 45 = classic three-quarter view, 90 = straight down.")]
        [SerializeField, Range(10f, 90f)] private float pitchAngle = 45f;
        [Tooltip("Starting compass direction the camera faces. 0 looks along world +Z; 45 gives an isometric diagonal.")]
        [SerializeField] private float yawAngle = 45f;
        [SerializeField, Min(1f)] private float distance = 15f;
        [Tooltip("Raises the point the camera aims at above the target's pivot (e.g. to chest height).")]
        [SerializeField] private float targetHeightOffset = 1f;
        [SerializeField] private float followSmoothTime = 0.15f;

        [Header("Orbit")]
        [Tooltip("Button action - InputSystem_Actions > Player/RotateCameraLeft (left shoulder).")]
        [SerializeField] private InputActionReference rotateLeftAction;
        [Tooltip("Button action - InputSystem_Actions > Player/RotateCameraRight (right shoulder).")]
        [SerializeField] private InputActionReference rotateRightAction;
        [SerializeField] private float rotationStepDegrees = 90f;
        [Tooltip("Seconds to swing to the new angle. 0 snaps instantly.")]
        [SerializeField, Min(0f)] private float rotationDuration = 0.25f;

        private Vector3 velocity;
        private float targetYaw;
        private float currentYaw;
        private float yawVelocity;
        private Transform focus;

        private void Awake()
        {
            targetYaw = yawAngle;
            currentYaw = yawAngle;
            ResolveFocus();
        }

        /// <summary>
        /// Follow a new target (e.g. a player spawned at runtime) and jump straight to it.
        /// </summary>
        public void SetTarget(Transform newTarget)
        {
            target = newTarget;
            ResolveFocus();
            velocity = Vector3.zero;
            if (target != null)
            {
                transform.rotation = ViewRotation;
                transform.position = DesiredPosition();
            }
        }

        // Always centre on the player's LookTarget when there is one. It sits on the player outside
        // look mode and glides back after it, so the camera pans with it instead of cutting over.
        private void ResolveFocus()
        {
            focus = target;
            if (target != null)
            {
                PlayerLookController lookController = target.GetComponent<PlayerLookController>();
                if (lookController != null && lookController.LookTarget != null)
                {
                    focus = lookController.LookTarget;
                }
            }
        }

        private void OnEnable()
        {
            if (rotateLeftAction != null)
            {
                rotateLeftAction.action.Enable();
                rotateLeftAction.action.performed += OnRotateLeft;
            }
            if (rotateRightAction != null)
            {
                rotateRightAction.action.Enable();
                rotateRightAction.action.performed += OnRotateRight;
            }
        }

        private void OnDisable()
        {
            if (rotateLeftAction != null)
            {
                rotateLeftAction.action.performed -= OnRotateLeft;
                rotateLeftAction.action.Disable();
            }
            if (rotateRightAction != null)
            {
                rotateRightAction.action.performed -= OnRotateRight;
                rotateRightAction.action.Disable();
            }
        }

        // In Unity (Y up, left-handed) increasing yaw orbits the camera clockwise seen from above,
        // which makes the world on screen turn counter-clockwise. The buttons are named for how the
        // world turns on screen: left shoulder spins it counter-clockwise, right shoulder clockwise.
        private void OnRotateLeft(InputAction.CallbackContext ctx) => targetYaw += rotationStepDegrees;
        private void OnRotateRight(InputAction.CallbackContext ctx) => targetYaw -= rotationStepDegrees;

        private void Start()
        {
            // Start already in position so the first frames don't sweep in from wherever the camera was placed.
            if (target != null)
            {
                transform.rotation = ViewRotation;
                transform.position = DesiredPosition();
            }
        }

        private void LateUpdate()
        {
            if (target == null)
            {
                return;
            }

            // targetYaw is never wrapped, so repeated presses keep spinning the same way instead of taking a shortcut back.
            currentYaw = rotationDuration > 0f
                ? Mathf.SmoothDamp(currentYaw, targetYaw, ref yawVelocity, rotationDuration)
                : targetYaw;

            transform.rotation = ViewRotation;

            // Orbit position is applied directly while turning so the swing stays a clean arc around the target;
            // SmoothDamp only handles panning after the target moves.
            Vector3 desiredPosition = DesiredPosition();
            bool isOrbiting = Mathf.Abs(targetYaw - currentYaw) > 0.01f;
            if (isOrbiting)
            {
                transform.position = desiredPosition;
                velocity = Vector3.zero; // no leftover pan momentum once the swing ends
            }
            else
            {
                transform.position = Vector3.SmoothDamp(transform.position, desiredPosition, ref velocity, followSmoothTime);
            }
        }

        private Quaternion ViewRotation => Quaternion.Euler(pitchAngle, currentYaw, 0f);

        private Vector3 DesiredPosition()
        {
            // Centre on the focus horizontally but keep the player's height so the view doesn't bob.
            Vector3 focusPoint = new Vector3(focus.position.x, target.position.y, focus.position.z);
            return focusPoint + Vector3.up * targetHeightOffset - (ViewRotation * Vector3.forward * distance);
        }
    }
}
