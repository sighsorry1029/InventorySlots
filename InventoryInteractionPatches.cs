using HarmonyLib;

namespace InventorySlots;

[HarmonyPatch(typeof(Chat), nameof(Chat.HasFocus))]
internal static class ChatHasFocusInventorySlotsInputPatch
{
    [System.ThreadStatic] private static bool _ignoreCodexSearch;

    internal static bool HasFocusForCodexScroll(Chat chat)
    {
        // Keep the game's answer and other mods' focus guards when Codex polls its own wheel.
        bool previous = _ignoreCodexSearch;
        _ignoreCodexSearch = true;
        try { return chat.HasFocus(); }
        finally { _ignoreCodexSearch = previous; }
    }

    private static void Postfix(ref bool __result)
    {
        // Sample the gesture even if TMP still has focus: EventSystem can deselect
        // it later in this frame, before PlayerController consumes the same press.
        __result = InventorySlotsPlugin.IsItemLinkInputBlocked() || __result ||
                   InventorySlotsPlugin.IsCraftingSearchFocused(includeCodex: !_ignoreCodexSearch) ||
                   !_ignoreCodexSearch && InventorySlotsPlugin.IsCodexPickerCancelReserved() ||
                   InventorySlotsPlugin.IsItemRuleInputBlocked();
    }
}

[HarmonyPatch(typeof(Player), nameof(Player.UseHotbarItem))]
internal static class PlayerUseHotbarItemQuickSlotModifierPatch
{
    private static bool Prefix(Player __instance, int index)
    {
        return !InventorySlotsPlugin.ShouldSuppressVanillaHotbarItemUse(__instance, index);
    }
}

[HarmonyPatch(typeof(InventoryGui), "OnSelectedItem")]
internal static class InventoryGuiDragSlotItemOutPatch
{
    [HarmonyPriority(Priority.First)]
    private static bool Prefix(InventoryGui __instance, InventoryGrid grid, Vector2i pos, InventoryGrid.Modifier mod)
    {
        if (InventorySlotsPlugin.ShouldBlockContainerPreviewInteraction(__instance))
        {
            return false;
        }

        InventorySlotsPlugin.TryPinInventoryItemTooltipFromSelection(__instance, grid, pos, mod);
        return !InventorySlotsPlugin.TryHandleRegularItemDragIntoEquipmentSlot(__instance, grid, pos, mod) &&
               !InventorySlotsPlugin.TryHandleSlotItemDragOut(__instance, grid, pos, mod);
    }
}

[HarmonyPatch(typeof(InventoryGui), "OnRightClickItem")]
internal static class InventoryGuiContainerPreviewRightClickPatch
{
    [HarmonyPriority(Priority.First)]
    private static bool Prefix(InventoryGui __instance)
    {
        return !InventorySlotsPlugin.ShouldBlockContainerPreviewInteraction(__instance);
    }
}

[HarmonyPatch(typeof(InventoryGui), "SetupDragItem")]
internal static class InventoryGuiContainerPreviewDragPatch
{
    private static bool Prefix(InventoryGui __instance, ItemDrop.ItemData? item)
    {
        if (InventorySlotsPlugin.ShouldBlockContainerPreviewInteraction(__instance)) return false;
        InventorySlotsPlugin.RecordAppearanceItemDrag(__instance, item != null);
        return true;
    }
}

[HarmonyPatch(typeof(InventoryGui), "OnDropOutside")]
internal static class InventoryGuiDropSlotItemOutsidePatch
{
    private static bool Prefix(InventoryGui __instance)
    {
        if (InventorySlotsPlugin.ShouldBlockContainerPreviewInteraction(__instance))
        {
            return false;
        }

        return !InventorySlotsPlugin.TryHandleSlotItemDropOutside(__instance);
    }
}

[HarmonyPatch(typeof(InventoryGrid), "OnLeftDown")]
internal static class InventoryGridFavoriteLeftClickPatch
{
    private static bool Prefix(InventoryGrid __instance, UIInputHandler clickHandler)
    {
        return InventorySlotsPlugin.HandleFavoriteClick(__instance, clickHandler, leftClick: true);
    }
}

[HarmonyPatch(typeof(InventoryGrid), "OnRightDown")]
internal static class InventoryGridFavoriteRightClickPatch
{
    private static bool Prefix(InventoryGrid __instance, UIInputHandler element)
    {
        return InventorySlotsPlugin.HandleFavoriteClick(__instance, element, leftClick: false);
    }
}

[HarmonyPatch(typeof(InventoryGui), "UpdateInventory")]
internal static class InventoryGuiUpdateInventoryPatch
{
    // Native Update cached visibility before Hide. Do not reset cell visibility
    // in its final same-frame update while the closing layout is frozen.
    private static bool Prefix(InventoryGui __instance) =>
        !InventorySlotsPlugin.IsInventoryClosingLayoutPending(__instance);

    private static void Postfix(InventoryGrid ___m_playerGrid, Player player)
    {
        InventorySlotsPlugin.OnInventoryGuiUpdateInventory(___m_playerGrid, player);
    }
}
