using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using ItemData = ItemDrop.ItemData;

namespace InventoryActions;

public sealed partial class InventoryActionsPlugin
{
    private static bool _vanillaQuickStackHoldConsumed;

    private enum RestockMode
    {
        CurrentContainerMatchingStacks,
        AreaFavoriteRestock
    }

    internal static bool TryHandleVanillaPlaceStacks(InventoryGui gui)
    {
        if (gui != null && InventoryCompatibility.PathOfValheimanActions.IsSpecialContainer(gui.m_currentContainer)) return false;
        if (gui == null || gui.m_currentContainer == null)
        {
            return false;
        }

        if (!CanMutateContainerDirectly(gui.m_currentContainer, allowLocalWithoutZNetView: true))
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
        Player? player = Player.m_localPlayer;
        // Alt+Use can reach vanilla StackAll while held. Keep it reserved for
        // favorite restock even before a remote container grants ownership.
        if (player != null && !InventoryGui.IsVisible() && IsContainerRestockShortcutHeld() && GetHoveredContainer(player) == container)
        {
            return true;
        }
        if (player == null || player.m_isLoading || container == null || container.m_inventory == null)
        {
            return false;
        }

        if (!CanUseTidyPackActions())
        {
            if (!_vanillaQuickStackHoldConsumed) RequireTidyPackActions(player);
            _vanillaQuickStackHoldConsumed = true;
            return true; // Do not fall through to vanilla's hold-to-stack path.
        }

        if (HasExternalMultiUserChestActive && !InventoryGui.IsVisible() && GetHoveredContainer(player) == container &&
            CanUseMucTransferContainer(player, container, container, AreaContainerActionKind.QuickStack))
        {
            if (_mucTransfer != null || _mucTransferPending != null ||
                IsContainerQuickStackShortcutHeld() && _vanillaQuickStackHoldConsumed) return true;
            Inventory? inventory = GetPlayerInventory(player);
            if (inventory != null) StartMucTransfer(player, inventory, container, AreaContainerActionKind.QuickStack);
            _vanillaQuickStackHoldConsumed = IsContainerQuickStackShortcutHeld();
            return true; // Do not also send vanilla's ownership/StackAll request.
        }

        if (UsesVanillaContainerProtocol && !HasExternalMultiUserChestActive && IsAreaContainerEligible(container))
        {
            if (_areaContainerTransfer != null ||
                IsContainerQuickStackShortcutHeld() && _vanillaQuickStackHoldConsumed) return true;
            Inventory? inventory = GetPlayerInventory(player);
            if (inventory != null)
                QuickStackIntoContainers(player, inventory, container, includeArea: true);
            _vanillaQuickStackHoldConsumed = IsContainerQuickStackShortcutHeld();
            // The native response belongs to our handoff, never vanilla StackAll.
            return true;
        }

        if (!CanMutateContainerDirectly(container, allowLocalWithoutZNetView: true))
        {
            return false;
        }

        Inventory? playerInventory = GetPlayerInventory(player);
        if (playerInventory == null)
        {
            return false;
        }

        return QuickStackIntoContainers(player, playerInventory, container, includeArea: true);
    }

    internal static bool TryHandleSafeTakeAll(InventoryGui gui)
    {
        if (gui != null && InventoryCompatibility.PathOfValheimanActions.IsSpecialContainer(gui.m_currentContainer)) return false;
        Player? player = Player.m_localPlayer;
        if (player == null || player.m_isLoading || gui == null || gui.m_currentContainer == null || gui.m_currentContainer.m_inventory == null)
        {
            return false;
        }

        Container container = gui.m_currentContainer;
        if (!CanMutateContainerDirectly(container, allowLocalWithoutZNetView: true))
        {
            if (CanDelegateTakeAllToExternalMultiUserChest(player, container))
            {
                return false;
            }

            player.Message(MessageHud.MessageType.Center, LocalizeUi("$inventoryactions_container_not_ready", "Container is not ready."), 0, null);
            return true;
        }

        Inventory? playerInventory = GetPlayerInventory(player);
        Inventory containerInventory = container.m_inventory;
        if (playerInventory == null || containerInventory == null)
        {
            return false;
        }

        TombStone? tombstone = container.GetComponent<TombStone>();
        gui.SetupDragItem(null, null, 0);
        int movedStacks = SafeTakeAllItems(player, playerInventory, containerInventory);
        if (movedStacks > 0)
        {
            NotifyInventoryChanged(playerInventory);
            NotifyInventoryChanged(containerInventory);
        }

        if (tombstone != null && containerInventory.NrOfItems() == 0)
        {
            tombstone.OnTakeAllSuccess();
        }

        return true;
    }

    internal static bool TryHandleTopFirstMoveSelectedItem(InventoryGui gui, InventoryGrid grid, ItemData item, InventoryGrid.Modifier mod)
    {
        if (gui == null ||
            grid == null ||
            item?.m_shared == null ||
            mod != InventoryGrid.Modifier.Move ||
            item.m_shared.m_questItem ||
            gui.m_dragGo != null)
        {
            return false;
        }

        Player? player = Player.m_localPlayer;
        Container? container = gui.m_currentContainer;
        // Consume moves from PoV-managed cells before delegating to any container
        // protocol, and before the normal Ctrl-move path can unequip the item.
        if (IsPathOfValheimanProtectedCell(grid.GetInventory(), item.m_gridPos)) return true;
        if (InventoryCompatibility.PathOfValheimanActions.IsSpecialContainer(container)) return false;
        if (player == null ||
            player.IsTeleporting() ||
            container == null ||
            container.m_inventory == null ||
            !CanMutateContainerDirectly(container, allowLocalWithoutZNetView: true))
        {
            return false;
        }

        Inventory? playerInventory = GetPlayerInventory(player);
        Inventory sourceInventory = grid.GetInventory();
        Inventory containerInventory = container.m_inventory;
        if (playerInventory == null || sourceInventory == null)
        {
            return false;
        }

        Inventory? targetInventory = null;
        if (sourceInventory == containerInventory)
        {
            targetInventory = playerInventory;
        }
        else if (sourceInventory == playerInventory)
        {
            targetInventory = containerInventory;
        }

        if (targetInventory == null)
        {
            return false;
        }

        if (!CanMoveItemToInventoryTopFirst(sourceInventory, targetInventory, item))
        {
            return true;
        }

        if (sourceInventory == playerInventory && ((Humanoid)player).IsItemEquiped(item))
        {
            player.RemoveEquipAction(item);
            ((Humanoid)player).UnequipItem(item, false);
        }

        int movedAmount = MoveItemToInventoryTopFirst(sourceInventory, targetInventory, item);
        if (movedAmount > 0)
        {
            NotifyInventoryChanged(playerInventory);
            NotifyInventoryChanged(containerInventory);
            gui.m_moveItemEffects.Create(gui.transform.position, Quaternion.identity);
        }

        return true;
    }

    private static int SafeTakeAllItems(Player player, Inventory playerInventory, Inventory containerInventory)
    {
        List<Vector2i> actionSlots = GetPlayerActionSlots(player, playerInventory);
        HashSet<Vector2i> allowedSlots = new(actionSlots);

        List<ItemData> sourceItems = containerInventory.m_inventory
            .Where(item => item?.m_shared != null)
            .OrderBy(item => item.m_gridPos.y)
            .ThenBy(item => item.m_gridPos.x)
            .ToList();

        int movedStacks = 0;
        foreach (ItemData source in sourceItems)
        {
            if (!containerInventory.m_inventory.Contains(source))
            {
                continue;
            }

            int before = source.m_stack;
            int movedAmount = MoveItemToInventoryTopFirst(containerInventory, playerInventory, source, allowedSlots);
            if (movedAmount > 0 && (!containerInventory.m_inventory.Contains(source) || source.m_stack < before))
            {
                movedStacks++;
            }
        }

        return movedStacks;
    }

    private static void QuickStackCurrentContainer(Player? player)
    {
        if (!TryGetActionContext(player, out Player localPlayer, out Inventory playerInventory, out Container container, out _))
        {
            return;
        }

        QuickStackIntoContainers(localPlayer, playerInventory, container, includeArea: false);
    }

    private static bool QuickStackIntoContainers(Player localPlayer, Inventory playerInventory, Container container, bool includeArea)
    {
        if (includeArea)
        {
            if (!RequireTidyPackActions(localPlayer)) return true;
            if (HasExternalMultiUserChestActive)
                return StartMucTransfer(localPlayer, playerInventory, container, AreaContainerActionKind.QuickStack);
            return TryStartAreaContainerTransfer(
                localPlayer,
                playerInventory,
                container,
                AreaContainerActionKind.QuickStack);
        }

        List<ItemData> candidates = GetQuickStackCandidates(localPlayer, playerInventory);
        InventoryGui.instance?.SetupDragItem(null, null, 0);
        int moved = !IsUnityNull(container) && container.m_inventory != null
            ? QuickStackItemsIntoContainer(localPlayer, playerInventory, container.m_inventory, candidates)
            : 0;
        if (moved > 0)
        {
            NotifyInventoryChanged(playerInventory);
        }

        ShowContainerActionResult(localPlayer, "$inventoryactions_action_stack", "Stack", moved);
        return true;
    }

    private static bool ShouldQuickStackItem(Player player, Inventory inventory, ItemData item) =>
        GetQuickStackTransferAmount(player, inventory, item) > 0;

    private static int GetQuickStackTransferAmount(Player player, Inventory inventory, ItemData item)
    {
        if (item?.m_shared == null ||
            !(item.m_shared.m_maxStackSize > 1 ||
              item.m_shared.m_maxStackSize == 1 && item.m_shared.m_itemType == ItemData.ItemType.Material) ||
            !IsRegularActionItem(inventory, item) ||
            IsEquippedContainerMoveSource(player, item) || !CanUseContainerActionStacking(item)) return 0;

        return IsFavoriteProtected(player, inventory, item)
            ? RestockTargetLimitCore.ResolveQuickStackAmount(Runtime.RestockTargetStackLimits,
                GetRestockTargetLookupTokens(item), item.m_shared.m_maxStackSize, item.m_stack,
                _defaultRestockPercent?.Value ?? 50, _invalidRestockTargetKeys)
            : Math.Max(0, item.m_stack);
    }

    private static bool IsEquippedContainerMoveSource(Player player, ItemData item)
    {
        if (player == null || item == null || item.m_equipped) return true;
        try { return player.IsItemEquiped(item); }
        catch { return true; }
    }

    private static List<ItemData> GetQuickStackCandidates(Player player, Inventory playerInventory)
    {
        if (player == null || playerInventory == null)
        {
            return new List<ItemData>();
        }

        List<ItemData> candidates = playerInventory.m_inventory
            .Where(item => ShouldQuickStackItem(player, playerInventory, item))
            .ToList();
        candidates.Sort((a, b) => -CompareGridOrder(a.m_gridPos, b.m_gridPos));
        return candidates;
    }

    private static int QuickStackItemsIntoContainer(Player player, Inventory playerInventory, Inventory containerInventory, List<ItemData> candidates)
    {
        if (playerInventory == null || containerInventory == null || candidates.Count == 0)
        {
            return 0;
        }

        HashSet<string> acceptedNames = new(containerInventory.m_inventory
            .Where(item => item?.m_shared != null)
            .Select(item => item.m_shared.m_name), StringComparer.OrdinalIgnoreCase);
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

            if (MoveItemToInventoryTopFirst(playerInventory, containerInventory, item, quickStackPlayer: player) > 0)
            {
                moved++;
            }
        }

        if (moved > 0)
        {
            NotifyInventoryChanged(containerInventory);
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

        InventoryGui.instance?.SetupDragItem(null, null, 0);
        int moved = 0;
        foreach (ItemData item in candidates)
        {
            if (!playerInventory.m_inventory.Contains(item))
            {
                continue;
            }

            if (MoveItemToInventoryTopFirst(playerInventory, containerInventory, item) > 0)
            {
                moved++;
            }
        }

        if (moved > 0)
        {
            NotifyInventoryChanged(playerInventory);
            NotifyInventoryChanged(containerInventory);
        }

    }

    private static bool ShouldStoreAllItem(Player player, Inventory inventory, ItemData item)
    {
        return item?.m_shared != null &&
               IsRegularActionItem(inventory, item) &&
               !IsFavoriteProtected(player, inventory, item) &&
               !item.m_equipped;
    }

    private static void RestockFromCurrentContainer(Player? player)
    {
        if (!TryGetActionContext(player, out Player localPlayer, out Inventory playerInventory, out Container container, out _))
        {
            return;
        }

        RestockFromContainer(localPlayer, playerInventory, container, RestockMode.CurrentContainerMatchingStacks);
    }

    private static void RefreshRestockTargetStackLimits()
    {
        Runtime.RestockTargetStackLimits = RestockTargetLimitCore.Parse(
            _restockTargetStackLimitsConfig?.Value, out _emptyFavoriteRestockKeys, out _invalidRestockTargetKeys);
    }

    private static void RestockFromContainer(Player localPlayer, Inventory playerInventory, Container container, RestockMode mode)
    {
        if (localPlayer == null || playerInventory == null || container == null || container.m_inventory == null)
        {
            return;
        }

        bool includeArea = mode == RestockMode.AreaFavoriteRestock;
        if (includeArea)
        {
            if (HasExternalMultiUserChestActive)
            {
                StartMucTransfer(localPlayer, playerInventory, container, AreaContainerActionKind.Restock);
                return;
            }
            _ = TryStartAreaContainerTransfer(
                localPlayer,
                playerInventory,
                container,
                AreaContainerActionKind.Restock);
            return;
        }

        List<ItemData> targets = GetRestockTargets(localPlayer, playerInventory, mode);
        InventoryGui.instance?.SetupDragItem(null, null, 0);
        int movedAmount = !IsUnityNull(container) && container.m_inventory != null
            ? RestockTargetsFromContainer(playerInventory, container.m_inventory, targets, mode)
            : 0;
        if (movedAmount > 0)
        {
            NotifyInventoryChanged(playerInventory);
        }

        ShowContainerActionResult(localPlayer, "$inventoryactions_action_take_stacks", "Take stacks", movedAmount);
    }

    private static bool ShouldTakeStacksTarget(Player player, Inventory inventory, ItemData item, RestockMode mode)
    {
        return mode == RestockMode.AreaFavoriteRestock
            ? ShouldRestockFavoriteItem(player, inventory, item)
            : ShouldTakeMatchingStackItem(player, inventory, item);
    }

    private static bool ShouldRestockFavoriteItem(Player player, Inventory inventory, ItemData item)
    {
        if (item?.m_shared == null ||
            !CanFavoriteCell(inventory, item.m_gridPos) ||
            IsPathOfValheimanProtectedCell(inventory, item.m_gridPos) ||
            !IsFavoriteSlot(player, inventory, item.m_gridPos) ||
            !CanUseContainerActionStacking(item))
        {
            return false;
        }

        int targetStack = GetRestockTargetStack(item);
        return item.m_shared.m_maxStackSize > 1 && item.m_stack < targetStack;
    }

    private static bool ShouldTakeMatchingStackItem(Player player, Inventory inventory, ItemData item)
    {
        return item?.m_shared != null &&
               IsRegularActionItem(inventory, item) &&
               !IsFavoriteSlot(player, inventory, item.m_gridPos) &&
               CanUseContainerActionStacking(item) &&
               item.m_shared.m_maxStackSize > 1 &&
               item.m_stack < item.m_shared.m_maxStackSize;
    }

    private static int GetRestockTargetStack(ItemData item)
    {
        return item?.m_shared == null
            ? 0
            : RestockTargetLimitCore.ResolveTargetStackLimit(
                Runtime.RestockTargetStackLimits,
                GetRestockTargetLookupTokens(item),
                item.m_shared.m_maxStackSize, _defaultRestockPercent?.Value ?? 50);
    }

    private static IEnumerable<string?> GetRestockTargetLookupTokens(ItemData item, string? prefabName = null)
    {
        if (item == null)
        {
            yield break;
        }

        yield return prefabName ?? (!IsUnityNull(item.m_dropPrefab) ? item.m_dropPrefab.name : null);

        string sharedName = item.m_shared?.m_name ?? "";
        yield return sharedName;
        if (Localization.instance != null && !string.IsNullOrWhiteSpace(sharedName))
        {
            yield return Localization.instance.Localize(sharedName);
        }
    }

    private static List<ItemData> GetRestockTargets(Player player, Inventory playerInventory, RestockMode mode)
    {
        if (player == null || playerInventory == null)
        {
            return new List<ItemData>();
        }

        List<ItemData> targets = playerInventory.m_inventory
            .Where(item => ShouldTakeStacksTarget(player, playerInventory, item, mode))
            .ToList();
        targets.Sort((a, b) => -CompareGridOrder(a.m_gridPos, b.m_gridPos));
        return targets;
    }

    private static int GetRestockTransferAmount(Inventory containerInventory, ItemData source, int needed, RestockMode mode)
    {
        int amount = Math.Min(needed, source.m_stack);
        if (amount <= 0 || amount < source.m_stack || mode != RestockMode.AreaFavoriteRestock ||
            _restockLeaveOneItem?.Value != Toggle.On)
        {
            return amount;
        }

        // Only emptying the last stack removes this quick-stack destination.
        // Read live contents after each move; quality/metadata still govern merging separately.
        foreach (ItemData other in containerInventory.GetAllItems())
        {
            if (!ReferenceEquals(other, source) && other?.m_shared != null && other.m_stack > 0 &&
                string.Equals(other.m_shared.m_name, source.m_shared.m_name, StringComparison.OrdinalIgnoreCase))
            {
                return amount;
            }
        }

        return amount - 1;
    }

    private static int RestockTargetsFromContainer(Inventory playerInventory, Inventory containerInventory, List<ItemData> targets, RestockMode mode)
    {
        if (playerInventory == null || containerInventory == null || targets.Count == 0)
        {
            return 0;
        }

        int movedAmount = 0;
        foreach (ItemData playerItem in targets)
        {
            if (!playerInventory.m_inventory.Contains(playerItem))
            {
                continue;
            }

            int wanted = mode == RestockMode.AreaFavoriteRestock
                ? GetRestockTargetStack(playerItem)
                : playerItem.m_shared.m_maxStackSize;
            int potential = playerItem.m_stack;
            for (int i = containerInventory.m_inventory.Count - 1; i >= 0 && potential < wanted; i--)
            {
                ItemData containerItem = containerInventory.m_inventory[i];
                if (!CanRestockFromContainerItem(playerItem, containerItem))
                {
                    continue;
                }

                int amount = GetRestockTransferAmount(containerInventory, containerItem, wanted - potential, mode);
                if (amount <= 0)
                {
                    continue;
                }

                int before = containerItem.m_stack;
                bool movedOk = MoveActionStack(playerInventory, containerInventory, containerItem, amount, playerItem);
                int moved = CountMovedFromContainerSource(containerInventory, containerItem, before, amount, movedOk);
                potential += moved;
                movedAmount += moved;
            }
        }

        if (movedAmount > 0)
        {
            NotifyInventoryChanged(containerInventory);
        }

        return movedAmount;
    }

    private static bool CanRestockFromContainerItem(ItemData target, ItemData source)
    {
        return target?.m_shared != null &&
               source?.m_shared != null &&
               CanUseContainerActionStacking(target) &&
               CanUseContainerActionStacking(source) &&
               (IsEpicLootStackingItem(target) || IsEpicLootStackingItem(source)
                   ? CanMergeEpicLootStacks(target, source)
                   : HasSameStackIdentity(target, source) && HasCompatibleActionStackMetadata(target, source));
    }

    private static void SortCurrentContainer(Player? player)
    {
        if (InventoryGui.instance != null && InventoryCompatibility.PathOfValheimanActions.IsSpecialContainer(InventoryGui.instance.m_currentContainer)) return;
        if (player == null || player.m_isLoading || InventoryGui.instance == null)
        {
            return;
        }

        Container container = InventoryGui.instance.m_currentContainer;
        if (container == null || container.m_inventory == null)
        {
            return;
        }

        if (!CanMutateContainerDirectly(container, allowLocalWithoutZNetView: true))
        {
            player.Message(MessageHud.MessageType.Center, LocalizeUi("$inventoryactions_container_not_ready", "Container is not ready."), 0, null);
            return;
        }

        SortContainerInventory(container);
    }

    private static int SortContainerInventory(Container container)
    {
        if (InventoryCompatibility.PathOfValheimanActions.IsSpecialContainer(container)) return 0;
        if (container == null || container.m_inventory == null)
        {
            return 0;
        }

        List<Vector2i> allowedSlots = GetInventorySlotsTopFirst(container.m_inventory).ToList();
        return SortInventoryInternal(container.m_inventory, allowedSlots, item => item?.m_shared != null);
    }

    private static void SortPlayerInventory(Player? player)
    {
        if (player == null || player.m_isLoading)
        {
            return;
        }

        if (!RequireTidyPackActions(player)) return;

        Inventory? inventory = GetPlayerInventory(player);
        if (inventory == null)
        {
            return;
        }

        List<Vector2i> allowedSlots = GetPlayerActionSlots(player, inventory);
        HashSet<Vector2i> allowedSet = new(allowedSlots);
        InventoryGui.instance?.SetupDragItem(null, null, 0);
        bool ShouldSort(ItemData item) => item?.m_shared != null && allowedSet.Contains(item.m_gridPos) && !IsFavoriteProtected(player, inventory, item);
        List<ItemData> targets = inventory.m_inventory.Where(item => item?.m_shared != null &&
            !IsPathOfValheimanProtectedCell(inventory, item.m_gridPos) &&
            IsFavoriteProtected(player, inventory, item)).ToList();
        bool filled = FillFavoriteStacks(inventory, targets, inventory.m_inventory.Where(ShouldSort).ToList());
        SortInventoryInternal(inventory, allowedSlots, ShouldSort);
        if (filled) NotifyInventoryChanged(inventory);
    }

    private static int SortInventoryInternal(Inventory inventory, List<Vector2i> allowedSlots, Func<ItemData, bool> shouldSort)
    {
        if (inventory == null || allowedSlots.Count == 0)
        {
            return 0;
        }

        List<ItemData> toSort = inventory.m_inventory.Where(shouldSort).ToList();
        if (toSort.Count == 0)
        {
            return 0;
        }

        bool changed = MergeSortableStacks(toSort, inventory);
        int inventoryWidth = Mathf.Max(1, inventory.GetWidth());
        Dictionary<ItemData, int> originalIndices = toSort.ToDictionary(item => item, item => item.m_gridPos.y * inventoryWidth + item.m_gridPos.x);
        toSort.Sort((a, b) => CompareItemsForSort(a, b, originalIndices[a], originalIndices[b]));

        int moved = 0;
        int count = Math.Min(toSort.Count, allowedSlots.Count);
        for (int i = 0; i < count; i++)
        {
            if (toSort[i].m_gridPos != allowedSlots[i])
            {
                moved++;
                changed = true;
                toSort[i].m_gridPos = allowedSlots[i];
            }
        }

        if (changed)
        {
            NotifyInventoryChanged(inventory);
        }

        return moved;
    }

    private static bool MergeSortableStacks(List<ItemData> toMerge, Inventory inventory)
    {
        bool changed = MergeEpicLootSortableStacks(toMerge, inventory);
        changed |= MergeRegisteredMetadataSortableStacks(toMerge, inventory);
        List<List<ItemData>> grouped = toMerge
            .Where(item => item?.m_shared != null && item.m_stack < item.m_shared.m_maxStackSize &&
                           HasNoCustomData(item) && !IsEpicLootStackingItem(item))
            // Direct stack consolidation must not erase Valheim's cheat marker.
            .GroupBy(item => new { item.m_shared.m_name, item.m_quality, item.m_worldLevel, item.m_cheated })
            .Select(grouping => grouping.ToList())
            .ToList();

        foreach (List<ItemData> group in grouped)
        {
            if (group.Count <= 1)
            {
                continue;
            }

            int total = group.Sum(item => item.m_stack);
            int maxStack = group[0].m_shared.m_maxStackSize;
            foreach (ItemData item in group.ToList())
            {
                if (total <= 0)
                {
                    if (item.m_stack != 0)
                    {
                        item.m_stack = 0;
                        changed = true;
                    }

                    inventory.RemoveItem(item);
                    toMerge.Remove(item);
                    changed = true;
                    continue;
                }

                int nextStack = Math.Min(maxStack, total);
                if (item.m_stack != nextStack)
                {
                    item.m_stack = nextStack;
                    changed = true;
                }

                total -= item.m_stack;
            }
        }

        return changed;
    }

    private static int CompareItemsForSort(ItemData a, ItemData b, int aOriginalIndex, int bOriginalIndex)
    {
        int comparison = GetItemSortCategory(a).CompareTo(GetItemSortCategory(b));
        if (comparison != 0)
        {
            return comparison;
        }

        comparison = string.Compare(GetLocalizedItemName(a), GetLocalizedItemName(b), StringComparison.OrdinalIgnoreCase);
        if (comparison != 0)
        {
            return comparison;
        }

        comparison = -a.m_quality.CompareTo(b.m_quality);
        if (comparison != 0)
        {
            return comparison;
        }

        comparison = -a.m_stack.CompareTo(b.m_stack);
        return comparison != 0 ? comparison : aOriginalIndex.CompareTo(bOriginalIndex);
    }

    private static int GetItemSortCategory(ItemData item)
    {
        string type = item?.m_shared?.m_itemType.ToString() ?? "";
        return type switch
        {
            "OneHandedWeapon" or "TwoHandedWeapon" or "TwoHandedWeaponLeft" or "Bow" or "Torch" or "Tool" or "Shield" => 10,
            "Ammo" or "AmmoNonEquipable" => 20,
            "Helmet" or "Chest" or "Legs" or "Shoulder" or "Utility" => 30,
            "Consumable" or "Fish" => 40,
            "Material" => 50,
            "Trophie" => 60,
            _ => 90
        };
    }

    private static List<Vector2i> GetPlayerActionSlots(Player player, Inventory inventory)
    {
        List<Vector2i> slots = new();
        int rows = GetRegularPlayerRowsOrInventoryHeight(inventory);
        for (int y = 1; y < rows; y++)
        {
            for (int x = 0; x < inventory.GetWidth(); x++)
            {
                Vector2i pos = new(x, y);
                if (IsFavoriteSlot(player, inventory, pos) || IsPathOfValheimanProtectedCell(inventory, pos))
                {
                    continue;
                }

                slots.Add(pos);
            }
        }

        return slots;
    }

    private static bool TryGetActionContext(Player? player, out Player localPlayer, out Inventory playerInventory, out Container container, out Inventory containerInventory)
    {
        localPlayer = null!;
        playerInventory = null!;
        container = null!;
        containerInventory = null!;

        if (player == null || player.m_isLoading || InventoryGui.instance == null)
        {
            return false;
        }

        Container currentContainer = InventoryGui.instance.m_currentContainer;
        if (InventoryCompatibility.PathOfValheimanActions.IsSpecialContainer(currentContainer)) return false;
        if (currentContainer == null || currentContainer.m_inventory == null)
        {
            return false;
        }

        if (!CanMutateContainerDirectly(currentContainer, allowLocalWithoutZNetView: true))
        {
            player.Message(MessageHud.MessageType.Center, LocalizeUi("$inventoryactions_container_not_ready", "Container is not ready."), 0, null);
            return false;
        }

        Inventory? inventory = GetPlayerInventory(player);
        if (inventory == null)
        {
            return false;
        }

        localPlayer = player;
        playerInventory = inventory;
        container = currentContainer;
        containerInventory = currentContainer.m_inventory;
        return true;
    }

    private static void HandleHoverActions(Player player)
    {
        if ((!UsesVanillaContainerProtocol && _mucTransferApi == null) || !IsContainerQuickStackShortcutHeld())
            _vanillaQuickStackHoldConsumed = false;
        if (InventoryGui.IsVisible() || ShouldBlockGlobalHotkeys(player))
        {
            ResetContainerHold(Runtime.AreaQuickStackHold);
            ResetContainerHold(Runtime.AreaRestockHold);
            return;
        }

        HandleContainerHoldHotkey(
            player,
            Runtime.AreaQuickStackHold,
            IsContainerQuickStackShortcutHeld() && !IsContainerRestockShortcutHeld() && !_vanillaQuickStackHoldConsumed,
            AreaContainerActionKind.QuickStack);

        HandleContainerHoldHotkey(
            player,
            Runtime.AreaRestockHold,
            IsContainerRestockShortcutHeld(),
            AreaContainerActionKind.Restock);
    }

    private static void HandleContainerHoldHotkey(
        Player player,
        ContainerHoldActionState hold,
        bool shortcutHeld,
        AreaContainerActionKind action)
    {
        Container? container = shortcutHeld ? GetHoveredContainer(player) : null;
        if (container == null || !CanHandleContainerAction(player, container, action))
        {
            ResetContainerHold(hold);
            return;
        }

        if (IsUnityNull(hold.Container) || hold.Container != container)
        {
            hold.Container = container;
            hold.StartTime = Time.time;
            hold.Triggered = false;
        }

        if (hold.Triggered || Time.time - hold.StartTime < ContainerHoverHoldDuration)
        {
            return;
        }

        Inventory? playerInventory = GetPlayerInventory(player);
        if (playerInventory == null || !CanHandleContainerAction(player, container, action))
        {
            ResetContainerHold(hold);
            return;
        }

        if (action == AreaContainerActionKind.QuickStack)
        {
            QuickStackIntoContainers(player, playerInventory, container, includeArea: true);
            if (UsesVanillaContainerProtocol || _mucTransferApi != null) _vanillaQuickStackHoldConsumed = true;
        }
        else
        {
            RestockFromContainer(player, playerInventory, container, RestockMode.AreaFavoriteRestock);
        }

        hold.Triggered = true;
    }

    private static void ResetContainerHold(ContainerHoldActionState hold)
    {
        hold.Container = null;
        hold.StartTime = -1f;
        hold.Triggered = false;
    }

    private static Container? GetHoveredContainer(Player player)
    {
        GameObject? hoverObject = player != null ? player.GetHoverObject() : null;
        return IsUnityNull(hoverObject) ? null : hoverObject!.GetComponentInParent<Container>();
    }

    internal static bool ShouldSuppressContainerInteractForRestock(Container container, Humanoid character)
    {
        Player? player = Player.m_localPlayer;
        if (player == null ||
            character != (Humanoid)player ||
            InventoryGui.IsVisible() ||
            !IsContainerRestockShortcutHeld())
        {
            return false;
        }

        Container? hovered = GetHoveredContainer(player);
        return hovered == container &&
               CanHandleContainerAction(
                   player,
                   container,
                   AreaContainerActionKind.Restock);
    }

    internal static void AppendContainerActionHoverText(Container container, ref string text)
    {
        if (InventoryCompatibility.PathOfValheimanActions.IsSpecialContainer(container)) return;
        Player? player = Player.m_localPlayer;
        if (player == null ||
            player.m_isLoading ||
            container == null ||
            string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        if (!CanUseTidyPackActions())
            text += "\n<color=#FFA94D>" + GetTidyPackLockedText() + "</color>";
        if (!CanHandleContainerAction(player, container, AreaContainerActionKind.Restock)) return;

        string restockKey = GetContainerRestockKeyDisplayText();
        if (!string.IsNullOrWhiteSpace(restockKey))
        {
            text += $"\n[<color=yellow><b>{restockKey}</b></color>] ({LocalizeUi("$inventoryactions_hold_to_restock", "Hold to restock")})";
        }
    }

    internal static void RegisterContainer(Container container)
    {
        if (container == null)
        {
            return;
        }

        if (!Runtime.KnownContainers.Contains(container))
        {
            Runtime.KnownContainers.Add(container);
        }

        RegisterAreaOwnershipRpcs(container);
    }

    internal static void UnregisterContainer(Container container)
    {
        if (container != null)
        {
            UnregisterAreaOwnershipRpcs(container);
            Runtime.KnownContainers.Remove(container);
        }
    }

    private static bool IsContainerQuickStackShortcutHeld() =>
        ZInput.GetButton("Use") || ZInput.GetButton("JoyUse");

    private static bool IsContainerRestockShortcutHeld() =>
        _containerRestockKey != null &&
        _containerRestockKey.Value.MainKey != KeyCode.None &&
        IsShortcutHeldAllowingAltPair(_containerRestockKey.Value) || IsFavoriteRestockControllerHeld();

    private static string GetContainerRestockKeyDisplayText() =>
        UseInventoryControllerHints() ? GetFavoriteRestockControllerDisplay() :
        _containerRestockKey != null ? GetShortcutDisplayText(_containerRestockKey.Value) : "";

    private static List<Container> GetActionContainers(
        Player player,
        Container currentContainer,
        AreaContainerActionKind action,
        bool allowOpenQuickStackAnchor = false)
    {
        List<Container> containers = new();
        HashSet<Container> seen = new();
        if (currentContainer != null &&
            (allowOpenQuickStackAnchor ||
             CanUseAreaContainerNow(
                 player,
                 currentContainer,
                 currentContainer,
                 action,
                 requireDirectOwner: false,
                 allowOpenQuickStackAnchor: false)) &&
            seen.Add(currentContainer))
        {
            containers.Add(currentContainer);
        }

        float range = GetAreaContainerRange(action);
        if (range <= 0f || currentContainer == null || IsUnityNull(currentContainer))
        {
            return containers;
        }

        Vector3 origin = currentContainer.transform.position;
        float rangeSq = range * range;
        List<(Container Container, float DistanceSq)> areaContainers = new();
        for (int i = Runtime.KnownContainers.Count - 1; i >= 0; i--)
        {
            Container container = Runtime.KnownContainers[i];
            if (container == null || IsUnityNull(container))
            {
                Runtime.KnownContainers.RemoveAt(i);
                continue;
            }

            if (seen.Contains(container))
            {
                continue;
            }

            if (IsAreaContainerAllowed(
                    player,
                    container,
                    currentContainer,
                    origin,
                    rangeSq,
                    action,
                    allowOpenQuickStackAnchor,
                    out float distanceSq))
            {
                areaContainers.Add((container, distanceSq));
                seen.Add(container);
            }
        }

        areaContainers.Sort((left, right) => left.DistanceSq.CompareTo(right.DistanceSq));
        foreach ((Container container, _) in areaContainers)
        {
            containers.Add(container);
        }

        return containers;
    }

    private static bool CanHandleContainerAction(
        Player player,
        Container container,
        AreaContainerActionKind action)
    {
        if (HasExternalMultiUserChestActive)
            return CanUseMucTransferContainer(player, container, container, action);
        return player != null &&
               !player.m_isLoading &&
               container != null &&
               container.m_inventory != null &&
               CanUseAreaContainerNow(
                   player,
                   container,
                   container,
                   action,
                   requireDirectOwner: false);
    }

    private static bool IsAreaContainerAllowed(
        Player player,
        Container container,
        Container? currentContainer,
        Vector3 origin,
        float rangeSq,
        AreaContainerActionKind action,
        bool allowOpenQuickStackAnchor,
        out float distanceSq)
    {
        distanceSq = float.MaxValue;
        if (player == null ||
            container == null ||
            container == currentContainer ||
            container.m_inventory == null ||
            container.m_nview == null ||
            !container.m_nview.IsValid())
        {
            return false;
        }

        distanceSq = (container.transform.position - origin).sqrMagnitude;
        if (distanceSq > rangeSq)
        {
            return false;
        }

        return CanUseAreaContainerNow(
            player,
            container,
            currentContainer!,
            action,
            requireDirectOwner: false,
            allowOpenQuickStackAnchor: allowOpenQuickStackAnchor);
    }

    private static bool IsAreaContainerEligible(Container container)
    {
        if (InventoryCompatibility.PathOfValheimanActions.IsSpecialContainer(container)) return false;
        if (container == null ||
            IsUnityNull(container) ||
            container.m_inventory == null ||
            container.m_nview == null ||
            !container.m_nview.IsValid() ||
            container.GetComponent<TombStone>() != null ||
            container.GetComponentInParent<TombStone>() != null ||
            container.m_nview.GetComponent<Player>() != null ||
            container.transform.root.GetComponentInChildren<Ship>() != null ||
            container.m_wagon != null)
        {
            return false;
        }

        return container.m_piece == null || container.m_piece.IsPlacedByPlayer();
    }

    private static bool CanDelegateTakeAllToExternalMultiUserChest(
        Player player,
        Container container)
    {
        if (!HasSupportedExternalMultiUserChestActive ||
            player == null ||
            container == null ||
            container.m_nview == null ||
            !container.m_nview.IsValid() ||
            !container.m_nview.HasOwner() ||
            container.m_nview.IsOwner() ||
            !HasContainerPlayerAccess(player, container) ||
            !IsExternalMultiUserChestTransferContainer(container))
        {
            return false;
        }

        ZDO? zdo = container.m_nview.GetZDO();
        return zdo != null && !zdo.GetBool("MUC_Ignore", false);
    }

    private static bool IsExternalMultiUserChestTransferContainer(
        Container container)
    {
        if (container.GetComponent<TombStone>() != null ||
            container.GetComponentInParent<TombStone>() != null ||
            container.m_nview.GetComponent<Player>() != null ||
            container.transform.root.GetComponentInChildren<Ship>() != null)
        {
            return false;
        }

        return !container.transform.root
            .GetComponentsInChildren<MonoBehaviour>(includeInactive: true)
            .Any(component =>
                component != null &&
                string.Equals(
                    component.GetType().FullName,
                    "OdinShip.ShipContainer",
                    StringComparison.Ordinal));
    }

    private static bool HasContainerPlayerAccess(Player player, Container container)
    {
        if (player == null || container == null)
        {
            return false;
        }

        if (container.m_checkGuardStone && !PrivateArea.CheckAccess(container.transform.position, 0f, false, false))
        {
            return false;
        }

        return container.CheckAccess(player.GetPlayerID());
    }

    private static bool IsContainerInUse(Container container)
    {
        if (container == null)
        {
            return true;
        }

        if (container.IsInUse() || container.m_wagon != null && container.m_wagon.InUse())
        {
            return true;
        }

        ZDO? zdo = container.m_nview != null ? container.m_nview.GetZDO() : null;
        return zdo != null && zdo.GetInt("InUse", 0) == 1;
    }

    private static bool CanMutateContainerDirectly(Container container, bool allowLocalWithoutZNetView = false)
    {
        if (InventoryCompatibility.PathOfValheimanActions.IsSpecialContainer(container)) return false;
        if (container == null)
        {
            return false;
        }

        if (container.m_nview == null || !container.m_nview.IsValid())
        {
            return allowLocalWithoutZNetView;
        }

        return container.m_nview.IsOwner();
    }

    private static bool IsContainerActionSuccessFxEnabled() =>
        _containerActionSuccessFx == null || _containerActionSuccessFx.Value == Toggle.On;

    private static int TryBroadcastChangedContainerActionSuccessVfx(
        Container container,
        int limit,
        int played)
    {
        if (limit <= 0 || played >= limit)
        {
            return played;
        }

        BroadcastContainerActionSuccessFx(
            container,
            ContainerActionSuccessVfxKind);
        return played + 1;
    }

    private static void BroadcastContainerActionSuccessFx(
        Container container,
        int effectKind)
    {
        if (container == null || IsUnityNull(container))
        {
            return;
        }

        ZNetView? nview = container.m_nview;
        if (UsesVanillaContainerProtocol || nview == null ||
            IsUnityNull(nview) ||
            !nview.IsValid() ||
            ZRoutedRpc.instance == null)
        {
            RenderContainerActionSuccessFxLocal(container, effectKind);
            return;
        }

        nview.InvokeRPC(
            ZNetView.Everybody,
            ContainerActionSuccessFxRpc,
            effectKind);
    }

    private static void RPC_ContainerActionSuccessFx(
        Container container,
        int effectKind) =>
        RenderContainerActionSuccessFxLocal(container, effectKind);

    private static void RenderContainerActionSuccessFxLocal(
        Container container,
        int effectKind)
    {
        if (!CanRenderContainerActionSuccessFx(container, effectKind) ||
            !TryConsumeContainerActionSuccessFxReceiveBudget())
        {
            return;
        }

        if (effectKind == ContainerActionSuccessVfxKind)
        {
            RenderContainerActionSuccessVfxLocal(container);
        }
        else
        {
            RenderContainerActionSuccessSfxLocal(container);
        }
    }

    private static bool CanRenderContainerActionSuccessFx(
        Container container,
        int effectKind)
    {
        if ((effectKind != ContainerActionSuccessVfxKind &&
             effectKind != ContainerActionSuccessSfxKind) ||
            IsDedicatedServer ||
            !IsContainerActionSuccessFxEnabled() ||
            container == null ||
            IsUnityNull(container))
        {
            return false;
        }

        Player? localPlayer = Player.m_localPlayer;
        if (localPlayer == null ||
            IsUnityNull(localPlayer) ||
            localPlayer.m_isLoading)
        {
            return false;
        }

        Vector3 offset =
            localPlayer.transform.position - container.transform.position;
        return offset.sqrMagnitude <=
               ContainerActionSuccessFxReceiveRange *
               ContainerActionSuccessFxReceiveRange;
    }

    private static bool TryConsumeContainerActionSuccessFxReceiveBudget()
    {
        float now = Time.unscaledTime;
        if (_containerActionSuccessFxReceiveWindowStartedAt < 0f ||
            now < _containerActionSuccessFxReceiveWindowStartedAt ||
            now - _containerActionSuccessFxReceiveWindowStartedAt >=
            ContainerActionSuccessFxReceiveWindow)
        {
            _containerActionSuccessFxReceiveWindowStartedAt = now;
            _containerActionSuccessFxReceivedInWindow = 0;
        }

        if (_containerActionSuccessFxReceivedInWindow >=
            ContainerActionSuccessFxReceiveLimit)
        {
            return false;
        }

        _containerActionSuccessFxReceivedInWindow++;
        return true;
    }

    private static void RenderContainerActionSuccessVfxLocal(Container container)
    {
        if (container == null ||
            IsUnityNull(container) ||
            ZNetScene.instance == null)
        {
            return;
        }

        GameObject? prefab = ZNetScene.instance.GetPrefab(ContainerActionSuccessFxPrefabName);
        if (prefab == null || IsUnityNull(prefab))
        {
            return;
        }

        bool previousForceDisableInit = ZNetView.m_forceDisableInit;
        GameObject instance;
        try
        {
            ZNetView.m_forceDisableInit = true;
            instance = UnityEngine.Object.Instantiate(
                prefab,
                container.transform.position,
                container.transform.rotation);
        }
        finally
        {
            ZNetView.m_forceDisableInit = previousForceDisableInit;
        }

        UnityEngine.Object.Destroy(instance, ContainerActionSuccessFxLifetime);
        foreach (ZSFX sfx in instance.GetComponentsInChildren<ZSFX>(includeInactive: true))
        {
            if (sfx == null || IsUnityNull(sfx))
            {
                continue;
            }

            sfx.Stop();
            sfx.gameObject.SetActive(false);
        }
    }

    private static void RenderContainerActionSuccessSfxLocal(Container container)
    {
        if (container == null || IsUnityNull(container) || ZNetScene.instance == null)
        {
            return;
        }

        GameObject? prefab = ZNetScene.instance.GetPrefab(ContainerActionSuccessFxPrefabName);
        if (prefab == null || IsUnityNull(prefab))
        {
            return;
        }

        Transform? sfxRoot = prefab.transform.Find("SFX");
        if (sfxRoot == null || IsUnityNull(sfxRoot))
        {
            return;
        }

        GameObject instance = UnityEngine.Object.Instantiate(
            sfxRoot.gameObject,
            container.transform.position,
            container.transform.rotation);
        UnityEngine.Object.Destroy(instance, ContainerActionSuccessFxLifetime);
    }

    private static int MoveItemToInventoryTopFirst(
        Inventory sourceInventory,
        Inventory targetInventory,
        ItemData source,
        HashSet<Vector2i>? allowedSlots = null,
        Player? quickStackPlayer = null)
    {
        if (sourceInventory == null || targetInventory == null || source?.m_shared == null || !sourceInventory.m_inventory.Contains(source) ||
            IsPathOfValheimanProtectedCell(sourceInventory, source.m_gridPos))
        {
            return 0;
        }

        int movedAmount = 0;
        if (CanStackForTopFirstMove(source))
        {
            List<ItemData> stackTargets = targetInventory.m_inventory
                .Where(target =>
                    (allowedSlots == null || allowedSlots.Contains(target.m_gridPos)) &&
                    !IsPathOfValheimanProtectedCell(targetInventory, target.m_gridPos) &&
                    CanStackIntoTargetForTopFirstMove(target, source))
                .OrderBy(target => target.m_gridPos.y)
                .ThenBy(target => target.m_gridPos.x)
                .ToList();

            foreach (ItemData target in stackTargets)
            {
                if (!sourceInventory.m_inventory.Contains(source) || source.m_stack <= 0)
                {
                    break;
                }

                if (!CanStackIntoTargetForTopFirstMove(target, source)) continue;

                int available = !ReferenceEquals(quickStackPlayer, null) ? GetQuickStackTransferAmount(quickStackPlayer!, sourceInventory, source) : source.m_stack;
                if (available <= 0) return movedAmount;
                int amount = Math.Min(target.m_shared.m_maxStackSize - target.m_stack, available);
                if (amount <= 0)
                {
                    continue;
                }

                int before = source.m_stack;
                bool movedOk = MoveActionStack(targetInventory, sourceInventory, source, amount, target);
                movedAmount += CountMovedFromContainerSource(sourceInventory, source, before, amount, movedOk);
            }
        }

        foreach (Vector2i slot in GetInventorySlotsTopFirst(targetInventory))
        {
            if (!sourceInventory.m_inventory.Contains(source) || source.m_stack <= 0)
            {
                break;
            }

            if (allowedSlots != null && !allowedSlots.Contains(slot))
            {
                continue;
            }

            if (targetInventory.GetItemAt(slot.x, slot.y) != null)
            {
                continue;
            }

            int before = source.m_stack;
            int requestedAmount = !ReferenceEquals(quickStackPlayer, null) ? GetQuickStackTransferAmount(quickStackPlayer!, sourceInventory, source) : source.m_stack;
            if (requestedAmount <= 0) return movedAmount;
            bool movedOk = targetInventory.MoveItemToThis(sourceInventory, source, requestedAmount, slot.x, slot.y);
            int moved = CountMovedFromContainerSource(sourceInventory, source, before, requestedAmount, movedOk);
            movedAmount += moved;
            if (moved == 0)
            {
                break;
            }
        }

        return movedAmount;
    }

    private static bool CanMoveItemToInventoryTopFirst(Inventory sourceInventory, Inventory targetInventory, ItemData source)
    {
        if (sourceInventory == null || targetInventory == null || source?.m_shared == null || !sourceInventory.m_inventory.Contains(source) ||
            IsPathOfValheimanProtectedCell(sourceInventory, source.m_gridPos))
        {
            return false;
        }

        if (CanStackForTopFirstMove(source) && targetInventory.m_inventory.Any(target =>
                target != null && !IsPathOfValheimanProtectedCell(targetInventory, target.m_gridPos) &&
                CanStackIntoTargetForTopFirstMove(target, source)))
        {
            return true;
        }

        return GetInventorySlotsTopFirst(targetInventory).Any(slot => targetInventory.GetItemAt(slot.x, slot.y) == null);
    }

    private static IEnumerable<Vector2i> GetInventorySlotsTopFirst(Inventory inventory)
    {
        int width = Math.Max(1, inventory.GetWidth());
        int height = Math.Max(0, inventory.GetHeight());
        if (_povPresent && TryGetPathOfValheimanRows(inventory, out int povRows)) height = povRows;
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                Vector2i cell = new(x, y);
                if (!IsPathOfValheimanProtectedCell(inventory, cell)) yield return cell;
            }
        }
    }

    private static bool CanStackForTopFirstMove(ItemData item)
    {
        return item?.m_shared != null && item.m_shared.m_maxStackSize > 1 && CanUseContainerActionStacking(item);
    }

    private static bool CanStackIntoTargetForTopFirstMove(ItemData target, ItemData source)
    {
        return target?.m_shared != null &&
               source?.m_shared != null &&
               CanStackForTopFirstMove(target) &&
               CanStackForTopFirstMove(source) &&
               (IsEpicLootStackingItem(target) || IsEpicLootStackingItem(source)
                   ? CanMergeEpicLootStacks(target, source)
                   : HasSameStackIdentity(target, source) && HasCompatibleActionStackMetadata(target, source)) &&
               target.m_stack < target.m_shared.m_maxStackSize;
    }

    private static bool HasSameStackIdentity(ItemData left, ItemData right)
    {
        return left?.m_shared != null &&
               right?.m_shared != null &&
               string.Equals(left.m_shared.m_name, right.m_shared.m_name, StringComparison.OrdinalIgnoreCase) &&
               left.m_quality == right.m_quality &&
               PathOfValheimanStackCompatibility.MatchesIdentity(left, right) &&
               (float)left.m_worldLevel == (float)right.m_worldLevel &&
               left.m_cheated == right.m_cheated;
    }

    private static int CountMovedFromContainerSource(Inventory sourceInventory, ItemData sourceItem, int before, int requestedAmount, bool moveSucceeded)
    {
        int after = sourceInventory.m_inventory.Contains(sourceItem) ? sourceItem.m_stack : 0;
        return ContainerActionCore.CountMovedAmount(before, after, requestedAmount, moveSucceeded, useMoveSucceededFallback: true);
    }

    private static int CompareGridOrder(Vector2i a, Vector2i b)
    {
        return ContainerActionCore.CompareGridOrder(a.x, a.y, b.x, b.y);
    }

}
