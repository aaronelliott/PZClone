using UnityEngine;

namespace Game.Inventory
{
    public enum ItemType { Material, Consumable, Weapon, Ammo, Key, Misc }

    [CreateAssetMenu(fileName = "NewItem", menuName = "Game/Inventory/Item Definition")]
    public class ItemDefinition : ScriptableObject
    {
        [SerializeField] private string itemId;
        [SerializeField] private string displayName;
        [SerializeField] private Sprite icon;
        [SerializeField] private ItemType itemType = ItemType.Misc;
        [SerializeField, Min(1)] private int maxStackSize = 1;
        [SerializeField, TextArea] private string description;

        public string ItemId => string.IsNullOrEmpty(itemId) ? name : itemId;
        public string DisplayName => displayName;
        public Sprite Icon => icon;
        public ItemType ItemType => itemType;
        public int MaxStackSize => maxStackSize;
        public string Description => description;
    }
}
