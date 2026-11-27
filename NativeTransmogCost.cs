using InventoryLocalization;
using System;
using System.Collections.Generic;
using System.Linq;
using ItemData = ItemDrop.ItemData;
using ItemType = ItemDrop.ItemData.ItemType;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    private enum NativeTransmogCostMode
    {
        [ConfigChoice("value_coins", "Coins")] Coins,
        [ConfigChoice("value_materials", "Materials")] Materials,
        [ConfigChoice("value_free", "Free")] Free,
        [ConfigChoice("value_pov", "Path of Valheiman")] PoV
    }
    private const string NativePoVRunePrefab = "PT_RuneOfGuise";

    internal sealed class NativeTransmogCost
    {
        internal static readonly NativeTransmogCost Free = new(Array.Empty<(string, int)>());
        internal static readonly NativeTransmogCost PoVRune = new(new[] { (NativePoVRunePrefab, 1) });
        internal static readonly NativeTransmogCost Invalid = new(Array.Empty<(string, int)>(), unavailableMessage: "$inventoryslots_transmog_invalid_material_cost");
        internal static readonly NativeTransmogCost MissingPoVRune = new(Array.Empty<(string, int)>(), unavailableMessage: "$inventoryslots_transmog_missing_pov_rune");
        internal readonly IReadOnlyList<(string Prefab, int Amount)> Items;
        internal readonly string? UnavailableMessage;
        internal readonly bool CoinPrice;
        internal readonly bool PullFromContainers;
        internal bool Unavailable => UnavailableMessage != null;

        private NativeTransmogCost((string, int)[] items, bool coinPrice = false, string? unavailableMessage = null,
            bool pullFromContainers = false)
        { Items = items; CoinPrice = coinPrice; UnavailableMessage = unavailableMessage; PullFromContainers = pullFromContainers; }

        internal static NativeTransmogCost Coins(int price) =>
            price == 0 ? Free : new NativeTransmogCost(new[] { ("Coins", price) }, coinPrice: true);

        internal static NativeTransmogCost Materials(IReadOnlyDictionary<string, int> costs) =>
            costs.Count == 0 ? Free : new NativeTransmogCost(NativeTransmogPricing.OrderMaterials(costs)
                .Select(e => (e.Key, e.Value)).ToArray(), pullFromContainers: true);

        internal bool Matches(NativeTransmogCost other) =>
            CoinPrice == other.CoinPrice && PullFromContainers == other.PullFromContainers &&
            UnavailableMessage == other.UnavailableMessage && Items.SequenceEqual(other.Items);
    }

    // Index recipe outputs, never prices: resource lists, enabled flags and amounts can change in-place.
    private static readonly Dictionary<string, List<Recipe>> NativeCostRecipes = new(StringComparer.Ordinal);
    private static ObjectDB? _costRecipeDb;
    private static List<Recipe>? _costRecipeList;
    private static int _costRecipeCount;
    private static readonly IReadOnlyDictionary<string, int> NoNativeMaterials = new Dictionary<string, int>(StringComparer.Ordinal);
    private static volatile NativeTransmogRecipeBlacklist _nativeRecipeMaterialBlacklist = new(string.Empty);

    private static void ResetNativeTransmogRecipeIndex()
    {
        _costRecipeDb = null;
        _costRecipeList = null;
        NativeCostRecipes.Clear();
    }

    private static string NativeCostPrefabKey(ItemDrop drop)
    {
        string key = NativeTransmogKey(drop.m_itemData);
        return key.Length > 0 ? key : drop.name;
    }

    private static void IndexNativeCostRecipes(ObjectDB db)
    {
        var recipes = db.m_recipes;
        int count = recipes?.Count ?? 0;
        if (_costRecipeDb == db && ReferenceEquals(_costRecipeList, recipes) && _costRecipeCount == count) return;
        NativeCostRecipes.Clear();
        _costRecipeDb = db;
        _costRecipeList = recipes;
        _costRecipeCount = count;
        if (recipes == null) return;
        foreach (var recipe in recipes)
        {
            if (recipe == null || recipe.m_item == null || recipe.m_item.m_itemData?.m_shared == null) continue;
            string key = NativeCostPrefabKey(recipe.m_item);
            if (!NativeCostRecipes.TryGetValue(key, out var entries))
                NativeCostRecipes.Add(key, entries = new List<Recipe>());
            entries.Add(recipe);
        }
    }

    // Equipment stays protected even when explicitly named as a payment material.
    private static bool IsNativePaymentEquipment(ItemType type) => type is ItemType.Tool or
        ItemType.OneHandedWeapon or ItemType.TwoHandedWeapon or ItemType.TwoHandedWeaponLeft or ItemType.Bow or
        ItemType.Shield or ItemType.Torch or ItemType.Helmet or ItemType.Chest or ItemType.Legs or ItemType.Shoulder or
        ItemType.Utility or ItemType.Trinket;

    internal static bool IsNativeTransmogPaymentMaterial(ObjectDB db, string key, out string reason)
    {
        if (!db.TryGetItemPrefab(key, out var prefab) || prefab == null || prefab.name != key ||
            prefab.GetComponent<ItemDrop>()?.m_itemData?.m_shared is not { } shared)
        {
            reason = $"Unknown material prefab {key}";
            return false;
        }
        if (IsNativePaymentEquipment(shared.m_itemType))
        {
            reason = $"Excluded material {key} ({shared.m_itemType})";
            return false;
        }
        reason = "";
        return true;
    }

    internal static bool TryGetNativeRecipeMaterials(ItemData appearance, out IReadOnlyDictionary<string, int> materials,
        out string sourceOrReason, int? coinPrice = null)
    {
        materials = NoNativeMaterials;
        sourceOrReason = "No enabled recipe for this equipment";
        ObjectDB db = ObjectDB.instance;
        if (db == null) return false;
        IndexNativeCostRecipes(db);
        string key = NativeTransmogKey(appearance);
        if (!NativeCostRecipes.TryGetValue(key, out var recipes)) return false;
        var blacklist = _nativeRecipeMaterialBlacklist;
        // Only consult upgrade-only recipes when the prefab has no enabled crafting recipe.
        for (int pass = 0; pass < 2; ++pass)
        {
            bool upgradeOnly = pass == 1;
            Dictionary<string, int>? selected = null;
            foreach (var recipe in recipes)
            {
                if (!recipe.m_enabled || recipe.m_noCraftOnlyUpgrade != upgradeOnly || recipe.m_item == null ||
                    NativeCostPrefabKey(recipe.m_item) != key) continue;
                if (!TryPriceNativeRecipe(db, recipe, blacklist, key, coinPrice, out var costs, out sourceOrReason)) return false;
                if (selected != null && (selected.Count != costs.Count ||
                    selected.Any(e => !costs.TryGetValue(e.Key, out int amount) || amount != e.Value)))
                {
                    sourceOrReason = upgradeOnly ? "Multiple upgrade-only recipes with different material costs" :
                        "Multiple crafting recipes with different material costs";
                    return false;
                }
                selected = costs;
            }

            if (selected == null) continue;
            materials = selected;
            sourceOrReason = upgradeOnly ? "upgrade-only base materials" : "recipe";
            return true;
        }
        return false;
    }

    private static bool TryPriceNativeRecipe(ObjectDB db, Recipe recipe, NativeTransmogRecipeBlacklist blacklist,
        string appearanceKey, int? coinPrice, out Dictionary<string, int> costs, out string reason)
    {
        costs = new Dictionary<string, int>(StringComparer.Ordinal);
        if (recipe.m_requireOnlyOneIngredient || recipe.m_amount <= 0)
        {
            reason = recipe.m_requireOnlyOneIngredient ? "Alternative ingredient recipe" : "Invalid output amount";
            return false;
        }
        var totals = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var req in recipe.m_resources ?? Array.Empty<Piece.Requirement>())
        {
            if (req == null || req.m_upgraderResource) continue;
            int amount = req.GetAmount(1);
            if (amount <= 0) continue;
            var drop = req.m_resItem;
            if (drop == null || drop.m_itemData?.m_shared == null)
            {
                reason = "Unresolved recipe ingredient";
                return false;
            }
            var type = drop.m_itemData.m_shared.m_itemType;
            if (type == ItemType.Trophy || IsNativePaymentEquipment(type)) continue;
            string key = NativeCostPrefabKey(drop);
            if (blacklist.IsMatch(key)) continue;
            if (!IsNativeTransmogPaymentMaterial(db, key, out reason)) return false;
            totals.TryGetValue(key, out long previous);
            totals[key] = previous + amount;
        }
        if (totals.Count == 0)
        {
            reason = "No eligible quality-one materials";
            return false;
        }
        reason = "";
        int percent = NativeTransmogMaterialPercent;
        if (percent == 0) return true;

        int replacedTypes = 0;
        foreach (var ingredient in totals)
        {
            decimal perOutput = ingredient.Value * (decimal)percent / (100m * recipe.m_amount);
            decimal amount = decimal.Round(perOutput, MidpointRounding.AwayFromZero);
            if (amount > int.MaxValue)
            {
                reason = $"Material amount exceeds the stack-count limit for {ingredient.Key}";
                return false;
            }
            if (amount == 0) ++replacedTypes;
            else costs.Add(ingredient.Key, (int)amount);
        }
        if (replacedTypes == 0) return true;

        int price = coinPrice ?? NativeTransmogPriceForKey(appearanceKey);
        decimal substitute = decimal.Round((decimal)price * replacedTypes / totals.Count, MidpointRounding.AwayFromZero);
        if (substitute == 0) return true;
        costs.TryGetValue("Coins", out int recipeCoins);
        decimal totalCoins = recipeCoins + substitute;
        if (totalCoins > int.MaxValue)
        {
            reason = "Material amount exceeds the stack-count limit for Coins";
            return false;
        }
        costs["Coins"] = (int)totalCoins;
        return true;
    }

    internal static NativeTransmogCost GetNativeTransmogCost(ItemData appearance)
    {
        var mode = CurrentTransmogCostMode;
        if (mode == NativeTransmogCostMode.Free) return NativeTransmogCost.Free;
        if (mode == NativeTransmogCostMode.PoV)
        {
            var db = ObjectDB.instance;
            return db != null && IsNativeTransmogPaymentMaterial(db, NativePoVRunePrefab, out _)
                ? NativeTransmogCost.PoVRune : NativeTransmogCost.MissingPoVRune;
        }
        string key = NativeTransmogKey(appearance);
        if (mode == NativeTransmogCostMode.Materials)
        {
            if (GetNativeMaterialOverride(key) is { } specified)
            {
                var db = ObjectDB.instance;
                if (db == null || specified.Any(e => e.Value <= 0 || !IsNativeTransmogPaymentMaterial(db, e.Key, out _)))
                    return NativeTransmogCost.Invalid;
                return NativeTransmogCost.Materials(specified);
            }
            if (TryGetNativeRecipeMaterials(appearance, out var costs, out _))
                return NativeTransmogCost.Materials(costs);
        }
        return NativeTransmogCost.Coins(NativeTransmogPriceForKey(key));
    }

    private static bool CanSpendNativeTransmogItem(Player player, ItemData? target, ItemData item) =>
        item.m_stack > 0 && !ReferenceEquals(item, target) && item.m_shared != null &&
        !IsNativePaymentEquipment(item.m_shared.m_itemType) &&
        !item.m_equipped && !player.IsItemEquiped(item);

    private static bool CanSpendNativeTransmogStack(Player player, ItemData? target, ItemData item, string prefab) =>
        CanSpendNativeTransmogItem(player, target, item) && NativeTransmogKey(item) == prefab;

    internal static int GetNativeTransmogOwned(Player player, ItemData? target, string prefab)
    {
        long count = 0;
        foreach (var item in player.GetInventory().GetAllItems())
            if (CanSpendNativeTransmogStack(player, target, item, prefab)) count += item.m_stack;
        return (int)Math.Min(count, int.MaxValue);
    }
}
