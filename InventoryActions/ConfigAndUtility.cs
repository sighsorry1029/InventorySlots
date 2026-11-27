using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using InventoryLocalization;
using ServerSync;
using UnityEngine;
using ItemData = ItemDrop.ItemData;

namespace InventoryActions;

public sealed partial class InventoryActionsPlugin
{
    private enum SortButtonSide
    {
        [ConfigChoice("value_right", "Right")] Right,
        [ConfigChoice("value_left", "Left")] Left
    }
    // Valheim 1.0 changed this private notification to a two-argument method.
    // Native MoveItemToThis handles acquisition/cheat notifications itself;
    // these flushes preserve the previous no-argument notification semantics.
    private static readonly Action<Inventory, bool, bool> InventoryChanged =
        AccessTools.MethodDelegate<Action<Inventory, bool, bool>>(
            AccessTools.DeclaredMethod(typeof(Inventory), "Changed", new[] { typeof(bool), typeof(bool) }));

    private static void NotifyInventoryChanged(Inventory inventory) => InventoryChanged(inventory, false, false);

    private static readonly ConfigSync ConfigSync = new(ModGUID)
    {
        DisplayName = ModName,
        CurrentVersion = ModVersion,
        MinimumRequiredVersion = ModVersion,
        ModRequired = false
    };

    private static ConfigEntry<Toggle> _serverConfigLocked = null!;
    private static ConfigEntry<Toggle> _enableInventoryTrashPanel = null!;
    private static ConfigEntry<float> _areaQuickStackRange = null!;
    private static ConfigEntry<float> _areaRestockRange = null!;
    private static ConfigEntry<Toggle> _containerActionSuccessFx = null!;
    private static ConfigEntry<KeyboardShortcut> _favoriteModifierKey = null!;
    private static ConfigEntry<KeyboardShortcut> _containerRestockKey = null!;
    private static ConfigEntry<SortButtonSide> _sortButtonSide = null!;
    private static ConfigEntry<string> _sortButtonPositionOffset = null!;
    private static string? _cachedSortButtonPositionOffsetText;
    private static Vector2 _cachedSortButtonPositionOffset;
    private static ConfigEntry<string> _restockTargetStackLimitsConfig = null!;
    private static ConfigEntry<int> _defaultRestockPercent = null!;
    private static ConfigEntry<Toggle> _restockLeaveOneItem = null!;
    private static ConfigEntry<string> _autoPickupExcludedItemsConfig = null!;
    private static bool CanShowItemRules(InventoryGui gui) => true;
    private static readonly Color FavoriteBorderColor = new(0.1f, 0.55f, 1f, 0.95f);
    private static readonly char[] ButtonPositionOffsetSeparators = { ' ', '\t', '\r', '\n', ':', '=', ',', ';', '(', ')', '[', ']' };
    private static readonly Dictionary<string, ButtonPositionOffsetEditorState> ButtonPositionOffsetEditorStates = new(StringComparer.Ordinal);

    private static void BindConfigs()
    {
        _serverConfigLocked = ConfigEntry(GeneralConfigSection, "Lock Configuration", Toggle.On, "When enabled, only server admins can modify this mod's synced configuration.");
        _ = ConfigSync.AddLockingConfigEntry(_serverConfigLocked);

        _enableInventoryTrashPanel = ConfigEntry(GeneralConfigSection, "Enable Inventory Trash Panel", Toggle.On, "Allows players to delete items from their inventory using the Trash button. Each player can configure the deletion confirmation.");
        _areaQuickStackRange = ConfigEntry(GeneralConfigSection, "Area Quick Stack Range", 30f, new ConfigDescription("Range in meters for hover Area Quick Stack. Set to 0 to disable area quick stack. The opened-container Place stacks button only uses the current container.", new AcceptableValueRange<float>(0f, 50f)));
        _areaRestockRange = ConfigEntry(GeneralConfigSection, "Area Take Stacks Range", 30f, new ConfigDescription("Range in meters for hover Area Take Stacks. Set to 0 to disable area take stacks. The opened-container Take stacks button only uses the current container.", new AcceptableValueRange<float>(0f, 50f)));

        _favoriteModifierKey = ConfigEntry(ClientConfigSection, "Favorite Modifier Key", new KeyboardShortcut(KeyCode.LeftAlt), new ConfigDescription(
            "Hold this and left-click a player inventory cell to toggle that favorite slot. Alt accepts both LeftAlt and RightAlt.",
            new AcceptableShortcuts(),
            new ConfigurationManagerAttributes { Order = 900 }),
            synchronizedSetting: false);
        _containerRestockKey = ConfigEntry(ClientConfigSection, "Container Restock Key", new KeyboardShortcut(KeyCode.E, KeyCode.LeftAlt), new ConfigDescription(
            "Hold this while hovering a container to take stacks into favorite slots from that container and nearby containers. Alt accepts both LeftAlt and RightAlt.",
            new AcceptableShortcuts(),
            new ConfigurationManagerAttributes { Order = 890 }),
            synchronizedSetting: false);
        _containerActionSuccessFx = ConfigEntry(
            ClientConfigSection,
            "Container Action Success FX",
            Toggle.On,
            new ConfigDescription(
                "Enables transient chest-unlock success effects for hover hold area quick stack/restock. Shows VFX at up to 10 changed containers and plays the SFX once at the interacted container. Nearby players who also enable this setting see the current action, but effects are not saved or replayed for later arrivals. Opened-container buttons do not spawn effects. Not synced with server.",
                null,
                new ConfigurationManagerAttributes { Order = 870 }),
            synchronizedSetting: false);
        _sortButtonSide = ConfigEntry(ClientConfigSection, "Sort Button Side", SortButtonSide.Left,
            new ConfigDescription("Place the player inventory and container sort buttons on the Left or Right edge. Applies immediately. Sort Button Position adds an extra offset to the player button on the selected side.",
                null, new ConfigurationManagerAttributes { Order = 850 }), synchronizedSetting: false);
        _sortButtonSide.SettingChanged += OnSortButtonSideChanged;
        _sortButtonPositionOffset = ConfigEntry(
            ClientConfigSection,
            "Sort Button Position",
            "x: 0 y: 0",
            new ConfigDescription(
                "Client-only position offset for the player inventory sort button, relative to the selected Sort Button Side. Format: x: 0 y: 0. Positive x moves right; positive y moves up.",
                null,
                new ConfigurationManagerAttributes
                {
                    Order = 840,
                    CustomDrawer = DrawButtonPositionOffsetConfig
                }),
            synchronizedSetting: false);
        _restockButtonMode = ConfigEntry(InventoryButtonsConfigSection, "Restock Button", InventoryButtonMode.On,
            new ConfigDescription(RuleButtonModeDescription, null, new ConfigurationManagerAttributes { Order = 900 }), synchronizedSetting: false);
        _autoPickupButtonMode = ConfigEntry(InventoryButtonsConfigSection, "Auto Pickup Exclude Button", InventoryButtonMode.On,
            new ConfigDescription(RuleButtonModeDescription, null, new ConfigurationManagerAttributes { Order = 870 }), synchronizedSetting: false);
        _trashButtonMode = ConfigEntry(InventoryButtonsConfigSection, "Trash Button", InventoryButtonMode.On,
            new ConfigDescription(TrashButtonModeDescription, null, new ConfigurationManagerAttributes { Order = 850 }), synchronizedSetting: false);
        _confirmTrashDeletion = ConfigEntry(InventoryButtonsConfigSection, "Confirm Trash Deletion", Toggle.On,
            new ConfigDescription(ConfirmTrashDeletionDescription, null, new ConfigurationManagerAttributes { Order = 845 }), synchronizedSetting: false);
        _showRuleTooltips = ConfigEntry(InventoryButtonsConfigSection, "Show Rule Tooltips", Toggle.On,
            new ConfigDescription("Show hover help for the Trash button, controls in the Restock targets and Auto pickup exclusions panels, and restock-entry controls in F1. Applies immediately. Item information tooltips and Configuration Manager setting descriptions remain available.",
                null, new ConfigurationManagerAttributes { Order = 840 }), synchronizedSetting: false);
        _showRuleTooltips.SettingChanged += RefreshRuleTooltipVisibility;
        _itemRulePanelScrollMode = ConfigEntry(InventoryButtonsConfigSection, "Item Rule Panel Scroll Mode", ItemRulePanelScrollMode.Row,
            new ConfigDescription(ItemRulePanelScrollModeDescription, null,
                new ConfigurationManagerAttributes { Order = 830 }), synchronizedSetting: false);
        BindItemRuleDisplayOrder();
        _featureGuideState = ConfigEntry(ClientConfigSection, "Feature Guide State", FeatureGuideState.Expanded,
            new ConfigDescription(FeatureGuideStateDescription, null,
                new ConfigurationManagerAttributes { Order = 800 }), synchronizedSetting: false);
        _featureGuideState.SettingChanged += OnFeatureGuideStateChanged;
        _featureGuideToggleKey = ConfigEntry(ClientConfigSection, "Toggle Feature Guide Key", new KeyboardShortcut(KeyCode.F6),
            new ConfigDescription(FeatureGuideToggleKeyDescription, new AcceptableShortcuts(),
                new ConfigurationManagerAttributes { Order = 790 }), synchronizedSetting: false);
        _restockLeaveOneItem = ConfigEntry(InventoryButtonsConfigSection, "Restock Leave One Item", Toggle.On,
            new ConfigDescription("Client-only: favorite restock (Alt+E by default) leaves one item of each kind in each source container so it remains a quick-stack destination. Counts all stacks with the same internal item name together. A container with only one remaining item cannot supply it. Off allows restock to take the last item. Does not affect Take stacks, Take All, or manual moves. Changes apply to subsequent transfers immediately.",
                null, new ConfigurationManagerAttributes { Order = 880 }), synchronizedSetting: false);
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
        _autoPickupExcludedItemsConfig = ConfigEntry(InventoryButtonsConfigSection, "Auto Pickup Excluded Items", "",
            new ConfigDescription("Client-only automatic pickup rules, separated by commas, semicolons or new lines. A prefab name such as Wood excludes it from automatic pickup; Wood | On is equivalent. Wood | Off keeps the item listed but allows automatic pickup. The panel checkbox controls this state. Empty preserves normal pickup. Manual E pickup remains available. Applies to all characters using this config; does not delete items or change restock rules.",
                null, new ConfigurationManagerAttributes { Order = 860 }), synchronizedSetting: false);
        _autoPickupExcludedItemsConfig.SettingChanged += RefreshAutoPickupExclusions;
        RefreshAutoPickupExclusions(null, EventArgs.Empty);

        // Configuration Manager preserves the order in which sections first appear.
        BindInventoryControllerConfig();
    }

    private static ConfigEntry<T> ConfigEntry<T>(string group, string name, T value, string description, bool synchronizedSetting = true)
    {
        return ConfigEntry(group, name, value, new ConfigDescription(description), synchronizedSetting);
    }

    private static ConfigEntry<T> ConfigEntry<T>(string group, string name, T value, ConfigDescription description, bool synchronizedSetting = true)
    {
        ConfigDescription extendedDescription = LocalizedConfigDescription.Create(group, name, description, synchronizedSetting);
        ConfigEntry<T> configEntry = _instance.Config.Bind(group, name, value, extendedDescription);
        ConfigSync.AddConfigEntry(configEntry).SynchronizedConfig = synchronizedSetting;
        return configEntry;
    }

    private static Vector2 GetSortButtonPositionOffset() => GetConfiguredButtonPositionOffset(
        _sortButtonPositionOffset, ref _cachedSortButtonPositionOffsetText, ref _cachedSortButtonPositionOffset);

    private static Vector2 GetConfiguredButtonPositionOffset(
        ConfigEntry<string>? entry, ref string? cachedText, ref Vector2 cachedOffset)
    {
        if (entry == null)
        {
            return Vector2.zero;
        }

        string? raw = entry.Value;
        if (!string.Equals(raw, cachedText, StringComparison.Ordinal))
        {
            cachedOffset = TryParseButtonPositionOffset(raw, out Vector2 offset) ? offset : Vector2.zero;
            cachedText = raw;
        }

        return cachedOffset;
    }

    private static bool TryParseButtonPositionOffset(string? raw, out Vector2 offset)
    {
        offset = Vector2.zero;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return true;
        }

        string normalized = raw!.ToLowerInvariant().Replace('x', ' ').Replace('y', ' ');
        string[] values = normalized.Split(ButtonPositionOffsetSeparators, StringSplitOptions.RemoveEmptyEntries);
        if (values.Length < 2 ||
            !float.TryParse(values[0], NumberStyles.Float, CultureInfo.InvariantCulture, out float x) ||
            !float.TryParse(values[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float y))
        {
            return false;
        }

        offset = new Vector2(x, y);
        return true;
    }

    private static void DrawButtonPositionOffsetConfig(ConfigEntryBase entry)
    {
        string key = $"{entry.Definition.Section}/{entry.Definition.Key}";
        if (!ButtonPositionOffsetEditorStates.TryGetValue(key, out ButtonPositionOffsetEditorState state))
        {
            state = new ButtonPositionOffsetEditorState();
            ButtonPositionOffsetEditorStates[key] = state;
        }

        string currentValue = entry.BoxedValue as string ?? "";
        if (!string.Equals(currentValue, state.LastEntryValue, StringComparison.Ordinal))
        {
            if (TryParseButtonPositionOffset(currentValue, out Vector2 offset))
            {
                state.X = FormatButtonPositionOffsetValue(offset.x);
                state.Y = FormatButtonPositionOffsetValue(offset.y);
            }

            state.LastEntryValue = currentValue;
        }

        GUILayout.BeginHorizontal();
        GUILayout.Label("x", GUILayout.Width(12f));
        string nextX = FilterSignedFloatText(GUILayout.TextField(state.X, GUILayout.Width(70f)));
        GUILayout.Label("y", GUILayout.Width(12f));
        string nextY = FilterSignedFloatText(GUILayout.TextField(state.Y, GUILayout.Width(70f)));
        GUILayout.FlexibleSpace();
        GUILayout.EndHorizontal();

        if (string.Equals(nextX, state.X, StringComparison.Ordinal) &&
            string.Equals(nextY, state.Y, StringComparison.Ordinal))
        {
            return;
        }

        state.X = nextX;
        state.Y = nextY;
        if (!TryParseButtonPositionOffsetValue(state.X, out float x) ||
            !TryParseButtonPositionOffsetValue(state.Y, out float y))
        {
            return;
        }

        string nextValue = $"x: {FormatButtonPositionOffsetValue(x)} y: {FormatButtonPositionOffsetValue(y)}";
        state.LastEntryValue = nextValue;
        if (!string.Equals(currentValue, nextValue, StringComparison.Ordinal))
        {
            entry.BoxedValue = nextValue;
        }
    }

    private static bool TryParseButtonPositionOffsetValue(string value, out float result) =>
        float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out result);

    private static string FormatButtonPositionOffsetValue(float value) =>
        value.ToString("0.###", CultureInfo.InvariantCulture);

    private static string FilterSignedFloatText(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return "";
        }

        return new string(value.Where(c => char.IsDigit(c) || c == '-' || c == '+' || c == '.').ToArray());
    }

    private sealed class ButtonPositionOffsetEditorState
    {
        public string LastEntryValue { get; set; } = "";
        public string X { get; set; } = "0";
        public string Y { get; set; } = "0";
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
        public bool? Browsable { get; set; }
        public int? CategoryOrder { get; set; }
        public int? Order { get; set; }
        public Action<ConfigEntryBase>? CustomDrawer { get; set; }
    }

    private static bool IsUnityNull(UnityEngine.Object? obj)
    {
        return obj == null;
    }

    private static bool IsOutOfBounds(Inventory inventory, Vector2i pos)
    {
        return inventory == null || pos.x < 0 || pos.y < 0 || pos.x >= inventory.GetWidth() || pos.y >= inventory.GetHeight();
    }

    private static Inventory? GetPlayerInventory(Player? player)
    {
        return player != null ? ((Humanoid)player).GetInventory() : null;
    }

    private static bool IsPlayerInventory(Player? player, Inventory? inventory)
    {
        return player != null && inventory != null && inventory == GetPlayerInventory(player);
    }

    private static bool CanFavoriteCell(Inventory inventory, Vector2i pos)
    {
        return IsSupportedPlayerCell(inventory, pos);
    }

    private static bool CanTrashCell(Inventory inventory, Vector2i pos)
    {
        return IsRegularPlayerCell(inventory, pos) && !IsPathOfValheimanProtectedCell(inventory, pos);
    }

    private static bool IsSupportedPlayerCell(Inventory inventory, Vector2i pos)
    {
        return !IsOutOfBounds(inventory, pos) && pos.y < GetRegularPlayerRowsOrInventoryHeight(inventory);
    }

    private static bool IsRegularPlayerCell(Inventory inventory, Vector2i pos)
    {
        return IsSupportedPlayerCell(inventory, pos) && pos.y > 0;
    }

    private static bool IsRegularActionItem(Inventory inventory, ItemData item)
    {
        return item?.m_shared != null && IsRegularPlayerCell(inventory, item.m_gridPos) &&
               !IsPathOfValheimanProtectedCell(inventory, item.m_gridPos);
    }

    private static int GetRegularPlayerRowsOrInventoryHeight(Inventory? inventory)
    {
        if (_povPresent && TryGetPathOfValheimanRows(inventory, out int povRows)) return povRows;
        int rows = Mathf.Max(1, inventory != null ? inventory.GetHeight() : VanillaPlayerRows);
        System.Func<int>? getVisibleRows = _equipmentAndQuickSlotsVisibleRows;
        if (getVisibleRows != null)
        {
            try
            {
                return Mathf.Clamp(getVisibleRows(), 1, rows);
            }
            catch (Exception error)
            {
                // Disable the failed delegate so player-grid refreshes do not throw or log each frame.
                _equipmentAndQuickSlotsVisibleRows = null;
                Log.LogWarning($"EquipmentAndQuickSlots visible-row lookup failed: {error.Message}");
                return rows;
            }
        }

        System.Func<Inventory, int, int>? getAzuEpiSlotIndex = _azuEpiGetSlotGridLinearIndex;
        if (inventory == null || getAzuEpiSlotIndex == null)
        {
            return rows;
        }

        try
        {
            int width = Mathf.Max(1, inventory.GetWidth());
            int firstSpecialSlot = getAzuEpiSlotIndex(inventory, 0);
            long cellCount = (long)width * rows;

            // AzuEPI returns -1 when it has no registered slots, and returns the
            // first index beyond the inventory while its equipment row is disabled.
            return firstSpecialSlot >= 0 && firstSpecialSlot < cellCount
                ? Mathf.Clamp(firstSpecialSlot / width, 1, rows)
                : rows;
        }
        catch (Exception error)
        {
            _azuEpiGetSlotGridLinearIndex = null;
            Log.LogWarning($"AzuExtendedPlayerInventory slot-boundary lookup failed: {error.Message}");
            return rows;
        }
    }

    private static bool HasNoCustomData(ItemData item)
    {
        return item.m_customData == null || item.m_customData.Count == 0;
    }

    private static bool CanUseContainerActionStacking(ItemData item)
    {
        // Native transfers preserve owner hooks. Occupied targets still require
        // pair compatibility; unknown metadata must match exactly.
        return item?.m_shared != null;
    }

    private static string GetPlayerId(Player player)
    {
        PlayerProfile? profile = Game.instance?.GetPlayerProfile();
        return profile != null ? profile.GetPlayerID().ToString() : player.GetPlayerID().ToString();
    }

    private static string GetLocalizedItemName(ItemData item)
    {
        string name = item?.m_shared?.m_name ?? "";
        return Localization.instance != null ? Localization.instance.Localize(name) : name;
    }

    private static void ShowContainerActionResult(Player player, string actionToken, string actionFallback, int moved)
    {
        if (player == null)
        {
            return;
        }

        string action = LocalizeUi(actionToken, actionFallback);
        string format = LocalizeUi("$inventoryactions_action_result_format", "{action}: {count}");
        string message = format
            .Replace("{action}", action)
            .Replace("{count}", moved.ToString());
        player.Message(MessageHud.MessageType.Center, message, 0, null);
    }

    private static bool ShouldBlockGlobalHotkeys(Player? player = null)
    {
        if (player != null && (player.m_isLoading || ((Character)player).InCutscene()))
        {
            return true;
        }

        if (Chat.instance != null && !IsUnityNull(Chat.instance) && Chat.instance.HasFocus())
        {
            return true;
        }

        if (global::Console.IsVisible() ||
            TextInput.IsVisible() ||
            Menu.IsVisible() ||
            Minimap.IsOpen() ||
            Minimap.InTextInput() ||
            StoreGui.IsVisible() ||
            GameCamera.InFreeFly())
        {
            return true;
        }

        if (TextViewer.instance != null && !IsUnityNull(TextViewer.instance) && TextViewer.instance.IsVisible())
        {
            return true;
        }

        return ZNet.instance != null && !IsUnityNull(ZNet.instance) && ZNet.instance.InPasswordDialog();
    }

    private static bool IsShortcutHeldAllowingAltPair(KeyboardShortcut shortcut)
    {
        if (shortcut.MainKey == KeyCode.None || !AreShortcutModifiersHeldAllowingAltPair(shortcut))
        {
            return false;
        }

        return IsShortcutMainKeyHeldAllowingAltPair(shortcut);
    }

    private static bool AreShortcutModifiersHeldAllowingAltPair(KeyboardShortcut shortcut)
    {
        foreach (KeyCode modifier in shortcut.Modifiers)
        {
            if (!IsShortcutModifierHeldAllowingAltPair(modifier))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsShortcutModifierHeldAllowingAltPair(KeyCode key)
    {
        if (key is KeyCode.LeftAlt or KeyCode.RightAlt)
        {
            return Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt);
        }

        return Input.GetKey(key);
    }

    private static bool IsShortcutMainKeyHeldAllowingAltPair(KeyboardShortcut shortcut)
    {
        if (shortcut.MainKey is KeyCode.LeftAlt or KeyCode.RightAlt)
        {
            return Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt);
        }

        return Input.GetKey(shortcut.MainKey);
    }

    private static string GetShortcutDisplayText(KeyboardShortcut shortcut)
    {
        if (shortcut.MainKey == KeyCode.None)
        {
            return "";
        }

        IEnumerable<string> parts = shortcut.Modifiers
            .Select(GetShortcutKeyDisplayText)
            .Concat(new[] { GetShortcutKeyDisplayText(shortcut.MainKey) })
            .Where(part => !string.IsNullOrWhiteSpace(part));
        return string.Join("+", parts);
    }

    private static string GetShortcutKeyDisplayText(KeyCode key)
    {
        string text = key.ToString();
        if (text.StartsWith("Alpha", StringComparison.Ordinal))
        {
            return text.Substring("Alpha".Length);
        }

        return key switch
        {
            KeyCode.None => "",
            KeyCode.LeftAlt or KeyCode.RightAlt => "Alt",
            KeyCode.LeftControl or KeyCode.RightControl => "Ctrl",
            KeyCode.LeftShift or KeyCode.RightShift => "Shift",
            KeyCode.Mouse0 => "M1",
            KeyCode.Mouse1 => "M2",
            KeyCode.Mouse2 => "M3",
            KeyCode.Mouse3 => "M4",
            KeyCode.Mouse4 => "M5",
            KeyCode.Mouse5 => "M6",
            KeyCode.Mouse6 => "M7",
            KeyCode.Space => "Spc",
            KeyCode.Escape => "Esc",
            KeyCode.Return => "Enter",
            _ => text
        };
    }
}
