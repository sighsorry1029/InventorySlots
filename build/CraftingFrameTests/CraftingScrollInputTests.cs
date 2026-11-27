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
        var chatPatch = CSharpSyntaxTree.ParseText(Read("InventoryInteractionPatches.cs")).GetRoot().DescendantNodes()
            .OfType<ClassDeclarationSyntax>().Single(c => c.Identifier.ValueText == "ChatHasFocusInventorySlotsInputPatch");
        var chatGuard = CSharpSyntaxTree.ParseText(Read("GlobalInputGuards.cs")).GetRoot().DescendantNodes()
            .OfType<IfStatementSyntax>().Single(s => s.Condition.ToString().Contains("Chat.instance"));
        // Exercise the actual click guard. Transaction behavior past this boundary runs in TransmogTests.
        var applyGuard = apply.WithBody(SyntaxFactory.Block(apply.Body!.Statements.First(), SyntaxFactory.ParseStatement("ApplyCalls++;")));
        string source = Host.Replace("/* CHAT PATCH */", chatPatch.WithAttributeLists(default).ToFullString())
            .Replace("/* CHAT GUARD */", chatGuard.ToFullString())
            .Replace("/* MATERIAL ORDER */", Method("NativeTransmogPricing.cs", "OrderMaterials"))
            .Replace("/* METHODS */", Method("CraftingGroupsAndSearch.cs", "IsCraftingSearchFocused") +
            Method("CodexInput.cs", "IsCodexPickerCancelReserved") +
            Method("CharacterGridCellLabels.cs", "PositionNamedGridCell") +
            Method("CharacterGridCellLabels.cs", "SetNamedGridCellVisible") +
            Method("CraftingBottomControls.cs", "GetRequirementPageStart") +
            costSource.DescendantNodes().OfType<FieldDeclarationSyntax>()
                .Single(f => f.Declaration.Variables.Any(v => v.Identifier.ValueText == "NativePoVRunePrefab")).ToFullString() +
            costSource.DescendantNodes()
                .OfType<ClassDeclarationSyntax>().Single(c => c.Identifier.ValueText == "NativeTransmogCost").ToFullString() +
            Method("CraftingGridInteraction.cs", "HandleCraftingRecipeGridWheel") +
            Method("CraftingGridInteraction.cs", "HandleCraftingRecipeGridZoomWheel") +
            Method("CraftingGridInteraction.cs", "IsCraftingRecipeGridZoomScrollTargetActive") +
            Method("CraftingRedesignGrid.cs", "GetCraftingRecipeGridDimension") +
            Method("CraftingRedesignGrid.cs", "GetCraftingRecipeGridCapacity") +
            Method("CraftingGridInteraction.cs", "IsCraftingRecipePageScrollTargetActive") +
            Method("UiScrollInput.cs", "ConsumeMouseUiScrollForCurrentFrame") +
            Method("UiScrollInput.cs", "IsMouseUiScrollConsumedForCurrentFrame") +
            Method("CraftingGridInteraction.cs", "UpdateCraftingRecipeGridZoomHint") +
            Method("CraftingScrollbar.cs", "GetCraftingRecipeScrollbarPosition") +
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
            .Replace("/* SEARCH FIELD */", CSharpSyntaxTree.ParseText(Read("CraftingGroupsAndSearch.cs")).GetRoot()
                .DescendantNodes().OfType<ClassDeclarationSyntax>().Single(c => c.Identifier.ValueText == "PanelSearchInput").ToFullString())
            .Replace("/* FILTER LAYOUT */", Method("AppearanceBrowseControls.cs", "Layout"))
            .Replace("/* BROWSER INPUT */", Method("CodexInput.cs", "ReservesPickerCancel") +
                Method("EncyclopediaPage.cs", "HandleInput") +
                Method("EncyclopediaPage.cs", "Layout") + Method("EncyclopediaPage.cs", "PositionCell") +
                Method("EncyclopediaPage.cs", "UpdateZoomHint"))
            .Replace("/* SOURCE PICKER INPUT */", Method("EncyclopediaPageSourcePicker.cs", "HandleInput") +
                Method("EncyclopediaPageSourcePicker.cs", "ScrollTo"))
            .Replace("/* BROWSER DETAIL INPUT */", Method("EncyclopediaDetail.cs", "HandleHeaderScroll") +
                Method("EncyclopediaDetail.cs", "Scroll"));
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Select(path => MetadataReference.CreateFromFile(path));
        var trees = new[] { source, Read("CraftingViewCore.cs"), Read("CraftingTabAdapterModels.cs"),
            Read("ClientStateModels.cs"), Read("ClientStateCore.cs"), Read("SortKeyModels.cs"),
            Read("Shared/Localization/ConfigText.cs"), Read("Shared/Localization/ConfigChoiceAttribute.cs") }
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
using Transform = RectTransform;
using InventorySlotsPlugin = ScrollHost;
/* CHAT PATCH */
public static class ScrollHost
{
    private static class NativeTransmogPricing { /* MATERIAL ORDER */ }
    /* METHODS */
    /* SEARCH FIELD */
    private static bool _craftingListViewActive, Modifier, OverGrid, OverScrollbar;
    private static int _craftingRecipePage, _craftingListRevealedSelection, _mouseUiScrollConsumedFrame = -1;
    private static Config<CraftingScrollMode> _craftingGridScrollMode, _craftingListScrollMode;
    private static Config<CraftingScrollMode> _appearanceGridScrollMode = new() { Value = CraftingScrollMode.Page };
    private static Config<CraftingScrollMode> _itemBrowserGridScrollMode = new() { Value = CraftingScrollMode.Page };
    private static Config<int> _craftingRecipeGridSize = new() { Value = 6 };
    private static readonly InventorySlotsClientInventoryState Preferences = new();
    private static InventorySlotsClientInventoryState GetClientInventoryState() => Preferences;
    private static int Saves;
    private static void SaveClientState() => Saves++;
    private static Config<Toggle> _showCraftingRecipeGridZoomHint = new();
    private static Config<Shortcut> _craftingRecipeGridZoomModifier = new();
    private const float CraftingRecipeGridZoomHintScrollbarGap = 2f;
    private const float CraftingRecipeGridZoomHintCenterOffsetY = -16f;
    private const float CraftingListWidth = 196f, CraftingListScrollbarGap = 2f, CraftingRecipeGridCellSpace = 72f;
    private const int CraftingRecipeGridColumns = 8;
    private static readonly Vector2 CraftingRecipeScrollbarFixedOffset = new(4f, 0f);
    private static float GetRectWidth(RectTransform rect) => rect.rect.width;
    private static class CraftingUi { internal static RectTransform? RecipeGridZoomHint; internal static TMP_InputField? SearchInput; }
    private static TMP_InputField? _craftingCountInput, _appearanceSearchInput;
    private const int EncyclopediaTab = 1, StatsTab = 2;
    private sealed record PageState(Browser Encyclopedia, bool Active = true, bool Closing = false, int Tab = EncyclopediaTab, Browser? Stats = null);
    private static PageState? _povCharacterView;
    internal static bool IsItemLinkInputBlocked() => false;
    internal static bool IsItemRuleInputBlocked() => false;
    private static bool IsUnityNull(object instance) => instance == null;
    private static void UpdateGridZoomHint(ref RectTransform? hint, RectTransform? parent, string modifier)
    {
        hint ??= new() { sizeDelta = new(60f, 24f) };
        hint.gameObject.SetActive(modifier != "");
    }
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
    private static float GetUiScrollDelta(UiScrollInputMode mode, bool allowGamepad = true) => IsMouseUiScrollConsumedForCurrentFrame() ? 0 :
        Input.mouseScrollDelta.y != 0 ? Input.mouseScrollDelta.y : allowGamepad ? GamepadDelta : 0;
    private static float GamepadDelta;
    private static bool IsGamepadActiveSafe() => GamepadDelta != 0;
    private static bool RectContainsScreenPoint(RectTransform rect, Vector2 mouse) => rect.PointerInside;
    private static int FindCraftingRecipeViewIndex(int index) => CraftingRecipes.View.FindIndex(recipe => recipe.OriginalIndex == index);
    private static void ClampCraftingRecipePage(InventoryGui gui) => _craftingRecipePage = Math.Clamp(_craftingRecipePage, 0, GetCraftingRecipePageCount(gui) - 1);
    private static void EnsureCraftingRecipeCells(InventoryGui gui, RectTransform grid) { }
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
        LayoutWrites++;
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
    }
    private static int LayoutWrites;
    private static bool Wheel(InventoryGui gui) => HandleCraftingRecipeGridWheel(gui, new());
    private static void CheckNameStrip(RectTransform cell, RectTransform name)
    {
        Expect(Math.Abs(name.anchoredPosition.x - cell.anchoredPosition.x - 2f) < .001f &&
               Math.Abs(name.anchoredPosition.y - cell.anchoredPosition.y + cell.sizeDelta.y - 16f) < .001f &&
               Math.Abs(name.sizeDelta.x - cell.sizeDelta.x + 4f) < .001f && name.sizeDelta.y == 16f,
            "The independent name layer retains the bottom strip and both horizontal insets");
    }
    public static void Check()
    {
        var pooled = new Cell();
        foreach (bool visible in new[] { false, true })
        {
            SetNamedGridCellVisible(pooled.Button.gameObject, pooled.Name.gameObject, visible);
            Expect(pooled.Button.gameObject.activeSelf == visible && pooled.Name.gameObject.activeSelf == visible,
                "Unused and rebound cells switch the button and the detached label together");
        }
        pooled.Button.gameObject.SetActive(false);
        SetNamedGridCellVisible(pooled.Button.gameObject, pooled.Name.gameObject, false);
        Expect(!pooled.Name.gameObject.activeSelf, "A recycled hidden button cannot leave a visible name behind");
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
        var craft = Begin(false, CraftingScrollMode.Row);
        Modifier = true;
        Expect(HandleCraftingRecipeGridZoomWheel(craft, new()) && _craftingRecipeGridSize.Value == 7 &&
               Preferences.AppearanceGridColumns == 8 && Preferences.CodexGridColumns == 8 && Saves == 0,
            "Craft zoom preserves both tabs' independent 8x8 defaults");
        new Gallery().Check();
        new Browser().Check();
        CheckSearchSelection();
    }

    private static void CheckSearchSelection()
    {
        var field = new PanelSearchInput();
        var click = new PointerEventData();
        field.OnPointerClick(click);
        field.text = "검은 대장간"; // Typing into the empty field retains focus.
        field.OnPointerClick(click);
        Expect(field.Selections == 1, "The first click after typing selects the whole query");
        field.OnPointerClick(click);
        Expect(field.Selections == 1, "A second click can position the caret");
        field.OnPointerExit(click);
        field.OnPointerClick(click);
        Expect(field.Selections == 2, "Returning from the results selects the query even with focus retained");
        field.text = "iron bars";
        field.OnPointerClick(click);
        Expect(field.Selections == 3, "A replacement query can itself be replaced with one click");

        void CheckNativeGesture(string reason)
        {
            field.OnPointerExit(click);
            field.OnPointerClick(click);
            Expect(field.Selections == 3, reason);
        }
        click.dragging = true; CheckNativeGesture("Dragging preserves the hand-selected range"); click.dragging = false;
        click.clickCount = 2; CheckNativeGesture("Double-click preserves native word selection"); click.clickCount = 1;
        Input.Shift = true; CheckNativeGesture("Shift-click extends selection"); Input.Shift = false;
        Input.compositionString = "ㅎ"; CheckNativeGesture("IME composition is not replaced"); Input.compositionString = "";
        click.button = PointerEventData.InputButton.Right; CheckNativeGesture("Right-click leaves selection alone");
        Console.WriteLine("Panel search first-click selection and native editing gesture checks passed.");
    }

    private sealed class Browser
    {
        private void ContinueSourceSearch() { }
        private bool WaitingForSources;
        private bool _knownOnly, EncyclopediaKnownOnly;
        /* BROWSER INPUT */
        private readonly RectTransform _root = new(), _grid = new(), _scrollRect = new();
        private readonly TargetView _view = new();
        private int _pickerCancelFrame = -1;
        private readonly SourcePicker _sourcePicker;
        private int _sourceChoicesVersion;
        internal Browser() => _sourcePicker = new(this);
        private sealed class SourcePicker
        {
            private readonly Browser _page;
            internal SourcePicker(Browser page) => _page = page;
            internal readonly RectTransform _popup = new(), _toggle = new(), _backdrop = new();
            internal int _first;
            private int _choicesVersion, LastRow = 17;
            internal bool IsOpen;
            internal void Close() => IsOpen = false;
            internal void Layout() { }
            private void Draw() => _choicesVersion = _page._sourceChoicesVersion;
            private bool PointerChoosingRow() => false;
            /* SOURCE PICKER INPUT */
        }
        private sealed class HistoryKey { internal bool Pressed; internal bool IsKeyDown() => Pressed; }
        private readonly Config<HistoryKey> _codexGoBackKey = new() { Value = new() }, _codexGoForwardKey = new() { Value = new() };
        private readonly List<int> historyMoves = new();
        private void MoveHistory(int direction) => historyMoves.Add(direction);
        private readonly List<int> _results = Enumerable.Range(0, 161).ToList();
        private readonly List<Cell> _cells = Enumerable.Range(0, 64).Select(_ => new Cell()).ToList();
        private readonly (RectTransform Rect, GameObject Go)[] _buttons = { (new(), new()) };
        private readonly Detail _detail = new();
        private RectTransform? _zoomHint;
        private string? _zoomModifier;
        private int _zoomHintLanguage = -1, _uiLocalizationVersion;
        private int _topRow, Columns = 8, clears;
        private int Capacity => Columns * Columns;
        internal bool SearchFocused = true;
        private bool CanInteract = true, IsDetail, modal;
        private bool IsGameUiInputBlocked(object player, bool allowCodexSearch = false)
        {
            /* CHAT GUARD */
            return modal;
        }
        private bool IsCraftingClearFavoritesHotkeyDown() => true;
        private void ClearFavorites() => clears++;
        private void SetTopRow(int row) => _topRow = row;
        private (Vector2 Panel, Vector2 Origin, int Columns)? _layout;
        private readonly Element _sortButton = new(), _search = new(), _empty = new();
        private readonly RectTransform _detailArea = new();
        private int LastRow => CraftingViewCore.PageCount(_results.Count, Capacity, Columns) - 1;
        private string? _current => IsDetail ? "Iron" : null;
        private string _railState = "";
        private float _stride;
        private const float CraftingRecipeGridCellSize = 64f, EncyclopediaSearchTop = 34f;
        private static readonly Vector2 CraftingRecipeGridFixedOffset = new(0f, -100f), CraftingBottomControlsFixedOffset = new(0f, 8f);
        private float GetCraftingRecipeIconAreaSize() => 576f;
        private void LayoutGroupRail(Vector2 origin, float height) { }
        private readonly Chrome _chrome = new();
        private sealed class Chrome { internal void Layout(Vector2 origin, float side, float gap) { } }
        private int draws;
        private void DrawGrid() => draws++;

        private sealed class Detail
        {
            /* BROWSER DETAIL INPUT */
            internal bool HasCells => true;
            internal readonly RectTransform _header = new(), Grid = new();
            internal int _firstHeaderRow, TopRow, Columns = 8;
            internal void SetGridLayout(int columns, Vector2 position, float side) => Columns = columns;
            private int VisibleCells => Columns * Columns;
            private readonly List<int> _cells = Enumerable.Range(0, 160).ToList();
            private const int HeaderItemCount = 33, HeaderColumns = 8, HeaderSlots = 16, LastHeaderRow = 3;
            private int HeaderButtonCount => Math.Min(HeaderSlots, HeaderItemCount - _firstHeaderRow * HeaderColumns);
            private readonly List<Cell> _headerButtons = new();
            private void DrawToolbar() { }
            internal bool HitGrid(Vector2 mouse) => Grid.PointerInside;
            private void SetTopRow(int row) => TopRow = row;
        }

        internal void Check()
        {
            _showCraftingRecipeGridZoomHint.Value = new(false);
            _craftingRecipeGridZoomModifier.Value = new(KeyCode.Alt, "Alt");
            _craftingListViewActive = false;
            _root.anchoredPosition = new(8f, -4f);
            foreach (var (width, height) in new[] { (570f, 740f), (360f, 740f), (570f, 560f) })
            {
                _view.Root.sizeDelta = new(width, height);
                IsDetail = false;
                int previousDraws = draws;
                Layout();
                Expect(draws == previousDraws + 1, "A resized Codex page repaints the grid");
                int writes = LayoutWrites;
                Layout();
                Expect(draws == previousDraws + 1 && LayoutWrites == writes, "An unchanged Codex restore reuses the 64 positioned cells");
                CheckNameStrip(_cells[Capacity - 1].Button.transform, _cells[Capacity - 1].Name.rectTransform);
                UpdateCraftingRecipeGridZoomHint(new InventoryGui { m_crafting = _view.Root }, _grid);
                var craft = CraftingUi.RecipeGridZoomHint!;
                Expect(craft.anchoredPosition.x + craft.sizeDelta.x == width + 2f &&
                       craft.anchoredPosition.y - craft.sizeDelta.y * .5f == -height * .5f - 16f,
                    "Crafting hint stays at the panel center offset and just inside the scrollbar.");
                foreach (bool detail in new[] { false, true })
                foreach (bool trackVisible in new[] { false, true })
                {
                    IsDetail = detail;
                    _scrollRect.gameObject.SetActive(trackVisible);
                    UpdateZoomHint();
                    var position = _root.anchoredPosition + _zoomHint!.anchoredPosition;
                    Expect(_zoomHint.gameObject.activeSelf && position.x == craft.anchoredPosition.x &&
                           position.y == craft.anchoredPosition.y, "Catalog and route hints coincide with Crafting.");
                }
            }
            IsDetail = false;
            _povCharacterView = new(this, Tab: StatsTab, Stats: this);
            Expect(IsCraftingSearchFocused(false), "Typing in the Stats history search blocks game shortcuts.");
            _povCharacterView = _povCharacterView with { Closing = true };
            Expect(!IsCraftingSearchFocused(), "Leaving Stats releases its input guard.");
            _povCharacterView = new(this);
            var search = new GameObject { transform = new RectTransform { Parent = _root } };
            EventSystem.current.currentSelectedGameObject = search;
            Modifier = false;
            GamepadDelta = 0;
            void Wheel(float delta)
            {
                Time.frameCount++;
                Input.mouseScrollDelta = new(0f, delta);
                HandleInput();
            }
            _grid.PointerInside = true;
            _itemBrowserGridScrollMode.Value = CraftingScrollMode.Row;
            SearchFocused = false;
            _sourcePicker.IsOpen = true;
            _sourcePicker._popup.PointerInside = true;
            _itemBrowserGridScrollMode.Value = CraftingScrollMode.Page;
            Modifier = true;
            Wheel(-1); HandleInput(); Modifier = false;
            Wheel(-1);
            Expect(_sourcePicker._first == 2 && _topRow == 0 && Columns == 8,
                "The source menu moves one row per wheel step, including with Alt held, without paging or zooming the grid.");
            Wheel(1);
            Expect(_sourcePicker._first == 1, "The source menu can scroll back by one row.");
            _itemBrowserGridScrollMode.Value = CraftingScrollMode.Row;
            foreach (bool gamepad in new[] { false, true })
            {
                _sourcePicker.IsOpen = true;
                Time.frameCount++;
                ZInput.Escape = !gamepad; ZInput.Cancel = gamepad;
                Expect(Chat.instance.HasFocus(), "The open picker reserves Escape/B before vanilla checks inventory input.");
                HandleInput();
                Expect(!_sourcePicker.IsOpen && Chat.instance.HasFocus(), "Cancel closes the picker and keeps the same press from closing the inventory.");
                ZInput.Escape = ZInput.Cancel = false;
                Time.frameCount++;
                Expect(!Chat.instance.HasFocus(), "The closed picker releases the cancel guard on the next frame.");
            }
            SearchFocused = true;
            Wheel(-1); HandleInput();
            Expect(_topRow == 1, "A focused search accepts one wheel step over the results.");
            _grid.PointerInside = false; _scrollRect.PointerInside = true;
            Wheel(-1);
            Expect(_topRow == 2, "The visible results scrollbar accepts a wheel step during search.");
            Expect(Chat.instance.HasFocus(), "Ordinary game input still sees the focused Codex field after scrolling.");
            Chat.instance.NativeFocus = true; Wheel(-1); Chat.instance.NativeFocus = false;
            Chat.instance.ExternalFocus = true; Wheel(-1); Chat.instance.ExternalFocus = false;
            CraftingUi.SearchInput = new(); Wheel(-1); CraftingUi.SearchInput = null;
            Expect(_topRow == 2, "Real chat focus, another mod's chat guard and other focused fields still block Codex scroll.");
            modal = true; Wheel(-1); modal = false;
            GamepadDelta = -1; Wheel(0);
            _scrollRect.PointerInside = false; _buttons[0].Rect.PointerInside = true; Wheel(-1);
            Expect(_topRow == 2 && clears == 0, "Modal windows, gamepad input and the favorites hotkey are guarded while editing.");
            IsDetail = true; _detail._header.PointerInside = true;
            GamepadDelta = 1; Wheel(0);
            Expect(_detail._firstHeaderRow == 0, "Gamepad input cannot scroll the route header during search.");
            Wheel(1);
            _detail._header.PointerInside = false; _detail.Grid.PointerInside = true;
            Wheel(-1);
            Expect(_detail._firstHeaderRow == 1 && _detail.TopRow == 1 && EventSystem.current.currentSelectedGameObject == search,
                "A wheel over routes or detail rows scrolls the pointed region and leaves focus on the search.");
            _itemBrowserGridScrollMode.Value = CraftingScrollMode.Page;
            Wheel(-1);
            Expect(_detail.TopRow == 9, "Switching to Page advances eight detail rows from the current position");
            Wheel(-1);
            Expect(_detail.TopRow == 12, "The last detail page stops at the final row");
            _detail._header.PointerInside = true;
            Wheel(1);
            Expect(_detail._firstHeaderRow == 3 && _detail.TopRow == 12, "The route toolbar pages upward by its two visible rows");
            _detail._header.PointerInside = false;
            IsDetail = false;
            _grid.PointerInside = true;
            Wheel(-1);
            Expect(_topRow == 10, "A catalog page advances eight rows at 8x8");
            Modifier = true;
            for (int i = 0; i < 4; i++) Wheel(1);
            Modifier = false;
            Wheel(-1);
            Expect(Columns == 4 && _topRow == 21, "The catalog retains the first visible result row across zooms, then advances four rows");
            IsDetail = true;
            Expect(_detail.Columns == 4, "Codex routes inherit the catalog zoom");
            Modifier = true;
            Wheel(-1);
            Expect(Columns == 5 && _detail.Columns == 5 && Preferences.CodexGridColumns == 5 &&
                   Preferences.AppearanceGridColumns == 8 && _craftingRecipeGridSize.Value == 7,
                "Zooming a Codex route changes the catalog and leaves the other tabs at their own sizes");
            SearchFocused = false;
            GamepadDelta = 0;
            _codexGoBackKey.Value.Pressed = true;
            SearchFocused = true;
            Wheel(0);
            SearchFocused = false;
            modal = true;
            Wheel(0);
            modal = false;
            CanInteract = false;
            Wheel(0);
            CanInteract = true;
            foreach (bool changed in new[] { true, false })
            {
                EncyclopediaKnownOnly = changed;
                _view.RefreshAt = 100f;
                Wheel(0);
                Expect(_view.RefreshAt == 0f && historyMoves.Count == 0,
                    "Changing the discovery filter refreshes the open page before its history shortcut can act on stale entries.");
                _knownOnly = changed;
            }
            Wheel(0);
            _codexGoBackKey.Value.Pressed = false;
            _codexGoForwardKey.Value.Pressed = true;
            Wheel(0);
            _codexGoForwardKey.Value.Pressed = false;
            Expect(historyMoves.SequenceEqual(new[] { -1, 1 }), "History shortcuts use the Codex input guards and route once to back or forward.");
            _buttons[0].Go.SetActive(false);
            Wheel(0);
            Expect(clears == 0, "A category in the former favorites slot must not accept the clear-favorites shortcut.");
            _buttons[0].Go.SetActive(true);
            Wheel(0);
            Expect(clears == 1, "Showing the favorites category restores its shortcut.");
            IsDetail = false;
            WaitingForSources = true;
            _results.Clear();
            _topRow = 6;
            int firstResult = _topRow * Columns;
            Preferences.CodexGridColumns = 4;
            Layout();
            Expect(_topRow == firstResult / Columns, "Resizing preserves the restored list position while mod sources are loading.");
            WaitingForSources = false;
            Preferences.CodexGridColumns = 8;
            Layout();
            Expect(_topRow == 0, "A confirmed empty list returns to the first row.");
            Console.WriteLine("Encyclopedia scroll modes, zoom, pointer routing, search focus and modal guards passed.");
        }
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
        private (Vector2 Panel, Vector2 Origin, int Columns)? _layout;
        private float CellSize => Math.Max(1f, _stride - 8f);
        private readonly Browse _browse = new();
        private readonly BoundaryLines _sortBoundaries = new();
        private readonly BoundaryLines _favoriteOutlines = new();
        private readonly Config<SortDividerMode> _showAppearanceSortDividers = new() { Value = SortDividerMode.On };
        private sealed class Browse
        {
            internal (bool Known, bool Favorite) this[int index] => (index != 8, index is 6 or 7 or 8 or 79);
            internal bool StartsSortSection(int index, SortDividerMode dividers) => index == 7 || index == 79;
        }
        private sealed class BoundaryLines
        {
            internal ulong Starts, ExcludedFavorites;
            internal int Count;
            internal void Draw(RectTransform parent, int columns, int count, float width, float height, float stride,
                ulong mask, ulong excludeFavorites = 0)
            { Starts = mask; Count = count; ExcludedFavorites = excludeFavorites; }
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
        private bool _updatingScrollbar, allowed = true;
        private bool CanInteract() => allowed;
        private void Refresh() { Layout(); RefreshGridOutlines(); }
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
                    Preferences.AppearanceGridColumns = dimension;
                    Layout();
                    int writes = LayoutWrites;
                    Layout();
                    Expect(LayoutWrites == writes, "Restoring the same gallery layout leaves every rectangle untouched");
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
                    CheckNameStrip(last, _cells[Capacity - 1].Label.rectTransform);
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
                           _root.anchoredPosition.y + hint.anchoredPosition.y - hint.sizeDelta.y * .5f == -height * .5f - 16f,
                        "The appearance hint follows the crafting panel center offset at every grid size");
                    Expect(_requirements.All(slot => slot.Root.anchoredPosition.y <= _grid.anchoredPosition.y - expectedSide + 8f &&
                           _root.anchoredPosition.y + slot.Root.anchoredPosition.y - slot.Root.sizeDelta.y >= -height),
                        "Cost stays below the last cells and within the panel");
                }
            }
            Preferences.AppearanceGridColumns = 6;
            Layout();
            Modifier = false;
            _craftingGridScrollMode.Value = _craftingListScrollMode.Value = CraftingScrollMode.Page;
            _appearanceGridScrollMode.Value = CraftingScrollMode.Row;
            _grid.PointerInside = true;
            Wheel(-3);
            Position(1, 6, true, "A wheel gesture advances a single row, including fast wheel input");
            Expect(_sortBoundaries.Starts == (1UL << 1) && _sortBoundaries.Count == 36,
                "Appearance divider positions follow the first displayed catalog index after scrolling");
            Expect(_favoriteOutlines.Starts == 3,
                "Only visible known favorites enter the merged outline after scrolling");
            Expect(_sortBoundaries.ExcludedFavorites == _favoriteOutlines.Starts,
                "The sort renderer excludes exactly the two visible favorites, including the cell at the section start");
            _showAppearanceSortDividers.Value = SortDividerMode.Off;
            RefreshGridOutlines();
            Expect(_sortBoundaries.Starts == 0 && FirstIndex == 6, "Disabling dividers clears the visible overlay in place");
            Expect(_favoriteOutlines.Starts == 3,
                "Hiding tier dividers preserves the favorite outline");
            _showAppearanceSortDividers.Value = SortDividerMode.On;
            RefreshGridOutlines();
            Expect(_sortBoundaries.Starts == (1UL << 1) && FirstIndex == 6, "Re-enabling dividers restores the same page boundaries");
            Expect(_sortBoundaries.ExcludedFavorites == _favoriteOutlines.Starts,
                "Re-enabling green dividers preserves the favorite exclusions");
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
            Expect(_favoriteOutlines.Starts == (1UL << 31) && _favoriteOutlines.Count == 32,
                "The merged outline follows the last incomplete page");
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
            Expect(Preferences.AppearanceGridColumns == 4 && Preferences.CodexGridColumns == 8 &&
                   _craftingRecipeGridSize.Value == 7 && Saves == 2,
                "Gallery zoom saves only its own size and skips the write at the lower limit");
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
            var mixedCost = Enumerable.Range(1, 5).ToDictionary(i => "M" + i, i => i);
            mixedCost["Coins"] = 6;
            Offered = NativeTransmogCost.Materials(mixedCost);
            foreach (var (key, count) in Offered.Items) Owned[key] = count;
            Owned["M5"] = 0;
            string[] Visible() => _requirements.Where(r => r.Root.gameObject.activeSelf).Select(r => r.Display.Key).ToArray();
            for (int tick = 0; tick <= 2; tick++)
            {
                Time.fixedTime = tick;
                RefreshCost(NativeLookOriginal, selection, null, true);
                var expected = tick == 1 ? new[] { "M5", "Coins" } : new[] { "M1", "M2", "M3", "M4" };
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
class Chat
{
    public static readonly Chat instance = new();
    public bool NativeFocus, ExternalFocus;
    private delegate void FocusPostfix(ref bool result);
    private static readonly FocusPostfix ApplyPostfix = typeof(ChatHasFocusInventorySlotsInputPatch)
        .GetMethod("Postfix", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)
        .CreateDelegate<FocusPostfix>();
    public bool HasFocus()
    {
        bool result = NativeFocus;
        ApplyPostfix(ref result);
        return result || ExternalFocus;
    }
}
class TargetView { public readonly object Player = new(); public object? Target = new(); public RectTransform Root = new(); public float RefreshAt; }
class Element { public bool interactable; public RectTransform rectTransform = new(); public RectTransform transform => rectTransform;
    public GameObject gameObject => rectTransform.gameObject; public bool IsInteractable() => interactable; }
class Cell { public Element Button = new(), Name = new(); public Element Label => Name; }
record Shortcut(KeyCode MainKey, string Text) { public string GetDisplayText() => Text; }
enum KeyCode { None, Alt, Other, LeftShift, RightShift, Escape }
static class ZInput
{
    internal static bool Escape, Cancel;
    internal static bool GetKeyDown(KeyCode key) => key == KeyCode.Escape && Escape;
    internal static bool GetButtonDown(string key) => key == "JoyButtonB" && Cancel;
}
record Toggle(bool Off) { public bool IsOff() => Off; public bool IsOn() => !Off; }
class Config<T> { public T Value; }
class InventoryGui { public int Selected; public int GetSelectedRecipeIndex() => Selected; public RectTransform m_crafting = new(); }
class RectTransform
{
    public GameObject gameObject = new();
    public bool PointerInside;
    public RectTransform? Parent;
    public Vector2 anchoredPosition, sizeDelta;
    public (Vector2 size, float width, float height) rect => (sizeDelta, sizeDelta.x, sizeDelta.y);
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
class EventSystem { public static EventSystem current = new(); public GameObject? currentSelectedGameObject;
    public bool alreadySelecting; public void SetSelectedGameObject(GameObject target) => currentSelectedGameObject = target; }
struct Vector2
{
    public float x, y;
    public Vector2(float x, float y) { this.x = x; this.y = y; }
    public static Vector2 one => new(1f, 1f);
    public static Vector2 zero => new();
    public static Vector2 up => new(0, 1);
    public static Vector2 right => new(1, 0);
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
static class Input { public static Vector2 mouseScrollDelta; public static bool Shift;
    public static bool GetMouseButtonDown(int button) => false;
    public static string compositionString = ""; public static bool GetKey(KeyCode key) => Shift; }
class PointerEventData { public enum InputButton { Left, Right } public InputButton button; public bool dragging; public int clickCount = 1; }
class TMP_InputField
{
    public string text = "";
    public bool isFocused = true, isActiveAndEnabled = true;
    public int Selections;
    public bool IsInteractable() => true;
    public virtual void OnPointerClick(PointerEventData data) { }
    public virtual void OnPointerExit(PointerEventData data) { }
    protected void SelectAll() => Selections++;
    protected void UpdateLabel() { }
}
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
