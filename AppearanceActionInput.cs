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
    [Flags]
    private enum AppearanceCombatButtons { None = 0, Attack = 1, SecondaryAttack = 2, Block = 4, Dodge = 8, Jump = 16 }

    // Classify each press at its origin, then submit it once on the next native physics input pass.
    private sealed class AppearanceCombatInput
    {
        private AppearanceCombatButtons _previous, _owned, _pending;

        internal void Reset(AppearanceCombatButtons held)
        {
            _previous = held;
            _owned = _pending = AppearanceCombatButtons.None;
        }

        internal AppearanceCombatButtons NewPresses(AppearanceCombatButtons buttons) => buttons & ~_previous;

        internal void Sample(AppearanceCombatButtons buttons, AppearanceCombatButtons started)
        {
            _owned = (_owned & buttons) | started;
            _pending |= started;
            _previous = buttons;
        }

        internal void Consume(out AppearanceCombatButtons pressed, out AppearanceCombatButtons held)
        {
            pressed = _pending;
            held = _owned;
            _pending = AppearanceCombatButtons.None;
        }
    }

    private static bool AppearanceActionInputAvailable;

    private static void InstallAppearanceActionInput(Harmony harmony)
    {
        try
        {
            var fixedUpdate = AccessTools.DeclaredMethod(typeof(PlayerController), "FixedUpdate", Type.EmptyTypes);
            harmony.Patch(fixedUpdate, transpiler: new HarmonyMethod(typeof(InventorySlotsPlugin), nameof(RouteAppearanceActionControls))
                { priority = Priority.Last });
        }
        catch (Exception error)
        {
            AppearanceActionInputAvailable = false;
            Log.LogWarning("Appearance combat input unavailable: " + error.GetBaseException().Message);
        }
    }

    private static IEnumerable<CodeInstruction> RouteAppearanceActionControls(IEnumerable<CodeInstruction> instructions)
    {
        var code = instructions.ToList();
        AppearanceActionInputAvailable = TryRouteAppearanceActionControls(code);
        if (!AppearanceActionInputAvailable)
            Log.LogWarning("Appearance combat input unavailable: unrecognized PlayerController.FixedUpdate controls.");
        return code;
    }

    private static bool TryRouteAppearanceActionControls(List<CodeInstruction> code)
    {
        MethodInfo wrapper = AccessTools.DeclaredMethod(typeof(InventorySlotsPlugin), nameof(SetAppearanceActionControls));
        MethodInfo controls = AccessTools.DeclaredMethod(typeof(Player), nameof(Player.SetControls),
            wrapper.GetParameters().Skip(1).Select(p => p.ParameterType).ToArray());
        MethodInfo take = AccessTools.DeclaredMethod(typeof(PlayerController), "TakeInput", new[] { typeof(bool) });
        MethodInfo inventory = AccessTools.DeclaredMethod(typeof(PlayerController), "InInventoryEtc", Type.EmptyTypes);
        FieldInfo delay = AccessTools.DeclaredField(typeof(PlayerController), "takeInputDelay");
        if (controls == null || take == null || inventory == null || delay == null) return false;

        // The first two calls explicitly release actions when TakeInput fails or its delay is active.
        // Route only the final dispatch, which passes the calculated dodge local instead of false.
        int[] calls = Enumerable.Range(0, code.Count).Where(i => code[i].Calls(controls)).ToArray();
        if (calls.Length != 3 || calls[0] == 0 ||
            code[calls[0] - 1].opcode != OpCodes.Ldc_I4_0 || code[calls[1] - 1].opcode != OpCodes.Ldc_I4_0 ||
            !code[calls[2] - 1].IsLdloc() || !code.Take(calls[0]).Any(i => i.Calls(take))) return false;
        int inventoryCheck = code.FindIndex(calls[0] + 1, calls[1] - calls[0] - 1, i => i.Calls(inventory));
        if (inventoryCheck < 0 || !code.GetRange(inventoryCheck + 1, calls[1] - inventoryCheck - 1)
                .Any(i => i.opcode == OpCodes.Ldsfld && Equals(i.operand, delay))) return false;
        // Change the operand in place to retain labels and exception boundaries.
        code[calls[2]].opcode = OpCodes.Call;
        code[calls[2]].operand = wrapper;
        return true;
    }

    private static AppearanceCombatButtons ReadAppearanceCombatButtons()
    {
        var buttons = AppearanceCombatButtons.None;
        if (ZInput.GetButton("Attack")) buttons |= AppearanceCombatButtons.Attack;
        if (ZInput.GetButton("SecondaryAttack")) buttons |= AppearanceCombatButtons.SecondaryAttack;
        if (ZInput.GetButton("Block")) buttons |= AppearanceCombatButtons.Block;
        if (ZInput.GetButton("AltDodge")) buttons |= AppearanceCombatButtons.Dodge;
        if (ZInput.GetButton("Jump")) buttons |= AppearanceCombatButtons.Jump;
        return buttons;
    }

    private static bool CanSendAppearanceCombatInput(PovCharacterView view) =>
        AppearanceActionInputAvailable && CanEnterAppearanceActionView(view) && !PlayerController.HasInputDelay &&
        !Hud.IsPieceSelectionVisible() && !PlayerCustomizaton.IsBarberGuiVisible() && view.Player.GetDoodadController() == null;

    private static void SampleAppearanceCombatInput(PovCharacterView view)
    {
        var buttons = ReadAppearanceCombatButtons();
        if (!CanSendAppearanceCombatInput(view)) { view.CombatInput.Reset(buttons); return; }
        var started = view.CombatInput.NewPresses(buttons);
        var keyboardJump = started & AppearanceCombatButtons.Jump;
        if (keyboardJump != 0 && ZInput.instance?.GetButtonDef("Jump")?.GetActionPath()
                ?.StartsWith("<Keyboard>/", StringComparison.OrdinalIgnoreCase) != true)
            keyboardJump = AppearanceCombatButtons.None;
        var pointerPresses = started & ~keyboardJump;
        if (pointerPresses != 0 && !CanStartAppearanceActionPress(view, requireWorldPointer: true))
            started &= ~pointerPresses;
        if (keyboardJump != 0 && !CanStartAppearanceActionPress(view, requireWorldPointer: false))
            started &= ~keyboardJump;
        view.CombatInput.Sample(buttons, started);
    }

    private static void SetAppearanceActionControls(Player player, Vector3 movedir, bool attack, bool attackHold,
        bool secondaryAttack, bool secondaryAttackHold, bool block, bool blockHold, bool jump, bool crouch,
        bool run, bool autoRun, bool dodge)
    {
        if (_povCharacterView is { Active: true, Closing: false, Tab: AppearanceTab } view && ReferenceEquals(player, view.Player))
        {
            if (IsAppearanceActionView(view))
            {
                // The native desktop jump can be true even while the inventory is handling input.
                jump = false;
                try
                {
                    if (CanSendAppearanceCombatInput(view))
                    {
                        view.CombatInput.Consume(out var pressed, out var held);
                        attack = (pressed & AppearanceCombatButtons.Attack) != 0;
                        attackHold = (held & AppearanceCombatButtons.Attack) != 0;
                        secondaryAttack = (pressed & AppearanceCombatButtons.SecondaryAttack) != 0;
                        secondaryAttackHold = (held & AppearanceCombatButtons.SecondaryAttack) != 0;
                        block = (pressed & AppearanceCombatButtons.Block) != 0;
                        blockHold = (held & AppearanceCombatButtons.Block) != 0;
                        jump = (pressed & AppearanceCombatButtons.Jump) != 0;
                        dodge = (pressed & AppearanceCombatButtons.Dodge) != 0;
                    }
                    else view.CombatInput.Reset(ReadAppearanceCombatButtons());
                }
                catch (Exception error)
                {
                    AppearanceActionInputAvailable = false;
                    Log.LogWarning("Appearance combat input unavailable: " + error.GetBaseException().Message);
                }
            }
            else if (jump && (view.ActionPhase == AppearanceActionPhase.AwaitingRelease || IsAppearanceInputBlocked(view)))
                jump = false;
        }
        player.SetControls(movedir, attack, attackHold, secondaryAttack, secondaryAttackHold, block, blockHold,
            jump, crouch, run, autoRun, dodge);
    }
}
