using System;
using UnityEngine;

namespace Game.Combat
{
    /// <summary>
    /// Hit points. Whatever reacts to hits (e.g. MonsterAI) calls TakeDamage; at zero
    /// the owner is dead and OnDied fires once.
    /// </summary>
    public class Health : MonoBehaviour
    {
        [SerializeField, Min(1)] private int maxHealth = 5;

        public int MaxHealth => maxHealth;
        public int CurrentHealth { get; private set; }
        public bool IsDead => CurrentHealth <= 0;

        /// <summary>Raised after damage is taken. Passes the amount.</summary>
        public event Action<int> OnDamaged;

        /// <summary>Raised once, when health reaches zero.</summary>
        public event Action OnDied;

        private void Awake()
        {
            CurrentHealth = maxHealth;
        }

        /// <summary>Would this much damage kill (bring health to zero or below)?</summary>
        public bool WouldKill(int damage)
        {
            return CurrentHealth - damage <= 0;
        }

        public void TakeDamage(int damage)
        {
            if (IsDead || damage <= 0)
            {
                return;
            }

            CurrentHealth = Mathf.Max(CurrentHealth - damage, 0);
            OnDamaged?.Invoke(damage);
            if (IsDead)
            {
                OnDied?.Invoke();
            }
        }
    }
}
