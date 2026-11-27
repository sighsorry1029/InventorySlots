using System;
using System.Collections.Generic;
using UnityEngine;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    internal sealed partial class EncyclopediaCatalog
    {
        private static EncyclopediaItem? Find(Dictionary<string, EncyclopediaItem> items, GameObject? prefab) =>
            prefab != null && items.TryGetValue(prefab.name, out var entry) ? entry : null;

        private static void IndexWorldPrefab(Dictionary<string, EncyclopediaItem> items, GameObject prefab, bool buildable, bool facility, bool configuredDrops, bool spawner)
        {
            if (prefab.GetComponent<Player>() != null) return;
            var fish = prefab.GetComponent<Fish>();
            if (prefab.GetComponent<ItemDrop>() != null && fish == null) return;
            var piece = prefab.GetComponent<Piece>();
            var character = prefab.GetComponent<Character>();
            var merchant = prefab.GetComponent<Trader>();
            var pickable = prefab.GetComponent<Pickable>();
            var container = prefab.GetComponent<Container>();
            bool hasLoot = container != null && container.m_defaultItems?.m_drops is { Count: > 0 };
            EncyclopediaItem entry;
            if (merchant != null)
                entry = new EncyclopediaItem(prefab, EncyclopediaKind.Creature,
                    string.IsNullOrWhiteSpace(merchant.m_name) ? character?.m_name ?? prefab.name : merchant.m_name)
                    { Merchant = merchant };
            else if (character != null)
                entry = new EncyclopediaItem(prefab, EncyclopediaKind.Creature, character.m_name, discoveryKey: character.m_name);
            else if (piece != null && !piece.m_repairPiece && !piece.m_removePiece &&
                (buildable || piece.m_enabled && !hasLoot))
                entry = new EncyclopediaItem(prefab, buildable ? EncyclopediaKind.Piece : EncyclopediaKind.World,
                    piece.m_name, piece.m_description, piece.m_icon,
                    pieceStationKey: prefab.GetComponent<CraftingStation>()?.m_name ?? "");
            else
            {
                var loose = prefab.GetComponent<PickableItem>();
                var vein = prefab.GetComponent<MineRock>();
                var rock = prefab.GetComponent<MineRock5>();
                var plant = prefab.GetComponent<Plant>();
                // A facility with no other world data gets its station name and discovery key from the station index.
                bool worldPiece = !facility && piece != null && !piece.m_repairPiece && !piece.m_removePiece;
                if (!worldPiece && !hasLoot && !configuredDrops && !spawner && fish == null && plant == null && pickable == null && loose == null && vein == null && rock == null &&
                    prefab.GetComponent<TreeBase>() == null && prefab.GetComponent<TreeLog>() == null &&
                    prefab.GetComponent<DropOnDestroyed>() == null &&
                    prefab.GetComponent<Destructible>()?.m_spawnWhenDestroyed == null) return;
                string? name = prefab.GetComponent<HoverText>()?.m_text;
                if (string.IsNullOrEmpty(name)) name = vein?.m_name ?? rock?.m_name ?? fish?.m_name ?? container?.m_name ?? plant?.m_name ?? pickable?.m_overrideName;
                if (string.IsNullOrEmpty(name)) name = pickable?.m_itemPrefab?.GetComponent<ItemDrop>()?.m_itemData?.m_shared?.m_name
                    ?? loose?.m_itemPrefab?.m_itemData?.m_shared?.m_name;
                if (string.IsNullOrEmpty(name)) name = piece?.m_name;
                entry = new EncyclopediaItem(prefab, EncyclopediaKind.World, name ?? prefab.name,
                    piece?.m_description ?? "", piece?.m_icon,
                    discoveryKey: fish?.m_name ?? pickable?.m_itemPrefab?.name ?? "");
            }
            items.Add(entry.Id, entry);
        }

        private static void IndexWorldRelations(Dictionary<string, EncyclopediaItem> items, EncyclopediaItem entry,
            List<EncyclopediaItem>? tools, Dictionary<CraftingStation, EncyclopediaItem> stations, EncyclopediaItem? coins,
            ObjectDropTables? custom, CharacterDropVariants? customCharacter)
        {
            var prefab = entry.Prefab;
            if (tools != null && prefab.GetComponent<Piece>() is { } piece)
                IndexBuild(items, entry, piece, stations, tools);
            // A fish can also be its inventory item. Only reeling it in awards the bonus table.
            if (prefab.GetComponent<Fish>() is { } fish && !Project("fish.extraDrops", EncyclopediaMethod.Fishing, inventoryStacks: true))
            {
                var outputs = new List<EncyclopediaYield>();
                AddDropTable(items, outputs, fish.m_extraDrops, inventoryStacks: true);
                RecordWorldRoute(entry, EncyclopediaMethod.Fishing, outputs);
            }
            if (entry.Kind == EncyclopediaKind.Item) return;
            if (prefab.GetComponent<Growup>() is { } young)
            {
                if (young.m_altGrownPrefabs is { Count: > 0 } alternatives)
                    IndexWeightedPrefabs(items, entry, EncyclopediaMethod.Grow, alternatives, row => row.m_prefab, row => row.m_weight);
                else if (Find(items, young.m_grownPrefab) is { } adult)
                    RecordWorldRoute(entry, EncyclopediaMethod.Grow, new() { new EncyclopediaYield(adult, 1, 1) });
            }
            if (entry.Merchant?.m_items is { } offers)
            {
                foreach (var offer in offers)
                {
                    var output = Lookup(items, offer?.m_prefab);
                    if (offer == null || output?.Data == null || offer.m_price < 0 || offer.m_price > 0 && coins == null) continue;
                    int count = Math.Min(offer.m_stack, output.Data.m_shared.m_maxStackSize);
                    if (count <= 0) continue;
                    var price = offer.m_price == 0 ? Array.Empty<(EncyclopediaItem, int)>() : new[] { (coins!, offer.m_price) };
                    Record(new EncyclopediaRelation(EncyclopediaMethod.Trade, new[] { new EncyclopediaYield(output, count, count) },
                        price, entry, offer: offer));
                }
            }
            if (!Project("container", EncyclopediaMethod.Loot, inventoryStacks: true) && prefab.GetComponent<Container>()?.m_defaultItems is DropTable loot)
            {
                // Container.Awake rolls this template once on the owner. Never inspect a live inventory.
                var outputs = new List<EncyclopediaYield>();
                AddDropTable(items, outputs, loot, inventoryStacks: true);
                RecordWorldRoute(entry, EncyclopediaMethod.Loot, outputs);
            }
            if (prefab.GetComponent<Plant>()?.m_grownPrefabs is { Length: > 0 } grown)
            {
                var weights = new Dictionary<EncyclopediaItem, int>();
                foreach (var candidate in grown)
                {
                    var product = Find(items, candidate);
                    if (product == null) continue;
                    weights.TryGetValue(product, out int weight);
                    weights[product] = weight + 1;
                }
                var outputs = new List<EncyclopediaYield>();
                foreach (var pair in weights)
                {
                    var result = new EncyclopediaYield(pair.Key, 1, 1);
                    if (pair.Value < grown.Length) { result.Weight = pair.Value; result.TotalWeight = grown.Length; }
                    outputs.Add(result);
                }
                RecordWorldRoute(entry, EncyclopediaMethod.Grow, outputs);
            }
            if (customCharacter != null)
            {
                foreach (var (rule, rows) in customCharacter)
                {
                    var outputs = new List<EncyclopediaYield>();
                    foreach (var (drop, levelChance, levelAmount, limit) in rows)
                        AddCharacterYield(items, outputs, drop, levelChance, levelAmount, limit);
                    RecordWorldRoute(entry, EncyclopediaMethod.Drop, outputs, rule);
                }
            }
            else if (prefab.GetComponent<CharacterDrop>() is CharacterDrop drops && drops.m_drops != null)
            {
                var outputs = new List<EncyclopediaYield>();
                foreach (var drop in drops.m_drops)
                {
                    if (drop != null) AddCharacterYield(items, outputs, drop, drop.m_levelMultiplier,
                        drop.m_levelMultiplier && !drop.m_levelMultiplierNotAmount && !drop.m_onePerPlayer, null);
                }
                RecordWorldRoute(entry, EncyclopediaMethod.Drop, outputs);
            }
            if (prefab.GetComponent<Pickable>() is Pickable pickable)
            {
                var outputs = new List<EncyclopediaYield>();
                if (!Project("pickable.drop", EncyclopediaMethod.Harvest, direct: true))
                    AddProduct(outputs, Find(items, pickable.m_itemPrefab), pickable.m_amount);
                if (!Project("pickable.extraDrops", EncyclopediaMethod.Harvest, inventoryStacks: true))
                    AddDropTable(items, outputs, pickable.m_extraDrops, inventoryStacks: true);
                RecordWorldRoute(entry, EncyclopediaMethod.Harvest, outputs);
            }
            if (!Project("pickableItem", EncyclopediaMethod.Harvest, inventoryStacks: true) && prefab.GetComponent<PickableItem>() is PickableItem loose)
            {
                var outputs = new List<EncyclopediaYield>();
                if (loose.m_itemPrefab != null)
                {
                    var data = loose.m_itemPrefab.m_itemData;
                    int stack = loose.m_stack > 0 ? loose.m_stack : data.m_stack;
                    AddProduct(outputs, Lookup(items, loose.m_itemPrefab), Math.Max(1, Math.Min(stack, data.m_shared.m_maxStackSize)));
                }
                else if (loose.m_randomItemPrefabs != null)
                {
                    foreach (var option in loose.m_randomItemPrefabs)
                    {
                        var item = Lookup(items, option.m_itemPrefab);
                        if (item?.Data == null) continue;
                        int maxStack = item.Data.m_shared.m_maxStackSize;
                        int min = Math.Max(1, Math.Min(maxStack, option.m_stackMin));
                        int max = Math.Max(min, Math.Min(maxStack, option.m_stackMax));
                        outputs.Add(new EncyclopediaYield(item, min, max) { Weight = 1, TotalWeight = loose.m_randomItemPrefabs.Length });
                    }
                }
                RecordWorldRoute(entry, EncyclopediaMethod.Harvest, outputs);
            }
            if (prefab.GetComponent<TreeBase>() is { } tree)
            {
                var outputs = new List<EncyclopediaYield>();
                if (!Project("treeBase", EncyclopediaMethod.Fell)) AddDropTable(items, outputs, tree.m_dropWhenDestroyed);
                AddProduct(outputs, Find(items, tree.m_logPrefab), 1);
                AddProduct(outputs, Find(items, tree.m_stubPrefab), 1);
                RecordWorldRoute(entry, EncyclopediaMethod.Fell, outputs);
            }
            if (prefab.GetComponent<TreeLog>() is TreeLog log)
            {
                var outputs = new List<EncyclopediaYield>();
                if (!Project("treeLog", EncyclopediaMethod.Fell)) AddDropTable(items, outputs, log.m_dropWhenDestroyed);
                AddProduct(outputs, Find(items, log.m_subLogPrefab), log.m_subLogPoints?.Length ?? 0);
                RecordWorldRoute(entry, EncyclopediaMethod.Fell, outputs);
            }
            if (prefab.GetComponent<MineRock>() is { } vein) Mine("mineRock", vein.m_dropItems);
            if (prefab.GetComponent<MineRock5>() is { } rock) Mine("mineRock5", rock.m_dropItems);
            void Mine(string component, DropTable? table)
            {
                if (Project(component, EncyclopediaMethod.Mine) || table == null) return;
                var outputs = new List<EncyclopediaYield>();
                AddDropTable(items, outputs, table);
                RecordWorldRoute(entry, EncyclopediaMethod.Mine, outputs);
            }
            var destroyedDrops = Project("dropOnDestroyed", EncyclopediaMethod.Destroy) ? null : prefab.GetComponent<DropOnDestroyed>()?.m_dropWhenDestroyed;
            var replacement = Project("destructible", EncyclopediaMethod.Destroy, direct: true) ? null : prefab.GetComponent<Destructible>()?.m_spawnWhenDestroyed;
            if (destroyedDrops != null || replacement != null)
            {
                var outputs = new List<EncyclopediaYield>();
                AddDropTable(items, outputs, destroyedDrops);
                AddProduct(outputs, Find(items, replacement), 1);
                RecordWorldRoute(entry, EncyclopediaMethod.Destroy, outputs);
            }

            bool Project(string component, EncyclopediaMethod method, bool inventoryStacks = false, bool direct = false)
            {
                if (custom == null || !custom.TryGetValue(component, out var variants)) return false;
                foreach (var (rule, playerBuilt, table) in variants)
                {
                    if (playerBuilt == true && tools == null) continue;
                    var outputs = new List<EncyclopediaYield>();
                    if (direct)
                        foreach (var row in table.m_drops)
                            AddProduct(outputs, Find(items, row.m_item), row.m_stackMin);
                    else AddDropTable(items, outputs, table, inventoryStacks, looseItem: component == "pickableItem");
                    RecordWorldRoute(entry, method, outputs, rule, tools == null ? null : playerBuilt);
                }
                return true;
            }
        }

        private static void AddProduct(List<EncyclopediaYield> outputs, EncyclopediaItem? item, int amount)
        {
            if (item != null && amount > 0) outputs.Add(new EncyclopediaYield(item, amount, amount));
        }

        private static void IndexWeightedPrefabs<T>(Dictionary<string, EncyclopediaItem> items, EncyclopediaItem source,
            EncyclopediaMethod method, List<T>? candidates, Func<T, GameObject?> prefab, Func<T, float> weight) where T : class
        {
            if (candidates == null || candidates.Count == 0) return;
            var weights = new Dictionary<EncyclopediaItem, float>();
            float total = 0f;
            foreach (var row in candidates)
            {
                if (row == null) continue;
                float value = weight(row);
                if (value < 0f || float.IsNaN(value) || float.IsInfinity(value)) return;
                total += value; // Unindexed alternatives still participate in the game's draw.
                if (value > 0f && Find(items, prefab(row)) is { } target)
                {
                    weights.TryGetValue(target, out float previous);
                    weights[target] = previous + value;
                }
            }
            var outputs = new List<EncyclopediaYield>();
            if (total == 0f && candidates[0] is { } first)
                AddProduct(outputs, Find(items, prefab(first)), 1);
            else
                foreach (var pair in weights)
                    outputs.Add(new EncyclopediaYield(pair.Key, 1, 1) { Weight = pair.Value, TotalWeight = total });
            RecordWorldRoute(source, method, outputs);
        }

        private static void IndexIncinerator(Dictionary<string, EncyclopediaItem> items, EncyclopediaItem station, Incinerator device)
        {
            if (device.m_conversions != null)
                foreach (var rule in device.m_conversions)
                {
                    if (rule == null || rule.m_requirements == null || rule.m_resultAmount <= 0 ||
                        Lookup(items, rule.m_result) is not { } product) continue;
                    var outputs = new[] { new EncyclopediaYield(product, rule.m_resultAmount, rule.m_resultAmount) };
                    var inputs = new List<(EncyclopediaItem, int)>();
                    foreach (var req in rule.m_requirements)
                    {
                        if (req == null || req.m_amount <= 0 || Lookup(items, req.m_resItem) is not { } input)
                        {
                            if (rule.m_requireOnlyOneIngredient) continue;
                            inputs.Clear();
                            break;
                        }
                        if (rule.m_requireOnlyOneIngredient)
                            Record(new EncyclopediaRelation(EncyclopediaMethod.Incinerate, outputs, new[] { (input, req.m_amount) }, station));
                        else inputs.Add((input, req.m_amount));
                    }
                    if (inputs.Count > 0) Record(new EncyclopediaRelation(EncyclopediaMethod.Incinerate, outputs, inputs, station));
                }
            if (device.m_defaultCost > 0 && Lookup(items, device.m_defaultResult) is { } fallback)
                Record(new EncyclopediaRelation(EncyclopediaMethod.Incinerate, new[] { new EncyclopediaYield(fallback, 1, 1) },
                    Array.Empty<(EncyclopediaItem, int)>(), station, remainingItemCost: device.m_defaultCost));
        }

        private static void AddCharacterYield(Dictionary<string, EncyclopediaItem> items, List<EncyclopediaYield> outputs,
            CharacterDrop.Drop drop, bool levelChance, bool levelAmount, int? limit)
        {
            var output = Find(items, drop.m_prefab);
            if (output == null || drop.m_chance <= 0f) return;
            int cap = Math.Min(100, limit ?? 100);
            int min = Math.Min(cap, drop.m_onePerPlayer ? 1 : Math.Max(0, drop.m_amountMin));
            int max = Math.Min(cap, drop.m_onePerPlayer ? 1 : Math.Max(min, drop.m_amountMax - 1));
            if (max > 0) outputs.Add(new EncyclopediaYield(output, min, max) { Chance = Math.Min(1f, drop.m_chance),
                LevelChance = levelChance, LevelMultiplier = levelAmount, PerPlayer = drop.m_onePerPlayer, AmountLimit = limit });
        }

        private static void RecordWorldRoute(EncyclopediaItem source, EncyclopediaMethod method, List<EncyclopediaYield> outputs,
            EncyclopediaDropRule rule = default, bool? playerBuilt = null)
        {
            if (outputs.Count == 0) return;
            var input = new[] { (source, 1) };
            // Direct products are guaranteed even when the independent drop table fails its roll.
            if (method is not (EncyclopediaMethod.Drop or EncyclopediaMethod.Grow or EncyclopediaMethod.Spawn) &&
                outputs.Exists(y => y.TotalWeight > 0f) && outputs.Exists(y => y.TotalWeight == 0f))
            {
                Record(new EncyclopediaRelation(method, outputs.FindAll(y => y.TotalWeight == 0f), input, dropRule: rule, playerBuilt: playerBuilt));
                outputs.RemoveAll(y => y.TotalWeight == 0f);
            }
            Record(new EncyclopediaRelation(method, outputs, input, dropRule: rule, playerBuilt: playerBuilt));
        }

        private static void AddDropTable(Dictionary<string, EncyclopediaItem> items, List<EncyclopediaYield> outputs,
            DropTable? table, bool inventoryStacks = false, bool looseItem = false)
        {
            if (table?.m_drops == null || table.m_dropChance <= 0f || table.m_dropMax <= 0) return;
            float total = 0f;
            foreach (var drop in table.m_drops) total += Math.Max(0f, drop.m_weight);
            foreach (var drop in table.m_drops)
            {
                var item = Find(items, drop.m_item);
                if (item == null || (drop.m_weight <= 0f && table.m_drops.Count > 1)) continue;
                // Pickable uses GetDropListItems (inclusive stack maximum). The world uses GetDropList:
                // its unscaled integer roll excludes the upper bound and its scaled float roll is rounded.
                int min = Math.Max(inventoryStacks || !drop.m_dontScale ? 1 : 0, drop.m_stackMin);
                int max = Math.Max(min, drop.m_stackMax - (!inventoryStacks && drop.m_dontScale ? 1 : 0));
                if (inventoryStacks && item.Data != null)
                {
                    int capacity = item.Data.m_shared.m_maxStackSize;
                    if (looseItem) min = Math.Min(min, capacity);
                    max = Math.Max(min, Math.Min(max, capacity));
                }
                if (max <= 0) continue;
                outputs.Add(new EncyclopediaYield(item, min, max) {
                    Chance = Math.Min(1f, table.m_dropChance), Weight = total > 0 ? drop.m_weight : 1f,
                    TotalWeight = total > 0 ? total : 1f, RollMin = table.m_dropMin,
                    RollMax = table.m_dropMax, UniqueRolls = table.m_oneOfEach });
            }
        }

        private static void IndexBuild(Dictionary<string, EncyclopediaItem> items, EncyclopediaItem entry, Piece piece,
            Dictionary<CraftingStation, EncyclopediaItem> stations, List<EncyclopediaItem> tools)
        {
            var inputs = new List<(EncyclopediaItem, int)>();
            foreach (var requirement in piece.m_resources ?? Array.Empty<Piece.Requirement>())
            {
                if (requirement?.m_resItem == null || requirement.m_amount <= 0) continue;
                var input = Lookup(items, requirement.m_resItem);
                if (input == null) return;
                inputs.Add((input, requirement.m_amount));
            }
            var station = piece.m_craftingStation;
            var stationItem = station != null && stations.TryGetValue(station, out var host) ? host : null;
            foreach (var tool in tools)
                Record(new EncyclopediaRelation(EncyclopediaMethod.Build, new[] { new EncyclopediaYield(entry, 1, 1) }, inputs,
                    stationItem, station?.m_name ?? "", piece.m_name, level: station != null ? 1 : 0, buildTool: tool));
        }

        private static bool OfferAvailable(Player player, Trader.TradeItem offer) =>
            (string.IsNullOrEmpty(offer.m_requiredGlobalKey) || ZoneSystem.instance != null && ZoneSystem.instance.GetGlobalKey(offer.m_requiredGlobalKey)) &&
            (string.IsNullOrEmpty(offer.m_buyKey) || !player.HaveUniqueKey(offer.m_buyKey));

        private static bool KnowsWorldPrefab(Player player, EncyclopediaItem item)
        {
            if (item.Merchant != null)
            {
                foreach (var route in item.Uses)
                    if (route.Offer != null && OfferAvailable(player, route.Offer) &&
                        (player.IsKnownMaterial(route.Output.NameToken) || player.IsRecipeKnown(route.Output.NameToken))) return true;
                return false;
            }
            if (item.PieceStationKey != null)
                return player.IsRecipeKnown(item.NameToken) ||
                    (item.PieceStationKey.Length > 0 && StationKnowledge.KnowsLevel(player, item.PieceStationKey, 1));
            if (player != Player.m_localPlayer || item.DiscoveryKey.Length == 0) return false;
            var profile = Game.instance?.GetPlayerProfile();
            if (profile == null || profile.GetPlayerID() == 0 || profile.GetPlayerID() != player.GetPlayerID() ||
                profile.m_playerStats.Length == 0) return false;
            var stats = profile.m_playerStats[0];
            var counts = item.Kind == EncyclopediaKind.Creature ? stats.m_enemyStats[0] : stats.m_pickableStats;
            return counts.TryGetValue(item.DiscoveryKey, out float count) && count > 0;
        }
    }
}
