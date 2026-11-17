using UnityEngine;
using ItemData = ItemDrop.ItemData;
using ItemType = ItemDrop.ItemData.ItemType;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    internal static void TestAppearanceDonorRules()
    {
        static void Check(bool condition, string message)
        {
            if (!condition) throw new Exception(message);
        }

        var db = ObjectDB.instance;
        db.m_items.Clear();
        db.m_recipes.Clear();
        var player = Player.m_localPlayer = new Player();
        ItemData Add(string id)
        {
            var item = new ItemData { Id = id };
            item.m_shared.m_itemType = ItemType.Helmet;
            item.m_shared.m_name = "$item_" + id;
            item.m_dropPrefab = new GameObject(id, new ItemDrop { m_itemData = item });
            db.m_items.Add(item.m_dropPrefab);
            return item;
        }
        void SetRule(string id, bool enabled, bool discovery)
        {
            _transmogOverrides[id] = new NativeTransmogPricing.Override { LookEnabled = enabled, RequireDiscovery = discovery };
            InvalidateNativeTransmogCatalog();
        }
        var worn = Add("FW_EquippedHelmet");
        var look = Add("BorrowedHelmet");
        var blocked = Add("SP_AcquiredHelmet");
        var odin = Add("HelmetOdin");
        var coins = new ItemData { Id = "Coins", m_stack = 20, m_gridPos = new Vector2i(1, 0) };
        player.GetInventory().Items.AddRange(new[] { worn, coins });
        player.Equipped.Add(worn);
        TestCoinPrice = 5;
        try
        {
            RememberPickup(player, blocked);
            InvalidateNativeTransmogCatalog();
            Check(IsNativeTransmogLookAvailable(player, odin.Id), "An unacquired Odin helmet is available by default");
            SetRule(odin.Id, true, true);
            Check(!IsNativeTransmogLookAvailable(player, odin.Id), "A prefab override can require discovery for the Odin helmet");
            SetRule(odin.Id, false, false);
            Check(!IsNativeTransmogLookAvailable(player, odin.Id), "An explicit donor ban takes precedence over discovery-free defaults");
            Check(IsNativeTransmogTarget(worn) && !GetAllNativeAppearanceLooks().Any(item => item.Id == worn.Id),
                "A disabled donor can still wear a different look");
            Check(IsNativeTransmogAcquired(player, blocked.Id) && !IsNativeTransmogLookAvailable(player, blocked.Id) &&
                !TryApplyNativeTransmog(player, worn, blocked.Id, out _, 5), "Discovery cannot override the disabled donor policy");
            Check(!TryApplyNativeTransmog(player, worn, look.Id, out _, 5) && coins.m_stack == 20, "Default discovery is required");
            DefaultAppearanceRequiresDiscovery = false;
            Check(IsNativeTransmogLookAvailable(player, look.Id) && !IsNativeTransmogAcquired(player, look.Id) &&
                !IsNativeTransmogLookAvailable(player, blocked.Id), "Disabling the default opens eligible looks without recording acquisitions");
            SetRule(look.Id, true, true);
            Check(!IsNativeTransmogLookAvailable(player, look.Id) && !TryApplyNativeTransmog(player, worn, look.Id, out _, 5),
                "A prefab can still require discovery with the global default off");
            DefaultAppearanceRequiresDiscovery = true;
            SetRule(look.Id, true, false);
            Check(IsNativeTransmogLookAvailable(player, look.Id) && !IsNativeTransmogAcquired(player, look.Id) &&
                TryApplyNativeTransmog(player, worn, look.Id, out _, 5) && coins.m_stack == 15, "Discovery-free looks cost the quoted price");
            string saved = GetNativeTransmogRegistrationToken(player, worn);
            SetRule(look.Id, false, false);
            Check(!IsNativeTransmogCompatible(worn, look) && !IsNativeTransmogLookAvailable(player, look.Id) &&
                !TryApplyNativeTransmog(player, worn, look.Id, out _, 5) && GetNativeTransmogRegistrationToken(player, worn) == saved,
                "Disabling a previously paid look blocks its model and preserves the registration");
            SetRule(look.Id, true, true);
            Check(!IsNativeTransmogLookAvailable(player, look.Id) && IsNativeTransmogCompatible(worn, look) &&
                GetNativeTransmogLook(player, worn) == look.Id && coins.m_stack == 15, "Re-enabling restores the paid pair without recording a pickup");
            Check(TryApplyNativeTransmog(player, worn, NativeLookOriginal, out _, 0) &&
                !TryApplyNativeTransmog(player, worn, look.Id, out _, 5), "Restoring the original is free and a new application requires discovery again");
            SetRule(blocked.Id, true, true);
            Check(IsNativeTransmogLookAvailable(player, blocked.Id) && TryApplyNativeTransmog(player, worn, blocked.Id, out _, 5)
                && coins.m_stack == 10, "An explicit exception can use the exact discovery recorded while disabled");
        }
        finally
        {
            DefaultAppearanceRequiresDiscovery = true;
            _transmogOverrides.Clear();
            InvalidateNativeTransmogCatalog();
        }
        Console.WriteLine("Donor rules, discovery-free pricing, disabled worn originals and saved registrations passed.");
    }
}
