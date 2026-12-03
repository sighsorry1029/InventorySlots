using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

internal static class RecipeRebuildTests
{
    internal static void Run()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "CraftingVanillaBridge.cs"))) root = root.Parent;
        if (root == null) throw new DirectoryNotFoundException("InventorySlots checkout");
        SyntaxNode Read(string file) => CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(root.FullName, file))).GetRoot();
        MethodDeclarationSyntax Method(string file, string name) => Read(file).DescendantNodes()
            .OfType<MethodDeclarationSyntax>().Single(m => m.Identifier.ValueText == name);
        string members = "";
        foreach (string name in new[] { "CanReuseNativeCraftingRows", "IsNativeCraftingRecipeTab",
                     "PrepareCraftingRecipeListRebuild", "RestoreFailedCraftingRecipeListRebuild",
                     "EnsureCraftingVanillaRecipeElementsHidden", "SetCraftingVanillaRecipeListRootVisible",
                     "SetCraftingVanillaRecipeElementsVisible", "InvalidateCraftingVanillaHiddenState" })
            members += Method("CraftingVanillaBridge.cs", name).ToFullString();
        foreach (string name in new[] { "HideCraftingPanelRedesign", "RestoreCraftingVanillaState",
                     "ForceRestoreForeignCraftingVanillaState", "HasActiveForeignCraftingTab", "IsCraftingTabLocallyActive" })
            members += Method("CraftingRedesign.cs", name).ToFullString();
        foreach (string name in new[] { "GetCraftingRecipeBigGroupId", "GetDisplayItemGroupId", "GetItemPredefinedGroupRank", "MatchesMiscDisplayRank", "MatchesCraftingSection" })
            members += Method("CraftingRecipeView.cs", name).ToFullString();
        members += Method("CraftingRecipeCategories.cs", "CreateCraftingRecipeGroupFilters").ToFullString();
        members += Method("ItemClassifier.cs", "MatchesRangedDisplaySection").ToFullString();
        foreach (var model in Read("CraftingTabAdapterModels.cs").DescendantNodes().OfType<BaseTypeDeclarationSyntax>())
            members += model.ToFullString();
        foreach (string name in new[] { "GetCraftingTabAdapterState", "ShouldIncludeRecipeInCraftingTabView" })
            members += Method("CraftingTabAdapter.cs", name).ToFullString();
        members += Method("CraftingRecipeView.cs", "EnsureSelectedCraftingRecipeVisible").ToFullString();
        members += Method("CraftingRecipeView.cs", "FindCraftingRecipeViewIndex").ToFullString();
        members += Method("CraftingRecipeActions.cs", "CanStartCraftingAction").ToFullString();
        members += Method("CraftingGridInteraction.cs", "IsCraftingSortBoundary").ToFullString();
        members += Method("CraftingRedesignGrid.cs", "HideForeignCraftingGridChildren").ToFullString();
        members += Method("CraftingGroupsAndSearch.cs", "GetCraftingGroupIcon").ToFullString();
        members += Method("CraftingGroupsAndSearch.cs", "GetFavoriteCraftingGroupIcon").ToFullString();
        var order = Method("EquipmentFamilySort.cs", "GetPredefinedGroupOrderForCraftingGroup");
        members += order.WithBody(order.Body!.WithStatements(order.Body.Statements.Insert(0,
            SyntaxFactory.ParseStatement("OrderBuilds++;")))).ToFullString();
        // Keep the original precedence guard as an independent behavioral oracle.
        members += Method("CraftingRecipeView.cs", "IsFirstMatchingCraftingGroup").ToFullString();
        var finalizer = Read("CraftingPatches.cs").DescendantNodes().OfType<ClassDeclarationSyntax>()
            .Single(c => c.Identifier.ValueText == "InventoryGuiJewelcraftingRecipeListPrimaryTabPreflightPatch")
            .Members.OfType<MethodDeclarationSyntax>().Single(m => m.Identifier.ValueText == "Finalizer");
        members += finalizer.WithAttributeLists(default).ToFullString();
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Select(path => MetadataReference.CreateFromFile(path));
        var compilation = CSharpCompilation.Create("RecipeRebuildRegression", new[] {
            CSharpSyntaxTree.ParseText(Host.Replace("/* PRODUCTION */", members)),
            Read("ItemGroupRegistry.cs").SyntaxTree,
            Read("SortKeyComparerCore.cs").SyntaxTree,
            Read("SortBoundaryGeometry.cs").SyntaxTree,
            Read("SortKeyModels.cs").SyntaxTree,
            Read("Shared/Localization/ConfigText.cs").SyntaxTree,
            Read("Shared/Localization/ConfigChoiceAttribute.cs").SyntaxTree
        }, references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
        using var stream = new MemoryStream();
        var result = compilation.Emit(stream);
        if (!result.Success) throw new Exception(string.Join("\n", result.Diagnostics));
        try { Assembly.Load(stream.ToArray()).GetType("InventorySlotsPlugin")!.GetMethod("Check")!.Invoke(null, null); }
        catch (TargetInvocationException error) { throw error.InnerException!; }
    }

    // Counts activation boundaries; this does not simulate Unity native rendering.
    private const string Host = """
using System;
using System.Linq;
using System.Collections.Generic;
using InventorySlots;
static class InventorySlotsConfigCore { public static string NormalizeGroupId(string value) => value.ToLowerInvariant(); }
public static class InventorySlotsPlugin
{
    /* PRODUCTION */
    static bool IsDedicatedServer, Primary = true, Salvage, Jewel, Reclaim, Foreign, Preserve;
    static bool Anvil;
    static bool IsPathOfValheimanCraftingWindowActive(InventoryGui gui) => Anvil;
    static bool _craftingVanillaRecipeElementsHidden, _craftingVanillaDetailHidden,
        _craftingVanillaRecipeScrollbarsHidden, _craftingVanillaPanelBackgroundsHidden, _craftingRedesignApplied;
    static List<int> CraftingVanillaPanelBackgroundStates = new();
    static int Checks, Details, Scrollbars, Backgrounds, OrderBuilds;
    static bool TrackedScrollbarRestore;
    static class Log { public static int Warnings; public static void LogWarning(string text) => Warnings++; }
    static bool IsUnityNull(object? value) => value == null;
    static bool IsCraftingPrimaryTabSelected(InventoryGui gui) => Primary;
    static bool IsPathOfValheimanSalvageTab(InventoryGui gui) => Salvage;
    static bool IsJewelcraftingCraftingRedesignTab(InventoryGui gui) => Jewel;
    static bool IsRecycleNReclaimReclaimTabActive(InventoryGui gui) => Reclaim;
    static bool IsJewelcraftingSocketTabButton(Button b) => b.Jewel;
    static bool IsInventoryClosingLayoutPending(InventoryGui gui) => false;
    static bool IsJewelcraftingSocketTabActive(InventoryGui gui) => Jewel;
    static bool TryRefreshSelectedJewelcraftingSocketRecipePair(InventoryGui gui) => true;
    static bool CanAttemptJewelcraftingSocket(InventoryGui.RecipeDataPair pair) => pair.ItemData != null;
    static bool RecipeMatchesSelectedCraftingGroup(InventoryGui.RecipeDataPair pair) => true;
    static bool RecipeMatchesCraftingSearch(InventoryGui.RecipeDataPair pair) => true;
    static bool RecipeMatchesCraftingGroup(InventoryGui.RecipeDataPair pair, CraftingRecipeGroupFilter filter) =>
        pair.Item != null && filter.Matches(pair.Item);
    static bool ShouldIncludeRecycleNReclaimRecipeInView(InventoryGui.RecipeDataPair pair) => true;
    static void SetCraftingRecipeWithStoredVariant(InventoryGui gui, int index, bool center) =>
        gui.m_selectedRecipe = index < 0 ? default : gui.m_availableRecipes[index];
    static bool ShouldPreserveForeignCraftingControls(InventoryGui gui) => Preserve;
    static void HideOwnedCraftingRedesignUi() { }
    static void UpdateMyLittleUICraftingObjectSuppression(InventoryGui? gui, bool shouldSuppress, CraftingTabAdapterState adapter) { }
    static void RestoreCraftingPanelHeightExtension(InventoryGui gui) { }
    static void RestoreCraftingStationLevelLayout(InventoryGui gui) { }
    static void RestoreJewelcraftingCraftingSocketUiForVanilla(InventoryGui gui) { }
    static void HideCraftingRedesignBottomControls(InventoryGui gui) { }
    static void SetCraftingVanillaDetailVisible(InventoryGui gui, bool visible) => Details++;
    static void SetCraftingVanillaRecipeScrollbarsVisible(InventoryGui gui, bool visible, bool restoreSuppressedOnly = false)
    { Scrollbars++; TrackedScrollbarRestore = restoreSuppressedOnly; }
    static void SetCraftingVanillaPanelBackgroundsVisible(InventoryGui gui, bool visible) {
        Backgrounds++; _craftingVanillaPanelBackgroundsHidden = false; CraftingVanillaPanelBackgroundStates.Clear();
    }
    static class CraftingController { public static void ClearHoveredRecipe() { } public static void ResetRecipeListChangeSignature() { } }
    const string CraftingRecipeGridCellNamePrefix = "InventorySlots_CraftingRecipeCell_";
    static class CraftingGrid
    {
        internal static readonly Overlay SortBoundaries = new(), FavoriteOutlines = new();
    }
    class Overlay
    {
        internal readonly Transform Child = new(new GameObject());
        internal bool Owns(Transform child) => ReferenceEquals(Child, child);
    }
    static class CraftingRecipes {
        public static List<CraftingRecipeViewEntry> View = new();
        public static Dictionary<int,int> ViewIndexByOriginal = new();
        public static Dictionary<CraftingRecipePairCacheKey, Dictionary<string, bool>> GroupMatchCache = new();
    }
    record struct CraftingRecipeViewEntry(int OriginalIndex)
    {
        public bool IsFavorite, IsVeiledRecipePreview;
        public InventoryGui.RecipeDataPair Pair;
        public SortKey SortKey = SortKey.None;
    }
    static void InvalidateCraftingRecipeView() { }
    static void ClearCraftingQueue() { }
    static List<CraftingRecipeGroupFilter> CraftingRecipeGroupFilters = new();
    static Dictionary<string, List<string>> PredefinedGroupOrders = new();
    static Dictionary<string, List<string>> PredefinedGroupDefinitions = new();
    static string NormalizeGroupId(string value) => value.ToLowerInvariant();
    static ItemData? GetCraftingRecipeItemData(InventoryGui.RecipeDataPair pair) => pair.Item;
    record struct CraftingRecipePairCacheKey(int Id) { public bool IsValid => Id > 0; }
    static CraftingRecipePairCacheKey GetCraftingRecipePairCacheKey(InventoryGui.RecipeDataPair pair) => new(pair.Item?.Id ?? 0);
    static bool ItemMatchesPredefinedGroup(ItemData item, string group) => item.Groups.Contains(group);
    static bool MatchesListedGroupMembers(ItemData item, string group) => item.Groups.Contains("listed-" + group);
    static string? GetMatchingSectionPrefab(ItemData item, string section) => item.DirectSectionPrefab;
    static bool ItemMatchesTopLevelGroup(ItemData item, string group) => item.Groups.Contains(group) ||
        group == "food" && (item.Groups.Contains("foodprep") || item.Groups.Contains("feast"));
    static bool MatchAmmoCategory(ItemData item) => item.Groups.Contains("ammo");
    static bool MatchRangedWeaponOrProjectile(ItemData item) => item.Groups.Overlaps(new[] { "bow", "arrow", "crossbow", "bolt", "bomb" });
    static bool MatchConfiguredCustomGroupInCraftingGroup(ItemData item, string group) => item.Groups.Contains("custom-" + group);
    static string? GetSpecialWeaponGroupId(ItemData item) => item.Family;
    static string? GetMeleeFamilyId(ItemData item) => item.CraftingFamily ?? item.Family;
    static void Expect(bool ok, string label) { if (!ok) throw new Exception(label); Checks++; }
    static InventoryGui Fresh() {
        IsDedicatedServer = Salvage = Jewel = Reclaim = Foreign = Preserve = false;
        Primary = true; Player.m_localPlayer = new();
        _craftingVanillaRecipeElementsHidden = _craftingVanillaDetailHidden =
            _craftingVanillaRecipeScrollbarsHidden = _craftingVanillaPanelBackgroundsHidden = false;
        var gui = new InventoryGui(); InventoryGui.instance = gui;
        gui.m_tabCraft.interactable = false;
        return gui;
    }
    static void BuildRows(InventoryGui gui, int count) {
        gui.m_availableRecipes.Clear();
        for (int i=0; i<count; i++) gui.m_availableRecipes.Add(new() { InterfaceElement = new GameObject(gui.m_recipeListRoot!.gameObject), Item = new() });
    }
    public static void Check() {
        var gui = Fresh();
        Expect(CanReuseNativeCraftingRows(gui), "Native rows can be reused for primary crafting");
        Anvil = true;
        _craftingVanillaRecipeElementsHidden = true;
        Expect(!CanReuseNativeCraftingRows(gui), "Anvil cannot reuse native rows");
        Expect(PrepareCraftingRecipeListRebuild(gui) == null && gui.m_recipeListRoot!.gameObject.activeSelf,
            "Anvil preflight leaves native recipe visibility to PoV even with stale Craft selection");
        Expect(_craftingVanillaRecipeElementsHidden, "Anvil does not restore another owner's hidden rows");
        _craftingVanillaRecipeElementsHidden = false;
        Anvil = false;
        gui.m_recipeElementPrefab = null;
        Expect(!CanReuseNativeCraftingRows(gui), "Reuse requires a recipe element prefab");
        var withoutPrefab = PrepareCraftingRecipeListRebuild(gui);
        Expect(withoutPrefab != null, "Preflight can hide the root before a recipe prefab is available");
        withoutPrefab!.SetActive(true);
        gui.m_recipeElementPrefab = new();
        // Show calls SetupCrafting before the animator activates the inventory.
        gui.m_inventoryRoot!.gameObject.SetActive(false);
        Expect(CanReuseNativeCraftingRows(gui), "Reuse checks local tab state before Show activates the hierarchy");
        var changed = PrepareCraftingRecipeListRebuild(gui);
        Expect(changed != null && !changed.activeSelf && !_craftingVanillaRecipeElementsHidden, "Preflight hides only root, not future rows");
        BuildRows(gui, 1801);
        gui.m_inventoryRoot.gameObject.SetActive(true);
        Expect(gui.m_availableRecipes.Count == 1801 && gui.m_availableRecipes.All(p => !p.InterfaceElement!.activeInHierarchy), "Native data retained; first render cannot activate native rows");
        InvalidateCraftingVanillaHiddenState(); EnsureCraftingVanillaRecipeElementsHidden(gui);
        Expect(gui.m_availableRecipes.All(p => !p.InterfaceElement!.activeSelf), "Managed redraw suppresses newly created rows");
        int calls = gui.m_availableRecipes.Sum(p => p.InterfaceElement!.SetCalls);
        gui.m_inventoryRoot.gameObject.SetActive(false);
        _craftingVanillaDetailHidden = _craftingVanillaRecipeScrollbarsHidden = _craftingVanillaPanelBackgroundsHidden = true;
        HideCraftingPanelRedesign();
        Expect(_craftingVanillaRecipeElementsHidden && !gui.m_recipeListRoot!.gameObject.activeSelf &&
            calls == gui.m_availableRecipes.Sum(p => p.InterfaceElement!.SetCalls), "Closed cleanup leaves 1801 rows untouched");
        Expect(Details == 1 && Scrollbars == 1 && TrackedScrollbarRestore && Backgrounds == 1, "Close uses tracked scrollbars and restores other native state");
        Expect(PrepareCraftingRecipeListRebuild(gui) == null, "Reopen does not claim an already hidden root");
        BuildRows(gui, 20); InvalidateCraftingVanillaHiddenState(); EnsureCraftingVanillaRecipeElementsHidden(gui);
        Expect(gui.m_availableRecipes.All(p => !p.InterfaceElement!.activeSelf), "Reopen handles replacement rows");
        Primary = false;
        Expect(!CanReuseNativeCraftingRows(gui), "Non-primary tabs cannot reuse native rows");
        Expect(PrepareCraftingRecipeListRebuild(gui) == null && !_craftingVanillaRecipeElementsHidden &&
            gui.m_recipeListRoot.gameObject.activeSelf && gui.m_availableRecipes.All(p => p.InterfaceElement!.activeSelf), "Foreign preflight restores previous suppression before its rebuild");
        foreach (string tab in new[] { "salvage", "jewel", "reclaim" }) {
            gui = Fresh(); Salvage = tab == "salvage"; Jewel = tab == "jewel"; Reclaim = tab == "reclaim";
            Expect(!CanReuseNativeCraftingRows(gui), "Special adapter cannot reuse native rows: " + tab);
            Expect(PrepareCraftingRecipeListRebuild(gui) == null && gui.m_recipeListRoot!.gameObject.activeSelf, "Special adapter is not pre-hidden: " + tab);
        }
        gui = Fresh(); gui.m_inventoryRoot!.gameObject.SetActive(false);
        var foreignTab = new Button(gui.TabRoot) { interactable = false };
        Expect(!HasActiveForeignCraftingTab(gui) && HasActiveForeignCraftingTab(gui, true), "Local tab selection works during closed Show hierarchy");
        Expect(!CanReuseNativeCraftingRows(gui), "Hidden selected foreign tab prevents native row reuse");
        Expect(PrepareCraftingRecipeListRebuild(gui) == null, "Selected foreign tab wins over stale native selection");
        foreignTab.gameObject.SetActive(false);
        Expect(!HasActiveForeignCraftingTab(gui, true), "Inactive foreign tab is ignored");
        Expect(CanReuseNativeCraftingRows(gui), "Inactive foreign tab permits native row reuse");
        foreignTab.gameObject.SetActive(true); foreignTab.Jewel = true;
        Expect(!HasActiveForeignCraftingTab(gui, true), "Existing stale Jewelcrafting selection exception remains");
        gui = Fresh(); BuildRows(gui, 2); EnsureCraftingVanillaRecipeElementsHidden(gui);
        HideCraftingPanelRedesign();
        Expect(gui.m_recipeListRoot!.gameObject.activeSelf && !_craftingVanillaRecipeElementsHidden, "Visible native handoff restores rows");
        gui = Fresh(); changed = PrepareCraftingRecipeListRebuild(gui);
        var error = new InvalidOperationException("original");
        Expect(ReferenceEquals(Finalizer(gui, changed, error), error) && changed!.activeSelf, "Failure restores exact root and preserves exception");
        gui = Fresh(); changed = PrepareCraftingRecipeListRebuild(gui);
        gui.m_recipeListRoot = new Transform(new GameObject());
        Finalizer(gui, changed, error);
        Expect(!changed!.activeSelf, "Replacement root is not touched");
        gui = Fresh(); changed = PrepareCraftingRecipeListRebuild(gui); InventoryGui.instance = new();
        Finalizer(gui, changed, error);
        Expect(!changed!.activeSelf, "Replacement GUI is not touched");
        gui = Fresh(); gui.m_recipeListRoot!.gameObject.SetActive(false);
        changed = PrepareCraftingRecipeListRebuild(gui); Finalizer(gui, changed, error);
        Expect(!gui.m_recipeListRoot.gameObject.activeSelf, "Originally hidden root stays hidden on failure");
        gui = Fresh(); changed = PrepareCraftingRecipeListRebuild(gui); changed!.ThrowOnSet = true;
        Expect(ReferenceEquals(Finalizer(gui, changed, error), error) && Log.Warnings == 1, "Cleanup failure cannot replace original exception");
        gui = Fresh(); IsDedicatedServer = true;
        Expect(!CanReuseNativeCraftingRows(gui), "No dedicated server row reuse");
        Expect(PrepareCraftingRecipeListRebuild(gui) == null, "No dedicated server UI work");
        IsDedicatedServer = false; Player.m_localPlayer = null;
        Expect(!CanReuseNativeCraftingRows(gui), "No row reuse without local player");
        Expect(PrepareCraftingRecipeListRebuild(gui) == null, "No UI mutation without local player");

        CraftingRecipeGroupFilters.AddRange(new[] {
            new CraftingRecipeGroupFilter("favorite", _ => true),
            new CraftingRecipeGroupFilter("equipment", item => item.Groups.Contains("weapon")),
            new CraftingRecipeGroupFilter("food", item => ItemMatchesTopLevelGroup(item, "food")),
            new CraftingRecipeGroupFilter("other", item => item.Groups.Contains("other")) });
        for (int bits = 0; bits < 8; bits++) {
            var item = new ItemData();
            for(int i=0; i<3; i++) if ((bits & (1<<i)) != 0) item.Groups.Add(new[] { "weapon", "food", "other" }[i]);
            string expected = CraftingRecipeGroupFilters.Where(f => f.Id != "favorite")
                .FirstOrDefault(f => f.Matches(item) && IsFirstMatchingCraftingGroup(item, f))?.Id ?? "";
            Expect(GetCraftingRecipeBigGroupId(new() { Item = item }) == expected, "Group precedence including overlapping custom matches");
        }
        Expect(GetCraftingRecipeBigGroupId(new()) == "", "Missing recipe item remains unclassified");
        var dough = new ItemData(); dough.Groups.UnionWith(new[] { "foodprep", "other" });
        Expect(GetCraftingRecipeBigGroupId(new() { Item = dough }) == "food" && !dough.Groups.Contains("food"),
            "Food preparation appears under Food in crafting and browsing without requiring edible membership");
        var overlap = new ItemData(); overlap.Groups.UnionWith(new[] { "weapon", "food", "other" });
        var pair = new InventoryGui.RecipeDataPair { Item = overlap };
        var matches = new Dictionary<string, bool> { ["equipment"] = false };
        CraftingRecipes.GroupMatchCache[GetCraftingRecipePairCacheKey(pair)] = matches;
        Expect(GetCraftingRecipeBigGroupId(pair) == "food", "Partial cache preserves prior false and resolves next missing match");
        matches.Clear(); matches["food"] = true;
        Expect(GetCraftingRecipeBigGroupId(pair) == "equipment", "Earlier uncached match wins over later cached match");
        matches["equipment"] = false; matches["food"] = false; matches["other"] = true;
        Expect(GetCraftingRecipeBigGroupId(pair) == "other" && matches.Count == 3, "Warm result preserved without cache writes");
        overlap.Id = 0;
        Expect(GetCraftingRecipeBigGroupId(pair) == "equipment", "Invalid cache key uses direct first match");
        PredefinedGroupOrders["food"] = new() { "custom", "food", "custom" };
        PredefinedGroupOrders["global"] = new() { "food", "other" };
        var orders = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        var food = new ItemData(); food.Groups.UnionWith(new[] { "custom", "food" });
        for(int i=0; i<1801; i++) GetItemPredefinedGroupRank(food, "food", 2, orders);
        Expect(OrderBuilds == 1 && orders.Count == 1 && orders["food"].SequenceEqual(new[] { "custom", "healthfood", "staminafood", "eitrfood", "other" }), "1801 recipes build one order list; section precedes global");
        Expect(GetItemPredefinedGroupRank(food, "food", 2, orders) == 0, "Custom group remains first");
        PredefinedGroupOrders["food"] = new() { "other", "food", "custom" };
        food.Groups.Add("healthfood");
        var next = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        Expect(GetItemPredefinedGroupRank(food, "food", 2, next) == 1, "Next rebuild observes changed YAML order");
        Expect(GetItemPredefinedGroupRank(food, "food", 2) == 1, "Inventory sort retains uncached path");
        Expect(GetItemPredefinedGroupRank(new(), "unknown", 4, next) == 1004, "Unmatched fallback rank retained");
        Expect(GetItemPredefinedGroupRank(null, "food", 2, next) == int.MaxValue, "Missing item fallback retained");
        PredefinedGroupOrders["melee"] = new() { "custom", "club", "spear", "dualsword", "sword" };
        var mace = new ItemData(); mace.Groups.Add("club");
        var dualMace = new ItemData { Family = "dualclub" }; dualMace.Groups.Add("club");
        Expect(GetItemPredefinedGroupRank(mace, "melee", 0) < GetItemPredefinedGroupRank(dualMace, "melee", 0),
            "Inventory sorting still places dual clubs after ordinary clubs");
        dualMace.Groups.Add("custom");
        Expect(GetItemPredefinedGroupRank(dualMace, "melee", 0) == 0, "An earlier custom group can still take precedence");
        CheckCraftingFamilyRanks();
        CheckDisplayGroups();
        CheckMixedRecipeTabs();
        CheckDividerPriorities();
        var ownedCell = new Transform(new GameObject()) { name = CraftingRecipeGridCellNamePrefix + "0" };
        var foreignChild = new Transform(new GameObject());
        var grid = new RectTransform(CraftingGrid.SortBoundaries.Child, CraftingGrid.FavoriteOutlines.Child, ownedCell, foreignChild);
        HideForeignCraftingGridChildren(grid);
        Expect(CraftingGrid.SortBoundaries.Child.gameObject.activeSelf && CraftingGrid.FavoriteOutlines.Child.gameObject.activeSelf &&
            ownedCell.gameObject.activeSelf && !foreignChild.gameObject.activeSelf,
            "Reusing the recipe grid preserves both owned overlays and cells while suppressing foreign residue");
        Console.WriteLine($"Recipe rebuild lifecycle, grouping and tab selection: {Checks} checks passed.");
    }

    static void CheckDividerPriorities()
    {
        var first = new CraftingRecipeViewEntry(0) { SortKey = new(2, 0, 5, "", 0, "Helmet") };
        var second = new CraftingRecipeViewEntry(1) { SortKey = new(2, 1, 5, "", 1, "Chest") };
        var group = CraftingRecipeSortMode.GroupThenTier;
        Expect(IsCraftingSortBoundary(first, second, group, true, true, SortDividerMode.On), "Helmet to chest splits the group in Craft and Upgrade");
        Expect(!IsCraftingSortBoundary(first, second, CraftingRecipeSortMode.TierThenGroup, true, true, SortDividerMode.On), "Same-tier equipment stays together");
        second.IsFavorite = true;
        Expect(!IsCraftingSortBoundary(first, second, group, true, true, SortDividerMode.On), "Favorites start a separate priority block");
        second.IsFavorite = false;
        second.Pair.CanCraft = true;
        Expect(!IsCraftingSortBoundary(first, second, group, true, true, SortDividerMode.On), "Availability starts a separate priority block");
        Expect(IsCraftingSortBoundary(first, second, group, false, false, SortDividerMode.On), "Reclaim and Salvage sort across availability");
        second.Pair.CanCraft = false;
        second.IsVeiledRecipePreview = true;
        Expect(!IsCraftingSortBoundary(first, second, group, true, true, SortDividerMode.On), "Veiled priority blocks suppress crossover dividers");
        Expect(IsCraftingSortBoundary(first, second, group, true, false, SortDividerMode.On), "With veiled grouping off the regular group boundary is visible");
    }

    static void CheckCraftingFamilyRanks()
    {
        PredefinedGroupOrders["melee"] = new() { "custom", "axe", "club", "sword", "shield", "spear", "knife" };
        var orders = new Dictionary<string, List<string>>();
        var families = new[] {
            ("axe", new[] { "1haxe", "battleaxe", "dualaxe" }), ("club", new[] { "1hclub", "sledge", "dualclub" }),
            ("sword", new[] { "1hsword", "greatsword", "dualsword" }), ("shield", new[] { "buckler", "standardshield", "towershield" }),
            ("spear", new[] { "standardspear", "warpike" }), ("knife", new[] { "1hknife", "dualknife" })
        };
        int previous = -1;
        foreach (var (parent, family) in families)
        {
            foreach (var id in family)
            {
                var item = new ItemData { CraftingFamily = id };
                item.Groups.Add(parent);
                int rank = GetItemPredefinedGroupRank(item, "melee", 0, orders, true);
                Expect(rank < 1000 && (previous < 0 || rank == previous + 1),
                    "A broad-only order must rank each crafting family next to its parent: " + id);
                previous = rank;
            }
        }
        PredefinedGroupDefinitions["sword"] = new() { "ModTwinBlades" };
        var extraPair = new ItemData();
        extraPair.Groups.UnionWith(new[] { "sword", "listed-dualsword" });
        var nativePair = new ItemData { CraftingFamily = "dualsword" };
        Expect(GetItemPredefinedGroupRank(extraPair, "melee", 0, orders, true) ==
               GetItemPredefinedGroupRank(nativePair, "melee", 0, orders, true), "Configured dual swords sort at the native dual-sword rank");
        PredefinedGroupDefinitions.Remove("sword");
        PredefinedGroupOrders["melee"] = new() { "sword", "tankards", "Good_Cup", "Good-Cup" };
        var direct = new ItemData { CraftingFamily = "1hsword", DirectSectionPrefab = "GOOD-CUP" };
        Expect(GetItemPredefinedGroupRank(direct, "melee", 0, craftingFamilies: true) == 5,
            "A direct entry uses its own position after three sword ranks, tankards, and the other prefab");
        var battleaxe = new ItemData { CraftingFamily = "battleaxe" };
        battleaxe.Groups.Add("axe");
        var axe = new ItemData { CraftingFamily = "1haxe" };
        axe.Groups.Add("axe");
        Expect(GetItemPredefinedGroupRank(axe, "melee", 0) == GetItemPredefinedGroupRank(battleaxe, "melee", 0),
            "Broad-only inventory order still assigns an ordinary and two-handed axe the same rank.");
        PredefinedGroupOrders["melee"] = new() { "custom", "battleaxe", "towershield", "shield", "axe", "dualaxe", "buckler" };
        orders.Clear();
        int axeRank = GetItemPredefinedGroupRank(axe, "melee", 0, orders, true);
        int battleaxeRank = GetItemPredefinedGroupRank(battleaxe, "melee", 0, orders, true);
        Expect(battleaxeRank == axeRank + 1 &&
            GetItemPredefinedGroupRank(new ItemData { CraftingFamily = "towershield" }, "melee", 0, orders, true) < axeRank,
            "Moving shield before axe moves its whole family, even with stray child names in the order.");
        var tier1 = new SortKey(1, axeRank, 0, "", 0, "Axe");
        var tier3 = new SortKey(3, battleaxeRank, 0, "", 0, "Battleaxe");
        Expect(SortKeyComparerCore.Compare(tier1, tier3, CraftingRecipeSortMode.GroupThenTier) < 0 &&
            SortKeyComparerCore.Compare(tier1, tier3, CraftingRecipeSortMode.TierThenGroup) > 0,
            "Group-first applies fixed family order, while tier-first puts the higher tier first.");
        battleaxe.Groups.Add("custom");
        Expect(GetItemPredefinedGroupRank(battleaxe, "melee", 0, orders, true) == 0,
            "An earlier custom group retains priority over a structural crafting family.");
        battleaxe.Groups.Remove("custom");
        battleaxe.Groups.Add("battleaxe");
        Expect(GetItemPredefinedGroupRank(battleaxe, "melee", 0, orders, true) == battleaxeRank,
            "An explicitly listed leaf cannot move a battleaxe ahead of its parent.");
        CraftingRecipeGroupFilters.Clear();
        CraftingRecipeGroupFilters.Add(new("melee", item => item.Groups.Contains("melee")));
        CraftingRecipeGroupFilters.Add(new("misc", item => true));
        var customSkillPair = new InventoryGui.RecipeDataPair { Item = new ItemData { Family = "dualaxe" } };
        Expect(GetCraftingRecipeBigGroupId(customSkillPair) == "melee",
            "A recognized paired weapon with a custom skill belongs to crafting's melee section.");
    }

    static void CheckDisplayGroups()
    {
        CraftingRecipeGroupFilters = CreateCraftingRecipeGroupFilters();
        Expect(CraftingRecipeGroupFilters.Select(f => f.Id).SequenceEqual(new[] {
            "favorite", "melee", "ranged", "magic", "armor", "food", "consumable", "misc"
        }), "Crafting and browser share the same buttons");
        foreach (var section in ItemGroupRegistry.Sections) PredefinedGroupOrders[section.Id] = section.Subgroups.ToList();
        int CheckItem(string expected, ItemData.ItemType type, params string[] memberships)
        {
            var item = new ItemData(); item.Groups.UnionWith(memberships); item.m_shared.m_itemType = type;
            Expect(GetDisplayItemGroupId(item) == expected && GetCraftingRecipeBigGroupId(new() { Item = item }) == expected,
                "Browser and recipe agree on " + expected + " for " + string.Join("/", memberships));
            var selectable = CraftingRecipeGroupFilters.Where(f => f.Id != "favorite" && MatchesCraftingSection(item, f) && IsFirstMatchingCraftingGroup(item, f));
            Expect(selectable.Single().Id == expected, "Only the owning rail button selects the item");
            return GetItemPredefinedGroupRank(item, expected, 1, craftingFamilies: true);
        }
        var material = ItemData.ItemType.Material;
        var other = ItemData.ItemType.Other;
        CheckItem("misc", material, "custom-misc");
        CheckItem("ranged", other, "ammo", "arrow", "ranged");
        CheckItem("ranged", other, "ammo", "bolt", "ranged");
        CheckItem("ranged", other, "bomb", "ranged");
        CheckItem("ranged", other, "ammo", "custom-ranged", "ranged");
        int valuable = CheckItem("misc", material, "valuable");
        int fish = CheckItem("misc", other, "fish", "valuable");
        int bait = CheckItem("misc", other, "ammo", "bait", "valuable");
        int ammo = CheckItem("misc", other, "ammo", "ranged", "valuable");
        int resource = CheckItem("misc", material, "material");
        int ungrouped = CheckItem("misc", other);
        Expect(valuable < fish && fish < bait && bait < ammo && ammo < resource && resource < ungrouped,
            "Misc sorts materials after ammunition and before ungrouped items");
        int mead = CheckItem("consumable", other, "mead", "consumable");
        int wort = CheckItem("consumable", material, "meadbase");
        int potion = CheckItem("consumable", other, "potion", "consumable");
        Expect(mead < wort && wort < potion, "Fermentation inputs share one ordered group with outputs and potions");
        int health = CheckItem("food", other, "food", "healthfood");
        int stamina = CheckItem("food", other, "food", "staminafood");
        int eitr = CheckItem("food", other, "food", "eitrfood");
        int feast = CheckItem("food", material, "feast");
        int prep = CheckItem("food", material, "foodprep");
        Expect(health < stamina && stamina < eitr && eitr < prep && prep < feast, "Ordinary foods sort by stat, followed by preparations then feasts");
    }

    static void CheckMixedRecipeTabs()
    {
        var gui = Fresh();
        var hammer = new object();
        var craft = new InventoryGui.RecipeDataPair { Recipe = hammer, Item = new() };
        var upgrade = new InventoryGui.RecipeDataPair { Recipe = hammer, Item = new(), ItemData = new() };
        gui.m_availableRecipes.AddRange(new[] { craft, upgrade });
        var favorite = new CraftingRecipeGroupFilter("favorite", _ => true);
        Expect(GetCraftingGroupIcon(gui, favorite) == null, "A missing station level root uses the Favorites label");
        var level = gui.m_craftingStationLevelRoot = new RectTransform();
        Expect(GetCraftingGroupIcon(gui, favorite) == null, "Without a badge image Favorites never borrows a recipe icon");
        var badge = level.Image = new Image();
        Expect(GetCraftingGroupIcon(gui, favorite) == null, "An empty badge sprite uses the Favorites label");
        badge.sprite = new Sprite();
        Expect(GetCraftingGroupIcon(gui, favorite) == badge.sprite, "Favorites uses the crafting station level star");
        badge.overrideSprite = new Sprite();
        Expect(GetCraftingGroupIcon(gui, favorite) == badge.overrideSprite, "Favorites follows the displayed station level sprite");
        foreach (bool upgradeTab in new[] { false, true })
        {
            gui.m_tabCraft.interactable = upgradeTab;
            gui.m_tabUpgrade.interactable = !upgradeTab;
            var adapter = GetCraftingTabAdapterState(gui);
            int rightIndex = upgradeTab ? 1 : 0;
            var right = gui.m_availableRecipes[rightIndex];
            var wrong = gui.m_availableRecipes[1 - rightIndex];
            Expect(ShouldIncludeRecipeInCraftingTabView(adapter, right) &&
                !ShouldIncludeRecipeInCraftingTabView(adapter, wrong), "Mixed Hammer rows must be separated by the active tab");
            var group = new CraftingRecipeGroupFilter("tools", _ => true);
            Expect(GetCraftingGroupIcon(gui, group) == right.Item!.GetIcon(), "Group icon comes from an eligible row");
            var otherGroup = new CraftingRecipeGroupFilter("other", item => item == wrong.Item);
            Expect(GetCraftingGroupIcon(gui, otherGroup) == null, "Other-tab-only row cannot supply a fallback group icon");
            CraftingRecipes.View.Clear(); CraftingRecipes.ViewIndexByOriginal.Clear();
            CraftingRecipes.View.Add(new(rightIndex)); CraftingRecipes.ViewIndexByOriginal[rightIndex] = 0;
            gui.m_selectedRecipe = wrong;
            Expect(!CanStartCraftingAction(gui), "A stale wrong-tab item cannot start a craft");
            EnsureSelectedCraftingRecipeVisible(gui, adapter);
            Expect(gui.m_selectedRecipe.Equals(right) && CanStartCraftingAction(gui), "Select the visible Hammer operation");
            if (!upgradeTab)
            {
                gui.m_selectedRecipe = new() { Recipe = hammer, ItemData = new() };
                Expect(gui.GetSelectedRecipeIndex() == 0, "Vanilla reports zero for a missing selection");
                EnsureSelectedCraftingRecipeVisible(gui, adapter);
                Expect(gui.m_selectedRecipe.Equals(right), "Native index-zero fallback cannot disguise a stale upgrade");
            }
            CraftingRecipes.View.Clear(); CraftingRecipes.ViewIndexByOriginal.Clear();
            gui.m_selectedRecipe = wrong;
            EnsureSelectedCraftingRecipeVisible(gui, adapter);
            Expect(gui.m_selectedRecipe.Recipe == null && gui.m_selectedRecipe.ItemData == null,
                "Empty filtered tab releases the opposite-tab selection");
        }

        Jewel = true;
        var socket = GetCraftingTabAdapterState(gui);
        Expect(ShouldIncludeRecipeInCraftingTabView(socket, upgrade) && !ShouldIncludeRecipeInCraftingTabView(socket, craft),
            "Socket keeps its dedicated item filter");
        Jewel = false; Salvage = true;
        Expect(ShouldIncludeRecipeInCraftingTabView(GetCraftingTabAdapterState(gui), upgrade), "Salvage keeps equipped item rows");
        Salvage = false; Reclaim = true;
        var reclaim = GetCraftingTabAdapterState(gui);
        Expect(ShouldIncludeRecipeInCraftingTabView(reclaim, upgrade) && ShouldIncludeRecipeInCraftingTabView(reclaim, craft),
            "Reclaim owns its recipe policy");
        Reclaim = false;
        new Button(gui.TabRoot) { interactable = false };
        gui.m_selectedRecipe = craft;
        Expect(GetCraftingTabAdapterState(gui).IsForeign && CanStartCraftingAction(gui),
            "Foreign tab can act even with a stale vanilla Upgrade tab button");
    }
}
public class Sprite { }
public class Image {
    public Sprite? sprite;
    private Sprite? replacement;
    public Sprite? overrideSprite { get => replacement ?? sprite; set => replacement = value; }
}
public class ItemData {
    public enum ItemType { Other, Material }
    public class SharedData { public ItemType m_itemType; }
    static int Next; public int Id = ++Next; public SharedData m_shared = new(); public HashSet<string> Groups = new();
    public string? Family, CraftingFamily, DirectSectionPrefab;
    readonly Sprite Icon = new();
    public Sprite GetIcon() => Icon;
}
public class CraftingRecipeGroupFilter {
    public string Id; public Func<ItemData, bool> Matches;
    public CraftingRecipeGroupFilter(string id, Func<ItemData,bool> matches) { Id=id; Matches=matches; }
    public CraftingRecipeGroupFilter(string id, string label, Func<ItemData,bool> matches, string iconPrefab = "") : this(id, matches) { }
    public Sprite? GetIcon() => null;
}
public class Player { public static Player? m_localPlayer = new(); }
public class InventoryGui {
    public static InventoryGui? instance;
    public GameObject? m_recipeElementPrefab = new();
    public RectTransform? m_craftingStationLevelRoot;
    public Transform? m_recipeListRoot, m_inventoryRoot, m_crafting;
    public Transform TabRoot;
    public Button m_tabCraft, m_tabUpgrade;
    public List<RecipeDataPair> m_availableRecipes = new();
    public RecipeDataPair m_selectedRecipe;
    public bool InCraftTab() => !m_tabCraft.interactable && m_tabCraft.gameObject.activeSelf;
    public bool InUpradeTab() => !m_tabUpgrade.interactable && m_tabUpgrade.gameObject.activeSelf;
    public int GetSelectedRecipeIndex() => Math.Max(0, m_availableRecipes.FindIndex(p =>
        ReferenceEquals(p.Recipe, m_selectedRecipe.Recipe) && ReferenceEquals(p.ItemData, m_selectedRecipe.ItemData)));
    public InventoryGui() {
        m_inventoryRoot = new(new GameObject()); m_crafting = new(new GameObject(m_inventoryRoot.gameObject));
        m_recipeListRoot = new(new GameObject(m_inventoryRoot.gameObject));
        TabRoot = new(new GameObject(m_inventoryRoot.gameObject));
        m_tabCraft = new(TabRoot); m_tabUpgrade = new(TabRoot);
    }
    public struct RecipeDataPair { public GameObject? InterfaceElement; public ItemData? Item, ItemData; public object? Recipe; public bool CanCraft; }
}
public class GameObject {
    public bool activeSelf = true, ThrowOnSet;
    public int SetCalls;
    public GameObject? Parent;
    public GameObject(GameObject? parent = null) { Parent = parent; }
    public bool activeInHierarchy => activeSelf && (Parent?.activeInHierarchy ?? true);
    public void SetActive(bool value) { if (ThrowOnSet) throw new Exception("destroyed"); SetCalls++; activeSelf=value; }
}
public class Transform {
    public string name = "";
    public GameObject gameObject; public Transform? parent;
    public List<Button> Buttons = new();
    public Transform(GameObject obj) { gameObject=obj; }
    public T[] GetComponentsInChildren<T>(bool includeInactive) => Buttons.Cast<T>().ToArray();
}
public class RectTransform(params Transform[] children) {
    public Image? Image;
    public bool TryGetComponent<T>(out T component) where T : class { component = (Image as T)!; return component != null; }
    public int childCount => children.Length;
    public Transform GetChild(int index) => children[index];
}
public class Button {
    public Transform transform; public GameObject gameObject => transform.gameObject;
    public bool interactable = true, Jewel;
    public Button(Transform parent) { transform=new(new GameObject(parent.gameObject)) { parent=parent }; parent.Buttons.Add(this); }
}
""";
}
