using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

internal static class CraftingCellLayerTests
{
    internal static void Run()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "CraftingListView.cs"))) root = root.Parent;
        if (root == null) throw new DirectoryNotFoundException("InventorySlots checkout");
        IEnumerable<MethodDeclarationSyntax> Methods(string file) => CSharpSyntaxTree.ParseText(
            File.ReadAllText(Path.Combine(root.FullName, file))).GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>();
        string members = string.Concat(Methods("CraftingListView.cs")
            .Where(m => m.Identifier.ValueText is "ConfigureCraftingListRow" or "MeasureCraftingListDetailHeader")
            .Select(m => m.ToFullString()));
        members += Methods("CraftingTabAdapter.cs").Single(m => m.Identifier.ValueText == "GetCraftingRecipeDisplayName").ToFullString();
        members += Methods("CraftingRecipeGridAvailability.cs").Single().ToFullString();
        foreach (string name in new[] { "RestoreCraftingRecipeCellIconLayer", "ConfigureCraftingRecipeCellAmountText",
            "ConfigureCraftingRecipeCellQualityText", "ConfigureCraftingRecipeCellText", "ConfigureCraftingRecipeGridName",
            "EnsureCraftingRecipeCellName", "ConfigureCraftingRecipeCellIcon", "UpdateCraftingRecipeIconImage", "ConfigureCraftingRecipePinnedTooltipMarker" })
            members += Methods("CraftingGridInteraction.cs").Single(m => m.Identifier.ValueText == name).ToFullString();
        members += string.Concat(Methods("UiLayout.cs").Where(m => m.Identifier.ValueText is "SetRectLayout" or "SetTopLeftRectLayout")
            .Select(m => m.ToFullString()));
        var grid = CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(root.FullName, "CraftingGridInteraction.cs"))).GetRoot();
        members += grid.DescendantNodes().OfType<FieldDeclarationSyntax>()
            .Single(f => f.Declaration.Variables.Any(v => v.Identifier.ValueText == "CraftingGridNameHeight")).ToFullString();
        var configure = grid.DescendantNodes().OfType<MethodDeclarationSyntax>()
            .Single(m => m.Identifier.ValueText == "ConfigureCraftingRecipeCell");
        var captionDispatch = configure.Body!.Statements.OfType<IfStatementSyntax>()
            .Single(s => s.Statement.ToString().Contains("ConfigureCraftingListRow(")).ToFullString();
        // Count entries into the drawing portion of the actual binder. Its rendering is exercised below.
        var beforeDrawing = configure.Body.Statements.TakeWhile(s => !s.ToString().StartsWith("float cellSpace ="));
        members += configure.WithBody(SyntaxFactory.Block(beforeDrawing.Append(SyntaxFactory.ParseStatement("Paints++;"))
            .Append(configure.Body.Statements.Last()))).ToFullString();
        var states = CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(root.FullName, "InventorySlotsModels.cs")))
            .GetRoot().DescendantNodes().OfType<ClassDeclarationSyntax>().Single(c => c.Identifier.ValueText == "CraftingRecipeGridCell")
            .Members.OfType<RecordDeclarationSyntax>();
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Select(path => MetadataReference.CreateFromFile(path));
        var compilation = CSharpCompilation.Create("CraftingCellLayerRegression",
            new[] { CSharpSyntaxTree.ParseText(Host.Replace("/* PRODUCTION */", members).Replace("/* CAPTION DISPATCH */", captionDispatch)
                .Replace("/* DISPLAY STATE */", string.Concat(states.Select(s => s.ToFullString())))) }, references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
        using var stream = new MemoryStream();
        var result = compilation.Emit(stream);
        if (!result.Success) throw new Exception(string.Join("\n", result.Diagnostics));
        try { Assembly.Load(stream.ToArray()).GetType("CellHost")!.GetMethod("Run")!.Invoke(null, null); }
        catch (TargetInvocationException error) { throw error.InnerException!; }
    }

    // The production label dispatch, names and rect layouts run against a managed
    // model of the cell hierarchy. Unity font measurements aren't simulated.
    private const string Host = """
using System;
using System.Collections.Generic;
using System.Linq;
using Sprite = object;
using TMP_FontAsset = object;
using Material = object;
using Button = object;
public static class CellHost
{
    /* PRODUCTION */
    private const float CraftingListWidth = 200f;
    private const string CraftingRecipeStyleButtonName = "style";
    private static void ApplyDefaultFontAsset(TMP_Text text) { }
    private static bool IsUnityNull(object? value) => value == null;
    private static bool IsVeiledRecipeMasked(InventoryGui.RecipeDataPair pair) => pair.Masked;
    private static string GetVeiledRecipeUnknownNameText() => "concealed";
    private static CraftingTabAdapterState GetCraftingTabAdapterState(InventoryGui gui) => gui.Adapter;
    private static RectTransform CreateTextRect(string name, Transform parent, out TMP_Text label)
    {
        var rect = new RectTransform(name, parent);
        label = rect.GetComponent<TMP_Text>()!;
        return rect;
    }
    private static object GetCraftingRecipeIcon(InventoryGui.RecipeDataPair pair) => pair.Recipe!;
    private static int Checks;
    private static int Paints, _uiLocalizationVersion;
    private static bool _craftingListViewActive;
    private static readonly Color CraftingRecipeSelectedBackgroundColor = new(0,0,1), CraftingRecipeUnavailableBackgroundColor = Color.black;
    private static Color GetCraftingRecipeCraftableBackgroundColor() => Color.white;
    private static int GetCraftingRecipeGridDimension() => 8;
    private static class CraftingRecipes { internal static readonly List<CraftingRecipeViewEntry> View = new(); }
    private record CraftingRecipeViewEntry(int OriginalIndex, InventoryGui.RecipeDataPair Pair);
    private static int GetCraftingRecipeGridCapacity() => 64;
    private static bool MaskingApi;
    private static int ActionReads, IntegrationReads;
    private static bool TryGetVeiledRecipesApi(out object? api) { IntegrationReads++; api = null; return MaskingApi; }
    private static bool IsCraftingRecipeActionAvailable(InventoryGui.RecipeDataPair pair, int index, CraftingTabAdapterState adapter)
    {
        ActionReads++;
        return pair.CanCraft && !pair.Masked;
    }
    private static string GetCraftingRecipeCellAmountText(InventoryGui gui, InventoryGui.RecipeDataPair pair) => pair.Recipe!.m_amount.ToString();
    private static string GetCraftingRecipeVneiItemToken(InventoryGui.RecipeDataPair pair) => pair.Recipe!.m_item!.m_itemData.m_shared.m_name;
    private static string GetCraftingRecipeVneiDisplayText(InventoryGui.RecipeDataPair pair, string topic) => topic;
    private static string GetVeiledRecipeUnknownDescriptionText() => "hidden";
    private static CraftingRecipeGridCell.FoodAppearance GetCraftingRecipeFoodAppearance(InventoryGui gui, Image? source,
        InventoryGui.RecipeDataPair pair, bool masked) => default;
    private static int GetCraftingRecipeVariantCount(InventoryGui.RecipeDataPair pair) => 1;
    private static class TooltipUi { internal static object? DefaultFontAsset, DefaultFontMaterial; }
    private static void CheckWarmGrid()
    {
        var cells = Enumerable.Range(0,64).Select(_ => new CraftingRecipeGridCell()).ToArray();
        var pairs = Enumerable.Range(0,64).Select(_ => new InventoryGui.RecipeDataPair()).ToArray();
        int Draw()
        {
            int before = Paints;
            for (int i = 0; i < pairs.Length; i++)
                ConfigureCraftingRecipeCell(InventoryGui.instance, cells[i], pairs[i], i, i, false, false, default, true, null, default);
            return Paints - before;
        }
        Check(Draw() == 64 && Draw() == 0, "Warm 8x8 grid skips every cell write");
        cells[5].Go.SetActive(false);
        Check(Draw() == 0 && cells[5].Go.activeSelf, "Identical hidden cell returns with its binding intact");
        pairs[1].Masked = true;
        pairs[2].Recipe!.m_amount++;
        pairs[3].CanCraft = true;
        pairs[4].Recipe!.m_item!.m_itemData.m_shared.m_name = "changed in place";
        pairs[5] = new();
        Check(Draw() == 5 && Draw() == 0, "Mask, amount, availability, label and replacement at the same index repaint only changed cells");
        _craftingListViewActive = true; Draw(); _craftingListViewActive = false;
        Check(Draw() == 64 && Draw() == 0, "List layout invalidates each recycled grid binding");
        _uiLocalizationVersion++;
        Check(Draw() == 64, "Language changes invalidate the full visible grid");
    }
    private static void CheckAvailability()
    {
        for (int i = 0; i < 66; i++)
            CraftingRecipes.View.Add(new(i, new() { CanCraft = true }));
        int Page(int start, CraftingTabAdapterState adapter = default) => GetCraftingRecipeGridAvailabilityHash(InventoryGui.instance, start, adapter);
        int initial = Page(0);
        Check(IntegrationReads == 1 && ActionReads == 0, "Ordinary 64-cell page checks for the masking API only once");
        var last = CraftingRecipes.View[63].Pair;
        last.Recipe!.m_enabled = false;
        Check(Page(0) != initial, "Changes to the final visible recipe are observed immediately");
        last.Recipe.m_enabled = true;
        last.CanCraft = false;
        Check(Page(0) != initial, "Craftability changes are observed without an action override");
        MaskingApi = true;
        int tail = Page(64);
        CraftingRecipes.View[65].Pair.Masked = true;
        Check(tail != Page(64) && ActionReads == 4, "Veiled masking is read for each occupied slot on a partial page");
        MaskingApi = false;
        Page(64, new(true, false));
        int reads = IntegrationReads;
        Page(66);
        Check(ActionReads == 6 && IntegrationReads == reads, "External actions stay live and empty pages need no availability checks");
    }
    private static void Check(bool value, string name) { if (!value) throw new Exception(name); Checks++; }
    private static void Grid(CraftingRecipeGridCell cell)
    {
        RestoreCraftingRecipeCellIconLayer(cell);
        ConfigureCraftingRecipeCellAmountText(cell.Amount, "10", 64f, false);
        ConfigureCraftingRecipeCellQualityText(cell.Quality, "2", 64f);
        LayoutCaption(cell, new(), 64f, false, false);
    }
    private static void LayoutCaption(CraftingRecipeGridCell cell, InventoryGui.RecipeDataPair pair, float cellSize,
        bool _craftingListViewActive, bool showName)
    {
        var adapter = InventoryGui.instance.Adapter;
        string? caption = showName ? GetCraftingRecipeDisplayName(pair, false, adapter) : null;
        bool actionAvailable = true;
        /* CAPTION DISPATCH */
    }
    private static void AboveIcon(CraftingRecipeGridCell cell, string label) => Check(
        cell.Icon!.rectTransform.GetSiblingIndex() < cell.Amount!.rectTransform.GetSiblingIndex() &&
        cell.Icon.rectTransform.GetSiblingIndex() < cell.Quality!.rectTransform.GetSiblingIndex(), label);
    public static void Run()
    {
        CheckAvailability();
        CheckWarmGrid();
        CheckNames();
        CheckGridLabelLayout();
        CheckLongRecipeNames();
        var icon = new CraftingRecipeGridCell().Icon!;
        foreach (bool canCraft in new[] { false, true })
        {
            var entry = new InventoryGui.RecipeDataPair { CanCraft = canCraft, Masked = true };
            ConfigureCraftingRecipeCellIcon(icon, entry, 64f);
            Check(icon.color == Color.black, "Veiled entries keep their silhouette regardless of craftability");
            entry.Masked = false;
            ConfigureCraftingRecipeCellIcon(icon, entry, 64f);
            Check(icon.color == Color.white, "Revealed entries restore the full sprite color on a reused icon");
        }
        var cell = new CraftingRecipeGridCell();
        string NonIconOrder() => string.Join(",", cell.Rect.Children.Where(c => c != cell.Icon!.rectTransform).Select(c => c.name));
        var original = cell.Rect.Children.ToArray();
        Grid(cell); AboveIcon(cell, "New grid places numbers over icon");
        Check(Transform.Writes == 0 && original.SequenceEqual(cell.Rect.Children), "Normal grid needs no sibling writes");
        var pair = new InventoryGui.RecipeDataPair();
        for (int cycle = 0; cycle < 3; cycle++)
        {
            ConfigureCraftingListRow(cell, pair, 30f + cycle, cycle % 2 == 0);
            AboveIcon(cell, "List resizing must not raise icon over numeric labels");
            Check(!cell.Amount!.gameObject.activeSelf && !cell.Quality!.gameObject.activeSelf, "List hides numeric overlays");
            string before = NonIconOrder();
            Grid(cell); AboveIcon(cell, "Grid reuse preserves numeric layering");
            Check(cell.Amount.gameObject.activeSelf && cell.Amount.text == "10" && cell.Quality.gameObject.activeSelf && cell.Quality.text == "2", "Grid restores quantity and quality");
            Check(NonIconOrder() == before, "Grid does not reorder badges, buttons or labels");
        }
        cell.Icon!.rectTransform.SetAsLastSibling();
        cell.Amount!.gameObject.SetActive(false); cell.Quality!.gameObject.SetActive(false);
        string otherOrder = NonIconOrder();
        bool[] otherActive = cell.Rect.Children.Where(c => c != cell.Icon.rectTransform).Select(c => c.gameObject.activeSelf).ToArray();
        int writes = Transform.Writes;
        RestoreCraftingRecipeCellIconLayer(cell); AboveIcon(cell, "Legacy raised icon repaired against inactive labels");
        Check(Transform.Writes == writes + 1, "Repair moves only the icon once");
        Check(NonIconOrder() == otherOrder && otherActive.SequenceEqual(cell.Rect.Children.Where(c => c != cell.Icon.rectTransform).Select(c => c.gameObject.activeSelf)), "Repair preserves other order and visibility");
        Grid(cell); Grid(cell); Check(Transform.Writes == writes + 1, "Repeated grid refresh leaves correct order alone");
        cell.Icon.rectTransform.SetAsLastSibling(); cell.Amount = null;
        RestoreCraftingRecipeCellIconLayer(cell);
        Check(cell.Icon.rectTransform.GetSiblingIndex() < cell.Quality!.rectTransform.GetSiblingIndex(), "Quality alone is protected");
        var foreign = new RectTransform("foreign", null);
        cell.Quality.rectTransform.SetParent(foreign, false);
        writes = Transform.Writes;
        RestoreCraftingRecipeCellIconLayer(cell);
        Check(Transform.Writes == writes, "Foreign label hierarchy is not changed");
        cell.Icon.rectTransform.SetParent(foreign, false); RestoreCraftingRecipeCellIconLayer(cell);
        cell.Icon = null; RestoreCraftingRecipeCellIconLayer(cell);
        Check(Transform.Writes == writes, "Missing or reparented icon is ignored");
        Console.WriteLine($"Crafting cell layering: {Checks} checks passed (production layout, managed sibling model; no Unity rendering).");
    }
    private static void CheckNames()
    {
        var pair = new InventoryGui.RecipeDataPair();
        pair.Recipe!.m_item!.m_itemData.m_shared.m_name = "snowball";
        pair.Recipe.m_amount = 10;
        Check(GetCraftingRecipeDisplayName(pair, includeAmount:false) == "loc-snowball", "Grid name is localized without batch count");
        Check(GetCraftingRecipeDisplayName(pair) == "loc-snowball x10", "List retains batch count");
        pair.ItemData = new ItemData { m_stack = 7 };
        pair.ItemData.m_shared.m_name = "wood";
        pair.ItemData.m_shared.m_maxStackSize = 50;
        foreach (var adapter in new[] { new CraftingTabAdapterState(true, false), new CraftingTabAdapterState(false, true) })
        {
            Check(GetCraftingRecipeDisplayName(pair, false, adapter) == "loc-wood", "Reclaim and Salvage caption uses localized input item");
            Check(GetCraftingRecipeDisplayName(pair, true, adapter) == "loc-wood x7", "Reclaim and Salvage list retains input stack size");
            pair.Masked = true;
            Check(GetCraftingRecipeDisplayName(pair, false, adapter) == "concealed", "Veiled row hides real target name");
            pair.Masked = false;
        }
        pair.Recipe = null;
        Check(GetCraftingRecipeDisplayName(pair, false) == "", "Missing recipe clears a reused label");
    }
    private static void CheckGridLabelLayout()
    {
        var pair = new InventoryGui.RecipeDataPair();
        pair.Recipe!.m_amount = 10;
        pair.Recipe.m_item!.m_itemData.m_shared.m_name = "snowball";
        var cell = new CraftingRecipeGridCell();
        var pin = (RectTransform)cell.Rect.Find("pin")!;
        foreach (var cellSize in new[] { 64f, 136f }) // Actual 8- and 4-column sizes
        {
            LayoutCaption(cell, pair, cellSize, false, true);
            ConfigureCraftingRecipeCellIcon(cell.Icon, pair, cellSize, CraftingGridNameHeight);
            ConfigureCraftingRecipeCellAmountText(cell.Amount, "10", cellSize, true);
            ConfigureCraftingRecipeCellQualityText(cell.Quality, "2", cellSize);
            ConfigureCraftingRecipePinnedTooltipMarker(pin, cellSize, CraftingGridNameHeight);
            var name = cell.Name!;
            Check(name.gameObject.activeSelf && name.text == "loc-snowball" && name.enableAutoSizing &&
                name.textWrappingMode == TextWrappingModes.NoWrap && name.maxVisibleLines == 1 && name.overflowMode == TextOverflowModes.Truncate &&
                !name.raycastTarget && name.rectTransform.sizeDelta.y == CraftingGridNameHeight && name.fontSizeMin >= 10f,
                "Grid uses one localized noninteractive line with a readable minimum size");
            Check(cell.Amount!.text == "×10" && cell.Amount.alignment == TextAlignmentOptions.TopLeft &&
                cell.Amount.enableAutoSizing && cell.Amount.fontSizeMax <= 24f &&
                cell.Quality!.alignment == TextAlignmentOptions.TopRight, "Stack count and quality keep distinct corners");
            var icon = cell.Icon!.rectTransform;
            float iconBottom = cellSize * icon.anchorMin.y + icon.anchoredPosition.y - icon.pivot.y * icon.sizeDelta.y;
            Check(iconBottom >= CraftingGridNameHeight - .001f && pin.anchoredPosition.y >= CraftingGridNameHeight, "Icon and pin clear caption");
            float pinWithName = pin.anchoredPosition.y;
            float iconWithName = icon.sizeDelta.y;
            name.overflowMode = TextOverflowModes.Ellipsis; // List must reset the overflow mode on a reused label.
            LayoutCaption(cell, pair, cellSize / 2f, true, false);
            Check(cell.Name == name && name.text == "loc-snowball x10" && name.enableAutoSizing &&
                name.maxVisibleLines == 2 && name.overflowMode == TextOverflowModes.Truncate && name.fontSizeMin == 10f && name.fontSizeMax == 14f &&
                name.textWrappingMode == TextWrappingModes.Normal && name.alignment == TextAlignmentOptions.MidlineLeft,
                "Switching to List restores two-line auto-sizing and one output count");
            Grid(cell);
            ConfigureCraftingRecipeCellIcon(cell.Icon, pair, cellSize, 0f);
            ConfigureCraftingRecipePinnedTooltipMarker(pin, cellSize, 0f);
            Check(!name.gameObject.activeSelf && cell.Amount.text == "10" && cell.Amount.alignment == TextAlignmentOptions.Bottom,
                "Unnamed grid restores centered quantity");
            Check(pin.anchoredPosition.y == pinWithName - CraftingGridNameHeight && icon.sizeDelta.y > iconWithName,
                "Disabling names at the same zoom restores pin and icon size");
            Check(cell.Rect.Children.Count(c => c.name == "Name") == 1, "Grid and List reuse one caption object");
            pair.Masked = true;
            LayoutCaption(cell, pair, cellSize, false, true);
            ConfigureCraftingRecipeCellAmountText(cell.Amount, "", cellSize, true);
            Check(name.text == "concealed" && !cell.Amount.gameObject.activeSelf,
                "Rebinding a masked entry clears the revealed name and count");
            pair.Masked = false;
        }
    }
    private static void CheckLongRecipeNames()
    {
        const string itemName = "발효되지 않은 벌꿀주: 가벼운 발걸음";
        var pair = new InventoryGui.RecipeDataPair();
        pair.Recipe!.m_item!.m_itemData.m_shared.m_name = itemName;
        var cell = new CraftingRecipeGridCell();
        pair.Recipe.m_amount = 10;
        ConfigureCraftingListRow(cell, pair, 39f, true);
        Check(cell.Name!.text == $"loc-{itemName} x10", "Craft preserves the complete localized name and count");
        pair.Recipe.m_amount = 1;
        pair.ItemData = new ItemData { m_quality = 3 };
        ConfigureCraftingListRow(cell, pair, 39f, true);
        Check(cell.Name.text == $"loc-{itemName} <color=#ffcc66>3</color>", "Upgrade preserves the complete name and quality");
        pair.Masked = true;
        ConfigureCraftingListRow(cell, pair, 39f, false);
        Check(cell.Name.text == "concealed", "A masked list entry reveals neither name nor quality");

        var title = new TMP_Text(new RectTransform("Title", null)) { text = itemName };
        float measuredHeight = 24f;
        float measuredWidth = 0f;
        title.Measure = (value, width, height) =>
        {
            Check(value == itemName && height == 0f, "Measure the complete title without a height cap");
            measuredWidth = width;
            return new Vector2(width, measuredHeight);
        };
        var standard = MeasureCraftingListDetailHeader(title, 360f, 550f, false, false);
        Check(measuredWidth == standard.TitleWidth && standard.BodyTop == 76f && !standard.ScrollHeader,
            "A short title keeps its original header and body position");
        var withStyle = MeasureCraftingListDetailHeader(title, 360f, 550f, true, true);
        Check(withStyle.GemsTop == 96f && withStyle.BodyTop == 128f, "The style button and gems have separate space");
        measuredHeight = 103.25f;
        var wrapped = MeasureCraftingListDetailHeader(title, 300f, 550f, true, true);
        Check(measuredWidth == wrapped.TitleWidth && measuredWidth < standard.TitleWidth && wrapped.TitleHeight >= measuredHeight &&
            wrapped.GemsTop >= 6f + wrapped.TitleHeight && wrapped.BodyTop >= wrapped.GemsTop + 24f && !wrapped.ScrollHeader,
            "A narrower panel measures the title again and places gems and description below all wrapped lines");
        measuredHeight = 610f;
        var tall = MeasureCraftingListDetailHeader(title, 300f, 550f, false, false);
        Check(tall.ScrollHeader && tall.TitleHeight >= measuredHeight && tall.BodyTop >= 6f + tall.TitleHeight,
            "A title taller than the panel can scroll together with its description");
        var headerIcon = cell.Icon!;
        SetTopLeftRectLayout(headerIcon.rectTransform, new Vector2(8f, -8f), new Vector2(52f, 52f));
        UpdateCraftingRecipeIconImage(headerIcon, pair);
        Check(headerIcon.color == Color.black && headerIcon.rectTransform.anchoredPosition == new Vector2(8f, -8f) &&
            headerIcon.rectTransform.sizeDelta == new Vector2(52f, 52f), "Refreshing a detail icon preserves its header layout");
    }
}
public class GameObject
{
    public bool activeSelf = true;
    public void SetActive(bool active) => activeSelf = active;
    public Dictionary<Type,object> Components = new();
    public T AddComponent<T>() where T:new() { var value = new T(); Components[typeof(T)] = value; return value; }
}
public class Transform
{
    public static int Writes;
    public string name;
    public GameObject gameObject = new();
    public Transform? parent;
    public List<Transform> Children = new();
    public int childCount => Children.Count;
    public Transform(string name, Transform? parent) { this.name=name; SetParent(parent, false); }
    public void SetParent(Transform? value, bool world) { parent?.Children.Remove(this); parent=value; parent?.Children.Add(this); }
    public int GetSiblingIndex() => parent?.Children.IndexOf(this) ?? 0;
    public void SetSiblingIndex(int index) { parent!.Children.Remove(this); parent.Children.Insert(Math.Clamp(index,0,parent.Children.Count),this); Writes++; }
    public void SetAsLastSibling() => SetSiblingIndex(parent!.childCount - 1);
    public Transform? Find(string name) => Children.FirstOrDefault(c => c.name == name);
}
public class RectTransform(string name, Transform? parent) : Transform(name, parent)
{
    public Vector2 anchorMin, anchorMax, pivot, anchoredPosition, sizeDelta;
    public Vector3 localScale;
    public Quaternion localRotation;
    public T? GetComponent<T>() where T : class
    {
        if (gameObject.Components.TryGetValue(typeof(T),out var value)) return (T)value;
        if (typeof(T) == typeof(TMP_Text)) return (T)(gameObject.Components[typeof(T)] = new TMP_Text(this));
        return null;
    }
}
public record struct Vector2(float x, float y)
{
    public static Vector2 one => new(1,1);
    public static Vector2 zero => new(0,0);
    public static Vector2 operator -(Vector2 a, Vector2 b) => new(a.x-b.x,a.y-b.y);
    public float sqrMagnitude => x*x+y*y;
}
public record struct Vector3(float x, float y, float z) { public static Vector3 one => new(1,1,1); }
public record struct Quaternion { public static Quaternion identity => new(); }
public static class Mathf
{
    public static float Ceil(float value) => MathF.Ceiling(value);
    public static float Clamp(float v,float min,float max)=>Math.Clamp(v,min,max);
    public static int Min(int a,int b)=>Math.Min(a,b);
    public static float Max(float a,float b)=>Math.Max(a,b);
}
public record struct Color(float r,float g,float b,float a=1f)
{
    public static Color white => new(1,1,1);
    public static Color black => new(0,0,0);
}
public record struct Color32(byte r,byte g,byte b,byte a);
public enum TextAlignmentOptions { MidlineLeft, Bottom, BottomRight, TopLeft, TopRight }
public enum TextWrappingModes { Normal, NoWrap }
public enum TextOverflowModes { Overflow, Ellipsis, Truncate }
public class TMP_Text(RectTransform rect)
{
    public RectTransform rectTransform = rect;
    public GameObject gameObject => rectTransform.gameObject;
    public string text = "";
    public float fontSize, fontSizeMin, fontSizeMax, outlineWidth;
    public int maxVisibleLines;
    public Func<string,float,float,Vector2> Measure = (_,_,_) => default;
    public Vector2 GetPreferredValues(string value, float width, float height) => Measure(value, width, height);
    public bool raycastTarget, enableAutoSizing;
    public Color32 outlineColor;
    public TextAlignmentOptions alignment;
    public TextWrappingModes textWrappingMode;
    public TextOverflowModes overflowMode;
    public Color color;
}
public class Image(RectTransform rect)
{
    public enum Type { Simple, Sliced }
    public RectTransform rectTransform = rect;
    public GameObject gameObject => rect.gameObject;
    public object? sprite;
    public Color color;
    public bool raycastTarget;
}
public class CraftingPinnedTooltipMarkerState { public string LayoutSignature = ""; }
public class ItemData { public int m_quality = 2, m_stack = 1; public Shared m_shared = new(); }
public class Shared { public string m_name = ""; public int m_maxStackSize = 1; }
public class ItemDrop { public ItemData m_itemData = new(); }
public class Recipe { public ItemDrop? m_item = new(); public int m_amount = 1; public bool m_enabled = true; }
public enum CraftingTabAdapterKind { Vanilla, External }
public record struct CraftingTabAdapterState(bool IsRecycleNReclaim, bool IsPathOfValheimanSalvage)
{
    public CraftingTabAdapterKind Kind => IsRecycleNReclaim || IsPathOfValheimanSalvage ? CraftingTabAdapterKind.External : CraftingTabAdapterKind.Vanilla;
}
public class Localization { public static Localization instance = new(); public string Localize(string value) => "loc-" + value; }
public class InventoryGui
{
    public static InventoryGui instance = new();
    public CraftingTabAdapterState Adapter;
    public class RecipeDataPair { public Recipe? Recipe = new(); public ItemData? ItemData; public bool Masked; public bool CanCraft; }
}
public class CraftingRecipeGridCell
{
    /* DISPLAY STATE */
    internal DisplayState? Display;
    public RectTransform Rect = new("cell", null);
    public GameObject Go => Rect.gameObject;
    public Image? Icon, Food;
    public TMP_Text? Amount, Quality, Name;
    public CraftingRecipeGridCell()
    {
        new RectTransform("selected", Rect);
        Icon = new(new("icon",Rect)); Food = new(new("foodicon",Rect));
        Amount = new(new("amount",Rect)); Quality = new(new("quality",Rect));
        new RectTransform("style",Rect); new RectTransform("favorite",Rect); new RectTransform("pin",Rect);
    }
}
""";
}
