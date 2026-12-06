using System;
using System.Collections.Generic;
using Game.Combat;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Game.Player
{
    /// <summary>
    /// All of the player's combat actions in one place: a list of weapon stances (bat,
    /// shotgun, ...) and a list of moves (shove, bat swing, ...). Adding a new stance or
    /// attack is a new list entry, not a new component.
    ///
    /// Stances: holding look (focus) mode with a weapon equipped raises that weapon's
    /// stance; letting go lowers it. The stance's Animator states have Motion Time driven
    /// by its time parameter, so progress is set from code: the raise state plays forwards
    /// and holds its last frame. Lowering either plays the raise state backwards (no lower
    /// state, e.g. the bat) or plays the lower state (e.g. shotgun_aim_rev, which should be
    /// the raise clip reversed). Either way it reverses smoothly from wherever it is if
    /// look mode is let go or pressed again part-way. Stance states are entered from code,
    /// so they need no transitions from Idle.
    ///
    /// Moves: on an input press, the first move in the list that uses that input and
    /// can start right now is played. Several moves can share a button (shove from
    /// Idle and bat swing from the stance are both on the right trigger). Presses while
    /// a move is playing are ignored, so mashing doesn't queue repeats. A move with a
    /// cooldown can't be used again until that long after it finishes. A move that
    /// requires a downed target (the bat ground attack) is only available standing over a
    /// knocked-down character, so listed above the swing it takes over from that button.
    ///
    /// Movement: the player is rooted from the start of a move. An UnlockMovement
    /// Animation Event (added like OpenHitbox/CloseHitbox) frees movement for the rest
    /// of the move, e.g. its recovery; without one, movement unlocks when the move ends.
    /// The move itself stays in progress until its state finishes, so new moves and
    /// weapon changes are still blocked during the recovery.
    ///
    /// Must sit on the same GameObject as the Animator and MeleeHitbox, since the
    /// clips' OpenHitbox/CloseHitbox Animation Events are delivered there.
    /// </summary>
    public class PlayerCombat : MonoBehaviour
    {
        public enum MoveStart
        {
            [Tooltip("Only from the Idle state, not mid-transition.")]
            FromIdle,
            [Tooltip("Only once a stance (the move's Stance, or any if left empty) is fully raised. Holds the stance pose while playing.")]
            FromStance,
        }

        [Serializable]
        public class Stance
        {
            [Tooltip("Label for the Inspector and logs. Moves name this in their Stance field.")]
            public string name;
            [Tooltip("Weapon that must be equipped for look mode to raise this stance.")]
            public Weapon weapon;
            [Tooltip("Animator state played forwards while raising, and held once raised. Needs Motion Time driven by Time Parameter.")]
            public string raiseState;
            [Tooltip("Animator state played while lowering (e.g. the raise clip reversed). Leave empty to play the raise state backwards instead.")]
            public string lowerState;
            [Tooltip("Float Animator parameter driving the stance states' Motion Time.")]
            public string timeParameter;
            [Tooltip("Optional bool Animator parameter kept true while the stance is raised at all (for controllers with transitions that use it).")]
            public string boolParameter;
            [Tooltip("Its length sets how long raising takes.")]
            public AnimationClip raiseClip;
            [Tooltip("Its length sets how long lowering takes. Defaults to the raise clip's length.")]
            public AnimationClip lowerClip;

            [NonSerialized] public int raiseStateHash;
            [NonSerialized] public int lowerStateHash;
            [NonSerialized] public int timeParameterHash;
            [NonSerialized] public int boolParameterHash;

            public bool HasLowerState => !string.IsNullOrEmpty(lowerState);
            public bool HasBoolParameter => !string.IsNullOrEmpty(boolParameter);
        }

        [Serializable]
        public class Move
        {
            [Tooltip("Label for the Inspector and logs.")]
            public string name;
            [Tooltip("Button action from InputSystem_Actions. Moves may share an action; list order decides which one wins.")]
            public InputActionReference input;
            [Tooltip("Animator trigger parameter that starts the move.")]
            public string trigger;
            [Tooltip("Animator state the trigger leads to. Used to tell when the move is playing and when it's finished.")]
            public string state;
            public MoveStart startsFrom;
            [Tooltip("For From Stance: the stance (by name) that must be raised. Empty = any stance.")]
            public string stance;
            [Tooltip("Where the hitbox is placed during the move, e.g. an empty object in front of the hands or on the bat's barrel.")]
            public Transform hitPoint;
            [Tooltip("Chance (0-1) that this move knocks a monster down rather than staggering it.")]
            [Range(0f, 1f)] public float knockdownChance = 0.25f;
            [Tooltip("Damage when the hit staggers the target.")]
            [Min(0)] public int staggerDamage;
            [Tooltip("Damage when the hit knocks the target down. A hit that would kill is always a knockdown.")]
            [Min(0)] public int knockdownDamage;
            [Tooltip("Seconds after the move finishes before it can be used again (e.g. the shotgun's reload pause).")]
            [Min(0f)] public float cooldown;
            [Tooltip("Only available when a knocked-down character is lying within Downed Target Range (e.g. a ground attack). Put it above the move it replaces. Its FinishTarget Animation Event kills that character.")]
            public bool requiresDownedTarget;
            [Tooltip("How close a knocked-down character must be (m, ignoring height) for Requires Downed Target.")]
            [Min(0f)] public float downedTargetRange = 1.5f;

            [NonSerialized] public int triggerHash;
            [NonSerialized] public int stateHash;
            [NonSerialized] public float readyTime;

            /// <summary>True while the move's cooldown is still running.</summary>
            public bool IsCoolingDown => Time.time < readyTime;
        }

        private static readonly int IdleState = Animator.StringToHash("Idle");

        // Just short of 1: at exactly 1 a clip with Loop Time ticked wraps back to its first frame.
        private const float HeldStanceTime = 0.999f;

        // If the Animator hasn't entered a move's state this long after its trigger (e.g. a missing
        // transition), give up so the player isn't left rooted.
        private const float MoveStartTimeout = 0.25f;

        [Tooltip("Animator playing the PlayerAgent controller. Defaults to the first Animator on this object or its children.")]
        [SerializeField] private Animator animator;

        [Header("Stances")]
        [Tooltip("One per weapon that has a stance. Look mode raises the one for the equipped weapon.")]
        [SerializeField] private List<Stance> stances = new List<Stance>();
        [Tooltip("Raise/lower time used if a stance has no clip assigned or the clip is empty (s).")]
        [SerializeField, Min(0.01f)] private float fallbackDuration = 0.3f;

        [Header("Moves")]
        [Tooltip("Checked top to bottom: the first move whose input was pressed and that can start right now plays.")]
        [SerializeField] private List<Move> moves = new List<Move>();

        private readonly List<InputAction> subscribedActions = new List<InputAction>();
        private PlayerLookController lookController;
        private PlayerEquipment equipment;
        private PlayerAgentController agentController;
        private MeleeHitbox hitbox;

        private Stance activeStance; // raised at all, or null
        private float stanceTime;    // 0 = neutral, HeldStanceTime = fully in stance

        private Move activeMove;
        // Set on press and held until the Animator actually enters the move's state (it only reacts on its next
        // update), so there's no single frame of movement between the press and the move starting.
        private bool moveStarting;
        private float moveStartedAt;
        private bool movementLocked;
        private HitReceiver downedTarget; // the character a Requires Downed Target move is finishing off
        private readonly Collider[] downedSearchBuffer = new Collider[32];

        /// <summary>True whenever a weapon is raised at all, including entering and leaving the stance.</summary>
        public bool IsInStance => activeStance != null;

        /// <summary>True once the stance is fully raised and held.</summary>
        public bool IsStanceReady => activeStance != null && stanceTime >= HeldStanceTime;

        /// <summary>The stance raised at all, or null.</summary>
        public Stance ActiveStance => activeStance;

        /// <summary>True from the press until the move has fully blended out of its state.</summary>
        public bool IsPerformingMove => activeMove != null;

        /// <summary>The move currently playing, or null.</summary>
        public Move ActiveMove => activeMove;

        /// <summary>
        /// True while the player may not move or turn: from a move's press until its UnlockMovement
        /// event, or until the move ends if its clip has no such event.
        /// </summary>
        public bool IsMovementLocked => movementLocked;

        // Called by an Animation Event, e.g. at the start of an attack's recovery.
        public void UnlockMovement()
        {
            movementLocked = false;
        }

        // Called by an Animation Event. Only has an effect while a move is playing, so a stray event on a
        // clip that plays outside a move can't root the player indefinitely.
        public void LockMovement()
        {
            movementLocked = activeMove != null;
        }

        // Called by an Animation Event at the impact frame of a Requires Downed Target move (e.g. the bat
        // ground attack): kills the downed character. If the clip has no such event, it happens as the move ends.
        public void FinishTarget()
        {
            if (downedTarget == null)
            {
                return;
            }
            downedTarget.ReceiveFinishingBlow(gameObject);
            downedTarget.IsHeldDown = false;
            downedTarget = null;
        }

        private void Awake()
        {
            if (animator == null)
            {
                animator = GetComponentInChildren<Animator>();
            }
            lookController = GetComponent<PlayerLookController>();
            equipment = GetComponent<PlayerEquipment>();
            agentController = GetComponent<PlayerAgentController>();
            hitbox = GetComponent<MeleeHitbox>();

            foreach (Move move in moves)
            {
                move.triggerHash = Animator.StringToHash(move.trigger);
                move.stateHash = Animator.StringToHash(move.state);
            }

            foreach (Stance stance in stances)
            {
                stance.raiseStateHash = Animator.StringToHash(stance.raiseState);
                stance.lowerStateHash = stance.HasLowerState ? Animator.StringToHash(stance.lowerState) : stance.raiseStateHash;
                stance.timeParameterHash = Animator.StringToHash(stance.timeParameter);
                stance.boolParameterHash = stance.HasBoolParameter ? Animator.StringToHash(stance.boolParameter) : 0;

                if (animator != null && (!animator.HasState(0, stance.raiseStateHash) || !animator.HasState(0, stance.lowerStateHash)))
                {
                    Debug.LogWarning($"{name}: stance '{stance.name}' names an Animator state that isn't on the base layer.", this);
                }
            }
        }

        private void OnEnable()
        {
            foreach (Move move in moves)
            {
                InputAction action = move.input != null ? move.input.action : null;
                if (action == null || subscribedActions.Contains(action))
                {
                    continue;
                }
                action.Enable();
                action.performed += OnMoveInput;
                subscribedActions.Add(action);
            }
        }

        private void OnDisable()
        {
            foreach (InputAction action in subscribedActions)
            {
                action.performed -= OnMoveInput;
                action.Disable();
            }
            subscribedActions.Clear();
            EndMove();
        }

        private void OnMoveInput(InputAction.CallbackContext ctx)
        {
            if (animator == null || activeMove != null)
            {
                return;
            }

            foreach (Move move in moves)
            {
                if (move.input != null && move.input.action == ctx.action && CanStart(move))
                {
                    StartMove(move);
                    return;
                }
            }
        }

        private bool CanStart(Move move)
        {
            if (move.IsCoolingDown)
            {
                return false;
            }

            if (move.requiresDownedTarget && FindDownedTarget(move.downedTargetRange) == null)
            {
                return false;
            }

            switch (move.startsFrom)
            {
                case MoveStart.FromIdle:
                    return !animator.IsInTransition(0) && animator.GetCurrentAnimatorStateInfo(0).shortNameHash == IdleState;
                case MoveStart.FromStance:
                    return IsStanceReady && (string.IsNullOrEmpty(move.stance) || move.stance == activeStance.name);
                default:
                    return false;
            }
        }

        private void StartMove(Move move)
        {
            if (hitbox != null)
            {
                hitbox.BeginAttack(move.hitPoint, move.knockdownChance, move.staggerDamage, move.knockdownDamage);
            }
            if (move.requiresDownedTarget)
            {
                // Keep it on the ground until the blow lands.
                downedTarget = FindDownedTarget(move.downedTargetRange);
                if (downedTarget != null)
                {
                    downedTarget.IsHeldDown = true;
                }
            }
            animator.SetTrigger(move.triggerHash);
            activeMove = move;
            movementLocked = true;
            moveStarting = true;
            moveStartedAt = Time.time;
        }

        /// <summary>The nearest knocked-down character within range (ignoring height), or null.</summary>
        private HitReceiver FindDownedTarget(float range)
        {
            HitReceiver nearest = null;
            float nearestDistance = float.MaxValue;
            int count = Physics.OverlapSphereNonAlloc(transform.position, range, downedSearchBuffer, ~0, QueryTriggerInteraction.Collide);
            for (int i = 0; i < count; i++)
            {
                HitReceiver receiver = downedSearchBuffer[i].GetComponentInParent<HitReceiver>();
                if (receiver == null || !receiver.IsDowned || receiver.transform.IsChildOf(transform))
                {
                    continue;
                }

                Vector3 offset = receiver.transform.position - transform.position;
                offset.y = 0f;
                float distance = offset.magnitude;
                if (distance <= range && distance < nearestDistance)
                {
                    nearest = receiver;
                    nearestDistance = distance;
                }
            }
            return nearest;
        }

        private void EndMove()
        {
            // Finished or cut short without its CloseHitbox event - don't leave the box open.
            if (activeMove != null && hitbox != null)
            {
                hitbox.ForceClose();
            }

            // A finishing move that ended without its FinishTarget event still finishes the job.
            FinishTarget();
            if (activeMove != null)
            {
                activeMove.readyTime = Time.time + activeMove.cooldown;
            }
            activeMove = null;
            movementLocked = false;
            moveStarting = false;
        }

        private void Update()
        {
            UpdateStance();
        }

        private void UpdateStance()
        {
            if (animator == null)
            {
                return;
            }

            bool looking = lookController != null && lookController.IsLooking
                && (activeMove == null || activeMove.startsFrom != MoveStart.FromIdle) // let an Idle move finish first
                && (agentController == null || !agentController.IsClimbing);           // no raising a weapon mid-climb
            Stance wanted = looking && equipment != null ? StanceFor(equipment.CurrentWeapon) : null;

            if (activeStance == null)
            {
                if (wanted == null)
                {
                    return;
                }
                activeStance = wanted;
                stanceTime = 0f;
            }

            // Weapons can't be switched while a stance is up, so wanted is either the active stance or none.
            bool raising = wanted == activeStance;

            // Hold the stance pose through a stance move (it plays its own states); if look mode was let go
            // mid-move, lower the weapon after it.
            if (activeMove != null && activeMove.startsFrom == MoveStart.FromStance)
            {
                return;
            }

            float target = raising ? HeldStanceTime : 0f;
            float duration = ClipDuration(raising ? activeStance.raiseClip : (activeStance.lowerClip != null ? activeStance.lowerClip : activeStance.raiseClip));
            stanceTime = Mathf.MoveTowards(stanceTime, target, Time.deltaTime / duration);

            if (stanceTime <= 0f && !raising)
            {
                // Fully lowered: back to Idle.
                if (activeStance.HasBoolParameter)
                {
                    animator.SetBool(activeStance.boolParameterHash, false);
                }
                if (IsInState(activeStance.raiseStateHash) || IsInState(activeStance.lowerStateHash))
                {
                    animator.Play(IdleState, 0, 0f);
                }
                activeStance = null;
                return;
            }

            // Lowering with a separate lower state plays it at the mirrored time (30% raised = 70% through lowering).
            bool useLowerState = !raising && activeStance.HasLowerState;
            int state = useLowerState ? activeStance.lowerStateHash : activeStance.raiseStateHash;
            animator.SetFloat(activeStance.timeParameterHash, useLowerState ? HeldStanceTime - stanceTime : stanceTime);
            if (activeStance.HasBoolParameter)
            {
                animator.SetBool(activeStance.boolParameterHash, true);
            }
            if (!IsInState(state))
            {
                animator.Play(state, 0, 0f); // Motion Time sets the pose; the start time here doesn't matter
            }
        }

        private Stance StanceFor(Weapon weapon)
        {
            foreach (Stance stance in stances)
            {
                if (stance.weapon == weapon)
                {
                    return stance;
                }
            }
            return null;
        }

        private float ClipDuration(AnimationClip clip)
        {
            return clip != null && clip.length > 0.01f ? clip.length : fallbackDuration;
        }

        private void LateUpdate()
        {
            // Animators update between Update and LateUpdate, so by now a requested move has started.
            if (activeMove == null || animator == null)
            {
                return;
            }

            bool inState = IsInState(activeMove.stateHash);
            if (moveStarting)
            {
                if (inState)
                {
                    moveStarting = false;
                }
                else if (Time.time - moveStartedAt > MoveStartTimeout)
                {
                    Debug.LogWarning($"{name}: move '{activeMove.name}' never reached Animator state '{activeMove.state}'. Check the trigger and transition.", this);
                    animator.ResetTrigger(activeMove.triggerHash);
                    if (downedTarget != null)
                    {
                        // The attack never played, so it doesn't land: let the target get up as normal.
                        downedTarget.IsHeldDown = false;
                        downedTarget = null;
                    }
                    EndMove();
                }
            }
            else if (!inState)
            {
                EndMove();
            }
        }

        // Checks a specific state (not just "not Idle"), since stances also take the Animator out of Idle.
        private bool IsInState(int stateHash)
        {
            if (animator.GetCurrentAnimatorStateInfo(0).shortNameHash == stateHash)
            {
                return true; // includes blending back out
            }
            return animator.IsInTransition(0) && animator.GetNextAnimatorStateInfo(0).shortNameHash == stateHash;
        }

        private void OnDrawGizmosSelected()
        {
            // Preview where the shared hitbox lands for each move.
            MeleeHitbox previewHitbox = hitbox != null ? hitbox : GetComponent<MeleeHitbox>();
            if (previewHitbox == null)
            {
                return;
            }

            Gizmos.color = new Color(1f, 0.8f, 0f, 0.5f);
            foreach (Move move in moves)
            {
                previewHitbox.DrawGizmoAt(move.hitPoint, false);
            }
        }
    }
}
