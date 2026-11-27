using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Mono.Cecil;

internal static partial class Program
{
    private static int CheckPlayerGridHeight(Assembly game, Assembly mod)
    {
        const BindingFlags helpers = BindingFlags.Static | BindingFlags.NonPublic;
        using var module = ModuleDefinition.ReadModule(game.Location);
        var generator = new DynamicMethod("PlayerGridHeightSmoke", typeof(void), Type.EmptyTypes).GetILGenerator();
        var readerType = typeof(CodeInstruction).Assembly.GetType("HarmonyLib.Internal.Patching.ILManipulator", true)!;
        var getInstructions = readerType.GetMethods().Single(m => m.Name == "GetInstructions" && m.GetParameters().Length == 2);
        var checks = 0;

        void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
            Console.WriteLine("PASS player grid height: " + message);
            checks++;
        }

        void CheckReplacement(string gameType, string gameMethod, string patchType, string wrapperName, string nativeCall,
            string requiredField, string differentField)
        {
            var method = module.GetType(gameType).Methods.Single(m => m.Name == gameMethod);
            var reader = Activator.CreateInstance(readerType, new object[] { method.Body, false })!;
            var input = (List<CodeInstruction>)getInstructions.Invoke(reader, new object?[] { generator, null })!;
            var type = mod.GetType("InventorySlots." + patchType, true)!;
            var transpiler = type.GetMethod("Transpiler", helpers)!;
            var wrapper = type.GetMethod(wrapperName, helpers)!;
            List<CodeInstruction> Patch(List<CodeInstruction> code) =>
                ((IEnumerable<CodeInstruction>)transpiler.Invoke(null, new object[] { code })!).ToList();
            List<CodeInstruction> Copy() => input.Select(op => new CodeInstruction(op)).ToList();
            bool Same(List<CodeInstruction> x, List<CodeInstruction> y) => x.Count == y.Count && x.Zip(y).All(pair =>
                pair.First.opcode == pair.Second.opcode && Equals(pair.First.operand, pair.Second.operand) &&
                pair.First.labels.SequenceEqual(pair.Second.labels) && pair.First.blocks.SequenceEqual(pair.Second.blocks));

            int at = input.FindLastIndex(i => i.opcode == OpCodes.Callvirt && i.operand is MethodInfo m && m.Name == nativeCall);
            Check(at >= 0, $"original {gameType}.{gameMethod} contains {nativeCall}");
            var native = (MethodInfo)input[at].operand;
            Check(wrapper.ReturnType == native.ReturnType &&
                wrapper.GetParameters().Select(p => p.ParameterType).SequenceEqual(
                    new[] { native.DeclaringType! }.Concat(native.GetParameters().Select(p => p.ParameterType))),
                $"{wrapperName} consumes the original receiver and arguments");
            var expected = Copy();
            expected[at].opcode = OpCodes.Call;
            expected[at].operand = wrapper;
            Check(Same(expected, Patch(Copy())), $"{gameMethod} preserves all original instructions, branches and exception blocks outside the one call");

            var changed = Copy();
            int receiver = changed.FindLastIndex(at, i => i.opcode == OpCodes.Ldfld && i.operand is FieldInfo f && f.Name == requiredField);
            Check(receiver >= 0, $"original {gameMethod} reads {requiredField} for the call");
            changed[receiver].operand = game.GetType(gameType, true)!.GetField(differentField,
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!;
            var unchanged = changed.Select(i => new CodeInstruction(i)).ToList();
            Check(Same(unchanged, Patch(changed)), $"{gameMethod} leaves an unrecognized receiver unchanged");
            var duplicate = Copy();
            duplicate.InsertRange(at + 1, input.GetRange(receiver - 1, at - receiver + 2).Select(i => new CodeInstruction(i.opcode, i.operand)));
            unchanged = duplicate.Select(i => new CodeInstruction(i)).ToList();
            Check(Same(unchanged, Patch(duplicate)), $"{gameMethod} leaves ambiguous calls unchanged");
        }

        CheckReplacement("InventoryGrid", "UpdateGui", "PlayerGridHeightPatch", "ApplyNativeHeight", "SetSizeWithCurrentAnchors", "m_gridRoot", "m_tooltipAnchor");
        CheckReplacement("InventoryGui", "UpdateInventory", "PlayerGridHeightScopePatch", "UpdatePlayerGrid", "UpdateInventory", "m_playerGrid", "m_containerGrid");
        return checks;
    }
}
