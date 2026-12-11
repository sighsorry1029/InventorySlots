using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    internal static bool SkippedHiddenCraftingRows(InventoryGui gui) =>
        PovHiddenCraftingRows.Current is { Skipped: true } open && ReferenceEquals(open.Gui, gui);

    private static class PovHiddenCraftingRows
    {
        private const string Owner = "sighsorry.InventorySlots.pov.hidden-crafting-rows";
        private const string Anvil = "sighsorry.InventorySlots.pov.runic-anvil-ui";
        internal sealed class Opening
        {
            internal readonly InventoryGui Gui;
            internal bool Skipped;
            internal Opening(InventoryGui gui) => Gui = gui;
        }

        private static Opening? _next;
        internal static Opening? Current;
        private static bool _nativeMatch;
        private static Dictionary<MethodInfo, (MethodInfo Target, HarmonyPatchType Kind, string Owner)>? _hooks;
        private static MethodInfo[] _observed = Array.Empty<MethodInfo>();
        internal static bool Installed => _hooks != null;
        internal static readonly MethodInfo Select = AccessTools.DeclaredMethod(typeof(InventoryGui), "SetRecipe", new[] { typeof(int), typeof(bool) });
        internal static readonly MethodInfo Index = AccessTools.DeclaredMethod(typeof(InventoryGui), "GetSelectedRecipeIndex", new[] { typeof(bool) });

        internal static void Install(Assembly assembly, Harmony harmony)
        {
            Clear();
            var observed = new List<MethodInfo>();
            MethodInfo Reviewed(string type, string name, string shape, string? alternate = null)
            {
                var method = AccessTools.DeclaredMethod(assembly.GetType("PassiveTree." + type, true), name);
                var actual = method != null && method.IsStatic ? RecipeRowHookShape(method) : null;
                if (method == null || actual == null || (actual != shape && actual != alternate))
                    throw new NotSupportedException("Changed crafting UI method: " + type + "." + name);
                observed.Add(method);
                return method;
            }

            MethodInfo panel = CharacterCraftingSetup.Panel, show = CharacterCraftingSetup.Show;
            var hooks = new Dictionary<MethodInfo, (MethodInfo, HarmonyPatchType, string)>();
            void Register(MethodInfo target, MethodInfo method, HarmonyPatchType kind, string owner) =>
                hooks.Add(method, (target, kind, owner));
            var prefix = HarmonyPatchType.Prefix;
            var postfix = HarmonyPatchType.Postfix;
            Register(show, Reviewed("ChestRadiusButton+Show_Button", "Postfix", "1F2904A04F6B7BA57A08A4A2374A620902F56B90068D853642F6456332D0BC48"), postfix, PathOfValheimanGuid);
            Register(show, Reviewed("UI.LootFilterWindow+InventoryGui_Show", "Postfix", "2620CE4F37DB1D7EDD32DEAAFFB838F239213DCF8F790C1D8AFAADC2A80D1A44",
                "E62D581135AB4EDE12CA45482009232376D63A05564DAA198319F2C9023BA8FB"), postfix, PathOfValheimanGuid);
            Register(panel, Reviewed("CraftItems+Gui_Panel", "Prefix", "374334D924D36DCD5680586307F82D9AE3FAEBBCA33169865AA4E188595199EA",
                "680AF6E12A57D7BAD4CF773E59C27F4D08F2CA0833F91790596075075D7AEDCA"), prefix, PathOfValheimanGuid);
            // PoV's retired-chisel cleanup only examines the opened container. Its
            // Show postfix still runs, including on opens that build no recipe rows.
            if (assembly.GetType("PassiveTree.Gems.CellTasks+Chisels+Chest") != null)
            {
                Register(show, Reviewed("Gems.CellTasks+Chisels+Chest", "Postfix", "1B8FB94BBDC6B40A059EE61079F23A393779DD8A3B5F57955C24FA1841C81871"), postfix, PathOfValheimanGuid);
                Reviewed("Gems.CellTasks+Chisels", "Sweep", "34127C00D804034C43103C1A9F9CE2F90ADAC660BA498C64EBBF515DD28DED1A");
            }
            Register(panel, Reviewed("CraftSmith+Gui_Panel", "Prefix", "EA0B3615D62627CD87153C19C0B8CBFC5C8DEF06609C4F188D3CC50CAD2AECEF"), prefix, PathOfValheimanGuid);
            Register(panel, Reviewed("CraftSalvage+Gui_Panel", "Postfix", "6BCA8C27C0CBCA57FDD6133FCED5FA8606B8228629AE249E351208DF0EC574AC"), postfix, PathOfValheimanGuid);
            Reviewed("ChestRadiusButton", "Ensure", "DD0C01F2A918963B775ACD3423960A384BAE1BA1FAE4F8A5C03223886C759577");
            Reviewed("UI.LootFilterWindow", "Bar", "0124955FA81651F33B90065BFBBFA5FF120553320F80304CA42C4E1D97D5DD3D");
            Reviewed("CraftSalvage", "Make", "BDF2A6C53C131F510EAA87930D88C168F7B753FDE7D9B76D101A19EB1D65BFE4");
            Reviewed("CraftSalvage", "Yield", "C74CA4F85CDC54AB6723D787269C7761E0897BC8031BD21E020BD1FD54F10DA1");
            Reviewed("CraftSalvage", "Place", "6DC3F608CC4E4A8CD3AD1A40AEEFE3BC1D9EBB5F7C2913223E8320E7E1AC3709");
            Reviewed("CraftSalvage", "ForeignTabOpen", "CBD493552E1652211AB68A940C4E37D1CF5962750FAD05F016B4C328668BEEF7");

            // CraftFrom mirrors the native selection after SetRecipe. Delay the
            // pair together; any other selection observer requires a full refresh.
            var selectionHooks = Harmony.GetPatchInfo(Select);
            if (selectionHooks != null)
                foreach (var patch in selectionHooks.Postfixes)
                {
                    var method = patch.PatchMethod;
                    if (patch.owner == NativeCraftFromGuid && method.DeclaringType?.FullName == "CraftFrom.CraftingDisplay+Selection" &&
                        method.Name == "Postfix" && RecipeRowHookShape(method) == "C396A76FAFEF5CFEAEB68312F918B2CF320C160BA705D0D918ADA78024C629B5")
                    {
                        Register(Select, method, postfix, NativeCraftFromGuid);
                        observed.Add(method);
                    }
                }

            Register(show, AccessTools.DeclaredMethod(typeof(InventorySlotsPlugin), nameof(BeginPathOfValheimanAnvilShow)), prefix, Anvil);
            Register(show, AccessTools.DeclaredMethod(typeof(InventorySlotsPlugin), nameof(EndPathOfValheimanAnvilShow)), HarmonyPatchType.Finalizer, Anvil);
            MethodInfo Own(string name) => AccessTools.DeclaredMethod(typeof(PovHiddenCraftingRows), name);
            Register(panel, Own(nameof(Prefix)), prefix, Owner);
            Register(panel, Own(nameof(Finalizer)), HarmonyPatchType.Finalizer, Owner);
            Register(panel, Own(nameof(Transpiler)), HarmonyPatchType.Transpiler, Owner);
            harmony.Patch(panel, prefix: new HarmonyMethod(Own(nameof(Prefix))) { priority = Priority.First, before = new[] { PathOfValheimanGuid } },
                finalizer: new HarmonyMethod(Own(nameof(Finalizer))), transpiler: new HarmonyMethod(Own(nameof(Transpiler))));
            if (!_nativeMatch) throw new NotSupportedException("Changed InventoryGui.UpdateCraftingPanel row/selection path");
            _observed = observed.ToArray();
            _hooks = hooks;
        }

        internal static bool Allows(MethodInfo target, Patch patch, HarmonyPatchType kind) =>
            _hooks != null && _hooks.TryGetValue(patch.PatchMethod, out var expected) &&
            expected.Target == target && expected.Kind == kind && expected.Owner == patch.owner;

        internal static bool HasRequiredHooks(MethodInfo target, Patches? patches)
        {
            if (_hooks == null) return true;
            foreach (var pair in _hooks)
            {
                var expected = pair.Value;
                if (expected.Target != target) continue;
                if (patches == null) return false;
                var active = expected.Kind switch {
                    HarmonyPatchType.Prefix => patches.Prefixes, HarmonyPatchType.Postfix => patches.Postfixes,
                    HarmonyPatchType.Transpiler => patches.Transpilers, _ => patches.Finalizers };
                if (active.Count(p => p.owner == expected.Owner && p.PatchMethod == pair.Key) != 1) return false;
            }
            return true;
        }

        internal static bool CanKeepSelection()
        {
            if (_pov == null) return true;
            if (_hooks == null || !_nativeMatch || _povSalvaging == null || _povRadiusButton == null) return false;
            try
            {
                // The radius button reads the selected recipe on creation. Salvage can
                // switch to Craft from its postfix. Both need a current native selection.
                var button = _povRadiusButton();
                return !_povSalvaging() && button != null && button.gameObject != null &&
                    _observed.All(m => Harmony.GetPatchInfo(m)?.Owners.Count is null or 0) && CraftingRecipeRowReuseHooks.Permit();
            }
            catch (Exception error) { WarnPathOfValheimanCrafting(error); return false; }
        }

        internal static bool Request(InventoryGui gui)
        {
            if (_hooks == null) return false;
            _next = new Opening(gui);
            return true;
        }

        internal static void CancelRequest(InventoryGui gui)
        {
            if (_next != null && ReferenceEquals(_next.Gui, gui)) _next = null;
        }

        private static void Prefix(InventoryGui __instance, out Opening? __state)
        {
            __state = Current;
            Current = _next != null && ReferenceEquals(_next.Gui, __instance) ? _next : null;
            _next = null;
        }

        private static void Finalizer(Opening? __state) => Current = __state;

        private static bool DeferRows(InventoryGui gui)
        {
            if (Current == null || !ReferenceEquals(Current.Gui, gui)) return false;
            Current.Skipped = true;
            _pendingCraftingRefresh = _povCharacterView;
            return true;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
        {
            var code = instructions.ToList();
            // The reviewed tail contains only UpdateRecipeList and the three native
            // selection branches. Keep tab state and GetAvailableRecipes intact.
            _nativeMatch = RecipeRowHookShape(CharacterCraftingSetup.Panel, code) ==
                "DB2D630E257197BC7ADD695273D5BD1BE85A8304D62BAF1EF4C9FC3AE6390DBD";
            if (!_nativeMatch) return code;
            var list = AccessTools.DeclaredMethod(typeof(InventoryGui), "UpdateRecipeList", new[] { typeof(List<Recipe>) });
            int start = code.FindIndex(i => i.Calls(list)) - 3;
            if (start < 0 || code[start].opcode != OpCodes.Ldarg_0 || code[start + 1].opcode != OpCodes.Ldarg_0 ||
                code[start + 2].opcode != OpCodes.Ldfld || code[code.Count - 1].opcode != OpCodes.Ret)
            { _nativeMatch = false; return code; }
            var done = generator.DefineLabel();
            code[code.Count - 1].labels.Add(done);
            code.InsertRange(start, new[] { new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(code[start]),
                new CodeInstruction(OpCodes.Call, AccessTools.DeclaredMethod(typeof(PovHiddenCraftingRows), nameof(DeferRows))),
                new CodeInstruction(OpCodes.Brtrue, done) });
            return code;
        }

        internal static void Clear()
        {
            _next = Current = null;
            _hooks = null;
            _observed = Array.Empty<MethodInfo>();
            _nativeMatch = false;
        }
    }
}
