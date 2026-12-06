# PZClone Weapons as Items Spec

Dec 6, 2026 · @Aaron Elliott

## Scope

The baseball bat and shotgun stop being permanently attached to the player. They become items that are found in the world, picked up through the container menu, and assigned to one of two quick slots on d-pad west and east. Each slot is like an item slung over a shoulder: pressing its button brings that item to the hands, pressing it again puts it away.

The bat and shotgun must fight exactly as they do now once drawn. This phase changes how they are obtained and selected, not how they work.

This builds on the inventory system from the [Inventory and Items spec](https://claude.ai/artifact/WZ7eGdJEuMaxYUJc4UZRK1).

## Design decisions

| Topic | Decision |
| --- | --- |
| Slots | Two quick slots, West and East, like items slung over each shoulder. Only one item is in the hands at a time |
| Assigning | In the container menu, with an item selected in the player's own panel, d-pad west or east assigns it to that slot |
| Menu panel switching | Left stick only. The d-pad's left/right press is used for assigning |
| Weapon data | Each weapon's definition carries its hand model, stance, moves and (for the shotgun) blast settings |
| Animations | Definitions name the Animator states, triggers and clips; the clips and states stay in the player's Animator Controller |
| Unarmed | The shove stays on the player as the move used with empty hands |
| Shotgun shells | Not in this phase. The shotgun keeps its current cooldown and needs no ammo |
| Test content | The bat and shotgun are added to the existing item test content tool |

## Weapon definitions

A new `WeaponDefinition` derives from the existing `ItemDefinition`, so a weapon is an item in every container, on the floor and in the menu without special handling. An item is equippable if its definition is a `WeaponDefinition`.

### Fields

| Field | Notes |
| --- | --- |
| Hand model | Prefab shown in the hands while drawn. No collider. Separate from the world prefab, which is the model on the ground |
| Hand | Which hand it attaches to: left or right. The player prefab already has `LHand` and `RHand` objects |
| Attach offset | Local position, rotation and scale under that hand |
| Stance | The data now in a `PlayerCombat` Stance entry: raise and lower states, time and bool parameters, raise and lower clips |
| Moves | The data now in the weapon's `PlayerCombat` Move entries: input, trigger, state, start condition, knockdown chance, damage, cooldown, downed-target settings |
| Shotgun blast settings | Shotgun only: the arc and range bands now set on the player's `ShotgunBlast` component |

### Hit points

Moves currently aim their hitbox at a `hitPoint` Transform on the player, which a ScriptableObject can't reference. Instead, a weapon's hit point is a child object named `HitPoint` inside its hand model prefab, for example at the bat's barrel. Moves use the drawn weapon's `HitPoint`. The shove keeps its hit point on the player.

### Animations

Definitions name the Animator states, triggers and parameters, and reference the clips used for timing, exactly as the `PlayerCombat` lists do now. The states and clips stay in the player's Animator Controller (`PlayerAgent.controller`). Animation Events on the clips (`OpenHitbox`, `CloseHitbox`, `FireShotgun`, `UnlockMovement`, `FinishTarget`) keep reaching the same components on the player.

This means adding a new weapon still needs its states added to the player's controller. Switching to an Animator Override Controller per weapon is deferred until there are more weapons.

### Moving the existing data

The bat and shotgun definitions are filled from the values on the player prefab now: the Stance and Move entries in `PlayerCombat`, the `ShotgunBlast` settings, and the current local position, rotation and scale of the `Baseball_bat` and `Shotgun` objects under the hands. Copy the values exactly so nothing about how the weapons look or play changes.

## Quick slots

The player has two slots, West and East. Each holds a reference to one `ItemInstance` in the player's own container, never a copy and never a definition. At most one slotted item is in the hands at a time.

### Assigning (in the container menu)

- With an equippable item selected in the player's panel, d-pad west assigns it to West and d-pad east assigns it to East.
- Assigning to an occupied slot replaces what was there. The replaced item stays in the inventory, unassigned.
- An item can be in only one slot. Assigning it to the other slot moves it.
- Assigning an item that is already in that slot clears the slot.
- Pressing west or east on an item that isn't equippable, or in the right-hand panel, does nothing and shows a short message ("Can't equip Nails").
- If the item being reassigned or cleared is in the hands, it is put away.

### Drawing and putting away (in play)

| Press | Result |
| --- | --- |
| West or East, that slot's item not drawn | Draws it: its hand model appears in the hand, putting away anything else first |
| West or East, that slot's item already drawn | Puts it away: empty hands |
| West or East, slot empty | Nothing |

- Swapping is instant in this phase.
- Presses are ignored during an attack, while a weapon is raised in its stance, and while climbing, as weapon changes are now.
- With empty hands, the shove is the only move and look mode raises no weapon, as now.
- The player starts with empty hands and empty slots.

### Clearing

When a slotted item leaves the player's container for any reason (dropped, moved to a container), its slot clears. If it was in the hands, the hands become empty.

## Menu changes and slot display

### Container menu

- Switching between the left and right panels moves to the left stick only. The d-pad's up/down still moves through the list; its left/right press assigns slots.
- Rows of slotted items show their slot after the name: "Baseball bat \[W\]", "Shotgun \[E\]".
- A slotted item is always its own row, never grouped with an identical unslotted one, so the player can tell which one is assigned.
- The menu's controls comment and any on-screen hints are updated to match.

### Slot display (HUD)

A small, always-visible display in a screen corner shows both slots:

- West on the left, East on the right, matching the d-pad.
- Each shows its item's icon, or its name if there is no icon. An empty slot shows as empty.
- The drawn slot is highlighted.

It uses uGUI, like the container menu, and stays visible while the menu is open.

## Changes to existing code

Commit to Git before starting and work on a branch, for example `weapons-as-items`.

1. Create the bat and shotgun `WeaponDefinition` assets and copy every value from the player prefab into them (see Moving the existing data) before removing anything from the prefab.
2. Make the code changes below.
3. Remove the old pieces from the prefab and the project.

| Existing code | Change |
| --- | --- |
| `PlayerEquipment` | Replace the weapon cycle with the two quick slots: assigning, drawing, putting away, clearing, and spawning the drawn weapon's hand model under its hand |
| `Weapon` enum | Remove. Code that checks the equipped weapon asks for the drawn `WeaponDefinition` instead |
| `PlayerCombat` | Keep the shove in its own list. Take the stance and moves from the drawn weapon's definition, and aim the hitbox at its `HitPoint` |
| `ShotgunBlast` | Stays on the player, reading its arc and range bands from the drawn weapon's definition |
| `InputSystem_Actions` | Replace Player/ToggleWeapon (d-pad right) with two actions, QuickSlotWest (d-pad left) and QuickSlotEast (d-pad right). Add matching UI actions for assigning in the menu |
| `ContainerMenu` | Changes in Menu changes above |
| Player prefab | Delete the `Baseball_bat` and `Shotgun` objects under the hands, and any `PlayerCombat` hit point objects only those weapons used, once their values are in the definitions |

### Cleanup

Check these for use first (scenes, prefabs, code), delete them with their `.meta` files if nothing uses them, and ask before changing anything that does:

- `Assets/Scripts/Player/PlayerMotor.cs` (the old CharacterController movement, replaced by `PlayerAgentController`)
- `Assets/Models/baseball_bat.fbx` and `Assets/Models/shotgun.fbx`, which duplicate the copies in `Imported Models`. Make sure the prefabs and definitions point at the `Imported Models` copies first

Report what was deleted.

## Test content and acceptance

### Test content tool

Extend **Tools > Items > Set Up Test Content** (`ItemTestContentTool`). It stays safe to run more than once.

- Creates the Baseball Bat and Shotgun `WeaponDefinition` assets in `Assets/Items` if missing, with world prefabs and hand model prefabs built from the `Imported Models` FBX files. Starting encumbrance: bat 2.0, shotgun 3.0.
- Places the bat on the ground near the player's spawn marker.
- Puts the shotgun in the test scene's Box.

### Acceptance checklist

- [ ] The player starts with empty hands, empty slots, and no bat or shotgun model visible
- [ ] The bat lies on the ground near the spawn; the shotgun is in the Box
- [ ] Both can be picked up through the menu and count toward encumbrance
- [ ] In the menu, d-pad west or east on the bat assigns it; the row shows \[W\] or \[E\]
- [ ] The left stick switches panels; the d-pad no longer does
- [ ] Assigning to an occupied slot replaces the old item; assigning to the other slot moves it
- [ ] D-pad west or east outside the menu draws that slot's weapon; pressing again puts it away
- [ ] Drawn, the bat and shotgun look, raise, swing, shoot and finish downed monsters exactly as before
- [ ] With empty hands, the shove works and look mode raises nothing
- [ ] Swapping is blocked mid-attack, with a weapon raised, and while climbing
- [ ] Dropping a drawn or slotted weapon clears its slot and empties the hands
- [ ] The HUD shows both slots and highlights the drawn one
- [ ] Running the test content tool twice changes nothing the second time

## Not in this phase

- Shotgun shells and ammo
- Showing slotted weapons slung on the character's shoulders or back (only the drawn weapon is visible)
- Draw and holster animations or delays
- Holding a different item in each hand at once
- Animator Override Controllers per weapon
- Weapon condition and durability
- Monsters carrying or dropping weapons
