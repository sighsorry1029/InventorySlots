using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

internal static class ScrollGraphicTests
{
    internal static void Run()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "CraftingScrollbar.cs"))) root = root.Parent;
        var names = new HashSet<string> { "ShouldControlVanillaCraftingScrollGraphic", "HasCraftingScrollParent", "CanControlCraftingScrollbar", "SetVanillaScrollbarGraphicsVisible",
            "SetVanillaScrollbarControlsVisible", "HasSuppressedCraftingScrollbars", "ClearSuppressedCraftingScrollbars",
            "SetCraftingVanillaRecipeScrollbarsVisible", "EnsureCraftingVanillaRecipeScrollbarsHidden",
            "FindCraftingVanillaPanelBackgroundImages", "ShouldHideCraftingPanelBackgroundImage", "IsCraftingBackgroundLikeImage",
            "SetCraftingVanillaPanelBackgroundsVisible" };
        string method = string.Join("\n", new[] { "CraftingScrollbar.cs", "CraftingVanillaBridge.cs" }.SelectMany(file =>
            CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(root!.FullName, file))).GetRoot().DescendantNodes()
                .OfType<MethodDeclarationSyntax>().Where(m => names.Contains(m.Identifier.ValueText)).Select(m => m.ToFullString())));
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Select(path => MetadataReference.CreateFromFile(path));
        var compilation = CSharpCompilation.Create("ScrollGraphicRegression",
            new[] { CSharpSyntaxTree.ParseText(Host.Replace("/* PRODUCTION */", method)) }, references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
        using var stream = new MemoryStream();
        var result = compilation.Emit(stream);
        if (!result.Success) throw new Exception(string.Join("\n", result.Diagnostics));
        try { Assembly.Load(stream.ToArray()).GetType("ScrollHost")!.GetMethod("Run")!.Invoke(null, null); }
        catch (TargetInvocationException error) { throw error.InnerException!; }
    }

    private const string Host = """
using System;
using System.Collections.Generic;
using System.Linq;
public static class ScrollHost
{
    /* PRODUCTION */
    static bool _craftingVanillaRecipeScrollbarsHidden;
    static bool _craftingVanillaPanelBackgroundsHidden;
    static readonly Dictionary<Image, bool> CraftingVanillaPanelBackgroundStates = new();
    static readonly State CraftingScrollbar = new();
    sealed class State
    {
        public InventoryGui? SuppressionOwner;
        public Transform? SuppressionRoot;
        public Scrollbar? RecipeScrollbarComponent;
        public readonly List<Scrollbar> SuppressedControls = new();
        public readonly List<Graphic> SuppressedGraphics = new();
    }
    static bool IsUnityNull(Component c) => c.Destroyed;
    static int checks, foreignQueries, knownRootQueries;
    static bool IsOwnedCraftingUiTransform(Transform t) => t.Owned;
    static bool HasForeignCraftingUiAncestor(InventoryGui gui, Transform t) { foreignQueries++; return t.Foreign; }
    static bool IsKnownVanillaCraftingTransform(InventoryGui gui, Transform t) { knownRootQueries++; return t.KnownNative; }
    static void Check(bool ok, string name) { if (!ok) throw new Exception(name); checks++; }
    public static void Run()
    {
        var gui = new InventoryGui();
        var rows = new Transform("ListRoot", gui.m_crafting);
        var scrollParents = new Dictionary<Transform, bool>();
        for (int i=0; i<1801; i++)
            Check(!ShouldControlVanillaCraftingScrollGraphic(gui, new Transform("icon", new Transform("row", rows)), false, scrollParents), "recipe icons are not scrollbar graphics");
        Check(rows.NameReads == 1, "shared parents of 1801 recipe rows have their name tested once per pass");
        var nested = new Transform("icon", new Transform("RowScrollDecoration", rows));
        Check(ShouldControlVanillaCraftingScrollGraphic(gui, nested, false, scrollParents), "named branch inside an otherwise ordinary recipe tree is still discovered");
        Check(knownRootQueries == 0, "ordinary rows and unowned named scrolls avoid the native-row exception scan");
        var native = new Transform("Handle", gui.m_recipeListScroll!.transform);
        var named = new Transform("Handle", new Transform("ScRoLlArEa", gui.m_crafting));
        foreach (var t in new[] { native, named })
        {
            Check(ShouldControlVanillaCraftingScrollGraphic(gui, t), "native reference and legacy named scroll graphics remain controlled");
            t.Foreign = true;
            Check(ShouldControlVanillaCraftingScrollGraphic(gui, t) == (t == native), "native reference takes precedence over a foreign decoration, other foreign graphics stay protected");
            t.Foreign = false; t.Owned = true;
            Check(!ShouldControlVanillaCraftingScrollGraphic(gui, t), "owned redesigned scroll graphic remains protected");
        }
        Check(!ShouldControlVanillaCraftingScrollGraphic(gui, new Transform("scroll", null)), "outside crafting is never controlled");
        gui.m_recipeListScroll = null;
        named.Owned = false;
        Check(ShouldControlVanillaCraftingScrollGraphic(gui, named), "name fallback remains available without native scrollbar");
        gui.m_crafting = null;
        Check(!ShouldControlVanillaCraftingScrollGraphic(gui, named), "destroyed crafting root is harmless");
        CheckRestoration();
        CheckHierarchyChangeDuringHide();
        CheckBackgrounds();
        Console.WriteLine($"Crafting scroll graphic routing: {checks} checks passed (production method, managed hierarchy; no Unity rendering).");
    }

    static void CheckRestoration()
    {
        var gui = new InventoryGui();
        var root = gui.m_crafting!;
        var bar = gui.m_recipeListScroll!;
        var handle = new Graphic(new("handle", bar.transform));
        var inactive = new Scrollbar(new("scroll", root));
        inactive.gameObject.SetActive(false);
        var disabled = new Graphic(inactive.transform) { enabled = false };
        var moved = new Scrollbar(new("scroll", root));
        var foreign = new Graphic(new("scroll", root));
        var decorated = new Graphic(new("scroll", root) { Foreign = true, KnownNative = true });
        var destroyed = new Graphic(new("scroll", root));
        EnsureCraftingVanillaRecipeScrollbarsHidden(gui);
        EnsureCraftingVanillaRecipeScrollbarsHidden(gui);
        Check(root.Scans == 2 && !bar.gameObject.activeSelf && !handle.enabled, "one capture suppresses native controls and graphics");
        Check(!handle.raycastTarget, "suppression keeps native raycasts disabled");
        var late = new Graphic(new("scroll", root)) { enabled = false };
        moved.transform.parent = null;
        foreign.transform.Foreign = true;
        destroyed.Destroyed = true;
        ClearSuppressedCraftingScrollbars(new InventoryGui());
        Check(_craftingVanillaRecipeScrollbarsHidden, "destruction of another GUI preserves this capture");
        int rootQueries = knownRootQueries;
        SetCraftingVanillaRecipeScrollbarsVisible(gui, true, true);
        Check(root.Scans == 2 && bar.gameObject.activeSelf && handle.enabled, "closed restore avoids panel-wide discovery");
        Check(knownRootQueries - rootQueries == 2 && decorated.enabled, "only foreign candidates recheck native roots, preserving decorated vanilla controls");
        Check(!inactive.gameObject.activeSelf && !disabled.enabled && !late.enabled, "closed restore enables only items changed by this hide");
        Check(!foreign.enabled && !moved.gameObject.activeSelf && !destroyed.enabled, "moved, foreign and destroyed targets are skipped");
        Check(!handle.raycastTarget && CraftingScrollbar.SuppressionOwner == null && CraftingScrollbar.SuppressedGraphics.Count == 0,
            "restore preserves native raycast policy and releases references");
        EnsureCraftingVanillaRecipeScrollbarsHidden(gui);
        SetCraftingVanillaRecipeScrollbarsVisible(gui, true);
        Check(root.Scans == 6 && late.enabled && disabled.enabled && inactive.gameObject.activeSelf, "active handoff rediscovers all native targets");
        EnsureCraftingVanillaRecipeScrollbarsHidden(gui);
        gui.m_crafting = new("replacement", null);
        var replacement = new Graphic(new("scroll", gui.m_crafting)) { enabled = false };
        SetCraftingVanillaRecipeScrollbarsVisible(gui, true, true);
        Check(gui.m_crafting.Scans == 2 && replacement.enabled && !handle.enabled, "root replacement rediscovers the new tree");
        EnsureCraftingVanillaRecipeScrollbarsHidden(gui);
        ClearSuppressedCraftingScrollbars(gui);
        Check(!_craftingVanillaRecipeScrollbarsHidden && CraftingScrollbar.SuppressedControls.Count == 0 && CraftingScrollbar.SuppressedGraphics.Count == 0,
            "owner destruction releases capture");
    }

    static void CheckHierarchyChangeDuringHide()
    {
        var gui = new InventoryGui();
        var parent = new Transform("extension", gui.m_crafting);
        var first = new Graphic(new("before", parent));
        var trigger = new Graphic(new("knownScroll", gui.m_crafting));
        var last = new Graphic(new("after", parent));
        trigger.OnEnabledChanged = () => parent.name = "extensionScroll";
        SetCraftingVanillaRecipeScrollbarsVisible(gui, false);
        Check(first.enabled && !trigger.enabled && !last.enabled, "renaming a parent in a Graphic callback invalidates the name lookup before the next graphic");
        ClearSuppressedCraftingScrollbars(gui);
    }

    static void CheckBackgrounds()
    {
        var gui = new InventoryGui();
        var root = gui.m_crafting!;
        var panel = new Transform("RecipeList", root);
        var box = new Transform("viewport", panel);
        var rows = gui.m_recipeListRoot = new Transform("rows", box);
        var level = gui.m_minStationLevelText = new Graphic(new("level", box));
        var direct = gui.m_minStationLevelIcon = new Image(new("levelIcon", root));
        var panelImage = new Image(panel);
        var ancestor = new Image(box);
        var fieldChild = new Image(new("icon", rows));
        var levelChild = new Image(new("plain", level.transform));
        var frame = new Image(new("FRAME", panel)) { enabled = false };
        var typoPanel = new Image(new("Decription", root));
        var border = new Image(new("border", typoPanel.transform));
        var other = new Image(new("icon", box));
        var directChild = new Image(new("plain", direct.transform));
        var handle = new Image(new("bkg", gui.m_recipeListScroll!.transform));
        var owned = new Image(new("frame", rows) { Owned = true });
        var external = new Image(new("decoration", root));
        var targets = new[] {panelImage, ancestor, fieldChild, levelChild, frame, typoPanel, border};
        Check(FindCraftingVanillaPanelBackgroundImages(gui).ToHashSet().SetEquals(targets),
            "overlapping named and field branches select only native backgrounds and deep field descendants");
        Check(panel.Scans == 1 && typoPanel.transform.Scans == 1 && box.Scans == 0 && root.Scans == 0,
            "overlapping anchor searches traverse each panel subtree once");
        SetCraftingVanillaPanelBackgroundsVisible(gui, false);
        Check(targets.All(i => !i.enabled) && new[] {other,directChild,handle,owned,external,direct}.All(i => i.enabled),
            "background suppression leaves ordinary siblings, direct-field children and owned UI visible");
        SetCraftingVanillaPanelBackgroundsVisible(gui, true);
        Check(!frame.enabled && targets.Where(i => i != frame).All(i => i.enabled), "original background visibility is restored");
        root.parent = new Transform("screen", null);
        gui.m_recipeListRoot = new Transform("moved field", root.parent);
        var remoteBranchFrame = new Image(new("frame", new Transform("extension", root)));
        var rescanned = FindCraftingVanillaPanelBackgroundImages(gui).ToList();
        Check(rescanned.Contains(remoteBranchFrame) && !rescanned.Contains(fieldChild) && rescanned.Count == rescanned.Distinct().Count(),
            "field moved outside crafting retains shared-ancestor background matching without yielding duplicate images");
    }
}
public class Transform
{
    public Transform(string name, Transform? parent) { Name = name; this.parent = parent; parent?.children.Add(this); }
    private readonly List<Transform> children = new();
    private string Name;
    public string name { get { NameReads++; return Name; } set { Name = value; } }
    public int NameReads;
    public Transform? parent;
    public bool Owned, Foreign, KnownNative;
    public int Scans;
    public static readonly List<Component> Components = new();
    public Transform? Find(string name) => children.FirstOrDefault(t => t.parent == this && t.name == name);
    public T[] GetComponents<T>() where T : Component => Components.OfType<T>().Where(c => !c.Destroyed && c.transform == this).ToArray();
    public T? GetComponent<T>() where T : Component => GetComponents<T>().FirstOrDefault();
    public T[] GetComponentsInChildren<T>(bool includeInactive) where T : Component
    { Scans++; return Components.OfType<T>().Where(c => !c.Destroyed && c.transform.IsChildOf(this)).ToArray(); }
    public bool IsChildOf(Transform root) { for (Transform? t=this; t!=null; t=t.parent) if(t==root)return true; return false; }
}
public class Component
{
    public Transform transform;
    public bool Destroyed;
    public Component(Transform t) { transform = t; Transform.Components.Add(this); }
}
public class GameObject { public bool activeSelf = true; public void SetActive(bool value) => activeSelf = value; }
public class Scrollbar(Transform t) : Component(t) { public GameObject gameObject = new(); }
public class Graphic(Transform t) : Component(t)
{
    private bool active = true;
    public bool enabled { get => active; set { if (active == value) return; active = value; OnEnabledChanged?.Invoke(); } }
    public Action? OnEnabledChanged;
    public bool raycastTarget = true;
}
public class Image(Transform t) : Graphic(t) {}
public class InventoryGui
{
    public Transform? m_crafting = new("crafting", null);
    public Scrollbar? m_recipeListScroll;
    public Transform? m_recipeListRoot;
    public Image? m_minStationLevelIcon;
    public Graphic? m_minStationLevelText;
    public InventoryGui() { m_recipeListScroll = new(new("bar", m_crafting)); }
}
""";
}
