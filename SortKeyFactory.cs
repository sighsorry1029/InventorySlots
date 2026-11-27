using System.Collections.Generic;
using ItemData = ItemDrop.ItemData;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    private static SortKey CreateCraftingRecipeSortKey(InventoryGui.RecipeDataPair pair, Dictionary<string, List<string>> groupOrders)
    {
        ItemData? item = GetCraftingRecipeItemData(pair);
        string bigGroupId = GetCraftingRecipeBigGroupId(pair);
        string localizedName = item?.m_shared != null ? GetLocalizedItemName(item) : GetCraftingRecipeDisplayName(pair);
        return CreateSortKey(
            item,
            GetCraftingRecipeResourceTier(pair.Recipe),
            bigGroupId,
            localizedName,
            groupOrders,
            craftingFamilies: true);
    }

    private static SortKey GetInventoryItemSortKey(ItemData item)
    {
        if (item?.m_shared == null)
        {
            return SortKey.None;
        }

        string bigGroupId = GetInventoryItemBigGroupId(item);
        return CreateSortKey(
            item,
            GetInventoryItemResourceTier(item),
            bigGroupId,
            GetLocalizedItemName(item));
    }

    private static SortKey CreateSortKey(ItemData? item, int resourceTier, string bigGroupId, string localizedName,
        Dictionary<string, List<string>>? groupOrders = null, bool craftingFamilies = false)
    {
        int bigGroupRank = craftingFamilies ? GetItemBigGroupRank(bigGroupId) :
            System.Array.IndexOf(ItemGroupRegistry.InventorySortSections, bigGroupId);
        if (bigGroupRank < 0) bigGroupRank = int.MaxValue;
        int groupRank = GetItemPredefinedGroupRank(item, bigGroupId, bigGroupRank, groupOrders, craftingFamilies);
        return new SortKey(
            resourceTier,
            groupRank,
            bigGroupRank,
            GetCraftingEquipmentSetKey(item),
            GetCraftingEquipmentSlotOrder(item),
            localizedName,
            craftingFamilies ? ItemGroupRegistry.GetDividerGroupRank(bigGroupId, groupRank, groupOrders) : groupRank);
    }
}
