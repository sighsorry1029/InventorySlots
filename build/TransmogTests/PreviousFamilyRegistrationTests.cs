using UnityEngine;
using ItemData = ItemDrop.ItemData;
using ItemType = ItemDrop.ItemData.ItemType;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    internal static void TestPreviousFamilyRegistrations()
    {
        const string prefix = "InventorySlots.Appearance.slots.v1.";
        var player = new Player();
        var db = ObjectDB.instance;
        ItemData Register(string name, ItemType type, float parry = 1.5f)
        {
            var item = new ItemData { Id = name };
            item.m_shared.m_itemType = type;
            item.m_shared.m_skillType = type == ItemType.Shield ? Skills.SkillType.Blocking : Skills.SkillType.Axes;
            item.m_shared.m_timedBlockBonus = parry;
            item.m_dropPrefab = new GameObject(name, new ItemDrop { m_itemData = item });
            db.m_items.Add(item.m_dropPrefab);
            return item;
        }
        static void Check(bool valid, string message) { if (!valid) throw new Exception(message); }
        var round = Register("OldRoundShield", ItemType.Shield);
        var buckler = Register("OldBuckler", ItemType.Shield, 2.5f);
        var tower = Register("OldTower", ItemType.Shield, 1f);
        string token = buckler.Id + "\nOldBucklerLook";
        player.m_customData[prefix + "shield"] = token;
        SaveNativeTransmogRegistration(player, round, round.Id, "RoundLook");
        Check(GetNativeTransmogLook(player, buckler) == "OldBucklerLook" &&
              GetNativeTransmogLook(player, round) == "RoundLook" && GetNativeTransmogLook(player, tower) == NativeLookOriginal &&
              !player.m_customData.ContainsKey(prefix + "shield"), "Reading another shield must route a saved registration to its own subtype");
        SaveNativeTransmogRegistration(player, buckler, buckler.Id, "NewBucklerLook");
        player.m_customData[prefix + "shield"] = token;
        Check(GetNativeTransmogLook(player, buckler) == "NewBucklerLook", "An existing subtype registration wins over the combined shield field");
        SaveNativeTransmogRegistration(player, buckler, buckler.Id, NativeLookOriginal);
        Check(GetNativeTransmogLook(player, buckler) == NativeLookOriginal, "Clearing the current subtype must not revive old data");

        player.m_customData[prefix + "shield"] = "AddedLaterShield\nSavedModLook";
        Check(GetNativeTransmogLook(player, round) == "RoundLook" && player.m_customData.ContainsKey(prefix + "shield"),
            "An unavailable shield prefab must neither occupy a known subtype nor lose its registration");
        var returned = Register("AddedLaterShield", ItemType.Shield, 1f);
        Check(GetNativeTransmogLook(player, returned) == "SavedModLook" && !player.m_customData.ContainsKey(prefix + "shield"),
            "A returning mod shield must recover its saved appearance");

        var left = Register("OldLeftBattleaxe", ItemType.TwoHandedWeaponLeft);
        var right = Register("OldRightBattleaxe", ItemType.TwoHandedWeapon);
        player.m_customData[prefix + "twohand.left.axe"] = left.Id + "\nLeftLook";
        Check(GetNativeTransmogLook(player, left) == "LeftLook" && GetNativeTransmogLook(player, right) == NativeLookOriginal,
            "A lone former left-hand registration must remain usable");
        player.m_customData[prefix + "twohand.right.axe"] = right.Id + "\nRightLook";
        player.m_customData[prefix + "twohand.left.axe"] = left.Id + "\nLeftLook";
        Check(GetNativeTransmogLook(player, left) == NativeLookOriginal && GetNativeTransmogLook(player, right) == "RightLook" &&
              !player.m_customData.ContainsKey(prefix + "twohand.left.axe"), "Pre-existing right and left registrations must resolve to one stable owner");
        SaveNativeTransmogRegistration(player, right, right.Id, NativeLookOriginal);
        Check(GetNativeTransmogLook(player, left) == NativeLookOriginal, "Restoring the original cannot revive the retired hand registration");
        Console.WriteLine("Existing shield and left/right weapon registration checks passed.");
    }
}
