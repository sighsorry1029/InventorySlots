using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace InventoryActions;

internal enum RestockRuleMode { Off, IncludeEmpty }

internal static class RestockTargetLimitCore
{
    public static Dictionary<string, int> Parse(string? raw) => Parse(raw, out _);

    public static Dictionary<string, int> Parse(string? raw, out List<string> refillEmptyKeys) =>
        Parse(raw, out refillEmptyKeys, out _);

    public static Dictionary<string, int> Parse(string? raw, out List<string> refillEmptyKeys, out HashSet<string> invalidKeys)
    {
        refillEmptyKeys = new List<string>();
        invalidKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, int> result = new(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(raw))
        {
            return result;
        }

        foreach (string entry in SplitEntries(raw!))
        {
            string trimmed = StripInlineComment(entry).Trim();
            if (trimmed.Length == 0)
            {
                continue;
            }

            int separator = FindSeparator(trimmed);
            string token = NormalizeResourceToken(separator < 0 ? trimmed : trimmed.Substring(0, separator));
            if (token.Length == 0) continue;
            if (separator < 0 || !TryParseRuleValue(trimmed.Substring(separator + 1), out string amountText, out RestockRuleMode mode))
            {
                if (!result.ContainsKey(token)) invalidKeys.Add(token);
                continue;
            }

            invalidKeys.Remove(token);
            result[token] = mode == RestockRuleMode.Off ? 0 : int.Parse(amountText, CultureInfo.InvariantCulture);
            // Last valid duplicate wins for both quantity and mode.
            refillEmptyKeys.Remove(token);
            if (mode == RestockRuleMode.IncludeEmpty) refillEmptyKeys.Add(token);
        }

        return result;
    }

    internal static bool TryParseRuleValue(string value, out string amount, out RestockRuleMode mode)
    {
        int separator = value.IndexOf('|');
        amount = "";
        mode = RestockRuleMode.IncludeEmpty;
        if (separator <= 0 || !TryParseAmount(value.Substring(0, separator), out int parsed)) return false;
        string name = value.Substring(separator + 1).Trim();
        if (string.Equals(name, "Off", StringComparison.OrdinalIgnoreCase)) mode = RestockRuleMode.Off;
        // Earlier Existing entries keep their explicit target and surplus limit.
        else if (string.Equals(name, "IncludeEmpty", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(name, "Existing", StringComparison.OrdinalIgnoreCase)) mode = RestockRuleMode.IncludeEmpty;
        else return false;
        amount = parsed.ToString(CultureInfo.InvariantCulture);
        return true;
    }

    internal static string FormatRuleValue(string amount, RestockRuleMode mode) => amount + " | " + mode;

    internal static RestockRuleMode NextMode(RestockRuleMode mode) =>
        mode == RestockRuleMode.Off ? RestockRuleMode.IncludeEmpty : RestockRuleMode.Off;

    internal static int DefaultTarget(int itemMaxStack, int percent)
    {
        if (itemMaxStack <= 0) return 0;
        long scaled = (long)itemMaxStack * Math.Min(100, Math.Max(0, percent));
        return Math.Max(1, (int)((scaled + 50) / 100));
    }

    public static int ResolveTargetStackLimit(Dictionary<string, int>? limits, IEnumerable<string?> lookupTokens,
        int itemMaxStack, int defaultPercent = 50)
    {
        if (itemMaxStack <= 0) return 0;
        string? key = limits != null && limits.Count > 0 ? ResolveConfiguredKey(limits, lookupTokens) : null;
        return key == null ? DefaultTarget(itemMaxStack, defaultPercent) : Math.Min(itemMaxStack, limits![key]);
    }

    internal static int ResolveQuickStackAmount(Dictionary<string, int> limits, IEnumerable<string?> lookupTokens,
        int itemMaxStack, int count, int defaultPercent = 50, HashSet<string>? invalidKeys = null)
    {
        if (itemMaxStack <= 0 || count <= 1) return 0;
        string? key = ResolveConfiguredKey(limits, lookupTokens, invalidKeys, out bool invalidMatch);
        if (key == null && (invalidMatch || itemMaxStack == 1)) return 0;
        int target = key == null ? DefaultTarget(itemMaxStack, defaultPercent) : Math.Min(itemMaxStack, limits[key]);
        return target > 0 && count > target ? count - target : 0;
    }

    internal static string? ResolveConfiguredKey(Dictionary<string, int> limits, IEnumerable<string?> lookupTokens) =>
        ResolveConfiguredKey(limits, lookupTokens, null, out _);

    private static string? ResolveConfiguredKey(Dictionary<string, int> limits, IEnumerable<string?> lookupTokens,
        HashSet<string>? invalidKeys, out bool invalidMatch)
    {
        invalidMatch = false;
        if (limits.Count == 0 && (invalidKeys == null || invalidKeys.Count == 0)) return null;
        foreach (string? lookupToken in lookupTokens)
        {
            string token = NormalizeResourceToken(lookupToken);
            if (token.Length > 0 && limits.ContainsKey(token))
            {
                return token;
            }

            // A valid alias still wins. An invalid rule on its own protects a favorite from deposit.
            if (invalidKeys?.Contains(token) == true) invalidMatch = true;
        }

        return null;
    }

    internal static string NormalizeResourceToken(string? token)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return "";
        }

        string text = CleanPrefabName(token!.Trim());
        if (text.StartsWith("$item_", StringComparison.OrdinalIgnoreCase))
        {
            text = text.Substring("$item_".Length);
        }
        else if (text.StartsWith("$", StringComparison.Ordinal))
        {
            text = text.Substring(1);
        }

        return new string(text.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());
    }

    private static string CleanPrefabName(string name)
    {
        return string.IsNullOrWhiteSpace(name) ? "" : name.Replace("(Clone)", "").Trim();
    }

    internal static string NormalizeAmountForEditor(string? value, int maximum = int.MaxValue)
    {
        if (!long.TryParse(value?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out long parsed))
        {
            return "";
        }

        long clamped = Math.Min(Math.Max(1L, parsed), maximum);
        return clamped.ToString(CultureInfo.InvariantCulture);
    }

    internal static IEnumerable<string> SplitEntries(string raw)
    {
        return raw.Replace("\r", "\n").Split(new[] { '\n', ',', ';' }, StringSplitOptions.RemoveEmptyEntries);
    }

    internal static string StripInlineComment(string entry)
    {
        int commentIndex = entry.IndexOf('#');
        return commentIndex >= 0 ? entry.Substring(0, commentIndex) : entry;
    }

    internal static int FindSeparator(string entry)
    {
        int colon = entry.IndexOf(':');
        int equals = entry.IndexOf('=');
        if (colon < 0)
        {
            return equals;
        }

        if (equals < 0)
        {
            return colon;
        }

        return Math.Min(colon, equals);
    }

    private static bool TryParseAmount(string? value, out int amount)
    {
        if (int.TryParse(value?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed) && parsed > 0)
        {
            amount = parsed;
            return true;
        }

        amount = 0;
        return false;
    }
}
