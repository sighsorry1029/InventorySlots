using System;
using System.Collections.Generic;
using BepInEx.Configuration;

#if INVENTORY_SLOTS
namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
#else
namespace InventoryActions;

public sealed partial class InventoryActionsPlugin
#endif
{
    private static ConfigEntry<string> _restockDisplayOrder = null!;
    private static ConfigEntry<string> _autoPickupDisplayOrder = null!;

    private static void BindItemRuleDisplayOrder()
    {
        ConfigDescription description = new("Saved row order in the inventory panel. Updated when rows are dragged.",
            null, new ConfigurationManagerAttributes { Browsable = false });
        _restockDisplayOrder = ConfigEntry(InventoryButtonsConfigSection, "Restock Targets Display Order", "",
            description, synchronizedSetting: false);
        _autoPickupDisplayOrder = ConfigEntry(InventoryButtonsConfigSection, "Auto Pickup Exclusions Display Order", "",
            description, synchronizedSetting: false);
    }

    private static void ApplyItemRuleDisplayOrder(bool restock, List<ItemRuleConfigCore.Entry> visible) =>
        ItemRuleConfigCore.ApplyDisplayOrder(visible, restock, (restock ? _restockDisplayOrder : _autoPickupDisplayOrder).Value);

    private static bool SaveItemRuleDisplayOrder(bool restock, IReadOnlyList<ItemRuleConfigCore.Entry> orderedRows, bool onlyIfCustomized = false)
    {
        ConfigEntry<string> setting = restock ? _restockDisplayOrder : _autoPickupDisplayOrder;
        string previous = setting.Value;
        if (onlyIfCustomized && previous.Length == 0) return true;
        string next = ItemRuleConfigCore.WriteDisplayOrder(orderedRows, restock);
        if (next == previous) return true;
        try { return ItemRuleConfigStore.Save(setting, previous, next); }
        catch (Exception error)
        {
            Log.LogWarning("Could not save item rule display order: " + error.Message);
            return false;
        }
    }
}
