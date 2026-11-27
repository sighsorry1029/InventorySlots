using UnityEngine;
using ItemData = ItemDrop.ItemData;
using ItemType = ItemDrop.ItemData.ItemType;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    private static bool TestAzuSource, TestAzuLeaveOne;
    private static readonly List<(Container Chest, HashSet<string> AllowedPrefabs)> TestAzuChests = new();
    private static readonly List<Container> TestSavedChests = new();
    private static int TestAzuQueries;
    private static bool TestExpectSaveFailure;
    private static Action<Inventory>? TestPaymentNotify;
    private static bool HasAzuCraftyBoxesCraftingSource() => TestAzuSource;
    private static List<(Container Chest, HashSet<string> AllowedPrefabs)> GetNativeAzuMaterialSources(
        Player player, NativeTransmogCost cost, out bool leaveOne)
    {
        TestAzuQueries++;
        leaveOne = TestAzuLeaveOne;
        return new(TestAzuChests);
    }
    private static void SaveNativeAzuContainer(Container chest)
    {
        TestSavedChests.Add(chest);
        if (TestExpectSaveFailure && TestSavedChests.Count == 2)
            throw new InvalidOperationException("injected chest save failure");
    }

    internal static void TestAppearanceContainerMaterials()
    {
        var db = ObjectDB.instance;
        db.m_items.Clear();
        db.m_recipes.Clear();
        InvalidateNativeTransmogCatalog();
        var player = Player.m_localPlayer = new Player();
        var bag = player.GetInventory();
        var chest = new Container();
        var otherChest = new Container();
        var allowed = new HashSet<string>(StringComparer.Ordinal) { "Ore", "Fiber", "Coins", NativePoVRunePrefab };
        ItemData Prefab(string id, ItemType type)
        {
            var drop = new ItemDrop();
            var item = drop.m_itemData;
            item.Id = id;
            item.m_shared.m_itemType = type;
            item.m_shared.m_name = "$item_" + id;
            item.m_dropPrefab = new GameObject(id, drop);
            db.m_items.Add(item.m_dropPrefab);
            return item;
        }
        static ItemData Stack(Inventory inventory, ItemData prefab, int count)
        {
            var item = prefab.Clone();
            item.m_gridPos = new(inventory.Items.Count, 0);
            item.m_stack = count;
            inventory.Items.Add(item);
            return item;
        }
        static void Check(bool pass, string message)
        {
            if (!pass) throw new Exception(message);
        }
        var look = Prefab("ChestPaymentLook", ItemType.Helmet);
        var target = Stack(bag, Prefab("ChestPaymentHelmet", ItemType.Helmet), 1);
        player.Equipped.Add(target);
        RememberPickup(player, look);
        var ore = Prefab("Ore", ItemType.Other);
        var sameName = Prefab("DifferentOre", ItemType.Other);
        sameName.m_shared.m_name = ore.m_shared.m_name;
        var wrongOre = Stack(chest.Bag, sameName, 15);
        Stack(chest.Bag, ore, 30).m_worldLevel = Game.m_worldLevel - 1;
        var carriedOre = Stack(bag, ore, 2);
        var reserved = Stack(bag, ore, 10);
        player.Equipped.Add(reserved);
        var firstOre = Stack(chest.Bag, ore, 3);
        var secondOre = Stack(otherChest.Bag, ore, 2);
        var fiber = Prefab("Fiber", ItemType.Other);
        var fiberStack = Stack(chest.Bag, fiber, 2);
        var coins = Stack(chest.Bag, Prefab("Coins", ItemType.Other), 10);
        var rune = Stack(chest.Bag, Prefab(NativePoVRunePrefab, ItemType.Other), 2);
        var original = NativeTransmogCost.Free;
        bool Apply(NativeTransmogCost quote, out string message) =>
            TryApplyNativeTransmog(player, target, look.Id, out message, quote);
        bool Reset() => TryApplyNativeTransmog(player, target, NativeLookOriginal, out _, original);
        TestCoinPrice = 1;
        CurrentTransmogCostMode = NativeTransmogCostMode.Materials;
        TestMaterials[look.Id] = new Dictionary<string, int> { [ore.Id] = 5, [fiber.Id] = 1 };
        TestAzuChests.Add((chest, allowed));
        TestAzuChests.Add((otherChest, new(StringComparer.Ordinal) { ore.Id }));
        TestAzuSource = TestAzuLeaveOne = true;
        try
        {
            var quote = GetNativeTransmogCost(look);
            var counts = GetNativeAzuMaterialCounts(player, quote);
            Check(counts[ore.Id] == 3 && counts[fiber.Id] == 1 && GetNativeTransmogOwned(player, target, ore.Id) == 2,
                "Counting and payment use the same exact-prefab, equipment and leave-one rules.");
            allowed.Remove(fiber.Id);
            Check(!Apply(quote, out _) && bag.ContainsItem(carriedOre) && firstOre.m_stack == 3 &&
                secondOre.m_stack == 2 && TestSavedChests.Count == 0 && GetNativeTransmogLook(player, target) == NativeLookOriginal,
                "An ineligible last ingredient must leave all earlier stacks and the appearance untouched.");
            allowed.Add(fiber.Id);
            TestAzuSource = false;
            Check(!Apply(quote, out _) && bag.ContainsItem(carriedOre), "A disconnected provider cannot pay a carried shortage.");
            TestAzuSource = true;
            TestExpectSaveFailure = true;
            var order = bag.Items.ToArray();
            var notified = new List<Inventory>();
            TestPaymentNotify = notified.Add;
            Check(!Apply(quote, out _) && bag.Items.SequenceEqual(order) && carriedOre.m_stack == 2 &&
                fiberStack.m_stack == 2 && firstOre.m_stack == 3 && secondOre.m_stack == 2 &&
                TestSavedChests.Count == 4 && notified.Count == 0 && GetNativeTransmogLook(player, target) == NativeLookOriginal,
                "A second-chest save failure restores the exact bag and chest stacks and re-saves touched chests before notification.");
            TestSavedChests.Clear();
            TestExpectSaveFailure = false;
            TestPaymentNotify = inventory =>
            {
                Check(GetNativeTransmogLook(player, target) == look.Id && TestSavedChests.Count == 2,
                    "Both payment and registration must be visible before an inventory listener runs.");
                notified.Add(inventory);
            };
            Check(Apply(quote, out _) && !bag.ContainsItem(carriedOre) && reserved.m_stack == 10 && wrongOre.m_stack == 15 &&
                firstOre.m_stack == 1 && secondOre.m_stack == 1 && fiberStack.m_stack == 1 &&
                TestSavedChests.Count == 2 && TestSavedChests.Contains(chest) && TestSavedChests.Contains(otherChest) &&
                notified.Count == 3 && notified.Contains(bag) && notified.Contains(chest.Bag) && notified.Contains(otherChest.Bag),
                "One purchase combines exact carried stock and allowed chests and leaves one per prefab per chest.");
            TestPaymentNotify = null;
            int queries = TestAzuQueries;
            Check(Apply(quote, out _) && Reset() && TestAzuQueries == queries && TestSavedChests.Count == 2,
                "Applying the same appearance again and restoring original must not resubmit payment.");

            TestMaterials[look.Id] = new Dictionary<string, int> { [NativePoVRunePrefab] = 1 };
            var materialRune = GetNativeTransmogCost(look);
            CurrentTransmogCostMode = NativeTransmogCostMode.PoV;
            var povRune = GetNativeTransmogCost(look);
            Check(materialRune.Items.SequenceEqual(povRune.Items) && !materialRune.Matches(povRune) &&
                !Apply(materialRune, out string message) && message == "$inventoryslots_transmog_price_changed",
                "Changing the source policy invalidates a rune quote even when prefab and quantity match.");
            Check(!Apply(povRune, out _) && rune.m_stack == 2 && TestAzuQueries == queries,
                "PoV runes in chests cannot pay a fixed PoV cost.");
            CurrentTransmogCostMode = NativeTransmogCostMode.Coins;
            Check(!Apply(GetNativeTransmogCost(look), out _) && coins.m_stack == 10 && TestAzuQueries == queries,
                "Coins mode cannot spend chest coins.");
            CurrentTransmogCostMode = NativeTransmogCostMode.Materials;
            TestMaterials.Remove(look.Id);
            Check(!Apply(GetNativeTransmogCost(look), out _) && coins.m_stack == 10 && TestAzuQueries == queries,
                "A fallback coin price in Materials mode also uses only personal funds.");
            db.m_recipes.Add(new Recipe
            {
                m_item = look.m_dropPrefab!.Drop,
                m_resources = new[] { new Piece.Requirement { m_resItem = ore.m_dropPrefab!.Drop, m_amount = 1 } }
            });
            var converted = GetNativeTransmogCost(look);
            Check(converted.Items.SequenceEqual(new[] { ("Coins", 1) }) && !converted.Matches(NativeTransmogCost.Coins(1)) &&
                Apply(converted, out _) && coins.m_stack == 9 && Reset(),
                "Rounding every automatic ingredient to zero produces a material charge payable with chest coins");
            TestMaterials[look.Id] = new Dictionary<string, int> { [NativePoVRunePrefab] = 1 };
            Check(!Apply(povRune, out message) && message == "$inventoryslots_transmog_price_changed" &&
                Apply(materialRune, out _) && rune.m_stack == 1, "An explicit material override may spend the exact same rune from a chest.");
        }
        finally
        {
            TestMaterials.Remove(look.Id);
            TestAzuSource = TestAzuLeaveOne = false;
            TestPaymentNotify = null;
            TestExpectSaveFailure = false;
            TestAzuChests.Clear();
            TestSavedChests.Clear();
            CurrentTransmogCostMode = NativeTransmogCostMode.Coins;
        }
        Console.WriteLine("Appearance container payment checks passed.");
    }
}
