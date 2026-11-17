using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.Serialization;
using HarmonyLib;
using UnityEngine;

internal static class AppearanceActionInputChecks
{
    private static readonly List<object[]> Calls = new();

    private static bool CaptureControls(object[] __args)
    {
        Calls.Add((object[])__args.Clone());
        return false;
    }

    internal static void Run(Type plugin)
    {
        MethodInfo tick = AccessTools.DeclaredMethod(typeof(PlayerController), "FixedUpdate");
        MethodInfo native = AccessTools.DeclaredMethod(typeof(Player), nameof(Player.SetControls));
        MethodInfo dispatch = AccessTools.DeclaredMethod(plugin, "SetAppearanceActionControls");
        MethodInfo route = AccessTools.DeclaredMethod(plugin, "TryRouteAppearanceActionControls");
        var owner = new Harmony("appearance.smoke.action-dispatch");
        var boundary = new Harmony("appearance.smoke.action-observer");
        try
        {
            AccessTools.DeclaredMethod(plugin, "InstallAppearanceActionInput").Invoke(null, new object[] { owner });
            var patched = PatchProcessor.GetCurrentInstructions(tick);
            var original = PatchProcessor.GetOriginalInstructions(tick);
            var sites = original.Select((instruction, index) => (instruction, index)).Where(x => x.instruction.Calls(native))
                .Select(x => x.index).ToList();
            if (sites.Count != 3 || !patched[sites[0]].Calls(native) || !patched[sites[1]].Calls(native) ||
                !patched[sites[2]].Calls(dispatch) || patched.Count(i => i.Calls(dispatch)) != 1)
                throw new InvalidOperationException("The input-rejected and delayed branches must still dispatch native controls.");

            foreach (bool duplicate in new[] { false, true })
            {
                var unknown = PatchProcessor.GetOriginalInstructions(tick).ToList();
                if (duplicate) unknown.Add(new CodeInstruction(OpCodes.Callvirt, native));
                else unknown[sites[2]] = new CodeInstruction(OpCodes.Nop);
                var before = unknown.Select(i => (i.opcode, i.operand)).ToArray();
                if ((bool)route.Invoke(null, new object[] { unknown })! ||
                    !before.SequenceEqual(unknown.Select(i => (i.opcode, i.operand))))
                    throw new InvalidOperationException("An unrecognized controller path must remain untouched.");
            }

            // Observe the original method that other combat mods patch. No game world or input devices are needed.
            boundary.Patch(native, prefix: new HarmonyMethod(typeof(AppearanceActionInputChecks), nameof(CaptureControls)));
            object player = FormatterServices.GetUninitializedObject(typeof(Player));
            object[] controls = { new Vector3(.3f, 0, -.4f), true, false, true, false, true, false, true, false, true, false, true };
            Calls.Clear();
            dispatch.Invoke(null, new[] { player }.Concat(controls).ToArray());
            if (Calls.Count != 1 || !Calls[0].SequenceEqual(controls))
                throw new InvalidOperationException("Without Action view the dispatcher must forward every native control exactly once.");
        }
        finally
        {
            owner.UnpatchSelf();
            boundary.UnpatchSelf();
            Calls.Clear();
        }
        if (PatchProcessor.GetCurrentInstructions(tick).Any(i => i.Calls(dispatch)))
            throw new InvalidOperationException("The action dispatcher survived unpatch.");
        System.Console.WriteLine("PASS: original Mono controller routes only the accepted input path, preserves native controls, rejects missing or ambiguous calls and unpatches.");
    }
}
