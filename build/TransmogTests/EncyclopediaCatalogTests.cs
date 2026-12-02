using UnityEngine;

namespace InventorySlots
{
    public sealed partial class InventorySlotsPlugin
    {
        private const string VeiledRecipesGuid = "sighsorry.VeiledRecipes";
        private static bool TestVeiledLoaded;
        private sealed class CatalogMaskStub
        {
            public readonly HashSet<Recipe> Masked = new();
            public bool ShouldMaskCatalogRecipe(Player player, Recipe recipe) => Masked.Contains(recipe);
        }
        private static readonly CatalogMaskStub TestCatalogMask = new();
        private static bool HasPlugin(string guid) => guid == VeiledRecipesGuid && TestVeiledLoaded;
        private static bool TryGetVeiledRecipesApi(out CatalogMaskStub api)
        {
            api = TestCatalogMask;
            return TestVeiledLoaded;
        }

        internal static void TestEncyclopediaCatalog()
        {
            static void Check(bool condition, string label) { if (!condition) throw new Exception(label); }
            var db = ObjectDB.instance;
            db.m_items.Clear();
            db.m_recipes.Clear();
            var scene = ZNetScene.instance = new ZNetScene();
            var player = Player.m_localPlayer = new Player();
            ItemDrop Register(string id)
            {
                var drop = new ItemDrop();
                drop.m_itemData.m_shared.m_name = "$" + id;
                db.m_items.Add(new GameObject(id, drop));
                return drop;
            }
            var ore = Register("Ore");
            var coal = Register("Coal");
            var metal = Register("Metal");
            metal.m_itemData.m_shared.m_maxStackSize = 50;
            var uncooked = Register("Uncooked");
            var armor = Register("Armor");
            var mead = Register("Mead");
            var caveItem = Register("NoRecipe");
            caveItem.m_itemData.m_variant = 5;
            caveItem.m_itemData.m_shared.m_icons = new[] { null!, new object() };
            armor.m_itemData.m_shared.m_maxQuality = 3;
            var forge = new CraftingStation { m_name = "$forge" };
            var recipe = new Recipe { m_item = uncooked, m_craftingStation = forge,
                m_resources = new[] { new Piece.Requirement { m_resItem = metal, m_amount = 4 } } };
            var alternative = new Recipe { m_item = uncooked, m_amount = 2, m_requireOnlyOneIngredient = true,
                m_resources = new[] { new Piece.Requirement { m_resItem = ore, m_amount = 2, m_extraAmountOnlyOneIngredient = 1 },
                    new Piece.Requirement { m_resItem = coal, m_amount = 1 } } };
            ore.m_itemData.m_shared.m_maxQuality = 3;
            var upgrade = new Recipe { m_item = armor, m_noCraftOnlyUpgrade = true, m_repairStation = forge,
                m_resources = new[] { new Piece.Requirement { m_resItem = metal, m_amountPerLevel = 2 },
                    new Piece.Requirement { m_resItem = coal, m_upgraderResource = true, m_amount = 1 } } };
            db.m_recipes.AddRange(new[] { recipe, alternative, upgrade, new Recipe { m_enabled = false, m_item = caveItem } });
            var foundry = new GameObject("Foundry");
            foundry.Components.Add(new Piece { m_name = "$foundry" });
            foundry.Components.Add(new CookingStation { m_name = "$foundry",
                m_conversion = { new CookingStation.ItemConversion { m_from = uncooked, m_to = armor } } });
            Register("Hammer").m_itemData.m_shared.m_buildPieces = new PieceTable { m_pieces = { foundry } };
            var smelter = new GameObject("Smelter");
            smelter.Components.Add(new Smelter { m_name = "$smelter", m_fuelItem = coal, m_maxFuel = 10, m_fuelPerProduct = 2,
                m_conversion = { new Smelter.ItemConversion { m_from = ore, m_to = metal } } });
            scene.Registered.Add(smelter.name, smelter);
            scene.m_prefabs.Add(smelter);
            var barrel = new GameObject("Barrel");
            barrel.Components.Add(new Fermenter { m_name = "$barrel",
                m_conversion = { new Fermenter.ItemConversion { m_from = uncooked, m_to = mead, m_producedItems = 6 } } });
            scene.m_nonNetViewPrefabs.Add(barrel);

            var catalog = new EncyclopediaCatalog();
            Check(catalog.Refresh() && !catalog.Refresh(), "Unchanged catalog should keep its first index");
            Check(EncyclopediaCatalog.SubscribeToDataForgeRecipes() == null, "DataForge is optional");
            BepInEx.Bootstrap.Chainloader.PluginInfos.Add("sighsorry.DataForge", new());
            var unsubscribe = EncyclopediaCatalog.SubscribeToDataForgeRecipes() ?? throw new Exception("Expected DataForge recipe subscription");
            int IndexedCost() => catalog.Items["Armor"].Sources.Single(r => r.Recipe == upgrade && r.Quality == 3).Inputs.Single().Amount;
            try
            {
                upgrade.m_resources[0].m_amountPerLevel = 3;
                DataForge.DataForgeApi.Notify(DataForge.Domain.Items);
                Check(!catalog.Refresh() && IndexedCost() == 4, "Other DataForge domains leave the recipe index alone");
                DataForge.DataForgeApi.Notify(DataForge.Domain.Recipes);
                Check(catalog.Refresh() && IndexedCost() == 6 && !catalog.Refresh(), "A recipe event updates cached costs once with the same registry");
                upgrade.m_resources[0].m_amountPerLevel = 2;
                DataForge.DataForgeApi.Notify(DataForge.Domain.Recipes);
                Check(catalog.Refresh() && IndexedCost() == 4, "Restoring the original costs updates the same open catalog");
            }
            finally
            {
                unsubscribe();
                BepInEx.Bootstrap.Chainloader.PluginInfos.Remove("sighsorry.DataForge");
            }
            DataForge.DataForgeApi.Notify(DataForge.Domain.Recipes);
            Check(!catalog.Refresh(), "The destroyed plugin no longer invalidates catalogs");
            var sheet = catalog.Items["Uncooked"];
            var finished = catalog.Items["Armor"];
            Check(ReferenceEquals(sheet.Data!.m_dropPrefab, uncooked.gameObject) && uncooked.m_itemData.m_dropPrefab == null,
                "Indexing must attach identity only to the catalog copy");
            Check(sheet.Sources.Count == 3 && sheet.Sources.Count(s => s.Recipe == alternative) == 2,
                "Alternative inputs and separate recipes for the same output must remain navigable");
            var fishYield = sheet.Sources.Single(s => s.Recipe == alternative && s.Inputs[0].Item.Id == "Ore");
            Check(fishYield.OutputAmount == 3 && fishYield.MaxOutputAmount == 7 && fishYield.Inputs[0].Amount == 2,
                "Alternative route yield uses the ingredient's fixed bonus and quality range");
            var cook = finished.Sources.Single(s => s.Method == EncyclopediaMethod.Cook);
            Check(sheet.Uses.Contains(cook) && cook.Station == "$foundry", "Cooking source found through a build table must also be a use of the input");
            var smelt = catalog.Items["Metal"].Sources.Single();
            Check(smelt.Method == EncyclopediaMethod.Smelt && catalog.Items["Ore"].Uses.Contains(smelt) &&
                catalog.Items["Coal"].Uses.Contains(smelt) && smelt.Inputs.Single(i => i.Item.Id == "Coal").Amount == 2,
                "Multiple registrations of one smelter must produce one edge for its ore and fuel");
            var ferment = catalog.Items["Mead"].Sources.Single();
            Check(ferment.OutputAmount == 6 && sheet.Uses.Contains(ferment), "Fermenting must preserve its batch size");
            Check(finished.Sources.Where(s => s.Recipe == upgrade).Select(s => (s.Quality, s.Level, s.Inputs.Single().Amount))
                .SequenceEqual(new[] { (2, 2, 2), (3, 3, 4) }), "Upgrade-only recipes start at Q2 and exclude refinement-only ingredients");
            Check(catalog.Items["NoRecipe"].Sources.Count == 0 && catalog.Items["NoRecipe"].Data!.m_variant == 5,
                "An uncraftable item with only an alternate icon keeps its identity and excludes its disabled recipe");

            TestVeiledLoaded = true;
            TestCatalogMask.Masked.UnionWith(new[] { recipe, alternative });
            Check(EncyclopediaCatalog.CanShowItem(player, sheet, false) &&
                !EncyclopediaCatalog.CanShowItem(player, sheet, true),
                "Known-only controls whether an undiscovered item with only masked recipes can be found");
            var forgeRoute = sheet.Sources.Single(route => route.Recipe == recipe);
            Check(catalog.Items["Metal"].Uses.Contains(forgeRoute) && catalog.Items["Ore"].Uses.Contains(fishYield) &&
                sheet.Sources.All(route => !EncyclopediaCatalog.CanShowRelation(player, route, false)),
                "Masked recipes must remain hidden from both the result's sources and its ingredients' uses");
            Check(EncyclopediaCatalog.CanShowRelation(player, cook, false) &&
                EncyclopediaCatalog.CanShowRelation(player, ferment, false) &&
                EncyclopediaCatalog.HasVisibleRoute(player, sheet, false),
                "Independent cooking and fermenting routes remain visible when their ingredient's crafting recipes are masked");
            TestCatalogMask.Masked.Remove(alternative);
            Check(EncyclopediaCatalog.CanShowRelation(player, fishYield, false) &&
                !EncyclopediaCatalog.CanShowRelation(player, forgeRoute, false),
                "Revealing an alternative recipe leaves the masked recipe for the same output hidden");
            Check(EncyclopediaCatalog.CanShowItem(player, catalog.Items["NoRecipe"], false),
                "An item with no recipe must remain visible with Veiled active and known-only off");
            Check(!EncyclopediaCatalog.HasVisibleRoute(player, catalog.Items["NoRecipe"], false) &&
                EncyclopediaCatalog.HasVisibleRoute(player, catalog.Items["Coal"], false),
                "A catalog-only item has no detail, while a fuel with only visible uses can be opened.");
            player.KnownMaterials.Add("$Uncooked");
            Check(EncyclopediaCatalog.CanShowItem(player, sheet, true) &&
                !EncyclopediaCatalog.CanShowRelation(player, forgeRoute, false),
                "Picking up the item reveals it in known-only mode while the masked recipe stays hidden");
            TestCatalogMask.Masked.Clear();
            TestVeiledLoaded = false;
            player.KnownMaterials.UnionWith(new[] { "$Armor", "$Metal" });
            Check(!EncyclopediaCatalog.CanShowRelation(player, cook, true), "Known-only must gate a conversion at an unknown piece");
            Check(!EncyclopediaCatalog.HasVisibleRoute(player, sheet, true),
                "An acquired item with only undiscovered routes stays selectable in the catalog.");
            player.KnownRecipes.Add("$foundry");
            Check(EncyclopediaCatalog.CanShowRelation(player, cook, true), "Learning the piece unlocks its known conversion");
            Check(EncyclopediaCatalog.HasVisibleRoute(player, sheet, true),
                "Discovering a use unlocks its detail without rebuilding the catalog.");
            player.KnownStations["$forge"] = 2;
            Check(EncyclopediaCatalog.CanShowRelation(player, finished.Sources.Single(s => s.Quality == 2), true) &&
                !EncyclopediaCatalog.CanShowRelation(player, finished.Sources.Single(s => s.Quality == 3), true),
                "A picked-up upgrade-only item shows routes only up to the discovered station level");
            recipe.m_enabled = false;
            EncyclopediaCatalog.InvalidateRegistrations();
            Check(catalog.Refresh() && catalog.Items["Uncooked"].Sources.Count == 2 &&
                !catalog.Items["Metal"].Uses.Any(s => s.Recipe == recipe),
                "A same-count registry update must rebuild both relation directions");

            GameObject World(string id, params Component[] components)
            {
                var go = new GameObject(id);
                foreach (var component in components) { component.gameObject = go; go.Components.Add(component); }
                scene.m_prefabs.Add(go);
                return go;
            }
            var forgePrefab = World("Forge_A", new Piece { m_name = "$forge" }, forge);
            World("FieldWorkbench", new Piece { m_name = "$ruin", m_enabled = false }, new CraftingStation { m_name = "$forge" });
            var build = foundry.GetComponent<Piece>()!;
            build.m_resources = new[] { new Piece.Requirement { m_resItem = metal, m_amount = 8 } };
            build.m_craftingStation = forge;
            var drops = new CharacterDrop();
            var deer = World("Deer", new Character { m_name = "$deer" }, drops);
            drops.m_drops.Add(new CharacterDrop.Drop { m_prefab = ore.gameObject, m_amountMin = 1, m_amountMax = 4 });
            drops.m_drops.Add(new CharacterDrop.Drop { m_prefab = coal.gameObject, m_chance = .2f, m_levelMultiplierNotAmount = true });
            drops.m_drops.Add(new CharacterDrop.Drop { m_prefab = metal.gameObject, m_amountMin = 110, m_amountMax = 160 });
            var table = new DropTable { m_dropMin = 1, m_dropMax = 2, m_oneOfEach = true, m_dropChance = .75f,
                m_drops = { new DropTable.DropData { m_item = metal.gameObject, m_weight = 1, m_stackMin = 2, m_stackMax = 4 },
                    new DropTable.DropData { m_item = coal.gameObject, m_weight = 3, m_stackMin = 1, m_stackMax = 1 } } };
            var vein = World("Vein", new MineRock5 { m_name = "$vein", m_dropItems = table }, new Piece { m_name = "$vein" });
            var looseRock = World("LooseRock", new MineRock { m_dropItems = table });
            World("RockShell", new Piece { m_name = "$shell" }, new Destructible { m_spawnWhenDestroyed = vein }, new DropOnDestroyed {
                m_dropWhenDestroyed = new DropTable { m_drops = { new DropTable.DropData { m_item = looseRock } } }
            });
            var berries = World("Berry", new Pickable { m_itemPrefab = ore.gameObject, m_amount = 2, m_extraDrops = table });
            var log = World("Log", new Piece { m_name = "$log" }, new TreeLog { m_dropWhenDestroyed = table });
            var trunk = World("Trunk", new Piece { m_name = "$trunk" }, new TreeLog { m_subLogPrefab = log, m_subLogPoints = new[] { log.transform, log.transform } });
            var stump = World("Stump", new Piece { m_name = "$stump" }, new DropOnDestroyed { m_dropWhenDestroyed = table });
            var tree = World("Tree", new Piece { m_name = "$tree" }, new TreeBase { m_logPrefab = trunk, m_stubPrefab = stump, m_dropWhenDestroyed = table });
            World("WildTree", new TreeBase { m_logPrefab = trunk }, new DropOnDestroyed { m_dropWhenDestroyed = table });
            World("Seedling", new Plant { m_name = "$plant", m_grownPrefabs = new[] { berries, tree, tree } });
            var chest = new Container { m_name = "$foundry", m_defaultItems = table };
            chest.Bag.Items.Add(uncooked.m_itemData);
            World("RuinChest", new Piece { m_name = "$foundry" }, chest);
            var fishItem = Register("Fish2");
            fishItem.gameObject.Components.Add(new Fish { m_name = "$fish", m_extraDrops = table });
            World("ModFish", new Fish { m_name = "$modfish", m_extraDrops = table });
            World("LooseTreasure", new PickableItem { m_itemPrefab = ore, m_stack = 1 });
            World("Fx_Unrelated", new HoverText { m_text = "$test" });
            var coins = Register("Currency");
            StoreGui.instance = new StoreGui { m_coinPrefab = coins };
            var merchant = new Trader { m_name = "$trader" };
            merchant.m_items.Add(new Trader.TradeItem { m_prefab = caveItem, m_stack = 4, m_price = 25,
                m_requiredGlobalKey = "progress", m_buyKey = "bought" });
            merchant.m_items.Add(new Trader.TradeItem { m_buyKey = "key_only" });
            World("Merchant", merchant);
            var meal = Register("PlacedMeal");
            meal.m_itemData.m_shared.m_icons = Array.Empty<object>();
            meal.gameObject.Components.Add(new Piece { m_name = "$placed",
                m_resources = new[] { new Piece.Requirement { m_resItem = coal, m_amount = 1 } } });
            var pieces = new PieceTable { m_pieces = { meal.gameObject, meal.gameObject } };
            var feaster = Register("Feaster");
            feaster.m_itemData.m_shared.m_icons = Array.Empty<object>();
            feaster.m_itemData.m_shared.m_buildPieces = pieces;
            Register("OtherTool").m_itemData.m_shared.m_buildPieces = pieces;
            Check(catalog.Refresh() && !catalog.Items.ContainsKey("Fx_Unrelated"), "A registry change adds inspectable prefabs only");
            var sale = catalog.Items["Merchant"].Uses.Single();
            Check(sale.Method == EncyclopediaMethod.Trade && sale.Output == catalog.Items["NoRecipe"] && sale.OutputAmount == 1 &&
                sale.Inputs.Single() == (catalog.Items["Currency"], 25) && sale.Inputs[0].Item.Uses.Contains(sale) &&
                sale.Output.Sources.Contains(sale), "A merchant sale links both ways, clamps the stack and skips key-only offers");
            player.KnownMaterials.UnionWith(new[] { "$Currency", "$NoRecipe" });
            Check(!EncyclopediaCatalog.CanShowRelation(player, sale, true), "Unknown world gate masks the sale");
            ZoneSystem.instance.Keys.Add("progress");
            Check(EncyclopediaCatalog.CanShowRelation(player, sale, true), "Known stock becomes visible at its world gate");
            player.UniqueKeys.Add("bought");
            Check(!EncyclopediaCatalog.CanShowRelation(player, sale, true) && EncyclopediaCatalog.CanShowRelation(player, sale, false),
                "Already purchased offers are gated only in known-only mode");
            var placements = catalog.Items["PlacedMeal"].Sources;
            Check(catalog.Items["PlacedMeal"].Kind == EncyclopediaKind.Item && placements.Count == 2 &&
                placements.All(s => s.Method == EncyclopediaMethod.Build && s.Inputs.Single().Item.Id == "Coal" &&
                s.BuildTool!.Uses.Contains(s)) && placements.Select(s => s.BuildTool!.Id).ToHashSet().SetEquals(new[] { "Feaster", "OtherTool" }),
                "A hybrid ItemDrop/Piece has one placement per distinct tool without consuming the tool");
            var forgePage = catalog.Items[forgePrefab.name];
            var foundryPage = catalog.Items["Foundry"];
            Check(foundryPage.Kind == EncyclopediaKind.Piece && foundryPage.Data == null &&
                foundryPage.Sources.Any(s => s.Method == EncyclopediaMethod.Build && s.Inputs.Single().Amount == 8 && s.StationItem == forgePage) &&
                foundryPage.Uses.Any(s => s.Method == EncyclopediaMethod.Cook && s.StationItem == foundryPage) &&
                forgePage.Uses.Any(s => s.Recipe == upgrade), "All station and build relationships must resolve by prefab identity");
            Check(forgePage.Kind == EncyclopediaKind.World && EncyclopediaCatalog.CanShowItem(player, forgePage, true) &&
                catalog.Items["FieldWorkbench"].NameToken == "$forge" && EncyclopediaCatalog.CanShowItem(player, catalog.Items["FieldWorkbench"], true) &&
                catalog.Items["Smelter"].Kind == EncyclopediaKind.World && catalog.Items["Barrel"].Kind == EncyclopediaKind.World,
                "Unplaceable production facilities belong to World and retain station discovery and recipe links");
            var deerPage = catalog.Items[deer.name];
            var loot = deerPage.Uses.Single();
            Check(deerPage.Kind == EncyclopediaKind.Creature && loot.Outputs.Count == 3 && loot.Outputs[0].Max == 3 &&
                loot.Outputs[2].Min == 100 && loot.Outputs[2].Max == 100 &&
                loot.Outputs[1].Chance == .2f && loot.Outputs[1].LevelChance && !loot.Outputs[1].LevelMultiplier &&
                catalog.Items["Coal"].Sources.Contains(loot) && catalog.Items["Ore"].Sources.Contains(loot),
                "Independent creature drops preserve roll bounds, star behavior and a shared reverse route");
            var mining = catalog.Items["Vein"].Uses.Single();
            Check(mining.Method == EncyclopediaMethod.Mine && mining.Outputs[0].Weight == 1 &&
                mining.Outputs[0].TotalWeight == 4 && mining.Outputs[0].Chance == .75f && mining.Outputs[0].UniqueRolls &&
                mining.Outputs[0].RollMax == 2, "Weighted tables keep draw count, gate and the initial weight denominator");
            var planted = catalog.Items["Seedling"].Uses.Single();
            Check(planted.Method == EncyclopediaMethod.Grow && planted.Outputs.Count == 2 &&
                planted.Outputs.Single(y => y.Item.Id == "Tree").Weight == 2 && catalog.Items["Berry"].Sources.Contains(planted),
                "Growth indexes each finished form with its actual probability when alternatives repeat");
            var chestPage = catalog.Items["RuinChest"];
            var chestDrops = chestPage.Uses.Single();
            var harvest = catalog.Items["Berry"].Uses;
            var fixedHarvest = harvest.Single(r => r.Output.Id == "Ore");
            var bonusHarvest = harvest.Single(r => r != fixedHarvest);
            EncyclopediaDetail.CheckDropDisplay(chestDrops, fixedHarvest, bonusHarvest, loot);
            Check(chestDrops.Method == EncyclopediaMethod.Loot && !chestDrops.Outputs.Any(y => y.Item.Id == "Uncooked") &&
                chestDrops.Outputs.Count == 2 && chest.Bag.Items.Count == 1 &&
                !EncyclopediaCatalog.CanShowRelation(player, chestDrops, true) && !EncyclopediaCatalog.CanShowItem(player, chestPage, true),
                "A known material or shared piece name must not unmask a world chest or expose a live inventory");
            var treeYields = catalog.Items["Tree"].Uses;
            var treeSpawns = treeYields.Single(r => r.Outputs.Any(y => y.Item.Id == "Trunk"));
            var treeDrops = treeYields.Single(r => r != treeSpawns);
            var split = catalog.Items["Trunk"].Uses.Single();
            Check(treeDrops.Outputs.Count == 2 && treeDrops.Outputs.Single(y => y.Item.Id == "Metal") is { Chance: .75f, Weight: 1, TotalWeight: 4, RollMax: 2 } &&
                treeSpawns.Outputs.Count == 2 && treeSpawns.Outputs.Single(y => y.Item.Id == "Trunk") is { Min: 1, Max: 1, Chance: 1f, TotalWeight: 0f } &&
                treeSpawns.Outputs.Single(y => y.Item.Id == "Stump") is { Min: 1, Max: 1, Chance: 1f, TotalWeight: 0f },
                "Felling records the standing tree's weighted drop table and its independently guaranteed trunk and stump");
            Check(split.Outputs.Single() is { Item.Id: "Log", Min: 2, Max: 2 } &&
                catalog.Items["Trunk"].Sources.Contains(treeSpawns) && catalog.Items["Stump"].Sources.Single() == treeSpawns &&
                catalog.Items["Log"].Sources.Single() == split && catalog.Items["Log"].Uses.Single().Outputs.Count == 2,
                "Each forestry input and output links only to its immediate neighbors, retaining the actual split count");
            EncyclopediaDetail.CheckWorldStages(catalog, player, conditional: false);
            var profile = new PlayerProfile { Id = player.Id };
            Game.instance = new Game { Profile = profile };
            player.KnownMaterials.Add("$Ore");
            Check(!EncyclopediaCatalog.CanShowItem(player, deerPage, true) &&
                !EncyclopediaCatalog.CanShowItem(player, catalog.Items["Berry"], true),
                "Knowing ore does not discover every source that yields it");
            profile.m_playerStats[0].m_enemyStats[0]["$deer"] = 1;
            profile.m_playerStats[0].m_pickableStats["Ore"] = 1;
            Check(EncyclopediaCatalog.CanShowItem(player, catalog.Items["Berry"], true) &&
                EncyclopediaCatalog.CanShowRelation(player, loot, true) && !EncyclopediaCatalog.CanShowItem(player, loot.Outputs[1].Item, true),
                "First-hand kills and picking reveal their sources independently of hidden co-drops");
            profile.Id++;
            Check(!EncyclopediaCatalog.CanShowItem(player, deerPage, true), "A stale character profile must not transfer encounter knowledge");
            var blockIcon = new Sprite();
            var head = new Piece { m_icon = blockIcon };
            World("MarbleHead", head);
            var slope = World("MarbleSlope", new Piece { m_icon = blockIcon, m_name = "$slope", m_description = "$slope_desc" });
            var chestIcon = new Sprite();
            chestPage.Prefab.GetComponent<Piece>()!.m_icon = chestIcon;
            var buildableChest = World("BuildableChest", new Piece { m_icon = chestIcon });
            pieces.m_pieces.Add(buildableChest);
            var single = new Sprite();
            var post = World("Post", new Piece { m_icon = single });
            scene.m_nonNetViewPrefabs.Add(post);
            meal.gameObject.GetComponent<Piece>()!.m_icon = single;
            deer.Components.Add(new Piece { m_icon = single });
            Check(catalog.Refresh(), "New prefabs must update the piece icon index");
            Check(catalog.Items["MarbleHead"].IsSharedPieceIcon(blockIcon) && catalog.Items["MarbleSlope"].IsSharedPieceIcon(blockIcon),
                "Both distinct prefabs sharing the block sprite need individual thumbnails");
            Check(catalog.Items["RuinChest"].Kind == EncyclopediaKind.World && catalog.Items["RuinChest"].IsSharedPieceIcon(chestIcon) &&
                catalog.Items["BuildableChest"].Kind == EncyclopediaKind.Piece && catalog.Items["BuildableChest"].IsSharedPieceIcon(chestIcon),
                "A world loot chest counts even when only the Pieces category is displayed");
            Check(!catalog.Items["Post"].IsSharedPieceIcon(single) && !catalog.Items["PlacedMeal"].IsSharedPieceIcon(single) &&
                !catalog.Items["Deer"].IsSharedPieceIcon(single),
                "Repeated registry entries, item/piece hybrids and creatures must not make a piece sprite shared");
            head.m_icon = new Sprite();
            Check(!catalog.Items["MarbleHead"].IsSharedPieceIcon(head.m_icon),
                "A provider's replacement sprite must be usable immediately after indexing");
            EncyclopediaCatalog.InvalidateRegistrations();
            Check(catalog.Refresh() && !catalog.Items["MarbleSlope"].IsSharedPieceIcon(blockIcon),
                "After rebuilding the catalog, a sprite with one remaining owner is unique again");
            var decorative = catalog.Items["MarbleSlope"];
            Check(decorative.Kind == EncyclopediaKind.World && decorative.NameToken == "$slope" &&
                decorative.Description == "$slope_desc" && decorative.NativeIcon == blockIcon,
                "A decorative piece outside the build menu retains its prefab metadata in World");
            pieces.m_pieces[2] = slope;
            Time.realtimeSinceStartup += 2;
            Check(catalog.Refresh() && catalog.Items["BuildableChest"].Kind == EncyclopediaKind.World &&
                catalog.Items["BuildableChest"].Sources.Count == 0 && catalog.Items["MarbleSlope"].Kind == EncyclopediaKind.Piece &&
                catalog.Items["MarbleSlope"].Sources.Count(s => s.Method == EncyclopediaMethod.Build) == 2,
                "Replacing an entry at the same menu size moves both structures and their build links");
            var seasonal = slope.GetComponent<Piece>()!;
            seasonal.m_enabled = false;
            Time.realtimeSinceStartup += 2;
            Check(catalog.Refresh() && catalog.Items["MarbleSlope"].Kind == EncyclopediaKind.World &&
                !catalog.Items["MarbleSlope"].Sources.Any(), "A disabled menu entry has no normal placement route");
            player.CurrentSeason = new SeasonalItemGroup { Pieces = { slope } };
            Check(catalog.Refresh() && catalog.Items["MarbleSlope"].Kind == EncyclopediaKind.Piece &&
                catalog.Items["MarbleSlope"].Sources.Count == 2, "Seasonal availability restores normal placement");
            var repair = World("RepairAction", new Piece { m_repairPiece = true });
            var remove = World("RemoveAction", new Piece { m_removePiece = true });
            pieces.m_pieces.AddRange(new[] { repair, remove });
            var sceneTool = new ItemDrop();
            sceneTool.m_itemData.m_shared.m_name = "$modtool";
            sceneTool.m_itemData.m_shared.m_buildPieces = new PieceTable { m_pieces = { post } };
            scene.Registered.Add("ModTool", new GameObject("ModTool", sceneTool));
            Check(catalog.Refresh() && !catalog.Items.ContainsKey("RepairAction") && !catalog.Items.ContainsKey("RemoveAction") &&
                catalog.Items["Post"].Sources.Single().BuildTool == catalog.Items["ModTool"],
                "Tool actions are not structures, and a scene-registered tool supplies its placement route");
            player.CurrentSeason.Pieces.Clear();
            sceneTool.m_itemData.m_shared.m_buildPieces = null;
            Time.realtimeSinceStartup += 2;
            Check(catalog.Refresh() && catalog.Items["MarbleSlope"].Kind == EncyclopediaKind.World &&
                catalog.Items["Post"].Kind == EncyclopediaKind.World, "Removing seasonal eligibility or detaching the menu updates the browser");
            Console.WriteLine("Encyclopedia shared piece icon and provider replacement checks passed.");
            var fishBonus = catalog.Items["Fish2"].Uses.Single(r => r.Method == EncyclopediaMethod.Fishing);
            Check(fishBonus.Outputs[0].Chance == .75f && fishBonus.Outputs[0].Max == 4 &&
                catalog.Items["Metal"].Sources.Contains(fishBonus) &&
                catalog.Items["ModFish"].DiscoveryKey == "$modfish" && catalog.Items["ModFish"].Uses.Single().Method == EncyclopediaMethod.Fishing,
                "Reeling in item and world fish indexes the bonus table with inventory stack bounds in both directions");
            var weighted = new DropTable { m_drops = {
                new DropTable.DropData { m_item = ore.gameObject, m_weight = 9, m_stackMin = 1, m_stackMax = 1 },
                new DropTable.DropData { m_item = metal.gameObject, m_weight = 1, m_stackMin = 1, m_stackMax = 3 } } };
            DropNSpawn.ObjectDropCatalog.Send = visit =>
            {
                visit("RockShell", "destructible", "timeOfDay: night", null, false, new DropTable {
                    m_drops = { new DropTable.DropData { m_item = vein, m_stackMin = 1 } } });
                visit("Log", "treeLog", "", null, false, table);
                visit("Log", "treeLog", "timeOfDay: night", null, false, weighted);
                visit("LooseTreasure", "pickableItem", "", null, true, weighted);
                visit("LooseTreasure", "pickableItem", "timeOfDay: [night]", null, true, table);
                visit("Fish2", "fish.extraDrops", "", null, false, table);
                visit("Fish2", "fish.extraDrops", "timeOfDay: night", null, false, weighted);
                visit("RuinChest", "container", null, false, true, new DropTable());
                visit("RuinChest", "container", null, true, null, table);
                visit("BuildableChest", "container", null, false, true, weighted);
                visit("BuildableChest", "container", null, true, null, table);
            };
            pieces.m_pieces.Add(buildableChest);
            const string deerConditions = "biomes: Meadows\nstates: Tamed";
            bool hasCommonDeerRule = false;
            DropNSpawn.CharacterDropCatalog.Send = visit =>
            {
                visit("Deer", "", hasCommonDeerRule, new() { (drops.m_drops[0], false, false, null) });
                visit("Deer", "biomes:\r\n- Meadows\r\nstates:\r\n- Tamed", hasCommonDeerRule, new() {
                    (new CharacterDrop.Drop { m_prefab = metal.gameObject, m_amountMin = 2, m_amountMax = 8, m_chance = .25f }, false, true, 4),
                    (new CharacterDrop.Drop { m_prefab = coal.gameObject, m_onePerPlayer = true, m_chance = .7f }, true, false, 2) });
            };
            DropNSpawn.CharacterDropCatalog.Revision = 1;
            DropNSpawn.ObjectDropCatalog.Revision = new object();
            Time.realtimeSinceStartup += 2;
            Check(catalog.Refresh(), "A synchronized object rule change invalidates an unchanged registry");
            EncyclopediaDetail.CheckWorldStages(catalog, player, conditional: true);
            var treasure = catalog.Items["LooseTreasure"].Uses.Single(r => r.DropRule.Condition == "");
            Check(treasure.Outputs.Count == 2 && treasure.Outputs[0].Weight / treasure.Outputs[0].TotalWeight == .9f &&
                treasure.Outputs[1].Weight / treasure.Outputs[1].TotalWeight == .1f &&
                catalog.Items["Metal"].Sources.Contains(treasure) && treasure.DropRule.TooltipKey == "drop_custom_base" &&
                catalog.Items["LooseTreasure"].Uses.Single(r => r.DropRule.Condition == "timeOfDay: night").DropRule.TooltipKey == "drop_condition",
                "Replacing the pickable candidate list keeps the weights and does not label the base candidates as common");
            fishBonus = catalog.Items["Fish2"].Uses.Single(r => r.DropRule.Condition == "timeOfDay: night");
            Check(fishBonus.DropRule.TooltipKey == "drop_condition" && fishBonus.Outputs.Count == 2 &&
                catalog.Items["Fish2"].Uses.Single(r => r.DropRule.Condition == "").DropRule.TooltipKey == "drop_original_fallback" &&
                !catalog.Items["RuinChest"].Uses.Any(r => r.Method == EncyclopediaMethod.Loot),
                "Conditional-only fishing identifies its original fallback and empty chest replacements suppress native loot");
            var chestVariants = catalog.Items["BuildableChest"].Uses.Where(r => r.Method == EncyclopediaMethod.Loot).ToList();
            Check(chestVariants.Count == 2 && chestVariants.Single(r => r.PlayerBuilt == true).Outputs[0].Chance == .75f &&
                chestVariants.Single(r => r.PlayerBuilt == true).DropRule.TooltipKey == null &&
                chestVariants.Single(r => r.PlayerBuilt == false).DropRule.TooltipKey == "drop_common" &&
                chestVariants.Single(r => r.PlayerBuilt == false).Outputs[0].Weight == 9f, "Only world chests receive the common rule");
            var deerRoute = catalog.Items["Deer"].Uses.Single(r => r.DropRule.Condition == deerConditions);
            var mixedConditions = new EncyclopediaDropRule("level: 2~3\nlocations:\n  - Crypt\n  - 'Crypt, West'\ninDungeon: true", false, false);
            Check(mixedConditions.Condition == "level: 2~3\nlocations: Crypt, 'Crypt, West'\ninDungeon: true",
                "The tooltip keeps scalar conditions and puts each list of alternatives on one line");
            var reward = deerRoute.Outputs[0];
            Check(deerRoute.DropRule.TooltipKey == "drop_condition" &&
                catalog.Items["Deer"].Uses.Single(r => r.DropRule.Condition == "").DropRule.TooltipKey == "drop_original_fallback" &&
                deerRoute.Outputs.Count == 2 && reward.Chance == .25f &&
                reward.Min == 2 && reward.Max == 4 && reward.LevelMultiplier && !reward.LevelChance && reward.AmountLimit == 4 &&
                deerRoute.Outputs[1].Chance == .7f && deerRoute.Outputs[1].PerPlayer && deerRoute.Outputs[1].LevelChance &&
                catalog.Items["Metal"].Sources.Contains(deerRoute), "Conditional creatures preserve independent probabilities, star policies, caps and reverse links");
            Time.realtimeSinceStartup += 2;
            Check(!catalog.Refresh(), "Equal provider revision values do not repeatedly rebuild the browser");
            hasCommonDeerRule = true;
            DropNSpawn.CharacterDropCatalog.Revision = 2;
            Time.realtimeSinceStartup += 2;
            Check(catalog.Refresh() && catalog.Items["Deer"].Uses.Single(r => r.DropRule.Condition == "").DropRule.TooltipKey == "drop_common" &&
                catalog.Items["Deer"].Uses.Single(r => r.DropRule.Condition == deerConditions).DropRule.TooltipKey == "drop_condition_common",
                "Changing the origin of identical drops updates both the baseline and the conditional tooltip");
            DropNSpawn.CharacterDropCatalog.Revision = null;
            DropNSpawn.ObjectDropCatalog.Revision = null;
            Time.realtimeSinceStartup += 2;
            Check(catalog.Refresh() && catalog.Items["Fish2"].Uses.Single().DropRule.TooltipKey == null &&
                catalog.Items["RuinChest"].Uses.Any(r => r.Method == EncyclopediaMethod.Loot) &&
                catalog.Items["LooseTreasure"].Uses.Single().Output.Id == ore.gameObject.name &&
                catalog.Items["Deer"].Uses.Single(r => r.Method == EncyclopediaMethod.Drop).Outputs.Count == 3,
                "Disabling the provider restores native routes and removes stale conditional links");
            Console.WriteLine("Encyclopedia fishing, optional object/creature drops and live replacement checks passed.");
            Check(EncyclopediaSearch.Words("  sword  @Epic Loot  ").SequenceEqual(new[] { "sword", "@Epic", "Loot" }) &&
                EncyclopediaSearch.Words("@").Single() == "@" && EncyclopediaSearch.Words("").Length == 0,
                "All text in the search field, including @, is treated as a prefab search term");

            var cub = World("Cub", new Character { m_name = "$cub" }, new Growup { m_grownPrefab = deer });
            var adult = World("Adult", new Character { m_name = "$adult" });
            var variant = World("Variant", new Character { m_name = "$variant" });
            var alternativeAdults = new Growup { m_grownPrefab = deer, m_altGrownPrefabs = new()
            {
                new() { m_prefab = adult, m_weight = 1 }, new() { m_prefab = adult, m_weight = 2 },
                new() { m_prefab = variant, m_weight = 1 }, new() { m_prefab = new GameObject("Unindexed"), m_weight = 1 }
            }};
            World("OtherCub", new Character { m_name = "$othercub" }, alternativeAdults);
            var nest = World("Nest");
            nest.transform.Add("spawner").gameObject.Components.Add(new SpawnArea { m_prefabs = new()
            { new() { m_prefab = adult, m_weight = 2 }, new() { m_prefab = variant, m_weight = 6 } } });
            World("Obliterator", new Incinerator { m_defaultResult = coal, m_defaultCost = 10, m_conversions = new()
            {
                new() { m_result = metal, m_resultAmount = 2, m_requirements = new() { new() { m_resItem = ore, m_amount = 3 }, new() { m_resItem = coal, m_amount = 2 } } },
                new() { m_result = metal, m_requireOnlyOneIngredient = true, m_requirements = new() { new() { m_resItem = ore }, new() { m_resItem = coal } } },
                new() { m_result = metal, m_requirements = new() { new() { m_resItem = coal }, new() } }
            } });
            Check(catalog.Refresh(), "Added world prefabs invalidate the index");
            var incinerations = catalog.Items["Obliterator"].Uses.Where(r => r.Method == EncyclopediaMethod.Incinerate).ToList();
            var remainder = incinerations.Single(r => r.RemainingItemCost == 10);
            Check(incinerations.Count == 4 && incinerations.Count(r => r.Inputs.Count == 1) == 2 &&
                incinerations.Single(r => r.Inputs.Count == 2).OutputAmount == 2 && remainder.Inputs.Count == 0 &&
                catalog.Items["Coal"].Sources.Contains(remainder) && !catalog.Items["Ore"].Uses.Contains(remainder),
                "Obliterator alternatives, full requirements and residual conversion are independent");
            var choices = catalog.Items["OtherCub"].Uses.Single(r => r.Method == EncyclopediaMethod.Grow).Outputs;
            Check(catalog.Items[cub.name].Uses.Single().Output.Id == deer.name && choices.Count == 2 &&
                choices.Single(y => y.Item.Id == adult.name) is { Weight: 3f, TotalWeight: 5f }, "Alternative adults replace the default and combine duplicate candidates");
            var spawn = catalog.Items["Nest"].Uses.Single();
            Check(spawn.Method == EncyclopediaMethod.Spawn && catalog.Items[variant.name].Sources.Contains(spawn) &&
                spawn.Outputs.Single(y => y.Item.Id == variant.name) is { Weight: 6f, TotalWeight: 8f } &&
                !EncyclopediaCatalog.CanShowRelation(player, spawn, true), "Child generator links use its real weights and respect discovery");
            Console.WriteLine("Codex search terms, incineration, creature growth and weighted spawner routes passed.");

            var originalChest = World("piece_chest_barrel", new Piece());
            var storeChest = World("piece_chest_barrel_blueprint_store_price", new Piece());
            scene.Registered.Add(storeChest.name, storeChest);
            scene.m_nonNetViewPrefabs.Add(storeChest);
            var blueprint = new GameObject("Homestead_Blueprint_Cabin");
            blueprint.Components.Add(new Piece { m_resources = new[] { new Piece.Requirement { m_resItem = metal, m_amount = 1 } } });
            pieces.m_pieces.Add(blueprint);
            var excludedDrop = Register("OptedOutItem").gameObject;
            Check(catalog.Refresh() && catalog.Items.ContainsKey(storeChest.name) && catalog.Items.ContainsKey(excludedDrop.name) &&
                catalog.Items["Metal"].Uses.Any(r => r.Output.Prefab == blueprint), "New prefabs participate in the catalog before opting out");
            EncyclopediaCatalog.ExcludePrefab(storeChest);
            EncyclopediaCatalog.ExcludePrefab(blueprint);
            EncyclopediaCatalog.ExcludePrefab(excludedDrop);
            Check(catalog.Refresh() && !catalog.Items.ContainsKey(storeChest.name) && !catalog.Items.ContainsKey(blueprint.name) &&
                !catalog.Items.ContainsKey(excludedDrop.name) && !catalog.Items["Metal"].Uses.Any(r => r.Output.Prefab == blueprint) &&
                catalog.Items[originalChest.name].Prefab == originalChest && scene.GetPrefab(storeChest.name) == storeChest &&
                pieces.m_pieces.Contains(blueprint), "Opt-outs remove entries and reverse links while preserving the game registries and original chest");
            EncyclopediaCatalog.ExcludePrefab(blueprint);
            Time.realtimeSinceStartup += 2;
            Check(!catalog.Refresh(), "Repeated exclusions and unchanged hammer tables must not rebuild the catalog");
            var replacement = World(blueprint.name, new Piece());
            Check(catalog.Refresh() && catalog.Items[blueprint.name].Prefab == replacement &&
                catalog.Items[blueprint.name].Kind == EncyclopediaKind.World, "An opt-out belongs to its prefab instance, not to a reused name");
            Console.WriteLine("Codex prefab exclusions across registry, hammer and recipe paths passed.");
            var defaults = CodexFiles.ReadBlacklist(DefaultCodexYaml);
            Check(defaults.Count == 76 && defaults.Count(id => id.StartsWith("FW_", StringComparison.Ordinal)) == 25 &&
                defaults.Count(id => id.StartsWith("SP_", StringComparison.Ordinal)) == 28 && defaults.All(id => !id.Contains('*')),
                "The default blacklist lists 76 exact prefab IDs, including 25 FW and 28 SP equipment prefabs");
            Check(new[] { "IceShoes", "IceSkates", "ShieldKnight", "ShieldIronSquare", "DvergerArbalest_shoot",
                    "CapeTest", "DvergerTest", "Rock_destructible_test", "FW_SwordBlackmetal", "SP_ArmorDress1" }
                .All(defaults.Contains), "The defaults hide the selected equipment, NPC attacks and test prefabs");
            Check(defaults.Contains("TheHive") && defaults.Contains("Hive") &&
                !defaults.Contains("TrainingDummy") && !defaults.Contains("TrophyDraugrFem"),
                "The defaults hide both hive prefabs and allow TrainingDummy and TrophyDraugrFem");
            Check(!defaults.Overlaps(new[] { "IronOre", "FirTree_oldLog", "Player", "DvergerStaffSupport",
                    "fallenvalkyrie_screech", "fallenvalkyrie_swoopattack", "fallenvalkyrie_wingspin" }),
                "The defaults preserve iron ore and old log routes and omit prefabs that the Codex already skips");
            var hideOre = CodexFiles.ReadBlacklist("Blacklist: [Ore, Coal, Nest, Ore]");
            Check(hideOre.Count == 3 && !hideOre.Contains("ore"), "The blacklist matches exact prefab IDs");
            EncyclopediaCatalog.SetBlacklist(hideOre);
            Check(catalog.Refresh() && !catalog.Items.ContainsKey("Ore") && !catalog.Items.ContainsKey("Nest"),
                "A local blacklist change hides item and world prefabs in the browser");
            var exportCatalog = EncyclopediaCatalog.CreateForExport();
            Check(exportCatalog.Refresh() && exportCatalog.Items["Ore"].Prefab == ore.gameObject &&
                exportCatalog.Items["Nest"].Kind == EncyclopediaKind.World &&
                !exportCatalog.Items.ContainsKey(excludedDrop.name) && !exportCatalog.Items.ContainsKey(storeChest.name),
                "The catalog shared by YAML and icon exports includes blacklisted prefabs and respects producer opt-outs");
            Check(!catalog.Refresh() && !catalog.Items.ContainsKey("Ore") && !catalog.Items.ContainsKey("Nest"),
                "Preparing an export keeps the active browser index filtered");
            var visibleDrop = catalog.Items["Fish2"].Uses.Single(r => r.Method == EncyclopediaMethod.Fishing).Outputs.Single();
            Check(visibleDrop.Item.Id == "Metal" && visibleDrop.Weight == 1f && visibleDrop.TotalWeight == 4f &&
                !catalog.Items["Metal"].Sources.Any(r => r.Inputs.Any(i => i.Item.Id == "Ore")),
                "A hidden drop leaves the other reward and the original draw weights intact");
            try { EncyclopediaCatalog.SetBlacklist(CodexFiles.ReadBlacklist("Blacklist: Ore")); throw new Exception("Invalid blacklist accepted"); }
            catch (InvalidDataException) { }
            EncyclopediaCatalog.SetBlacklist(CodexFiles.ReadBlacklist("Blacklist: [Nest, Coal, Ore]"));
            Check(!catalog.Refresh() && !catalog.Items.ContainsKey("Ore"), "Invalid edits and equivalent edits retain the current index");
            EncyclopediaCatalog.SetBlacklistEnabled(false);
            Check(catalog.Refresh() && catalog.Items.ContainsKey("Ore") && !catalog.Items.ContainsKey(storeChest.name) &&
                catalog.Items["Metal"].Sources.Any(r => r.Inputs.Any(i => i.Item.Id == "Ore")),
                "Disabling the local blacklist restores entries and their routes while producer exclusions stay active");
            EncyclopediaCatalog.SetBlacklist(CodexFiles.ReadBlacklist("Blacklist: [Metal]"));
            Check(!catalog.Refresh() && catalog.Items.ContainsKey("Metal"), "Edits to a disabled blacklist leave the active index intact");
            EncyclopediaCatalog.SetBlacklistEnabled(true);
            Check(catalog.Refresh() && !catalog.Items.ContainsKey("Metal") && catalog.Items.ContainsKey("Ore"),
                "Re-enabling the blacklist applies edits made while it was disabled");
            Check(!exportCatalog.Refresh() && exportCatalog.Items.ContainsKey("Metal") && exportCatalog.Items.ContainsKey("Ore"),
                "Changing the browser blacklist or its toggle keeps an existing export snapshot valid");
            EncyclopediaCatalog.SetBlacklist(CodexFiles.ReadBlacklist("Blacklist: []"));
            Check(catalog.Refresh() && catalog.Items.ContainsKey("Ore") && !catalog.Items.ContainsKey(storeChest.name),
                "Clearing the file restores items without clearing a producer's opt-out");
            EncyclopediaCatalog.ExcludePrefab(originalChest);
            Check(exportCatalog.Refresh() && !exportCatalog.Items.ContainsKey(originalChest.name),
                "A producer opt-out invalidates an export snapshot");
            var referenceEntries = new[] { ("Items", "Misc", "null"), ("Items", "Misc", "#hash: name"), ("World", "", "my: 'rock'") };
            string reference = CodexFiles.Reference(referenceEntries);
            var document = new YamlDotNet.RepresentationModel.YamlStream();
            document.Load(new StringReader(reference));
            var root = document.Documents.Single().RootNode;
            Check(root["Items"]["Misc"][0].ToString() == "#hash: name" && root["Items"]["Misc"][1].ToString() == "null" &&
                root["World"][0].ToString() == "my: 'rock'" && reference == CodexFiles.Reference(referenceEntries.Reverse()),
                "Reference exports round-trip exact prefab IDs in a stable order");
            var safeNames = new CodexFiles.FileNames();
            string[] names = new[] { "Iron", "iron", "../Iron", "CON.txt", ".", "a/b", "a:b", "a_b", "x." }.Select(safeNames.For).ToArray();
            Check(names[0] == "Iron" && names.Distinct(StringComparer.OrdinalIgnoreCase).Count() == names.Length &&
                safeNames.For("iron") == names[1] && names.All(n => n == Path.GetFileName(n) && n.Length > 0 && !n.EndsWith('.')) &&
                !names[3].StartsWith("CON.", StringComparison.OrdinalIgnoreCase), "Icon path components preserve safe IDs and separate aliases");
            var laterExport = new CodexFiles.FileNames(names);
            Check(laterExport.For("iron") == names[1] && laterExport.For("Iron") == names[0] &&
                laterExport.For("a:b") == names[6], "A filtered re-export cannot overwrite another prefab that differs only in case");
            Console.WriteLine("Codex blacklist reload, drop weights, YAML reference and icon export name checks passed.");

            var raspberry = Register("Raspberry");
            Register("GW_SeedRaspberry");
            World("RaspberryBush", new Pickable { m_itemPrefab = raspberry.gameObject });
            Check(catalog.Refresh() && catalog.Items["GW_SeedRaspberry"].Sources.Count == 0,
                "Registering a seed item alone must not imply a harvest source");
            int visits = 0;
            Groundwork.CultivationSeedCatalog.Send = visit =>
            {
                visits++;
                visit("RaspberryBush", "GW_SeedRaspberry", .01f, .0025f, 2f, false);
            };
            void ChangeSeedRules()
            {
                Groundwork.CultivationSeedCatalog.Revision = new object();
                Time.realtimeSinceStartup += 2;
                Check(catalog.Refresh(), "A seed rule revision must update the current Codex");
            }
            ChangeSeedRules();
            var seedRoute = catalog.Items["GW_SeedRaspberry"].Sources.Single();
            var bushPage = catalog.Items["RaspberryBush"];
            Check(seedRoute.Method == EncyclopediaMethod.Harvest && seedRoute.Inputs.Single() == (bushPage, 1) &&
                seedRoute.Outputs.Single() is { Min: 1, Max: 1 } && bushPage.Uses.Contains(seedRoute) &&
                bushPage.Uses.Single(r => r.Output.Id == "Raspberry").SeedDrop == null &&
                seedRoute.SeedDrop is { WildChance: .01f, PlantedChance: .0025f, WildChanceAt100: .02f,
                    PlantedChanceAt100: .005f, RequiresCuttings: false },
                "The additional seed roll must link both ways and retain independent wild/planted odds beside the ordinary fruit");
            Time.realtimeSinceStartup += 2;
            Check(!catalog.Refresh() && visits == 1, "Polling an unchanged seed revision must reuse the indexed routes");
            profile.Id = player.Id;
            profile.m_playerStats[0].m_pickableStats["Raspberry"] = 1;
            Check(!EncyclopediaCatalog.CanShowRelation(player, seedRoute, true),
                "Having picked the bush must not reveal an undiscovered seed in known-only mode");
            player.KnownMaterials.Add("$GW_SeedRaspberry");
            Check(EncyclopediaCatalog.CanShowRelation(player, seedRoute, true),
                "A player who has discovered both endpoints can see the seed route");
            EncyclopediaDetail.CheckSeedRouteDisplay(player, seedRoute);
            Groundwork.CultivationSeedCatalog.Send = visit => visit("RaspberryBush", "GW_SeedRaspberry", .8f, 0f, 2f, true);
            ChangeSeedRules();
            Check(catalog.Items["GW_SeedRaspberry"].Sources.Single().SeedDrop is
                { WildChanceAt100: 1f, PlantedChanceAt100: 0f, RequiresCuttings: true },
                "Live rule changes replace the old odds, preserve zero chance and expose the Cuttings requirement");
            Groundwork.CultivationSeedCatalog.Send = visit => visit("RaspberryBush", "GW_SeedRaspberry", 0f, 0f, 2f, true);
            ChangeSeedRules();
            Check(catalog.Items["GW_SeedRaspberry"].Sources.Count == 0 &&
                catalog.Items["RaspberryBush"].Uses.Single().Output.Id == "Raspberry",
                "Zero odds must remove the seed from both directions and preserve normal harvests");
            Groundwork.CultivationSeedCatalog.Send = visit =>
            {
                visit("RaspberryBush", "GW_SeedRaspberry", .1f, .2f, 2f, false);
                throw new InvalidOperationException("Fixture provider interrupted");
            };
            Log.ExpectedWarning = "Fixture provider interrupted";
            try { ChangeSeedRules(); }
            finally { Log.ExpectedWarning = null; }
            Check(catalog.Items["GW_SeedRaspberry"].Sources.Count == 0 &&
                catalog.Items["RaspberryBush"].Uses.Single().Output.Id == "Raspberry",
                "An interrupted provider must not publish a partial seed route or lose the native harvest");
            Console.WriteLine("Groundwork harvest seed routes, live revisions, knowledge filtering and failure isolation passed.");
            Console.WriteLine("Encyclopedia catalog, route and knowledge checks passed.");
        }
    }
}

internal sealed class ZNetScene
{
    public static ZNetScene? instance;
    public List<GameObject> m_prefabs = new(), m_nonNetViewPrefabs = new();
    public Dictionary<string, GameObject> Registered = new();
    public List<string> GetPrefabNames() => Registered.Keys.ToList();
    public GameObject GetPrefab(string name) => Registered[name];
}
public sealed class PieceTable { public List<GameObject> m_pieces = new(); }
public sealed class Trader : Component
{
    public string m_name = "";
    public List<TradeItem> m_items = new();
    public sealed class TradeItem
    {
        public ItemDrop? m_prefab;
        public int m_stack = 1, m_price;
        public string m_requiredGlobalKey = "", m_buyKey = "";
    }
}
public sealed class ZoneSystem
{
    public static ZoneSystem instance = new();
    public HashSet<string> Keys = new();
    public bool GetGlobalKey(string key) => Keys.Contains(key);
}
public sealed class StoreGui { public static StoreGui? instance; public ItemDrop? m_coinPrefab; }
public class Character : Component { public string m_name = ""; }
public class SpawnArea : Component
{
    public sealed class SpawnData { public GameObject? m_prefab; public float m_weight; }
    public List<SpawnData> m_prefabs = new();
}
public class Growup : Component
{
    public sealed class GrownEntry { public GameObject? m_prefab; public float m_weight = 1f; }
    public GameObject? m_grownPrefab;
    public List<GrownEntry>? m_altGrownPrefabs;
}
public class Incinerator : Component
{
    public sealed class Requirement { public ItemDrop? m_resItem; public int m_amount = 1; }
    public sealed class IncineratorConversion
    {
        public List<Requirement> m_requirements = new();
        public ItemDrop? m_result;
        public int m_resultAmount = 1;
        public bool m_requireOnlyOneIngredient;
    }
    public int m_defaultCost;
    public ItemDrop? m_defaultResult;
    public List<IncineratorConversion> m_conversions = new();
}
public class CharacterDrop : Component
{
    public class Drop
    {
        public GameObject? m_prefab;
        public int m_amountMin = 1, m_amountMax = 1;
        public float m_chance = 1f;
        public bool m_onePerPlayer, m_levelMultiplier = true, m_levelMultiplierNotAmount;
    }
    public List<Drop> m_drops = new();
}
public class DropTable
{
    public struct DropData { public GameObject m_item; public float m_weight; public int m_stackMin, m_stackMax; public bool m_dontScale; }
    public List<DropData> m_drops = new();
    public float m_dropChance = 1f;
    public int m_dropMin = 1, m_dropMax = 1;
    public bool m_oneOfEach;
}
public class Pickable : Component { public GameObject? m_itemPrefab; public string m_overrideName = ""; public int m_amount = 1; public DropTable? m_extraDrops; }
public class Fish : Component { public string m_name = ""; public DropTable? m_extraDrops; }
namespace BepInEx.Bootstrap
{
    internal sealed class PluginInfo
    {
        internal object Instance => this;
        internal BepInEx.BepInPlugin Metadata { get; init; } = new("test-plugin");
    }
    internal static class Chainloader
    {
        internal static Dictionary<string, PluginInfo> PluginInfos = new() { ["sighsorry.DropNSpawn"] = new(), ["sighsorry.Groundwork"] = new() };
    }
}
namespace DataForge
{
    public enum Domain { Items, Recipes }
    public sealed record Change(Domain Domain);
    public static class DataForgeApi
    {
        public static event Action<Change>? Changed;
        internal static void Notify(Domain domain) => Changed?.Invoke(new Change(domain));
    }
}
namespace Groundwork
{
    public static class CultivationSeedCatalog
    {
        internal static object? Revision;
        internal static Action<Action<string, string, float, float, float, bool>>? Send;
        public static object? GetRevision() => Revision;
        public static void VisitHarvestSeeds(Action<string, string, float, float, float, bool> visit) => Send?.Invoke(visit);
    }
}
namespace DropNSpawn
{
    public static class ObjectDropCatalog
    {
        internal static object? Revision;
        internal static Action<Action<string, string, string?, bool?, bool?, DropTable>>? Send;
        public static object? GetRevision() => Revision;
        public static void VisitDropsWithRuleInfo(Action<string, string, string?, bool?, bool?, DropTable> visit) => Send?.Invoke(visit);
    }
    public static class CharacterDropCatalog
    {
        internal static int? Revision;
        internal static Action<Action<string, string?, bool?, List<(CharacterDrop.Drop, bool, bool, int?)>>>? Send;
        public static object? GetRevision() => Revision;
        public static void VisitDropsWithRuleInfo(Action<string, string?, bool?, List<(CharacterDrop.Drop, bool, bool, int?)>> visit) => Send?.Invoke(visit);
    }
}
public class Plant : Component { public string m_name = ""; public GameObject[]? m_grownPrefabs; }
public class PickableItem : Component
{
    public struct RandomItem { public ItemDrop? m_itemPrefab; public int m_stackMin, m_stackMax; }
    public ItemDrop? m_itemPrefab; public int m_stack; public RandomItem[] m_randomItemPrefabs = Array.Empty<RandomItem>();
}
public class HoverText : Component { public string m_text = ""; }
public class MineRock : Component { public string m_name = ""; public DropTable? m_dropItems; }
public class MineRock5 : Component { public string m_name = ""; public DropTable? m_dropItems; }
public class DropOnDestroyed : Component { public DropTable? m_dropWhenDestroyed; }
public class Destructible : Component { public GameObject? m_spawnWhenDestroyed; }
public class TreeBase : Component { public DropTable? m_dropWhenDestroyed; public GameObject? m_logPrefab, m_stubPrefab; }
public class TreeLog : Component { public DropTable? m_dropWhenDestroyed; public GameObject? m_subLogPrefab; public Transform[]? m_subLogPoints; }
public class CraftingStation : Component { public string m_name = ""; }
public class CookingStation : Component
{
    public class ItemConversion { public ItemDrop? m_from, m_to; }
    public List<ItemConversion> m_conversion = new();
    public string m_name = "";
}
public class Smelter : Component
{
    public class ItemConversion { public ItemDrop? m_from, m_to; }
    public List<ItemConversion> m_conversion = new();
    public string m_name = "";
    public ItemDrop? m_fuelItem;
    public int m_maxFuel, m_fuelPerProduct;
}
public class Fermenter : Component
{
    public class ItemConversion { public ItemDrop? m_from, m_to; public int m_producedItems; }
    public List<ItemConversion> m_conversion = new();
    public string m_name = "";
}
namespace UnityEngine
{
    public class Sprite { }
    public class Component { public GameObject gameObject = null!; }
    public static class Mathf { public static int CeilToInt(float value) => (int)Math.Ceiling(value); }
}
