using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

internal static class RecipeMetadataWorkTests
{
    internal static void Run()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "ItemClassifier.cs"))) root = root.Parent;
        if (root == null) throw new DirectoryNotFoundException("InventorySlots checkout");
        SyntaxNode Read(string file) => CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(root.FullName, file))).GetRoot();
        string Methods(string file, params string[] names) => string.Concat(Read(file).DescendantNodes()
            .OfType<MethodDeclarationSyntax>().Where(m => names.Contains(m.Identifier.ValueText)).Select(m => m.ToFullString()));
        string members = Methods("ItemClassifier.cs", "MatchToolCategory", "MatchPotionCategory", "GetItemIdentityTokens",
            "MatchFoodSection", "IsMealOrCustomFood", "MatchOrdinaryFood", "MatchFeastCategory", "MatchFoodPrepCategory", "RefreshFoodItems", "IsNativeFoodCategory",
            "MatchHealthFoodCategory", "MatchStaminaFoodCategory", "MatchEitrFoodCategory", "TryGetDominantFoodStat",
            "ClearItemClassifierCaches", "GetItemClassifierCacheKey", "FormatClassifierFloat", "GetSharedName", "GetAmmoType", "GetAttackAnimation");
        members += Read("ItemClassifier.cs").DescendantNodes().OfType<RecordDeclarationSyntax>()
            .Single(c => c.Identifier.ValueText == "ItemClassifierInputs").ToFullString();
        foreach (string name in new[] { "ItemClassification", "ItemClassifierRuntimeState" })
            members += Read("ItemClassifier.cs").DescendantNodes().OfType<ClassDeclarationSyntax>()
                .Single(c => c.Identifier.ValueText == name).ToFullString();
        members += Read("CraftingRecipeView.cs").DescendantNodes().OfType<ClassDeclarationSyntax>()
            .Single(c => c.Identifier.ValueText == "CraftingResourceTierPass").ToFullString();
        members += Methods("CraftingRecipeView.cs", "GetCraftingRecipeResourceTier", "TryGetResourceTier", "GetResourceTokens");
        members += Methods("CraftingRecipeView.cs", "GetCraftingRecipeSortKey");
        members += string.Concat(Read("CraftingRecipeView.cs").DescendantNodes().OfType<RecordDeclarationSyntax>()
            .Where(r => r.Identifier.ValueText is "RecipeSortInputs" or "CachedRecipeSortKey").Select(r => r.ToFullString()));
        var state = Read("CraftingState.cs").DescendantNodes().OfType<ClassDeclarationSyntax>()
            .Single(c => c.Identifier.ValueText == "CraftingRecipeRuntimeState");
        members += "private class SortState {" + string.Concat(state.Members.Where(m =>
            m is FieldDeclarationSyntax field && field.Declaration.Variables.Any(v => v.Identifier.ValueText is "SortKeyCache" or "PreviousSortKeys")
            || m is MethodDeclarationSyntax method && method.Identifier.ValueText == "ResetSortKeys").Select(m => m.ToFullString())) + "}";
        members += Methods("InventorySlotsConfigCore.cs", "CleanPrefabName", "StripLocalizationToken");
        members += Read("FoodStatCore.cs").DescendantNodes().OfType<EnumDeclarationSyntax>()
            .Single(e => e.Identifier.ValueText == "FoodStat").ToFullString();
        members += "private static class FoodStatCore {" + Methods("FoodStatCore.cs", "TryGetDominant") + "}";
        var normalize = Read("InventorySlotsConfigCore.cs").DescendantNodes().OfType<MethodDeclarationSyntax>()
            .Single(m => m.Identifier.ValueText == "NormalizeResourceToken");
        members += normalize.WithBody(normalize.Body!.WithStatements(normalize.Body.Statements.Insert(0,
            SyntaxFactory.ParseStatement("Normalizations++;")))).ToFullString();
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Select(path => MetadataReference.CreateFromFile(path));
        var browser = Read("EncyclopediaPageBrowse.cs");
        string rowMethods = browser.DescendantNodes().OfType<ClassDeclarationSyntax>().Single(c => c.Identifier.ValueText == "Row").ToFullString()
            + browser.DescendantNodes().OfType<ClassDeclarationSyntax>().Single(c => c.Identifier.ValueText == "ReturningRowCheck").ToFullString()
            + Methods("EncyclopediaPageBrowse.cs", "RefreshRows", "ContinueRowCheck");
        var compilation = CSharpCompilation.Create("RecipeMetadataWorkRegression",
            new[] { CSharpSyntaxTree.ParseText(Host.Replace("/* PRODUCTION */", members).Replace("/* BROWSER */", rowMethods)),
                Read("ItemGroupRegistry.cs").SyntaxTree }, references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
        using var stream = new MemoryStream();
        var result = compilation.Emit(stream);
        if (!result.Success) throw new Exception(string.Join("\n", result.Diagnostics));
        try { Assembly.Load(stream.ToArray()).GetType("Host")!.GetMethod("Check")!.Invoke(null, null); }
        catch (TargetInvocationException error) { throw error.InnerException!; }
    }

    // Production methods above run against counted metadata/Unity boundaries.
    // This validates work avoided and policy, not native rendering or frame times.
    private const string Host = """
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using InventorySlots;
using RowInputs = (Host.ItemClassifierInputs Classifier, string? Family, string Set, int RecipeTier, bool HasConsumeEffect);
public static class Host
{
    /* PRODUCTION */
    private static readonly ItemClassifierRuntimeState ItemClassifierRuntime = new();
    private static CraftingResourceTierPass? _craftingResourceTierPass;
    private static readonly Dictionary<string, int> ResourceTierByToken = new(StringComparer.OrdinalIgnoreCase);
    private static int Checks, Expensive, Normalizations, PrefabReads;
    public static int Scans;
    private static bool MatchConsumableCategory(ItemData item) { Expensive++; return item.Consumable; }
    private static bool MatchMeadCategory(ItemData item) { Expensive++; return item.Mead; }
    private static bool MatchMeadBaseCategory(ItemData item) { Expensive++; return item.MeadBase; }
    private static bool MatchTorchCategory(ItemData item) => item.Torch;
    private static bool MatchConfiguredCustomGroupInCraftingGroup(ItemData item, string group) =>
        group == "food" ? item.Food : group == "tool" && item.CustomTool;
    private static bool ItemMatchesPredefinedGroup(ItemData item, string group) => group == "foodprep" && MatchFoodPrepCategory(item);
    private static string GetItemPrefabName(ItemData item) { PrefabReads++; return CleanPrefabName(item.Prefab); }
    private static void ClearCraftingRecipeCaches() => ClearItemClassifierCaches();
    private static float GetTotalDamage(ItemData item) => item.m_shared.Damage;
    private static void Expect(bool value, string label) { Checks++; if (!value) throw new Exception(label); }
    private static ItemDrop Material(string name, string prefab = "", string shared = "") =>
        new() { name = name, m_itemData = new() { Prefab = prefab, m_shared = new() { m_name = shared } } };
    private static Recipe RecipeOf(params ItemDrop[] materials) => new() {
        m_resources = materials.Select(m => new Requirement { m_resItem = m, m_amount = 1 }).ToArray() };

    private static readonly SortState CraftingRecipes = new();
    private record SortKey(int ResourceTier, string LocalizedName);
    private readonly record struct CraftingRecipePairCacheKey(Recipe Recipe) { public bool IsValid => Recipe != null; }
    private class InventoryGui { internal record struct RecipeDataPair(Recipe Recipe, ItemData Item); }
    private static ItemData GetCraftingRecipeItemData(InventoryGui.RecipeDataPair pair) => pair.Item;
    private static CraftingRecipePairCacheKey GetCraftingRecipePairCacheKey(InventoryGui.RecipeDataPair pair) => new(pair.Recipe);
    private static string? GetMeleeFamilyId(ItemData item) => item.Family;
    private static string GetLocalizedItemName(ItemData item) => Localization.instance!.Localize(item.m_shared.m_name);
    private static SortKey CreateCraftingRecipeSortKey(InventoryGui.RecipeDataPair pair, Dictionary<string,List<string>> orders)
        => new(GetCraftingRecipeResourceTier(pair.Recipe), GetLocalizedItemName(pair.Item));

    private static void CheckSortReuse()
    {
        var wood = Material("Wood"); var iron = Material("Iron");
        ResourceTierByToken["wood"] = 1; ResourceTierByToken["iron"] = 3;
        var first = new InventoryGui.RecipeDataPair(RecipeOf(wood), new());
        var second = new InventoryGui.RecipeDataPair(RecipeOf(iron), new());
        var orders = new Dictionary<string,List<string>>();
        SortKey Read(InventoryGui.RecipeDataPair pair, bool vanilla = true) => GetCraftingRecipeSortKey(pair, orders, vanilla);
        var a = Read(first); var b = Read(second);
        CraftingRecipes.ResetSortKeys(true); CraftingRecipes.ResetSortKeys(true);
        Expect(ReferenceEquals(a, Read(first)) && ReferenceEquals(b, Read(second)), "Two hidden list refreshes retain both unchanged keys");
        first.Recipe.m_resources![0].m_resItem = iron;
        CraftingRecipes.ResetSortKeys(true);
        Expect(Read(first).ResourceTier == 3 && ReferenceEquals(b, Read(second)), "In-place ingredient change rebuilds only the affected key");
        var beforeFamily = Read(first); first.Item.Family = "buckler";
        CraftingRecipes.ResetSortKeys(true);
        Expect(!ReferenceEquals(beforeFamily, Read(first)), "Changed shield family is reclassified on reopen");
        var beforeSet = Read(first); first.Item.m_shared.m_setName = "changed";
        CraftingRecipes.ResetSortKeys(true);
        Expect(!ReferenceEquals(beforeSet, Read(first)), "Changed upgrade target set is reclassified");
        first.Item.m_shared.m_name = "$item_shared"; var beforeLanguage = Localization.Text;
        CraftingRecipes.ResetSortKeys(true); Read(first); Localization.Text = "new translation";
        CraftingRecipes.ResetSortKeys(true);
        Expect(Read(first).LocalizedName == "new translation", "Changed translation updates sort order");
        Localization.Text = beforeLanguage;
        var native = Read(first); CraftingRecipes.ResetSortKeys(true); var foreign = Read(first, false);
        CraftingRecipes.ResetSortKeys(true);
        Expect(!ReferenceEquals(native, foreign) && !ReferenceEquals(foreign, Read(first)), "External tab keys do not cross list refreshes");
        var old = Read(first); CraftingRecipes.ResetSortKeys();
        Expect(!ReferenceEquals(old, Read(first)), "Rule reload discards both generations");
    }

    public static void Check()
    {
        var ordinary = new ItemData();
        Expect(!MatchToolCategory(ordinary) && Expensive == 0, "Non-tool avoids food/mead classification");
        Expect(!MatchPotionCategory(ordinary) && Expensive == 0, "Non-potion avoids food/mead classification");
        ordinary.m_shared.m_itemType = ItemType.Material;
        Expect(!MatchPotionCategory(ordinary) && Expensive == 0, "Material without effect avoids classification");
        foreach (var type in new[] { ItemType.Material, ItemType.Consumable })
        {
            ordinary.m_shared.m_itemType = type; ordinary.m_shared.m_consumeStatusEffect = new();
            Expect(MatchPotionCategory(ordinary), "Effect carrier can be a potion");
            ordinary.Food = true; Expect(!MatchPotionCategory(ordinary), "Food is not a potion"); ordinary.Food = false;
            ordinary.Mead = true; Expect(!MatchPotionCategory(ordinary), "Mead stays distinct from potion"); ordinary.Mead = false;
            ordinary.MeadBase = true; Expect(!MatchPotionCategory(ordinary), "Mead base is not potion"); ordinary.MeadBase = false;
        }
        var tools = new[] {
            new ItemData { m_shared = new() { m_itemType = ItemType.Tool } },
            new ItemData { Torch = true }, new ItemData { CustomTool = true },
            new ItemData { m_shared = new() { m_skillType = Skills.SkillType.Pickaxes } },
            new ItemData { m_shared = new() { m_skillType = Skills.SkillType.Fishing } },
            new ItemData { m_shared = new() { m_itemType = ItemType.TwoHandedWeapon, m_animationState = AnimationState.FishingRod } },
            new ItemData { m_shared = new() { m_skillType = Skills.SkillType.Farming } }
        };
        foreach (var item in tools)
        {
            Expect(MatchToolCategory(item), "Supported native/custom tool");
            item.Food = true; Expect(!MatchToolCategory(item), "Food excludes even custom tools"); item.Food = false;
            item.Consumable = true; Expect(!MatchToolCategory(item), "Consumable excludes tool"); item.Consumable = false;
            item.MeadBase = true; Expect(!MatchToolCategory(item), "Mead base excludes tool"); item.MeadBase = false;
        }

        var wood = Material("Wood", "OtherPrefab", "$item_shared");
        ResourceTierByToken["wood"] = 1; ResourceTierByToken["otherprefab"] = 8;
        var recipe = RecipeOf(wood);
        Normalizations = PrefabReads = Localization.Calls = 0;
        using (var pass = new CraftingResourceTierPass())
        {
            for (int i = 0; i < 1801; i++) Expect(GetCraftingRecipeResourceTier(recipe) == 1, "First material token wins");
            Expect(Normalizations == 1 && PrefabReads == 0 && Localization.Calls == 0,
                "1801 shared-material recipes normalize once, with no later identity or localization work");
            var missing = Material("Missing", "Unknown", "$item_no_tier");
            Expect(!TryGetResourceTier(missing, out int miss) && miss == 0, "Unknown material lookup fails");
            int before = Normalizations;
            Expect(!TryGetResourceTier(missing, out miss) && miss == 0 && Normalizations == before, "Negative lookup reused");
            using (var nested = new CraftingResourceTierPass())
            {
                ResourceTierByToken["wood"] = 3; ClearItemClassifierCaches();
                Expect(GetCraftingRecipeResourceTier(recipe) == 3, "Reload visible inside nested pass");
            }
            Expect(GetCraftingRecipeResourceTier(recipe) == 3, "Suspended parent invalidates after nested reload");
            try { using var nested = new CraftingResourceTierPass(); throw new InvalidOperationException(); }
            catch (InvalidOperationException) { }
            Expect(ReferenceEquals(_craftingResourceTierPass, pass), "Exception restores parent resource scope");
        }
        Expect(_craftingResourceTierPass == null, "Resource references released after rebuild");
        ResourceTierByToken["wood"] = 4;
        using (var pass = new CraftingResourceTierPass()) Expect(GetCraftingRecipeResourceTier(recipe) == 4, "Next rebuild sees live tier changes");
        wood.name = "Changed";
        Expect(GetCraftingRecipeResourceTier(recipe) == 8, "Unscoped item rename observed");
        wood.m_itemData.Prefab = ""; ResourceTierByToken["shared"] = 6;
        Expect(GetCraftingRecipeResourceTier(recipe) == 6, "Shared-name fallback observed");
        ResourceTierByToken.Remove("shared"); ResourceTierByToken["translated"] = 2;
        Expect(GetCraftingRecipeResourceTier(recipe) == 2, "Localized-name fallback preserved");
        Localization.Text = "newlanguage"; ResourceTierByToken["newlanguage"] = 7;
        Expect(GetCraftingRecipeResourceTier(recipe) == 7, "Changed language observed next lookup");
        var zero = Material("Zero"); ResourceTierByToken["zero"] = 0;
        using (var pass = new CraftingResourceTierPass())
        {
            Expect(TryGetResourceTier(zero, out int tier) && tier == 0, "Zero is a successful tier");
            Expect(TryGetResourceTier(zero, out tier) && tier == 0, "Cached zero is not a miss");
            Expect(GetCraftingRecipeResourceTier(RecipeOf(zero, wood)) == 7, "Maximum direct material tier retained");
            Expect(GetCraftingRecipeResourceTier(new Recipe { m_resources = new[] {
                new Requirement { m_resItem = wood, m_amount = 0 },
                new Requirement { m_resItem = zero, m_amount = 1 } } }) == 0, "Zero amount excluded");
        }
        Expect(GetCraftingRecipeResourceTier(null) == int.MinValue, "Missing recipe policy unchanged");
        Expect(GetCraftingRecipeResourceTier(RecipeOf(Material("unmapped"))) == int.MinValue, "No known materials policy unchanged");
        ResourceTierByToken.Clear();
        Expect(GetCraftingRecipeResourceTier(null) == 0, "Empty resource map policy unchanged");

        var identities = new ItemData { Prefab = "Some_Wood(Clone)", m_shared = new() { m_name = "$item_wood" } };
        Normalizations = 0;
        Expect(GetItemIdentityTokens(identities).First() == "Some_Wood" && Normalizations == 0, "Exact identity avoids normalization");
        Expect(GetItemIdentityTokens(identities).SequenceEqual(new[] { "Some_Wood", "somewood", "$item_wood" }), "Full identity order unchanged");

        CheckFeastFreshness();
        var drink = new ItemData { Prefab = "Mug", m_shared = new() {
            m_name = "$mug", m_itemType = ItemType.Tool, m_skillType = Skills.SkillType.Fishing,
            m_attack = new() { m_attackType = Attack.AttackType.Projectile, m_attackAnimation = "drink" },
            m_ammoType = "ammo", m_consumeStatusEffect = new() { name = "rested" }, m_value = 6, m_food = 2.5f } };
        Expect(GetItemClassifierCacheKey(drink) == "Mug|$mug|Tool|Fishing|Other|None|Projectile|drink|ammo|rested|0|6|2.5|0|0|0||",
            "Typed inputs preserve the existing shared classifier key");
        new Browser().CheckRows();
        CheckSortReuse();
        Console.WriteLine($"Recipe metadata work: {Checks} checks passed (classification, tier reuse, invalidation, counted work; no game timing).");
    }

    private static void CheckFeastFreshness()
    {
        ZNetScene.instance = null; RefreshFoodItems();
        Expect(ItemClassifierRuntime.FoodSource.HasValue && Scans == 0, "First absent-scene check initializes stamp");
        ZNetScene.instance = new() { Id = 0 }; RefreshFoodItems();
        Expect(ItemClassifierRuntime.FoodSource?.Prefabs == 0, "Empty scene distinguished from absent scene");
        var meal = Material("Banquet", shared: "$item_meal");
        meal.m_itemData.m_shared.m_itemType = ItemType.Consumable;
        meal.m_itemData.m_shared.m_food = 30;
        var berry = Material("Raspberry");
        berry.m_itemData.m_shared.m_itemType = ItemType.Consumable;
        berry.m_itemData.m_shared.m_foodStamina = 20;
        var parcel = Material("UnservedBanquet");
        parcel.m_itemData.m_shared.m_itemType = ItemType.Material;
        parcel.m_itemData.m_shared.m_appendToolTip = meal;
        var iron = Material("Iron", shared: "$item_meal");
        var bronze = Material("Bronze");
        var stone = Material("Stone");
        foreach (var cost in new[] { iron, bronze, stone }) cost.m_itemData.m_shared.m_itemType = ItemType.Material;
        stone.m_itemData.m_shared.m_appendToolTip = berry;
        var feast = new Feast { Owner = meal, Piece = new() { m_resources = new[] { iron, bronze, stone, parcel }
            .Select(drop => new Piece.Requirement { m_resItem = drop }).ToArray() } };
        var prefab = new GameObject { Feasts = new[] { feast }, Drop = meal };
        var dough = Material("BreadDough", shared: "$item_dough");
        var fishFillet = Material("FishRaw");
        fishFillet.m_itemData.m_shared.m_itemType = ItemType.Material;
        fishFillet.m_itemData.m_shared.m_food = 20; // Serialized on the raw material despite it being inedible.
        var oven = new CookingStation { m_conversion = {
            new(dough, meal), new(fishFillet, berry), new(berry, meal), new(iron, bronze), new(stone, fishFillet)
        } };
        prefab.Stations = new[] { oven };
        var modResult = Material("ModMeal");
        var modCarrier = Material("ModTray");
        var modFeast = new GameObject { Feasts = new[] { new Feast { Owner = modCarrier, m_foodItem = modResult } }, Drop = modCarrier };
        ZNetScene.instance.m_prefabs!.Add(prefab);
        ObjectDB.instance = new() { m_items = { prefab, modFeast, new() { Drop = parcel }, new() { Drop = stone } } };
        RefreshFoodItems();
        Expect(MatchFoodPrepCategory(dough.m_itemData) && MatchFoodPrepCategory(new ItemData { Prefab = dough.name }),
            "Direct cooking input matches catalog template and inventory copies");
        Expect(MatchFoodPrepCategory(fishFillet.m_itemData) && MatchFoodSection(fishFillet.m_itemData) && !MatchOrdinaryFood(fishFillet.m_itemData) &&
            !MatchHealthFoodCategory(fishFillet.m_itemData), "Raw fish is prep only, even with serialized nutrition");
        Expect(!MatchFoodPrepCategory(Material("OtherDough", shared: "$item_dough").m_itemData) &&
            !MatchFoodPrepCategory(berry.m_itemData) && !MatchFoodPrepCategory(iron.m_itemData) &&
            !MatchFoodPrepCategory(stone.m_itemData), "Distinct identities, edible inputs and non-food outputs stay separate");
        Expect(Scans == 4 && ItemClassifierRuntime.FeastPrefabNames.SetEquals(new[] { "Banquet", "UnservedBanquet", "ModMeal", "ModTray" }),
            "Vanilla self-serving feast, modded linked output and dedicated placement items are indexed once across registries");
        foreach (var cost in new[] { iron, bronze, stone }) Expect(!MatchFoodSection(cost.m_itemData), "Generic ingredient or placement cost " + cost.name);
        Expect(!MatchFoodSection(new ItemData { Prefab = "FeastStoneMaterial" }), "A prefab name alone does not establish a feast");
        Expect(MatchFoodSection(berry.m_itemData) && MatchOrdinaryFood(berry.m_itemData) && MatchStaminaFoodCategory(berry.m_itemData), "Edible ingredient is still food");
        Expect(MatchFoodSection(meal.m_itemData) && !MatchOrdinaryFood(meal.m_itemData) && !MatchHealthFoodCategory(meal.m_itemData), "Feast template before Awake stays outside ordinary food quickslots");
        Expect(!MatchOrdinaryFood(parcel.m_itemData) && MatchFoodSection(parcel.m_itemData) && MatchFoodSection(new ItemData { Prefab = parcel.name }), "Placement item template and inventory copy agree");
        var drink = new ItemData();
        drink.m_shared.m_itemType = ItemType.Consumable;
        drink.m_shared.m_consumeStatusEffect = new();
        Expect(!MatchFoodSection(drink) && MatchPotionCategory(drink), "Effect-only potion is consumable");
        drink.m_shared.m_foodEitr = 4;
        Expect(MatchEitrFoodCategory(drink) && !MatchPotionCategory(drink), "Eitr-bearing drink is food");
        iron.m_itemData.Food = true;
        Expect(MatchFoodSection(iron.m_itemData) && !MatchOrdinaryFood(iron.m_itemData) && !MatchFeastCategory(iron.m_itemData), "Explicit Food group adds a material only to the section");
        int version = ItemClassifierRuntime.Version;
        for (int i = 0; i < 1801; i++) RefreshFoodItems();
        Expect(Scans == 4 && ItemClassifierRuntime.Version == version, "Stable registries avoid rescanning and version churn");
        ZNetScene.instance = new() { Id = 2, m_prefabs = new() { prefab } }; RefreshFoodItems();
        Expect(Scans == 8 && ItemClassifierRuntime.Version == version, "New scene scans even at same count; equal membership keeps version");
        stone.m_itemData.m_shared.m_appendToolTip = modCarrier;
        parcel.m_itemData.m_shared.m_appendToolTip = berry;
        oven.m_conversion.RemoveAt(0);
        RefreshFoodItems(force: true);
        Expect(!MatchFoodPrepCategory(new ItemData { Prefab = dough.name }) && MatchFoodPrepCategory(fishFillet.m_itemData),
            "Forced refresh removes a disabled cooking conversion without removing other preparations");
        Expect(!MatchFoodSection(parcel.m_itemData) && MatchFeastCategory(stone.m_itemData) && ItemClassifierRuntime.Version == version + 1,
            "Refreshing edited placement links recognizes the feast host as well as the serving");
        version = ItemClassifierRuntime.Version;
        ObjectDB.instance = null;
        ZNetScene.instance.m_prefabs = null; RefreshFoodItems();
        Expect(ItemClassifierRuntime.FeastTemplates.Count == 0 && ItemClassifierRuntime.FoodPrepTemplates.Count == 0 &&
            ItemClassifierRuntime.Version == version + 1, "Missing registries release food templates");
        ZNetScene.instance = null; RefreshFoodItems();
        Expect(ItemClassifierRuntime.Version == version + 1, "Repeated absent state does not churn version");
        ZNetScene.instance = new() { Id = 2, m_prefabs = new() { prefab } }; RefreshFoodItems();
        Expect(Scans == 13 && ItemClassifierRuntime.FeastTemplates.SetEquals(new[] { meal.m_itemData }), "Returning scene repopulates templates");
    }
    private sealed class Browser
    {
        /* BROWSER */
        private readonly Catalog _catalog = new();
        private readonly Dictionary<EncyclopediaItem, Row> _rows = new();
        private readonly List<EncyclopediaItem> _itemsWithRowInputs = new();
        private int _rowLanguage = -1, _classificationVersion = -1, _itemGroupRulesVersion, _uiLocalizationVersion, _recipeListNotificationVersion;
        private (int, int) _rowInputVersion;
        private static class Time { public static int frameCount; public const float unscaledTime = 1f; }
        private sealed class View { public float RefreshAt = 2f; }
        private readonly View _view = new();
        private bool _returningToRows;
        private ReturningRowCheck? _returnCheck;
        private bool _visibilityChecked, _resultsDirty, _detailOrderDirty;
        private static void EnsureItemClassifierCacheFresh() => RefreshFoodItems();
        private sealed class ItemClassificationPass : IDisposable { public void Dispose() {} }
        private sealed class Catalog { public readonly Dictionary<string, EncyclopediaItem> Items = new(); }
        private sealed class EncyclopediaItem { public string Id = "", NameToken = ""; public ItemData? Data; public int Kind; public readonly List<Recipe> Recipes = new(); }
        private record struct SortKey(int Tier, int Rank, int BigRank, string Set, int Slot, string Name, int? DividerRank = null);
        private static readonly List<string> CraftingRecipeGroupFilters = new();
        private static string DisplayName(EncyclopediaItem item) => item.NameToken;
        private static string GetLocalizedItemName(ItemData data) => data.m_shared.m_name;
        private static bool _throwOnGroupLookup;
        private static string GetDisplayItemGroupId(ItemData data) =>
            _throwOnGroupLookup ? throw new InvalidOperationException("test group lookup") : data.m_shared.m_itemType.ToString();
        private static int GetItemBigGroupRank(string group) => 0;
        private static int GetItemPredefinedGroupRank(ItemData data, string group, int rank, Dictionary<string,List<string>> orders, bool craftingFamilies) => 0;
        private static string? GetMeleeFamilyId(ItemData data) => null;
        private static string GetCraftingEquipmentSetKey(ItemData data) => "";
        private static int GetCraftingEquipmentSlotOrder(ItemData data) => 0;
        private static int GetInventoryItemResourceTier(ItemData data, Recipe? recipe) => int.MinValue;
        private static void AddCraftingSearchLocalizedNameParts(List<string> names, string name) => names.Add(name);

        internal void CheckRows()
        {
            var first = new EncyclopediaItem { Data = new() };
            var other = new EncyclopediaItem { Data = new() };
            var world = new EncyclopediaItem();
            _catalog.Items.Add("first", first); _catalog.Items.Add("other", other); _catalog.Items.Add("world", world);
            var recipe = RecipeOf(Material("Wood"));
            first.Recipes.Add(recipe);
            ResourceTierByToken["wood"] = 1; ResourceTierByToken["iron"] = 3;
            RefreshRows(true);
            var original = _rows[first]; var second = _rows[other]; var scenery = _rows[world];
            Expect(original.Order.Tier == 1, "First browser visit builds effective tier");
            PrefabReads = 0;
            RefreshRows(false);
            Expect(PrefabReads == 0, "Ordinary page tick does not inspect metadata");
            _visibilityChecked = true; _resultsDirty = _detailOrderDirty = false;
            ClearItemClassifierCaches(); _recipeListNotificationVersion++;
            RefreshRows(false);
            Expect(original == _rows[first] && second == _rows[other] && scenery == _rows[world] &&
                _visibilityChecked && !_resultsDirty && !_detailOrderDirty, "Warm recipe-list reopen preserves rows, results and detail ordering");
            recipe.m_resources![0].m_resItem = Material("Iron"); _recipeListNotificationVersion++;
            RefreshRows(false);
            Expect(_rows[first].Order.Tier == 3 && second == _rows[other] && scenery == _rows[world] &&
                !_visibilityChecked && _resultsDirty && _detailOrderDirty, "Same-length ingredient replacement refreshes only the affected row");
            var ironRow = _rows[first];
            recipe.m_resources[0].m_amount = 5; _recipeListNotificationVersion++; RefreshRows(false);
            Expect(_rows[first] == ironRow, "Positive-to-positive quantity change keeps an unchanged tier row");
            recipe.m_resources[0].m_amount = 0; _recipeListNotificationVersion++; RefreshRows(false);
            Expect(_rows[first].Order.Tier == int.MinValue, "Zero-amount ingredient stops contributing to browser tier");
            other.Data!.m_shared.m_itemType = ItemType.Tool; _recipeListNotificationVersion++; RefreshRows(false);
            Expect(_rows[other].Group == "Tool" && scenery == _rows[world], "Mutable item metadata refreshes its group");
            _itemGroupRulesVersion++; RefreshRows(false);
            Expect(scenery != _rows[world], "Changed group rules rebuild every row");
            scenery = _rows[world]; _uiLocalizationVersion++; RefreshRows(false);
            Expect(scenery != _rows[world], "Language refresh is independent of button translation state");
            _catalog.Items.Remove("world"); RefreshRows(true);
            Expect(!_rows.ContainsKey(world) && _rows.Count == 2, "Catalog replacement releases removed rows");
            _throwOnGroupLookup = true;
            try { RefreshRows(true); } catch (InvalidOperationException) { } finally { _throwOnGroupLookup = false; }
            RefreshRows(false);
            Expect(_rows.ContainsKey(first) && _rows.ContainsKey(other), "Interrupted full rebuild recovers on an ordinary tick");

            for (int i = 0; i < 500; i++) _catalog.Items.Add("extra" + i, new EncyclopediaItem { Data = new() });
            RefreshRows(true);
            _resultsDirty = _detailOrderDirty = false;
            var last = _catalog.Items["extra499"];
            last.Data!.m_shared.m_itemType = ItemType.Tool;
            var early = _catalog.Items["extra1"];
            early.Data!.m_shared.m_itemType = ItemType.Tool;
            _recipeListNotificationVersion++;
            _returningToRows = true;
            PrefabReads = 0;
            RefreshRows(false);
            ContinueRowCheck();
            Expect(PrefabReads == 0 && _returnCheck != null, "Restoring cached rows reads no item metadata in the opening frame");
            _recipeListNotificationVersion++;
            Time.frameCount++; _returningToRows = true; RefreshRows(false);
            Time.frameCount++; ContinueRowCheck();
            int reads = PrefabReads;
            Expect(reads > 0 && reads < _rows.Count, "The next frame validates only a portion of the catalog");
            Expect(_rows[early].Group != "Tool" && _returnCheck!.Version.Item2 == _recipeListNotificationVersion,
                "Edits remain staged and repeated reopens before the first batch share the latest revision");
            RefreshRows(false);
            Expect(PrefabReads == reads, "Input and the page tick share one validation batch per frame");
            first.Data!.m_shared.m_itemType = ItemType.Tool;
            _recipeListNotificationVersion++; // The first item has already been examined.
            for (int frame = 0; frame < 30 && _returnCheck != null; frame++)
            {
                Time.frameCount++; _view.RefreshAt = 2f; ContinueRowCheck();
                if (_view.RefreshAt == 0f) { RefreshRows(false); _resultsDirty = false; }
            }
            Expect(_returnCheck == null && _rows[last].Group == "Tool" && _rows[first].Group == "Tool" && _rows[early].Group == "Tool" &&
                _detailOrderDirty, "A notice during validation preserves progress and catches edits to an already checked row");
            _returningToRows = true; _recipeListNotificationVersion++; RefreshRows(false);
            _catalog.Items.Remove("extra499"); RefreshRows(true);
            Expect(_returnCheck == null && !_rows.ContainsKey(last), "A registration change immediately supersedes a pending validation");
        }
    }
}
public enum ItemType { Other, Material, Consumable, Tool, TwoHandedWeapon }
public enum AnimationState { None, FishingRod }
public static class Skills { public enum SkillType { None, Pickaxes, Fishing, Farming } }
public class ItemData
{
    public Shared m_shared = new(); public string Prefab = ""; public string? Family;
    public bool Food, Consumable, Mead, MeadBase, Torch, CustomTool;
    public class Shared { public ItemType m_itemType, m_attachOverride; public AnimationState m_animationState; public Skills.SkillType m_skillType; public Effect? m_consumeStatusEffect; public string m_name = "";
        public Attack m_attack = new(); public string m_ammoType = "", m_setName = ""; public Effect? m_setStatusEffect; public int m_maxStackSize, m_value; public float Damage;
        public ItemDrop? m_appendToolTip; public float m_food, m_foodStamina, m_foodEitr; }
}
public class Effect { public string name = "", m_name = ""; }
public class Attack { public enum AttackType { Melee, Projectile } public AttackType m_attackType; public string m_attackAnimation = ""; }
public class ItemDrop { public string name = ""; public ItemData m_itemData = new(); }
public class Requirement { public ItemDrop? m_resItem; public int m_amount; }
public class Recipe { public Requirement[]? m_resources; }
public class Localization
{
    public static Localization? instance = new(); public static int Calls; public static string Text = "translated";
    public string Localize(string text) { Calls++; return text == "$item_shared" ? Text : text; }
}
public static class Mathf { public static int Max(int a, int b) => Math.Max(a, b); }
public class ZNetScene { public static ZNetScene? instance; public int Id; public List<GameObject>? m_prefabs = new(); public int GetInstanceID() => Id; }
public class ObjectDB { public static ObjectDB? instance; public List<GameObject> m_items = new(); public int GetInstanceID() => 1; }
public class GameObject { public ItemDrop? Drop; public Feast[] Feasts = Array.Empty<Feast>();
    public CookingStation[] Stations = Array.Empty<CookingStation>();
    public void GetComponentsInChildren<T>(bool includeInactive, List<T> matches) { matches.Clear(); matches.AddRange(Stations.OfType<T>()); }
    public bool TryGetComponent<T>(out T value) where T : class { value = (Drop as T)!; return value != null; }
    public T[] GetComponentsInChildren<T>(bool includeInactive) { Host.Scans++; return Feasts.Cast<T>().ToArray(); } }
public class Feast { public ItemDrop? m_foodItem, Owner; public Piece? Piece; public T? GetComponent<T>() where T : class => Owner as T; }
public class CookingStation { public record Conversion(ItemDrop m_from, ItemDrop m_to); public List<Conversion> m_conversion = new(); }
public class Piece { public Requirement[]? m_resources; public class Requirement : global::Requirement { } }
""";
}
