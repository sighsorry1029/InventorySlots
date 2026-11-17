using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using ItemData = ItemDrop.ItemData;

#if INVENTORY_ACTIONS
namespace InventoryActions;
#else
namespace InventorySlots;
#endif

// PoV's metadata comparison is narrower than an owner's guarded composition.
// Only authorize the pair while our caller also owns the resulting metadata merge.
internal static class PathOfValheimanStackCompatibility
{
    internal static bool Active { get; private set; }
    [ThreadStatic] private static ItemData? source, target;
    private static Harmony? patches;
    private static Func<ItemData?>? readIncoming;
    private static Func<ItemData, ItemData, bool>? nativeComparison;
    private static string? comparisonWarning;

    internal readonly struct Scope : IDisposable
    {
        private readonly ItemData? previousSource, previousTarget;
        internal Scope(ItemData incoming, ItemData? destination)
        {
            previousSource = source; previousTarget = target;
            source = incoming; target = destination;
        }
        public void Dispose() { source = previousSource; target = previousTarget; }
    }

    internal static Scope Begin(ItemData incoming, ItemData? destination = null) => new(incoming, destination);

    internal static string? Install(Assembly assembly, string owner)
    {
        if (Active) return null;
        Type? type = assembly.GetType("PassiveTree.StackRules");
        MethodInfo? same = AccessTools.DeclaredMethod(type, "SameData", new[] { typeof(ItemData), typeof(ItemData) });
        if (same == null) return null; // Earlier PoV did not add this metadata gate.
        if (!same.IsStatic || same.ReturnType != typeof(bool)) throw new MissingMethodException(type?.FullName, "SameData");
        string? warning = null;
        try { ValidateMetadataComparison(same); }
        catch (Exception error) { warning = error.GetBaseException().Message; }
        nativeComparison = (Func<ItemData, ItemData, bool>)Delegate.CreateDelegate(typeof(Func<ItemData, ItemData, bool>), same);
        FieldInfo incoming = AccessTools.DeclaredField(type, "incoming");
        if (incoming?.FieldType != typeof(ItemData) || !incoming.IsStatic)
            throw new MissingFieldException(type!.FullName, "incoming");
        var read = AccessTools.StaticFieldRefAccess<ItemData>(incoming);
        readIncoming = () => read();
#if INVENTORY_SLOTS
        MethodInfo RequirePostfix(string nested, Type result)
        {
            MethodInfo? method = AccessTools.DeclaredMethod(type!.GetNestedType(nested, BindingFlags.NonPublic),
                "Postfix", new[] { typeof(Inventory), result.MakeByRefType() });
            if (method == null || !method.IsStatic || method.ReturnType != typeof(void) ||
                !PatchProcessor.GetOriginalInstructions(method).Any(i => i.Calls(same)))
                throw new MissingMethodException(type.FullName + "+" + nested, "Postfix");
            return method;
        }
        var match = RequirePostfix("MatchMetadata", typeof(ItemData));
        var space = RequirePostfix("MetadataSpace", typeof(int));
#endif
        var harmony = new Harmony(owner + ".pov.stack-metadata");
        try
        {
            if (warning == null)
            {
                // Leave PoV's original predicate in place for FineDining's own rewrite.
                var transpiler = new HarmonyMethod(typeof(PathOfValheimanStackCompatibility), nameof(RewriteComparison))
                    { before = new[] { "sighsorry.FineDining.pov.stacking" } };
                harmony.Patch(same, transpiler: transpiler,
                    postfix: new HarmonyMethod(typeof(PathOfValheimanStackCompatibility), nameof(RestrictOwnedComparison)));
                warning = comparisonWarning;
            }
#if INVENTORY_SLOTS
            // IS already decides destinations, including locked cells, cheat identity
            // and owner policies. PoV must not replace a rejected result by rescanning.
            harmony.Patch(match, prefix: new HarmonyMethod(typeof(PathOfValheimanStackCompatibility), nameof(KeepStackSelection)));
            harmony.Patch(space, prefix: new HarmonyMethod(typeof(PathOfValheimanStackCompatibility), nameof(StackSpace)));
#endif
            patches = harmony;
            Active = true;
        }
        catch { harmony.UnpatchSelf(); throw; }
        return warning;
    }

    internal static void Dispose()
    {
        patches?.UnpatchSelf(); patches = null;
        Active = false; source = target = null;
        readIncoming = null;
        nativeComparison = null; comparisonWarning = null;
    }

    internal static bool MatchesIdentity(ItemData left, ItemData right)
    {
        if (!Active) return true;
        if (left.m_variant != right.m_variant || left.m_cheated != right.m_cheated) return false;
        // Queries from placement and transfer code also run before an AddItem scope
        // exists. Authorize only this pair for the duration of that native comparison.
        try
        {
            if (source != null) return nativeComparison!(left, right);
            using var scope = Begin(right, left);
            return nativeComparison!(left, right);
        }
        catch { return false; }
    }

    private static bool OwnsPair(ItemData left, ItemData right)
    {
        if (!Active || source == null || left == null || right == null ||
            !(ReferenceEquals(left, source) && (target == null || ReferenceEquals(right, target)) ||
              ReferenceEquals(right, source) && (target == null || ReferenceEquals(left, target)))) return false;
        ItemData? incoming = readIncoming?.Invoke();
        return incoming == null || ReferenceEquals(incoming, source);
    }

    private static bool SkipRegisteredKey(string key, ItemData left, ItemData right) =>
        OwnsPair(left, right) && StackMetadataPolicy.IsRegistered(key);

    private static void RestrictOwnedComparison(ItemData __0, ItemData __1, ref bool __result)
    {
        if (!__result || !OwnsPair(__0, __1)) return;
        if (__0.m_cheated != __1.m_cheated || __0.m_variant != __1.m_variant)
            __result = false;
        else if (StackMetadataPolicy.HasMergeMetadata(__0.m_customData) || StackMetadataPolicy.HasMergeMetadata(__1.m_customData))
            __result = StackMetadataPolicy.AreCompatible(__0.m_customData, __1.m_customData);
    }

#if INVENTORY_SLOTS
    private static bool KeepStackSelection() => !Active;
    private static bool StackSpace(Inventory __0, ref int __1)
    {
        ItemData? incoming = readIncoming?.Invoke();
        if (!Active || incoming == null) return true;
        __1 = InventorySlotsPlugin.CountStackSpaceForIncomingItem(__0, incoming);
        return false;
    }
#endif

    private static void ValidateMetadataComparison(MethodInfo method) =>
        FindKeyBranches(PatchProcessor.GetOriginalInstructions(method).ToList(), method);

    private static List<int> FindKeyBranches(List<CodeInstruction> code, MethodBase method)
    {
        var predicate = AccessTools.DeclaredMethod(method.DeclaringType, "Bookkeeping", new[] { typeof(string) });
        if (predicate?.IsStatic != true || predicate.ReturnType != typeof(bool))
            throw new MissingMethodException(method.DeclaringType?.FullName, "Bookkeeping");
        var key = AccessTools.PropertyGetter(typeof(KeyValuePair<string, string>), "Key");
        var next = AccessTools.DeclaredMethod(typeof(Dictionary<string, string>.Enumerator), "MoveNext");
        var branches = new List<int>(2);
        for (int i = 0; i < code.Count; i++)
        {
            if (!code[i].Calls(predicate)) continue;
            if (i < 2 || i + 1 >= code.Count || code[i].opcode != OpCodes.Call ||
                code[i - 2].opcode != OpCodes.Ldloca && code[i - 2].opcode != OpCodes.Ldloca_S ||
                !code[i - 1].Calls(key) || code[i + 1].opcode != OpCodes.Brtrue && code[i + 1].opcode != OpCodes.Brtrue_S ||
                !(code[i + 1].operand is Label skip) || code[i + 1].blocks.Count != 0)
                throw new NotSupportedException("PoV metadata key predicate changed");
            int resume = code.FindIndex(i + 2, instruction => instruction.labels.Contains(skip));
            if (resume < 0 || resume + 1 >= code.Count ||
                code[resume].opcode != OpCodes.Ldloca && code[resume].opcode != OpCodes.Ldloca_S ||
                !code[resume + 1].Calls(next))
                throw new NotSupportedException("PoV metadata exclusion no longer advances to the next key");
            branches.Add(i + 1);
        }
        if (branches.Count != 2)
            throw new NotSupportedException("PoV metadata comparison requires two key predicates");
        return branches;
    }

    private static IEnumerable<CodeInstruction> RewriteComparison(IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
    {
        var code = instructions.ToList();
        List<int> branches;
        try
        {
            branches = FindKeyBranches(code, __originalMethod);
            comparisonWarning = null;
        }
        catch (Exception error)
        {
            string message = error.GetBaseException().Message;
            if (Active && comparisonWarning != message)
            {
#if INVENTORY_SLOTS
                InventorySlotsPlugin.Log.LogWarning("PoV metadata comparison changed; native restrictions remain: " + message);
#else
                InventoryActionsPlugin.Log.LogWarning("PoV metadata comparison changed; native restrictions remain: " + message);
#endif
            }
            comparisonWarning = message;
            return code;
        }
        var helper = AccessTools.DeclaredMethod(typeof(PathOfValheimanStackCompatibility), nameof(SkipRegisteredKey));
        // Extend the false fall-through only. PoV keeps both of its skip predicates,
        // normalization, value comparisons and any other reason for rejecting a pair.
        for (int n = branches.Count - 1; n >= 0; n--)
        {
            int branch = branches[n];
            code.InsertRange(branch + 1, new[]
            {
                new CodeInstruction(code[branch - 3].opcode, code[branch - 3].operand),
                new CodeInstruction(code[branch - 2].opcode, code[branch - 2].operand),
                new CodeInstruction(OpCodes.Ldarg_0), new CodeInstruction(OpCodes.Ldarg_1),
                new CodeInstruction(OpCodes.Call, helper),
                new CodeInstruction(OpCodes.Brtrue, code[branch].operand)
            });
        }
        return code;
    }
}
