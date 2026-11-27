using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using BepInEx;
using BepInEx.Bootstrap;
using UnityEngine;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    internal sealed partial class EncyclopediaItem
    {
        internal BrowserPrefabOwners? PrefabOwners;
        internal bool CheckedModOwner;
        internal string? SourceOwner; // GUID, empty for vanilla, Unknown for a verified unattributed prefab.
        internal string? SourceName; // Null while vanilla identity is unchecked; empty when no source could be identified.
    }

    private static Dictionary<string, List<(string Bundle, string Path)>>? _vanillaBrowserAssets;
    private static Task<Dictionary<string, List<(string Bundle, string Path)>>>? _vanillaBrowserAssetRead;
    private const string BrowserJotunnGuid = "com.jotunn.jotunn";
    private static bool _observeBrowserRegistrations;

    private static Type? GetBrowserModQuery() =>
        Chainloader.PluginInfos.TryGetValue(BrowserJotunnGuid, out var plugin) && plugin.Instance != null
            ? plugin.Instance.GetType().Assembly.GetType("Jotunn.Utils.ModQuery") : null;

    internal static void EnableBrowserPrefabTracking()
    {
        if (!Chainloader.PluginInfos.ContainsKey(BrowserJotunnGuid))
        {
            CodexPrefabRegistrationObserver.Start();
            _observeBrowserRegistrations = true;
            return;
        }

        try
        {
            var query = GetBrowserModQuery();
            if (query == null) return;
            // Jötunn must observe registrations from other mods before the first world loads.
            var enable = query.GetMethod("Enable", BindingFlags.Public | BindingFlags.Static, null, Type.EmptyTypes, null);
            if (enable?.ReturnType != typeof(void)) throw new MissingMethodException(query.FullName, "Enable");
            enable.Invoke(null, null);
        }
        catch (Exception error)
        {
            Log.LogWarning("Codex could not enable Jötunn prefab source tracking: " + error.GetBaseException().Message);
        }
    }

    private static void StopBrowserPrefabTracking()
    {
        if (!_observeBrowserRegistrations) return;
        _observeBrowserRegistrations = false;
        CodexPrefabRegistrationObserver.Stop();
    }

    internal sealed class BrowserPrefabOwners
    {
        private bool _initialized;
        private Dictionary<int, (GameObject? Prefab, BepInPlugin? Owner)>? _byHash;
        private Func<string, (GameObject? Prefab, BepInPlugin? Owner)>? _getOne;
        private Action? _prepareBulk;
        private Dictionary<string, (GameObject? Prefab, BepInPlugin? Owner)>? _byName;

        internal void PrepareBulk()
        {
            BindQuery();
            if (_prepareBulk == null) return;
            var prepare = _prepareBulk;
            _prepareBulk = null;
            try { prepare(); }
            catch (Exception error) { Log.LogDebug("Codex source index: " + error.GetBaseException().Message); }
        }

        internal BepInPlugin? Get(EncyclopediaItem item)
        {
            BindQuery();
            if (_byHash != null)
            {
                if (!_byHash.TryGetValue(item.Id.GetStableHashCode(), out var entry)) return null;
                if (!ReferenceEquals(entry.Prefab, null)) return entry.Prefab == item.Prefab ? entry.Owner : null;
            }
            // One-off header and thumbnail lookups avoid building the whole index. Conflicting
            // registrations (including stable hash collisions) also use Jötunn's own precedence.
            if (_byName != null && _byName.TryGetValue(item.Id, out var cached))
                return cached.Prefab == item.Prefab ? cached.Owner : null;
            if (_getOne == null) return null;
            try
            {
                var found = _getOne(item.Id);
                (_byName ??= new(StringComparer.Ordinal)).Add(item.Id, found);
                return found.Prefab == item.Prefab ? found.Owner : null;
            }
            catch (Exception error)
            {
                Log.LogDebug("Codex source lookup: " + error.GetBaseException().Message);
                _getOne = null;
                return null;
            }
        }

        private void BindQuery()
        {
            if (_initialized) return;
            _initialized = true;
            try { BindMethods(); }
            catch (Exception error) { Log.LogDebug("Codex source lookup: " + error.GetBaseException().Message); }
        }

        private void BindMethods()
        {
            const BindingFlags api = BindingFlags.Public | BindingFlags.Static;
            var query = GetBrowserModQuery();
            var getOne = query?.GetMethod("GetPrefab", api, null, new[] { typeof(string) }, null);
            if (getOne == null || getOne.ReturnType.IsValueType) return;
            var record = getOne.ReturnType;
            var prefab = record.GetProperty("Prefab")?.GetGetMethod();
            var owner = record.GetProperty("SourceMod")?.GetGetMethod();
            if (prefab?.ReturnType != typeof(GameObject) || owner?.ReturnType != typeof(BepInPlugin)) return;
            var getAll = query!.GetMethod("GetPrefabs", api, null, Type.EmptyTypes, null);
            typeof(BrowserPrefabOwners).GetMethod(nameof(Bind), BindingFlags.NonPublic | BindingFlags.Instance)!
                .MakeGenericMethod(record).Invoke(this, new object?[] { getOne, getAll, prefab, owner });
        }

        private void Bind<T>(MethodInfo single, MethodInfo? bulk, MethodInfo prefabGetter, MethodInfo ownerGetter) where T : class
        {
            var prefab = (Func<T, GameObject>)prefabGetter.CreateDelegate(typeof(Func<T, GameObject>));
            var owner = (Func<T, BepInPlugin>)ownerGetter.CreateDelegate(typeof(Func<T, BepInPlugin>));
            var getOne = (Func<string, T?>)single.CreateDelegate(typeof(Func<string, T>));
            _getOne = name => getOne(name) is { } record ? (prefab(record), owner(record)) : default;
            if (bulk == null || !typeof(IEnumerable<T>).IsAssignableFrom(bulk.ReturnType)) return;
            var getAll = (Func<IEnumerable<T>>)bulk.CreateDelegate(typeof(Func<IEnumerable<T>>));
            _prepareBulk = () => Index(getAll(), prefab, owner);
        }

        private void Index<T>(IEnumerable<T> records, Func<T, GameObject> prefab, Func<T, BepInPlugin> owner) where T : class
        {
            var byHash = new Dictionary<int, (GameObject? Prefab, BepInPlugin? Owner)>();
            foreach (var record in records)
            {
                if (record == null) continue;
                var target = prefab(record);
                if (target == null) continue;
                int hash = target.name.GetStableHashCode();
                var source = owner(record);
                if (byHash.TryGetValue(hash, out var previous) && (previous.Prefab != target || previous.Owner != source))
                    byHash[hash] = default;
                else byHash[hash] = (target, source);
            }
            _byHash = byHash;
        }
    }

    internal static bool CanResolveBrowserSnapshotOwner(EncyclopediaItem item) =>
        !_observeBrowserRegistrations || item.SourceOwner != null || _vanillaBrowserAssets != null ||
        CodexPrefabRegistrationObserver.Get(item.Prefab) == null || PrepareBrowserVanillaAssets();

    internal static BepInPlugin? GetBrowserPrefabOwner(EncyclopediaItem item)
    {
        if (!_observeBrowserRegistrations) return item.PrefabOwners?.Get(item);
        var owner = CodexPrefabRegistrationObserver.Get(item.Prefab);
        if (owner == null) return null;
        // A mod can re-register an original game asset. Use the same verified owner for
        // the thumbnail version as for the Codex label and export directory.
        if (item.SourceOwner == null)
        {
            Dictionary<string, AssetBundle>? bundles = null;
            GetEncyclopediaSource(item, true, ref bundles);
        }
        return item.SourceOwner == owner.GUID ? owner : null;
    }

    private static string GetEncyclopediaSource(EncyclopediaItem item)
    {
        if (item.SourceName != null) return item.SourceName;
        Dictionary<string, AssetBundle>? bundles = null;
        GetEncyclopediaSource(item, false, ref bundles);
        // The selected item's header refreshes again when the manifest is ready.
        return item.SourceName ?? (PrepareBrowserVanillaAssets() ? GetEncyclopediaSource(item, true, ref bundles) : "");
    }

    private static string GetEncyclopediaSource(EncyclopediaItem item, bool checkVanilla, ref Dictionary<string, AssetBundle>? bundles)
    {
        if (!item.CheckedModOwner)
        {
            var owner = _observeBrowserRegistrations ? null : item.PrefabOwners?.Get(item);
            item.SourceName = owner?.Name;
            item.CheckedModOwner = true;
            if (owner != null)
            {
                item.SourceOwner = owner.GUID;
                CodexSourceCache.Record(item.Id, owner.GUID);
            }
        }
        if (checkVanilla && item.SourceName == null)
            SetBrowserVanillaOwner(item, IsVanillaBrowserPrefab(item, ref bundles));
        return item.SourceName ?? "";
    }

    private static void SetBrowserVanillaOwner(EncyclopediaItem item, bool vanilla)
    {
        var owner = !vanilla && _observeBrowserRegistrations ? CodexPrefabRegistrationObserver.Get(item.Prefab) : null;
        string? guid = vanilla ? "" : owner?.GUID;
        item.SourceName = vanilla ? "Valheim" : owner?.Name ?? "";
        item.SourceOwner = guid ?? CodexSourceCache.Unknown;
        CodexSourceCache.Record(item.Id, guid);
    }

    private static Dictionary<string, AssetBundle> LoadedBrowserBundles()
    {
        var result = new Dictionary<string, AssetBundle>(StringComparer.OrdinalIgnoreCase);
        foreach (var bundle in AssetBundle.GetAllLoadedAssetBundles())
            if (bundle != null) result[bundle.name] = bundle;
        return result;
    }

    private static bool IsVanillaBrowserPrefab(EncyclopediaItem item, ref Dictionary<string, AssetBundle>? bundles)
    {
        if (!GetVanillaBrowserAssets().TryGetValue(item.Id, out var assets)) return false;
        // Verify identity against the loaded base-game bundle so a same-name replacement isn't misattributed.
        try
        {
            bundles ??= LoadedBrowserBundles();
            foreach (var asset in assets)
                if (bundles.TryGetValue(asset.Bundle, out var bundle) &&
                    bundle.Contains(asset.Path) && bundle.LoadAsset<GameObject>(asset.Path) == item.Prefab) return true;
            return false;
        }
        catch (Exception error) { Log.LogDebug("Item Browser base-game source: " + error.GetBaseException().Message); }
        return false;
    }

    // The interactive grid polls Unity requests on the main thread. Exports and individual header
    // lookups keep their synchronous contract. Abandoned requests count against the same limit.
    private sealed class BrowserSourceRequests
    {
        private const int Limit = 8;
        private sealed class Pending
        {
            internal AssetBundleRequest? Request;
            internal int Next;
            internal int Generation;
        }
        private readonly Dictionary<EncyclopediaItem, Pending> _pending = new();
        private int _generation;

        internal void Reprioritize() => _generation++;

        internal bool TryResolve(EncyclopediaItem item, ref Dictionary<string, AssetBundle>? bundles)
        {
            if (item.SourceOwner != null) return true;
            GetEncyclopediaSource(item, false, ref bundles);
            if (item.SourceOwner != null) return true;
            if (!GetVanillaBrowserAssets().TryGetValue(item.Id, out var assets))
            {
                SetBrowserVanillaOwner(item, false);
                return true;
            }
            try
            {
                if (!_pending.TryGetValue(item, out var pending))
                {
                    if (_pending.Count == Limit && !FreeCompletedSlot()) return false;
                    pending = new Pending();
                    _pending.Add(item, pending);
                }
                pending.Generation = _generation;
                bool vanilla = false;
                while (true)
                {
                    if (pending.Request != null)
                    {
                        if (!pending.Request.isDone) return false;
                        vanilla = pending.Request.asset == item.Prefab;
                        pending.Request = null;
                    }
                    if (vanilla || pending.Next >= assets.Count) break;
                    var asset = assets[pending.Next++];
                    bundles ??= LoadedBrowserBundles();
                    if (bundles.TryGetValue(asset.Bundle, out var bundle) && bundle != null && bundle.Contains(asset.Path))
                        pending.Request = bundle.LoadAssetAsync<GameObject>(asset.Path) ??
                            throw new InvalidOperationException("Unity did not return an asset request.");
                }
                _pending.Remove(item);
                SetBrowserVanillaOwner(item, vanilla);
            }
            catch (Exception error)
            {
                Log.LogDebug("Codex asynchronous source lookup: " + error.GetBaseException().Message);
                _pending.Remove(item);
                SetBrowserVanillaOwner(item, IsVanillaBrowserPrefab(item, ref bundles));
            }
            return true;
        }

        private bool FreeCompletedSlot()
        {
            EncyclopediaItem? stale = null;
            foreach (var pair in _pending)
            {
                if ((pair.Value.Generation != _generation || pair.Key.SourceOwner != null) && pair.Value.Request?.isDone != false)
                {
                    stale = pair.Key;
                    break;
                }
            }
            // Discard only completed work; a stale prefab never publishes its old result.
            return stale != null && _pending.Remove(stale);
        }
    }

    private static string VanillaBrowserManifestPath() =>
        Path.Combine(Application.streamingAssetsPath, "SoftRef", "manifest_extended");

    // Called on the main thread. Only manifest file I/O and parsing run on the worker.
    private static bool PrepareBrowserVanillaAssets()
    {
        if (_vanillaBrowserAssets != null) return true;
        if (_vanillaBrowserAssetRead == null)
        {
            string file = VanillaBrowserManifestPath();
            _vanillaBrowserAssetRead = Task.Run(() => ReadVanillaBrowserAssets(file));
        }
        if (!_vanillaBrowserAssetRead.IsCompleted) return false;
        GetVanillaBrowserAssets();
        return true;
    }

    private static Dictionary<string, List<(string Bundle, string Path)>> GetVanillaBrowserAssets()
    {
        if (_vanillaBrowserAssets != null) return _vanillaBrowserAssets;
        try
        {
            _vanillaBrowserAssets = _vanillaBrowserAssetRead == null
                ? ReadVanillaBrowserAssets(VanillaBrowserManifestPath())
                : _vanillaBrowserAssetRead.GetAwaiter().GetResult();
        }
        catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
        {
            Log.LogDebug("Codex base-game manifest: " + error.Message);
            _vanillaBrowserAssets = new(StringComparer.OrdinalIgnoreCase);
        }
        _vanillaBrowserAssetRead = null;
        return _vanillaBrowserAssets;
    }

    private static Dictionary<string, List<(string, string)>> ReadVanillaBrowserAssets(string file)
    {
        var result = new Dictionary<string, List<(string, string)>>(StringComparer.OrdinalIgnoreCase);
        if (!File.Exists(file)) return result;
        string bundle = "";
        foreach (string line in File.ReadLines(file))
        {
            const string bundleTag = "  bundle: ", pathTag = "  path in bundle: ";
            if (line.StartsWith(bundleTag, StringComparison.Ordinal)) bundle = line.Substring(bundleTag.Length).Trim();
            else if (bundle.Length > 0 && line.StartsWith(pathTag, StringComparison.Ordinal) &&
                line.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase))
            {
                string path = line.Substring(pathTag.Length).Trim();
                string id = Path.GetFileNameWithoutExtension(path);
                if (!result.TryGetValue(id, out var candidates)) result.Add(id, candidates = new());
                candidates.Add((bundle, path));
            }
        }
        return result;
    }
}
