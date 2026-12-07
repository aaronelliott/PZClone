using System;
using System.Collections.Generic;
using Game.Vision;
using UnityEngine;

namespace Game.Combat
{
    /// <summary>
    /// A shotgun blast: hits characters in a long, narrow arc in front of the shooter,
    /// with odds and damage set by range band (short / medium / long). Call FireShotgun
    /// from an Animation Event on the shoot clip, as with OpenHitbox on melee clips -
    /// so this must sit on the same GameObject as the Animator.
    ///
    /// Each character in the arc with a clear line of fire (walls block it; other
    /// characters don't) is rolled against the band it's standing in, nearest first. A band
    /// can cap how many characters it hits, and a hit in a band that absorbs the blast ends
    /// the shot - e.g. a point-blank hit means nobody farther away is hit.
    ///
    /// The arc and bands belong to the weapon (Current, set when it's drawn), so this stays on the
    /// player while different guns can blast differently.
    /// </summary>
    public class ShotgunBlast : MonoBehaviour
    {
        [Serializable]
        public class RangeBand
        {
            [Tooltip("Label for the Inspector and logs.")]
            public string name;
            [Tooltip("Characters up to this far away (m, ignoring height) are in this band, unless a nearer band covers them.")]
            [Min(0f)] public float maxRange;
            [Tooltip("0-1 chance each character in this band is hit.")]
            [Range(0f, 1f)] public float hitChance = 1f;
            [Tooltip("Most characters this band can hit per shot, nearest first. 0 = no limit.")]
            [Min(0)] public int maxTargets;
            [Tooltip("A hit in this band takes the whole blast: nobody farther away is hit by the same shot.")]
            public bool absorbsBlast;
            [Tooltip("0-1 chance a hit knocks down rather than staggers.")]
            [Range(0f, 1f)] public float knockdownChance;
            [Min(0)] public int staggerDamage;
            [Min(0)] public int knockdownDamage;
        }

        /// <summary>The blast's shape and range bands. Weapons carry their own (WeaponDefinition).</summary>
        [Serializable]
        public class Settings
        {
            [Tooltip("Full width of the blast's arc in degrees, centred on the shooter's facing.")]
            [Range(1f, 180f)] public float arcAngle = 25f;
            [Tooltip("Checked nearest first; a character is in the first band whose Max Range reaches it.")]
            public List<RangeBand> bands = new List<RangeBand>
            {
                new RangeBand { name = "Short", maxRange = 3f, hitChance = 1f, maxTargets = 1, absorbsBlast = true, knockdownChance = 1f, staggerDamage = 5, knockdownDamage = 5 },
                new RangeBand { name = "Medium", maxRange = 7f, hitChance = 0.75f, knockdownChance = 0.75f, staggerDamage = 2, knockdownDamage = 3 },
                new RangeBand { name = "Long", maxRange = 12f, hitChance = 0.25f, knockdownChance = 0.25f, staggerDamage = 2, knockdownDamage = 3 },
            };
        }

        [Tooltip("Sight used for the line of fire (walls block it). Defaults to the VisionSensor on this object. Without one, nothing blocks the blast.")]
        [SerializeField] private VisionSensor lineOfFire;
        [Tooltip("Point on a target that must be in the line of fire, above its pivot (m).")]
        [SerializeField] private float targetAimHeight = 1f;
        [Tooltip("Layers searched for targets.")]
        [SerializeField] private LayerMask targetLayers = ~0;
        [Tooltip("Log each shot's hits and misses to the Console.")]
        [SerializeField] private bool logShots = true;

        private readonly Collider[] overlapBuffer = new Collider[64];
        private readonly List<HitReceiver> targets = new List<HitReceiver>();
        private readonly Dictionary<HitReceiver, float> targetDistances = new Dictionary<HitReceiver, float>();

        /// <summary>
        /// The arc and range bands of the weapon in the hands, set by whoever equips it (PlayerEquipment).
        /// Null: FireShotgun does nothing.
        /// </summary>
        public Settings Current { get; set; }

        private List<RangeBand> bands => Current.bands;
        private float arcAngle => Current.arcAngle;

        private float MaxRange
        {
            get
            {
                float max = 0f;
                foreach (RangeBand band in bands)
                {
                    max = Mathf.Max(max, band.maxRange);
                }
                return max;
            }
        }

        private void Awake()
        {
            if (lineOfFire == null)
            {
                lineOfFire = GetComponent<VisionSensor>();
            }
        }

        // Called by an Animation Event on the shoot clip.
        public void FireShotgun()
        {
            if (Current == null || Current.bands == null || Current.bands.Count == 0)
            {
                Debug.LogWarning($"{name}: FireShotgun with no blast settings (the drawn weapon has none).", this);
                return;
            }

            FindTargetsInArc();

            // Nearest first, so a band's Max Targets takes the closest characters.
            targets.Sort((a, b) => targetDistances[a].CompareTo(targetDistances[b]));

            int[] hitsPerBand = new int[bands.Count];
            foreach (HitReceiver target in targets)
            {
                float distance = targetDistances[target];
                int bandIndex = BandIndexFor(distance);
                RangeBand band = bands[bandIndex];

                if (band.maxTargets > 0 && hitsPerBand[bandIndex] >= band.maxTargets)
                {
                    continue;
                }

                if (UnityEngine.Random.value >= band.hitChance)
                {
                    Log($"Shotgun missed {target.name} ({band.name} range, {distance:0.0} m)", target);
                    continue;
                }

                hitsPerBand[bandIndex]++;
                Log($"Shotgun hit {target.name} ({band.name} range, {distance:0.0} m)", target);
                target.ReceiveHit(new HitInfo
                {
                    attacker = gameObject,
                    origin = transform.position,
                    knockdownChance = band.knockdownChance,
                    staggerDamage = band.staggerDamage,
                    knockdownDamage = band.knockdownDamage,
                });

                // E.g. a point-blank hit: that character takes the whole blast.
                if (band.absorbsBlast)
                {
                    break;
                }
            }

            if (targets.Count == 0)
            {
                Log("Shotgun hit nothing.", this);
            }
        }

        private void FindTargetsInArc()
        {
            targets.Clear();
            targetDistances.Clear();

            float maxRange = MaxRange;
            int count = Physics.OverlapSphereNonAlloc(transform.position, maxRange, overlapBuffer, targetLayers, QueryTriggerInteraction.Collide);
            for (int i = 0; i < count; i++)
            {
                HitReceiver receiver = overlapBuffer[i].GetComponentInParent<HitReceiver>();
                if (receiver == null || receiver.transform.IsChildOf(transform) || targetDistances.ContainsKey(receiver))
                {
                    continue;
                }

                // Ignored targets (fellow monsters, ones already down or dead) don't count.
                if (!receiver.Accepts(gameObject))
                {
                    continue;
                }

                Vector3 toTarget = receiver.transform.position - transform.position;
                toTarget.y = 0f;
                float distance = toTarget.magnitude;
                if (distance > maxRange || Vector3.Angle(transform.forward, toTarget) > arcAngle * 0.5f)
                {
                    continue;
                }

                if (lineOfFire != null && !lineOfFire.HasLineOfSightTo(receiver.transform, targetAimHeight))
                {
                    continue;
                }

                targets.Add(receiver);
                targetDistances[receiver] = distance;
            }
        }

        private int BandIndexFor(float distance)
        {
            int best = -1;
            for (int i = 0; i < bands.Count; i++)
            {
                if (distance <= bands[i].maxRange && (best == -1 || bands[i].maxRange < bands[best].maxRange))
                {
                    best = i;
                }
            }
            return best;
        }

        private void Log(string message, UnityEngine.Object context)
        {
            if (logShots)
            {
                Debug.Log(message, context);
            }
        }

        private void OnDrawGizmosSelected()
        {
            if (Current == null || Current.bands == null)
            {
                return;
            }

            // Each band's outer edge, plus the arc's sides.
            Vector3 origin = transform.position + Vector3.up * 0.1f;
            float halfAngle = arcAngle * 0.5f;
            float maxRange = MaxRange;

            Gizmos.color = new Color(1f, 0.4f, 0f, 0.9f);
            Gizmos.DrawLine(origin, origin + Quaternion.Euler(0f, -halfAngle, 0f) * transform.forward * maxRange);
            Gizmos.DrawLine(origin, origin + Quaternion.Euler(0f, halfAngle, 0f) * transform.forward * maxRange);

            const int segments = 12;
            foreach (RangeBand band in bands)
            {
                Vector3 previous = origin + Quaternion.Euler(0f, -halfAngle, 0f) * transform.forward * band.maxRange;
                for (int i = 1; i <= segments; i++)
                {
                    float angle = Mathf.Lerp(-halfAngle, halfAngle, i / (float)segments);
                    Vector3 next = origin + Quaternion.Euler(0f, angle, 0f) * transform.forward * band.maxRange;
                    Gizmos.DrawLine(previous, next);
                    previous = next;
                }
            }
        }
    }
}
