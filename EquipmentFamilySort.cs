using System;
using System.Collections.Generic;
using System.Linq;
using ItemData = ItemDrop.ItemData;
using ItemType = ItemDrop.ItemData.ItemType;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    private static Dictionary<string, (string Section, int Rank)>? _equipmentFamilySortRanks;

    private static Dictionary<string, (string Section, int Rank)> GetEquipmentFamilySortRanks()
    {
        if (_equipmentFamilySortRanks != null) return _equipmentFamilySortRanks;
        var ranks = new Dictionary<string, (string Section, int Rank)>(StringComparer.Ordinal);
        foreach (var section in ItemGroupRegistry.Sections)
        {
            if (section.Id is not ("melee" or "ranged" or "magic" or "armor")) continue;
            var order = GetPredefinedGroupOrderForCraftingGroup(section.Id);
            // Catalogs can be opened before the YAML groups have been loaded.
            foreach (string group in section.Subgroups)
                if (!order.Contains(group)) order.Add(group);
            if (section.Id == "melee") ItemGroupRegistry.ExpandCraftingMeleeFamilies(order);

            for (int i = 0; i < order.Count; i++)
            {
                string family = order[i];
                if (section.Subgroups.Contains(ItemGroupRegistry.BroadMeleeFamily(family) ?? family))
                    ranks[family] = (section.Id, i);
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

    private static string? GetCraftingMeleeSortFamily(ItemData item)
    {
        var data = item.m_shared;
        if (data.m_itemType == ItemType.Shield) return GetNativeShieldFamily(item, null);
        string? special = GetSpecialWeaponGroupId(item);
        if (special != null) return special;
        // The default slot table maps the item's wielding type and skill. Recipe
        // ordering uses that identity even when the model cannot supply a look.
        if (data.m_itemType is ItemType.TwoHandedWeapon or ItemType.TwoHandedWeaponLeft &&
            NativeAppearanceSlots.TryGetValue((data.m_itemType, data.m_skillType), out var slot) &&
            slot.Family is "battleaxe" or "greatsword" or "sledge")
            return slot.Family;
        return null;
    }

    private static List<string> GetPredefinedGroupOrderForCraftingGroup(string bigGroupId, bool craftingFamilies = false)
    {
        List<string> order = new();
        void AddRange(string key)
        {
            if (!PredefinedGroupOrders.TryGetValue(NormalizeGroupId(key), out var groupOrder))
                return;
            foreach (string id in groupOrder)
                if (!order.Contains(id)) order.Add(id);
        }

        AddRange(bigGroupId);
        if (bigGroupId == "melee")
        {
            // Fill missing paired-weapon ranks without moving explicit YAML entries.
            for (int i = 0; i < order.Count; i++)
            {
                string? family = ItemGroupRegistry.SpecialWeaponGroupAfter(order[i]);
                if (family != null && !order.Contains(family)) order.Insert(i + 1, family);
            }
        }
        AddRange("global");
        if (craftingFamilies && bigGroupId == "melee")
            ItemGroupRegistry.ExpandCraftingMeleeFamilies(order, PredefinedGroupDefinitions.Keys);
        return order;
    }
}
