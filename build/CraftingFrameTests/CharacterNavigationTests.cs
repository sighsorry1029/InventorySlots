using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

internal static class CharacterNavigationTests
{
    internal static void Run()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "PathOfValheimanCharacterUi.cs"))) root = root.Parent;
        if (root == null) throw new DirectoryNotFoundException("InventorySlots checkout");
        MethodDeclarationSyntax Read(string file, string name) => CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(root.FullName, file)))
            .GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>().Single(m => m.Identifier.ValueText == name);
        string members = string.Concat(new[] { "SetPathOfValheimanCharacter", "SuspendPathOfValheimanCharacterUi",
            "ClosePathOfValheimanCharacterUi", "ClearPathOfValheimanCharacterUi", "FailPathOfValheimanCharacterTab",
            "IsPathOfValheimanCharacterActive", "AreAppearanceSlotPanelsHidden", "RetainCharacterCraftingMask", "CaptureCharacterCraftingMask", "RestoreCharacterCraftingMask",
            "AvailableCharacterTabs", "SetEncyclopediaAvailable", "CanUseCharacterTab", "FirstCharacterTab", "DisablePovCharacterNavigation",
            "StatsNavigationTarget", "SelectCharacterNavigation", "UpdateCharacterNavigation", "LayoutPathOfValheimanCharacter",
            "SyncCharacterPanelRect", "CopyPovCharacterRect", "CaptureAppearancePanelBaseline", "RememberAppearancePanelBaseline", "GetAppearancePanelHeightDelta",
            "SyncPathOfValheimanCharacterBackground", "RefreshCharacterNavigationLabels", "RefreshCharacterPage" }
            .Select(name => Read("PathOfValheimanCharacterUi.cs", name).ToFullString()));
        var update = Read("PathOfValheimanCharacterUi.cs", "UpdatePathOfValheimanCharacterUiCore");
        members += update.Parent!.ChildNodes().OfType<EnumDeclarationSyntax>()
            .Single(e => e.Identifier.ValueText == "CraftingMaskState").ToFullString();
        var config = CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(root.FullName, "PluginConfigBinding.cs"))).GetRoot();
        members += config.DescendantNodes().OfType<PropertyDeclarationSyntax>().Single(p => p.Identifier.ValueText == "ShowEncyclopedia").ToFullString();
        members += CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(root.FullName, "Plugin.cs")))
            .GetRoot().DescendantNodes().OfType<EnumDeclarationSyntax>().Single(e => e.Identifier.ValueText == "Toggle").ToFullString();
        members += CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(root.FullName, "CharacterPanelButton.cs")))
            .GetRoot().DescendantNodes().OfType<ClassDeclarationSyntax>().Single().ToFullString();
        members += update.Parent!.ChildNodes().OfType<FieldDeclarationSyntax>()
            .Single(field => field.Declaration.Variables.Any(v => v.Identifier.ValueText == "CharacterNavigationTabs")).ToFullString();
        var actionSource = CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(root.FullName, "AppearanceActionView.cs")));
        members += string.Concat(actionSource.GetRoot().DescendantNodes().OfType<ClassDeclarationSyntax>().First().Members);
        var combat = CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(root.FullName, "AppearanceActionInput.cs")))
            .GetRoot().DescendantNodes().OfType<ClassDeclarationSyntax>().First();
        members += combat.Members.OfType<EnumDeclarationSyntax>().Single(e => e.Identifier.ValueText == "AppearanceCombatButtons").ToFullString();
        members += combat.Members.OfType<ClassDeclarationSyntax>().Single(c => c.Identifier.ValueText == "AppearanceCombatInput").ToFullString();
        foreach (string name in new[] { "ReadAppearanceCombatButtons", "CanSendAppearanceCombatInput",
            "SampleAppearanceCombatInput", "SetAppearanceActionControls" })
            members += Read("AppearanceActionInput.cs", name).ToFullString();
        members += update.ToFullString();
        foreach (string name in new[] { "TryDeferCharacterCraftingRefresh", "HasPendingCharacterCraftingRefresh",
            "PrepareRetainedCraftingMask", "CanResumePersonalCharacterPage",
            "FlushVisibleCraftingRefresh", "ForgetCharacterCraftingRefresh" })
            members += Read("CharacterPageCraftingRefresh.cs", name).ToFullString();
        var show = Read("InventoryPatchHandlers.cs", "OnInventoryGuiShow");
        var navigateOnShow = show.Body!.Statements.OfType<IfStatementSyntax>()
            .Single(statement => statement.Condition.ToString() == "!wasAlreadyVisible");
        members += show.WithBody(SyntaxFactory.Block(navigateOnShow)).ToFullString();
        var hidePatch = CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(root.FullName, "ContainerGuiPatches.cs")))
            .GetRoot().DescendantNodes().OfType<ClassDeclarationSyntax>().Single(c => c.Identifier.ValueText == "InventoryGuiHideRestoreContainerPanelPatch");
        foreach (var method in hidePatch.Members.OfType<MethodDeclarationSyntax>())
            members += method.WithIdentifier(SyntaxFactory.Identifier("Hide" + method.Identifier.ValueText)).ToFullString();
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Select(path => MetadataReference.CreateFromFile(path));
        var source = Host.Replace("/* PRODUCTION */", members)
            .Replace("/* FILTERS */", Read("AppearanceBrowseControls.cs", "Blur").ToFullString())
            .Replace("/* BROWSER */", Read("EncyclopediaPageBrowse.cs", "RememberRecent").ToFullString() +
                Read("EncyclopediaPageBrowse.cs", "RefreshRecentShortcuts").ToFullString() +
                Read("EncyclopediaPageBrowse.cs", "OpenItem").ToFullString() +
                Read("EncyclopediaPage.cs", "Blur").ToFullString());
        var compilation = CSharpCompilation.Create("CharacterNavigationRegression",
            new[] { CSharpSyntaxTree.ParseText(source),
                CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(root.FullName, "Shared/Localization/ConfigText.cs"))),
                CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(root.FullName, "Shared/Localization/ConfigChoiceAttribute.cs"))) }, references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var stream = new MemoryStream();
        var result = compilation.Emit(stream);
        if (!result.Success) throw new Exception(string.Join("\n", result.Diagnostics));
        try { Assembly.Load(stream.ToArray()).GetType("Host")!.GetMethod("Check")!.Invoke(null, null); }
        catch (TargetInvocationException error) { throw error.InnerException!; }
    }

    private const string Host = """
using System;
using System.Collections.Generic;
using InventoryLocalization;
using InventorySlotsPlugin = Host;
public static class Host
{
    /* PRODUCTION */
    private static PovCharacterView _povCharacterView;
    private static PovCharacterView _pendingCraftingRefresh;
    private static InventoryGui _povCharacterFailedGui;
    private static bool NativeRecipes = true;
    private static bool CraftTab = true;
    private static bool IsCraftingCraftTabSelected(InventoryGui gui) => CraftTab;
    private static bool IsNativeCraftingRecipeTab(InventoryGui gui) => NativeRecipes;
    private static class CharacterCraftingOpen { internal static InventoryGui PersonalOpen; }
    private static class PovHiddenCraftingRows
    {
        internal static bool CanKeepSelection() => true;
        internal static bool Request(InventoryGui gui) => false;
    }
    private static class CharacterCraftingSetup
    {
        internal static bool AllowHooks = true;
        internal static bool CanDelayHooks() => AllowHooks;
        internal static int Calls;
        internal static void Refresh(InventoryGui gui, bool focusView)
        {
            Expect(gui == InventoryGui.instance && focusView && !_povCharacterView.Active,
                "A deferred refresh targets the visible crafting panel and preserves native focus");
            Calls++;
        }
    }
    private static bool IsDedicatedServer, Available = true, Preview;
    private static bool HideSlotPanelsInAppearance = true;
    private static bool Anvil;
    private static bool IsPathOfValheimanCraftingWindowActive(InventoryGui gui) => Anvil;
    private static int Checks, LookRefreshes;
    private static int _uiLocalizationVersion, BookRefreshes;
    private static class Time { internal static float unscaledTime; }
    private static void PlacePovCharacterAfter(RectTransform first, RectTransform second) { }
    private static string PovCharacterText(string key) => key;
    private static string EncyclopediaText(string key) => key;
    private const int CraftingTab = -1, AppearanceTab = 0, SkillsTab = 1, StatsTab = 2, PovStatsTab = 3, EncyclopediaTab = 4;
    private static bool VneiInstalled = true;
    private const string VeiledRecipesGuid = "VeiledRecipes";
    private static bool VeiledInstalled;
    private static bool HasPlugin(string guid) => guid == VeiledRecipesGuid ? VeiledInstalled : guid == "com.maxsch.valheim.vnei" && VneiInstalled;
    private sealed class BrowserSetting { public Toggle Value = Toggle.On; }
    private static BrowserSetting _showCodex = new();
    private enum CharacterButtonStyle { Tab }
    private static CharacterPanelButton NewPovCharacterButton(InventoryGui gui, RectTransform parent, string name, Action select, CharacterButtonStyle style) => new();
    private static RectTransform NewPovCharacterRect(string name, RectTransform parent) => new() { parent = parent };
    private sealed class SearchField
    {
        internal string text = "";
        internal bool isFocused;
        internal void DeactivateInputField() => isFocused = false;
        internal void SetTextWithoutNotify(string value) => text = value;
    }
    private sealed class EncyclopediaPage
    {
        /* BROWSER */
        private readonly PovCharacterView _view;
        internal EncyclopediaPage(PovCharacterView view) => _view = view;
        internal string _current, _selected, _query = "", _selectedGroup = "", _kind;
        internal bool IsDetail { get => _current != null; set => _current = value ? "Iron" : null; }
        internal readonly SearchField _search = new();
        internal sealed class SourcePicker
        {
            internal bool IsOpen;
            internal void Close() => IsOpen = false;
        }
        internal readonly SourcePicker _sourcePicker = new();
        private bool SearchFocused => _search.isFocused;
        internal sealed class Visit { internal int Sort; }
        internal readonly List<Visit> _history = new() { new() };
        internal int _historyIndex, _topRow, _sort;
        internal const int PreferredSort = 1;
        private sealed record EncyclopediaItem(string Id, bool Visible = true, bool HasRoute = true);
        private sealed class EncyclopediaCatalog
        {
            internal readonly Dictionary<string, EncyclopediaItem> Items = new();
            internal static bool HasVisibleRoute(Player player, EncyclopediaItem item, bool knownOnly) => item.HasRoute;
        }
        private sealed class EncyclopediaDetail
        {
            internal const int HeaderSlots = 16;
            internal void FoldUpgradesForReturn() { }
            internal readonly List<EncyclopediaItem> Drawn = new();
            internal void DrawRecentShortcuts(List<EncyclopediaItem> items) { Drawn.Clear(); Drawn.AddRange(items); }
        }
        private readonly EncyclopediaDetail _detail = new();
        private readonly EncyclopediaCatalog _catalog = new();
        private bool CanInteract => _view.Active;
        private bool EncyclopediaKnownOnly => _knownOnly;
        private string Capture(string id) => id;
        private void PushVisit(string id) { _current = id; _history.Add(new()); }
        private sealed class Chrome { internal int Refreshes; internal void Refresh(bool languageChanged) => Refreshes++; }
        private readonly Chrome _chrome = new();
        private int _draws;
        private void DrawGrid() => _draws++;
        private readonly List<string> _recentIds = new();
        private readonly List<EncyclopediaItem> _recentShortcuts = new();
        internal bool _visibilityChecked, _knownOnly;
        private bool _returningToRows;
        private bool Visible(EncyclopediaItem item, bool? knownOnly = null) => item.Visible;
        internal int Layouts;
        internal void Layout() => Layouts++;
        internal void Refresh() => BookRefreshes++;
        internal void ContinueRowCheck() { }
        internal void HandleInput() { }
        internal void CheckRecentShortcuts()
        {
            for (int i = 0; i < 18; i++)
            {
                string id = "Item" + i;
                _catalog.Items.Add(id, new(id));
                RememberRecent(id);
            }
            RefreshRecentShortcuts();
            Expect(_detail.Drawn.Count == 16 && _detail.Drawn[0].Id == "Item17" && _detail.Drawn[15].Id == "Item2",
                "The catalog fills both rows with the sixteen most recently opened prefabs");
            _catalog.Items["Item14"] = new("Item14", false);
            _catalog.Items.Remove("Item15");
            _current = "Item2";
            RememberRecent(_current);
            RefreshRecentShortcuts();
            Expect(_detail.Drawn.Count == 0, "Entering a detail clears every catalog shortcut even with no route filters");
            _current = null;
            RefreshRecentShortcuts();
            Expect(_recentIds.Count == 16 && !_recentIds.Contains("Item1") && _detail.Drawn.Count == 14 &&
                _detail.Drawn[0].Id == "Item2" && _detail.Drawn[1].Id == "Item17" && _detail.Drawn[2].Id == "Item16" &&
                _detail.Drawn[3].Id == "Item13", "Returning to the catalog restores distinct recent visits and skips missing or masked prefabs");
        }

        internal void CheckEmptyDetail()
        {
            _catalog.Items.Add("Barrel", new("Barrel", HasRoute: false));
            _catalog.Items.Add("Gold", new("Gold"));
            _query = "bar"; _topRow = 3;
            OpenItem("Barrel");
            Expect(_current == null && _selected == "Barrel" && _history.Count == 1 && _topRow == 3 && _query == "bar" &&
                _draws == 1 && _chrome.Refreshes == 1, "A route-less prefab updates selection and header on the existing grid");
            OpenItem("Gold"); OpenItem("Barrel");
            Expect(_current == "Gold" && _history.Count == 2 && _selected == "Gold",
                "An empty detail link keeps the current route and adds no extra history entry");
        }
    }
    private static bool ShowAppearanceTab = true;
    private static bool ShowStatsTab = true;
    private static bool PovCanMutate(Player player) => _pov != null;
    private sealed class Pov { public bool Fail; public bool Enabled() => Fail ? throw new InvalidOperationException() : true; }
    private static Pov _pov = new();
    private static (RectTransform Panel, float HeightDelta, float AnchorSpan) _appearancePanelBaseline;
    private static Snapshot _craftingPanelRootSnapshot;
    private class Snapshot { public RectTransform Rect; }
    private static Vector2 _craftingPanelOriginalSizeDelta;
    private const float CraftingPanelBottomFixedExtension = 84f;
    private static Func<bool> _povEnchantOpen = () => false;
    private static Action _povCloseEnchant = () => { };
    private static Factory _povSkillsFactory = new(), _povStatsFactory = new();
    private static bool CanShowPathOfValheimanCharacter(Player p) => p != null && Available;
    private static bool IsInventoryPanelClosing(InventoryGui gui) => gui.Closing;
    private static object _povAppearanceCameraFailedView;
    private static void ResetPathOfValheimanAppearanceCamera() { }
    private static void ValidatePathOfValheimanAppearanceCamera() { }
    private static void ValidatePathOfValheimanLookPreview() { }
    private static bool IsAppearanceInputBlocked(PovCharacterView view) => Modal;
    private static bool AppearanceActionInputAvailable = true;
    private static bool WorldPointer, FreshActionCamera = true;
    private static bool CanStartAppearanceActionPress(PovCharacterView view, bool requireWorldPointer) =>
        FreshActionCamera && (!requireWorldPointer || WorldPointer);
    private static bool ShouldBlockContainerPreviewInteraction(InventoryGui gui) => HoverContainer;
    private static bool Modal, HoverContainer;
    private static string AppearanceText(string key) => key;
    private static float PovCharacterCraftTimer(InventoryGui gui) => gui.Timer;
    private static object PovCharacterDragItem(InventoryGui gui) => gui.Drag;
    private static object PovCharacterDragGo(InventoryGui gui) => gui.Drag;
    private static void ClearPathOfValheimanLookPreview() => Preview = false;
    private static void PovSelectCraftTab(InventoryGui gui) { }
    private static void ClearCraftingQueue() { }
    private static void HideCraftingPinnedTooltips() { }
    private static void SetTopLeftRectLayout(RectTransform rect, Vector2 pos, Vector2 size) { rect.anchoredPosition = pos; rect.sizeDelta = size; }
    private sealed class AppearanceGallery
    {
        internal enum AppearanceBrowseFilter { All, Gear }
        internal sealed class Filters
        {
            /* FILTERS */
            internal string Query = "";
            internal readonly SearchField _search = new();
        }
        internal readonly Filters _filters = new();
        internal AppearanceBrowseFilter _filter;
        internal int _topRow;
        private readonly PovCharacterView _view;
        internal object Selection;
        internal AppearanceGallery(PovCharacterView view) => _view = view;
        internal int Layouts;
        internal void Layout() => Layouts++;
        internal void Refresh() => LookRefreshes++;
        internal void HandleWheel() { }
        internal void Suspend() { _filters.Blur(); Preview = false; }
        internal void Resume() => Preview = Selection != null && _view.Target != null;
        internal void ReleaseTarget() { Suspend(); Selection = null; _view.Target = null; }
    }
    private sealed class CharacterStatsPage
    {
        internal CharacterStatsPage(RectTransform page) { }
        internal void Refresh(Player p) { }
        internal bool UpdateHover() => false;
        internal void Blur() { }
    }
    private static PovCharacterView CreatePathOfValheimanCharacterView(InventoryGui gui, Player player)
    {
        var view = new PovCharacterView { Gui = gui, Player = player, AvailableTabs = AvailableCharacterTabs(player),
            CraftingBackground = new() { parent = gui.m_crafting } };
        SetEncyclopediaAvailable(view, ShowEncyclopedia);
        return view;
    }
    private static class CraftingController { internal static void ClearHoveredRecipe() { } }
    private static class Log { internal static void LogWarning(string text) { } }
    private static int LookupPolls;
    private static void HandleCodexLookup(PovCharacterView view) => LookupPolls++;
    private sealed class PovCharacterView
    {
        internal InventoryGui Gui;
        internal Player Player;
        internal bool Active, Closing, CharacterSelected, OwnGroup, OriginalInteractable, OriginalRaycasts;
        internal float OriginalAlpha, RefreshAt;
        internal int Tab, Language, AvailableTabs;
        internal AppearanceActionPhase ActionPhase;
        internal readonly AppearanceCombatInput CombatInput = new();
        internal Vector2 Size;
        internal object Target;
        internal CharacterStatsPage Stats;
        internal AppearanceGallery Gallery;
        internal EncyclopediaPage Encyclopedia;
        internal object LookupCatalog;
        internal RectTransform Root = new(), Background = new(), CraftingBackground;
        internal RectTransform Navigation = new();
        internal int PreferredStatsTab = StatsTab, NavigationMask = -1;
        internal float NavigationWidth = -1f;
        internal CanvasGroup CraftingGroup = new();
        internal CraftingMaskState CraftingMask;
        internal bool[] Failed = new bool[5];
        internal Panel[] Native = new Panel[5];
        internal RectTransform[] Pages = { new(), new(), new(), new(), null };
        internal CharacterPanelButton[] NavigationButtons = { new(), null, new(), new(), new() };
        internal CharacterPanelButton[] StatsChoices = { new(), new() };
    }
    private static void Expect(bool value, string label)
    { if (!value) throw new Exception(label); Checks++; }
    private static PovCharacterView Fresh()
    {
        Available = true; InventoryGui.Visible = true;
        InventoryGui.instance = new(); Player.m_localPlayer = new();
        return _povCharacterView = CreatePathOfValheimanCharacterView(InventoryGui.instance, Player.m_localPlayer);
    }
    private static void Hide(bool finish)
    {
        var gui = InventoryGui.instance;
        HidePrefix(gui, out bool retain);
        gui.ContainerOpen = false;
        InventoryGui.instance.Closing = true; InventoryGui.Visible = false;
        HidePostfix(gui, retain, true);
        UpdatePathOfValheimanCharacterUiCore();
        if (!finish) return;
        InventoryGui.instance.m_inventoryRoot.gameObject.SetActive(false);
        UpdatePathOfValheimanCharacterUiCore();
    }
    private static void OnInventoryGuiHide() => SuspendPathOfValheimanCharacterUi();
    private static void Show()
    {
        InventoryGui.instance.Closing = false;
        InventoryGui.Visible = true;
        InventoryGui.instance.m_inventoryRoot.gameObject.SetActive(true);
        OnInventoryGuiShow(false); // The production postfix runs after native Show.
        UpdatePathOfValheimanCharacterUiCore();
    }
    internal static void ApplyVanillaButtonImage(Button source, Image target)
    {
        target.sprite = source.image.sprite;
        target.color = source.image.color;
    }

    private static void CheckButtonStyles()
    {
        var tab = new Button { transition = Selectable.Transition.SpriteSwap };
        tab.image.sprite = new Sprite();
        tab.image.color = new Color(.87f, .75f, .64f);
        tab.spriteState = new SpriteState { highlightedSprite = new(), pressedSprite = new(), disabledSprite = new() };
        tab.interactable = false; // Native Craft is the active tab when its frame is sampled.
        var craft = new Button { transition = Selectable.Transition.ColorTint };
        craft.image.sprite = new Sprite();
        craft.image.color = new Color(.73f, .81f, .92f);
        craft.colors = new ColorBlock { normalColor = new(.98f, .66f, .3f), highlightedColor = new(.99f, .83f, .41f),
            pressedColor = new(.73f, .60f, .39f), disabledColor = new(.63f, .62f, .6f, .85f), colorMultiplier = 1f };
        var toggleText = new Color(1f, .86f, .52f, .95f);
        var tabText = new Color(.93f, .92f, .91f);
        var selectedText = new Color(1f, .62f, .25f);
        var disabledText = craft.colors.disabledColor;
        var label = new TMP_Text();
        CharacterPanelButton Make(Button frame, Color normalText)
        {
            var control = new CharacterPanelButton { transition = frame.transition, colors = frame.colors, spriteState = frame.spriteState };
            ApplyVanillaButtonImage(frame, control.image);
            control.BindStyle(label, frame, craft, normalText, disabledText, selectedText);
            return control;
        }
        var apply = Make(craft, craft.colors.normalColor);
        Expect(label.color == craft.colors.normalColor && apply.image.sprite == craft.image.sprite, "Transmog uses the active Craft frame and text");
        apply.interactable = false;
        Expect(label.color == disabledText && apply.image.color == craft.image.color && apply.image.tint == craft.colors.disabledColor,
            "Unaffordable Transmog uses Craft's exact disabled tint and label without multiplying its base frame");
        apply.interactable = true;
        Expect(label.color == craft.colors.normalColor && apply.image.tint == craft.colors.normalColor, "Affordable Transmog restores Craft's enabled appearance");
        var utility = Make(tab, toggleText);
        Expect(label.color == toggleText && utility.image.overrideSprite == tab.image.sprite, "Appearance toggle uses the Group/Tier idle frame and gold label");
        utility.Hover(true);
        Expect(utility.image.overrideSprite == tab.spriteState.highlightedSprite && label.color == toggleText, "Enabled header toggle receives the original hover sprite");
        utility.interactable = false;
        Expect(label.color == disabledText && utility.image.overrideSprite == craft.image.sprite && utility.image.tint == craft.colors.disabledColor,
            "Unavailable Appearance toggle switches from a hovered tab sprite to the disabled Craft frame and tint");
        utility.interactable = true;
        Expect(label.color == toggleText && utility.image.overrideSprite == tab.spriteState.highlightedSprite && utility.image.tint == Color.white,
            "An available toggle restores header hover without a leftover disabled Craft tint");
        var nav = Make(tab, tabText);
        nav.SetTabState(false, true);
        Expect(nav.interactable && label.color == tabText && nav.image.overrideSprite == tab.image.sprite && nav.image.color == tab.image.color,
            "Unselected destination uses the native idle frame even if sampled from the selected Craft tab");
        nav.Hover(true);
        Expect(nav.image.overrideSprite == tab.spriteState.highlightedSprite && label.color == tabText, "Unselected tab is clickable and keeps its native hover");
        nav.SetTabState(true, true);
        nav.Hover(false);
        Expect(!nav.interactable && label.color == selectedText && nav.image.overrideSprite == tab.spriteState.disabledSprite,
            "Selected destination keeps native Craft's selected-tab frame after pointer exit");
        nav.SetTabState(false, false);
        Expect(!nav.interactable && label.color == disabledText && nav.image.overrideSprite == craft.image.sprite && nav.image.tint == craft.colors.disabledColor,
            "A blocked noncurrent destination adopts the action-disabled appearance even when interactability did not change");
        nav.SetTabState(false, true);
        Expect(nav.interactable && label.color == tabText && nav.image.overrideSprite == tab.image.sprite && nav.image.tint == Color.white,
            "Available navigation restores the idle tab frame and leaves the foreground readable");
        craft.transition = Selectable.Transition.SpriteSwap;
        craft.spriteState = new SpriteState { disabledSprite = new() };
        utility = Make(tab, toggleText);
        utility.interactable = false;
        Expect(label.color == disabledText && utility.image.overrideSprite == craft.spriteState.disabledSprite,
            "A Craft frame using SpriteSwap supplies its own disabled sprite");
    }

    private static void CheckBrowsingSession()
    {
        _showCodex.Value = Toggle.On;
        var view = Fresh();
        SelectCharacterNavigation(view, AppearanceTab);
        var gallery = view.Gallery;
        void CheckLookupPolling()
        {
            int before = LookupPolls;
            UpdatePathOfValheimanCharacterUiCore();
            Expect(LookupPolls == before + 1, "Codex shortcut polling for tab " + view.Tab + ", active " + view.Active);
        }
        CheckLookupPolling();
        gallery._filter = AppearanceGallery.AppearanceBrowseFilter.Gear;
        gallery._filters._search.text = gallery._filters.Query = "cape";
        gallery._filters._search.isFocused = true;
        gallery._topRow = 3;
        var target = view.Target = new object();
        var look = gallery.Selection = new object();
        Preview = true;
        SelectCharacterNavigation(view, EncyclopediaTab);
        var book = view.Encyclopedia;
        Expect(!Preview && !gallery._filters._search.isFocused, "Leaving Appearance suspends the character preview and text focus");
        CheckLookupPolling();
        book.CheckRecentShortcuts();
        new EncyclopediaPage(view).CheckEmptyDetail();
        book._sourcePicker.IsOpen = true;
        book._visibilityChecked = true; book.Blur();
        Expect(!book._sourcePicker.IsOpen, "Leaving the Codex dismisses the open source menu");
        Expect(book._visibilityChecked, "Unrestricted catalog visibility survives closing");
        VeiledInstalled = true; book.Blur(); VeiledInstalled = false;
        Expect(book._visibilityChecked, "Recipe masking leaves unrestricted catalog entries visible on return");
        book._visibilityChecked = book._knownOnly = true; book.Blur(); book._knownOnly = false;
        Expect(!book._visibilityChecked, "Known-only browsing rechecks discovery on return");
        book.IsDetail = true;
        book._selected = "Iron"; book._kind = "Items"; book._selectedGroup = "materials";
        book._search.text = book._query = "iron"; book._search.isFocused = true;
        book._topRow = 4; book._history.Add(new()); book._history.Add(new()); book._historyIndex = 1;
        CheckLookupPolling();
        SelectCharacterNavigation(view, CraftingTab);
        CheckLookupPolling();
        SelectCharacterNavigation(view, AppearanceTab);
        Expect(Preview && view.Target == target && gallery.Selection == look && !gallery._filters._search.isFocused &&
            gallery._filters.Query == "cape" && gallery._filters._search.text == "cape" && gallery._topRow == 3 &&
            gallery._filter == AppearanceGallery.AppearanceBrowseFilter.Gear, "Returning to Appearance resumes the same edit and browsing position");
        SelectCharacterNavigation(view, EncyclopediaTab);
        Expect(book.IsDetail && book._selected == "Iron" && book._kind == "Items" && book._selectedGroup == "materials" &&
            book._query == "iron" && !book._search.isFocused && book._topRow == 4 && book._historyIndex == 1,
            "Returning to the browser preserves its detail, filters and history without recapturing focus");
        SelectCharacterNavigation(view, CraftingTab);
        Hide(false);
        Expect(book.IsDetail && gallery._topRow == 3, "Outro keeps the current pages until the next open or completed hide");
        Show();
        Expect(!Preview && gallery._filters.Query == "cape" && gallery._filters._search.text == "cape" && gallery._topRow == 3 &&
            gallery._filter == AppearanceGallery.AppearanceBrowseFilter.Gear, "Reopening on Crafting keeps the inactive Appearance list");
        Expect(book.IsDetail && book._selected == "Iron" && book._kind == "Items" && book._selectedGroup == "materials" &&
            book._query == "iron" && book._search.text == "iron" && book._topRow == 4 && book._history.Count == 3 &&
            book._historyIndex == 1, "Closing from Crafting preserves the hidden browser session");
        SelectCharacterNavigation(view, EncyclopediaTab);
        book.IsDetail = true; book._query = "silver"; book._search.isFocused = true;
        Hide(true);
        Show();
        Expect(view.Active && view.Tab == EncyclopediaTab && view.Encyclopedia == book && book.IsDetail &&
            book._query == "silver" && !book._search.isFocused && book._historyIndex == 1,
            "Completing a close on a detail page reopens the same detail without reclaiming text focus");
        SelectCharacterNavigation(view, AppearanceTab);
        Expect(Preview && view.Target == target && gallery.Selection == look, "The outfit survives an inventory close on another page");
        Hide(true);
        Expect(!Preview, "An outfit draft is not visible outside the inventory");
        Show();
        Expect(Preview && view.Target == target && gallery.Selection == look && gallery._filters.Query == "cape" && gallery._topRow == 3,
            "Closing on Appearance restores the outfit, search and scroll on the next open");
        _showCodex.Value = Toggle.Off;
    }

    private static void CheckAppearanceSlotPanels()
    {
        var view = Fresh();
        SelectCharacterNavigation(view, AppearanceTab);
        Expect(AreAppearanceSlotPanelsHidden(view.Gui), "The Appearance tab hides its inventory slot panels");
        Expect(!AreAppearanceSlotPanelsHidden(new InventoryGui()), "An active Appearance tab cannot hide another inventory's panels");
        HideSlotPanelsInAppearance = false;
        Expect(!AreAppearanceSlotPanelsHidden(view.Gui), "Turning off the client setting restores panels on the open Appearance tab");
        HideSlotPanelsInAppearance = true;
        foreach (var otherTab in new[] { StatsTab, EncyclopediaTab, CraftingTab })
        {
            SelectCharacterNavigation(view, otherTab);
            Expect(!AreAppearanceSlotPanelsHidden(view.Gui), "Leaving Appearance restores the panels on tab " + otherTab);
            SelectCharacterNavigation(view, AppearanceTab);
            Expect(AreAppearanceSlotPanelsHidden(view.Gui), "Returning to Appearance reapplies the current setting");
        }
        Hide(true);
        Expect(!AreAppearanceSlotPanelsHidden(view.Gui), "A remembered Appearance tab releases the panels while closed");
    }

    private static void CheckCraftingMask()
    {
        foreach (int tab in new[] { AppearanceTab, EncyclopediaTab })
        {
            var view = Fresh();
            var group = view.CraftingGroup;
            group.alpha = .7f;
            group.interactable = false;
            SelectCharacterNavigation(view, tab);
            UpdatePathOfValheimanCharacterUiCore();
            Expect(group.alpha == 0f && !group.interactable && !group.blocksRaycasts, "Page masks crafting");
            int masked = group.Writes;
            foreach (bool finishOutro in new[] { true, false, true })
            {
                Hide(finishOutro);
                UpdatePathOfValheimanCharacterUiCore();
                PrepareRetainedCraftingMask(view.Gui, personalOpen: true);
                CharacterCraftingOpen.PersonalOpen = view.Gui;
                Expect(TryDeferCharacterCraftingRefresh(view.Gui), "Personal reopen keeps the deferred list");
                CharacterCraftingOpen.PersonalOpen = null;
                Show();
                Expect(view.Active && view.Tab == tab && group.Writes == masked,
                    "A completed or interrupted close and reopen performs zero crafting mask writes");
            }
            SelectCharacterNavigation(view, CraftingTab);
            Expect(group.alpha == .7f && !group.interactable && group.blocksRaycasts,
                "Crafting recovers the original non-default values after repeated reopens");

            SelectCharacterNavigation(view, tab);
            UpdatePathOfValheimanCharacterUiCore();
            view.Gui.ContainerOpen = true;
            Hide(true);
            Expect(view.CraftingMask == CraftingMaskState.Released && group.alpha == .7f && group.blocksRaycasts,
                "Closing a chest releases its mask after native Hide clears the container");
            Show();
            foreach (string destination in new[] { "container", "station", "foreign tab", "foreign hook", "disable", "dispose" })
            {
                SelectCharacterNavigation(view, tab);
                UpdatePathOfValheimanCharacterUiCore();
                Hide(true);
                // Another owner may change an individual property while the page is parked.
                group.alpha = .5f;
                if (destination == "dispose") ClearPathOfValheimanCharacterUi();
                else if (destination == "disable")
                {
                    if (tab == AppearanceTab) ShowAppearanceTab = false;
                    else _showCodex.Value = Toggle.Off;
                    UpdatePathOfValheimanCharacterUiCore();
                    _showCodex.Value = Toggle.On;
                    ShowAppearanceTab = true;
                }
                else
                {
                    view.Player.Station = destination == "station" ? new object() : null;
                    NativeRecipes = destination != "foreign tab";
                    CharacterCraftingSetup.AllowHooks = destination != "foreign hook";
                    PrepareRetainedCraftingMask(view.Gui, personalOpen: destination != "container");
                    Expect(!view.Active && view.CraftingMask == CraftingMaskState.Released,
                        "Hand the crafting panel back before native Show for " + destination);
                    view.Player.Station = null;
                    NativeRecipes = CharacterCraftingSetup.AllowHooks = true;
                }
                Expect(group.alpha == .5f && !group.interactable && group.blocksRaycasts,
                    "Release parked mask and preserve external changes on " + destination);
                if (destination != "dispose") Show();
            }
        }
    }

    private static void CheckChestPreviewWhileClosing()
    {
        foreach (bool wasInChest in new[] { true, false })
        {
            var view = Fresh();
            view.Gui.ContainerOpen = wasInChest;
            SelectCharacterNavigation(view, EncyclopediaTab);
            UpdatePathOfValheimanCharacterUiCore();
            var book = view.Encyclopedia;
            book._current = book._selected = "Torch";
            book._query = book._search.text = "tor";
            book._selectedGroup = "melee"; book._topRow = 2;
            book._history.Add(new()); book._historyIndex = 1;
            Hide(false);
            Expect(view.Closing && view.Root.gameObject.activeInHierarchy, "Real close starts the ordinary Codex outro");

            // The chest under the pointer immediately takes over the native inventory animator.
            // Its root stays on screen until the pointer moves. Native IsVisible() is false.
            HoverContainer = true;
            int lookups = LookupPolls, refreshes = BookRefreshes;
            for (int frame = 0; frame < 8; frame++)
            {
                Time.unscaledTime += .15f;
                UpdatePathOfValheimanCharacterUiCore();
                Expect(view.Gui.m_inventoryRoot.gameObject.activeInHierarchy && !view.Active && !view.Closing &&
                    !view.Root.gameObject.activeSelf && !view.Navigation.gameObject.activeSelf,
                    "Ongoing chest preview hides the outgoing Codex even while the native inventory root stays visible");
            }
            Expect(LookupPolls == lookups && BookRefreshes == refreshes, "Chest hover does not run Codex input or refresh");
            HoverContainer = false;
            Show();
            Expect(view.Active && view.Tab == EncyclopediaTab && view.Root.gameObject.activeSelf &&
                ReferenceEquals(view.Encyclopedia, book) && book._current == "Torch" && book._selected == "Torch" &&
                book._query == "tor" && book._selectedGroup == "melee" && book._topRow == 2 && book._historyIndex == 1 &&
                book._history.Count == 2, "A real reopen from chest preview restores the same Codex detail, filter and history");
        }
    }

    public static void Check()
    {
        _showCodex.Value = Toggle.On;
        CheckAppearanceSlotPanels();
        CheckChestPreviewWhileClosing();
        CheckCraftingMask();
        foreach (int tab in new[] { AppearanceTab, EncyclopediaTab })
        {
            var view = Fresh();
            SelectCharacterNavigation(view, tab);
            int Count() => tab == AppearanceTab ? LookRefreshes : BookRefreshes;
            Hide(true);
            CharacterCraftingOpen.PersonalOpen = view.Gui;
            view.Player.Station = new();
            Expect(!TryDeferCharacterCraftingRefresh(view.Gui), "Opening at a station updates crafting immediately");
            view.Player.Station = null;
            CraftTab = false;
            Expect(!TryDeferCharacterCraftingRefresh(view.Gui), "Upgrade rows keep their item instances current");
            CraftTab = true;
            NativeRecipes = false;
            Expect(!TryDeferCharacterCraftingRefresh(view.Gui), "Foreign crafting tabs retain their normal open");
            NativeRecipes = true;
            CharacterCraftingSetup.AllowHooks = false;
            Expect(!TryDeferCharacterCraftingRefresh(view.Gui), "An unknown open observer retains eager setup");
            CharacterCraftingSetup.AllowHooks = true;
            Expect(TryDeferCharacterCraftingRefresh(view.Gui), "A remembered personal page defers the native list");
            CharacterCraftingOpen.PersonalOpen = null;
            int before = Count();
            Show();
            int refreshes = CharacterCraftingSetup.Calls;
            FlushVisibleCraftingRefresh();
            Expect(CharacterCraftingSetup.Calls == refreshes, "A hidden crafting panel waits across frames");
            UpdatePathOfValheimanCharacterUiCore();
            Expect(Count() == before + 1, "A remembered page refreshes once throughout its opening frame");
            Time.unscaledTime += .49f;
            UpdatePathOfValheimanCharacterUiCore();
            Expect(Count() == before + 1, "A warm page respects the scheduled refresh deadline");
            Time.unscaledTime += .02f;
            UpdatePathOfValheimanCharacterUiCore();
            Expect(Count() == before + 2, "The ordinary page tick resumes after half a second");
            _uiLocalizationVersion++;
            UpdatePathOfValheimanCharacterUiCore();
            Expect(Count() == before + 3, "A language change refreshes an active page immediately");
            view.RefreshAt = 0f;
            UpdatePathOfValheimanCharacterUiCore();
            Expect(Count() == before + 4, "Explicit page invalidation still refreshes ahead of its deadline");
            Anvil = true;
            UpdatePathOfValheimanCharacterUiCore();
            FlushVisibleCraftingRefresh();
            Expect(!view.Active && HasPendingCharacterCraftingRefresh(view.Gui) && CharacterCraftingSetup.Calls == refreshes,
                "An exclusive PoV window retains deferred work while the remembered page yields its crafting mask");
            Anvil = false;
            UpdatePathOfValheimanCharacterUiCore();
            Expect(view.Active && view.Tab == tab && HasPendingCharacterCraftingRefresh(view.Gui),
                "Leaving the PoV window restores the page with its deferred crafting work intact");
            SelectCharacterNavigation(view, CraftingTab);
            FlushVisibleCraftingRefresh();
            Expect(CharacterCraftingSetup.Calls == refreshes + 1, "Entering crafting consumes the pending refresh exactly once");
            SelectCharacterNavigation(view, tab);
            Hide(false);
            CharacterCraftingOpen.PersonalOpen = view.Gui;
            Expect(TryDeferCharacterCraftingRefresh(view.Gui), "A rapid reopen can defer again");
            CharacterCraftingOpen.PersonalOpen = null;
            Show();
            ForgetCharacterCraftingRefresh(view.Gui);
            SelectCharacterNavigation(view, CraftingTab);
            Expect(CharacterCraftingSetup.Calls == refreshes + 1, "An intervening native panel update satisfies the request");
            SelectCharacterNavigation(view, tab);
            Hide(true);
            CharacterCraftingOpen.PersonalOpen = view.Gui;
            Expect(TryDeferCharacterCraftingRefresh(view.Gui), "Prepare a restore that becomes unavailable");
            CharacterCraftingOpen.PersonalOpen = null;
            view.Gui.Drag = new();
            Show();
            FlushVisibleCraftingRefresh();
            Expect(CharacterCraftingSetup.Calls == refreshes + 2, "Blocked page restoration falls back to fresh crafting on open");
            view.Gui.Drag = null;
        }
        _showCodex.Value = Toggle.Off;
        CheckButtonStyles();
        CheckAppearanceSize();
        CheckActionView();
        CheckActionPresses();
        CheckBrowsingSession();
        _pov = null; _povCloseEnchant = null; _povEnchantOpen = null;
        var standalone = Fresh();
        Expect(AvailableCharacterTabs(standalone.Player) == 5, "Appearance and Stats are available without PoV");
        standalone.Gui.m_crafting.sizeDelta = new Vector2(560f, 480f);
        UpdateCharacterNavigation(standalone, standalone.Gui.m_crafting);
        Expect(standalone.NavigationMask == 13 && !standalone.NavigationButtons[0].interactable &&
            !standalone.NavigationButtons[4].gameObject.activeInHierarchy, "Crafting, Appearance, Stats are direct tabs without PoV");
        Expect(standalone.NavigationButtons[1] == null && standalone.Pages[EncyclopediaTab] == null,
            "Off with VNEI creates neither the Codex navigation button nor its page");
        VneiInstalled = false;
        UpdatePathOfValheimanCharacterUiCore();
        Expect(standalone.NavigationButtons[1] == null, "Off also hides Codex without VNEI");
        _showCodex.Value = Toggle.On;
        UpdatePathOfValheimanCharacterUiCore();
        Expect(standalone.NavigationButtons[1] != null && standalone.Encyclopedia == null,
            "On without VNEI exposes Codex without constructing its index");
        SelectCharacterNavigation(standalone, EncyclopediaTab);
        Expect(standalone.Active && standalone.Encyclopedia != null && standalone.Gallery == null,
            "Opening the browser does not construct the appearance gallery");
        SelectCharacterNavigation(standalone, StatsTab);
        SelectCharacterNavigation(standalone, EncyclopediaTab);
        Expect(standalone.Encyclopedia.Layouts == 2, "First and repeat browser entry each lay out the page once");
        standalone.Encyclopedia.IsDetail = true;
        UpdateCharacterNavigation(standalone, standalone.Gui.m_crafting);
        Expect(!standalone.NavigationButtons[1].interactable, "The selected browser tab stays disabled on a detail page");
        SelectCharacterNavigation(standalone, EncyclopediaTab);
        UpdateCharacterNavigation(standalone, standalone.Gui.m_crafting);
        Expect(standalone.Active && standalone.Encyclopedia.IsDetail && !standalone.NavigationButtons[1].interactable,
            "A repeated request for the active tab preserves the open detail");
        _showCodex.Value = Toggle.Off;
        UpdatePathOfValheimanCharacterUiCore();
        Expect(!standalone.Active && !standalone.CharacterSelected && standalone.Encyclopedia == null &&
            standalone.NavigationButtons[1] == null && standalone.Pages[EncyclopediaTab] == null,
            "Switching off the open browser restores crafting and releases its page");
        VneiInstalled = true;
        _showCodex.Value = Toggle.On;
        UpdatePathOfValheimanCharacterUiCore();
        Expect(standalone.NavigationButtons[1] != null, "On offers Codex alongside VNEI");
        _showCodex.Value = Toggle.Off;
        UpdatePathOfValheimanCharacterUiCore();
        SetPathOfValheimanCharacter(standalone, true, StatsTab);
        Expect(standalone.Stats != null && standalone.Gallery == null, "Stats opens without building the appearance catalog");
        SetPathOfValheimanCharacter(standalone, true, AppearanceTab);
        SetPathOfValheimanCharacter(standalone, true, StatsTab);
        SetPathOfValheimanCharacter(standalone, true, AppearanceTab);
        Expect(standalone.Gallery.Layouts == 2, "First and repeat appearance entry each lay out the page once");
        standalone.Target = new object();
        standalone.Gallery.Selection = new object();
        Preview = true;
        ShowAppearanceTab = false;
        UpdatePathOfValheimanCharacterUiCore();
        Expect(!standalone.Active && !standalone.CharacterSelected && !Preview &&
            standalone.Target == null && standalone.Gallery.Selection == null && standalone.CraftingGroup.interactable,
            "Hiding an open Appearance tab cancels the preview, releases its target and returns to crafting");
        SetPathOfValheimanCharacter(standalone, true, StatsTab);
        Expect(standalone.Active && standalone.Tab == StatsTab, "Hiding Appearance keeps native Stats usable");
        standalone.CraftingGroup.alpha = 0;
        standalone.CraftingGroup.interactable = standalone.CraftingGroup.blocksRaycasts = false;
        ShowStatsTab = false;
        UpdatePathOfValheimanCharacterUiCore();
        Expect(_povCharacterView == null && !standalone.Navigation.gameObject.activeInHierarchy &&
            standalone.CraftingGroup.alpha == 1 && standalone.CraftingGroup.interactable && standalone.CraftingGroup.blocksRaycasts,
            "Disabling the last character tab restores crafting and removes the top navigation");
        UpdatePathOfValheimanCharacterUiCore();
        Expect(_povCharacterView == null, "Crafting alone does not recreate a redundant navigation bar");
        ShowAppearanceTab = true;
        UpdatePathOfValheimanCharacterUiCore();
        var appearanceOnly = _povCharacterView;
        UpdateCharacterNavigation(appearanceOnly, appearanceOnly.Gui.m_crafting);
        Expect(appearanceOnly.NavigationMask == 5 && appearanceOnly.Navigation.gameObject.activeInHierarchy,
            "Reenabling Appearance immediately restores only Crafting and Appearance");
        ShowStatsTab = true;
        ShowAppearanceTab = true; _pov = new(); _povCloseEnchant = () => {}; _povEnchantOpen = () => false;
        _pov.Fail = true;
        Expect(AvailableCharacterTabs(standalone.Player) == 5 && _povCloseEnchant == null, "PoV adapter failure leaves both native pages available");
        _pov.Fail = false; _povCloseEnchant = () => {}; _povEnchantOpen = () => false;
        var direct = Fresh();
        ShowStatsTab = false; ShowAppearanceTab = false;
        UpdatePathOfValheimanCharacterUiCore();
        UpdateCharacterNavigation(direct, direct.Gui.m_crafting);
        Expect(direct.NavigationMask == 17 && !CanUseCharacterTab(direct, PovStatsTab) &&
            direct.Navigation.gameObject.activeInHierarchy, "With PoV Skills available, hiding Stats and Appearance keeps Crafting and Skills");
        ShowStatsTab = true; ShowAppearanceTab = true;
        UpdatePathOfValheimanCharacterUiCore();
        direct.Gui.m_crafting.sizeDelta = new Vector2(560f, 480f);
        UpdateCharacterNavigation(direct, direct.Gui.m_crafting);
        Expect(direct.NavigationMask == 29 && direct.NavigationButtons[4].transform.anchoredPosition.x >
            direct.NavigationButtons[3].transform.anchoredPosition.x, "PoV Skills appears after Stats");
        SelectCharacterNavigation(direct, StatsTab);
        Expect(direct.Tab == StatsTab && direct.StatsChoices[1].gameObject.activeInHierarchy, "Stats exposes both sheets");
        SetPathOfValheimanCharacter(direct, true, PovStatsTab);
        SelectCharacterNavigation(direct, SkillsTab);
        Expect(direct.Tab == SkillsTab && !direct.StatsChoices[1].gameObject.activeInHierarchy, "Skills opens directly outside the stats submenu");
        SelectCharacterNavigation(direct, StatsTab);
        Expect(direct.Tab == PovStatsTab, "Direct Stats returns to last selected sheet");
        _povStatsFactory = null;
        UpdatePathOfValheimanCharacterUiCore();
        Expect(direct.Active && direct.Tab == StatsTab && !direct.StatsChoices[1].gameObject.activeInHierarchy,
            "A missing PoV sheet falls back to native Stats");
        _povStatsFactory = new();
        SelectCharacterNavigation(direct, CraftingTab);
        Expect(!direct.Active && !direct.CharacterSelected, "Crafting directly restores the underlying panel");
        for (int tab = 0; tab < 4; tab++)
        {
            var view = Fresh(); SetPathOfValheimanCharacter(view, true, tab);
            var native = view.Native[tab];
            // The omitted open-frame renderer masks Crafting before the user closes it.
            view.CraftingGroup.alpha = 0;
            view.CraftingGroup.interactable = view.CraftingGroup.blocksRaycasts = false;
            Preview = tab == AppearanceTab; view.Target = new object();
            if (view.Gallery != null) view.Gallery.Selection = new object();
            Hide(false);
            Expect(view.Active && view.Closing && !Preview, "Outro retains the rendered page with the preview suspended");
            int beforePose = view.Root.Writes, beforeBackground = view.Background.Writes, beforeRefresh = LookRefreshes;
            for (int frame = 1; frame <= 3; frame++)
            {
                InventoryGui.instance.m_crafting.anchoredPosition3D = new(7, -100 * frame, -2 * frame);
                view.CraftingBackground.anchoredPosition3D = new(-12 * frame, 3, frame);
                UpdatePathOfValheimanCharacterUiCore();
                Expect(view.Root.anchoredPosition3D == InventoryGui.instance.m_crafting.anchoredPosition3D &&
                    view.Background.anchoredPosition3D.z == frame,
                    "Visible Character outro follows each animated crafting pose");
                Expect(view.Active && view.Closing && view.Tab == tab && !view.Navigation.gameObject.activeInHierarchy &&
                    view.CraftingGroup.alpha == 0 && !view.CraftingGroup.blocksRaycasts && !Preview,
                    "Following outro cannot restore Crafting, controls or appearance preview");
            }
            Expect(view.Root.Writes == beforePose + 3 && view.Background.Writes == beforeBackground + 3 && LookRefreshes == beforeRefresh,
                "Closing follows geometry without refreshing Character content");
            InventoryGui.instance.m_inventoryRoot.gameObject.SetActive(false);
            UpdatePathOfValheimanCharacterUiCore();
            Expect(!view.Active && view.CharacterSelected && view.Tab == tab && !view.Root.gameObject.activeInHierarchy,
                "Hidden UI retains navigation without leaving the page visible");
            int refreshes = LookRefreshes;
            for (int frame = 0; frame < 20; frame++) UpdatePathOfValheimanCharacterUiCore();
            Expect(!view.Active && LookRefreshes == refreshes && (native == null || !native.Visible),
                "Closed idle frames do not reopen or refresh the remembered page");
            Show();
            Expect(view.Active && view.Tab == tab && view.Pages[tab].gameObject.activeInHierarchy && Preview == (tab == AppearanceTab),
                "Reopen returns to the same Character tab and resumes the draft only in Appearance");
            Expect(ReferenceEquals(native, view.Native[tab]), "Reopen reuses the existing native view");
            if (native != null) Expect(native.Visible && native.Closures > 0, "Native page is closed then shown again");
            OnInventoryGuiShow(true); UpdatePathOfValheimanCharacterUiCore();
            Expect(view.Active && view.Tab == tab, "Repeated Show while visible keeps the selection");

            SetPathOfValheimanCharacter(view, false, tab); Hide(true); Show();
            Expect(!view.Active && !view.CharacterSelected && view.Tab == tab, "Explicit Crafting selection persists too");
            SetPathOfValheimanCharacter(view, true, view.Tab);
            Expect(view.Active && view.Tab == tab, "Returning from Crafting remembers the Character subtab");
            Hide(false); Show();
            Expect(view.Active && !view.Closing && view.Tab == tab, "Rapid reopen during outro restores the same page");
            Anvil = true; Preview = tab == AppearanceTab;
            UpdatePathOfValheimanCharacterUiCore();
            Expect(!view.Active && view.CharacterSelected && view.Tab == tab && !Preview &&
                view.CraftingGroup.alpha == 1 && view.CraftingGroup.blocksRaycasts,
                "Anvil releases Character alpha/raycast ownership and preview but retains navigation");
            SetPathOfValheimanCharacter(view, true, tab);
            Expect(!view.Active, "Character callbacks cannot reopen over an active anvil");
            Anvil = false; UpdatePathOfValheimanCharacterUiCore();
            Expect(view.Active && view.Tab == tab, "Leaving anvil restores remembered Character page");
        }
        var current = Fresh(); SetPathOfValheimanCharacter(current, true, 2); Hide(true);
        InventoryGui.instance.Timer = 1; Show();
        Expect(!current.Active && current.CharacterSelected, "Restoration does not interrupt ongoing crafting");
        InventoryGui.instance.Timer = -1; InventoryGui.instance.Drag = new(); UpdatePathOfValheimanCharacterUiCore();
        Expect(!current.Active, "Restoration does not interrupt item dragging");
        InventoryGui.instance.Drag = null; UpdatePathOfValheimanCharacterUiCore();
        Expect(current.Active && current.Tab == 2, "Restoration resumes at a safe boundary");
        FailPathOfValheimanCharacterTab(current, 2, new Exception("fixture"));
        UpdatePathOfValheimanCharacterUiCore();
        Expect(!current.Active && !current.CharacterSelected && current.Failed[2], "Failed page is not reopened every frame");

        current = Fresh(); SetPathOfValheimanCharacter(current, true, 1);
        Player.m_localPlayer = new(); UpdatePathOfValheimanCharacterUiCore();
        Expect(!ReferenceEquals(current, _povCharacterView) && !_povCharacterView.CharacterSelected && _povCharacterView.Tab == 0,
            "Changing player discards remembered navigation");
        current = Fresh(); SetPathOfValheimanCharacter(current, true, 2);
        InventoryGui.instance = new(); UpdatePathOfValheimanCharacterUiCore();
        Expect(!ReferenceEquals(current, _povCharacterView) && !_povCharacterView.CharacterSelected,
            "Replacing GUI discards old selection and panel ownership");
        ClearPathOfValheimanCharacterUi();
        Expect(_povCharacterView == null && !Preview, "Disposal releases all state");
        Console.WriteLine($"Character navigation: {Checks} checks passed (managed UI boundaries, no rendered game).");
    }
    private static void CheckActionView()
    {
        PovCharacterView Start()
        {
            var view = Fresh();
            SetPathOfValheimanCharacter(view, true, AppearanceTab);
            view.Target = new object();
            view.Gallery.Selection = new object();
            Preview = true;
            ToggleAppearanceActionView(view);
            return view;
        }
        foreach (KeyCode binding in new[]{KeyCode.Mouse0, KeyCode.Return, KeyCode.KeypadEnter})
        {
            var view = Start();
            var gallery = view.Gallery;
            var target = view.Target;
            var selection = gallery.Selection;
            ZInput.Held = binding;
            UpdatePathOfValheimanCharacterUiCore();
            Expect(InventoryGui.Visible && view.ActionPhase == AppearanceActionPhase.AwaitingRelease &&
                Preview && view.Active, "Held action-view activation cannot immediately trigger gameplay");
            ZInput.Held = null;
            UpdatePathOfValheimanCharacterUiCore();
            Expect(InventoryGui.Visible && IsAppearanceActionView(view) && view.Active && !view.Closing &&
                view.Root.gameObject.activeInHierarchy && view.Gui.m_inventoryRoot.gameObject.activeInHierarchy && Preview,
                "Combat accepts input while the original Appearance and inventory panels remain visible");
            Expect(view.Target == target && view.Gallery.Selection == selection, "Entering visible action mode retained the selected equipment");
            ToggleAppearanceActionView(view);
            UpdatePathOfValheimanCharacterUiCore();
            Expect(view.Active && !view.Closing && view.Tab == AppearanceTab && !IsAppearanceActionView(view) &&
                view.Gallery == gallery && view.Target == target && gallery.Selection == selection && Preview,
                "Returning to editing retains the gallery, selected target and pending preview");
            ToggleAppearanceActionView(view);
            UpdatePathOfValheimanCharacterUiCore();
            Hide(true);
            Expect(!Preview && !IsAppearanceActionView(view), "An inventory close ends actions and suspends the outfit");
            Show();
            Expect(view.Active && view.Tab == AppearanceTab && !IsAppearanceActionView(view) && Preview &&
                view.Target == target && gallery.Selection == selection, "Reopening starts in edit mode and restores the same outfit");
        }
        var dragging = Start(); UpdatePathOfValheimanCharacterUiCore();
        dragging.Gui.Drag = new();
        UpdatePathOfValheimanCharacterUiCore();
        Expect(IsAppearanceActionView(dragging) && Preview, "An inventory drag can edit the visible inventory without discarding the outfit");
        dragging.Gui.Drag = null;
        SetPathOfValheimanCharacter(dragging, true, StatsTab);
        Expect(!IsAppearanceActionView(dragging) && !Preview && dragging.Active && dragging.Tab == StatsTab,
            "Switching directly from actions to Stats releases both pending looks and the controls");
        foreach (Action end in new Action[] { () => Modal = true, () => Application.isFocused = false, () => ZInput.Gamepad = true })
        {
            var view = Start(); UpdatePathOfValheimanCharacterUiCore();
            end(); UpdatePathOfValheimanCharacterUiCore();
            Expect(!IsAppearanceActionView(view) && view.Active && InventoryGui.Visible && Preview && view.Gallery.Selection != null,
                "A modal, lost focus or gamepad takeover stops actions without dismissing an open editor");
            Modal = ZInput.Gamepad = false; Application.isFocused = true;
        }
        ZInput.Gamepad = true;
        var pad = Start(); UpdatePathOfValheimanCharacterUiCore();
        Expect(!IsAppearanceActionView(pad) && pad.Active && Preview, "Gamepad navigation never starts combat from the editor");
        ZInput.Gamepad = false;
    }
    private static void CheckAppearanceSize()
    {
        var view = Fresh();
        var craft = view.Gui.m_crafting;
        var parent = new RectTransform { sizeDelta = new(1600, 1000) };
        view.Root.parent = craft.parent = parent;
        craft.sizeDelta = new(560, 600);
        CaptureAppearancePanelBaseline(view.Gui);
        view.Active = true; view.Tab = AppearanceTab;
        foreach (float foreignHeight in new[] { 600f, 684f, 380f, 930f })
        {
            craft.sizeDelta = new(560, foreignHeight);
            SyncCharacterPanelRect(view);
            Expect(view.Root.rect.height == 684f && craft.rect.height == foreignHeight,
                "Appearance uses the expanded height for VNEI-first, expanded craft, shorter and taller foreign tabs");
            var wood = view.CraftingBackground;
            foreach (var anchors in new[] { (0f, 1f), (0f, 0f), (.5f, .5f), (1f, 1f) })
            {
                wood.anchorMin = new(.15f, anchors.Item1); wood.anchorMax = new(.8f, anchors.Item2);
                wood.pivot = new(.4f, .25f);
                wood.offsetMin = new(-7f, -3f - wood.anchorMin.y * craft.rect.height);
                wood.offsetMax = new(4f, 5f + (1f - wood.anchorMax.y) * craft.rect.height);
                SyncPathOfValheimanCharacterBackground(view);
                var background = view.Background;
                Expect(background.anchorMin.y * view.Root.rect.height + background.offsetMin.y == -3f &&
                    (1f - background.anchorMax.y) * view.Root.rect.height - background.offsetMax.y == -5f &&
                    background.offsetMin.x == wood.offsetMin.x && background.offsetMax.x == wood.offsetMax.x,
                    "The wooden background keeps both edge margins with stretched or fixed anchors");
                int writes = background.Writes;
                SyncPathOfValheimanCharacterBackground(view);
                Expect(background.Writes == writes, "A stationary themed background needs no layout writes");
            }
        }
        view.Tab = StatsTab;
        SyncCharacterPanelRect(view);
        Expect(view.Root.rect.height == 930f, "Other Character pages still follow their source size");
        view.Tab = AppearanceTab;
        craft.anchorMax = new(craft.anchorMax.x, .5f);
        craft.sizeDelta = new(560, 100);
        CaptureAppearancePanelBaseline(view.Gui);
        craft.anchorMax = new(craft.anchorMax.x, 1f); craft.sizeDelta = new(560, -600);
        parent.sizeDelta = new(parent.sizeDelta.x, 1200f);
        SyncCharacterPanelRect(view);
        Expect(view.Root.rect.height == 784f && craft.rect.height == 600f,
            "The native anchor span follows canvas resize independently of the external tab's anchors");
        _appearancePanelBaseline = default;
        _craftingPanelRootSnapshot = new Snapshot { Rect = craft };
        _craftingPanelOriginalSizeDelta = new(560, -684);
        SyncCharacterPanelRect(view);
        Expect(view.Root.rect.height == 600f, "Late initialization on expanded Craft recovers the original snapshot without double extension");
        _craftingPanelRootSnapshot = null;

        craft.anchoredPosition3D = new(3, 6, 9);
        craft.localRotation = new(0, 0, .6f, .8f);
        craft.localScale = new(1.3f, 1.1f, 1);
        SyncCharacterPanelRect(view);
        UpdateCharacterNavigation(view, craft);
        int rootWrites = view.Root.Writes, navWrites = view.Navigation.Writes, activeWrites = view.Navigation.gameObject.ActiveWrites;
        for (int frame = 0; frame < 120; frame++)
        {
            SyncCharacterPanelRect(view);
            UpdateCharacterNavigation(view, craft);
        }
        Expect(view.Root.Writes == rootWrites && view.Navigation.Writes == navWrites &&
            view.Navigation.gameObject.ActiveWrites == activeWrites, "Stationary panel and tab strip issue no transform or visibility writes");
        view.Root.localRotation = Quaternion.identity;
        view.Navigation.localScale = Vector3.one;
        SyncCharacterPanelRect(view);
        UpdateCharacterNavigation(view, craft);
        Expect(view.Root.anchoredPosition3D == craft.anchoredPosition3D && view.Root.localRotation == craft.localRotation &&
            view.Root.Writes == rootWrites + 2 && view.Navigation.localScale == craft.localScale && view.Navigation.Writes == navWrites + 2,
            "An external target edit is repaired on the next frame with one write per changed property");

        view.CraftingBackground.parent = null;
        var fallback = view.Background;
        fallback.anchoredPosition3D = new(-8, 6, 7);
        fallback.localRotation = craft.localRotation;
        fallback.localScale = craft.localScale;
        SyncPathOfValheimanCharacterBackground(view);
        Expect(fallback.anchorMin == Vector2.zero && fallback.anchorMax == Vector2.one &&
            fallback.offsetMin == Vector2.zero && fallback.offsetMax == Vector2.zero &&
            fallback.anchoredPosition3D.z == 7 && fallback.localRotation == Quaternion.identity && fallback.localScale == Vector3.one,
            "A missing theme background stretches to both edges, retaining its Z position");
        int fallbackWrites = fallback.Writes;
        SyncPathOfValheimanCharacterBackground(view);
        Expect(fallback.Writes == fallbackWrites, "The fallback background also stays idle");
    }

    private static void CheckActionPresses()
    {
        var view = Fresh();
        SetPathOfValheimanCharacter(view, true, AppearanceTab);
        ZInput.Buttons.UnionWith(new[] { "Attack", "Jump" });
        ToggleAppearanceActionView(view);
        SetAppearanceActionControls(view.Player, default, false, false, false, false, false, false, true, false, false, false, false);
        Expect(!view.Player.Controls.Item7, "An activation key bound to jump cannot jump during the mode transition");
        UpdateAppearanceActionView();
        var attack = AppearanceCombatButtons.Attack;
        var block = AppearanceCombatButtons.Block;
        var secondary = AppearanceCombatButtons.SecondaryAttack;
        var dodge = AppearanceCombatButtons.Dodge;
        var jump = AppearanceCombatButtons.Jump;
        void Sample(bool world, params string[] bindings)
        {
            ZInput.Buttons.Clear(); ZInput.Buttons.UnionWith(bindings);
            WorldPointer = world;
            UpdateAppearanceActionView();
        }
        void Controls(AppearanceCombatButtons expectedPress, AppearanceCombatButtons expectedHold, string message, bool nativeJump = false)
        {
            int calls = view.Player.ControlCalls;
            SetAppearanceActionControls(view.Player, default, false, false, false, false, false, false,
                nativeJump, false, false, false, false);
            Expect(view.Player.ControlCalls == calls + 1 && view.Player.Controls ==
                (expectedPress.HasFlag(attack), expectedHold.HasFlag(attack), expectedPress.HasFlag(secondary),
                expectedHold.HasFlag(secondary), expectedPress.HasFlag(block), expectedHold.HasFlag(block),
                expectedPress.HasFlag(jump), expectedPress.HasFlag(dodge)), message);
        }
        Sample(true, "Attack", "Jump");
        Controls(0, 0, "Buttons held through mode entry cannot attack or jump until released");
        Sample(true);
        Sample(false, "Attack"); Sample(true, "Attack");
        Controls(0, 0, "A press started on a panel never becomes a world attack during the drag");
        Sample(true, "Attack", "Block");
        Controls(block, block, "A separately pressed world block works while an older primary belongs to UI");
        Sample(false, "Attack", "Block", "Jump");
        Controls(jump, block, "Keyboard jump over a panel can roll with block that started over the world");
        Controls(0, block, "Additional physics ticks cannot repeat the keyboard jump");
        Sample(true, "Block"); Sample(true, "Block", "Jump");
        Controls(jump, block, "A fresh jump and held block reach native controls together for a roll");
        Sample(true); Sample(true, "Attack"); Controls(attack, attack, "A fresh world press attacks once");
        Controls(0, attack, "Additional fixed ticks only receive the held attack");
        Sample(true); Sample(true, "SecondaryAttack", "AltDodge"); Sample(true);
        Controls(secondary | dodge, 0, "A short secondary attack or dodge between physics ticks is delivered once");
        Controls(0, 0, "Queued taps cannot repeat on a later fixed step");
        Sample(false, "Jump", "Attack", "SecondaryAttack", "Block", "AltDodge"); Sample(false);
        Controls(jump, 0, "Only keyboard jump starts over inventory when pressed together with combat bindings");
        ZInput.instance.JumpBinding.Path = "<Keyboard>/j";
        Sample(false, "Jump"); Sample(false);
        Controls(jump, 0, "A rebound keyboard jump key works over the inventory");
        foreach (string path in new[] { "<Mouse>/middleButton", null })
        {
            ZInput.instance.JumpBinding.Path = path;
            Sample(false, "Jump"); Sample(true, "Jump");
            Controls(0, 0, "Mouse-bound and unidentified jumps started on UI never arm by crossing into the world", nativeJump: true);
            Sample(false); Sample(true, "Jump"); Sample(false);
            Controls(jump, 0, "Mouse-bound and unidentified jumps still work when the press starts over the world");
        }
        ZInput.instance.JumpBinding.Path = "<Keyboard>/space";
        FreshActionCamera = false;
        Sample(false, "Jump");
        FreshActionCamera = true;
        Sample(false, "Jump"); Controls(0, 0, "A key pressed during a stale camera or recent item drag cannot replay");
        Sample(false);
        Sample(false, "Jump");
        Modal = true;
        Controls(0, 0, "A text or modal input blocker acquired before physics cancels the queued and native jump", nativeJump: true);
        Modal = false;
        Sample(false, "Jump"); Controls(0, 0, "Closing the input blocker cannot replay the held jump");
        Sample(false); Sample(false, "Jump");
        view.Gui.Drag = new();
        Controls(0, 0, "Dragging an item before the physics tick suppresses the queued and native jump", nativeJump: true);
        view.Gui.Drag = null;
        Sample(false, "Jump"); Controls(0, 0, "Releasing the item cannot replay the held jump");
        Sample(false);
        Sample(true, "Attack"); view.Gui.Drag = new();
        Controls(0, 0, "A drag started after input sampling cancels the queued attack before the next fixed tick");
        view.Gui.Drag = null;
        Sample(true, "Attack"); Controls(0, 0, "Dropping the stack cannot arm a still-held button");
        Sample(true); PlayerController.HasInputDelay = true; Sample(true, "Block");
        Controls(0, 0, "The native input delay also blocks sampling");
        PlayerController.HasInputDelay = false;
        Sample(true); Sample(true, "Block"); ToggleAppearanceActionView(view);
        Controls(0, 0, "The next native control call stays out of combat mode after a mode switch");
        Controls(jump, 0, "Editing mode still passes ordinary native jumps through", nativeJump: true);
        Modal = true;
        Controls(0, 0, "A focused input or modal in editing mode cannot turn a native Space into a jump", nativeJump: true);
        Modal = false;
        SetPathOfValheimanCharacter(view, true, StatsTab);
        Controls(jump, 0, "The Appearance jump guard does not consume native jump on another tab", nativeJump: true);
        ZInput.Buttons.Clear();
    }
}
public static class Application { public static bool isFocused = true; }
public static class GameCamera { public static bool InFreeFly() => false; }
public static class Menu { public static bool Visible; public static bool IsVisible() => Visible; }
public enum KeyCode { Mouse0, Return, KeypadEnter, JoyA, Escape }
public class ZInput
{
    public static ZInput instance = new();
    public class ButtonDef
    {
        public string Path = "<Keyboard>/space";
        public string GetActionPath() => Path;
    }
    public readonly ButtonDef JumpBinding = new();
    public ButtonDef GetButtonDef(string binding) => binding == "Jump" ? JumpBinding : null;
    public static KeyCode? Held;
    public static bool Escape;
    public static bool Gamepad;
    public static readonly HashSet<string> Buttons = new();
    public static bool IsGamepadActive() => Gamepad;
    public static bool GetKey(KeyCode key) => Held == key;
    public static bool GetKeyDown(KeyCode key) => key == KeyCode.Escape && Escape;
    public static bool GetButton(string binding) => Buttons.Contains(binding) || binding == "JoyButtonA" && Held == KeyCode.JoyA;
}
public static class PlayerController { public static bool HasInputDelay; }
public static class Hud { public static bool IsPieceSelectionVisible() => false; }
public static class PlayerCustomizaton { public static bool IsBarberGuiVisible() => false; }
public static class MessageHud { public enum MessageType { TopLeft } }
public class Player
{
    public static Player m_localPlayer;
    public int ControlCalls;
    public (bool, bool, bool, bool, bool, bool, bool, bool) Controls;
    public void SetControls(Vector3 move, bool attack, bool attackHold, bool secondary, bool secondaryHold, bool block,
        bool blockHold, bool jump, bool crouch, bool run, bool autoRun, bool dodge)
    {
        ControlCalls++;
        Controls = (attack, attackHold, secondary, secondaryHold, block, blockHold, jump, dodge);
    }
    public object GetDoodadController() => null;
    public object Station;
    public object GetCurrentCraftingStation() => Station;
    public bool IsTeleporting() => false;
    public bool InIntro() => false;
    public bool InCutscene() => false;
    public bool IsAttached() => false;
    public void Message(MessageHud.MessageType kind, string message) { }
}
public class InventoryGui
{
    public static InventoryGui instance;
    public static bool Visible;
    public static bool IsVisible() => Visible;
    public bool Closing;
    public bool ContainerOpen;
    public bool IsContainerOpen() => ContainerOpen;
    public float Timer = -1;
    public object Drag;
    public RectTransform m_inventoryRoot = new(), m_crafting = new(), m_info = new();
}
public class GameObject
{
    public bool activeInHierarchy = true;
    public bool activeSelf => activeInHierarchy;
    public int ActiveWrites;
    public void SetActive(bool value) { ActiveWrites++; activeInHierarchy = value; }
}
public class RectTransform
{
    public GameObject gameObject = new();
    public RectTransform parent;
    public int Writes;
    private Vector2 size, min, max, origin;
    private Vector3 anchored, world, scale = Vector3.one;
    private Quaternion rotation = Quaternion.identity;
    public Vector2 sizeDelta { get => size; set { Writes++; size = value; } }
    public Vector2 anchorMin { get => min; set { Writes++; min = value; } }
    public Vector2 anchorMax { get => max; set { Writes++; max = value; } }
    public Vector2 pivot { get => origin; set { Writes++; origin = value; } }
    public Vector3 anchoredPosition3D { get => anchored; set { Writes++; anchored = value; } }
    public Vector2 anchoredPosition { get => new(anchored.x, anchored.y); set => anchoredPosition3D = new(value.x, value.y, anchored.z); }
    public Vector2 offsetMin
    {
        get => new(anchored.x - size.x * pivot.x, anchored.y - size.y * pivot.y);
        set
        {
            Vector2 delta = value - offsetMin;
            sizeDelta -= delta;
            anchoredPosition += new Vector2(delta.x * (1f - pivot.x), delta.y * (1f - pivot.y));
        }
    }
    public Vector2 offsetMax
    {
        get => new(anchored.x + size.x * (1f - pivot.x), anchored.y + size.y * (1f - pivot.y));
        set
        {
            Vector2 delta = value - offsetMax;
            sizeDelta += delta;
            anchoredPosition += new Vector2(delta.x * pivot.x, delta.y * pivot.y);
        }
    }
    public Vector3 position { get => world; set { Writes++; world = value; } }
    public Vector3 localScale { get => scale; set { Writes++; scale = value; } }
    public Quaternion localRotation { get => rotation; set { Writes++; rotation = value; } }
    public Vector3 TransformPoint(Vector3 point) => point;
    public Rect rect => new Rect { size = new(sizeDelta.x, sizeDelta.y + (parent?.rect.height ?? 0) * (anchorMax.y - anchorMin.y)) };
}
public class Rect { public Vector2 size; public float height => size.y; public float width => size.x; public float xMin, yMin, yMax; }
public readonly record struct Color(float r, float g, float b, float a = 1f)
{
    public static Color white => new(1f, 1f, 1f);
    public static Color operator *(Color a, Color b) => new(a.r*b.r, a.g*b.g, a.b*b.b, a.a*b.a);
    public static Color operator *(Color a, float scale) => new(a.r*scale, a.g*scale, a.b*scale, a.a*scale);
}
public class TMP_Text { public object font; public Color color; public string text; }
public class Sprite { }
public struct ColorBlock
{
    public Color normalColor, highlightedColor, pressedColor, selectedColor, disabledColor;
    public float colorMultiplier, fadeDuration;
}
public struct SpriteState { public Sprite highlightedSprite, pressedSprite, selectedSprite, disabledSprite; }
public class Image
{
    public Color color = Color.white, tint = Color.white;
    public Sprite sprite;
    private Sprite _override;
    public Sprite overrideSprite { get => _override ?? sprite; set => _override = value; }
    public void CrossFadeColor(Color target, float duration, bool ignoreTimeScale, bool useAlpha) => tint = target;
}
public class Selectable
{
    public enum Transition { None, ColorTint, SpriteSwap, Animation }
    protected enum SelectionState { Normal, Highlighted, Pressed, Selected, Disabled }
    public Transition transition;
    public ColorBlock colors;
    public SpriteState spriteState;
    private bool _hover;
    protected SelectionState currentSelectionState => !interactable ? SelectionState.Disabled : _hover ? SelectionState.Highlighted : SelectionState.Normal;
    public void Hover(bool hover) { _hover = hover; DoStateTransition(currentSelectionState, false); }
    protected virtual void DoStateTransition(SelectionState state, bool instant)
    {
        if (transition == Transition.ColorTint)
        {
            var target = state switch { SelectionState.Highlighted => colors.highlightedColor, SelectionState.Disabled => colors.disabledColor,
                SelectionState.Pressed => colors.pressedColor, SelectionState.Selected => colors.selectedColor, _ => colors.normalColor };
            image.CrossFadeColor(target * colors.colorMultiplier, 0f, true, true);
        }
        if (transition == Transition.SpriteSwap)
            image.overrideSprite = state switch { SelectionState.Highlighted => spriteState.highlightedSprite, SelectionState.Disabled => spriteState.disabledSprite,
                SelectionState.Pressed => spriteState.pressedSprite, SelectionState.Selected => spriteState.selectedSprite, _ => null };
    }
    private bool _enabled = true;
    public bool interactable { get => _enabled; set { _enabled = value; DoStateTransition(currentSelectionState, false); } }
    public Image image = new();
    public RectTransform transform = new();
    public GameObject gameObject => transform.gameObject;
    public T GetComponentInChildren<T>(bool all) where T : new() => new T();
}
public class Button : Selectable { }
public class CanvasGroup
{
    public int Writes;
    private float opacity = 1;
    private bool input = true, raycasts = true;
    public float alpha { get => opacity; set { Writes++; opacity = value; } }
    public bool interactable { get => input; set { Writes++; input = value; } }
    public bool blocksRaycasts { get => raycasts; set { Writes++; raycasts = value; } }
}
public class Panel
{
    public bool Visible; public int Closures;
    public Action Closed;
    public Panel() { Closed = () => Closures++; }
    public void Show(bool value) => Visible = value;
    public void Tick(Player player) { }
    public void Fit(object pos, object size) { }
    public void Dispose() { }
}
public class Factory { public Panel Create(InventoryGui gui, RectTransform root, object font) => new(); }
public record struct Vector2
{
    public float x, y;
    public Vector2(float x, float y) { this.x = x; this.y = y; }
    public static Vector2 zero => new(0, 0);
    public static Vector2 one => new(1, 1);
    public static Vector2 up => new(0, 1);
    public static Vector2 operator *(Vector2 a, float b) => new(a.x * b, a.y * b);
    public static Vector2 operator -(Vector2 a, Vector2 b) => new(a.x - b.x, a.y - b.y);
    public static Vector2 operator +(Vector2 a, Vector2 b) => new(a.x + b.x, a.y + b.y);
}
public record struct Vector3(float x, float y, float z) { public static Vector3 one => new(1f, 1f, 1f); }
public static class Mathf { public static float Clamp(float x, float min, float max) => Math.Clamp(x, min, max); }
public record struct Quaternion(float x, float y, float z, float w) { public static Quaternion identity => new(0, 0, 0, 1); }
namespace UnityEngine { public static class Object { public static void Destroy(object value) { } } }
""";
}
