using InventoryLocalization;
using System;

namespace InventorySlots;

internal enum CraftingRecipeSortMode
{
    [ConfigChoice("value_tierthengroup", "Tier, then group")] TierThenGroup,
    [ConfigChoice("value_groupthentier", "Group, then tier")] GroupThenTier
}

internal enum SortDividerMode
{
    [ConfigChoice("value_off", "Off")] Off,
    [ConfigChoice("value_on", "On")] On,
    [ConfigChoice("value_groups", "Groups")] Groups
}

internal sealed class SortKey
{
    public static readonly SortKey None = new(0, int.MaxValue, int.MaxValue, "", 99, "");

    public SortKey(int resourceTier, int groupRank, int bigGroupRank, string setKey, int equipmentSlotOrder, string localizedName,
        int? dividerGroupRank = null)
    {
        ResourceTier = resourceTier;
        GroupRank = groupRank;
        DividerGroupRank = dividerGroupRank ?? groupRank;
        BigGroupRank = bigGroupRank;
        SetKey = setKey;
        EquipmentSlotOrder = equipmentSlotOrder;
        LocalizedName = localizedName;
    }

    public int ResourceTier { get; }
    public int GroupRank { get; }
    public int DividerGroupRank { get; }
    public int BigGroupRank { get; }
    public string SetKey { get; }
    public bool HasSet => !string.IsNullOrWhiteSpace(SetKey);
    public int SetBucket => HasSet ? 0 : 1;
    public int EquipmentSlotOrder { get; }
    public string LocalizedName { get; }
}
