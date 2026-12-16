# Installation and compatibility

**InventorySlots** is the full slot and interface overhaul. **InventoryActions** provides the shared inventory tools separately. Install **one**, together with the BepInEx dependency listed by its package.

See [InventorySlots settings](https://github.com/sighsorry1029/InventorySlots/blob/main/docs/user/inventoryslots.md), [inventory actions](https://github.com/sighsorry1029/InventorySlots/blob/main/docs/user/inventory-actions.md), and [controller controls](https://github.com/sighsorry1029/InventorySlots/blob/main/docs/user/controller.md) for usage.

## Multiplayer installation

| Setup | Required installation and behavior |
| --- | --- |
| Mod on your client; server without it | Supported. Other players need not install it. Your local settings apply; InventorySlots also uses your local YAML. |
| Mod installed on the server | Every connecting client must install the same mod version. Server-synced settings follow the server; InventorySlots' configuration YAML does too. |

Client-only area quick stack/restock uses normal game chest access and ownership requests. Occupied or inaccessible chests are skipped, and container action effects are local. InventorySlots' built-in shared-chest feature falls back to exclusive game access when the server lacks InventorySlots. Extra equipment attachments require InventorySlots on the viewing client to be visible.

Finish inventory actions and exit normally before updating. Update the server and all required clients together.

## Shared chests

InventorySlots' **Enable Multi User Chest** defaults to On. With InventorySlots on the server, it lets several players view a supported standard chest. Item changes wait until access is approved and current chest contents are available; a changed source slot cancels a pending click. Area actions process eligible chests one at a time, including supported shared chests already being viewed.

Off retains exclusive opening and area transfers to eligible unused chests. Changing the setting closes the inventory and cancels pending actions before reopening. Access and ward restrictions remain in force. Tombstones, ships, and unsupported container types keep their existing behavior. This cannot protect against other mods changing chest contents directly, or a crash saving the world and character at different times.

The **standalone MultiUserChest mod** has different interactions with the two mods:

| Mod | When standalone MultiUserChest is present |
| --- | --- |
| InventorySlots | MultiUserChest controls concurrent opening. InventorySlots excludes non-owned containers from area transfers. |
| InventoryActions | With a compatible MultiUserChest API, hold E for area Quick Stack or Alt+E to restock favorites through MUC. Restock also restores configured **Include empty** entries using remembered favorite slots. One request runs at a time. Non-owner Take All is left to MUC 0.6.1 or newer. |

When external MultiUserChest is detected, InventorySlots' expanded quick guide explains this limitation and recommends its built-in shared-chest feature. On a server without InventorySlots, the notice explains that the built-in alternative requires InventorySlots on the server and all clients. It does not change the guide's collapsed or hidden state.

InventoryActions checks the required MUC API and installs its transfer hooks at startup instead of restricting area actions to specific version numbers. Missing or incompatible members, or a hook failure, disable the adapter and log the detected version and reason. MUC 0.6.1/0.6.2 remain the reviewed implementations; passing these structural checks does not prove that another version preserves request timing or transfer behavior.

InventoryActions' MUC transfers retain favorite/hotbar protection, targets, stack identity checks, leave-one setting, chest range, and access/ward checks. Quick Stack fills matching partial stacks before empty cells and disables item swapping for its automatic requests. Empty-favorite restoration uses the same remembered-slot rules as ordinary restock. The adapter supports standard player-built chests and skips unsupported containers and chests with pending local MUC transactions. It does not claim chest ownership. Opening the inventory, moving away, dying, or teleporting stops further requests; an already submitted MUC request can still finish. A timeout does not trigger a retry or refund, and another area action waits for that response (restart the session if it never arrives).

This is limited compatibility, not an atomic transfer guarantee. MUC's existing withdrawal protocol addresses the source by slot and does not transmit the expected item identity. A concurrent slot replacement can therefore return a different item; MUC still handles that response and InventoryActions stops the batch. Unexpected empty-slot deliveries do not overwrite the remembered item and are skipped by subsequent MUC restock until moved/replaced or unfavorited. MUC's owner-side deposit merge checks are less strict than InventoryActions' metadata checks, so a concurrent destination change remains a risk. MUC may drop returned items if the destination changes or cannot fit them. Leave-one and target limits are local observations, not server reservations. Two-player contention, disconnects, and game execution still require testing.

## InventorySlots integrations

Both mods have optional **EpicLoot** support for compatible crafting-material, Forest/Iron/Gold token, Runestone, and ShardStone stacks. Sort merges ordinary stacks and fills favorites from ordinary stacks without moving or consuming favorites. Container transfers, Quick Stack, and Restock preserve EpicLoot metadata and existing access rules. Different effects or incompatible item data remain separate; enchanted equipment is excluded from this material-stacking integration.

InventoryActions includes this stacking support directly. If **EpicLootAdventureTools 0.8.4** is installed, InventoryActions retires only its overlapping stacking patches and leaves the adventure tracker active. Other AdventureTools versions are not automatically modified. EpicLoot's public item-data API is required for this optional integration; a missing or failing API does not permit unchecked merging.

InventorySlots cannot be combined with other slot owners declared incompatible: **AzuExtendedPlayerInventory, ExtraSlots, ExtraSlotsCustomSlots, Equipment and Quick Slots, ComfyQuickSlots**, or **Quick Stack Store**. InventoryActions is also an alternative, not an add-on to InventorySlots.

| Optional mod | InventorySlots behavior |
| --- | --- |
| Jewelcrafting | Ring/necklace slots, socket and gem tooltips, and Socket tab integration. |
| EpicLoot | Preserves item tooltip content and supports comparisons; equipment/custom routing can be configured in YAML. |
| AdventureBackpacks / Smoothbrain Backpacks | Backpack slots and equipped-backpack synchronization. |
| RustyBags | Bag/quiver slots and equipped-state synchronization. |
| Magic Supremacy | MagicBelt slot with native Tome equipment and saved-state synchronization. |
| BetterArchery | Quiver slots stay separate from unlocked rows. Quiver contents follow the same grave rules as other items. Tested with 2.0.5. |
| AzuCraftyBoxes | Shows nearby material counts/colors through its optional API. AzuCraftyBoxes remains responsible for consumption. |
| Recycle N Reclaim | Grid/List support for the Reclaim tab. |
| TooltipExpansion | Keeps InventorySlots' owned tooltip layouts separate from vanilla tooltip changes. |
| VNEI | Both tabs can be used together by default. To use VNEI alone, set **10 - Codex → Show Codex Tab** to **Off**. VNEI keeps its crafting tab and recipe lookup shortcut. |
| Groundwork | The Codex links forage to its bonus seeds or spores when Groundwork provides harvest data. Hover over the harvest arrow or seed to see wild and player-planted chances, the chances at Farming 100, and any Cuttings requirement. |
| DropNSpawn | The Codex shows synchronized object and creature drops from builds with the drop catalog API. Hover over a route’s arrow to see its conditions. When the provider reports rule details, the tooltip distinguishes original drops used when no rule matches from common YAML drops included in each matching table. For replaceable settings such as loose pickup candidates, it identifies the unconditional base setting. |
| ContentsWithin | Disables the integrated container preview to avoid duplicate panels. |
| ServerCharacters / ServerManager | In multiplayer, leaves character recovery to that mod and skips InventorySlots' extra-slot backup save/restore. Single-player backup behavior is unchanged. |

Keep generated compatibility slot IDs unchanged when editing YAML. Optional integrations use the relevant installed mod's supported interfaces; this list does not mean every feature of every mod shares the same layout.

### Path of Valheiman

PoV's **Belt Lantern** mastery opens a normal-sized **Belt Lantern** cell in
InventorySlots' equipment panel when PoV exposes the reviewed `belt.lantern`
role (checked with PoV 5.3.2). The mastery alone reveals the cell; item discovery
is not required. It accepts the Dvergr lantern (`Lantern`), while PoV owns its
waist attachment and light. Circlet and the ordinary Belt cell keep their rules.
Refunding the mastery removes the native lantern effect. An occupied closed
cell stays visible until a destination has space for withdrawal, including with
Equipment system Off; new insertion stays blocked. PoV versions without this
role do not gain a lantern cell, and unrelated unknown slots remain unhosted.

The server controls the following PoV settings under **99 - Compatibilities**. Each defaults to **On**.

| Setting | Mods | On | Off |
| --- | --- | --- | --- |
| **Require PoV Tidy Pack** | Both | The character needs Tidy Pack to sort their inventory or use nearby Quick Stack. | Both actions use their usual inventory and chest access rules. |
| **Require PoV Bound Gear** | InventorySlots | The character needs Bound Gear for the YAML `KeepOnDeath` list to apply. | **Enable Death Keep Rules** and the YAML list determine which items the character keeps. |
| **Enable PoV Station Salvage** | InventorySlots | PoV allows salvage at eligible crafting stations through its Salvage tab or inventory shortcut. | Hides the Salvage tab and disables both ways of salvaging. Rune Carver Disenchant and Enchant remain available under PoV's own rules. |

InventorySlots checks Bound Gear at death whenever the requirement is On, regardless of PoV's Equipment system setting. The YAML rules cover matching spare gear as well as equipped gear. If PoV's stats API is unavailable, InventorySlots uses the configured death keep rules. PoV governs its own equipment unlocks, item effects and Magic Purse coin protection.

Both mods allow otherwise compatible stacks from different PoV craft/brew batches and bonus harvest drops to merge. The destination keeps its provenance and a partially transferred source keeps its own data. PoV still normalizes corruption and checks item identity. Food and brew strength, aging clocks and other gameplay state must still match. During a supported transfer, registered metadata can use its owner's merge rules. FineDining retains the earlier expiry and completed spoilage when merging food. This also works in InventoryActions without PoV.

For mod authors, both `InventorySlots.InventorySlotsApi` and `InventoryActions.InventoryActionsApi` expose `RegisterStackMetadataPolicy(key, mergeValues)` and the overload with `canMerge`. Registration is first-wins and case-sensitive. Guards run in both directions and exceptions reject the pair; composers update only the destination. Callbacks must be side-effect free, tolerate missing values and repeated calls, and preserve their format's clock/state semantics. This registration does not authorize remote MultiUserChest transfers. Unknown fields compare exactly during native transfers and remain excluded from direct Sort/favorite quantity merging.

**InventorySlots includes an API-based adapter currently checked against PoV 6.0.7 / API 1.7.0.** Earlier checkpoints covered 5.0.8 through 5.1.1; those do not substitute for checking a new DLL. The adapter is activated only when PoV is installed on the client. InventorySlots keeps the physical inventory cells and its panel; PoV keeps equipment rules, node unlocks and item effects. The adapter requires PoV API 1.x with the reviewed storage/equipment contracts. It does not require `Equipment system = Off` and does not rewrite that option. A missing or conflicting storage contract blocks character spawning instead of letting two incompatible storage owners modify a save.

- InventorySlots' configured item-discovery rules continue to unlock backpack rows. If PoV grants additional rows, the larger of the two extra-row counts is used, rather than their sum; Haldor's purchased rows remain independent and the fixed nine-row storage boundary is preserved. The supplied PoV 5.0.8/5.0.9 default trees contain no Big Bag or other `InventorySlotsFlat` node, although the localization and row API remain. InventorySlots' own configurable quick slots and YAML custom equipment remain available.
- With Enable Equipment Slot Progression On, equipment-panel cells also require discovery, possession or equipment of an accepted item. This includes Cape, Belt, Trinket and the utility roles. PoV's node/Equipment system requirements still apply: discovering a trinket does not unlock extra trinket seats without their nodes. Turning discovery progression Off removes only the discovery requirement. Food, potion and arrow cells keep their PoV capacity rules. Occupied closed cells remain visible for withdrawal.
- PoV Wishbone and Wisplight roles use the configured Wishbone and Demister cells in the equipment panel. The configured Utility cell provides PoV's Belt role; no separate generic PoV Utility cell is added. An item saved in the removed cell is recovered through the existing layout conversion; if recovery space is insufficient, conversion is blocked and all original coordinates are preserved. Unlocked food, potion and arrow cells form an adjacent bank in the quick-slot panel and InventorySlots HUD, with PoV's own bindings and rules. Each bank wraps after three columns. When a node is removed or Equipment system is turned off, occupied closed cells stay reachable for withdrawal; they do not accept new items. Tool and Key storage cells and PoV's tool bar are not provided by this adapter.
- `Quick Slot HUD Mode` controls both banks. `AllOnUse` reveals the whole HUD after ordinary quick-slot use, PoV food/potion use or arrow selection; `UsedSlotOnUse` reveals the corresponding cell. Both hold for three seconds and then fade. `On` always shows the HUD and `Off` hides it. Native PoV hotkeys retain the installed PoV version's consumption rules. Right-clicking a HUD food/potion cell invokes PoV's use action; right-clicking any arrow cell cycles ammunition using PoV's normal cycle rule. The selected ammo is highlighted. PoV's native cell HUD is hidden only after the combined HUD is ready; if the action integration cannot initialize, the existing native display remains available.
- Magic Purse unlocks one `Coins` wallet cell below the first inventory column, following the last visible row. It uses the bottom inventory-button frame, displays only the total (for example `123,456`), and does not add a backpack row or quick-slot HUD cell. Incoming compatible Coins go to this cell; it accepts quantities beyond the ordinary stack maximum without changing the Coins prefab's maximum. Manual deposits retain stack identity and registered metadata merge rules. Withdrawals to ordinary inventory, chests or the ground transfer at most one ordinary stack per action; unavailable space leaves the balance in the wallet. The empty locked cell is hidden; an occupied locked cell remains visible for withdrawal. PoV controls the node requirement; its ordinary coins, weightless and keep-on-death policies remain in effect, with InventorySlots owning the carried-coin weight adjustment and death escrow to avoid duplicate handling. Other PoV crafting currencies are not coins.
- Large coin quantities require PoV's active large-stack save/load hooks. InventorySlots recognizes both the temporary inventory-wide coin limit used through PoV 6.0.12 and the per-stack adjustment for the Coins prefab in 6.0.14. It checks the relevant hooks and helpers before enabling the wallet. If a required hook is missing, ordinary coin handling remains available. Withdraw large balances before removing PoV because native Valheim stores item stack quantities as 16-bit values. Carried-coin totals are bounded to keep native trade and crafting counts within the signed 32-bit range.
- PoV 5.0.9's extra trinket roles (`trinket.1`, `trinket.2`, `trinket.hand`) appear as equipment cells when their nodes allow them. PoV controls worn order, effects and shield-hand restrictions; InventorySlots reflects the actual result, including promotion after removing the base trinket. Queued equipment actions do not publish a destination early. Node removal never auto-equips an item left in an old cell; with a full backpack it remains in a withdrawable reserved cell until space is available. A trinket equipped in a YAML custom-equipment slot must be unequipped before transferring it to PoV.
- PoV 5.1.0 rings appear below the normal equipment cells at half width and half height (one quarter of the area). Three normal columns fit six rings in one miniature row; narrower equipment panels wrap them. PoV controls acceptance, effects and unlocks. The reviewed 6.0.7 default content has two ring cells; the adapter still follows the native count for custom trees instead of imposing a two-cell cap. Empty locked cells are hidden; occupied locked cells remain reachable for withdrawal and contribute no PoV ring effect. Rings do not enter the action panel or HUD, and do not receive Magic Purse benefits. The default quick panel moves down by the miniature rows' height; saved custom positions remain absolute. The adapter prevents PoV's native stat-column layout and small-icon pass from overriding these particular InventorySlots visuals.
- Trinket upgrade restoration uses an actually empty role and verifies the resulting worn identity instead of replacing a peer promoted into the old role. Native saved trinket coordinates are converted without removing PoV's reconnect marks; projection waits for PoV's spawn restoration.
- Quiver equipment uses PoV's registered callbacks. The empty cell is hidden when no supported quiver is available; a carried/equipped quiver remains reachable. A checked native fallback allows withdrawal while Equipment system is Off, when the public equipment queries deliberately hide the equipped quiver. Native PoV quivers can replace an occupied quiver cell by right-click or drag, moving the old quiver into the new quiver's former regular cell. Queued equipping commits both coordinates only after success. External registered quivers still require removal before replacement; their callback swap semantics are not assumed.
- Saved native PoV coordinates and the provider's saved slot IDs are reprojected before InventorySlots normalizes the inventory. Moves are planned before changing any coordinates. Removed slots use free regular rows (including visible recovery rows); if recovery space is insufficient, conversion and subsequent saving are blocked. An old positional backup is not replayed after this conversion. Keep a character backup before first testing the combination. Before uninstalling either storage owner, empty special cells into normal backpack space and save; automatic reverse conversion is not provided.
- Native hover cards retain PoV's renderer. InventorySlots pinned item tooltips use the public affix and rarity-color API. Native slot frames, sockets and unidentified visuals remain PoV-owned.
- Salvage/Disenchant tabs, their return previews and nearby crafting stock are adapted to InventorySlots' crafting panel. With the reviewed PoV 6.0.7, Rune Carver previews include the native corrupted dust type/count, and Enchant is arranged between Disenchant and VNEI. Search controls leave that wider tab row clear. Actual consumption, random recovery and node requirements remain PoV's. The preview shows guaranteed returns and the additional recovery chance. The automatic salvage list excludes slot-protected and favorited items. When station salvage is enabled, PoV applies its own item eligibility rules to Alt+right-click.
- Crafting, Appearance and Stats have direct buttons. PoV adds a Skills button and a PoV Stats page within Stats when their adapters are available. InventorySlots remembers acquired equipment and each character's armor, shield and one-handed melee weapon registrations. See [Appearance and Stats](inventoryslots.md#appearance-and-stats) for coin prices and controls.
- Supported armor, shields and one-handed melee weapons that already have a PoV appearance show their original model until you choose an InventorySlots look. Their PoV appearance data stays on the item. Hiding the Appearance tab keeps InventorySlots in control of these visuals.
- In Appearance, the game camera frames your character from the front between the inventory and Character panels. Hold the left mouse button and drag in the empty central area to orbit. Roll the wheel up to zoom in or down to zoom out. The requested distance ranges from half to twice the initial viewing distance. The preview keeps the camera at least 2.2 metres from the player's feet. If an obstacle leaves too little room in that direction, the game uses its normal camera. The next Appearance session starts at the default full-body distance. Keyboard movement follows the preview camera's horizontal direction. Dragging alone lets you inspect the character from any side. Leaving Appearance or closing the inventory restores the gameplay camera and its movement directions. Slots, dialogs, item dragging and wheel scrolling over UI retain their usual controls. Attached, cutscene and freefly states retain their normal camera. Armoire is not required.
- Only reviewed PoV slot IDs are hosted. Tome, Earring and future unrecognized provider-backed slots are not added or opened. Their items retain ordinary equipment or other mods' configured routes; this does not grant the disabled PoV slot's effects. Saved items in excluded cells use the existing recovery procedure. New native worn roles or changes to existing slot contracts still require review rather than being silently accepted.
- With either inventory mod installed, PoV supplies the Tidy Pack unlock through `QuickStack.Available`; InventorySlots or InventoryActions supplies the controls and execution. PoV's separate sorting/nearby-stack inputs, buttons and execution are disabled, and its claim/save observers are detached from the shared chest-response channel. PoV's generic storage-item protection remains on vanilla stack transfers. Other mods' response guards and the original game protocol remain intact.
- With **Require PoV Tidy Pack** On, both mods check the mastery before sorting the player inventory or transferring a stack to a nearby chest. Refunding it stops the batch before the next transfer. The **S** hover tooltip explains an active lock. If PoV or its unlock query is unavailable, both actions use their normal settings. Opened-container **Place stacks**, container sorting and restock follow their own rules.

Storage registration and coin policies use the public API; disabled cell roles, deferred utility/ring unequip, Off-state equipment reads, trinket spawn completion, native HUD/stat layout and crafting UI still need individually checked native hooks. PoV's cell-classification caches are not modified. The hand-off patches preserve trinket replacement's unequip and the native placement guards. PoV 5.0.9 reports `Version = 1.1.0` but `AtLeast(1, 1)` is false; the adapter detects the extra cell contracts directly. This is not a promise that every future PoV build or third-party equipment callback is compatible. Original-DLL isolated checks cover contracts and item movement, not rendered Unity UI, real death/reconnect, dedicated-server sessions or multiplayer timing. The [historical compatibility archive](../../archives/compatibility/path-of-valheiman/README.md) is reference-only and is not compiled.

Both InventorySlots and InventoryActions hide PoV's Delete button and block entry into its delete-selection mode. Existing selection/popup state is cleared through PoV's own exit routine. This UI guard does not change either mod's own trash controls or PoV's salvage/disenchant features. InventoryActions otherwise retains PoV's native equipment and storage layout, including its Tool, Key and Purse cells.

**InventoryActions:** includes a client-side PoV adapter, currently checked against the supplied PoV **5.1.1** DLL. It uses the public `Valheiman.Api.Equipment` queries for backpack rows, equipment state and cell positions. It protects PoV's equipment and storage rows in InventoryActions-managed sorting, transfers, restock and trash; buttons use the visible backpack height. Equipped items awaiting PoV's initial placement are also protected. Turning Equipment system Off does not expose its rows until PoV finishes releasing them. Take All and Ctrl-move paths delegated to native or external container handlers remain subject to those providers' placement rules; this adapter does not replace every native or MultiUserChest UI transfer.

Player inventory actions pause while the character is loading or native storage is awaiting attachment. An external provider registered through PoV's **Storage API**, or a suspended provider, also blocks those actions even with Equipment system Off: the API does not identify its empty reserved cells or establish storage readiness. This is a protective limit, not support for arbitrary external storage providers. The state is queried live and actions can resume when the block clears; no storage ownership or equipment-panel hosting is claimed. This does not disable the existing standalone ExtraSlots/AzuEPI/Equipment and Quick Slots integrations when PoV is absent.

InventoryActions owns sorting and nearby quick stack, including favorites, range, access rules and the appropriate native or **MultiUserChest** transfer path. PoV's separate inputs and execution are disabled as described above; its storage-item protection remains on delegated vanilla stack transfers.

InventoryActions applies the server's **Require PoV Tidy Pack** setting using the local character's mastery. A MultiUserChest transfer already in flight can finish when the mastery is refunded. Chest access and reserved-slot checks apply in either setting.

The adapter checks method contracts rather than an exact mod version number. It requires public API **1.x**, the `equipment.cells` and `storage` capabilities, the queries above and the reviewed native safety hooks; versions without those contracts fail closed instead of using a legacy adapter. Native `EquipRows.Owns` distinguishes actual ownership from loading/release states. PoV's installed response observers are identified by their owner and declaring type and detached without calling their private bodies, avoiding dependence on the changed 5.1.1 finalizer parameters. If storage contracts no longer match or a storage query fails, InventoryActions blocks player inventory actions and logs a warning instead of treating unknown rows as backpack space. PoV keeps responsibility for its equipment, crafting UI, weight, save/death handling and multiplayer behavior. No PoV DLL is bundled. The isolated checks do not replace in-game UI, delayed network response, death/reconnect or multiplayer verification.

### Jewelcrafting equipment slots

Jewelcrafting's `Ring Slot` and `Necklace Slot` each control whether that accessory can be worn alongside a Utility item. When the corresponding setting is On, InventorySlots provides its panel slot automatically. Set `enabled: false` on `jewelcrafting.ring` or `jewelcrafting.necklace` to leave that slot to Jewelcrafting. When the Jewelcrafting setting is Off, the accessory uses Utility.

### Magic Supremacy

Magic Supremacy's native `tome` definition supplies the accepted items automatically, including its Frostcaller and Lightcaller tomes. Keep InventorySlots' existing `magicsupremacy.belt` YAML ID; the default `MagicBelt` display name can be changed. An empty `items` list is sufficient for native tomes. In Magic Supremacy 3.1.3, `ArmorWindcallerUtility_DO` is not a native tome. You can still explicitly add it to the YAML `items` list as an InventorySlots custom item, without registering it in Magic Supremacy's native Tome state. `applyArmor` remains independent of item acceptance.

- MagicBelt accepts native Tomes when its entry is enabled or omitted.
- Set `enabled: false` on `magicsupremacy.belt` to equip native Tomes in Utility. If you previously removed the entry for this purpose, add it back with this setting.

The dedicated configuration needs no explicit Tome names:

```yaml
  - id: magicsupremacy.belt
    name: MagicBelt
    applyArmor: false
    items: []
```

Only one native Tome can be equipped. Equipping another moves the previous Tome into ordinary inventory; if displaced items cannot fit, the change is rolled back. Windcaller remains an ordinary Utility item and can coexist with a native Tome in MagicBelt. This option does not turn Utility into a general-purpose slot for arbitrary armor or weapons.

AdventureBackpacks queries use its official ABAPI client. Custom-slot unequipping also needs its close-state and container-proxy cleanup, which ABAPI does not currently expose. InventorySlots checks those specific cleanup signatures before enabling the adapter; it does not invoke AdventureBackpacks' internal equipment patches or replace the player's cape reference. The supplied AdventureBackpacks 2.2.9 DLL was checked against these contracts. This is not an exact-version restriction or a claim of in-game multiplayer verification.

## InventoryActions with other slot mods

InventoryActions does not replace the slot layout. It is incompatible with **InventorySlots** and **Quick Stack Store** to avoid duplicate controls and automatic item actions.

| Optional mod | InventoryActions behavior |
| --- | --- |
| ExtraSlots | Uses the public displayed-inventory-height API to align bottom buttons with regular rows, excluding hidden equipment/quick-slot storage rows from that layout calculation. |
| Equipment and Quick Slots 3.x | Uses its visible-row API so automatic actions and favorites stay within ordinary visible player rows. Equipment, quick, reserved, and custom rows are excluded; buttons follow the visible inventory. |
| AzuExtendedPlayerInventory | Uses its slot-index API to keep automatic actions and favorites above equipment/quick/custom rows. With a separate equipment panel, buttons follow the regular inventory; with inline slots, they follow the full displayed grid. |

The EAQS/AzuEPI boundaries apply to sorting, quick stack, restock, favorites, and trash. Explicit item moves continue to use the slot mod's and game's rules. AzuEPI's own favorite data remains separate. Purchased regular inventory rows are supported, while ordinary automatic actions continue to protect the hotbar.
