using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

internal static class CraftingScrollInputTests
{
    internal static void Run()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "CraftingGridInteraction.cs"))) root = root.Parent;
        if (root == null) throw new DirectoryNotFoundException("InventorySlots checkout");
        string Read(string file) => File.ReadAllText(Path.Combine(root.FullName, file));
        string Method(string file, string name) => CSharpSyntaxTree.ParseText(Read(file)).GetRoot()
            .DescendantNodes().OfType<MethodDeclarationSyntax>().Single(m => m.Identifier.ValueText == name).ToFullString();
        var costSource = CSharpSyntaxTree.ParseText(Read("NativeTransmogCost.cs")).GetRoot();
        var apply = CSharpSyntaxTree.ParseText(Read("CharacterAppearanceGallery.cs")).GetRoot().DescendantNodes()
            .OfType<MethodDeclarationSyntax>().Single(m => m.Identifier.ValueText == "Apply");
        // Exercise the actual click guard. Transaction behavior past this boundary runs in TransmogTests.
        var applyGuard = apply.WithBody(SyntaxFactory.Block(apply.Body!.Statements.First(), SyntaxFactory.ParseStatement("ApplyCalls++;")));
        string source = Host.Replace("/* METHODS */",
            Method("CraftingBottomControls.cs", "GetRequirementPageStart") +
            costSource.DescendantNodes().OfType<FieldDeclarationSyntax>()
                .Single(f => f.Declaration.Variables.Any(v => v.Identifier.ValueText == "NativePoVRunePrefab")).ToFullString() +
            costSource.DescendantNodes()
                .OfType<ClassDeclarationSyntax>().Single(c => c.Identifier.ValueText == "NativeTransmogCost").ToFullString() +
            Method("CraftingGridInteraction.cs", "HandleCraftingRecipeGridWheel") +
            Method("CraftingGridInteraction.cs", "IsCraftingRecipePageScrollTargetActive") +
            Method("UiScrollInput.cs", "ConsumeMouseUiScrollForCurrentFrame") +
            Method("UiScrollInput.cs", "IsMouseUiScrollConsumedForCurrentFrame") +
            Method("CraftingGridInteraction.cs", "PositionGridZoomHint") +
            Method("CraftingGridInteraction.cs", "GetGridZoomHintModifier"))
            .Replace("/* GALLERY INPUT */",
                applyGuard.ToFullString() + Method("CharacterAppearanceGallery.cs", "RefreshCost") +
                Method("AppearanceRequirement.cs", "FormatAppearanceRequirementAmount") +
                Method("CharacterAppearanceGallery.cs", "HandleWheel") +
                Method("CharacterAppearanceGallery.cs", "OnScrollbarChanged") +
                Method("CharacterAppearanceGallery.cs", "SetTopRow") +
                Method("CharacterAppearanceGallery.cs", "Layout") +
                Method("CharacterAppearanceGallery.cs", "PositionCell") +
                Method("CharacterAppearanceGallery.cs", "RefreshGridOutlines") +
                Method("CharacterAppearanceGallery.cs", "UpdateZoomHint"))
            .Replace("/* FILTER LAYOUT */", Method("AppearanceBrowseControls.cs", "Layout"));
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Select(path => MetadataReference.CreateFromFile(path));
        var trees = new[] { source, Read("CraftingViewCore.cs"), Read("CraftingTabAdapterModels.cs") }
            .Select(text => CSharpSyntaxTree.ParseText(text));
        var compilation = CSharpCompilation.Create("CraftingScrollInputRegression", trees, references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var stream = new MemoryStream();
        var result = compilation.Emit(stream);
        if (!result.Success) throw new Exception(string.Join("\n", result.Diagnostics));
        try { Assembly.Load(stream.ToArray()).GetType("ScrollHost")!.GetMethod("Check")!.Invoke(null, null); }
        catch (TargetInvocationException error) { throw error.InnerException!; }
    }

    // Production wheel handler and consumption guards; boundary doubles supply
    // input, sorted recipes and selection callbacks. No Unity/device simulation.
    private const string Host = """
using System;
using System.Linq;
using System.Collections.Generic;
using InventorySlots;
using Button = Element;
public static class ScrollHost
{
    /* METHODS */
    private static bool _craftingListViewActive, Modifier, OverGrid, OverScrollbar;
    private static int _craftingRecipePage, _craftingListRevealedSelection, _mouseUiScrollConsumedFrame = -1;
    private static Config<CraftingScrollMode> _craftingGridScrollMode, _craftingListScrollMode;
    private static Config<CraftingScrollMode> _appearanceGridScrollMode = new() { Value = CraftingScrollMode.Row };
    private static Config<int> _craftingRecipeGridSize = new();
    private static Config<Toggle> _showCraftingRecipeGridZoomHint = new();
    private static Config<Shortcut> _craftingRecipeGridZoomModifier = new();
    private const float CraftingRecipeGridZoomHintScrollbarGap = 2f;
    private const int CraftingRecipeGridMinDimension = 4, CraftingRecipeGridMaxDimension = 8;
    private const int CraftingVisibleRequirementSlots = 4;
    private static int Checks, SelectionCalls;
    private static bool Center;
    private static Vector2 GetUiMousePosition() => new();
    private static bool IsCraftingRecipeScrollbarScrollTargetActive(Vector2 mouse) => OverScrollbar;
    private static bool IsCraftingRecipeGridZoomModifierHeld() => Modifier;
    private static bool RectContainsCraftingRecipeIconArea(RectTransform grid, Vector2 mouse) => OverGrid;
    private static bool IsGamepadUiScrollActive() => false;
    private enum UiScrollInputMode { Discrete }
    private static float GetUiScrollDelta(UiScrollInputMode mode) => IsMouseUiScrollConsumedForCurrentFrame() ? 0 :
        Input.mouseScrollDelta.y != 0 ? Input.mouseScrollDelta.y : GamepadDelta;
    private static float GamepadDelta;
    private static bool IsGamepadActiveSafe() => GamepadDelta != 0;
    private static bool RectContainsScreenPoint(RectTransform rect, Vector2 mouse) => rect.PointerInside;
    private static int GetCraftingRecipeGridDimension() => _craftingListViewActive ? 1 : 6;
    private static int GetCraftingRecipeGridCapacity() => _craftingListViewActive ? 14 : 36;
    private static int GetCraftingRecipePageCount(InventoryGui gui) => CraftingViewCore.PageCount(CraftingRecipes.View.Count, GetCraftingRecipeGridCapacity(), GetCraftingRecipeGridDimension());
    private static int GetCraftingRecipePageStart() => CraftingViewCore.PageStart(_craftingRecipePage, GetCraftingRecipeGridDimension());
    private static int GetSelectedCraftingRecipeIndexSafe(InventoryGui gui, bool acceptOneLevelHigher)
    { if (acceptOneLevelHigher) throw new Exception("List must preserve the exact selection"); return gui.Selected; }
    private static void SetCraftingRecipeWithStoredVariant(InventoryGui gui, int index, bool center)
    { gui.Selected = index; Center = center; SelectionCalls++; }
    private static InventoryGui Begin(bool list, CraftingScrollMode mode, int count = 100)
    {
        _craftingListViewActive = list;
        // Give the other view the opposite setting to detect accidental sharing.
        CraftingScrollMode opposite = mode == CraftingScrollMode.Row ? CraftingScrollMode.Page : CraftingScrollMode.Row;
        _craftingGridScrollMode = new() { Value = list ? opposite : mode };
        _craftingListScrollMode = new() { Value = list ? mode : opposite };
        _craftingRecipePage = 0;
        _craftingListRevealedSelection = -1;
        CraftingRecipes.View = Enumerable.Range(0, count).Select(i => new Recipe { OriginalIndex = 1000 - i * 3 }).ToList();
        Modifier = OverScrollbar = false;
        OverGrid = true;
        SelectionCalls = CraftingController.Dirty = CraftingController.Hover = 0;
        Time.frameCount++;
        Input.mouseScrollDelta = new() { y = -1 };
        return new() { Selected = 777 };
    }
    private static void Expect(bool condition, string message)
    { if (!condition) throw new Exception(message); Checks++; }
    private static void SetTopLeftRectLayout(RectTransform rect, Vector2 position, Vector2 size)
    {
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
    }
    private static bool Wheel(InventoryGui gui) => HandleCraftingRecipeGridWheel(gui, new());
    public static void Check()
    {
        foreach (bool list in new[] { false, true })
        foreach (CraftingScrollMode mode in Enum.GetValues<CraftingScrollMode>())
        {
            InventoryGui gui = Begin(list, mode);
            int step = mode == CraftingScrollMode.Row ? 1 : list ? 14 : 6;
            Expect(Wheel(gui) && _craftingRecipePage == step, "Use the current view's independent scroll mode");
            Expect(CraftingController.Dirty == 1 && CraftingController.Hover == 1, "One layout/hover invalidation per scroll");
            Expect(list ? gui.Selected == 777 && SelectionCalls == 0 && _craftingListRevealedSelection == 777
                        : gui.Selected == 1000 - step * 6 * 3 && SelectionCalls == 1 && !Center,
                "List retains selection; Grid selects first displayed native identity without centering");
            Expect(!Wheel(gui) && _craftingRecipePage == step && CraftingController.Dirty == 1,
                "A repeated same-frame callback cannot consume the wheel twice");
        }
        foreach (bool list in new[] { false, true })
        foreach (string boundary in new[] { "top", "bottom", "short", "empty", "outside", "no-input" })
        {
            InventoryGui gui = Begin(list, CraftingScrollMode.Page, boundary == "short" ? 5 : boundary == "empty" ? 0 : 100);
            if (boundary == "top") Input.mouseScrollDelta.y = 1;
            if (boundary == "bottom") _craftingRecipePage = GetCraftingRecipePageCount(gui) - 1;
            if (boundary == "outside") OverGrid = false;
            if (boundary == "no-input") Input.mouseScrollDelta.y = 0;
            int row = _craftingRecipePage;
            Expect(!Wheel(gui) && row == _craftingRecipePage && gui.Selected == 777 && SelectionCalls == 0 && CraftingController.Dirty == 0,
                "Inactive/boundary input must have no selection or layout side effects: " + boundary);
        }
        var grid = Begin(false, CraftingScrollMode.Row);
        Modifier = true;
        Expect(!Wheel(grid) && _craftingRecipePage == 0, "Alt over grid remains reserved for zoom");
        OverScrollbar = true;
        Expect(Wheel(grid) && _craftingRecipePage == 1, "Alt over scrollbar still scrolls recipes");
        var listGui = Begin(true, CraftingScrollMode.Page);
        Modifier = true;
        Expect(Wheel(listGui) && _craftingRecipePage == 14, "List ignores the grid-only zoom modifier");
        Console.WriteLine($"Crafting scroll input: {Checks} checks passed.");
        new Gallery().Check();
    }

    private sealed class Gallery
    {
        /* GALLERY INPUT */
        private readonly RectTransform _grid = new(), _scrollbarRect = new(), _root = new();
        private readonly TargetView _view = new();
        private readonly List<int> _looks = Enumerable.Range(0, 80).ToList();
        private int ChoiceCount => _looks.Count;
        private int _columns = 6, _rows = 6, _topRow;
        private int Capacity => _columns * _rows;
        private int FirstIndex => CraftingViewCore.PageStart(_topRow, _columns);
        private int LastRow => CraftingViewCore.PageCount(_looks.Count, Capacity, _columns) - 1;
        private const float CraftingRecipeGridCellSpace = 72f, CraftingRecipeGridCellSize = 64f;
        private static readonly Vector2 CraftingRecipeGridFixedOffset = new(0f, -100f),
            CraftingBottomControlsFixedOffset = new(0f, 8f), CraftingCraftButtonFixedOffset = new(2f, -4f),
            CraftingRecipeScrollbarFixedOffset = new(4f, 0f);
        private float _stride;
        private float CellSize => Math.Max(1f, _stride - 8f);
        private readonly Browse _browse = new();
        private readonly BoundaryLines _sortBoundaries = new();
        private readonly BoundaryLines _favoriteOutlines = new();
        private bool ShowSortDividers = true;
        private bool MergeFavoriteOutlines = true;
        private sealed class Browse
        {
            internal (bool Known, bool Favorite) this[int index] => (index != 8, index is 6 or 7 or 8 or 79);
            internal bool StartsSortSection(int index) => index == 7 || index == 79;
        }
        private sealed class BoundaryLines
        {
            internal ulong Starts, ExcludedFavorites;
            internal int Count;
            internal bool Merged;
            internal void Draw(RectTransform parent, int columns, int count, float width, float height, float stride,
                ulong mask, bool mergeFavorites = false, ulong excludeFavorites = 0)
            { Starts = mask; Count = count; Merged = mergeFavorites; ExcludedFavorites = excludeFavorites; }
        }
        private readonly Element _apply = new(), _cancel = new(), _actionView = new();
        private readonly Element _original = new(), _hidden = new(), _restoreAll = new(), _remoteOriginals = new(), _emptyMessage = new();
        private readonly FooterComparison _comparison = new();
        private sealed class FooterComparison
        {
            internal float Left, Right;
            internal void Layout(float left, float right, float y) { Left = left; Right = right; }
        }
        private readonly FilterButtons _filters = new();
        private sealed class FilterButtons
        {
            internal bool HandleFavoriteClear(object player) => false;
            private static readonly Vector2 CraftingGroupRailFixedOffset = new(-72f, 0f);
            private const float CraftingGroupIconBlockFixedSize = 64f;
            private static readonly int[] Groups = new int[3];
            internal readonly RectTransform _rail = new(), _sortRect = new(), _searchRect = new();
            /* FILTER LAYOUT */
        }
        private sealed class AppearanceRequirement
        {
            internal readonly RectTransform Root = new();
            internal (string Key, int Owned, int Needed) Display;
            internal bool AtLeast;
            internal void Show(ItemData? resource, string key, int owned, int needed, bool atLeast)
            {
                Display = (key, owned, needed);
                AtLeast = atLeast;
                Root.gameObject.SetActive(true);
            }
        }
        private readonly AppearanceRequirement[] _requirements = Enumerable.Range(0, 4).Select(_ => new AppearanceRequirement()).ToArray();
        private const string NativeLookOriginal = "", NativeLookHidden = "$hidden";
        private sealed record AppearancePreview(string Key, ItemData Target, ItemData Look)
        {
            internal int Variant;
        }
        private string _appliedStyleKey;
        private int _appliedStyleVariant;
        private static string NativeTransmogKey(ItemData item) => item.Name ?? "Target";
        private bool IsNativeTransmogSelectionApplied(object player, ItemData target, string key, int variant) =>
            key == _appliedStyleKey && variant == _appliedStyleVariant;
        private void UpdateStyleDialog() { }
        private void LayoutStyleButton(Cell cell) { }
        private AppearancePreview? _payingPreview;
        private ItemData? _pendingLook;
        private int ApplyCalls;
        private NativeTransmogCost Offered = NativeTransmogCost.Free, _quotedCost = NativeTransmogCost.Free;
        private string CostDetails;
        private readonly Dictionary<string, int> Owned = new();
        private readonly Dictionary<string, int> ContainerStock = new();
        private NativeTransmogCost GetNativeTransmogCost(ItemData look) => Offered;
        private (int Owned, bool AtLeast)[] GetAppearanceMaterialStock(object player, ItemData? target, NativeTransmogCost cost) =>
            cost.Items.Select(line =>
            {
                int external = cost.PullFromContainers ? ContainerStock.GetValueOrDefault(line.Prefab) : 0;
                return (Owned.GetValueOrDefault(line.Prefab) + external, external > 0);
            }).ToArray();
        private static bool IsNativeTransmogLookAvailable(object player, string key) => true;
        private static string GetLocalizedItemName(ItemData item) => item.Name;
        private static string FormatCompactRequirementAmount(int owned, int needed) => owned + "/" + needed;
        private static string AppearanceText(string key) => key;
        private void ClearSelection() => throw new Exception("All test looks are acquired");
        private void UpdateApplyTooltip(string? replacedTarget, string costDetails) => CostDetails = costDetails;
        private readonly List<Cell> _cells = Enumerable.Range(0, 64).Select(_ => new Cell()).ToList();
        private RectTransform? _zoomHint;
        private string? _hintModifier;
        private int _hintLanguage = -1, _uiLocalizationVersion;
        private static float GetCraftingRecipeIconAreaSize() => 576f;
        private static void UpdateGridZoomHint(ref RectTransform? hint, RectTransform parent, string modifier)
        {
            hint ??= new() { sizeDelta = new(60f, 24f) };
            hint.gameObject.activeInHierarchy = modifier != "";
        }
        private bool _updatingScrollbar, allowed = true;
        private bool CanInteract() => allowed;
        private void Refresh() => Layout();
        private void Wheel(float delta)
        {
            Time.frameCount++;
            Input.mouseScrollDelta.y = delta;
            HandleWheel();
        }
        private void Position(int expectedRow, int expectedColumns, bool consumed, string message) =>
            Expect(_topRow == expectedRow && _columns == expectedColumns &&
                   IsMouseUiScrollConsumedForCurrentFrame() == consumed, message);
        internal void Check()
        {
            int before = Checks;
            _craftingRecipeGridZoomModifier.Value = new(KeyCode.Alt, "Alt");
            _showCraftingRecipeGridZoomHint.Value = new(false);
            foreach (var (width, height, expectedSide) in new[] { (570f, 740f, 576f), (360f, 740f, 368f), (570f, 560f, 404f) })
            {
                _view.Root.sizeDelta = new(width, height);
                _root.anchoredPosition = new(8f, -4f);
                _root.sizeDelta = new(width - 16f, height - 12f);
                for (int dimension = 4; dimension <= 8; dimension++)
                {
                    _craftingRecipeGridSize.Value = dimension;
                    Layout();
                    Vector2 grid = _root.anchoredPosition + _grid.anchoredPosition;
                    Expect(Capacity == dimension * dimension && _grid.sizeDelta.x == expectedSide &&
                           _grid.sizeDelta.y == expectedSide && grid.x == 0f && grid.y == -100f,
                        "All selected rows and columns fit the square, starting at the same origin as Crafting");
                    RectTransform action = _actionView.transform, hidden = _hidden.transform;
                    float unit = expectedSide / 8f;
                    Expect(action.anchoredPosition.x == _grid.anchoredPosition.x && action.sizeDelta.x == 1.5f * unit - 8f &&
                           action.anchoredPosition.y - action.sizeDelta.y >= _grid.anchoredPosition.y &&
                           _filters._sortRect.anchoredPosition.x == hidden.anchoredPosition.x &&
                           _filters._searchRect.sizeDelta.x == 2f * unit - 8f &&
                           hidden.anchoredPosition.y - hidden.sizeDelta.y > _filters._sortRect.anchoredPosition.y &&
                           _restoreAll.transform.anchoredPosition.x + _restoreAll.transform.sizeDelta.x ==
                           _filters._searchRect.anchoredPosition.x + _filters._searchRect.sizeDelta.x,
                        "Gallery headers share the eight-column alignment at all zoom levels");
                    Expect(_comparison.Left == _grid.anchoredPosition.x + 2f * unit &&
                           _comparison.Right + 8f == _requirements[0].Root.anchoredPosition.x &&
                           _requirements.Select((slot, i) => slot.Root.anchoredPosition.x == _grid.anchoredPosition.x + (4 + i) * unit).All(x => x),
                        "Footer reserves two columns for the action, two for comparison and four for costs");
                    RectTransform last = _cells[Capacity - 1].Button.transform;
                    Expect(Math.Abs(last.anchoredPosition.x + last.sizeDelta.x - (expectedSide - 8f)) < .001f &&
                           Math.Abs(-last.anchoredPosition.y + last.sizeDelta.y - (expectedSide - 8f)) < .001f &&
                           last.sizeDelta.x == last.sizeDelta.y, "The last cell fills the bottom right");
                    Expect(_root.anchoredPosition.x + _scrollbarRect.anchoredPosition.x == width + 4f &&
                           _scrollbarRect.anchoredPosition.y == _grid.anchoredPosition.y &&
                           _scrollbarRect.sizeDelta.x == 16f && _scrollbarRect.sizeDelta.y == expectedSide - 6f,
                        "The track follows the outer panel edge at the grid height");
                    RectTransform hint = _zoomHint!;
                    Expect(hint.gameObject.activeSelf && hint.anchoredPosition.x + hint.sizeDelta.x ==
                           _scrollbarRect.anchoredPosition.x - 2f &&
                           hint.anchoredPosition.y - hint.sizeDelta.y * .5f == _grid.anchoredPosition.y - expectedSide * .5f + 4f,
                        "The hint stays two units from the scrollbar and vertically in the mid-grid gutter on resize");
                    Expect(_requirements.All(slot => slot.Root.anchoredPosition.y <= _grid.anchoredPosition.y - expectedSide + 8f &&
                           _root.anchoredPosition.y + slot.Root.anchoredPosition.y - slot.Root.sizeDelta.y >= -height),
                        "Cost stays below the last cells and within the panel");
                }
            }
            _craftingRecipeGridSize.Value = 6;
            Layout();
            Modifier = false;
            _craftingGridScrollMode.Value = _craftingListScrollMode.Value = CraftingScrollMode.Page;
            _grid.PointerInside = true;
            Wheel(-3);
            Position(1, 6, true, "A wheel gesture advances a single row, including fast wheel input");
            Expect(_sortBoundaries.Starts == (1UL << 1) && _sortBoundaries.Count == 36,
                "Appearance divider positions follow the first displayed catalog index after scrolling");
            Expect(_favoriteOutlines.Starts == 3 && _favoriteOutlines.Merged,
                "Only visible known favorites enter the merged outline after scrolling");
            Expect(_sortBoundaries.ExcludedFavorites == _favoriteOutlines.Starts,
                "The sort renderer excludes exactly the two visible yellow cells, including the cell at the section start");
            ShowSortDividers = false;
            RefreshGridOutlines();
            Expect(_sortBoundaries.Starts == 0 && FirstIndex == 6, "Disabling dividers clears the visible overlay in place");
            Expect(_favoriteOutlines.Starts == 3 && _favoriteOutlines.Merged,
                "Hiding tier dividers preserves the favorite outline");
            MergeFavoriteOutlines = false;
            ShowSortDividers = true;
            RefreshGridOutlines();
            Expect(_sortBoundaries.Starts == (1UL << 1) && FirstIndex == 6, "Re-enabling dividers restores the same page boundaries");
            Expect(_favoriteOutlines.Starts == 3 && !_favoriteOutlines.Merged,
                "The same favorite cells switch to individual frames independently");
            Expect(_sortBoundaries.ExcludedFavorites == _favoriteOutlines.Starts,
                "Individual favorite frames exclude the same cells from green dividers");
            MergeFavoriteOutlines = true;
            HandleWheel();
            Position(1, 6, true, "The same physical wheel cannot advance twice in one frame");
            Wheel(1);
            Position(0, 6, true, "Wheel-up returns to first row");
            Wheel(1);
            Position(0, 6, true, "Top boundary keeps ownership of physical wheel");
            _grid.PointerInside = false;
            _scrollbarRect.PointerInside = true;
            Wheel(-1);
            Position(1, 6, true, "Wheel over the track advances by a row");
            OnScrollbarChanged(0f);
            Expect(_topRow == 8, "The thumb reaches the last partially populated row");
            Expect(_sortBoundaries.Starts == (1UL << 31) && _sortBoundaries.Count == 32,
                "Only populated cells in the final partial page contribute Appearance dividers");
            Expect(_favoriteOutlines.Starts == (1UL << 31) && _favoriteOutlines.Merged && _favoriteOutlines.Count == 32,
                "Re-enabling the merged outline follows the last incomplete page");
            Expect(_sortBoundaries.ExcludedFavorites == _favoriteOutlines.Starts,
                "The partial page replaces the previous exclusions with its last visible favorite");
            Wheel(-1);
            Position(8, 6, true, "Bottom boundary keeps ownership of physical wheel");
            OnScrollbarChanged(.63f);
            Expect(_topRow == 3, "Dragging the thumb snaps to the nearest row");
            _updatingScrollbar = true;
            OnScrollbarChanged(1f);
            Expect(_topRow == 3, "Updating thumb size/steps does not reenter navigation");
            _updatingScrollbar = false;
            OnScrollbarChanged(1f);
            _craftingGridScrollMode.Value = _craftingListScrollMode.Value = CraftingScrollMode.Row;
            _appearanceGridScrollMode.Value = CraftingScrollMode.Page;
            Wheel(-3);
            Position(6, 6, true, "Page mode advances one visible six-row page per wheel gesture over the track");
            Wheel(-1);
            Position(8, 6, true, "Page mode clamps to the final partially filled page");
            Wheel(1);
            Position(2, 6, true, "Wheel-up subtracts a full page from the current top row");
            _appearanceGridScrollMode.Value = CraftingScrollMode.Row;
            Wheel(1);
            Position(1, 6, true, "Changing the Appearance setting back to Row takes effect on the next wheel step");
            OnScrollbarChanged(1f);
            _appearanceGridScrollMode.Value = CraftingScrollMode.Page;
            Modifier = true;
            for (int i = 0; i < 3; i++) Wheel(1);
            Position(0, 4, true, "Zoom-in writes the four-column minimum and consumes at the limit");
            Modifier = false;
            _scrollbarRect.PointerInside = false;
            _grid.PointerInside = true;
            Wheel(-1);
            Position(4, 4, true, "A page over the resized four-row grid uses its new visible height");
            OnScrollbarChanged(1f);
            _grid.PointerInside = false;
            _scrollbarRect.PointerInside = true;
            Modifier = true;
            for (int i = 0; i < 5; i++) Wheel(-1);
            Position(0, 8, true, "Zoom-out writes the eight-column maximum and consumes at the limit");
            _appearanceGridScrollMode.Value = CraftingScrollMode.Row;
            Modifier = false;
            _scrollbarRect.PointerInside = false;
            Wheel(-1);
            Position(0, 8, false, "Physical wheel outside grid/track stays available for camera");
            _grid.PointerInside = true;
            allowed = false;
            Wheel(-1);
            Position(0, 8, false, "Blocked input does not scroll");
            allowed = true;
            _view.Target = null;
            Wheel(-1);
            Position(1, 8, true, "The unified gallery scrolls before any equipment is selected");
            OnScrollbarChanged(1f);
            _view.Target = new();
            _grid.PointerInside = false;
            GamepadDelta = -1;
            EventSystem.current.currentSelectedGameObject = null;
            Wheel(0);
            Position(0, 8, false, "Stick outside gallery focus does not scroll");
            EventSystem.current.currentSelectedGameObject = new() { transform = new() { Parent = _root } };
            Wheel(-1);
            Position(0, 8, false, "Gamepad focus cannot capture physical wheel away from viewport");
            Wheel(0);
            Position(1, 8, false, "Gallery-focused stick can scroll without pointer");
            GamepadDelta = 0;
            _grid.PointerInside = true;
            _looks.RemoveRange(64, _looks.Count - 64);
            _topRow = 0;
            Wheel(-1);
            Position(0, 8, true, "Exactly 64 shield choices fit without a phantom hidden row");
            _looks.Clear();
            _topRow = 0;
            Wheel(-1);
            Position(0, 8, false, "An empty filter has no rows to scroll");

            _craftingRecipeGridZoomModifier.Value = new(KeyCode.Alt, "Alt");
            _showCraftingRecipeGridZoomHint.Value = new(false);
            Expect(GetGridZoomHintModifier(true) == "Alt", "Configured zoom shortcut appears when enabled");
            _craftingRecipeGridZoomModifier.Value = new(KeyCode.Other, "Ctrl");
            Expect(GetGridZoomHintModifier(true) == "Ctrl", "Rebound shortcut is reflected in hint");
            Expect(GetGridZoomHintModifier(false) == "", "Inactive gallery has no zoom hint");
            _showCraftingRecipeGridZoomHint.Value = new(true);
            Expect(GetGridZoomHintModifier(true) == "", "Disabled hint is hidden");
            _showCraftingRecipeGridZoomHint.Value = new(false);
            _craftingRecipeGridZoomModifier.Value = new(KeyCode.None, "None");
            Expect(GetGridZoomHintModifier(true) == "", "Unbound shortcut has no zoom hint");
            Console.WriteLine($"Appearance gallery scroll, zoom and hint: {Checks - before} checks passed.");
            CheckMaterialPages();
        }

        private void CheckMaterialPages()
        {
            var selection = new AppearancePreview("HelmetLook", new(), new());
            _payingPreview = selection;
            Apply();
            _payingPreview = null;
            _pendingLook = selection.Look;
            Apply();
            _pendingLook = null;
            Apply();
            Expect(ApplyCalls == 1, "A pending payment or unresolved target suppresses repeated payment clicks");
            Offered = NativeTransmogCost.Materials(Enumerable.Range(1, 6).ToDictionary(i => "M" + i, i => i));
            foreach (var (key, count) in Offered.Items) Owned[key] = count;
            Owned["M5"] = 0;
            string[] Visible() => _requirements.Where(r => r.Root.gameObject.activeSelf).Select(r => r.Display.Key).ToArray();
            for (int tick = 0; tick <= 2; tick++)
            {
                Time.fixedTime = tick;
                RefreshCost(NativeLookOriginal, selection, null, true);
                var expected = tick == 1 ? new[] { "M5", "M6" } : new[] { "M1", "M2", "M3", "M4" };
                Expect(Visible().SequenceEqual(expected) && !_apply.interactable && _quotedCost.Matches(Offered),
                    "The four crafting footer slots rotate together and an off-page shortage blocks payment");
                Expect(CostDetails.Split('\n').Length == 6 && CostDetails.Contains("M5  0/5"),
                    "The tooltip lists every cost and stock even while it is off-page");
            }
            ContainerStock["M5"] = 5;
            Time.fixedTime = 1;
            RefreshCost(NativeLookOriginal, selection, null, true);
            Expect(_apply.interactable && _requirements[0].Display == ("M5", 5, 5) && _requirements[0].AtLeast &&
                   CostDetails.Contains("M5  5+/5"), "Container availability updates the visible slot, full tooltip and apply button together");
            ContainerStock.Clear();
            RefreshCost(NativeLookOriginal, selection, null, true);
            Expect(!_apply.interactable && _requirements[0].Display == ("M5", 0, 5) && !_requirements[0].AtLeast,
                "A changed container quote clears the previous lower bound and disables payment");
            Owned["M5"] = 5;
            RefreshCost(NativeLookOriginal, selection, null, false);
            Expect(!_apply.interactable, "A blocked gallery disables Transmog even when all materials are available");
            Owned["Coins"] = 7;
            Offered = NativeTransmogCost.Coins(8);
            RefreshCost(NativeLookOriginal, selection, null, true);
            Expect(_quotedCost.Matches(Offered) && !_apply.interactable && CostDetails == "" &&
                   Visible().SequenceEqual(new[] { "Coins" }) && _requirements[0].Display == ("Coins", 7, 8),
                "A changed price replaces the quote, clears extra slots and displays the new stock");
            RefreshCost(selection.Key, selection with { Key = NativeLookOriginal }, null, true);
            Expect(_quotedCost.Matches(NativeTransmogCost.Free) && Visible().Length == 0 && _apply.interactable,
                "Restoring the original clears the paid quote and all material slots");
            RefreshCost(NativeLookOriginal, selection, null, true);
            RefreshCost(NativeLookOriginal, null, null, false);
            Expect(!_apply.interactable && _quotedCost.Matches(NativeTransmogCost.Free) && Visible().Length == 0 && CostDetails == "",
                "Dropping the selection clears the previous quote and slots");
            RefreshCost(NativeLookOriginal, null, null, true);
            Expect(_apply.interactable, "All original can be applied without an individual item selection");
            Offered = NativeTransmogCost.PoVRune;
            Owned[NativePoVRunePrefab] = 0;
            RefreshCost(NativeLookOriginal, selection, null, true);
            Expect(!_apply.interactable && Visible().SequenceEqual(new[] { NativePoVRunePrefab }) &&
                _requirements[0].Display == (NativePoVRunePrefab, 0, 1), "PoV shows one rune even when the player has none");
            Owned[NativePoVRunePrefab] = 1;
            RefreshCost(NativeLookOriginal, selection, null, true);
            Expect(_apply.interactable && _requirements[0].Display == (NativePoVRunePrefab, 1, 1), "One rune enables a PoV look");
            _appliedStyleKey = selection.Key;
            _appliedStyleVariant = selection.Variant;
            RefreshCost(selection.Key, selection, null, true);
            Expect(!_apply.interactable && Visible().Length == 0 && _quotedCost.Matches(NativeTransmogCost.Free),
                "An already applied look and style never offers a second payment");
            selection.Variant++;
            RefreshCost(selection.Key, selection, null, true);
            Expect(_apply.interactable && _requirements[0].Display == (NativePoVRunePrefab, 1, 1),
                "A different pattern of the currently applied look offers one normal payment");
            _appliedStyleKey = null;
            Offered = NativeTransmogCost.MissingPoVRune;
            RefreshCost(NativeLookOriginal, selection, null, true);
            Expect(!_apply.interactable && CostDetails == "$inventoryslots_transmog_missing_pov_rune", "A missing rune prefab explains why PoV is unavailable");
            Offered = NativeTransmogCost.Free;
            RefreshCost(NativeLookOriginal, selection, null, true);
            Expect(_apply.interactable && Visible().Length == 0 && CostDetails == "", "Free mode clears the previous rune requirement and warning");
            Console.WriteLine("Appearance cost footer: pagination, full-price affordability, quote and slot refresh passed.");
        }
    }
}
class TargetView { public readonly object Player = new(); public object? Target = new(); public RectTransform Root = new(); }
class Element { public bool interactable; public RectTransform rectTransform = new(); public RectTransform transform => rectTransform; }
class Cell { public Element Button = new(); }
record Shortcut(KeyCode MainKey, string Text) { public string GetDisplayText() => Text; }
enum KeyCode { None, Alt, Other }
record Toggle(bool Off) { public bool IsOff() => Off; }
class Config<T> { public T Value; }
class InventoryGui { public int Selected; }
class RectTransform
{
    public GameObject gameObject = new();
    public bool PointerInside;
    public RectTransform? Parent;
    public Vector2 anchoredPosition, sizeDelta;
    public (Vector2 size, float width) rect => (sizeDelta, sizeDelta.x);
    public bool IsChildOf(RectTransform root) => Parent == root;
}
class GameObject
{
    public bool activeInHierarchy = true;
    public bool activeSelf => activeInHierarchy;
    public RectTransform transform;
    public void SetActive(bool active) => activeInHierarchy = active;
    public T? GetComponent<T>() where T : class => null;
}
class ObjectDB { internal static ObjectDB instance = new(); internal GameObject? GetItemPrefab(string id) => null; }
class Localization { internal static Localization instance = new(); internal string Localize(string token) => token; }
class ItemDrop { public ItemData m_itemData = new(); }
class ItemData { internal string Name; }
class EventSystem { public static EventSystem current = new(); public GameObject? currentSelectedGameObject; }
struct Vector2
{
    public float x, y;
    public Vector2(float x, float y) { this.x = x; this.y = y; }
    public static Vector2 one => new(1f, 1f);
    public static Vector2 zero => new();
    public static Vector2 operator +(Vector2 a, Vector2 b) => new(a.x + b.x, a.y + b.y);
    public static Vector2 operator -(Vector2 a, Vector2 b) => new(a.x - b.x, a.y - b.y);
    public static Vector2 operator *(Vector2 a, float b) => new(a.x * b, a.y * b);
}
static class Mathf
{
    public static float Abs(float value) => Math.Abs(value);
    public static float Min(float a, float b) => Math.Min(a, b);
    public static float Max(float a, float b) => Math.Max(a, b);
    public static int Clamp(int value, int min, int max) => Math.Clamp(value, min, max);
    public static float Clamp(float value, float min, float max) => Math.Clamp(value, min, max);
    public static int RoundToInt(float value) => (int)Math.Round(value);
}
static class Time { public static int frameCount; public static float fixedTime; }
static class Input { public static Vector2 mouseScrollDelta; }
class Recipe { public int OriginalIndex; }
static class CraftingRecipes { public static List<Recipe> View = new(); }
static class CraftingController
{
    public static int Dirty, Hover;
    public static void ClearHoveredRecipeAndRequestMouseSync() => Hover++;
    public static void MarkRecipeGridLayoutDirty() => Dirty++;
}
""";
}
