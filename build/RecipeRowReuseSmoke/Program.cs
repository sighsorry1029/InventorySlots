using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using HarmonyLib;

internal static class Program
{
    private static string[] folders = null!;
    private static int Main(string[] args) =>
        ProbeWorkspace.Run("recipe-row-smoke-", () => RunProbe(args));

    private static int RunProbe(string[] args)
    {
        // mod, original Managed, core, mode, optional mod DLLs...
        folders = new[] { args[1], args[2], Path.GetDirectoryName(args[0])! }
            .Concat(args.Skip(4).Select(p => Path.GetDirectoryName(p)!)).Distinct().ToArray();
        AppDomain.CurrentDomain.AssemblyResolve += (_, e) => {
            string name = new AssemblyName(e.Name).Name + ".dll";
            foreach (string folder in folders) { string p = Path.Combine(folder, name); if (File.Exists(p)) return Assembly.LoadFrom(p); }
            return null;
        };
        return ChecksRunner.Run(args);
    }
}
internal static class ChecksRunner
{
    private const BindingFlags Static = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
    private const string WarfareRow = "WarfareTweaks.InventoryGuiListWarfareThrowableStackPatch";
    private const string WarfareList = "WarfareTweaks.InventoryGuiUpdateRecipeListWarfareThrowableUpgradePatch";
    [DllImport("mono-2.0-bdwgc.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern void mono_add_internal_call(string name, IntPtr function);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int HashCallback(IntPtr value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int IntCallback();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate float TimeCallback();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void DestroyCallback(IntPtr obj, float delay);
    private static readonly HashCallback Hash = _ => 0;
    private static readonly IntCallback Offset = () => 0;
    private static readonly TimeCallback Time = () => 0f;
    private static int destroyed;
    private static readonly DestroyCallback Destroy = (_, _) => destroyed++;
    private static void Observer() { }
    private static bool Skip() => false;
    internal static int Run(string[] args)
    {
        // BepInEx normally supplies these services before plugin static fields.
        // Only those engine boundaries are stubbed; game/mod method IL is original.
        var bep = Assembly.LoadFrom(Path.Combine(args[2], "BepInEx.dll"));
        string isolated = ProbeWorkspace.Root;
        bep.GetType("BepInEx.Paths", true)!.GetMethod("SetExecutablePath", Static)!.Invoke(null,
            new object[] { Path.Combine(isolated, "valheim.exe"), Path.Combine(isolated, "BepInEx"), args[1], new[] { args[1], args[2] } });
        Type threading = bep.GetType("BepInEx.ThreadingHelper", true)!;
        object queue = FormatterServices.GetUninitializedObject(threading);
        threading.GetField("_invokeLock", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(queue, new object());
        threading.GetField("<Instance>k__BackingField", Static)!.SetValue(null, queue);
        mono_add_internal_call("UnityEngine.Animator::StringToHash_Injected", Marshal.GetFunctionPointerForDelegate(Hash));
        mono_add_internal_call("UnityEngine.Object::GetOffsetOfInstanceIDInCPlusPlusObject", Marshal.GetFunctionPointerForDelegate(Offset));
        mono_add_internal_call("UnityEngine.Time::get_time", Marshal.GetFunctionPointerForDelegate(Time));
        mono_add_internal_call("UnityEngine.Time::get_unscaledTime", Marshal.GetFunctionPointerForDelegate(Time));
        var mod = Assembly.LoadFrom(args[0]);
        var game = Assembly.LoadFrom(Path.Combine(args[1], "assembly_valheim.dll"));
        Type gui = game.GetType("InventoryGui", true)!;
        Type plugin = mod.GetType("InventorySlots.InventorySlotsPlugin", true)!;
        if (args[3] == "shapes")
        {
            var shape = plugin.GetMethods(Static).Single(m => m.Name == "RecipeRowHookShape" && m.GetParameters().Length == 2);
            // Relevant hooks and their direct UI/pairing helpers, not whole DLL hashes.
            var specs = new Dictionary<string, string[]> {
                ["CraftFrom.CraftingDisplay+PanelScope"] = new[] { "Prefix", "Finalizer" },
                ["CraftFrom.CraftingDisplay+UpgradeListEntry"] = new[] { "Prefix" },
                ["CraftFrom.RecipePlanner"] = new[] { "Preview" },
                ["PassiveTree.Loot.ItemAscension+UpgradeRow"] = new[] { "Prefix" },
                ["PassiveTree.Loot.ItemAscension+UpgradeList"] = new[] { "Prefix" },
                ["PassiveTree.Loot.ItemAscension+UpgradeListClean"] = new[] { "Postfix" },
                ["PassiveTree.Loot.ItemAscension"] = new[] { "Pairs", "UpgradeRecipe", "IsUpgradeClone", "RefNow" },
                ["PassiveTree.CraftSalvage+Gui_List"] = new[] { "Prefix" },
                ["PassiveTree.CraftSmith+Gui_List"] = new[] { "Prefix" },
                ["PassiveTree.UI.CraftCategories+Gui_List"] = new[] { "Postfix" },
                ["PassiveTree.UI.CraftCategories"] = new[] { "get_On", "Active", "Build", "Clear" },
                ["VeiledRecipes.InventoryGuiAddRecipeToListPatch"] = new[] { "Prefix", "Postfix", "FindRecipeElement", "MaskRecipeListElement" },
                ["VeiledRecipes.InventoryGuiUpdateRecipeListPatch"] = new[] { "Postfix" },
                ["VeiledRecipes.VeiledRecipeAaaCraftingCompat"] = new[] { "MaskRecipeList" },
                ["ServerDevcommands.LimitRecipesToStationPatch"] = new[] { "Prefix" },
                [WarfareList] = new[] { "Prefix" },
                [WarfareRow] = new[] { "Prefix" },
                ["WarfareTweaks.WarfareThrowableCompat"] = new[] { "PrepareUpgradeRecipeList", "IsLegacyStack", "IsWarfareThrowableWeapon" },
                ["InteropFixes.Modules.PathOfValheimanLookup.OptionalTypeLookup"] = new[] { "Resolve", "FieldIfPresent" }
            };
            foreach (var path in args.Skip(4))
            {
                var assembly = Assembly.LoadFrom(path);
                foreach (var spec in specs)
                {
                    var type = assembly.GetType(spec.Key); if (type == null) continue;
                    foreach (string name in spec.Value)
                    {
                        var method = type.GetMethod(name, Static);
                        if (method == null && (name == "RefNow" || (name == "IsLegacyStack" && assembly.GetType(WarfareRow) == null))) continue;
                        if (method == null) throw new Exception(spec.Key + "::" + name);
                        string value = (string)shape.Invoke(null, new object[] { method, PatchProcessor.GetOriginalInstructions(method) })!;
                        Console.WriteLine("[\"" + spec.Key + "::" + name + "\"] = \"" + value + "\", // " + method);
                    }
                }
            }
            return 0;
        }
        int checks = 0;
        void Check(bool value, string name) { if (!value) throw new Exception(name); checks++; Console.WriteLine("PASS " + name); }
        Type reuse = mod.GetType("InventorySlots.CraftingRecipeRowReuse", true)!;
        foreach (var entry in new[] { ("UpdateRecipeList", "InventoryGuiRecipeRowReuseListPatch", "ListReady"), ("AddRecipeToList", "InventoryGuiRecipeRowReuseAddPatch", "RowReady") })
        {
            var original = AccessTools.Method(gui, entry.Item1);
            var patchType = mod.GetType("InventorySlots." + entry.Item2, true)!;
            var transform = patchType.GetMethod("Transpiler", Static)!;
            List<CodeInstruction> Apply(List<CodeInstruction> input) => ((IEnumerable<CodeInstruction>)transform.Invoke(null, new object[] { input })!).ToList();
            var before = PatchProcessor.GetOriginalInstructions(original).ToList();
            var after = Apply(before.Select(i => new CodeInstruction(i)).ToList());
            Check((bool)reuse.GetField(entry.Item3, Static)!.GetValue(null)!, entry.Item1 + " original IL recognized");
            var restored = new List<CodeInstruction>();
            for (int i = 0; i < after.Count; i++)
            {
                if (after[i].opcode == OpCodes.Ldarg_0)
                {
                    if (i + 3 < after.Count && after[i + 3].operand is MethodInfo rent && rent.DeclaringType == reuse && rent.Name == "Rent")
                    {
                        restored.Add(before.Single(c => c.operand is MethodInfo m && m.Name == "Instantiate")); i += 3; continue;
                    }
                    if (i + 1 < after.Count && after[i + 1].operand is MethodInfo m && m.DeclaringType == reuse)
                    {
                        if (m.Name == "Release") restored.Add(before.Single(c => c.operand is MethodInfo a && a.Name == "Destroy"));
                        else if (m.Name == "Bind") restored.Add(before.Single(c => c.operand is MethodInfo a && a.Name == "AddListener"));
                        else if (m.Name != "Begin" && m.Name != "End" && m.Name != "CompleteRow") throw new Exception(m.Name);
                        i++; continue;
                    }
                }
                restored.Add(after[i]);
            }
            Check(restored.Count == before.Count && restored.Zip(before, (a,b) => a.opcode == b.opcode && Equals(a.operand,b.operand)).All(x=>x),
                entry.Item1 + " all other native instructions/operands preserved");
            Check(before.Where(c => c.labels.Count != 0).SelectMany(c => c.labels).All(l => after.Any(c=>c.labels.Contains(l))), "branch destinations retained");
            var missing = before.Where(c => !(c.operand is MethodInfo m && m.Name == (entry.Item1 == "UpdateRecipeList" ? "Destroy" : "AddListener"))).Select(c=>new CodeInstruction(c)).ToList();
            var rejected = Apply(missing);
            Check(!(bool)reuse.GetField(entry.Item3, Static)!.GetValue(null)! && rejected.SequenceEqual(missing), "unknown native body falls back without partial injection");
            // Compile the real Harmony replacement using the game's bundled Mono
            // and unmodified game assemblies. Do not execute any Unity UI methods.
            var harmony = new Harmony("smoke.recipe-row-reuse");
            try { harmony.CreateClassProcessor(patchType).Patch(); Check(true, entry.Item1 + " Harmony replacement compiled on game Mono"); }
            finally { harmony.UnpatchSelf(); }
        }
        Check(gui.GetField("m_availableRecipes", BindingFlags.NonPublic | BindingFlags.Instance)!.IsPrivate,
            "original private recipe list retained; reuse never directly accesses it");
        if (args[3] == "pov-open") CheckPovOpen(plugin, gui, Assembly.LoadFrom(args[4]), args.Length > 5 ? Assembly.LoadFrom(args[5]) : null, Check);
        else if (args[3] == "craftfrom") CheckCraftFrom(mod, gui, Assembly.LoadFrom(args[4]), Check);
        else if (args[3] == "warfare") CheckWarfare(mod, gui, Assembly.LoadFrom(args[4]), Check);
        else if (args.Length > 4) CheckHooks(mod, gui, args.Skip(4).Select(Assembly.LoadFrom).ToArray(), Check);
        Console.WriteLine(checks + " original-IL / game-Mono patch compilation checks passed. No Unity rendering or game session executed.");
        return 0;
    }

    private static void CheckPovOpen(Type plugin, Type gui, Assembly pov, Assembly? craftFrom, Action<bool, string> check)
    {
        var rows = plugin.GetNestedType("PovHiddenCraftingRows", BindingFlags.NonPublic)!;
        var setup = plugin.GetNestedType("CharacterCraftingSetup", BindingFlags.NonPublic)!;
        var show = AccessTools.DeclaredMethod(gui, "Show");
        var panel = AccessTools.DeclaredMethod(gui, "UpdateCraftingPanel");
        var mod = new Harmony("sighsorry.InventorySlots.pov.hidden-crafting-rows");
        var anvil = new Harmony("sighsorry.InventorySlots.pov.runic-anvil-ui");
        var external = new Harmony("treextr.pathofvalheiman");
        var chestCrafting = new Harmony("sighsorry.CraftFrom");
        bool Eligible() => (bool)setup.GetMethod("CanDelayHooks", Static)!.Invoke(null, null)!;
        object? Call(string name, params object?[] args) => rows.GetMethod(name, Static)!.Invoke(null, args);
        try
        {
            if (craftFrom != null) chestCrafting.CreateClassProcessor(craftFrom.GetType("CraftFrom.CraftingDisplay+Selection", true)!).Patch();
            Call("Install", pov, mod);
            check(!Eligible(), "missing PoV hooks keep native setup eager");
            anvil.Patch(show, prefix: new HarmonyMethod(plugin, "BeginPathOfValheimanAnvilShow"),
                finalizer: new HarmonyMethod(plugin, "EndPathOfValheimanAnvilShow"));
            foreach (string name in new[] { "ChestRadiusButton+Show_Button", "UI.LootFilterWindow+InventoryGui_Show",
                "CraftItems+Gui_Panel", "CraftSmith+Gui_Panel", "CraftSalvage+Gui_Panel" })
                external.CreateClassProcessor(pov.GetType("PassiveTree." + name, true)!).Patch();
            if (pov.GetType("PassiveTree.Gems.CellTasks+Chisels+Chest") is Type chestWatcher)
            {
                check(!Eligible(), "a missing PoV chest watcher keeps native setup eager");
                external.CreateClassProcessor(chestWatcher).Patch();
            }
            check(Eligible(), "installed PoV Show and Panel hooks retain native initialization on a warm open");
            external.Patch(panel, postfix: new HarmonyMethod(typeof(ChecksRunner), nameof(Observer)));
            check(!Eligible(), "an additional observer under the same PoV owner requires eager setup");
            external.Unpatch(panel, typeof(ChecksRunner).GetMethod(nameof(Observer), Static)!);
            check(Eligible(), "restoring the reviewed arrangement enables the optimization again");
            foreach (string name in new[] { "SetRecipe", "GetSelectedRecipeIndex" })
            {
                var select = AccessTools.DeclaredMethod(gui, name);
                var observer = new HarmonyMethod(typeof(ChecksRunner), nameof(Observer));
                chestCrafting.Patch(select, postfix: observer);
                check(!Eligible(), "a late unverified " + name + " observer requires an up-to-date selection");
                chestCrafting.Unpatch(select, observer.method);
                check(Eligible(), "removing the extra " + name + " observer restores the reviewed route");
            }

            var body = PatchProcessor.GetCurrentInstructions(panel).ToList();
            int gate = body.FindIndex(i => i.Calls(rows.GetMethod("DeferRows", Static)));
            check(gate > 0 && body[gate - 2].Calls(AccessTools.DeclaredMethod(gui.Assembly.GetType("Player"), "GetAvailableRecipes")) &&
                body[gate + 1].opcode == OpCodes.Brtrue && body[gate + 1].operand is Label end &&
                body.Last().opcode == OpCodes.Ret && body.Last().labels.Contains(end) &&
                body[gate + 5].Calls(AccessTools.DeclaredMethod(gui, "UpdateRecipeList")),
                "the branch keeps native recipe discovery and bypasses only row population and native selection");

            object inventory = FormatterServices.GetUninitializedObject(gui);
            var viewField = plugin.GetField("_povCharacterView", Static)!;
            var pending = plugin.GetField("_pendingCraftingRefresh", Static)!;
            var view = FormatterServices.GetUninitializedObject(viewField.FieldType);
            viewField.SetValue(null, view);
            Call("Request", inventory);
            object?[] outer = { inventory, null }, nested = { inventory, null };
            Call("Prefix", outer);
            Call("Prefix", nested);
            check(!(bool)Call("DeferRows", inventory)!, "a nested regular panel refresh stays eager");
            Call("Finalizer", nested[1]);
            check((bool)Call("DeferRows", inventory)! && ReferenceEquals(pending.GetValue(null), view) &&
                (bool)plugin.GetMethod("SkippedHiddenCraftingRows", Static)!.Invoke(null, new[] { inventory })!,
                "the requested outer refresh preserves the exact pending page and skips its hidden redesign");
            Call("Finalizer", outer[1]);
            check(!(bool)Call("DeferRows", inventory)! &&
                !(bool)plugin.GetMethod("SkippedHiddenCraftingRows", Static)!.Invoke(null, new[] { inventory })!,
                "returning to Crafting uses the full native path and redraws the visible panel");
            var changed = PatchProcessor.GetOriginalInstructions(panel);
            changed.InsertRange(0, new[] { new CodeInstruction(OpCodes.Ldc_I4_0), new CodeInstruction(OpCodes.Pop) });
            var labels = new DynamicMethod("PovRows", typeof(void), Type.EmptyTypes).GetILGenerator();
            check(((IEnumerable<CodeInstruction>)Call("Transpiler", changed, labels)!).SequenceEqual(changed),
                "an unrecognized native panel body is returned intact");
            viewField.SetValue(null, null);
            pending.SetValue(null, null);
        }
        finally { Call("Clear"); mod.UnpatchSelf(); external.UnpatchSelf(); anvil.UnpatchSelf(); chestCrafting.UnpatchSelf(); }
    }

    private static void CheckCraftFrom(Assembly mod, Type gui, Assembly craftFrom, Action<bool, string> check)
    {
        var permit = mod.GetType("InventorySlots.CraftingRecipeRowReuseHooks", true)!.GetMethod("Permit", Static)!;
        bool Permit() => (bool)permit.Invoke(null, null)!;
        var scope = craftFrom.GetType("CraftFrom.CraftingDisplay+PanelScope", true)!;
        var entry = craftFrom.GetType("CraftFrom.CraftingDisplay+UpgradeListEntry", true)!;
        var list = AccessTools.DeclaredMethod(gui, "UpdateRecipeList");
        var h = new Harmony("sighsorry.CraftFrom");
        var extra = new Harmony("smoke.foreign-row-hook");
        try
        {
            h.CreateClassProcessor(scope).Patch();
            check(!Permit(), "CraftFrom list scope with missing row hook falls back");
            h.CreateClassProcessor(entry).Patch();
            check(Permit(), "installed CraftFrom row and list scope work together");
            h.UnpatchSelf();
            h.CreateClassProcessor(entry).Patch();
            check(!Permit(), "CraftFrom row hook with missing list scope falls back");
            h.CreateClassProcessor(scope).Patch();
            check(Permit(), "CraftFrom row and list hooks work in reverse registration order");
            foreach (var type in new[] { scope, entry })
            {
                var prefix = type.GetMethod("Prefix", Static)!;
                extra.Patch(prefix, transpiler: new HarmonyMethod(typeof(ChecksRunner), nameof(NoOp)));
                check(Permit(), $"unchanged CraftFrom {type.Name} prefix matches its installed original");
                extra.Patch(prefix, transpiler: new HarmonyMethod(typeof(ChecksRunner), nameof(ChangedBody)));
                check(!Permit(), $"modified CraftFrom {type.Name} prefix falls back");
                extra.UnpatchSelf();
                check(Permit(), $"restored CraftFrom {type.Name} prefix is accepted");
            }
            foreach (string name in new[] { "Finalizer", "Prefix" })
            {
                var method = scope.GetMethod(name, Static)!;
                h.Unpatch(list, method);
                check(!Permit(), "incomplete CraftFrom list scope falls back without " + name);
                var patch = new HarmonyMethod(method);
                if (name == "Prefix") h.Patch(list, prefix: patch);
                else h.Patch(list, finalizer: patch);
                check(Permit(), "complete scope accepted after restoring " + name);
            }
            var observer = new HarmonyMethod(typeof(ChecksRunner), nameof(Observer));
            var preview = craftFrom.GetType("CraftFrom.RecipePlanner", true)!.GetMethod("Preview", Static)!;
            extra.Patch(preview, prefix: observer);
            check(!Permit(), "modified CraftFrom row helper falls back");
            extra.UnpatchSelf();
            check(Permit(), "restored CraftFrom row helper accepted");
            var row = AccessTools.DeclaredMethod(gui, "AddRecipeToList");
            h.Patch(row, postfix: observer);
            check(!Permit(), "unknown decorator with the CraftFrom owner still falls back");
            h.Unpatch(row, observer.method);
            check(Permit(), "removing only the unknown decorator restores reuse");
        }
        finally { extra.UnpatchSelf(); h.UnpatchSelf(); }
    }

    private static void CheckWarfare(Assembly mod, Type gui, Assembly warfare, Action<bool, string> check)
    {
        var gate = mod.GetType("InventorySlots.CraftingRecipeRowReuseHooks", true)!.GetMethod("Permit", Static)!;
        bool Permit() => (bool)gate.Invoke(null, null)!;
        var own = new Harmony("sighsorry.InventorySlots");
        var external = new Harmony("sighsorry.WarfareTweaks");
        var changes = new Harmony("smoke.warfare-contract");
        var list = warfare.GetType(WarfareList, true)!;
        var row = warfare.GetType(WarfareRow);
        var predicate = warfare.GetType("WarfareTweaks.WarfareThrowableCompat", true)!;
        void InstallOwn()
        {
            own.CreateClassProcessor(mod.GetType("InventorySlots.InventoryGuiRecipeRowReuseListPatch", true)!).Patch();
            own.CreateClassProcessor(mod.GetType("InventorySlots.InventoryGuiRecipeRowReuseAddPatch", true)!).Patch();
        }
        try
        {
            InstallOwn();
            external.CreateClassProcessor(list).Patch();
            check(Permit(), "reviewed WarfareTweaks list hook permits reuse");
            var prepare = predicate.GetMethod("PrepareUpgradeRecipeList", Static)!;
            changes.Patch(prepare, prefix: new HarmonyMethod(typeof(ChecksRunner), nameof(Observer)));
            check(!Permit(), "unreviewed wrapper on WarfareTweaks list preparation disables reuse");
            changes.UnpatchSelf();
            check(Permit(), "restoring list preparation permits reuse");
            if (row == null) return;
            external.CreateClassProcessor(row).Patch();
            check(Permit(), "installed WarfareTweaks list and row hooks permit reuse");
            own.UnpatchSelf();
            external.UnpatchSelf();
            external.CreateClassProcessor(row).Patch();
            external.CreateClassProcessor(list).Patch();
            InstallOwn();
            check(Permit(), "WarfareTweaks installed before InventorySlots permits reuse");

            var prefix = row.GetMethod("Prefix", Static)!;
            bool Allows(object? item) => (bool)prefix.Invoke(null, new[] { item })!;
            check(Allows(null), "ordinary craft recipe passes the WarfareTweaks row filter");
            var axe = FormatterServices.GetUninitializedObject(prefix.GetParameters()[0].ParameterType);
            var stack = axe.GetType().GetField("m_stack")!;
            var sharedField = axe.GetType().GetField("m_shared")!;
            var shared = FormatterServices.GetUninitializedObject(sharedField.FieldType);
            sharedField.SetValue(axe, shared);
            shared.GetType().GetField("m_name")!.SetValue(shared, "$item_throw_axe_iron");
            stack.SetValue(axe, 2);
            check(Allows(axe), "a stack of ordinary items passes the row filter");
            var attackField = shared.GetType().GetField("m_attack")!;
            var attack = FormatterServices.GetUninitializedObject(attackField.FieldType);
            var attackType = attack.GetType().GetField("m_attackType")!;
            attackType.SetValue(attack, Enum.Parse(attackType.FieldType, "Projectile"));
            attackField.SetValue(shared, attack);
            shared.GetType().GetField("m_skillType")!.SetValue(shared, predicate.GetField("ThrowingSkillType", Static)!.GetValue(null));
            check(!Allows(axe), "a stacked Warfare throwing axe skips its upgrade row");
            // Mono resolves the finalizer's cleanup call when compiling the replacement.
            mono_add_internal_call("UnityEngine.Object::Destroy_Injected", Marshal.GetFunctionPointerForDelegate(Destroy));
            AccessTools.DeclaredMethod(gui, "AddRecipeToList").Invoke(FormatterServices.GetUninitializedObject(gui),
                new object?[] { null, null, axe, true });
            var reuse = mod.GetType("InventorySlots.CraftingRecipeRowReuse", true)!;
            check(reuse.GetField("_add", Static)!.GetValue(null) == null && destroyed == 0,
                "skipped native row leaves no active reuse scope and destroys no row");
            stack.SetValue(axe, 1);
            check(Allows(axe), "a single throwing axe passes the upgrade row filter");

            foreach (string name in new[] { "IsLegacyStack", "IsWarfareThrowableWeapon" })
            {
                var helper = predicate.GetMethod(name, Static)!;
                changes.Patch(helper, transpiler: new HarmonyMethod(typeof(ChecksRunner), nameof(ChangedBody)));
                check(!Permit(), "changed WarfareTweaks " + name + " disables reuse");
                changes.UnpatchSelf();
                check(Permit(), "restoring " + name + " re-enables reuse");
            }
        }
        finally { changes.UnpatchSelf(); external.UnpatchSelf(); own.UnpatchSelf(); }
    }

    private static void CheckHooks(Assembly mod, Type gui, Assembly[] assemblies, Action<bool, string> check)
    {
        Type gate = mod.GetType("InventorySlots.CraftingRecipeRowReuseHooks", true)!;
        var permit = gate.GetMethod("Permit", Static)!;
        bool Permit() => (bool)permit.Invoke(null, null)!;
        var known = new Dictionary<string, string[]> {
            ["treextr.pathofvalheiman"] = new[] { "PassiveTree.Loot.ItemAscension+UpgradeRow", "PassiveTree.Loot.ItemAscension+UpgradeList", "PassiveTree.Loot.ItemAscension+UpgradeListClean", "PassiveTree.CraftSalvage+Gui_List", "PassiveTree.CraftSmith+Gui_List", "PassiveTree.UI.CraftCategories+Gui_List" },
            ["sighsorry.VeiledRecipes"] = new[] { "VeiledRecipes.InventoryGuiAddRecipeToListPatch", "VeiledRecipes.InventoryGuiUpdateRecipeListPatch" },
            ["server_devcommands"] = new[] { "ServerDevcommands.LimitRecipesToStationPatch" },
            ["sighsorry.WarfareTweaks"] = assemblies.Any(a => a.GetType(WarfareRow) != null)
                ? new[] { WarfareList, WarfareRow } : new[] { WarfareList }
        };
        var installed = new List<Harmony>();
        var own = new Harmony("sighsorry.InventorySlots");
        void InstallOwn()
        {
            own.CreateClassProcessor(mod.GetType("InventorySlots.InventoryGuiRecipeRowReuseListPatch", true)!).Patch();
            own.CreateClassProcessor(mod.GetType("InventorySlots.InventoryGuiRecipeRowReuseAddPatch", true)!).Patch();
        }
        var extra = new Harmony("smoke.unknown-row-decorator");
        var observer = new HarmonyMethod(typeof(ChecksRunner), nameof(Observer));
        var reported = (HashSet<string>)mod.GetType("InventorySlots.CraftingRecipeRowReuse", true)!
            .GetField("Reported", Static)!.GetValue(null)!;
        try
        {
            InstallOwn();
            check(Permit(), "no optional mods: native reuse allowed");
            foreach (var group in known)
            {
                var h = new Harmony(group.Key); installed.Add(h);
                foreach (string name in group.Value)
                {
                    Type type = assemblies.Select(a => a.GetType(name)).First(t => t != null)!;
                    h.CreateClassProcessor(type).Patch();
                }
                check(Permit(), "actual audited hooks accepted: " + group.Key);
            }
            check(!reported.Any(s => s.Contains("RefNow") || s.Contains("UpgradeRow::Prefix")),
                "reviewed PoV versions need no reference or row warning");
            own.UnpatchSelf(); InstallOwn();
            check(Permit(), "own replacements compile before and after optional hook registration");
            CheckEffectiveHooks(mod, gui, assemblies, installed[0], own, InstallOwn, Permit, check);
            var craftFrom = assemblies.FirstOrDefault(a => a.GetType("CraftFrom.CraftingDisplay+PanelScope") != null);
            if (craftFrom != null) CheckCraftFrom(mod, gui, craftFrom, check);
            var ascension = assemblies.Select(a => a.GetType("PassiveTree.Loot.ItemAscension")).First(t => t != null)!;
            if (ascension.GetMethod("RefNow", Static) is MethodInfo refNow)
            {
                int beforeChange = reported.Count;
                extra.Patch(refNow, transpiler: new HarmonyMethod(typeof(ChecksRunner), nameof(NoOp)));
                check(Permit() && reported.Count == beforeChange, "body-preserving PoV reference selection remains quiet");
                extra.Patch(refNow, transpiler: new HarmonyMethod(typeof(ChecksRunner), nameof(ChangeReferenceKind)));
                check(Permit() && Permit() && reported.Count == beforeChange + 1,
                    "changed item calculation warns once without disabling reuse");
                extra.UnpatchSelf();
                check(Permit(), "reference calculation removal restores the original contract");
                extra.Patch(refNow, transpiler: new HarmonyMethod(typeof(ChecksRunner), nameof(ChangeReferenceKind)));
                check(Permit() && reported.Count == beforeChange + 1, "repeated calculation change does not warn twice");
                extra.Patch(refNow, transpiler: new HarmonyMethod(typeof(ChecksRunner), nameof(ChangedBody)));
                check(!Permit() && !Permit() && reported.Count == beforeChange + 2 &&
                    reported.Any(s => s.EndsWith("ItemAscension::RefNow")),
                    "unrecognized calls block reuse with only the root cause warning");
                extra.UnpatchSelf();
                check(Permit(), "restoring PoV reference selection restores reuse");
                extra.Patch(refNow, prefix: observer);
                check(!Permit(), "an unknown reference selection wrapper is not a calculation");
                extra.UnpatchSelf();
                check(Permit(), "removing the unknown wrapper restores eligibility");

                // Simulate a newly released calculation by evicting only its known fingerprints.
                const string key = "PassiveTree.Loot.ItemAscension::RefNow";
                var originals = (Dictionary<string, string>)gate.GetField("Shapes", Static)!.GetValue(null)!;
                var alternatives = (Dictionary<string, string[]>)gate.GetField("AlternateShapes", Static)!.GetValue(null)!;
                var cache = (System.Collections.IDictionary)gate.GetField("Contracts", Static)!.GetValue(null)!;
                string originalShape = originals[key];
                string[] alternateShapes = alternatives[key];
                try
                {
                    originals[key] = "unknown";
                    alternatives.Remove(key);
                    cache.Remove(refNow);
                    reported.Clear();
                    check(Permit() && Permit() && reported.Count == 1 && reported.Single().Contains("RefNow"),
                        "an unfamiliar original with item-only calls warns once and stays eligible");
                }
                finally
                {
                    originals[key] = originalShape;
                    alternatives[key] = alternateShapes;
                    cache.Remove(refNow);
                }
            }
            var original = AccessTools.Method(gui, "UpdateRecipeList");
            extra.Patch(original, postfix: observer);
            check(!Permit(), "late unknown list decorator disables reuse");
            extra.UnpatchSelf();
            check(Permit(), "removing unknown decorator permits reuse again");
            var helper = assemblies.Select(a=>a.GetType("VeiledRecipes.InventoryGuiAddRecipeToListPatch")).First(t=>t!=null)!.GetMethod("MaskRecipeListElement", Static)!;
            extra.Patch(helper, prefix: observer);
            check(!Permit(), "patch on a known helper disables reuse");
            extra.UnpatchSelf();
            check(Permit(), "helper unpatch recovers without touching gameplay patches");
            // The same known type/body under a different patch kind is not trusted.
            var knownPrefix = assemblies.Select(a=>a.GetType("PassiveTree.CraftSmith+Gui_List")).First(t=>t!=null)!.GetMethod("Prefix", Static)!;
            var hPov = installed[0];
            hPov.Patch(original, postfix: new HarmonyMethod(knownPrefix));
            check(!Permit(), "known method registered as wrong patch kind is rejected");
            hPov.Unpatch(original, HarmonyPatchType.Postfix, hPov.Id);
            check(Permit(), "correct known hook arrangement recovers");
            var shapes = (Dictionary<string,string>)gate.GetField("Shapes", Static)!.GetValue(null)!;
            var shape = mod.GetType("InventorySlots.InventorySlotsPlugin", true)!.GetMethod("PathOfValheimanOverlayShape", Static)!;
            var code = PatchProcessor.GetOriginalInstructions(helper).ToList();
            string Shape(List<CodeInstruction> il) => (string)shape.Invoke(null, new object[] { helper, il })!;
            string before = Shape(code);
            code.Insert(0, new CodeInstruction(OpCodes.Nop));
            check(Shape(code) == before, "nonsemantic NOP does not change reviewed shape");
            code.First(i=>i.opcode == OpCodes.Ldc_I4_1).opcode = OpCodes.Ldc_I4_0;
            check(Shape(code) != before, "changed known UI body is distinguished");
            // Cached contract starts from the actual body, never version/MVID.
            check(shapes[helper.DeclaringType!.FullName + "::" + helper.Name] == before, "installed helper matches checked original contract");
        }
        finally { extra.UnpatchSelf(); foreach (var h in installed) h.UnpatchSelf(); own.UnpatchSelf(); }
    }

    private static int inspections;
    private static IEnumerable<CodeInstruction> NoOp(IEnumerable<CodeInstruction> instructions)
    { inspections++; return instructions; }
    private static IEnumerable<CodeInstruction> ChangedBody(IEnumerable<CodeInstruction> instructions)
    {
        var result = instructions.Select(c => new CodeInstruction(c)).ToList();
        result.Insert(0, new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(ChecksRunner), nameof(Observer))));
        return result;
    }
    private static IEnumerable<CodeInstruction> ChangeReferenceKind(IEnumerable<CodeInstruction> instructions)
    {
        var result = instructions.Select(c => new CodeInstruction(c)).ToList();
        result.First(c => c.opcode == OpCodes.Ldstr && Equals(c.operand, "shield")).operand = "other-shield";
        return result;
    }
    private static IEnumerable<CodeInstruction> ChangedCleanup(IEnumerable<CodeInstruction> instructions)
    {
        // Keep the stack balanced and the method executable, but remove destruction.
        // Lookup compatibility must not legitimize this lifecycle change.
        return instructions.Select(c => {
            var copy = new CodeInstruction(c);
            if (c.operand is MethodInfo m && m.DeclaringType?.FullName == "UnityEngine.Object" && m.Name == "Destroy")
            { copy.opcode = OpCodes.Pop; copy.operand = null; }
            return copy;
        }).ToList();
    }

    private static void CheckEffectiveHooks(Assembly mod, Type gui, Assembly[] assemblies, Harmony pov,
        Harmony own, Action installOwn, Func<bool> permit, Action<bool, string> check)
    {
        Type Find(string name) => assemblies.Select(a => a.GetType(name)).First(t => t != null)!;
        var cleanup = Find("PassiveTree.Loot.ItemAscension+UpgradeListClean").GetMethod("Postfix", Static)!;
        var categories = Find("PassiveTree.UI.CraftCategories+Gui_List");
        var build = Find("PassiveTree.UI.CraftCategories").GetMethod("Build", Static)!;
        var original = AccessTools.Method(gui, "UpdateRecipeList");
        var changes = new Harmony("smoke.contract-transform");
        var lookupPatches = new Harmony("sighsorry.InteropFixes");
        var observer = new HarmonyMethod(typeof(ChecksRunner), nameof(Observer));
        try
        {
            changes.Patch(cleanup, transpiler: new HarmonyMethod(typeof(ChecksRunner), nameof(NoOp)));
            check(permit(), "body-preserving transpiler from unlisted owner is accepted on reviewed helper");
            int cached = inspections;
            check(Enumerable.Range(0, 20).All(_ => permit()), "unchanged contract remains valid over repeated rebuilds");
            check(inspections == cached, "unchanged patch set does not rerun IL inspection/transpilers");
            changes.UnpatchSelf();
            check(permit(), "transpiler removal invalidates caller cache");

            pov.Unpatch(original, categories.GetMethod("Postfix", Static)!);
            changes.Patch(build, prefix: observer);
            check(permit(), "unregistered hook's unrelated helper no longer disables reuse");
            pov.CreateClassProcessor(categories).Patch();
            check(!permit(), "registering hook rechecks its affected helper");
            changes.UnpatchSelf();
            check(permit(), "registered helper recovers after wrapper removal");

            var clear = Find("PassiveTree.UI.CraftCategories").GetMethod("Clear", Static)!;
            changes.Patch(clear, transpiler: new HarmonyMethod(typeof(ChecksRunner), nameof(ChangedCleanup)));
            check(!permit(), "changes to category row destruction still block reuse");
            changes.UnpatchSelf();
            check(permit(), "category cleanup restoration permits reuse");

            Type? interop = assemblies.Select(a => a.GetType("InteropFixes.Modules.PathOfValheimanLookup.OptionalLookupPatch")).FirstOrDefault(t => t != null);
            if (interop == null) return;
            var transpiler = new HarmonyMethod(interop.GetMethod("Transpiler", Static)!) { priority = Priority.Last };
            lookupPatches.Patch(cleanup, transpiler: transpiler);
            check((bool)interop.GetMethod("WasAccepted", Static)!.Invoke(null, new object[] { cleanup })!, "actual InteropFixes lookup patch accepts PoV cleanup");
            var calls = PatchProcessor.GetCurrentInstructions(cleanup).Where(c => c.operand is MethodInfo m &&
                m.DeclaringType?.FullName == "InteropFixes.Modules.PathOfValheimanLookup.OptionalTypeLookup").ToArray();
            check(calls.Length == 2, "actual effective cleanup contains both InteropFixes lookup substitutions");
            check(permit(), "InteropFixes lookup substitutions preserve recipe row reuse");
            own.UnpatchSelf(); installOwn();
            check(permit(), "reuse installed after InteropFixes is accepted");
            lookupPatches.UnpatchSelf();
            check(permit(), "InteropFixes removal recovers original cleanup contract");
            lookupPatches.Patch(cleanup, transpiler: transpiler);
            check(permit(), "InteropFixes installed after reuse is accepted");

            changes.Patch(cleanup, prefix: new HarmonyMethod(typeof(ChecksRunner), nameof(Skip)));
            check(!permit(), "execution wrapper rejected even when lookup-normalized body matches");
            changes.UnpatchSelf();
            check(permit(), "wrapper removal restores reuse alongside InteropFixes");
            changes.Patch(cleanup, transpiler: new HarmonyMethod(typeof(ChecksRunner), nameof(ChangedCleanup)) { priority = Priority.Last, after = new[] { lookupPatches.Id } });
            check(!permit(), "changed row destruction rejected alongside valid lookup substitutions");
            changes.UnpatchSelf();
            check(permit(), "restoring cleanup restores reuse");
            var resolver = Find("InteropFixes.Modules.PathOfValheimanLookup.OptionalTypeLookup").GetMethod("Resolve", Static)!;
            changes.Patch(resolver, prefix: observer);
            check(!permit(), "late lookup-helper wrapper rejected without caller patch changes");
            changes.UnpatchSelf();
            check(permit(), "lookup-helper unpatch restores cached caller eligibility");
            var fieldLookup = Find("InteropFixes.Modules.PathOfValheimanLookup.OptionalTypeLookup").GetMethod("FieldIfPresent", Static)!;
            changes.Patch(fieldLookup, transpiler: new HarmonyMethod(typeof(ChecksRunner), nameof(ChangedBody)));
            check(!permit(), "changed lookup helper body is rejected without caller patch changes");
            changes.UnpatchSelf();
            check(permit(), "lookup helper body restoration permits reuse");
            // InventorySlots' reviewed category suppression is the one accepted wrapper.
            var on = Find("PassiveTree.UI.CraftCategories").GetMethod("get_On", Static)!;
            changes.Patch(on, postfix: new HarmonyMethod(mod.GetType("InventorySlots.InventorySlotsPlugin", true)!.GetMethod("SuppressPathOfValheimanCraftCategories", Static)!));
            check(permit(), "exact existing InventorySlots category suppression remains supported");
        }
        finally { changes.UnpatchSelf(); lookupPatches.UnpatchSelf(); }
    }
}
