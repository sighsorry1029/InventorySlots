using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

internal static class CodexLookupTests
{
    internal static void Run()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "EncyclopediaLookup.cs"))) root = root.Parent;
        var source = CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(root!.FullName, "EncyclopediaLookup.cs"))).GetRoot();
        string methods = string.Concat(source.DescendantNodes().OfType<MethodDeclarationSyntax>()
            .Where(m => m.Identifier.ValueText is "OpenHoveredCodexEntry" or "HoveredCodexPrefab" or "CraftingLookupPrefab" or "CodexPrefabId")
            .Select(m => m.ToFullString()));
        string target = source.DescendantNodes().OfType<ClassDeclarationSyntax>()
            .Single(c => c.Identifier.ValueText == "CodexLookupTarget").ToFullString();
        string Methods(string file, params string[] names) => string.Concat(CSharpSyntaxTree.ParseText(
            File.ReadAllText(Path.Combine(root.FullName, file))).GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>()
            .Where(m => names.Contains(m.Identifier.ValueText)).Select(m => m.ToFullString()));
        var refs = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Select(path => MetadataReference.CreateFromFile(path));
        var compilation = CSharpCompilation.Create("CodexLookupRegression", new[] {
            CSharpSyntaxTree.ParseText(Host.Replace("/* binding */", target).Replace("/* resolver */", methods)
                .Replace("/* cheat press */", Methods("EncyclopediaPrefabTooltip.cs", "OnPointerDown", "OnPointerUp"))
                .Replace("/* cheat dispatch */", Methods("CodexInput.cs", "HandleCodexCheatClick"))
                .Replace("/* cheat policy */", Methods("CodexInput.cs", "CanCheatItem"))) },
            refs, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var stream = new MemoryStream();
        var result = compilation.Emit(stream);
        if (!result.Success) throw new Exception(string.Join("\n", result.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)));
        Assembly.Load(stream.ToArray()).GetType("LookupHost")!.GetMethod("Run")!.Invoke(null, null);
    }

    private const string Host = """
using System;
using System.Collections.Generic;
/* binding */
public static class LookupHost
{
    /* resolver */
    private const int EncyclopediaTab = 4;
    private static bool EncyclopediaKnownOnly = true;
    private static Vector2 GetUiMousePosition() => default;
    private sealed class PovCharacterView {
        public InventoryGui Gui; public Player Player = new();
        public bool Active; public int Tab; public string LookupTarget, Opened;
        public EncyclopediaCatalog LookupCatalog;
    }
    private sealed class EncyclopediaCatalog {
        public readonly Dictionary<string, (bool Known, bool HasRoute)> Items = new();
        public void Refresh() { }
        public static bool RouteDiscovered = true;
        public static bool CanShowItem(Player player, (bool Known, bool HasRoute) item, bool knownOnly) => !knownOnly || item.Known;
        public static bool HasVisibleRoute(Player player, (bool Known, bool HasRoute) item, bool knownOnly) =>
            item.HasRoute && (!knownOnly || RouteDiscovered);
    }
    private static void RefreshCharacterPage(PovCharacterView view) => view.Opened = view.LookupTarget;
    private static void SelectCharacterNavigation(PovCharacterView view, int tab) {
        if (view.Active && view.Tab == tab) throw new Exception("A lookup in the open Codex reselected the current tab");
        view.Active = true; view.Tab = tab; RefreshCharacterPage(view);
    }
    private static bool TryGetCraftingRecipePair(InventoryGui gui, int index, out InventoryGui.RecipeDataPair pair)
        { pair = gui.Recipe; return index == 0; }
    private static bool IsVeiledRecipeMasked(InventoryGui.RecipeDataPair pair) => pair.Masked;
    private static bool TryGetInventoryGridItemFromHandler(Grid g, UIInputHandler h, out Item item, out int pos)
        { pos = 0; return g.Items.TryGetValue(h, out item); }
    private static string GetItemPrefabName(Item item) => item.m_dropPrefab.name;
    private static string CleanPrefabName(string name) => name.Replace("(Clone)", "");
    public static void Run()
    {
        InventorySlotsPlugin.CheckCheatClicks();
        var gui = new InventoryGui();
        var sword = new GameObject("SwordIron");
        var row = new GameObject("recipe").AddComponent<CraftingRecipeGridMarker>();
        row.LookupPrefab = sword;
        gui.Recipe.Recipe = new Recipe { m_item = sword.AddComponent<Drop>() };
        void Expect(Component hit, string id) {
            if (HoveredCodexPrefab(gui, hit.transform, inventoryOnly: false) != id) throw new Exception(hit.gameObject.name + " expected " + id);
        }
        Expect(row, "SwordIron");
        var iron = new GameObject("material icon", row.transform).AddComponent<Graphic>();
        CodexLookupTarget.Bind(iron, new GameObject("Iron"));
        Expect(iron, "Iron");
        CodexLookupTarget.Bind(iron, null);
        Expect(iron, null);
        Expect(new GameObject("Style", row.transform).AddComponent<UIInputHandler>(), null);
        gui.Recipe.Masked = true; Expect(row, null);
        gui.Recipe.Masked = false; gui.Recipe.ItemData = new Item { m_dropPrefab = new GameObject("Other") };
        Expect(row, null); // A pooled row awaiting its next visual bind.
        var inventory = new GameObject("reparented cell").AddComponent<UIInputHandler>();
        gui.m_containerGrid.Items[inventory] = new Item { m_dropPrefab = sword }; Expect(inventory, "SwordIron");
        var pin = new GameObject("gem").AddComponent<Graphic>();
        CodexLookupTarget.Bind(pin, null, "Ruby", lookupOnly: true);
        var filter = pin.GetComponent<CodexLookupTarget>();
        var events = new EventSystem { Overlay = pin, Behind = row };
        if (filter.IsRaycastLocationValid(default, null) || !pin.raycastTarget ||
            CodexLookupTarget.HitUnderPointer(events, default) != pin.transform ||
            filter.IsRaycastLocationValid(default, null)) throw new Exception("Passive icons intercept only the lookup ray");
        Expect(pin, "Ruby");
        EventSystem.current = events;
        var view = new PovCharacterView { Gui = gui, LookupCatalog = new() };
        view.LookupCatalog.Items["Ruby"] = view.LookupCatalog.Items["SwordIron"] = view.LookupCatalog.Items["Iron"] = (true, true);
        void Lookup(Component surface, string expected) {
            events.Overlay = surface;
            view.Opened = null;
            OpenHoveredCodexEntry(view);
            if (view.Opened != expected || view.LookupTarget != null) throw new Exception("Lookup from " + surface.gameObject.name);
        }
        view.LookupCatalog.Items["Ruby"] = (true, false);
        Lookup(pin, null);
        if (view.Active) throw new Exception("Codex lookup changed tabs for an item with no visible routes");
        view.LookupCatalog.Items["Ruby"] = (true, true);
        Lookup(pin, "Ruby"); // opens Codex
        Lookup(inventory, "SwordIron"); // container while Codex stays open
        var playerCell = new GameObject("player cell").AddComponent<UIInputHandler>();
        gui.m_playerGrid.Items[playerCell] = new Item { m_dropPrefab = new GameObject("Iron") };
        Lookup(new GameObject("icon", playerCell.transform).transform, "Iron");
        events.Behind = playerCell;
        Lookup(pin, null); // no lookup through an overlay over a valid inventory cell
        Lookup(new GameObject("Codex route").AddComponent<Selectable>(), null);
        view.LookupCatalog.Items["Iron"] = (false, true); Lookup(playerCell, null);
        EncyclopediaKnownOnly = false; Lookup(playerCell, "Iron");
        view.LookupCatalog.Items["Iron"] = (true, true);
        EncyclopediaCatalog.RouteDiscovered = false;
        EncyclopediaKnownOnly = true; Lookup(playerCell, null);
        EncyclopediaKnownOnly = false; Lookup(playerCell, "Iron");
        view.LookupCatalog.Items["Iron"] = (true, false); Lookup(playerCell, null);
        gui.m_playerGrid.Items.Clear(); Lookup(playerCell, null);
        Console.WriteLine("Codex lookup passed (open-tab inventory and container navigation, nested, masked and empty cells, topmost overlays).");
    }
}
public class GameObject {
    public readonly string name; public readonly Transform transform;
    private readonly Dictionary<Type, Component> parts = new();
    public GameObject(string name, Transform parent = null) { this.name = name; transform = AddComponent<Transform>(); transform.parent = parent; }
    public T AddComponent<T>() where T: Component, new() { var part = new T { gameObject = this }; parts[typeof(T)] = part; return part; }
    public T GetComponent<T>() where T: Component => parts.TryGetValue(typeof(T), out var part) ? (T)part : null;
    public T GetComponentInParent<T>() where T: Component => GetComponent<T>() ?? transform.parent?.gameObject.GetComponentInParent<T>();
}
public class Component {
    public GameObject gameObject; public Transform transform => gameObject.transform;
    public T GetComponent<T>() where T: Component => gameObject.GetComponent<T>();
    public bool TryGetComponent<T>(out T value) where T: Component { value = GetComponent<T>(); return value != null; }
}
public class Transform : Component { public Transform parent; }
public class MonoBehaviour : Component { }
public class UIInputHandler : Component { } public class Selectable : Component { }
public class Piece : Component { } public class ZNetView : Component { } public class CraftingStation : Component { }
public class CraftingRecipeGridMarker : Component { public int Index; public GameObject LookupPrefab; }
public class Player { public static Player m_localPlayer; public CraftingStation GetCurrentCraftingStation() => null; }
public class Grid { public readonly Dictionary<UIInputHandler, Item> Items = new(); }
public class InventoryGui {
    public Component m_craftingStationIcon; public Transform m_craftingStationLevelRoot;
    public Grid m_playerGrid = new(), m_containerGrid = new(); public RecipeDataPair Recipe = new();
    public class RecipeDataPair { public bool Masked; public Item ItemData; public Recipe Recipe; }
}
public class Item { public GameObject m_dropPrefab; } public class Recipe { public Drop m_item; }
public class Drop : Component { public Item m_itemData = new(); }
public struct Vector2 { } public class Camera { } public interface ICanvasRaycastFilter { }
public class Graphic : Component { public bool raycastTarget; }
public class PointerEventData {
    public enum InputButton { Left, Right, Middle }
    public Vector2 position; public InputButton button; public int pointerId; public bool eligibleForClick = true, dragging;
    public GameObject pointerClick; public RaycastResult pointerCurrentRaycast = new();
    public PointerEventData(EventSystem e) { }
}
public interface IPointerDownHandler { }
static class ExecuteEvents {
    public static GameObject GetEventHandler<T>(GameObject obj) => obj?.GetComponentInParent<CheatSurface>()?.gameObject;
}
static class ZInput { public static bool Touch; public static bool IsTouchActive() => Touch; }
class CheatSurface : MonoBehaviour {
    public InventorySlotsPlugin.EncyclopediaItem _item;
    public int _quality = 1;
    private InventorySlotsPlugin.EncyclopediaItem _pressedCheatItem;
    private int _pressedCheatQuality;
    private int _pressedPointer;
    internal int touchFills;
    private void Fill() => touchFills++;
    /* cheat press */
}
static class InventorySlotsPlugin {
    internal sealed class EncyclopediaItem(string id) { internal string Id = id; internal bool Known = true; }
    private sealed class View {
        public Player Player = new();
        public CodexPage Encyclopedia;
    }
    private sealed class Catalog { public Dictionary<string, EncyclopediaItem> Items = new(); }
    private sealed class CodexPage {
        internal readonly Catalog _catalog = new();
        internal View _view;
        internal bool CanInteract = true, Blocked;
        private bool IsFeatureGuideHotkeyBlocked(Player player) => Blocked;
        private bool Visible(EncyclopediaItem item) => item.Known;
        /* cheat policy */
    }
    private static readonly List<(string Id, int Quality)> Requests = new();
    private static bool TryRequestCodexCheat(Player player, EncyclopediaItem item, int quality) { Requests.Add((item.Id, quality)); return true; }
    private static bool CodexCheatingEnabled;
    private static readonly View _povCharacterView = new();
    /* cheat dispatch */
    internal static void CheckCheatClicks() {
        var page = _povCharacterView.Encyclopedia = new CodexPage { _view = _povCharacterView };
        var root = new GameObject("SwordBronze").AddComponent<CheatSurface>();
        var nested = new GameObject("Forge", root.transform).AddComponent<CheatSurface>();
        var sword = root._item = page._catalog.Items["SwordBronze"] = new("SwordBronze");
        root._quality = 4;
        var forge = nested._item = page._catalog.Items["Forge"] = new("Forge");
        var data = new PointerEventData(null);
        bool Press(CheatSurface target, PointerEventData.InputButton button) {
            data.button = button; data.pointerClick = target.gameObject; data.eligibleForClick = true;
            data.pointerCurrentRaycast.gameObject = target.gameObject;
            target.OnPointerDown(data);
            return !data.eligibleForClick;
        }
        void Require(bool value) { if (!value) throw new Exception("Unexpected Codex cheat click routing."); }
        Require(!Press(root, PointerEventData.InputButton.Right));
        CodexCheatingEnabled = true;
        page.Blocked = true; Require(!Press(root, PointerEventData.InputButton.Right)); page.Blocked = false;
        page.CanInteract = false; Require(!Press(root, PointerEventData.InputButton.Right)); page.CanInteract = true;
        sword.Known = false; Require(!Press(root, PointerEventData.InputButton.Right)); sword.Known = true;
        foreach (var button in new[] { PointerEventData.InputButton.Left, PointerEventData.InputButton.Middle })
        {
            Require(!Press(root, button));
            root.OnPointerUp(data);
            Require(Requests.Count == 0 && data.pointerClick == root.gameObject && data.eligibleForClick);
        }
        Require(Press(nested, PointerEventData.InputButton.Right));
        nested.OnPointerUp(data); nested.OnPointerUp(data);
        Require(Requests.Count == 1 && Requests[0] == ("Forge", 1));
        Require(Press(root, PointerEventData.InputButton.Right));
        data.pointerCurrentRaycast.gameObject = nested.gameObject; root.OnPointerUp(data);
        Require(Press(root, PointerEventData.InputButton.Right));
        data.dragging = true; root.OnPointerUp(data); data.dragging = false;
        Require(Press(root, PointerEventData.InputButton.Right));
        root._item = forge; root.OnPointerUp(data); root._item = sword;
        Require(Press(root, PointerEventData.InputButton.Right));
        root._quality = 3; root.OnPointerUp(data);
        Require(Requests.Count == 1);
        root._quality = 4;
        Require(Press(root, PointerEventData.InputButton.Right));
        sword.Known = false; root.OnPointerUp(data); sword.Known = true;
        CodexCheatingEnabled = false;
        Require(!Press(root, PointerEventData.InputButton.Right) && Requests.Count == 1);
        CodexCheatingEnabled = true;
        Require(Press(root, PointerEventData.InputButton.Right));
        root.OnPointerUp(data);
        Require(Requests.Count == 2 && Requests[1] == ("SwordBronze", 4) && data.pointerClick == null && !data.eligibleForClick);
        ZInput.Touch = true; Require(!Press(root, PointerEventData.InputButton.Right) && root.touchFills == 1);
        root.OnPointerUp(data);
        Require(Requests.Count == 2);
        Console.WriteLine("Codex right-click passed for upgrade quality, rebound cells, nested targets, ordinary left and middle clicks, disabled cheats and touch.");
    }
}
public class RaycastResult { public GameObject gameObject; }
public class EventSystem {
    public static EventSystem current;
    public Component Overlay, Behind;
    public void RaycastAll(PointerEventData e, List<RaycastResult> hits) {
        if (Overlay.GetComponent<CodexLookupTarget>()?.IsRaycastLocationValid(e.position, null) != false) hits.Add(new() { gameObject = Overlay.gameObject });
        hits.Add(new() { gameObject = Behind.gameObject });
    }
}
""";
}
