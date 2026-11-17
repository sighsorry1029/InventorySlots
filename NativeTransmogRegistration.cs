using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using ItemData = ItemDrop.ItemData;
using ItemType = ItemDrop.ItemData.ItemType;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    private sealed class AppearanceSlot
    {
        internal readonly string Field;
        internal readonly string Family;
        internal readonly string? PreviousLeftField;
        private string _stored = "";
        internal string Target = "", Look = "";
        internal int? Variant;

        internal AppearanceSlot(string family, string? fieldId = null)
        {
            Family = family;
            Field = "InventorySlots.Appearance.slots.v1." + (fieldId ?? family);
            if (fieldId?.StartsWith("twohand.right.", StringComparison.Ordinal) == true && family is not ("dualclub" or "dualsword"))
                PreviousLeftField = Field.Replace(".twohand.right.", ".twohand.left.");
        }

        internal string Read(Player player)
        {
            string token = player.m_customData.TryGetValue(Field, out string? value) ? value ?? "" : "";
            if (_stored != token)
            {
                _stored = token;
                int split = token.IndexOf('\n');
                Target = Look = "";
                Variant = null;
                if (split > 0 && split < token.Length - 1)
                {
                    Target = Uri.UnescapeDataString(token.Substring(0, split));
                    int styleSplit = token.IndexOf('\n', split + 1);
                    Look = Uri.UnescapeDataString(styleSplit < 0 ? token.Substring(split + 1) :
                        token.Substring(split + 1, styleSplit - split - 1));
                    if (styleSplit >= 0 && int.TryParse(token.Substring(styleSplit + 1), NumberStyles.None,
                            CultureInfo.InvariantCulture, out int variant))
                        Variant = variant;
                }
            }
            return token;
        }
    }

    private static readonly Dictionary<(ItemType, Skills.SkillType), AppearanceSlot> NativeAppearanceSlots = CreateNativeAppearanceSlots();
    private static readonly Dictionary<(ItemType, Skills.SkillType, ItemData.AnimationState), AppearanceSlot> AdditionalWeaponSlots = new();
    private static readonly AppearanceSlot WarpikeSlot = new("warpike", "onehand.warpike");
    private static string _checkedSpearRegistration = "";

    private static readonly Dictionary<(ItemType, string), AppearanceSlot> NamedAppearanceSlots = CreateNamedAppearanceSlots();

    private static Dictionary<(ItemType, string), AppearanceSlot> CreateNamedAppearanceSlots()
    {
        var slots = new Dictionary<(ItemType, string), AppearanceSlot>();
        foreach (var entry in NativeAppearanceSlots)
            slots.Add((entry.Key.Item1, entry.Value.Family), entry.Value);
        foreach (var family in new[] { "dualaxe", "dualsword", "dualknife", "dualclub" })
        {
            var slot = new AppearanceSlot(family, "twohand.right." + family);
            slots.Add((ItemType.TwoHandedWeapon, family), slot);
            if (family is "dualaxe" or "dualknife") slots.Add((ItemType.TwoHandedWeaponLeft, family), slot);
        }
        slots.Add((ItemType.Shield, "buckler"), new AppearanceSlot("buckler", "shield.buckler"));
        slots.Add((ItemType.Shield, "towershield"), new AppearanceSlot("towershield", "shield.tower"));
        slots.Add((ItemType.OneHandedWeapon, WarpikeSlot.Family), WarpikeSlot);
        return slots;
    }

    internal static bool IsNativeAppearanceFamilyId(string id)
    {
        foreach (var slot in NamedAppearanceSlots.Values)
            if (slot.Family == id) return true;
        return TryReadAdditionalFamily(id, out _);
    }

    private static bool TryReadAdditionalFamily(string id, out (ItemType type, Skills.SkillType skill, ItemData.AnimationState grip) key)
    {
        key = default;
        if (!id.StartsWith("weapon.", StringComparison.Ordinal)) return false;
        var parts = id.Split('.');
        if (parts.Length != 4 ||
            !int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int type) ||
            !int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int skill) ||
            !int.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out int grip)) return false;
        key = ((ItemType)type, (Skills.SkillType)skill, (ItemData.AnimationState)grip);
        return IsNativeWeaponType(key.type) && key.type != ItemType.Shield &&
            (skill == (int)Skills.SkillType.None || grip == 0) && !NativeAppearanceSlots.ContainsKey((key.type, key.skill)) &&
            id == FormattableString.Invariant($"weapon.{type}.{skill}.{grip}");
    }

    private static Dictionary<(ItemType, Skills.SkillType), AppearanceSlot> CreateNativeAppearanceSlots()
    {
        var slots = new Dictionary<(ItemType, Skills.SkillType), AppearanceSlot>
        {
            [(ItemType.Helmet, Skills.SkillType.None)] = new("helmet"),
            [(ItemType.Chest, Skills.SkillType.None)] = new("chest"),
            [(ItemType.Legs, Skills.SkillType.None)] = new("legs"),
            [(ItemType.Shoulder, Skills.SkillType.None)] = new("cape"),
            [(ItemType.Utility, Skills.SkillType.None)] = new("utility"),
            [(ItemType.Trinket, Skills.SkillType.None)] = new("trinket"),
            [(ItemType.Shield, Skills.SkillType.None)] = new("shield", "shield.round"),
            [(ItemType.OneHandedWeapon, Skills.SkillType.Swords)] = new("sword", "onehand.sword"),
            [(ItemType.OneHandedWeapon, Skills.SkillType.Axes)] = new("axe", "onehand.axe"),
            [(ItemType.OneHandedWeapon, Skills.SkillType.Clubs)] = new("club", "onehand.club"),
            [(ItemType.OneHandedWeapon, Skills.SkillType.Knives)] = new("knife", "onehand.knife"),
            [(ItemType.OneHandedWeapon, Skills.SkillType.Spears)] = new("spear", "onehand.spear"),
            [(ItemType.Bow, Skills.SkillType.Bows)] = new("bow"),
            [(ItemType.Bow, Skills.SkillType.Crossbows)] = new("crossbow")
        };
        foreach (var (skill, family, fieldId) in new[]
        {
            (Skills.SkillType.Swords, "greatsword", "sword"), (Skills.SkillType.Axes, "battleaxe", "axe"),
            (Skills.SkillType.Clubs, "sledge", "club"), (Skills.SkillType.Pickaxes, "pickaxe", "pickaxe"),
            (Skills.SkillType.Polearms, "polearm", "polearm"), (Skills.SkillType.ElementalMagic, "elementalmagic", "elemental"),
            (Skills.SkillType.BloodMagic, "bloodmagic", "blood")
        })
        {
            // Hand type constrains the models that can be used; both hands share the family's saved choice.
            var slot = new AppearanceSlot(family, "twohand.right." + fieldId);
            slots[(ItemType.TwoHandedWeapon, skill)] = slot;
            slots[(ItemType.TwoHandedWeaponLeft, skill)] = slot;
        }
        return slots;
    }

    private static string? NativeAppearanceFamily(ItemData item, GameObject? prefab = null, bool useOverrides = true) =>
        NativeTransmogSlot(item, prefab, useOverrides)?.Family;

    private static AppearanceSlot? NativeTransmogSlot(ItemData? item, GameObject? prefab = null, bool useOverrides = true)
    {
        if (item?.m_shared == null || item.m_shared.m_maxStackSize != 1) return null;
        var data = item.m_shared;
        var skill = data.m_skillType;
        string? prefabId = useOverrides && HasNativeAppearanceOverrides ? (prefab == null ? NativeTransmogKey(item) : prefab.name) : null;
        string? configured = prefabId == null ? null : GetNativeAppearanceFamilyOverride(prefabId);
        if (data.m_itemType == ItemType.Shield)
        {
            string family = configured ?? GetNativeShieldFamily(item, prefab);
            return NamedAppearanceSlots.TryGetValue((ItemType.Shield, family), out var shield) ? shield : null;
        }
        if (!IsNativeWeaponType(data.m_itemType))
            return NativeAppearanceSlots.TryGetValue((data.m_itemType, Skills.SkillType.None), out var armor) &&
                (configured == null || configured == armor.Family) ? armor : null;

        string? special = GetSpecialWeaponGroupId(item, prefab);
        if (data.m_animationState is ItemData.AnimationState.Knives or ItemData.AnimationState.DualAxes)
        {
            string? family = configured ?? special;
            if (family is not ("dualaxe" or "dualknife" or "dualsword" or "dualclub") ||
                (data.m_animationState == ItemData.AnimationState.Knives) != (family == "dualknife") ||
                !NamedAppearanceSlots.TryGetValue((data.m_itemType, family), out var pair)) return null;
            return HasNativePairedAppearanceLayout(item, prefab, family) ? pair : null;
        }
        if (special == "warpike") return configured == null || configured == special ? WarpikeSlot : null;
        if (!NativeAppearanceSlots.TryGetValue((data.m_itemType, skill), out var slot))
        {
            // A custom skill is per hand. Without a skill the grip distinguishes ordinary weapons.
            var grip = skill == Skills.SkillType.None ? data.m_animationState : default;
            slot = GetAdditionalWeaponSlot((data.m_itemType, skill, grip));
        }
        if (configured == null || configured == slot.Family) return slot;

        // Reclassifying a single melee model must not change projectile, focus or paired handling.
        if (!SupportsMeleeAppearanceSwap(item, "", prefab)) return null;
        if (TryReadAdditionalFamily(configured, out var additional) && additional.type == data.m_itemType)
            return GetAdditionalWeaponSlot(additional);
        if (configured is not ("sword" or "axe" or "club" or "knife" or "greatsword" or "battleaxe" or "sledge" or "polearm" or "pickaxe")) return null;
        return NamedAppearanceSlots.TryGetValue((data.m_itemType, configured), out var mapped) ? mapped : null;
    }

    private static string GetNativeShieldFamily(ItemData item, GameObject? prefab)
    {
        // Inventory copies can have their own stats. Classify the registered prefab that owns the look.
        var source = prefab ?? item.m_dropPrefab;
        var template = source != null ? source.GetComponent<ItemDrop>()?.m_itemData?.m_shared : null;
        return ClassifyNativeShieldFamily((template ?? item.m_shared).m_timedBlockBonus);
    }

    private static string ClassifyNativeShieldFamily(float parry)
    {
        if (parry > 2f) return "buckler";
        return parry > 1f ? "shield" : "towershield";
    }

    private static AppearanceSlot GetAdditionalWeaponSlot((ItemType type, Skills.SkillType skill, ItemData.AnimationState grip) key)
    {
        if (!AdditionalWeaponSlots.TryGetValue(key, out var slot))
        {
            string id = FormattableString.Invariant($"weapon.{(int)key.type}.{(int)key.skill}.{(int)key.grip}");
            AdditionalWeaponSlots.Add(key, slot = new AppearanceSlot(id));
        }
        return slot;
    }

    internal static string GetNativeTransmogRegistrationToken(Player player, ItemData item) =>
        ReadNativeTransmogSlot(player, item)?.Read(player) ?? "";

    private static readonly AppearanceSlot PreviousShieldRegistration = new("shield");

    private static void MovePreviousAppearanceRegistration(Player player, string previous, string token, AppearanceSlot destination)
    {
        if (!player.m_customData.ContainsKey(destination.Field)) player.m_customData[destination.Field] = token;
        player.m_customData.Remove(previous);
    }

    private static AppearanceSlot? ReadNativeTransmogSlot(Player player, ItemData item)
    {
        AppearanceSlot? slot = NativeTransmogSlot(item);
        if (slot == null) return null;
        if (slot.PreviousLeftField is { } previous && player.m_customData.TryGetValue(previous, out var leftToken))
            MovePreviousAppearanceRegistration(player, previous, leftToken, slot);
        if (item.m_shared.m_itemType == ItemType.Shield)
        {
            string oldToken = PreviousShieldRegistration.Read(player);
            string oldTargetId = PreviousShieldRegistration.Target;
            if (oldTargetId.Length == 0) return slot;
            AppearanceSlot? destination = null;
            if (NativeTransmogKey(item) == oldTargetId) destination = slot;
            else if (ObjectDB.instance != null && ObjectDB.instance.TryGetItemPrefab(oldTargetId, out var prefab) &&
                     prefab != null && prefab.name == oldTargetId && GetNativeAppearancePrefabItem(prefab) is { } stored &&
                     stored.m_shared?.m_itemType == ItemType.Shield)
                destination = NativeTransmogSlot(stored, prefab);
            // A shield supplied by an absent mod can be classified when its prefab is available again.
            if (destination != null) MovePreviousAppearanceRegistration(player, PreviousShieldRegistration.Field, oldToken, destination);
            return slot;
        }
        if (item.m_shared.m_skillType != Skills.SkillType.Spears) return slot;
        var spear = NativeAppearanceSlots[(ItemType.OneHandedWeapon, Skills.SkillType.Spears)];
        string token = spear.Read(player);
        if (token.Length == 0 || token == _checkedSpearRegistration || ObjectDB.instance == null) return slot;
        ItemData? Lookup(string id)
        {
            var prefab = ObjectDB.instance.GetItemPrefab(id);
            return prefab != null && prefab.name == id ? GetNativeAppearancePrefabItem(prefab) : null;
        }
        var oldTarget = Lookup(spear.Target);
        var oldLook = Lookup(spear.Look);
        // Catalog rebuilds clear this cache, including when an optional mod adds
        // a previously missing item. Preserve its registration in the meantime.
        _checkedSpearRegistration = token;
        if (oldTarget == null || oldLook == null) return slot;
        // Only the original weapon determines which slot owns a registration.
        // An unavailable or disallowed look can stay saved while the original is drawn.
        if (GetSpecialWeaponGroupId(oldTarget) == "warpike" && ReferenceEquals(NativeTransmogSlot(oldTarget), WarpikeSlot))
        {
            MovePreviousAppearanceRegistration(player, spear.Field, token, WarpikeSlot);
            _checkedSpearRegistration = "";
        }
        return slot;
    }

    internal static bool TryGetNativeTransmogRegistration(Player player, ItemData item, out string targetPrefab, out string look)
    {
        AppearanceSlot? slot = ReadNativeTransmogSlot(player, item);
        slot?.Read(player);
        targetPrefab = slot?.Target ?? "";
        look = slot?.Look ?? NativeLookOriginal;
        return targetPrefab.Length > 0 && look.Length > 0;
    }

    internal static string GetNativeTransmogLook(Player player, ItemData item) =>
        TryGetNativeTransmogRegistration(player, item, out string target, out string look) &&
        target == NativeTransmogKey(item) && (look != NativeLookHidden || CanHideNativeTransmog(item)) ? look : NativeLookOriginal;

    private static bool SupportsNativeAppearanceStyles(ItemData item) =>
        item.m_shared?.m_itemType is ItemType.Shoulder or ItemType.Shield;

    private static int GetNativeAppearanceStyleCount(ItemData item) =>
        SupportsNativeAppearanceStyles(item)
            ? Math.Max(1, Math.Min(item.m_shared.m_variants, item.m_shared.m_icons?.Length ?? 0))
            : 1;

    private static bool IsNativeAppearanceStyleValid(ItemData item, int variant) =>
        SupportsNativeAppearanceStyles(item)
            ? variant >= 0 && variant < GetNativeAppearanceStyleCount(item) &&
                (variant == 0 || item.m_shared.m_icons![variant] != null)
            : variant == item.m_variant;

    private static string NormalizeNativeTransmogStyleKey(ItemData target, string key, int? variant) =>
        variant.HasValue && SupportsNativeAppearanceStyles(target) && variant.Value == target.m_variant &&
        key == NativeTransmogKey(target) ? NativeLookOriginal : key;

    private static int GetNativeTransmogVariant(Player player, ItemData target, ItemData look)
    {
        AppearanceSlot? slot = ReadNativeTransmogSlot(player, target);
        slot?.Read(player);
        if (slot?.Target == NativeTransmogKey(target) && slot.Look == NativeTransmogKey(look) &&
            slot.Variant is { } variant && IsNativeAppearanceStyleValid(look, variant))
            return variant;
        if (SupportsNativeAppearanceStyles(target) && NativeTransmogKey(target) == NativeTransmogKey(look))
            return target.m_variant;
        int fallback = NativeLookVariant(target, look);
        return SupportsNativeAppearanceStyles(look) && !IsNativeAppearanceStyleValid(look, fallback) ? 0 : fallback;
    }

    private static bool IsNativeTransmogSelectionApplied(Player player, ItemData target, string key, int? variant = null)
    {
        key = NormalizeNativeTransmogStyleKey(target, key, variant);
        string current = GetNativeTransmogLook(player, target);
        if (key == NativeLookOriginal || key == NativeLookHidden) return key == current;
        if (key != current) return false;
        if (!variant.HasValue) return true;
        var prefab = ObjectDB.instance?.GetItemPrefab(key);
        var look = prefab != null && prefab.name == key ? GetNativeAppearancePrefabItem(prefab) : null;
        return look != null && GetNativeTransmogVariant(player, target, look) == variant.Value;
    }

    private static void SaveNativeTransmogRegistration(Player player, ItemData item, string targetPrefab, string look, int? variant = null)
    {
        AppearanceSlot slot = ReadNativeTransmogSlot(player, item) ?? throw new ArgumentOutOfRangeException(nameof(item));
        look = NormalizeNativeTransmogStyleKey(item, look, variant);
        if (look == NativeLookOriginal) player.m_customData.Remove(slot.Field);
        else
        {
            string token = Uri.EscapeDataString(targetPrefab) + "\n" + Uri.EscapeDataString(look);
            if (look != NativeLookHidden && variant.HasValue && SupportsNativeAppearanceStyles(item))
                token += "\n" + variant.Value.ToString(CultureInfo.InvariantCulture);
            player.m_customData[slot.Field] = token;
        }
    }
}
