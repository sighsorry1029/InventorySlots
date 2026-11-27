using ItemData = ItemDrop.ItemData;
using ItemType = ItemDrop.ItemData.ItemType;
using UnityEngine;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    internal static void TestAppearanceMaterialCost()
    {
        var db = ObjectDB.instance;
        db.m_items.Clear();
        db.m_recipes.Clear();
        InvalidateNativeTransmogCatalog();
        var player = Player.m_localPlayer = new Player();
        var bag = player.GetInventory().Items;
        CurrentTransmogCostMode = NativeTransmogCostMode.Materials;
        NativeTransmogMaterialPercent = 10;
        TestCoinPrice = 12;
        ItemDrop Add(string key, ItemType type)
        {
            var drop = new ItemDrop();
            drop.m_itemData.Id = key;
            drop.m_itemData.m_shared.m_name = "$item_" + key;
            drop.m_itemData.m_shared.m_itemType = type;
            drop.m_itemData.m_dropPrefab = new GameObject(key, drop);
            db.m_items.Add(drop.m_itemData.m_dropPrefab);
            return drop;
        }
        ItemData Carry(ItemDrop drop, int amount)
        {
            var stack = drop.m_itemData.Clone();
            stack.m_gridPos = new Vector2i(bag.Count, 0);
            stack.m_stack = amount;
            bag.Add(stack);
            return stack;
        }
        static Piece.Requirement Req(ItemDrop material, int count, bool upgrade = false) =>
            new() { m_resItem = material, m_amount = count, m_upgraderResource = upgrade };
        static void Check(bool test, string label)
        {
            if (!test) throw new Exception(label);
        }

        var look = Add("MaterialLook", ItemType.Helmet);
        var target = Carry(Add("MaterialTarget", ItemType.Helmet), 1);
        player.Equipped.Add(target);
        var ore = Add("Ore", ItemType.Other);
        var otherOre = Add("SimilarOre", ItemType.Other);
        otherOre.m_itemData.m_shared.m_name = ore.m_itemData.m_shared.m_name;
        var ammo = Add("Bolts", ItemType.Ammo);
        var currency = Add("Coins", ItemType.Other);
        var trophy = Add("Trophy", ItemType.Trophy);
        var mold = Add("MoldArmorGoldChest", ItemType.Other);
        var suffixMold = Add("VAknife_gold_MOLD", ItemType.Other);
        var equipment = new[] { ItemType.Tool, ItemType.OneHandedWeapon, ItemType.TwoHandedWeapon,
            ItemType.TwoHandedWeaponLeft, ItemType.Bow, ItemType.Shield, ItemType.Torch, ItemType.Helmet, ItemType.Chest,
            ItemType.Legs, ItemType.Shoulder, ItemType.Utility, ItemType.Trinket };
        Check(IsNativeTransmogPaymentMaterial(db, trophy.name, out _), "A trophy is a valid directly specified ingredient");
        var requirements = new List<Piece.Requirement> { Req(ore, 30), Req(ore, 10), Req(ammo, 1), Req(otherOre, 50, true),
            Req(trophy, 10), Req(mold, 1), Req(suffixMold, 1) };
        foreach (var type in equipment)
        {
            var item = Add("Excluded" + type, type);
            requirements.Add(Req(item, 100));
            Check(!IsNativeTransmogPaymentMaterial(db, item.name, out _), "Allowed excluded type " + type);
        }
        var recipe = new Recipe { m_item = look, m_amount = 2, m_resources = requirements.ToArray() };
        db.m_recipes.Add(recipe);
        NativeTransmogCost Price() => GetNativeTransmogCost(look.m_itemData);
        var quoted = Price();
        Check(quoted.Items.SequenceEqual(new[] { ("Ore", 2), ("Coins", 6) }) && quoted.PullFromContainers,
            "Per-output pricing merges duplicate ore, substitutes half the coin price for bolts and ignores excluded ingredients");
        recipe.m_resources = new[] { Req(ore, 5), Req(ore, 5), Req(ammo, 1), Req(currency, 20) };
        TestCoinPrice = 5;
        Check(Price().Items.SequenceEqual(new[] { ("Ore", 1), ("Coins", 3) }),
            "Two quarter-unit ore entries round up together; the recipe coin and rounded 5/3 coin share combine in the final cell");
        recipe.m_resources = new[] { Req(ore, 10), Req(ammo, 1), Req(currency, 1) };
        TestCoinPrice = 2;
        Check(Price().Items.SequenceEqual(new[] { ("Ore", 1), ("Coins", 1) }),
            "Two omitted types, including recipe coins, cost round(2 * 2/3) once");
        recipe.m_resources = new[] { Req(ore, 10), Req(ammo, 1) };
        TestCoinPrice = 5;
        Check(Price().Items.SequenceEqual(new[] { ("Ore", 1), ("Coins", 3) }),
            "A coin share of 2.5 rounds up to three");
        TestCoinPrice = 0;
        Check(Price().Items.SequenceEqual(new[] { ("Ore", 1) }), "Zero coin pricing preserves rounded material quantities");
        TestCoinPrice = 12;
        NativeTransmogMaterialPercent = 100;
        recipe.m_amount = 3;
        recipe.m_resources = new[] { Req(currency, int.MaxValue), Req(currency, int.MaxValue), Req(currency, int.MaxValue), Req(ammo, 1) };
        Check(Price().Matches(NativeTransmogCost.Coins(12)),
            "A valid recipe coin amount plus a substitution exceeding the integer limit uses the full coin fallback");
        NativeTransmogMaterialPercent = 10;
        recipe.m_amount = 2;
        var socket = Add("Simple_Red_Socket", ItemType.Other);
        var decoratedSocket = Add("Simple_Red_Socket_Extra", ItemType.Other);
        var ironMold = Add("IronMold", ItemType.Other);
        recipe.m_resources = new[] { Req(ore, 1), Req(otherOre, 10), Req(socket, 1), Req(decoratedSocket, 32), Req(ironMold, 9),
            Req(mold, 1), Req(suffixMold, 1), Req(trophy, 1), Req(ammo, 1) };
        _nativeRecipeMaterialBlacklist = new(" oRE ; simple_*_SOCKET\r\nBoLtS, ");
        Check(Price().Items.SequenceEqual(new[] { (otherOre.name, 1), (decoratedSocket.name, 2), (currency.name, 4) }),
            "The blacklist and built-in exclusions leave three eligible types; a scaled amount of 0.45 contributes one coin share");
        _nativeRecipeMaterialBlacklist = new("*");
        Check(Price().Matches(NativeTransmogCost.Coins(12)), "Filtering every ingredient uses the configured coin price");
        _nativeRecipeMaterialBlacklist = new("");
        recipe.m_resources = requirements.ToArray();
        Check(Price().Matches(quoted), "Clearing the list restores the default quote without changing recipes");
        db.m_recipes.Add(recipe);
        Check(Price().Matches(quoted), "Equivalent recipes should agree");
        db.m_recipes[1] = new Recipe { m_item = look, m_resources = new[] { Req(ore, 20), Req(ammo, 1), Req(otherOre, 1) } };
        ResetNativeTransmogRecipeIndex();
        Check(Price().Matches(NativeTransmogCost.Coins(12)), "Equivalent material quantities with different coin shares use the fallback");
        db.m_recipes.RemoveAt(1);
        recipe.m_requireOnlyOneIngredient = true;
        Check(Price().CoinPrice, "Alternative ingredients must use fallback");
        recipe.m_requireOnlyOneIngredient = false;
        recipe.m_noCraftOnlyUpgrade = true;
        Check(Price().Matches(quoted), "Upgrade-only recipes price eligible quality-one requirements per output");
        TestMaterials[look.name] = new Dictionary<string, int> { [ore.name] = 7 };
        Check(Price().Items.SequenceEqual(new[] { ("Ore", 7) }), "Explicit material prices take precedence over upgrade-only base costs");
        TestMaterials.Remove(look.name);
        var qualityTwoOnly = new Piece.Requirement { m_resItem = ore, m_amount = 0, m_amountPerLevel = 30 };
        recipe.m_resources = new[] { qualityTwoOnly, Req(trophy, 10), Req(otherOre, 10, true) };
        Check(qualityTwoOnly.GetAmount(2) == 30 && Price().Matches(NativeTransmogCost.Coins(12)),
            "A first upgrade charge, an excluded item and an upgrade token cannot supply quality-one materials");
        recipe.m_resources = requirements.ToArray();
        recipe.m_enabled = false;
        Check(Price().CoinPrice, "Disabled upgrade-only recipes must not provide base costs");
        recipe.m_enabled = true;
        var second = new Recipe { m_item = look, m_noCraftOnlyUpgrade = true, m_amount = recipe.m_amount,
            m_resources = requirements.ToArray() };
        db.m_recipes.Add(second);
        Check(Price().Matches(quoted), "Multiple upgrade-only recipes with equivalent base prices agree");
        second.m_amount = 1;
        second.m_resources = new[] { Req(ore, 50) };
        Check(Price().CoinPrice, "Conflicting upgrade-only base prices fall back to coins");
        second.m_noCraftOnlyUpgrade = false;
        NativeTransmogCost directPrice = NativeTransmogCost.Materials(new Dictionary<string, int> { [ore.name] = 5 });
        Check(Price().Matches(directPrice), "A direct recipe after an upgrade-only recipe wins");
        db.m_recipes.Reverse();
        ResetNativeTransmogRecipeIndex();
        Check(Price().Matches(directPrice), "A direct recipe before an upgrade-only recipe wins");
        second.m_enabled = false;
        Check(Price().Matches(quoted), "A disabled direct recipe permits an enabled upgrade-only base price");
        second.m_enabled = true;
        second.m_requireOnlyOneIngredient = true;
        Check(Price().CoinPrice, "An ambiguous enabled direct recipe cannot be replaced by an upgrade-only base cost");
        db.m_recipes.Remove(second);
        recipe.m_noCraftOnlyUpgrade = false;
        recipe.m_enabled = false;
        Check(Price().CoinPrice, "Disabled recipes must use fallback");
        recipe.m_enabled = true;
        recipe.m_resources = new[] { Req(trophy, 10) };
        Check(Price().CoinPrice, "Filtered-out recipes must use fallback");
        recipe.m_resources = requirements.ToArray();
        NativeTransmogMaterialPercent = 0;
        Check(Price().Matches(NativeTransmogCost.Free), "Zero percent produces an empty charge for an eligible recipe");
        NativeTransmogMaterialPercent = 10;
        RememberPickup(player, look.m_itemData);
        bool Apply(NativeTransmogCost price, out string message) =>
            TryApplyNativeTransmog(player, target, look.name, out message, price);
        var reserve = Carry(ore, 90);
        player.Equipped.Add(reserve);
        var wrongOre = Carry(otherOre, 30);
        var materialCoins = Carry(currency, 6);
        var ore1 = Carry(ore, 1);
        Check(!Apply(quoted, out var message) && message == "$inventoryslots_transmog_need_materials" &&
            materialCoins.m_stack == 6 && bag.Contains(ore1) && GetNativeTransmogLook(player, target) == NativeLookOriginal,
            "No partial charge or registration on shortage, including shared-name and equipped resources");
        var ore2 = Carry(ore, 2);
        _nativeRecipeMaterialBlacklist = new("Ore");
        Check(!Apply(quoted, out message) && message == "$inventoryslots_transmog_price_changed" &&
            materialCoins.m_stack == 6 && ore2.m_stack == 2, "Changing the blacklist invalidates an outstanding quote before charging");
        _nativeRecipeMaterialBlacklist = new("");
        TestCoinPrice = 16;
        Check(!Apply(quoted, out message) && message == "$inventoryslots_transmog_price_changed" &&
            materialCoins.m_stack == 6 && ore2.m_stack == 2, "Changing the coin basis invalidates a mixed quote before payment");
        TestCoinPrice = 12;
        recipe.m_resources[0].m_amount = 40;
        Check(!Apply(quoted, out message) && message == "$inventoryslots_transmog_price_changed" && materialCoins.m_stack == 6,
            "In-place recipe edits invalidate the old quote");
        recipe.m_resources[0].m_amount = 30;
        Check(Apply(quoted, out _) && !bag.Contains(materialCoins) && !bag.Contains(ore1) && ore2.m_stack == 1 &&
            reserve.m_stack == 90 && wrongOre.m_stack == 30 && Apply(quoted, out _) && ore2.m_stack == 1,
            "Commit all materials across stacks exactly once and keep equipment");
        Check(TryApplyNativeTransmog(player, target, NativeLookOriginal, out _, NativeTransmogCost.Free), "Free reset");
        _nativeRecipeMaterialBlacklist = new("Ore");
        TestMaterials[look.name] = NativeTransmogPricing.ParseOverrides(
            $"{look.name}: true, true, auto, {trophy.name}:2, {mold.name}:1, {ore.name}:1")[look.name].Materials!;
        var explicitPrice = Price();
        var firstTrophy = Carry(trophy, 1);
        var moldStack = Carry(mold, 2);
        Check(GetNativeTransmogOwned(player, target, trophy.name) == 1 && GetNativeTransmogOwned(player, target, mold.name) == 2 &&
            !Apply(explicitPrice, out message) && message == "$inventoryslots_transmog_need_materials" &&
            bag.Contains(firstTrophy) && moldStack.m_stack == 2 && ore2.m_stack == 1,
            "Explicit trophy costs count carried stacks and a shortage leaves all named ingredients in place");
        var nextTrophies = Carry(trophy, 3);
        Check(Apply(explicitPrice, out _) && !bag.Contains(firstTrophy) && nextTrophies.m_stack == 2 &&
            moldStack.m_stack == 1 && !bag.Contains(ore2) && reserve.m_stack == 90,
            "An explicit cost spends exactly the specified trophies, built-in mold and user-blacklisted ingredient");
        Check(TryApplyNativeTransmog(player, target, NativeLookOriginal, out _, NativeTransmogCost.Free), "Free reset");
        var helmet = Add("SpareHelmet", ItemType.Helmet);
        var spare = Carry(helmet, 1);
        TestMaterials[look.name] = new Dictionary<string, int> { [helmet.name] = 1, [trophy.name] = 1 };
        Check(Price().Unavailable && GetNativeTransmogOwned(player, target, helmet.name) == 0 &&
            !Apply(Price(), out message) && message == "$inventoryslots_transmog_invalid_material_cost" &&
            bag.Contains(spare) && nextTrophies.m_stack == 2,
            "An equipment ingredient rejects the whole explicit charge and preserves the item and other ingredients");
        TestMaterials[look.name] = new Dictionary<string, int> { ["missingPrefab"] = 1 };
        Check(Price().Unavailable, "Unknown explicit materials cannot become free");
        TestMaterials[look.name] = new Dictionary<string, int> { ["Ore"] = 7 };
        Check(Price().Items.SequenceEqual(new[] { ("Ore", 7) }), "Explicit amounts are final quantities");
        TestMaterials[look.name] = new Dictionary<string, int>();
        Check(Apply(Price(), out _) && nextTrophies.m_stack == 2, "An explicit free material override charges nothing");
        CurrentTransmogCostMode = NativeTransmogCostMode.Coins;
        Check(Price().Matches(NativeTransmogCost.Coins(12)), "Coin mode remains independent of recipe materials");
        Check(TryApplyNativeTransmog(player, target, NativeLookOriginal, out _), "Reset the outfit before testing fixed prices");
        TestMaterials[look.name] = new Dictionary<string, int> { ["missingOverrideIngredient"] = 7 };
        var coins = Carry(currency, 12);
        CurrentTransmogCostMode = NativeTransmogCostMode.Free;
        var freeQuote = Price();
        Check(freeQuote.Matches(NativeTransmogCost.Free) && !Apply(NativeTransmogCost.Coins(12), out message) &&
            message == "$inventoryslots_transmog_price_changed", "Free mode supersedes all price overrides and invalidates a stale coin quote");
        var unknown = Add("UndiscoveredHelmet", ItemType.Helmet);
        Check(!TryApplyNativeTransmog(player, target, unknown.name, out message, freeQuote) &&
            message == NativeAppearanceDiscoveryHint, "Free pricing still requires discovery");
        var stock = bag.Select(item => (item, item.m_stack)).ToArray();
        Check(Apply(freeQuote, out _) && GetNativeTransmogLook(player, target) == look.name &&
            stock.SequenceEqual(bag.Select(item => (item, item.m_stack))), "Free mode applies a known look without spending inventory");
        Check(TryApplyNativeTransmog(player, target, NativeLookOriginal, out _), "Restore the original look");

        CurrentTransmogCostMode = NativeTransmogCostMode.PoV;
        Check(Price().Unavailable && !Apply(Price(), out message) && message == "$inventoryslots_transmog_missing_pov_rune" &&
            coins.m_stack == 12 && GetNativeTransmogLook(player, target) == NativeLookOriginal,
            "Missing PoV currency blocks custom looks without a coin or free fallback");
        Check(TryApplyNativeTransmog(player, target, NativeLookHidden, out _, NativeTransmogCost.Free) &&
            TryApplyNativeTransmog(player, target, NativeLookOriginal, out _, NativeTransmogCost.Free),
            "Hidden and Original work without the optional PoV currency");
        var rune = Add("PT_RuneOfGuise", ItemType.Other);
        var similarRune = Add("DifferentRune", ItemType.Other);
        similarRune.m_itemData.m_shared.m_name = rune.m_itemData.m_shared.m_name;
        var impostor = Carry(similarRune, 2);
        var runeQuote = Price();
        Check(!runeQuote.Unavailable && runeQuote.Items.SequenceEqual(new[] { ("PT_RuneOfGuise", 1) }) &&
            !Apply(runeQuote, out message) && message == "$inventoryslots_transmog_need_materials" &&
            impostor.m_stack == 2 && coins.m_stack == 12, "One exact rune is required even with matching shared names and a YAML override");
        var runes = Carry(rune, 2);
        Check(!Apply(freeQuote, out message) && message == "$inventoryslots_transmog_price_changed" && runes.m_stack == 2,
            "Switching from Free to PoV requires a fresh rune quote before charging");
        Check(Apply(runeQuote, out _) && runes.m_stack == 1 && Apply(runeQuote, out _) &&
            runes.m_stack == 1 && coins.m_stack == 12 && impostor.m_stack == 2,
            "A custom look costs one rune; retrying the same applied look costs nothing");
        Check(TryApplyNativeTransmog(player, target, NativeLookOriginal, out _, NativeTransmogCost.Free) &&
            Apply(runeQuote, out _) && !bag.Contains(runes), "Applying again after reset consumes the last rune");
        TestMaterials.Clear();
        CurrentTransmogCostMode = NativeTransmogCostMode.Coins;
        _nativeRecipeMaterialBlacklist = new("");
        Console.WriteLine("Materials, Coins, Free and PoV pricing, quote revalidation and exact-prefab payment checks passed.");
    }
}
