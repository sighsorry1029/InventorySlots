using System;
using System.Collections.Generic;
using UnityEngine;
using ItemData = ItemDrop.ItemData;
using ItemType = ItemDrop.ItemData.ItemType;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    internal const string NativeLookOriginal = "";
    internal const string NativeLookHidden = "$hidden";
    private static string NativeAppearanceDiscoveryHint => DiscoverAppearancesFromOpenContainers
        ? "$inventoryslots_transmog_acquire_or_open" : "$inventoryslots_transmog_not_acquired";

    internal static bool IsNativeTransmogTarget(ItemData? item) => NativeTransmogSlot(item) != null;

    private static bool IsNativeWeaponType(ItemType type) => type is ItemType.Shield or ItemType.OneHandedWeapon or
        ItemType.TwoHandedWeapon or ItemType.TwoHandedWeaponLeft or ItemType.Bow;

    internal static bool IsNativeHandTransmogTarget(ItemData? item) =>
        item?.m_shared != null && IsNativeWeaponType(item.m_shared.m_itemType) && IsNativeTransmogTarget(item);

    internal static bool CanHideNativeTransmog(ItemData? item) =>
        item?.m_shared?.m_itemType is ItemType.Helmet or ItemType.Chest or ItemType.Legs or ItemType.Shoulder or ItemType.Utility or ItemType.Trinket &&
        IsNativeTransmogTarget(item);

    private static ItemType NativeBackMount(ItemData item) => item.m_shared.m_attachOverride == ItemType.None
        ? item.m_shared.m_itemType : item.m_shared.m_attachOverride;

    private static bool IsLeftBloodFocus(ItemData item) =>
        item.m_shared.m_itemType == ItemType.TwoHandedWeaponLeft &&
        item.m_shared.m_skillType == Skills.SkillType.BloodMagic &&
        item.m_shared.m_animationState == ItemData.AnimationState.MagicItem &&
        NativeBackMount(item) is ItemType.Tool or ItemType.Shoulder;

    private static bool UseOriginalSheathedAppearance(ItemData target, ItemData look)
    {
        if (ReferenceEquals(target, look) || NativeTransmogKey(target) == NativeTransmogKey(look)) return false;
        if (!HasVisibleNativeBackModel(look.m_dropPrefab)) return true;
        var mount = NativeBackMount(look);
        // An existing pair on the same mod-owned mount can keep its custom back draw.
        if (mount is not (ItemType.Torch or ItemType.Bow or ItemType.Tool or ItemType.Attach_Atgeir or ItemType.Shield or
            ItemType.OneHandedWeapon or ItemType.TwoHandedWeapon or ItemType.TwoHandedWeaponLeft))
            return NativeBackMount(target) != mount || NativeTransmogShape(target) != NativeTransmogShape(look);
        if (NativeBackMount(target) == mount) return false;
        // Skinned and Armory-mirrored pairs supply their own complete stowed models.
        return !(IsSupportedDualHandAppearance(target) && IsSupportedDualHandAppearance(look) &&
            IsMirroredDualHandAppearance(target) != IsMirroredDualHandAppearance(look));
    }

    private static (ItemType Type, Skills.SkillType Skill, ItemData.AnimationState Animation, ItemType Attachment, string Family)
        NativeTransmogShape(ItemData item, GameObject? prefab = null)
    {
        var data = item.m_shared;
        if (!IsNativeWeaponType(data.m_itemType))
            return (data.m_itemType, default, default, default, "");
        string family = data.m_itemType == ItemType.Shield || data.m_animationState is ItemData.AnimationState.DualAxes or ItemData.AnimationState.Knives
            ? NativeAppearanceFamily(item, prefab) ?? "" : GetSpecialWeaponGroupId(item) ?? "";
        var mount = NativeBackMount(item);
        if (IsLeftBloodFocus(item)) mount = ItemType.Tool;
        else if (family is "dualsword" or "dualclub" && IsSupportedDualHandAppearance(item, prefab))
            mount = ItemType.TwoHandedWeapon;
        return (data.m_itemType, data.m_skillType, data.m_animationState, mount, family);
    }

    internal static bool IsNativeTransmogCompatible(ItemData? target, ItemData? candidate)
    {
        if (target?.m_shared == null || candidate?.m_shared == null ||
            target.m_shared.m_itemType != candidate.m_shared.m_itemType ||
            NativeTransmogSlot(target) is not { } targetSlot)
            return false;
        // A worn cape or shield can choose its own patterns even when its donor
        // entry is undiscovered or disabled by the appearance catalog.
        string targetKey = NativeTransmogKey(target);
        if (SupportsNativeAppearanceStyles(target) && targetKey.Length > 0 && targetKey == NativeTransmogKey(candidate))
            return true;
        if (!IsNativeLookEnabled(NativeTransmogKey(candidate)) || !IsNativeAppearanceCandidate(candidate, candidate.m_dropPrefab))
            return false;
        var shared = target.m_shared;
        if (!IsNativeWeaponType(shared.m_itemType)) return true;
        bool sameFamily = ReferenceEquals(targetSlot, NativeTransmogSlot(candidate));
        if (!sameFamily && !AllowCrossFamilyWeaponLooks) return false;

        var targetShape = NativeTransmogShape(target);
        var lookShape = NativeTransmogShape(candidate);
        if (targetShape == lookShape && sameFamily)
        {
            if (targetShape.Family is "dualsword" or "dualclub" &&
                NativeBackMount(target) != NativeBackMount(candidate) &&
                IsMirroredDualHandAppearance(target) == IsMirroredDualHandAppearance(candidate)) return false;
        }
        else
        {
            // Warfare uses a different stow point and a custom skill for some skinned pairs.
            // They still replace the same held model; stowing selects the original on a mount mismatch.
            bool samePairedGrip = sameFamily && targetShape.Family == lookShape.Family &&
                targetShape.Family is "dualaxe" or "dualknife" or "dualsword" or "dualclub" &&
                targetShape.Animation == lookShape.Animation;
            if (!AllowCrossFamilyWeaponLooks && !samePairedGrip && (targetShape.Family.Length > 0 || lookShape.Family.Length > 0)) return false;
            if (!SupportsMeleeAppearanceSwap(target, targetShape.Family) || !SupportsMeleeAppearanceSwap(candidate, lookShape.Family))
                return false;
            // A mirrored look needs an owned, otherwise empty second-hand channel.
            // Only the registered dual-sword/club renderer can publish that channel.
            if (IsMirroredDualHandAppearance(candidate) && !IsSupportedDualHandAppearance(target)) return false;
        }
        // Attack.GetAttackOrigin resolves these names on the live character. Preserve
        // skeleton joints and avoid removing or substituting a weapon-provided origin.
        return KeepsNativeAttackOrigin(shared.m_attack?.m_attackOriginJoint, target, candidate) &&
               KeepsNativeAttackOrigin(shared.m_secondaryAttack?.m_attackOriginJoint, target, candidate);
    }

    private static bool SupportsMeleeAppearanceSwap(ItemData item, string family, GameObject? prefab = null)
    {
        var data = item.m_shared;
        // Both shield models use the left-hand channel. The equipped shield supplies its block and parry.
        if (data.m_itemType == ItemType.Shield) return HasVisibleNativeHeldModel(prefab ?? item.m_dropPrefab);
        if (data.m_itemType is not (ItemType.OneHandedWeapon or ItemType.TwoHandedWeapon or ItemType.TwoHandedWeaponLeft) ||
            data.m_skillType is Skills.SkillType.Spears or Skills.SkillType.Bows or Skills.SkillType.Crossbows or
                Skills.SkillType.BloodMagic or Skills.SkillType.ElementalMagic ||
            data.m_animationState is ItemData.AnimationState.Bow or ItemData.AnimationState.Crossbow or
                ItemData.AnimationState.Staves or ItemData.AnimationState.MagicItem ||
            !HasVisibleNativeHeldModel(prefab ?? item.m_dropPrefab)) return false;
        if (family is "dualsword" or "dualclub" or "dualaxe" or "dualknife")
            return HasNativePairedAppearanceLayout(item, prefab, family);
        return family.Length == 0 && !IsArmoryMirroredWeapon((prefab == null ? NativeTransmogKey(item) : prefab.name).GetStableHashCode());
    }

    private static bool HasNativePairedAppearanceLayout(ItemData item, GameObject? prefab, string family) =>
        family is "dualsword" or "dualclub" && IsSupportedDualHandAppearance(item, prefab) ||
        GetPairedModel(prefab ?? item.m_dropPrefab) == PairedModel.Skinned;

    private static bool KeepsNativeAttackOrigin(string? joint, ItemData target, ItemData candidate)
    {
        if (string.IsNullOrEmpty(joint) || ReferenceEquals(target.m_dropPrefab, candidate.m_dropPrefab)) return true;
        static bool SuppliesJoint(GameObject? prefab, string name)
        {
            if (prefab == null) return true;
            var root = prefab.transform;
            for (int i = 0; i < root.childCount; ++i)
            {
                var child = root.GetChild(i);
                if (child.name is "attach" or "attach_skin")
                    return child.name == name || Utils.FindChild(child, name) != null;
            }
            return false;
        }
        return !SuppliesJoint(target.m_dropPrefab, joint!) && !SuppliesJoint(candidate.m_dropPrefab, joint!);
    }

    internal static string NativeTransmogKey(ItemData item) => GetItemPrefabName(item);

    private static bool CanChangeNativeAppearance(Player player) =>
        NativeTransmogEnabled && IsSyncedStateReady() && player != null && player == Player.m_localPlayer &&
        player.IsOwner() && !player.IsDead() && !FavoriteMemoryAccess.IsLoading(player) && !NativeTransmogInventoryBusy(player);

    private static bool TryValidateNativeTransmog(Player player, ItemData target, string key,
        NativeTransmogCost? quotedCost, string? expectedRegistration, out NativeTransmogCost cost, out string messageKey,
        int? variant = null)
    {
        cost = NativeTransmogCost.Free;
        messageKey = "$inventoryslots_transmog_invalid_target";
        if (!CanChangeNativeAppearance(player) || !IsEquippedAppearanceTarget(player, target)) return false;
        key = NormalizeNativeTransmogStyleKey(target, key, variant);

        Inventory inventory = player.GetInventory();
        if (!ReferenceEquals(inventory.GetItemAt(target.m_gridPos.x, target.m_gridPos.y), target) ||
            !ContainsExactItemReference(inventory, target) || target.m_stack != 1) return false;
        string targetPrefab = NativeTransmogKey(target);
        if (targetPrefab.Length == 0 || (key == NativeLookHidden && !CanHideNativeTransmog(target))) return false;
        if (expectedRegistration != null && expectedRegistration != GetNativeTransmogRegistrationToken(player, target))
        {
            messageKey = "$inventoryslots_transmog_registration_changed";
            return false;
        }
        bool useLookPrefab = key != NativeLookOriginal && key != NativeLookHidden;
        ItemData? appearance = null;
        if (useLookPrefab)
        {
            var prefab = ObjectDB.instance?.GetItemPrefab(key);
            appearance = prefab != null && prefab.name == key ? GetNativeAppearancePrefabItem(prefab) : null;
            if (!IsNativeTransmogCompatible(target, appearance) ||
                key == targetPrefab && (!SupportsNativeAppearanceStyles(target) || !variant.HasValue) ||
                variant.HasValue && !IsNativeAppearanceStyleValid(appearance!, variant.Value)) return false;
        }
        if (IsNativeTransmogSelectionApplied(player, target, key, variant))
        {
            messageKey = "";
            return true;
        }

        if (appearance != null)
        {
            if (key != targetPrefab && !IsNativeTransmogLookAvailable(player, key, recheckCatalog: true))
            {
                messageKey = NativeAppearanceDiscoveryHint;
                return false;
            }
            if (NativeTransmogUsesMaterials) ResetNativeTransmogRecipeIndex();
            cost = GetNativeTransmogCost(appearance);
        }

        if (cost.UnavailableMessage is { } unavailableMessage)
        {
            messageKey = unavailableMessage;
            return false;
        }
        if (quotedCost != null && !quotedCost.Matches(cost))
        {
            messageKey = "$inventoryslots_transmog_price_changed";
            return false;
        }
        messageKey = "";
        return true;
    }

    internal static bool TryApplyNativeTransmog(Player player, ItemData target, string key,
        out string messageKey, NativeTransmogCost? quotedCost = null, string? expectedRegistration = null, int? variant = null)
    {
        if (!TryValidateNativeTransmog(player, target, key, quotedCost, expectedRegistration, out var cost, out messageKey, variant))
            return false;
        key = NormalizeNativeTransmogStyleKey(target, key, variant);
        if (IsNativeTransmogSelectionApplied(player, target, key, variant)) return true;

        string targetPrefab = NativeTransmogKey(target);
        if (cost.PullFromContainers && HasAzuCraftyBoxesCraftingSource())
        {
            if (!TryPayNativeAzuMaterials(player, target, cost, () => SaveNativeTransmogRegistration(player, target, targetPrefab, key, variant)))
            {
                messageKey = "$inventoryslots_transmog_need_materials";
                return false;
            }
            RefreshAfterNativeAppearanceCommit(player);
            return true;
        }

        Inventory inventory = player.GetInventory();
        List<ItemData> carried = inventory.GetAllItems();
        var payment = new List<(ItemData Item, int Amount)>();
        foreach (var (prefab, required) in cost.Items)
        {
            int remaining = required;
            foreach (ItemData item in carried)
            {
                if (!CanSpendNativeTransmogStack(player, target, item, prefab)) continue;
                int take = Math.Min(remaining, item.m_stack);
                payment.Add((item, take));
                remaining -= take;
                if (remaining == 0) break;
            }
            if (remaining > 0)
            {
                messageKey = cost.CoinPrice ? "$inventoryslots_transmog_need_coins" : "$inventoryslots_transmog_need_materials";
                return false;
            }
        }

        // Commit both sides before calling any inventory listeners. GetAllItems
        // returns the live list, including the PoV purse's actual coin stack.
        SaveNativeTransmogRegistration(player, target, targetPrefab, key, variant);
        foreach ((ItemData item, int amount) in payment)
        {
            if (amount == item.m_stack) carried.Remove(item);
            else item.m_stack -= amount;
        }
        messageKey = "";
        if (payment.Count > 0)
        {
            try { NotifyContainerAreaInventory(inventory, false, false); }
            catch (Exception error) { Log.LogWarning("Appearance committed; inventory refresh failed: " + error.GetBaseException().Message); }
        }
        RefreshAfterNativeAppearanceCommit(player);
        return true;
    }

    private static void RefreshAfterNativeAppearanceCommit(Player player)
    {
        try { RefreshCommittedNativeAppearance(player); }
        catch (Exception error) { Log.LogWarning("Appearance committed; equipment refresh failed: " + error.GetBaseException().Message); }
    }
}
