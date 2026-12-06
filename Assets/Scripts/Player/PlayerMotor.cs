using UnityEngine;
using UnityEngine.InputSystem;

namespace Game.Player
{
    public enum MovementState { Sneak, Walk, Run, Sprint }

    /// <summary>
    /// CharacterController-driven movement with four states (Sneak/Walk/Run/Sprint).
    /// Crouch overrides to Sneak. Otherwise stick magnitude separates Walk/Run
    /// (useful on gamepad; keyboard will mostly read as full magnitude = Run).
    /// Sprint is layered on top via tap-to-toggle or hold, RDR2-style.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class PlayerMotor : MonoBehaviour
    {
        [Header("Input")]
        [SerializeField] private InputActionReference moveAction;
        [SerializeField] private InputActionReference sprintAction;
        [SerializeField] private InputActionReference crouchAction;
        [SerializeField] private Transform cameraTransform;

        [Header("Speeds (m/s)")]
        [SerializeField] private float sneakSpeed = 1.2f;
        [SerializeField] private float walkSpeed = 2.5f;
        [SerializeField] private float runSpeed = 4.5f;
        [SerializeField] private float sprintSpeed = 7f;

        [Header("Movement Feel")]
        [Tooltip("Stick magnitude at/above this is treated as Run instead of Walk.")]
        [SerializeField] private float walkToRunStickThreshold = 0.6f;
        [SerializeField] private float rotationSpeedDegreesPerSecond = 540f;
        [SerializeField] private float gravity = -20f;

        [Header("Sprint Input")]
        [Tooltip("A Sprint press shorter than this toggles sprint on/off (tap-to-sprint). Holding longer than this sprints only while held.")]
        [SerializeField] private float sprintTapMaxDuration = 0.25f;

        private CharacterController controller;
        private Vector2 moveInput;
        private bool crouchHeld;
        private bool sprintHeld;
        private bool sprintToggledOn;
        private float sprintPressStartTime = -1f;
        private float verticalVelocity;

        public MovementState CurrentState { get; private set; } = MovementState.Walk;
        public event System.Action<MovementState> OnMovementStateChanged;

        private void Awake()
        {
            controller = GetComponent<CharacterController>();
        }

        private void OnEnable()
        {
            moveAction.action.Enable();
            sprintAction.action.Enable();
            crouchAction.action.Enable();

            sprintAction.action.started += OnSprintStarted;
            sprintAction.action.canceled += OnSprintCanceled;
        }

        private void OnDisable()
        {
            sprintAction.action.started -= OnSprintStarted;
            sprintAction.action.canceled -= OnSprintCanceled;

            moveAction.action.Disable();
            sprintAction.action.Disable();
            crouchAction.action.Disable();
        }

        private void OnSprintStarted(InputAction.CallbackContext ctx)
        {
            sprintHeld = true;
            sprintPressStartTime = Time.time;
        }

        private void OnSprintCanceled(InputAction.CallbackContext ctx)
        {
            sprintHeld = false;
            float heldDuration = Time.time - sprintPressStartTime;

            if (heldDuration <= sprintTapMaxDuration)
            {
                sprintToggledOn = !sprintToggledOn; // quick tap: toggle persistent sprint
            }
            else
            {
                sprintToggledOn = false; // was a hold: stop the moment it's released
            }
        }

        private void Update()
        {
            moveInput = moveAction.action.ReadValue<Vector2>();
            crouchHeld = crouchAction.action.IsPressed();

            Vector3 moveDirection = CalculateCameraRelativeDirection(moveInput);
            MovementState newState = ResolveMovementState(moveInput.magnitude);

            if (newState != CurrentState)
            {
                CurrentState = newState;
                OnMovementStateChanged?.Invoke(CurrentState);
            }

            ApplyMovement(moveDirection, SpeedForState(CurrentState));
            FaceMovementDirection(moveDirection);
        }

        private Vector3 CalculateCameraRelativeDirection(Vector2 input)
        {
            Vector3 forward = cameraTransform != null ? cameraTransform.forward : Vector3.forward;
            Vector3 right = cameraTransform != null ? cameraTransform.right : Vector3.right;
            forward.y = 0f;
            right.y = 0f;
            forward.Normalize();
            right.Normalize();

            return (forward * input.y) + (right * input.x);
        }

        private MovementState ResolveMovementState(float stickMagnitude)
        {
            if (crouchHeld)
            {
                return MovementState.Sneak;
            }

            if (stickMagnitude < 0.05f)
            {
                return MovementState.Walk; // idle defaults to Walk's pose/speed (speed is ~0 anyway)
            }

            bool sprinting = sprintToggledOn || (sprintHeld && (Time.time - sprintPressStartTime) > sprintTapMaxDuration);
            if (sprinting)
            {
                return MovementState.Sprint;
            }

            return stickMagnitude >= walkToRunStickThreshold ? MovementState.Run : MovementState.Walk;
        }

        private float SpeedForState(MovementState state)
        {
            switch (state)
            {
                case MovementState.Sneak: return sneakSpeed;
                case MovementState.Walk: return walkSpeed;
                case MovementState.Run: return runSpeed;
                case MovementState.Sprint: return sprintSpeed;
                default: return walkSpeed;
            }
        }

        private void ApplyMovement(Vector3 direction, float speed)
        {
            if (controller.isGrounded)
            {
                verticalVelocity = -0.5f; // small downward value keeps isGrounded reliable
            }
            else
            {
                verticalVelocity += gravity * Time.deltaTime;
            }

            Vector3 motion = direction.normalized * speed;
            motion.y = verticalVelocity;
            controller.Move(motion * Time.deltaTime);
        }

        private void FaceMovementDirection(Vector3 direction)
        {
            if (direction.sqrMagnitude < 0.0001f)
            {
                return;
            }

            Quaternion targetRotation = Quaternion.LookRotation(direction.normalized, Vector3.up);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, targetRotation, rotationSpeedDegreesPerSecond * Time.deltaTime);
        }
    }
}
