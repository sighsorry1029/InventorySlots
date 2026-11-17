using ItemData = ItemDrop.ItemData;
using ItemType = ItemDrop.ItemData.ItemType;
using UnityEngine;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    internal static void TestAppearanceStyles()
    {
        var db = ObjectDB.instance;
        db.m_items.Clear();
        db.m_recipes.Clear();
        InvalidateNativeTransmogCatalog();
        CurrentTransmogCostMode = NativeTransmogCostMode.Coins;
        TestCoinPrice = 7;
        var player = Player.m_localPlayer = new Player();
        var bag = player.GetInventory();
        ItemData Prefab(string name, ItemType type)
        {
            var item = new ItemData { Id = name };
            item.m_shared.m_name = "$item_" + name;
            item.m_shared.m_itemType = type;
            item.m_shared.m_variants = 4;
            item.m_shared.m_icons = Enumerable.Range(0, 4).Select(_ => new object()).ToArray();
            item.m_dropPrefab = new GameObject(name, new ItemDrop { m_itemData = item });
            db.m_items.Add(item.m_dropPrefab);
            return item;
        }
        ItemData Carry(ItemData prefab, int count)
        {
            var item = prefab.Clone();
            item.m_stack = count;
            item.m_gridPos = new(bag.Items.Count, 0);
            bag.Items.Add(item);
            return item;
        }
        static void Check(bool valid, string message) { if (!valid) throw new Exception(message); }
        var coins = Carry(Prefab("Coins", ItemType.Other), 100);
        var capePrefab = Prefab("StyledCape", ItemType.Shoulder);
        var cape = Carry(capePrefab, 1);
        cape.m_variant = 1;
        player.Equipped.Add(cape);
        var look = Prefab("OtherStyledCape", ItemType.Shoulder);
        RememberPickup(player, look);
        var quote = NativeTransmogCost.Coins(7);
        bool Apply(ItemData target, string key, int variant) =>
            TryApplyNativeTransmog(player, target, key, out _, quote, null, variant);
        Check(GetNativeAppearanceStyleCount(cape) == 4 && GetNativeAppearanceStyleCount(coins) == 1,
            "Only supported cape/shield families expose their authored styles.");
        Check(!IsNativeAppearanceStyleValid(cape, -1) && !IsNativeAppearanceStyleValid(cape, 4),
            "The style index must stay within the available icon and model variants.");
        Check(Apply(cape, look.Id, 3) && coins.m_stack == 93 &&
            GetNativeTransmogVariant(player, cape, look) == 3 && cape.m_variant == 1,
            "Applying a selected cape style costs once and preserves the real item's original pattern.");
        Check(Apply(cape, look.Id, 3) && coins.m_stack == 93,
            "Selecting the identical saved prefab and style again does not charge.");
        Check(Apply(cape, look.Id, 2) && coins.m_stack == 86 &&
            GetNativeTransmogVariant(player, cape, look) == 2,
            "Changing only a saved look's style is a new payable application.");
        string registered = GetNativeTransmogRegistrationToken(player, cape);
        Check(!Apply(cape, look.Id, 4) && coins.m_stack == 86 &&
            GetNativeTransmogRegistrationToken(player, cape) == registered,
            "An invalid style cannot debit currency or change the old appearance.");
        var reloaded = new Player { m_customData = new(player.m_customData) };
        Check(GetNativeTransmogLook(reloaded, cape) == look.Id &&
            GetNativeTransmogVariant(reloaded, cape, look) == 2,
            "A character reload retains the selected look and style.");
        Check(TryApplyNativeTransmog(player, cape, NativeLookOriginal, out _, NativeTransmogCost.Free) &&
            coins.m_stack == 86 && GetNativeTransmogLook(player, cape) == NativeLookOriginal && cape.m_variant == 1,
            "Restoring original appearance is free and restores its actual pattern.");

        // The equipped original is selectable even before this character's acquisition record exists.
        player.m_customData.Remove(AcquiredAppearanceKey);
        Check(!IsNativeTransmogLookAvailable(player, cape.Id) && Apply(cape, cape.Id, 2) &&
            coins.m_stack == 79 && GetNativeTransmogVariant(player, cape, cape) == 2,
            "A different pattern of the worn original is a valid appearance without a donor acquisition.");
        string oldStyle = GetNativeTransmogRegistrationToken(player, cape);
        Check(Apply(cape, cape.Id, 3) &&
            !TryApplyNativeTransmog(player, cape, cape.Id, out var stale, quote, oldStyle, 0) &&
            stale == "$inventoryslots_transmog_registration_changed" && coins.m_stack == 72,
            "Style changes participate in stale-registration protection.");
        Check(TryApplyNativeTransmog(player, cape, NativeLookOriginal, out _, NativeTransmogCost.Free),
            "A styled original can be reset.");
        Check(Apply(cape, cape.Id, cape.m_variant) && coins.m_stack == 72,
            "The actual original prefab and actual pattern already match, so no payment is needed.");

        var shield = Carry(Prefab("StyledShield", ItemType.Shield), 1);
        var shieldLook = Prefab("OtherStyledShield", ItemType.Shield);
        shield.m_shared.m_skillType = shieldLook.m_shared.m_skillType = Skills.SkillType.Blocking;
        shield.m_shared.m_animationState = shieldLook.m_shared.m_animationState = ItemData.AnimationState.Shield;
        shield.m_dropPrefab!.transform.Add("attach", rendered: true);
        shieldLook.m_dropPrefab!.transform.Add("attach", rendered: true);
        shield.m_variant = 1;
        player.Equipped.Add(shield);
        RememberPickup(player, shieldLook);
        Check(Apply(shield, shieldLook.Id, 3) && GetNativeTransmogVariant(player, shield, shieldLook) == 3 &&
            shield.m_variant == 1, "A saved shield style overrides its donor fallback without altering the real shield.");
        shieldLook.m_shared.m_icons = new object[] { new() };
        Check(GetNativeAppearanceStyleCount(shieldLook) == 1 && !Apply(shield, shieldLook.Id, 2),
            "The icon count caps selectable styles after a donor's authored variants change.");
        Check(GetNativeTransmogVariant(player, shield, shieldLook) == 0,
            "A stored shield style and inherited original variant outside the donor icons fall back to zero.");
        look.m_shared.m_icons = new object[] { new() };
        look.m_variant = 3;
        Check(GetNativeTransmogVariant(player, cape, look) == 0,
            "An invalid default cape style is clamped when the donor exposes only one icon.");
        cape.m_variant = 9;
        Check(GetNativeTransmogVariant(player, cape, cape) == 9,
            "Restoring the actual original preserves its authored variant even without a selectable icon.");
        TestCoinPrice = 12;
        Console.WriteLine("Appearance styles, same-prefab changes, repeat charges, persistence and original restoration passed.");
    }
}
