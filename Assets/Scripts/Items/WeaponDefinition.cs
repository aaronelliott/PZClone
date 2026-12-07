using System.Collections.Generic;
using Game.Combat;
using Game.Player;
using UnityEngine;

namespace Game.Items
{
    /// <summary>Where a drawn weapon's hand model is attached.</summary>
    public enum WeaponAttachment
    {
        /// <summary>Follows the right hand (through a ParentConstraint, see WeaponDefinition).</summary>
        RightHand,
        /// <summary>Follows the left hand.</summary>
        LeftHand,
        /// <summary>Fixed to the body (the player's root), not following either hand.</summary>
        Body,
    }

    /// <summary>
    /// An item that can be put in a quick slot and drawn into the hands. Create from Assets > Create > Game > Items >
    /// Weapon Definition. Being an ItemDefinition, a weapon goes in containers, on the Floor and in the menu like
    /// any other item.
    ///
    /// Drawn, its Hand Model is placed on the player and its Stance, Moves and (for a gun) Blast become the
    /// player's. The Animator states, triggers and parameters they name must be in the player's Animator
    /// Controller; Animation Events on those clips reach PlayerCombat, MeleeHitbox and ShotgunBlast as before.
    ///
    /// Attaching: the player's hands are scaled unevenly, so a model parented under a hand would be skewed.
    /// Instead the model goes under the player's root and a ParentConstraint makes it follow the hand, with
    /// Attach Position / Rotation as the constraint's offsets in the hand's space. With Body, they are the
    /// model's local position and rotation under the player's root. Attach Scale is always the local scale
    /// under the root.
    ///
    /// Moves aim the hitbox at, in order: the move's own Hit Point (leave empty here: a definition can't
    /// point at the player), a WeaponHitPoint inside the Hand Model, or the player's MeleeHitbox Default Hit
    /// Point.
    /// </summary>
    [CreateAssetMenu(fileName = "NewWeapon", menuName = "Game/Items/Weapon Definition")]
    public class WeaponDefinition : ItemDefinition
    {
        [Header("In the Hands")]
        [Tooltip("Shown while drawn. Colliders on it are removed when it's drawn. Separate from the World Prefab " +
                 "(the model on the ground).")]
        [SerializeField] private GameObject handModel;
        [SerializeField] private WeaponAttachment attachment = WeaponAttachment.RightHand;
        [Tooltip("Hands: offset from the hand, in the hand's space. Body: local position under the player's root.")]
        [SerializeField] private Vector3 attachPosition;
        [Tooltip("Hands: rotation offset from the hand (degrees). Body: local rotation under the player's root.")]
        [SerializeField] private Vector3 attachRotation;
        [Tooltip("Local scale under the player's root.")]
        [SerializeField] private Vector3 attachScale = Vector3.one;

        [Header("Combat")]
        [Tooltip("Raised by look mode while this weapon is drawn. Leave Raise State empty for none.")]
        [SerializeField] private PlayerCombat.Stance stance = new PlayerCombat.Stance();
        [Tooltip("Moves available while this weapon is drawn, checked top to bottom (after the player's own moves).")]
        [SerializeField] private List<PlayerCombat.Move> moves = new List<PlayerCombat.Move>();
        [Tooltip("A gun: its shoot clip's FireShotgun event uses the Blast settings below.")]
        [SerializeField] private bool firesBlast;
        [SerializeField] private ShotgunBlast.Settings blast = new ShotgunBlast.Settings();

        public GameObject HandModel => handModel;
        public WeaponAttachment Attachment => attachment;
        public Vector3 AttachPosition => attachPosition;
        public Vector3 AttachRotation => attachRotation;
        public Vector3 AttachScale => attachScale;

        /// <summary>The stance look mode raises, or null if this weapon has none.</summary>
        public PlayerCombat.Stance Stance => stance != null && !string.IsNullOrEmpty(stance.raiseState) ? stance : null;

        public IReadOnlyList<PlayerCombat.Move> Moves => moves;

        /// <summary>The blast settings if this is a gun, else null.</summary>
        public ShotgunBlast.Settings Blast => firesBlast ? blast : null;
    }
}
