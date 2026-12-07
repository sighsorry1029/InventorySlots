# Inventory actions

This guide covers the tools shared by **InventorySlots** and **InventoryActions**. Install one of these mods. InventorySlots also includes its own slots, crafting browser, and tooltips; InventoryActions provides the inventory tools separately.

For gamepad controls, see the [controller guide](https://github.com/sighsorry1029/InventorySlots/blob/main/docs/user/controller.md). See [installation and compatibility](https://github.com/sighsorry1029/InventorySlots/blob/main/docs/user/compatibility.md) for server and other-mod behavior.

## Add a translation

English and Korean are built in. To add Turkish, for example, copy the English YAML file next to the installed DLL to `BepInEx/config/InventorySlots.Turkish.yml` or `BepInEx/config/InventoryActions.Turkish.yml`, depending on the mod you use. Keep the keys and translate the values. Select Turkish in the game to load the file. Restarting the game also reloads translations.

Translation packs can put the same filename under `BepInEx/plugins/MyTranslationPack/`. The mod searches the BepInEx folder and its subfolders and ignores filename case. Within each language, files beside the DLL override built-in text, packs override those files, and personal files under `config` override the packs. You can keep just the keys you want to change. Missing entries fall back to English.

## Show or hide the quick guide

Press **F6** during gameplay to cycle **Expanded → Collapsed → Hidden → Expanded**, with the inventory open or closed. On a controller, open the inventory and press **LT + R3** for the same cycle, including restoring a hidden guide. The mouse triangle only expands/collapses the visible guide. The header shows the current shortcut and its next action; hiding briefly displays how to restore it.

The guide uses a fixed screen-relative position near the upper right, including while the inventory is closed. Its top-right corner stays anchored when expanding or collapsing. Placement follows resolution and UI scale; moving or resizing other panels does not move or resize the guide, and overlapping panels are allowed.

**Feature Guide State** lets you choose **Expanded**, **Collapsed**, or **Hidden** directly in Configuration Manager, even with the guide shortcut unset. Find it under **6 - HUD & Guide** in InventorySlots or **2 - Client** in InventoryActions. It defaults to Expanded and is saved in the mod's `.cfg` file across characters and sessions. F6, LT + R3, and the mouse triangle update this same client-only setting.

When updating from a version that saved the guide in ClientState YAML, select Hidden once again if desired. Previous guide preferences are not imported; favorite slots and other ClientState data are retained.

**Toggle Feature Guide Key** is client-only and supports another key or a combination; **None** disables the shortcut. Find it under **8 - Keyboard & Mouse** in InventorySlots or **2 - Client** in InventoryActions. The key is ignored while typing, using configuration menus, or interacting with dialogs.

**Configuration Manager is optional.** F1 opens that separate mod's settings window only when it is installed and uses that binding. You can also edit **Feature Guide State** and the shortcut in `BepInEx/config/sighsorry.InventorySlots.cfg` or `BepInEx/config/sighsorry.InventoryActions.cfg` while the game is closed. To restore a hidden guide with its keyboard shortcut unset, select Expanded or Collapsed in the setting, or use **LT + R3** in the inventory.

## Favorites and sorting

Hold **Left Alt** and left-click a player inventory cell to toggle its blue favorite border. The favorite belongs to the **slot**, so it remains when that slot becomes empty. The modifier is configurable.

Favorite slots are protected from player sorting movement and trash. Favorite restock fills occupied stacks up to their target, and Quick Stack can store the excess from eligible regular cells. InventorySlots permits favorites in regular rows, the hotbar, and quick slots. InventoryActions permits them in supported player rows, including the hotbar; the external-slot integrations described in the compatibility guide apply.

Press the player's **S** button to sort. Sorting first fills existing favorite stacks from compatible non-favorite stacks outside the hotbar, then merges and sorts the remaining ordinary stacks. It fills favorites from top to bottom, left to right, up to their current maximum stack size. Favorite stacks stay in place, never donate to one another, and empty favorite slots remain empty. This filling step is always enabled and does not use restock target quantities.

The chest's **S** button sorts that chest. Automatic actions retain item metadata and stacking restrictions; InventoryActions also keeps cheat-marked and unmarked stacks separate. Hotbar and supported special slots are excluded from ordinary player sorting and quick stack.

With **Path of Valheiman**, both mods default to requiring **Tidy Pack** for player inventory sorting and nearby Quick Stack (hold **E**). The server can turn **99 - Compatibilities → Require PoV Tidy Pack** Off to allow both actions before the character learns the mastery.

Local Quick Stack, Restock and other native transfers can merge stacks with identical unknown custom data. Different or missing values still block merging unless the data owner has a registered merge policy. Sort merging and favorite filling require policies for every custom-data field because they edit quantities directly. MultiUserChest retains its separate, conservative metadata rules.

**Sort Button Side** places both S buttons on the **Left** (default) or **Right** edge. Find it under **3 - Inventory & Containers** in InventorySlots or **2 - Client** in InventoryActions. This client-only setting applies immediately and updates controller navigation. The selection is saved in the current config section. InventoryActions keeps **Sort Button Position** as an additional player-button offset from the selected side; existing values are preserved, with positive X moving right and positive Y moving up. Button placement continues to use the supported inventory mod's displayed rows and grid width.

## Container actions

| Control | Effect |
| --- | --- |
| Hold **Use** while looking at a chest; **E** by default | Quick stack matching items into that chest and nearby eligible chests. Eligible favorite stacks keep their default or item-specific target quantity. |
| Hold **Alt + E** by default while looking at a chest | Refill favorite stacks from that chest and nearby eligible chests. |
| **Place stacks** in an open chest | The same Quick Stack rules, into that chest only. |
| **Take stacks** in an open chest | Fill matching non-favorite partial player stacks from that chest only. |
| **Place all** in an open chest | Move eligible non-favorite regular inventory items into that chest. |

Quick stack also moves non-stackable materials, such as mead bases, into empty cells in chests that already contain the same item. Each item still occupies its own cell. Non-stackable weapons, armor, tools, and accessories remain excluded; favorite and protected-slot rules still apply.

Nearby-container ranges are centered on the chest you interact with. A range of `0` removes the nearby portion of that action. Access restrictions and wards still apply. Occupied, unsupported, or inaccessible targets may be skipped; see the compatibility guide for shared chests.

**Take stacks and favorite restock have different targets.** Restock rules below apply to favorite restock and Quick Stack's favorite-surplus limit, not Take stacks, Take All, Place all, sorting, manual moves, or crafting material use. Non-stackable favorite items are not restocked.

## Restock targets

Drop a player-inventory item on **Restock targets** to open the full list at its entry. The item stays in your inventory. Press Enter or leave the quantity field to save your edit. A quantity above the item's known stack maximum is reduced to that maximum. Empty or invalid input restores the saved quantity.

The mode button beside each quantity switches between two settings.

| Mode | Favorite stack behavior |
| --- | --- |
| **Off** | Skip this item during favorite restock and protect its entire favorite stack during Quick Stack. Keep its saved quantity. |
| **IncludeEmpty** | Use the item's fixed quantity for restock and Quick Stack. Restock also refills empty favorites that last held this item. New targets use this mode. |

Quantities apply **per favorite slot**, from `1` to the item's current maximum stack. For example, `Wood: 30 | IncludeEmpty` can restore up to 30 wood to each remembered wood slot after you consume it. Occupied slots are never replaced. For an unlisted item, Alt+E tops up only favorite stacks that still contain it. **Default Restock Percentage** sets their target to 0–100% of the live maximum (default 50%), rounded to the nearest item with halves rounded up and a minimum target of one. Dropping an item onto Restock targets starts its fixed quantity at that value. Subsequent percentage changes affect unlisted items.

**Hold E and Place stacks use the same per-stack target as Alt+E.** For unlisted wood with a maximum stack of 50, the default 50% gives a target of 25. Alt+E can add 15 to a favorite stack of 10. Quick Stack can store 15 from a favorite stack of 40. Each eligible regular slot is counted separately, even when several favorites hold the same item. The destination chest must already contain a matching item and have room for the transfer. Hotbar, equipment, quick slots and non-stackable favorites stay protected.

In Configuration Manager, find **Restock Target Stack Limits** under **7 - Inventory Buttons** in InventorySlots or **3 - Inventory Buttons** in InventoryActions:

```text
Stone: 10 | IncludeEmpty, Coins: 500 | IncludeEmpty, Wood: 30 | Off
```

Earlier `Existing` entries retain their quantity and now use `IncludeEmpty`. Use prefab, internal, or localized item names. Separate entries with commas, semicolons, or new lines. Use the explicit positive-quantity-and-mode format above. If an item has a named entry with an invalid quantity or mode and no valid matching rule, Alt+E uses the default percentage and Quick Stack protects the full favorite stack. Removing one entry can expose another matching internal/localized-name entry, so check the remaining list if a limit persists.

### Remembered empty slots

Each eligible favorite slot remembers the last item type observed there. Emptying it keeps that memory; replacing its item updates it; removing its favorite clears it. An item consumed before the mod observed it cannot be recovered from memory.

Remembered slots are reserved for their own item during restock, regardless of chest order. Locked, removed, incompatible, or occupied slots are skipped. Several slots for one item refill in row/column order. A favorite slot with no remembered item stays empty. A remembered empty slot shows a translucent gray item icon with a parcel badge at the lower left when IncludeEmpty applies. An occupied favorite with an Off rule shows a minus badge in the same corner. You can place another item over the gray icon.

Target rules are client settings shared across characters. Slot memory is character-specific:

| Mod | Local memory file under `BepInEx/config` |
| --- | --- |
| InventorySlots | `InventorySlots/ClientState.yml` |
| InventoryActions | `InventoryActions.ClientState.yml` |

InventoryActions stores each character under `players.<playerId>.favoriteSlots`. Guide state is stored separately in the mod's `.cfg` file. Previous `InventoryActions.Favorites.<playerId>.txt` files are not read or migrated; re-register favorites when updating from that format. The old files are left untouched.

### Leave one item

**Restock Leave One Item** defaults to **On**. Favorite restock leaves one item of each kind in each source chest, counting all stacks with the same internal name together. This keeps the chest eligible for future matching quick stack. A chest holding only one cannot supply it.

Turn this client setting Off to allow full depletion. It does not affect Take stacks, Take All, or manual moves, and other players or mods can still remove the last item.

## Auto pickup exclusions

Drop a player-inventory item on **Auto Pickup Exclude** to register its type and open the list. A checked box blocks automatic pickup; unchecked allows pickup while retaining the entry. Manual **E** pickup remains available. Removing an entry deletes its rule. Registration does not consume the item or change quick stack/restock.

The **Auto Pickup Excluded Items** setting accepts `Wood` or `Wood | On` to exclude wood, and `Wood | Off` to retain a disabled entry. Unknown or currently unavailable mod items remain listed.

## Trash

Drop an item from a regular player inventory slot on **Trash**. By default, a dialog asks you to confirm deletion. To delete immediately, turn **Confirm Trash Deletion** off directly below **Trash Button** in your client's **Inventory Buttons** section. Both modes delete only the held quantity. If you pick up 10 wood from a stack of 50, the other 40 stay in the slot.

Items held from a chest cannot be trashed directly. Favorite slots, the hotbar, and protected special slots are excluded. InventorySlots additionally blocks quest items.

In InventorySlots, each player can hide **Trash** by turning off **Trash Button**. In InventoryActions, the server can also disable deletion for everyone under **1 - General → Enable Inventory Trash Panel**.

## Button display and editing

The **Restock Button**, **Auto Pickup Exclude Button**, and **Trash Button** settings are under **7 - Inventory Buttons** in InventorySlots or **3 - Inventory Buttons** in InventoryActions:

| Mode | Display |
| --- | --- |
| **Auto** | Shows the bottom edge; expands on hover or gamepad selection. An open editor keeps its button expanded. |
| **On** — default | Always shows the full button. |
| **Off** | Hides the button and closes its editor. Saved restock and exclusion rules remain active. |

Holding an item alone does not expand Auto buttons. Enabled buttons pack along the bottom in Restock, Exclude, Trash order from left to right. Hover Restock/Exclude for a preview or click to pin the editor. In either list, drag an item's icon or name with the left mouse button and release at the insertion line. Hold near the top or bottom to scroll a long list. Each panel remembers its own display order. Restock uses the original rule priority.

**Item Rule Panel Scroll Mode** applies to both Restock targets and Auto pickup
exclusions. **Row** (default) moves one row per wheel unit; **Page** moves the number
of complete rows currently visible, adapting to the available screen space.
Wheel movement aligns to row boundaries and still exposes the entire last row at
the bottom. The thin scrollbar appears only when the list overflows; dragging it
and controller navigation retain their usual behavior. Find this client-only,
live setting under **7 - Inventory Buttons** in InventorySlots or **3 - Inventory
Buttons** in InventoryActions.

**Show Rule Tooltips** controls hover help for the Trash button, the rule panels, and F1 restock controls. Item-information tooltips and Configuration Manager descriptions remain available with this setting off. Rules and button settings are client-only and apply immediately when changed in game. Editing a `.cfg` file on disk requires a configuration reload or game restart.
