using System;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace InventorySlots;

internal static class KnownMaterialHash
{
    private sealed class Snapshot
    {
        internal int Count = -1;
        internal int Version;
        internal int Hash;
    }

    private static readonly ConditionalWeakTable<HashSet<string>, Snapshot> Snapshots = new();
    private static readonly Func<HashSet<string>, int>? ReadVersion = BindVersion();

    internal static int Get(HashSet<string>? materials)
    {
        if (materials == null || materials.Count == 0) return 17;
        if (ReadVersion == null) return Calculate(materials);

        var snapshot = Snapshots.GetOrCreateValue(materials);
        int version = ReadVersion(materials);
        if (snapshot.Version != version || snapshot.Count != materials.Count)
        {
            snapshot.Hash = Calculate(materials);
            snapshot.Count = materials.Count;
            snapshot.Version = version;
        }
        return snapshot.Hash;
    }

    private static int Calculate(HashSet<string> materials)
    {
        int hash = 17;
        foreach (string material in materials)
            hash = unchecked(hash * 31 + StringComparer.Ordinal.GetHashCode(material ?? ""));
        return hash;
    }

    private static Func<HashSet<string>, int>? BindVersion()
    {
        // Unity Mono's HashSet mutates this field even when outside mods edit known
        // materials directly. Keep scanning on runtimes without this contract.
        try
        {
            var field = typeof(HashSet<string>).GetField("_version", BindingFlags.NonPublic | BindingFlags.Instance);
            if (field?.FieldType != typeof(int)) return null;
            var set = Expression.Parameter(typeof(HashSet<string>));
            var read = Expression.Lambda<Func<HashSet<string>, int>>(Expression.Field(set, field), set).Compile();
            var probe = new HashSet<string> { "old" };
            int original = read(probe);
            probe.Remove("old");
            probe.Add("new");
            return read(probe) != original ? read : null;
        }
        catch (Exception)
        {
            return null;
        }
    }
}
