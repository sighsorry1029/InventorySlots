using System;
using System.Collections.Generic;
using ItemData = ItemDrop.ItemData;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    private static Dictionary<string, int> GetNativeAzuMaterialCounts(Player player, NativeTransmogCost cost)
    {
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        var sources = GetNativeAzuMaterialSources(player, cost, out bool leaveOne);
        foreach (var (chest, allowed) in sources)
        {
            foreach (string prefab in allowed)
            {
                int amount = PlanNativeAzuMaterial(player, null, chest.GetInventory(), prefab, int.MaxValue, leaveOne, null);
                counts.TryGetValue(prefab, out int previous);
                counts[prefab] = (int)Math.Min(int.MaxValue, (long)previous + amount);
            }
        }
        return counts;
    }

    private sealed class NativeAzuDebit(Inventory inventory, ItemData item, int amount)
    {
        internal readonly Inventory Inventory = inventory;
        internal readonly ItemData Item = item;
        internal readonly int Before = item.m_stack;
        internal readonly int Amount = amount;
        internal int RemovedIndex = -1;
    }

    // Plan against actual stacks in each Inventory. Leave-one applies across all
    // eligible stacks of this prefab in this chest, independently of other chests.
    private static int PlanNativeAzuMaterial(Player player, ItemData? target, Inventory inventory, string prefab,
        int requested, bool leaveOne, List<NativeAzuDebit>? plan)
    {
        long total = 0;
        var items = inventory.GetAllItems();
        int minLevel = ReferenceEquals(inventory, player.GetInventory()) ? int.MinValue : Game.m_worldLevel;
        bool Eligible(ItemData item) => item.m_worldLevel >= minLevel && CanSpendNativeTransmogStack(player, target, item, prefab);
        foreach (var item in items)
            if (Eligible(item)) total += item.m_stack;
        int usable = (int)Math.Min(requested, Math.Max(0L, total - (leaveOne ? 1 : 0)));
        if (plan == null || usable == 0) return usable;
        int remaining = usable;
        foreach (var item in items)
        {
            if (!Eligible(item)) continue;
            int take = Math.Min(item.m_stack, remaining);
            plan.Add(new NativeAzuDebit(inventory, item, take));
            remaining -= take;
            if (remaining == 0) break;
        }
        return usable;
    }

    private static bool TryPayNativeAzuMaterials(Player player, ItemData target, NativeTransmogCost cost,
        Action commitRegistration)
    {
        Inventory bag = player.GetInventory();
        var sources = GetNativeAzuMaterialSources(player, cost, out bool leaveOne);
        var plan = new List<NativeAzuDebit>();
        var usedChests = new HashSet<Container>();
        bool usedBag = false;
        foreach (var (prefab, required) in cost.Items)
        {
            int fromBag = PlanNativeAzuMaterial(player, target, bag, prefab, required, false, plan);
            usedBag |= fromBag > 0;
            int remaining = required - fromBag;
            foreach (var (chest, allowed) in sources)
            {
                if (remaining == 0) break;
                if (!allowed.Contains(prefab)) continue;
                int take = PlanNativeAzuMaterial(player, target, chest.GetInventory(), prefab, remaining, leaveOne, plan);
                if (take > 0) usedChests.Add(chest);
                remaining -= take;
            }
            if (remaining > 0) return false;
        }

        // Keep exact stack objects and list positions until every chest has been
        // saved and the registration is committed; only then notify listeners.
        int applied = 0;
        var savesAttempted = new List<Container>();
        try
        {
            foreach (NativeAzuDebit debit in plan)
            {
                var items = debit.Inventory.GetAllItems();
                int index = items.IndexOf(debit.Item);
                if (index < 0 || debit.Item.m_stack != debit.Before)
                    throw new InvalidOperationException("Appearance payment stack changed.");
                if (debit.Before == debit.Amount)
                {
                    items.RemoveAt(index);
                    debit.RemovedIndex = index;
                }
                else debit.Item.m_stack -= debit.Amount;
                applied++;
            }
            foreach (Container chest in usedChests)
            {
                savesAttempted.Add(chest);
                SaveNativeAzuContainer(chest);
            }
            commitRegistration();
        }
        catch (Exception error)
        {
            for (int i = applied - 1; i >= 0; i--)
            {
                NativeAzuDebit debit = plan[i];
                debit.Item.m_stack = debit.Before;
                if (debit.RemovedIndex >= 0) debit.Inventory.GetAllItems().Insert(debit.RemovedIndex, debit.Item);
            }
            foreach (Container chest in savesAttempted)
            {
                try { SaveNativeAzuContainer(chest); }
                catch (Exception restore) { Log.LogError("Could not save restored appearance materials: " + restore.GetBaseException().Message); }
            }
            Log.LogWarning("Appearance material payment failed: " + error.GetBaseException().Message);
            return false;
        }

        if (usedBag) Notify(bag);
        foreach (var chest in usedChests) Notify(chest.GetInventory());
        return true;

        static void Notify(Inventory inventory)
        {
            try { NotifyContainerAreaInventory(inventory, false, false); }
            catch (Exception error) { Log.LogWarning("Appearance committed; inventory refresh failed: " + error.GetBaseException().Message); }
        }
    }
}
