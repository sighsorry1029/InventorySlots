using BepInEx;
using BepInEx.Bootstrap;
using InventorySlots;

internal static class CodexSourceCacheTests
{
    internal static string CurrentTestDirectory { get; set; } = "";

    internal static void Run()
    {
        CheckScopes();
        var directory = Directory.CreateTempSubdirectory("InventorySlots-CodexCache-");
        try
        {
            CheckRetention(directory.FullName);
            CheckColdAndWarm(Path.Combine(directory.FullName, "sources.cache"));
            CheckLegacyHints(Path.Combine(directory.FullName, "previous-build.cache"));
            CheckPluginChange(directory.FullName);
            CheckConcurrentSessions(Path.Combine(directory.FullName, "shared.cache"));
            CheckDamagedFile(Path.Combine(directory.FullName, "damaged.cache"));
            CheckUnwritableLocation(directory.FullName);
        }
        finally
        {
            directory.Delete(true);
        }
        Console.WriteLine("Codex source disk cache: cold and warm starts, previous-build hints, verified replacements, isolation and I/O recovery passed.");
    }

    private static void CheckScopes()
    {
        string Config(string profile) => Path.Combine(Path.GetTempPath(), profile, "BepInEx", "config");
        string Plugins(string profile) => Path.Combine(Path.GetTempPath(), profile, "BepInEx", "plugins");
        string a = CodexSourceCache.ProfileKey(Config("A"), Plugins("A"));
        Check(a == CodexSourceCache.ProfileKey(Config("A"), Plugins("A")), "same profile path");
        Check(a != CodexSourceCache.ProfileKey(Config("B"), Plugins("B")), "isolated mod-manager profiles");
    }

    private static CodexSourceStore Open(string path, string gameVersion = "1.0.31") => new(path, gameVersion, _ => { });

    private static void Ready(CodexSourceStore store) =>
        Check(SpinWait.SpinUntil(() => store.IsReady, TimeSpan.FromSeconds(5)), "disk load did not complete");

    private static void Source(CodexSourceStore store, string id, string? expected)
    {
        bool found = store.TryGetOwner(id, out string owner);
        Check(expected == null ? !found : found && owner == expected, $"unexpected disk source for {id}, expected '{expected ?? "(missing)"}'");
    }

    private static void CheckRetention(string directory)
    {
        string Profile(char c) => Path.Combine(directory, new string(c, 64) + ".bin");
        string live = Profile('A'), stale = Profile('B'), busy = Profile('C'), recent = Profile('D');
        string temp = stale + "." + Guid.NewGuid().ToString("N") + ".tmp";
        string unrelated = Path.Combine(directory, "other.bin");
        var first = Open(live);
        first.Record("Wood", "");
        first.Finish();
        foreach (var path in new[] { stale, busy, recent, temp, unrelated }) File.Copy(live, path);
        foreach (var path in new[] { live, stale, busy, temp, unrelated })
            File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddDays(-95));
        string key = Path.DirectorySeparatorChar == '\\' ? busy.ToUpperInvariant() : busy;
        using var mutex = new Mutex(true, "InventorySlots-Codex-" + CodexSourceCache.Digest(key));
        try
        {
            var warm = Open(live);
            warm.Finish();
            Source(warm, "Wood", "");
            Check(File.GetLastWriteTimeUtc(live) > DateTime.UtcNow.AddDays(-1), "valid cache touched");
            Check(!File.Exists(stale) && !File.Exists(temp), "expired cache and temp pruned");
            Check(File.Exists(busy) && File.Exists(recent) && File.Exists(unrelated), "busy, recent and unrelated files preserved");
        }
        finally { mutex.ReleaseMutex(); }
    }

    private static void CheckColdAndWarm(string path)
    {
        var first = Open(path);
        Ready(first);
        Source(first, "Wood", null);
        first.Record("Wood", "");
        first.Record("Modded", "com.example.mod");
        first.Record("발헤임_item-variant", "com.example.mod");
        first.Finish();

        var warm = Open(path);
        Ready(warm);
        Source(warm, "Wood", "");
        Source(warm, "Modded", "com.example.mod");
        Source(warm, "발헤임_item-variant", "com.example.mod");
        Source(warm, "wood", null);
        warm.Finish();

        var changed = Open(path);
        // A live verification can run while the worker is still reading the old file.
        changed.Record("Wood", "com.example.replacement");
        changed.Record("Modded", null);
        changed.Record("NewObject", "");
        changed.Finish();
        var reopened = Open(path);
        Ready(reopened);
        Source(reopened, "Wood", "com.example.replacement");
        Source(reopened, "Modded", null);
        Source(reopened, "NewObject", "");
        Source(reopened, "발헤임_item-variant", "com.example.mod");
        reopened.Finish();
    }

    private static void CheckLegacyHints(string path)
    {
        // An installed profile can already have a CDS1 cache from before the update.
        using (var writer = new BinaryWriter(File.Create(path)))
        {
            void Field(string value)
            {
                byte[] bytes = System.Text.Encoding.UTF8.GetBytes(value);
                writer.Write(checked((ushort)bytes.Length));
                writer.Write(bytes);
            }
            writer.Write("CDS1"u8);
            Field(new string('A', 64));
            var records = new[] { ("Wood", ""), ("Modded", "com.example.mod") };
            writer.Write(records.Length);
            foreach (var (id, owner) in records)
            {
                Field(id);
                Field(owner);
            }
        }

        var migration = Open(path);
        Ready(migration);
        Source(migration, "Wood", "");
        Source(migration, "Modded", "com.example.mod");
        migration.Finish();

        var sameGame = Open(path);
        Ready(sameGame);
        Source(sameGame, "Modded", "com.example.mod");
        sameGame.Finish();
        var nextGame = Open(path, "1.0.32");
        Ready(nextGame);
        Source(nextGame, "Wood", null);
        Source(nextGame, "Modded", null);
        nextGame.Finish();
    }

    private static void CheckPluginChange(string directory)
    {
        var kept = new BepInPlugin("Kept");
        var removed = new BepInPlugin("Removed");
        void Start()
        {
            CodexSourceCache.Start();
            Check(SpinWait.SpinUntil(() => CodexSourceCache.IsReady, TimeSpan.FromSeconds(5)), "profile cache load timed out");
        }
        try
        {
            CurrentTestDirectory = directory;
            Chainloader.PluginInfos.Add(kept.GUID, new() { Metadata = kept });
            Chainloader.PluginInfos.Add(removed.GUID, new() { Metadata = removed });
            Start();
            CodexSourceCache.Record("Wood", "");
            CodexSourceCache.Record("KeptItem", kept.GUID);
            CodexSourceCache.Record("RemovedItem", removed.GUID);
            CodexSourceCache.Finish();

            Chainloader.PluginInfos.Remove(removed.GUID);
            Start();
            Check(CodexSourceCache.TryGetOwner("Wood", out var owner) && owner == "" &&
                CodexSourceCache.OwnerName(owner) == "Valheim", "vanilla preview survives a mod change");
            Check(CodexSourceCache.TryGetOwner("KeptItem", out owner) && owner == kept.GUID &&
                CodexSourceCache.OwnerName(owner) == kept.Name, "installed mod preview survives a mod change");
            Check(!CodexSourceCache.TryGetOwner("RemovedItem", out _), "absent mod has no displayed owner hint");
            CodexSourceCache.Record("KeptItem", "");
            CodexSourceCache.Record("RemovedItem", null);
            CodexSourceCache.Finish();

            Chainloader.PluginInfos.Add(removed.GUID, new() { Metadata = removed });
            Start();
            Check(CodexSourceCache.TryGetOwner("KeptItem", out owner) && owner == "", "verified owner correction persists");
            Check(!CodexSourceCache.TryGetOwner("RemovedItem", out _), "withdrawn owner does not reappear when a mod returns");
        }
        finally
        {
            CodexSourceCache.Finish();
            CurrentTestDirectory = "";
            Chainloader.PluginInfos.Remove(kept.GUID);
            Chainloader.PluginInfos.Remove(removed.GUID);
        }
    }

    private static void CheckDamagedFile(string path)
    {
        var producer = Open(path);
        producer.Record("Wood", "");
        producer.Record("Modded", "com.example.mod");
        producer.Finish();
        byte[] bytes = File.ReadAllBytes(path);
        // Damage only the last entry. Even the fully readable prefix must be discarded.
        File.WriteAllBytes(path, bytes[..^1]);
        var damaged = Open(path);
        Ready(damaged);
        Source(damaged, "Wood", null);
        Source(damaged, "Modded", null);
        damaged.Record("Recovered", "com.example.mod");
        damaged.Finish();
        var repaired = Open(path);
        Ready(repaired);
        Source(repaired, "Recovered", "com.example.mod");
        repaired.Finish();
    }

    private static void CheckConcurrentSessions(string path)
    {
        var first = Open(path);
        var second = Open(path);
        Ready(first);
        Ready(second);
        first.Record("FromFirstSession", "");
        second.Record("FromSecondSession", "com.example.mod");
        Task.WaitAll(Task.Run(first.Finish), Task.Run(second.Finish));
        var joined = Open(path);
        Ready(joined);
        Source(joined, "FromFirstSession", "");
        Source(joined, "FromSecondSession", "com.example.mod");
        joined.Finish();
    }

    private static void CheckUnwritableLocation(string directory)
    {
        string occupied = Path.Combine(directory, "ordinary-file");
        File.WriteAllText(occupied, "untouched");
        var store = Open(Path.Combine(occupied, "no-subdirectory.cache"));
        Ready(store);
        store.Record("Wood", "");
        store.Finish();
        Check(File.ReadAllText(occupied) == "untouched", "unavailable cache directory preserves existing files");
    }

    private static void Check(bool result, string message)
    {
        if (!result) throw new InvalidOperationException("Codex source cache: " + message);
    }
}

public static class Version
{
    public static string GetVersionString() => "1.0-test";
}

public static class FileHelpers
{
    public enum FileSource { Local }
}

namespace BepInEx
{
    internal static class Paths
    {
        internal static string ConfigPath => Path.Combine(CodexSourceCacheTests.CurrentTestDirectory, "config");
        internal static string PluginPath => Path.Combine(CodexSourceCacheTests.CurrentTestDirectory, "plugins");
    }
}
