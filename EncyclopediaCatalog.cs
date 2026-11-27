using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using BepInEx.Bootstrap;
using HarmonyLib;
using UnityEngine;
using ItemData = ItemDrop.ItemData;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    internal enum EncyclopediaMethod { Craft, Upgrade, Cook, Smelt, Ferment, Build, Trade, Drop, Harvest, Mine, Fell, Destroy, Loot, Grow, Fishing, Incinerate, Spawn }
    internal enum EncyclopediaKind { Item, Piece, Creature, World }

    internal sealed partial class EncyclopediaItem
    {
        internal readonly string Id;
        internal readonly GameObject Prefab;
        internal readonly EncyclopediaKind Kind;
        internal readonly string NameToken, Description;
        internal readonly Sprite? NativeIcon;
        internal Sprite? SharedPieceIcon;
        internal bool IsSharedPieceIcon(Sprite? icon) => icon != null && icon == SharedPieceIcon;
        internal Trader? Merchant;
        internal readonly ItemData? Data;
        internal readonly string DiscoveryKey;
        // Null for world encounters. An empty station key still permits a learned piece name.
        internal readonly string? PieceStationKey;
        internal readonly List<EncyclopediaRelation> Sources = new(), Uses = new();
        internal readonly List<Recipe> Recipes = new();

        internal EncyclopediaItem(GameObject prefab, EncyclopediaKind kind, string name, string description = "",
            Sprite? icon = null, string discoveryKey = "", string? pieceStationKey = null)
        {
            Id = prefab.name;
            Prefab = prefab;
            Kind = kind;
            NameToken = string.IsNullOrWhiteSpace(name) ? Id : name;
            Description = description ?? "";
            NativeIcon = icon;
            DiscoveryKey = discoveryKey;
            PieceStationKey = pieceStationKey ?? (kind == EncyclopediaKind.Piece ? "" : null);
        }

        internal EncyclopediaItem(GameObject prefab, ItemData data)
            : this(prefab, EncyclopediaKind.Item, data.m_shared.m_name, data.m_shared.m_description)
        {
            // ObjectDB templates do not necessarily run ItemDrop.Awake.
            Data = data.Clone();
            Data.m_dropPrefab = prefab;
        }
    }

    internal sealed class EncyclopediaYield
    {
        internal readonly EncyclopediaItem Item;
        internal readonly int Min, Max;
        internal float Chance = 1f, Weight, TotalWeight;
        internal int RollMin = 1, RollMax = 1;
        internal bool UniqueRolls, LevelMultiplier, LevelChance, PerPlayer;
        internal int? AmountLimit;

        internal EncyclopediaYield(EncyclopediaItem item, int min, int max)
        {
            Item = item;
            Min = min;
            Max = max;
        }
    }

    internal sealed class EncyclopediaRelation
    {
        internal readonly EncyclopediaMethod Method;
        internal readonly IReadOnlyList<EncyclopediaYield> Outputs;
        internal readonly EncyclopediaItem? StationItem, BuildTool;
        internal EncyclopediaItem? ProcessItem => Method == EncyclopediaMethod.Build ? BuildTool : StationItem;
        internal readonly string? UseKey;
        internal readonly Trader.TradeItem? Offer;
        internal readonly EncyclopediaDropRule DropRule;
        internal readonly EncyclopediaSeedDrop? SeedDrop;
        internal readonly bool? PlayerBuilt;
        internal readonly int RemainingItemCost;
        internal EncyclopediaItem Output => Outputs[0].Item;
        internal int OutputAmount => Outputs[0].Min;
        internal int MaxOutputAmount => Outputs[0].Max;
        internal readonly IReadOnlyList<(EncyclopediaItem Item, int Amount)> Inputs;
        internal readonly string Station, PieceName;
        internal readonly int Quality, Level;
        internal readonly Recipe? Recipe;
        internal bool RequireOnlyOneIngredient => Recipe != null && Recipe.m_requireOnlyOneIngredient;
        internal bool IsHandRecipe => Method is EncyclopediaMethod.Craft or EncyclopediaMethod.Upgrade &&
            StationItem == null && Station.Length == 0 && Level == 0;

        internal EncyclopediaRelation(EncyclopediaMethod method, IReadOnlyList<EncyclopediaYield> outputs,
            IReadOnlyList<(EncyclopediaItem Item, int Amount)> inputs, EncyclopediaItem? stationItem = null,
            string station = "", string pieceName = "", int quality = 1, int level = 0, Recipe? recipe = null,
            EncyclopediaItem? buildTool = null, Trader.TradeItem? offer = null, EncyclopediaDropRule dropRule = default, bool? playerBuilt = null,
            int remainingItemCost = 0, EncyclopediaSeedDrop? seedDrop = null)
        {
            Method = method;
            Outputs = outputs;
            StationItem = stationItem;
            BuildTool = buildTool;
            Offer = offer;
            DropRule = dropRule;
            SeedDrop = seedDrop;
            PlayerBuilt = playerBuilt;
            RemainingItemCost = remainingItemCost;
            Inputs = inputs;
            Station = station ?? "";
            PieceName = pieceName;
            Quality = quality;
            Level = level;
            UseKey = method == EncyclopediaMethod.Build && buildTool != null ? "tool/" + buildTool.Id :
                stationItem != null ? "facility/" + stationItem.Id :
                Station.Length != 0 ? "station/" + Station : IsHandRecipe ? "method/Craft" : null;
            Recipe = recipe;
        }
    }

    // Each page or export owns its catalog.
    internal sealed partial class EncyclopediaCatalog
    {
        private static int _registrations;
        private static int _recipeRevision;
        private static ConditionalWeakTable<GameObject, object>? _excludedPrefabs;
        private static HashSet<string> _blacklist = new(StringComparer.Ordinal);
        private static bool _blacklistEnabled = true;
        private static int _blacklistRevision;
        private readonly bool _applyUserBlacklist;
        internal static int RegistrationVersion => _registrations;
        private (ObjectDB? Db, ZNetScene? Scene, SeasonalItemGroup? Season, ItemDrop? Currency, int Generation,
            int RecipeRevision, int BlacklistRevision, int Items, int Recipes, int Prefabs, int NonNetPrefabs) _stamp;
        private Dictionary<string, EncyclopediaItem> _items = new(StringComparer.Ordinal);
        private BrowserPrefabOwners? _prefabOwners;
        private readonly List<(ItemDrop Drop, PieceTable? Table)> _toolAssignments = new();
        private readonly Dictionary<PieceTable, (GameObject Prefab, Piece? Piece, bool Placeable)[]> _buildMenus = new();
        private float _nextMenuCheck;
        private (object? Objects, object? Characters, object? Seeds) _dropRevision;
        internal IReadOnlyDictionary<string, EncyclopediaItem> Items => _items;

        internal EncyclopediaCatalog() : this(true) { }
        private EncyclopediaCatalog(bool applyUserBlacklist) => _applyUserBlacklist = applyUserBlacklist;
        internal static EncyclopediaCatalog CreateForExport() => new(applyUserBlacklist: false);

        internal static void InvalidateRegistrations() => ++_registrations;

        internal static Action? SubscribeToDataForgeRecipes()
        {
            if (!Chainloader.PluginInfos.TryGetValue("sighsorry.DataForge", out var plugin) || plugin.Instance == null) return null;
            try
            {
                var api = plugin.Instance.GetType().Assembly.GetType("DataForge.DataForgeApi");
                var changed = api?.GetEvent("Changed", BindingFlags.Public | BindingFlags.Static);
                if (changed?.EventHandlerType is not { } handlerType || changed.GetAddMethod() == null || changed.GetRemoveMethod() == null ||
                    !handlerType.IsGenericType || handlerType.GetGenericTypeDefinition() != typeof(Action<>)) return null;
                var domain = handlerType.GetGenericArguments()[0].GetProperty("Domain", BindingFlags.Public | BindingFlags.Instance);
                if (domain?.GetGetMethod() == null || !domain.PropertyType.IsEnum || !Enum.IsDefined(domain.PropertyType, "Recipes")) return null;
                var recipes = Enum.Parse(domain.PropertyType, "Recipes");
                Action<object> notify = change =>
                {
                    if (recipes.Equals(domain.GetValue(change))) ++_recipeRevision;
                };
                var handler = Delegate.CreateDelegate(handlerType, notify.Target, notify.Method);
                changed.AddEventHandler(null, handler);
                return () => changed.RemoveEventHandler(null, handler);
            }
            catch (Exception ex)
            {
                Log.LogWarning($"Could not subscribe the Codex to DataForge recipe changes: {ex.Message}");
                return null;
            }
        }

        internal static void SetBlacklist(HashSet<string> ids)
        {
            if (_blacklist.SetEquals(ids)) return;
            _blacklist = ids;
            if (_blacklistEnabled) ++_blacklistRevision;
        }

        internal static void SetBlacklistEnabled(bool enabled)
        {
            if (_blacklistEnabled == enabled) return;
            _blacklistEnabled = enabled;
            ++_blacklistRevision;
        }

        internal static void ExcludePrefab(GameObject prefab)
        {
            if (prefab == null) return;
            _excludedPrefabs ??= new();
            if (_excludedPrefabs.TryGetValue(prefab, out _)) return;
            _excludedPrefabs.Add(prefab, new object());
            InvalidateRegistrations();
        }

        internal bool Refresh()
        {
            ObjectDB? db = ObjectDB.instance;
            ZNetScene? scene = ZNetScene.instance;
            SeasonalItemGroup? season = Player.m_localPlayer?.CurrentSeason;
            var currency = StoreGui.instance != null ? StoreGui.instance.m_coinPrefab : null;
            var stamp = (Db: db, Scene: scene, Season: season, Currency: currency, Generation: _registrations,
                RecipeRevision: _recipeRevision,
                BlacklistRevision: _applyUserBlacklist ? _blacklistRevision : 0,
                Items: db?.m_items?.Count ?? 0, Recipes: db?.m_recipes?.Count ?? 0,
                Prefabs: scene?.m_prefabs?.Count ?? 0, NonNetPrefabs: scene?.m_nonNetViewPrefabs?.Count ?? 0);
            bool sameRegistry = _stamp.Equals(stamp);
            if (sameRegistry && Time.realtimeSinceStartup < _nextMenuCheck) return false;
            var dropRevision = (Objects: BrowserDrops.Objects.Revision(), Characters: BrowserDrops.Characters.Revision(),
                Seeds: BrowserDrops.Seeds.Revision());
            if (sameRegistry && _dropRevision.Equals(dropRevision))
            {
                _nextMenuCheck = Time.realtimeSinceStartup + 1f;
                if (!BuildMenusChanged(season)) return false;
            }

            var items = new Dictionary<string, EncyclopediaItem>(StringComparer.Ordinal);
            // A recipe, drop-table or build-menu edit can rebuild the catalog without changing prefab ownership.
            bool reuseSources = _prefabOwners != null && ReferenceEquals(_stamp.Db, db) && ReferenceEquals(_stamp.Scene, scene) &&
                _stamp.Generation == stamp.Generation && _stamp.Items == stamp.Items &&
                _stamp.Prefabs == stamp.Prefabs && _stamp.NonNetPrefabs == stamp.NonNetPrefabs;
            var owners = reuseSources ? _prefabOwners! : new BrowserPrefabOwners();
            _stamp = default;
            _toolAssignments.Clear();
            _buildMenus.Clear();
            if (db != null && db.m_items != null)
            {
                var prefabs = new HashSet<GameObject>();
                var hiddenIds = _applyUserBlacklist && _blacklistEnabled ? _blacklist : null;
                bool AddPrefab(GameObject prefab) => prefab != null &&
                    (hiddenIds == null || !hiddenIds.Contains(prefab.name)) &&
                    (_excludedPrefabs == null || !_excludedPrefabs.TryGetValue(prefab, out _)) && prefabs.Add(prefab);
                var buildTools = new Dictionary<GameObject, List<EncyclopediaItem>>();
                foreach (var prefab in db.m_items)
                {
                    if (!AddPrefab(prefab)) continue;
                    var data = prefab.GetComponent<ItemDrop>()?.m_itemData;
                    IndexItem(items, prefab, data);
                }
                if (scene != null)
                {
                    // GetPrefabNames includes mod registrations made directly in the network registry.
                    foreach (string name in scene.GetPrefabNames()) AddPrefab(scene.GetPrefab(name));
                    if (scene.m_prefabs != null)
                        foreach (var prefab in scene.m_prefabs) AddPrefab(prefab);
                    if (scene.m_nonNetViewPrefabs != null)
                        foreach (var prefab in scene.m_nonNetViewPrefabs) AddPrefab(prefab);
                }
                foreach (var prefab in prefabs)
                {
                    if (prefab == null || prefab.GetComponent<ItemDrop>() is not { } drop) continue;
                    IndexBuildTool(items, drop, buildTools, season);
                }
                foreach (var table in _buildMenus.Keys)
                    if (table.m_pieces != null)
                        foreach (var prefab in table.m_pieces) AddPrefab(prefab);
                foreach (var prefab in prefabs)
                    if (prefab != null && !items.ContainsKey(prefab.name))
                        IndexItem(items, prefab, prefab.GetComponent<ItemDrop>()?.m_itemData, buildTools.ContainsKey(prefab));
                var dropTables = BrowserDrops.ReadObjects(dropRevision.Objects);
                var characterTables = BrowserDrops.ReadCharacters(dropRevision.Characters);
                var stations = IndexWorldAndStations(items, prefabs, buildTools, dropTables);
                var coins = currency != null ? Lookup(items, currency) :
                    items.TryGetValue("Coins", out var standardCoins) ? standardCoins : null;
                var firstPieceByIcon = new Dictionary<Sprite, EncyclopediaItem>();
                foreach (var entry in items.Values)
                {
                    entry.PrefabOwners = owners;
                    if (reuseSources && _items.TryGetValue(entry.Id, out var prior) && ReferenceEquals(prior.Prefab, entry.Prefab))
                    {
                        entry.CheckedModOwner = prior.CheckedModOwner;
                        entry.SourceName = prior.SourceName;
                        entry.SourceOwner = prior.SourceOwner;
                    }
                    IndexSharedPieceIcon(entry, firstPieceByIcon);
                    buildTools.TryGetValue(entry.Prefab, out var tools);
                    dropTables.TryGetValue(entry.Id, out var customDrops);
                    characterTables.TryGetValue(entry.Id, out var customCharacter);
                    IndexWorldRelations(items, entry, tools, stations, coins, customDrops, customCharacter);
                }
                IndexHarvestSeeds(items, dropRevision.Seeds);
                if (db.m_recipes != null)
                    foreach (var recipe in db.m_recipes)
                        if (recipe != null && (recipe.m_enabled || (season != null && season.Recipes.Contains(recipe))))
                            IndexRecipe(items, recipe, stations);
            }
            _items = items;
            _prefabOwners = owners;
            _stamp = stamp;
            _dropRevision = dropRevision;
            _nextMenuCheck = Time.realtimeSinceStartup + 1f;
            return true;
        }

        private void IndexBuildTool(Dictionary<string, EncyclopediaItem> items, ItemDrop drop,
            Dictionary<GameObject, List<EncyclopediaItem>> buildTools, SeasonalItemGroup? season)
        {
            var table = drop.m_itemData?.m_shared?.m_buildPieces;
            _toolAssignments.Add((drop, table));
            if (table == null) return;
            IndexItem(items, drop.gameObject, drop.m_itemData);
            items.TryGetValue(drop.gameObject.name, out var tool);
            if (!_buildMenus.TryGetValue(table, out var menu))
            {
                var pieces = table.m_pieces;
                menu = new (GameObject, Piece?, bool)[pieces?.Count ?? 0];
                for (int i = 0; i < menu.Length; ++i)
                {
                    var placed = pieces![i];
                    var piece = placed != null ? placed.GetComponent<Piece>() : null;
                    menu[i] = (placed!, piece, OrdinaryPlacement(placed, piece, season));
                }
                _buildMenus.Add(table, menu);
            }
            foreach (var placement in menu)
            {
                if (!placement.Placeable) continue;
                if (!buildTools.TryGetValue(placement.Prefab, out var tools))
                    buildTools.Add(placement.Prefab, tools = new());
                if (tool != null && !tools.Contains(tool)) tools.Add(tool);
            }
        }

        private static bool OrdinaryPlacement(GameObject? prefab, Piece? piece, SeasonalItemGroup? season) =>
            piece != null && !piece.m_repairPiece && !piece.m_removePiece &&
            (piece.m_enabled || (prefab != null && season != null && season.Pieces.Contains(prefab)));

        // Build tools can edit their tables in place, without an ObjectDB registration event.
        private bool BuildMenusChanged(SeasonalItemGroup? season)
        {
            foreach (var (drop, table) in _toolAssignments)
                if (drop == null || drop.m_itemData?.m_shared?.m_buildPieces != table) return true;
            foreach (var pair in _buildMenus)
            {
                if (pair.Key == null) return true;
                var current = pair.Key.m_pieces;
                var menu = pair.Value;
                if ((current?.Count ?? 0) != menu.Length) return true;
                for (int i = 0; i < menu.Length; ++i)
                {
                    var entry = menu[i];
                    if (current![i] != entry.Prefab || entry.Placeable != OrdinaryPlacement(entry.Prefab, entry.Piece, season) ||
                        (entry.Piece == null && entry.Prefab != null && entry.Prefab.GetComponent<Piece>() != null))
                        return true;
                }
            }
            return false;
        }

        private static void IndexSharedPieceIcon(EncyclopediaItem entry, Dictionary<Sprite, EncyclopediaItem> firstPieceByIcon)
        {
            // Loot containers with a Piece can be listed under World rather than Pieces.
            if (entry.Kind is not (EncyclopediaKind.Piece or EncyclopediaKind.World)) return;
            var icon = entry.Prefab.GetComponent<Piece>()?.m_icon;
            if (icon == null) return;
            if (firstPieceByIcon.TryGetValue(icon, out var first))
            {
                first.SharedPieceIcon = icon;
                entry.SharedPieceIcon = icon;
            }
            else firstPieceByIcon.Add(icon, entry);
        }

        private static void IndexItem(Dictionary<string, EncyclopediaItem> items, GameObject prefab, ItemData? data, bool buildable = false)
        {
            if (data?.m_shared == null || (!buildable && data.m_shared.m_buildPieces == null && !HasNativeAppearanceIcon(data)) ||
                string.IsNullOrWhiteSpace(data.m_shared.m_name) || items.ContainsKey(prefab.name))
                return;
            items.Add(prefab.name, new EncyclopediaItem(prefab, data));
        }

        private static EncyclopediaItem? Lookup(Dictionary<string, EncyclopediaItem> items, ItemDrop? drop)
        {
            return drop != null && items.TryGetValue(drop.gameObject.name, out var item) ? item : null;
        }

        private static void Record(EncyclopediaRelation relation)
        {
            foreach (var output in relation.Outputs) AddOnce(output.Item.Sources, relation);
            foreach (var input in relation.Inputs)
                AddOnce(input.Item.Uses, relation);
            if (relation.StationItem != null) AddOnce(relation.StationItem.Uses, relation);
            if (relation.BuildTool != null) AddOnce(relation.BuildTool.Uses, relation);
        }

        private static void AddOnce(List<EncyclopediaRelation> relations, EncyclopediaRelation relation)
        {
            if (relations.Count == 0 || !ReferenceEquals(relations[relations.Count - 1], relation)) relations.Add(relation);
        }

        private static void IndexRecipe(Dictionary<string, EncyclopediaItem> items, Recipe recipe,
            Dictionary<CraftingStation, EncyclopediaItem> stations)
        {
            var output = Lookup(items, recipe.m_item);
            if (output == null || output.Recipes.Contains(recipe)) return;
            output.Recipes.Add(recipe);
            var requirements = recipe.m_resources ?? Array.Empty<Piece.Requirement>();
            int maxQuality = Math.Max(1, output.Data!.m_shared.m_maxQuality);
            for (int quality = recipe.m_noCraftOnlyUpgrade ? 2 : 1; quality <= maxQuality; ++quality)
            {
                var station = recipe.GetRequiredStation(quality);
                var stationItem = station != null && stations.TryGetValue(station, out var host) ? host : null;
                var method = quality == 1 ? EncyclopediaMethod.Craft : EncyclopediaMethod.Upgrade;
                string stationName = station != null ? station.m_name ?? "" : "";
                int level = station != null ? recipe.GetRequiredStationLevel(quality) : 0;
                var inputs = new List<(EncyclopediaItem Item, int Amount)>();
                bool complete = true;
                foreach (var requirement in requirements)
                {
                    if (requirement == null || requirement.m_upgraderResource || requirement.m_resItem == null) continue;
                    int amount = requirement.GetAmount(quality);
                    if (amount <= 0) continue;
                    var input = Lookup(items, requirement.m_resItem);
                    if (input == null)
                    {
                        complete = false;
                        continue;
                    }
                    if (!recipe.m_requireOnlyOneIngredient)
                    {
                        inputs.Add((input, amount));
                        continue;
                    }
                    // Each permitted ingredient is an independent route with its own yield.
                    // Recipe.GetAmount would read the player's inventory and possibly dereference a missing stack.
                    int baseYield = quality == 1 ? recipe.m_amount + requirement.m_extraAmountOnlyOneIngredient : 1;
                    int bonus = quality == 1 ? Mathf.CeilToInt((Math.Max(1, input.Data!.m_shared.m_maxQuality) - 1) *
                        (float)recipe.m_amount * recipe.m_qualityResultAmountMultiplier) : 0;
                    var yield = new EncyclopediaYield(output, Math.Min(baseYield, baseYield + bonus), Math.Max(baseYield, baseYield + bonus));
                    Record(new EncyclopediaRelation(method, new[] { yield }, new[] { (input, amount) }, stationItem, stationName,
                        quality: quality, level: level, recipe: recipe));
                }
                if (complete && !recipe.m_requireOnlyOneIngredient)
                {
                    int count = quality == 1 ? recipe.m_amount : 1;
                    Record(new EncyclopediaRelation(method, new[] { new EncyclopediaYield(output, count, count) }, inputs,
                        stationItem, stationName, quality: quality, level: level, recipe: recipe));
                }
            }
        }

        private static Dictionary<CraftingStation, EncyclopediaItem> IndexWorldAndStations(Dictionary<string, EncyclopediaItem> items,
            HashSet<GameObject> prefabs, Dictionary<GameObject, List<EncyclopediaItem>> buildTools,
            Dictionary<string, ObjectDropTables> dropTables)
        {
            var stations = new Dictionary<CraftingStation, EncyclopediaItem>();
            var crafting = new List<CraftingStation>();
            var cooking = new List<CookingStation>();
            var smelting = new List<Smelter>();
            var fermenting = new List<Fermenter>();
            var incinerators = new List<Incinerator>();
            var spawners = new List<SpawnArea>();
            var spawnAreas = new List<(EncyclopediaItem Source, SpawnArea Area)>();
            var indexed = new HashSet<Component>();
            foreach (var prefab in prefabs)
            {
                if (prefab == null) continue;
                prefab.GetComponentsInChildren(true, crafting);
                prefab.GetComponentsInChildren(true, cooking);
                prefab.GetComponentsInChildren(true, smelting);
                prefab.GetComponentsInChildren(true, fermenting);
                prefab.GetComponentsInChildren(true, incinerators);
                prefab.GetComponentsInChildren(true, spawners);
                bool facility = crafting.Count + cooking.Count + smelting.Count + fermenting.Count + incinerators.Count != 0;
                if (!items.ContainsKey(prefab.name))
                    IndexWorldPrefab(items, prefab, buildTools.ContainsKey(prefab), facility, dropTables.ContainsKey(prefab.name), spawners.Count != 0);
                if (spawners.Count > 0 && Find(items, prefab) is { } source)
                    foreach (var area in spawners)
                        if (area != null && indexed.Add(area)) spawnAreas.Add((source, area));
                if (!facility) continue;
                string piece = prefab.GetComponent<Piece>()?.m_name ?? "";
                var stationItem = Find(items, prefab);
                if (stationItem == null)
                {
                    string name = crafting.Count > 0 ? crafting[0].m_name : cooking.Count > 0 ? cooking[0].m_name
                        : smelting.Count > 0 ? smelting[0].m_name : fermenting.Count > 0 ? fermenting[0].m_name : prefab.name;
                    stationItem = new EncyclopediaItem(prefab, EncyclopediaKind.World, name,
                        pieceStationKey: crafting.Count > 0 ? crafting[0].m_name : "");
                    items.Add(stationItem.Id, stationItem);
                }
                foreach (var station in crafting)
                    if (station != null) stations[station] = stationItem;
                foreach (var station in cooking)
                    if (station != null && indexed.Add(station) && station.m_conversion != null)
                        foreach (var conversion in station.m_conversion)
                            if (conversion != null) IndexConversion(items, EncyclopediaMethod.Cook, stationItem, station.m_name, piece,
                                conversion.m_from, conversion.m_to, 1);
                foreach (var station in smelting)
                    if (station != null && indexed.Add(station) && station.m_conversion != null)
                        foreach (var conversion in station.m_conversion)
                            if (conversion != null) IndexConversion(items, EncyclopediaMethod.Smelt, stationItem, station.m_name, piece,
                                conversion.m_from, conversion.m_to, 1, station.m_fuelItem, station.m_maxFuel > 0 ? station.m_fuelPerProduct : 0);
                foreach (var station in fermenting)
                    if (station != null && indexed.Add(station) && station.m_conversion != null)
                        foreach (var conversion in station.m_conversion)
                            if (conversion != null) IndexConversion(items, EncyclopediaMethod.Ferment, stationItem, station.m_name, piece,
                                conversion.m_from, conversion.m_to, conversion.m_producedItems);
                foreach (var station in incinerators)
                    if (station != null && indexed.Add(station)) IndexIncinerator(items, stationItem, station);
            }
            // Creature targets may be registered later than the generator in this pass.
            foreach (var (source, area) in spawnAreas)
                IndexWeightedPrefabs(items, source, EncyclopediaMethod.Spawn, area.m_prefabs, row => row.m_prefab, row => row.m_weight);
            return stations;
        }

        private static void IndexConversion(Dictionary<string, EncyclopediaItem> items, EncyclopediaMethod method,
            EncyclopediaItem? stationItem, string station, string piece, ItemDrop? from, ItemDrop? to, int amount, ItemDrop? fuel = null, int fuelAmount = 0)
        {
            var input = Lookup(items, from);
            var output = Lookup(items, to);
            if (input == null || output == null || amount <= 0) return;
            var inputs = new List<(EncyclopediaItem, int)> { (input, 1) };
            if (fuelAmount > 0)
            {
                var fuelItem = Lookup(items, fuel);
                if (fuelItem == null) return;
                inputs.Add((fuelItem, fuelAmount));
            }
            Record(new EncyclopediaRelation(method, new[] { new EncyclopediaYield(output, amount, amount) }, inputs,
                stationItem, string.IsNullOrEmpty(station) ? piece : station, piece));
        }

        internal static bool CanShowItem(Player player, EncyclopediaItem item, bool knownOnly)
        {
            if (player == null) return false;
            if (item.Kind != EncyclopediaKind.Item) return !knownOnly || KnowsWorldPrefab(player, item);
            string name = item.NameToken;
            if (player.IsKnownMaterial(name) || player.IsRecipeKnown(name)) return true;
            if (knownOnly) return false;
            if (item.Recipes.Count == 0 || !HasPlugin(VeiledRecipesGuid)) return true;
            foreach (var recipe in item.Recipes)
                if (!IsMasked(player, recipe)) return true;
            return false;
        }

        internal static bool HasVisibleRoute(Player player, EncyclopediaItem item, bool knownOnly)
        {
            foreach (var route in item.Sources)
                if (CanShowRelation(player, route, knownOnly)) return true;
            foreach (var route in item.Uses)
                if (CanShowRelation(player, route, knownOnly)) return true;
            return false;
        }

        internal static bool CanShowRelation(Player player, EncyclopediaRelation relation, bool knownOnly)
        {
            bool visibleOutput = false;
            foreach (var output in relation.Outputs)
                if (CanShowItem(player, output.Item, knownOnly)) { visibleOutput = true; break; }
            if (!visibleOutput) return false;
            if (knownOnly && relation.Offer != null && !OfferAvailable(player, relation.Offer)) return false;
            if (relation.BuildTool != null && !CanShowItem(player, relation.BuildTool, knownOnly)) return false;
            if (relation.StationItem != null && !CanShowItem(player, relation.StationItem, knownOnly)) return false;
            if (relation.Recipe != null)
            {
                if (IsMasked(player, relation.Recipe)) return false;
                string name = relation.Output.NameToken;
                if (knownOnly && !player.IsRecipeKnown(name) &&
                    !(relation.Recipe.m_noCraftOnlyUpgrade && player.IsKnownMaterial(name))) return false;
            }
            if (knownOnly && relation.Station.Length > 0)
            {
                if ((relation.Recipe != null || relation.Method == EncyclopediaMethod.Build) &&
                    !StationKnowledge.KnowsLevel(player, relation.Station, relation.Level)) return false;
            }
            if (knownOnly && relation.PieceName.Length > 0 && !player.IsRecipeKnown(relation.PieceName)) return false;
            foreach (var input in relation.Inputs)
                if (!CanShowItem(player, input.Item, knownOnly)) return false;
            return true;
        }

        private static bool IsMasked(Player player, Recipe recipe) =>
            HasPlugin(VeiledRecipesGuid) && (!TryGetVeiledRecipesApi(out var api) || api == null
                ? recipe.m_item == null || !player.IsRecipeKnown(recipe.m_item.m_itemData.m_shared.m_name)
                : api.ShouldMaskCatalogRecipe(player, recipe));

        private static class StationKnowledge
        {
            internal static readonly Func<Player, string, int, bool> KnowsLevel =
                AccessTools.MethodDelegate<Func<Player, string, int, bool>>(AccessTools.Method(typeof(Player), "KnowStationLevel",
                    new[] { typeof(string), typeof(int) }));
        }
    }
}

[HarmonyPatch(typeof(ObjectDB), "UpdateRegisters")]
internal static class EncyclopediaItemRegistrationPatch
{
    private static void Postfix() => InventorySlotsPlugin.EncyclopediaCatalog.InvalidateRegistrations();
}
