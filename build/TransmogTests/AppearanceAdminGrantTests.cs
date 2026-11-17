using ItemData = ItemDrop.ItemData;
using ItemType = ItemDrop.ItemData.ItemType;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    private static void RefreshNativeAppearanceAdminGrants(Player player) { }

    internal static void TestAppearanceAdminGrants()
    {
        static void Check(bool pass, string message)
        {
            if (!pass) throw new Exception(message);
        }

        var db = ObjectDB.instance;
        db.m_items.Clear();
        db.m_recipes.Clear();
        ItemData Register(string id, string sharedName, ItemType type = ItemType.Shoulder)
        {
            var item = new ItemData { Id = id };
            item.m_shared.m_name = sharedName;
            item.m_shared.m_itemType = type;
            db.m_items.Add(new UnityEngine.GameObject(id, new ItemDrop { m_itemData = item }));
            return item;
        }

        var target = Register("WornCape", "$worn").Clone();
        var twinA = Register("CapeA", "$twins");
        var twinB = Register("CapeB", "$twins");
        var historical = Register("OldCape", "$unique");
        var retired = Register("RetiredCape", "$retired");
        Register("Material", "$material", ItemType.Other);
        InvalidateNativeTransmogCatalog();

        var player = Player.m_localPlayer = new Player { Id = 50 };
        var profile = new PlayerProfile { Id = 50 };
        Game.instance = new Game { Profile = profile };
        var pickups = profile.m_playerStats[0].m_itemPickupStats;
        pickups["$unique"] = 2;
        pickups["$twins"] = 1;
        bool Known(ItemData item) => IsNativeTransmogAcquired(player, item.Id, recheckCatalog: true);
        int Change(string key, bool learn)
        {
            Check(TrySetNativeAppearanceAdminGrants(player, key, learn, out int changed), $"Expected a valid grant edit for {key}");
            return changed;
        }

        Check(!Known(twinA) && !Known(twinB) && Known(historical), "Only unambiguous historical pickups reveal an appearance");
        foreach (var invalid in new[] { "Material", "$twins", "capea", "Unknown" })
            Check(!TrySetNativeAppearanceAdminGrants(player, invalid, true, out _), $"Reject unsupported or non-canonical ID '{invalid}'");
        Check(Change(twinA.Id, true) == 1 && Change(twinA.Id, true) == 0 && Known(twinA) && !Known(twinB),
            "Granting one exact prefab with a shared pickup name is idempotent");
        var other = new Player { Id = 51 };
        Check(!IsNativeTransmogAcquired(other, twinA.Id) && !TrySetNativeAppearanceAdminGrants(other, twinA.Id, true, out _),
            "Another character neither inherits grants nor receives local edits");
        InventoryBusy = true;
        try
        {
            Check(!TrySetNativeAppearanceAdminGrants(player, twinB.Id, true, out _) && !Known(twinB),
                "An inventory restore in progress rejects edits");
        }
        finally { InventoryBusy = false; }
        player = Player.m_localPlayer = new Player { Id = 50, m_customData = new(player.m_customData) };
        Check(Known(twinA) && !Known(twinB) && player.GetInventory().Items.Count == 0 &&
              pickups.Count == 2 && pickups["$unique"] == 2 && pickups["$twins"] == 1,
            "Character save round trip preserves the exact grant without creating gear or changing vanilla pickups");

        player.Equipped.Add(target);
        var coins = new ItemData { Id = "Coins", m_stack = 7, m_gridPos = new(1, 0) };
        player.GetInventory().Items.AddRange(new[] { target, coins });
        TestCoinPrice = 3;
        Check(TryApplyNativeTransmog(player, target, twinA.Id, out _, 3) && coins.m_stack == 4,
            "An admin grant goes through normal compatibility and coin payment");
        Check(Change(twinA.Id, false) == 1 && Change(twinA.Id, false) == 0 && !Known(twinA) &&
              GetNativeTransmogLook(player, target) == twinA.Id && coins.m_stack == 4,
            "Revoking a grant leaves an already paid registration and its coin cost intact");
        Check(TryApplyNativeTransmog(player, target, NativeLookOriginal, out _, 0) &&
              !TryApplyNativeTransmog(player, target, twinA.Id, out _, 3) && coins.m_stack == 4,
            "A revoked appearance cannot be purchased again until acquired");

        Check(Change("all", true) > 0 && Change("ALL", true) == 0 && Known(twinA) && Known(twinB) &&
              Known(retired) && !IsNativeTransmogAcquired(player, "Material"),
            "Bulk grant reveals the supported catalog and repeated requests do not change it");
        RememberPickup(player, twinA);
        var retiredPrefab = db.GetItemPrefab(retired.Id)!;
        db.m_items.Remove(retiredPrefab);
        Check(Change(retired.Id, false) == 1, "A removed mod prefab may still be revoked by its original granted ID");
        db.m_items.Add(retiredPrefab);
        Check(!Known(retired) && Change(retired.Id, true) == 1, "Returning to the catalog does not restore a single revoked grant");
        db.m_items.Remove(retiredPrefab);
        Check(Change("all", false) > 0 && Change("all", false) == 0 && Known(twinA) && !Known(twinB) && Known(historical),
            "Revoking every grant retains exact natural acquisitions made during the grant and historical pickups");
        db.m_items.Add(retiredPrefab);
        Check(!Known(retired), "Restoring a removed mod cannot restore its revoked grant");
        Console.WriteLine("Appearance admin grants passed (single and bulk edits, character reload, catalog changes, acquisition and payment).");
    }
}
