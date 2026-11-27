using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using YamlDotNet.RepresentationModel;

namespace InventorySlots;

internal static class NativeTransmogPricing
{
    internal const string DiscoveryExceptionNote =
        "# SwordIronFire, TankardOdin, HelmetOdin and CapeOdin are exceptions to Require Appearance Discovery. Their default flags are true, false.";

    internal sealed class Override
    {
        internal bool LookEnabled;
        internal bool RequireDiscovery;
        internal string? Family;
        internal int? Coins;
        internal IReadOnlyDictionary<string, int>? Materials;
    }

    internal static bool DefaultLookEnabled(string id) =>
        !id.StartsWith("FW_", StringComparison.Ordinal) && !id.StartsWith("SP_", StringComparison.Ordinal) &&
        id is not ("ShieldKnight" or "ShieldIronSquare" or "CapeTest" or "PickaxeStone" or "SledgeCheat" or "SwordCheat" or "IceShoes" or "IceSkates" or "HelmetDverger");

    internal static bool DefaultRequiresDiscovery(string id, bool requireDiscovery) =>
        requireDiscovery && id is not ("SwordIronFire" or "TankardOdin" or "HelmetOdin" or "CapeOdin");

    private static bool ParseFlag(string token, string name, string id) => token.Trim() switch
    {
        "true" => true,
        "false" => false,
        _ => throw new InvalidDataException($"Invalid {name} for {id}: use true or false.")
    };

    internal static int GetPrice(string key, int tier, IReadOnlyDictionary<string, Override> overrides,
        int[] tierPrices, int fallback)
    {
        if (overrides.TryGetValue(key, out var entry) && entry.Coins.HasValue) return entry.Coins.Value;
        return tier >= 0 && tier < tierPrices.Length ? tierPrices[tier] : fallback;
    }

    internal static int[] ParseTierPrices(string text)
    {
        string[] values = text.Split(',');
        var prices = new int[values.Length];
        for (int i = 0; i < values.Length; i++)
            if (!int.TryParse(values[i].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out prices[i]))
                throw new FormatException("Each ResourceMap tier price must be a nonnegative integer.");
        return prices;
    }

    internal static Dictionary<string, Override> ParseOverrides(string text)
    {
        var result = new Dictionary<string, Override>(StringComparer.Ordinal);
        var stream = new YamlStream();
        using var reader = new StringReader(text);
        stream.Load(reader);
        if (stream.Documents.Count == 0) return result;
        if (stream.Documents.Count != 1 || stream.Documents[0].RootNode is not YamlMappingNode root)
            throw new InvalidDataException("Transmog.yml must contain one mapping from equipment prefab IDs to appearance rules.");
        foreach (var entry in root.Children)
        {
            if (entry.Key is not YamlScalarNode key || string.IsNullOrWhiteSpace(key.Value) ||
                entry.Value is not YamlScalarNode value || string.IsNullOrWhiteSpace(value.Value))
                throw new InvalidDataException("Each line must use Prefab: lookEnabled, requireDiscovery, family, optional costs.");
            string id = key.Value!;
            string[] tokens = value.Value!.Split(',');
            if (tokens.Length < 3)
                throw new InvalidDataException($"Missing appearance rule fields for {id}: expected lookEnabled, requireDiscovery, family.");
            var rule = new Override
            {
                LookEnabled = ParseFlag(tokens[0], "lookEnabled", id),
                RequireDiscovery = ParseFlag(tokens[1], "requireDiscovery", id)
            };
            string family = tokens[2].Trim();
            if (family != "auto")
            {
                if (!InventorySlotsPlugin.IsNativeAppearanceFamilyId(family))
                    throw new InvalidDataException($"Unknown appearance family '{family}' for {id}.");
                rule.Family = family;
            }
            Dictionary<string, int>? materials = null;
            bool free = false;
            for (int i = 3; i < tokens.Length; i++)
            {
                string token = tokens[i].Trim();
                if (token.StartsWith("coins=", StringComparison.Ordinal))
                {
                    if (rule.Coins.HasValue || !int.TryParse(token.Substring(6), NumberStyles.None, CultureInfo.InvariantCulture, out int coins))
                        throw new InvalidDataException($"Invalid or duplicate coin price for {id}: '{token}'.");
                    rule.Coins = coins;
                }
                else if (token == "free" && materials == null)
                {
                    free = true;
                    materials = new Dictionary<string, int>(StringComparer.Ordinal);
                }
                else
                {
                    int colon = token.LastIndexOf(':');
                    if (free || colon <= 0 || !int.TryParse(token.Substring(colon + 1), NumberStyles.None, CultureInfo.InvariantCulture, out int count) || count < 1)
                        throw new InvalidDataException($"Invalid material cost for {id}: '{token}'. Use Material:positiveCount or free.");
                    string material = Uri.UnescapeDataString(token.Substring(0, colon));
                    if (string.IsNullOrWhiteSpace(material)) throw new InvalidDataException($"Missing material prefab ID for {id}.");
                    materials ??= new Dictionary<string, int>(StringComparer.Ordinal);
                    if (materials.ContainsKey(material)) throw new InvalidDataException($"Duplicate material {material} for {id}.");
                    materials.Add(material, count);
                }
            }
            rule.Materials = materials;
            result.Add(id, rule);
        }
        return result;
    }

    internal static IEnumerable<KeyValuePair<string, int>> OrderMaterials(IReadOnlyDictionary<string, int> materials) =>
        materials.OrderBy(pair => pair.Key == "Coins").ThenBy(pair => pair.Key, StringComparer.Ordinal);

    internal static string FormatRow(string id, bool lookEnabled, bool requireDiscovery, string family,
        IReadOnlyDictionary<string, int>? materials, int? coins)
    {
        var line = new StringBuilder(QuoteKey(id)).Append(lookEnabled ? ": true, " : ": false, ")
            .Append(requireDiscovery ? "true, " : "false, ").Append(family);
        if (materials?.Count == 0) line.Append(", free");
        if (materials != null)
            foreach (var cost in OrderMaterials(materials))
                line.Append(", ").Append(Uri.EscapeDataString(cost.Key)).Append(':').Append(cost.Value.ToString(CultureInfo.InvariantCulture));
        if (coins.HasValue) line.Append(", coins=").Append(coins.Value.ToString(CultureInfo.InvariantCulture));
        return line.ToString();
    }

    private static string QuoteKey(string id)
    {
        if (id.Length > 0 && char.IsLetter(id[0]) && id.All(c => char.IsLetterOrDigit(c) || c is '_' or '-' or '.')) return id;
        var quoted = new StringBuilder("\"");
        foreach (char c in id)
        {
            if (c is '"' or '\\') quoted.Append('\\').Append(c);
            else if (char.IsControl(c) || c is '\u0085' or '\u2028' or '\u2029')
                quoted.Append("\\u").Append(((int)c).ToString("X4", CultureInfo.InvariantCulture));
            else quoted.Append(c);
        }
        return quoted.Append('"').ToString();
    }
}
