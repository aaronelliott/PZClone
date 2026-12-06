using Game.Items;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;

namespace Game.Player
{
    /// <summary>
    /// Stick-driven movement constrained to the baked NavMesh. Input is fed to
    /// NavMeshAgent.Move, which slides along NavMesh edges instead of leaving the
    /// walkable area, and snaps the agent to the NavMesh surface height (so
    /// terrain slopes and stairs work without gravity). No pathfinding is used.
    ///
    /// Fence climbing: TryClimbFence (called by PlayerContextAction on the action button)
    /// climbs the fence the player is standing at and facing. Fences are found through the
    /// carving NavMeshObstacle box on every fence segment tagged Climbable Fence Tag (the tag can be
    /// on the obstacle's object or a parent), so the fence needs no collider. The player is lined up square
    /// to the fence, the NavMeshAgent is switched off and the climb clip's root motion carries the
    /// player over; then the agent is put back on the NavMesh on the far side.
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent))]
    public class PlayerAgentController : MonoBehaviour
    {
        [Header("Input")]
        [Tooltip("Vector2 action - use InputSystem_Actions > Player/Move (bound to the left stick).")]
        [SerializeField] private InputActionReference moveAction;
        [Tooltip("Movement is relative to this camera's facing. Defaults to Camera.main.")]
        [SerializeField] private Transform cameraTransform;

        [Header("Movement")]
        [Tooltip("Speed at full stick deflection. Partial deflection moves proportionally slower.")]
        [SerializeField] private float maxSpeed = 4.5f;
        [SerializeField] private float rotationSpeedDegreesPerSecond = 720f;

        [Header("Encumbrance")]
        [Tooltip("Carrying more than the capacity of the player's own container (ContainerComponent) slows them in " +
                 "proportion to how far over they are. This is their speed, as a fraction of normal, when carrying twice " +
                 "their capacity.")]
        [SerializeField, Range(0f, 1f)] private float speedAtDoubleCapacity = 0.5f;
        [Tooltip("The slowest they get, however much they carry (fraction of normal speed).")]
        [SerializeField, Range(0f, 1f)] private float minimumEncumberedSpeed = 0.3f;

        [Header("Fence Climbing")]
        [Tooltip("Tag of climbable fences: a box NavMeshObstacle on an object with this tag, or under one, is a fence " +
                 "the climb clip goes over.")]
        [SerializeField] private string climbableFenceTag = "Fence_2m";
        [Tooltip("Animator state (base layer) that plays the climb clip. Its root motion moves the player over the fence.")]
        [SerializeField] private string climbState = "player_climb_2m_fence";
        [Tooltip("The player can climb when their feet are at most this far from the middle of the fence (m).")]
        [SerializeField, Min(0.1f)] private float climbReach = 1f;
        [Tooltip("How far the player may be turned away from facing the fence straight on and still climb (degrees).")]
        [SerializeField, Range(0f, 90f)] private float climbMaxFacingAngle = 50f;
        [Tooltip("Where the climb starts: the player is lined up this far in front of the fence before the clip plays (m).")]
        [SerializeField, Min(0f)] private float climbStartDistance = 0.8f;
        [Tooltip("How far forward the climb clip carries the player in total (m). Used to check for ground on the far " +
                 "side before climbing, and as the landing spot if the clip's root motion doesn't move the player.")]
        [SerializeField, Min(0.1f)] private float climbForwardDistance = 1.665f;
        [Tooltip("How far from the landing spot to look for NavMesh to put the player back on (m).")]
        [SerializeField, Min(0.1f)] private float climbLandingSearchRadius = 1f;
        [Tooltip("Cross-fade into the climb state (s).")]
        [SerializeField, Min(0f)] private float climbBlendTime = 0.1f;

        // If the Animator hasn't entered the climb state this long after it was asked to, give up.
        private const float ClimbStartTimeout = 0.25f;

        private NavMeshAgent agent;
        private Animator animator;
        private PlayerLookController lookController;
        private PlayerCombat combat;
        private PlayerStealth stealth;
        private ContainerComponent carried;

        private int climbStateHash;
        private bool climbing;
        private bool climbEntered;   // the Animator has reached the climb state
        private float climbStartedAt;
        private Vector3 climbStartPosition;
        private Vector3 climbDirection;  // flat, from the start side to the far side
        private Vector3 climbFenceCenter;

        /// <summary>True from the start of a fence climb until the player is back on the NavMesh.</summary>
        public bool IsClimbing => climbing;

        private void Awake()
        {
            agent = GetComponent<NavMeshAgent>();
            agent.updateRotation = false; // we face the stick direction ourselves
            animator = GetComponentInChildren<Animator>();
            lookController = GetComponent<PlayerLookController>();
            combat = GetComponent<PlayerCombat>();
            stealth = GetComponent<PlayerStealth>();
            carried = GetComponent<ContainerComponent>();

            climbStateHash = Animator.StringToHash(climbState);
            if (animator != null && !animator.HasState(0, climbStateHash))
            {
                Debug.LogWarning($"{name}: Animator has no base-layer state '{climbState}', so fences can't be climbed.", this);
            }

            if (cameraTransform == null && Camera.main != null)
            {
                cameraTransform = Camera.main.transform;
            }
        }

        private void OnEnable()
        {
            moveAction.action.Enable();
        }

        private void OnDisable()
        {
            moveAction.action.Disable();
        }

        private void Update()
        {
            if (climbing)
            {
                return; // root motion moves the player; see OnAnimatorMove and LateUpdate
            }

            // Rooted in place (no moving or turning) during a combat move until its UnlockMovement event.
            if (combat != null && combat.IsMovementLocked)
            {
                return;
            }

            Vector2 input = Vector2.ClampMagnitude(moveAction.action.ReadValue<Vector2>(), 1f);
            Vector3 moveDirection = CalculateCameraRelativeDirection(input);
            bool isMoving = moveDirection.sqrMagnitude >= 0.0001f;

            if (isMoving)
            {
                float speed = maxSpeed
                    * (stealth != null ? stealth.CurrentSpeedMultiplier : 1f)
                    * EncumbranceSpeedMultiplier;
                agent.Move(moveDirection * speed * Time.deltaTime);
            }

            // In look mode the player keeps facing the LookTarget, even while walking (strafing).
            if (lookController != null && lookController.IsLooking)
            {
                Vector3 toLookTarget = lookController.LookTarget.position - transform.position;
                toLookTarget.y = 0f;
                if (toLookTarget.sqrMagnitude > 0.01f)
                {
                    FaceDirection(toLookTarget);
                }
            }
            else if (isMoving)
            {
                FaceDirection(moveDirection);
            }
        }

        /// <summary>
        /// 1 at or under capacity. Over it, falls in proportion to how far over (to Speed At Double Capacity at
        /// twice the capacity), but never below Minimum Encumbered Speed.
        /// </summary>
        public float EncumbranceSpeedMultiplier
        {
            get
            {
                if (carried == null || carried.Container == null || carried.Container.Capacity <= 0f)
                {
                    return 1f;
                }
                float load = carried.Container.TotalEncumbrance / carried.Container.Capacity;
                if (load <= 1f + Encumbrances.Epsilon)
                {
                    return 1f;
                }
                float multiplier = 1f - (1f - speedAtDoubleCapacity) * (load - 1f);
                return Mathf.Max(minimumEncumberedSpeed, multiplier);
            }
        }

        private Vector3 CalculateCameraRelativeDirection(Vector2 input)
        {
            Vector3 forward = cameraTransform != null ? cameraTransform.forward : Vector3.forward;
            Vector3 right = cameraTransform != null ? cameraTransform.right : Vector3.right;
            forward.y = 0f;
            right.y = 0f;
            forward.Normalize();
            right.Normalize();

            // Not normalized: keeps the stick's magnitude so a light push walks slowly.
            return (forward * input.y) + (right * input.x);
        }

        private void FaceDirection(Vector3 direction)
        {
            Quaternion targetRotation = Quaternion.LookRotation(direction, Vector3.up);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, targetRotation, rotationSpeedDegreesPerSecond * Time.deltaTime);
        }

        // ---------------------------------------------------------------- fence climbing

        /// <summary>
        /// Climbs the fence the player is standing at and facing, if there is one and the player is free
        /// to (not mid-move, no weapon raised, ground on the far side). Returns false if not.
        /// </summary>
        public bool TryClimbFence()
        {
            if (climbing || animator == null || !agent.enabled || !agent.isOnNavMesh || !animator.HasState(0, climbStateHash))
            {
                return false;
            }
            if (combat != null && (combat.IsPerformingMove || combat.IsInStance))
            {
                return false;
            }

            if (!FindFacedFence(out Vector3 fenceCenter, out Vector3 direction, out string whyNot))
            {
                Debug.Log($"Can't climb: {whyNot}", this);
                return false;
            }

            // Line up square to the fence, at the distance the clip expects.
            Vector3 start = fenceCenter - direction * climbStartDistance;
            start.y = transform.position.y;

            // Don't climb into somewhere the player couldn't walk (e.g. a fence backing onto a wall).
            Vector3 expectedLanding = start + direction * climbForwardDistance;
            if (!FindLanding(expectedLanding, fenceCenter, direction, out _))
            {
                Debug.Log("Can't climb: no ground to land on beyond the fence.", this);
                return false;
            }

            climbing = true;
            climbEntered = false;
            climbStartedAt = Time.time;
            climbStartPosition = start;
            climbDirection = direction;
            climbFenceCenter = fenceCenter;

            agent.enabled = false; // the agent would pin the player to the NavMesh on this side
            transform.SetPositionAndRotation(start, Quaternion.LookRotation(direction, Vector3.up));
            animator.CrossFadeInFixedTime(climbStateHash, climbBlendTime, 0);
            return true;
        }

        /// <summary>
        /// The fence segment nearest the player that they are standing at and facing: the point on its
        /// centre line level with the player, and the flat direction across it away from the player.
        /// </summary>
        private bool FindFacedFence(out Vector3 fenceCenter, out Vector3 direction, out string whyNot)
        {
            fenceCenter = default;
            direction = default;

            int fenceCount = 0, inReachCount = 0;
            float nearest = float.MaxValue;

            Vector3 feet = transform.position;
            Vector3 forward = transform.forward;
            forward.y = 0f;
            forward.Normalize();
            float minFacingDot = Mathf.Cos(climbMaxFacingAngle * Mathf.Deg2Rad);
            float bestDistance = float.MaxValue;

            foreach (NavMeshObstacle obstacle in FindObjectsByType<NavMeshObstacle>(FindObjectsInactive.Exclude))
            {
                if (obstacle.shape != NavMeshObstacleShape.Box || !IsClimbableFence(obstacle.transform))
                {
                    continue;
                }
                fenceCount++;

                Transform t = obstacle.transform;
                Vector3 scale = t.lossyScale;
                Vector3 size = Vector3.Scale(obstacle.size, new Vector3(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z)));
                Vector3 center = t.TransformPoint(obstacle.center);

                // The fence runs along the box's longer horizontal axis.
                bool alongX = size.x >= size.z;
                Vector3 axis = Flat(alongX ? t.right : t.forward);
                Vector3 normal = Flat(alongX ? t.forward : t.right);
                float halfLength = (alongX ? size.x : size.z) * 0.5f;
                float halfHeight = size.y * 0.5f;

                Vector3 offset = feet - center;
                float along = Vector3.Dot(offset, axis);
                float across = Vector3.Dot(offset, normal);
                float bottom = center.y - halfHeight;

                if (Mathf.Abs(along) > halfLength)
                {
                    continue;
                }
                nearest = Mathf.Min(nearest, Mathf.Abs(across));
                if (Mathf.Abs(across) > climbReach)
                {
                    continue;
                }
                if (feet.y < bottom - 0.5f || feet.y > bottom + 0.5f)
                {
                    continue; // not standing on the ground beside it (e.g. a floor above or below)
                }
                inReachCount++;

                Vector3 over = across > 0f ? -normal : normal; // from the player's side to the other
                if (Vector3.Dot(forward, over) < minFacingDot)
                {
                    continue;
                }

                float distance = Mathf.Abs(across);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    fenceCenter = center + axis * along;
                    fenceCenter.y = feet.y;
                    direction = over;
                }
            }

            if (bestDistance < float.MaxValue)
            {
                whyNot = null;
                return true;
            }

            if (fenceCount == 0)
            {
                whyNot = $"no fences in the scene (box NavMeshObstacles tagged '{climbableFenceTag}', or under an object with that tag).";
            }
            else if (inReachCount == 0)
            {
                whyNot = nearest < float.MaxValue
                    ? $"nearest fence is {nearest:0.00} m away; Climb Reach is {climbReach:0.00} m."
                    : $"not beside any of the {fenceCount} fence segments.";
            }
            else
            {
                whyNot = $"not facing the fence (must be within {climbMaxFacingAngle:0} degrees of straight at it).";
            }
            return false;
        }

        /// <summary>True if t or one of its parents has the climbable fence tag.</summary>
        private bool IsClimbableFence(Transform t)
        {
            if (string.IsNullOrEmpty(climbableFenceTag))
            {
                return false;
            }
            for (; t != null; t = t.parent)
            {
                if (t.CompareTag(climbableFenceTag))
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>NavMesh near point that is clearly beyond the fence. False if there is none.</summary>
        private bool FindLanding(Vector3 point, Vector3 fenceCenter, Vector3 direction, out Vector3 landing)
        {
            landing = default;
            if (!NavMesh.SamplePosition(point, out NavMeshHit hit, climbLandingSearchRadius, agent.areaMask))
            {
                return false;
            }
            if (Vector3.Dot(Flat3(hit.position - fenceCenter), direction) < 0.2f)
            {
                return false; // the nearest NavMesh is back on the near side
            }
            landing = hit.position;
            return true;
        }

        // Having this method means the Animator never moves the player by itself: root motion
        // (only the climb clip has any) is applied here, and only during a climb.
        private void OnAnimatorMove()
        {
            if (!climbing || animator == null)
            {
                return;
            }
            transform.position += animator.deltaPosition;
            transform.rotation = animator.deltaRotation * transform.rotation;
        }

        private void LateUpdate()
        {
            if (!climbing)
            {
                return;
            }

            bool inState = IsInClimbState();
            if (!climbEntered)
            {
                if (inState)
                {
                    climbEntered = true;
                }
                else if (Time.time - climbStartedAt > ClimbStartTimeout)
                {
                    Debug.LogWarning($"{name}: the climb never reached Animator state '{climbState}'.", this);
                    FinishClimb(false);
                }
                return;
            }

            // The state's exit-time transition hands back to Idle once the clip has played.
            if (!inState)
            {
                FinishClimb(true);
            }
        }

        private bool IsInClimbState()
        {
            if (animator.IsInTransition(0))
            {
                // Entering counts; blending back out to Idle doesn't (the clip has finished by then).
                return animator.GetNextAnimatorStateInfo(0).shortNameHash == climbStateHash;
            }
            return animator.GetCurrentAnimatorStateInfo(0).shortNameHash == climbStateHash;
        }

        /// <summary>Puts the player back on the NavMesh: beyond the fence if the climb played, else where it started.</summary>
        private void FinishClimb(bool climbed)
        {
            climbing = false;

            Vector3 landing = climbStartPosition;
            if (climbed)
            {
                // Normally root motion has already carried the player to the far side; if it didn't (e.g. the
                // clip lost its root curves), land where the clip should have put them.
                if (!FindLanding(transform.position, climbFenceCenter, climbDirection, out landing)
                    && !FindLanding(climbStartPosition + climbDirection * climbForwardDistance, climbFenceCenter, climbDirection, out landing))
                {
                    Debug.LogWarning($"{name}: no NavMesh beyond the fence after climbing; putting the player back.", this);
                    landing = climbStartPosition;
                }
                else if (Vector3.Dot(Flat3(transform.position - climbFenceCenter), climbDirection) < 0.2f)
                {
                    Debug.LogWarning($"{name}: the climb clip's root motion didn't carry the player over the fence; " +
                                     "moved them over instead. Check the clip still animates the root position.", this);
                }
            }
            else if (NavMesh.SamplePosition(climbStartPosition, out NavMeshHit hit, climbLandingSearchRadius, agent.areaMask))
            {
                landing = hit.position;
            }

            // Upright, keeping the way the clip left the player facing.
            Vector3 facing = Flat(transform.forward);
            transform.SetPositionAndRotation(landing, Quaternion.LookRotation(facing.sqrMagnitude > 0f ? facing : climbDirection, Vector3.up));
            agent.enabled = true;
            agent.Warp(landing);
        }

        private static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v.normalized;
        }

        private static Vector3 Flat3(Vector3 v)
        {
            v.y = 0f;
            return v;
        }
    }
}
