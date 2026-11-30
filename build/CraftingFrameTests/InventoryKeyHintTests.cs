using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

internal static class InventoryKeyHintTests
{
    internal static void Run()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "InventoryKeyHints.cs"))) root = root.Parent;
        if (root == null) throw new DirectoryNotFoundException("InventorySlots checkout");
        var source = CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(root.FullName, "InventoryKeyHints.cs")));
        var members = source.GetRoot().DescendantNodes().OfType<ClassDeclarationSyntax>()
            .Single(c => c.Identifier.ValueText == "InventorySlotsPlugin").Members;
        var production = string.Join("\n", members.TakeWhile(m => m is not MethodDeclarationSyntax method ||
            method.Identifier.ValueText != "RemoveMisplacedInventorySlotsKeyHints"));
        var hudSource = CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(root.FullName, "InventoryHints.cs")));
        production += "\n" + hudSource.GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>()
            .Single(m => m.Identifier.ValueText == "GetHotbarSwitchHintCaption");
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Select(path => MetadataReference.CreateFromFile(path));
        var compilation = CSharpCompilation.Create("KeyHintRegression",
            [CSharpSyntaxTree.ParseText(Host.Replace("/* production */", production))], references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
        using var stream = new MemoryStream();
        var result = compilation.Emit(stream);
        if (!result.Success) throw new Exception(string.Join("\n", result.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)));
        try { Assembly.Load(stream.ToArray()).GetType("HintHost")!.GetMethod("Run")!.Invoke(null, null); }
        catch (TargetInvocationException error) { throw error.InnerException!; }
    }

    private const string Host = """
using System;
using System.Collections.Generic;
using System.Threading;
using UnityEngine;

public static class HintHost
{
    /* production */
    private const string FavoriteKeyHintName = "Favorite", PinnedTooltipKeyHintName = "Pin";
    private static int _uiLocalizationVersion, texts, labels, writes;
    private static TMP_FontAsset font = new();
    private static string favoriteText = "Alt", pinText = "Mouse3";
    private static readonly object _favoriteModifierKey = new(), _pinnedTooltipKey = new();
    private static readonly Setting<ControllerHotkeyAction> _controllerFavoriteModifierButton = new(), _controllerPinnedTooltipButton = new(), _controllerDPadModifierButton = new();
    private static readonly Setting<ControllerDPadHotkeyMode> _controllerDPadHotkeyMode = new();
    private static bool IsControllerHotkeyConfigured(Setting<ControllerHotkeyAction> entry) => entry.Value != ControllerHotkeyAction.Off;
    private static string GetControllerHotkeyActionName(ControllerHotkeyAction value) => value == ControllerHotkeyAction.Off ? "" : value.ToString();
    private static bool IsControllerDPadAction(ControllerHotkeyAction value) => value == ControllerHotkeyAction.DPad;
    private static bool IsUnityNull(object? value) => value == null;
    private static bool IsPinnedTooltipKeyConfigured() => true;
    private static TMP_FontAsset GetDefaultFontAsset() => font;
    private static string LocalizeUi(string token, string label) { labels++; return label + _uiLocalizationVersion; }
    private static string GetFavoriteKeyHintDisplayText() { texts++; return favoriteText; }
    private static string GetPinnedTooltipKeyDisplayText() { texts++; return pinText; }
    private static Transform FindKeyboardHintParent(Transform group) => group;
    private static void RemoveMisplacedInventorySlotsKeyHints(Transform parent, Transform keyboard) { }
    private static GameObject EnsureInventorySlotsKeyHint(Transform parent, string name, GameObject? cached) =>
        cached?.transform.parent == parent ? cached : new GameObject(parent);
    private static void UpdateKeyHintObject(GameObject target, string label, string keys) { writes++; target.Label = label; target.Keys = keys; }
    private static class TooltipUi
    {
        public static Material DefaultFontMaterial = new();
        public static int HotbarSwitchSettings = -1, HotbarSwitchLanguage = -1;
        public static string HotbarSwitchKeyboard = "", HotbarSwitchController = "", HotbarSwitchCaption = "";
    }
    private readonly record struct Shortcut(string Keys)
    {
        public string GetCompactDisplayText() { shortcutReads++; return Keys; }
    }
    private static readonly Setting<Shortcut> _hotbarSwitchKey = new() { Value = new("F1") };
    private static readonly Setting<ControllerHotkeyAction> _controllerHotbarSwitchButton = new();
    private static int shortcutReads;
    private static string gameBinding = "";
    private static string GetControllerHotkeyDisplayText(Setting<ControllerHotkeyAction> entry) => gameBinding;
    private static string JoinShortcutDisplayTexts(string first, string second) =>
        first.Length == 0 ? second : second.Length == 0 ? first : first + "/" + second;
    private static class InventoryPanels
    {
        internal static readonly InventoryKeyHintGroupState InventoryKeyHints = new(), ContainerKeyHints = new();
    }
    private static void Expect(bool value, string message) { if (!value) throw new Exception(message); }
    public static void Run()
    {
        var hints = new KeyHints();
        hints.m_inventoryWithContainerHints.SetActive(false);
        void Draw() => UpdateFavoriteKeyHint(hints);
        void Changed(object entry) => HandleInventoryKeyHintConfigChanged(null, new SettingChangedEventArgs(entry));
        void Steady()
        {
            var before = (texts, labels, writes);
            for (int i = 0; i < 100; i++) Draw();
            Expect(before == (texts, labels, writes), "100 idle frames do not format shortcuts, translate, or write either hint");
        }
        Draw();
        var inventory = InventoryPanels.InventoryKeyHints;
        Expect(inventory.Favorite?.Keys == "Alt" && inventory.Tooltip?.Keys == "Mouse3", "Both inventory hints initialized");
        Steady();
        Changed(new object());
        Steady();
        Expect(ZInput.instance.Reads == 0, "Keyboard-only hints skip controller lookups");
        _uiLocalizationVersion++;
        Draw();
        Expect(inventory.Favorite.Label == "Favorite1" && inventory.Tooltip.Label == "Tooltip1", "Localization change appears immediately");
        Steady();
        favoriteText = "Shift"; pinText = "F8";
        Changed(_favoriteModifierKey);
        Draw();
        Expect(inventory.Favorite.Keys == "Shift" && inventory.Tooltip.Keys == "F8", "Live shortcut changes reach both labels");
        Steady();
        int beforeFont = writes;
        font = new TMP_FontAsset();
        Draw();
        Expect(writes > beforeFont, "A replacement font is applied even when the strings match");
        inventory.Favorite.transform.parent = null;
        Draw();
        Expect(inventory.Favorite.transform.parent == hints.m_inventoryHints.transform && inventory.Favorite.Keys == "Shift", "A reconstructed hint receives current content");
        hints.m_inventoryHints.SetActive(false);
        hints.m_inventoryWithContainerHints.SetActive(true);
        Draw();
        var container = InventoryPanels.ContainerKeyHints;
        Expect(container.Favorite?.Label == "Favorite1" && container.Tooltip?.Keys == "F8", "Container receives its own hint objects");
        Steady();
        InventoryGui.Visible = false;
        _uiLocalizationVersion++;
        Draw();
        InventoryGui.Visible = true;
        Draw();
        Expect(container.Favorite.Label == "Favorite2", "Reopening with changed settings rebuilds visible content");
        Steady();
        _controllerPinnedTooltipButton.Value = ControllerHotkeyAction.DPad;
        _controllerDPadHotkeyMode.Value = ControllerDPadHotkeyMode.HotkeysWhileHoldingModifier;
        _controllerDPadModifierButton.Value = ControllerHotkeyAction.Trigger;
        Changed(_controllerPinnedTooltipButton);
        var direction = new ZInput.ButtonDef();
        var modifier = new ZInput.ButtonDef();
        ZInput.instance.Buttons["DPad"] = direction;
        ZInput.instance.Buttons["Trigger"] = modifier;
        Draw();
        void Rebind(Action action, string expected)
        {
            action();
            pinText = expected;
            Draw();
            Expect(container.Tooltip.Keys == expected, "Live controller change refreshes visible pin hint: " + expected);
            Steady();
        }
        Rebind(() => direction.ButtonAction.bindings.Add(new("north")), "Up");
        Rebind(() => modifier.ButtonAction.bindings.Add(new("leftTrigger")), "LT+Up");
        Rebind(() => ZInput.ConnectedGamepadType = GamepadType.DualSense, "L2+Up");
        Rebind(() => ZInput.CurrentGlyph = GamepadGlyphs.Xbox, "LT+Up");
        Rebind(() => direction.DisplayNameOverride = "Custom", "LT+Custom");
        Rebind(() => ZInput.instance.Buttons.Remove("DPad"), "Missing");
        Rebind(InvalidateInventoryKeyHintBindings, "New layout");
        void SwitchShows(string keys) => Expect(GetHotbarSwitchHintCaption() ==
            (keys.Length == 0 ? "" : $"Switch [{keys}]{_uiLocalizationVersion}"), "Hotbar binding " + keys);
        SwitchShows("F1");
        int steadyLabels = labels, steadyKeys = shortcutReads;
        for (int i = 0; i < 90; i++) SwitchShows("F1");
        Expect(labels == steadyLabels && shortcutReads == steadyKeys, "Steady hotbar avoids formatting and localization");
        _hotbarSwitchKey.Value = new("Shift+F1"); Changed(_hotbarSwitchKey); SwitchShows("Shift+F1");
        gameBinding = "RT"; SwitchShows("Shift+F1/RT");
        gameBinding = "R2"; SwitchShows("Shift+F1/R2");
        _uiLocalizationVersion++; SwitchShows("Shift+F1/R2");
        _hotbarSwitchKey.Value = new(""); Changed(_hotbarSwitchKey); SwitchShows("R2");
        gameBinding = ""; SwitchShows("");
        Console.WriteLine("Inventory bottom key hints: stationary frames, config and game rebinding, localization, font, hierarchy and both groups passed.");
    }
}
public sealed class TMP_FontAsset { }
public sealed class Material { }
public sealed class KeyHints { public GameObject m_inventoryHints = new(), m_inventoryWithContainerHints = new(); }
public sealed class SettingChangedEventArgs(object entry) { public object ChangedSetting => entry; }
public sealed class Setting<T> where T : struct { public T Value; }
public enum ControllerHotkeyAction { Off, DPad, Trigger }
public enum ControllerDPadHotkeyMode { InventoryNavigation, HotkeysWhileHoldingModifier }
public enum GamepadGlyphs { Auto, Xbox }
public enum GamepadType { XInput, DualSense }
public sealed class ZInput
{
    public static ZInput instance = new();
    public static GamepadGlyphs CurrentGlyph;
    public static GamepadType ConnectedGamepadType;
    public int Reads;
    public readonly Dictionary<string, ButtonDef> Buttons = new();
    public ButtonDef? GetButtonDef(string action) { Reads++; return Buttons.GetValueOrDefault(action); }
    public sealed record Binding(string effectivePath);
    public sealed class ActionBindings { public List<Binding> bindings = new(); }
    public sealed class ButtonDef { public string? DisplayNameOverride; public ActionBindings ButtonAction = new(); }
}
public static class InventoryGui { public static bool Visible = true; public static bool IsVisible() => Visible; }
public static class Mathf { public static int Clamp(int value, int min, int max) => Math.Clamp(value, min, max); }
namespace UnityEngine
{
    public class Object { public static void Destroy(Object? item) { } }
    public sealed class GameObject : Object
    {
        public GameObject(Transform? parent = null) { transform = new Transform { parent = parent }; if (parent != null) parent.childCount++; }
        public readonly Transform transform;
        public bool activeSelf = true;
        public bool activeInHierarchy => activeSelf;
        public void SetActive(bool active) => activeSelf = active;
        public string? Keys, Label;
    }
    public sealed class Transform { public int childCount; public Transform? parent; public void SetAsFirstSibling() { } public void SetSiblingIndex(int i) { } public int GetSiblingIndex() => 0; }
}
""";
}
