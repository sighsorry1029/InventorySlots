using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

internal static class AppearanceStyleDialogTests
{
    internal static void Run()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "AppearanceStyleSelection.cs"))) root = root.Parent;
        if (root == null) throw new DirectoryNotFoundException("InventorySlots checkout");
        var syntax = CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(root.FullName, "AppearanceStyleSelection.cs"))).GetRoot();
        string Method(string name) => syntax.DescendantNodes().OfType<MethodDeclarationSyntax>()
            .Single(method => method.Identifier.ValueText == name).ToFullString();
        var source = Host.Replace("/* METHODS */", string.Concat(new[]
        {
            "GetGalleryStyle", "OpenStyleDialog", "UpdateStyleDialog", "CloseStyleDialog"
        }.Select(Method)));
        var refs = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Select(path => MetadataReference.CreateFromFile(path));
        var compilation = CSharpCompilation.Create("AppearanceStyleDialogRegression",
            new[] { CSharpSyntaxTree.ParseText(source) }, refs,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var output = new MemoryStream();
        var result = compilation.Emit(output);
        if (!result.Success) throw new Exception(string.Join("\n", result.Diagnostics));
        try { Assembly.Load(output.ToArray()).GetType("Gallery")!.GetMethod("Check")!.Invoke(null, null); }
        catch (TargetInvocationException error) { throw error.InnerException!; }
    }

    // Execute the real popup lifecycle against an in-memory engine boundary. These
    // checks cover modal ownership and callbacks, not rendered layout or game input.
    private const string Host = """
using System;
using System.Collections.Generic;
using System.Collections;
using UnityEngine;
public sealed class Gallery
{
    /* METHODS */
    private readonly Dictionary<string, int> _styles = new();
    private VariantDialog _styleDialog, _previousVariantDialog;
    private ItemData _styleTarget;
    private int _styleTargetCell;
    private readonly View _view = new();
    private readonly List<Entry> _browse = new();
    private int FirstIndex;
    private int ChoiceCount => _browse.Count;
    private const string NativeLookHidden = "$hidden", NativeLookOriginal = "";
    private const int AppearanceTab = 1;
    private bool Allowed = true;
    private int CancelCalls, PickCalls, PickedVariant, SavedVariant = 1;
    private Preview Draft;
    private string SavedKey = "look";
    private static int Checks;
    private bool CanInteract() => Allowed && !_view.Gui.m_variantDialog.gameObject.activeInHierarchy;
    private static bool IsEquippedAppearanceTarget(object player, ItemData item) => item.Equipped;
    private static int GetNativeAppearanceStyleCount(ItemData item) => item.StyleCount;
    private static bool IsNativeAppearanceStyleValid(ItemData item, int variant) => variant >= 0 && variant < item.StyleCount;
    private static string NativeTransmogKey(ItemData item) => item.Key;
    private Preview FindNativeAppearancePreview(ItemData item) => Draft;
    private string GetNativeTransmogLook(object player, ItemData target) => SavedKey;
    private int GetNativeTransmogVariant(object player, ItemData target, ItemData look) => SavedVariant;
    private void CancelMaterialPayment() => CancelCalls++;
    private void PickGalleryLook(ItemData target, ItemData item, string key, bool known, bool allowFavorite)
    {
        if (!known || allowFavorite || !CanInteract()) throw new Exception("Style confirmation must be a normal look selection after modal cleanup");
        PickCalls++;
        PickedVariant = _styles[key];
    }
    private static void Expect(bool valid, string message)
    { if (!valid) throw new Exception(message); Checks++; }
    private static Gallery New()
    {
        InventoryGui.Visible = true;
        var gallery = new Gallery();
        gallery._browse.Add(new("look", new("look"), new("worn") { m_variant = 1 }, true));
        return gallery;
    }
    public static void Check()
    {
        var g = New();
        var native = g._view.Gui.m_variantDialog;
        var oldChildren = native.m_listRoot.Children.ToArray();
        g.OpenStyleDialog(0);
        var popup = g._styleDialog;
        Expect(popup != null && !ReferenceEquals(popup, native) && ReferenceEquals(g._view.Gui.m_variantDialog, popup) &&
            popup.gameObject.activeInHierarchy && popup.SetupItem == g._browse[0].Item && g.CancelCalls == 1,
            "A style picker owns an active clone, registers it for native modal handling and cancels pending payment");
        Expect(native.SetupItem == null && !native.gameObject.activeInHierarchy &&
            oldChildren[0].gameObject.activeInHierarchy && !oldChildren[0].gameObject.Destroyed &&
            popup.m_listRoot.Children[0].gameObject.Destroyed && !popup.m_listRoot.Children[0].gameObject.activeInHierarchy &&
            !popup.m_listRoot.Children[1].gameObject.Destroyed,
            "Cloned recipe tiles are cleared without changing the original dialog or its element prefab");
        var oldCallback = popup.m_selected;
        popup.m_selected(2);
        Expect(g.PickCalls == 1 && g.PickedVariant == 2 && g._browse[0].Target.m_variant == 1 &&
            ReferenceEquals(g._view.Gui.m_variantDialog, native) && popup.gameObject.Destroyed && !popup.gameObject.activeInHierarchy,
            "Selecting a pattern restores native dialog ownership before staging, leaving the real equipment unchanged");
        oldCallback(0);
        popup.m_selected(0);
        Expect(g.PickCalls == 1, "Captured and cleared callbacks cannot replay a completed choice");
        g.OpenStyleDialog(0);
        var second = g._styleDialog;
        oldCallback(1);
        Expect(ReferenceEquals(second, g._styleDialog) && g.PickCalls == 1, "An old callback cannot close or select through a newer dialog");
        second.m_selected(3);
        Expect(g.PickCalls == 1 && ReferenceEquals(g._view.Gui.m_variantDialog, native), "An invalid variant closes safely without staging");
        foreach (string transition in new[] { "tab", "inactive", "closing", "inventory", "unequipped", "moved", "native escape" })
        {
            g = New(); native = g._view.Gui.m_variantDialog;
            g.OpenStyleDialog(0); popup = g._styleDialog; oldCallback = popup.m_selected;
            switch (transition)
            {
                case "tab": g._view.Tab = 2; break;
                case "inactive": g._view.Active = false; break;
                case "closing": g._view.Closing = true; break;
                case "inventory": InventoryGui.Visible = false; break;
                case "unequipped": g._browse[0].Target.Equipped = false; break;
                case "moved": g._browse[0].Target.m_gridPos++; break;
                case "native escape": popup.gameObject.SetActive(false); break;
            }
            g.UpdateStyleDialog(); oldCallback(2);
            Expect(g._styleDialog == null && ReferenceEquals(g._view.Gui.m_variantDialog, native) &&
                popup.gameObject.Destroyed && g.PickCalls == 0, "Modal closes and rejects late selection after " + transition);
        }
        foreach (bool moved in new[] { false, true })
        {
            g = New(); g.OpenStyleDialog(0); popup = g._styleDialog;
            if (moved) g._browse[0].Target.m_gridPos++; else g._browse[0].Target.Equipped = false;
            popup.m_selected(2);
            Expect(g.PickCalls == 0 && popup.gameObject.Destroyed, "Selection itself revalidates the target even before the next update");
        }
        g = New(); native = g._view.Gui.m_variantDialog; native.gameObject.SetActive(true);
        g.OpenStyleDialog(0);
        Expect(g._styleDialog == null && g.CancelCalls == 0, "An active native recipe style dialog is not replaced");
        g = New(); g.OpenStyleDialog(0); popup = g._styleDialog;
        var external = new VariantDialog(); g._view.Gui.m_variantDialog = external;
        g.CloseStyleDialog(); g.CloseStyleDialog();
        Expect(ReferenceEquals(g._view.Gui.m_variantDialog, external) && popup.gameObject.Destroyed,
            "Cleanup leaves a later owner's dialog intact and is idempotent");
        g = New(); var entry = g._browse[0];
        Expect(g.GetGalleryStyle(entry.Item, entry.Target) == 1, "A new look starts from its committed/default style");
        g._styles[entry.Key] = 2;
        Expect(g.GetGalleryStyle(entry.Item, entry.Target) == 2, "Returning to a look retains a chosen valid pattern");
        g.Draft = new(entry.Key, 0);
        Expect(g.GetGalleryStyle(entry.Item, entry.Target) == 0, "A live draft takes precedence over cached selection");
        g.Draft = null; g._styles[entry.Key] = 3;
        Expect(g.GetGalleryStyle(entry.Item, entry.Target) == 1, "Invalid stale cached patterns use the valid committed/default fallback");
        g._styles[entry.Target.Key] = 2; g.SavedKey = NativeLookOriginal;
        Expect(g.GetGalleryStyle(entry.Target, entry.Target) == 1, "Original restoration shows the actual pattern rather than a discarded cached style");
        Console.WriteLine($"Appearance style dialog: {Checks} checks passed (production lifecycle, managed engine boundaries).");
    }
    private sealed record Entry(string Key, ItemData Item, ItemData Target, bool Known);
    private sealed record Preview(string Key, int Variant);
    private sealed class View { public object Player = new(); public InventoryGui Gui = new(); public bool Active = true, Closing; public int Tab = 1; }
}
public sealed class ItemData
{
    public string Key; public int StyleCount = 3, m_gridPos, m_variant; public bool Equipped = true;
    public ItemData(string key) => Key = key;
}
public sealed class InventoryGui { public VariantDialog m_variantDialog = new(); public static bool Visible = true; public static bool IsVisible() => Visible; }
public sealed class VariantDialog
{
    public string name; public GameObject gameObject = new(); public Transform transform = new(), m_listRoot = new();
    public GameObject m_elementPrefab; public Action<int> m_selected; public ItemData SetupItem;
    public VariantDialog()
    {
        m_listRoot.Children.Add(new Transform());
        var prefab = new Transform(); m_listRoot.Children.Add(prefab); m_elementPrefab = prefab.gameObject;
    }
    public void Setup(ItemData item) { SetupItem = item; gameObject.SetActive(true); }
}
namespace UnityEngine
{
    public sealed class GameObject { public bool activeInHierarchy, Destroyed; public void SetActive(bool active) => activeInHierarchy = active; }
    public sealed class Transform : IEnumerable<Transform>
    {
        public GameObject gameObject = new() { activeInHierarchy = true };
        public Transform parent; public List<Transform> Children = new(); public void SetAsLastSibling() { }
        public IEnumerator<Transform> GetEnumerator() => Children.GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
    public static class Object
    {
        public static VariantDialog Instantiate(VariantDialog source, Transform parent, bool worldPositionStays) => new();
        public static void Destroy(GameObject target) => target.Destroyed = true;
    }
}
""";
}
