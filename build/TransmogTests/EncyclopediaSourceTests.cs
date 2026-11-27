using BepInEx;
using BepInEx.Bootstrap;
using Jotunn.Utils;
using UnityEngine;

namespace InventorySlots
{
    // This suite exercises Codex routing and source publication. The Harmony observer
    // has a separate integration test for recording actual registration deltas.
    internal static class CodexPrefabRegistrationObserver
    {
        internal static readonly Dictionary<GameObject, BepInPlugin> Registrations = new();
        internal static int Starts;
        internal static bool Active;
        internal static void Start() { Starts++; Active = true; }
        internal static void Stop() { Active = false; Registrations.Clear(); }
        internal static BepInPlugin? Get(GameObject prefab)
        {
            if (!Active) throw new InvalidOperationException("Codex accessed the inactive registration observer.");
            return Registrations.TryGetValue(prefab, out var owner) ? owner : null;
        }
    }

    public sealed partial class InventorySlotsPlugin
    {
        internal static void TestEncyclopediaSources()
        {
            static void Check(bool condition, string message)
            {
                if (!condition) throw new Exception(message);
            }

            static GameObject Item(string id)
            {
                var drop = new ItemDrop();
                drop.m_itemData.m_shared.m_name = "$" + id;
                return new GameObject(id, drop);
            }

            var native = Item("SourceNative");
            var modded = Item("SourceModded");
            var duplicate = Item("SourceDuplicate");
            var externallyRegistered = Item("SourceExternal");
            ObjectDB.instance.m_items.Clear();
            ObjectDB.instance.m_recipes.Clear();
            ObjectDB.instance.m_items.AddRange(new[] { native, modded, duplicate, externallyRegistered });
            ZNetScene.instance = new ZNetScene();
            DropNSpawn.CharacterDropCatalog.Send = null;
            DropNSpawn.CharacterDropCatalog.Revision = null;

            const string asset = "assets/SourceNative.prefab";
            var bundle = new AssetBundle { name = "base" };
            bundle.Assets.Add(asset, native);
            AssetBundle.Loaded.Add(bundle);
            var directory = Directory.CreateTempSubdirectory("InventorySlots-CodexSource-");
            var softRef = directory.CreateSubdirectory("SoftRef");
            var manifest = Path.Combine(softRef.FullName, "manifest_extended");
            var owner = new BepInPlugin("Mod A");
            var winner = new BepInPlugin("Mod B");
            try
            {
                global::CodexSourceCacheTests.CurrentTestDirectory = directory.FullName;
                Chainloader.PluginInfos[owner.GUID] = new() { Metadata = owner };
                Chainloader.PluginInfos[winner.GUID] = new() { Metadata = winner };
                EnableBrowserPrefabTracking();
                Check(!ModQuery.Enabled && CodexPrefabRegistrationObserver.Active && CodexPrefabRegistrationObserver.Starts == 1,
                    "Without Jötunn, only the local observer starts");
                CodexPrefabRegistrationObserver.Registrations.Add(native, owner);
                CodexPrefabRegistrationObserver.Registrations.Add(externallyRegistered, winner);
                CodexSourceCache.Start();
                CodexSourceCache.Record(native.name, winner.GUID);
                CodexSourceCache.Finish();
                CodexSourceCache.Start();
                Check(SpinWait.SpinUntil(() => CodexSourceCache.IsReady, TimeSpan.FromSeconds(5)) &&
                    CodexSourceCache.TryGetOwner(native.name, out var hint) && hint == winner.GUID,
                    "A fresh process can use a prior mod hint before looking up the current prefab");
                Application.streamingAssetsPath = directory.FullName;
                File.WriteAllLines(manifest, new[] { "  bundle: base", "  path in bundle: " + asset });
                var catalog = new EncyclopediaCatalog();
                Check(catalog.Refresh(), "Initial source catalog builds");
                var original = catalog.Items[native.name];
                original.PrefabOwners!.PrepareBulk();
                Dictionary<string, AssetBundle>? bundles = null;
                Check(GetEncyclopediaSource(original, false, ref bundles) == "" && bundle.Loads == 0,
                    "Owner-only search without Jötunn does not load a vanilla asset");
                Check(CodexSourceCache.TryGetOwner(native.name, out hint) && hint == winner.GUID,
                    "An owner-only search cannot erase a hint before the vanilla identity check");
                Check(SpinWait.SpinUntil(() => CanResolveBrowserSnapshotOwner(original), TimeSpan.FromSeconds(5)) &&
                    AssetBundle.Enumerations == 0 && bundle.Loads == 0, "Manifest preparation reads metadata without loading Unity objects");
                File.Delete(manifest);
                Check(GetEncyclopediaSource(original) == "Valheim" && bundle.Loads == 1 &&
                    GetBrowserPrefabOwner(original) == null && GetEncyclopediaSource(catalog.Items[modded.name]) == "",
                    "Re-registering a vanilla asset preserves its actual source, and an unobserved prefab stays unknown");
                var external = catalog.Items[externallyRegistered.name];
                Check(new BrowserSourceRequests().TryResolve(external, ref bundles) && external.SourceOwner == winner.GUID &&
                    GetEncyclopediaSource(external) == winner.Name && GetBrowserPrefabOwner(external) == winner &&
                    CodexSourceCache.TryGetOwner(external.Id, out hint) && hint == winner.GUID,
                    "Without Jötunn the picker, header, thumbnail and persistent cache agree on the observed mod");
                Check(CodexSourceCache.TryGetOwner(native.name, out hint) && hint == "" && original.SourceOwner == hint,
                    "The current vanilla object corrects a prior mod hint");

                void RebuildDrops()
                {
                    DropNSpawn.CharacterDropCatalog.Revision = (DropNSpawn.CharacterDropCatalog.Revision ?? 0) + 1;
                    Time.realtimeSinceStartup += 2;
                    Check(catalog.Refresh(), "Drop revision rebuilds the route catalog");
                }
                RebuildDrops();
                Check(catalog.Items[native.name] != original && GetEncyclopediaSource(catalog.Items[native.name]) == "Valheim" &&
                    bundle.Loads == 1, "Rebuilt routes for the same prefab reuse its verified native owner");
                ObjectDB.instance.m_items[0] = Item(native.name);
                RebuildDrops();
                Check(GetEncyclopediaSource(catalog.Items[native.name]) == "" && bundle.Loads == 2,
                    "A same-ID replacement cannot inherit proof for the original game object");
                Check(!CodexSourceCache.TryGetOwner(native.name, out _) && catalog.Items[native.name].SourceOwner == CodexSourceCache.Unknown,
                    "A verified unknown removes a stale disk hint and can be selected as Unknown source");

                var observedReplacement = Item(native.name);
                ObjectDB.instance.m_items[0] = observedReplacement;
                CodexPrefabRegistrationObserver.Registrations.Add(observedReplacement, winner);
                RebuildDrops();
                Check(GetBrowserPrefabOwner(catalog.Items[native.name]) == winner &&
                    catalog.Items[native.name].SourceOwner == winner.GUID,
                    "A registered replacement with the same name as a vanilla asset uses its own mod");
                StopBrowserPrefabTracking();
                Chainloader.PluginInfos["com.jotunn.jotunn"] = new();
                ModQuery.FailEnable = true;
                Log.ExpectedWarning = "injected startup failure";
                try { EnableBrowserPrefabTracking(); }
                finally { Log.ExpectedWarning = null; }
                Check(!ModQuery.Enabled && !CodexPrefabRegistrationObserver.Active && CodexPrefabRegistrationObserver.Starts == 1,
                    "An unavailable API on an installed Jötunn does not start the local observer");
                ModQuery.FailEnable = false;
                ModQuery.Records.Add(new SourceRecord(modded, owner));
                ModQuery.Records.Add(new SourceRecord(new GameObject(duplicate.name), owner));
                ModQuery.Records.Add(new SourceRecord(duplicate, winner));
                EnableBrowserPrefabTracking();
                Check(ModQuery.Enabled && !CodexPrefabRegistrationObserver.Active && CodexPrefabRegistrationObserver.Starts == 1,
                    "With Jötunn present the local observer is never installed");
                ModQuery.ObserveExternalRegistration(externallyRegistered, winner);
                EncyclopediaCatalog.InvalidateRegistrations();
                Check(catalog.Refresh() && GetEncyclopediaSource(catalog.Items[modded.name]) == owner.Name,
                    "Registration invalidation allows a previously unknown owner to be discovered");
                Check(CodexSourceCache.TryGetOwner(modded.name, out hint) && hint == owner.GUID && catalog.Items[modded.name].SourceOwner == hint,
                    "A current mod registration supplies its GUID for later runs");
                Check(GetBrowserPrefabOwner(catalog.Items[modded.name]) == owner && ModQuery.SingleCalls == 1 && ModQuery.BulkCalls == 0,
                    "Reading one header or thumbnail reuses a single lookup without building a full index");
                catalog.Items[modded.name].PrefabOwners!.PrepareBulk();
                catalog.Items[modded.name].PrefabOwners!.PrepareBulk();
                Check(GetEncyclopediaSource(catalog.Items[externallyRegistered.name]) == winner.Name &&
                    catalog.Items[externallyRegistered.name].SourceOwner == winner.GUID &&
                    CodexSourceCache.TryGetOwner(externallyRegistered.name, out hint) && hint == winner.GUID,
                    "With Jötunn's collector enabled before external registration, the picker gets the other mod's GUID and caches it");
                Check(GetEncyclopediaSource(catalog.Items[duplicate.name]) == winner.Name &&
                    GetBrowserPrefabOwner(catalog.Items[duplicate.name]) == winner &&
                    GetEncyclopediaSource(catalog.Items[native.name]) == "" &&
                    ModQuery.BulkCalls == 1 && ModQuery.SingleCalls == 2, "Bulk owners and Jötunn's choice for a conflicting registration are cached");
                RebuildDrops();
                Check(GetBrowserPrefabOwner(catalog.Items[modded.name]) == owner &&
                    GetBrowserPrefabOwner(catalog.Items[duplicate.name]) == winner && ModQuery.BulkCalls == 1 && ModQuery.SingleCalls == 2,
                    "A drop-only rebuild also preserves the owner snapshot used by icon lookup");
                ObjectDB.instance.m_items[1] = Item(modded.name);
                RebuildDrops();
                Check(GetEncyclopediaSource(catalog.Items[modded.name]) == "", "Same name alone does not identify a Jötunn-owned prefab");
                ModQuery.Records[0] = new SourceRecord(ObjectDB.instance.m_items[1], winner);
                ZNetScene.instance = new ZNetScene();
                Check(catalog.Refresh(), "A scene change refreshes the catalog with unchanged registry counts");
                catalog.Items[modded.name].PrefabOwners!.PrepareBulk();
                Check(GetEncyclopediaSource(catalog.Items[modded.name]) == winner.Name && ModQuery.BulkCalls == 2 &&
                    ModQuery.SingleCalls == 2, "A new scene gets a fresh owner snapshot even with unchanged registry counts");
                ModQuery.FailEnumeration = true;
                ZNetScene.instance = new ZNetScene();
                Check(catalog.Refresh(), "Recreate the owner index for the failed enumeration case");
                catalog.Items[duplicate.name].PrefabOwners!.PrepareBulk();
                catalog.Items[duplicate.name].PrefabOwners!.PrepareBulk();
                Check(GetBrowserPrefabOwner(catalog.Items[duplicate.name]) == winner && ModQuery.BulkCalls == 3 &&
                    ModQuery.SingleCalls == 3, "A partial bulk enumeration falls back to the authoritative single lookup");
                Check(PrepareBrowserVanillaAssets() && Application.PathReads == 1 && Application.BackgroundCalls == 0,
                    "Every catalog uses one prepared manifest and only the caller thread touches Unity");

                var requests = new BrowserSourceRequests();
                var replacements = Enumerable.Range(0, 10)
                    .Select(_ => new EncyclopediaItem(Item(native.name), original.Kind, native.name)).ToArray();
                int syncReads = bundle.Loads;
                for (int i = 0; i < 8; i++)
                {
                    requests.Reprioritize();
                    Check(!requests.TryResolve(replacements[i], ref bundles), "Unfinished Unity requests keep their owners undecided");
                }
                Check(!requests.TryResolve(replacements[8], ref bundles) && bundle.Requests.Count == 8 &&
                    replacements.All(i => i.SourceOwner == null) && bundle.Loads == syncReads,
                    "Repeated filter changes cannot issue a ninth unfinished request or force a synchronous asset read");
                bundle.Requests[0].isDone = true;
                Check(!requests.TryResolve(replacements[8], ref bundles) && bundle.Requests.Count == 9 &&
                    replacements[0].SourceOwner == null, "An abandoned completed request frees capacity without publishing its old prefab");
                Check(!requests.TryResolve(replacements[8], ref bundles) && bundle.Requests.Count == 9,
                    "A pending lookup for the current item is reused");
                bundle.Requests[8].isDone = true;
                Check(requests.TryResolve(replacements[8], ref bundles) && replacements[8].SourceOwner == CodexSourceCache.Unknown,
                    "Asynchronous identity checks reject a replacement with the same name");
                var currentNative = new EncyclopediaItem(native, original.Kind, native.name);
                Check(!requests.TryResolve(currentNative, ref bundles), "Native source remains provisional while its request is pending");
                bundle.Requests.Last().isDone = true;
                Check(requests.TryResolve(currentNative, ref bundles) && currentNative.SourceOwner == "" &&
                    bundle.Loads == syncReads && bundle.EarlyReads == 0, "Completed asynchronous lookup records vanilla only for the original object");
                bundle.RejectAsync = true;
                Check(requests.TryResolve(replacements[9], ref bundles) && replacements[9].SourceOwner == CodexSourceCache.Unknown &&
                    bundle.Loads == syncReads + 1, "An unsupported asynchronous load retains the synchronous identity check");
            }
            finally
            {
                StopBrowserPrefabTracking();
                CodexPrefabRegistrationObserver.Starts = 0;
                CodexSourceCache.Finish();
                global::CodexSourceCacheTests.CurrentTestDirectory = "";
                Chainloader.PluginInfos.Remove(owner.GUID);
                Chainloader.PluginInfos.Remove(winner.GUID);
                Chainloader.PluginInfos.Remove("com.jotunn.jotunn");
                ModQuery.Records.Clear();
                ModQuery.FailEnumeration = false;
                ModQuery.FailEnable = false;
                ModQuery.Enabled = false;
                AssetBundle.Loaded.Clear();
                directory.Delete(true);
            }
            Console.WriteLine("Codex source identity, optional registration tracking, bulk lookup and route rebuild checks passed.");
        }
    }
}

namespace UnityEngine
{
    public static class Application
    {
        private static int _callerThread;
        private static string _path = "";
        internal static int PathReads, BackgroundCalls;
        public static string streamingAssetsPath
        {
            get { RecordUnityCall(); ++PathReads; return _path; }
            set { _callerThread = Environment.CurrentManagedThreadId; _path = value; }
        }
        internal static void RecordUnityCall()
        {
            if (Environment.CurrentManagedThreadId != _callerThread)
                Interlocked.Increment(ref BackgroundCalls);
        }
    }
    public sealed class AssetBundle
    {
        internal static readonly List<AssetBundle> Loaded = new();
        internal readonly Dictionary<string, GameObject> Assets = new();
        internal static int Enumerations;
        internal int Loads, EarlyReads;
        internal bool RejectAsync;
        internal readonly List<AssetBundleRequest> Requests = new();
        public string name = "";
        public static IEnumerable<AssetBundle> GetAllLoadedAssetBundles() { Application.RecordUnityCall(); ++Enumerations; return Loaded; }
        public bool Contains(string path) { Application.RecordUnityCall(); return Assets.ContainsKey(path); }
        public T? LoadAsset<T>(string path) where T : class { Application.RecordUnityCall(); ++Loads; return Assets[path] as T; }
        public AssetBundleRequest LoadAssetAsync<T>(string path) where T : class
        {
            Application.RecordUnityCall();
            if (RejectAsync) throw new InvalidOperationException("async unavailable");
            var request = new AssetBundleRequest(this, Assets[path]);
            Requests.Add(request);
            return request;
        }
    }
    public sealed class AssetBundleRequest(AssetBundle bundle, GameObject prefab)
    {
        public bool isDone;
        public GameObject asset
        {
            get
            {
                Application.RecordUnityCall();
                if (!isDone) bundle.EarlyReads++;
                return prefab;
            }
        }
    }
}

namespace BepInEx
{
    public sealed class BepInPlugin(string name)
    {
        public string Name => name;
        public string GUID => "test." + name.Replace(" ", "").ToLowerInvariant();
        public System.Version Version { get; } = new(1, 0);
    }
}

namespace Jotunn.Utils
{
    public interface IModPrefab { GameObject Prefab { get; } BepInPlugin SourceMod { get; } }
    internal sealed record SourceRecord(GameObject Prefab, BepInPlugin SourceMod) : IModPrefab;
    public static class ModQuery
    {
        internal static readonly List<IModPrefab> Records = new();
        internal static int BulkCalls, SingleCalls;
        internal static bool FailEnumeration;
        internal static bool Enabled;
        internal static bool FailEnable;
        public static void Enable()
        {
            if (FailEnable) throw new NotSupportedException("injected startup failure");
            Enabled = true;
        }
        internal static void ObserveExternalRegistration(GameObject prefab, BepInPlugin owner)
        {
            if (Enabled) Records.Add(new SourceRecord(prefab, owner));
        }
        public static IEnumerable<IModPrefab> GetPrefabs()
        {
            ++BulkCalls;
            foreach (var record in Records)
            {
                yield return record;
                if (FailEnumeration) throw new InvalidOperationException("injected source enumeration failure");
            }
        }
        public static IModPrefab? GetPrefab(string name) { ++SingleCalls; return Records.LastOrDefault(r => r.Prefab.name == name); }
    }
}
