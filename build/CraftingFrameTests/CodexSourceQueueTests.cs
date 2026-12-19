using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

internal static class CodexSourceQueueTests
{
    internal static void Run()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "EncyclopediaPageBrowse.cs"))) root = root.Parent;
        if (root == null) throw new DirectoryNotFoundException("InventorySlots checkout");
        var page = CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(root.FullName, "EncyclopediaPageBrowse.cs"))).GetRoot();
        var members = page.DescendantNodes().OfType<ClassDeclarationSyntax>().Single(c => c.Identifier.ValueText == "EncyclopediaPage").Members;
        string production = string.Concat(members.Where(m =>
            m is ClassDeclarationSyntax type && type.Identifier.ValueText == "SourceQueue" ||
            m is MethodDeclarationSyntax method && method.Identifier.ValueText is "BuildResults" or "ContinueSourceSearch" or "CompareSources" or
                "CountSource" or "UpdateSourceChoices" or "GetSourceLabel" or "GetOutputGroups" or "AdjustSourceGroups" or "PrioritizeVisibleSources" ||
            m is PropertyDeclarationSyntax property && property.Identifier.ValueText == "WaitingForSources" ||
            m is FieldDeclarationSyntax field && field.Declaration.Variables.Any(v => v.Identifier.ValueText is
                "_selectedSource" or "_sourceChoices" or "_sourceCounts" or "_railSources" or "_sourceViewport" or "_duplicateSourceNames" or
                "_sourceWorkFrame" or "_sourcePreviewChanged" or "_availableSourceGroups" or "_sourceGroupCounts")));
        var picker = CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(root.FullName, "EncyclopediaPageSourcePicker.cs"))).GetRoot();
        var measure = picker.DescendantNodes().OfType<MethodDeclarationSyntax>().Single(m => m.Identifier.ValueText == "Draw")
            .DescendantNodes().OfType<IfStatementSyntax>().Single(s => s.Statement.ToString().Contains("GetPreferredValues"));
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Select(path => MetadataReference.CreateFromFile(path));
        var compilation = CSharpCompilation.Create("CodexSourceQueueRegression", new[] {
            CSharpSyntaxTree.ParseText(Host.Replace("/* production */", production).Replace("/* measure */", measure.ToFullString())),
            CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(root.FullName, "EncyclopediaSearch.cs")))
        }, references, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var stream = new MemoryStream();
        var result = compilation.Emit(stream);
        if (!result.Success) throw new Exception(string.Join("\n", result.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)));
        try { Assembly.Load(stream.ToArray()).GetType("QueueHost")!.GetMethod("Run")!.Invoke(null, null); }
        catch (TargetInvocationException error) { throw error.InnerException!; }
    }

    private const string Host = """
using System;
using System.Collections.Generic;
using System.Linq;
using InventorySlots;
public sealed class QueueHost
{
    /* production */
    private bool ListByMod, IsDetail, _returningToRows, _resultsDirty, _gridDirty;
    private int _topRow, LastRow, ListGroupOrTier;
    private const int Columns = 1;
    private int Capacity = 8;
    private sealed class Picker
    {
        public bool HasOpened;
        public bool IsOpen { get; private set; }
        public void Open() => HasOpened = IsOpen = true;
        public void Close() => IsOpen = false;
    }
    private readonly Picker _sourcePicker = new();
    private SourceRequests _sourceRequests => new SourceRequests(this);
    private sealed class SourceRequests(QueueHost host)
    {
        public void Reprioritize() { }
        public bool TryResolve(EncyclopediaItem item, ref object bundles)
        {
            if (host.BlockedReads.Contains(item.Id)) return false;
            if (item.SourceOwner == null) host.GetEncyclopediaSource(item, true, ref bundles);
            return true;
        }
    }
    private int? _kind;
    private string _query = "", _selectedGroup = "";
    private object _sourceBundles, _returnCheck;
    private sealed class Rows : Dictionary<string, Row>
    {
        public Row this[EncyclopediaItem item] => this[item.Id];
    }
    private readonly Rows _rows = new();
    private readonly List<Row> _results = new();
    private static readonly Dictionary<string, int> GroupBits = new()
    {
        ["favorite"] = 1, ["melee"] = 2, ["equipment"] = 4, ["food"] = 8, ["misc"] = 16
    };
    private readonly HashSet<string> Favorites = new();
    private readonly View _view = new();
    private sealed class View { public float RefreshAt = 100f; }
    private static class CodexSourceCache
    {
        public const string Unknown = "?";
        public static readonly Dictionary<string, string> Owners = new();
        public static bool IsReady = true;
        public static bool TryGetOwner(string id, out string owner) => Owners.TryGetValue(id, out owner);
        public static string OwnerName(string owner) => owner switch {
            Unknown => "",
            "" => "Valheim",
            "mod.lookalike" => "Other",
            _ => owner.Substring(4)
        };
    }
    private sealed class EncyclopediaItem {
        public string Id, SourceName, SourceOwner, Origin; public int Kind; public bool CheckedModOwner; public BrowserPrefabOwners PrefabOwners;
    }
    private readonly BrowserPrefabOwners Owners = new();
    private sealed class BrowserPrefabOwners {
        public int Calls;
        public void PrepareBulk() { if (Calls++ == 0) Time.realtimeSinceStartup += .002f; }
    }
    private sealed class Row {
        public EncyclopediaItem Item; public bool Favorite, Known; public string Group;
        public string DisplayedOwner, ChoiceOwner, CachedOwner; public bool InSourceChoices, CheckedCache;
        public int SourceQueueIndex = -1;
        public bool Matches(string[] names) => names.All(n => Item.Id.Contains(n, StringComparison.OrdinalIgnoreCase));
    }
    private static string EncyclopediaText(string key) => key switch {
        "all_sources" => "All mods", "unknown_mod" => "Unknown source", _ => key
    };
    private static class Time { public static int frameCount; public static float unscaledTime, realtimeSinceStartup; }
    private static class Mathf { public static int Clamp(int n, int min, int max) => Math.Clamp(n, min, max); }
    private static int CompareRows(Row a, Row b, int sort) => string.CompareOrdinal(a.Item.Id, b.Item.Id);
    private bool ManifestReady;
    private float LookupCost;
    private readonly List<string> Reads = new();
    private readonly HashSet<string> BlockedReads = new();
    private bool PrepareBrowserVanillaAssets() => ManifestReady;
    private void GetEncyclopediaSource(EncyclopediaItem item, bool checkVanilla, ref object bundles)
    {
        Reads.Add(item.Id);
        item.CheckedModOwner = true;
        if (checkVanilla || item.Origin != "Valheim")
        {
            item.SourceOwner = OwnerOf(item.Origin);
            item.SourceName = CodexSourceCache.OwnerName(item.SourceOwner) ?? "";
        }
        Time.realtimeSinceStartup += LookupCost;
    }
    private static string OwnerOf(string origin) => origin switch {
        "Valheim" => "", "" => CodexSourceCache.Unknown, _ => "mod." + origin
    };
    private static void Hint(string id, string origin) => CodexSourceCache.Owners[id] = OwnerOf(origin);
    private void Add(string id, string origin, int kind = 0, bool known = true, string group = "")
    {
        _rows.Add(id, new Row { Item = new EncyclopediaItem { Id = id, Origin = origin, Kind = kind, PrefabOwners = Owners }, Known = known, Group = group });
    }
    private void Tick() { Time.frameCount++; ContinueSourceSearch(); }
    private static void Check(bool condition, string name) { if (!condition) throw new Exception("Codex source queue: " + name); }
    private sealed class Label
    {
        public string text = "";
        public object font = new();
        public float fontSize = 14;
        public int Calls;
        public (float x, float y) GetPreferredValues(string text) { Calls++; return (text.Length * fontSize, fontSize); }
    }
    private static void CheckMeasurements()
    {
        var label = new Label();
        int _uiLocalizationVersion = 1;
        (object Font, float FontSize, int Language, float TextWidth) row = default;
        float Width(string name)
        {
            /* measure */
            return row.TextWidth;
        }
        Check(Width("Valheim") == 98 && Width("Valheim") == 98 && label.Calls == 1, "same row reuses measured width");
        Check(Width("New") == 42 && label.Calls == 2, "recycled row measures its new name");
        label.fontSize = 16;
        Check(Width("New") == 48 && label.Calls == 3, "changed label size invalidates width");
        label.font = new object();
        Width("New");
        _uiLocalizationVersion++;
        Width("New"); Width("New");
        Check(label.Calls == 5, "changed font or language remeasures once");
        Console.WriteLine("Codex picker measurements passed (reuse, row changes, font, size and language).");
    }
    public static void Run()
    {
        CheckMeasurements();
        new QueueHost().CheckQueue();
        new QueueHost().CheckWarm();
        new QueueHost().CheckPicker();
        new QueueHost().CheckSourceGroups();
        new QueueHost().CheckUnverifiedSourceGroups();
        new QueueHost().CheckSourceGroupPriority();
        new QueueHost().CheckViewportPriority();
        new QueueHost().CheckPickerCachePriority();
        new QueueHost().CheckPendingSort();
    }
    private void CheckPendingSort()
    {
        ListByMod = true; _kind = 0;
        Add("first pending", "Zulu");
        Add("later complete", "Valheim");
        Add("other page", "Other", kind: 1);
        BlockedReads.Add("first pending");
        ManifestReady = true;
        BuildResults(); Tick(); Tick();
        Check(Reads.SequenceEqual(new[] { "later complete" }) && WaitingForSources && _results.Count == 0 &&
            !_resultsDirty, "a cold list can look ahead without publishing a partial sort");
        _kind = 1;
        BuildResults(); Tick(); BuildResults();
        Check(!WaitingForSources && _results.Single().Item.Id == "other page" &&
            _sourceChoices.Single() == OwnerOf("Other"), "switching category discards the old publication order and counts");
        _kind = 0;
        BlockedReads.Clear();
        _view.RefreshAt = 100f;
        BuildResults(); Tick(); BuildResults();
        Check(_results.Select(r => r.Item.Id).SequenceEqual(new[] { "later complete", "first pending" }) &&
            _rows["first pending"].Item.SourceOwner == OwnerOf("Zulu") && Reads.Count(r => r == "later complete") == 1,
            "returning publishes corrected order and reuses previously verified entries");
    }
    private void CheckViewportPriority()
    {
        _kind = 0; Capacity = 2; LastRow = 10;
        for (int i = 39; i >= 0; i--) Add("priority " + i.ToString("D2"), "Valheim");
        Add("other tab piece", "Other", kind: 1);
        _topRow = 3;
        BuildResults();
        ManifestReady = true;
        Tick(); Tick();
        Check(Reads.Count == 0 && Owners.Calls == 0, "a plain grid does not inspect any prefab source or prepare the bulk index");
        _sourcePicker.Open();
        Tick(); Tick();
        Check(Reads.Take(2).SequenceEqual(new[] { "priority 03", "priority 04" }),
            "opening the picker checks the visible grid before offscreen entries");
        Check(Reads.Count == 12, "expanded picker takes a larger slice");
        _sourcePicker.Close();
        Tick();
        Check(Reads.Count == 16, "closing the picker continues with only the idle allowance");
        int count = Reads.Count;
        _topRow = 0;
        _sourcePicker.Open();
        Tick();
        Check(Reads.Skip(count).Take(2).SequenceEqual(new[] { "priority 00", "priority 01" }), "scrolling prioritizes the new viewport");
        _sourcePicker.Close();
        for (int i = 0; i < 9; i++) Tick();
        Check(Reads.Count == 40 && Reads.Distinct().Count() == 40 && !Reads.Contains("other tab piece"),
            "the picker covers exactly the active kind, without scanning other tabs");
        Console.WriteLine("Codex source demand passed (first use, scrolling, idle completion and active kind).");
    }
    private void CheckPickerCachePriority()
    {
        Capacity = 1;
        _kind = 0;
        Add("aaa cached visible", "Replacement");
        Hint("aaa cached visible", "Removed Owner");
        Add("bbb vanilla", "Valheim");
        Hint("bbb vanilla", "Valheim");
        Add("zzz new", "New Owner");
        Add("hidden new", "Secret", known: false);
        ManifestReady = true;
        BuildResults();
        Check(_sourceChoices.SequenceEqual(new[] { "", "mod.Removed Owner" }) && Reads.Count == 0,
            "picker shows valid hints without launching live checks");
        _sourcePicker.Open();
        Tick(); Tick();
        Check(Reads.SequenceEqual(new[] { "zzz new" }) && _sourceChoices.Contains("mod.New Owner"),
            "offscreen cache miss wins over visible cached vanilla and mod entries");
        _sourcePicker.Close();
        IsDetail = true; Tick();
        Check(Reads.Count == 1, "a detail page suspends picker warming");
        IsDetail = false; Tick();
        Check(Reads.Count == 3 && _sourceChoices.SequenceEqual(new[] { "", "mod.New Owner", "mod.Replacement" }),
            "idle checks correct stale hints without including undiscovered entries");
        _sourcePicker.Open(); Tick(); BuildResults(); Tick();
        Check(Reads.Count == 3, "reopening and refreshing reuse live owners");

        _selectedSource = "mod.Replacement";
        _query = "filter";
        Add("filter visible", "Replacement");
        Hint("filter visible", "Replacement");
        Add("outside query", "Missing Choice");
        BuildResults(); Tick();
        Check(Reads.Last() == "outside query" && _sourceChoices.Contains("mod.Missing Choice") &&
            _results.Single().Item.Id == "filter visible", "picker misses precede cached grid checks without changing the query");
        Tick();
        Check(Reads.Last() == "filter visible", "grid hints still get verified");
        Console.WriteLine("Codex picker priority passed (partial cache, stale owners, filtered grid and reopening).");
    }
    private void CheckSourceGroups()
    {
        _kind = 0;
        _selectedSource = OwnerOf("Forge");
        Add("iron sword", "Forge", group: "melee");
        Add("iron cap", "Forge", group: "equipment");
        Add("stew", "Forge", group: "food");
        Add("iron scraps", "Other", group: "misc");
        Add("iron ore", "Valheim", group: "misc");
        Add("undiscovered charm", "Forge", known: false, group: "misc");
        Add("forge workbench", "Forge", kind: 1);
        foreach (var row in _rows.Values)
            row.Item.SourceOwner = OwnerOf(row.Item.Origin);
        Favorites.Add("iron cap");
        Favorites.Add("forge workbench");
        int gear = GroupBits["melee"] | GroupBits["equipment"];
        int favorite = GroupBits["favorite"];
        BuildResults();
        Check(_availableSourceGroups == (gear | favorite | GroupBits["food"]),
            "the source shows only categories of its known prefabs in this tab");
        _query = "iron";
        _selectedGroup = "equipment";
        BuildResults();
        Check(_results.Single().Item.Id == "iron cap" && _availableSourceGroups == (gear | favorite),
            "applying the equipment category keeps other valid category buttons and respects the search text");
        _selectedGroup = "favorite";
        BuildResults();
        Check(_results.Single().Item.Id == "iron cap" && _availableSourceGroups == (gear | favorite),
            "a favorite can contribute both its item category and Favorites");
        Favorites.Remove("iron cap");
        BuildResults();
        Check(_availableSourceGroups == gear && _selectedGroup == "" && _results.Count == 2,
            "removing the last matching favorite clears an unusable active category and keeps the source and query");
        _selectedGroup = "melee";
        _selectedSource = OwnerOf("Other");
        BuildResults();
        Check(_selectedGroup == "" && _availableSourceGroups == GroupBits["misc"] && _results.Single().Item.Id == "iron scraps",
            "switching to a source without the old category opens its matching results directly");
        _selectedSource = OwnerOf("Forge");
        _query = "an unmatched name";
        BuildResults();
        Check(_results.Count == 0 && _availableSourceGroups == 0, "an empty search leaves no valid category");
        _query = ""; _kind = 1;
        BuildResults();
        Check(_availableSourceGroups == favorite && _results.Single().Item.Id == "forge workbench",
            "a favorited piece only enables Favorites on the Pieces tab");
        _selectedSource = null;
        BuildResults();
        Check(_availableSourceGroups == -1, "clearing the source restores the ordinary category rail");
        Console.WriteLine("Codex source category rail passed (typed names, available siblings, favorites, prefab kind and source changes).");
    }

    private void CheckUnverifiedSourceGroups()
    {
        _selectedSource = OwnerOf("Rail Mod");
        _selectedGroup = "melee";
        Add("rail sword", "Rail Mod", group: "melee");
        Add("rail berry", "Rail Mod", group: "food");
        Add("rail leather", "Outsider", group: "misc");
        Add("rail helm", "Outsider", group: "equipment");
        Add("rail cape", "Rail Mod", group: "equipment");
        Hint("rail berry", "Rail Mod");
        Hint("rail leather", "Rail Mod");
        Hint("rail helm", "Rail Mod");
        Hint("rail cape", "Rail Mod");
        BuildResults();
        Check(_selectedGroup == "melee" && _results.Count == 0 &&
            _availableSourceGroups == (GroupBits["food"] | GroupBits["misc"] | GroupBits["equipment"]),
            "pending ownership preserves the active filter without showing an unverified category");
        ManifestReady = true;
        for (int i = 0; i < 12; ++i)
        {
            Tick();
            if (_resultsDirty) { BuildResults(); _view.RefreshAt = 100f; }
        }
        Check(_selectedGroup == "melee" && _results.Single().Item.Id == "rail sword" &&
            _availableSourceGroups == (GroupBits["melee"] | GroupBits["food"] | GroupBits["equipment"]),
            "live attribution removes the last stale member of a category and retains categories with another valid member");
        Console.WriteLine("Codex source category verification passed (pending selection, cached categories and corrected ownership).");
    }
    private void CheckSourceGroupPriority()
    {
        _selectedSource = OwnerOf("Cold Mod");
        _selectedGroup = "melee";
        for (int i = 0; i < 60; ++i)
            Add("cold sibling " + i, "Cold Mod", group: i == 59 ? "equipment" : "food");
        Add("cold sword", "Cold Mod", group: "melee");
        BuildResults();
        Check(WaitingForSources && _results.Count == 0, "a cold category waits for its own candidate");
        ManifestReady = true;
        Tick(); // The bulk prefab index consumes this tick's time budget.
        Tick();
        Check(Reads.SequenceEqual(new[] { "cold sword" }) && !WaitingForSources && _resultsDirty,
            "the selected category can publish its verified result before querying any of its sixty siblings");
        BuildResults();
        _view.RefreshAt = 100f;
        Check(_results.Single().Item.Id == "cold sword" && _availableSourceGroups == GroupBits["melee"],
            "the first grid result is immediately usable while sibling categories are still unverified");
        Tick();
        Check(Reads.Count == 5 && !_resultsDirty && _availableSourceGroups == (GroupBits["melee"] | GroupBits["food"]),
            "the first background slice reveals a matching sibling category without rebuilding the grid or waiting for all sixty owners");
        for (int i = 0; i < 32; ++i)
        {
            Tick();
            if (_resultsDirty) { BuildResults(); _view.RefreshAt = 100f; }
        }
        Check(Reads.Distinct().Count() == 61 && _results.Single().Item.Id == "cold sword" &&
            _availableSourceGroups == (GroupBits["melee"] | GroupBits["food"] | GroupBits["equipment"]),
            "background verification completes the sibling buttons without changing the selected result");
        Console.WriteLine("Codex source category priority passed (one immediately verified result, sixty background siblings).");
    }
    private void CheckPicker()
    {
        _kind = 0;
        _selectedSource = OwnerOf("Other");
        _query = "sword";
        Add("base sword", "Valheim");
        Add("other sword", "Other");
        Add("other shield", "Other");
        Add("lookalike sword", "lookalike");
        Add("unidentified sword", "");
        Add("hidden sword", "Secret", known: false);
        Add("world sword", "World Mod", kind: 1);
        foreach (var row in _rows.Values.Where(r => r.Item.Origin.Length != 0))
            Hint(row.Item.Id, row.Item.Origin);
        BuildResults();
        Check(_results.Single().Item.Id == "other sword", "source GUID and name search both apply under group/tier sorting");
        Check(_sourceChoices.SequenceEqual(new[] { "", "mod.Other", "mod.lookalike" }) &&
            GetSourceLabel("mod.Other") != GetSourceLabel("mod.lookalike"),
            "the picker lists only sources for visible prefabs and distinguishes identically named mods");
        int version = _sourceChoicesVersion;
        _query = "no such entry";
        BuildResults();
        Check(_sourceChoicesVersion == version && _results.Count == 0,
            "the typed text can narrow results without removing source choices or rebuilding their order");
        _query = "sword";
        _selectedSource = CodexSourceCache.Unknown;
        BuildResults();
        Check(_results.Count == 0 && !_sourceChoices.Contains(CodexSourceCache.Unknown),
            "an unverified cache miss cannot be selected as a known unknown");
        ManifestReady = true;
        for (int i = 0; i < 8; ++i) { Tick(); if (_resultsDirty) { BuildResults(); _view.RefreshAt = 100f; } }
        Check(_results.Single().Item.Id == "unidentified sword" && _sourceChoices.Last() == CodexSourceCache.Unknown,
            "a verified unknown is listed last and matches only that filter");
        _selectedSource = null;
        BuildResults();
        Check(_results.Count == 4 && _query == "sword",
            "clearing the selected source preserves the typed text and restores all matching visible entries");
        Console.WriteLine("Codex source picker passed (exact source, name collisions, visibility, independent text and unknown).");
    }
    private void CheckWarm()
    {
        CodexSourceCache.IsReady = false;
        ListByMod = true;
        LastRow = 5;
        Add("a", "Zulu"); Add("b", "Valheim"); Add("c", "Other"); Add("d", "Other"); Add("e", "Alpha"); Add("f", "");
        Add("unknown-to-character", "Valheim", known: false);
        Hint("a", "Valheim");
        Hint("b", "Valheim");
        Hint("c", "Other");
        Hint("unknown-to-character", "Secret");
        Hint("removed-prefab", "Removed");
        BuildResults();
        Check(WaitingForSources && _results.Count == 0, "a pending async disk read cannot publish an empty provisional order");
        CodexSourceCache.IsReady = true;
        Tick();
        Check(_resultsDirty && Reads.Count == 0, "newly loaded file schedules the warm grid before reading live owners");
        BuildResults();
        Check(!WaitingForSources && _results.Select(r => r.Item.Id).SequenceEqual(new[] { "a", "b", "c", "d", "e", "f" }),
            "warm first frame uses cached sources for current visible prefabs and sorts misses last");
        Check(_results[0].DisplayedOwner == "" && _results[0].Item.SourceOwner == null,
            "snapshot labels are distinct from authoritative ownership");
        _selectedSource = OwnerOf("Other");
        BuildResults();
        Check(!WaitingForSources && _results.Single().Item.Id == "c" && Reads.Count == 0,
            "selecting a source opens warm matches immediately and excludes undecided prefabs");
        _selectedSource = null;
        BuildResults();
        Check(!WaitingForSources && _results.Count == 6 && Reads.Count == 0,
            "clearing the mod search immediately restores the cached preview");
        _topRow = 1; // b is the first visible item
        ManifestReady = true;
        _view.RefreshAt = 100f;
        Tick(); Tick();
        Check(Reads.SequenceEqual(new[] { "d", "e", "f" }) && !_resultsDirty && _results[0].DisplayedOwner == "",
            "a warm grid discovers missing owners first and keeps its painted order until verification finishes");
        Tick();
        Check(Reads.Skip(3).SequenceEqual(new[] { "b", "c", "a" }) && _resultsDirty && _view.RefreshAt == 0f,
            "verification prioritizes visible cached entries and requests one corrected layout");
        BuildResults(keepScrollAnchor: _sourcePreviewChanged);
        Check(_topRow == 0 && _results.Select(r => r.Item.Id).SequenceEqual(new[] { "b", "e", "c", "d", "a", "f" }) &&
            _results[4].DisplayedOwner == OwnerOf("Zulu"), "live owner wins and the old first visible prefab remains in view");
        Add("z", "Other");
        Hint("z", "Valheim");
        _selectedSource = OwnerOf("Valheim");
        BuildResults();
        Check(!WaitingForSources && _results.Select(r => r.Item.Id).SequenceEqual(new[] { "b", "z" }),
            "the picker immediately uses warm vanilla matches");
        _view.RefreshAt = 100f;
        Tick(); BuildResults();
        Check(_results.Single().Item.Id == "b", "live verification removes a stale match from the selected source");
        Console.WriteLine("Codex warm source order passed (async load, misses, batched corrections, scroll anchor and warm filtering).");
    }
    private void CheckQueue()
    {
        for (int i = 0; i < 30; i++) Add("item" + i, "Valheim");
        Add("pieceZ", "ZMod", 1, group: "build");
        Add("pieceA", "Valheim", 1, group: "build");
        Add("pieceHidden", "HiddenMod", 1, false, "build");
        Add("pieceOther", "OtherMod", 1, group: "other");
        _kind = 0;
        _sourcePicker.Open();
        BuildResults();
        Check(_results.Count == 30 && !WaitingForSources, "group list published while sources are cold");
        ContinueSourceSearch();
        Tick();
        ManifestReady = true;
        ContinueSourceSearch();
        Check(Reads.Count == 0 && Owners.Calls == 0, "first frame and deferred manifest slice did not read sources");
        Tick();
        Check(Reads.Count == 0 && Owners.Calls == 1, "bulk preparation that spends the frame budget defers individual reads");
        Tick();
        ContinueSourceSearch();
        Check(Reads.Count == 12, "only one boosted batch per frame");
        LookupCost = .00045f;
        Tick();
        Check(Reads.Count == 14, "elapsed-time budget stops the boosted batch");
        _sourcePicker.Close();
        Tick();
        Check(Reads.Count == 15, "elapsed-time budget stops an idle batch");
        LookupCost = 0f;
        ListByMod = true;
        _kind = 1; _selectedGroup = "build";
        BuildResults();
        Check(WaitingForSources && _results.Count == 0, "mod view waits for a stable block");
        ContinueSourceSearch();
        Check(Reads.Count == 15, "query change did not perform immediate source work");
        Tick();
        Check(Reads.Skip(15).SequenceEqual(new[] { "pieceZ", "pieceA" }), "visible filtered candidates preempt background work");
        Check(_resultsDirty && _view.RefreshAt == 0 && !WaitingForSources, "foreground completion requests a redraw");
        BuildResults();
        Check(_results.Select(r => r.Item.Id).SequenceEqual(new[] { "pieceA", "pieceZ" }), "complete vanilla-first mod order");
        _selectedSource = OwnerOf("OtherMod"); _query = "piece"; _selectedGroup = ""; ListByMod = false;
        BuildResults();
        Tick();
        Check(Reads.Last() == "pieceOther" && !WaitingForSources, "selected mod matches the current category");
        BuildResults();
        Check(_results.Count == 1 && _results[0].Item.Id == "pieceOther", "source search applies to matching names");
        _query = ""; _selectedSource = null; _kind = null; _view.RefreshAt = 100f; ManifestReady = true;
        BuildResults();
        IsDetail = true; Tick();
        IsDetail = false; _returnCheck = new object(); Tick();
        _returnCheck = null; _view.RefreshAt = 0f; Tick();
        Check(Reads.Count == 18, "detail, row validation and pending refresh defer idle work");
        _view.RefreshAt = 100f;
        for (int i = 0; i < 12; i++) Tick();
        Check(Reads.Count == 33 && Reads.Distinct().Count() == 33 && !_resultsDirty && _view.RefreshAt == 100f,
            "background completion visits each visible entry once without scheduling a redraw");
        Console.WriteLine("Codex source queue passed (idle budgets, manifest gating, filtered priority and stable publication).");
    }
}
""";
}
