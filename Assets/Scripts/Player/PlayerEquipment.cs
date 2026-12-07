using System;
using Game.Combat;
using Game.Items;
using Game.Items.UI;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.InputSystem;

namespace Game.Player
{
    public enum QuickSlot
    {
        None,
        West,
        East,
    }

    /// <summary>
    /// Two quick slots, West and East (d-pad left / right, keyboard 1 / 2), like items slung over each shoulder.
    /// Each holds one item from the player's own container (a reference to that ItemInstance, never a copy).
    /// Pressing a slot's button draws its weapon into the hands, putting away anything else first; pressing it
    /// again puts it away. At most one item is in the hands.
    ///
    /// Slots are assigned in the container menu (ContainerMenu calls Assign). When a slotted item leaves the
    /// player's container (dropped, put in a cabinet), its slot clears and, if it was drawn, the hands empty.
    ///
    /// The drawn weapon's hand model is placed as its WeaponDefinition says; its stance and moves become
    /// PlayerCombat's, and a gun's blast settings ShotgunBlast's. Presses are ignored mid-move, while a weapon
    /// is raised in its stance and while climbing. The player starts with empty hands and empty slots.
    /// </summary>
    [RequireComponent(typeof(ContainerComponent))]
    public class PlayerEquipment : MonoBehaviour
    {
        [Tooltip("The project's input actions (InputSystem_Actions). If empty, taken from the PlayerContextAction's " +
                 "action. Uses Player/QuickSlotWest and Player/QuickSlotEast.")]
        [SerializeField] private InputActionAsset inputActions;
        [Tooltip("The player's right hand, for weapons that follow it.")]
        [SerializeField] private Transform rightHand;
        [Tooltip("The player's left hand, for weapons that follow it.")]
        [SerializeField] private Transform leftHand;
        [Tooltip("Show the quick-slot display in the bottom-left corner of the screen.")]
        [SerializeField] private bool showHud = true;

        private ContainerComponent own;
        private PlayerCombat combat;
        private PlayerAgentController agentController;
        private ShotgunBlast shotgunBlast;
        private InputAction westAction;
        private InputAction eastAction;
        private QuickSlotHud hud;

        private GameObject handModel;

        /// <summary>The item in the West slot, or null.</summary>
        public ItemInstance West { get; private set; }

        /// <summary>The item in the East slot, or null.</summary>
        public ItemInstance East { get; private set; }

        /// <summary>Which slot's item is in the hands (None: empty hands).</summary>
        public QuickSlot Drawn { get; private set; }

        /// <summary>The weapon in the hands, or null.</summary>
        public WeaponDefinition DrawnWeapon => ItemIn(Drawn)?.Definition as WeaponDefinition;

        /// <summary>The drawn hand model's WeaponHitPoint, or null (moves then use the hitbox's default point).</summary>
        public Transform DrawnHitPoint { get; private set; }

        /// <summary>Raised when a slot is assigned or cleared, or something is drawn or put away.</summary>
        public event Action OnChanged;

        public static bool IsEquippable(ItemInstance item) => item != null && item.Definition is WeaponDefinition;

        public ItemInstance ItemIn(QuickSlot slot)
        {
            switch (slot)
            {
                case QuickSlot.West: return West;
                case QuickSlot.East: return East;
                default: return null;
            }
        }

        /// <summary>The slot holding item, or None.</summary>
        public QuickSlot SlotOf(ItemInstance item)
        {
            if (item == null)
            {
                return QuickSlot.None;
            }
            if (West == item)
            {
                return QuickSlot.West;
            }
            return East == item ? QuickSlot.East : QuickSlot.None;
        }

        private void Awake()
        {
            own = GetComponent<ContainerComponent>();
            combat = GetComponent<PlayerCombat>();
            agentController = GetComponent<PlayerAgentController>();
            shotgunBlast = GetComponent<ShotgunBlast>();

            if (inputActions == null)
            {
                var contextAction = GetComponent<PlayerContextAction>();
                inputActions = contextAction != null ? contextAction.ActionAsset : null;
            }
            if (inputActions != null)
            {
                westAction = inputActions.FindAction("Player/QuickSlotWest");
                eastAction = inputActions.FindAction("Player/QuickSlotEast");
            }
            if (westAction == null || eastAction == null)
            {
                Debug.LogWarning($"{name}: PlayerEquipment can't find Player/QuickSlotWest and Player/QuickSlotEast in its Input Actions.", this);
            }
            if (rightHand == null || leftHand == null)
            {
                Debug.LogWarning($"{name}: PlayerEquipment needs its Right Hand and Left Hand set to attach weapons to them.", this);
            }
        }

        private void Start()
        {
            if (showHud)
            {
                hud = QuickSlotHud.Create(this);
            }
        }

        private void OnEnable()
        {
            if (westAction != null)
            {
                westAction.Enable();
                westAction.performed += OnWestPressed;
            }
            if (eastAction != null)
            {
                eastAction.Enable();
                eastAction.performed += OnEastPressed;
            }
            if (own != null && own.Container != null)
            {
                own.Container.OnChanged += OnContainerChanged;
            }
        }

        private void OnDisable()
        {
            if (westAction != null)
            {
                westAction.performed -= OnWestPressed;
            }
            if (eastAction != null)
            {
                eastAction.performed -= OnEastPressed;
            }
            if (own != null && own.Container != null)
            {
                own.Container.OnChanged -= OnContainerChanged;
            }
        }

        private void OnDestroy()
        {
            if (hud != null)
            {
                Destroy(hud.gameObject);
            }
        }

        private void OnWestPressed(InputAction.CallbackContext ctx) => Toggle(QuickSlot.West);

        private void OnEastPressed(InputAction.CallbackContext ctx) => Toggle(QuickSlot.East);

        // ---------------------------------------------------------------- drawing

        /// <summary>
        /// Draws the slot's item, or puts it away if it's the one drawn. Nothing if the slot is empty, or the player
        /// is mid-move, has a weapon raised or is climbing.
        /// </summary>
        public void Toggle(QuickSlot slot)
        {
            if (!CanSwap() || ItemIn(slot) == null)
            {
                return;
            }
            SetDrawn(Drawn == slot ? QuickSlot.None : slot);
        }

        private bool CanSwap()
        {
            if (combat != null && (combat.IsPerformingMove || combat.IsInStance))
            {
                return false;
            }
            return agentController == null || !agentController.IsClimbing;
        }

        private void SetDrawn(QuickSlot slot)
        {
            if (handModel != null)
            {
                handModel.SetActive(false);
                Destroy(handModel);
                handModel = null;
            }
            DrawnHitPoint = null;
            Drawn = slot;

            WeaponDefinition weapon = DrawnWeapon;
            if (weapon != null && weapon.HandModel != null)
            {
                handModel = CreateHandModel(weapon);
                WeaponHitPoint hitPoint = handModel.GetComponentInChildren<WeaponHitPoint>(true);
                DrawnHitPoint = hitPoint != null ? hitPoint.transform : null;
            }
            else if (weapon != null)
            {
                Debug.LogWarning($"{name}: {weapon.name} has no Hand Model, so nothing shows in the hands.", this);
            }

            if (shotgunBlast != null)
            {
                shotgunBlast.Current = weapon != null ? weapon.Blast : null;
            }
            OnChanged?.Invoke();
        }

        // Under the player's root (not the hand, whose uneven scale would skew it), following the hand through a
        // ParentConstraint, or fixed to the body.
        private GameObject CreateHandModel(WeaponDefinition weapon)
        {
            GameObject model = Instantiate(weapon.HandModel, transform);
            model.name = weapon.HandModel.name;
            foreach (Collider collider in model.GetComponentsInChildren<Collider>(true))
            {
                Destroy(collider); // the hand model is only for show; sight and hits ignore it
            }

            model.transform.localScale = weapon.AttachScale;
            Transform hand = weapon.Attachment == WeaponAttachment.RightHand ? rightHand
                : weapon.Attachment == WeaponAttachment.LeftHand ? leftHand
                : null;

            if (hand == null)
            {
                if (weapon.Attachment != WeaponAttachment.Body)
                {
                    Debug.LogWarning($"{name}: no {weapon.Attachment} set on PlayerEquipment; {weapon.name} is fixed to the body.", this);
                }
                model.transform.localPosition = weapon.AttachPosition;
                model.transform.localRotation = Quaternion.Euler(weapon.AttachRotation);
                return model;
            }

            var constraint = model.AddComponent<ParentConstraint>();
            constraint.AddSource(new ConstraintSource { sourceTransform = hand, weight = 1f });
            constraint.SetTranslationOffset(0, weapon.AttachPosition);
            constraint.SetRotationOffset(0, weapon.AttachRotation);
            constraint.weight = 1f;
            constraint.locked = true;
            constraint.constraintActive = true;
            return model;
        }

        // ---------------------------------------------------------------- assigning

        /// <summary>
        /// Puts item in slot, as the container menu does: replaces what was there (which stays in the inventory),
        /// moves it if it was in the other slot, and clears the slot if it was already there. An item in the
        /// hands that is reassigned or cleared is put away. Returns false, with a message, if item can't be
        /// equipped or isn't carried.
        /// </summary>
        public bool Assign(ItemInstance item, QuickSlot slot, out string message)
        {
            message = null;
            if (slot == QuickSlot.None)
            {
                return false;
            }
            if (!IsEquippable(item))
            {
                message = item != null ? $"Can't equip {item.DisplayName}" : null;
                return false;
            }
            if (own == null || own.Container == null || !own.Container.Contains(item))
            {
                message = $"{item.DisplayName} isn't in your inventory";
                return false;
            }

            QuickSlot current = SlotOf(item);
            bool clearing = current == slot;

            // Whatever leaves the hands through this is put away.
            ItemInstance displaced = ItemIn(slot);
            bool putAway = (Drawn != QuickSlot.None && Drawn == current) || (Drawn == slot && displaced != item) || (clearing && Drawn == slot);

            if (current != QuickSlot.None)
            {
                SetSlot(current, null);
            }
            if (!clearing)
            {
                SetSlot(slot, item);
            }

            if (putAway)
            {
                SetDrawn(QuickSlot.None);
            }
            else
            {
                OnChanged?.Invoke();
            }
            return true;
        }

        private void SetSlot(QuickSlot slot, ItemInstance item)
        {
            if (slot == QuickSlot.West)
            {
                West = item;
            }
            else if (slot == QuickSlot.East)
            {
                East = item;
            }
        }

        // A slotted item that has left the player's container clears its slot (and leaves the hands).
        private void OnContainerChanged()
        {
            bool changed = false;
            foreach (QuickSlot slot in new[] { QuickSlot.West, QuickSlot.East })
            {
                ItemInstance item = ItemIn(slot);
                if (item == null || own.Container.Contains(item))
                {
                    continue;
                }
                SetSlot(slot, null);
                changed = true;
                if (Drawn == slot)
                {
                    SetDrawn(QuickSlot.None); // raises OnChanged
                    changed = false;
                }
            }
            if (changed)
            {
                OnChanged?.Invoke();
            }
        }
    }
}
