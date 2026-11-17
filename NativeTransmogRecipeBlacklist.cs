using System;
using System.Collections.Generic;

namespace InventorySlots;

internal sealed class NativeTransmogRecipeBlacklist
{
    private static readonly char[] Separators = { ',', ';', '\r', '\n' };
    private readonly HashSet<string> _names = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string[]> _patterns = new();

    internal NativeTransmogRecipeBlacklist(string? patterns)
    {
        if (string.IsNullOrWhiteSpace(patterns)) return;
        foreach (var entry in patterns!.Split(Separators, StringSplitOptions.RemoveEmptyEntries))
        {
            string pattern = entry.Trim();
            if (pattern.Length == 0) continue;
            if (pattern.IndexOf('*') < 0) _names.Add(pattern);
            else _patterns.Add(pattern.Split('*'));
        }
    }

    internal bool IsMatch(string prefab)
    {
        if (string.IsNullOrEmpty(prefab)) return false;
        const StringComparison comparison = StringComparison.OrdinalIgnoreCase;
        if (prefab.StartsWith("Mold", comparison) || prefab.EndsWith("_mold", comparison) || _names.Contains(prefab)) return true;
        foreach (var pattern in _patterns)
            if (MatchesWholeName(prefab, pattern)) return true;
        return false;
    }

    private static bool MatchesWholeName(string prefab, string[] parts)
    {
        const StringComparison comparison = StringComparison.OrdinalIgnoreCase;
        string prefix = parts[0];
        string suffix = parts[parts.Length - 1];
        int start = prefix.Length;
        int end = prefab.Length - suffix.Length;
        if (start > end || !prefab.StartsWith(prefix, comparison) || !prefab.EndsWith(suffix, comparison)) return false;
        for (int i = 1; i < parts.Length - 1; i++)
        {
            if (parts[i].Length == 0) continue;
            int match = prefab.IndexOf(parts[i], start, end - start, comparison);
            if (match < 0) return false;
            start = match + parts[i].Length;
        }
        return true;
    }
}
