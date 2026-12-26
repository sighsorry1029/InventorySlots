using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace InventorySlots;

// A UI-only optimization must not change the lifetime expected by an unreviewed
// row decorator. Check both row and list hooks, including late registrations.
internal static class CraftingRecipeRowReuseHooks
{
    private static readonly MethodInfo RowMethod = AccessTools.Method(typeof(InventoryGui), "AddRecipeToList",
        new[] { typeof(Player), typeof(Recipe), typeof(ItemDrop.ItemData), typeof(bool) });
    private static readonly MethodInfo ListMethod = AccessTools.Method(typeof(InventoryGui), "UpdateRecipeList", new[] { typeof(List<Recipe>) });
    // Loaded assemblies are immutable for this process. Cache original contracts
    // and resolved helpers; re-inspect transformed IL only when patch metadata
    // changes, at the next rebuild boundary (never once per row or frame).
    private static readonly Dictionary<MethodInfo, Contract> Contracts = new();
    private static readonly MethodInfo TypeLookup = AccessTools.Method(typeof(AccessTools), nameof(AccessTools.TypeByName), new[] { typeof(string) });
    private static readonly MethodInfo FieldLookup = AccessTools.Method(typeof(AccessTools), nameof(AccessTools.Field), new[] { typeof(Type), typeof(string) });
    private static readonly MethodInfo CategorySuppression = AccessTools.Method(typeof(InventorySlotsPlugin), "SuppressPathOfValheimanCraftCategories");
    private const string LookupType = "InteropFixes.Modules.PathOfValheimanLookup.OptionalTypeLookup";
    private const string UpgradeCleanup = "PassiveTree.Loot.ItemAscension+UpgradeListClean::Postfix";
    private const string CraftFromScope = "CraftFrom.CraftingDisplay+PanelScope";
    private const string CraftFromPanelPrefix = CraftFromScope + "::Prefix";
    private const string PovUpgradeRecipe = "PassiveTree.Loot.ItemAscension::UpgradeRecipe";
    private const string PovRefNow = "PassiveTree.Loot.ItemAscension::RefNow";
    private const string CategoryBuild = "PassiveTree.UI.CraftCategories::Build";
    private const string CategoryClear = "PassiveTree.UI.CraftCategories::Clear";
    private const string DirectRefUpgradeShape = "F57334CC4D4A80B59AB80C7C6F44C8151EDB659F40207B0F239EEF831AA50886";
    private const string CraftFromRow = "CraftFrom.CraftingDisplay+UpgradeListEntry";
    private const string WarfareRowPrefix = "WarfareTweaks.InventoryGuiListWarfareThrowableStackPatch::Prefix";
    private const string WarfareListPrefix = "WarfareTweaks.InventoryGuiUpdateRecipeListWarfareThrowableUpgradePatch::Prefix";
    private const string WarfareStackCheck = "WarfareTweaks.WarfareThrowableCompat::IsLegacyStack";
    private const string WarfareWeaponCheck = "WarfareTweaks.WarfareThrowableCompat::IsWarfareThrowableWeapon";
    private const string WarfarePrepareList = "WarfareTweaks.WarfareThrowableCompat::PrepareUpgradeRecipeList";
    [Flags]
    private enum CraftFromHooks { None = 0, Enter = 1, Exit = 2, Row = 4, Complete = Enter | Exit | Row }
    private static int _generation;

    private sealed class Contract
    {
        internal string? ReviewedShape;
        internal bool Inspected, BodyValid, Valid;
        internal int Generation;
        internal Patches? Patches;
        internal readonly List<MethodInfo> Lookups = new();
        internal MethodInfo[]? Helpers;
    }

    // Values identify related method bodies, never a whole DLL/MVID/version.
    // PoV 6.0.8 and 6.0.15, VeiledRecipes 1.1.7, Server devcommands 1.116, WarfareTweaks 1.0.5–1.0.7.
    // A changed contract disables reuse only; every original hook still runs.
    private static readonly Dictionary<string, string> Shapes = new()
    {
        [CraftFromPanelPrefix] = "2E50C0870D05C9E4ADD4BFA3E1A2DA8462E1D03BE1CADD64A1E86A67F377ECFF",
        [CraftFromScope + "::Finalizer"] = "5267AF224A80555CD7FCFA54ABDE42E9BFDE1D6C593803E931144D79CCA767C0",
        [CraftFromRow + "::Prefix"] = "442420D295466C6275C83741DE35A760D9E08EF611639BE3CD994F79BAE2AD39",
        ["CraftFrom.RecipePlanner::Preview"] = "689B4CF58539581DDB826BEE9A19C6DA3F281F4502E2DBAAA760F5CDDE8DC2F8",
        ["PassiveTree.Loot.ItemAscension+UpgradeRow::Prefix"] = "2C4A279B1CC809A5953B0DFCF17DB37B06FF735077EF4E26FBB2A9273526EEDC",
        ["PassiveTree.Loot.ItemAscension+UpgradeList::Prefix"] = "8EC5BE07679D642057DA1A22E9728BF17147D96F84FC0B6D4AAA827F8B4AFE81",
        ["PassiveTree.Loot.ItemAscension+UpgradeListClean::Postfix"] = "FDB6524736213A1AFFC8CBE1FA4C799A41FB9C2E5AB55F1D9DBBD205802733D3",
        ["PassiveTree.Loot.ItemAscension::Pairs"] = "8E3F1FE513B0E59D4587D84339CEC40EF4C384358EE3D2A6EC059E3ACF94EE03",
        [PovUpgradeRecipe] = "9CA6E4C60F0F76E4D406110C28FD61F45DEBC74A58DBBB6911A66010A1E4669C",
        [PovRefNow] = "2DFA162C3E2916F8A7FCB100139AFD38A9D1DD1EF4FD083EDCAC3E953E65BF3B",
        ["PassiveTree.Loot.ItemAscension::IsUpgradeClone"] = "1C69B4CC3D3D7FE3E09C6C4C7F299D5AB93B4E59EE3D640587F081BF1872B614",
        ["PassiveTree.CraftSalvage+Gui_List::Prefix"] = "6181C0C9A2E01EC4C99B682DBBFB881551602862DCEB4A0FAE08684E651BB12A",
        ["PassiveTree.CraftSmith+Gui_List::Prefix"] = "EA0B3615D62627CD87153C19C0B8CBFC5C8DEF06609C4F188D3CC50CAD2AECEF",
        ["PassiveTree.UI.CraftCategories+Gui_List::Postfix"] = "EC22930939F26177A3DD9E66A4FF8BEDA347FE6091D47D5413F17D1CCCC49DF4",
        ["PassiveTree.UI.CraftCategories::get_On"] = "E6866F671ACABB5B37A519204046F29EEC34172EE216F47A3D0AFB69B22792FE",
        ["PassiveTree.UI.CraftCategories::Active"] = "BAB17650344E2BF6284C65C09CD462DDA0D2B707D0B0044B68517E72406F987D",
        [CategoryBuild] = "3F4C08469D74015F55B7EC591B638D8072312ED2D41F2D7283F716F1EC377D63",
        [CategoryClear] = "6F6AC2A15C4DF6C2B79B13BDB3EBFF1893AAAC73A1EF437875568D702C44B5FC",
        ["VeiledRecipes.InventoryGuiAddRecipeToListPatch::Prefix"] = "EA4CAA097102A36FAE93B606287266A5791E127AC1D78D5A42887370D04EE036",
        ["VeiledRecipes.InventoryGuiAddRecipeToListPatch::Postfix"] = "2C7ABE30C1F3FEEF4952096585C79F70B3C417441C93DD19F9C96DBB56609566",
        ["VeiledRecipes.InventoryGuiAddRecipeToListPatch::FindRecipeElement"] = "CBED9A5268381D7EF3F35612667C5593B7DBABA1B0F6B0F50ECE0203E1AC81B6",
        ["VeiledRecipes.InventoryGuiAddRecipeToListPatch::MaskRecipeListElement"] = "ECCF4FF73802DF4D6D3AF5488BA9396AF4E68BE21A152166689D7FE4B9A41784",
        ["VeiledRecipes.InventoryGuiUpdateRecipeListPatch::Postfix"] = "CD004CB1122B11E34158662623F254566F86BC26DCBA425D65ABEFCF3184C3B7",
        ["VeiledRecipes.VeiledRecipeAaaCraftingCompat::MaskRecipeList"] = "F2DA6CC8679A29BDE2F641278CA654F62366E568D8AB2D26409A72104A7FE80F",
        ["ServerDevcommands.LimitRecipesToStationPatch::Prefix"] = "1A90DFFAAD237BA347C22DBC570574519BA5707DAA020780CEF1111613628DBF",
        [WarfareListPrefix] = "E20D4FDF0A86AA71530BE8D0EAD3AA47AA2DE2448F039ECCE378C09FDE216B2C",
        [WarfarePrepareList] = "B5E1FDA3E05CD71C9E77A40D6BFE92B105EB34BAE6DA41533A90B8F15348B80F",
        [WarfareRowPrefix] = "08EEC2236DA1694208EC161FD569FD8E52B7C374C6ED8C4E29150AAC06FC1684",
        [WarfareStackCheck] = "288F63AE9AD10EC5E24B28BD3E61545DAE79CD386940AB12694CFD5007C29B3B",
        [WarfareWeaponCheck] = "10258BC5C4C1D27056D2064082A5D39CFA4F298E1C6DFAAABC90A5F180788D4A",
        [LookupType + "::Resolve"] = "B6AFFC4A9121D702C9F7D5DAFDB878926089C9537D90AE6E1D3DC34ED2C14F44",
        [LookupType + "::FieldIfPresent"] = "1949444283131D1FBFF0521C54833EBA4FE6AB327117629C71A7A16DD1D8DCEC"
    };

    // CraftFrom 1.0.0 Release optimizes the Debug prefixes' locals and branches.
    // Both preserve the panel scope and only adjust canCraft in the row prefix.
    private static readonly Dictionary<string, string[]> AlternateShapes = new()
    {
        [CraftFromPanelPrefix] = new[]
        {
            "5CA7A01F8A180E0D8137AB982802545493E36E5B7E1365F44B7A4BDA2F95B07A", // Earlier panel
            "1B18CBF944A9DAAD38C153F17B0F570223469A77D439A4496275999562F4D47F"  // Release
        },
        [CraftFromRow + "::Prefix"] = new[] { "FB81490335C4C09CD07F5BF149B4EDFD97C05796B3950361ACE4C307ADFA6E58" },
        [PovUpgradeRecipe] = new[] { DirectRefUpgradeShape },
        // Known reference calculations are quiet. Other item-only changes can still pass below.
        [PovRefNow] = new[]
        {
            "668209120418CF3E3AEEC8944CB7A4D2B5AC2C33631A93D51B93AE39424D3ACB", // Exclude spirit damage
            "FF4B750762D5B4D8437B2F4855882C45DA15A31A0CD67558485108C1A9B70599"  // Include armour defence kind
        },
        // PoV 7.5.3 caches the optional SeneaLUI field. It still removes the pair
        // when it destroys its row. Only rows released from the native list can be reused.
        [UpgradeCleanup] = new[] { "E3C021D210174322748E5DCD4B849ACB6D38C859DB8796D6F1E5F04BA8BE6453" },
        // The category UI owns its clones and toggles visibility on native recipe rows.
        ["PassiveTree.UI.CraftCategories+Gui_List::Postfix"] = new[] { "41B29A8DABCC1B5FB5A0AC314DD3D1920A778EEA552C85BBDDCA2A0E596FF2FA" },
        // Listeners and destruction still target PoV's clones, not native rows.
        [CategoryBuild] = new[]
        {
            "D23C6B1D88B997A288382BAAA54DD04CB8B59AE4C09B9F02D011BCD6E2546FEA", // Original order
            "0F41F47BE434651E41F1E0B4D5F8CE7B13EF77FFD33962AD810DDA64B89A7867", // Displayed order
            "68C212D49132FE8F3C6C3626C0324462132D32E4D6EFC72CF393282B1623E617"  // RowText.Fit
        },
        [CategoryClear] = new[] { "3B2380865CEB2662C8D748FFEF73A9D1E95D06F49BF8463C03CC991FABCA1019" },
        // InteropFixes resolves the optional SeneaLUI type by full name and only
        // looks up Entries if that type exists. Neither helper touches recipe rows.
        [LookupType + "::Resolve"] = new[] { "56AC9A1F72B08F929AFAD1784F1FEE93586D09420B8112F512EAEBC761051F6F" },
        [LookupType + "::FieldIfPresent"] = new[] { "567C3DF3FA0543614FE3C1D0654300418331AFE3D6327931C3A26A63E5EDAD42" }
    };

    // Follow the registered hook's reviewed row/pairing dependencies, not every
    // optional integration in the same assembly. Foreign replacement tabs remain
    // outside the native reuse path. This is not a general IL side-effect analyzer.
    private static readonly Dictionary<string, string[]> Dependencies = new()
    {
        [CraftFromRow + "::Prefix"] = new[] { "CraftFrom.RecipePlanner::Preview" },
        [WarfareListPrefix] = new[] { WarfarePrepareList },
        [WarfareRowPrefix] = new[] { WarfareStackCheck },
        [WarfareStackCheck] = new[] { WarfareWeaponCheck },
        ["PassiveTree.Loot.ItemAscension+UpgradeRow::Prefix"] = new[] { "PassiveTree.Loot.ItemAscension::Pairs" },
        ["PassiveTree.Loot.ItemAscension+UpgradeList::Prefix"] = new[] { PovUpgradeRecipe },
        [UpgradeCleanup] = new[] { "PassiveTree.Loot.ItemAscension::Pairs" },
        ["PassiveTree.Loot.ItemAscension::Pairs"] = new[] { PovUpgradeRecipe, "PassiveTree.Loot.ItemAscension::IsUpgradeClone" },
        [PovUpgradeRecipe] = new[] { PovRefNow },
        ["PassiveTree.UI.CraftCategories+Gui_List::Postfix"] = new[] { CategoryBuild, CategoryClear },
        [CategoryBuild] = new[] { "PassiveTree.UI.CraftCategories::Active", CategoryClear },
        ["PassiveTree.UI.CraftCategories::Active"] = new[] { "PassiveTree.UI.CraftCategories::get_On" },
        ["VeiledRecipes.InventoryGuiAddRecipeToListPatch::Postfix"] = new[] { "VeiledRecipes.InventoryGuiAddRecipeToListPatch::FindRecipeElement", "VeiledRecipes.InventoryGuiAddRecipeToListPatch::MaskRecipeListElement" },
        ["VeiledRecipes.InventoryGuiUpdateRecipeListPatch::Postfix"] = new[] { "VeiledRecipes.VeiledRecipeAaaCraftingCompat::MaskRecipeList" },
        ["VeiledRecipes.VeiledRecipeAaaCraftingCompat::MaskRecipeList"] = new[] { "VeiledRecipes.InventoryGuiAddRecipeToListPatch::MaskRecipeListElement" }
    };

    internal static bool Permit()
    {
        unchecked { _generation++; }
        try
        {
            var craftFrom = CraftFromHooks.None;
            if (!Check(RowMethod, true, ref craftFrom) || !Check(ListMethod, false, ref craftFrom)) return false;
            if (craftFrom == CraftFromHooks.None || craftFrom == CraftFromHooks.Complete) return true;
            CraftingRecipeRowReuse.Warn("Incomplete CraftFrom recipe list scope or upgrade row hook.");
            return false;
        }
        catch (Exception error)
        { CraftingRecipeRowReuse.Warn("Hook inspection failed: " + error.Message); return false; }
    }

    private static bool Check(MethodInfo method, bool row, ref CraftFromHooks craftFrom)
    {
        Patches? patches = Harmony.GetPatchInfo(method);
        if (patches == null) return true;
        if (patches.ILManipulators.Count != 0)
        { CraftingRecipeRowReuse.Warn("Unverified recipe UI IL manipulator: " + method.Name); return false; }
        return Check(patches.Prefixes, "Prefix", row, ref craftFrom) && Check(patches.Postfixes, "Postfix", row, ref craftFrom) &&
            Check(patches.Transpilers, "Transpiler", row, ref craftFrom) && Check(patches.Finalizers, "Finalizer", row, ref craftFrom);
    }

    private static bool Check(IEnumerable<Patch> patches, string kind, bool row, ref CraftFromHooks craftFrom)
    {
        foreach (Patch patch in patches)
        {
            if (patch.owner == "sighsorry.InventorySlots" || patch.owner == "sighsorry.InventoryUiDiagnostics") continue;
            MethodInfo method = patch.PatchMethod;
            string type = method.DeclaringType?.FullName ?? "";
            string key = type + "::" + method.Name;
            if (patch.owner == "sighsorry.CraftFrom")
            {
                // The list scope brackets all row initializers. The row prefix
                // updates canCraft before native binding, including on a reused row.
                var hook = (row, key, kind) switch
                {
                    (true, CraftFromRow + "::Prefix", "Prefix") => CraftFromHooks.Row,
                    (false, CraftFromPanelPrefix, "Prefix") => CraftFromHooks.Enter,
                    (false, CraftFromScope + "::Finalizer", "Finalizer") => CraftFromHooks.Exit,
                    _ => CraftFromHooks.None
                };
                if (hook == CraftFromHooks.None || (craftFrom & hook) != 0 || !method.IsStatic)
                { CraftingRecipeRowReuse.Warn("Unverified CraftFrom recipe UI hook: " + key); return false; }
                if (!CheckContract(method)) return false;
                craftFrom |= hook;
                continue;
            }
            string? scope = patch.owner switch
            {
                "treextr.pathofvalheiman" => "PassiveTree.",
                "sighsorry.VeiledRecipes" => "VeiledRecipes.",
                "server_devcommands" => "ServerDevcommands.",
                "sighsorry.WarfareTweaks" => "WarfareTweaks.",
                _ => null
            };
            // WarfareTweaks can skip the original row body before it rents a UI object.
            bool rowHook = type == "PassiveTree.Loot.ItemAscension+UpgradeRow" ||
                type == "VeiledRecipes.InventoryGuiAddRecipeToListPatch" || key == WarfareRowPrefix;
            if (scope == null || !type.StartsWith(scope, StringComparison.Ordinal) || row != rowHook ||
                !method.IsStatic || kind != method.Name || !Shapes.ContainsKey(key))
            { CraftingRecipeRowReuse.Warn("Unverified " + (row ? "row" : "list") + " hook: " + patch.owner + "/" + key); return false; }
            if (!CheckContract(method)) return false;
        }
        return true;
    }

    private static bool CheckContract(MethodInfo method)
    {
        string key = method.DeclaringType?.FullName + "::" + method.Name;
        if (!Shapes.TryGetValue(key, out string expected))
        { CraftingRecipeRowReuse.Warn("Unverified recipe UI dependency: " + key); return false; }
        if (!Contracts.TryGetValue(method, out Contract contract))
        {
            var instructions = PatchProcessor.GetOriginalInstructions(method);
            string original = InventorySlotsPlugin.RecipeRowHookShape(method, instructions);
            contract = new Contract();
            // The body fingerprint does not include the signature or Harmony argument binding.
            bool validSignature = key switch
            {
                WarfareRowPrefix => method.ReturnType == typeof(bool) && method.GetParameters() is { Length: 1 } args &&
                    args[0].ParameterType == typeof(ItemDrop.ItemData) && args[0].Name == "item",
                PovRefNow => method.IsStatic && method.ReturnType == typeof(string) && method.GetParameters() is { Length: 2 } inputs &&
                    inputs[0].ParameterType == typeof(ItemDrop.ItemData) &&
                    inputs[1].ParameterType == method.DeclaringType!.GetNestedType("Data", BindingFlags.Public | BindingFlags.NonPublic),
                _ => true
            };
            bool knownShape = original == expected || (AlternateShapes.TryGetValue(key, out string[] alternatives) &&
                Array.IndexOf(alternatives, original) >= 0);
            // The original category fingerprints predate generic type normalization.
            if (!knownShape && key is CategoryBuild or CategoryClear)
                knownShape = InventorySlotsPlugin.RecipeRowHookShape(method) == expected;
            if (validSignature && (knownShape || (key == PovRefNow && CheckReferenceCalculation(method, instructions))))
            {
                contract.ReviewedShape = original;
                // Earlier PoV reads data.Ref directly and never calls RefNow.
                contract.Helpers = key == PovUpgradeRecipe && original == DirectRefUpgradeShape
                    ? Array.Empty<MethodInfo>() : ResolveHelpers(method, key);
            }
            Contracts[method] = contract;
        }
        if (contract.ReviewedShape == null)
        { CraftingRecipeRowReuse.Warn("Recipe UI contract changed: " + key); return false; }
        if (contract.Generation == _generation) return contract.Valid;
        contract.Generation = _generation;
        contract.Valid = false;
        Patches? patches = Harmony.GetPatchInfo(method);
        if (!contract.Inspected || !SamePatches(contract.Patches, patches))
        {
            contract.Lookups.Clear();
            contract.BodyValid = CheckBody(method, key, contract.ReviewedShape, patches, contract.Lookups);
            contract.Patches = patches;
            contract.Inspected = true;
        }
        if (!contract.BodyValid)
        { CraftingRecipeRowReuse.Warn("Recipe UI lifetime contract changed by active patches: " + key); return false; }
        // Even if the caller's patches have not changed, its helpers may have.
        foreach (MethodInfo lookup in contract.Lookups)
            if (!CheckContract(lookup)) return false;
        if (contract.Helpers == null)
        { CraftingRecipeRowReuse.Warn("Recipe UI dependency is missing: " + key); return false; }
        foreach (MethodInfo helper in contract.Helpers)
            if (!CheckContract(helper)) return false;
        return contract.Valid = true;
    }

    private static MethodInfo[]? ResolveHelpers(MethodInfo method, string key)
    {
        if (!Dependencies.TryGetValue(key, out string[] dependencies)) return Array.Empty<MethodInfo>();
        var helpers = new MethodInfo[dependencies.Length];
        for (int i = 0; i < dependencies.Length; i++)
        {
            string dependency = dependencies[i];
            int split = dependency.IndexOf("::", StringComparison.Ordinal);
            Type? type = method.Module.Assembly.GetType(dependency.Substring(0, split), false);
            MethodInfo? helper = type?.GetMethod(dependency.Substring(split + 2), BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            if (helper == null) return null;
            helpers[i] = helper;
        }
        return helpers;
    }

    private static bool CheckBody(MethodInfo method, string key, string expected, Patches? patches, List<MethodInfo> lookups)
    {
        if (patches == null) return true;
        // GetCurrentInstructions includes transpilers, NOT execution wrappers or
        // HarmonyX IL manipulators. A body match cannot certify those additions.
        if (patches.Prefixes.Count != 0 || patches.Finalizers.Count != 0 || patches.ILManipulators.Count != 0 ||
            patches.Postfixes.Any(p => key != "PassiveTree.UI.CraftCategories::get_On" || p.PatchMethod != CategorySuppression)) return false;
        if (patches.Transpilers.Count == 0) return true;
        var code = PatchProcessor.GetCurrentInstructions(method);
        if (key == UpgradeCleanup)
            foreach (CodeInstruction instruction in code)
            {
                if (instruction.opcode != OpCodes.Call || instruction.operand is not MethodInfo call ||
                    call.DeclaringType?.FullName != LookupType) continue;
                MethodInfo? original = call.Name == "Resolve" ? TypeLookup : call.Name == "FieldIfPresent" ? FieldLookup : null;
                if (original == null || !call.IsStatic || call.ReturnType != original.ReturnType ||
                    !call.GetParameters().Select(p => p.ParameterType).SequenceEqual(original.GetParameters().Select(p => p.ParameterType))) return false;
                // Only these two verified lookup contracts are substitutable.
                // The rest of the body (cleanup, selection, branches and exception
                // regions) must still match, regardless of the transpiler's owner.
                lookups.Add(call);
                instruction.operand = original;
            }
        return InventorySlotsPlugin.RecipeRowHookShape(method, code) == expected ||
            (key == PovRefNow && CheckReferenceCalculation(method, code));
    }

    // RefNow selects a prefab name, not a UI row. Allow arithmetic/branch changes
    // within its item lookup boundary, never new decorators or arbitrary calls.
    private static bool CheckReferenceCalculation(MethodInfo method, IEnumerable<CodeInstruction> code)
    {
        Type ascension = method.DeclaringType!;
        foreach (var instruction in code)
        {
            if (instruction.operand is FieldInfo field)
            {
                if (instruction.opcode != OpCodes.Ldfld || (field.DeclaringType != typeof(ItemDrop.ItemData) &&
                    field.DeclaringType?.DeclaringType != ascension)) return false;
            }
            else if (instruction.operand is MethodInfo call)
            {
                if (instruction.opcode != OpCodes.Call && instruction.opcode != OpCodes.Callvirt) return false;
                Type? type = call.DeclaringType;
                if (type == typeof(string) || type == typeof(Math) || type == typeof(UnityEngine.Mathf)) continue;
                if (type == typeof(UnityEngine.Object) && call.Name is "get_name" or "op_Equality" or "op_Inequality") continue;
                if (type == ascension && call.Name is "Build" or "ClassOf" or "Hands" or "Effective" or "Index" or
                    "Combat" or "Standard" or "StationOf" or "DefOf" or "RefFor") continue;
                if (type?.Assembly == ascension.Assembly && type.FullName == "PassiveTree.Loot.ItemBaseRolls" &&
                    call.Name == "OneHandedAscension") continue;
                return false;
            }
            else if (instruction.operand is MemberInfo || instruction.opcode.FlowControl == FlowControl.Call ||
                instruction.opcode == OpCodes.Jmp) return false;
        }
        CraftingRecipeRowReuse.Warn("PoV RefNow calculation changed; this does not block recipe row reuse.", fallback: false);
        return true;
    }

    private static bool SamePatches(Patches? a, Patches? b)
    {
        if (a == null || b == null) return a == b;
        return Same(a.Prefixes, b.Prefixes) && Same(a.Postfixes, b.Postfixes) && Same(a.Transpilers, b.Transpilers) &&
            Same(a.Finalizers, b.Finalizers) && Same(a.ILManipulators, b.ILManipulators);
    }

    private static bool Same(IList<Patch> a, IList<Patch> b)
    {
        if (a.Count != b.Count) return false;
        for (int i = 0; i < a.Count; i++)
            if (a[i].PatchMethod != b[i].PatchMethod || a[i].owner != b[i].owner || a[i].index != b[i].index ||
                a[i].priority != b[i].priority || !a[i].before.SequenceEqual(b[i].before) || !a[i].after.SequenceEqual(b[i].after)) return false;
        return true;
    }
}

public sealed partial class InventorySlotsPlugin
{
    internal static string RecipeRowHookShape(MethodBase method) =>
        PathOfValheimanOverlayShape(method, PatchProcessor.GetOriginalInstructions(method));
    internal static string RecipeRowHookShape(MethodBase method, IEnumerable<CodeInstruction> instructions) =>
        ComputeHookShape(method, instructions, method.DeclaringType?.FullName == "PassiveTree.UI.CraftCategories" &&
            method.Name is "Build" or "Clear");
}
