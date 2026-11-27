using System;
using System.Collections.Generic;

namespace InventoryLocalization;

internal static class ConfigText
{
#if INVENTORY_SLOTS
    private const string Prefix = "inventoryslots_cfg_";
#else
    private const string Prefix = "inventoryactions_cfg_";
#endif
    private static Dictionary<string, string> _values = new(StringComparer.OrdinalIgnoreCase);

    internal static void SetLanguage(Dictionary<string, string> translations)
    {
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var pair in translations)
        {
            if (pair.Key.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(pair.Value))
                values[pair.Key.Substring(Prefix.Length)] = pair.Value;
        }
        _values = values;
    }

    // Config Manager can ask for labels before Valheim initializes localization.
    internal static string Get(string suffix, string fallback) =>
        _values.TryGetValue(suffix, out string? value) ? value : fallback;
}
