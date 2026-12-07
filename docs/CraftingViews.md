# Crafting Grid/List views

Implemented on main after `83ba1cf` (2026-09-16), included in InventorySlots 1.5.0. Game support and InventoryActions are unchanged.

## User behavior

### Codex

Open **Codex** next to Crafting. Use Alt + wheel over the catalog or a detail page to resize the grid from 4×4 to 8×8. Codex starts at 8×8 and remembers one size for both pages. Crafting and Appearance each remember their own size. The tabs below the grid open all entries, items, building pieces, creatures or world objects. On a detail page, the left rail lists only categories that match an output of the current route. Select a category to filter by its outputs. Select it again to clear the filter. Favorites shows routes with a favorite output. A matching drop table keeps all its visible rewards and their original odds. Back and Forward restore the route, category and scroll position. Use the sort button above All or Items to cycle through Group, Tier and Mod. Pieces, Creatures and World always group by mod. Detail routes have their own Group/Tier choice. Search accepts localized names, English names and prefab IDs.

**Building pieces** lists structures players can place with a registered construction tool, including modded tools and active seasonal pieces. Field facilities, ruins and other structures outside these menus appear under **World**. Placeable food stays under **Items**, with a build route to its tool.

Each crafting or processing station has one icon. Select it to see recipes that produce the selected item, followed immediately by recipes that use it at that station. For example, Bronze's Forge icon shows how to make bronze and what you can forge with it. The current Group/Tier order applies within each set of recipes. Recipes crafted by hand share the hands icon. The prefab's own icon opens other acquisition routes such as drops or purchases.

If a crafting station uses the selected item as an ingredient, **All crafting** sits immediately before the first crafting station. An acquisition route such as Gold's smelter can appear first. Open **Iron → All crafting → Melee** to see every station recipe that uses iron to make or upgrade a melee item. Open an upgrade arrow to see the matching quality levels for that recipe.

Selecting a prefab with no visible acquisition or use keeps the catalog open and shows its name, ID, and source above the grid. A prefab with a visible use opens its detail page even when it has no acquisition route.

Construction recipes appear under the tool that places the piece. On the Forge page, Hammer opens with the Forge's construction recipe, followed by other hammer builds that require it. The Forge icon opens recipes made there. On a world prefab's page, its acquisition and its mining or destruction drops have separate filters. If only a drop route is available, it opens directly. The route icons fill the lower row first, then the upper row. With more than 16 icons, a thin bar appears on the right. Scroll up over the icons to see the next row or down to return. The direct acquisition icon scrolls with the first row.

In a construction route, the placement tool and its required station share one cell. Select the small station icon at the lower right of the tool to open that station. Craft and upgrade routes show the required level as a number at the lower right of the station icon. The hands icon marks recipes crafted without a station. Merchant routes show the price, trader and purchased stack. Select a prefab in the grid to follow it, or hover for its tooltip. Long recipes and drop tables wrap within the grid. The upper-right header lets you copy the name, prefab ID and available source. Back and Forward restore earlier visits. A category tab opens its list, and the Crafting tab returns to crafting. Favorites and the list and detail sort choices are saved per character.

Under **10 - Codex**, **Show Codex Tab** defaults to **On**, including when VNEI is installed. Set it to **Off** to hide the InventorySlots Codex.

The server setting **Force Show Only Known** defaults to `false`. At this setting the Codex shows unlearned recipes on both the output item's page and its ingredients' pages, even when VeiledRecipes masks them in the Crafting tab. When enabled, the catalog, search, prefab lookup and detail routes use the character's discovery data for items, building pieces, creatures and harvests. World objects without a matching discovery record stay hidden. In single-player, as the host, or as a verified server admin, turn on Valheim's `debugmode` to browse undiscovered entries.

The browser keeps one source hint file per profile in `InventorySlots/CodexCache`. It checks the game version and installed plugin identifiers before showing hints, then verifies the source against the current prefab. Opening the cache refreshes valid files at most daily and removes recognized profile files unused for 90 days. A busy writer keeps its file.

The browser reuses item and piece icons, including finished Hammer icons from HarnessPrefabs and matching icons already indexed by VNEI. When multiple building prefabs share a Piece icon, the browser shows that icon until each visible prefab's own thumbnail is ready. The shared icon stays visible if capture fails. This also applies to world objects such as loot chests with a Piece component. The browser stores its own 128×128 previews under `InventorySlots/CachedIcons/r4` in Valheim's local save directory. Profiles can share previews with matching source and visual metadata. First use removes recognized previews unused for 90 days in r2 through r4. If a texture replacement keeps the same metadata, close the game and remove the generated PNGs to refresh them. Buildings and world objects use the HarnessPrefabs Hammer camera angle and margin. Creatures and items keep their own camera framing.

### Crafting controls

- Two equal-width toggles sit above the search field: Grid/List on the left and Group/Tier sorting on the right, separated by 4 UI units. Their labels show the current modes. Both follow the actual search field's position/width, including compatibility offsets, and retain their existing local preferences. Default view is `List`; default sorting is `TierThenGroup`. The `4 - Crafting` / `Crafting View Mode` and `Crafting Recipe Sort Mode` keys store these preferences but remain hidden from ConfigurationManager/F1.
- Both toggles reuse the native crafting tab's image and hover/pressed transitions. They remain enabled regardless of which native tab is selected, use one click handler each, and do not enter native tab navigation. Tabs using an Animator or no transition fall back to color feedback. The current mode remains a label rather than a persistent selected-tab appearance.
- The crafting header shows the current station level at the lower right of its icon. Hover over the icon for the native level tooltip. The footer and recipe tooltips show the required level at the lower right of the station icon. Tabs with their own layout restore the native header.
- Full Grid hover tooltips include the item's icon beside the title, using the same variant and veiled-item rules as pinned tooltips. TitleOnly retains its compact title without an icon, and Off still hides the hover popup.
- Pinned crafting, inventory/container and received chat tooltips also put the icon beside the item name. The header stays above the independently scrolling body; long names wrap, while share/close buttons keep their own space. Required materials, gems and Jewelcrafting content retain their existing regions. On very narrow shared panels the icon shrinks or hides to keep the title and close button within the panel.
- Closing the inventory clears the search query and returns the filtered window to its start on reopening. Switching Craft/Upgrade/other tabs or Grid/List while the inventory stays open preserves the query. View, sort and group preferences remain unchanged. The closing animation retains the displayed field until the next open to avoid a transient relayout.
- List reuses the filtered/sorted recipe model and click/favorite handlers. It shows 14 rows with names/icons on the left and selected-item details on the right. Long descriptions scroll independently; list scrolling does not select another recipe.
- `4 - Crafting` exposes independent `Crafting Grid Scroll Mode` (default `Row`) and `Crafting List Scroll Mode` (default `Page`) settings. `Row` moves one row per wheel step; `Page` moves the number of currently visible rows (4–8 in Grid, 14 in List), clamping at the end. A final page may overlap the preceding page. Changing either setting applies live without moving the current view. Grid scrolling still selects its first visible recipe; List preserves its selection. Alt + wheel still zooms Grid, and tooltip/detail scrolling takes precedence.
- The List recipe scrollbar is 8 UI units wide; its detail scrollbar is 4. Grid keeps its 16-unit recipe scrollbar. Screen pixel widths depend on UI scaling.
- The recipe list stays 196 UI units wide. Its 8-unit scrollbar has equal 2-unit gaps to the list and detail panel. The detail panel extends to the same right edge and retains its inner text padding.
- When the selected item has Jewelcrafting gems, the detail header shows their icons using the same gem data and icon renderer as Grid. The body moves below the icon row; items without gems reserve no space for it. These compact icons do not open an automatic hover popup.
- The detail viewport receives pointer raycasts so Unity's ScrollRect handles wheel and body dragging. This is enabled only for the List detail pane; passive hover tooltips retain their existing input behavior.
- Craft, Upgrade, Jewelcrafting's Socket tab, Recycle N Reclaim's Reclaim tab and PoV's Salvage tab use the same selected view, scroll settings and live toggle. Foreign crafting panels such as EpicLoot/VNEI retain their existing layouts and scrolling.
- Socket/Reclaim reuse their existing adapters for selection, item descriptions, sorting, action availability and bottom controls. In List, Socket warnings and Reclaim status/blocking messages appear in amber above the item description, within its scrollable viewport. Changes to the message refresh immediately and reset that viewport to the top. Material costs, return-item icons and action buttons remain below; Grid retains the existing bottom messages. Vanilla Upgrade and gem-cutting status placement is unchanged. List row text uses the same availability as its background, including socket affordability and Reclaim impediments. Changing adapter refreshes the selected details even if an item/recipe is reused.
- Search, group filter, recipe favorites, selected recipe/style, count, bottom controls and crafting queue are shared. Switching views does not call the teardown path that clears the queue. Grid size is retained for returning to Grid.
- List suppresses the automatic recipe hover popup; hovering any row and pressing the pin key still pins that recipe without selecting it or changing the right-side details. Hover targets are refreshed after scrolling under a stationary pointer. Style selection moves from the grid cell to the detail header.
- Controller D-pad/left-stick selection follows the displayed, filtered recipe order. List uses Up/Down; Grid uses Left/Right within a row and Up/Down by the current column count. Grid edges do not wrap; moving into a short final row selects its nearest existing cell. Selection reveals the corresponding List window or Grid page. While the crafting group is focused, D-pad input selects recipes instead of also triggering configurable UI scrolling; right-stick scrolling remains available.

## Implementation boundaries

- `CraftingViewCore.cs`: mode eligibility and scroll-window calculations, source-linked into the tests.
- `CraftingControllerNavigation.cs` intercepts only native recipe gamepad navigation while the owned view is active. It maps display positions back to native recipe indices and reuses stored-style selection and page revelation. Original recipe order, item identity and foreign tabs remain unchanged. It reads input at the native call site, without requiring an earlier `ZInput.Update` or resetting held direction buttons; blocked/modal/closing input does not fall through to native recipe order. The original private `SetRecipe(int, bool)` method is called through a cached Harmony delegate, with native centering disabled for the custom view.
- `CraftingListView.cs`: owned view button/detail objects, list-row presentation, localization and independent detail scrolling. Selection and localization changes refresh immediately; unchanged selected details are rechecked at most four times per second. Gem data is cached separately from the transient hover overlay and refreshed on selection, localization or item-data signature changes, using the existing Grid signature. The cache clears on empty selection and is released with the detail UI. Text layout is recalculated only when content/selection/localization/gems change. This is not a measured performance claim.
- Existing grid, scrollbar, hover and pinned-cell mapping use the current view's window start. Both views store the top visible row; the wheel mode only changes its movement distance. Selection reveal retains a visible window where possible, including after Grid zoom. List reveals a selected row after a selection/filter/view change. Scrollbar thumb size represents visible rows as a fraction of total rows; dragging can reach every valid top row regardless of wheel mode.
- Both full and fast updates prepare bottom controls before List details. The adapter clears the per-frame List status first; Socket/Reclaim supply their existing message instead of showing the bottom HUD. Empty selections and other tabs therefore cannot retain stale messages. This reuses the existing selected-item summary without additional optional-mod reflection or reparenting native UI objects.
- The new UI roots are recognized by the existing ownership checks, including the vanilla scrollbar suppression pass. The roots follow InventoryGui destruction and plugin shutdown. The setting handler is unsubscribed on shutdown.
- Original 1.0.12 `InventoryGui.GetSelectedRecipeIndex(bool)` is **private instance int**. The existing safe selector now uses a cached Harmony delegate; List requests the original `false` behavior and previous callers retain `true`. `InventoryGui.OnDestroy` is a private, parameterless instance method targeted by a cleanup Prefix.
- Existing compiler publicizer/ILRepack settings remain. Original installed game DLLs are used for API validation; compiler-publicized copies are not runtime evidence. No networking, item mutation, save schema, optional dependencies or InventoryActions code changes are part of this feature.

## Verification

- Baseline Debug build and 167 existing checks passed before the new view tests.
- Debug build with `DeployToGame=true`: final merged InventorySlots.dll copied to the Steam BepInEx/plugins folder; source/deployed SHA-256 checked.
- Automated suite: 171 checks, including List adapter boundaries, complete scroll coverage/no blank tail, minimal selection reveal, and stable filtered recipe identity across Grid/List transitions.
- Original-DLL contract checker covers compiled references/Harmony targets and the cached selected-index accessor. Reports and build/test output are in ignored `artifacts/crafting-list-*` files. Optional/dynamic targets listed for manual review by that tool are not runtime-tested.
- Optional-mod extension was compared with the supplied original DLLs: Recycle N Reclaim 1.4.4 (`454415FE539D79DCCB8B102D3138B96EE7567BB41224A9B5A4B27CC6A776B366`) and Jewelcrafting 2.0.9 (`FD5E9D8C27E5A29C31E476B06F5E91447E9DCF5C2A79126D0CBE6062FD195FC8`), from Gale profile `asdfasdf`. Versions are the BepInPlugin versions, hashes are SHA-256. Bounded decompilation of `StationRecyclingTabHolder` and `GemStones` confirmed native recipe/item selection and status paths. All 13 checked reflection member contracts passed against their unchanged metadata; this does not certify the mods' full game compatibility.
- No Unity game, host/dedicated or optional-mod UI session was launched. Automated geometry/model and metadata checks do not verify rendering, input event order or detour execution.

## Remaining game checks

### Refinement compatibility (Valheim 1.0.16)

Refinement previews the successful quality increment without the ordinary safe
quality cap. A localized warning about failed refinement lowering quality or
destroying the item is shown above the item details in List and in the bottom
status HUD in Grid. Unlike the native warning, it does not claim the item has
reached maximum safe quality: native refinement also accepts lower-quality items.
The action uses the native Refine label and
the active refinement station's level-one requirement. Probabilities are not
displayed; vanilla still owns randomness, downgrade/destruction and refunds.

`CraftingRefinement.cs` observes the native outcome branches and exact replacement
results. Special-slot destruction is terminal before refunds; an invalid surviving
replacement is recovered before costs. Ordinary cell mutation remains vanilla.
The source-linked `build/RefinementTests` and original-DLL `build/HarmonySmoke`
checks cover these boundaries without launching Unity.

Remaining runtime checks: List/Grid/pinned previews at and above the safe cap;
station switches; success, downgrade and destruction in regular, equipment and
quick slots (including a full ordinary inventory); favorite identity and EpicLoot
metadata/effects; refunds and save/reload after each outcome. None of these game
sessions is claimed as completed by the automated checks.

### View and optional-tab regression checks

1. Switch both ways in Craft/Upgrade with search, a category and favorites active; check the selected recipe, count and retained Grid zoom. Repeat during queued crafting and cancellation.
2. Click/list-scroll/drag scrollbar through a long list. Selection should stay put while scrolling. Select A, hover B and press the pin key: pin B while the right-side details remain A and no automatic hover popup appears. Scroll under the stationary pointer and pin the newly visible row; move outside the list and check there is no stale pin target. Scroll a long right-side description without moving the list; try controller scrolling and pinned comparisons.
3. Select different styles, unavailable recipes, veiled recipes, upgrade gear and long translated/modded names. With Jewelcrafting, select gear with several gems, gear with no gems, then gemmed gear again. Change its gems, switch tabs/views and check that icons refresh, disappear when empty and leave room for the scrollable body. Clear a search with no results. Check the detail icon/name/body and lower requirements update together.
4. Close/reopen the inventory, switch stations and leave/re-enter the world. Test UI scales/resolutions and a variant dialog above the new detail panel.
5. In Reclaim and Socket, switch Grid/List with an item selected, scroll and pin a hovered row, then perform the native action. Verify refreshed/removed items and preserved return materials, blocked-recycling reasons, socket costs and failure warnings. Repeat with no eligible items and with insufficient materials. Verify gem cutting's existing warning controls in Craft as well.
6. With optional mods installed, visit VNEI and EpicLoot's Enchant/augment/result dialogs, then return to Craft/Upgrade/Socket/Reclaim. Foreign layouts should be preserved and the configured supported view restored.
7. With an actual controller, navigate sorted/filtered/favorited recipes using D-pad and left stick in List/Grid. Test long holds, page boundaries, a short last row, live Grid size changes and removed upgrade items. Confirm search/variant dialogs and closing animations do not move selection, shoulder buttons still switch panels, and optional D-pad scrolling does not also page/zoom/scroll tooltips while recipe selection owns it. Repeat on supported Socket/Reclaim tabs and verify foreign tabs keep their own controls.
