using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

namespace Game.Combat
{
    /// <summary>
    /// A character's single attack hitbox: one box of a fixed size that each attack
    /// places where it needs it. An attack calls BeginAttack with its hit point (an
    /// empty Transform - in front of the hands for a shove, along the bat for a swing)
    /// and its knockdown chance; Animation Events on the attack clip then call
    /// OpenHitbox and CloseHitbox around the contact frames. While open, every frame
    /// the box is checked at the hit point's current position and rotation, so it
    /// follows the hand or weapon through the animation. Each target is hit at most
    /// once per attack, and an attack affects at most maxTargets characters (one by
    /// default) - the nearest to the attacker if several are in the box at once.
    ///
    /// Must sit on the same GameObject as the Animator - that's where Animation
    /// Events are delivered.
    /// </summary>
    public class MeleeHitbox : MonoBehaviour
    {
        [Tooltip("Size of the box in metres. Not affected by the hit point's scale.")]
        [SerializeField] private Vector3 boxSize = new Vector3(0.6f, 0.6f, 0.6f);
        [Tooltip("Where the box goes if the attack doesn't call BeginAttack (e.g. a monster with one attack).")]
        [SerializeField] private Transform defaultHitPoint;
        [Tooltip("Knockdown chance used if the attack doesn't call BeginAttack.")]
        [FormerlySerializedAs("knockdownChance")]
        [SerializeField, Range(0f, 1f)] private float defaultKnockdownChance = 0.25f;
        [Tooltip("Damage of a staggering hit, used if the attack doesn't call BeginAttack.")]
        [SerializeField, Min(0)] private int defaultStaggerDamage;
        [Tooltip("Damage of a knockdown hit, used if the attack doesn't call BeginAttack.")]
        [SerializeField, Min(0)] private int defaultKnockdownDamage;
        [Tooltip("Layers that can be hit.")]
        [SerializeField] private LayerMask hitLayers = ~0;
        [Tooltip("How many characters (anything with a HitReceiver) one attack can affect. If more are in the box, the nearest to the attacker are hit first.")]
        [SerializeField, Min(1)] private int maxTargets = 1;
        [Tooltip("Log hits to the Console. Handy until something listens to OnHit.")]
        [SerializeField] private bool logHits = true;

        private readonly Collider[] overlapBuffer = new Collider[16];
        private readonly HashSet<Transform> alreadyHit = new HashSet<Transform>();
        private readonly List<HitReceiver> candidates = new List<HitReceiver>();
        private readonly List<Collider> candidateColliders = new List<Collider>();
        private int charactersHit; // HitReceivers hit during the current open window
        private Transform currentHitPoint;
        private float currentKnockdownChance;
        private int currentStaggerDamage;
        private int currentKnockdownDamage;

        /// <summary>Raised once per object hit during a single open window. Passes the collider that was hit.</summary>
        public event Action<Collider> OnHit;

        public bool IsOpen { get; private set; }
        public Vector3 BoxSize => boxSize;

        /// <summary>Knockdown chance of the attack currently (or most recently) using the hitbox.</summary>
        public float KnockdownChance => currentKnockdownChance;

        /// <summary>Damage the current attack does if it staggers the target.</summary>
        public int StaggerDamage => currentStaggerDamage;

        /// <summary>Damage the current attack does if it knocks the target down.</summary>
        public int KnockdownDamage => currentKnockdownDamage;

        private void Awake()
        {
            ResetToDefault();
        }

        /// <summary>Called by an attack when it starts, before its OpenHitbox event: where the box goes and how hard it hits.</summary>
        public void BeginAttack(Transform hitPoint, float knockdownChance, int staggerDamage, int knockdownDamage)
        {
            ForceClose(); // a new attack never inherits an open window from an interrupted one
            currentHitPoint = hitPoint != null ? hitPoint : defaultHitPoint;
            currentKnockdownChance = knockdownChance;
            currentStaggerDamage = staggerDamage;
            currentKnockdownDamage = knockdownDamage;
        }

        // Called by an Animation Event. Any String/Float/Int value on the event is ignored.
        public void OpenHitbox()
        {
            IsOpen = true;
            alreadyHit.Clear();
            charactersHit = 0;
            CheckHits(); // also check on the opening frame itself
        }

        // Called by an Animation Event.
        public void CloseHitbox()
        {
            ForceClose();
        }

        /// <summary>Closes the hitbox from code, e.g. when an attack is interrupted before its CloseHitbox event.</summary>
        public void ForceClose()
        {
            IsOpen = false;
        }

        private void ResetToDefault()
        {
            currentHitPoint = defaultHitPoint;
            currentKnockdownChance = defaultKnockdownChance;
            currentStaggerDamage = defaultStaggerDamage;
            currentKnockdownDamage = defaultKnockdownDamage;
        }

        private void OnDisable()
        {
            ForceClose();
        }

        private void LateUpdate()
        {
            // LateUpdate so the box is checked after the Animator has posed this frame.
            if (IsOpen)
            {
                CheckHits();
            }
        }

        private void CheckHits()
        {
            if (currentHitPoint == null)
            {
                return;
            }

            int count = Physics.OverlapBoxNonAlloc(currentHitPoint.position, boxSize * 0.5f, overlapBuffer, currentHitPoint.rotation, hitLayers, QueryTriggerInteraction.Collide);
            candidates.Clear();
            candidateColliders.Clear();
            for (int i = 0; i < count; i++)
            {
                Collider hit = overlapBuffer[i];

                // Ignore our own body parts.
                if (hit.transform.IsChildOf(transform))
                {
                    continue;
                }

                // One hit per target per swing. A HitReceiver makes all of a character's colliders one target;
                // otherwise colliders sharing a Rigidbody count as one. (Not transform.root, since several
                // monsters may share a parent folder object.)
                HitReceiver receiver = hit.GetComponentInParent<HitReceiver>();
                if (receiver != null)
                {
                    // Characters are gathered first, so only the nearest ones are hit (up to maxTargets).
                    // Ones that ignore this attacker (e.g. a monster's fellow monsters) don't count.
                    if (receiver.Accepts(gameObject) && !alreadyHit.Contains(receiver.transform) && !candidates.Contains(receiver))
                    {
                        candidates.Add(receiver);
                        candidateColliders.Add(hit);
                    }
                    continue;
                }

                Transform hitRoot = hit.attachedRigidbody != null ? hit.attachedRigidbody.transform : hit.transform;
                if (alreadyHit.Add(hitRoot))
                {
                    ReportHit(hit, hitRoot);
                }
            }

            while (charactersHit < maxTargets && candidates.Count > 0)
            {
                int nearest = 0;
                float nearestDistance = float.MaxValue;
                for (int i = 0; i < candidates.Count; i++)
                {
                    float distance = (candidates[i].transform.position - transform.position).sqrMagnitude;
                    if (distance < nearestDistance)
                    {
                        nearestDistance = distance;
                        nearest = i;
                    }
                }

                HitReceiver receiver = candidates[nearest];
                Collider hit = candidateColliders[nearest];
                candidates.RemoveAt(nearest);
                candidateColliders.RemoveAt(nearest);

                alreadyHit.Add(receiver.transform);
                charactersHit++;
                ReportHit(hit, receiver.transform);
                receiver.ReceiveHit(new HitInfo
                {
                    attacker = gameObject,
                    origin = transform.position,
                    knockdownChance = currentKnockdownChance,
                    staggerDamage = currentStaggerDamage,
                    knockdownDamage = currentKnockdownDamage,
                });
            }
        }

        private void ReportHit(Collider hit, Transform hitRoot)
        {
            if (logHits)
            {
                Debug.Log($"{name} hit {hitRoot.name}", hitRoot);
            }
            OnHit?.Invoke(hit);
        }

        /// <summary>Draws the box at a hit point. Attacks call this from their own gizmos to preview placement.</summary>
        public void DrawGizmoAt(Transform hitPoint, bool solid)
        {
            if (hitPoint == null)
            {
                return;
            }

            Gizmos.matrix = Matrix4x4.TRS(hitPoint.position, hitPoint.rotation, Vector3.one);
            if (solid)
            {
                Gizmos.DrawCube(Vector3.zero, boxSize);
            }
            Gizmos.DrawWireCube(Vector3.zero, boxSize);
            Gizmos.matrix = Matrix4x4.identity;
        }

        private void OnDrawGizmos()
        {
            // Red while active, faint outline otherwise, so you can see the window during play.
            Gizmos.color = IsOpen ? new Color(1f, 0f, 0f, 0.6f) : new Color(1f, 0.5f, 0.5f, 0.25f);
            DrawGizmoAt(Application.isPlaying ? currentHitPoint : defaultHitPoint, IsOpen);
        }
    }
}
