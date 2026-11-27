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
        var method = CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(root.FullName, file))).GetRoot()
            .DescendantNodes().OfType<MethodDeclarationSyntax>().Single(m => m.Identifier.ValueText == "ShouldAllowTooltipLateUpdate");
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Select(path => MetadataReference.CreateFromFile(path));
        var compilation = CSharpCompilation.Create("HoverTooltipLateUpdateRegression",
            [CSharpSyntaxTree.ParseText(Host.Replace("/* PRODUCTION */", method.ToFullString()))], references,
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
        public static bool operator ==(UITooltip a, UITooltip b) =>
            ReferenceEquals(a, b) || (a is null && b.Destroyed) || (b is null && a.Destroyed);
        public static bool operator !=(UITooltip a, UITooltip b) => !(a == b);
    }
    static UITooltip _inventorySlotsOwnedHoverTooltipSource;
    static int classifications;
    static bool? observedReset;
    static bool ShouldSuppressVanillaLateUpdate(UITooltip tip) { classifications++; return tip.Suppress; }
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
        Expect(new UITooltip { Suppress = true }, true, 0, null);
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
        Console.WriteLine("Hover tooltip LateUpdate routing passed (148 idle tooltips, hover changes and destroyed objects).");
    }
}
""";
}
