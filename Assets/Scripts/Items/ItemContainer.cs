using System;
using System.Collections.Generic;
using UnityEngine;

namespace Game.Items
{
    public enum ContainerLimit
    {
        /// <summary>Refuses an item that would take it over capacity (cabinets, boxes, dead monsters).</summary>
        Hard,
        /// <summary>Takes anything; being over capacity has consequences elsewhere (the player moves slower).</summary>
        Soft,
        /// <summary>No capacity at all (the Floor).</summary>
        None,
    }

    /// <summary>
    /// A list of items with a capacity. Plain C#, with nothing tied to a GameObject, so that later an item (a
    /// bag) can own one. In the world it is owned by a ContainerComponent. Don't move items between
    /// containers with Add and Remove directly: use Inventory.TryTransfer, which checks the destination's limit.
    /// </summary>
    public class ItemContainer
    {
        private readonly List<ItemInstance> items = new List<ItemInstance>();

        public ItemContainer(string name, float capacity, ContainerLimit limit)
        {
            Name = name;
            Capacity = capacity;
            Limit = limit;
        }

        /// <summary>Shown in menus and messages, e.g. "Kitchen cabinet".</summary>
        public string Name { get; set; }

        public float Capacity { get; set; }

        public ContainerLimit Limit { get; set; }

        public bool IsHardLimit => Limit == ContainerLimit.Hard;

        public IReadOnlyList<ItemInstance> Items => items;

        public int Count => items.Count;

        /// <summary>Raised whenever an item is added or removed. The menu redraws from it.</summary>
        public event Action OnChanged;

        public float TotalEncumbrance
        {
            get
            {
                float total = 0f;
                foreach (ItemInstance item in items)
                {
                    total += item.Encumbrance;
                }
                return total;
            }
        }

        public bool IsOverCapacity => Limit != ContainerLimit.None && TotalEncumbrance > Capacity + Encumbrances.Epsilon;

        public bool Contains(ItemInstance item) => item != null && items.Contains(item);

        /// <summary>Whether the item may go in, by this container's limit rule.</summary>
        public bool CanAccept(ItemInstance item) => CanAccept(item, out _);

        /// <summary>Whether the item may go in; if not, reason says why, for the menu's message line.</summary>
        public virtual bool CanAccept(ItemInstance item, out string reason)
        {
            reason = null;
            if (item == null)
            {
                reason = "Nothing to move";
                return false;
            }
            if (Contains(item))
            {
                reason = $"Already in {Name}";
                return false;
            }
            if (Limit == ContainerLimit.Hard && TotalEncumbrance + item.Encumbrance > Capacity + Encumbrances.Epsilon)
            {
                reason = $"{Name} is full";
                return false;
            }
            return true;
        }

        /// <summary>Puts the item in without checking the limit (use CanAccept first, or Inventory.TryTransfer).</summary>
        public bool Add(ItemInstance item)
        {
            if (item == null || Contains(item))
            {
                return false;
            }
            items.Add(item);
            OnItemAdded(item);
            OnChanged?.Invoke();
            return true;
        }

        public bool Remove(ItemInstance item)
        {
            if (item == null || !items.Remove(item))
            {
                return false;
            }
            OnItemRemoved(item);
            OnChanged?.Invoke();
            return true;
        }

        /// <summary>Called after an item goes in (e.g. the Floor puts it on the ground).</summary>
        protected virtual void OnItemAdded(ItemInstance item) { }

        /// <summary>Called after an item comes out (e.g. the Floor takes it off the ground).</summary>
        protected virtual void OnItemRemoved(ItemInstance item) { }

        /// <summary>Replaces the contents without the add / remove hooks, for containers rebuilt from elsewhere.</summary>
        protected void SetContentsSilently(IEnumerable<ItemInstance> contents)
        {
            items.Clear();
            items.AddRange(contents);
            OnChanged?.Invoke();
        }

        /// <summary>Header text: "12.4 / 15.0", or just the total when there's no limit.</summary>
        public string EncumbranceText => Limit == ContainerLimit.None
            ? Encumbrances.Format(TotalEncumbrance)
            : $"{Encumbrances.Format(TotalEncumbrance)} / {Encumbrances.Format(Capacity)}";

        public override string ToString() => $"{Name} ({Count} items, {EncumbranceText})";
    }
}
