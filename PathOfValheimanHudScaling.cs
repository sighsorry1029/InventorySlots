using System;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    private static bool _povStatBarScalingReady;

    private static void InitializePathOfValheimanStatBarScaling(Assembly assembly) =>
        InstallPathOfValheimanCapability("stat-bar-scaling", harmony => InstallPathOfValheimanStatBarScaling(assembly, harmony));

    internal static void InstallPathOfValheimanStatBarScaling(Assembly assembly, Harmony harmony)
    {
        if (_povStatBarScalingReady) return;
        var (cap, length) = VerifyPathOfValheimanStatBarScaling(assembly);
        harmony.Patch(cap, prefix: new HarmonyMethod(typeof(InventorySlotsPlugin), nameof(KeepPathOfValheimanHudPixels)));
        harmony.Patch(length, prefix: new HarmonyMethod(typeof(InventorySlotsPlugin), nameof(ScalePathOfValheimanHudLength)));
        _povStatBarScalingReady = true;
    }

    private static void ResetPathOfValheimanStatBarScaling() => _povStatBarScalingReady = false;

    private static bool KeepPathOfValheimanHudPixels(float __0, ref float __result)
    {
        if (!_povStatBarScalingReady || !ShouldUseLogarithmicHudStatBarLengthScaling()) return true;
        // The native Set*BarSize prefixes already scale these pixels. Identity works
        // both before and after our prefixes, without a second cap or logarithm.
        __result = __0;
        return false;
    }

    private static bool ScalePathOfValheimanHudLength(float __0, ref float __result)
    {
        if (!_povStatBarScalingReady || !ShouldUseLogarithmicHudStatBarLengthScaling()) return true;
        // PoV passes raw capacity here for Rune Shield + Applied Ward and the
        // reserved health/eitr segments. Keep their current/max fill ratios intact.
        __result = GetScaledHudStatBarLength(__0, HudStatBarPixelsPer25);
        return false;
    }

    internal static (MethodInfo Cap, MethodInfo Length) VerifyPathOfValheimanStatBarScaling(Assembly assembly)
    {
        Type bars = assembly.GetType("PassiveTree.HudBars", true)!;
        MethodInfo cap = RequirePathOfValheimanMethod(bars, "Cap", typeof(float), typeof(float));
        MethodInfo length = RequirePathOfValheimanMethod(bars, "Length", typeof(float), typeof(float));
        FieldInfo? units = AccessTools.DeclaredField(bars, "PixelsPer25");
        if (units?.IsLiteral != true || units.FieldType != typeof(float) ||
            !Equals(units.GetRawConstantValue(), HudStatBarPixelsPer25))
            throw new NotSupportedException("PoV HUD pixel units changed");

        // Only the small conversion contract is checked, not the mod version,
        // MVID, metadata tokens or unrelated UI/equipment implementations.
        var convert = HudScaleInstructions(cap);
        if (!HudScaleOpcodes(convert, OpCodes.Ldarg_0, OpCodes.Ldc_R4, OpCodes.Div,
                OpCodes.Ldc_R4, OpCodes.Mul, OpCodes.Call, OpCodes.Ret) ||
            !Equals(convert[1].operand, HudStatBarPixelsPer25) || !Equals(convert[3].operand, 25f) ||
            !convert[5].Calls(length))
            throw new NotSupportedException("PoV HUD pixel-to-capacity conversion changed");

        var code = HudScaleInstructions(length);
        FieldInfo? limit = AccessTools.DeclaredField(assembly.GetType("PassiveTree.Plugin", true), "HudBarCap");
        MethodInfo getLimit = AccessTools.PropertyGetter(typeof(ConfigEntry<float>), "Value");
        MethodInfo min = AccessTools.DeclaredMethod(typeof(Mathf), "Min", new[] { typeof(float), typeof(float) });
        MethodInfo max = AccessTools.DeclaredMethod(typeof(Mathf), "Max", new[] { typeof(float), typeof(float) });
        if (!HudScaleOpcodes(code, OpCodes.Ldc_R4, OpCodes.Ldsfld, OpCodes.Dup, OpCodes.Brtrue_S,
                OpCodes.Pop, OpCodes.Ldc_R4, OpCodes.Br_S, OpCodes.Call, OpCodes.Call, OpCodes.Stloc_0,
                OpCodes.Ldarg_0, OpCodes.Ldloc_0, OpCodes.Call, OpCodes.Ldc_R4, OpCodes.Div,
                OpCodes.Ldc_R4, OpCodes.Mul, OpCodes.Ret) ||
            limit?.IsStatic != true || limit.FieldType != typeof(ConfigEntry<float>) || !Equals(code[1].operand, limit) ||
            !Equals(code[0].operand, 25f) || code[5].operand is not float fallback ||
            float.IsNaN(fallback) || float.IsInfinity(fallback) || fallback < 25f ||
            !code[7].Calls(getLimit) || !code[8].Calls(max) || !code[12].Calls(min) ||
            !Equals(code[13].operand, 25f) || !Equals(code[15].operand, HudStatBarPixelsPer25) ||
            !code[7].labels.Contains((Label)code[3].operand) || !code[8].labels.Contains((Label)code[6].operand))
            throw new NotSupportedException("PoV HUD capacity-to-length calculation changed");

        foreach (var (patchType, targetName) in new[]
                 { ("Health", "SetHealthBarSize"), ("Stamina", "SetStaminaBarSize"), ("Eitr", "SetEitrBarSize") })
        {
            Type nested = bars.GetNestedType(patchType, BindingFlags.Public | BindingFlags.NonPublic)
                ?? throw new MissingMemberException(bars.FullName, patchType);
            MethodInfo prefix = RequirePathOfValheimanMethod(nested, "Prefix", typeof(void), typeof(float).MakeByRefType());
            var prefixCode = HudScaleInstructions(prefix);
            if (prefix.GetParameters()[0].Name != "size" ||
                !HudScaleOpcodes(prefixCode, OpCodes.Ldarg_0, OpCodes.Ldarg_0, OpCodes.Ldind_R4,
                    OpCodes.Call, OpCodes.Stind_R4, OpCodes.Ret) || !prefixCode[3].Calls(cap))
                throw new NotSupportedException("PoV HUD size hook changed: " + patchType);
            MethodInfo target = AccessTools.DeclaredMethod(typeof(Hud), targetName, new[] { typeof(float) });
            if (Harmony.GetPatchInfo(target)?.Prefixes.Count(p => p.owner == PathOfValheimanGuid && p.PatchMethod == prefix) != 1)
                throw new NotSupportedException("PoV HUD size hook is not active: " + patchType);
            RequireUnmodifiedHudScaleMethod(prefix);
        }
        RequireUnmodifiedHudScaleMethod(cap);
        RequireUnmodifiedHudScaleMethod(length);
        return (cap, length);
    }

    private static CodeInstruction[] HudScaleInstructions(MethodInfo method) =>
        PatchProcessor.GetOriginalInstructions(method).Where(i => i.opcode != OpCodes.Nop).ToArray();

    private static bool HudScaleOpcodes(CodeInstruction[] code, params OpCode[] expected)
    {
        // Harmony expands short branches; branch encoding does not change this contract.
        static OpCode Branch(OpCode opcode) => opcode == OpCodes.Br_S ? OpCodes.Br :
            opcode == OpCodes.Brtrue_S ? OpCodes.Brtrue : opcode;
        return code.Length == expected.Length && code.Select(i => Branch(i.opcode)).SequenceEqual(expected.Select(Branch));
    }

    private static void RequireUnmodifiedHudScaleMethod(MethodInfo method)
    {
        Patches? patches = Harmony.GetPatchInfo(method);
        if (patches != null && (patches.Prefixes.Count != 0 || patches.Postfixes.Count != 0 ||
            patches.Transpilers.Count != 0 || patches.Finalizers.Count != 0))
            throw new NotSupportedException("PoV HUD conversion is already modified: " + method.Name);
    }
}
