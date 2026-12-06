using System;
using UnityEngine;

namespace Game.Combat
{
    /// <summary>One landed hit: who dealt it, where from, and how hard.</summary>
    public struct HitInfo
    {
        /// <summary>The attacking character (e.g. the player or a monster).</summary>
        public GameObject attacker;
        /// <summary>Where the hit came from, for knockback direction and "where was I hit from".</summary>
        public Vector3 origin;
        /// <summary>0-1 chance the hit knocks the target down rather than staggering it.</summary>
        public float knockdownChance;
        public int staggerDamage;
        public int knockdownDamage;
    }

    /// <summary>
    /// Marks an object as something attacks can hit. Put it on the root of a
    /// character; attacks find it from any of the character's colliders and count
    /// the whole character as one target. Behaviour scripts (e.g. MonsterAI) listen
    /// to OnHit to react.
    /// </summary>
    public class HitReceiver : MonoBehaviour
    {
        /// <summary>Raised when hit.</summary>
        public event Action<HitInfo> OnHit;

        /// <summary>
        /// Optional filter set by the owner: return false to ignore attacks from that attacker entirely
        /// (e.g. monsters ignore each other). An ignored target doesn't use up the attack's hit, so the
        /// attack can still land on someone else.
        /// </summary>
        public Func<GameObject, bool> AcceptsHitFrom { get; set; }

        public bool Accepts(GameObject attacker)
        {
            return AcceptsHitFrom == null || AcceptsHitFrom(attacker);
        }

        public void ReceiveHit(HitInfo hit)
        {
            if (Accepts(hit.attacker))
            {
                OnHit?.Invoke(hit);
            }
        }

        /// <summary>True while the owner is lying on the ground and can be finished off (set by the owner, e.g. MonsterAI).</summary>
        public bool IsDowned { get; set; }

        /// <summary>
        /// Set by an attacker about to finish this character off (e.g. a bat ground attack), so it
        /// doesn't get up in the middle of the attack. The owner honours it.
        /// </summary>
        public bool IsHeldDown { get; set; }

        /// <summary>Raised by a finishing blow on a downed character. Passes the attacker.</summary>
        public event Action<GameObject> OnFinishingBlow;

        /// <summary>Kills a downed character outright. Ignored if it isn't down.</summary>
        public void ReceiveFinishingBlow(GameObject attacker)
        {
            if (IsDowned)
            {
                OnFinishingBlow?.Invoke(attacker);
            }
        }
    }
}
