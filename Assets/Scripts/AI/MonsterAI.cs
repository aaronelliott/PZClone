using Game.Combat;
using Game.Items;
using Game.Player;
using Game.Vision;
using UnityEngine;
using UnityEngine.AI;

namespace Game.AI
{
    public enum MonsterState { Wander, Chase, Search, Stagger, Knockdown, Attack, Dead }

    /// <summary>
    /// Monster behaviour driven by its VisionSensor (cones, peripheral vision,
    /// and close-range all-round awareness switched on only while chasing).
    /// Wander (default): roams to random NavMesh points, pausing between them.
    /// Chase: runs at the player. Once after them it no longer needs the cones: any clear line
    /// to them within pursuitRange keeps it on them, and it gives up only after loseSightGrace
    /// seconds without one (heading for where it last saw them meanwhile).
    /// Search: on losing the player, goes to the last known position, then pokes around
    /// random nearby points; gives up and goes back to wandering after searchDuration.
    /// Stagger: when hit, stops dead, is knocked back and plays the stagger animation,
    /// then searches from where the attacker was (or chases straight away if it can see them).
    /// Knockdown: like Stagger, but it falls over and gets back up instead. The chance
    /// comes from the attacking hitbox's Knockdown Chance. Hits are ignored while it's down.
    /// Attack: while chasing, once close enough and facing the player, it roots in place
    /// and plays the attack animation. Animation Events on the clip open and close its
    /// MeleeHitbox, as with the player's shove. A hit during the attack interrupts it.
    /// Seeing the player switches to Chase from Wander and Search.
    /// Perception: while the player is in stealth mode, the vision cones are shortened and
    /// narrowed - less so the higher the monster's perception.
    /// Knocked down, it lies on the ground for stayDownTimeRange seconds before getting up;
    /// while lying there a finishing blow (the player's bat ground attack) kills it.
    /// Health: each hit does the attack's stagger or knockdown damage to its Health. A hit
    /// that would bring it to zero is always a knockdown, and it never gets up: Dead.
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent), typeof(VisionSensor))]
    public class MonsterAI : MonoBehaviour
    {
        private static readonly int StaggerTrigger = Animator.StringToHash("Stagger");
        private static readonly int FallTrigger = Animator.StringToHash("Fall");
        private static readonly int AttackTrigger = Animator.StringToHash("Attack");
        private static readonly int IdleState = Animator.StringToHash("Idle");
        private static readonly int DeadParam = Animator.StringToHash("Dead");
        private static readonly int StayDownParam = Animator.StringToHash("StayDown");

        [Header("Target")]
        [Tooltip("What to hunt. If empty, finds the object tagged playerTag at startup.")]
        [SerializeField] private Transform player;
        [SerializeField] private string playerTag = "Player";
        [Tooltip("Point on the player the monster tries to see, above the player's pivot (m).")]
        [SerializeField] private float playerAimHeight = 1f;

        [Header("Perception")]
        [Tooltip("How well it spots a player in stealth mode. 1 = stealth makes no difference; 0 = its vision cones shrink to the 'at zero perception' scales below.")]
        [SerializeField, Range(0f, 1f)] private float perception = 0.5f;
        [Tooltip("Vision cone reach against a stealthy player at 0 perception, as a fraction of normal.")]
        [SerializeField, Range(0f, 1f)] private float stealthRangeScaleAtZeroPerception = 0.4f;
        [Tooltip("Vision cone width against a stealthy player at 0 perception, as a fraction of normal.")]
        [SerializeField, Range(0f, 1f)] private float stealthAngleScaleAtZeroPerception = 0.5f;

        [Header("Wander")]
        [SerializeField] private float wanderSpeed = 1.5f;
        [Tooltip("How far from its current position each wander point can be (m).")]
        [SerializeField] private float wanderRadius = 10f;
        [SerializeField] private Vector2 wanderPauseRange = new Vector2(1f, 3f);

        [Header("Chase")]
        [SerializeField] private float chaseSpeed = 4f;
        [SerializeField, Min(0.05f)] private float chaseRepathInterval = 0.2f;
        [Tooltip("While chasing, a new path is only asked for once the player is this far from the end of the current " +
                 "one (m). Keeps the pathfinding queue short with many monsters.")]
        [SerializeField, Min(0f)] private float chaseRepathDistance = 0.5f;
        [Tooltip("Once it is after the player, it keeps track of them while there is a clear line to them within this " +
                 "distance, whichever way it is facing (m). Spotting the player in the first place still needs the " +
                 "vision cones. Scaled down like the cones against a stealthy player.")]
        [SerializeField, Min(0f)] private float pursuitRange = 25f;
        [Tooltip("How long it keeps chasing after losing that line (s), heading for where it last saw the player, " +
                 "before it gives up and searches.")]
        [SerializeField, Min(0f)] private float loseSightGrace = 1.5f;

        [Header("Search")]
        [SerializeField] private float searchSpeed = 2.5f;
        [Tooltip("How far around the last known position it searches (m).")]
        [SerializeField] private float searchRadius = 4f;
        [Tooltip("Seconds spent searching after reaching the last known position, before giving up.")]
        [SerializeField] private float searchDuration = 8f;
        [SerializeField] private Vector2 searchPauseRange = new Vector2(0.3f, 1f);

        [Header("Stagger / Knockdown")]
        [Tooltip("Animator with the MonsterAgent controller. Defaults to the first Animator on this object or its children.")]
        [SerializeField] private Animator animator;
        [Tooltip("How long the stagger lasts if there's no Animator to time it from (s).")]
        [SerializeField] private float fallbackStaggerDuration = 0.8f;
        [Tooltip("How long a knockdown (fall + get up) lasts if there's no Animator to time it from (s), not counting time lying down.")]
        [SerializeField] private float fallbackKnockdownDuration = 3.8f;
        [Tooltip("After a knockdown it lies on the ground a random time in this range (s) before starting to get up.")]
        [SerializeField] private Vector2 stayDownTimeRange = new Vector2(2f, 5f);
        [Tooltip("Animator state of the fall. Lying-down time starts once it has finished playing.")]
        [SerializeField] private string fallState = "monster_fall_backwards";
        [Tooltip("How far it's pushed back, away from the attacker (m). Stops short at NavMesh edges and walls.")]
        [SerializeField] private float knockbackDistance = 1.5f;
        [Tooltip("Seconds the push takes. Fast at first, easing to a stop.")]
        [SerializeField, Min(0.01f)] private float knockbackDuration = 0.25f;

        [Header("Attack")]
        [Tooltip("Attacks when the player is within this distance (m, between the two characters' centres).")]
        [SerializeField] private float attackRange = 1.6f;
        [Tooltip("...and within this many degrees either side of straight ahead.")]
        [SerializeField, Range(1f, 180f)] private float attackFacingAngle = 30f;
        [Tooltip("When in range but not facing the player, turns toward them at this speed (degrees/s).")]
        [SerializeField] private float attackTurnSpeed = 540f;
        [Tooltip("Pause after an attack before it can attack again (s).")]
        [SerializeField] private float attackCooldown = 0.75f;
        [Tooltip("How long the attack lasts if there's no Animator to time it from (s).")]
        [SerializeField] private float fallbackAttackDuration = 1f;

        private NavMeshAgent agent;
        private MeleeHitbox attackHitbox;
        private VisionSensor vision;
        private RevealWhenSeen reveal;
        private HitReceiver hitReceiver;
        private Health health;
        private ContainerComponent carried; // optional: what it carries, searchable once it's dead
        private PlayerStealth playerStealth;
        // Wander and search points closer than this (after being cut short at an obstacle) are retried (m).
        private const float MinWanderStep = 1f;
        // While chasing a player it has no complete path to, it asks for a new path this often at most (s).
        private const float UnreachableRepathInterval = 2f;

        private Vector3 lastKnownPlayerPosition;
        private float lastTrackedPlayerTime = float.NegativeInfinity;
        private bool trackingPlayer; // this frame: sees the player, or (while after them) has a clear line to them
        private float nextChaseRepathTime;
        private float pauseUntil;
        private bool isPaused;
        private bool reachedLastKnownPosition;
        private float searchEndTime;
        // Shared by the one-shot animated states (Stagger, Knockdown, Attack).
        private bool actionAnimationPending;
        private float actionEndTime;
        private float nextAttackTime;
        private Vector3 knockbackDirection;
        private float knockbackElapsed;
        // Knockdown: still lying down (not yet getting up), and when it may get up (-1 = not landed yet).
        private bool stayingDown;
        private float getUpTime;
        private int fallStateHash;

        public MonsterState CurrentState { get; private set; }
        public event System.Action<MonsterState> OnStateChanged;

        /// <summary>The player it watches for (may be null).</summary>
        public Transform Player => player;

        /// <summary>
        /// True while it knows where the player is right now: it sees them, or, while after them, has a clear
        /// line to them within pursuit range.
        /// </summary>
        public bool IsTrackingPlayer => trackingPlayer && CurrentState != MonsterState.Dead;

        /// <summary>
        /// Where it is going to look for the player after losing them: the point it is walking to while searching
        /// (or chasing during the lose-sight grace), else the last known position.
        /// </summary>
        public Vector3 InvestigationPoint => agent != null && agent.hasPath ? agent.destination : lastKnownPlayerPosition;

        /// <summary>True while its NavMeshAgent is waiting for a path to be worked out (it may stand still meanwhile).</summary>
        public bool IsWaitingForPath => agent != null && agent.pathPending;

        private void Awake()
        {
            agent = GetComponent<NavMeshAgent>();
            vision = GetComponent<VisionSensor>();
            if (vision == null)
            {
                // RequireComponent only adds it when MonsterAI is first added, not to objects that already had MonsterAI.
                vision = gameObject.AddComponent<VisionSensor>();
            }
            reveal = GetComponent<RevealWhenSeen>();

            hitReceiver = GetComponent<HitReceiver>();
            if (hitReceiver == null)
            {
                hitReceiver = gameObject.AddComponent<HitReceiver>();
            }
            health = GetComponent<Health>();
            carried = GetComponent<ContainerComponent>();
            if (carried != null)
            {
                carried.Searchable = false; // a live monster can't be searched
            }
            fallStateHash = Animator.StringToHash(fallState);

            // Hits are ignored from fellow monsters, while on the ground and once dead. An ignored hit
            // passes on to whoever else is in the attacker's hitbox instead of being soaked up here.
            hitReceiver.AcceptsHitFrom = attacker => (attacker == null || attacker.GetComponent<MonsterAI>() == null)
                && CurrentState != MonsterState.Knockdown
                && CurrentState != MonsterState.Dead;

            if (animator == null)
            {
                animator = GetComponentInChildren<Animator>();
            }
            attackHitbox = GetComponent<MeleeHitbox>();

            if (player == null)
            {
                GameObject found = GameObject.FindGameObjectWithTag(playerTag);
                if (found != null)
                {
                    player = found.transform;
                }
                else
                {
                    Debug.LogWarning($"{name}: no player assigned and nothing tagged '{playerTag}' found.", this);
                }
            }

            if (player != null)
            {
                playerStealth = player.GetComponentInParent<PlayerStealth>();
            }
        }

        /// <summary>0-1: how well it spots a player in stealth mode (1 = stealth makes no difference).</summary>
        public float Perception
        {
            get => perception;
            set => perception = Mathf.Clamp01(value);
        }

        private void UpdateVisionForStealth()
        {
            bool stealthed = playerStealth != null && playerStealth.IsStealthed;
            vision.RangeScale = stealthed ? Mathf.Lerp(stealthRangeScaleAtZeroPerception, 1f, perception) : 1f;
            vision.AngleScale = stealthed ? Mathf.Lerp(stealthAngleScaleAtZeroPerception, 1f, perception) : 1f;
        }

        private void OnEnable()
        {
            hitReceiver.OnHit += OnHit;
            hitReceiver.OnFinishingBlow += OnFinishingBlow;
        }

        private void OnDisable()
        {
            hitReceiver.OnHit -= OnHit;
            hitReceiver.OnFinishingBlow -= OnFinishingBlow;
        }

        // A finishing blow while lying on the ground (e.g. the player's bat ground attack) kills outright.
        private void OnFinishingBlow(GameObject attacker)
        {
            if (CurrentState != MonsterState.Knockdown || !stayingDown)
            {
                return;
            }

            if (health != null)
            {
                health.TakeDamage(health.CurrentHealth);
            }
            EnterState(MonsterState.Dead);
        }

        private void Start()
        {
            EnterState(MonsterState.Wander);
        }

        private void Update()
        {
            if (CurrentState == MonsterState.Dead)
            {
                trackingPlayer = false;
                ApplyKnockback(); // finish the push from the killing blow, then lie still
                return;
            }

            UpdateVisionForStealth();
            bool canSeePlayer = vision.CanSee(player, playerAimHeight);
            if (canSeePlayer && (CurrentState == MonsterState.Wander || CurrentState == MonsterState.Search))
            {
                EnterState(MonsterState.Chase);
            }

            // Once after the player, it doesn't need the cones: any clear line within pursuit range keeps it on them,
            // and losing that line only ends the chase after a grace period.
            bool afterPlayer = CurrentState == MonsterState.Chase || CurrentState == MonsterState.Attack || IsReactingToHit;
            trackingPlayer = canSeePlayer || (afterPlayer && IsWithinPursuitRange() && vision.HasLineOfSightTo(player, playerAimHeight));
            if (trackingPlayer)
            {
                lastKnownPlayerPosition = player.position;
                lastTrackedPlayerTime = Time.time;
            }
            bool pursuing = trackingPlayer || (afterPlayer && Time.time - lastTrackedPlayerTime <= loseSightGrace);

            switch (CurrentState)
            {
                case MonsterState.Wander: UpdateWander(); break;
                case MonsterState.Chase: UpdateChase(pursuing); break;
                case MonsterState.Search: UpdateSearch(); break;
                case MonsterState.Stagger: UpdateHitReaction(pursuing); break;
                case MonsterState.Knockdown: UpdateKnockdown(pursuing); break;
                case MonsterState.Attack: UpdateAttack(pursuing); break;
            }
        }

        private bool IsReactingToHit => CurrentState == MonsterState.Stagger || CurrentState == MonsterState.Knockdown;

        private void OnHit(HitInfo hit)
        {
            // Already on the ground (or getting up, or dead) - nothing more to knock over.
            if (CurrentState == MonsterState.Knockdown || CurrentState == MonsterState.Dead)
            {
                return;
            }

            // It knows exactly where it was hit from, even if it never saw the attacker.
            lastKnownPlayerPosition = hit.origin;

            // Pushed straight away from the attacker.
            knockbackDirection = transform.position - hit.origin;
            knockbackDirection.y = 0f;
            knockbackDirection = knockbackDirection.sqrMagnitude > 0.0001f ? knockbackDirection.normalized : -transform.forward;
            knockbackElapsed = 0f;

            // The attack decides how likely a knockdown is (shove 25%, bat 75%, ...) and how much each does.
            bool knockdown = Random.value < hit.knockdownChance;
            int damage = knockdown ? hit.knockdownDamage : hit.staggerDamage;

            if (health != null && damage > 0)
            {
                // A hit that would kill is always a knockdown, and it doesn't get up.
                if (health.WouldKill(damage))
                {
                    health.TakeDamage(Mathf.Max(damage, hit.knockdownDamage));
                    EnterState(MonsterState.Dead);
                    return;
                }
                health.TakeDamage(damage);
            }

            // Re-entering Stagger restarts it if already staggering.
            EnterState(knockdown ? MonsterState.Knockdown : MonsterState.Stagger);
        }

        private void EnterState(MonsterState state)
        {
            bool wasLyingDown = CurrentState == MonsterState.Knockdown && stayingDown;
            CurrentState = state;
            isPaused = false;
            agent.isStopped = IsReactingToHit || state == MonsterState.Attack || state == MonsterState.Dead;

            // Only a knockdown that hasn't started getting up can be finished off.
            stayingDown = state == MonsterState.Knockdown;
            hitReceiver.IsDowned = stayingDown;

            // If an attack was cut short (e.g. by being hit), its CloseHitbox event never fires - close it here.
            if (state != MonsterState.Attack && attackHitbox != null)
            {
                attackHitbox.ForceClose();
            }

            // Close-range all-round awareness only while chasing, so the player can't just circle behind it.
            vision.CloseAwarenessActive = state == MonsterState.Chase;
            vision.GizmoColor = GizmoColorFor(state);

            // While hunting, the player spots it with any clear line of sight, not just inside their vision cones.
            if (reveal != null)
            {
                reveal.RevealOnLineOfSight = state != MonsterState.Wander;
            }

            switch (state)
            {
                case MonsterState.Wander:
                    agent.speed = wanderSpeed;
                    SetDestinationNear(transform.position, wanderRadius);
                    break;

                case MonsterState.Chase:
                    agent.speed = chaseSpeed;
                    // Path straight away, unless it still has one to the player (e.g. after an attack it has none).
                    nextChaseRepathTime = 0f;
                    break;

                case MonsterState.Search:
                    agent.speed = searchSpeed;
                    reachedLastKnownPosition = false;
                    agent.SetDestination(lastKnownPlayerPosition);
                    break;

                case MonsterState.Stagger:
                case MonsterState.Knockdown:
                    bool knockedDown = state == MonsterState.Knockdown;

                    // Stop dead: drop the path and any leftover momentum.
                    agent.ResetPath();
                    agent.velocity = Vector3.zero;
                    actionEndTime = Time.time + (knockedDown ? fallbackKnockdownDuration : fallbackStaggerDuration);
                    getUpTime = -1f;
                    if (animator != null)
                    {
                        if (knockedDown)
                        {
                            animator.SetBool(StayDownParam, true); // holds it on the ground until UpdateKnockdown lets it up
                        }
                        animator.SetTrigger(knockedDown ? FallTrigger : StaggerTrigger);
                        actionAnimationPending = true;
                    }
                    break;

                case MonsterState.Attack:
                    // Rooted for the whole swing.
                    agent.ResetPath();
                    agent.velocity = Vector3.zero;
                    actionEndTime = Time.time + fallbackAttackDuration;
                    if (animator != null)
                    {
                        animator.SetTrigger(AttackTrigger);
                        actionAnimationPending = true;
                    }
                    break;

                case MonsterState.Dead:
                    // Falls like a knockdown, but the Dead parameter stops the Animator going on to get up.
                    // Killed while already lying down (a finishing blow): no need to fall again.
                    agent.ResetPath();
                    agent.velocity = Vector3.zero;
                    if (carried != null)
                    {
                        carried.Searchable = true;
                    }
                    if (animator != null)
                    {
                        animator.SetBool(DeadParam, true);
                        if (!wasLyingDown)
                        {
                            animator.SetTrigger(FallTrigger);
                        }
                    }
                    break;
            }

            OnStateChanged?.Invoke(state);
        }

        private void UpdateWander()
        {
            if (WaitAtDestination(wanderPauseRange))
            {
                SetDestinationNear(transform.position, wanderRadius);
            }
        }

        private bool IsWithinPursuitRange()
        {
            float range = pursuitRange * vision.RangeScale;
            return (player.position - transform.position).sqrMagnitude <= range * range;
        }

        private void UpdateChase(bool pursuing)
        {
            if (!pursuing)
            {
                EnterState(MonsterState.Search);
                return;
            }

            Vector3 toPlayer = player.position - transform.position;
            toPlayer.y = 0f;
            bool inAttackRange = toPlayer.magnitude <= attackRange;

            if (inAttackRange)
            {
                // Close enough: square up to the player (the agent doesn't turn once it's stopped close by).
                if (toPlayer.sqrMagnitude > 0.0001f)
                {
                    Quaternion facePlayer = Quaternion.LookRotation(toPlayer, Vector3.up);
                    transform.rotation = Quaternion.RotateTowards(transform.rotation, facePlayer, attackTurnSpeed * Time.deltaTime);
                }

                bool facingPlayer = Vector3.Angle(transform.forward, toPlayer) <= attackFacingAngle;
                if (facingPlayer && Time.time >= nextAttackTime)
                {
                    EnterState(MonsterState.Attack);
                    return;
                }
            }

            // Lost sight of them for a moment: head for where they were last seen.
            Vector3 target = trackingPlayer ? player.position : lastKnownPlayerPosition;

            // With many monsters, path requests queue up. Asking again while one is still being worked out
            // throws that one away, so a monster that keeps asking never gets a path and stands still.
            // Wait for the answer, and only ask when the target has actually moved away from the path's end.
            if (Time.time >= nextChaseRepathTime && !agent.pathPending)
            {
                // A path that can't reach the player (it's somewhere this monster can't get to) took a search of the
                // whole NavMesh to work out; don't repeat that five times a second.
                bool reachable = !agent.hasPath || agent.pathStatus == NavMeshPathStatus.PathComplete;
                nextChaseRepathTime = Time.time + (reachable ? chaseRepathInterval : UnreachableRepathInterval);
                bool targetMoved = !agent.hasPath || (agent.destination - target).sqrMagnitude > chaseRepathDistance * chaseRepathDistance;
                if (targetMoved)
                {
                    agent.SetDestination(target);
                }
            }
        }

        private void UpdateAttack(bool pursuing)
        {
            if (!IsActionAnimationFinished())
            {
                return;
            }

            nextAttackTime = Time.time + attackCooldown;
            EnterState(pursuing ? MonsterState.Chase : MonsterState.Search);
        }

        private void UpdateSearch()
        {
            if (!reachedLastKnownPosition)
            {
                if (HasArrived())
                {
                    reachedLastKnownPosition = true;
                    searchEndTime = Time.time + searchDuration;
                }
                return;
            }

            if (Time.time >= searchEndTime)
            {
                EnterState(MonsterState.Wander);
                return;
            }

            if (WaitAtDestination(searchPauseRange))
            {
                SetDestinationNear(lastKnownPlayerPosition, searchRadius);
            }
        }

        private void UpdateHitReaction(bool pursuing)
        {
            ApplyKnockback();

            if (!IsActionAnimationFinished())
            {
                return;
            }

            EnterState(pursuing ? MonsterState.Chase : MonsterState.Search);
        }

        private void UpdateKnockdown(bool pursuing)
        {
            if (stayingDown)
            {
                ApplyKnockback();

                // The lying-down time starts once the fall has finished playing.
                if (getUpTime < 0f && HasLanded())
                {
                    getUpTime = Time.time + Random.Range(stayDownTimeRange.x, stayDownTimeRange.y);
                }

                // An attacker about to finish it off keeps it down.
                if (getUpTime < 0f || Time.time < getUpTime || hitReceiver.IsHeldDown)
                {
                    return;
                }

                // Start getting up.
                stayingDown = false;
                hitReceiver.IsDowned = false;
                if (animator != null)
                {
                    animator.SetBool(StayDownParam, false);
                }
                else
                {
                    actionEndTime = Time.time + fallbackKnockdownDuration;
                }
                return;
            }

            UpdateHitReaction(pursuing);
        }

        private bool HasLanded()
        {
            // Safety net (e.g. Fall State misnamed): don't lie there forever waiting for a fall that never shows.
            if (animator == null || Time.time >= actionEndTime)
            {
                return true;
            }
            if (actionAnimationPending || animator.IsInTransition(0))
            {
                // Not into the fall yet; IsActionAnimationFinished clears the pending flag once it's left Idle.
                IsActionAnimationFinished();
                return false;
            }

            AnimatorStateInfo current = animator.GetCurrentAnimatorStateInfo(0);
            return current.shortNameHash == fallStateHash && current.normalizedTime >= 1f;
        }

        private void ApplyKnockback()
        {
            if (knockbackElapsed >= knockbackDuration)
            {
                return;
            }

            // Ease-out: move the distance covered between last frame and this one on a decelerating curve.
            float previousT = knockbackElapsed / knockbackDuration;
            knockbackElapsed = Mathf.Min(knockbackElapsed + Time.deltaTime, knockbackDuration);
            float t = knockbackElapsed / knockbackDuration;
            float step = knockbackDistance * (EaseOut(t) - EaseOut(previousT));

            // NavMeshAgent.Move slides along NavMesh edges instead of leaving the walkable area.
            agent.Move(knockbackDirection * step);
        }

        private static float EaseOut(float t) => 1f - (1f - t) * (1f - t);

        /// <summary>
        /// Done once the Animator is back in Idle - after the stagger, the attack, or falling and getting up.
        /// Without an Animator, falls back to the timer set when the state was entered.
        /// </summary>
        private bool IsActionAnimationFinished()
        {
            if (animator == null)
            {
                return Time.time >= actionEndTime;
            }

            bool animatorIdle = !animator.IsInTransition(0) && animator.GetCurrentAnimatorStateInfo(0).shortNameHash == IdleState;

            // The Animator only reacts to the trigger on its next update, so wait until it has actually left Idle.
            if (actionAnimationPending)
            {
                if (!animatorIdle)
                {
                    actionAnimationPending = false;
                }
                return false;
            }

            return animatorIdle;
        }

        /// <summary>
        /// Once the agent arrives, waits a random time from pauseRange. Returns true
        /// when the pause is over and a new destination should be picked.
        /// </summary>
        private bool WaitAtDestination(Vector2 pauseRange)
        {
            if (!HasArrived())
            {
                return false;
            }

            if (!isPaused)
            {
                isPaused = true;
                pauseUntil = Time.time + Random.Range(pauseRange.x, pauseRange.y);
                return false;
            }

            if (Time.time < pauseUntil)
            {
                return false;
            }

            isPaused = false;
            return true;
        }

        private bool HasArrived()
        {
            if (agent.pathPending)
            {
                return false;
            }

            // No path at all (e.g. no valid point was found) counts as arrived, so a new one gets picked.
            return !agent.hasPath || agent.remainingDistance <= agent.stoppingDistance + 0.1f;
        }

        private void SetDestinationNear(Vector3 center, float radius)
        {
            // A few tries, since a random point can land off the NavMesh (inside a wall, off the edge).
            for (int attempt = 0; attempt < 10; attempt++)
            {
                Vector2 offset = Random.insideUnitCircle * radius;
                Vector3 candidate = center + new Vector3(offset.x, 0f, offset.y);

                if (!NavMesh.SamplePosition(candidate, out NavMeshHit hit, 2f, agent.areaMask))
                {
                    continue;
                }

                // Only go as far as it can walk in a straight line from where it stands. A random point can be
                // somewhere it can't reach at all (a closed house, a roof, behind a fence), and working out that
                // there is no path searches the whole NavMesh - with many monsters that floods the pathfinding
                // queue and they all stand waiting. A point in a straight walkable line is always reachable and
                // takes almost no pathfinding.
                Vector3 destination = hit.position;
                if (NavMesh.Raycast(agent.nextPosition, destination, out NavMeshHit blocked, agent.areaMask))
                {
                    destination = blocked.position;
                }

                if ((destination - agent.nextPosition).sqrMagnitude < MinWanderStep * MinWanderStep)
                {
                    continue; // blocked almost at once: try another direction
                }

                agent.SetDestination(destination);
                return;
            }
        }

        private void OnDrawGizmosSelected()
        {
            if (Application.isPlaying && CurrentState == MonsterState.Search)
            {
                Gizmos.color = SearchGizmoColor;
                Gizmos.DrawWireSphere(lastKnownPlayerPosition, searchRadius);
            }
        }

        private static readonly Color SearchGizmoColor = new Color(1f, 0.5f, 0f);

        private static Color GizmoColorFor(MonsterState state)
        {
            switch (state)
            {
                case MonsterState.Chase: return Color.red;
                case MonsterState.Search: return SearchGizmoColor;
                case MonsterState.Stagger: return Color.magenta;
                case MonsterState.Knockdown: return new Color(0.5f, 0f, 1f);
                case MonsterState.Attack: return new Color(0.5f, 0f, 0f);
                case MonsterState.Dead: return Color.gray;
                default: return Color.green;
            }
        }
    }
}
