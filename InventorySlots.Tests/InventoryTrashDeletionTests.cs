using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

internal static class InventoryTrashDeletionTests
{
    public static void Run()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "InventoryTrashPanel.cs"))) root = root.Parent;
        if (root == null) throw new DirectoryNotFoundException("InventorySlots checkout");
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Select(path => MetadataReference.CreateFromFile(path));
        foreach (string file in new[] { "InventoryTrashPanel.cs", "InventoryActions/Ui.cs" })
        {
            var methods = CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(root.FullName, file))).GetRoot()
                .DescendantNodes().OfType<MethodDeclarationSyntax>().Where(m => m.Identifier.ValueText is
                    "TryClickInventoryTrashPanel" or "CanStartInventoryTrash" or "HasHeldTrashCandidate" or
                    "CanTrashInventoryItem" or "ShowInventoryTrashConfirmDialog" or "ConfirmInventoryTrashDelete" or "DeleteHeldInventoryItem");
            var syntax = CSharpSyntaxTree.ParseText(Host.Replace("/* METHODS */", string.Join("\n", methods)),
                new CSharpParseOptions(preprocessorSymbols: file == "InventoryTrashPanel.cs" ? ["SLOTS"] : []));
            var compilation = CSharpCompilation.Create("Trash_" + Path.GetFileNameWithoutExtension(file), [syntax], references,
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
            using var stream = new MemoryStream();
            var result = compilation.Emit(stream);
            if (!result.Success) throw new Exception(string.Join("\n", result.Diagnostics));
            try { Assembly.Load(stream.ToArray()).GetType("Host")!.GetMethod("Check")!.Invoke(null, null); }
            catch (TargetInvocationException e) { throw new Exception(file, e.InnerException); }
        }
    }

    // The cloned split dialog rewrites its native count on activation, like Valheim.
    // Exercise the actual confirmation setup and inventory mutation on either side.
    private const string Host = """
using System;
public static class Host
{
    /* METHODS */
    private static bool ShouldConfirmTrashDeletion = true, Allowed = true;
    private static GameObject _inventoryTrashConfirmDialog;
    private static GameObject dialog => _inventoryTrashConfirmDialog;
    private static Inventory _inventoryTrashPendingInventory;
    private static ItemData _inventoryTrashPendingItem;
    private static int _inventoryTrashPendingAmount;
    private static class Runtime {
        public static Inventory TrashPendingInventory { get => _inventoryTrashPendingInventory; set => _inventoryTrashPendingInventory = value; }
        public static ItemData TrashPendingItem { get => _inventoryTrashPendingItem; set => _inventoryTrashPendingItem = value; }
        public static int TrashPendingAmount { get => _inventoryTrashPendingAmount; set => _inventoryTrashPendingAmount = value; }
        public static GameObject TrashConfirmDialog { get => _inventoryTrashConfirmDialog; set => _inventoryTrashConfirmDialog = value; }
    }
    private static object GetControllerTrashDialog() => dialog;
    private const string TrashConfirmDialogName = "Trash", InventoryTrashConfirmDialogName = "Trash";
    private static Button TrashSplitOkButton(SplitDialog d) => new();
    private static Button TrashSplitCancelButton(SplitDialog d) => new();
    private static void SetInventoryTrashConfirmButtonText(Button b, string text, Color color) {}
    private static string LocalizeUi(string token, string fallback) => fallback;
    private static void ApplyDefaultFontAsset(TMP_Text t) {}
    private static void CloseInventoryTrashConfirmDialog()
    {
        _inventoryTrashConfirmDialog = null;
        _inventoryTrashPendingInventory = null;
        _inventoryTrashPendingItem = null;
        _inventoryTrashPendingAmount = 0;
    }
    private static bool IsInventoryTrashButtonEnabled() => Allowed;
    private static bool IsInventoryPanelClosing(InventoryGui gui) => false;
    private static Inventory GetPlayerInventory(Player player) => player.GetInventory();
    private static bool CanTrashInventoryCell(Player player, Inventory inv, int pos) => pos > 0;
    private static bool CanTrashCell(Inventory inv, int pos) => pos > 0;
    private static bool IsFavoriteProtected(Player p, Inventory i, ItemData item) => item.Favorite;
    private static void ShowInventoryTrashMessage(Player p, string token, string fallback) {}
    private static void TryPrepareSlotItemForExternalRemoval(Player p, Inventory inv, ItemData item, out bool result) => result = true;
    private static void ClearSlotActionState(ItemData item) {}
    private static void ClearCraftingRequirementAvailabilityCache() {}
    private static void NotifyInventoryChanged(Inventory inv) => inv.Changed();

    private static ItemData Hold(int amount)
    {
        var gui = InventoryGui.instance = new InventoryGui();
        var inventory = Player.m_localPlayer.GetInventory();
        var item = inventory.Item = new ItemData();
        gui.SetupDragItem(inventory, item, amount);
        Allowed = true;
        CloseInventoryTrashConfirmDialog();
        return item;
    }
    private static void Expect(bool result, string scenario) { if (!result) throw new Exception(scenario); }
    public static void Check()
    {
        var inventory = Player.m_localPlayer.GetInventory();
        foreach (bool confirm in new[] { true, false })
        {
            ShouldConfirmTrashDeletion = confirm;
            foreach (int amount in new[] { 5, 30, 40 })
            {
                var item = Hold(amount);
                TryClickInventoryTrashPanel();
                if (confirm)
                {
                    Expect(dialog != null && item.m_stack == 30, "confirmation waits");
                    Expect(SplitDialog.Clone.Amount.text == $"{Math.Min(30, amount)}/50" &&
                        SplitDialog.Clone.IconName == "Delete Wood?" && !SplitDialog.Clone.m_splitSlider.gameObject.activeSelf,
                        "confirmation shows the held amount and item stack limit after native activation");
                    ShouldConfirmTrashDeletion = false;
                    TryClickInventoryTrashPanel();
                    Expect(dialog != null && item.m_stack == 30, "changing mode while pending preserves explicit confirmation");
                    ConfirmInventoryTrashDelete();
                    ShouldConfirmTrashDeletion = true;
                }
                Expect(item.m_stack == Math.Max(0, 30 - amount) && inventory.ContainsItem(item) == (amount < 30), "remove held amount only");
                Expect(dialog == null && InventoryGui.instance.m_dragItem == null, "clear dialog and drag on success");
                int left = item.m_stack;
                TryClickInventoryTrashPanel();
                ConfirmInventoryTrashDelete();
                Expect(item.m_stack == left && dialog == null, "empty hand or repeated confirmation");
            }
            foreach (string blocked in new[] { "favorite", "slot", "owner", "server", "zero", "missing"
#if SLOTS
                , "quest"
#endif
            })
            {
                var item = Hold(blocked == "zero" ? 0 : 5);
                if (blocked == "favorite") item.Favorite = true;
                if (blocked == "slot") item.m_gridPos = 0;
                if (blocked == "owner") InventoryGui.instance.m_dragInventory = new Inventory { Item = item };
                if (blocked == "server") Allowed = false;
                if (blocked == "missing") inventory.Item = null;
                if (blocked == "quest") item.m_shared.m_questItem = true;
                TryClickInventoryTrashPanel();
                Expect(item.m_stack == 30 && dialog == null, "blocked " + blocked);
            }
        }
        ShouldConfirmTrashDeletion = true;
        var partialStack = Hold(5);
        partialStack.m_stack = 8;
        partialStack.m_shared.m_maxStackSize = 10;
        TryClickInventoryTrashPanel();
        Expect(SplitDialog.Clone.Amount.text == "5/10", "denominator uses the live item maximum, including a partial stack");
        ConfirmInventoryTrashDelete();
        Expect(partialStack.m_stack == 3, "confirming 5/10 deletes the five held items");
        foreach (string change in new[] { "favorite", "server", "replacement", "quantity"
#if SLOTS
            , "quest"
#endif
        })
        {
            var item = Hold(5);
            TryClickInventoryTrashPanel();
            if (change == "favorite") item.Favorite = true;
            if (change == "quest") item.m_shared.m_questItem = true;
            if (change == "server") Allowed = false;
            if (change == "replacement") InventoryGui.instance.m_dragItem = inventory.Item = new ItemData();
            if (change == "quantity") InventoryGui.instance.m_dragAmount = 2;
            ConfirmInventoryTrashDelete();
            Expect(item.m_stack == (change == "quantity" ? 28 : 30) && dialog == null, "revalidate " + change);
            if (change == "replacement") Expect(inventory.Item.m_stack == 30, "new held item survived");
        }
    }
}
public class ItemData { public int m_stack = 30, m_gridPos = 1; public bool Favorite; public Shared m_shared = new(); public object GetIcon() => this; }
public class Shared { public bool m_questItem; public int m_maxStackSize = 50; public string m_name = "Wood"; }
public class Inventory
{
    public ItemData Item;
    public bool ContainsItem(ItemData item) => Item == item;
    public void RemoveItem(ItemData item) { if (Item != item) throw new Exception("wrong item"); item.m_stack = 0; Item = null; }
    public void RemoveItem(ItemData item, int amount) { if (Item != item) throw new Exception("wrong item"); item.m_stack -= amount; }
    public void Changed() {}
}
public class Humanoid
{
    private Inventory inventory = new();
    public Inventory GetInventory() => inventory;
    public bool IsItemEquiped(ItemData item) => false;
    public void UnequipItem(ItemData item, bool effects) {}
}
public class Player : Humanoid
{
    public static Player m_localPlayer = new(); public bool m_isLoading;
    public bool IsTeleporting() => false;
    public void RemoveEquipAction(ItemData item) {}
}
public class InventoryGui
{
    public static InventoryGui instance;
    public object m_dragGo; public ItemData m_dragItem; public int m_dragAmount; public Inventory m_dragInventory;
    public Effect m_moveItemEffects = new(); public Transform transform = new(); public SplitDialog m_splitDialog = new();
    public static bool IsVisible() => true;
    public void SetupDragItem(Inventory inv, ItemData item, int amount) { m_dragInventory = inv; m_dragItem = item; m_dragGo = item; m_dragAmount = amount; }
    public void UpdateCraftingPanel(bool select) {}
}
public class Transform { public int position; public Transform Find(string path) => this; public T GetComponent<T>() where T : new() => new T(); }
public class TMP_Text { public string text; }
public class Button {}
public struct Color { public Color(float r, float g, float b, float a) {} public static Color white => new(); }
public class GameObject { public bool activeSelf = true; public void SetActive(bool active) => activeSelf = active; }
public class Slider { public GameObject gameObject = new(); }
public class Object { public static SplitDialog Instantiate(SplitDialog template, Transform parent) => SplitDialog.Clone = new(); }
public class SplitDialog
{
    public static SplitDialog Clone;
    public string name, IconName;
    public GameObject gameObject = new();
    public Transform transform = new();
    public TMP_Text Amount = new();
    public Slider m_splitSlider = new();
    public event Action SplitAccepted, SplitCanceled;
    private int max = 1;
    public int SliderValue { get; set; } = 1;
    public void UpdateLimits(int limit, bool alternate) => max = limit;
    public void UpdateIcon(object icon, string text) => IconName = text;
    public void SetActive(bool active)
    {
        gameObject.SetActive(active);
        if (active) Amount.text = SliderValue + "/" + max;
    }
}
public class Effect { public void Create(int position, int rotation) {} }
public static class Quaternion { public const int identity = 0; }
public static class Mathf { public static int Min(int a, int b) => Math.Min(a,b); public static int Max(int a, int b) => Math.Max(a,b); }
""";
}
