namespace Game.Items
{
    /// <summary>
    /// The one way items move between containers, including dropping (to the Floor) and picking up (from it).
    /// Later, timed transfers as in PZ go here too, so nothing else needs to change.
    /// </summary>
    public static class Inventory
    {
        /// <summary>
        /// Moves item from one container to the other if the destination accepts it. Returns false, with a
        /// reason for the menu's message line, if it doesn't, or if the item isn't in from.
        /// </summary>
        public static bool TryTransfer(ItemInstance item, ItemContainer from, ItemContainer to, out string reason)
        {
            if (item == null || from == null || to == null)
            {
                reason = "Nothing to move";
                return false;
            }
            if (from == to)
            {
                reason = null;
                return false;
            }
            if (!from.Contains(item))
            {
                reason = $"{item.DisplayName} is no longer in {from.Name}";
                return false;
            }
            if (!to.CanAccept(item, out reason))
            {
                return false;
            }

            from.Remove(item);
            to.Add(item);
            return true;
        }

        public static bool TryTransfer(ItemInstance item, ItemContainer from, ItemContainer to)
        {
            return TryTransfer(item, from, to, out _);
        }
    }
}
