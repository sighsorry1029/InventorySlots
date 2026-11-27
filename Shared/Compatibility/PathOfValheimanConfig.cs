using BepInEx.Configuration;

#if INVENTORY_SLOTS
namespace InventorySlots;
public sealed partial class InventorySlotsPlugin
#else
namespace InventoryActions;
public sealed partial class InventoryActionsPlugin
#endif
{
    private const string CompatibilitiesConfigSection = "99 - Compatibilities";
    private static ConfigEntry<Toggle> _requirePovTidyPack = null!;
#if INVENTORY_SLOTS
    private static ConfigEntry<Toggle> _requirePovBoundGear = null!;
    private static ConfigEntry<Toggle> _enablePovStationSalvage = null!;
    private static bool PovStationSalvageEnabled => _enablePovStationSalvage?.Value != Toggle.Off;
    private static void OnPovStationSalvageChanged(object? sender, System.EventArgs args) => RequestPathOfValheimanStationSalvageRefresh();
#endif

    private static void BindCompatibilityConfigs()
    {
        _requirePovTidyPack = ConfigEntry(CompatibilitiesConfigSection, "Require PoV Tidy Pack", Toggle.On,
            new ConfigDescription("With Path of Valheiman installed, require Tidy Pack to sort the player inventory and use nearby Quick Stack. Off allows both actions under the usual inventory and container rules.",
                null, new ConfigurationManagerAttributes { CategoryOrder = -99, Order = 100 }), synchronizedSetting: true);
#if INVENTORY_SLOTS
        _requirePovBoundGear = ConfigEntry(CompatibilitiesConfigSection, "Require PoV Bound Gear", Toggle.On,
            new ConfigDescription("With Path of Valheiman installed, require Bound Gear to keep items matching the YAML KeepOnDeath list. Off applies the list whenever Enable Death Keep Rules is On.",
                null, new ConfigurationManagerAttributes { CategoryOrder = -99, Order = 90 }), synchronizedSetting: true);
        _enablePovStationSalvage = ConfigEntry(CompatibilitiesConfigSection, "Enable PoV Station Salvage", Toggle.On,
            new ConfigDescription("Allow Path of Valheiman salvage at eligible crafting stations, including its inventory shortcut. Rune Carver disenchanting and enchanting have their own rules.",
                null, new ConfigurationManagerAttributes { CategoryOrder = -99, Order = 80 }), synchronizedSetting: true);
        _enablePovStationSalvage.SettingChanged += OnPovStationSalvageChanged;
#endif
    }
}
