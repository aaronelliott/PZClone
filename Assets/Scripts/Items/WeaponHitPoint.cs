using UnityEngine;

namespace Game.Items
{
    /// <summary>
    /// Optional marker inside a weapon's hand model: while the weapon is drawn, its moves aim the hitbox here
    /// (e.g. at a spear's tip), following the model through the animation. Without one, they use the player's
    /// MeleeHitbox Default Hit Point, a fixed spot in front of the player (as the baseball bat does).
    /// </summary>
    public class WeaponHitPoint : MonoBehaviour
    {
    }
}
