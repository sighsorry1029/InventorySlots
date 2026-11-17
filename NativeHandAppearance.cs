using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using BepInEx.Bootstrap;
using HarmonyLib;
using ItemData = ItemDrop.ItemData;
using ItemType = ItemDrop.ItemData.ItemType;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    private static class HandRuntime
    {
        internal static readonly AppearanceChannel Left = new(4, ItemType.Shield, "m_leftItem", "SetLeftItem",
            "SetLeftHandEquipped", ZDOVars.s_leftItem, ZDOVars.s_leftItemVariant, ZDOVars.s_leftItemQuality);
        internal static readonly AppearanceChannel Right = new(5, ItemType.OneHandedWeapon, "m_rightItem", "SetRightItem",
            "SetRightHandEquipped", ZDOVars.s_rightItem, qualityHash: ZDOVars.s_rightItemQuality);
        internal static readonly AppearanceChannel LeftBack = new(6, ItemType.Shield, "m_hiddenLeftItem", "SetLeftBackItem",
            "SetBackEquipped", ZDOVars.s_leftBackItem, ZDOVars.s_leftBackItemVariant, ZDOVars.s_leftBackItemQuality);
        internal static readonly AppearanceChannel RightBack = new(7, ItemType.OneHandedWeapon, "m_hiddenRightItem", "SetRightBackItem",
            "SetBackEquipped", ZDOVars.s_rightBackItem, qualityHash: ZDOVars.s_rightBackItemQuality);
        internal static readonly AppearanceChannel[] Channels = { Left, Right, LeftBack, RightBack };

        internal static AppearanceChannel PreviewChannel(Player player, ItemData target)
        {
            if (Left.Accepts(target.m_shared.m_itemType))
                return ReferenceEquals(LeftBack.Equipped(player), target) ? LeftBack : Left;
            return ReferenceEquals(RightBack.Equipped(player), target) ? RightBack : Right;
        }

    }

    private static void InitializeNativeHandAppearanceRendering()
    {
        var hooks = new Harmony(ModGUID + ".Appearance.Hands");
        try
        {
            Type[] two = { typeof(int), typeof(int) };
            Type[] three = { typeof(int), typeof(int), typeof(int) };
            foreach (var channel in HandRuntime.Channels)
            {
                bool left = channel.Type == ItemType.Shield;
                PatchAppearanceMethod(hooks, channel.Store, left ? three : two, typeof(void),
                    left ? nameof(WriteNativeLeftItemLook) : nameof(WriteNativeRightItemLook), "advize.Armoire");
            }
            PatchAppearanceMethod(hooks, HandRuntime.Left.Draw, three, typeof(bool), nameof(DrawNativeLeftHandLook), "sighsorry.Masquerade");
            PatchAppearanceMethod(hooks, HandRuntime.Right.Draw, two, typeof(bool), nameof(DrawNativeRightHandLook), "sighsorry.Masquerade");
            Type[] back = { typeof(int), typeof(int), typeof(int), typeof(int), typeof(int) };
            PatchAppearanceMethod(hooks, HandRuntime.LeftBack.Draw, back, typeof(bool), nameof(DrawNativeBackLooks), "sighsorry.Masquerade");
            _nativeHandAppearanceHarmony = hooks;
        }
        catch (Exception error)
        {
            hooks.UnpatchSelf();
            Log.LogWarning("Native weapon and shield appearance unavailable: " + error.GetBaseException().Message);
        }
    }

    private const string ArmoryGuid = "MidnightsFX.ValheimArmory";
    private static bool _checkedArmoryMirror;
    private static HashSet<int>? _armoryMirrorHashes;

    // Armory fills this set when it generates pairs. Keep the live set, and recheck the
    // optional hook when ObjectDB registers its prefabs again (including late registration).
    private static void ResetArmoryMirrorLookup()
    {
        _checkedArmoryMirror = false;
        _armoryMirrorHashes = null;
    }

    private static bool IsArmoryMirroredWeapon(int prefabHash)
    {
        if (!_checkedArmoryMirror)
        {
            _checkedArmoryMirror = true;
            if (Chainloader.PluginInfos.TryGetValue(ArmoryGuid, out var plugin) && plugin.Instance != null)
            {
                try
                {
                    _armoryMirrorHashes = FindArmoryMirrorRegistry(plugin.Instance.GetType().Assembly);
                }
                catch (Exception e) { Log.LogWarning("ValheimArmory dual-hand appearance unavailable: " + e.GetBaseException().Message); }
            }
        }
        return _armoryMirrorHashes?.Contains(prefabHash) == true;
    }

    private static HashSet<int>? FindArmoryMirrorRegistry(Assembly assembly)
    {
        var duals = assembly.GetType("ValheimArmory.patches.DualWeapons");
        var registry = duals?.GetField("DualHashes", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        var mirror = assembly.GetType("ValheimArmory.patches.DualWeaponVisuals+LeftHandMirror");
        var postfix = mirror?.GetMethod("Postfix", new[] { typeof(Humanoid), typeof(VisEquipment), typeof(bool) });
        var setup = AccessTools.DeclaredMethod(typeof(Humanoid), "SetupVisEquipment", new[] { typeof(VisEquipment), typeof(bool) });
        if (registry?.FieldType != typeof(HashSet<int>) || postfix?.IsStatic != true || postfix.ReturnType != typeof(void) ||
            Harmony.GetPatchInfo(setup)?.Postfixes.Any(p => p.owner == ArmoryGuid && p.PatchMethod == postfix) != true)
            return null;
        var code = PatchProcessor.GetOriginalInstructions(postfix);
        var left = AccessTools.DeclaredField(typeof(Humanoid), "m_leftItem");
        var right = AccessTools.DeclaredField(typeof(Humanoid), "m_rightItem");
        var contains = AccessTools.DeclaredMethod(typeof(HashSet<int>), nameof(HashSet<int>.Contains), new[] { typeof(int) });
        var setter = AccessTools.DeclaredMethod(typeof(VisEquipment), "SetLeftItem", new[] { typeof(int), typeof(int), typeof(int) });
        return code.Any(c => c.opcode == OpCodes.Ldfld && Equals(c.operand, left)) &&
            code.Any(c => c.opcode == OpCodes.Ldfld && Equals(c.operand, right)) &&
            code.Any(c => c.opcode == OpCodes.Ldsfld && Equals(c.operand, registry)) &&
            code.Any(c => c.Calls(contains)) && code.Count(c => c.Calls(setter)) == 1 ? (HashSet<int>?)registry.GetValue(null) : null;
    }

    private static void WriteNativeLeftItemLook(VisEquipment __instance, MethodBase __originalMethod, ref int __0, ref int __1, ref int __2)
    {
        if (__originalMethod.Name == HandRuntime.Left.Store && !_nativeAppearanceShuttingDown && NativeTransmogEnabled &&
            TryWriteDualLeftLook(__instance, ref __0, ref __1, ref __2)) return;
        WriteNativeAppearance(__instance, HandRuntime.Channels, __originalMethod.Name, ref __0, ref __1, __2);
    }

    private static bool TryWriteDualLeftLook(VisEquipment visual, ref int hash, ref int variant, ref int quality)
    {
        var player = Player.m_localPlayer;
        if (player == null || !ReferenceEquals(player.GetVisEquipment(), visual) || HandRuntime.Left.Equipped(player) != null ||
            HandRuntime.Right.Equipped(player) is not { } right || !IsSupportedDualHandAppearance(right)) return false;

        int original = NativeTransmogKey(right).GetStableHashCode();
        int displayed = original, pattern = right.m_variant;
        if (GetLocalAppearanceZdo(visual, out _) is not { } zdo ||
            ResolveNativeAppearance(player, HandRuntime.Right, right, ref displayed, ref pattern) == null || displayed == original)
            return false;
        bool mirroredOriginal = IsArmoryMirroredWeapon(original), mirroredLook = IsArmoryMirroredWeapon(displayed);
        if (!mirroredOriginal && !mirroredLook) return false;

        // Vanilla first writes zero and Armory can then write the real weapon's hash. Both
        // calls need the final left visual so repeated equipment refreshes don't churn the ZDO.
        hash = mirroredLook ? displayed : 0;
        variant = mirroredLook ? pattern : 0;
        quality = right.m_quality;
        PublishAppearanceChannel(zdo, HandRuntime.Left, true, mirroredOriginal ? right : null, hash, variant, quality,
            emptyOriginal: !mirroredOriginal);
        return true;
    }

    private static void WriteNativeRightItemLook(VisEquipment __instance, MethodBase __originalMethod, ref int __0, int __1)
    {
        int variant = 0;
        WriteNativeAppearance(__instance, HandRuntime.Channels, __originalMethod.Name, ref __0, ref variant, __1);
    }

    private static void DrawNativeLeftHandLook(VisEquipment __instance, ref int __0, ref int __1, ref int __2)
    {
        if (!ShouldOverrideAppearanceDraw || !NativeTransmogEnabled) return;
        foreach (var preview in _nativeAppearancePreviews)
        {
            if (preview.Channel != HandRuntime.Right || !ReferenceEquals(preview.Visuals, __instance) ||
                !OwnsNativePreview(preview) || preview.Cell != preview.Target.m_gridPos ||
                !ReferenceEquals(HandRuntime.Right.Equipped(preview.Player), preview.Target) ||
                HandRuntime.Left.Equipped(preview.Player) != null || !IsSupportedDualHandAppearance(preview.Target)) continue;
            bool mirror = IsArmoryMirroredWeapon(preview.Hash);
            __0 = mirror ? preview.Hash : 0;
            __1 = mirror ? preview.Variant : 0;
            __2 = preview.Quality;
            return;
        }
        DrawNativeAppearance(__instance, HandRuntime.Left, ref __0, ref __1, ref __2);
    }

    private static void DrawNativeRightHandLook(VisEquipment __instance, ref int __0, ref int __1)
    {
        if (!ShouldOverrideAppearanceDraw) return;
        int variant = 0;
        DrawNativeAppearance(__instance, HandRuntime.Right, ref __0, ref variant, ref __1);
    }

    private static void DrawNativeBackLooks(VisEquipment __instance, ref int __0, ref int __1, ref int __2, ref int __3, ref int __4)
    {
        if (!ShouldOverrideAppearanceDraw) return;
        DrawNativeAppearance(__instance, HandRuntime.LeftBack, ref __0, ref __2, ref __3);
        int rightVariant = 0;
        DrawNativeAppearance(__instance, HandRuntime.RightBack, ref __1, ref rightVariant, ref __4);
    }
}
