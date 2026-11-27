using System;
using System.Collections.Generic;
using HarvestSeedVisitor = System.Action<string, string, float, float, float, bool>;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    internal sealed class EncyclopediaSeedDrop(float wildChance, float plantedChance, float farmingMultiplier, bool requiresCuttings)
    {
        internal readonly float WildChance = wildChance, PlantedChance = plantedChance, FarmingMultiplier = farmingMultiplier;
        internal readonly bool RequiresCuttings = requiresCuttings;
        internal float WildChanceAt100 => Math.Min(1f, WildChance * FarmingMultiplier);
        internal float PlantedChanceAt100 => Math.Min(1f, PlantedChance * FarmingMultiplier);
    }

    private static partial class BrowserDrops
    {
        internal static readonly Provider<HarvestSeedVisitor> Seeds =
            new("sighsorry.Groundwork", "Groundwork.CultivationSeedCatalog", api =>
                (Action<HarvestSeedVisitor>)Delegate.CreateDelegate(typeof(Action<HarvestSeedVisitor>), api, "VisitHarvestSeeds"));
    }

    internal sealed partial class EncyclopediaCatalog
    {
        private static void IndexHarvestSeeds(Dictionary<string, EncyclopediaItem> items, object? revision)
        {
            if (revision == null) return;
            var routes = new List<EncyclopediaRelation>();
            if (!BrowserDrops.Seeds.Visit(revision, (plant, seed, wild, planted, multiplier, cuttings) =>
            {
                if (!(wild >= 0f && wild <= 1f && planted >= 0f && planted <= 1f && multiplier >= 1f) ||
                    float.IsInfinity(multiplier) || (wild == 0f && planted == 0f) ||
                    !items.TryGetValue(plant, out var source) || !items.TryGetValue(seed, out var output)) return;
                routes.Add(new EncyclopediaRelation(EncyclopediaMethod.Harvest, new[] { new EncyclopediaYield(output, 1, 1) },
                    new[] { (source, 1) }, seedDrop: new EncyclopediaSeedDrop(wild, planted, multiplier, cuttings)));
            })) return;
            // A provider failure midway through a visit must not leave partial links on either page.
            foreach (var route in routes) Record(route);
        }
    }
}
