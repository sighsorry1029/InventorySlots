using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

internal static class HoverTooltipLateUpdateTests
{
    internal static void Run()
    {
        const string file = "InventoryHoverTooltipScroll.cs";
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, file))) root = root.Parent;
        if (root == null) throw new DirectoryNotFoundException("InventorySlots checkout");
        var methods = CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(root.FullName, file))).GetRoot()
            .DescendantNodes().OfType<MethodDeclarationSyntax>()
            .Where(m => m.Identifier.ValueText is "ShouldAllowTooltipLateUpdate" or "OnTooltipLateUpdate");
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Select(path => MetadataReference.CreateFromFile(path));
        var compilation = CSharpCompilation.Create("HoverTooltipLateUpdateRegression",
            [CSharpSyntaxTree.ParseText(Host.Replace("/* PRODUCTION */", string.Join("\n", methods)))], references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var stream = new MemoryStream();
        var result = compilation.Emit(stream);
        if (!result.Success) throw new Exception(string.Join("\n", result.Diagnostics));
        try { Assembly.Load(stream.ToArray()).GetType("Host")!.GetMethod("Run")!.Invoke(null, null); }
        catch (TargetInvocationException error) { throw error.InnerException!; }
    }

    private const string Host = """
using System;
public static class Host
{
    internal sealed class UITooltip
    {
        internal static UITooltip m_current;
        internal bool Destroyed, Suppress;
        internal static int equalityChecks;
        public static bool operator ==(UITooltip a, UITooltip b)
        {
            equalityChecks++;
            return ReferenceEquals(a, b) || (a is null && b.Destroyed) || (b is null && a.Destroyed);
        }
        public static bool operator !=(UITooltip a, UITooltip b) => !(a == b);
    }
    static UITooltip _inventorySlotsOwnedHoverTooltipSource;
    static int classifications, containerUpdates;
    static bool claimFromContainer;
    static bool? observedReset;
    static bool ShouldSuppressVanillaLateUpdate(UITooltip tip) { classifications++; return tip.Suppress; }
    static bool ShouldUseInventorySlotsOwnedHoverTooltip(UITooltip tip) { classifications++; return tip.Suppress; }
    static void UpdateInventoryContainerHoverTooltip(UITooltip tip, bool resetScroll, bool handleWheel)
    {
        if (!handleWheel || resetScroll) throw new Exception("Unexpected container scroll");
        containerUpdates++;
        if (claimFromContainer) { tip.Suppress = true; _inventorySlotsOwnedHoverTooltipSource = tip; }
    }
    static bool IsUnityNull(UITooltip tip) => tip == null;
    static void UpdateInventorySlotsOwnedHoverTooltip(UITooltip tip, bool resetScroll, bool handleWheel)
    {
        if (!handleWheel || !tip.Suppress) throw new Exception("Unexpected owned tooltip update");
        observedReset = resetScroll;
    }
    /* PRODUCTION */
    static void Expect(UITooltip tip, bool vanilla, int lookups, bool? reset)
    {
        classifications = 0;
        observedReset = null;
        if (ShouldAllowTooltipLateUpdate(tip) != vanilla || classifications != lookups || observedReset != reset)
            throw new Exception($"Tooltip routing mismatch (expected vanilla={vanilla}, lookups={lookups}, reset={reset})");
    }
    public static void Run()
    {
        var idle = new UITooltip { Suppress = true };
        Expect(idle, true, 0, null);
        OnTooltipLateUpdate(idle);
        if (UITooltip.equalityChecks != 0 || classifications != 0 || containerUpdates != 0 || observedReset != null)
            throw new Exception("Idle tooltips should not probe Unity or render");
        var owned = _inventorySlotsOwnedHoverTooltipSource = new UITooltip { Suppress = true };
        var current = UITooltip.m_current = new UITooltip { Suppress = true };
        for (int i = 0; i < 148; i++) Expect(new UITooltip { Suppress = true }, true, 0, null);
        Expect(current, false, 1, true);
        Expect(owned, false, 1, false);
        UITooltip.m_current = owned;
        Expect(owned, false, 1, false);
        owned.Suppress = false;
        Expect(owned, true, 1, null);
        owned.Destroyed = true;
        Expect(owned, true, 0, null);
        Expect(null, true, 0, null);
        UITooltip.m_current = current;
        Expect(current, false, 1, true);
        // Native controller input or a foreign postfix may change the current source after our prefix.
        _inventorySlotsOwnedHoverTooltipSource = null;
        UITooltip.m_current = idle;
        idle.Suppress = false;
        classifications = 0;
        observedReset = null;
        OnTooltipLateUpdate(current);
        OnTooltipLateUpdate(idle);
        if (classifications != 1 || containerUpdates != 1 || observedReset != null)
            throw new Exception("Current source after native update should receive the container scroll");
        claimFromContainer = true;
        OnTooltipLateUpdate(idle);
        if (containerUpdates != 2 || observedReset != false || _inventorySlotsOwnedHoverTooltipSource != idle)
            throw new Exception("Synchronous ownership transfer should scroll the new owned tooltip");
        _inventorySlotsOwnedHoverTooltipSource = null;
        observedReset = null;
        OnTooltipLateUpdate(idle);
        if (containerUpdates != 2 || observedReset != null)
            throw new Exception("An unclaimed owned-style tooltip should not render");
        _inventorySlotsOwnedHoverTooltipSource = current;
        OnTooltipLateUpdate(current);
        if (observedReset != false) throw new Exception("An owned source can remain active independently of the current source");
        observedReset = null;
        current.Destroyed = true;
        OnTooltipLateUpdate(current);
        if (observedReset != null) throw new Exception("Destroyed tooltips cannot update");
        Console.WriteLine("Hover tooltip LateUpdate routing passed (148 idle tooltips, hover changes and destroyed objects).");
    }
}
""";
}
