using System;
using Game.Rendering;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Game.Player
{
    /// <summary>
    /// Toggles stealth mode on each press of the ToggleStealth action (left stick click).
    /// Entering stealth fades the character out and slows their movement; leaving it
    /// fades them back in. Monsters' vision is also reduced against a stealthy player
    /// (see MonsterAI's Perception).
    /// </summary>
    public class PlayerStealth : MonoBehaviour
    {
        [Tooltip("Button action - InputSystem_Actions > Player/ToggleStealth (left stick click).")]
        [SerializeField] private InputActionReference toggleStealthAction;
        [Tooltip("Fade driven by stealth. Defaults to the CharacterFade on this object.")]
        [SerializeField] private CharacterFade fade;
        [Tooltip("Movement speed in stealth mode, as a fraction of normal.")]
        [SerializeField, Range(0.05f, 1f)] private float moveSpeedMultiplier = 0.5f;

        public bool IsStealthed { get; private set; }

        /// <summary>What to multiply movement speed by right now: moveSpeedMultiplier in stealth, otherwise 1.</summary>
        public float CurrentSpeedMultiplier => IsStealthed ? moveSpeedMultiplier : 1f;
        public event Action<bool> OnStealthChanged;

        private void Awake()
        {
            if (fade == null)
            {
                fade = GetComponent<CharacterFade>();
            }
        }

        private void OnEnable()
        {
            if (toggleStealthAction == null)
            {
                Debug.LogWarning($"{name}: PlayerStealth has no Toggle Stealth Action assigned.", this);
                return;
            }
            toggleStealthAction.action.Enable();
            toggleStealthAction.action.performed += OnToggleStealth;
        }

        private void OnDisable()
        {
            if (toggleStealthAction == null)
            {
                return;
            }
            toggleStealthAction.action.performed -= OnToggleStealth;
            toggleStealthAction.action.Disable();
        }

        private void OnToggleStealth(InputAction.CallbackContext ctx)
        {
            SetStealth(!IsStealthed);
        }

        public void SetStealth(bool stealthed)
        {
            if (stealthed == IsStealthed)
            {
                return;
            }

            IsStealthed = stealthed;
            if (fade != null)
            {
                if (stealthed)
                {
                    fade.FadeOut();
                }
                else
                {
                    fade.FadeIn();
                }
            }
            OnStealthChanged?.Invoke(stealthed);
        }
    }
}
