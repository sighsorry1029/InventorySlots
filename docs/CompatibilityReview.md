# InventorySlots Compatibility Review

## Scope

Reviewed compatibility targets provided by the user:

- MultiUserChest / No-Chest-Block
  - Source: `C:\Users\blizz\RiderProjects\InventorySlots\reference\No-Chest-Block`
  - DLL: `C:\Users\blizz\RiderProjects\InventorySlots\Libs\MultiUserChest.dll`
- Jewelcrafting
  - Source: `C:\Users\blizz\RiderProjects\InventorySlots\reference\Jewelcrafting-src`
- Better Archery
  - Tested 2.0.5 on Valheim 1.0.32 with BepInExPack 5.4.2360. DLL SHA-256 `86d9594c2151e2afe56b609e34cb398d27ea2e6bcba6ff360c12568bf1285c54`.

## MultiUserChest

MultiUserChest changes the meaning of container ownership. In vanilla, inventory-mod actions should generally only mutate a container when the local client owns the `ZNetView`. MultiUserChest patches `Inventory.AddItem`, `Inventory.MoveItemToThis`, `Inventory.RemoveItem`, `Inventory.MoveAll`, and `Inventory.Changed` so non-owner clients can request server/owner-side container changes through its RPC layer.

InventorySlots now treats non-owner containers as usable only when MultiUserChest is loaded and the container does not have the `MUC_Ignore` ZDO flag. This applies to:

- current-container buttons
- area quick stack/restock container filtering
- safe take all
- sort requests

Current opened local/virtual containers without a `ZNetView` remain usable, which keeps item-container style UIs from being blocked by the MultiUserChest ownership guard.

For non-owner MultiUserChest source containers, restock/take-all move counts are handled optimistically when the local container stack does not change immediately after the RPC request.

## BetterArchery

Better Archery is optional. InventorySlots checks the active Harmony methods and their capacity, resize and UI helpers at startup. A different build can use the integration if it meets those checks. On a mismatch the new hooks are removed and the older reservation logic reads the current quiver row. These checks cannot prove identical behavior for every third-party build. Restart the game after changing the quiver setting or updating either plugin.

InventorySlots manages the local player's inventory height, free cells and grave transfer. Better Archery retains its three ammo cells, bindings and HUD. Its spacer and quiver rows follow the last equipment or quick slot. Only the two UI position calculations use the visible bag height. On grave recovery InventorySlots handles the layout even if the quiver is disabled, since Better Archery's recovery hook otherwise scans every slot below the native rows.

The character's `sighsorry.InventorySlots.BetterArcheryRow` value records the zero-based storage row for subsequent layout changes. For older saves with an equipped LeatherQuiver, the first three cells of the previous quiver row (`invrows + 1`, zero-based) are candidates. Only ammo moves into empty matching positions. The original item instances and stack counts are retained.

## Jewelcrafting

Jewelcrafting's synergy UI is created in `Synergy/Synergy.cs` by cloning the vanilla `Armor` panel under `InventoryGui.m_player` and naming the clone `Jewelcrafting Synergy`.

InventorySlots already includes that exact name in the player-stat panel relocation scan, so the compatibility layer is mostly UI positioning:

- move Armor/Weight and compatible sibling stat panels next to the InventorySlots equipment panel
- also move `Jewelcrafting Synergy` when present
- ignore `InventorySlots_` host objects to avoid recursively moving our own wrapper panels

No inventory save/load compatibility is required for Jewelcrafting itself from this review. Its complex item-container/socket behavior is handled through item custom data and its own InventoryGui patches, so InventorySlots should mainly avoid destructive assumptions around custom data. The current native container actions already avoid quick stack/restock for custom-data stacks.

## Decision

Full reimplementation is not needed for these mods right now.

- MultiUserChest needed real compatibility because it affects multiplayer container ownership and RPC routing.
- BetterArchery needed defensive reserved-cell detection because it uses extra inventory rows.
- Jewelcrafting currently needs UI placement support and custom-data caution, not deep integration.
