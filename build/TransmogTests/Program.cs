using InventorySlots;
using ItemData = ItemDrop.ItemData;
using ItemType = ItemDrop.ItemData.ItemType;
using UnityEngine;

InventorySlotsPlugin.TestTransactions();
InventorySlotsPlugin.TestAppearanceDonorRules();
InventorySlotsPlugin.TestAppearanceCatalog();
InventorySlotsPlugin.TestAppearanceAcquisition();
InventorySlotsPlugin.TestContainerAppearanceDiscovery();
InventorySlotsPlugin.TestAppearanceAdminGrants();
InventorySlotsPlugin.TestAppearanceCommand();
InventorySlotsPlugin.TestHandAppearances();
InventorySlotsPlugin.TestExtendedEquipmentAppearances();
InventorySlotsPlugin.TestModWeaponFamilies();
InventorySlotsPlugin.TestAppearanceMaterialCost();
InventorySlotsPlugin.TestAppearanceStyles();
InventorySlotsPlugin.TestAppearanceContainerMaterials();
InventorySlotsPlugin.TestPreviousFamilyRegistrations();
InventorySlotsPlugin.CheckNativeCraftFromMaterials();
InventorySlotsPlugin.CheckGalleryMaterialPayment();
PricingTests.Run();
InventorySlotsPlugin.TestEncyclopediaCatalog();
InventorySlotsPlugin.TestEncyclopediaDetailRoutes();
InventorySlotsPlugin.TestEncyclopediaSources();
CodexSourceCacheTests.Run();

namespace InventorySlots
{
    public sealed partial class InventorySlotsPlugin
    {
        private static readonly Dictionary<string, List<string>> PredefinedGroupOrders =
            ItemGroupRegistry.Sections.ToDictionary(section => section.Id, section => section.Subgroups.ToList());
        private static readonly Dictionary<string, List<string>> PredefinedGroupDefinitions = new();
        private static string NormalizeGroupId(string? id) => InventorySlotsConfigCore.NormalizeGroupId(id);
        private static bool MatchTankardCategory(ItemData item) => item.m_shared.m_attack.m_attackAnimation == "emote_drink";
        private static bool HasDamagingAttack(ItemData item) => item.m_shared.m_attack.m_attackAnimation.Length > 0;

        private static void RememberPickup(Player player, ItemData look)
        {
            var pickup = look.Clone();
            var items = player.GetInventory().GetAllItems();
            items.Add(pickup);
            try { RecordCarriedNativeAppearances(player); }
            finally { items.Remove(pickup); }
        }

        internal static void TestTransactions()
        {
            CurrentTransmogCostMode = NativeTransmogCostMode.Coins;
            var player = Player.m_localPlayer = new Player();
            var inventory = player.GetInventory();
            int nextCell = 0;
            ItemData Prefab(string id, ItemType type)
            {
                var item = new ItemData { Id = id };
                item.m_shared.m_itemType = type;
                item.m_shared.m_name = "$item_" + id;
                ObjectDB.instance.m_items.Add(new GameObject(id, new ItemDrop { m_itemData = item }));
                return item;
            }
            ItemData Carry(string id, ItemType type, int stack = 1)
            {
                var item = new ItemData { Id = id, m_gridPos = new(nextCell++, 0), m_stack = stack };
                item.m_shared.m_itemType = type;
                item.m_shared.m_name = "$item_" + id;
                inventory.Items.Add(item);
                return item;
            }
            void Check(bool value, string label) { if (!value) throw new Exception(label); }
            bool Apply(ItemData target, string key, int price = 0) =>
                TryApplyNativeTransmog(player, target, key, out _, price);

            var target = Carry("Target", ItemType.Helmet);
            player.Equipped.Add(target);
            target.m_customData["other.mod"] = "untouched";
            var spare = Carry("Target", ItemType.Helmet);
            var other = Carry("OtherHelmet", ItemType.Helmet);
            var cape = Carry("Cape", ItemType.Shoulder);
            player.Equipped.Add(cape);
            var look = Prefab("LootLook", ItemType.Helmet);
            var wrongType = Prefab("OtherCape", ItemType.Shoulder);
            var craftable = Prefab("CraftableHelmet", ItemType.Helmet);
            craftable.m_shared.m_name = look.m_shared.m_name;
            var wrongCoin = Carry("ModCoin", ItemType.Other, 200);
            var coinsA = Carry("Coins", ItemType.Other, 9);
            var coinsB = Carry("Coins", ItemType.Other, 18);
            ObjectDB.instance.m_recipes.Add(new Recipe { m_item = ObjectDB.instance.GetItemPrefab(craftable.Id)!.Drop });
            player.KnownRecipes.Add(craftable.m_shared.m_name);

            Check(!TryApplyNativeTransmog(player, target, look.Id, out string unknown, 12) &&
                unknown == "$inventoryslots_transmog_not_acquired" && NativeTransmogCoins(player) == 27,
                "Knowing a recipe does not grant an unacquired appearance with the same shared name");
            RememberPickup(player, look);
            RememberPickup(player, wrongType);
            Check(!Apply(target, craftable.Id, 12) && !Apply(target, wrongType.Id, 12),
                "A learned but unacquired look and an acquired look for another armor slot cannot be purchased");
            Check(!Apply(target, look.Id, 10), "A stale coin quote cannot commit");
            RenderReady = false;
            Check(!Apply(target, look.Id, 12), "An unavailable rendered channel cannot spend coins");
            RenderReady = true;
            InventoryBusy = true;
            Check(!Apply(target, look.Id, 12), "Inventory recovery blocks payments");
            InventoryBusy = false;
            Check(!Apply(look, wrongType.Id, 12), "A target outside the player's inventory cannot be changed");
            Check(Apply(target, look.Id, 12) && NativeTransmogCoins(player) == 15 &&
                !inventory.ContainsItem(coinsA) && coinsB.m_stack == 15 && wrongCoin.m_stack == 200,
                "A previously acquired recipe-less look costs only actual Coins across stacks after its removal");
            Check(target.m_customData.Count == 1 && target.m_customData["other.mod"] == "untouched",
                "Applying a look leaves the armor item's metadata untouched");
            Check(!Apply(spare, look.Id, 12) && NativeTransmogCoins(player) == 15,
                "A carried copy cannot receive a purchase even if it matches registered gear");
            player.Equipped.Remove(target);
            player.Equipped.Add(spare);
            spare.m_quality = 6;
            Check(GetNativeTransmogLook(player, spare) == look.Id && Apply(spare, look.Id, 12) &&
                NativeTransmogCoins(player) == 15, "The same registered prefab may be re-equipped or reselected for free");
            player.Equipped.Remove(spare); player.Equipped.Add(other);
            Check(Apply(other, NativeLookOriginal) && GetNativeTransmogLook(player, target) == look.Id,
                "An unrelated target's original look does not clear another pair");
            Check(Apply(cape, NativeLookHidden) && GetNativeTransmogLook(player, target) == look.Id,
                "Free hide only changes that equipment slot");
            string oldPair = GetNativeTransmogRegistrationToken(player, target);
            var carriedLook = Carry(look.Id, ItemType.Helmet);
            Check(Apply(other, look.Id, 12) && NativeTransmogCoins(player) == 3 && inventory.ContainsItem(carriedLook),
                "Replacing a slot pair charges coins again and keeps the carried appearance item");
            Check(GetNativeTransmogLook(player, target) == NativeLookOriginal && GetNativeTransmogLook(player, other) == look.Id,
                "Replacing a registration restores the former target's original look");
            player.Equipped.Remove(other); player.Equipped.Add(target);
            Check(!TryApplyNativeTransmog(player, target, NativeLookHidden, out string stale, 0, oldPair) &&
                stale == "$inventoryslots_transmog_registration_changed" && GetNativeTransmogLook(player, other) == look.Id,
                "A stale registration cannot replace the currently applied pair");
            Check(!TryApplyNativeTransmog(player, target, look.Id, out string funds, 12) &&
                funds == "$inventoryslots_transmog_need_coins" && NativeTransmogCoins(player) == 3 &&
                GetNativeTransmogLook(player, other) == look.Id, "Insufficient coins leave currency and appearance intact");
            TestCoinPrice = 0;
            Check(Apply(target, look.Id, 0) && NativeTransmogCoins(player) == 3 && inventory.ContainsItem(carriedLook),
                "A configured zero-coin price applies an acquired look without consuming gear");
            player.KnownRecipes.Clear();
            player.Equipped.Remove(target); player.Equipped.Add(other);
            Check(Apply(other, look.Id, 0) && !Apply(other, craftable.Id, 0),
                "An acquired look stays available after recipe changes; a zero price cannot unlock an unacquired look");
            player.Equipped.Remove(other); player.Equipped.Add(target);
            Check(Apply(target, look.Id, 0), "An acquired look can be registered on the first target again");
            Check(Apply(target, NativeLookOriginal) && GetNativeTransmogLook(player, target) == NativeLookOriginal &&
                GetNativeTransmogLook(player, cape) == NativeLookHidden, "Original is available for free independently of recipe knowledge");
            var reloaded = new Player { m_customData = new Dictionary<string, string>(player.m_customData) };
            Check(GetNativeTransmogLook(reloaded, cape) == NativeLookHidden && GetNativeTransmogLook(new Player(), cape) == NativeLookOriginal,
                "Registrations persist with their character and do not travel with items");
            Console.WriteLine("Native transmog acquisition and coin transaction checks passed.");
        }

        private static bool RenderReady = true;
        private static bool InventoryBusy;
        private static int TestCoinPrice = 12;
        private static NativeTransmogCostMode CurrentTransmogCostMode = NativeTransmogCostMode.Materials;
        private static bool NativeTransmogUsesMaterials => CurrentTransmogCostMode == NativeTransmogCostMode.Materials;
        private static int NativeLookVariant(ItemData target, ItemData look) =>
            target.m_shared.m_itemType == ItemType.Shield
                ? (target.m_variant >= 0 && target.m_variant < look.m_shared.m_variants ? target.m_variant : 0)
                : look.m_variant;
        private static int NativeTransmogMaterialPercent = 10;
        private static readonly Dictionary<string, IReadOnlyDictionary<string, int>> TestMaterials = new();
        private static IReadOnlyDictionary<string, int>? GetNativeMaterialOverride(string key) => TestMaterials.GetValueOrDefault(key);
        internal static readonly Dictionary<string, string> TestAppearanceFamilies = new();
        private static bool HasNativeAppearanceOverrides => TestAppearanceFamilies.Count != 0;
        private static string? GetNativeAppearanceFamilyOverride(string key) => TestAppearanceFamilies.GetValueOrDefault(key);
        internal static bool IsNativeLookEnabled(string key) => _transmogOverrides.TryGetValue(key, out var rule)
            ? rule.LookEnabled : NativeTransmogPricing.DefaultLookEnabled(key);
        private static bool DefaultAppearanceRequiresDiscovery = true;
        internal static bool NativeLookRequiresDiscovery(string key) => _transmogOverrides.TryGetValue(key, out var rule)
            ? rule.RequireDiscovery : NativeTransmogPricing.DefaultRequiresDiscovery(key, DefaultAppearanceRequiresDiscovery);
        private static int NativeTransmogCoins(Player player) => GetNativeTransmogOwned(player, null, "Coins");
        private static bool TryApplyNativeTransmog(Player player, ItemData target, string key, out string message,
            int quotedCoins, string? expectedRegistration = null) => TryApplyNativeTransmog(player, target, key, out message,
                NativeTransmogCost.Coins(quotedCoins), expectedRegistration);
        private static int _uiLocalizationVersion;
        private static readonly HashSet<int> ArmoryMirrorHashes = new();
        private static bool IsArmoryMirroredWeapon(int hash) => ArmoryMirrorHashes.Contains(hash);
        private static void ResetArmoryMirrorLookup() { }
        private static readonly Dictionary<string, int> ResourceTierByToken = new();
        private sealed class CraftingResourceTierPass : IDisposable { public void Dispose() { } }
        private static int GetInventoryItemResourceTier(ItemData item, Recipe? recipe)
        {
            int tier = ResourceTierByToken.GetValueOrDefault(item.Id, int.MinValue);
            if (recipe == null) return tier;
            foreach (var requirement in recipe.m_resources)
            {
                if (requirement?.m_resItem is { } resource && requirement.m_amount > 0 &&
                    ResourceTierByToken.TryGetValue(resource.m_itemData.Id, out int resourceTier))
                    tier = Math.Max(tier, resourceTier);
            }
            return tier;
        }
        private static string GetLocalizedItemName(ItemData item) => item.m_shared.m_name;
        private static bool IsEquippedAppearanceTarget(Player player, ItemData item) => IsNativeTransmogTarget(item) && CanCommitNativeAppearance(item) && player.Equipped.Contains(item);
        private static bool CanCommitNativeAppearance(ItemData target) => RenderReady;
        private static bool ContainsExactItemReference(Inventory bag, ItemData item) => bag.Items.Contains(item);
        private static bool NativeTransmogInventoryBusy(Player player) => InventoryBusy;
        private static bool IsSyncedStateReady() => true;
        private static bool NativeTransmogEnabled => true;
        internal static bool AllowCrossFamilyWeaponLooks { get; set; }
        private static int NativeTransmogPriceForKey(string key) => TestCoinPrice;
        private static string GetItemPrefabName(ItemData item) => item.Id;
        private static void NotifyContainerAreaInventory(Inventory bag, bool a, bool b) => TestPaymentNotify?.Invoke(bag);
        private static void RefreshCommittedNativeAppearance(Player player) { }
        private static class FavoriteMemoryAccess { public static bool IsLoading(Player player) => false; }
        internal static class Log
        {
            internal static string? ExpectedWarning;
            internal static void LogDebug(string message) => Console.WriteLine(message);
            internal static void LogWarning(string message)
            {
                if (ExpectedWarning != null && message.Contains(ExpectedWarning)) return;
                if (!TestExpectSaveFailure || !message.Contains("injected chest save failure")) throw new Exception(message);
            }
            internal static void LogError(string message) => throw new Exception(message);
        }
    }
}

public record struct Vector2i(int x, int y);
public class Inventory
{
    internal List<ItemData> Items = new();
    public Action? m_onChanged;
    public int Reads;
    public List<ItemData> GetAllItems()
    {
        Reads++;
        return Items;
    }
    public bool ContainsItem(ItemData item) => Items.Contains(item);
    public ItemData? GetItemAt(int x, int y) => Items.Find(i => i.m_gridPos == new Vector2i(x, y));
}
public class Player
{
    internal string LastMessage = "";
    public void Message(MessageHud.MessageType type, string text) => LastMessage = text;
    public readonly HashSet<ItemData> Equipped = new();
    private readonly GameObject _visual = new("Visual");
    public GameObject GetVisual() => _visual;
    public static Player m_localPlayer = null!;
    public long Id = 1;
    public bool IsOwned = true;
    public Dictionary<string, string> m_customData = new();
    public readonly HashSet<string> KnownRecipes = new(StringComparer.Ordinal);
    public readonly HashSet<string> KnownMaterials = new(StringComparer.Ordinal);
    public readonly Dictionary<string, int> KnownStations = new(StringComparer.Ordinal);
    public bool IsKnownMaterial(string name) => KnownMaterials.Contains(name);
    public readonly HashSet<string> UniqueKeys = new();
    public bool HaveUniqueKey(string name) => UniqueKeys.Contains(name);
    private bool KnowStationLevel(string name, int level) => KnownStations.GetValueOrDefault(name) >= level;
    public SeasonalItemGroup? CurrentSeason;
    public bool IsRecipeKnown(string name) => KnownRecipes.Contains(name);
    private readonly Inventory _bag = new();
    public Inventory GetInventory() => _bag;
    public bool IsItemEquiped(ItemData item) => Equipped.Contains(item);
    public long GetPlayerID() => Id;
    public bool IsOwner() => IsOwned;
    public bool IsDead() => false;
}
public class Game
{
    public static int m_worldLevel;
    public static Game? instance;
    public GameObject? m_playerPrefab;
    public PlayerProfile? Profile;
    public PlayerProfile? GetPlayerProfile() => Profile;
}
public class PlayerProfile
{
    public long Id;
    public PlayerStats[] m_playerStats = { new PlayerStats() };
    public long GetPlayerID() => Id;
}
public class PlayerStats
{
    public Dictionary<string, float> m_itemPickupStats = new();
    public Dictionary<string, float>[] m_enemyStats = { new() };
    public Dictionary<string, float> m_pickableStats = new();
}
public class ObjectDB
{
    public static readonly ObjectDB instance = new();
    public List<GameObject> m_items = new();
    public List<Recipe> m_recipes = new();
    public GameObject? GetItemPrefab(string key) => m_items.Find(item => item.name == key);
    public bool TryGetItemPrefab(string key, out GameObject? prefab) => (prefab = GetItemPrefab(key)) != null;
}
public class ItemDrop : Component
{
    public string name = "";
    public ItemData m_itemData = new();
    public T? GetComponent<T>() where T : class => this as T;
    public class ItemData
    {
        public int m_worldLevel;
        public enum ItemType { None, Helmet, Chest, Legs, Shoulder, Other, OneHandedWeapon, TwoHandedWeapon, TwoHandedWeaponLeft, Shield, Tool, Torch, Bow, Utility, Trinket, Attach_Atgeir, Trophy, Ammo }
        public enum AnimationState { Unarmed, OneHanded, TwoHandedAxe, Bow, Shield, Knives, DualAxes, TwoHandedClub, Atgeir, Crossbow, Staves, Greatsword, MagicItem, Scythe, Feaster }
        public class SharedData
        {
            public string m_description = "";
            public ItemType m_itemType, m_attachOverride;
            public Skills.SkillType m_skillType;
            public AnimationState m_animationState = AnimationState.OneHanded;
            public float m_timedBlockBonus = 1.5f;
            public Attack m_attack = new(), m_secondaryAttack = new();
            public string m_name = "";
            public int m_maxStackSize = 1, m_variants;
            public object[] m_icons = { new object() };
            public PieceTable? m_buildPieces;
            public int m_maxQuality = 1;
        }
        public string Id = "";
        public GameObject? m_dropPrefab;
        public ItemData Clone() => (ItemData)MemberwiseClone();
        public SharedData m_shared = new();
        public Dictionary<string, string> m_customData = new();
        public Vector2i m_gridPos;
        public bool m_equipped;
        public int m_stack = 1, m_quality = 1, m_variant;
    }
}
public class Attack { public string m_attackOriginJoint = "", m_attackAnimation = ""; }
public static class StableHash { public static int GetStableHashCode(this string value) => StringComparer.Ordinal.GetHashCode(value); }
public class Skills
{
    public enum SkillType { None, Swords, Axes, Clubs, Knives, Spears, Blocking, Unarmed, Bows, Pickaxes, Polearms, Crossbows, ElementalMagic, BloodMagic }
}
public class Recipe
{
    public bool m_enabled = true, m_noCraftOnlyUpgrade, m_requireOnlyOneIngredient;
    public int m_amount = 1;
    public float m_qualityResultAmountMultiplier = 1f;
    public CraftingStation? m_craftingStation, m_repairStation;
    public int m_minStationLevel = 1;
    public CraftingStation? GetRequiredStation(int quality) => m_craftingStation ?? (quality > 1 ? m_repairStation : null);
    public int GetRequiredStationLevel(int quality) => m_minStationLevel + quality - 1;
    public ItemDrop? m_item;
    public Piece.Requirement[] m_resources = Array.Empty<Piece.Requirement>();
}
public class Piece : Component
{
    public string m_name = "";
    public string m_description = "";
    public Sprite? m_icon;
    public CraftingStation? m_craftingStation;
    public bool m_enabled = true;
    public bool m_repairPiece, m_removePiece;
    public Requirement[] m_resources = Array.Empty<Requirement>();
    public class Requirement
    {
        public ItemDrop? m_resItem;
        public int m_amount, m_amountPerLevel, m_extraAmountOnlyOneIngredient;
        public bool m_upgraderResource;
        public int GetAmount(int quality)
        {
            if (quality <= 1) return m_amount;
            float multiplier = quality < 4 ? quality - 1 : 4f + (quality - 4) * 0.5f;
            return (int)Math.Floor(multiplier * m_amountPerLevel + (m_upgraderResource ? m_amount : 0));
        }
    }
}
public class SeasonalItemGroup { public List<Recipe> Recipes = new(); public List<GameObject> Pieces = new(); }
namespace HarmonyLib { public class HarmonyPatch : Attribute { public HarmonyPatch(Type type, string method) { } } }
namespace UnityEngine
{
    public sealed class Renderer { }
    public sealed class Transform(GameObject owner)
    {
        private readonly List<Transform> _children = new();
        internal Renderer? Renderer;
        public GameObject gameObject => owner;
        public string name => owner.name;
        public int childCount => _children.Count;
        public Transform GetChild(int index) => _children[index];
        internal Transform Add(string name, bool rendered = false)
        {
            var child = new GameObject(name).transform;
            if (rendered) child.Renderer = new Renderer();
            _children.Add(child);
            return child;
        }
        public T? GetComponentInChildren<T>(bool includeInactive) where T : class
        {
            if (Renderer is T component) return component;
            foreach (var child in _children)
                if (child.GetComponentInChildren<T>(includeInactive) is T found) return found;
            return null;
        }
    }
    public class GameObject
    {
        public GameObject(string prefabName, ItemDrop? drop = null)
        {
            name = prefabName;
            Drop = drop!;
            if (drop != null) { drop.name = name; drop.gameObject = this; }
            transform = new Transform(this);
        }
        public string name;
        public bool activeInHierarchy = true;
        public ItemDrop Drop;
        public Transform transform;
        public readonly List<Component> Components = new();
        public T? GetComponent<T>() where T : class => Drop as T ?? Components.OfType<T>().FirstOrDefault();
        public void GetComponentsInChildren<T>(bool includeInactive, List<T> results) where T : Component
        {
            results.Clear();
            Collect(this);
            void Collect(GameObject node)
            {
                results.AddRange(node.Components.OfType<T>());
                for (int i = 0; i < node.transform.childCount; i++)
                    Collect(node.transform.GetChild(i).gameObject);
            }
        }
    }
    public static class Time { public static int frameCount; public static float realtimeSinceStartup; }
}
public static class Utils
{
    public static string GetSaveDataPath(FileHelpers.FileSource source) => CodexSourceCacheTests.CurrentTestDirectory;
    public static Transform? FindChild(Transform parent, string name)
    {
        for (int i = 0; i < parent.childCount; i++)
        {
            Transform child = parent.GetChild(i);
            if (child.name == name) return child;
            if (FindChild(child, name) is Transform nested) return nested;
        }
        return null;
    }
}
