using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace UnityEngine
{
    public class Object
    {
        public static implicit operator bool(Object? obj) => obj != null;
    }

    public sealed class GameObject : Object
    {
        public GameObject(string id) => name = id;
        public string name { get; }
    }
}

public sealed class FejdStartup : UnityEngine.Object
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void Awake() => GC.KeepAlive(this);
}

public sealed class ObjectDB : UnityEngine.Object
{
    public static ObjectDB instance = new();
    public List<UnityEngine.GameObject> m_items = new();
    public Dictionary<int, UnityEngine.GameObject> m_itemByHash = new();

    [MethodImpl(MethodImplOptions.NoInlining)]
    public void Awake() => GC.KeepAlive(this);
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void CopyOtherDB(ObjectDB other) => m_items.AddRange(other.m_items);
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void UpdateRegisters() => GC.KeepAlive(this);
}

public sealed class ZNetScene : UnityEngine.Object
{
    public static ZNetScene instance = new();
    public List<UnityEngine.GameObject> m_prefabs = new(), m_nonNetViewPrefabs = new();
    public Dictionary<int, UnityEngine.GameObject> m_namedPrefabs = new();

    [MethodImpl(MethodImplOptions.NoInlining)]
    public void Awake() => GC.KeepAlive(this);
}

namespace BepInEx
{
    public sealed class BepInPlugin
    {
        public BepInPlugin(string guid) => GUID = guid;
        public string GUID { get; }
        public string Name => GUID;
    }
    public sealed class PluginInfo
    {
        public PluginInfo(object instance, string id) { Instance = instance; Metadata = new(id); }
        public object Instance { get; }
        public BepInPlugin Metadata { get; }
    }
}
namespace BepInEx.Bootstrap
{
    public static class Chainloader
    {
        public static readonly Dictionary<string, BepInEx.PluginInfo> PluginInfos = new();
    }
}
namespace InventorySlots
{
    public sealed class TestLogger
    {
        public void LogDebug(object message) => Console.WriteLine(message);
        public void LogWarning(object message) => Console.WriteLine(message);
    }
    public sealed class InventorySlotsPlugin
    {
        public const string ModGUID = "test.inventoryslots";
        public static readonly TestLogger Log = new();
        public static class EncyclopediaCatalog
        {
            public static int Revision;
            public static void InvalidateRegistrations() => Revision++;
        }
    }
}
