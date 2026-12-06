using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Game.Player
{
    public enum Weapon
    {
        None,
        Bat,
        Shotgun,
    }

    /// <summary>
    /// Cycles empty hands -> baseball bat -> shotgun -> empty hands on each press of
    /// the ToggleWeapon action. Only the equipped weapon's model is shown. Presses
    /// during a combat move or while a weapon is raised in its stance are ignored.
    /// </summary>
    public class PlayerEquipment : MonoBehaviour
    {
        // Order the button cycles through.
        private static readonly Weapon[] CycleOrder = { Weapon.None, Weapon.Bat, Weapon.Shotgun };

        [Tooltip("Button action - InputSystem_Actions > Player/ToggleWeapon (d-pad right).")]
        [SerializeField] private InputActionReference toggleWeaponAction;
        [Tooltip("The bat model (e.g. Baseball_bat). Shown only while the bat is equipped.")]
        [SerializeField] private GameObject batModel;
        [Tooltip("The shotgun model (e.g. Shotgun). Shown only while the shotgun is equipped.")]
        [SerializeField] private GameObject shotgunModel;
        [SerializeField] private Weapon startingWeapon = Weapon.None;

        private PlayerCombat combat;

        public Weapon CurrentWeapon { get; private set; }
        public bool IsBatEquipped => CurrentWeapon == Weapon.Bat;
        public bool IsShotgunEquipped => CurrentWeapon == Weapon.Shotgun;
        public event Action<Weapon> OnWeaponChanged;

        private void Awake()
        {
            combat = GetComponent<PlayerCombat>();
            SetWeapon(startingWeapon);
        }

        private void OnEnable()
        {
            toggleWeaponAction.action.Enable();
            toggleWeaponAction.action.performed += OnToggleWeapon;
        }

        private void OnDisable()
        {
            toggleWeaponAction.action.performed -= OnToggleWeapon;
            toggleWeaponAction.action.Disable();
        }

        private void OnToggleWeapon(InputAction.CallbackContext ctx)
        {
            // Not mid-move, and don't put a weapon away while it's raised; lower it first.
            if (combat != null && (combat.IsPerformingMove || combat.IsInStance))
            {
                return;
            }

            int index = Array.IndexOf(CycleOrder, CurrentWeapon);
            SetWeapon(CycleOrder[(index + 1) % CycleOrder.Length]);
        }

        public void SetWeapon(Weapon weapon)
        {
            CurrentWeapon = weapon;
            if (batModel != null)
            {
                batModel.SetActive(weapon == Weapon.Bat);
            }
            if (shotgunModel != null)
            {
                shotgunModel.SetActive(weapon == Weapon.Shotgun);
            }
            OnWeaponChanged?.Invoke(weapon);
        }
    }
}
