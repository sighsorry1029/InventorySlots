using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using ItemData = ItemDrop.ItemData;
using ItemType = ItemDrop.ItemData.ItemType;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    private sealed class AppearanceChannel
    {
        internal readonly ItemType Type;
        internal readonly string Store, Draw;
        internal readonly int Mask, OriginalMask, ZdoHash, VariantHash, QualityHash, OriginalHashKey, OriginalVariantKey;
        internal readonly AccessTools.FieldRef<Humanoid, ItemData> Equipped;

        internal AppearanceChannel(int bit, ItemType type, string field, string store, string draw, int zdoHash,
            int variantHash = 0, int qualityHash = 0)
        {
            Mask = 1 << bit;
            OriginalMask = Mask << 8;
            Type = type;
            Store = store;
            Draw = draw;
            ZdoHash = zdoHash;
            VariantHash = variantHash;
            QualityHash = qualityHash;
            OriginalHashKey = ("sighsorry.InventorySlots.Appearance.Original." + store).GetStableHashCode();
            OriginalVariantKey = variantHash == 0 ? 0 :
                ("sighsorry.InventorySlots.Appearance.OriginalVariant." + store).GetStableHashCode();
            Equipped = AccessTools.FieldRefAccess<Humanoid, ItemData>(field);
        }

        // Each hand and its back slot share a physical renderer across multiple item types.
        internal bool Accepts(ItemType type) => Type switch
        {
            ItemType.Shield => type is ItemType.Shield or ItemType.Bow or ItemType.TwoHandedWeaponLeft,
            ItemType.OneHandedWeapon => type is ItemType.OneHandedWeapon or ItemType.TwoHandedWeapon,
            _ => type == Type
        };
    }

    private sealed class AppearancePreview
    {
        internal Player Player = null!;
        internal VisEquipment Visuals = null!;
        internal ItemData Target = null!;
        internal ItemData? Look;
        internal string Key = "", Registration = "";
        internal Vector2i Cell;
        internal AppearanceChannel Channel = null!;
        internal int Hash, Variant, Quality;
    }

    private static class AppearanceRuntime
    {
        internal static readonly AppearanceChannel Utility = new(16, ItemType.Utility, "m_utilityItem",
            "SetUtilityItem", "SetUtilityEquipped", ZDOVars.s_utilityItem);
        internal static readonly AppearanceChannel Trinket = new(17, ItemType.Trinket, "m_trinketItem",
            "SetTrinketItem", "SetTrinketEquipped", ZDOVars.s_trinketItem);
        internal static readonly AppearanceChannel[] Channels =
        {
            new(0, ItemType.Helmet, "m_helmetItem", "SetHelmetItem", "SetHelmetEquipped", ZDOVars.s_helmetItem),
            new(1, ItemType.Chest, "m_chestItem", "SetChestItem", "SetChestEquipped", ZDOVars.s_chestItem),
            new(2, ItemType.Legs, "m_legItem", "SetLegItem", "SetLegEquipped", ZDOVars.s_legItem),
            new(3, ItemType.Shoulder, "m_shoulderItem", "SetShoulderItem", "SetShoulderEquipped", ZDOVars.s_shoulderItem,
                ZDOVars.s_shoulderItemVariant, ZDOVars.s_shoulderItemQuality),
            Utility, Trinket
        };

        // Each group of 16 bits contains 8 display flags and 8 original-equipment flags.
        // The first group retains the published layout for armor, hands and back.
        internal static readonly int Mask = "sighsorry.InventorySlots.Appearance.Channels".GetStableHashCode();
        internal static readonly AccessTools.FieldRef<VisEquipment, ZNetView> NetworkView =
            AccessTools.FieldRefAccess<VisEquipment, ZNetView>("m_nview");
        internal static readonly Action<Player, VisEquipment, bool> Setup =
            AccessTools.MethodDelegate<Action<Player, VisEquipment, bool>>(AccessTools.DeclaredMethod(typeof(Player), "SetupVisEquipment",
                new[] { typeof(VisEquipment), typeof(bool) }));
        internal static readonly Action<VisEquipment> Refresh =
            AccessTools.MethodDelegate<Action<VisEquipment>>(AccessTools.DeclaredMethod(typeof(VisEquipment), "UpdateEquipmentVisuals", Type.EmptyTypes));
    }

    private static Harmony? _nativeAppearanceHarmony;
    private static Harmony? _nativeHandAppearanceHarmony;
    private static Harmony? _nativeAccessoryAppearanceHarmony;
    private static bool _nativeAppearanceShuttingDown;
    private static bool _nativeAppearanceNeedsDrawPriority;
    private static bool ShouldOverrideAppearanceDraw => _nativeAppearancePreviews.Count != 0 ||
        _nativeAppearanceNeedsDrawPriority || ShowOtherPlayersOriginalEquipment;
    // One staged look per visible equipment type. A sheathed weapon moves with its
    // target between hand and back without reserving a second preview slot.
    private static readonly List<AppearancePreview> _nativeAppearancePreviews = new(8);

    private static void InitializeNativeAppearanceRendering()
    {
        var hooks = new Harmony(ModGUID + ".Appearance");
        try
        {
            // Armoire changes Set*Item arguments and Masquerade changes Set*Equipped
            // arguments. PoV calls Set*Item again from its SetupVisEquipment postfix.
            // Intercept these two boundaries without removing any third-party patch.
            foreach (AppearanceChannel channel in AppearanceRuntime.Channels)
            {
                if (channel.Type is ItemType.Utility or ItemType.Trinket) continue;
                bool cape = channel.Type == ItemType.Shoulder;
                Type[] storeArgs = cape ? new[] { typeof(int), typeof(int), typeof(int) } : new[] { typeof(int) };
                Type[] drawArgs = channel.Type == ItemType.Helmet ? new[] { typeof(int), typeof(int) } : storeArgs;
                PatchAppearanceMethod(hooks, channel.Store, storeArgs, typeof(void), cape ? nameof(WriteNativeCapeLook) : nameof(WriteNativeBodyLook), "advize.Armoire");
                PatchAppearanceMethod(hooks, channel.Draw, drawArgs, typeof(bool), cape ? nameof(DrawNativeCapeLook) : nameof(DrawNativeBodyLook), "sighsorry.Masquerade");
            }
            hooks.Patch(AccessTools.DeclaredMethod(typeof(Player), "SetupVisEquipment", new[] { typeof(VisEquipment), typeof(bool) }),
                postfix: new HarmonyMethod(typeof(InventorySlotsPlugin), nameof(ApplyNativeRagdollAppearance)));
            _nativeAppearanceNeedsDrawPriority = HasPlugin("sighsorry.Masquerade");
            _nativeAppearanceShuttingDown = false;
            _nativeAppearanceHarmony = hooks;
        }
        catch (Exception error)
        {
            hooks.UnpatchSelf();
            Log.LogWarning("Native armor appearance unavailable: " + error.GetBaseException().Message);
            return;
        }
        InitializeNativeHandAppearanceRendering();
        InitializeNativeAccessoryAppearanceRendering();
        InitializeSpearThrowAppearance();
    }

    private static void InitializeNativeAccessoryAppearanceRendering()
    {
        var hooks = new Harmony(ModGUID + ".Appearance.Accessories");
        try
        {
            foreach (var channel in AppearanceRuntime.Channels)
            {
                if (channel.Type is not (ItemType.Utility or ItemType.Trinket)) continue;
                bool trinket = channel.Type == ItemType.Trinket;
                PatchAppearanceMethod(hooks, channel.Store, new[] { trinket ? typeof(string) : typeof(int) }, typeof(void),
                    trinket ? nameof(WriteNativeTrinketLook) : nameof(WriteNativeBodyLook), "advize.Armoire");
                PatchAppearanceMethod(hooks, channel.Draw, new[] { typeof(int) }, typeof(bool),
                    nameof(DrawNativeBodyLook), "sighsorry.Masquerade");
            }
            _nativeAccessoryAppearanceHarmony = hooks;
        }
        catch (Exception error)
        {
            hooks.UnpatchSelf();
            Log.LogWarning("Native utility and trinket appearance unavailable: " + error.GetBaseException().Message);
        }
    }

    private static void PatchAppearanceMethod(Harmony hooks, string name, Type[] args, Type returnType, string callback, string after)
    {
        MethodInfo method = AccessTools.DeclaredMethod(typeof(VisEquipment), name, args);
        if (method == null || method.IsStatic || method.ReturnType != returnType)
            throw new MissingMethodException(typeof(VisEquipment).FullName, name);
        hooks.Patch(method, prefix: new HarmonyMethod(typeof(InventorySlotsPlugin), callback)
            { priority = Priority.Last, after = new[] { after } });
    }

    private static void ShutdownNativeAppearanceRendering()
    {
        Harmony? hooks = _nativeAppearanceHarmony;
        if (hooks == null) return;
        _nativeAppearancePreviews.Clear();
        _nativeAppearanceShuttingDown = true;
        try { RefreshCommittedNativeAppearance(Player.m_localPlayer); }
        finally
        {
            ShutdownSpearThrowAppearance();
            _nativeAppearanceHarmony = null;
            _nativeHandAppearanceHarmony?.UnpatchSelf();
            _nativeHandAppearanceHarmony = null;
            _nativeAccessoryAppearanceHarmony?.UnpatchSelf();
            _nativeAccessoryAppearanceHarmony = null;
            hooks.UnpatchSelf();
            _nativeAppearanceShuttingDown = false;
        }
    }

    internal static bool CanCommitNativeAppearance(ItemData target) =>
        _nativeAppearanceHarmony != null && NativeTransmogEnabled && IsNativeTransmogTarget(target) &&
        (!IsNativeHandTransmogTarget(target) || _nativeHandAppearanceHarmony != null) &&
        (target.m_shared.m_itemType is not (ItemType.Utility or ItemType.Trinket) || _nativeAccessoryAppearanceHarmony != null);

    internal static void RefreshCommittedNativeAppearance(Player? player)
    {
        if (_nativeAppearanceHarmony == null || player == null || player != Player.m_localPlayer ||
            player.GetVisEquipment() is not { } visual || visual == null) return;
        var view = AppearanceRuntime.NetworkView(visual);
        if (view == null || !view.IsOwner()) return;
        // Let the setters relinquish each previously owned channel with its real
        // quality, even if two different items happened to render the same hash.
        try { AppearanceRuntime.Setup(player, visual, false); }
        finally
        {
            if ((_nativeAppearanceShuttingDown || !NativeTransmogEnabled) && view.GetZDO() is { } zdo &&
                zdo.GetInt(AppearanceRuntime.Mask) != 0) zdo.Set(AppearanceRuntime.Mask, 0);
        }
        AppearanceRuntime.Refresh(visual);
    }

    private static void WriteNativeBodyLook(VisEquipment __instance, MethodBase __originalMethod, ref int __0)
    {
        int variant = 0;
        WriteNativeAppearance(__instance, AppearanceRuntime.Channels, __originalMethod.Name, ref __0, ref variant, 0);
    }

    private static void WriteNativeCapeLook(VisEquipment __instance, ref int __0, ref int __1, int __2) =>
        WriteNativeAppearance(__instance, AppearanceRuntime.Channels, "SetShoulderItem", ref __0, ref __1, __2);

    private static void WriteNativeTrinketLook(VisEquipment __instance, ref string __0)
    {
        int hash = 0, variant = 0;
        string? look = WriteNativeAppearance(__instance, AppearanceRuntime.Channels, "SetTrinketItem", ref hash, ref variant, 0);
        if (look != null) __0 = look;
    }

    private static string? WriteNativeAppearance(VisEquipment visual, AppearanceChannel[] channels, string method,
        ref int hash, ref int variant, int quality)
    {
        if (GetLocalAppearanceZdo(visual, out var player) is not { } zdo) return null;
        foreach (AppearanceChannel channel in channels)
        {
            if (channel.Store != method) continue;
            ItemData? item = channel.Equipped(player);
            string? look = _nativeAppearanceShuttingDown ? null : ResolveNativeAppearance(player, channel, item, ref hash, ref variant);
            PublishAppearanceChannel(zdo, channel, look != null, item, hash, variant, quality);
            return look;
        }
        return null;
    }

    private static ZDO? GetLocalAppearanceZdo(VisEquipment visual, out Player player)
    {
        player = Player.m_localPlayer;
        if (_nativeAppearanceHarmony == null || player == null || !ReferenceEquals(player.GetVisEquipment(), visual)) return null;
        var view = AppearanceRuntime.NetworkView(visual);
        return view != null && view.IsOwner() ? view.GetZDO() : null;
    }

    private static void PublishAppearanceChannel(ZDO zdo, AppearanceChannel channel, bool claimed, ItemData? item,
        int hash, int variant, int quality, bool emptyOriginal = false)
    {
        int mask = zdo.GetInt(AppearanceRuntime.Mask);
        int next = claimed ? mask | channel.Mask : mask & ~channel.Mask;
        next = PublishOriginalAppearance(zdo, channel, next, claimed ? item : null, hash, variant, emptyOriginal);
        // Vanilla skips equal hashes even when two items with different qualities share a look.
        if (channel.QualityHash != 0 && (claimed || (mask & channel.Mask) != 0) && zdo.GetInt(channel.QualityHash) != quality)
            zdo.Set(channel.QualityHash, quality);
        if (mask != next) zdo.Set(AppearanceRuntime.Mask, next);
    }

    private static int PublishOriginalAppearance(ZDO zdo, AppearanceChannel channel, int mask, ItemData? item, int display, int variant,
        bool emptyOriginal = false)
    {
        if (item != null || emptyOriginal)
        {
            // Earlier appearance patches may already have replaced the incoming setter
            // arguments. Read the owner's equipped item for the actual model and pattern.
            string original = item != null ? NativeTransmogKey(item) : "";
            int hash = original.Length == 0 ? 0 : original.GetStableHashCode();
            int originalVariant = item?.m_variant ?? 0;
            if ((hash != 0 || emptyOriginal) && (hash != display || (channel.VariantHash != 0 && originalVariant != variant)))
            {
                // ZDO.Set advances its revision only on changes. Send even a zero pattern:
                // a peer can retain a previous equipped shield's nonzero value when a key
                // was removed locally, because Deserialize merges the received fields.
                zdo.Set(channel.OriginalHashKey, hash);
                if (channel.OriginalVariantKey != 0) zdo.Set(channel.OriginalVariantKey, originalVariant);
                return mask | channel.OriginalMask;
            }
        }
        if ((mask & channel.OriginalMask) != 0)
        {
            zdo.RemoveInt(channel.OriginalHashKey);
            if (channel.OriginalVariantKey != 0) zdo.RemoveInt(channel.OriginalVariantKey);
        }
        return mask & ~channel.OriginalMask;
    }

    // Trinkets take the prefab name at the owner's setter and the hash at draw time.
    // Null leaves the incoming setter alone; an empty prefab name deliberately hides it.
    private static string? ResolveNativeAppearance(Player player, AppearanceChannel channel, ItemData? item, ref int hash, ref int variant)
    {
        if (!NativeTransmogEnabled || !IsNativeTransmogTarget(item) || !channel.Accepts(item!.m_shared.m_itemType)) return null;
        string key = GetNativeTransmogLook(player, item);
        // PoV's old per-item look stays in its own save data while native Appearance owns its presentation.
        if (key == NativeLookOriginal && item.m_customData?.ContainsKey("valheiman.equipment.v1.look") != true) return null;
        if (key == NativeLookHidden && CanHideNativeTransmog(item)) { hash = 0; variant = 0; return ""; }
        if (key != NativeLookOriginal && key != NativeLookHidden && ResolveNativeLookPrefab(key) is { } look &&
            IsNativeTransmogCompatible(item, look) &&
            !((channel == HandRuntime.LeftBack || channel == HandRuntime.RightBack) && UseOriginalSheathedAppearance(item, look)))
        {
            hash = key.GetStableHashCode();
            variant = GetNativeTransmogVariant(player, item, look);
            return key;
        }
        // The real item also supplies the stowed model when only the held looks match.
        string original = NativeTransmogKey(item);
        hash = original.Length > 0 ? original.GetStableHashCode() : 0;
        variant = item.m_variant;
        return original;
    }

    private static ItemData? ResolveNativeLookPrefab(string key) =>
        ObjectDB.instance != null && ObjectDB.instance.TryGetItemPrefab(key, out GameObject prefab) &&
        prefab != null && prefab.name == key ? GetNativeAppearancePrefabItem(prefab) : null;

    private static int NativeLookVariant(ItemData target, ItemData look) =>
        target.m_shared.m_itemType == ItemType.Shield
            ? (target.m_variant >= 0 && target.m_variant < look.m_shared.m_variants ? target.m_variant : 0)
            : look.m_variant;

    private static void ApplyNativeRagdollAppearance(Player __instance, VisEquipment visEq, bool isRagdoll)
    {
        if (!isRagdoll || _nativeAppearanceShuttingDown || !NativeTransmogEnabled || __instance != Player.m_localPlayer || visEq == null) return;
        var view = AppearanceRuntime.NetworkView(visEq);
        if (view == null || !view.IsOwner() || view.GetZDO() is not { } zdo) return;
        int mask = 0;
        for (int i = 0; i < AppearanceRuntime.Channels.Length; i++)
        {
            var channel = AppearanceRuntime.Channels[i];
            if (_nativeAccessoryAppearanceHarmony == null && channel.Type is (ItemType.Utility or ItemType.Trinket)) continue;
            ItemData? item = channel.Equipped(__instance);
            int hash = 0, variant = 0;
            string? look = ResolveNativeAppearance(__instance, channel, item, ref hash, ref variant);
            if (look == null) continue;
            switch (channel.Type)
            {
                case ItemType.Helmet: visEq.SetHelmetItem(hash); break;
                case ItemType.Chest: visEq.SetChestItem(hash); break;
                case ItemType.Legs: visEq.SetLegItem(hash); break;
                case ItemType.Shoulder: visEq.SetShoulderItem(hash, variant, item!.m_quality); break;
                case ItemType.Utility: visEq.SetUtilityItem(hash); break;
                case ItemType.Trinket: visEq.SetTrinketItem(look); break;
            }
            mask = PublishOriginalAppearance(zdo, channel, mask | channel.Mask, item, hash, variant);
        }
        if (mask != 0) zdo.Set(AppearanceRuntime.Mask, mask);
    }

    private static void DrawNativeBodyLook(VisEquipment __instance, MethodBase __originalMethod, ref int __0)
    {
        if (!ShouldOverrideAppearanceDraw) return;
        foreach (var channel in AppearanceRuntime.Channels)
        {
            if (channel.Draw != __originalMethod.Name) continue;
            int variant = 0, quality = 0;
            DrawNativeAppearance(__instance, channel, ref __0, ref variant, ref quality);
            return;
        }
    }

    private static void DrawNativeCapeLook(VisEquipment __instance, ref int __0, ref int __1, ref int __2)
    {
        if (ShouldOverrideAppearanceDraw)
            DrawNativeAppearance(__instance, AppearanceRuntime.Channels[3], ref __0, ref __1, ref __2);
    }

    private static void DrawNativeAppearance(VisEquipment visual, AppearanceChannel channel, ref int hash, ref int variant, ref int quality)
    {
        if (!NativeTransmogEnabled) return;
        foreach (var preview in _nativeAppearancePreviews)
        {
            if (channel != preview.Channel || !ReferenceEquals(visual, preview.Visuals) ||
                preview.Target.m_gridPos != preview.Cell || !OwnsNativePreview(preview) ||
                !ReferenceEquals(channel.Equipped(preview.Player), preview.Target)) continue;
            bool originalBack = (channel == HandRuntime.LeftBack || channel == HandRuntime.RightBack) && preview.Look != null &&
                UseOriginalSheathedAppearance(preview.Target, preview.Look);
            hash = originalBack ? NativeTransmogKey(preview.Target).GetStableHashCode() : preview.Hash;
            variant = originalBack ? preview.Target.m_variant : preview.Variant;
            quality = preview.Quality;
            return;
        }
        if ((!ShowOtherPlayersOriginalEquipment && !_nativeAppearanceNeedsDrawPriority) || !visual.m_isPlayer) return;
        var view = AppearanceRuntime.NetworkView(visual);
        if (view == null || view.GetZDO() is not { } zdo) return;
        int mask = zdo.GetInt(AppearanceRuntime.Mask);
        if ((mask & channel.Mask) == 0) return;
        if (ShowOtherPlayersOriginalEquipment && (mask & channel.OriginalMask) != 0 && !view.IsOwner())
        {
            int original = zdo.GetInt(channel.OriginalHashKey);
            if ((original == 0 && channel == HandRuntime.Left) ||
                (original != 0 && ObjectDB.instance != null && ObjectDB.instance.TryGetItemPrefab(original, out _)))
            {
                hash = original;
                if (channel.OriginalVariantKey != 0) variant = zdo.GetInt(channel.OriginalVariantKey);
                if (channel.QualityHash != 0) quality = zdo.GetInt(channel.QualityHash);
                return;
            }
        }
        if (!_nativeAppearanceNeedsDrawPriority) return;
        hash = zdo.GetInt(channel.ZdoHash);
        if (channel.VariantHash != 0) variant = zdo.GetInt(channel.VariantHash);
        if (channel.QualityHash != 0) quality = zdo.GetInt(channel.QualityHash);
    }

    // Preview changes draw arguments on the local player's equipped model.
    private static AppearancePreview? StartNativeAppearancePreview(PovCharacterView view, ItemData? look, bool hidden,
        string? prefabName = null, int? variant = null)
    {
        ItemData? target = view.Target;
        if (target == null || !ValidatePathOfValheimanLookTarget(view)) return null;
        AppearanceChannel? channel = IsNativeHandTransmogTarget(target)
            ? HandRuntime.PreviewChannel(view.Player, target)
            : Array.Find(AppearanceRuntime.Channels, entry => entry.Type == target.m_shared.m_itemType);
        VisEquipment visual = view.Player.GetVisEquipment();
        bool original = prefabName == null && ReferenceEquals(target, look);
        if (channel == null || visual == null || (hidden ? !CanHideNativeTransmog(target) :
            !original && !IsNativeTransmogCompatible(target, look))) return null;
        var preview = CreateAppearancePreview(view.Player, visual, channel, target, look, hidden, prefabName, variant);
        if (preview == null) return null;
        _nativeAppearancePreviews.RemoveAll(previous => ReferenceEquals(previous.Target, target) || previous.Channel == channel);
        _nativeAppearancePreviews.Add(preview);
        try { AppearanceRuntime.Refresh(visual); }
        catch { ClearPathOfValheimanLookPreview(); throw; }
        return preview;
    }

    private static AppearancePreview? CreateAppearancePreview(Player player, VisEquipment visual, AppearanceChannel channel,
        ItemData target, ItemData? look, bool hidden, string? prefabName, int? variant = null)
    {
        string? name = prefabName ?? (look != null ? NativeTransmogKey(look) : null);
        if (!hidden && string.IsNullOrEmpty(name)) return null;
        bool original = !hidden && prefabName == null;
        if (!hidden && !original && (look == null ||
            variant.HasValue && !IsNativeAppearanceStyleValid(look, variant.Value))) return null;
        int selectedVariant = hidden ? 0 : original ? target.m_variant :
            variant ?? GetNativeTransmogVariant(player, target, look!);
        return new AppearancePreview
        {
            Player = player, Visuals = visual, Target = target, Cell = target.m_gridPos, Channel = channel,
            Look = look, Key = hidden ? NativeLookHidden : prefabName ?? NativeLookOriginal,
            Registration = GetNativeTransmogRegistrationToken(player, target),
            Hash = hidden ? 0 : name!.GetStableHashCode(), Variant = selectedVariant, Quality = target.m_quality
        };
    }

    private static bool OwnsNativePreview(AppearancePreview preview) =>
        _povCharacterView is { Active: true, Closing: false, Tab: AppearanceTab } view &&
        ReferenceEquals(Player.m_localPlayer, preview.Player) && ReferenceEquals(view.Player, preview.Player) &&
        ReferenceEquals(preview.Player.GetVisEquipment(), preview.Visuals);

    private static AppearancePreview? FindNativeAppearancePreview(ItemData? target)
    {
        foreach (var preview in _nativeAppearancePreviews)
            if (ReferenceEquals(preview.Target, target)) return preview;
        return null;
    }

    private static bool IsPermittedNativeAppearancePreview(AppearancePreview preview) =>
        preview.Key == NativeLookOriginal || (preview.Key == NativeLookHidden ? CanHideNativeTransmog(preview.Target) :
            IsNativeTransmogCompatible(preview.Target, preview.Look));

    private static bool IsKnownNativeAppearancePreview(AppearancePreview preview) =>
        IsPermittedNativeAppearancePreview(preview) && (preview.Key == NativeLookOriginal || preview.Key == NativeLookHidden ||
            preview.Key == NativeTransmogKey(preview.Target) ||
            IsNativeTransmogLookAvailable(preview.Player, preview.Key));

    private static void RestoreNativeAppearancePreviews(List<AppearancePreview> drafts)
    {
        foreach (var draft in drafts)
        {
            var target = draft.Target;
            if (!OwnsNativePreview(draft) || draft.Cell != target.m_gridPos || !IsEquippedAppearanceTarget(draft.Player, target) ||
                draft.Registration != GetNativeTransmogRegistrationToken(draft.Player, target) || !IsKnownNativeAppearancePreview(draft)) continue;
            if (draft.Key == NativeLookOriginal) draft.Variant = target.m_variant;
            else if (draft.Look is { } look && SupportsNativeAppearanceStyles(look) && !IsNativeAppearanceStyleValid(look, draft.Variant)) continue;
            if (IsNativeHandTransmogTarget(target)) draft.Channel = HandRuntime.PreviewChannel(draft.Player, target);
            draft.Quality = target.m_quality;
            _nativeAppearancePreviews.Add(draft);
        }
    }

    private static void RefreshNativeAppearanceAdminGrants(Player player)
    {
        if (_povCharacterView is not { Active: true, Closing: false, Tab: AppearanceTab } view || !ReferenceEquals(view.Player, player)) return;
        view.RefreshAt = 0f;
        if (_nativeAppearancePreviews.RemoveAll(preview => ReferenceEquals(preview.Player, player) && !IsKnownNativeAppearancePreview(preview)) > 0)
            RefreshAppearanceAfterPreview(player.GetVisEquipment());
    }

    private static void ValidatePathOfValheimanLookPreview()
    {
        if (_nativeAppearancePreviews.Count == 0) return;
        var first = _nativeAppearancePreviews[0];
        if (!NativeTransmogEnabled || !OwnsNativePreview(first) || !CanShowPathOfValheimanCharacter(first.Player) ||
            !InventoryGui.IsVisible())
        {
            ClearPathOfValheimanLookPreview();
            return;
        }
        var inventory = first.Player.GetInventory();
        bool changed = false;
        for (int i = _nativeAppearancePreviews.Count - 1; i >= 0; i--)
        {
            var preview = _nativeAppearancePreviews[i];
            if (preview.Target.m_gridPos != preview.Cell ||
                !ReferenceEquals(inventory.GetItemAt(preview.Cell.x, preview.Cell.y), preview.Target) ||
                !IsEquippedAppearanceTarget(preview.Player, preview.Target) || !preview.Channel.Accepts(preview.Target.m_shared.m_itemType))
            {
                _nativeAppearancePreviews.RemoveAt(i);
                changed = true;
                continue;
            }
            if (!IsNativeHandTransmogTarget(preview.Target)) continue;
            var channel = HandRuntime.PreviewChannel(preview.Player, preview.Target);
            changed |= channel != preview.Channel;
            preview.Channel = channel;
        }
        if (changed) RefreshAppearanceAfterPreview(first.Visuals);
    }

    private static void ClearNativeAppearancePreview(ItemData? target)
    {
        if (FindNativeAppearancePreview(target) is not { } preview) return;
        _nativeAppearancePreviews.Remove(preview);
        RefreshAppearanceAfterPreview(preview.Visuals);
    }

    private static void ClearPathOfValheimanLookPreview()
    {
        if (_nativeAppearancePreviews.Count == 0) return;
        var visual = _nativeAppearancePreviews[0].Visuals;
        _nativeAppearancePreviews.Clear();
        RefreshAppearanceAfterPreview(visual);
    }

    private static void RefreshAppearanceAfterPreview(VisEquipment visual)
    {
        if (visual == null) return;
        try { AppearanceRuntime.Refresh(visual); }
        catch (Exception error) { Log.LogWarning("Could not refresh appearance after preview: " + error.GetBaseException().Message); }
    }
}
