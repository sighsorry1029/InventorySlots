# Changelog

## 2.0.19

- The **Quick Guide** now keeps related phrases together when a hint wraps. English and Korean hints use the available width before breaking at a suggested point, with a fallback for narrow screens.
- Restored crafting row reuse with Path of Valheiman 7.6.10. Changes to its `RefNow` calculation alone no longer disable the optimization or trigger duplicate warnings.
- Fixed stale Epic Loot equipment effects when local item data is reloaded.
- Updated YamlDotNet to 18.1.2.

## 2.0.18

- In **Expandable** mode, you can now use the mouse wheel to show or hide unlocked rows even when a chest overlaps them. Scrollable chests and long tooltips keep the wheel while you hover over them, even at the top or bottom.
- The **Quick Guide** now wraps at sentence and step boundaries when possible, keeps Korean words and shortcuts like **[Alt + Mouse1]** together, and indents continuation lines.

## 2.0.17

- Fixed a compatibility check that logged warnings and disabled recipe row reuse with **Path of Valheiman 7.6.2**. The crafting list now reuses its rows when refreshed, including when **InteropFixes** is installed.

## 2.0.16

- Made the **Quick Guide** easier to read with larger text, more space between lines and a darker background. The guide leaves room for the minimap and automatically reduces the font size when longer instructions need more space.
- The **Codex** mod filter now shows cached sources immediately and looks up missing ones first. After you open the dropdown once, it keeps filling the cache while you browse the Codex list, even with the dropdown closed. Reopening the dropdown also skips measuring unchanged labels.
- Updated the bundled ServerSync to release temporary network resources after login so they no longer accumulate across repeated connections.

## 2.0.15

- Fixed a conflict with **Better Archery** that stopped automatic and manual pickup after the first 32 slots filled up. Both now use all unlocked inventory rows, even with the quiver enabled.
- Quiver ammo now has dedicated space after equipment and quick slots. Existing ammo in an equipped leather quiver moves to the new slots when you load your character.
- Quiver contents now follow your normal death rules and go into the same grave as your other dropped items.

## 2.0.14

- In **Expandable** mode, you can again use the mouse wheel over collapsed inventory rows. If you have seven rows unlocked and only five visible, you can scroll where rows six and seven would appear.
- Scrolling while locked rows are temporarily visible for item recovery now leaves your saved row count unchanged.

## 2.0.13

- Fixed a compatibility issue with **Path of Valheiman 7.5.3** that could block character loading. Equipped gear and items in dedicated storage slots now load correctly when you rejoin.
- Restored crafting list row reuse with **Path of Valheiman**, including setups that use **InteropFixes**. Reopening the Codex or Appearance tab also skips unnecessary updates to the hidden crafting list.
- With **Enable Cheating** on, admins can right-click either side of a Codex upgrade recipe to receive the item at the quality shown, with full durability.
- **Area Quick Stack Range** now defaults to 50 meters and can be set up to 100 meters. Existing profiles keep their saved range.

## 2.0.12

- Changed the default **Open Hovered Prefab** shortcut from **F7** to **R**. To use the new default in an existing profile, reset the shortcut under **10 - Codex**.

## 2.0.11

- Fixed a compatibility warning with **WarfareTweaks 1.0.6 and 1.0.7** that disabled recipe row reuse. The crafting list now reuses its rows when refreshed. Split a throwing axe from its stack to see it in the upgrade list.

## 2.0.10

- Codex, Appearance and Stats each have a client setting to show or hide the tab. All three default to **On**. If you previously hid the Codex, turn off **Show Codex Tab** after updating.
- Transmog is always enabled. Turning off **Show Appearance Tab** cancels previews and keeps applied looks visible. Servers still set appearance costs and discovery requirements.
- The inventory trash button is now available on every server. Use **7 - Inventory Buttons → Trash Button** to hide it, show it on hover or keep it visible. Deletion confirmation defaults to **On**.

## 2.0.9

- Reduced startup work when loading the default inventory and ResourceMap settings by reusing the YAML already parsed during validation.
- Encyclopedia thumbnails now account for changes to models, materials and installed mods. World and Piece entries share the same framing, so moving a prefab between those categories can reuse its thumbnail.
- The first visit may rebuild thumbnails in `InventorySlots/CachedIcons/r4`. InventorySlots cleans up recognized thumbnails and profile-specific Codex source files after 90 days without use. Profiles that share a local save folder can reuse matching thumbnails.

## 2.0.8

- Fixed the **Dvergr circlet** disappearing and losing its light when worn in a custom slot. The light now stays on even when you wear a helmet alongside it. If you use **Homestead**, its circlet light controls take priority.

## 2.0.7

- Fixed a compatibility check that logged warnings and prevented InventorySlots from reusing recipe rows when the crafting list refreshed with the release build of **CraftFrom 1.0.0**. Crafting and upgrade requirements are unchanged.

## 2.0.6

- With **Force Show Only Known** off, the Codex now shows recipes hidden by **VeiledRecipes**. You can look up an unlearned recipe from the item or from any of its ingredients. The Crafting tab and recipe unlocks are unchanged.

## 2.0.5

- Fixed the crafting interface overlapping the Book of the Halls and shops in **Path of Valheiman**. You can now open either window from Crafting, Codex or Appearance and return to your previous tab the next time you open your inventory.

## 2.0.4

- With **Force Show Only Known** off, you can now find undiscovered items in the Codex by name or prefab ID even when **VeiledRecipes** hides their crafting recipes. Hidden recipes stay out of both the item's acquisition routes and its ingredients' uses. Other public ways to obtain the item still appear.

## 2.0.3

- Reduced per-frame work while the crafting grid is open. Recipe cells share one text-scale check, and the grid skips redundant checks for whether ordinary recipes can be crafted.
- Reduced repeated updates for inventory hover tooltips, the hotbar switch hint and the on-screen guide when their contents stay the same.
- With **Path of Valheiman** installed, inventory slots skip lookups for unused rarity effects and avoid moving equipped markers that are already in place.

## 2.0.2

- The **Appearance** tab now hides the equipment and quick slot panels by default to give your character more room on screen. Both panels return when you switch tabs. To keep them visible, turn off **Hide Slot Panels in Appearance** under **11 - Appearance** in your client settings.
- When those panels are hidden, gamepad focus returns to the backpack if a hidden slot was selected.

## 2.0.1

- The store package now includes recent release notes and a link to the full changelog on GitHub. This brings the 2.0.0 Codex, Appearance, and Stats update to Thunderstore and Ymir.

## 2.0.0

- Added a **Codex** tab for items, building pieces, creatures and world objects. Press **F7** over an item to see where it comes from and what uses it. Follow recipes, upgrades, drops and trader offers, filter by source mod, or go back to your previous entry. Servers can limit browsing to each character's discoveries. The Codex works alongside VNEI and can show harvest and drop data from Groundwork and DropNSpawn.
- Added a standalone **Appearance** gallery. Discover looks by picking up gear or opening a chest, then preview them on equipped armor, accessories, shields and weapons. You can combine previews, zoom and rotate the camera, and try attacks in Action mode. Each character remembers one applied combination per equipment family. Restoring original looks and hiding supported pieces are free.
- Appearance uses recipe materials by default. Servers can select Coins, Free or a Path of Valheiman Rune of Guise instead, and customize discovery, families and prices in `Transmog.yml` using the generated `Transmog.reference.yml`. Existing PoV appearances stay on their items. Turn off **Enable Transmog** to display those looks through PoV again.
- Added a **Stats** tab with regeneration, resistances, equipment and effect bonuses. Hold **Shift** over a stat to see its sources. **History** shows the character's lifetime records across worlds, with searchable lists of crafts, kills and more. With Path of Valheiman installed, its Skills and Stats pages remain accessible.
- Restock and Quick Stack now use the same per-favorite-stack target. Unlisted items default to 50% of their maximum stack, so Quick Stack can store the surplus from an eligible regular slot. Earlier `Existing` rules now use `IncludeEmpty` and can refill remembered empty favorites. Use `Off` to protect an item's entire favorite stack. The default nearby action range increased from 10 to 30 metres.
- Added draggable ordering to the restock and pickup-exclusion lists, icons for remembered empty favorites, and an option to skip trash confirmation. Trash deletes only the quantity held.
- Crafting grids now show item names, adjacent favorites share an outline, and sort dividers can mark groups or individual weapon families. With CraftFrom installed, material rows use its recipe quantities and repeat crafting waits for payment to finish.
- Additional YAML equipment slots now accept `enabled: false`. Removing a built-in compatibility entry restores automatic detection. If you previously removed `magicsupremacy.belt` to wear Tomes in Utility, add it back with `enabled: false`. Item rules now distinguish weapon subtypes, cooking preparations, fish and bait. Lowercase `food` matches ordinary foods. Use `Food` to include the entire section, or add `feast` explicitly.
- Added server settings for Path of Valheiman's Tidy Pack requirement, Bound Gear requirement and station salvage. Compatible stacks can now merge across PoV crafting, brewing and harvest batches. Merging food with FineDining keeps the earlier expiry.
- Translation packs can now place `InventorySlots.<Language>.yml` anywhere under BepInEx. Personal translations under `BepInEx/config` override individual keys, and missing text falls back to English.

## 1.7.2

- Reuse compatible vanilla recipe rows instead of destroying and recreating them on each rebuild. Reduced repeated item classification, YAML matching and tier lookups within crafting rebuilds, including large no-cost recipe lists. Rows still refresh their contents and selection callbacks; unrelated gameplay rules are unchanged.
- Limit row-reuse compatibility checks to the active row/list hooks and their relevant helpers. Reviewed InteropFixes lookup substitutions can coexist with reuse, while unknown or changed row behavior falls back to ordinary rebuilding.
- Give PoV's Runic Anvil its native workspace without overlapping the ordinary recipe list, details or crafting controls. Switching away restores the regular crafting view while PoV retains ownership of forging and materials.
- Match the PoV Character background to the crafting panel's wooden theme, bounds and closing animation. Removed the duplicate Skills backdrop border and placed the Crafting/Character switch below the upper panel's left edge.
- Added a front-facing Appearance camera with left-button drag rotation in the empty central area. Slots, buttons, tooltips and held items remain protected; the invisible native interaction-label area no longer blocks rotation. Leaving Appearance restores normal camera behavior without changing player facing or saved appearance. Armoire is not required.
- Simplified Restock targets and Auto pickup exclusions headers by removing repeated explanatory text. Quantity-registration prompts and controller instructions remain available when needed, and the English/Korean guides now clarify that targets and surplus apply per favorite stack.

## 1.7.1

- Added `smallSlot` to YAML equipment entries. Small cells use half the normal width and height and wrap below the full-size equipment cells alongside PoV rings. The default is false; helmet, chest, legs and cape always remain full-size. Acceptance rules, progression and saved coordinates are unchanged.
- Added Row/Page scrolling to Restock targets and Auto pickup exclusions, with Row as the default. Long lists show a thin scrollbar, mouse-wheel input works over the panel and scrollbar, and redundant Saved/Registered messages no longer reserve footer space.
- Quick Stack now stores only the surplus above an explicitly enabled restock target from eligible favorite stacks. Targets protect each favorite stack separately; Off or unlisted targets retain full protection. Hotbar, equipment and quick-slot exclusions, metadata checks and chest-access rules remain in effect. Updated the panel and quick-guide hints.
- Updated Path of Valheiman stacking integration to run its current native metadata/implicit settlement before applying registered metadata-owner rules. PoV Rune Chests and Runic Anvils keep their native ledger handling; ordinary container sorting/transfers do not take over those inventories, and delegated bulk actions retain favorite, equipped-item and special-cell protection.
- Added a Crafting/Character switch for PoV's Appearance, Skills and Stats views. Tab close/reopen remembers the current view and Character subtab for the current player/GUI. Appearance supports hotbar items and reviewed equipment roles without restoring PoV's separate inventory layout.
- Added applied-look and selection highlights, a Rune of Guise icon/count, locked-look explanations and insufficient-rune feedback. Supported equipped armor and hand/back items can be previewed locally, including locked looks; closing or leaving Appearance cancels the preview. Final application still requires PoV's unlocks and costs. Custom attachments, quivers and unequipped hotbar items do not receive live preview.
- Allowed native PoV quivers to replace an occupied quiver slot by right-click or drag while preserving both items and queued-equipment handling. External quiver callbacks retain their existing remove-before-replace behavior.
- Improved Rune Carver crafting integration, including corrupted-dust return previews, Enchant tab placement and space for the wider tab row. PoV continues to own crafting costs, recovery rolls and node requirements. Updated overlays and ring layout for the reviewed current PoV contracts.
- Added one PoV Magic Purse coin cell below the first inventory column. It shows the total quantity, accepts compatible Coins beyond the ordinary stack maximum and follows the visible inventory height. Withdrawals are limited to an ordinary stack per action, and an occupied locked cell remains accessible. Existing coin weight/death benefits remain under their node rules without duplicate native handling.
- Large wallet quantities use verified active PoV save/load hooks. Added overflow protection and restoration coverage for player, container and tombstone load paths, including nested loads and exception cleanup. Empty the large wallet before removing PoV; native Valheim alone cannot save these quantities safely.
- Reduced duplicate vanilla recipe-row rebuilding and repeated recipe filtering/grouping while the redesigned crafting view is active, particularly with large no-cost recipe lists. Preserved external-tab handoff and close animations. Closing Tab now clears the crafting category filter, and the List scrollbar fills the recipe viewport height.
- Corrected Configuration Manager section ordering. Inventory Buttons is now section 7 and Keyboard & Mouse section 8; pinned-tooltip background opacity appears before pinned slots. Removed Auto Favorite Hotbar Switch Row. Settings under renamed sections are not automatically migrated.
- Added managed regression and original-DLL Mono coverage, including PoV 6.0.8 on Valheim 1.0.21. Actual rendered UI, controller behavior, world saves and multiplayer still require in-game validation; no fixed FPS improvement is claimed.

## 1.7.0

- Added Quick slots to Valheim's native radial menu, with a dedicated icon and unlocked slots in their normal order. This replaces the nine individual controller quick-slot bindings; keyboard shortcuts remain available. Radial actions retain normal item use, HUD feedback and stale-selection safeguards.
- Made the quick-slot inventory panel follow the same parent and opening/closing animation as the equipment panel. Added snapping while dragging equipment and quick-slot panels, including inventory-edge alignment and alignment between the panels. Panel Snap Gap defaults to -5 and accepts -10 through 0; the snap distance is fixed at 10 UI units.
- Added independent Row/Page mouse-wheel settings for crafting grid and list views. Grid defaults to one row per step; List defaults to one page. Craft, Upgrade and supported external crafting tabs use the selected view's setting.
- Reworked the crafting header with vanilla-style Grid/List and Group/Tier buttons above the search field. Moved the station level beside the station icon, removed Grid/List hover help, and clear the search when closing the inventory.
- Added inline item icons to crafting-grid hover tooltips and compact icon-and-title headers to pinned inventory, crafting and shared-chat tooltips.
- Fixed recipe quantity and quality labels being covered by icons after switching from List to Grid, including Snowball recipes. Other cell badges and controls retain their relative display order.
- Restock, Auto Pickup Exclude and Trash buttons now default to On. Auto and Off remain available.
- Reorganized settings by feature, with Progressive Slots in section 2 and separate Inventory & Containers, Crafting, Tooltips & Chat, HUD & Guide, and Keyboard & Mouse sections. Settings under renamed sections are not migrated automatically; reapply customized values there. Inventory Buttons and Controller Input are now sections 8 and 9.
- Restored EpicLoot material stacking with the modern MagicItemData contract, including EpicLoot 0.15.6, while preserving registered metadata-owner rules, identity checks and confirmed-transfer accounting. Missing or incomplete contracts disable only this integration; the legacy adapter remains supported.
- Updated the BepInExPack dependency to 5.4.2360 and checked compiled contracts against original Valheim 1.0.21 assemblies. Automated UI/input, stacking and isolated Mono checks cover the changes; actual game rendering, controller use and multiplayer validation remain required.

## 1.6.25

- Fixed repeated crafting errors when the requested craft count exceeds available materials. Queued crafting now checks requirements before calculating the next output, avoiding missing-ingredient errors for recipes such as Raw Fish after the last input is consumed.
- Stop the remaining crafting queue after an unexpected validation or start error and log it once instead of retrying every UI tick. Restore temporary crafting-count state without rolling back items or a craft that has already started.
- Preserved chest-material integrations and existing no-cost rules. Added regression checks for material exhaustion, chest-backed crafting, no-cost recipes, failed starts and queue cleanup; actual game validation remains required.

## 1.6.24

- Added ValheimPlus compatibility that keeps player inventory rows under InventorySlots control and prevents V+'s MoveAll premerge from bypassing item metadata and freshness rules. V+'s chest, cart and ship size settings remain unchanged.
- Prevented V+'s additional AutoStack sweep from competing with InventorySlots nearby actions while preserving the initial native StackAll transfer. Added V+ CraftFromChest counts to crafting material displays, with AzuCraftyBoxes taking priority when available to avoid counting the same chest twice.
- Ordered the automatic-pickup capacity optimization before V+'s carry-limit override, preserving its automatic pickup while encumbered option. Compatibility checks apply independently to each V+ integration and leave unrelated features running when a contract cannot be verified.
- Fixed crafting and upgrade pinned tooltips appearing behind S sort buttons on either side. Preserved panel position, scale, visibility, tab/close cleanup and Jewelcrafting content updates; native split and confirmation dialogs remain above the cards.
- Added original-DLL Mono compatibility checks and tooltip layout/lifecycle regressions. Build and automated checks pass; actual game UI and multiplayer validation remain required.

## 1.6.23

- Fixed Path of Valheiman item tooltips remaining behind inventory, equipment and quick-slot panels when the shared tooltip was created under an outer Canvas. Verified PoV item cards now follow the inventory's display order, above panels and below split/confirmation dialogs.
- Preserved PoV artwork and tooltip contents while temporarily releasing tooltip-owned Canvas sorting overrides. Closing the inventory or handing the tooltip back restores its original parent, sibling order and Canvas flags; unrelated popups remain under their own control.
- Added regression checks for external tooltip parents, card recreation, Canvas restoration and stable frames without repeated hierarchy changes. Actual in-game rendering still requires validation.

## 1.6.22

- Added a Belt Lantern equipment slot when Path of Valheiman exposes its `belt.lantern` role. Unlocking the Belt Lantern mastery reveals the slot without requiring item discovery. It accepts the Dvergr lantern while PoV retains ownership of its equipment state, waist attachment and light; Circlet and ordinary Belt slots are unchanged.
- Preserved safe withdrawal after refunding the mastery or turning PoV's Equipment system off. Occupied locked slots remain visible for recovery, full backpacks do not discard items, and queued equip actions move items only after native equipment has committed.
- Added rollback and saved-layout handling for lantern equipment, including conversion from a hand-held lantern. PoV versions without this role retain their existing slot layout; unrelated unsupported roles remain unhosted.
- Added isolated regression checks for unlock conditions, item acceptance, equipment ownership, withdrawal, queued actions, partial failures and saved-layout round trips. Actual game rendering, lighting and multiplayer behavior still require in-game validation.

## 1.6.21

- Fixed Path of Valheiman item tooltips appearing behind the quick-slot inventory panel. The existing tooltip card is placed above inventory panels and below modal dialogs while preserving PoV artwork, content and pinned interactions. Closing or disabling the UI restores its original hierarchy.
- Fixed VNEI tab placement when used with Path of Valheiman. Visible crafting tabs now determine the final position and height of the Salvage and VNEI tabs, including when the station-only Salvage tab is hidden. Tab clicks and crafting refreshes no longer leave VNEI at an outdated position; tab contents and selection behavior are preserved.
- Added regression checks for tooltip layering, controller anchors, tab visibility, differing UI anchors and scales, button recreation and cleanup. Existing PoV compatibility checks pass with the original game assemblies; actual game UI validation remains required.

## 1.6.20

- Updated release version metadata and rebuilt the packages. No gameplay, configuration or compatibility logic changes from 1.6.19.

## 1.6.19

- Fixed new characters starting with all quick-slot rows open: character-selection previews no longer expand inventory storage before the profile is saved. Live players and occupied-slot recovery retain their existing protections.
- Updated Path of Valheiman compatibility for 5.3.2 / API 1.6.0. New native equipment roles such as `belt.lantern` no longer stop InventorySlots initialization. They do not create InventorySlots cells; PoV keeps their native backpack behavior, while saved native-cell items can be recovered without duplication. Unrecognized provider storage cells remain closed, and essential storage-contract checks remain in place.
- Adapted tooltip ownership lookup to PoV's revised implementation while preserving its tooltip artwork.
- Composed PoV's revised stack comparisons with registered metadata-owner rules, including FineDining freshness, for tracked automatic and manual merges. Preserved slot boundaries, variants, cheat markers and meaningful metadata differences; partial transfers and exceptions reconcile only confirmed movement. Unverified comparison behavior retains conservative native checks.
- Added a quick-guide hint after restocking that locates the bottom-right inventory buttons and lists only enabled buttons. Hover-to-expand help appears only when an enabled button uses Auto mode. Updated English and Korean text; controller instructions remain separate.
- Verified Debug builds, core regression checks and original-DLL Mono checks with PoV present, absent and registered in either patch order. Actual game UI and multiplayer validation remain required.

## 1.6.18

- Reduced repeated slot checks during automatic pickup when the inventory is full and nearby items cannot enter ordinary quick slots. A rejected item's shared quick-slot rule is evaluated once per capacity query instead of once per quick slot.
- Reduced temporary matching work by reusing item-name normalization across the QuickSlots YAML list. Custom groups, aliases and item changes remain live between queries; PoV cells retain their individual rules and unlock conditions.
- Skip expensive slot checks for items that cannot be auto-adopted, including PoV trinkets and items already assigned to another equipment slot. Existing stack metadata, freshness and capacity safeguards are preserved.
- Added regression checks for later available slots, live YAML/PoV changes and equipment markers. Isolated checks confirm nine ordinary quick-slot rejection checks become one; actual game performance still requires measurement in the affected mod setup.

## 1.6.17

- Updated Path of Valheiman compatibility for 5.1.1. Only reviewed PoV slot IDs are hosted: Tome, Earring and future unrecognized storage slots are not added. Existing slot rules and saved-item recovery remain protected; changes to native equipment roles or existing storage contracts still require review.
- Made InventorySlots responsible for sorting and nearby Quick Stack while PoV supplies the Tidy Pack unlock. Disabled PoV's separate action inputs, buttons and execution, and detached its quick-stack ownership/save response handlers to prevent competing transfer handling.
- Retained PoV's reserved-item protection on delegated vanilla stack transfers and existing favorites, access checks, node-query fallback and transfer safeguards.
- Adapted PoV's revised ring hand-off. Failed placement preserves the worn ring; a ring already stored in a provider cell clears duplicate native equipment without moving or duplicating the item.
- Added original-DLL isolated checks for supported/ignored slots, saved-item recovery, ring state, response isolation and stack-item restoration after exceptions. Actual game UI and multiplayer validation remain required.

## 1.6.16

- Reduced repeated equipment-discovery work after item pickups with Path of Valheiman. Independent quick-slot HUD updates no longer rebuild equipment/ring layout, and ordinary inventory changes reuse equipment-discovery results. Discovery and slot-definition changes still refresh the cache, while dynamic utility/quiver roles retain their existing refresh behavior.
- Preserved ring spacing when the HUD follows the default quick-slot panel, including before the inventory is first opened. HUD modes, reveal/fade timing and custom positions are unchanged.
- If PoV's Tidy Pack or Bound Gear unlock API is missing or throws, nearby Quick Stack, player inventory sorting and YAML Death Keep now use their normal InventorySlots settings. A successful query reporting a locked node still blocks the corresponding feature. Death Keep remains limited to the configured YAML selection; PoV slot capacities, storage safety checks and coin benefits retain their existing rules.
- Show the player inventory S-button hover tooltip only while its PoV node is locked. Removed the title and ordinary usage description, as well as the on-screen unlock-query failure notice; query failures log one diagnostic warning instead.
- Added isolated regression checks for repeated pickup notifications, discovery-cache refresh, failed unlock queries and death-item recovery. Actual game performance, UI and multiplayer validation remain required.

## 1.6.15

- Added Path of Valheiman 5.1.0 ring cells below the equipment cells at half width and height (one quarter of the area). PoV controls unlocks, item restrictions and effects; occupied locked cells remain accessible for withdrawal.
- Adjusted the default quick-slot panel and following HUD to clear the miniature ring rows while preserving custom positions. Prevented PoV's native stat layout and ring-icon scaling from overriding the integrated display, and retained native placement guards during equipment transfers.
- With PoV installed, YAML `KeepOnDeath` rules now also require the player's Bound Gear effect (Grave Tether). Unlocks and refunds apply on the next death, independently of Equipment system On/Off. The existing Death Keep setting and YAML selection still apply; PoV's own death benefits, world rules and Magic Purse coin protection remain separate.
- Allowed otherwise compatible PoV brew batches and bonus harvest drops to stack while retaining destination provenance and preserving partially transferred sources. Food strength, aging state and other gameplay metadata remain protected, including FineDining's guarded freshness composition.
- Allowed native transfers and automatic pickup to stack items with exactly matching unknown metadata. Different or missing values still require an explicit owner policy, and direct Sort/favorite quantity merges remain limited to registered policies. Updated pickup-capacity caching to respect live metadata guards and cheat-marker differences.
- Added PoV affix information to crafting item tooltips. Expanded isolated regression coverage for stacking, ring storage/layout and death retention; actual game UI and multiplayer verification remain required.

## 1.6.14

- Fixed matching crafted stacks being kept separate solely by Path of Valheiman's per-batch crafting time and ID. Existing destination provenance and partial source stacks are preserved; actual food bonuses, rarity and other item data still have to match.
- Retained FineDining's guarded freshness composition, including the earlier expiry time when merging compatible food stacks. PoV's own native Sort comparison remains unchanged.
- Added isolated regression checks using original PoV 5.0.10, FineDining 1.1.7 and Valheim 1.0.20 assemblies for separate batches, partial transfers, source preservation and invalid metadata. Actual game and multiplayer verification is still required.

## 1.6.13

- When Path of Valheiman is installed, nearby Quick Stack (Hold E) and player inventory sorting now require its Tidy Pack mastery, using the public unlock API. Opened-container Place stacks, container sorting and Restock retain their existing rules; availability without PoV is unchanged.
- Apply unlocks and refunds immediately, and stop a revoked nearby-transfer batch before its next transfer while preserving existing pending-response handling. Missing or failing unlock APIs keep these actions locked and log one warning.
- Show the lock reason in the sort button, controller menus, chest hover text and quick guide, with English and Korean text. Added isolated checks against original PoV 5.0.10; actual game UI and multiplayer timing still require verification.

## 1.6.12

- Removed the separate generic Utility cell added by Path of Valheiman compatibility. InventorySlots' configured Utility cell continues to serve as PoV's Belt cell with PoV's belt restrictions and effects; Wishbone and Demister cells are unchanged.
- Disabled insertion and native equipment requests for the removed Utility role. Rejected requests no longer report successful equipment, and do not move the item or replace the worn belt.
- Verified recovery of items saved in the removed cell through the existing layout conversion, including native PoV saves and shifted InventorySlots slot positions. If recovery space is insufficient, conversion stops before changing any item coordinates. Added regression checks against the original PoV 5.0.10 DLL.

## 1.6.11

- Integrated Path of Valheiman's unlocked food, potion and arrow cells into the InventorySlots quick-slot HUD beside the ordinary quick slots. Each bank wraps after three columns, and HUD positioning accounts for the combined width and height.
- Applied all four Quick Slot HUD Mode options to both banks. PoV food/potion use and arrow selection now reveal the HUD in AllOnUse or the corresponding cell in UsedSlotOnUse, with the existing three-second hold and fade. Inventory refreshes no longer reset reveal timers when the visible slot identities are unchanged.
- Added PoV key labels, selected-ammunition highlighting and HUD right-click actions through PoV's existing use and arrow-cycle logic. PoV retains its slot restrictions, belt capacities and permanent-potion rules; ordinary quick-slot progression is unchanged.
- Hide PoV's native cell HUD only after the combined display is ready, retaining the native fallback if action integration is unavailable. Added isolated checks for native/HUD actions, restricted cells, display modes, layout bounds and timer preservation.

## 1.6.10

- Fixed item-discovery backpack progression being bypassed when Path of Valheiman is installed. HardAntler and the other configured discoveries now unlock and reveal rows normally. If PoV also grants rows, the larger extra-row count is used without double counting; purchased rows and special-slot coordinates are preserved. The supplied PoV 5.0.8/5.0.9 default trees have no Big Bag row-unlock node.
- Applied Enable Equipment Slot Progression to PoV equipment-panel cells, including Belt, Trinket, Wishbone, Wisplight and Utility. Accepted item discovery, possession or equipment is required while progression is On, in addition to PoV's existing node and Equipment system requirements. Food, potion and arrow capacity rules remain PoV-controlled, and occupied closed cells remain available for withdrawal.
- Refreshed equipment-panel visibility immediately when the discovery progression option changes. Added regression checks for row discovery, combined grants, equipment gating, live settings and closed-cell withdrawal using the original PoV DLLs.

## 1.6.9

- Integrated Path of Valheiman's Utility, Wisplight and Wishbone cells into the equipment panel, and its food, potion and arrow cells into an adjacent section of the quick-slot panel. PoV retains its unlocks, item restrictions, effects and key bindings; the existing InventorySlots quick slots and HUD keep their controls.
- Sized the quick-slot panel to its visible cells instead of reserving empty columns. PoV cells wrap after three columns, and occupied cells remain accessible for withdrawal after they become locked.
- Hid the empty PoV Quiver cell when no compatible quiver is available, while keeping equipped or stored quivers accessible.
- Removed PoV Tool, Key and Purse cells from the InventorySlots layout. Coins remain in ordinary inventory cells; PoV's Magic Purse node grants weight exemption and keep-on-death through its public API without adding slots or rows. Node and Equipment system changes refresh these benefits, independently of InventorySlots' YAML death-keep rules.
- Disabled PoV's Delete button and deletion mode while InventorySlots is active, leaving InventorySlots' own trash controls available. Expanded isolated checks for panel layout, coin policies, item restoration and deletion-mode cleanup; actual game and multiplayer verification is still required.

## 1.6.8

- Restored optional Path of Valheiman compatibility through its public storage and equipment API, checked against PoV 5.0.8 and 5.0.9. InventorySlots owns the inventory cells and panels while PoV keeps its node unlocks, equipment rules and effects; Equipment system can remain On.
- Added PoV storage cells and Big Bag progression to the inventory layout, including the eight Magic Purse cells omitted from PoV's storage classification. Occupied locked cells remain available for withdrawal. Saved native/provider slot positions are converted before inventory normalization; insufficient recovery space blocks conversion and saving instead of discarding items.
- Integrated PoV 5.0.9's additional trinket roles, queued equipment actions and reconnect restoration. Removing a node or trinket reconciles the actual worn order without auto-equipping displaced items. Upgrade and rollback restoration use an empty role instead of replacing another equipped trinket.
- Restored PoV Salvage/Disenchant tabs, return previews and nearby crafting material counts in the InventorySlots crafting panel. Added API-based affix text and rarity colors to pinned item tooltips while retaining PoV's native hover cards. PoV's own requirements, consumption and random recovery rules remain in control.
- Preserved favorites and special cells during PoV sorting and automatic salvage selection. PoV nearby quick stack remains disabled with external MultiUserChest. The adapter validates required contracts; incompatible storage ownership blocks character spawning. Back up characters before switching storage mods and empty special cells before uninstalling either mod. Actual game and multiplayer verification is still required.

## 1.6.7

- Declared Path of Valheiman incompatible with InventorySlots. BepInEx prevents InventorySlots from loading alongside PoV, including when PoV's Equipment system is Off, because both mods manage the same inventory storage rows.
- Removed the former PoV-specific row, Tidy Pack, metadata, tooltip and crafting adapters. Preserved their source changes and historical checks in the repository's compatibility archive; they are not included in the mod package.
- Documented switching to InventoryActions for PoV users. No automatic slot or save conversion is performed: move items out of InventorySlots special slots and save in the previous working setup before switching.

## 1.6.6

- Integrated Path of Valheiman's Salvage and Disenchant tabs with InventorySlots' List/Grid, search and item tooltips. Each entry keeps the actual inventory item and shows its current quality, returned materials and socketed-sigil destruction warning. PoV retains its node/station requirements, item eligibility and removal/return logic.
- Placed PoV's Box radius button below the crafting action and reflected nearby material counts using PoV's chest access rules and the displayed recipe's mastery. Hovered and pinned recipes use their own material context; overlapping inventory/provider totals are not added together.
- Suppressed PoV's duplicate crafting categories and queue display while InventorySlots owns the panel. The existing InventorySlots crafting layout and ordinary crafting quantity controls remain available.
- Prevented PoV's Salvage tab from overlapping VNEI or taking over its screen after a tab switch. Restored the Box radius button's layout and visibility when handing the panel back.
- Ordered upgrade protection after PoV's destructive action so it does not capture a consumed item for restoration, while retaining the existing safeguards for ordinary upgrades. The integration activates only when PoV and the required member signatures are available.

## 1.6.5

- Added optional Path of Valheiman compatibility. Each adapter activates only when PoV is loaded and its required methods and fields are available, without an exact version-number restriction. PoV 5.0.4 is the reviewed implementation.
- Integrated Big Bag bonus rows with native pockets and InventorySlots progression within the existing nine-row limit. Equipment and quick-slot storage coordinates stay fixed, PoV's conflicting panel resizing is suppressed, and occupied bonus rows remain available until emptied after the bonus is removed.
- Routed Tidy Pack sorting through InventorySlots while preserving equipped items, favorites, hotbar, locked cells and special slots. Its Quick Stack candidate list also respects InventorySlots protection; existing chest access, ownership and transfer checks remain in place.
- Prevented PoV-marked stacks with different potency, duration or crafting provenance from merging. Identical declared metadata still supports automatic stacking; missing or differing values remain separate.
- Let PoV's enabled item-tooltip layout display its inventory/chest hover cards, preserving the native hover delay and Alt interactions. InventorySlots' pinned tooltips and chat shares continue using ordinary item-tooltip text. The feature guide no longer raises its click target above the open PoV tree; Quick Slot HUD visibility and fade settings are unchanged.

## 1.6.4

- Reduced repeated matching work and temporary allocations for YAML custom slots, especially those with long allowed-item lists. Matching reuses prepared rule tokens and normalizes each item's identity only as needed within a query; unknown group names no longer trigger unnecessary item classification.
- Reduced equipment-slot unlock work by reusing valid known-unlocked results before scanning carried equipment, and checking known items before evaluating custom-slot rules.
- Preserved item aliases, group matching, live YAML updates, carried/equipped-item unlocks, knowledge resets, and optional mod compatibility rules. Prepared tokens are cached in memory and cleared when definitions or item-name mappings are rebuilt.

## 1.6.3

- Added client-only **Quick Slot HUD Mode** in **3 - Client UI**: `Off`, `AllOnUse` (default), `UsedSlotOnUse`, and `On`. Quick-slot keyboard/controller shortcuts and right-clicking a visible HUD slot trigger the automatic modes when the slot contains an accepted item, including use attempts during cooldown.
- Automatic modes display the whole HUD or only the used slots for 3 seconds, then fade out over 0.25 seconds. Repeated use refreshes the whole HUD timer in `AllOnUse`, or that slot's independent timer in `UsedSlotOnUse`; slots keep their original positions. Hidden cells stop receiving clicks and showing hover tooltips.
- Preserved quick-slot inputs, the inventory quick-slot panel, normal HUD visibility, and **Quick Slot HUD Follows Panel** behavior. Mode changes apply live, and transient timers reset when the player or available slot layout changes. Existing saved HUD-mode settings are preserved.

## 1.6.2

- Fixed controller crafting selection jumping through the original recipe order instead of the displayed, sorted and filtered order. D-pad and left-stick navigation now follow the visible recipes, including search results and favorites.
- List navigation moves one recipe up or down. Grid navigation moves one column left or right and one row up or down, respects row edges and partial final rows, and reveals the selected recipe across page boundaries. Existing recipe/item identity and saved crafting styles are preserved.
- Prevented D-pad recipe selection from also triggering configured UI scrolling while the crafting panel is focused; right-stick scrolling remains available. Search fields, dialogs and closing animations block recipe navigation, and foreign crafting tabs retain their existing controls.

## 1.6.1

- Quick Stack now moves non-stackable materials, including mead bases, into free cells in chests that already contain the same item. Non-stackable equipment remains excluded; favorite, protected-slot, access, and metadata checks still apply. Restock behavior is unchanged.
- Added client-only **Sort Button Side**, defaulting to **Left**, for both inventory and container S buttons. Their edge spacing matches, controller navigation follows the selected side, and the buttons stay above equipment/quick-slot panels while remaining below inventory dialogs.
- Kept the quick guide at an independent screen-relative position. Moving or resizing inventory, equipment, quick-slot, or crafting panels no longer changes its position or width; panels may overlap the guide.
- Aligned the default equipment rows with the inventory grid and placed the quick-slot panel directly below the equipment panel with matching columns. **Quick Slot HUD Follows Panel** now defaults to **Off**; an unsaved HUD position uses a viewport-relative default below the chest weight panel's nine-row reference position, with screen bounds respected. Existing saved panel/HUD positions are preserved.
- Moved the original mouse-wheel hint just below the inventory, centered between columns 4 and 5. It follows visible row changes and hides when an open chest overlaps it.
- Prevented the original crafting layout and inventory cells from briefly reappearing during the closing animation. Layout restoration waits until the inventory root is hidden; input and crafting stop immediately, and rapid reopening cancels the deferred restoration.
- Reordered config sections to **2 - Client**, **3 - Client UI**, **4 - Client Keys**, **5 - Progressive Slots**, and **6 - Inventory Buttons**. **Values under the old section names are not migrated:** reapply custom client/UI/key, progression, restock, and pickup-exclusion settings in the new sections. General, Controller Input, YAML rules, and saved ClientState data are retained.
- Simplified internal custom-equipment lookup, single-chest transfer routing, and client-state text saving while preserving their existing behavior and safeguards.

## 1.6.0

- Reduced repeated inventory-capacity work during auto pickup by rejecting full or unrelated stacks before evaluating slot rules, skipping occupied cells during empty-slot checks, and avoiding unnecessary failed-capacity cache lookups. Slot restrictions, progression unlocks, stack metadata, and EpicLoot stacking rules are preserved.
- Deferred custom-equipment armor calculations until armor is actually requested, avoiding unnecessary armor-provider calls during equipment and visual synchronization after loading or failed connections. Failed or invalidated calculations no longer leave partial or stale cached totals.
- Fixed the crafting interface being rebuilt later in the same frame after closing the inventory or a container. Closing now skips that redundant update while immediate reopening and explicit recipe updates remain supported.

## 1.5.25

- Fixed the auto-pickup capacity optimization being skipped when Harmony assigns different branch labels to the same destination. Supported pickup code now applies the weight-first check without the misleading compatibility warning; unrecognized code still keeps its existing checks.
- Applied the optimization before AdminQoL changes the auto-pickup carry-limit check, preserving AdminQoL's effective weight limit and the existing pickup exclusions, ownership handling, and manual pickup behavior.

## 1.5.24

- Avoided repeated slot-capacity scans during auto pickup when an item's full stack would exceed carry weight. The native weight check now runs first; pickup limits, exclusions, manual pickup, and ownership handling are unchanged. Unrecognized modified pickup code keeps its existing checks.
- Moved the chat-sharing instruction directly below tooltip pinning in the mouse/keyboard quick guide, before favorites. The instruction still appears only when **Enable Item Tooltips in Chat** is on.

## 1.5.23

- Fixed the quick-slot HUD starting partly below the screen until the inventory was opened. With panel following enabled, its position now comes from the inventory panel's settled layout before the first Tab press, without creating hidden inventory widgets.
- Kept the full quick-slot HUD within the available screen area when restoring old positions or changing resolution/UI scale. With **Quick Slot HUD Follows Panel** off, valid saved positions remain unchanged and only clipped positions are corrected. Runtime positioning does not write the client-state file every frame.
- Kept the container restock hint above AzuCraftyBoxes' toggle hint regardless of mod load order, grouping the default E and Alt+E hints before Shift+E without changing the controls.
- Skipped the client-only chat cursor patch on dedicated servers, removing the misleading missing-camera-check warning. Routine slot-definition rebuild messages now use Debug level on dedicated servers; configuration synchronization and genuine client compatibility warnings remain unchanged.

## 1.5.22

- Fixed Magic Supremacy Tome recognition and equipped/save-state synchronization. Native tomes, including Frostcaller and Lightcaller, no longer need manual item entries; the existing `magicsupremacy.belt` YAML ID and its explicit item list remain supported.
- Magic Supremacy Tomes use MagicBelt while its YAML entry exists, regardless of `utility.items`. Remove the entire `magicsupremacy.belt` entry to use Utility automatically, without listing Tome prefabs.
- Preserved a single equipped native Tome, its saved state, and slot armor settings when equipping, replacing, restoring, or upgrading it. Failed replacements restore the previous items and equipment state, and Magic Supremacy's native equip handling cannot re-equip a rejected item afterward.
- Kept Windcaller as an ordinary Utility item, allowing it to coexist with a native Tome in MagicBelt without being unequipped by an overlapping explicit item list.

## 1.5.21

- Updated AdventureBackpacks integration to use its official ABAPI client for backpack queries and removed the custom patches on its internal equipped-item lookup methods.
- Preserved custom-slot backpack close-state and proxy cleanup when unequipping or switching backpacks, with checked cleanup contracts until the public API exposes this operation.
- Avoided restarting quick-slot opening animations when an already-open inventory shows a backpack. Reopening during a close transition cancels the outgoing animation, and the following quick-slot HUD stays hidden while its inventory panel is visible or animating.
- Replaced AdventureBackpacks-specific bone-reordering reflection with local armor bone mapping. Default Release ZIP packaging is now limited to Windows, where its packaging commands run.

## 1.5.20

- Added client-only item tooltips in chat: use the chat button on a pinned inventory or container tooltip to add an item to your existing chat draft, then press Enter. Crafting tooltips remain locally pinnable without a share button. Hover a received item while chat is open and press Mouse3 to pin or unpin its tooltip. Ordinary chat channels, permissions, and text filtering remain in use; clients without the feature see a readable item label. Includes English/Korean help and bounded expiring link data.
- Preserved `/s` and `/w` channel prefixes in item-sharing drafts, inherited each chat channel's text color, and kept hover tooltips beside chat. Mouse3 pinning keeps the current draft and prevents the same press from triggering a secondary attack.
- Added optional Clan 1.1.4 (API v6) integration for hover tooltips and pinning in Clan chat, using authenticated sender identity and current effective clan membership checks. Neither mod requires the other; update Clan on servers and clients together for its new chat protocol.
- Added a short English/Korean chat-sharing instruction before the configuration path in the mouse/keyboard quick guide while **Enable Item Tooltips in Chat** is on. Tooltip action hints use **Mouse3** in both languages without repeating the snapshot disclaimer.
- Kept the feature guide stationary during inventory opening/closing animations. Guide spacing still follows settled panel layout, sizes, resolution, and UI scale.
- Reduced repeated inventory button, panel hierarchy, stat-panel, and hint updates. Quick-slot HUD positions are saved only from settled layouts, preventing opening/closing animations from writing intermediate positions.
- Reused crafting layout on unchanged vanilla Craft/Upgrade frames while retaining full refreshes for changed recipes, input, crafting queues, and optional crafting tabs. These changes reduce repeated UI work; no in-game frame-rate improvement has been measured.
- Fixed refinement-forge previews above the normal quality cap, added a quality-independent warning about failed refinement lowering quality or destroying the item, restored the Refine button, and showed the refinement station's requirement in list/grid tooltips. The warning no longer claims that items below the safe cap are already at maximum safe quality. No probability display or random-roll changes.
- Preserved native refinement success, downgrade, and destruction outcomes in equipment/quick slots. Intentional destruction no longer triggers item-loss recovery, and upgrade favorites follow the actual surviving replacement instead of an identical item elsewhere.
- Kept open Compendium, Skills, Trophies, Achievements, variant, and split dialogs above the ordinary inventory, crafting, and quick-slot panels in the native inventory hierarchy, without changing the order of other mod popups.

## 1.5.19

- Added client-only **Feature Guide State** under **5 - Client UI**: Expanded, Collapsed, or Hidden. Configure it directly without assigning a hotkey; F6, LT + R3, and the mouse triangle update the same saved config setting.
- Guide preferences are no longer stored in ClientState YAML and are not migrated. After updating, select Hidden once again if desired. Favorite slots and other ClientState data remain unchanged.
- Kept the quick-slot inventory panel below Compendium, Skills, Trophies, and other native dialogs while preserving its independent opening/closing animation and saved HUD position.
- Avoided repeated inventory/container key-hint hierarchy scans and layout writes when their content is unchanged. Hints still refresh when shown, rebuilt, rebound, or relocalized.
- Avoided resetting the equipped overlay before EpicLoot updates occupied quick-slot HUD cells.

## 1.5.18

- Kept the quick guide anchored in the upper gap to the left of the crafting panel. Opening or closing the inventory with Tab no longer moves it beside the hotbar; hidden inventory panels still reserve their layout space.
- Kept the guide's top-right corner and mouse triangle in place when expanding or collapsing. Position and available space still follow resolution, UI scale, and panel layout changes. F6, controller controls, and saved guide state are unchanged.

## 1.5.17

- Added the server-synced **Food Fork Color Mode** setting for inventory and crafting icons. **EitrFirst** preserves the existing default: positive eitr uses blue, otherwise higher health uses red and higher or equal stamina uses yellow. **Vanilla** follows the game's ratio-based colors, including white for balanced food.
- Food fork color changes apply live. Food effects and food-group classification remain unchanged; client-only installations use the local setting.
- Added an English/Korean quick-guide notice when external MultiUserChest is detected, explaining the limited area Quick Stack/Restock support and recommending InventorySlots' built-in shared chests. The notice explains server/client installation requirements when needed and preserves the guide's collapsed or hidden state.

## 1.5.16

- Fixed Restock Targets rejecting quantities above the prefab's stack size when another mod increases the maximum for live items, such as AzuMiscPatches. Keyboard and controller edits now accept positive target quantities consistently with F1 settings.
- Preserved configured quantities when editing existing targets or registering an item covered by an existing rule, including targets for empty favorite slots. New targets still default to the held item's current maximum stack size.
- Actual restocking continues to respect each live item's maximum stack size. Updated English/Korean input hints and target documentation.

## 1.5.15

- Added metadata-aware stacking for compatible EpicLoot crafting materials, Forest/Iron/Gold tokens, Runestones, and ShardStones. Sort now consolidates ordinary stacks and fills matching favorite stacks from non-favorite items while preserving favorite positions.
- Extended container stacking and restocking to these items using EpicLoot's compatibility rules. Different effects, quality, variants, cheat markers, and incompatible third-party data remain separate; enchanted equipment is not opted into material stacking.
- Preserved EpicLoot's metadata merge results when InventorySlots replaces the game's automatic stack lookup, and excluded these items from a capacity-failure cache that does not distinguish their effects.
- EpicLoot remains optional. Its public item-data API is used without a hard dependency; unsupported or failing API paths keep custom-data stacks protected.

## 1.5.14

- Added **F6** to cycle the quick guide through **Expanded → Collapsed → Hidden → Expanded** during gameplay, with the inventory open or closed. The client-only **Toggle Feature Guide Key** setting under **6 - Client Keys** can be rebound or set to **None**; Configuration Manager is optional.
- Updated **LT + R3** to use the same cycle while the inventory is open, including restoring a hidden guide. The mouse triangle continues to expand/collapse the visible guide.
- Removed the **Show Feature Guide** config option. Guide visibility and folded state are remembered locally in the existing `InventorySlots/ClientState.yml`, alongside its other client preferences.
- Updated English/Korean guide hints and the packaged English translation. The header shows the next action, controller hints explain that the inventory must be open, and hiding the guide briefly shows how to restore it. Removed the obsolete F1 hide-guide instructions.
- Updated the BepInExPack dependency to **5.4.2351**.

## 1.5.13

- Fixed startup failing with `Steamworks is not initialized` on clients without a saved language setting. Localization now waits for platform initialization, allowing settings and inventory patches to load normally.
- Removed startup-time translation from quick-slot definitions. Empty quick-slot tooltips use the current language when displayed.

## 1.5.12

- Refactored inventory sorting caches and crafting refresh checks while preserving existing sorting, favorite, and crafting behavior.
- Reused the same favorite-slot checks for controller shortcuts and the item action menu. Controls, slot restrictions, settings, and saved data are unchanged.

## 1.5.11

- Fixed repeated client-state save failures when launchers such as NucleusCoop expose `ClientState.yml` through a Windows symbolic link. InventorySlots now keeps normal atomic replacement for regular files and writes through the existing link only when Windows reports that link replacement is unsupported.
- Gave each save attempt a unique temporary file, preventing concurrent local instances from colliding on a shared `.tmp` name. A successful link-compatible fallback is reported once and no longer leaves favorite memory, crafting favorites, row state, panel positions, or guide state retrying every few seconds.

## 1.5.10

- Added direct controller navigation for the inventory tools. Move down from the last player row to select Restock, Auto Pickup Exclude, or Trash; move right from the player or container edge to select its Sort button. Auto buttons expand only while selected, hidden buttons are skipped, and returning restores the original inventory cell.
- Added a short right-stick click menu for Favorite and Sort without picking up an item. Existing right-stick modifier chords remain available, and menu/button focus suppresses conflicting quick-slot, scrolling, pickup, close, and world actions.
- Reworked controller rule editing: up/down selects an item, left/right selects Mode, Quantity, or Remove, A activates or edits, X removes, and B closes or finishes quantity editing. Added focused-control highlights, safe trash confirmation navigation, and localized live help.
- Added **LT + right-stick click** to collapse or expand the quick guide while the inventory is open. The controller chord is shown in the guide header, the saved collapsed state is reused, and releasing the stick does not open the item action menu.
- Moved the open-inventory quick guide into the free upper area between the player and crafting panels. It measures active inventory, equipment, stat, container, and crafting panels at the current UI scale, wraps to the available width, and hides when no readable non-overlapping area remains.
- Fixed raw localization tokens and duplicated labels appearing in controller help and confirmation buttons. Controller help now follows the selected inventory button closely and moves above it near the screen edge.
- Rewrote the English and Korean README pages into a shorter visual overview and added focused guides for InventorySlots, shared inventory actions, controllers, and multiplayer compatibility.

## 1.5.9

- Added per-slot `applyArmor` in `InventorySlots/InventorySlots.yml` for custom equipment slots and the built-in Utility and Trinket slots. Omitted or `false` disables InventorySlots' additional armor contribution; `true` includes the equipped item's positive armor value and quality bonuses.
- Prevented hidden default armor on items such as Wishbone and Demister from contributing unless explicitly enabled. New default YAML enables `applyArmor` only for Circlet and explicitly disables it for the other accessory/custom slots.
- **Configuration change:** existing YAML is preserved, and omitted `applyArmor` now means `false` for every slot. Add `applyArmor: true` to existing custom slots whose previous armor contribution you want to retain, including Circlet.
- Armor settings update after YAML reload or server synchronization without re-equipping. Native helmet, chest, legs, and cape armor, along with other equipped effects, remains unchanged. Armor independently added by another mod is outside this setting's scope.

## 1.5.8

- Allowed client-only installation when joining vanilla servers, using local settings. If the server installs InventorySlots, all connecting clients must still use the same version and receive its synced settings.
- Added vanilla chest ownership requests for area quick stack and favorite restock on unmodded servers. Transfers run one chest at a time, preserve favorites and restock rules, skip occupied or inaccessible chests, and guard against stale replies and duplicate actions.
- On vanilla servers, the built-in Multi User Chest feature now uses the game's exclusive chest access, and container action effects remain local.
- Added checkboxes to Auto pickup exclusions: uncheck to allow pickup while keeping the entry, or remove it to delete the rule. Changes save immediately; duplicate prefab entries are handled together, and controller A toggles the selected checkbox.
- Added the client-only Show Rule Tooltips setting under 3 - Inventory Buttons, enabled by default. It controls help in both rule panels and the F1 restock editor without hiding item information or Configuration Manager setting descriptions.
- Kept the player stat panels in Armor, Weight, then Jewelcrafting Synergy order, and removed gaps left by hidden stat panels.

## 1.5.7

- Added configurable controller inventory actions: hold the right-stick click by default, then press A to toggle the selected player slot's favorite protection, X to sort the focused inventory, Y to open Restock targets, or B to open Auto Pickup Exclude. Opening a rules panel with a picked-up player item registers that item.
- Added controller favorite restock by holding the game's alternate-action modifier with Use while looking at a chest. This follows the selected controller layout and preserves target quantities, restock modes, remembered empty slots, chest access checks, and the leave-one-item setting.
- Added controller navigation to both rules panels: up/down selects an entry, left/right adjusts its quantity, A changes its mode, X removes it, and B closes the panel. Changes save immediately, and the quick guide and chest hints show the active bindings.
- Prevented controller actions from also triggering native pickup, use, tab, submit, or close commands. Existing favorite controls now use the selected gamepad cell, competing hotkeys and scrolling pause during rule editing, and cloned action buttons no longer inherit Take All shortcuts.
- Made the Configuration Manager restock editor fit the available width with compact item, mode, quantity, and remove controls. Narrow views wrap without forcing horizontal scrolling, and long item names stay inside their fields.
- Made the controller hotkey editor adapt its preset columns and wrap binding/status text. Current bindings use readable text instead of unsupported sprite markup.

## 1.5.6

- Remembered favorite-slot item types per character in `ClientState.yml`. IncludeEmpty restock restores items to their remembered empty slots instead of assigning them by chest order, including multiple remembered slots of the same item. Occupied slots and slots remembered for other items are never replaced. Replacing an item updates its association; removing favorite protection clears it.
- Replaced the Refill empty checkbox with three modes: Off preserves the target quantity without restocking, Existing tops up remaining favorite stacks, and IncludeEmpty also restores empty favorite slots. New entries default to Existing. Quantity editing now clamps to `1..current max stack` and does not change the selected mode.
- Added compact yellow mode icons: a dash for Off, circular arrows for Existing, and the same arrows with a central box for IncludeEmpty. Both the panel and F1 editor support the modes, and visible panel tooltips update immediately when a mode changes.
- **Configuration change:** rules now require a positive quantity and explicit mode, for example `Wood: 30 | IncludeEmpty`. Old numeric-only rules, zero targets, and `| refill` are ignored without migration. Re-register old rules or edit their config text. Without a valid rule, existing favorite stacks refill to the normal maximum, so an old zero rule no longer disables restocking.
- Favorite memory records only items observed in eligible slots; it cannot identify items consumed before they were observed. Unassigned empty favorite fallback, current stack compatibility, chest access/ownership checks, and Restock Leave One Item remain in effect.

## 1.5.5

- Added a per-item Refill empty checkbox to Restock targets, unchecked by default. When enabled, Alt+E can refill one eligible empty favorite slot up to the target quantity after that item's favorite stack has been completely consumed. Existing favorite stacks keep their positions and prevent additional stacks from being created.
- Condensed Restock targets into single-line rows with a checkbox immediately left of the quantity field. Checkbox hover explanations are separate from item-name tooltips, long names use ellipsis, and changes save immediately. The F1 rule editor also supports the option.
- Saved the option with each client-side target rule, for example `Wood: 30 | refill`. A quantity of 0 still disables restocking. Current maximum-stack limits, item compatibility, eligible-slot restrictions, chest access/ownership checks, and Restock Leave One Item continue to apply.

## 1.5.4

- Updated the inventory stack-placement Harmony target for Valheim 1.0.15, which restored the three-argument `Inventory.FindFreeStackItem` signature. This prevents InventorySlots from aborting during startup with an undefined target-method error.
- Preserved locked-cell placement and source-aware stack identity/metadata checks. When the game performs a source-less lookup, InventorySlots now follows Valheim 1.0.15 instead of inventing the removed cheat-origin argument.
- Kept InventoryActions unchanged because it does not patch or call the affected method and its Valheim 1.0.15 compatibility scan reports no unresolved targets or references.

## 1.5.3

- Updated for Valheim 1.0.14's parameterless gamepad-stick API, restoring controller scrolling in long item-detail and tooltip views without changing the selected scroll source or direction.
- Updated the inventory stack-placement patch for Valheim 1.0.14's new cheat-origin argument. Automatic placement, quick stack, restock, take-all, sorting, favorite filling, and related recovery paths now keep normal and cheat-marked stacks separate while still merging compatible stacks with matching origins.
- Kept existing favorite positions, custom metadata handling, locked-cell placement, container authorization, ownership leases, saved data, settings, and network contracts unchanged.

## 1.5.2

- Deferred custom equipment visual restoration until Valheim's material manager has finished initializing. This prevents restored equipment from registering renderers against an uninitialized material block during startup, which could leave `MaterialMan.Update()` throwing repeatedly. Inventory restoration, saved slots, and network behavior are unchanged.
- In crafting List view, moved Jewelcrafting Socket warnings and Recycle N Reclaim status/blocking messages into the scrollable item-details pane. Grid view keeps the existing bottom messages, while costs, returned-item icons, and action buttons remain below in both views.
- Moved the Grid/List toggle immediately to the left of the search field so it follows the search layout and optional crafting-tab offsets.

## 1.5.1

- Moved the Grid/List view button to the left of the G/T sorting buttons, keeping the same button height and spacing.
- List is now the default crafting view when no view preference has been saved. Existing saved Grid/List selections are preserved, and the button still switches views live.

## 1.5.0

- Added live Grid/List switching for Craft, Upgrade, Jewelcrafting's Socket tab, and Recycle N Reclaim's Reclaim tab. The new button sits to the right of the G/T sorting buttons. Grid remains the default; the last choice is saved locally, with no separate entry in the F1 settings menu.
- List view shows recipe names on the left and selected-item details on the right. Long descriptions support mouse-wheel scrolling and dragging, and socketed Jewelcrafting gems appear as compact icons below the item name. Slim scrollbars and balanced spacing leave more room for item descriptions.
- Switching views preserves the shared search, filters, favorites, selected recipe/style, crafting quantity, and queue. Scrolling the list leaves the selected item unchanged. List view suppresses the automatic recipe hover popup while still allowing the pin key to pin a hovered recipe without selecting it.
- Kept Socket costs and risk warnings, Reclaim return materials and blocking reasons, and other mods' independent crafting screens in their existing controls and layouts. Added English/Korean view labels and automated checks for supported tabs, list scrolling, and selection preservation.

## 1.4.17

- Player inventory Sort now fills existing favorite stacks from compatible non-favorite stacks in the sortable inventory area before merging and sorting the remaining ordinary stacks. Favorites are filled from top to bottom, left to right, up to the current maximum stack size.
- Favorite stacks stay in their original slots and never donate to or merge with each other. This behavior is always enabled; restock limits do not apply. Items moved into favorite slots gain the existing favorite quick-stack protection. Container sorting, quick stack, and restock rules are unchanged.

## 1.4.16

- Added independent Auto slide-out behavior for the Restock, Auto Pickup Exclude, and Trash buttons. Each button now shows only its bottom edge until hovered, stays open with its own editor, follows the inventory closing animation, and no longer expands merely because an item is being dragged.
- Grouped the related client settings under `3 - Inventory Buttons`. Each button now supports `Off`, `Auto`, and `On`, defaults to `Auto`, and enabled buttons fill empty positions from the right. The existing synchronized `Enable Inventory Trash Panel` setting still controls whether trash is permitted. No legacy setting migration is included.
- Fixed EpicLoot Enchant and Rune result dialogs, as well as Augment choices, inheriting hidden vanilla crafting elements and showing blank content. Their cloned name, description, icon, rarity background, and description scrollbar are restored without changing EpicLoot item processing.
- Changed `Auto Favorite Hotbar Switch Row` to default to Off. Existing config files keep their explicitly saved value.

## 1.4.15

- Fixed the built-in multi-user chest feature denying remote Clan, Guild, and administrator access granted by STUWard. InventorySlots now delegates managed-ward container authorization to STUWard while retaining its own requester, ownership, lease, distance, and inventory-transfer safeguards.
- Added a soft compatibility declaration for STUWard. Missing or older STUWard versions continue to use the existing direct ward-permission behavior, and the standalone MultiUserChest mod remains in control when installed.
- STUWard 1.3.14 or later is required for group and administrator grants to pass through this integration. Servers and clients using the built-in multi-user chest feature should update both mods together.

## 1.4.14

- Added the client-only `Restock Leave One Item` option, enabled by default. Favorite restock (Alt+E by default) leaves one item per kind in each source chest, counting all stacks with the same internal item name together, so the chest remains a quick-stack destination.
- Turning the option Off allows restock to take the last item. In-game setting changes apply to subsequent transfers immediately. `Take stacks`, `Take All`, and manual moves retain their existing behavior.
- Each client controls its own restock setting; another player or mod may still remove the last item. Existing ownership, access, and stack-compatibility checks are unchanged.

## 1.4.13

- Fixed missing slots and items when a 4x4 container is the first chest opened or previewed, including custom container sizes configured by other mods. The original game now creates the missing UI cells without changing container capacity or item data.
- Fixed container previews incorrectly blocking hover restock (Alt+E by default) and pending nearby-container ownership handoffs while the inventory is closed.
- Clarified that setting Enable Progressive Rows to Off immediately unlocks all extra rows set by Maximum Extra Rows (three by default), without item discovery. Haldor's purchased rows remain independent.

## 1.4.12

- Fixed container previews that could leave the player inventory visible alongside the hovered container. Shared UI ancestors now retain only the branch leading to the read-only preview.
- Moved Restock and Auto Pickup Exclude controls into the player-grid render hierarchy used by Trash, so container panels and native dialogs remain above all three controls. External toolbar listeners and objects are also released with the inventory UI lifecycle.
- Changed the Restock limit editor to keep an in-progress numeric buffer and clamp it to `0..max stack` when editing ends. For example, an item with a maximum stack of 30 now saves both `40` and `230` as `30` instead of restoring `4` or `23`.
- Removed the redundant automatic-save status and empty-hand Trash hover tooltip, added a localized title to the delete confirmation, and shortened the quick guide's Restock configuration section.

## 1.4.11

- Restored the configurable built-in multi-user chest feature for standard player-built chests. Multiple players may keep a chest open for viewing, while drag/drop, stack/restock, take-all, sorting, and nearby-container actions wait for an approved ownership handoff and fresh inventory state before changing items. Stale selections, denied or timed-out requests, ownership/token changes, and duplicate responses fail without moving items.
- Added client-side Restock and Auto Pickup Exclude controls below the player inventory. Dropping an item registers its rule without moving it; restock quantities and removals save immediately, and excluded items remain available through manual pickup.
- Kept the rule buttons aligned with the last visible regular inventory row, including native purchased rows. Either button can be hidden independently, and Restock shifts into the adjacent position when Auto Pickup Exclude is hidden.
- Updated rule panels to use Valheim's Craft button and inventory-slot visuals, reduced their width, kept them below native dialogs, and fixed missing LiberationSans font warnings by assigning an existing game font before activating generated text.
- Retained the standalone MultiUserChest compatibility boundary: when that mod is active it controls shared opening, and InventorySlots does not start non-owner area transfers through its own protocol.

## 1.4.10

- Fixed the mouse cursor remaining captured after a built-in multi-user container opened while the Use key was held. The remote-container update path now releases Valheim's stack-wait state together with the hold state, matching the vanilla container lifecycle.
- Preserved the existing multi-user access, ownership, request-ordering, and item-transfer safeguards; this change only restores normal mouse input after opening the container.

## 1.4.9

- Fixed special upgrader Idol resources appearing in ordinary crafting requirements. The compact requirement strip and pinned/hover tooltip rows now follow Valheim's `m_upgraderResource` and current-station policy, while special upgrader stations continue to show their applicable Idol costs.
- Kept crafting availability, resource consumption, search, and tier sorting behavior unchanged; Valheim remains authoritative for validating and consuming the active station's resources.

## 1.4.8

- Fixed built-in multi-user containers failing to open and repeatedly logging an unknown RPC warning. The intercepted request now replies through Valheim's registered `RPC_OpenResponse` method while retaining the existing access, distance, ownership, and duplicate-processing guards.
- Fixed Wide Pockets and Deep Pockets purchases expanding and shifting the entire player inventory panel. Native purchased rows still increase storage independently, while InventorySlots continues to size only its visible grid and background viewport.

## 1.4.7

- Updated InventorySlots for Valheim 1.0.7. Valheim's purchased Wide Pockets and Deep Pockets rows now extend the inventory independently from InventorySlots' three progression rows, preserving the native unlock state, capacity changes, overflow handling, death recovery, and UI sizing.
- Limited InventorySlots progression to Hard Antler, Swamp Key, and Wishbone. Dragon Tear and Yagluth Drop no longer add mod-owned rows because the two new vanilla pocket upgrades own the later expansion stages.
- Updated changed game API and UI boundaries for inventory resizing, grid elements and input, split dialogs, container revisions, item serialization, and equipment visuals. Custom equipment now tracks item quality, and multi-user transfers preserve Valheim's cheated-item marker without weakening ownership, revision, rollback, or duplicate-request checks.
- Updated the bundled ServerSync compatibility build for Valheim 1.0.7 while retaining configuration/version contracts and additional login-packet ordering protection.
- Expanded the default `ResourceMap.yml` from 132 to 210 entries. Deep North sorting now covers verified materials, crops, trophies, molds, and conversion-only outputs, while Writhan resources remain Swamp, Hook remains Mistlands, and the lava blob trophy remains Ashlands. Existing generated maps are preserved and require a manual merge to receive the additions.
- Updated the project and compatibility checks to build against the current original game assemblies, corrected the BepInEx package dependency to 5.4.2350, and added original client/server contract and Harmony resize-patch verification.

## 1.4.6

- Increased the crafting queue limit to 999. The quantity field accepts three digits and adjusts its text size to fit, while each queued craft retains the existing material, inventory-space, and crafting-station checks.
- Highlighted the upgraded values in yellow in both pinned and hover upgrade-comparison tooltips.
- Fixed the Quick Slot HUD remaining visible when vanilla HUD visibility is disabled, including Ctrl+F3. Hidden HUD positions no longer overwrite the saved Quick Slot HUD anchor.
- Replaced generated mouse-wheel graphics with Valheim's native wheel icon. Improved the inventory side hint, Alt+wheel hint, quantity-field icon, and shared crafting/upgrade/socket button alignment.
- Simplified crafting wheel handling and tooltip scroll state, and reduced temporary allocations in pending container-operation cleanup and UI projection while preserving transfer validation and compatibility behavior.

## 1.4.5

- Disabled InventorySlots' extra-slot backup save and restore in multiplayer with ServerManager, matching the existing ServerCharacters policy. This prevents stale backup data from restoring items after a newer server inventory snapshot. Single-player recovery is unchanged.

## 1.4.4

- Improved the feature guide with a darker size-to-content background and screen-aware placement for better readability across languages and resolutions.
- Added a collapse control whose state persists in client UI state. Its guarded toggle remains clickable while the inventory is open without intercepting item drags or modal dialogs.
- Reworked the hotbar switch hint into a stable single-line arrow and localized key label positioned after the actual eighth hotbar slot. Duplicate HUD objects and redundant per-frame text layout are removed, preventing overlap, flicker, and missing text after HUD recreation.

## 1.4.3

- Expanded the default `ResourceMap.yml` with 22 additional vanilla resources, keys, crops, mushrooms, and trophies from Black Forest through Ashlands. `SerpentMeat` remains in the Ocean tier, and redundant later entries for `Resin` and `BoneFragments` were removed without changing their effective tiers. Existing generated resource maps are not overwritten and must be merged manually or regenerated to receive the additions.

## 1.4.2

- Added a localized feature guide beside the hotbar with live key bindings, highlighted controls and configuration paths, and a client-only `Show Feature Guide` toggle.
- Changed food classification so any food with positive eitr is Eitr Food; otherwise health greater than stamina is Health Food, while equal or greater stamina is Stamina Food. Items without positive food stats remain unclassified.
- Fixed the Quick Slot panel position so unlocking or showing the Equipment Slot panel no longer moves it. Invalid saved panel coordinates are normalized, and client-state files are replaced atomically.
- Refreshed visible pinned inventory and crafting tooltips and Quick Slot HUD tooltip text on a bounded cadence, keeping time-varying FineDining and other item state current without resetting tooltip scroll positions.
- Fixed full-inventory upgrades of equipped Equipment Slot items. Only the exact slot vacated by the matching upgrade may be reused, the replacement and equipped state are committed transactionally, and failures restore the original before resources can be consumed. The safety boundary is ordered around Jewelcrafting, Recycle_N_Reclaim, and FineDining crafting hooks.
- Hardened full-inventory and special-slot mutations with protected swaps, exact-reference ownership checks, safe equipped-item world drops, bounded Take All amounts, duplicate custom-equipment cleanup, recovery for removed or reordered tail slots, and fail-closed invalid slot coordinates.
- Hardened built-in multi-user chest transfers with shared authoritative mutation validation, support for moving only whole intentional over-stacks, and causally tracked world-drop and shutdown recovery so uncertain delivery cannot create both an inventory fallback and a live drop.
- Extended stack-metadata policy registration with an optional symmetric, fail-closed compatibility predicate. Removed the built-in BeingSpoiled clock fallback and the public `BeingSpoiledExpiryWorldTicksKey` constant; integrations must now register their own authoritative merge and compatibility policy.

## 1.4.1

- Updated Expandable inventory rows to reveal newly unlocked progressive rows once when the local player first discovers a configured unlock item. The added space becomes immediately visible, while character loading and later rediscovery leave the locally remembered row count unchanged.

## 1.4.0

- Added EpicLoot 0.13 public-API compatibility. Items in InventorySlots quick slots are excluded from EpicLoot's Sacrifice tab, custom quick-slot HUD cells show and clear EpicLoot rarity backgrounds, and custom-equipment changes refresh EpicLoot effects and worn visuals through its supported cache endpoint. EpicLoot remains optional, with the existing compatibility paths retained for older versions.
- Updated Quick Stack, Restock, Take All, and related container actions to recognize EpicLoot ShardStones and magic crafting materials through the public API. Effect-bearing Runestones remain excluded from automatic stacking.
- Hardened Sort so it combines only stacks whose metadata InventorySlots governs and has confirmed compatible. Items with unregistered third-party custom data are still repositioned but remain separate, preventing per-item effects or other metadata from being collapsed.
- Fixed the Restock Target Limits editor so negative amounts retain their runtime meaning and normalize to `0` instead of being rewritten as positive values; runtime parsing and editor normalization now share the same entry rules.

## 1.3.9

- Fixed Jewelcrafting socket limits becoming stale while the Socket tab remained open. Socket recipes now adopt the rebuilt state after each attempt and revalidate the exact recipe and item both when crafting starts and immediately before completion, preventing table-level and maximum-socket limits from being bypassed.
- Hardened keep-on-death and tombstone restoration so preparation failures roll back removed items, escrow is released only after exact inventory ownership is confirmed, and a final non-overwriting path preserves items that normal restoration could not return.
- Hardened direct Quick Stack and Store All transfers with ownership-safe positional moves, mutation-time equipped-item checks, and trusted custom stack-metadata handling, removing the temporary shared-item-reference path that could risk duplication or loss.
- Hardened built-in multi-user chest requests against transient RPC failures by publishing pending state before uncertain sends, restoring pre-publication escrow exactly once, and retaining the same request and escrow for safe receipt polling and retries.
- Prevented quest items from being trashed, including a final policy check when the confirmation is accepted.
- Removed unused crafting, inventory UI, tooltip-cache, classification, and layout paths while preserving existing behavior and compatibility boundaries.

## 1.3.8

- Shared hover-hold Area Quick Stack and Area Take Stacks success effects with currently loaded nearby players: VFX appears at up to 10 changed containers and the SFX plays once at the interacted container.
- Kept the shared effects transient and local on each receiving client, with distance/configuration checks, bounded rendering, and five-second cleanup. The RPC is not persisted or retried, so players entering the area later do not replay completed actions.

## 1.3.7

- Fixed long crafting, upgrade, and socket-tab hover tooltips so their scrollbar stays inside the panel and the first wheel input scrolls immediately.
- Prevented an overflowing hover tooltip and its underlying crafting tab from scrolling together, while preserving existing pinned-tooltip input behavior.

## 1.3.6

- Fixed inventory, container, and crafting-result fork icons so they appear only for actual `Consumable` items with direct health, stamina, or eitr food stats. Raw ingredients can still use `m_appendToolTip` for food grouping without being shown as edible.
- Removed the obsolete standalone fork-icon subproject; direct-consumable fork coloring remains built into InventorySlots.
- Updated BeingSpoiled stack merging for its signed clock format: positive values are running world deadlines and negative values are frozen remaining durations. Mixed states now compare effective remaining time on the shared ZNet clock and preserve the destination state.
- Ensured an already-expired running BeingSpoiled clock cannot be rescued by merging into a Mountain-frozen stack; the result remains immediately due for spoilage.
- Added a load-order-safe BeingSpoiled policy handoff. Its authoritative merge callback can replace InventorySlots' fallback once, while malformed clocks and mixed states without an available world clock remain conservatively unmerged.

## 1.3.5

- Added mergeable stack-metadata support for BeingSpoiled. Food stacks with different `sighsorry.BeingSpoiled.ExpiryWorldTicks` values can merge while the combined stack keeps the earlier expiry.
- Applied the same metadata rule to automatic and positional adds, sorting, container actions, and owner-authoritative multi-user container transfers without weakening exact checks for unrelated custom item data.

## 1.3.4

- Added formal CircletExtended compatibility that synchronizes its native circlet state across equip, restore, unequip, death, and configuration changes while avoiding recursive custom visual attachment and duplicate weight or durability handling.
- Added a conditional HipLantern equipment slot. It is available when HipLantern is installed with `Use utility slot = false`; HipLantern remains the single owner of its visual, weight, fuel drain, heat multiplier, and recharge behavior. Utility-slot mode continues to use HipLantern's native vanilla utility path.
- Added the HipLantern slot to the default `BepInEx/config/InventorySlots/InventorySlots.yml`. Existing generated files are not overwritten. To add it manually, insert the following entry at the desired position under `Slots:`. The `name` value may be changed; keep the `id` and `HipLantern` prefab value unchanged.

```yaml
  - id: hiplantern.lantern
    name: Hip Lantern
    items:
      - HipLantern
```

## 1.3.3

- Fixed Area Quick Stack and Area Take Stacks success VFX being created as networked objects, which could replay a completed action's sound to players entering the area later. The effects are now local-only and cleaned up after playback.

## 1.3.2

- Extended the built-in multi-user chest support to Area Quick Stack and Area Take Stacks when another player owns the loaded zone or target container. Remote targets run as sequential owner-authoritative item transactions while retaining access, eligibility, and distance checks.
- Hardened pending remote transfers so durable owner receipts can still resolve an operation after its container object closes, unloads, or changes owner, reducing ambiguous retries during area batches.
- Fixed CurrencyPocket compatibility so the weight panel uses its overlap-aware layout with InventorySlots even when Jewelcrafting is not installed, without adding a second offset when Jewelcrafting is present.

## 1.3.1

- Fixed cold-start character loads moving items out of occupied progressive quick-slot and inventory rows before prefab-to-item-name lookup data is ready.
- Normal loads now preserve occupied progression rows without authorizing reset reconciliation; explicit progression resets and genuinely locked-row recovery still run after lookup data becomes available.

## 1.3.0

- Added a Jötunn-free built-in multi-user chest implementation, enabled by default for standard player-built chests. It supports Ctrl-click, drag and split transfers, stack placement, whole-stack exchanges, remote consume and world drop, Take All, and Place Stacks through owner-authoritative transactions.
- Preserved exact item state, including Jewelcrafting socket custom data, while validating pre-mutation stack state and projecting pending remote changes in the container UI.
- Hardened remote transfers with immutable requests, bounded payloads, retries, duplicate prevention, acknowledgement receipts, escrow recovery, and conservative handling of owner changes or ambiguous results. Take All and Place Stacks run as sequential item transactions and stop on the first unresolved conflict.
- Made the external MultiUserChest mod take precedence automatically, and limited the built-in implementation to eligible player-built chests while excluding tombstones, carts, ships, and unsupported container types.
- Changed automatic new-stack placement so items matching `InventorySlots/InventorySlots.yml` `QuickSlots` rules prefer the hotbar, while other items continue to prefer regular rows. Existing partial-stack filling and explicit drag destinations are unchanged.
- Moved InventorySlots YAML files into `BepInEx/config/InventorySlots/`: server-authoritative slot/group rules live in `InventorySlots.yml`, the server-authoritative resource tiers live in `ResourceMap.yml`, and local auto-managed UI state lives in `ClientState.yml`.
- Simplified `ResourceMap.yml` to an ordered biome-to-material mapping. Biomes are assigned tiers from top to bottom, and when a material appears more than once its first occurrence wins.
- **Breaking config change:** root-level `InventorySlots.yml`, root-level `InventorySlots.Client.yml`, and inline `resourceMap` data are not read or migrated. Existing legacy files are left untouched; reapply custom settings manually to the new files. Update the server and all clients together before reconnecting.

## 1.2.7

- Fixed character progression resets, including vanilla reset commands and AdminQoL Unlearn All, so progressive quick-slot rows are recalculated from the remaining known items.
- Safely moves items out of newly locked quick-slot rows from the highest row downward, preserves occupied rows when regular inventory space is insufficient, and retries automatically after space becomes available.
- Prevented suppressed equipment restoration from auto-adopting built-in slot grid candidates, and improved recovery of equipment left in hidden or locked rows after death or migration from another inventory mod.
- Reduced Jewelcrafting equipment-chest tooltip overhead by reusing item signatures and bounding retries for tooltips whose socket rows are not produced.

## 1.2.6

- Added acknowledged, owner-validated remote container sort requests with stale-response and timeout handling; older peers are rejected before incompatible RPC contracts can diverge.
- Prevented sorting, Take All, and restocking from treating different world-level item stacks as interchangeable, and made tombstone fit checks honor compatible partial stacks and configured inventory limits before pickup.
- Hardened YAML reloads and station conversion-token refreshes so invalid slot entries keep the last stable configuration and transient collection failures can retry.
- Reduced crafting-panel work by reusing prepared tab state, removing duplicate Recycle N Reclaim API calls, and including adapter state in tooltip caches.
- Removed dead UI/cache state and proxy layers, simplified valid YAML matching, co-located feature state with its owners, and reused the shared ServerSync assembly for InventoryActions builds.
- Made Release builds synchronize manifest versions and create versioned packages automatically, with `BuildPackage=false` available for compile-only builds and `DeployToGame=true` still required for game-folder deployment.

## 1.2.4

- Changed cooking-recipe ingredient detection into a fallback classification so fermenter outputs, potions, mead bases, tools, equipment, and explicitly grouped items keep their primary category. This allows items such as ValheimCuisine's `VC_VineberryAle` to use the default mead quick-slot rule even when they are also ingredients in food recipes.

## 1.2.3

- Replaced `Quick Slot Count` with `Quick Slot Rows`, using 0-3 rows of three slots each, and removed the nine redundant quick-slot hotkey display-text options.
- Reorganized Configuration Manager sections and option ordering, moved Restock directly after Progressive Slots, hid crafting grid size and crafting sort mode while retaining their in-game controls and saved values, and limited Container Preview Close Delay to 1 second.
- Simplified container action success effects to one On/Off option. Area quick stack/restock now shows VFX at up to 10 changed containers and plays its SFX once at the interacted container, with the hold duration fixed at 0.5 seconds.

## 1.2.2

- Added server-authoritative `InventoryLimits` rules for exact prefab/internal names, built-in groups, and custom YAML groups. Limits count total item units across regular rows, the hotbar, quick slots, and equipment slots.
- Blocked pickups, inventory transfers, and crafting before they exceed a configured limit, with a localized center message showing the item and maximum. Crafting stops before consuming materials, and active crafting queues stop when they reach a limit.
- Preserved existing excess items during character loading or after lowering a limit, while allowing movement within the same player inventory and blocking further additions until the count is below the limit.
- Changed automatic item placement to fill unlocked regular inventory rows from row 2 onward before using the hotbar row.

```yaml
# Maximum total item units the player can carry across regular rows, hotbar,
# quick slots, and equipment slots. Keys can be exact prefab/internal names,
# built-in groups, or custom groups above. A limit of 0 blocks new additions.
# Existing excess items are preserved when loading or lowering a limit.
InventoryLimits:
  FishingRod: 1
  tankards: 3
  FLG_TamingOrb: 3
```

## 1.2.1

- Moved crafting recipe food fork indicators closer to the right edge so their visible top and right margins are better aligned across recipe grid sizes.

## 1.2.0

- Corrected food fork colors in player and container inventories so modded foods follow their highest health, stamina, or eitr value using the same classification as InventorySlots food groups.
- Added matching colored food fork indicators to crafting recipe result icons, while keeping zero-stat consumables and veiled recipes hidden.

## 1.1.9

- Added a client-side read-only container preview that shows accessible container contents while looking at them without opening or claiming the container.
- Added a configurable Container Preview Close Delay from 0 to 2 seconds; setting it to 0 disables the preview, while enabled values keep the last valid grid visible briefly after looking away.
- Blocked take-all, stack, right-click, and drag interactions while the preview owns the container UI, and safely restores the regular inventory when opening or closing it.
- Added grid validation and automatically disables the integrated preview when standalone ContentsWithin is installed to prevent duplicate GUI ownership.

## 1.1.8

- Reduced runtime and maintenance complexity by consolidating inventory definition/layout, item classification/sorting, crafting UI refresh/tooltip, and compatibility state into their owning modules, removing redundant controller and proxy layers without intended feature changes.
- Reduced InventorySlots/InventoryActions drift risk with synchronized action-cell, container transfer, and restock-policy copies plus parity tests.
- Fixed container action success sound volume scaling to use Valheim's ZSFX modifier directly, so the configured volume is applied once instead of being multiplied across reflected audio fields.
- Removed obsolete fallback, debug, and duplicated UI update paths and simplified project source discovery.

## 1.1.7

- Fixed EpicLoot and Jewelcrafting equipment effects not reliably refreshing after keep-on-death restores items kept in InventorySlots equipment slots.
- Improved keep-on-death slot restoration so built-in and custom equipment slots restore their equipped state through the same path.
- Moved Tankard, Tankard_dvergr, and TankardAnniversary out of the hard-coded tool override and into the default YAML tankards group so players can customize the grouping more flexibly.

## 1.1.6

- Improved AdventureBackpacks custom equipment slot visuals by applying AdventureBackpacks' own bone reordering after backpack visuals are attached, fixing Iron/Silver backpack visuals that could appear offset like they were held in the left hand.
- Removed the temporary shoulder-slot visual swap used for AdventureBackpacks and now keeps backpack visuals on the InventorySlots custom visual path.
- Fixed custom equipment death-drop preparation so equipment-slot items are handled before tombstone contents are created.

## 1.1.5

- Kept the center-screen result counts for container quick stack and container restock actions.
- Removed the other action success/result messages, including take all, place all, sort, and trash, while keeping failure and warning messages.
- Restored only the quick stack/restock result localization tokens and removed unused result tokens for the quieter actions.

## 1.1.4

- Reduced inventory state audit, slot projection, and custom equipment visual refresh overhead, especially around equipment changes and auto-equip flows.
- Improved dedicated slot routing and inventory placement cache paths to reduce repeated scans during item movement and pickup handling.
- Removed debug/performance logging from hot InventorySlots and compatibility paths so disabled diagnostics no longer spend time building log messages.

## 1.1.3

- Added a client option to logarithmically scale player health, food, stamina, eitr, and adrenaline bar lengths so high stats take less screen space.
- Fixed quick slot HUD anchoring after game start and improved equipment/quick slot panel dragging so panels track the cursor more accurately with less layout churn.
- Improved Jewelcrafting compatibility for socketed ring and necklace tooltips, socket container interaction from InventorySlots equipment slots, utility gem equip blocking, and first-hover socket row layout stability.
- Limited trash deletion to regular inventory cells and clarified the related message.
- Reduced several low-risk duplicate refresh paths and added policy tests to reduce InventoryActions drift.

## 1.1.2

- Fixed a frame drop issue when auto-pickup items were nearby while the inventory was full.
- Added Jewelcrafting compatibility for the Wisplight Gem and Wishbone Gem server options so the default Demister and Wishbone custom equipment slots are disabled while those gem options are On, and restored when they are Off.

## 1.1.1

- Added Circlet, Wishbone, and Demister as enabled default custom equipment slots in InventorySlots.yml.
- Equipment/custom equipment slots now stay hidden until the player has discovered, carries, or has equipped a compatible item.
- Allowed mouse-wheel recipe page changes while hovering the crafting recipe scrollbar area.
- Minor refactoring and optimizations.

## 1.1.0

- Added a Crafting Hover Tooltip mode option with Full, TitleOnly, and Off modes.
- Fixed crafting recipe tooltip pinning so the selected recipe cell can still be pinned while hovered, without changing recipe selection when using the pinned tooltip hotkey.
- Fixed crafting recipe hover tooltips after mouse-wheel page or grid zoom changes so the item under the cursor updates without requiring another hover.
- Allowed mouse-wheel recipe page changes while hovering the crafting recipe scrollbar.
- Stabilized the crafting recipe grid zoom hint layout and tightened the Alt+ mouse-wheel icon spacing.

## 1.0.9

- Improved crafting and inventory classification stability for recipe items whose prefab identity is not populated yet, including Tankard-style tool grouping and YAML prefab aliases.
- Reduced crafting UI refresh/stamp complexity and consolidated more runtime state behind focused controllers.
- Fixed Configuration Manager ordering for client UI options.

## 1.0.8

- Added a client-only Quick Slot HUD Follows Panel option so players can lock the quick slot HUD to its last saved position and move the QuickSlot panel separately.
- Saved quick slot HUD position and cell size in the client state.
- Updated keyboard hint and HUD key labels to display mouse buttons using Valheim's one-based mouse button numbering.
- Set the pinned, crafting hover, and inventory/container tooltip background alpha defaults to 0.9.

## 1.0.7

- Cleaned up more config options.
- Refactoring and optimizations.

## 1.0.6

- Updated crafting group UI: Equipment now uses the leather helmet icon, and crafting hover tooltips can be toggled on the client.
- Reworked food grouping: feast materials are grouped as feast, balancedfood was removed, and tied food stats now resolve by health, then stamina, then eitr.
- Classified Tankard, Tankard_dvergr, and TankardAnniversary directly as tool items.
- Improved quick slot key labels with compact auto text and optional per-slot display overrides.
- Improved container hover actions with movement-friendly quick stack/restock handling and configurable hover hold duration.
- Added protections for hidden inventory rows, full-inventory pickup checks, and hotbar-switch rows during inventory sorting.

## 1.0.5

- Minor cleanup and optimizations.
- Added compatibility for VeiledRecipes.

## 1.0.4

- Restock limit config now accepts localized in-game item names.
- Fixed checking fermenter and cooking station input/output too often, which caused frame drops while the inventory was open and ValheimCuisine was installed.
- Reinforced compatibility for other mods.
- Minor optimization and refactoring.

## 1.0.3

- Added a server-synced Trash panel to the inventory.
- Fixed quick slot rows 2 and 3 moving their items to the inventory when the player logged in.
- Allowed stackable Jewelcrafting and EpicLoot items to use quick stack and restock container actions.

## 1.0.2

- Fixed keep-on-death items in quick slot rows 2 and 3 moving to the inventory on player death.
- Added more compatibility patches for Jewelcrafting and EpicLoot.
- Added compatibility for MyLittleUI, CurrencyPocket, and RecycleNReclaim.
- Fixed errors related to `fx_hildrichest` volume.
- Fixed quick slot hotkeys being recognized while chat was open.

## 1.0.1

- Added WackyItemRequiresSkill requirements to crafting station tooltips.
- Fixed items in rows 5 through 9 being removed on login.
- Fixed the inventory while scrolling over a container.
- Fixed grouping not working correctly for some modded items.
- Added compatibility for the Jewelcrafting table and Homestead circlet configuration.
- Added potion and mead groups to the Consumable group in InventorySlots.yml and removed balancedfood.

## 1.0.0

- Initial release.
