using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace InventorySlots;

[HarmonyPatch(typeof(InventoryGui), "OnDestroy")]
internal static class InventoryGuiCraftingViewDestroyPatch
{
    private static void Prefix(InventoryGui __instance)
    {
        InventorySlotsPlugin.ForgetCharacterCraftingRefresh(__instance);
        CraftingRecipeRowReuse.Clear(__instance);
        InventorySlotsPlugin.ClearSuppressedCraftingScrollbars(__instance);
        InventorySlotsPlugin.ClearPathOfValheimanCraftingWindowUi(__instance);
        InventorySlotsPlugin.ClearPathOfValheimanCharacterUi();
        InventorySlotsPlugin.CancelInventoryClosingLayout(__instance);
        InventorySlotsPlugin.RestoreCraftingStationLevelLayout(__instance);
        InventorySlotsPlugin.DestroyCraftingListViewUi(__instance);
        InventorySlotsPlugin.ClearPathOfValheimanCraftingUi(__instance);
        InventorySlotsPlugin.ClearPathOfValheimanStoragePanels();
        InventorySlotsPlugin.ClearEquipmentPanelLayout();
    }
}

[HarmonyPatch(typeof(ScrollRect), nameof(ScrollRect.OnScroll))]
[HarmonyPriority(Priority.First)]
internal static class CraftingTooltipUnderlyingScrollRectGuardPatch
{
    private static bool Prefix(ScrollRect __instance, PointerEventData __0)
    {
        if (!InventorySlotsPlugin.TryHandleCraftingPointerScroll(__instance, __0))
        {
            return true;
        }

        __0.Use();
        return false;
    }
}

[HarmonyPatch(typeof(InventoryGui), "UpdateCraftingPanel")]
[HarmonyPriority(Priority.First)]
[HarmonyBefore(new[] { "org.bepinex.plugins.jewelcrafting" })]
internal static class InventoryGuiJewelcraftingPrimaryTabPreflightPatch
{
    private static void Prefix(InventoryGui __instance)
    {
        InventorySlotsPlugin.NormalizeJewelcraftingSocketTabForPrimaryCraftingTab(__instance);
    }
}

[HarmonyPatch(typeof(InventoryGui), "UpdateCraftingPanel")]
[HarmonyPriority(Priority.Last)]
[HarmonyAfter(new[] { "com.maxsch.valheim.vnei", "org.bepinex.plugins.jewelcrafting", "Azumatt.Recycle_N_Reclaim" })]
internal static class InventoryGuiCraftingPanelRedesignPatch
{
    [HarmonyAfter("treextr.pathofvalheiman")]
    private static void Postfix(InventoryGui __instance, bool __runOriginal)
    {
        InventorySlotsPlugin.ApplyPathOfValheimanStationSalvagePolicy(__instance);
        if (InventorySlotsPlugin.SkippedHiddenCraftingRows(__instance)) return;
        InventorySlotsPlugin.UpdateCraftingPanelRedesign(__instance, CraftingPanelUpdateReason.StateChanged);
        if (__runOriginal) InventorySlotsPlugin.ForgetCharacterCraftingRefresh(__instance);
    }
}

[HarmonyPatch(typeof(InventoryGui), "UpdateRecipe")]
[HarmonyPriority(Priority.Last)]
[HarmonyAfter(new[] { "org.bepinex.plugins.jewelcrafting", "Azumatt.Recycle_N_Reclaim" })]
internal static class InventoryGuiCraftingRecipeRedesignPatch
{
    // The last native tick after Hide re-enables vanilla details/buttons. Keep
    // the rendered layout intact without rebuilding the redesign during outro.
    private static bool Prefix(InventoryGui __instance) =>
        !InventorySlotsPlugin.IsInventoryClosingLayoutPending(__instance);

    [HarmonyAfter("treextr.pathofvalheiman")]
    private static void Postfix(InventoryGui __instance)
    {
        // Vanilla calls UpdateRecipe every visible frame, including idle frames.
        InventorySlotsPlugin.UpdateCraftingPanelRedesign(__instance, CraftingPanelUpdateReason.FrameTick);
    }
}

[HarmonyPatch(typeof(InventoryGui), "OnVariantSelected")]
internal static class InventoryGuiCraftingRecipeVariantSelectedPatch
{
    private static void Postfix(InventoryGui __instance, int index)
    {
        InventorySlotsPlugin.OnCraftingRecipeVariantSelected(__instance, index);
    }
}

[HarmonyPatch(typeof(InventoryGui), "UpdateRecipeList")]
[HarmonyPriority(Priority.First)]
[HarmonyBefore(new[] { "org.bepinex.plugins.jewelcrafting" })]
internal static class InventoryGuiJewelcraftingRecipeListPrimaryTabPreflightPatch
{
    private static void Prefix(InventoryGui __instance, out GameObject? __state)
    {
        __state = null;
        InventorySlotsPlugin.NormalizeJewelcraftingSocketTabForPrimaryCraftingTab(__instance);
        __state = InventorySlotsPlugin.PrepareCraftingRecipeListRebuild(__instance);
    }

    private static Exception? Finalizer(InventoryGui __instance, GameObject? __state, Exception? __exception)
    {
        if (__exception != null) InventorySlotsPlugin.RestoreFailedCraftingRecipeListRebuild(__instance, __state);
        return __exception;
    }
}

[HarmonyPatch(typeof(InventoryGui), "UpdateRecipeList")]
[HarmonyPriority(Priority.Last)]
[HarmonyAfter(new[] { "com.maxsch.valheim.vnei", "org.bepinex.plugins.jewelcrafting" })]
internal static class InventoryGuiCraftingRecipeListRedesignPatch
{
    private static void Postfix(InventoryGui __instance)
    {
        InventorySlotsPlugin.OnCraftingRecipeListUpdated(__instance);
    }
}

[HarmonyPatch(typeof(InventoryGui), "OnCraftPressed")]
[HarmonyPriority(Priority.First)]
[HarmonyBefore(new[] { "org.bepinex.plugins.jewelcrafting" })]
internal static class InventoryGuiCraftingQueueStartPatch
{
    private static bool Prefix(InventoryGui __instance)
    {
        if (InventorySlotsPlugin.IsPathOfValheimanCharacterActive(__instance) ||
            InventorySlotsPlugin.HasPendingCharacterCraftingRefresh(__instance) || !InventorySlotsPlugin.CanStartCraftingAction(__instance))
        {
            return false;
        }

        InventorySlotsPlugin.BeginCraftingInventoryLimitNotice();
        InventorySlotsPlugin.PrepareCraftingQueue(__instance);
        return true;
    }

    private static void Postfix(InventoryGui __instance)
    {
        if (InventorySlotsPlugin.EndCraftingInventoryLimitNotice(showMessage: true))
        {
            InventorySlotsPlugin.ClearCraftingQueue();
        }

        InventorySlotsPlugin.ValidateCraftingQueueStarted(__instance);
    }

    private static Exception? Finalizer(Exception? __exception)
    {
        InventorySlotsPlugin.EndCraftingInventoryLimitNotice(showMessage: false);
        return __exception;
    }
}

[HarmonyPatch(typeof(InventoryGui), "OnCraftCancelPressed")]
internal static class InventoryGuiCraftingQueueCancelPatch
{
    private static void Postfix()
    {
        InventorySlotsPlugin.ClearCraftingQueue();
    }
}

[HarmonyPatch(typeof(InventoryGui), "DoCrafting")]
internal static class InventoryGuiCraftingQuantityCommitPatch
{
    internal static bool Ready { get; private set; }

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        List<CodeInstruction> code = instructions.ToList();
        MethodInfo? refresh = typeof(InventoryGui).GetMethod("UpdateCraftingPanel",
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly, null, new[] { typeof(bool) }, null);
        int call = refresh == null ? -1 : code.FindIndex(instruction => instruction.Calls(refresh));
        Ready = call >= 2 && code[call - 2].opcode == OpCodes.Ldarg_0 && code[call - 1].opcode == OpCodes.Ldc_I4_0 &&
                code.FindLastIndex(instruction => instruction.Calls(refresh)) == call;
        if (!Ready)
        {
            InventorySlotsPlugin.Log.LogWarning("Could not identify the successful crafting panel refresh. Remaining quantity tracking is unavailable.");
            return code;
        }

        // Vanilla refreshes the panel after adding the item and settling its cost. Failed crafts skip this call.
        code.InsertRange(call, new[]
        {
            new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(code[call]),
            new CodeInstruction(OpCodes.Call, typeof(InventorySlotsPlugin).GetMethod(nameof(InventorySlotsPlugin.ObserveSuccessfulCraft),
                BindingFlags.Static | BindingFlags.NonPublic))
        });
        return code;
    }
}

[HarmonyPatch(typeof(InventoryGui), "DoCrafting")]
[HarmonyPriority(Priority.First)]
[HarmonyBefore(new[] { "org.bepinex.plugins.jewelcrafting" })]
internal static class InventoryGuiUpgradeFavoriteCraftingPatch
{
    private static bool Prefix(InventoryGui __instance, out bool __state)
    {
        __state = false;
        if (InventorySlotsPlugin.IsPathOfValheimanSalvageTab(__instance)) return true;
        if (!InventorySlotsPlugin.CanCompleteCraftingAction(__instance))
        {
            return false;
        }

        __state = true;
        InventorySlotsPlugin.BeginCraftingInventoryLimitNotice();
        InventorySlotsPlugin.CaptureUpgradeFavoriteBeforeCrafting(__instance);
        return true;
    }

    private static void Postfix(InventoryGui __instance, Player player, bool __state)
    {
        if (!__state)
        {
            return;
        }

        InventorySlotsPlugin.RestoreUpgradeFavoriteAfterCrafting(__instance, player);
        if (InventorySlotsPlugin.EndCraftingInventoryLimitNotice(showMessage: true))
        {
            InventorySlotsPlugin.ClearCraftingQueue();
        }
    }

    private static Exception? Finalizer(Exception? __exception, bool __state)
    {
        if (__state)
        {
            InventorySlotsPlugin.EndCraftingInventoryLimitNotice(showMessage: false);
            InventorySlotsPlugin.ClearPendingUpgradeFavorite();
        }

        return __exception;
    }
}

[HarmonyPatch(typeof(InventoryGui), "DoCrafting")]
internal static class InventoryGuiEquipmentSlotUpgradeSafetyPatch
{
    [HarmonyPriority(Priority.First)]
    [HarmonyBefore(new[] { "org.bepinex.plugins.jewelcrafting", "Azumatt.Recycle_N_Reclaim", "sighsorry.FineDining" })]
    private static bool Prefix(
        InventoryGui __instance,
        Player player,
        out EquipmentSlotUpgradeTransaction? __state)
    {
        if (InventorySlotsPlugin.IsPathOfValheimanSalvageTab(__instance)) { __state = null; return true; }
        __state = InventorySlotsPlugin.BeginEquipmentSlotUpgradeTransaction(
            __instance,
            player,
            out bool abortCrafting);
        return !abortCrafting;
    }

    [HarmonyPriority(Priority.Last)]
    [HarmonyAfter(new[] { "org.bepinex.plugins.jewelcrafting", "Azumatt.Recycle_N_Reclaim", "sighsorry.FineDining" })]
    private static Exception? Finalizer(
        EquipmentSlotUpgradeTransaction? __state,
        Exception? __exception)
    {
        InventorySlotsPlugin.CompleteEquipmentSlotUpgradeTransaction(__state, __exception);
        return __exception;
    }
}
