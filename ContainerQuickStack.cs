using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using ItemData = ItemDrop.ItemData;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    private static bool _containerQuickStackHoldConsumed;

    internal static bool TryHandleVanillaPlaceStacks(InventoryGui gui)
    {
        if (gui != null && InventoryCompatibility.PathOfValheimanActions.IsSpecialContainer(gui.m_currentContainer)) return false;
        if (gui == null || gui.m_currentContainer == null)
        {
            return false;
        }

        if (TryHandleSharedContainerButton(Player.m_localPlayer, () => QuickStackCurrentContainer(Player.m_localPlayer))) return true;
        if (IsContainerAreaTransferActive() && !IsReplayingSharedContainerInteraction)
        {
            ShowContainerNotReady();
            return true;
        }

        ContainerAccessMode accessMode = GetContainerAccessMode(
            gui.m_currentContainer,
            allowLocalWithoutZNetView: true);
        if (accessMode != ContainerAccessMode.DirectOwner)
        {
            return false;
        }

        QuickStackCurrentContainer(Player.m_localPlayer);
        return true;
    }

    internal static bool TryHandleContainerStackAll(Container container)
    {
        if (NativeContainerHandoff.IsRequestBlocked(container)) return true;
        if (InventoryCompatibility.PathOfValheimanActions.IsSpecialContainer(container)) return false;
        if (ShouldSuppressContainerStackAllForRestock(container))
        {
            return true;
        }

        Player? player = Player.m_localPlayer;
        if (player == null || player.m_isLoading || container == null || container.m_inventory == null)
        {
            return false;
        }

        if (IsContainerQuickStackShortcutHeld() && _containerQuickStackHoldConsumed)
        {
            // Vanilla Show/Hide and the hover handler share one Use press.
            return true;
        }

        if (!CanUseTidyPackActions())
        {
            if (!_containerQuickStackHoldConsumed) RequireTidyPackActions(player);
            _containerQuickStackHoldConsumed = true;
            return true; // Do not fall through to vanilla's hold-to-stack path.
        }

        if (!HasContainerPlayerAccess(player, container, flashGuardStone: true))
        {
            player.Message(MessageHud.MessageType.Center, "$msg_cantopen", 0, null);
            return true;
        }

        if (IsContainerAreaTransferActive())
        {
            ShowContainerNotReady();
            return true;
        }

        Inventory playerInventory = ((Humanoid)player).GetInventory();
        if (playerInventory == null)
        {
            return false;
        }

        if (TryStartContainerAreaTransfer(player, playerInventory, container, quickStack: true))
        {
            _containerQuickStackHoldConsumed = IsContainerQuickStackShortcutHeld();
            return true;
        }

        // A rejected area request must not fall through to an unguarded write.
        if (!HasExternalMultiUserChestActive && IsContainerAreaEligible(container))
        {
            ShowContainerNotReady();
            return true;
        }

        if (!CanMutateContainerDirectly(container, allowLocalWithoutZNetView: true))
        {
            return false;
        }

        QuickStackIntoContainer(player, playerInventory, container);
        _containerQuickStackHoldConsumed = IsContainerQuickStackShortcutHeld();
        return true;
    }

    private static void HandleContainerQuickStackHotkey(Player player)
    {
        if (!IsContainerQuickStackShortcutHeld())
        {
            _containerQuickStackHoldConsumed = false;
            ResetContainerHold(InventoryPanels.ContainerQuickStackHold);
            return;
        }

        // A late Show or vanilla's post-stack Hide must not start a second run.
        if (_containerQuickStackHoldConsumed || InventoryGui.IsVisible())
        {
            return;
        }

        HandleContainerHoldHotkey(
            player,
            InventoryPanels.ContainerQuickStackHold,
            TryGetContainerQuickStackHotkeyContext,
            TryQuickStackFromHoveredContainer);
    }

    private static bool TryGetContainerQuickStackHotkeyContext(Player player, out Container container)
    {
        container = null!;
        if (player == null ||
            InventoryGui.IsVisible() ||
            ShouldBlockGlobalHotkeys(player) ||
            IsContainerRestockShortcutHeld() ||
            !IsContainerQuickStackShortcutHeld())
        {
            return false;
        }

        Container? hovered = GetHoveredContainer(player);
        if (hovered == null ||
            player.m_isLoading ||
            hovered.m_inventory == null ||
            !CanHandleContainerAreaAction(player, hovered))
        {
            return false;
        }

        container = hovered;
        return true;
    }

    private static bool IsContainerQuickStackShortcutHeld() =>
        ZInput.GetButton("Use") || ZInput.GetButton("JoyUse");

    private static bool TryQuickStackFromHoveredContainer(Player player, Container container)
    {
        if (!RequireTidyPackActions(player))
        {
            _containerQuickStackHoldConsumed = true;
            return true;
        }
        if (container == null ||
            container.m_inventory == null ||
            !CanHandleContainerAreaAction(player, container))
        {
            return false;
        }

        if (IsContainerAreaTransferActive())
        {
            return true;
        }

        Inventory playerInventory = ((Humanoid)player).GetInventory();
        if (playerInventory == null)
        {
            return false;
        }

        bool started = TryStartContainerAreaTransfer(player, playerInventory, container, quickStack: true);
        if (started)
        {
            _containerQuickStackHoldConsumed = IsContainerQuickStackShortcutHeld();
        }

        return started;
    }

    internal static void QuickStackCurrentContainer(Player? player)
    {
        if (TryHandleSharedContainerButton(player, () => QuickStackCurrentContainer(player))) return;
        if (!TryGetActionContext(player, out Player localPlayer, out Inventory playerInventory, out Container container, out _))
        {
            return;
        }

        QuickStackIntoContainer(localPlayer, playerInventory, container);
    }

    private static void QuickStackIntoContainer(Player localPlayer, Inventory playerInventory, Container container)
    {
        List<ItemData> candidates = playerInventory.m_inventory
            .Where(item => ShouldQuickStackItem(localPlayer, playerInventory, item))
            .ToList();
        candidates.Sort((a, b) => -CompareGridOrder(a.m_gridPos, b.m_gridPos));

        InventoryGui.instance?.SetupDragItem(null, null, 0);
        // Drag cleanup can invoke callbacks; recheck before entering the move.
        int moved = localPlayer != null && container != null && !IsUnityNull(container) && container.m_inventory != null
            ? QuickStackItemsIntoContainer(localPlayer, playerInventory, container.m_inventory, candidates)
            : 0;
        if (moved > 0)
        {
            playerInventory.Changed();
            ClearCraftingRequirementAvailabilityCache();
        }

        ShowContainerActionResult(localPlayer, "$inventoryslots_action_stack", "Stack", moved);
    }

    private static bool ShouldQuickStackItem(Player player, Inventory inventory, ItemData item) =>
        GetQuickStackTransferAmount(player, inventory, item) > 0;

    private static int GetQuickStackTransferAmount(Player player, Inventory inventory, ItemData item)
    {
        if (item?.m_shared == null ||
            !(item.m_shared.m_maxStackSize > 1 ||
              item.m_shared.m_maxStackSize == 1 && item.m_shared.m_itemType == ItemData.ItemType.Material) ||
            !IsRegularActionItem(player, inventory, item) ||
            IsEquippedContainerMoveSource(player, item) || !CanUseContainerActionStacking(item)) return 0;

        return IsFavoriteProtected(player, inventory, item)
            ? RestockTargetLimitCore.ResolveQuickStackAmount(InventoryDefinitions.RestockTargetStackLimits,
                GetRestockTargetLookupTokens(item), item.m_shared.m_maxStackSize, item.m_stack,
                _defaultRestockPercent?.Value ?? 50, _invalidRestockTargetKeys)
            : Math.Max(0, item.m_stack);
    }

    private static int QuickStackItemsIntoContainer(Player player, Inventory playerInventory, Inventory containerInventory, List<ItemData> candidates)
    {
        if (containerInventory == null || candidates.Count == 0)
        {
            return 0;
        }

        HashSet<string> acceptedNames = new(containerInventory.m_inventory
            .Where(item => item?.m_shared != null)
            .Select(item => item.m_shared.m_name), System.StringComparer.OrdinalIgnoreCase);
        if (acceptedNames.Count == 0)
        {
            return 0;
        }

        int moved = 0;
        foreach (ItemData item in candidates)
        {
            if (!playerInventory.m_inventory.Contains(item) || item?.m_shared == null || !acceptedNames.Contains(item.m_shared.m_name))
            {
                continue;
            }

            if (MoveItemToContainerTopFirst(player, playerInventory, containerInventory, item, quickStack: true) > 0)
            {
                moved++;
            }
        }

        if (moved > 0)
        {
            containerInventory.Changed();
        }

        return moved;
    }

    private static void StoreAllToCurrentContainer(Player? player)
    {
        if (!TryGetActionContext(player, out Player localPlayer, out Inventory playerInventory, out _, out Inventory containerInventory))
        {
            return;
        }

        List<ItemData> candidates = playerInventory.m_inventory
            .Where(item => ShouldStoreAllItem(localPlayer, playerInventory, item))
            .ToList();
        candidates.Sort((a, b) => CompareGridOrder(a.m_gridPos, b.m_gridPos));

        InventoryGui.instance.SetupDragItem(null, null, 0);
        int moved = 0;
        foreach (ItemData item in candidates)
        {
            if (!playerInventory.m_inventory.Contains(item))
            {
                continue;
            }

            if (MoveItemToContainerTopFirst(localPlayer, playerInventory, containerInventory, item) > 0)
            {
                moved++;
                if (item.m_equipped)
                {
                    localPlayer.RemoveEquipAction(item);
                    localPlayer.UnequipItem(item, false);
                }
            }
        }

        if (moved > 0)
        {
            playerInventory.Changed();
            containerInventory.Changed();
            ClearCraftingRequirementAvailabilityCache();
        }

    }

    private static int MoveItemToContainerTopFirst(
        Player player,
        Inventory sourceInventory,
        Inventory targetInventory,
        ItemData source,
        bool quickStack = false)
    {
        if (sourceInventory == null ||
            targetInventory == null ||
            ReferenceEquals(sourceInventory, targetInventory) ||
            source?.m_shared == null ||
            !sourceInventory.m_inventory.Contains(source) ||
            IsEquippedContainerMoveSource(player, source))
        {
            return 0;
        }

        int movedAmount = 0;
        if (source.m_shared.m_maxStackSize > 1 &&
            CanUseContainerActionStacking(source))
        {
            IEnumerable<ItemData> compatibleTargets = targetInventory.m_inventory
                .Where(target =>
                    target?.m_shared != null &&
                    target.m_stack < target.m_shared.m_maxStackSize &&
                    CanShareInventoryStack(target, source));
            if (!IsTrustedCustomDataStackingItem(source))
            {
                compatibleTargets = compatibleTargets
                    .OrderBy(target => target.m_gridPos.y)
                    .ThenBy(target => target.m_gridPos.x);
            }

            // Trusted custom-data mods patch the vanilla stack search and use
            // inventory insertion order to choose and merge their stack data.
            List<ItemData> stackTargets = compatibleTargets.ToList();

            foreach (ItemData target in stackTargets)
            {
                if (!sourceInventory.m_inventory.Contains(source) ||
                    source.m_stack <= 0 ||
                    IsEquippedContainerMoveSource(player, source))
                {
                    break;
                }

                if (!targetInventory.m_inventory.Contains(target) ||
                    target?.m_shared == null ||
                    !CanShareInventoryStack(target, source))
                {
                    continue;
                }

                int available = quickStack ? GetQuickStackTransferAmount(player, sourceInventory, source) : source.m_stack;
                if (available <= 0) return movedAmount;
                int amount = Math.Min(target.m_shared.m_maxStackSize - target.m_stack, available);
                if (amount <= 0)
                {
                    continue;
                }

                int before = source.m_stack;
                bool movedOk = targetInventory.MoveItemToThis(
                    sourceInventory,
                    source,
                    amount,
                    target.m_gridPos.x,
                    target.m_gridPos.y);
                movedAmount += CountMovedFromContainerSource(
                    sourceInventory,
                    source,
                    before,
                    amount,
                    movedOk);
            }
        }

        for (int y = 0;
             y < targetInventory.GetHeight() &&
             sourceInventory.m_inventory.Contains(source) &&
             source.m_stack > 0;
             y++)
        {
            for (int x = 0; x < targetInventory.GetWidth(); x++)
            {
                if (targetInventory.GetItemAt(x, y) != null)
                {
                    continue;
                }

                if (IsEquippedContainerMoveSource(player, source))
                {
                    return movedAmount;
                }

                int before = source.m_stack;
                int requestedAmount = quickStack ? GetQuickStackTransferAmount(player, sourceInventory, source) : source.m_stack;
                if (requestedAmount <= 0) return movedAmount;
                bool movedOk = targetInventory.MoveItemToThis(
                    sourceInventory,
                    source,
                    requestedAmount,
                    x,
                    y);
                int moved = CountMovedFromContainerSource(
                    sourceInventory,
                    source,
                    before,
                    requestedAmount,
                    movedOk);
                movedAmount += moved;
                if (moved == 0)
                {
                    return movedAmount;
                }

                if (!sourceInventory.m_inventory.Contains(source) ||
                    source.m_stack <= 0)
                {
                    return movedAmount;
                }
            }
        }

        return movedAmount;
    }

    private static bool ShouldStoreAllItem(Player player, Inventory inventory, ItemData item)
    {
        return item?.m_shared != null &&
               IsRegularActionItem(player, inventory, item) &&
               !IsFavoriteProtected(player, inventory, item) &&
               !IsEquippedContainerMoveSource(player, item);
    }

    private static bool IsEquippedContainerMoveSource(Player player, ItemData item)
    {
        if (player == null || item == null || item.m_equipped)
        {
            return true;
        }

        try
        {
            return player.IsItemEquiped(item);
        }
        catch
        {
            return true;
        }
    }
}
