using UnityEngine;
using UnityEngine.Serialization;

namespace Game.Interaction
{
    /// <summary>
    /// A door the player can open and close (IInteractable) when standing
    /// within interactRange of its interaction point. Plays the open / close Animator
    /// states directly by name, so the controller needs no parameters or transitions -
    /// just the states. The main open / close pair is always used unless the door has
    /// an optional left-swing pair and Opens Left is ticked. A door that only swings one
    /// way (e.g. double doors, whose clips move both panels) leaves the left states blank.
    /// Toggling part-way through starts the other clip from the point whose pose matches
    /// the door's current one, so the door doesn't jump.
    ///
    /// The clips should have Loop Time unticked, so they hold their last frame.
    /// </summary>
    public class Door : MonoBehaviour, IInteractable
    {
        [Tooltip("Animator with the door's controller. Defaults to the first Animator on this object or its children.")]
        [SerializeField] private Animator animator;

        [Tooltip("Swing the door the 'left' way (uses the left open / close states). Untick for the 'right' way. Ignored if the left states are blank.")]
        [SerializeField] private bool opensLeft;
        [SerializeField] private bool startsOpen;

        [Header("Animator States")]
        [Tooltip("Animator state that opens the door (the right swing, or the only swing).")]
        [FormerlySerializedAs("openRightState")]
        [SerializeField] private string openState = "single_door_open_right";
        [Tooltip("Animator state that closes the door (from the right swing, or the only swing).")]
        [FormerlySerializedAs("closeRightState")]
        [SerializeField] private string closeState = "single_door_close_right";
        [Tooltip("Optional: Animator state that opens the door to the left. Leave both left states blank for a door that only swings one way.")]
        [SerializeField] private string openLeftState = "single_door_open_left";
        [Tooltip("Optional: Animator state that closes the door from the left.")]
        [SerializeField] private string closeLeftState = "single_door_close_left";

        [Header("Interaction")]
        [Tooltip("Where the player must stand near - e.g. an empty object at the middle of the doorway. Defaults to this object (often the hinge).")]
        [SerializeField] private Transform interactionPoint;
        [Tooltip("How close the player must be to the interaction point (m, ignoring height).")]
        [SerializeField, Min(0f)] private float interactRange = 1.5f;

        private Transform[] animatedTransforms;
        private Quaternion[] savedRotations;
        private Vector3[] savedPositions;

        // Which way the door swung when it was last opened, so closing uses the matching clip
        // even if the toggle is changed while the door is open.
        private bool openedLeft;

        public bool IsOpen { get; private set; }

        /// <summary>Which way the door will swing the next time it opens.</summary>
        public bool OpensLeft
        {
            get => opensLeft;
            set => opensLeft = value;
        }

        public string InteractionName => IsOpen ? "Close door" : "Open door";

        private Vector3 InteractionPosition => interactionPoint != null ? interactionPoint.position : transform.position;

        /// <summary>True if the door has a left-swing pair, so the Opens Left toggle does something.</summary>
        public bool HasLeftSwing => !string.IsNullOrEmpty(openLeftState) && !string.IsNullOrEmpty(closeLeftState);

        private string OpenState(bool left) => left && HasLeftSwing ? openLeftState : openState;
        private string CloseState(bool left) => left && HasLeftSwing ? closeLeftState : closeState;

        private void Awake()
        {
            if (animator == null)
            {
                animator = GetComponentInChildren<Animator>();
            }

            if (animator == null)
            {
                Debug.LogWarning($"{name}: Door has no Animator.", this);
            }
            else
            {
                WarnIfMissingStates(opensLeft);
            }
        }

        private void OnEnable()
        {
            Interactables.Register(this);
        }

        private void OnDisable()
        {
            Interactables.Unregister(this);
        }

        private void Start()
        {
            // Snap to the starting pose (end of the open or close clip), whatever the controller's default state is.
            IsOpen = startsOpen;
            openedLeft = opensLeft;
            string state = IsOpen ? OpenState(openedLeft) : CloseState(openedLeft);
            if (HasState(state))
            {
                animator.Play(state, 0, 1f);
            }
        }

        public bool CanInteract(Transform actor, out float distance)
        {
            Vector3 offset = actor.position - InteractionPosition;
            offset.y = 0f;
            distance = offset.magnitude;
            return distance <= interactRange;
        }

        public void Interact(Transform actor)
        {
            Toggle();
        }

        public void Toggle()
        {
            if (IsOpen)
            {
                Close();
            }
            else
            {
                Open();
            }
        }

        public void Open()
        {
            if (IsOpen)
            {
                return;
            }
            IsOpen = true;

            // If the door is still part-way through closing after a swing the other way, reopen it that way
            // rather than snapping across; the new direction is used once the door has fully shut.
            if (opensLeft != openedLeft && IsPlaying(CloseState(openedLeft)))
            {
                PlayFromMatchingTime(OpenState(openedLeft), CloseState(openedLeft));
                return;
            }

            openedLeft = opensLeft;
            PlayFromMatchingTime(OpenState(openedLeft), CloseState(openedLeft));
        }

        public void Close()
        {
            if (!IsOpen)
            {
                return;
            }
            IsOpen = false;
            PlayFromMatchingTime(CloseState(openedLeft), OpenState(openedLeft));
        }

        private bool HasState(string stateName)
        {
            return animator != null && animator.HasState(0, Animator.StringToHash(stateName));
        }

        private bool IsPlaying(string stateName)
        {
            if (animator == null)
            {
                return false;
            }
            AnimatorStateInfo current = animator.GetCurrentAnimatorStateInfo(0);
            return current.shortNameHash == Animator.StringToHash(stateName) && current.normalizedTime < 1f;
        }

        private void WarnIfMissingStates(bool left)
        {
            string open = OpenState(left);
            string close = CloseState(left);
            if (!HasState(open) || !HasState(close))
            {
                Debug.LogWarning($"{name}: Door's Animator needs states named '{open}' and '{close}' on its base layer.", this);
            }
        }

        // If the other clip is still playing, start this one from the point whose pose best matches the door's
        // current pose, so it reverses without a jump even if the two clips are timed differently.
        private void PlayFromMatchingTime(string stateName, string otherStateName)
        {
            if (animator == null)
            {
                return;
            }
            if (!HasState(stateName))
            {
                WarnIfMissingStates(openedLeft);
                return;
            }

            float startTime = 0f;
            AnimatorStateInfo current = animator.GetCurrentAnimatorStateInfo(0);
            if (current.shortNameHash == Animator.StringToHash(otherStateName) && current.normalizedTime < 1f)
            {
                AnimationClip clip = FindClip(stateName);
                startTime = clip != null
                    ? FindClosestPoseTime(clip)
                    : 1f - Mathf.Clamp01(current.normalizedTime); // assume the clips mirror each other
            }
            animator.Play(stateName, 0, startTime);
        }

        // Assumes each state plays a clip of the same name (as when a clip is dragged into the Animator window).
        private AnimationClip FindClip(string clipName)
        {
            RuntimeAnimatorController controller = animator.runtimeAnimatorController;
            if (controller == null)
            {
                return null;
            }
            foreach (AnimationClip clip in controller.animationClips)
            {
                if (clip.name == clipName)
                {
                    return clip;
                }
            }
            return null;
        }

        /// <summary>
        /// Samples the clip at evenly spaced times and returns the normalized time whose pose is closest
        /// to the door's current one. The pose is restored afterwards; the Animator overwrites it anyway.
        /// </summary>
        private float FindClosestPoseTime(AnimationClip clip)
        {
            const int samples = 30;
            GameObject root = animator.gameObject;
            if (animatedTransforms == null)
            {
                animatedTransforms = root.GetComponentsInChildren<Transform>();
                savedRotations = new Quaternion[animatedTransforms.Length];
                savedPositions = new Vector3[animatedTransforms.Length];
            }

            for (int i = 0; i < animatedTransforms.Length; i++)
            {
                savedRotations[i] = animatedTransforms[i].localRotation;
                savedPositions[i] = animatedTransforms[i].localPosition;
            }

            float bestTime = 0f;
            float bestDifference = float.MaxValue;
            for (int s = 0; s <= samples; s++)
            {
                float t = s / (float)samples;
                clip.SampleAnimation(root, t * clip.length);

                float difference = 0f;
                for (int i = 0; i < animatedTransforms.Length; i++)
                {
                    difference += Quaternion.Angle(animatedTransforms[i].localRotation, savedRotations[i]);
                    difference += Vector3.Distance(animatedTransforms[i].localPosition, savedPositions[i]) * 100f; // 1 cm ~ 1 degree
                }

                if (difference < bestDifference)
                {
                    bestDifference = difference;
                    bestTime = t;
                }
            }

            for (int i = 0; i < animatedTransforms.Length; i++)
            {
                animatedTransforms[i].localRotation = savedRotations[i];
                animatedTransforms[i].localPosition = savedPositions[i];
            }
            return bestTime;
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.2f, 0.8f, 1f, 0.8f);
            Vector3 center = InteractionPosition;
            const int segments = 32;
            Vector3 previous = center + new Vector3(interactRange, 0f, 0f);
            for (int i = 1; i <= segments; i++)
            {
                float a = i / (float)segments * Mathf.PI * 2f;
                Vector3 next = center + new Vector3(Mathf.Cos(a) * interactRange, 0f, Mathf.Sin(a) * interactRange);
                Gizmos.DrawLine(previous, next);
                previous = next;
            }
        }
    }
}
