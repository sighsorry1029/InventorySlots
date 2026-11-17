using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using ItemData = ItemDrop.ItemData;

internal static class PoVStackCompositionChecks
{
    private const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private const string Expiry = "sighsorry.FineDining.ExpiryWorldTicks";

    internal static void Run(Type plugin, Assembly pov, Assembly dining, Action<bool, string> check)
    {
        var native = new Harmony("treextr.pathofvalheiman");
        var tracker = new Harmony("sighsorry.FineDining");
        var other = new Harmony("smoke.additional-item-comparison");
        Type rules = pov.GetType("PassiveTree.StackRules", true)!;
        Type adapter = dining.GetType("FineDining.PathOfValheimanStackCompatibility", true)!;
        Type bridge = plugin.Assembly.GetType(plugin.Namespace + ".PathOfValheimanStackCompatibility", true)!;
        MethodInfo same = rules.GetMethod("SameData", Static)!;
        const string owner = "smoke.composed-inventory";
        const string foodOwner = "sighsorry.FineDining.pov.stacking";
        MethodInfo install = bridge.GetMethod("Install", Static)!;
        MethodInfo dispose = bridge.GetMethod("Dispose", Static)!;
        MethodInfo shutdown = adapter.GetMethod("Shutdown", Static)!;
        using var log = new BepInEx.Logging.ManualLogSource("smoke-composed-stack");
        log.LogEvent += (_, e) => System.Console.WriteLine(e.Data);
        dining.GetType("FineDining.FineDiningPlugin", true)!.GetField("Log", Static)!.SetValue(null, log);
        try
        {
            foreach (string name in new[] { "StackContext", "MatchMetadata", "MetadataSpace", "ItemData_IsSameType" })
                native.CreateClassProcessor(rules.GetNestedType(name, BindingFlags.NonPublic)).Patch();
            foreach (string name in new[] { "InventoryAddItemSpoilagePatch", "InventoryAddItemAtPositionSpoilagePatch", "InventoryAddItemAmountAtPositionSpoilagePatch" })
                tracker.CreateClassProcessor(dining.GetType("FineDining." + name, true)).Patch();
            other.Patch(same, transpiler: new HarmonyMethod(typeof(PoVStackCompositionChecks), nameof(CheckDurability)) { priority = Priority.First });
            foreach (bool foodFirst in new[] { true, false })
            {
                void InstallFood() => adapter.GetMethod("Install", Static)!.Invoke(null, new object[] { pov });
                if (foodFirst) InstallFood();
                object? warning = install.Invoke(null, new object[] { pov, owner });
                if (!foodFirst) InstallFood();
                string order = foodFirst ? "FineDining first" : "inventory mod first";
                check(warning == null && Harmony.GetPatchInfo(same).Transpilers.Any(p => p.owner == foodOwner) &&
                    (bool)adapter.GetField("_active", Static)!.GetValue(null)!, order + ": actual FineDining and inventory adapters both install");
                ItemData a = Food("1000"), b = Food("900");
                bool Identity() => (bool)bridge.GetMethod("MatchesIdentity", Static)!.Invoke(null, new object[] { a, b })!;
                bool Native() => (bool)same.Invoke(null, new object[] { a, b })!;
                check(!Native() && Identity(), order + ": owner-authorized clocks compose only inside the inventory comparison");
                using ((IDisposable)bridge.GetMethod("Begin", Static)!.Invoke(null, new object[] { b, a })!)
                {
                    check(Native(), order + ": scoped comparison keeps the item owner policy");
                    b.m_durability = 20;
                    check(!Native() && !Identity(), order + ": independent item-field veto survives both composition paths");
                    b.m_durability = a.m_durability;
                    b.m_customData[Expiry] = "broken";
                    check(!Native() && !Identity(), order + ": owner veto rejects a malformed clock");
                }
                dispose.Invoke(null, null);
                check(Harmony.GetPatchInfo(same).Owners.Contains(foodOwner), order + ": inventory shutdown preserves FineDining patches");
                shutdown.Invoke(null, null);
            }
            // Keep native behavior identical but change one key predicate's IL layout.
            // Preflight sees the original DLL, installation sees this other owner's rewrite.
            other.Patch(same, transpiler: new HarmonyMethod(typeof(PoVStackCompositionChecks), nameof(ChangeKeySite)) { priority = Priority.First });
            object? drift = install.Invoke(null, new object[] { pov, owner });
            check(drift != null && (bool)bridge.GetProperty("Active", Static)!.GetValue(null)!,
                "incomplete composed key sites keep the native restriction and destination integration active");
            ItemData first = Food("1000"), second = Food("900");
            bool Matches(ItemData a, ItemData b) => (bool)bridge.GetMethod("MatchesIdentity", Static)!.Invoke(null, new object[] { a, b })!;
            check(!Matches(first, second) && !Matches(second, first), "changed key predicate grants no partial permission in either direction");
            second.m_customData[Expiry] = "1000";
            check(Matches(first, second) && Harmony.GetPatchInfo(same).Owners.Contains(other.Id),
                "unchanged native match and other owner's patches survive composed-layout rejection");
        }
        finally
        {
            dispose.Invoke(null, null);
            shutdown.Invoke(null, null);
            other.UnpatchSelf();
            tracker.UnpatchSelf();
            native.UnpatchSelf();
        }
    }

    private static ItemData Food(string expiry) => new()
    {
        m_shared = new ItemData.SharedData { m_name = "smoke_food", m_maxStackSize = 20 },
        m_stack = 2, m_quality = 1, m_durability = 10,
        m_customData = new Dictionary<string, string> { [Expiry] = expiry }
    };

    private static string SameKey(string key) => key;

    private static IEnumerable<CodeInstruction> ChangeKeySite(IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
    {
        MethodInfo predicate = AccessTools.Method(__originalMethod.DeclaringType, "Bookkeeping");
        bool changed = false;
        foreach (CodeInstruction instruction in instructions)
        {
            if (!changed && instruction.Calls(predicate))
            {
                yield return new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(PoVStackCompositionChecks), nameof(SameKey)));
                changed = true;
            }
            yield return instruction;
        }
    }

    // Model an independent PoV item check outside its dictionary walks.
    private static IEnumerable<CodeInstruction> CheckDurability(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
    {
        var original = instructions.ToList();
        Label native = generator.DefineLabel();
        original[0].labels.Add(native);
        var field = AccessTools.Field(typeof(ItemData), nameof(ItemData.m_durability));
        yield return new CodeInstruction(OpCodes.Ldarg_0);
        yield return new CodeInstruction(OpCodes.Ldfld, field);
        yield return new CodeInstruction(OpCodes.Ldarg_1);
        yield return new CodeInstruction(OpCodes.Ldfld, field);
        yield return new CodeInstruction(OpCodes.Beq, native);
        yield return new CodeInstruction(OpCodes.Ldc_I4_0);
        yield return new CodeInstruction(OpCodes.Ret);
        foreach (CodeInstruction instruction in original) yield return instruction;
    }
}
