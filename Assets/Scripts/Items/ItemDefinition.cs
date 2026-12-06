using UnityEngine;

namespace Game.Items
{
    /// <summary>
    /// One kind of item (e.g. "Nails"). Create from Assets > Create > Game > Items > Item Definition.
    /// Every actual item is an ItemInstance pointing at one of these; per-item values (condition and so on)
    /// live on the instance, not here.
    /// </summary>
    [CreateAssetMenu(fileName = "NewItem", menuName = "Game/Items/Item Definition")]
    public class ItemDefinition : ScriptableObject
    {
        [Tooltip("Unique and stable: saving will use it later. Leave empty to use the asset's name.")]
        [SerializeField] private string itemId;
        [Tooltip("Shown in menus.")]
        [SerializeField] private string displayName;
        [SerializeField, TextArea(2, 6)] private string description;
        [Tooltip("Optional. Menus show just the name when there is none.")]
        [SerializeField] private Sprite icon;
        [Tooltip("How much carrying one of these counts against a container's capacity. Steps of 0.1, at least 0.1.")]
        [SerializeField, Min(0.1f)] private float encumbrance = 1f;
        [Tooltip("The model shown when the item lies on the ground, including its collider. If empty, a small grey " +
                 "cube stands in.")]
        [SerializeField] private GameObject worldPrefab;

        public string ItemId => string.IsNullOrEmpty(itemId) ? name : itemId;
        public string DisplayName => string.IsNullOrEmpty(displayName) ? name : displayName;
        public string Description => description;
        public Sprite Icon => icon;
        public float Encumbrance => encumbrance;
        public GameObject WorldPrefab => worldPrefab;

        private void OnValidate()
        {
            encumbrance = Encumbrances.Round(Mathf.Max(0.1f, encumbrance));
        }
    }

    /// <summary>Encumbrance and capacity are kept in steps of 0.1.</summary>
    public static class Encumbrances
    {
        /// <summary>Slack for float sums, so 15 items of 1.0 fit a capacity of 15.0.</summary>
        public const float Epsilon = 0.001f;

        public static float Round(float value) => Mathf.Round(value * 10f) / 10f;

        public static string Format(float value) => Round(value).ToString("0.0");
    }
}
