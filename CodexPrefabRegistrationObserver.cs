using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using BepInEx;
using BepInEx.Bootstrap;
using HarmonyLib;
using UnityEngine;

namespace InventorySlots;

// For clients without Jötunn. Only a change made inside a known plugin's registration
// callback is evidence of ownership. The same prefab name can belong to a different object.
internal static class CodexPrefabRegistrationObserver
{
    private const string HarmonyId = "sighsorry.InventorySlots.CodexPrefabSources";
    private static Harmony? _hooks;
    private static MethodInfo[] _roots = Array.Empty<MethodInfo>();
    private static readonly HashSet<MethodInfo> Hooked = new();
    private static readonly Dictionary<(MethodBase Root, MethodBase Callback), BepInPlugin> Callbacks = new();
    private static ConditionalWeakTable<GameObject, Claim> _owners = new();
    [ThreadStatic] private static Frame? _current;
    [ThreadStatic] private static Stack<HashSet<GameObject>>? _buffers;
    private static bool _reportedFailure;

    private sealed class Claim { internal BepInPlugin? Owner; }

    internal static BepInPlugin? Get(GameObject prefab) =>
        _owners.TryGetValue(prefab, out var entry) ? entry.Owner : null;

    internal static void Start()
    {
        if (_hooks != null) return;
        try
        {
            _hooks = new Harmony(HarmonyId);
            _roots = new[] {
                AccessTools.DeclaredMethod(typeof(ObjectDB), "Awake", Type.EmptyTypes),
                AccessTools.DeclaredMethod(typeof(ObjectDB), "CopyOtherDB", new[] {typeof(ObjectDB)}),
                AccessTools.DeclaredMethod(typeof(ObjectDB), "UpdateRegisters", Type.EmptyTypes),
                AccessTools.DeclaredMethod(typeof(ZNetScene), "Awake", Type.EmptyTypes)
            }.Where(method => method != null).ToArray();
            foreach (var root in _roots)
                _hooks.Patch(root, Hook(nameof(EnterRegistry), int.MaxValue), finalizer: Hook(nameof(Leave), int.MinValue));
            var menu = AccessTools.DeclaredMethod(typeof(FejdStartup), "Awake", Type.EmptyTypes);
            _hooks.Patch(menu, Hook(nameof(Refresh), int.MaxValue), postfix: Hook(nameof(Refresh), int.MinValue));
            Refresh();
        }
        catch (Exception error) { Report(error); Stop(); }
    }

    private static HarmonyMethod Hook(string name, int priority) =>
        new(typeof(CodexPrefabRegistrationObserver), name) { priority = priority };

    internal static void Stop()
    {
        try { _hooks?.UnpatchSelf(); }
        catch (Exception error) { Report(error); }
        _hooks = null;
        _current = null;
        _buffers = null;
        Hooked.Clear();
        Callbacks.Clear();
        _roots = Array.Empty<MethodInfo>();
        _owners = new();
        _reportedFailure = false;
    }

    private static void Refresh()
    {
        if (_hooks == null) return;
        try
        {
            var plugins = new Dictionary<Assembly, BepInPlugin?>();
            foreach (var plugin in Chainloader.PluginInfos.Values)
            {
                if (plugin.Instance == null) continue;
                var assembly = plugin.Instance.GetType().Assembly;
                // A shared assembly cannot identify which of its plugins supplied an object.
                plugins[assembly] = plugins.ContainsKey(assembly) ? null : plugin.Metadata;
            }
            Callbacks.Clear();
            foreach (var root in _roots)
            {
                var info = Harmony.GetPatchInfo(root);
                if (info == null) continue;
                var ambiguous = new HashSet<MethodInfo>();
                foreach (var patch in info.Prefixes.Concat(info.Postfixes).Concat(info.Finalizers))
                {
                    var callback = patch.PatchMethod;
                    var assembly = callback.DeclaringType?.Assembly;
                    if (assembly == null || assembly == typeof(CodexPrefabRegistrationObserver).Assembly ||
                        !plugins.TryGetValue(assembly, out var owner) || owner == null ||
                        callback.ContainsGenericParameters || callback.IsAbstract) continue;
                    // Embedded ItemManager copies share a Harmony ID. Their declaring assemblies
                    // identify the individual plugins. A conflicting explicit plugin GUID does not.
                    if (Chainloader.PluginInfos.ContainsKey(patch.owner) && patch.owner != owner.GUID)
                    {
                        ambiguous.Add(callback);
                        Callbacks.Remove((root, callback));
                        continue;
                    }
                    if (ambiguous.Contains(callback)) continue;
                    if (!Hooked.Contains(callback))
                    {
                        try { _hooks.Patch(callback, Hook(nameof(EnterCallback), int.MaxValue), finalizer: Hook(nameof(Leave), int.MinValue)); }
                        catch (Exception error) { Report(error); continue; }
                        Hooked.Add(callback);
                    }
                    Callbacks[(root, callback)] = owner;
                }
            }
        }
        catch (Exception error) { Report(error); }
    }

    // Read the original private indices only when their type matches. They may contain
    // registrations absent from the public lists, or be populated by rebuilding those lists.
    private static readonly FieldInfo? ItemsByHash = Index(typeof(ObjectDB), "m_itemByHash");
    private static readonly FieldInfo? NamedPrefabs = Index(typeof(ZNetScene), "m_namedPrefabs");
    private static FieldInfo? Index(Type type, string name)
    {
        var field = type.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        return field?.FieldType == typeof(Dictionary<int, GameObject>) ? field : null;
    }

    private static HashSet<GameObject> Rent() =>
        _buffers is { Count: > 0 } ? _buffers.Pop() : new();

    private static void Return(HashSet<GameObject>? set)
    {
        if (set == null) return;
        set.Clear();
        var pool = _buffers ??= new();
        if (pool.Count < 6) pool.Push(set);
    }

    private sealed class Registry
    {
        internal readonly MethodBase Root;
        private readonly ObjectDB? _db, _copySource;
        private readonly ZNetScene? _scene;

        internal Registry(MethodBase root, object target, object[] args)
        {
            Root = root;
            _db = target as ObjectDB ?? ObjectDB.instance;
            _scene = target as ZNetScene ?? ZNetScene.instance;
            _copySource = args.Length == 1 ? args[0] as ObjectDB : null;
        }

        internal HashSet<GameObject> Snapshot(bool includeCopySource = false)
        {
            var items = Rent();
            if (_db != null) AddItems(_db);
            if (_scene != null)
            {
                if (_scene.m_prefabs != null) items.UnionWith(_scene.m_prefabs);
                if (_scene.m_nonNetViewPrefabs != null) items.UnionWith(_scene.m_nonNetViewPrefabs);
                AddIndex(_scene, NamedPrefabs);
            }
            if (includeCopySource && _copySource != null) AddItems(_copySource);
            return items;

            void AddItems(ObjectDB db)
            {
                if (db.m_items != null) items.UnionWith(db.m_items);
                AddIndex(db, ItemsByHash);
            }
            void AddIndex(object target, FieldInfo? field)
            {
                if (field?.GetValue(target) is Dictionary<int, GameObject> index) items.UnionWith(index.Values);
            }
        }
    }

    // A nested registrar (or a native CopyOtherDB) owns its own delta. Its parent must
    // exclude that delta even if the nested callback throws after adding an object.
    private sealed class Frame
    {
        internal readonly Frame? Parent;
        internal readonly Registry Registry;
        internal readonly BepInPlugin? Owner;
        internal readonly HashSet<GameObject>? Before, ParentBefore;
        internal HashSet<GameObject>? Nested;
        internal bool Valid = true;
        internal Frame(Registry registry, BepInPlugin? owner)
        {
            Parent = _current;
            Registry = registry;
            Owner = owner;
            if (owner != null) Before = registry.Snapshot(includeCopySource: true);
            if (Parent?.Owner != null)
                ParentBefore = registry == Parent.Registry && Before != null ? Before : Parent.Registry.Snapshot();
        }
    }

    private static void EnterRegistry(MethodBase __originalMethod, object __instance, object[] __args, out Frame? __state)
    {
        __state = null;
        if (_hooks == null) return;
        try { _current = __state = new Frame(new Registry(__originalMethod, __instance, __args), null); }
        catch (Exception error) { InvalidateParent(); Report(error); }
    }

    private static void EnterCallback(MethodBase __originalMethod, out Frame? __state)
    {
        __state = null;
        try
        {
            if (_current is { } frame && Callbacks.TryGetValue((frame.Registry.Root, __originalMethod), out var owner))
                _current = __state = new Frame(frame.Registry, owner);
        }
        catch (Exception error) { InvalidateParent(); Report(error); }
    }

    // A void Harmony finalizer observes exceptional exits without replacing the exception.
    private static void Leave(Exception? __exception, Frame? __state)
    {
        if (__state == null || !ReferenceEquals(__state, _current)) return;
        _current = __state.Parent;
        HashSet<GameObject>? after = null, nested = null;
        try
        {
            var parent = __state.Parent;
            if (__state.Owner != null && __state.Valid && __exception == null) after = __state.Registry.Snapshot();
            if (parent?.Before != null && __state.ParentBefore != null)
            {
                nested = after != null && parent.Registry == __state.Registry ? after : parent.Registry.Snapshot();
                foreach (var prefab in nested)
                    if (!__state.ParentBefore.Contains(prefab)) (parent.Nested ??= Rent()).Add(prefab);
            }
            if (after == null) return;
            bool changed = false;
            foreach (var prefab in after)
            {
                if (__state.Before!.Contains(prefab) || __state.Nested?.Contains(prefab) == true || prefab == null) continue;
                if (!_owners.TryGetValue(prefab, out var prior))
                {
                    _owners.Add(prefab, new Claim { Owner = __state.Owner });
                    changed = true;
                }
                else if (prior.Owner != null && prior.Owner.GUID != __state.Owner!.GUID)
                {
                    prior.Owner = null;
                    changed = true;
                }
            }
            if (changed) InventorySlotsPlugin.EncyclopediaCatalog.InvalidateRegistrations();
        }
        catch (Exception error) { InvalidateParent(); Report(error); }
        finally
        {
            Return(__state.Before);
            if (!ReferenceEquals(__state.Before, __state.ParentBefore)) Return(__state.ParentBefore);
            Return(__state.Nested);
            Return(after);
            if (!ReferenceEquals(after, nested)) Return(nested);
        }
    }

    private static void InvalidateParent()
    {
        for (var frame = _current; frame != null; frame = frame.Parent) frame.Valid = false;
    }

    private static void Report(Exception error)
    {
        if (_reportedFailure) return;
        _reportedFailure = true;
        InventorySlotsPlugin.Log.LogWarning("Codex prefab source tracking: " + error.GetBaseException().Message);
    }
}
