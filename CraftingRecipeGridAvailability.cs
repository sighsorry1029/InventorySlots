using System;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    private static int GetCraftingRecipeGridAvailabilityHash(InventoryGui gui, int pageStart, CraftingTabAdapterState adapter)
    {
        unchecked
        {
            var view = CraftingRecipes.View;
            int end = Math.Min(view.Count, pageStart + GetCraftingRecipeGridCapacity());
            int start = Math.Max(0, pageStart);
            int hash = 17;
            if (start >= end) return hash;
            // Ordinary recipes use CanCraft directly. Only masking and custom
            // tab actions can give a different answer for the same pair.
            bool hasActionOverride = adapter.Kind != CraftingTabAdapterKind.Vanilla || TryGetVeiledRecipesApi(out _);
            for (int index = start; index < end; index++)
            {
                CraftingRecipeViewEntry entry = view[index];
                InventoryGui.RecipeDataPair pair = entry.Pair;
                int flags = pair.Recipe != null && pair.Recipe.m_enabled ? 1 : 0;
                if (pair.CanCraft) flags |= 2;
                if (hasActionOverride && IsCraftingRecipeActionAvailable(pair, entry.OriginalIndex, adapter)) flags |= 4;
                hash = hash * 31 + entry.OriginalIndex;
                hash = hash * 31 + flags;
            }

            return hash;
        }
    }
}
