using UnityEngine;
using UnityEngine.InputSystem;

namespace Game.Player
{
    /// <summary>
    /// Look mode: while the LookMode action is held, the aim stick pushes the
    /// LookTarget around the player (camera-relative, clamped to maxLookDistance).
    /// PlayerAgentController faces it and IsoCameraFollow tracks it. On release the
    /// LookTarget glides back to its resting spot on the player.
    ///
    /// LookTarget should be a child of the player. Its world position is written
    /// directly during look mode, so turning the player to face it doesn't drag it around.
    /// </summary>
    [DefaultExecutionOrder(100)] // after PlayerAgentController moves/turns the player, so the target is placed last
    public class PlayerLookController : MonoBehaviour
    {
        [Header("Input")]
        [Tooltip("Button action - InputSystem_Actions > Player/LookMode (left trigger).")]
        [SerializeField] private InputActionReference lookModeAction;
        [Tooltip("Vector2 action - InputSystem_Actions > Player/LookAim (right stick).")]
        [SerializeField] private InputActionReference lookAimAction;
        [Tooltip("Aim stick is relative to this camera's facing. Defaults to Camera.main.")]
        [SerializeField] private Transform cameraTransform;

        [Header("Look Target")]
        [SerializeField] private Transform lookTarget;
        [Tooltip("Speed the LookTarget moves at full stick deflection (m/s).")]
        [SerializeField] private float aimSpeed = 8f;
        [Tooltip("How far from the player the LookTarget can be pushed (m).")]
        [SerializeField] private float maxLookDistance = 10f;
        [Tooltip("Seconds for the LookTarget to glide back to the player after leaving look mode.")]
        [SerializeField, Min(0.01f)] private float returnSmoothTime = 0.1f;

        private Vector3 restLocalPosition;
        private Vector3 lookOffset; // horizontal, world space, from player to LookTarget
        private Vector3 returnVelocity;
        private bool isReturning;

        public bool IsLooking { get; private set; }
        public Transform LookTarget => lookTarget;

        private void Awake()
        {
            if (lookTarget != null)
            {
                restLocalPosition = lookTarget.localPosition;
                if (!lookTarget.IsChildOf(transform))
                {
                    Debug.LogWarning($"{name}: LookTarget should be a child of the player so it rests on it outside look mode.", this);
                }
            }

            if (cameraTransform == null && Camera.main != null)
            {
                cameraTransform = Camera.main.transform;
            }
        }

        private void OnEnable()
        {
            lookModeAction.action.Enable();
            lookAimAction.action.Enable();
        }

        private void OnDisable()
        {
            lookModeAction.action.Disable();
            lookAimAction.action.Disable();
        }

        private void Update()
        {
            if (lookTarget == null)
            {
                return;
            }

            bool lookHeld = lookModeAction.action.IsPressed();

            if (lookHeld && !IsLooking)
            {
                EnterLookMode();
            }
            else if (!lookHeld && IsLooking)
            {
                IsLooking = false;
                isReturning = true;
                returnVelocity = Vector3.zero;
            }

            if (IsLooking)
            {
                UpdateAim();
                PlaceLookTarget();
            }
            else if (isReturning)
            {
                UpdateReturn();
            }
        }

        private void EnterLookMode()
        {
            IsLooking = true;
            isReturning = false;

            // Start from wherever the target currently is so there's no jump.
            lookOffset = lookTarget.position - transform.position;
            lookOffset.y = 0f;
        }

        private void UpdateAim()
        {
            Vector2 input = Vector2.ClampMagnitude(lookAimAction.action.ReadValue<Vector2>(), 1f);

            Vector3 forward = cameraTransform != null ? cameraTransform.forward : Vector3.forward;
            Vector3 right = cameraTransform != null ? cameraTransform.right : Vector3.right;
            forward.y = 0f;
            right.y = 0f;
            forward.Normalize();
            right.Normalize();

            Vector3 aimDirection = (forward * input.y) + (right * input.x);
            lookOffset += aimDirection * aimSpeed * Time.deltaTime;
            lookOffset = Vector3.ClampMagnitude(lookOffset, maxLookDistance);
        }

        private void UpdateReturn()
        {
            Vector3 restOffset = transform.TransformVector(restLocalPosition);
            restOffset.y = 0f;

            lookOffset = Vector3.SmoothDamp(lookOffset, restOffset, ref returnVelocity, returnSmoothTime);

            if ((lookOffset - restOffset).sqrMagnitude < 0.0001f)
            {
                isReturning = false;
                lookTarget.localPosition = restLocalPosition; // back to riding along as a child
                return;
            }

            PlaceLookTarget();
        }

        private void PlaceLookTarget()
        {
            float restHeight = transform.TransformPoint(restLocalPosition).y;
            Vector3 position = transform.position + lookOffset;
            position.y = restHeight;
            lookTarget.position = position;
        }
    }
}
