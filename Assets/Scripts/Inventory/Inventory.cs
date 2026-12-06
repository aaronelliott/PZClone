using System;
using System.Collections.Generic;
using UnityEngine;

namespace Game.Inventory
{
    /// <summary>
    /// Fixed-capacity, slot-based inventory with stacking. Capacity is
    /// deliberately limited (set in the Inspector) so scavenging decisions -
    /// what to carry, what to leave behind - actually matter.
    /// </summary>
    public class Inventory : MonoBehaviour
    {
        [SerializeField] private int capacity = 12;
        [SerializeField] private List<InventorySlot> slots = new List<InventorySlot>();

        public event Action OnInventoryChanged;

        public int Capacity => capacity;
        public IReadOnlyList<InventorySlot> Slots => slots;

        private void Awake()
        {
            while (slots.Count < capacity)
            {
                slots.Add(new InventorySlot());
            }
        }

        /// <summary>Fills existing stacks first, then empty slots. Returns the amount that would NOT fit.</summary>
        public int AddItem(ItemDefinition item, int quantity)
        {
            if (item == null || quantity <= 0)
            {
                return quantity;
            }

            int remaining = quantity;

            foreach (InventorySlot slot in slots)
            {
                if (remaining <= 0) break;
                if (slot.item != item) continue;

                int spaceInStack = item.MaxStackSize - slot.quantity;
                if (spaceInStack <= 0) continue;

                int amountToAdd = Mathf.Min(spaceInStack, remaining);
                slot.quantity += amountToAdd;
                remaining -= amountToAdd;
            }

            foreach (InventorySlot slot in slots)
            {
                if (remaining <= 0) break;
                if (!slot.IsEmpty) continue;

                int amountToAdd = Mathf.Min(item.MaxStackSize, remaining);
                slot.item = item;
                slot.quantity = amountToAdd;
                remaining -= amountToAdd;
            }

            if (remaining != quantity)
            {
                OnInventoryChanged?.Invoke();
            }

            return remaining;
        }

        /// <summary>Removes up to quantity of item across slots. Returns the amount actually removed.</summary>
        public int RemoveItem(ItemDefinition item, int quantity)
        {
            if (item == null || quantity <= 0)
            {
                return 0;
            }

            int remaining = quantity;

            foreach (InventorySlot slot in slots)
            {
                if (remaining <= 0) break;
                if (slot.item != item) continue;

                int amountToRemove = Mathf.Min(slot.quantity, remaining);
                slot.quantity -= amountToRemove;
                remaining -= amountToRemove;

                if (slot.quantity <= 0)
                {
                    slot.Clear();
                }
            }

            int removed = quantity - remaining;
            if (removed > 0)
            {
                OnInventoryChanged?.Invoke();
            }

            return removed;
        }

        public int GetTotalCount(ItemDefinition item)
        {
            int total = 0;
            foreach (InventorySlot slot in slots)
            {
                if (slot.item == item)
                {
                    total += slot.quantity;
                }
            }
            return total;
        }

        public bool HasAtLeast(ItemDefinition item, int quantity)
        {
            return GetTotalCount(item) >= quantity;
        }

        public bool HasFreeSpaceFor(ItemDefinition item, int quantity)
        {
            int remaining = quantity;
            foreach (InventorySlot slot in slots)
            {
                if (remaining <= 0) break;

                if (slot.item == item)
                {
                    remaining -= Mathf.Max(0, item.MaxStackSize - slot.quantity);
                }
                else if (slot.IsEmpty)
                {
                    remaining -= item.MaxStackSize;
                }
            }
            return remaining <= 0;
        }
    }
}
