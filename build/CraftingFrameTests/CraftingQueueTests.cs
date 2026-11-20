using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

internal static class CraftingQueueTests
{
    internal static void Run()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "CraftingRedesign.cs"))) root = root.Parent;
        if (root == null) throw new DirectoryNotFoundException("InventorySlots checkout");
        SyntaxNode Read(string file) => CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(root.FullName, file))).GetRoot();
        string Methods(string file, params string[] names) => string.Join("\n", names.Select(name =>
            Read(file).DescendantNodes().OfType<MethodDeclarationSyntax>().Single(m => m.Identifier.ValueText == name).ToFullString()));
        var state = Read("CraftingState.cs").DescendantNodes().OfType<ClassDeclarationSyntax>()
            .Single(c => c.Identifier.ValueText == "CraftingQueueRuntimeState");
        string source = "using System; using System.Collections.Generic; using ItemData = ItemDrop.ItemData;\n" + Host
            .Replace("/* STATE */", state.ToFullString())
            .Replace("/* METHODS */", Methods("CraftingRedesign.cs", "PrepareCraftingQueue", "ValidateCraftingQueueStarted",
                    "TryContinueCraftingQueue", "ClearCraftingQueue", "CaptureCraftingProgressLabelCount", "ClearCraftingProgressLabelCount",
                    "UpdateCraftingQueueLifecycle", "UpdateCraftingProgressLabelLifecycle", "MatchesTrackedCraftSelection", "ObserveSuccessfulCraft") +
                Methods("CraftingRecipeActions.cs", "CanContinueCraftingQueue", "IsCraftFromPaymentPending", "BeginCraftingInventoryLimitNotice", "EndCraftingInventoryLimitNotice",
                    "SetCraftingCount", "GetCraftingCount", "ParseCraftingCount", "GetEffectiveCraftingCount") +
                Methods("CraftingBottomControls.cs", "TryGetCraftingProgressLabelCount"));
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Select(path => MetadataReference.CreateFromFile(path));
        var compilation = CSharpCompilation.Create("CraftingQueueRegression", new[] { CSharpSyntaxTree.ParseText(source) }, references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
        using var stream = new MemoryStream();
        var result = compilation.Emit(stream);
        if (!result.Success) throw new Exception(string.Join("\n", result.Diagnostics));
        try { Assembly.Load(stream.ToArray()).GetType("QueueHost")!.GetMethod("Check")!.Invoke(null, null); }
        catch (TargetInvocationException error) { throw error.InnerException!; }
    }

    // Run production queue/notice methods. Boundary doubles inject native-style
    // missing-ingredient failures and external-patch failures, not Unity rendering
    // or actual resource consumption. In particular, selecting an ingredient is
    // counted because chest integrations can reserve resources on that call.
    private const string Host = """
public static class QueueHost
{
    /* STATE */
    /* METHODS */
    private static CraftingQueueRuntimeState CraftingQueue = new();
    private static readonly TestLog Log = new();
    private static readonly CountInput _craftingCountInput = new();
    private const int CraftingQueueMaxCount = 999;
    private static bool ModifierHeld, ProviderActive, ProviderWaiting;
    private static int ProviderOutput, ProviderCalls;
    private static bool TryGetCraftFromQueueOutput(InventoryGui gui, out int output, out bool awaiting)
    {
        ProviderCalls++;
        output = ProviderOutput;
        awaiting = ProviderActive && ProviderWaiting;
        return ProviderActive;
    }
    private static bool IsVanillaMultiCraftModifierHeld() => ModifierHeld;
    private static int CraftingFrameSelectedVariant(InventoryGui gui) => gui.m_selectedVariant;
    private static Recipe? QueueCraftRecipe(InventoryGui gui) => gui.m_craftRecipe;
    private static ItemData? QueueCraftUpgradeItem(InventoryGui gui) => gui.m_craftUpgradeItem;
    private static int QueueCraftVariant(InventoryGui gui) => gui.m_craftVariant;
    private static CraftingTabAdapterState GetCraftingTabAdapterState(InventoryGui gui) => gui.Tab;
    private static bool ShouldShowCraftingPanelRedesign(InventoryGui gui, CraftingTabAdapterState tab) => true;
    private static int Checks;
    private static void ShowInventoryLimitReached(Player player, ItemData item, int maxAllowed, bool force) { }
    private static void Expect(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
        Checks++;
    }
    private static InventoryGui Begin(bool single = false)
    {
        Player.m_localPlayer = new Player();
        ZoneSystem.instance = new ZoneSystem();
        ProviderActive = ProviderWaiting = false;
        ProviderCalls = 0;
        Log.Messages.Clear();
        var recipe = new Recipe { m_requireOnlyOneIngredient = single };
        CraftingQueue = new CraftingQueueRuntimeState { QueueRecipe = recipe, QueueRemaining = 65,
            ProgressLabelRecipe = recipe, ProgressLabelCount = 66 };
        return new InventoryGui { m_selectedRecipe = new InventoryGui.Pair { Recipe = recipe } };
    }
    private static InventoryGui BeginRequest(int requested, bool shift = false)
    {
        var gui = Begin();
        gui.m_multiCraftAmount = 5;
        Player.m_localPlayer.InventoryItems = requested;
        ModifierHeld = shift;
        gui.StartAsMulti = shift;
        SetCraftingCount(requested);
        PrepareCraftingQueue(gui);
        return gui;
    }
    private static void StartRequest(InventoryGui gui)
    {
        gui.OnCraftPressed();
        ValidateCraftingQueueStarted(gui);
    }
    private static void FinishOne(InventoryGui gui)
    {
        ObserveSuccessfulCraft(gui);
        gui.m_craftTimer = -1;
        UpdateCraftingQueueLifecycle(gui);
        TryContinueCraftingQueue(gui);
    }
    private static void ExpectActiveCount(InventoryGui gui, int remaining)
    {
        int progress = TryGetCraftingProgressLabelCount(gui, out int count) ? count : 1;
        Expect(progress == remaining, $"Crafting label shows {progress} with {remaining} crafts pending");
        Expect(GetEffectiveCraftingCount(gui) == remaining, "Material requirements and craft label must use the active quantity");
        Expect(GetCraftingCount() == remaining, "The locked mouse-wheel quantity must match the active quantity");
    }
    private static void ExpectStopped(InventoryGui gui, int warnings)
    {
        Expect(CraftingQueue.QueueRemaining == 0 && CraftingQueue.QueueRecipe == null,
            "Remaining queue must be cleared");
        Expect(CraftingQueue.ProgressLabelCount == 0 && CraftingQueue.ProgressLabelRecipe == null,
            "Stopped queue must not leave a stale count label");
        Expect(!CraftingQueue.ContinuingQueue && gui.m_multiCraftAmount == 66, "Temporary start state must be restored");
        Expect(CraftingQueue.InventoryLimitNoticeDepth == 0, "Capacity notice scope must be balanced");
        int requirements = Player.m_localPlayer.RequirementCalls, amount = gui.m_selectedRecipe.Recipe.AmountCalls, starts = gui.Starts;
        for (int i = 0; i < 10; i++) TryContinueCraftingQueue(gui);
        Expect(requirements == Player.m_localPlayer.RequirementCalls && amount == gui.m_selectedRecipe.Recipe.AmountCalls && starts == gui.Starts,
            "Later UI ticks must not retry a stopped queue");
        Expect(Log.Messages.Count == warnings, "Only the failed queue attempt should warn; material shortage is normal");
    }
    public static void Check()
    {
        foreach (bool single in new[] { false, true })
        {
            var gui = Begin(single);
            Player.m_localPlayer.InventoryItems = 0;
            TryContinueCraftingQueue(gui);
            Expect(gui.m_selectedRecipe.Recipe.AmountCalls == 0 && gui.Starts == 0,
                "Exhausted materials must stop before output calculation, including one-ingredient recipes");
            ExpectStopped(gui, 0);
        }

        var batch = Begin(true);
        Player.m_localPlayer.InventoryItems = 2;
        for (int i = 0; i < 2; i++)
        {
            TryContinueCraftingQueue(batch);
            Expect(batch.Starts == i + 1 && CraftingQueue.QueueRemaining == 64 - i && batch.m_craftTimer == 0,
                "An affordable step starts exactly once and decrements the remaining queue");
            TryContinueCraftingQueue(batch);
            Expect(batch.Starts == i + 1, "An active craft must not start another step");
            // Model the game completing a craft and consuming its last input.
            Player.m_localPlayer.InventoryItems--;
            batch.m_craftTimer = -1;
        }
        TryContinueCraftingQueue(batch);
        Expect(batch.m_selectedRecipe.Recipe.AmountCalls == 2, "Excess requested count must not calculate a third, unaffordable step");
        ExpectStopped(batch, 0);

        var chest = Begin(true);
        Player.m_localPlayer.InventoryItems = 0;
        Player.m_localPlayer.ChestItems = 1;
        chest.m_selectedRecipe.Recipe.OutputAmount = 7;
        TryContinueCraftingQueue(chest);
        Expect(chest.Starts == 1 && chest.m_selectedRecipe.Recipe.IngredientSelections == 1,
            "Queue preflight may use chest material without an extra ingredient-selection probe");
        Expect(Player.m_localPlayer.Inventory.LastAmount == 7, "Capacity must use the patched output amount");

        foreach (bool global in new[] { false, true })
        {
            var free = Begin();
            Player.m_localPlayer.InventoryItems = 0;
            Player.m_localPlayer.NoCost = !global;
            ZoneSystem.instance.NoCost = global;
            Player.m_localPlayer.RequirementsAllowed = false;
            TryContinueCraftingQueue(free);
            Expect(free.Starts == 1 && Player.m_localPlayer.RequirementCalls == 0, "No-cost ordinary crafting must retain its requirements bypass");

            free = Begin(true);
            Player.m_localPlayer.NoCost = !global;
            ZoneSystem.instance.NoCost = global;
            Player.m_localPlayer.RequirementsAllowed = false;
            TryContinueCraftingQueue(free);
            Expect(free.Starts == 1 && Player.m_localPlayer.RequirementCalls == 0, "No-cost with an actual ingredient must not add station/DLC requirements");

            free = Begin(true);
            Player.m_localPlayer.InventoryItems = 0;
            Player.m_localPlayer.NoCost = !global;
            ZoneSystem.instance.NoCost = global;
            TryContinueCraftingQueue(free);
            ExpectStopped(free, 1);
        }

        foreach (string stage in new[] { "requirements", "amount", "capacity", "start", "started" })
        {
            var gui = Begin(true);
            var failure = new InvalidOperationException("Injected " + stage);
            if (stage == "requirements")
            {
                Player.m_localPlayer.Failure = failure;
                gui.m_multiCrafting = true;
            }
            if (stage == "amount") gui.m_selectedRecipe.Recipe.Failure = failure;
            if (stage == "capacity") Player.m_localPlayer.Inventory.Failure = failure;
            if (stage == "start" || stage == "started") gui.OnStart = () =>
            {
                Expect(gui.m_multiCraftAmount == 1 && CraftingQueue.ContinuingQueue, "Temporary state must cover start callbacks");
                gui.m_multiCrafting = true;
                if (stage == "started") gui.m_craftTimer = 0;
                throw failure;
            };
            TryContinueCraftingQueue(gui);
            ExpectStopped(gui, 1);
            Expect(Log.Messages[0].Contains(failure.ToString()), "Unexpected failures must retain diagnostic exception detail");
            Expect(gui.m_multiCrafting == (stage == "requirements"), "Only a start entered by this queue may clear native multicrafting on failure");
            Expect(gui.m_craftTimer == (stage == "started" ? 0 : -1), "Queue cleanup must not cancel or restart a craft already started");
            Expect(Player.m_localPlayer.InventoryItems == 1, "Queue failure must not synthesize consumption or refunds");
            // A new manual request is allowed after the failed queue is cleared.
            Player.m_localPlayer.Failure = null;
            Player.m_localPlayer.Inventory.Failure = null;
            gui.m_selectedRecipe.Recipe.Failure = null;
            gui.OnStart = null;
            gui.m_craftTimer = -1;
            CraftingQueue.QueueRecipe = gui.m_selectedRecipe.Recipe;
            CraftingQueue.QueueRemaining = 1;
            int before = gui.Starts;
            TryContinueCraftingQueue(gui);
            Expect(gui.Starts == before + 1, "Failure must not latch future manual queues off");
        }

        var declined = Begin();
        declined.OnStart = () => { };
        TryContinueCraftingQueue(declined);
        ExpectStopped(declined, 0);

        var full = Begin();
        full.m_multiCrafting = true;
        Player.m_localPlayer.Inventory.HasSpace = false;
        TryContinueCraftingQueue(full);
        Expect(full.Starts == 0, "Full inventory must not start a queued craft");
        Expect(full.m_multiCrafting, "A declined preflight must not alter native state before this queue starts a craft");
        ExpectStopped(full, 0);

        var changed = Begin();
        changed.m_selectedRecipe.ItemData = new ItemData();
        TryContinueCraftingQueue(changed);
        Expect(changed.Starts == 0 && changed.m_selectedRecipe.Recipe.AmountCalls == 0, "Switching to an upgrade cancels the creation queue");
        ExpectStopped(changed, 0);

        var reentrant = Begin();
        reentrant.OnStart = () => { TryContinueCraftingQueue(reentrant); reentrant.m_craftTimer = 0; };
        TryContinueCraftingQueue(reentrant);
        Expect(reentrant.Starts == 1 && CraftingQueue.QueueRemaining == 64, "Reentrant start callbacks must not consume two queue entries");
        CheckRemainingCount();
        CheckCraftFromQueue();
        Console.WriteLine($"Crafting queue: {Checks} checks passed (production methods; managed boundary doubles, no game execution).");
    }
    private static void CheckCraftFromQueue()
    {
        var gui = BeginRequest(2);
        gui.m_selectedRecipe.Recipe.m_requireOnlyOneIngredient = true;
        Player.m_localPlayer.InventoryItems = 0;
        ProviderActive = ProviderWaiting = true;
        ProviderOutput = 5;
        StartRequest(gui);
        gui.m_craftTimer = -1;
        for (int frame = 0; frame < 3; frame++)
        {
            UpdateCraftingQueueLifecycle(gui);
            TryContinueCraftingQueue(gui);
        }
        Expect(gui.Starts == 1 && GetCraftingCount() == 2 && CraftingQueue.QueueRemaining == 1,
            "Waiting for chest ownership does not spend the editable quantity or start another craft");
        ObserveSuccessfulCraft(gui);
        ProviderWaiting = false;
        UpdateCraftingQueueLifecycle(gui);
        TryContinueCraftingQueue(gui);
        Expect(gui.Starts == 2 && GetCraftingCount() == 1 && Player.m_localPlayer.Inventory.LastAmount == 5 &&
            Player.m_localPlayer.RequirementCalls == 0 && gui.m_selectedRecipe.Recipe.AmountCalls == 0,
            "Only confirmed delayed output resumes, using CraftFrom exact result for capacity");
        gui.m_craftTimer = -1;
        ProviderWaiting = true;
        UpdateCraftingQueueLifecycle(gui);
        Expect(CraftingQueue.ProgressLabelRecipe != null, "Final pending output retains its selection");
        ObserveSuccessfulCraft(gui);
        ProviderWaiting = false;
        UpdateCraftingQueueLifecycle(gui);
        Expect(CraftingQueue.QueueRecipe == null && GetCraftingCount() == 1, "Last deferred result clears tracking");

        gui = BeginRequest(3);
        ProviderActive = ProviderWaiting = true;
        StartRequest(gui);
        gui.m_craftTimer = -1;
        TryContinueCraftingQueue(gui);
        ProviderWaiting = false;
        ProviderOutput = 5;  // The recipe is affordable again, but the previous attempt never produced anything.
        TryContinueCraftingQueue(gui);
        Expect(gui.Starts == 1 && GetCraftingCount() == 3 && CraftingQueue.QueueRecipe == null,
            "Denied payment stops a still-affordable queue without losing the requested quantity");

        int stoppedCalls = ProviderCalls;
        for (int frame = 0; frame < 3; frame++) TryContinueCraftingQueue(gui);
        Expect(ProviderCalls == stoppedCalls, "A denied queue stops polling the provider");

        gui = BeginRequest(3);
        ProviderActive = true;
        ProviderOutput = 0;
        StartRequest(gui);
        FinishOne(gui);
        Expect(gui.Starts == 1 && GetCraftingCount() == 2 && Player.m_localPlayer.RequirementCalls == 0,
            "Authoritative shortage stops with the unmade quantity and no fallback");
    }
    private static void CheckRemainingCount()
    {
        var gui = BeginRequest(4);
        StartRequest(gui);
        ExpectActiveCount(gui, 4);
        // Changing modifier state mid-timer must not change this ordinary batch to Shift x5.
        ModifierHeld = true;
        FinishOne(gui);
        ExpectActiveCount(gui, 3);
        ModifierHeld = false;
        ClearCraftingQueue();
        gui.m_craftTimer = -1;
        TryContinueCraftingQueue(gui);
        Expect(gui.Starts == 2 && GetCraftingCount() == 3, "Canceling the second timer leaves three editable crafts");
        PrepareCraftingQueue(gui);
        StartRequest(gui);
        ExpectActiveCount(gui, 3);
        FinishOne(gui);
        ExpectActiveCount(gui, 2);
        FinishOne(gui);
        ExpectActiveCount(gui, 1);
        FinishOne(gui);
        Expect(gui.m_craftTimer < 0 && GetCraftingCount() == 1 && GetEffectiveCraftingCount(gui) == 1,
            "A finished batch leaves one as the next editable quantity");

        gui = BeginRequest(4);
        gui.OnStart = () => { };
        StartRequest(gui);
        UpdateCraftingQueueLifecycle(gui);
        TryContinueCraftingQueue(gui);
        Expect(gui.Starts == 1 && GetCraftingCount() == 4, "Refusing to start the first timer preserves the requested quantity");

        gui = BeginRequest(4);
        StartRequest(gui);
        gui.m_craftTimer = -1; // Native DoCrafting returned early, without its success callback.
        UpdateCraftingQueueLifecycle(gui);
        TryContinueCraftingQueue(gui);
        Expect(gui.Starts == 1 && GetCraftingCount() == 4, "An unsuccessful timer cannot spend the input count or start another item");

        gui = BeginRequest(4);
        StartRequest(gui);
        Player.m_localPlayer.InventoryItems = 0;
        FinishOne(gui);
        Expect(gui.Starts == 1 && GetCraftingCount() == 3 && GetEffectiveCraftingCount(gui) == 3,
            "Running out of materials leaves the unmade quantity editable");

        gui = BeginRequest(4);
        StartRequest(gui);
        gui.m_craftVariant++;
        ObserveSuccessfulCraft(gui);
        Expect(GetCraftingCount() == 4, "A successful craft for a different variant cannot spend this request");

        gui = BeginRequest(4, shift: true);
        StartRequest(gui);
        ModifierHeld = false;
        ExpectActiveCount(gui, 5);
        ClearCraftingQueue();
        gui.m_craftTimer = -1;
        TryContinueCraftingQueue(gui);
        Expect(gui.Starts == 1 && GetCraftingCount() == 5, "Canceling native Shift crafting keeps the whole uncompleted batch");
        gui = BeginRequest(4, shift: true);
        StartRequest(gui);
        ModifierHeld = false;
        FinishOne(gui);
        Expect(gui.Starts == 1 && gui.m_multiCraftAmount == 5 && GetCraftingCount() == 1,
            "Shift completes its native quantity in one timer and resets the editable input to one");

        gui = BeginRequest(4);
        gui.StartAsMulti = true; // Native touch long-press resolves bulk mode after the queue's prepare hook.
        StartRequest(gui);
        ExpectActiveCount(gui, 5);
        FinishOne(gui);
        Expect(gui.Starts == 1 && GetCraftingCount() == 1, "Touch bulk replaces the provisional queue of individual crafts");

        gui = BeginRequest(4);
        gui.Tab.Kind = CraftingTabAdapterKind.JewelcraftingSocket;
        PrepareCraftingQueue(gui);
        StartRequest(gui);
        ObserveSuccessfulCraft(gui);
        Expect(GetCraftingCount() == 4 && !CraftingQueue.TracksRemainingCount, "An external crafting tab cannot spend an ordinary request");
    }
}
public sealed class TestLog
{
    public readonly List<string> Messages = new();
    public void LogWarning(object message) => Messages.Add(message.ToString()!);
}
public sealed class CountInput
{
    public string text = "1";
    public void SetTextWithoutNotify(string value) => text = value;
}
public static class Mathf
{
    public static int Max(int a, int b) => Math.Max(a, b);
    public static int Clamp(int value, int min, int max) => Math.Clamp(value, min, max);
}
public enum CraftingTabAdapterKind { Vanilla, JewelcraftingSocket }
public struct CraftingTabAdapterState { public CraftingTabAdapterKind Kind; public bool IsUpgradeTab; }
public static class InventoryGuiCraftingQuantityCommitPatch { public static bool Ready = true; }
public class GameObject { }
public class Component { public GameObject gameObject = new(); }
public class ItemDrop : Component { public class ItemData { public object m_shared = new(); } }
public sealed class Recipe
{
    public bool m_requireOnlyOneIngredient;
    public ItemDrop m_item = new();
    public int AmountCalls, IngredientSelections, OutputAmount = 1;
    public Exception? Failure;
    public int GetAmount(int quality, out int need, out ItemData singleReqItem, int multiplier)
    {
        AmountCalls++;
        need = 0;
        singleReqItem = null!;
        if (Failure != null) throw Failure;
        if (m_requireOnlyOneIngredient)
        {
            IngredientSelections++;
            if (Player.m_localPlayer.InventoryItems + Player.m_localPlayer.ChestItems == 0)
                throw new NullReferenceException("Native Recipe.GetAmount requires an actual selected ingredient");
            singleReqItem = new ItemData();
        }
        return OutputAmount * multiplier;
    }
    public CraftingStation GetRequiredStation(int quality) => null!;
    public int GetRequiredStationLevel(int quality) => 1;
}
public sealed class CraftingStation
{
    public string m_name = "station";
    public int GetLevel() => 1;
    public bool CheckUsable(Player player, bool showMessage) => true;
}
public sealed class Player
{
    public static Player m_localPlayer = null!;
    public int InventoryItems = 1, ChestItems, RequirementCalls;
    public bool NoCost, RequirementsAllowed = true;
    public Exception? Failure;
    public Inventory Inventory = new();
    public bool NoCostCheat() => NoCost;
    public bool HaveRequirements(Recipe recipe, bool discover, int quality, int amount)
    {
        RequirementCalls++;
        if (Failure != null) throw Failure;
        return RequirementsAllowed && InventoryItems + ChestItems >= amount;
    }
    public Inventory GetInventory() => Inventory;
    public CraftingStation GetCurrentCraftingStation() => null!;
}
public sealed class Inventory
{
    public bool HasSpace = true;
    public int LastAmount;
    public Exception? Failure;
    public bool CanAddItem(GameObject item, int amount)
    {
        LastAmount = amount;
        if (Failure != null) throw Failure;
        return HasSpace;
    }
}
public enum GlobalKeys { NoCraftCost }
public sealed class ZoneSystem
{
    public static ZoneSystem instance = null!;
    public bool NoCost;
    public bool GetGlobalKey(GlobalKeys key) => NoCost;
}
public sealed class InventoryGui
{
    public sealed class Pair { public Recipe Recipe = null!; public ItemData? ItemData; }
    public Pair m_selectedRecipe = new();
    public CraftingTabAdapterState Tab;
    public Recipe? m_craftRecipe;
    public ItemData? m_craftUpgradeItem;
    public bool StartAsMulti;
    public int m_selectedVariant, m_craftVariant, m_multiCraftAmount = 66, Starts;
    public float m_craftTimer = -1;
    public bool m_multiCrafting;
    public Action? OnStart;
    public void OnCraftPressed()
    {
        Starts++;
        m_craftRecipe = m_selectedRecipe.Recipe;
        m_craftUpgradeItem = m_selectedRecipe.ItemData;
        m_craftVariant = m_selectedVariant;
        m_multiCrafting = StartAsMulti;
        if (OnStart != null) OnStart();
        else m_craftTimer = 0;
    }
}
""";
}
