using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

internal static class ContainerPreviewFocusTests
{
    public static void Run()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "ContainerPreview.cs"))) root = root.Parent;
        if (root == null) throw new DirectoryNotFoundException("InventorySlots checkout");
        var source = CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(root.FullName, "ContainerPreview.cs")));
        var members = source.GetRoot().DescendantNodes().OfType<ClassDeclarationSyntax>()
            .Single(c => c.Identifier.ValueText == "InventorySlotsPlugin").Members;
        var production = string.Join("\n", members.Where(member => member switch
        {
            MethodDeclarationSyntax method => method.Identifier.ValueText is
                "CaptureAndHideContainerPreviewUi" or "CaptureAndHideContainerPreviewObject" or
                "SuppressContainerPreviewPlayerFocus" or "RestoreContainerPreviewPlayerFocus" or
                "RestoreContainerPreviewUi" or "BeforeRealInventoryGuiShown",
            FieldDeclarationSyntax field => field.Declaration.Variables.Any(v =>
                v.Identifier.ValueText is "ContainerPreviewHiddenObjects" or "_containerPreviewUiCaptured" or
                    "_containerPreviewPlayerGroup" or "_containerPreviewPlayerFocus"),
            _ => false
        }));
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Select(path => MetadataReference.CreateFromFile(path));
        var compilation = CSharpCompilation.Create("PreviewFocusRegression",
            [CSharpSyntaxTree.ParseText(Host.Replace("/* production */", production))], references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
        using var stream = new MemoryStream();
        var result = compilation.Emit(stream);
        if (!result.Success) throw new Exception(string.Join("\n", result.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)));
        try { Assembly.Load(stream.ToArray()).GetType("PreviewHost")!.GetMethod("Run")!.Invoke(null, null); }
        catch (TargetInvocationException error) { throw error.InnerException!; }
    }

    private const string Host = """
using System;
using System.Collections.Generic;

public static class PreviewHost
{
    private class GameObject
    {
        internal GameObject(GameObject? parent = null)
        {
            transform = new RectTransform(this, parent?.transform);
        }
        internal RectTransform transform;
        internal bool activeSelf = true;
        internal bool activeInHierarchy => activeSelf && (transform.parent?.gameObject.activeInHierarchy ?? true);
        internal void SetActive(bool active) => activeSelf = active;
    }

    private class RectTransform
    {
        private readonly List<RectTransform> children = new();
        internal readonly GameObject gameObject;
        internal readonly RectTransform? parent;
        internal UIGroupHandler? group;
        internal RectTransform(GameObject owner, RectTransform? parent)
        {
            gameObject = owner;
            this.parent = parent;
            parent?.children.Add(this);
        }
        internal int childCount => children.Count;
        internal RectTransform GetChild(int index) => children[index];
        internal RectTransform? Find(string name) => null;
        internal bool IsChildOf(RectTransform other) => this == other || (parent?.IsChildOf(other) ?? false);
        internal T? GetComponent<T>() where T : class => group as T;
    }

    private class UIGroupHandler(GameObject owner)
    {
        internal GameObject? m_enableWhenActiveAndGamepad;
        internal void UpdateIndicator(bool gamepadFocus)
        {
            if (owner.activeInHierarchy) m_enableWhenActiveAndGamepad?.SetActive(gamepadFocus);
        }
    }

    private class InventoryGui
    {
        internal RectTransform m_player = new GameObject().transform, m_container;
        internal RectTransform? m_crafting, m_info, m_infoPanel, m_takeAllButton, m_stackAllButton, m_inventoryRoot;
        internal InventoryGui(bool nested) => m_container = new GameObject(nested ? m_player.gameObject : null).transform;
    }

    private static bool IsUnityNull(object? value) => value == null;
    private static void RestoreContainerUiState() { }
    private static void HideInventoryPinnedTooltips() { }
    private static void HideInventoryOwnedHoverTooltips() { }
    private static void ClearInventoryHoverTooltipSources() { }
    private static void HideInventoryActionPanels() { }
    /* production */

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    public static void Run()
    {
        foreach (bool initiallyFocused in new[] { true, false })
        {
            var gui = new InventoryGui(nested: true);
            var indicator = new GameObject(gui.m_player.gameObject);
            var group = gui.m_player.group = new UIGroupHandler(gui.m_player.gameObject) { m_enableWhenActiveAndGamepad = indicator };
            var slot = new GameObject(gui.m_player.gameObject);
            var chestFrame = new GameObject(gui.m_container.gameObject);
            var chestGroup = gui.m_container.group = new UIGroupHandler(gui.m_container.gameObject) { m_enableWhenActiveAndGamepad = chestFrame };
            group.UpdateIndicator(initiallyFocused);
            CaptureAndHideContainerPreviewUi(gui);
            group.UpdateIndicator(gamepadFocus: true);
            Check(!indicator.activeInHierarchy && !slot.activeInHierarchy && gui.m_container.gameObject.activeInHierarchy,
                "The player focus frame must remain hidden after vanilla updates while the chest preview is visible.");
            Check(chestGroup.m_enableWhenActiveAndGamepad == chestFrame && chestFrame.activeInHierarchy,
                "The chest group keeps its own focus indicator.");
            CaptureAndHideContainerPreviewUi(gui);
            BeforeRealInventoryGuiShown();
            RestoreContainerPreviewUi();
            Check(group.m_enableWhenActiveAndGamepad == indicator && indicator.activeSelf == initiallyFocused && slot.activeSelf,
                "Opening the real inventory must restore the original binding and pre-preview visibility exactly once.");
            group.UpdateIndicator(!initiallyFocused);
            Check(indicator.activeSelf == !initiallyFocused, "Vanilla must resume ownership of the focus frame.");
        }

        var nestedGui = new InventoryGui(nested: true);
        var original = new GameObject(nestedGui.m_player.gameObject);
        var reboundGroup = nestedGui.m_player.group = new UIGroupHandler(nestedGui.m_player.gameObject) { m_enableWhenActiveAndGamepad = original };
        CaptureAndHideContainerPreviewUi(nestedGui);
        var replacement = new GameObject();
        reboundGroup.m_enableWhenActiveAndGamepad = replacement;
        CaptureAndHideContainerPreviewUi(nestedGui);
        RestoreContainerPreviewUi();
        Check(reboundGroup.m_enableWhenActiveAndGamepad == replacement, "Preview cleanup must preserve another owner's replacement binding.");

        foreach (bool nested in new[] { true, false })
        {
            var gui = new InventoryGui(nested);
            var frames = nested
                ? new GameObject[] { gui.m_player.gameObject, gui.m_container.gameObject, new GameObject(gui.m_container.gameObject), new GameObject() }
                : new GameObject[] { new GameObject(gui.m_player.gameObject) };
            foreach (var frame in frames)
            {
                var group = gui.m_player.group = new UIGroupHandler(gui.m_player.gameObject) { m_enableWhenActiveAndGamepad = frame };
                CaptureAndHideContainerPreviewUi(gui);
                Check(group.m_enableWhenActiveAndGamepad == frame && gui.m_container.gameObject.activeInHierarchy,
                    "Independent panels and frames outside the hidden player branches must keep their bindings.");
                RestoreContainerPreviewUi();
            }
        }
        Console.WriteLine("Container preview gamepad focus checks passed");
    }
}
""";
}
