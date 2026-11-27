using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

internal static class CraftingTooltipMaterialTests
{
    internal static void Run()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "CraftingTooltipRecipeRows.cs"))) root = root.Parent;
        if (root == null) throw new DirectoryNotFoundException("InventorySlots checkout");
        string Production(string file, params string[] names)
        {
            var members = CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(root.FullName, file)))
                .GetRoot().DescendantNodes().OfType<MemberDeclarationSyntax>().ToArray();
            return string.Concat(names.Select(name => members.Single(member => member switch
            {
                MethodDeclarationSyntax method => method.Identifier.ValueText == name,
                FieldDeclarationSyntax field => field.Declaration.Variables.Any(v => v.Identifier.ValueText == name),
                _ => false
            }).ToFullString()));
        }
        var methods = Production("CraftingConstants.cs", "CraftingTooltipRecipeSlotCount", "CraftingVisibleRequirementSlots") +
            Production("CraftingTooltipRecipeRows.cs", "CraftingHoverTooltipMinBodyHeight", "CraftingHoverTooltipIconSize",
            "CraftingTooltipMaterialColumns", "GetCraftingTooltipRequirementAmount", "GetCraftingTooltipRecipeRowCount",
            "GetCraftingTooltipRecipeGridHeight", "GetCraftingTooltipRecipeRowSignature", "ConfigureCraftingTooltipRecipeRow",
            "EnsureCraftingTooltipRecipeSlot", "HideUnusedCraftingTooltipRecipeSlots",
            "LayoutCraftingHoverTooltipPanel", "GetCraftingHoverTooltipLayoutSignature") +
            Production("CraftingRequirementStrip.cs", "GetDisplayedRequirementAmount") +
            Production("CraftingTooltipRecipeRows.cs", "GetCraftFromTooltipMultiplier") +
            Production("CraftingBottomControls.cs", "GetVisibleCraftingRequirementIndices", "GetRequirementPageStart", "IsCraftingRequirementActiveForStation") +
            Production("PinnedTooltipCrafting.cs", "ShouldScrollPinnedCraftingFooter", "UpdatePinnedCraftingRecipeGrid");
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Select(path => MetadataReference.CreateFromFile(path));
        var compilation = CSharpCompilation.Create("TooltipMaterialRegression",
            new[] { CSharpSyntaxTree.ParseText(Host.Replace("/* PRODUCTION */", methods)) }, references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var stream = new MemoryStream();
        var result = compilation.Emit(stream);
        if (!result.Success) throw new Exception(string.Join("\n", result.Diagnostics));
        try { Assembly.Load(stream.ToArray()).GetType("Host")!.GetMethod("Check")!.Invoke(null, null); }
        catch (TargetInvocationException error) { throw error.InnerException!; }
    }

    // The renderer records populated slots. The production grid chooses their placement,
    // active state, amounts and station; the production footer selects its current page.
    private const string Host = """
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
public static class Host
{
    /* PRODUCTION */
    private static bool Salvage, Masked, NoCost;
    private delegate bool CraftFromRecipeRow(Player player, Recipe recipe, ItemData upgrade, int quality, int multiplier, int index,
        out int available, out int required, out bool alternative);
    private static CraftFromRecipeRow Rows;
    private static CraftFromRecipeRow GetCraftFromRecipeRows(bool noCost) => noCost ? null : Rows;
    private static int GetEffectiveCraftingCount(InventoryGui gui) => 3;
    private class RowState { public object Api; public bool ReflectionFailed; }
    private static readonly RowState CraftFromRecipeRowRuntime = new();
    private const string CraftFromRecipeRowWarning = "test";
    private static void MarkCompatReflectionFailed(RowState state, string detail, string prefix) => throw new Exception(detail);
    private static bool IsPathOfValheimanSalvageTab(InventoryGui gui) => Salvage;
    private static bool IsJewelcraftingSocketTabActive(InventoryGui gui) => false;
    private static bool ShouldHideJewelcraftingSocketRequirements(InventoryGui.RecipeDataPair pair) => false;
    private static int GetSelectedCraftingQuality(InventoryGui gui) => 1;
    private static bool IsVeiledRecipeMasked(InventoryGui.RecipeDataPair pair) => Masked;
    private static bool IsVeiledRecipeRequirementKnown(Requirement r) => r.m_resItem.name != "fish9";
    private static bool KnowsVeiledRecipeStationRequirement(Recipe recipe, int quality) => true;
    private static string GetVeiledRecipeUnknownNameText() => "?";
    private static string GetVeiledRecipeUnknownRequirementText() => "?";
    private static bool HasNoCraftCost() => NoCost;
    private static class CraftingUi
    {
        public static string HoverTooltipLayoutSignature = "", HoverTooltipSignature = "";
        public static TMP_Text HoverTooltipTopic = new(), HoverTooltipText = new(), HoverTooltipIcon;
        public static Scroll HoverTooltipTextScroll = new();
    }
    private class Scroll { public RectTransform Content = new(); public float Height, Viewport; }
    private static float GetCraftingHoverTooltipMaxPanelHeight() => 300f;
    private static bool IsUnityNull(object value) => value == null;
    private static void ApplyCraftingHoverTooltipScrollPosition() { }
    private static void HideCraftingHoverTooltipBodyScroll() { }
    private static void EnsureCraftingHoverTooltipTextScrollContent(RectTransform panel, TMP_Text body) { }
    private static float GetCraftingHoverTooltipPreferredTextHeight(TMP_Text body, float width) => body.preferredHeight;
    private static void SetTopLeftRectLayout(RectTransform parent, RectTransform rect, Vector2 pos, Vector2 size) { }
    private static void LayoutCraftingHoverTooltipTextScroll(RectTransform panel, float textWidth, float padding, float top,
        float viewportHeight, float contentHeight)
    {
        CraftingUi.HoverTooltipTextScroll.Viewport = viewportHeight;
        CraftingUi.HoverTooltipTextScroll.Height = contentHeight;
    }
    private static string GetCraftingHoverTooltipContentKey(InventoryGui.RecipeDataPair pair) => "recipe";
    private static int GetAvailableCraftingRequirementAmount(Requirement r, Recipe recipe) => r.Stock;
    private static string GetRequirementDisplayName(Requirement r) => r.m_resItem.name;
    private static string GetCraftingStationDisplayName(CraftingStation station) => station.m_name;
    private static class CraftingRequirements
    {
        public static readonly List<int> VisibleRequirementIndices = new();
    }
    private static RectTransform EnsureCraftingTooltipRecipeRow(RectTransform owner) => owner;
    private static void ConfigureCraftingTooltipRecipeSlot(RectTransform row, int index, object icon, string amount,
        bool available, float slotSize, string tooltipTopic, bool enableTooltip, Color? iconColor = null, Color? amountColor = null,
        bool stationLevel = false, GameObject prefab = null)
    {
        var slot = EnsureCraftingTooltipRecipeSlot(row, index);
        slot.gameObject.SetActive(true);
        slot.Label = tooltipTopic;
        slot.Amount = amount;
        slot.DimAmount = amountColor == Color.gray;
        slot.StationBadge = stationLevel;
        slot.LookupPrefab = enableTooltip ? prefab : null;
    }
    private static void ConfigurePathOfValheimanReturnRow(RectTransform row, InventoryGui.RecipeDataPair pair,
        float slotSize, float gap, bool tooltips)
    {
        for (int i = 0; i < 5; i++) ConfigureCraftingTooltipRecipeSlot(row, i, null, "", true, slotSize, "return", tooltips);
    }
    public static void Check()
    {
        void Expect(bool condition, string message) { if (!condition) throw new Exception(message); }
        var gui = InventoryGui.instance;
        var pair = gui.m_selectedRecipe;
        var recipe = pair.Recipe;
        var materials = Enumerable.Range(1, 9).Select(n => new Requirement { m_resItem = new ItemDrop { name = "fish" + n } }).ToArray();
        var row = new RectTransform();
        foreach (int count in new[] { 9, 0, 1, 4, 5, 8, 9 })
        {
            recipe.m_resources = materials.Take(Math.Min(2, count)).Concat(new Requirement[] { null, new(),
                new() { m_resItem = new(), Amount = 0 }, new() { m_resItem = new(), m_upgraderResource = true } })
                .Concat(materials.Take(count).Skip(2)).ToArray();
            int rows = Math.Max(1, (count + 3) / 4);
            GetCraftingTooltipRecipeRowSignature(pair, out int measuredRows);
            Expect(measuredRows == rows, "Filtered material row count " + count);
            float height = ConfigureCraftingTooltipRecipeRow(row, pair, new Vector2(3, 4), 20f, 3f);
            Expect(height == 20 * rows + 3 * (rows - 1) && row.sizeDelta == new Vector2(112, height), "Wrapped dimensions " + count);
            var station = row.Children.Single(c => c.Label == "bench" && c.gameObject.activeSelf);
            Expect(station.LookupPrefab == Player.m_localPlayer.GetCurrentCraftingStation().gameObject, "Station lookup uses the station prefab");
            Expect(station.anchoredPosition == new Vector2(92, height - 20), "Station stays in top-right cell");
            Expect(station.StationBadge && station.Amount == "1" && row.Children.Count(c => c.StationBadge) == 1,
                "Only the required station shows its required level");
            for (int i = 0; i < count; i++)
            {
                var cell = row.Children.Single(c => c.Label == materials[i].m_resItem.name && c.gameObject.activeSelf);
                Expect(cell.LookupPrefab == materials[i].m_resItem.gameObject, "Ingredient lookup follows the displayed ingredient after reuse");
                Expect(cell.anchoredPosition == new Vector2((i % 4) * 23, height - 20 - (i / 4) * 23), "Position of material " + (i + 1));
            }
        }
        string old = GetCraftingTooltipRecipeRowSignature(pair, out _);
        materials[8].Stock = 7;
        Expect(old != GetCraftingTooltipRecipeRowSignature(pair, out _), "Last-row stock invalidates visual signature");
        ConfigureCraftingTooltipRecipeRow(row, pair, default, 20f, 3f);
        Expect(row.Children.Single(c => c.Label == "fish9").Amount == "7/1", "Last-row amount refresh");
        Masked = true;
        ConfigureCraftingTooltipRecipeRow(row, pair, default, 20f, 3f);
        Expect(row.Children.Single(c => c.Label == "?").LookupPrefab == null && row.Children.Single(c => c.Label == "?").Amount == "?" &&
            !GetCraftingTooltipRecipeRowSignature(pair, out _).Contains("fish9"), "Unknown last-row material stays masked");
        Masked = false;
        string paid = GetCraftingTooltipRecipeRowSignature(pair, out _);
        NoCost = true;
        Expect(paid != GetCraftingTooltipRecipeRowSignature(pair, out _), "No-cost mode invalidates missing-material colours");
        NoCost = false;
        for (int tick = 0; tick < 4; tick++)
        {
            Time.fixedTime = tick;
            Expect(GetVisibleCraftingRequirementIndices(gui).Select(i => recipe.m_resources[i]).SequenceEqual(materials.Skip((tick % 3) * 4).Take(4)), "Footer page at " + tick);
        }
        bool alternative = true;
        int quoted = 0;
        var quotedPair = pair;
        int expectedMultiplier = 3;
        Rows = (Player player, Recipe queried, ItemData upgrade, int quality, int multiplier, int index,
            out int available, out int required, out bool other) =>
        {
            Expect(queried == quotedPair.Recipe && upgrade == quotedPair.ItemData &&
                quality == (upgrade?.m_quality + 1 ?? 1) && multiplier == expectedMultiplier, "Exact recipe price context");
            if (Masked && queried.m_resources[index].m_resItem.name == "fish9") throw new Exception("Masked row queried");
            available = 0; required = 4 * multiplier; other = alternative;
            if (index != Array.IndexOf(queried.m_resources, materials[8])) return false;
            quoted++;
            return true;
        };
        string alt = GetCraftingTooltipRecipeRowSignature(pair, out _);
        ConfigureCraftingTooltipRecipeRow(row, pair, default, 20f, 3f);
        var quotedCell = row.Children.Single(c => c.Label == "fish9");
        Expect(quoted == 2 && quotedCell.Amount == "0/12" && quotedCell.DimAmount, "Quoted zero, batch and alternative colour survive row filtering");
        alternative = false;
        Expect(alt != GetCraftingTooltipRecipeRowSignature(pair, out _), "Alternative changes invalidate the same-count tooltip");
        Masked = true;
        GetCraftingTooltipRecipeRowSignature(pair, out _);
        ConfigureCraftingTooltipRecipeRow(row, pair, default, 20f, 3f);
        Masked = false;
        quotedPair = new InventoryGui.RecipeDataPair { Recipe = recipe, ItemData = new ItemData { m_quality = 2 } };
        expectedMultiplier = 1;
        ConfigureCraftingTooltipRecipeRow(row, quotedPair, default, 20f, 3f);
        Expect(row.Children.Single(c => c.Label == "fish9").Amount == "0/4", "Pinned upgrade prices its own target");
        Rows = null;
        recipe.m_resources = new[] { materials[0], null, materials[0] };
        Expect(GetVisibleCraftingRequirementIndices(gui).SequenceEqual(new[] { 0, 2 }), "Repeated requirements retain original row indices");
        recipe.m_resources = materials.Take(1).ToArray();
        ConfigureCraftingTooltipRecipeRow(row, pair, default, 20f, 3f);
        Expect(row.Children.Count(c => c.gameObject.activeSelf) == 5 && row.sizeDelta.y == 20, "Reused grid clears wrapped slots");
        recipe.m_resources = materials;
        ConfigureCraftingTooltipRecipeRow(row, pair, default, 20f, 3f);
        Salvage = true;
        pair.ItemData = new();
        GetCraftingTooltipRecipeRowSignature(pair, out int salvageRows);
        Expect(salvageRows == 1, "Salvage preview retains a single return row");
        ConfigureCraftingTooltipRecipeRow(row, pair, default, 20f, 3f);
        Expect(row.Children.Count(c => c.gameObject.activeSelf) == 5 && row.sizeDelta.y == 20, "Salvage clears old material rows");
        Expect(!row.Children.Any(c => c.StationBadge), "Salvage returns clear the previous station badge");
        var panel = new RectTransform();
        CraftingUi.HoverTooltipText.preferredHeight = 75f;
        LayoutCraftingHoverTooltipPanel(panel, row, 410f, 100f, 8f, true, true, false);
        Expect(row.parent == panel && panel.sizeDelta.y == 233f, "Ordinary hover grid stays below text");
        LayoutCraftingHoverTooltipPanel(panel, row, 410f, 500f, 8f, true, true, false);
        var scroll = CraftingUi.HoverTooltipTextScroll;
        Expect(row.parent == scroll.Content && panel.sizeDelta.y == 300f && scroll.Height == 583f &&
            scroll.Height > scroll.Viewport, "An oversized hover grid is reachable inside the scrolling content");
        LayoutCraftingHoverTooltipPanel(panel, row, 410f, 0f, 8f, false, false, false);
        Expect(panel.sizeDelta.y == 44f && row.parent == panel, "Title-only hover releases the grid's space");
        var pin = new PinnedTooltipPanelUiCache();
        Salvage = false;
        Expect(UpdatePinnedCraftingRecipeGrid(pin, pair) && pin.CraftingRecipeGridHeight == 178f &&
            !UpdatePinnedCraftingRecipeGrid(pin, pair), "Pinned grid uses its real height and reuses unchanged cells");
        materials[8].Stock++;
        Expect(UpdatePinnedCraftingRecipeGrid(pin, pair) && pin.CraftingFooter.Children.Single(c => c.Label == "fish9").Amount == "8/1",
            "An already open pin refreshes the final material's stock without a text change");
        Expect(!ShouldScrollPinnedCraftingFooter(600f, 402f) && !ShouldScrollPinnedCraftingFooter(576f, 402f) &&
            ShouldScrollPinnedCraftingFooter(600f, 464f), "Pinned material grid scrolls after exceeding the available space");
        Console.WriteLine("Crafting tooltip materials passed (0/1/4/5/8/9, filtering, station, stock, reuse, salvage, footer pages, hover and pin layout).");
    }
}
public class InventoryGui
{
    public static InventoryGui instance = new(); public RecipeDataPair m_selectedRecipe = new();
    public class RecipeDataPair { public Recipe Recipe = new(); public ItemData ItemData; }
}
public class Recipe
{
    public Requirement[] m_resources; public bool m_requireOnlyOneIngredient;
    public CraftingStation GetRequiredStation(int quality) => Player.m_localPlayer.GetCurrentCraftingStation();
    public int GetRequiredStationLevel(int quality) => 1;
}
public class Requirement { public ItemDrop m_resItem; public int Stock, Amount = 1; public bool m_upgraderResource; public int GetAmount(int quality) => Amount; }
public class ItemDrop { public string name; public GameObject gameObject = new(); public ItemData m_itemData = new(); }
public class ItemData { public int m_quality = 1; public object GetIcon() => this; public Shared m_shared = new(); public class Shared { public string m_name; } }
public class CraftingStation { public bool m_upgrader; public GameObject gameObject = new(); public string m_name = "bench"; public object m_icon = new(); public int GetLevel() => 1; }
public class Player { public static Player m_localPlayer = new(); private readonly CraftingStation station = new(); public CraftingStation GetCurrentCraftingStation() => station; public bool IsKnownMaterial(string name) => true; }
public static class Mathf
{
    public static int Max(int a, int b) => Math.Max(a, b);
    public static float Max(float a, float b) => Math.Max(a, b);
    public static float Min(float a, float b) => Math.Min(a, b);
    public static int CeilToInt(float f) => (int)Math.Ceiling(f);
}
public static class Screen { public static int width = 1920, height = 1080; }
public enum TextAlignmentOptions { MidlineLeft, Center }
public class TMP_Text
{
    public RectTransform rectTransform = new(); public GameObject gameObject => rectTransform.gameObject;
    public float preferredHeight; public TextAlignmentOptions alignment;
    public void ForceMeshUpdate(bool ignoreActiveState, bool forceTextReparsing) { }
}
public static class Time { public static float fixedTime; }
public record struct Vector2(float x, float y) { public static Vector2 zero => default; }
public record struct Vector3 { public static Vector3 one => default; }
public record struct Quaternion { public static Quaternion identity => default; }
public record struct Color(int Value) { public static Color black => new(0); public static Color white => new(1); public static Color gray => new(2); }
public class Image { }
public class PinnedTooltipPanelUiCache { public RectTransform CraftingFooter = new(); public float CraftingRecipeGridHeight; public string CraftingRecipeSignature; }
public class GameObject
{
    private string name; public bool activeSelf;
    public GameObject(string name = "", params Type[] components) => this.name = name;
    public T GetComponent<T>() => (T)(object)new RectTransform { name = name, gameObject = this };
    public void SetActive(bool active) => activeSelf = active;
}
public class RectTransform
{
    public bool DimAmount; public string name, Label, Amount; public bool StationBadge; public GameObject gameObject = new(), LookupPrefab;
    public enum Axis { Horizontal, Vertical }
    public void SetSizeWithCurrentAnchors(Axis axis, float size) { }
    public RectTransform parent;
    public void SetParent(RectTransform p, bool stay) { parent?.Children.Remove(this); parent = p; p.Children.Add(this); }
    public Vector2 anchorMin, anchorMax, pivot, anchoredPosition, sizeDelta; public Vector3 localScale; public Quaternion localRotation;
    public List<RectTransform> Children = new(); public int childCount => Children.Count;
    public RectTransform GetChild(int i) => Children[i];
}
""";
}
