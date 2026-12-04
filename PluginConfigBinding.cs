using InventoryLocalization;
using System;
using BepInEx;
using BepInEx.Configuration;
using ServerSync;
using UnityEngine;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    private static readonly ConfigSync ConfigSync = new(ModGUID)
    {
        DisplayName = ModName,
        CurrentVersion = ModVersion,
        MinimumRequiredVersion = ModVersion,
        ModRequired = false
    };

    private static ConfigEntry<Toggle> _serverConfigLocked = null!;
    private static ConfigEntry<Toggle> _progressiveRowsEnabled = null!;
    private static ConfigEntry<int> _maxExtraRows = null!;
    private static ConfigEntry<string>[] _rowUnlockItems = null!;
    private static ConfigEntry<int> _quickSlotRows = null!;
    private static ConfigEntry<Toggle> _quickSlotProgressionEnabled = null!;
    private static ConfigEntry<string>[] _quickSlotRowUnlockItems = null!;
    private static ConfigEntry<Toggle> _equipmentSlotProgressionEnabled = null!;
    private static ConfigEntry<Toggle> _deathKeepRulesEnabled = null!;
    private static ConfigEntry<float> _areaQuickStackRange = null!;
    private static ConfigEntry<float> _areaRestockRange = null!;
    private static ConfigEntry<string> _restockTargetStackLimitsConfig = null!;
    private static ConfigEntry<int> _defaultRestockPercent = null!;
    private static ConfigEntry<Toggle> _restockLeaveOneItem = null!;
    private static ConfigEntry<KeyboardShortcut> _hotbarSwitchKey = null!;
    private static ConfigEntry<KeyboardShortcut> _containerRestockKey = null!;
    private static ConfigEntry<Toggle> _showHotbarSwitchHint = null!;
    private static ConfigEntry<Toggle> _quickSlotHudFollowsPanel = null!;
    private static ConfigEntry<QuickSlotHudMode> _quickSlotHudMode = null!;
    private static ConfigEntry<InventoryRowsDisplayMode> _inventoryRowsDisplayMode = null!;
    private static ConfigEntry<Toggle> _showInventoryWheelButton = null!;
    private const string StatsConfigSection = "12 - Stats";
    private static ConfigEntry<Toggle> _showStatsTab = null!;
    private static ConfigEntry<CraftingScrollMode> _statsScrollMode = null!;
    private static ConfigEntry<KeyboardShortcut> _statsBreakdownKey = null!;
    private static bool ShowStatsTab => _showStatsTab?.Value != Toggle.Off;
    private const string CodexConfigSection = "10 - Codex";
    private static ConfigEntry<Toggle> _showCodex = null!;
    private static ConfigEntry<bool> _enableCodexCheating = null!;
    internal static bool CodexCheatingEnabled => _enableCodexCheating.Value && ShowEncyclopedia;
    private static ConfigEntry<KeyboardShortcut> _codexLookupKey = null!;
    private static ConfigEntry<bool> _forceCodexKnownOnly = null!;
    private static ConfigEntry<CraftingScrollMode> _itemBrowserGridScrollMode = null!;
    private static ConfigEntry<SortDividerMode> _showCodexSortDividers = null!;
    private static bool EncyclopediaKnownOnly => _forceCodexKnownOnly.Value &&
        (!Player.m_debugMode || !AppearanceCommandAccess.HasCodexAdminAccess(Player.m_localPlayer));
    private static bool ShowEncyclopedia => _showCodex.Value == Toggle.On;
    private enum SortButtonSide
    {
        [ConfigChoice("value_right", "Right")] Right,
        [ConfigChoice("value_left", "Left")] Left
    }
    private static ConfigEntry<SortButtonSide> _sortButtonSide = null!;
    private static ConfigEntry<Toggle> _enableInventoryTrashPanel = null!;
    private static ConfigEntry<PinnedTooltipSlotMode> _pinnedTooltipSlots = null!;
    private static ConfigEntry<KeyboardShortcut> _pinnedTooltipKey = null!;
    private static ConfigEntry<float> _pinnedTooltipBackgroundAlpha = null!;
    private static ConfigEntry<CraftingHoverTooltipMode> _showCraftingHoverTooltip = null!;
    private static ConfigEntry<float> _craftingHoverTooltipBackgroundAlpha = null!;
    private static ConfigEntry<float> _inventoryContainerHoverTooltipBackgroundAlpha = null!;
    private static ConfigEntry<PlayerStatBarLengthScaling> _playerStatBarLengthScaling = null!;
    private static ConfigEntry<Toggle> _containerActionSuccessFx = null!;
    private static ConfigEntry<CraftingRecipeSortMode> _inventorySortMode = null!;
    private static ConfigEntry<float> _mouseUiScrollMultiplier = null!;
    private static ConfigEntry<Toggle> _enableGamepadUiScroll = null!;
    private static ConfigEntry<GamepadUiScrollSource> _gamepadUiScrollSource = null!;
    private static ConfigEntry<float> _gamepadUiScrollSensitivity = null!;
    private static ConfigEntry<float> _gamepadUiScrollRepeatDelay = null!;
    private static ConfigEntry<float> _gamepadUiScrollDeadzone = null!;
    private static ConfigEntry<Toggle> _enableControllerHotkeys = null!;
    private static ConfigEntry<ControllerDPadHotkeyMode> _controllerDPadHotkeyMode = null!;
    private static ConfigEntry<ControllerHotkeyAction> _controllerDPadModifierButton = null!;
    private static ConfigEntry<ControllerHotkeyAction> _controllerCraftingGridZoomModifierButton = null!;
    private static ConfigEntry<ControllerHotkeyAction> _controllerPinnedTooltipButton = null!;
    private static ConfigEntry<ControllerHotkeyAction> _controllerFavoriteModifierButton = null!;
    private static ConfigEntry<ControllerHotkeyAction> _controllerClearCraftingFavoritesButton = null!;
    private static ConfigEntry<ControllerHotkeyAction> _controllerHotbarSwitchButton = null!;
    private static ConfigEntry<ControllerHotkeyAction> _controllerContainerRestockButton = null!;
    private static ConfigEntry<Toggle> _panelSnapping = null!;
    private static ConfigEntry<float> _panelSnapGap = null!;
    private static ConfigEntry<float> _containerPreviewCloseDelay = null!;
    private static ConfigEntry<KeyboardShortcut> _favoriteModifierKey = null!;
    private static ConfigEntry<KeyboardShortcut>[] _quickSlotHotkeys = null!;
    private static ConfigEntry<Toggle> _enableSharedContainers = null!;
    private static ConfigEntry<FoodForkColorMode> _foodForkColorMode = null!;

    internal static FoodForkColorMode CurrentFoodForkColorMode =>
        _foodForkColorMode?.Value ?? FoodForkColorMode.EitrFirst;

    private static void OnFoodForkColorModeChanged(object? sender, EventArgs args)
    {
        CraftingController.MarkRecipeGridDirty();
    }

    private static void BindConfigs()
    {
        _serverConfigLocked = OrderedConfigEntry("1 - General", "Lock Configuration", Toggle.On, "When enabled, only server admins can modify this mod's synced configuration.", order: 1000);
        _ = ConfigSync.AddLockingConfigEntry(_serverConfigLocked);

        _deathKeepRulesEnabled = OrderedConfigEntry("1 - General", "Enable Death Keep Rules", Toggle.On, "On keeps items matching the YAML KeepOnDeath list in the player inventory at death. With Path of Valheiman installed, Require PoV Bound Gear controls whether the mastery is also required. Off skips the YAML list. Path of Valheiman's own death benefits and world death rules still apply.", order: 990);
        _enableInventoryTrashPanel = OrderedConfigEntry("1 - General", "Enable Inventory Trash Panel", Toggle.On, "Allows players to delete items from their inventory using the Trash button. Each player can configure the deletion confirmation.", order: 980);

        _areaQuickStackRange = OrderedConfigEntry("1 - General", "Area Quick Stack Range", 30f, new ConfigDescription("Range in meters from the hovered chest for Area Quick Stack. Set to 0 to use only that chest. Unused player-built chests can grant ownership before the transfer. The opened-container Place stacks button only uses the current container.", new AcceptableValueRange<float>(0f, 50f)), order: 970);
        _areaRestockRange = OrderedConfigEntry("1 - General", "Area Take Stacks Range", 30f, new ConfigDescription("Range in meters from the hovered chest for Area Take Stacks. Set to 0 to use only that chest. Unused player-built chests can grant ownership before the transfer. The opened-container Take stacks button only uses the current container.", new AcceptableValueRange<float>(0f, 50f)), order: 960);

        _enableSharedContainers = OrderedConfigEntry("1 - General", "Enable Multi User Chest", Toggle.On,
            "Allows multiple players to view standard player-built chests. Item changes wait for an approved ownership handoff and fresh contents. Existing access restrictions still apply. The external MultiUserChest mod takes precedence. Changing this setting closes the local inventory and cancels pending actions before reopening.", order: 950);
        _enableSharedContainers.SettingChanged += OnSharedContainerSettingChanged;
        _sharedContainersActive = _enableSharedContainers.Value == Toggle.On;

        _foodForkColorMode = OrderedConfigEntry("1 - General", "Food Fork Color Mode", FoodForkColorMode.EitrFirst,
            "Food fork icon colors in player/container inventories and crafting results. EitrFirst: any positive eitr uses blue; otherwise higher health uses red, and higher or equal stamina uses yellow. Vanilla: use the game's ratio-based colors, including white for balanced food. Affects icons only, not food stats or food-group classification. Changes apply live.",
            order: 940, synchronizedSetting: true);
        _foodForkColorMode.SettingChanged += OnFoodForkColorModeChanged;

        // Configuration Manager preserves the first registration order of sections.
        _progressiveRowsEnabled = ConfigEntry(ProgressiveSlotsConfigSection, "Enable Progressive Rows", Toggle.On, "On: extra inventory rows unlock through item discovery. Off: immediately unlocks all extra rows set by Maximum Extra Rows (3 by default), without item discovery. Haldor's purchased rows remain independent.");
        _maxExtraRows = ConfigEntry(ProgressiveSlotsConfigSection, "Maximum Extra Rows", 3, new ConfigDescription("Maximum rows added by InventorySlots (0-3). Haldor's purchased rows are added independently. Previous values above 3 are capped at 3; internal slot coordinates remain fixed.", new AcceptableValueRange<int>(0, MaxProgressionExtraRows)));
        _rowUnlockItems = new[]
        {
            ConfigEntry(ProgressiveSlotsConfigSection, "Extra Row 1 Items", "HardAntler", "Comma-separated item prefab names or internal item names. Discovering any listed item unlocks extra row 1."),
            ConfigEntry(ProgressiveSlotsConfigSection, "Extra Row 2 Items", "CryptKey", "Comma-separated item prefab names or internal item names. Discovering any listed item unlocks extra row 2."),
            ConfigEntry(ProgressiveSlotsConfigSection, "Extra Row 3 Items", "Wishbone", "Comma-separated item prefab names or internal item names. Discovering any listed item unlocks extra row 3.")
        };

        _quickSlotRows = ConfigEntry(ProgressiveSlotsConfigSection, "Quick Slot Rows", 3, new ConfigDescription("Number of fixed three-slot quick slot rows reserved after equipment slots.", new AcceptableValueRange<int>(0, QuickSlotPanelRows)));
        _quickSlotProgressionEnabled = ConfigEntry(ProgressiveSlotsConfigSection, "Enable Quick Slot Progression", Toggle.On, "When enabled, quick slot row 1 is available at start and quick slot rows 2-3 unlock by item discovery.");
        _quickSlotRowUnlockItems = new[]
        {
            ConfigEntry(ProgressiveSlotsConfigSection, "Quick Slot Row 2 Items", "HardAntler", "Comma-separated item prefab names or internal item names. Discovering any listed item unlocks quick slot row 2."),
            ConfigEntry(ProgressiveSlotsConfigSection, "Quick Slot Row 3 Items", "CryptKey", "Comma-separated item prefab names or internal item names. Discovering any listed item unlocks quick slot row 3.")
        };
        _equipmentSlotProgressionEnabled = ConfigEntry(ProgressiveSlotsConfigSection, "Enable Equipment Slot Progression", Toggle.On, "When enabled, equipment slots unlock after the player discovers, carries, or has equipped an item accepted by that slot.");

        _inventoryRowsDisplayMode = OrderedConfigEntry(InventoryClientConfigSection, "Inventory Rows Display Mode", InventoryRowsDisplayMode.Expandable, "Client-only regular inventory row display mode. Fixed always shows all unlocked regular inventory rows. Expandable restores the last locally remembered visible row count, reveals newly unlocked rows once, and changes it with mouse wheel while the inventory is open.", order: 1000, synchronizedSetting: false);
        _showInventoryWheelButton = OrderedConfigEntry(InventoryClientConfigSection, "Show Inventory Wheel Hint", Toggle.On, "Show the mouse wheel hint below the player inventory, centered between columns 4 and 5, when expandable rows are available. It follows the displayed row count and hides when an open container occupies that space. Not synced with server.", order: 990, synchronizedSetting: false);
        _inventorySortMode = OrderedConfigEntry(InventoryClientConfigSection, "Inventory Sort Mode", CraftingRecipeSortMode.GroupThenTier, "Sorting mode used by player inventory and container sort buttons. GroupThenTier sorts predefined group first, then biome/resource tier. TierThenGroup sorts biome/resource tier first, then predefined group.", order: 970, synchronizedSetting: false);
        _sortButtonSide = OrderedConfigEntry(InventoryClientConfigSection, "Sort Button Side", SortButtonSide.Left, "Place both inventory and container sort buttons on the Left or Right edge. Controller navigation follows the selected side. Not synced with server.", order: 960, synchronizedSetting: false);
        _containerPreviewCloseDelay = OrderedConfigEntry(InventoryClientConfigSection, "Container Preview Close Delay", 0.3f, new ConfigDescription("Client-only container preview control. 0 disables the preview. Values above 0 enable it and set how many seconds, up to 1 second, the last valid container remains visible after looking away. A zero-sized placeholder inventory is never used.", new AcceptableValueRange<float>(0f, 1f)), order: 950, synchronizedSetting: false);
        _containerActionSuccessFx = OrderedConfigEntry(
            InventoryClientConfigSection,
            "Container Action Success FX",
            Toggle.On,
            "Enables transient chest-unlock success effects for hover hold area quick stack/restock. Shows VFX at up to 10 changed containers and plays the SFX once at the interacted container. Nearby players who also enable this setting see the current action, but effects are not saved or replayed for later arrivals. Opened-container buttons do not spawn effects. Not synced with server.",
            order: 940,
            synchronizedSetting: false);
        _sortButtonSide.SettingChanged += OnSortButtonSideChanged;
        _panelSnapping = OrderedConfigEntry(InventoryClientConfigSection, "Panel Snapping", Toggle.On, "Snap equipment and quick-slot panels to nearby inventory and panel edges while dragging, with a fixed attraction distance of 10 UI units. Positions remain independent after release. Not synced with server.", order: 930, synchronizedSetting: false);
        _panelSnapGap = OrderedConfigEntry(InventoryClientConfigSection, "Panel Snap Gap", PanelSnapDefaultGap, new ConfigDescription("Gap between adjacent snapped panel background rectangles, in UI units (-10 to 0; default -5). Negative values overlap their transparent margins for a tighter fit. Same-edge alignment is unchanged. Applies on the next drag, without moving saved panels automatically. Not synced with server.", new AcceptableValueRange<float>(PanelSnapMinimumGap, PanelSnapMaximumGap)), order: 920, synchronizedSetting: false);

        BindCraftingClientConfigs();

        _showCraftingHoverTooltip = OrderedConfigEntry(TooltipConfigSection, "Show Crafting Hover Tooltip", CraftingHoverTooltipMode.Full, "Controls InventorySlots recipe hover tooltips in the crafting station grid. Full shows the recipe title, item tooltip, and crafting requirements. TitleOnly shows only the recipe title. Off disables hover tooltips. Pinned crafting tooltips still work when this is Off. Not synced with server.", order: 1000, synchronizedSetting: false);
        _craftingHoverTooltipBackgroundAlpha = OrderedConfigEntry(TooltipConfigSection, "Crafting Hover Tooltip Background Alpha", 0.9f, new ConfigDescription("Alpha for InventorySlots crafting recipe hover tooltip backgrounds. 0 is fully transparent and 1 is fully opaque. Not synced with server.", new AcceptableValueRange<float>(0f, 1f)), order: 990, synchronizedSetting: false);
        _inventoryContainerHoverTooltipBackgroundAlpha = OrderedConfigEntry(TooltipConfigSection, "Inventory Container Hover Tooltip Background Alpha", 0.9f, new ConfigDescription("Alpha for InventorySlots inventory and container hover tooltip backgrounds. 0 is fully transparent and 1 is fully opaque. Not synced with server.", new AcceptableValueRange<float>(0f, 1f)), order: 980, synchronizedSetting: false);
        _pinnedTooltipBackgroundAlpha = OrderedConfigEntry(TooltipConfigSection, "Pinned Tooltip Background Alpha", 0.9f, new ConfigDescription("Advanced alpha for pinned tooltip panel backgrounds. 0 is fully transparent and 1 is fully opaque. Not synced with server.", new AcceptableValueRange<float>(0f, 1f)), order: 970, synchronizedSetting: false);
        _pinnedTooltipSlots = OrderedConfigEntry(TooltipConfigSection, "Pinned Tooltip Slots", PinnedTooltipSlotMode.Two, "Number of comparison tooltip panels available for pinning. Inventory/container panels unfold from the inventory panel edge to the right, and crafting panels unfold from the crafting panel edge to the left.", order: 960, synchronizedSetting: false);

        _quickSlotHudMode = OrderedConfigEntry(HudConfigSection, "Quick Slot HUD Mode", QuickSlotHudMode.AllOnUse,
            "Off hides the HUD. AllOnUse shows all unlocked quick slots when a non-empty quick slot is used. UsedSlotOnUse shows only the used slots, keeping their original positions and separate timers. Both automatic modes show for 3 seconds, then fade out over 0.25 seconds; using a slot again restarts its timer, even if the item cannot currently be used. On keeps the HUD visible. Normal HUD visibility and Quick Slot HUD Follows Panel still apply. Does not affect quick slot inputs or the inventory quick-slot panel. Changes apply live. Not synced with server.",
            order: 1000, synchronizedSetting: false);
        _quickSlotHudFollowsPanel = OrderedConfigEntry(HudConfigSection, "Quick Slot HUD Follows Panel", Toggle.Off, "Off keeps the quick slot HUD at its own saved position while the inventory panel moves independently. Turn this On to make the HUD follow the quick slot inventory panel. Not synced with server.", order: 990, synchronizedSetting: false);
        _showHotbarSwitchHint = OrderedConfigEntry(HudConfigSection, "Show Hotbar Switch Hint", Toggle.On, "Show the hotbar row switch hint next to the hotbar. Not synced with server.", order: 980, synchronizedSetting: false);
        _featureGuideState = OrderedConfigEntry(HudConfigSection, "Feature Guide State", FeatureGuideState.Expanded, FeatureGuideStateDescription, order: 970, synchronizedSetting: false);
        _playerStatBarLengthScaling = OrderedConfigEntry(HudConfigSection, "Player Stat Bar Length Scaling", PlayerStatBarLengthScaling.Logarithmic, "Controls visual length scaling for player health, food, stamina, eitr, and adrenaline bars, including supported Path of Valheiman Rune Shield, temporary wards, and reserved health/eitr regions. Linear retains the game's and PoV's original length rules. Logarithmic keeps values up to 100 unchanged and compresses higher values with the natural logarithm, replacing PoV's bar length cap. Amounts and fill ratios are unchanged. Not synced with server.", order: 960, synchronizedSetting: false);
        _featureGuideState.SettingChanged += OnFeatureGuideStateChanged;

        _restockLeaveOneItem = OrderedConfigEntry(InventoryButtonsConfigSection, "Restock Leave One Item", Toggle.On,
            "Client-only: favorite restock (Alt+E by default) leaves one item of each kind in each source container so it remains a quick-stack destination. Counts all stacks with the same internal item name together. A container with only one remaining item cannot supply it. Off allows restock to take the last item. Does not affect Take stacks, Take All, or manual moves. Changes apply to subsequent transfers immediately.",
            order: 880, synchronizedSetting: false);
        _defaultRestockPercent = ConfigEntry(InventoryButtonsConfigSection, "Default Restock Percentage", 50,
            new ConfigDescription("Target for occupied favorite stacks without an item rule, as a percentage of the item's current maximum stack. Nearby Restock (Alt+E) fills up to this target. Quick Stack (hold E or Place stacks) keeps that amount in each eligible regular slot and stores any excess. Rounded to the nearest whole item, with a minimum of one even at 0%.",
                new AcceptableValueRange<int>(0, 100), new ConfigurationManagerAttributes { Order = 895 }), synchronizedSetting: false);
        _restockTargetStackLimitsConfig = ConfigEntry(
            InventoryButtonsConfigSection,
            "Restock Target Stack Limits",
            "",
            new ConfigDescription(
                "Per-item target per favorite stack. Example: Wood: 30 | IncludeEmpty, Coins: 500 | Off. IncludeEmpty fills occupied stacks and restores only empty favorites that last held this item. Off skips restock and protects favorites from Quick Stack. Quick Stack keeps the fixed target in eligible favorite stacks with IncludeEmpty and uses Default Restock Percentage for unlisted stacks. Positive whole-number targets are capped at the live maximum during transfer. Keys may be prefab, internal or localized names. Separate entries with commas, semicolons or new lines. Previous Existing entries are treated as IncludeEmpty.",
                null,
                new ConfigurationManagerAttributes
                {
                    Order = 890,
                    CustomDrawer = DrawRestockTargetStackLimitsConfig
                }),
            synchronizedSetting: false);
        _restockTargetStackLimitsConfig.SettingChanged += (_, _) => RefreshRestockTargetStackLimits();
        RefreshRestockTargetStackLimits();

        _mouseUiScrollMultiplier = OrderedConfigEntry(KeyboardMouseConfigSection, "Mouse UI Scroll Multiplier", 1f, new ConfigDescription("Global multiplier for InventorySlots mouse-wheel UI scrolling. Applies to recipe pages, recipe zoom, expandable inventory rows, and InventorySlots tooltip scrolling. Not synced with server.", new AcceptableValueRange<float>(0.1f, 5f)), order: 1000, synchronizedSetting: false);
        _hotbarSwitchKey = OrderedConfigEntry(KeyboardMouseConfigSection, "Hotbar Switch Key", new KeyboardShortcut(KeyCode.BackQuote), new ConfigDescription("Hotkey used to rotate unlocked regular inventory rows.", new AcceptableShortcuts()), order: 990, synchronizedSetting: false);
        _containerRestockKey = OrderedConfigEntry(KeyboardMouseConfigSection, "Container Restock Key", new KeyboardShortcut(KeyCode.E, KeyCode.LeftAlt), new ConfigDescription("Hold this while hovering a container to take stacks into favorite slots from that container and nearby containers. Alt accepts both LeftAlt and RightAlt.", new AcceptableShortcuts()), order: 980, synchronizedSetting: false);
        _favoriteModifierKey = OrderedConfigEntry(KeyboardMouseConfigSection, "Favorite Modifier Key", new KeyboardShortcut(KeyCode.LeftAlt), new ConfigDescription("Hold this and left-click a player inventory cell to toggle that favorite slot. Alt accepts both LeftAlt and RightAlt.", new AcceptableShortcuts()), order: 970, synchronizedSetting: false);
        _pinnedTooltipKey = OrderedConfigEntry(KeyboardMouseConfigSection, "Pinned Tooltip Key", new KeyboardShortcut(KeyCode.Mouse2), new ConfigDescription("Key used while hovering an inventory, container, or crafting recipe item to pin or unpin its comparison tooltip.", new AcceptableShortcuts()), order: 960, synchronizedSetting: false);
        _featureGuideToggleKey = OrderedConfigEntry(KeyboardMouseConfigSection, "Toggle Feature Guide Key", new KeyboardShortcut(KeyCode.F6), new ConfigDescription(FeatureGuideToggleKeyDescription, new AcceptableShortcuts()), order: 950, synchronizedSetting: false);
        _craftingRecipeGridZoomModifier = OrderedConfigEntry(KeyboardMouseConfigSection, "Crafting Recipe Grid Zoom Modifier", new KeyboardShortcut(KeyCode.LeftAlt), new ConfigDescription("Hold this key and use the wheel over the Crafting, Appearance or Codex grid to change its size between 4 and 8 columns. Either Alt key works with the default binding.", new AcceptableShortcuts()), order: 940, synchronizedSetting: false);
        _craftingClearFavoritesKey = OrderedConfigEntry(KeyboardMouseConfigSection, "Clear Crafting Favorites Key", new KeyboardShortcut(KeyCode.Mouse2), new ConfigDescription("While hovering the favorites icon, clear this character's favorites for the current tab (Craft, Upgrade or Appearance).", new AcceptableShortcuts()), order: 930, synchronizedSetting: false);
        _quickSlotHotkeys = new[]
        {
            OrderedConfigEntry(KeyboardMouseConfigSection, "Quick Slot 1 Hotkey", new KeyboardShortcut(KeyCode.Z), new ConfigDescription("Hotkey used to activate quick slot 1.", new AcceptableShortcuts()), order: 920, synchronizedSetting: false),
            OrderedConfigEntry(KeyboardMouseConfigSection, "Quick Slot 2 Hotkey", new KeyboardShortcut(KeyCode.X), new ConfigDescription("Hotkey used to activate quick slot 2.", new AcceptableShortcuts()), order: 910, synchronizedSetting: false),
            OrderedConfigEntry(KeyboardMouseConfigSection, "Quick Slot 3 Hotkey", new KeyboardShortcut(KeyCode.C), new ConfigDescription("Hotkey used to activate quick slot 3.", new AcceptableShortcuts()), order: 900, synchronizedSetting: false),
            OrderedConfigEntry(KeyboardMouseConfigSection, "Quick Slot 4 Hotkey", new KeyboardShortcut(KeyCode.Z, KeyCode.LeftAlt), new ConfigDescription("Hotkey used to activate quick slot 4.", new AcceptableShortcuts()), order: 890, synchronizedSetting: false),
            OrderedConfigEntry(KeyboardMouseConfigSection, "Quick Slot 5 Hotkey", new KeyboardShortcut(KeyCode.X, KeyCode.LeftAlt), new ConfigDescription("Hotkey used to activate quick slot 5.", new AcceptableShortcuts()), order: 880, synchronizedSetting: false),
            OrderedConfigEntry(KeyboardMouseConfigSection, "Quick Slot 6 Hotkey", new KeyboardShortcut(KeyCode.C, KeyCode.LeftAlt), new ConfigDescription("Hotkey used to activate quick slot 6.", new AcceptableShortcuts()), order: 870, synchronizedSetting: false),
            OrderedConfigEntry(KeyboardMouseConfigSection, "Quick Slot 7 Hotkey", new KeyboardShortcut(KeyCode.Alpha1, KeyCode.LeftAlt), new ConfigDescription("Hotkey used to activate quick slot 7.", new AcceptableShortcuts()), order: 860, synchronizedSetting: false),
            OrderedConfigEntry(KeyboardMouseConfigSection, "Quick Slot 8 Hotkey", new KeyboardShortcut(KeyCode.Alpha2, KeyCode.LeftAlt), new ConfigDescription("Hotkey used to activate quick slot 8.", new AcceptableShortcuts()), order: 850, synchronizedSetting: false),
            OrderedConfigEntry(KeyboardMouseConfigSection, "Quick Slot 9 Hotkey", new KeyboardShortcut(KeyCode.Alpha3, KeyCode.LeftAlt), new ConfigDescription("Hotkey used to activate quick slot 9.", new AcceptableShortcuts()), order: 840, synchronizedSetting: false)
        };

        LoadInventoryPanelPositionsFromClientState();
        _pinnedTooltipSlots.SettingChanged += (_, _) => InvalidatePinnedTooltipUi();
        _pinnedTooltipBackgroundAlpha.SettingChanged += (_, _) => RefreshPinnedTooltipBackgrounds();
        _showCraftingHoverTooltip.SettingChanged += (_, _) => OnCraftingHoverTooltipConfigChanged();
        _craftingHoverTooltipBackgroundAlpha.SettingChanged += (_, _) => RefreshCraftingHoverTooltipBackground();
        _inventoryContainerHoverTooltipBackgroundAlpha.SettingChanged += (_, _) => RefreshInventoryContainerHoverTooltipBackground();
        _enableInventoryTrashPanel.SettingChanged += (_, _) => OnInventoryTrashPanelConfigChanged();
        _quickSlotHudFollowsPanel.SettingChanged += (_, _) => OnQuickSlotHudFollowsPanelChanged();

        BindInventoryStateConfigInvalidation();

        _enableGamepadUiScroll = OrderedConfigEntry(ControllerInputConfigSection, "Enable Gamepad UI Scroll", Toggle.On, "Allow gamepad input to emulate InventorySlots UI scrolling while gamepad input is active. Not synced with server.", order: 600, synchronizedSetting: false);
        _gamepadUiScrollSource = OrderedConfigEntry(ControllerInputConfigSection, "Gamepad UI Scroll Source", GamepadUiScrollSource.RightStickY, "Gamepad input used for InventorySlots UI scrolling. RightStickY uses the right stick vertical axis; DPadVertical uses held up/down; RightStickYOrDPadVertical accepts either.", order: 590, synchronizedSetting: false);
        _gamepadUiScrollSensitivity = OrderedConfigEntry(ControllerInputConfigSection, "Gamepad UI Scroll Sensitivity", 6f, new ConfigDescription("Continuous gamepad UI scroll speed multiplier for tooltip panels. Discrete UI actions such as recipe pages still move one step per repeat.", new AcceptableValueRange<float>(0.5f, 20f)), order: 580, synchronizedSetting: false);
        _gamepadUiScrollRepeatDelay = OrderedConfigEntry(ControllerInputConfigSection, "Gamepad UI Scroll Repeat Delay", 0.18f, new ConfigDescription("Delay in seconds between repeated gamepad scroll steps for discrete UI actions such as recipe pages and expandable inventory rows.", new AcceptableValueRange<float>(0.05f, 0.75f)), order: 570, synchronizedSetting: false);
        _gamepadUiScrollDeadzone = OrderedConfigEntry(ControllerInputConfigSection, "Gamepad UI Scroll Deadzone", 0.35f, new ConfigDescription("Minimum gamepad stick magnitude required before InventorySlots treats it as UI scroll input.", new AcceptableValueRange<float>(0.05f, 0.95f)), order: 560, synchronizedSetting: false);
        _enableControllerHotkeys = OrderedConfigEntry(ControllerInputConfigSection, "Enable Controller Hotkeys", Toggle.On, "Allow optional controller actions below to trigger InventorySlots hotkeys. Off disables an action. Not synced with server.", order: 500, synchronizedSetting: false);
        BindInventoryControllerConfig();
        _controllerDPadHotkeyMode = OrderedConfigEntry(ControllerInputConfigSection, "Controller DPad Hotkey Mode", ControllerDPadHotkeyMode.InventoryNavigation, "Controls how InventorySlots should treat DPad controller hotkeys. InventoryNavigation leaves DPad actions for vanilla inventory navigation. Hotkeys allows DPad action configs to fire. HotkeysWhileHoldingModifier only allows them while the Controller DPad Modifier Button is held.", order: 495, synchronizedSetting: false);
        _controllerDPadModifierButton = OrderedControllerHotkeyConfigEntry("Controller DPad Modifier Button", ControllerHotkeyAction.Off, "Controller action held when Controller DPad Hotkey Mode is HotkeysWhileHoldingModifier. Off disables the modifier gate.", order: 493);
        _controllerCraftingGridZoomModifierButton = OrderedControllerHotkeyConfigEntry("Controller Crafting Grid Zoom Modifier Button", ControllerHotkeyAction.JoyLStick, "Hold this controller action while scrolling the Crafting, Appearance or Codex grid to change the grid size. Off disables this controller modifier.", order: 490);
        _controllerPinnedTooltipButton = OrderedControllerHotkeyConfigEntry("Controller Pinned Tooltip Button", ControllerHotkeyAction.Off, "Controller action pressed while hovering an inventory, container, or crafting recipe item to pin or unpin its tooltip. Off disables this controller hotkey.", order: 480);
        _controllerFavoriteModifierButton = OrderedControllerHotkeyConfigEntry("Controller Favorite Modifier Button", ControllerHotkeyAction.Off, "Controller action held while activating an inventory cell or crafting recipe icon to toggle favorite. Off disables this controller modifier.", order: 470);
        _controllerClearCraftingFavoritesButton = OrderedControllerHotkeyConfigEntry("Controller Clear Crafting Favorites Button", ControllerHotkeyAction.Off, "While hovering the favorites icon, clear this character's favorites for the current tab (Craft, Upgrade or Appearance). Off disables this controller hotkey.", order: 460);
        _controllerHotbarSwitchButton = OrderedControllerHotkeyConfigEntry("Controller Hotbar Switch Button", ControllerHotkeyAction.Off, "Controller action pressed to rotate unlocked regular inventory rows. Off disables this controller hotkey.", order: 450);
        _controllerContainerRestockButton = OrderedControllerHotkeyConfigEntry("Controller Container Restock Button", ControllerHotkeyAction.Off, "Controller action held while looking at a container to take stacks into favorite slots from that container and nearby containers. Off disables this controller hotkey.", order: 440);


    }

    private static void BindCharacterTabConfigs()
    {
        var config = _instance.Config;
        foreach (string retiredKey in new[] { "Codex Known Only", "Item Cheat Mouse Button", "Selected Item Background Color" })
            config.Remove(config.Bind(CodexConfigSection, retiredKey, string.Empty).Definition);

        _showCodex = OrderedConfigEntry(CodexConfigSection, "Codex", Toggle.On,
            "Show the Codex tab in the inventory. Applies immediately on this client.",
            order: 910, synchronizedSetting: false);
        _forceCodexKnownOnly = OrderedConfigEntry(CodexConfigSection, "Force Show Only Known", false,
            "Limit the Codex to each character's discoveries. When off, the Codex also shows undiscovered items and unlearned recipes, including recipes hidden by VeiledRecipes in the Crafting tab. The host and server admins can bypass this limit in debug mode.",
            order: 900, synchronizedSetting: true);
        _forceCodexKnownOnly.SettingChanged += (_, _) => RequestCharacterPageRefresh(EncyclopediaTab);
        _enableCodexCheating = OrderedConfigEntry(CodexConfigSection, "Enable Cheating", false,
            "Let the local host or a server admin right-click an item to add a full stack to their inventory, or another prefab to spawn it in front of them.",
            order: 890, synchronizedSetting: false);
        _codexLookupKey = OrderedConfigEntry(CodexConfigSection, "Open Hovered Prefab", new KeyboardShortcut(KeyCode.F7),
            new ConfigDescription("Open the Codex entry for the prefab under the pointer. While the Codex is open, point at a player inventory or container slot. VNEI takes priority if both lookup shortcuts are pressed.", new AcceptableShortcuts()),
            order: 880, synchronizedSetting: false);
        BindCodexInputConfig();
        _itemBrowserGridScrollMode = OrderedConfigEntry(CodexConfigSection, "Codex Grid Scroll Mode", CraftingScrollMode.Page,
            "Scroll the catalog, recipe details, or route icons by one row or one visible page per wheel step. Applies immediately on this client.",
            order: 850, synchronizedSetting: false);
        _showCodexSortDividers = OrderedConfigEntry(CodexConfigSection, "Show Codex Sort Dividers", SortDividerMode.On,
            SortDividerOptions + " In Mod sorting, lines mark changes of source mod. Both enabled modes also separate multi-row detail routes. A light blue line separates expanded upgrades from the next visible recipe. Client setting.", order: 840, synchronizedSetting: false);
        _showCodexSortDividers.SettingChanged += (_, _) => RequestCharacterPageRefresh(EncyclopediaTab);
        var useBlacklist = OrderedConfigEntry(CodexConfigSection, "Use Item Blacklist", true,
            "Hide the prefab IDs listed in codex.yml when browsing the Codex and its recipe routes. YAML and icon exports include these prefabs.",
            order: 830, synchronizedSetting: false);
        EncyclopediaCatalog.SetBlacklistEnabled(useBlacklist.Value);
        useBlacklist.SettingChanged += (_, _) =>
        {
            EncyclopediaCatalog.SetBlacklistEnabled(useBlacklist.Value);
            RequestCharacterPageRefresh(EncyclopediaTab);
        };

        BindNativeTransmogConfig();

        _showStatsTab = OrderedConfigEntry(StatsConfigSection, "Show Stats Tab", Toggle.On,
            "Show the Stats tab in the inventory, including the Path of Valheiman stats page when available. Applies immediately on this client.",
            order: 910, synchronizedSetting: false);
        _statsScrollMode = OrderedConfigEntry(StatsConfigSection, "Stats Scroll Mode", CraftingScrollMode.Row,
            "Scroll the Stats panel by one row or one visible page per wheel step. Applies immediately on this client.",
            order: 900, synchronizedSetting: false);
        _statsBreakdownKey = OrderedConfigEntry(StatsConfigSection, "Show Calculation Details Hotkey", new KeyboardShortcut(KeyCode.LeftShift),
            new ConfigDescription("Hold this shortcut while hovering over a stat to see its sources. Either Shift key works with the default binding.", new AcceptableShortcuts()),
            order: 890, synchronizedSetting: false);
        _statsBreakdownKey.SettingChanged += (_, _) => RequestCharacterPageRefresh(StatsTab);
    }

    private static void BindInventoryStateConfigInvalidation()
    {
        AddInventoryStateConfigInvalidation(_progressiveRowsEnabled);
        AddInventoryStateConfigInvalidation(_maxExtraRows);
        foreach (ConfigEntry<string> entry in _rowUnlockItems)
        {
            AddInventoryStateConfigInvalidation(entry);
        }

        AddSlotDefinitionConfigInvalidation(_quickSlotRows);
        AddInventoryStateConfigInvalidation(_quickSlotProgressionEnabled);
        foreach (ConfigEntry<string> entry in _quickSlotRowUnlockItems)
        {
            AddInventoryStateConfigInvalidation(entry);
        }

        AddInventoryStateConfigInvalidation(_equipmentSlotProgressionEnabled);
    }

    private static void AddInventoryStateConfigInvalidation<T>(ConfigEntry<T> entry)
    {
        entry.SettingChanged += (_, _) => RequestLocalInventoryState(InventoryStateEnsureReason.ConfigChanged, InventoryStateAuditLevel.FullIntegrity);
    }

    private static void AddSlotDefinitionConfigInvalidation<T>(ConfigEntry<T> entry)
    {
        entry.SettingChanged += (_, _) =>
        {
            RebuildSlotDefinitions();
            RequestLocalInventoryState(InventoryStateEnsureReason.ConfigChanged, InventoryStateAuditLevel.FullIntegrity);
        };
    }

    private sealed class AcceptableShortcuts : AcceptableValueBase
    {
        public AcceptableShortcuts()
            : base(typeof(KeyboardShortcut))
        {
        }

        public override object Clamp(object value) => value;
        public override bool IsValid(object value) => true;
        public override string ToDescriptionString() => $"# Acceptable values: {string.Join(", ", UnityInput.Current.SupportedKeyCodes)}";
    }

    private sealed class ConfigurationManagerAttributes
    {
        public int? CategoryOrder { get; set; }
        public int? Order { get; set; }
        public bool? Browsable { get; set; }
        public Action<ConfigEntryBase>? CustomDrawer { get; set; }
    }
}
