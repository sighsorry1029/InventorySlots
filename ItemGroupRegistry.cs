using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;

namespace InventorySlots;

internal sealed class BuiltInItemGroupSection
{
    public BuiltInItemGroupSection(string yamlName, string id, string label, string iconPrefab, params string[] subgroups)
    {
        YamlName = yamlName;
        Id = id;
        Label = label;
        IconPrefab = iconPrefab;
        Subgroups = subgroups;
    }

    public string YamlName { get; }
    public string Id { get; }
    public string Label { get; }
    public string IconPrefab { get; }
    public IReadOnlyList<string> Subgroups { get; }
}

internal static class ItemGroupRegistry
{
    public static readonly IReadOnlyList<BuiltInItemGroupSection> Sections = new List<BuiltInItemGroupSection>
    {
        new("Melee", "melee", "Melee", "AxeStone", "sword", "axe", "club", "knife", "spear", "polearm", "fists", "shield", "pickaxe", "tool", "tankards"),
        new("Ranged", "ranged", "Range", "Bow", "bow", "arrow", "crossbow", "bolt", "bomb"),
        new("Magic", "magic", "Magic", "Eitr", "elementalmagic", "bloodmagic"),
        new("Equipment", "armor", "Equipment", "HelmetLeather", "helmet", "chest", "legs", "cape", "utility", "trinket"),
        new("Food", "food", "Food", "CookedMeat", "food", "foodprep", "feast"),
        new("Consumable", "consumable", "Consumable", "MeadHealthMinor", "mead", "meadbase", "potion"),
        new("Misc", "misc", "Misc", "Dandelion", "trophy", "valuable", "fish", "bait", "ammo", "material")
    };

    internal static readonly string[] FoodStatGroups = { "healthfood", "staminafood", "eitrfood" };
    // Inventory/container sorting retains the group membership used by item rules.
    internal static readonly string[] InventorySortSections = { "melee", "ranged", "magic", "armor", "food", "consumable", "meadbase", "misc" };

    internal static readonly Dictionary<string, string[]> MeleeFamilyOrder = new(StringComparer.Ordinal)
    {
        ["sword"] = new[] { "1hsword", "greatsword", "dualsword" },
        ["axe"] = new[] { "1haxe", "battleaxe", "dualaxe" },
        ["club"] = new[] { "1hclub", "sledge", "dualclub" },
        ["knife"] = new[] { "1hknife", "dualknife" },
        ["spear"] = new[] { "standardspear", "warpike" },
        ["shield"] = new[] { "buckler", "standardshield", "towershield" }
    };

    internal static readonly HashSet<string> MeleeFamilyIds = new(MeleeFamilyOrder.Values.SelectMany(ids => ids), StringComparer.Ordinal);

    // Each classification pass shares its ordered lists. A replacement order after
    // YAML reload gets its own mapping; old orders are free to be collected.
    private static readonly ConditionalWeakTable<List<string>, int[]> MeleeDividerRanks = new();

    internal static int GetDividerGroupRank(string section, int rank, Dictionary<string, List<string>>? orders)
    {
        if (section is not ("melee" or "food") || rank < 0 || rank == int.MaxValue ||
            orders == null || !orders.TryGetValue(section, out var order)) return rank;
        if (section == "food")
            return rank < order.Count && Array.IndexOf(FoodStatGroups, order[rank]) >= 0 ? -1 : rank;
        var parents = MeleeDividerRanks.GetValue(order, BuildMeleeDividerRanks);
        return rank < parents.Length ? parents[rank] : rank;
    }

    private static int[] BuildMeleeDividerRanks(List<string> order)
    {
        var parents = new List<int>(order.Count);
        foreach (string group in order)
        {
            int first = parents.Count;
            int count = MeleeFamilyOrder.TryGetValue(group, out var families) ? families.Length : 1;
            for (int i = 0; i < count; i++) parents.Add(first);
        }
        return parents.ToArray();
    }

    // The original appearance families use the parent name for the ordinary variant.
    internal static int OrdinaryMeleeFamilyOffset(string group) => group == "shield" ? 1 : 0;

    internal static readonly IReadOnlyDictionary<string, BuiltInItemGroupSection> SectionsById =
        Sections.ToDictionary(section => section.Id, StringComparer.Ordinal);

    // Item-rule names also include aggregates and exact families absent from the default order.
    internal static readonly HashSet<string> BuiltInGroupIds = new(
        GlobalSubgroupOrder().Concat(SectionsById.Keys).Concat(FoodStatGroups).Concat(MeleeFamilyIds)
            .Concat(new[] { "all", "equipment" }), StringComparer.OrdinalIgnoreCase);

    public static bool TryNormalizeSectionId(string? rawId, out string sectionId)
    {
        sectionId = "";
        if (string.IsNullOrWhiteSpace(rawId))
        {
            return false;
        }

        string trimmed = rawId!.Trim();
        if (trimmed == "Meadbase")
        {
            sectionId = "meadbase";
            return true;
        }
        BuiltInItemGroupSection? section = Sections.FirstOrDefault(candidate =>
            string.Equals(candidate.YamlName, trimmed, StringComparison.Ordinal));
        if (section == null)
        {
            return false;
        }

        sectionId = section.Id;
        return true;
    }

    public static IEnumerable<string> GlobalSubgroupOrder() =>
        Sections.SelectMany(section => section.Subgroups).Distinct(StringComparer.OrdinalIgnoreCase);
}
