using System;

namespace Game.Items
{
    /// <summary>
    /// One actual item, wherever it is: in a container or lying on the ground (GroundItem). Holds only its
    /// definition for now; per-item values such as condition go here in later phases, and they travel with
    /// the item because moving it moves this object, never a copy.
    /// </summary>
    [Serializable]
    public class ItemInstance
    {
        public ItemDefinition Definition { get; }

        public ItemInstance(ItemDefinition definition)
        {
            Definition = definition ?? throw new ArgumentNullException(nameof(definition));
        }

        public float Encumbrance => Definition.Encumbrance;

        public string DisplayName => Definition.DisplayName;

        /// <summary>
        /// Whether the menu may show this and other in one row with a count. Same definition for now; once
        /// items have per-item values, items that differ will stop grouping here.
        /// </summary>
        public bool GroupsWith(ItemInstance other) => other != null && other.Definition == Definition;

        public override string ToString() => DisplayName;
    }
}
