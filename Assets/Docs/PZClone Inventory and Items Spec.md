# PZClone Inventory and Items Spec

Dec 6, 2026 · @Aaron Elliott

## Scope

This phase builds the foundation for items: defining them, holding them in containers, moving them between containers, and dropping them on the ground. There is one generic item type. Weapons, tools, clothing, food and bags come in later phases, so the design must leave room for them without building them now.

The game is gamepad-first. Every screen in this phase must be fully usable with a controller alone.

## Design decisions

| Topic | Decision |
| --- | --- |
| Item data | A ScriptableObject definition per kind of item, plus an instance per actual item for per-item values |
| Stacking | One instance per item. The menu groups identical items into one row with a count |
| Game time | The game does not pause while a menu is open |
| Player limit | Soft: the player can carry over their limit, with a movement penalty |
| World container limit | Hard: a container refuses items past its limit |
| Bags | Not in this phase. The code must allow a container to live inside an item later |
| Starting contents | Each world container has an Inspector list of starting items. Loot tables come later |
| UI | uGUI with the Input System UI Input Module, chosen for its established controller navigation |

## Data model

Three classes carry the system. Only the container component is attached to GameObjects; the item and container data are plain C# so they can later live inside other items.

### ItemDefinition (ScriptableObject)

One asset per kind of item, created from the Assets menu.

| Field | Type | Notes |
| --- | --- | --- |
| Item ID | string | Unique, stable. Used for saving later. Defaults to the asset name if empty |
| Display name | string | Shown in menus |
| Description | string | Optional, multi-line |
| Icon | Sprite | Optional. Menus show the name if there is none |
| Encumbrance | float | Steps of 0.1. Must be greater than 0 |
| World prefab | GameObject | The model shown when the item is on the ground. Includes its collider |

### ItemInstance (plain C# class)

One per actual item. Holds a reference to its definition and nothing else yet. Condition and other per-item values are added here in later phases. Every item that exists, in a container or on the ground, is one ItemInstance.

### ItemContainer (plain C# class)

Holds a list of ItemInstances and a capacity (float). It has:

- `TotalEncumbrance`, the sum of its items
- `CanAccept(item)`, which applies the container's limit rule (hard or soft)
- `Add`, `Remove` and `Contains`
- an `OnChanged` event the menu listens to
- a flag for whether the limit is hard or soft

Nothing about ItemContainer may depend on a GameObject, so a bag item can own one later.

### ContainerComponent (MonoBehaviour)

The thin wrapper placed on cabinets, boxes, the player and monsters. It owns one ItemContainer and exposes the Inspector fields: display name ("Kitchen cabinet"), capacity, limit type and starting items. At startup it creates an ItemInstance for each starting item.

### Moving items

Every move between containers goes through one function, for example `Inventory.TryTransfer(item, from, to)`. It checks the destination's limit, removes the item from one container and adds it to the other. Dropping and picking up use it too. Timed transfers, as in PZ, will be added later in this one place.

## Containers in the world

### World containers

Cabinets, boxes and similar objects get a ContainerComponent with a hard limit. Each also implements the existing `IInteractable` interface (the one doors use), so the context action button opens it. Its interaction name reads "Search " plus the container's display name.

### Monsters

Monsters get a ContainerComponent. It can be searched only once the monster is dead. A live monster is not an interactable.

### The floor

The ground near the player acts as a container called "Floor", as in PZ:

- It lists every item lying on the ground within a set radius of the player (about 1.5 m, tunable).
- Moving an item to Floor drops it. Moving an item from Floor picks it up.
- It has no limit.
- It is built on the fly from nearby ground items, not stored.

### Dropping

A dropped item appears as its definition's world prefab at the player's feet. Each ground object holds its ItemInstance, so per-item values survive being dropped and picked up. Several dropped items are spread slightly so they don't overlap exactly. They are placed on the NavMesh surface; no physics is needed.

There is no separate pick-up button. The player picks items up through the menu's Floor panel.

## Encumbrance

Every item has an encumbrance value and every container a capacity, both in steps of 0.1. Menus show each container's total against its capacity, for example `12.4 / 15.0`.

| Container | Limit | Over the limit |
| --- | --- | --- |
| World containers | Hard | The transfer is refused and the menu says why |
| Monsters (dead) | Hard | Same as world containers |
| Floor | None | — |
| Player | Soft | Allowed, with a movement penalty |

### Player penalty

At or under capacity, the player moves at normal speed. Over capacity, movement speed drops in proportion to how far over they are, down to a minimum. Starting values, all tunable in the Inspector:

- Player capacity: 15.0
- Speed at 2× capacity: 50% of normal
- Minimum speed: 30% of normal, however much is carried

The penalty multiplies with the existing stealth speed multiplier in `PlayerAgentController`. The menu shows the player's total in a warning colour while over capacity.

## Container menu

One menu handles taking, putting, dropping and picking up. It opens in two ways:

- **Searching a container** with the context action button: the left panel shows the player, the right panel shows that container.
- **Opening your own inventory** with a dedicated button: the left panel shows the player, the right panel shows Floor.

### Layout

- Two panels, one at each side of the screen, leaving the centre clear so the player can see their character and anything approaching.
- Panel backgrounds about 85% opaque, so the game shows through slightly without making the text hard to read. The value is tunable.
- Each panel header shows the container's name and its total against capacity.
- The right panel has tabs when more than one source is in reach: the searched container, Floor, and any other containers within reach.
- Each row shows the icon (if any), the name, the count when grouped ("Nails ×12") and the encumbrance.
- A short message line shows refusals, for example "Cabinet is full".

### Controls (suggested)

| Input | Action |
| --- | --- |
| Left stick or d-pad up/down | Move through the list |
| Left stick or d-pad left/right | Switch between the left and right panels |
| LB / RB | Switch tabs in the right panel |
| A | Move one of the selected item to the other panel |
| X | Move all of the selected row to the other panel |
| B | Close the menu |
| Inventory button (View, or d-pad up) | Open own inventory; press again to close |

The inventory button must not clash with existing bindings: A is the context action, d-pad right toggles weapons, left stick click toggles stealth, and the triggers are combat.

### While the menu is open

- The game keeps running.
- Movement and combat input are off. Switch from the Player action map to the UI action map on open, and back on close.
- The selection stays on the same row after a transfer, or the next row if that one emptied, so repeated A presses work quickly.

### Closing

B closes the menu in one press from anywhere in it, with no confirmation. The menu also closes by itself when:

- the player is hit (connect this once the player has health)
- the searched container is no longer within reach, or is destroyed

Control returns to the player on the same frame the menu closes.

## Changes to existing code

### First: remove the old inventory files

Do this before writing any new code, so the old classes don't conflict with the new ones.

1. Check whether anything uses these files. Search every scene (`.unity`), prefab (`.prefab`) and asset (`.asset`) under `Assets` for each script's GUID (from its `.meta` file), and search the C# code for the class names. Include the `item_dev` scene.
   - `Assets/Scripts/Inventory/Inventory.cs`
   - `Assets/Scripts/Inventory/InventorySlot.cs`
   - `Assets/Scripts/Inventory/ItemPickup.cs`
   - `Assets/Scripts/Inventory/ItemDefinition.cs`
   - any `ItemDefinition` assets (`.asset` files whose script GUID matches `ItemDefinition.cs`)
2. Delete every file on that list that nothing uses, together with its `.meta` file.
3. If something does use one of them, don't delete it. Report what uses it and ask before changing it.
4. Report which files were deleted.

The new `ItemDefinition` is then written fresh, not adapted from the old one.

| Existing code | Change |
| --- | --- |
| `Inventory`, `InventorySlot`, `ItemPickup` | Delete if unused (see above). They use fixed slots and stacks, which don't fit this design |
| `ItemDefinition` | Delete the old one if unused (see above), then write the new one to the fields in Data model |
| `PlayerAgentController` | Multiply speed by the encumbrance penalty, alongside the stealth multiplier |
| `PlayerContextAction` | No change needed: containers register as interactables like doors do |
| `MonsterAI` | Make the monster's container searchable when it enters the Dead state |
| `InputSystem_Actions` | Add the inventory button and the menu controls to the UI action map |
| `PlayerEquipment` (bat, shotgun) | No change in this phase. Weapons become items in a later phase |

Commit to Git before starting, and do the work on a branch, for example `inventory`.

## Test content and acceptance

### Test content

- Three item definitions with different encumbrance: a light item (0.1, e.g. nails), a medium item (1.0) and a heavy item (5.0).
- A placeholder world prefab for each (a small cube or the health kit model is enough).
- A cabinet and a box in a test scene, each with a few starting items and a low capacity, so the hard limit is easy to hit.
- Monsters with one or two starting items each.

### Acceptance checklist

- [ ] Pressing A near a cabinet opens the menu with the player on the left and the cabinet on the right
- [ ] Identical items show as one row with a count
- [ ] A moves one item, X moves the whole row, in both directions
- [ ] A transfer into a full cabinet is refused with a message
- [ ] The player can take items past their capacity; the total shows in the warning colour
- [ ] Over capacity, the player moves slower, scaled by how far over they are
- [ ] Moving an item to Floor drops it at the player's feet as its world model
- [ ] Dropped items appear in the Floor tab and can be picked up again
- [ ] B closes the menu in one press; movement works on the next frame
- [ ] Monsters keep moving and attacking while the menu is open
- [ ] A dead monster can be searched; a live one can't
- [ ] The inventory button opens the player's own inventory with Floor on the right
- [ ] Everything works with a gamepad alone

## Not in this phase

- Item categories: weapons, tools, clothing, food
- Bags and other containers carried as items
- Item condition and other per-item values (the ItemInstance class is ready for them)
- Equipping items to hands or body
- Timed transfers
- Loot tables for generated houses
- Saving and loading container contents
- Player health and damage (a separate task; the menu's close-on-hit connects to it)
