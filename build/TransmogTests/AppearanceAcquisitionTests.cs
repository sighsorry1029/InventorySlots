using ItemData = ItemDrop.ItemData;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    internal static void TestAppearanceAcquisition()
    {
        static void Check(bool pass, string label)
        {
            if (!pass) throw new Exception(label);
        }
        static ItemData Item(string key, ItemData.ItemType type, int count = 1) =>
            new() { Id = key, m_shared = new() { m_itemType = type }, m_stack = count };

        var player = Player.m_localPlayer = new Player { Id = 41 };
        var profile = new PlayerProfile { Id = 41 };
        Game.instance = new Game { Profile = profile };
        var history = profile.m_playerStats[0].m_itemPickupStats;
        history["$old"] = 1;
        history["$zero"] = 0;
        Check(HasNativeTransmogAcquisition(player, "OldCape", "$old"), "A verified positive pickup may reveal its unique prefab");
        Check(!HasNativeTransmogAcquisition(player, "OtherCape", null), "An ambiguous shared name cannot grant an acquisition");
        Check(!HasNativeTransmogAcquisition(player, "ZeroCape", "$zero"), "A zero pickup is not evidence");
        history["$zero"] = 2;
        Check(HasNativeTransmogAcquisition(player, "ZeroCape", "$zero"), "An existing statistic can become positive");
        profile.Id = 0;
        Check(!HasNativeTransmogAcquisition(player, "OldCape", "$old"), "An unbound local profile cannot reveal a look");
        profile.Id = 42;
        Check(!HasNativeTransmogAcquisition(player, "OldCape", "$old"), "A switched profile cannot reveal a different character's looks");
        profile.Id = 41;
        var other = new Player { Id = 41 };
        Check(!HasNativeTransmogAcquisition(other, "OldCape", "$old"), "Only the active local player can use historical fallback");

        const string exact = "Festive\nCape%23";
        var item = Item(exact, ItemData.ItemType.Shoulder);
        var bag = player.GetInventory().GetAllItems();
        bag.Add(item);
        bag.Add(Item("Stone", ItemData.ItemType.Other));
        bag.Add(Item("Ghost", ItemData.ItemType.Helmet, 0));
        InventoryBusy = true;
        RecordCarriedNativeAppearances(player);
        Check(!HasNativeTransmogAcquisition(player, exact, null), "Ignore transient inventory while it is being restored");
        InventoryBusy = false;
        RetryPendingAppearanceAcquisition(player);
        Check(HasNativeTransmogAcquisition(player, exact, null), "Recovery records the exact retained item");
        Check(!HasNativeTransmogAcquisition(player, "Stone", null) && !HasNativeTransmogAcquisition(player, "Ghost", null),
            "Only real, positive-stack eligible equipment is recorded");
        bag.Clear();
        RecordCarriedNativeAppearances(player);
        var reloaded = new Player { Id = 41, m_customData = new(player.m_customData) };
        Game.instance = null;
        Player.m_localPlayer = reloaded;
        Check(HasNativeTransmogAcquisition(reloaded, exact, null), "Escaped exact IDs survive consumption, transfer and player reload");
        Check(!HasNativeTransmogAcquisition(other, exact, null), "A second player never inherits the first player's record");
        reloaded.m_customData.Clear();
        Check(!HasNativeTransmogAcquisition(reloaded, exact, null), "Refresh a replaced save even on the same player object");
        reloaded.GetInventory().GetAllItems().Add(item);
        reloaded.IsOwned = false;
        RecordCarriedNativeAppearances(reloaded);
        RecordCarriedNativeAppearances(player);
        Check(!HasNativeTransmogAcquisition(reloaded, exact, null), "Only locally owned inventory events can add records");
        Console.WriteLine("Appearance per-character acquisitions, item persistence and verified pickup statistics passed.");
    }
}
