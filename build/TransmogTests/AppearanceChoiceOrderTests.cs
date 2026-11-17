using ItemData = ItemDrop.ItemData;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    internal static void TestAppearanceCatalog()
    {
        ObjectDB db = ObjectDB.instance;
        db.m_items.Clear();
        db.m_recipes.Clear();
        var player = Player.m_localPlayer = new Player();
        ItemDrop Register(string id, string name, ItemData.ItemType type = ItemData.ItemType.Helmet)
        {
            var drop = new ItemDrop { m_itemData = new ItemData { Id = id } };
            drop.m_itemData.m_shared.m_itemType = type;
            drop.m_itemData.m_shared.m_name = name;
            db.m_items.Add(new UnityEngine.GameObject(id, drop));
            return drop;
        }
        var target = Register("LootTarget", "$helm");
        var first = Register("Crafted", "$helm");
        var alternate = Register("LootOnly", "$helm");
        var seasonal = Register("Seasonal", "$feast");
        var live = new Recipe { m_item = first };
        var winter = new Recipe { m_item = seasonal, m_enabled = false };
        db.m_recipes.AddRange(new[] { live, winter });
        Register("OtherCategory", "$cape", ItemData.ItemType.Shoulder);
        var material = Register("Material", "$helm", ItemData.ItemType.Other);
        Register("NoIcon", "$invisible").m_itemData.m_shared.m_icons = Array.Empty<object>();
        ResourceTierByToken[seasonal.m_itemData.Id] = 3;
        InvalidateNativeTransmogCatalog();
        void Candidates(params string[] expected)
        {
            if (!GetAllNativeAppearanceLooks().Where(look => IsNativeTransmogCompatible(target.m_itemData, look) && look.Id != target.m_itemData.Id).Select(NativeTransmogKey).SequenceEqual(expected))
                throw new Exception("Unexpected appearance catalog: " + string.Join(", ", expected));
        }
        Candidates("Seasonal", "Crafted", "LootOnly");
        var all = GetAllNativeAppearanceLooks();
        if (!all.Select(NativeTransmogKey).SequenceEqual(new[] { "Seasonal", "OtherCategory", "Crafted", "LootOnly", "LootTarget" })
            || !ReferenceEquals(all, GetAllNativeAppearanceLooks()))
            throw new Exception("The full gallery must include each supported prefab across slots in tier, name and prefab order, sharing its cache");
        player.KnownRecipes.Add("$helm");
        if (IsNativeTransmogAcquired(player, "Crafted") || IsNativeTransmogAcquired(player, "LootOnly"))
            throw new Exception("Learning a recipe unlocked its equipment or a different prefab with the same name");
        var profile = new PlayerProfile { Id = player.Id };
        Game.instance = new Game { Profile = profile };
        var pickups = profile.m_playerStats[0].m_itemPickupStats;
        pickups["$helm"] = 5;
        pickups["$feast"] = 1;
        if (IsNativeTransmogAcquired(player, "Crafted") || IsNativeTransmogAcquired(player, "LootOnly") ||
            !IsNativeTransmogAcquired(player, "Seasonal"))
            throw new Exception("Only a unique pickup counter may reveal historical ownership");
        material.m_itemData.m_shared.m_name = "$feast";
        if (IsNativeTransmogAcquired(player, "Seasonal", recheckCatalog: true))
            throw new Exception("A non-armor prefab sharing a pickup counter must prevent ambiguous payment");
        Game.instance = null;
        RememberPickup(player, alternate.m_itemData);
        if (!IsNativeTransmogAcquired(player, "LootOnly") || IsNativeTransmogAcquired(player, "Crafted"))
            throw new Exception("The recipe-less item pickup must reveal exactly its own prefab");
        live.m_enabled = false;
        UnityEngine.Time.frameCount++;
        Candidates("Seasonal", "Crafted", "LootOnly");
        player.CurrentSeason = new SeasonalItemGroup();
        player.CurrentSeason.Recipes.Add(winter);
        UnityEngine.Time.frameCount++;
        Candidates("Seasonal", "Crafted", "LootOnly");
        if (IsNativeTransmogAcquired(player, "Seasonal")) throw new Exception("An active season granted an unacquired look");
        RememberPickup(player, seasonal.m_itemData);
        db.m_recipes.Clear();
        player.CurrentSeason = null;
        _uiLocalizationVersion++;
        Candidates("Seasonal", "Crafted", "LootOnly");
        if (!IsNativeTransmogAcquired(player, "Seasonal", recheckCatalog: true))
            throw new Exception("Removing a recipe made previously owned equipment unavailable");
        Console.WriteLine("Appearance catalog includes supported equipment independently of recipe, crafting and season.");
    }
}
