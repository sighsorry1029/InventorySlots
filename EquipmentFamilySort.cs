using System;
using System.Collections.Generic;
using System.Linq;
using ItemData = ItemDrop.ItemData;
using ItemType = ItemDrop.ItemData.ItemType;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    private static Dictionary<string, (string Section, int Rank, int DividerRank)>? _equipmentFamilySortRanks;

    private static Dictionary<string, (string Section, int Rank, int DividerRank)> GetEquipmentFamilySortRanks()
    {
        if (_equipmentFamilySortRanks != null) return _equipmentFamilySortRanks;
        var ranks = new Dictionary<string, (string Section, int Rank, int DividerRank)>(StringComparer.Ordinal);
        foreach (var section in ItemGroupRegistry.Sections)
        {
            if (section.Id is not ("melee" or "ranged" or "magic" or "armor")) continue;
            var order = GetPredefinedGroupOrderForCraftingGroup(section.Id);
            // Catalogs can be opened before the YAML groups have been loaded.
            foreach (string group in section.Subgroups)
                if (!order.Contains(group)) order.Add(group);
            int rank = 0;
            foreach (string group in order)
            {
                if (!section.Subgroups.Contains(group)) continue;
                int first = rank;
                if (section.Id == "melee" && ItemGroupRegistry.MeleeFamilyOrder.TryGetValue(group, out var families))
                {
                    foreach (string family in families) ranks[family] = (section.Id, rank++, first);
                    // Transmog.yml and saved appearance slots retain their original family identifiers.
                    ranks[group] = ranks[families[ItemGroupRegistry.OrdinaryMeleeFamilyOffset(group)]];
                }
                else ranks[group] = (section.Id, rank++, first);
            }
        }
        return _equipmentFamilySortRanks = ranks;
    }

    private static string GetAdditionalWeaponSection(Skills.SkillType skill) => skill switch
    {
        Skills.SkillType.Bows or Skills.SkillType.Crossbows => "ranged",
        Skills.SkillType.ElementalMagic or Skills.SkillType.BloodMagic => "magic",
        _ => "melee"
    };

    private static string? GetMeleeFamilyId(ItemData item)
    {
        var data = item.m_shared;
        if (data.m_itemType == ItemType.Shield)
        {
            string family = GetNativeShieldFamily(item, null);
            return family == "shield" ? "standardshield" : family;
        }
        if (data.m_itemType is not (ItemType.OneHandedWeapon or ItemType.TwoHandedWeapon or ItemType.TwoHandedWeaponLeft))
            return null;
        string? special = GetSpecialWeaponGroupId(item);
        if (special != null) return special;
        // The default slot table maps the item's wielding type and skill. Recipe
        // ordering uses that identity even when the model cannot supply a look.
        if (!NativeAppearanceSlots.TryGetValue((data.m_itemType, data.m_skillType), out var slot)) return null;
        if (data.m_itemType == ItemType.OneHandedWeapon && ItemGroupRegistry.MeleeFamilyOrder.TryGetValue(slot.Family, out var families) &&
            !MatchTankardCategory(item) && HasDamagingAttack(item))
            return families[0];
        if (data.m_itemType is ItemType.TwoHandedWeapon or ItemType.TwoHandedWeaponLeft &&
            slot.Family is "battleaxe" or "greatsword" or "sledge")
            return slot.Family;
        return null;
    }

    private static List<string> GetPredefinedGroupOrderForCraftingGroup(string bigGroupId)
    {
        List<string> order = new();
        void AddRange(string key)
        {
            if (!PredefinedGroupOrders.TryGetValue(NormalizeGroupId(key), out var groupOrder))
                return;
            foreach (string id in groupOrder)
            {
                if (bigGroupId == "melee" && ItemGroupRegistry.MeleeFamilyIds.Contains(id)) continue;
                if (id == "food" && bigGroupId == "food")
                {
                    foreach (string stat in ItemGroupRegistry.FoodStatGroups)
                        if (!order.Contains(stat)) order.Add(stat);
                }
                else if (!order.Contains(id)) order.Add(id);
            }
        }

        AddRange(bigGroupId);
        AddRange("global");
        return order;
    }
}
