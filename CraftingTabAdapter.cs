using UnityEngine;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    private static void PrepareCraftingTabAdapterPreflight(InventoryGui gui)
    {
        EnsureJewelcraftingCraftingPanelVisible(gui);
        LayoutPathOfValheimanCraftingTab(gui);
    }

    private static CraftingTabAdapterState GetCraftingTabAdapterState(InventoryGui? gui)
    {
        // PoV's anvil, Hall book and shops claim the panel without selecting a crafting tab.
        if (IsPathOfValheimanCraftingWindowActive(gui))
            return new CraftingTabAdapterState(CraftingTabAdapterKind.Foreign);
        if (gui == null ||
            IsUnityNull(gui) ||
            gui.m_crafting == null ||
            IsUnityNull(gui.m_crafting) ||
            !gui.m_crafting.gameObject.activeInHierarchy)
        {
            return new CraftingTabAdapterState(CraftingTabAdapterKind.None);
        }

        if (IsPathOfValheimanSalvageTab(gui))
        {
            return new CraftingTabAdapterState(CraftingTabAdapterKind.PathOfValheimanSalvage);
        }

        if (IsJewelcraftingCraftingRedesignTab(gui))
        {
            return new CraftingTabAdapterState(CraftingTabAdapterKind.JewelcraftingSocket);
        }

        if (IsRecycleNReclaimReclaimTabActive(gui))
        {
            return new CraftingTabAdapterState(CraftingTabAdapterKind.RecycleNReclaim);
        }

        if (HasActiveForeignCraftingTab(gui))
        {
            return new CraftingTabAdapterState(CraftingTabAdapterKind.Foreign);
        }

        if (gui.InCraftTab()) return new CraftingTabAdapterState(CraftingTabAdapterKind.Vanilla);
        if (gui.InUpradeTab()) return new CraftingTabAdapterState(CraftingTabAdapterKind.Vanilla, isUpgradeTab: true);
        return new CraftingTabAdapterState(CraftingTabAdapterKind.Foreign);
    }

    private static void UpdateCraftingTabAdapterSuppression(InventoryGui gui, bool shouldSuppress, CraftingTabAdapterState adapter)
    {
        UpdateMyLittleUICraftingObjectSuppression(gui, shouldSuppress, adapter);
    }

    private static void ApplyCraftingTabAdapterVisibility(InventoryGui gui, CraftingTabAdapterState adapter)
    {
        if (adapter.IsJewelcraftingSocket)
        {
            ApplyJewelcraftingCraftingRedesignVisibility(gui);
            return;
        }

        if (adapter.IsRecycleNReclaim)
        {
            ApplyRecycleNReclaimCraftingRedesignVisibility(gui);
            return;
        }

        SetCraftingVanillaDetailVisible(gui, visible: false);
        _craftingVanillaDetailHidden = true;
        SuppressJewelcraftingCraftingSocketUiForRedesign(gui, includeSocketTab: adapter.IsJewelcraftingSocket);
        EnsureCraftingVanillaPanelBackgroundsHidden(gui);
    }

    private static void SuppressCraftingTabAdapterFrameResidue(InventoryGui gui, CraftingTabAdapterState adapter)
    {
        if (!adapter.IsRedesign)
        {
            return;
        }

        SetCraftingVanillaDetailVisible(gui, visible: false);
        _craftingVanillaDetailHidden = true;
    }

    private static void LayoutCraftingTabAdapterBottomControls(InventoryGui gui, RectTransform grid, CraftingTabAdapterState adapter)
    {
        // Bottom controls prepare the selected action's status before List details
        // render on both the full update and fast path. Clear it for empty/new tabs.
        _craftingListStatusText = "";
        if (!adapter.IsPathOfValheimanSalvage) HidePathOfValheimanReturns();
        LayoutPathOfValheimanRadiusButton(gui, grid);
        if (adapter.IsPathOfValheimanSalvage)
        {
            LayoutPathOfValheimanSalvageControls(gui, grid);
            return;
        }
        if (adapter.UsesRecycleNReclaimBottomControls)
        {
            LayoutRecycleNReclaimBottomControls(gui, grid);
            return;
        }

        LayoutCraftingBottomControls(gui, grid);
    }

    private static void FinalizeCraftingTabAdapterFrame(
        InventoryGui gui,
        CraftingTabAdapterState adapter,
        bool firstApply,
        CraftingPanelUpdateReason reason,
        bool viewChanged)
    {
        if (ShouldFinalizeJewelcraftingCraftingSocketSuppression(adapter.IsJewelcraftingSocket, firstApply, reason, viewChanged))
        {
            SuppressJewelcraftingCraftingSocketUiForRedesign(gui);
        }

        if (adapter.IsJewelcraftingSocket)
        {
            SuppressJewelcraftingCraftingSocketUiForRedesign(gui, includeSocketTab: true);
        }
    }

    private static bool ShouldIncludeRecipeInCraftingTabView(CraftingTabAdapterState adapter, InventoryGui.RecipeDataPair pair)
    {
        return adapter.Kind switch
        {
            CraftingTabAdapterKind.JewelcraftingSocket => pair.ItemData != null,
            CraftingTabAdapterKind.PathOfValheimanSalvage => pair.ItemData != null && RecipeMatchesCraftingSearch(pair),
            CraftingTabAdapterKind.RecycleNReclaim => ShouldIncludeRecycleNReclaimRecipeInView(pair),
            CraftingTabAdapterKind.Vanilla => adapter.MatchesVanillaRecipeKind(pair.ItemData != null) &&
                                               RecipeMatchesSelectedCraftingGroup(pair) && RecipeMatchesCraftingSearch(pair),
            _ => false
        };
    }

    private static int CompareCraftingRecipeViewEntriesForAdapter(CraftingTabAdapterState adapter, CraftingRecipeViewEntry a,
        CraftingRecipeViewEntry b, bool groupVeiled, CraftingRecipeSortMode mode)
    {
        if (adapter.IsRecycleNReclaim || adapter.IsPathOfValheimanSalvage)
        {
            return CompareRecycleNReclaimRecipeViewEntries(a, b);
        }

        int veiledRecipeGrouping = groupVeiled && a.IsVeiledRecipePreview != b.IsVeiledRecipePreview
            ? a.IsVeiledRecipePreview ? 1 : -1
            : 0;
        if (veiledRecipeGrouping != 0)
        {
            return veiledRecipeGrouping;
        }

        return CraftingRecipeViewCore.CompareWithSortKey(
            a.IsFavorite,
            b.IsFavorite,
            a.Pair.CanCraft,
            b.Pair.CanCraft,
            a.SortKey,
            b.SortKey,
            a.OriginalIndex,
            b.OriginalIndex,
            mode);
    }

    private static bool IsCraftingRecipeActionAvailable(InventoryGui.RecipeDataPair pair, int originalIndex, CraftingTabAdapterState adapter)
    {
        if (IsVeiledRecipeMasked(pair))
        {
            return false;
        }

        return adapter.Kind switch
        {
            CraftingTabAdapterKind.JewelcraftingSocket => CanAttemptJewelcraftingSocket(pair),
            CraftingTabAdapterKind.RecycleNReclaim => TryGetRecycleNReclaimRecipeActionAvailable(originalIndex, pair, out bool available)
                ? available
                : pair.CanCraft,
            _ => pair.CanCraft
        };
    }

    private static string GetCraftingRecipeDisplayName(InventoryGui.RecipeDataPair pair, bool includeAmount = true,
        CraftingTabAdapterState? adapter = null)
    {
        if (pair.Recipe == null || pair.Recipe.m_item == null)
        {
            return "";
        }

        if (IsVeiledRecipeMasked(pair))
        {
            return GetVeiledRecipeUnknownNameText();
        }

        var item = pair.Recipe.m_item.m_itemData;
        int amount = pair.Recipe.m_amount;
        CraftingTabAdapterState activeTab = adapter ?? GetCraftingTabAdapterState(InventoryGui.instance);
        if ((activeTab.IsRecycleNReclaim || activeTab.IsPathOfValheimanSalvage) && pair.ItemData != null)
        {
            item = pair.ItemData;
            amount = item.m_shared.m_maxStackSize > 1 ? item.m_stack : 1;
        }

        string name = Localization.instance.Localize(item.m_shared.m_name);
        return includeAmount && amount > 1 ? $"{name} x{amount}" : name;
    }

    private static string GetCraftingRecipeTooltip(InventoryGui.RecipeDataPair pair)
    {
        if (pair.Recipe == null || pair.Recipe.m_item == null)
        {
            return "";
        }

        if (IsVeiledRecipeMasked(pair))
        {
            return GetVeiledRecipeUnknownDescriptionText();
        }

        if (pair.ItemData != null)
        {
            CraftingTabAdapterState adapter = GetCraftingTabAdapterState(InventoryGui.instance);
            if (adapter.IsPathOfValheimanSalvage)
            {
                return GetPathOfValheimanSalvageTooltip(pair);
            }
            if (adapter.IsRecycleNReclaim)
            {
                return GetRecycleNReclaimRecipeTooltip(pair);
            }

            if (adapter.IsJewelcraftingSocket)
            {
                return GetSocketRecipeItemTooltip(pair);
            }

            return GetUpgradeRecipeComparisonTooltip(pair);
        }

        int quality = 1;
        int amount = pair.Recipe.m_amount;
        string tooltip = GetLocalizedStaticItemTooltip(pair.Recipe.m_item.m_itemData, quality, crafting: true, amount);
        tooltip = AppendPathOfValheimanAffixes(pair.Recipe.m_item.m_itemData, tooltip);
        return AppendItemRequiresSkillLevelCraftingTooltip(pair, tooltip);
    }
}
