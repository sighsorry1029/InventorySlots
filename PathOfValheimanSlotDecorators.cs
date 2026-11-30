using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    // The current PoV grid cleans these two legacy effects even on empty cells. Once
    // either type exists, use the live lookup for that type for the rest of the session.
    private static volatile bool _povSlotFrameSeen = true;
    private static volatile bool _povLegendaryFxSeen = true;

    private static void InstallPathOfValheimanSlotDecorators(Harmony harmony, Assembly assembly) =>
        PatchPathOfValheimanSlotDecorators(harmony, assembly, type => Resources.FindObjectsOfTypeAll(type).Length != 0);

    private static void PatchPathOfValheimanSlotDecorators(Harmony harmony, Assembly assembly, Func<Type, bool> hasLoadedInstance)
    {
        Type frame = assembly.GetType("PassiveTree.UI.InventorySlotFrame", true)!;
        Type legendary = assembly.GetType("PassiveTree.UI.LegendarySlotFx", true)!;
        Type corners = assembly.GetType("PassiveTree.UI.EquippedCorners", true)!;
        var methods = new[]
        {
            RequirePathOfValheimanMethod(frame, "Disable", typeof(void), typeof(Button)),
            RequirePathOfValheimanMethod(legendary, "Sync", typeof(void), typeof(InventoryElement), typeof(bool), typeof(bool)),
            RequirePathOfValheimanMethod(corners, "Dress", typeof(void), typeof(Image), typeof(Transform), typeof(GameObject)),
            RequirePathOfValheimanMethod(corners, "UnderIcon", typeof(void), typeof(Transform), typeof(Transform))
        };
        foreach (var method in methods)
            if (PathOfValheimanOverlayShape(method, PatchProcessor.GetOriginalInstructions(method)) != SlotDecoratorShape(method))
                throw new NotSupportedException($"PoV slot decoration changed at {method.DeclaringType?.Name}.{method.Name}");

        // Unity can construct a MonoBehaviour on its loading thread. The prefixes
        // only set a flag. Arm them before checking inactive and already loaded objects.
        _povSlotFrameSeen = _povLegendaryFxSeen = false;
        try
        {
            ObserveConstructor(frame, nameof(ObservePathOfValheimanSlotFrame));
            ObserveConstructor(legendary, nameof(ObservePathOfValheimanLegendaryFx));
            if (hasLoadedInstance(frame)) _povSlotFrameSeen = true;
            if (hasLoadedInstance(legendary)) _povLegendaryFxSeen = true;
            foreach (var method in methods)
                harmony.Patch(method, transpiler: new HarmonyMethod(typeof(InventorySlotsPlugin),
                    nameof(OptimizePathOfValheimanSlotDecorator)) { priority = Priority.Last });
        }
        catch
        {
            _povSlotFrameSeen = _povLegendaryFxSeen = true;
            throw;
        }

        void ObserveConstructor(Type type, string observer)
        {
            if (!type.IsSealed || !typeof(MonoBehaviour).IsAssignableFrom(type))
                throw new NotSupportedException($"Unexpected PoV component type {type.FullName}");
            var constructors = type.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (constructors.Length != 1 || constructors[0].GetParameters().Length != 0)
                throw new NotSupportedException($"Unexpected PoV component constructor on {type.FullName}");
            harmony.Patch(constructors[0], prefix: new HarmonyMethod(typeof(InventorySlotsPlugin), observer) { priority = Priority.First });
        }
    }

    private static void ObservePathOfValheimanSlotFrame() => _povSlotFrameSeen = true;
    private static void ObservePathOfValheimanLegendaryFx() => _povLegendaryFxSeen = true;

    private static T? FindPathOfValheimanSlotFrame<T>(Component owner) where T : Component =>
        _povSlotFrameSeen ? owner.GetComponent<T>() : null;
    private static T? FindPathOfValheimanLegendaryFx<T>(Component owner) where T : Component =>
        _povLegendaryFxSeen ? owner.GetComponent<T>() : null;

    private static string? SlotDecoratorShape(MethodBase method) => method.Name switch
    {
        "Disable" => "9F24BABFBB26F664F9D751F46FAB7163F4C08DD8E213CE175D188E7164A625CB",
        "Sync" => "49BE9AC21DC17F9A23F35E5FC7D0F31D9D5BA19D3DFE6B7B2E193F9037163FD4",
        "Dress" => "8F1ECDB6A9E698E8032DCAC43E63C4A886DC3128D1EF7B9A827D6FB8C0AF9D76",
        "UnderIcon" => "9C8EAB42DD842CCACCA9610EFE3060F245150E0B28E6409A8D1DA2EB3FBEC748",
        _ => null
    };

    private static IEnumerable<CodeInstruction> OptimizePathOfValheimanSlotDecorator(
        IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
    {
        var code = instructions.ToList();
        // Preserve additions from another transpiler, including on later Harmony rebuilds.
        try { if (PathOfValheimanOverlayShape(__originalMethod, code) != SlotDecoratorShape(__originalMethod)) return code; }
        catch { return code; }

        if (__originalMethod.Name == "UnderIcon")
            return new[] { new CodeInstruction(OpCodes.Ldarg_0), new CodeInstruction(OpCodes.Ldarg_1),
                CodeInstruction.Call(typeof(InventorySlotsPlugin), nameof(PlacePathOfValheimanMagicItem)), new CodeInstruction(OpCodes.Ret) };

        if (__originalMethod.Name == "Dress")
        {
            // Keep sprite setup, live rarity-frame selection and the original UnderIcon call.
            int start = code.FindIndex(i => i.opcode == OpCodes.Stloc_0) + 1;
            int end = code.FindLastIndex(i => i.opcode == OpCodes.Ldarg_1);
            code.RemoveRange(start, end - start);
            code.InsertRange(start, new[] { new CodeInstruction(OpCodes.Ldarg_0), new CodeInstruction(OpCodes.Ldloc_0),
                CodeInstruction.Call(typeof(InventorySlotsPlugin), nameof(PlacePathOfValheimanEquippedCorner)) });
            return code;
        }

        var lookup = code.Single(i => i.operand is MethodInfo m && m.DeclaringType == typeof(Component) &&
            m.Name == nameof(Component.GetComponent) && m.IsGenericMethod);
        string finder = __originalMethod.Name == "Disable" ? nameof(FindPathOfValheimanSlotFrame) : nameof(FindPathOfValheimanLegendaryFx);
        lookup.opcode = OpCodes.Call;
        lookup.operand = AccessTools.DeclaredMethod(typeof(InventorySlotsPlugin), finder).MakeGenericMethod(__originalMethod.DeclaringType!);
        return code;
    }

    private static Transform PlacePathOfValheimanEquippedCorner(Image equipped, Transform anchor)
    {
        var marker = equipped.transform;
        var parent = marker.parent;
        if (anchor != null && anchor.parent == parent)
        {
            int index = anchor.GetSiblingIndex();
            int current = marker.GetSiblingIndex();
            if (current != index && current != index + 1)
            {
                marker.SetSiblingIndex(index + 1);
                return marker.parent; // A hierarchy callback can reparent the marker.
            }
        }
        return parent;
    }

    private static void PlacePathOfValheimanMagicItem(Transform parent, Transform icon)
    {
        if (parent == null || icon == null) return;
        var badge = parent.Find("magicItem");
        if (badge == null || icon.parent != parent) return;
        int index = icon.GetSiblingIndex();
        if (badge.GetSiblingIndex() >= index) badge.SetSiblingIndex(index);
    }
}
