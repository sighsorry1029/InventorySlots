using System;
using UnityEngine;
using ItemData = ItemDrop.ItemData;
using ItemType = ItemDrop.ItemData.ItemType;
using Pose = ItemDrop.ItemData.AnimationState;
using Skill = Skills.SkillType;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    // SecondaryAttacks can replace the secondary move of an equipped weapon.
    // Warfare's primary animation still identifies its warpikes in that case.
    internal static string? GetSpecialWeaponGroupId(ItemData item, GameObject? prefab = null)
    {
        var data = item.m_shared;
        if (data == null) return null;
        if (data.m_itemType == ItemType.OneHandedWeapon && data.m_skillType == Skill.Spears &&
            data.m_animationState == Pose.OneHanded &&
            string.Equals(data.m_attack?.m_attackAnimation, "WarpikeMain", StringComparison.OrdinalIgnoreCase))
            return "warpike";
        if (data.m_itemType is not (ItemType.TwoHandedWeapon or ItemType.TwoHandedWeaponLeft)) return null;
        return (data.m_skillType, data.m_animationState) switch
        {
            (Skill.Axes, Pose.DualAxes) => "dualaxe",
            (Skill.Swords, Pose.DualAxes) => "dualsword",
            (Skill.Clubs, Pose.DualAxes) => "dualclub",
            (Skill.Knives, Pose.Knives) => "dualknife",
            (_, Pose.DualAxes) when data.m_itemType == ItemType.TwoHandedWeapon && IsWarfareDualScythe(item, prefab) => "dualaxe",
            _ => null
        };
    }

    private static bool IsWarfareDualScythe(ItemData item, GameObject? prefab)
    {
        // Warfare uses Polearms in its asset, then assigns its custom Scythes skill at registration.
        const string id = "DualScytheBloodthirst_TW";
        if (prefab != null) return prefab.name == id;
        if (item.m_dropPrefab != null) return GetItemPrefabName(item) == id;
        // A crafting recipe can expose the ObjectDB template before ItemDrop.Awake filled in its prefab.
        var template = ObjectDB.instance?.GetItemPrefab(id);
        return template != null && ReferenceEquals(template.GetComponent<ItemDrop>()?.m_itemData, item);
    }
}
