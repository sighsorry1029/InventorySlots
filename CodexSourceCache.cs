using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using BepInEx;
using BepInEx.Bootstrap;

namespace InventorySlots;

internal static class CodexSourceCache
{
    // BepInEx plugin GUIDs are nonempty and cannot contain '?'. The empty owner is vanilla on disk.
    internal const string Unknown = "?";
    private static CodexSourceStore? _store;
    private static readonly Dictionary<string, string> ModNames = new(StringComparer.Ordinal);

    // Capture Unity and BepInEx inputs on the main thread, after plugins have loaded.
    internal static void Start()
    {
        if (_store != null) return;
        try
        {
            foreach (var pair in Chainloader.PluginInfos)
                ModNames[pair.Key] = pair.Value.Metadata.Name;
            string savePath = Utils.GetSaveDataPath(FileHelpers.FileSource.Local);
            if (string.IsNullOrEmpty(savePath)) return;
            string profile = ProfileKey(Paths.ConfigPath, Paths.PluginPath);
            string path = Path.Combine(savePath, "InventorySlots", "CodexCache", profile + ".bin");
            _store = new CodexSourceStore(path, global::Version.GetVersionString(),
                error => InventorySlotsPlugin.Log.LogDebug("Codex source cache: " + error));
        }
        catch (Exception error) { InventorySlotsPlugin.Log.LogDebug("Codex source cache: " + error.Message); }
    }

    internal static bool IsReady => _store?.IsReady ?? true;

    internal static bool TryGetOwner(string id, out string owner)
    {
        owner = "";
        return _store != null && _store.TryGetOwner(id, out owner) && (owner.Length == 0 || ModNames.ContainsKey(owner));
    }

    internal static string OwnerName(string owner) => owner.Length == 0 ? "Valheim" :
        owner == Unknown ? "" : ModNames.TryGetValue(owner, out var name) ? name : owner;

    // Empty owner is verified vanilla. Null withdraws a previous hint.
    internal static void Record(string id, string? owner) => _store?.Record(id, owner);

    internal static void Finish()
    {
        _store?.Finish();
        _store = null;
        ModNames.Clear();
    }

    internal static string ProfileKey(string configPath, string pluginPath)
    {
        string Normalize(string path)
        {
            string full = Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            return Path.DirectorySeparatorChar == '\\' ? full.ToUpperInvariant() : full;
        }
        return Digest(Normalize(configPath) + "\0" + Normalize(pluginPath));
    }

    internal static string Digest(string value)
    {
        using var sha = SHA256.Create();
        return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(value))).Replace("-", "");
    }
}

internal sealed class CodexSourceStore
{
    private const int LegacyFormat = 0x31534443; // CDS1: combined game and plugin signature
    private const int Format = 0x32534443; // CDS2: game version
    private const int MaxFileSize = 32 * 1024 * 1024;
    private const int MaxFieldLength = 2048;
    private const int MaxRecords = 500000;
    private static readonly Encoding Utf8 = new UTF8Encoding(false, true);
    private readonly string _path, _gameVersion, _mutexName;
    private readonly Action<string> _report;
    private readonly object _gate = new();
    private readonly Task _load;
    private readonly TaskCompletionSource<bool> _closing = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private Dictionary<string, string> _owners = new(StringComparer.Ordinal);
    private Dictionary<string, string?> _pending = new(StringComparer.Ordinal);
    private Task? _writer;
    private bool _ready;
    private int _reportedError;

    internal CodexSourceStore(string path, string gameVersion, Action<string> report)
    {
        _path = Path.GetFullPath(path);
        _gameVersion = gameVersion;
        _report = report;
        _mutexName = MutexName(_path);
        _load = Task.Run(Load);
    }

    private static string MutexName(string path) => "InventorySlots-Codex-" + CodexSourceCache.Digest(Path.DirectorySeparatorChar == '\\' ? path.ToUpperInvariant() : path);

    // Only the hints are profile-specific. Old profiles can leave files in the same
    // local save folder. Respect the per-profile writer mutex even for orphan temps.
    private void Prune()
    {
        try
        {
            string directory = Path.GetDirectoryName(_path)!;
            if (!Directory.Exists(directory) ||
                (File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0 ||
                (File.GetAttributes(Path.GetDirectoryName(directory)!) & FileAttributes.ReparsePoint) != 0) return;
            var now = DateTime.UtcNow;
            foreach (string path in Directory.EnumerateFiles(directory))
            {
                var match = Regex.Match(Path.GetFileName(path), @"\A([A-Fa-f0-9]{64}\.bin)(\.[A-Fa-f0-9]{32}\.tmp)?\z");
                if (!match.Success) continue;
                var cutoff = now.AddDays(match.Groups[2].Success ? -1 : -90);
                try
                {
                    if (File.GetLastWriteTimeUtc(path) >= cutoff) continue;
                    using var mutex = new Mutex(false, MutexName(Path.Combine(directory, match.Groups[1].Value)));
                    try { if (!mutex.WaitOne(0)) continue; }
                    catch (AbandonedMutexException) { }
                    try
                    {
                        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0 &&
                            File.GetLastWriteTimeUtc(path) < cutoff) File.Delete(path);
                    }
                    finally { mutex.ReleaseMutex(); }
                }
                catch (Exception error) { Report(error); }
            }
        }
        catch (Exception error) { Report(error); }
    }

    internal bool IsReady { get { lock (_gate) return _ready; } }

    internal bool TryGetOwner(string id, out string owner)
    {
        lock (_gate) return _owners.TryGetValue(id, out owner!);
    }

    internal void Record(string id, string? owner)
    {
        if (string.IsNullOrEmpty(id) || id.Length > MaxFieldLength || owner?.Length > MaxFieldLength) return;
        lock (_gate)
        {
            if (_closing.Task.IsCompleted) return;
            bool found = _owners.TryGetValue(id, out string? current);
            if (found ? owner == current : owner == null && _ready) return;
            if (owner == null) _owners.Remove(id);
            else _owners[id] = owner;
            _pending[id] = owner;
            _writer ??= Task.Run(WriteLoop);
        }
    }

    private void Load()
    {
        var loaded = new Dictionary<string, string>(StringComparer.Ordinal);
        bool legacy = false;
        try { loaded = ReadFile(out legacy); }
        catch (Exception error) { Report(error); }
        lock (_gate)
        {
            Apply(loaded, _pending);
            _owners = loaded;
            _ready = true;
        }
        Prune();
        if (legacy)
        {
            // Publish the preview first. Tag the old file even when live checks find no changes.
            try { Save(null); }
            catch (Exception error) { Report(error); }
        }
    }

    private async Task WriteLoop()
    {
        await _load.ConfigureAwait(false);
        while (true)
        {
            await Task.WhenAny(Task.Delay(1500), _closing.Task).ConfigureAwait(false);
            Dictionary<string, string?> edits;
            lock (_gate)
            {
                edits = _pending;
                _pending = new(StringComparer.Ordinal);
            }
            try { Save(edits); }
            catch (Exception error)
            {
                Report(error);
                lock (_gate)
                {
                    foreach (var pair in edits)
                        if (!_pending.ContainsKey(pair.Key)) _pending.Add(pair.Key, pair.Value);
                    _writer = null;
                }
                return;
            }
            lock (_gate)
            {
                if (_pending.Count > 0) continue;
                _writer = null;
                return;
            }
        }
    }

    internal void Finish()
    {
        Task drain;
        lock (_gate)
        {
            _closing.TrySetResult(true);
            if (_writer == null && _pending.Count > 0) _writer = Task.Run(WriteLoop);
            drain = _writer ?? _load;
        }
        drain.GetAwaiter().GetResult();
    }

    private Dictionary<string, string> ReadFile(out bool legacy)
    {
        legacy = false;
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        try
        {
            using var stream = new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new BinaryReader(stream, Utf8);
            if (stream.Length > MaxFileSize) return result;
            int format = reader.ReadInt32();
            if (format != Format && format != LegacyFormat) return result;
            string header = ReadField(reader);
            if (format == Format && header != _gameVersion) return result;
            // CDS1 does not store the game version separately. Its entries are provisional
            // until this session verifies ownership for the current prefab instance.
            if (format == LegacyFormat && (header.Length != 64 || !header.All(Uri.IsHexDigit))) return result;
            int count = reader.ReadInt32();
            if (count < 0 || count > MaxRecords) throw new InvalidDataException("Invalid source count.");
            for (int i = 0; i < count; i++)
            {
                string id = ReadField(reader), owner = ReadField(reader);
                if (id.Length == 0 || result.ContainsKey(id))
                    throw new InvalidDataException("Invalid source entry.");
                result.Add(id, owner);
            }
            if (stream.Position != stream.Length) throw new InvalidDataException("Unexpected source cache data.");
            legacy = format == LegacyFormat;
            try
            {
                var now = DateTime.UtcNow;
                if (File.GetLastWriteTimeUtc(_path) < now.AddDays(-1) &&
                    (File.GetAttributes(_path) & FileAttributes.ReparsePoint) == 0)
                    File.SetLastWriteTimeUtc(_path, now);
            }
            catch (Exception error) { Report(error); }
        }
        catch (FileNotFoundException) { }
        catch (DirectoryNotFoundException) { }
        catch (Exception error) when (error is EndOfStreamException or InvalidDataException or DecoderFallbackException)
        {
            result.Clear();
            Report(error);
        }
        return result;
    }

    private static string ReadField(BinaryReader reader)
    {
        int bytes = reader.ReadUInt16();
        if (bytes > MaxFieldLength * 4) throw new InvalidDataException("Invalid source field length.");
        var data = reader.ReadBytes(bytes);
        if (data.Length != bytes) throw new EndOfStreamException();
        string value = Utf8.GetString(data);
        if (value.Length > MaxFieldLength) throw new InvalidDataException("Invalid source field length.");
        return value;
    }

    private static void WriteField(BinaryWriter writer, string value)
    {
        var bytes = Utf8.GetBytes(value);
        writer.Write(checked((ushort)bytes.Length));
        writer.Write(bytes);
    }

    private static void Apply(Dictionary<string, string> owners, Dictionary<string, string?> edits)
    {
        foreach (var pair in edits)
        {
            if (pair.Value == null) owners.Remove(pair.Key);
            else owners[pair.Key] = pair.Value;
        }
    }

    private void Save(Dictionary<string, string?>? edits)
    {
        // Two clients using the same profile can discover different prefabs. Merge just
        // this batch under the file's writer mutex instead of overwriting the other client.
        using var mutex = new Mutex(false, _mutexName);
        try
        {
            if (!mutex.WaitOne(2000)) throw new IOException("Another client is updating the source cache.");
        }
        catch (AbandonedMutexException) { }
        try
        {
            var owners = ReadFile(out bool legacy);
            if (edits != null) Apply(owners, edits);
            else if (!legacy) return; // Another client already converted the file.
            if (owners.Count > MaxRecords) throw new IOException("Source cache exceeds the entry limit.");
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            string temp = _path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                using (var writer = new BinaryWriter(stream, Utf8))
                {
                    writer.Write(Format);
                    WriteField(writer, _gameVersion);
                    writer.Write(owners.Count);
                    foreach (var pair in owners)
                    {
                        WriteField(writer, pair.Key);
                        WriteField(writer, pair.Value);
                    }
                    if (stream.Position > MaxFileSize) throw new IOException("Source cache exceeds the size limit.");
                }
                if (File.Exists(_path)) File.Replace(temp, _path, null);
                else File.Move(temp, _path);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
        finally { mutex.ReleaseMutex(); }
    }

    private void Report(Exception error)
    {
        if (Interlocked.Exchange(ref _reportedError, 1) == 0) _report(error.Message);
    }
}
