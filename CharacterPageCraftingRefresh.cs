using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    private static PovCharacterView? _pendingCraftingRefresh;

    internal static bool HasPendingCharacterCraftingRefresh(InventoryGui gui) =>
        _pendingCraftingRefresh is { } view && view.Gui == gui;

    // Show assigns m_currentContainer after SetupCrafting, and sets the animator
    // visible before it. Capture the actual opening request before either changes.
    [HarmonyPatch(typeof(InventoryGui), nameof(InventoryGui.Show), typeof(Container), typeof(int))]
    private static class CharacterCraftingOpen
    {
        internal static InventoryGui? PersonalOpen;

        [HarmonyPriority(Priority.First)]
        private static void Prefix(InventoryGui __instance, Container? __0, Animator ___m_animator, out InventoryGui? __state)
        {
            __state = PersonalOpen;
            PersonalOpen = __0 == null && ___m_animator != null && !___m_animator.GetBool("visible")
                ? __instance : null;
            PrepareRetainedCraftingMask(__instance, PersonalOpen == __instance);
        }

        private static void Finalizer(InventoryGui __instance, InventoryGui? __state, Exception? __exception)
        {
            PovHiddenCraftingRows.CancelRequest(__instance);
            PersonalOpen = __state;
            if (__exception != null)
            {
                PrepareRetainedCraftingMask(__instance, personalOpen: false);
                ForgetCharacterCraftingRefresh(__instance);
            }
        }
    }

    [HarmonyPatch(typeof(InventoryGui), "SetupCrafting")]
    private static class CharacterCraftingSetup
    {
        private const BindingFlags NativePrivate = BindingFlags.DeclaredOnly | BindingFlags.NonPublic | BindingFlags.Instance;
        internal static readonly MethodInfo Panel = typeof(InventoryGui).GetMethod("UpdateCraftingPanel", NativePrivate,
            null, new[] { typeof(bool) }, null)!;
        private static Action<InventoryGui, bool>? _refresh;
        internal static void Refresh(InventoryGui gui, bool focusView) =>
            (_refresh ??= AccessTools.MethodDelegate<Action<InventoryGui, bool>>(Panel))(gui, focusView);
        private static readonly MethodInfo Setup = typeof(InventoryGui).GetMethod("SetupCrafting", NativePrivate,
            null, Type.EmptyTypes, null)!;
        internal static readonly MethodInfo Show = typeof(InventoryGui).GetMethod(nameof(InventoryGui.Show),
            new[] { typeof(Container), typeof(int) })!;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
        {
            var code = instructions.ToList();
            int call = code.FindIndex(op => op.Calls(Panel));
            if (call < 2 || call + 1 >= code.Count || code.FindLastIndex(op => op.Calls(Panel)) != call ||
                code[call - 2].opcode != OpCodes.Ldarg_0 || code[call - 1].opcode != OpCodes.Ldc_I4_1 ||
                code[call - 1].labels.Count != 0 || code[call].labels.Count != 0 ||
                code.GetRange(call - 2, 4).Exists(op => op.blocks.Count != 0)) return code;

            Label after = generator.DefineLabel();
            code[call + 1].labels.Add(after);
            var receiver = new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(code[call - 2]);
            var gate = typeof(InventorySlotsPlugin).GetMethod(nameof(TryDeferCharacterCraftingRefresh),
                BindingFlags.Static | BindingFlags.NonPublic)!;
            code.InsertRange(call - 2, new[] { receiver, new CodeInstruction(OpCodes.Call, gate),
                new CodeInstruction(OpCodes.Brtrue, after) });
            return code;
        }

        // Show and Setup observers still run on open. A foreign observer may need the
        // freshly populated list then, or a panel hook may own other initialization.
        internal static bool CanDelayHooks() =>
            CanDelay(Show, "Homestead.ZoneBlueprintChestInventoryScroll+InventoryGuiShowPatch", "Postfix", "sighsorry.Homestead") &&
            CanDelay(Setup, "VNEI.Patches.InventoryGuiPatch", "SetupCraftingPatch", "com.maxsch.valheim.vnei") &&
            CanDelay(Panel, "VNEI.Patches.InventoryGuiPatch", "UpdateCraftingPanelPatch", "com.maxsch.valheim.vnei") &&
            (!PovHiddenCraftingRows.Installed || (CanDelay(PovHiddenCraftingRows.Select) && CanDelay(PovHiddenCraftingRows.Index)));

        private static bool CanDelay(MethodInfo target, string? type = null, string? name = null, string? owner = null)
        {
            var patches = Harmony.GetPatchInfo(target);
            bool Owned(Patch p) => p.owner is "sighsorry.InventorySlots" or "sighsorry.InventoryUiDiagnostics";
            if (!PovHiddenCraftingRows.HasRequiredHooks(target, patches)) return false;
            if (patches == null) return true;
            bool Allowed(Patch p, HarmonyPatchType kind) => Owned(p) || PovHiddenCraftingRows.Allows(target, p, kind);
            return patches.Prefixes.All(p => Allowed(p, HarmonyPatchType.Prefix)) &&
                patches.Transpilers.All(p => Allowed(p, HarmonyPatchType.Transpiler)) &&
                patches.Finalizers.All(p => Allowed(p, HarmonyPatchType.Finalizer)) && patches.ILManipulators.All(Owned) &&
                patches.Postfixes.All(p => Allowed(p, HarmonyPatchType.Postfix) || (owner != null && p.owner == owner && p.PatchMethod.DeclaringType?.FullName == type &&
                    p.PatchMethod.Name == name));
        }
    }

    internal static bool CanResumePersonalCharacterPage(InventoryGui gui)
    {
        return _povCharacterView is { CharacterSelected: true, Tab: AppearanceTab or EncyclopediaTab } view &&
            view.Gui == gui && gui == InventoryGui.instance && gui != _povCharacterFailedGui &&
            CanUseCharacterTab(view, view.Tab) && (view.Tab == AppearanceTab ? NativeTransmogEnabled : ShowEncyclopedia) &&
            CanShowPathOfValheimanCharacter(view.Player) && view.Player.GetCurrentCraftingStation() == null &&
            !gui.IsContainerOpen() && PovCharacterCraftTimer(gui) < 0f && PovCharacterDragItem(gui) == null &&
            !IsPathOfValheimanCraftingWindowActive(gui) && IsCraftingCraftTabSelected(gui) &&
            IsNativeCraftingRecipeTab(gui) && CharacterCraftingSetup.CanDelayHooks() && PovHiddenCraftingRows.CanKeepSelection();
    }

    private static void PrepareRetainedCraftingMask(InventoryGui gui, bool personalOpen)
    {
        if (_povCharacterView is { CraftingMask: CraftingMaskState.Retained } view && view.Gui == gui &&
            (!personalOpen || !CanResumePersonalCharacterPage(gui)))
            RestoreCharacterCraftingMask(view);
    }

    private static bool TryDeferCharacterCraftingRefresh(InventoryGui gui)
    {
        if (gui != CharacterCraftingOpen.PersonalOpen || !CanResumePersonalCharacterPage(gui))
        {
            PrepareRetainedCraftingMask(gui, personalOpen: false);
            return false;
        }
        // With PoV the original panel call must run its recipe and salvage hooks.
        if (PovHiddenCraftingRows.Request(gui)) return false;
        _pendingCraftingRefresh = _povCharacterView;
        return true;
    }

    private static void FlushVisibleCraftingRefresh()
    {
        if (_pendingCraftingRefresh is not { } view) return;
        if (view == _povCharacterView && view.Active) return;
        InventoryGui gui = view.Gui;
        if (gui == null || gui != InventoryGui.instance || !CanShowPathOfValheimanCharacter(view.Player) ||
            !InventoryGui.IsVisible() || IsInventoryPanelClosing(gui))
        {
            _pendingCraftingRefresh = null;
            return;
        }
        if (IsPathOfValheimanCraftingWindowActive(gui)) return;
        _pendingCraftingRefresh = null;
        CharacterCraftingSetup.Refresh(gui, true);
    }

    internal static void ForgetCharacterCraftingRefresh(InventoryGui gui)
    {
        if (HasPendingCharacterCraftingRefresh(gui)) _pendingCraftingRefresh = null;
    }
}
