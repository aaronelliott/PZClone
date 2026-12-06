using Game.Combat;
using UnityEngine;

namespace Game.Player
{
    /// <summary>
    /// What happens to the player when an attack lands. For now it just reports
    /// the hit; health, knockback etc. can hang off OnHit later.
    /// </summary>
    [RequireComponent(typeof(HitReceiver))]
    public class PlayerHitReaction : MonoBehaviour
    {
        private HitReceiver hitReceiver;

        private void Awake()
        {
            hitReceiver = GetComponent<HitReceiver>();
        }

        private void OnEnable()
        {
            hitReceiver.OnHit += OnHit;
        }

        private void OnDisable()
        {
            hitReceiver.OnHit -= OnHit;
        }

        private void OnHit(HitInfo hit)
        {
            Debug.Log("The monster had hit you.", hit.attacker);
        }
    }
}
