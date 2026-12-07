# InventorySlots guide

This guide covers InventorySlots' slots, crafting interface, and YAML configuration. For the tools shared with InventoryActions, see [inventory actions](https://github.com/sighsorry1029/InventorySlots/blob/main/docs/user/inventory-actions.md). Separate guides cover [controllers](https://github.com/sighsorry1029/InventorySlots/blob/main/docs/user/controller.md) and [installation and compatibility](https://github.com/sighsorry1029/InventorySlots/blob/main/docs/user/compatibility.md).

## Inventory growth and display

The regular inventory starts at **8 × 4**. InventorySlots can add three rows through item discovery; Haldor's two purchased rows are independent, giving up to **nine regular rows / 72 slots**.

| Default unlock | Added row |
| --- | --- |
| Discover `HardAntler` | InventorySlots row 1 |
| Discover `CryptKey` | InventorySlots row 2 |
| Discover `Wishbone` | InventorySlots row 3 |
| Buy Wider Pockets from Haldor: 1,000 coins after Moder | One purchased row |
| Buy Deeper Pockets from Haldor: 2,000 coins after the Queen | One purchased row |

The purchase conditions use progression in the current world. **Maximum Extra Rows** accepts `0–3`. Turning **Enable Progressive Rows** Off makes those configured extra rows available immediately. Purchased rows are unaffected.

Regular storage coordinates remain reserved, with equipment and quick slots after them. Unlocking or hiding rows does not reshuffle saved items. If a row becomes locked while it contains items, its occupied cells stay accessible for recovery; its empty cells do not become extra storage.

In **3 - Inventory & Containers**, choose **Fixed** to show all unlocked rows or **Expandable** to adjust the visible row count with the mouse wheel. The expandable count is remembered locally. The configured hotbar-switch key rotates the visible hotbar row without moving item coordinates.

In **3 - Inventory & Containers**, **Sort Button Side** places both inventory and chest S buttons on the Left (default) or Right edge, using the same edge spacing. They appear above the equipment and quick-slot panels and below inventory dialogs. **Show Inventory Wheel Hint** displays the mouse-wheel icon just below the player inventory, centered between columns 4 and 5, when extra expandable rows are available. It follows the panel as rows expand or collapse, does not block clicks, and hides if an open chest occupies that space.

## Equipment and quick slots

The six built-in equipment IDs are `helmet`, `chest`, `legs`, `cape`, `utility`, and `trinket`. Their names can be changed in YAML, but their IDs must stay fixed. With **Enable Equipment Slot Progression** On, a slot unlocks after the character discovers, carries, or has equipped an item that it accepts.

Quick slots appear in a side panel and on the HUD. **Quick Slot Rows** reserves up to three rows of three slots. With progression enabled, row 1 is available initially, row 2 unlocks with `HardAntler`, and row 3 with `CryptKey`.

In **6 - HUD & Guide**, **Quick Slot HUD Mode** controls the separate HUD:

| Mode | Behavior |
| --- | --- |
| `Off` | Hide the HUD. Quick-slot inputs and the inventory quick-slot panel remain available. |
| `AllOnUse` (default) | Using any non-empty quick slot shows all unlocked slots for 3 seconds, followed by a 0.25-second fade. Another use restarts the whole HUD timer. |
| `UsedSlotOnUse` | Show only the used slots in their original positions, each with its own 3-second timer and 0.25-second fade. |
| `On` | Keep the HUD visible. |

Keyboard shortcuts, selecting an item in the **Quick slots** radial menu, and right-clicking a visible HUD slot trigger the automatic modes. An eligible non-empty slot's use attempt counts even during cooldown; an empty slot does not. Reusing a fading slot immediately restores full opacity. These client-only settings apply live, still respect normal HUD visibility and **Quick Slot HUD Follows Panel**, and do not save transient timers. Timers continue to expire while the HUD is hidden.

The default equipment panel aligns its slot rows and top background edge with the player inventory. The quick-slot panel starts directly below it with matching columns and a narrow gap. These are initial positions; dragging either panel does not move the other.

Both panels share the inventory grid's parent movement and open/close animation. In **3 - Inventory & Containers**, **Panel Snapping** defaults to On. The attraction distance is fixed at **10 UI units**, with no separate distance setting. During dragging, the panel background rectangles can snap to the inventory's right and top edges, or align with the other panel's left, top and bottom edges, including placement immediately above or below it. Release saves that position; the panels remain independently movable. Set snapping Off to place panels freely.

**Panel Snap Gap** defaults to **-5** and accepts **-10 to 0 UI units**. Negative values overlap the background rectangles to compensate for transparent sprite margins; zero can still leave a visible gap. This affects the spacing beside the inventory and above/below the other panel, while matching left/top/bottom edges stay aligned. The fixed 10-unit distance measures attraction to the requested gap. Changes apply when dragging again and do not reposition saved panels automatically.

**Quick Slot HUD Follows Panel** defaults to **Off**. The separate HUD starts below the chest weight display's reference position with all nine player rows visible. These are independent default positions: moving equipment, opening a chest, or expanding rows does not reposition the HUD. Its unset default uses the HUD viewport's top-left corner and game UI scale, so changing aspect ratio keeps the same placement; screen bounds take priority when space is limited. Turn following On to make the HUD follow the inventory quick-slot panel again.

Saved panel positions are preserved. Renumbered `.cfg` sections use their new defaults as described below. To apply the new layout to an existing installation, select Left and turn following Off. With the game closed, set `inventory.equipmentSlotsPanelPosition` to `{x: -82, y: 0}`, `inventory.quickSlotsPanelPosition` to `{x: -82, y: -235}`, `inventory.quickSlotsPanelManuallyPlaced` to `false`, and `inventory.quickSlotsHudPosition` to `null` in `InventorySlots/ClientState.yml`. Keep the rest of that file, including favorite memory. A null HUD position selects the viewport-based default; a saved position retains its existing HUD-local coordinates. The manual-placement flag distinguishes a dragged quick-slot panel from the automatic default, including PoV ring spacing.

`QuickSlots` in YAML defines accepted item groups. The defaults are `Melee`, `Ranged`, `Magic`, `food`, `mead`, and `potion`. Listing `healthfood`, `staminafood`, and `eitrfood` individually accepts the same items as `food`. A matching item's new stack prefers the hotbar before regular rows. Other items prefer regular rows. Compatible partial stacks fill first, and an explicit drag destination is preserved.

### Add a custom equipment slot

Set `smallSlot: true` on an equipment entry to display it at half width and half
height (one quarter of the normal area). Omitted or `false` keeps its normal size.
`helmet`, `chest`, `legs`, and `cape` always remain full-size and ignore this option.
Small cells appear below the full-size cells: two equipment columns fit four small
cells per row, and three columns fit six. Locked, empty cells reserve no space.
PoV rings share this area and remain small automatically, with their own unlock rules.
If only small cells are visible, they use two cells per row. Their names appear on
hover when empty; occupied cells show the normal item tooltip.

```yaml
  - id: demister
    name: Demister
    smallSlot: true
    applyArmor: false
    items:
      - Demister
```

This changes presentation only: item acceptance, armor, progression, slot IDs and
saved item coordinates stay unchanged. The quick-slot panel's automatic default
position makes room for the small rows; manually placed panels keep their saved
positions. Server YAML synchronization also applies this option. Controller
directional navigation continues to follow the game's underlying inventory grid;
it does not yet follow the small cells' visual row wrapping.

Edit the `Slots` list in `InventorySlots/InventorySlots.yml`. Preserve existing entries and use a stable, unique `id`; custom slots follow YAML order. The `items` list can reference exact item names, built-in groups, or your custom groups.

Set `enabled: false` to turn off an additional equipment slot while keeping its name and item rules for later. Omitting `enabled` means `true`. Removing a custom entry such as `circlet` removes that slot. Removing a built-in compatibility entry restores automatic detection, and detected slots are appended after the listed equipment slots. The six vanilla slots are always available under the normal progression rules.

```yaml
Slots:
  - id: circlet
    name: Circlet
    applyArmor: true
    items:
      - HelmetDverger
  - id: wishbone
    name: Wishbone
    applyArmor: false
    items:
      - Wishbone
```

This is a **Slots excerpt**, not a replacement for the full generated file. Keep built-in and compatibility slot IDs unchanged.

`applyArmor` controls the additional armor InventorySlots grants from custom slots and the built-in utility/trinket slots. **Omitted or false adds no armor**; true includes the item's positive armor and quality bonuses. Native helmet/chest/legs/cape armor is unchanged and is not counted twice. Equipped effects, resistances, and set bonuses are unaffected.

New default files enable armor for Circlet. Existing YAML is preserved, so set `applyArmor: true` explicitly for any existing custom slot that should contribute armor. Reloaded or server-synced changes apply without re-equipping the item.

## Configuration files

All paths below are relative to `BepInEx/config`:

| File | Purpose |
| --- | --- |
| `sighsorry.InventorySlots.cfg` | Options shown in Configuration Manager. |
| `InventorySlots/InventorySlots.yml` | Slots, groups, limits, quick-slot rules, and keep-on-death rules. |
| `InventorySlots/ResourceMap.yml` | Material tiers used for sorting and appearance prices. |
| `InventorySlots/Transmog.yml` | Per-prefab appearance availability, discovery, family and cost. Copy entries from `Transmog.reference.yml` in the same folder. |
| `InventorySlots/ClientState.yml` | Automatically managed local UI state and character-specific favorite memory. |

When InventorySlots is installed on the server, its synchronized settings and the three configuration YAML files are authoritative. Keep `ClientState.yml` local. Invalid configuration YAML or unknown properties leave the last valid configuration active.

The current YAML paths above are the ones to edit. Older root-level `InventorySlots.yml`, `InventorySlots.Client.yml`, and inline `resourceMap` settings are not imported; reapply any custom values to the current files.

Configuration Manager groups settings by feature, in this order:

| Section | Settings |
| --- | --- |
| **1 - General** | General and server rules. |
| **2 - Progressive Slots** | Row and equipment/quick-slot progression rules. |
| **3 - Inventory & Containers** | Row display and wheel hint, automatic favorites, sorting and button side, chest preview and action effects. |
| **4 - Crafting** | Grid/List scroll modes, zoom hint, and craftable recipe color. |
| **5 - Tooltips & Chat** | Crafting hover display and opacity, inventory/container hover opacity, pinned panels and opacity, and item sharing in chat. |
| **6 - HUD & Guide** | Quick-slot HUD mode and position following, hotbar hint, quick guide, and stat-bar scaling. |
| **7 - Inventory Buttons** | Inventory buttons and restock rules. |
| **8 - Keyboard & Mouse** | Global mouse UI scroll multiplier, followed by keyboard/mouse shortcuts and quick-slot keys 1–9. |
| **9 - Controller Input** | Gamepad scrolling and controller bindings. |
| **10 - Codex** | Tab visibility, discovery and blacklist filters, navigation shortcuts, display settings and admin spawning. |
| **11 - Appearance** | Tab visibility, appearance discovery, compatibility, costs, scrolling, and sort dividers. |
| **12 - Stats** | Stats tab visibility and scrolling. |

Changing a section does not change its defaults or server-sync policy. Values saved under the former section names are not migrated; reapply customized values in the new sections. The crafting view, grid size, and recipe sort preferences are saved under **4 - Crafting** but remain hidden in Configuration Manager because the crafting panel provides those controls. Shared button and restock settings are explained in the inventory-actions guide.

**1 - General → Food Fork Color Mode** controls food fork icons in player/container inventories and crafting results:

| Mode | Colors |
| --- | --- |
| **EitrFirst** (default) | Any positive eitr uses blue. Otherwise higher health uses red; higher or equal stamina uses yellow. |
| **Vanilla** | Uses the game's ratio-based classification, including white for balanced food. InventorySlots leaves native inventory-grid colors untouched. |

The setting is synchronized when InventorySlots is installed on the server and follows its configuration lock. Client-only installations use the local value. Changes apply live, including visible crafting results. Food effects and food-group classification are unchanged.

## Item groups

Crafting and Codex share the ordered sections `Melee`, `Ranged`, `Magic`, `Equipment`, `Food`, `Consumable`, and `Misc`. Each section lists groups or prefab IDs in display order. A registered built-in or custom group takes priority, including an empty custom group. Other entries match the prefab ID directly, ignoring case and preserving punctuation. For example, `Melee: [sword, tankards, GoodTankard]` puts `GoodTankard` after the tankards without granting tankard membership. To select a prefab named `sword` individually, define `singleSword: [sword]` and list `singleSword` in the section.

Under a built-in subgroup, list extra prefab/internal item names to extend its automatic matches. An empty list adds nothing. A custom group contains exactly the items you list.

Under `Groups.Food`, the default order is `food`, `foodprep`, then `feast`. Ordinary foods appear in health, stamina, then Eitr order. Cooking preparations include direct cooking station or oven inputs such as raw fish and bread dough. Feasts include their placement items.

In slot, death keep, and inventory limit rules, lowercase `food` accepts ordinary foods only. Capitalized `Food` accepts the entire section, including cooking preparations, feasts, and custom groups listed under `Groups.Food`. If an older rule used `food` to cover feasts as well, list both `food` and `feast`, or use `Food` for the full section.

Under `Consumable`, fermented meads come first, then fermenter inputs (`meadbase`), then potions. Older `Meadbase` section definitions still identify custom fermenter inputs. Slot and carry rules use `meadbase` to include these inputs.

`Misc` sorts trophies, valuables, fish, bait, ammunition, and materials in that order. Items without a matching subgroup appear last. The `material` subgroup includes iron, stone, and other items with the game's Material type that have no more specific group. Use `QuickSlots: [material]` for those resources or `QuickSlots: [Misc]` for the whole section. You can extend the subgroup with a prefab list under `Groups.material`.

Arrows, bolts, and bombs appear under `Ranged`. Fishing bait appears under `Misc → bait` and other ammunition under `Misc → ammo`. In slot and carry rules, `ammo` covers all ammunition.

Under `Misc`, `bait` matches fishing ammunition and `fish` matches items with the game's Fish type. Fishing rods appear under `Melee → tool`. The `tankards` subgroup matches one-handed items whose primary action is `emote_drink`, including Odin's horn. A list under `Groups.tankards` now adds to those matches, including for the shared tankard carry limit. To keep an exact list from an older profile, give it a custom group name and reference that name in the rule.

```yaml
Groups:
  Melee:
    - sword
    - axe
    - custom_swords
  custom_swords:
    - SwordNiedhogg
    - THSwordSlayer
```

Items in `custom_swords` also match `Melee` in this example. Reference `custom_swords` in a slot's `items`, `QuickSlots`, `InventoryLimits`, or `KeepOnDeath` to select just that list.

## Inventory limits and death rules

`InventoryLimits` sets a maximum number of matching **item units**, counting regular rows, the hotbar, equipment, and quick slots. Keys may name an exact item, a built-in group, or a custom group.

```yaml
InventoryLimits:
  FishingRod: 1
  tankards: 3
```

A limit of `0` blocks new additions. Items already above a lowered limit remain intact, but new additions are blocked until the count permits them. Moving items within the same inventory does not add to the count. Blocked crafting stops before consuming materials and ends a crafting queue; manual pickups/transfers display a message, while passive auto-pickup stays quiet.

`KeepOnDeath` names the items or groups that stay with the player instead of entering the tombstone. Defaults:

```yaml
KeepOnDeath:
  - Melee
  - Ranged
  - Magic
  - Equipment
```

Turn **Enable Death Keep Rules** Off to disable this feature.

With **Path of Valheiman**, the server setting **99 - Compatibilities → Require PoV Bound Gear**
defaults to **On**. InventorySlots checks the player's Bound Gear effect (also called Grave Tether)
at each death before applying the YAML list, including matching spare gear in the backpack.
Set it to **Off** to use the YAML list for any character while **Enable Death Keep Rules** is On.

## Crafting and comparisons

Use the **Grid / List** button immediately left of the search field to switch views. New installations default to **List**; an existing saved selection is preserved. Both views share search, filters, favorites, selection, craft quantity, and the queue.

| View | How it works |
| --- | --- |
| List | Recipe names on the left; selected-item details on the right. Each scrolls independently. Scrolling the list does not change the selection, and there is no automatic recipe hover popup. |
| Grid | Recipe icons with hover tooltips, mouse-wheel scrolling, and zoom using the configured modifier. The initial grid is 6 × 6; zoom is remembered locally. |

In **4 - Crafting**, set **Crafting Grid Scroll Mode** and **Crafting List Scroll Mode** independently to **Row** or **Page**. Grid defaults to **Row** (one row per wheel step); List defaults to **Page** (14 rows per step). In Grid, a page is the current visible height, from 4 to 8 rows depending on zoom. Scrolling stops at the final row, so the last page can overlap the previous one. Changes apply immediately and are saved locally. Scrollbar dragging and item-detail scrolling remain independent of these wheel settings.

In **10 - Codex**, **Show Codex Tab** defaults to **On** whether or not VNEI is installed. A translucent orange background (`FF942970` in RGBA) marks the selected prefab in the catalog and wherever it appears in its detail grid.

The mouse's rear side button (`Mouse3`) goes back in Codex history. The front side button (`Mouse4`) goes forward. You can rebind both under **Go Back Hotkey** and **Go Forward Hotkey**.

**Enable Cheating** is off by default. A local host or server admin can turn it on and right-click a Codex item to add one full stack to their own inventory. Right-clicking a creature, building piece or world prefab spawns one in front of the player. No-cost mode grants no admin privileges.

InventorySlots verifies remote admin access for each click. A server with InventorySlots answers a direct permission query. On a vanilla server the client uses the AdminQoL approach, sending a fresh random token to the game's `Unban` command and checking the reply from that server. The token does not identify a player.

**Force Show Only Known** is a server setting. At its default of `false`, you can find undiscovered items by name or prefab ID and see their recipes. For example, before learning the iron sword recipe, you can look it up on the sword's page or among the uses for iron. This works even if VeiledRecipes hides the recipe in the Crafting tab. Viewing it in the Codex does not unlock it. Set the option to `true` to limit browsing, search, lookup by hotkey and recipe details to each character's discoveries. A single-player character, the multiplayer host or a verified server admin can see undiscovered entries while Valheim's `debugmode` is active. Turning off `debugmode` restores the discovery filter. Enabling `devcommands` or `nocost` alone keeps the filter active. Spawning still requires **Enable Cheating** and its own admin check.

**Use Item Blacklist** (default `true`) hides the prefab IDs in `codex.yml` from the Codex and its recipe routes. The blacklist applies even in debug mode. YAML and PNG exports include undiscovered entries and entries hidden by your blacklist. Prefabs that another mod explicitly excludes stay hidden in both the Codex and exports.

With the Codex enabled, enter a world and run `is_refer` in the console to write the full prefab ID list to `BepInEx/config/InventorySlots/Codex.reference.yml`. Run `is_icons` to export all available Codex icons as PNGs under `BepInEx/InventorySlots-Export/icons`, grouped by source mod.

**Codex Grid Scroll Mode** defaults to **Page**. Each wheel step moves one visible page in the area under the pointer. The catalog and recipe details show 4 to 8 rows per page at the current zoom. The route icon bar shows two rows per page and scrolls upward to reveal later routes. Choose **Row** to move one row at a time.

Hover over an inventory or container item and press **R** to open its entry, even while viewing another entry in the Codex. The same key works on crafting recipes, ingredients, stations, and appearances in their respective tabs. You can change it under **10 - Codex → Open Hovered Prefab**. Inside the Codex, click a prefab to open its entry or a route button at the top to filter the current entry.

All and Items can be sorted by **Group**, **Tier**, or **Mod**. Pieces, Creatures and World always use Mod sorting. Valheim comes first, followed by mods in name order, then unidentified sources. Favorites lead each mod. Hover over a prefab in this view to see its source. Detail routes remember a separate Group/Tier preference.

Open the arrow at the right of the Codex search box to choose a source mod. The picker works in all five catalog lists with any sort order. Select **Valheim** and type `iron`, for example, to search the base game's entries. The selected source appears in orange. The left side shows only categories with results for that source and search, including **Favorites** if any match. Click **×** or choose **All mods** to clear the source and keep your search text. The wheel moves one row at a time inside the picker.

The Codex saves prefab sources in `InventorySlots/CodexCache` under the local Valheim save folder. Mod sorting and the picker reuse them on the same profile and game version, even after you add, update, or remove mods. The Codex checks current registrations in the background and updates any changed sources.

Route buttons show how to obtain the selected prefab, followed by how to use it. Select a station, merchant, building tool, or the hand-crafting icon to see its routes. Choose **No station** for world interactions. For example, a log's page shows which trees produce it and what happens when you chop that log. Click a resulting piece to see what it yields in turn. When an action gives both random drops and guaranteed results, the two groups appear on separate rows.

Codex routes also include incinerator conversions, creatures growing into adults, and creatures produced by spawn areas. A spawner’s percentage is the chance of choosing that creature on an eligible spawn attempt.

Search matches display names, English names, internal/prefab names, and recipe materials. Recipe favorites and upgrade-item favorites are separate; an upgrade favorite belongs to that particular item. Sorting can consider favorites, craftability, resource tier, group, set, and name. Queue up to **999 operations**; each operation still checks materials, available space, inventory limits, and the station.

Crafting grid cells show the localized item name beneath the icon.

Crafting defaults to **Groups** for green sort dividers. Codex and Appearance default to **On**. With Group sorting, **On** draws a line at each subgroup and variant. **Groups** draws a line between swords and axes while keeping one-handed swords, greatswords, and dual swords together. It also keeps health, stamina, and eitr foods together. Both modes show tier changes in Tier sorting and source changes in Codex Mod sorting. **Off** hides the green lines.

| Section | Setting | Applies to |
| --- | --- | --- |
| **4 - Crafting** | **Show Crafting Sort Dividers** | Grid and List in Craft, Upgrade and compatible crafting tabs |
| **10 - Codex** | **Show Codex Sort Dividers** | Catalog entries, sorted detail routes, and the ends of multi-row routes |
| **11 - Appearance** | **Show Appearance Sort Dividers** | Appearance gallery |

Green lines stop at favorite outlines. Applied looks appear together without dividers. In the Codex, a thin light blue line separates an expanded upgrade list from the next recipe when both are visible, even when sort dividers are off.

Adjacent favorites in Crafting, Upgrade, Appearance and the Codex share one blue outline. In grid view, the bottom outline sits halfway across the row gap, even above an empty slot or below the last visible row.

Craft, Upgrade, Jewelcrafting's Socket, Recycle N Reclaim's Reclaim, and PoV's Salvage tabs support both views and scroll settings. In List, Socket warnings and Reclaim status messages appear above the item description; material costs, returned-item icons, and action buttons stay below. Other external tabs such as VNEI retain their own layouts and scrolling.

Hover tooltips can scroll, and up to three pinned tooltips can compare gear, meals, potions, or recipes. List recipes can still be pinned with the configured pin key. Upgrade tooltips highlight changed values in yellow. **5 - Tooltips & Chat** controls tooltip opacity and pinned-panel options; **8 - Keyboard & Mouse** contains the bindings.

**Show Crafting Hover Tooltip** controls recipe hover content in Grid view: **Full** (default) shows the title, icon, description, and requirements; **TitleOnly** shows only the name; **Off** hides the hover tooltip. Tooltips appear at the pointer. Pinned crafting tooltips remain available in every mode, and List view keeps its selected-item details.

### Sort tiers

Crafting and inventory/container sorting have separate client sort preferences. `TierThenGroup` sorts by resource tier first; `GroupThenTier` sorts by group first. Crafting controls are on its panel, while inventory/container settings are under **3 - Inventory & Containers**.

Crafting, Codex and Appearance follow the order of the broad groups in `Groups.Melee`. Moving `axe` ahead of `sword` moves the whole axe group. Tier-first sorting keeps each family's order within a tier. Crafting, Codex and item rules use the item's own equipment type, skill and wielding style. A family override in `Transmog.yml` applies only to Appearance.

In `QuickSlots`, equipment slot rules, `KeepOnDeath` and `InventoryLimits`, use `sword` for all swords or `1hsword` for one-handed swords only. For example, `dualsword: [ModTwinBlades]` adds that prefab to `dualsword`, `sword`, and `Melee`. Adding it directly to `sword` leaves its weapon subtype to automatic detection. These additions affect classification and sorting. Appearance compatibility still uses the equipment data and `Transmog.yml`.

| Group | Families in display order |
| --- | --- |
| `sword` | `1hsword`, `greatsword`, `dualsword` |
| `axe` | `1haxe`, `battleaxe`, `dualaxe` |
| `club` | `1hclub`, `sledge`, `dualclub` |
| `knife` | `1hknife`, `dualknife` |
| `spear` | `standardspear`, `warpike` |
| `shield` | `buckler`, `standardshield`, `towershield` |

`InventorySlots/ResourceMap.yml` maps tier names to materials. Order runs **top to bottom**; the first tier listing a duplicate material wins. These tiers affect sorting, not crafting costs or unlocks.

```yaml
Meadows:
  - Wood
  - Stone
BlackForest:
  - HardAntler
  - Bronze
```

Existing files are preserved during updates. Merge needed entries into your existing map while retaining custom entries and tier order; do not alphabetize its sections. YAML changes reload and synchronize, refreshing crafting views and taking effect for inventory/chests on their next sort. Invalid YAML keeps the last valid map.

## Appearance and Stats

Under **11 - Appearance**, **Show Appearance Tab** defaults to **On**. Hiding the tab cancels your previews and keeps your applied looks. The server still sets appearance costs and discovery rules.

The **Appearance** tab hides the equipment and quick slot panels to give you more room to see your character. To keep both panels visible, turn off **Hide Slot Panels in Appearance** under **11 - Appearance** in your client settings.

Open the inventory and select **Appearance** beside **Crafting** and **Stats**. With the Path of Valheiman integration active, **Skills** opens its gem page directly, and **Stats** also offers PoV Stats. The gallery shows looks for your worn equipment and drawn or sheathed weapons. Melee includes shields, pickaxes and compatible one- and two-handed weapons. Warfare warpikes, ordinary spears, battleaxes, dual axes, dual swords, dual knives and dual clubs each remember their own appearance. Crafting sorts the paired weapons beside their respective weapon families and warpikes beside spears. Your equipped weapon determines mining, attacks, ammunition and spells.

Throwing a spear carries its look into flight. In Action mode you can throw it with a temporary look and see that look yourself. Other players see your registered look or the original spear according to their **Other players’ originals** setting. The equipped spear supplies the damage, trail and item you pick up after it lands.

Each family in `Transmog.reference.yml` has one registration per character. Weapons use their equipment type, weapon skill and wielding style to determine their family. The default allows compatible looks within that family. Under **11 - Appearance**, a server can enable **Allow Cross-Family Melee Looks** to allow compatible melee weapons with the same equipped item type to exchange looks. For example, choosing a greatsword look for a pair of dual axes uses the `dualaxe` registration and keeps the equipped axe attacks. When a look needs a different back attachment or lacks a stowed model, the equipped weapon can keep its original look on the back. Returning to the default policy displays the original weapon for a blocked combination and preserves its paid registration for later.

| Equipment | Appearance families |
| --- | --- |
| Axes | `axe` (one-handed), `battleaxe` (two-handed), `dualaxe` (paired) |
| Clubs and hammers | `club` (one-handed), `sledge` (two-handed), `dualclub` (paired) |
| Swords | `sword` (one-handed), `greatsword` (two-handed), `dualsword` (paired) |
| Shields | `towershield` (base parry multiplier ≤ 1), `shield` (> 1 through 2), `buckler` (> 2) |

By default, shields exchange looks within their assigned subtype. With **Allow Cross-Family Melee Looks** on, bucklers, standard shields and tower shields can use each other's looks. A buckler wearing a tower shield look keeps its block and parry stats and uses the buckler registration. Its painted pattern carries over when the new look supports it. Use `auto` to follow the prefab's base parry multiplier, or set its shield family in `Transmog.yml`. An explicit `shield` assigns the standard-shield family.

Warfare's `DualAxeDemonic_TW` and `DualScytheBloodthirst_TW` share the dual-axe family, including its single registration. Their paired looks are available with **Allow Cross-Family Melee Looks** off when the held models are compatible. Click a look to preview it on your equipped weapon. When the look fits several equipped items, choose the intended item from the icons beside **Transmog**. The cost is charged when you confirm.

ValheimArmory’s generated dual swords and dual clubs change both hand models together. Its dual swords can also use compatible Warfare dual sword looks. Ranged includes bows and crossbows. Magic includes compatible elemental and blood magic weapons. Left-hand blood magic focuses such as the vanilla Dead Raiser and Wizardry’s Tarmancer can exchange looks. When their back attachments differ, drawing the weapon shows the selected appearance and sheathing it shows the equipped item's usual stowed appearance.

Equipment includes helmets, chest pieces, leg pieces, capes and the base Utility and Trinket slots. Accessories can use acquired looks from their own slot that have a wearable model. Click a cape look and then a trinket look to preview both. Taking off a piece removes its candidates and its preview.

Use the left rail to filter by **Favorites**, **Melee**, **Ranged**, **Magic** or **Equipment**. Equipment categories appear when you have a matching item equipped. Click the active filter again to return to all compatible looks. Applied looks always appear first in equipment group order. The **Tier / Group** setting sorts the remaining favorites, acquired looks and undiscovered silhouettes within their sections. In **Tier** mode, pieces of the same armor set and tier appear together in helmet, chest, legs and cape order. Search by localized name, English name or prefab ID to find an acquired appearance among the filtered results.

Hold the configured favorite modifier and click a look to toggle its bookmark. To clear all appearance bookmarks for this character, hover over the Favorites icon and use **Clear Crafting Favorites Key** (default middle mouse). This includes bookmarks for gear you have taken off. Crafting and upgrade bookmarks are stored independently.

The footer shows the equipped item and the chosen look beside **Transmog**, followed by the amount you have and the amount required for each ingredient or coin payment. Costs with more than four ingredients cycle through the four slots. Hover over **Transmog** to see all the ingredients together. **Original** previews the last selected piece's own appearance. Armor, capes and base accessories also have a **Hidden** choice. When a piece has a saved hidden appearance, its crossed-eye tile appears among the applied looks so you can select the piece and restore it.

**All original** previews all your equipped originals, including sheathed weapons and hidden armor. Choose **Restore all originals** to apply them for free. **Other players' originals** is a separate client preference. Turn it on to see original equipment on other players who share that information through InventorySlots. The preference also applies after you close the inventory.

The gallery keeps the expanded panel height even when opened from VNEI or another crafting tab. Under **11 - Appearance**, **Appearance Grid Scroll Mode** controls the wheel over the gallery or its scrollbar. The default, **Page**, moves the number of rows visible at the current zoom. Choose **Row** to move one row per step. Hold **Alt** and roll up for larger icons or down for smaller ones. Appearance starts at 8×8 and remembers its own size between 4×4 and 8×8. Crafting, Appearance and Codex share the zoom modifier and hint.

In the empty area around the character, drag with the left mouse button to orbit and roll the wheel to zoom. Zoom stops before the game would hide the character. A higher viewing angle can allow a closer look. While the preview is visible, **W** moves away from the camera, **S** toward it, and **A/D** left or right across the screen. This also works after you release the mouse. Switching tabs or closing the inventory restores normal movement controls.

Picking another look for a slot replaces that slot's preview. Other pieces keep their previews while you browse. **Transmog** applies the last selected item's look. **Cancel preview** discards all pending previews and shows each piece with its last applied look. The button stays visible and becomes available when there is a preview or a pending target choice to cancel. Closing the editor or switching tabs also discards the remaining previews.

The mode button displays the current controls. In **Editing mode**, drag with the left mouse button to orbit. Click the button to enter **Action mode**, then move the pointer into the empty space around your character to attack, block or dodge. A keyboard jump also works with the pointer over the inventory or gallery. If you bind Jump to a mouse button, use it in the same empty space as an attack. Attacks can hit targets and use the weapon you have equipped. The inventory and gallery stay open, so you can change a look between swings. The camera keeps its angle, and the wheel still zooms. Click **Action mode** to return to editing. **Tab** or **Esc** closes the inventory and ends the preview. Gamepad input stays with inventory navigation.

Under **11 - Appearance**, **Require Appearance Discovery** defaults to **On**. Once a piece enters your inventory, your character remembers its appearance even after you give it away. Turn this setting off to make eligible looks available immediately at their usual price. A prefab's second flag in `Transmog.yml` overrides this setting in either direction. The host regenerates `Transmog.reference.yml` with the effective flag. Copying a row into `Transmog.yml` makes that flag explicit.

**Discover Appearances From Open Containers** defaults to **On**. Opening a container discovers the equipment inside, including equipment added while it is open. Hover previews and nearby storage searches do not grant discoveries. Opening a container and carrying the item both add the same prefab to your character's permanent discovery history. Turning the container option off stops future discoveries through containers. Both settings sync from the server.

Existing characters can also use looks identified by their item pickup statistics when a shared name identifies one prefab. Previewing a look, restoring the original look and hiding armor or accessories are free.

Hosts and server admins can run `is_appearance learn` in the console to unlock every supported appearance in the current catalog for their own character. Run `is_appearance unlearn` to revoke all admin grants. Your character keeps appearances discovered through play and looks already paid for.

On servers with the appearance command installed, run the command again when prompted to confirm admin access. On vanilla servers, InventorySlots uses the admin list received for the current connection. Membership changes take effect when the server sends a new list or you reconnect.

For example, you can give a bronze axe, a battleaxe and a pair of dual axes three independent looks. Equipping an iron axe or previewing a look on it keeps the bronze axe's registration. Confirming a new look on the iron axe replaces the bronze axe's registration. Every copy of the registered prefab uses the chosen appearance, including upgraded copies. The equipped item determines attack and block properties. Giving it to someone else leaves their character's registrations in control.

Applying another combination in the same slot or weapon family replaces its registration. Hover over **Transmog** to see which other equipment will lose its registered look when you apply the replacement. **Hidden** follows the same rule for the selected armor or accessory slot. Choosing **Original look** on the registered equipment clears its registration.

The server's **11 - Appearance → Cost Mode** defaults to **Materials**. Previewing a look, choosing **Original** or **Hidden**, and restoring **All original** are free in every mode.

**Free** applies any eligible look without payment. **PoV** charges one **Rune of Guise** (`PT_RuneOfGuise`) from the character's inventory each time they apply another item's look. If the rune is unavailable in the world, that change is blocked. Both modes keep the availability, discovery and family rules in `Transmog.yml` and ignore its per-prefab costs.

**Coins** prices looks by tier. Appearance uses the highest ResourceMap tier among the equipment itself and the base ingredients of its first enabled recipe, including an enabled upgrade-only recipe. Equipment with no mapped tier from either source is unclassified. **Unclassified Coins** defaults to **50** and supplies the price for appearances with no mapped tier or no price for their tier.

**Materials** first uses any explicit material price in `Transmog.yml`. Otherwise it uses the chosen appearance's enabled crafting recipe. If the appearance has no enabled crafting recipe, an enabled upgrade-only recipe can supply its quality-one base ingredients. The reference file marks these prices with `upgrade-only base materials`. Ingredients needed only from quality two onward do not count. When the selected recipes are missing, offer a choice of ingredients or have no single eligible material cost, the configured coin price applies.

**Recipe Cost Percent** defaults to 10%. Automatic pricing combines duplicate ingredients and calculates quantities per crafted item. It applies the percentage to each eligible ingredient and rounds to the nearest whole unit, with halves rounded up. Each distinct eligible ingredient represents an equal share of the appearance’s coin price. Ingredients that round to zero contribute their shares in coins. The combined share is rounded once and shown last.

For example, a recipe for one item uses 15 iron, 4 leather scraps and 1 resin. At 10% the cost is 2 iron. The leather scraps and resin each contribute one third of the coin price. With a 30-coin appearance price, the final cost is **2 iron and 20 coins**. Automatic pricing skips dedicated upgrade resources, equipment, trophies and prefab names matching `Mold*` or `*_mold`. If every ingredient is excluded, the appearance uses its coin price. At 0%, a recipe with eligible ingredients is free.

**Appearance Recipe Material Blacklist** is a server setting for additional prefab names to skip during automatic pricing. It defaults to empty. Separate entries with commas, semicolons or line breaks. Matching ignores case and covers the whole prefab name. For example, `Iron, Simple_*_Socket` skips iron and matching socket items. A material price written in `Transmog.yml` specifies the final quantities and can include trophies, molds and items on this list. Equipment, including tools, weapons, armor and accessories, cannot be used as payment.

After the host or dedicated server loads the world, copy the rows you want to change from `BepInEx/config/InventorySlots/Transmog.reference.yml` into `Transmog.yml` in the same folder. In Free or PoV mode, the header gives the fixed cost and each row contains only its availability, discovery and family settings. The reference lists Melee, Ranged, Magic and Equipment in that order, using the world's subgroup order within each section. Each family lists lower tiers first and items with no assigned tier last. Within a tier, entries are sorted by prefab ID. Unsupported equipment appears at the end of the file.

Each row starts with three required values in order. They specify whether other equipment may use this look, whether the character must discover it, and its family. Write the flags as lowercase `true` or `false`. Equipment whose look is disabled can still wear an allowed look and be restored to its original appearance. Setting the second flag to `false` opens the look immediately at its configured price.

```yaml
DualAxeDemonic_TW: true, true, dualaxe, Iron:3, SurtlingCore:2, Bloodbag:2
HelmetBronze: true, false, auto, TrophyDeer:1, coins=25
SwordCheat: false, true, sword
```

The first flag defaults to `true` for ordinary equipment, including DLC gear. It defaults to `false` for prefab IDs beginning with uppercase `FW_` or `SP_` and the exact IDs `ShieldKnight`, `ShieldIronSquare`, `CapeTest`, `PickaxeStone`, `SledgeCheat`, `SwordCheat`, `IceShoes`, `IceSkates` and `HelmetDverger`. The second flag follows **Require Appearance Discovery**, with four exceptions. `SwordIronFire`, `TankardOdin`, `HelmetOdin` and `CapeOdin` default to `true, false`, so their looks can be applied at the usual price without a prior pickup. A `Transmog.yml` entry can override either flag for any of these prefabs. A previously paid registration resumes when its look is enabled again.

Omitting costs keeps recipe pricing. `auto` keeps automatic family detection. `free` sets a zero material cost. `coins=25` sets a 25-coin price for Coins mode, ingredient shares and the full-price fallback in Materials mode. To require Coins as an ingredient, write `Coins:25`. For existing family-first rules, insert both flags before the family or copy the corresponding new reference row.

Stats shows worn set pieces and activation, damage bonuses and resistances, movement and action stamina modifiers, skill bonuses, cover and active effects. Equipment in custom slots counts toward its set. An attack bonus for a specific skill includes the common attack bonus. Damage-type bonuses apply to that portion of a hit. Two fire damage bonuses of +10% give +21%. Block stamina shows percentage and flat cost separately.

With a compatible AdditiveDamageModifier (ADM), resistance rows show the percentage of incoming damage left after ADM's player minimum. Expanding a row lists its known passive sources. Environment also shows the maximum **base** fall damage before status effects and the vertical drop from the airborne peak at which that cap is reached. With Path of Valheiman, ADM hands off resistances, but its fall settings can still be shown.

Natural regeneration shows the combined base healing of your active foods and health restored per food tick after standard effects. Vanilla food ticks every 10 seconds. Stamina and Eitr show the range recovered per second at rest, from nearly full to empty. The displayed stamina multiplier includes the world's regeneration setting. The Eitr multiplier includes equipment. Mods that replace the game's recovery formulas can change the actual amounts.

Hover over a row in the base Stats page and hold **Shift** to see its sources directly underneath. Move to another row to inspect it, or release the key to collapse the detail. You can change or clear **Show Calculation Details Hotkey** under **12 - Stats**. Shared equipment effects count once and list their providers together. An unexplained difference in an equipment total is labelled **Other modifier**.

Movement and stamina rows show equipment and standard passive effect modifiers in still air, before skill-based speed or cost scaling. A skill-specific level or experience row includes the bonus for all skills. Effects whose combat or movement rules are custom code can still appear by name in the HUD effects list. Cover and roof status follow the player's current position.

**History ↓** jumps past the current attributes to this character's records across all worlds. Click **Journey**, **Combat and survival**, **Crafting and building**, or **Gathering and wildlife** to see the details. World playtime reflects the last save. Craft counts measure recipe repetitions. Selecting an arrow recipe once counts as one craft even if it produces 20 arrows.

Each list shows its five highest entries. Click **Show all** to search the whole list by name or recorded ID. Longer results have 30 entries per page.

Under **12 - Stats**, **Stats Scroll Mode** moves by row (default) or by page. Turn off **Show Stats Tab** to hide Stats on your client, including the PoV Stats page. The setting defaults to **On**. If Crafting is the only available page, the top navigation disappears and the crafting panel stays open. When PoV Skills is available, its button stays beside Crafting.

## Container preview

Looking at an accessible chest can show a read-only contents preview without opening or claiming it. The configurable close delay retains the last valid display briefly after looking away; set the delay to `0` to disable the preview. If standalone ContentsWithin is installed, InventorySlots disables its own preview.
