using BepInEx.Configuration;
using UnityEngine;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    private static ConfigEntry<int> _craftingRecipeGridSize = null!;
    private static ConfigEntry<CraftingViewMode> _craftingViewMode = null!;
    private static ConfigEntry<CraftingScrollMode> _craftingGridScrollMode = null!;
    private static ConfigEntry<CraftingScrollMode> _craftingListScrollMode = null!;
    private static ConfigEntry<KeyboardShortcut> _craftingRecipeGridZoomModifier = null!;
    private static ConfigEntry<KeyboardShortcut> _craftingClearFavoritesKey = null!;
    private static ConfigEntry<Toggle> _showCraftingRecipeGridZoomHint = null!;
    private static ConfigEntry<SortDividerMode> _showCraftingSortDividers = null!;
    private const string SortDividerOptions = "Off hides the green lines. With Group sorting, Groups separates swords from axes. On also separates variants such as one-handed swords and greatswords. Both enabled modes show tier changes with Tier sorting.";
    private static ConfigEntry<CraftingRecipeSortMode> _craftingRecipeSortMode = null!;
    private static ConfigEntry<Color> _craftingRecipeCraftableBackgroundColor = null!;

    private static void BindCraftingClientConfigs()
    {
        // BepInEx writes unbound keys back to existing cfg files. Claim and remove
        // these two retired entries before the normal startup save.
        var config = _instance.Config;
        foreach (string key in new[] { "Show Crafting Grid Item Names", "Merge Favorite Outlines" })
        {
            var retired = config.Bind(CraftingConfigSection, key, string.Empty);
            config.Remove(retired.Definition);
        }

        _craftingViewMode = ConfigEntry(CraftingConfigSection, "Crafting View Mode", CraftingViewMode.List,
            new ConfigDescription(
                "View selected by the Grid/List button in the crafting panel. Applies live to Craft, Upgrade, Jewelcrafting Socket, and Recycle N Reclaim. Saved locally and not synced with server.",
                null,
                new ConfigurationManagerAttributes { Browsable = false }),
            synchronizedSetting: false);
        _craftingViewMode.SettingChanged += OnCraftingViewModeChanged;
        _craftingGridScrollMode = OrderedConfigEntry(CraftingConfigSection, "Crafting Grid Scroll Mode", CraftingScrollMode.Row, "Scroll distance per wheel step in the crafting Grid view: Row moves one row; Page moves the number of rows currently visible. Applies live to InventorySlots-managed crafting tabs. Not synced with server.", order: 1000, synchronizedSetting: false);
        _craftingListScrollMode = OrderedConfigEntry(CraftingConfigSection, "Crafting List Scroll Mode", CraftingScrollMode.Page, "Scroll distance per wheel step in the crafting List view: Row moves one row; Page moves the number of rows currently visible. Item details scroll independently. Applies live to InventorySlots-managed crafting tabs. Not synced with server.", order: 990, synchronizedSetting: false);
        _craftingRecipeGridSize = ConfigEntry(
            CraftingConfigSection,
            "Crafting Recipe Grid Size",
            6,
            new ConfigDescription(
                "Number of columns in the Crafting grid. Change it with the grid zoom controls.",
                new AcceptableValueRange<int>(CraftingRecipeGridMinDimension, CraftingRecipeGridMaxDimension),
                new ConfigurationManagerAttributes { Browsable = false }),
            synchronizedSetting: false);
        _showCraftingRecipeGridZoomHint = OrderedConfigEntry(CraftingConfigSection, "Show Crafting Recipe Grid Zoom Hint", Toggle.On, "Show the configured zoom modifier and wheel hint on the Crafting, Appearance and Codex grids. Client setting.", order: 980, synchronizedSetting: false);
        _showCraftingSortDividers = OrderedConfigEntry(CraftingConfigSection, "Show Crafting Sort Dividers", SortDividerMode.Groups,
            SortDividerOptions + " Applies to Grid and List in Craft, Upgrade, and compatible crafting tabs. Client setting.", order: 974, synchronizedSetting: false);
        _showCraftingSortDividers.SettingChanged += (_, _) => CraftingController.MarkRecipeGridDirty();
        _craftingRecipeGridSize.SettingChanged += (_, _) =>
        {
            CraftingController.MarkRecipeGridLayoutDirty();
        };

        _craftingRecipeSortMode = ConfigEntry(
            CraftingConfigSection,
            "Crafting Recipe Sort Mode",
            CraftingRecipeSortMode.TierThenGroup,
            new ConfigDescription(
                "Sorting mode selected by the crafting station recipe grid buttons.",
                null,
                new ConfigurationManagerAttributes { Browsable = false }),
            synchronizedSetting: false);
        _craftingRecipeSortMode.SettingChanged += (_, _) =>
        {
            CraftingController.ResetSortModeButtonsStamp();
            InvalidateCraftingRecipeView();
        };

        _craftingRecipeCraftableBackgroundColor = OrderedConfigEntry(CraftingConfigSection, "Craftable Recipe Background Color", CraftingRecipeDefaultCraftableBackgroundColor, "Advanced color for recipe grid cells that can currently be crafted. Not synced with server.", order: 970, synchronizedSetting: false);
        _craftingRecipeCraftableBackgroundColor.SettingChanged += (_, _) => CraftingController.MarkRecipeGridLayoutDirty();
    }

    private static void OnCraftingViewModeChanged(object? sender, System.EventArgs args)
    {
        CraftingController.MarkRecipeGridLayoutDirty();
        ResetCraftingFrameFastPathStamp();
    }
}
