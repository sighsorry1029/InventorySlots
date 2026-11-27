using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

internal static class YamlMatchingTests
{
    public static void Run()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "YamlItemMatcher.cs"))) root = root.Parent;
        if (root == null) throw new DirectoryNotFoundException("InventorySlots checkout");
        string Read(string path) => File.ReadAllText(Path.Combine(root.FullName, path));
        string Methods(string file, params string[] names) => string.Join("\n", CSharpSyntaxTree.ParseText(Read(file))
            .GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>()
            .Where(method => names.Contains(method.Identifier.ValueText)).Select(method => method.ToFullString()));
        var matcherMap = CSharpSyntaxTree.ParseText(Read("ItemClassifier.cs")).GetRoot().DescendantNodes()
            .OfType<VariableDeclaratorSyntax>().Single(n => n.Identifier.ValueText == "BuiltInGroupMatchers");
        var groups = matcherMap.DescendantNodes().OfType<AssignmentExpressionSyntax>()
            .Where(a => a.Left.ToString() is "[\"tankards\"]" or "[\"bait\"]" or "[\"fish\"]" or "[\"ammo\"]"
                or "[\"food\"]" or "[\"healthfood\"]" or "[\"staminafood\"]" or "[\"eitrfood\"]" or "[\"foodprep\"]" or "[\"feast\"]" or "[\"all\"]" or "[\"melee\"]"
                or "[\"misc\"]" or "[\"material\"]" or "[\"valuable\"]" or "[\"ranged\"]" or "[\"meadbase\"]");
        string host = Read("InventorySlots.Tests/YamlMatchingHost.cs.txt")
            .Replace("/* GROUP PREDICATES */", string.Join(",\n", groups)).Replace("/* METHODS */",
            Methods("ItemClassifier.cs", "ItemMatchesBuiltInPredefinedGroup", "ItemMatchesBuiltInPredefinedGroupUncached",
                "MatchOrdinaryFood", "IsNativeFoodCategory", "IsMealOrCustomFood", "MatchFoodSection", "TryGetDominantFoodStat",
                "MatchHealthFoodCategory", "MatchStaminaFoodCategory", "MatchEitrFoodCategory",
                "MatchMeleeCategory", "MatchAmmoCategory", "MatchTankardCategory", "IsFishingBaitAmmoType", "GetAmmoType", "GetAttackAnimation", "MatchConfiguredCustomGroupInCraftingGroup",
                "MatchMiscCategory", "MatchMaterialCategory", "IsRemainingMiscItem", "MatchesRangedDisplaySection", "MatchRangedCategory") +
            Methods("YamlConfiguration.cs", "RebuildPredefinedGroups", "ApplyYamlGroups", "IncludeSubgroupMembers", "AddBuiltInPredefinedGroupOrders",
                "SetPredefinedGroupOrder", "AddPredefinedGroupOrder", "RebuildSectionPrefabNames", "IsRegisteredItemGroup", "GetYamlSlot", "GetSlotItems") +
            Methods("PluginUtility.cs", "NormalizeSlotId") +
            Methods("JewelcraftingCompat.cs", "AddJewelcraftingSlot", "IsJewelcraftingDedicatedJewelryItem",
                "IsJewelcraftingRingItem", "IsJewelcraftingNecklaceItem", "IsJewelcraftingJewelryItem") +
            Methods("QuickSlotInputController.cs", "QuickSlotAcceptsItem") +
            Methods("PathOfValheimanStoragePanel.cs", "IsEquipmentPanelSlot", "IsPathOfValheimanRingSlot") +
            Methods("InventorySlotLayout.cs", "IsEquipmentSlotUnlocked", "IsEquipmentSlotDiscovered", "InventoryContainsAcceptedSlotItem",
                "PlayerHasAcceptedEquippedItem", "RefreshEquipmentSlotUnlockCache", "GetEquipmentSlotUnlockCacheSignature", "InvalidateEquipmentSlotUnlockCache",
                "GetKnownMaterialHash", "PlayerKnowsAcceptedSlotItem", "PlayerKnowsItem", "PlayerKnowsMaterialToken", "PlayerKnowsMaterial"));
        var sources = new[] { "YamlItemMatcher.cs", "InventorySlotsConfigCore.cs", "InventorySlotsYamlModels.cs", "ItemGroupRegistry.cs",
                "FoodStatCore.cs", "KnownMaterialHash.cs", "Shared/Localization/ConfigText.cs", "Shared/Localization/ConfigChoiceAttribute.cs" }
            .Select(file => CSharpSyntaxTree.ParseText(Read(file))).Append(CSharpSyntaxTree.ParseText(host));
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Append(typeof(YamlDotNet.Serialization.YamlMemberAttribute).Assembly.Location).Distinct()
            .Select(path => MetadataReference.CreateFromFile(path));
        var compilation = CSharpCompilation.Create("YamlMatchingContract", sources, references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary,
                optimizationLevel: OptimizationLevel.Release, nullableContextOptions: NullableContextOptions.Enable));
        using var stream = new MemoryStream();
        var result = compilation.Emit(stream);
        if (!result.Success) throw new Exception(string.Join("\n", result.Diagnostics));
        try { Assembly.Load(stream.ToArray()).GetType("InventorySlots.InventorySlotsPlugin")!.GetMethod("Check")!.Invoke(null, null); }
        catch (TargetInvocationException error) { throw error.InnerException!; }
    }
}
