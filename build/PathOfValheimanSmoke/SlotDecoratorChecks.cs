using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using HarmonyLib;

internal static class SlotDecoratorChecks
{
    private const BindingFlags Static = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
    private static int observed, nativeLookups;

    private static void Observe() => observed++;
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void Lookup(IntPtr self, IntPtr type, IntPtr output);
    private static readonly Lookup EmptyLookup = (_, __, ___) => nativeLookups++;
    [DllImport("mono-2.0-bdwgc", CallingConvention = CallingConvention.Cdecl)]
    private static extern void mono_add_internal_call(string name, IntPtr method);

    private static object EngineComponent(Type type)
    {
        var component = FormatterServices.GetUninitializedObject(type);
        AccessTools.DeclaredField(typeof(UnityEngine.Object), "m_CachedPtr").SetValue(component, new IntPtr(1));
        return component;
    }

    // A harmless foreign edit with a different IL shape. The compatibility patch
    // must retain the entire incoming body if it no longer recognizes it.
    private static IEnumerable<CodeInstruction> AddForeignWork(IEnumerable<CodeInstruction> instructions)
    {
        yield return new CodeInstruction(OpCodes.Ldc_I4_1);
        yield return new CodeInstruction(OpCodes.Pop);
        foreach (CodeInstruction instruction in instructions) yield return instruction;
    }

    private static int Calls(IEnumerable<CodeInstruction> instructions, string name) =>
        instructions.Count(i => (i.opcode == OpCodes.Call || i.opcode == OpCodes.Callvirt) &&
            i.operand is MethodBase method && method.Name == name);

    internal static void Run(Type plugin, Assembly pov, Action<bool, string> check)
    {
        MethodInfo Target(string type, string method) =>
            pov.GetType("PassiveTree.UI." + type, true)!.GetMethod(method, Static)!;
        MethodInfo disable = Target("InventorySlotFrame", "Disable");
        MethodInfo legendary = Target("LegendarySlotFx", "Sync");
        MethodInfo corners = Target("EquippedCorners", "Dress");
        MethodInfo underIcon = Target("EquippedCorners", "UnderIcon");
        var originals = new[] { disable, legendary, corners, underIcon }
            .ToDictionary(method => method, method => PatchProcessor.GetOriginalInstructions(method));

        MethodInfo install = plugin.GetMethod("PatchPathOfValheimanSlotDecorators", Static)!;
        var own = new Harmony("sighsorry.InventorySlots.pov.slot-decorators");
        var foreign = new Harmony("smoke.pov.slot-decorators.foreign");
        try
        {
            // Leave Unity's real Component.GetComponent<T> output slot at its default (null).
            mono_add_internal_call("UnityEngine.Component::GetComponentFastPath_Injected", Marshal.GetFunctionPointerForDelegate(EmptyLookup));
            const string failure = "smoke-slot-decorators-rollback";
            Func<Type, bool> failScan = _ => throw new InvalidOperationException("fixture scan failed");
            Action<Harmony> attempt = harmony => install.Invoke(null, new object[] { harmony, pov, failScan });
            plugin.GetMethod("InstallPathOfValheimanCapability", Static)!.Invoke(null, new object[] { failure, attempt });
            check(new[] { disable.DeclaringType!, legendary.DeclaringType! }.All(type =>
                Harmony.GetPatchInfo(AccessTools.DeclaredConstructor(type))?.Prefixes.All(p =>
                    p.owner != "sighsorry.InventorySlots.pov." + failure) != false),
                "failed loaded-object scan rolls back both constructor observers");
            Func<Type, bool> loaded = type => type == disable.DeclaringType;
            install.Invoke(null, new object[] { own, pov, loaded });
            foreach (MethodInfo method in originals.Keys)
                check(Harmony.GetPatchInfo(method)?.Transpilers.Any(p => p.owner == own.Id) == true,
                    "reviewed PoV decorator is patched on original Mono: " + method);

            var disabled = PatchProcessor.GetCurrentInstructions(disable);
            var synced = PatchProcessor.GetCurrentInstructions(legendary);
            check(Calls(disabled, "RestoreVanilla") == 1, "slot frame keeps its original restoration");
            check(Calls(synced, "AddComponent") == 1 && Calls(synced, "SetState") == 1,
                "legendary slot still creates its effect on demand and applies every state change");
            IEnumerable<CodeInstruction> WithPlacementHelper(MethodInfo method)
            {
                var body = PatchProcessor.GetCurrentInstructions(method);
                var helper = body.Select(instruction => instruction.operand).OfType<MethodInfo>()
                    .Single(called => called.DeclaringType == plugin);
                return body.Concat(PatchProcessor.GetOriginalInstructions(helper));
            }
            var dressed = WithPlacementHelper(corners).ToList();
            check(Calls(dressed, "get_transform") < Calls(originals[corners], "get_transform") &&
                Calls(dressed, "GetSiblingIndex") < Calls(originals[corners], "GetSiblingIndex"),
                "corner ordering reuses Transform and sibling index within each dress call");
            check(Calls(dressed, "get_Frame") == 1 && Calls(dressed, "SetSiblingIndex") == 1 && Calls(dressed, "UnderIcon") == 1,
                "corner ordering still checks the live rarity frame, moves the indicator, and sorts the overlay");
            var under = WithPlacementHelper(underIcon).ToList();
            check(Calls(under, "Find") == 1 && Calls(under, "SetSiblingIndex") == 1,
                "overlay placement retains the live magicItem lookup and sibling move");

            observed = 0;
            foreach (MethodInfo method in originals.Keys)
            {
                foreign.Patch(method, postfix: new HarmonyMethod(typeof(SlotDecoratorChecks), nameof(Observe)));
                method.Invoke(null, method.GetParameters().Select(p => p.ParameterType == typeof(bool) ? (object)false : null).ToArray());
            }
            check(observed == originals.Count, "original PoV null guards retain third-party callbacks");

            object button = EngineComponent(disable.GetParameters()[0].ParameterType);
            object element = EngineComponent(legendary.GetParameters()[0].ParameterType);
            object[] args = { element, false, false };
            nativeLookups = 0;
            disable.Invoke(null, new[] { button });
            check(nativeLookups == 1, "frame present before registration enables native lookup on the very first cell");
            legendary.Invoke(null, args);
            check(nativeLookups == 1, "no legendary effect exists anywhere; empty-slot cleanup avoids its native lookup");

            foreign.Patch(legendary, transpiler: new HarmonyMethod(typeof(SlotDecoratorChecks), nameof(AddForeignWork))
                { before = new[] { own.Id }, priority = Priority.First });
            var edited = PatchProcessor.GetCurrentInstructions(legendary);
            legendary.Invoke(null, args);
            check(nativeLookups == 2 && Calls(edited, "GetComponent") == 1 && Calls(edited, "SetState") == 1 &&
                edited[0].opcode == OpCodes.Ldc_I4_1 && edited[1].opcode == OpCodes.Pop,
                "changed incoming IL retains both the foreign edit and the native cleanup on previously unseen effects");
            foreign.Unpatch(legendary, typeof(SlotDecoratorChecks).GetMethod(nameof(AddForeignWork), Static)!);
            legendary.Invoke(null, args);
            check(nativeLookups == 2, "removing the foreign edit restores the optimization when its contract holds again");
            Activator.CreateInstance(legendary.DeclaringType!, true);
            legendary.Invoke(null, args);
            legendary.Invoke(null, args);
            check(nativeLookups == 4, "first managed effect construction enables native lookup on every subsequent refresh");
            own.UnpatchSelf();
            check(Harmony.GetPatchInfo(disable)!.Postfixes.Any(p => p.owner == foreign.Id) &&
                Harmony.GetPatchInfo(disable)!.Transpilers.All(p => p.owner != own.Id),
                "removing the slot optimization leaves other mods' callbacks installed");
        }
        finally
        {
            own.UnpatchSelf();
            foreign.UnpatchSelf();
        }
    }
}
