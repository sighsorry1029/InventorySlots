using System.Collections.Generic;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    private static List<CraftingRecipeGroupFilter> CreateCraftingRecipeGroupFilters()
    {
        List<CraftingRecipeGroupFilter> filters = new()
        {
            new("favorite", "Favor", _ => false)
        };

        foreach (BuiltInItemGroupSection section in ItemGroupRegistry.Sections)
        {
            string sectionId = section.Id;
            filters.Add(new CraftingRecipeGroupFilter(
                sectionId,
                section.Label,
                sectionId switch
                {
                    "ranged" => MatchesRangedDisplaySection,
                    "misc" => _ => true, // The final button collects everything the preceding sections left over.
                    _ => item => ItemMatchesTopLevelGroup(item, sectionId)
                },
                iconPrefab: section.IconPrefab));
        }

        return filters;
    }

}
