using UnityEngine;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    internal static void TestEncyclopediaDetailRoutes() => EncyclopediaDetail.CheckRouteLayout();

    private sealed partial class EncyclopediaDetail
    {
        private EncyclopediaDetail(Comparison<EncyclopediaItem> compareItems, Func<EncyclopediaItem, int>? groups = null,
            Func<EncyclopediaItem, EncyclopediaItem, SortDividerMode, bool>? differentSortSection = null)
        {
            _compareItems = compareItems;
            _outputGroups = groups ?? (_ => 0);
            _differentSortSection = differentSortSection ?? ((_, _, _) => false);
        }

        internal static void CheckDropDisplay(EncyclopediaRelation chest, EncyclopediaRelation fixedHarvest,
            EncyclopediaRelation bonusHarvest, EncyclopediaRelation creature)
        {
            var player = new Player();
            var view = new EncyclopediaDetail((a, b) => 0) { _knownOnly = true };
            RouteCell[] Cells(EncyclopediaRelation relation)
            {
                view._cells.Clear();
                view.AppendRoute(player, relation);
                return view._cells.OfType<RouteCell>().ToArray();
            }
            static void Check(bool ok, string message) { if (!ok) throw new Exception(message); }

            player.KnownMaterials.Add(fixedHarvest.Output.NameToken);
            var guaranteed = Cells(fixedHarvest);
            Check(guaranteed.Length == 3 && guaranteed[1].Yield == null && guaranteed[2].OutputChance == null &&
                !EncyclopediaCatalog.CanShowItem(player, bonusHarvest.Output, true),
                "A visible fixed harvest must not disclose a hidden bonus table or take its odds.");
            player.KnownMaterials.Add(chest.Output.NameToken);
            var bonus = Cells(bonusHarvest);
            Check(bonus.Length == 3 && bonus[1].Yield is { RollMin: 1, RollMax: 2, Chance: .75f, UniqueRolls: true } &&
                bonus[2].Item == chest.Output && bonus[2].OutputChance == .25f,
                "Only the bonus row shows the table gate, draw count and bonus item's first-draw probability.");
            var hiddenSibling = Cells(chest);
            Check(hiddenSibling.Length == 3 && hiddenSibling[2].OutputChance == .25f,
                "Hiding the other chest item must not raise the first item's chance from 25% to 100%.");
            view._knownOnly = false;
            var all = Cells(chest);
            Check(all[2].OutputChance == .25f && all[3].OutputChance == .75f &&
                all[2].Min == 2 && all[2].Max == 4 && all[3].Min == 1 && all[3].Max == 1,
                "Each chest choice shows its own draw probability and stack bounds.");
            var drops = Cells(creature);
            Check(drops[1].Yield == null && drops[2].OutputChance == 1f && drops[3].OutputChance == .2f,
                "Independent creature drops keep the guaranteed and 20% rates without a shared draw pool.");
            Console.WriteLine("Encyclopedia drop display: table gates, draws, stack ranges, independent chances and masked results passed.");
        }

        internal static void CheckSeedRouteDisplay(Player player, EncyclopediaRelation seed)
        {
            var view = new EncyclopediaDetail((a, b) => 0) { _knownOnly = true };
            view.AppendRoute(player, seed);
            var cells = view._cells.OfType<RouteCell>().ToArray();
            if (cells.Length != 3 || cells[0].Item != seed.Inputs[0].Item || !cells[1].Process ||
                cells[2].Item != seed.Output || cells[2].OutputChance != null)
                throw new Exception("A conditional seed harvest must show the bush, harvest arrow and seed without a fixed chance badge");
        }

        internal static void CheckWorldStages(EncyclopediaCatalog catalog, Player player, bool conditional)
        {
            static void Check(bool ok, string message) { if (!ok) throw new Exception(message); }
            var items = catalog.Items;
            var view = new EncyclopediaDetail((a, b) => string.CompareOrdinal(a.Id, b.Id));
            IEnumerable<RouteCell> Cells() => view._cells.OfType<RouteCell>();
            EncyclopediaRelation[] Events() => Cells().Where(c => c.Process).Select(c => c.Relation).ToArray();
            EncyclopediaRelation[] Open(string prefab)
            {
                view._item = items[prefab];
                view.SelectedUse = null;
                view.RefreshRelations(player, true);
                Check(view.HeaderButtonCount == 1 && view.HeaderKey(0) == null && view.SelectedUse == null,
                    $"{prefab} must expose a single no-facility group for its direct relationships.");
                return Events();
            }
            static string InputId(EncyclopediaRelation row) => row.Inputs.Single().Item.Id;

            foreach (string id in new[] { "Vein", "LooseRock" })
            {
                var rock = items[id];
                var events = Open(id);
                Check(events.SequenceEqual(new[] { rock.Sources.Single(), rock.Uses.Single() }) &&
                      events[0].Method == EncyclopediaMethod.Destroy && events[1].Method == EncyclopediaMethod.Mine &&
                      (!conditional || id != "Vein" || events[0].DropRule.Condition == "timeOfDay: night"),
                    $"Both a destruction replacement and a regular drop show acquisition before mining ({id}).");
            }

            var berry = Open("Berry");
            Check(berry.Length == 3 && berry[0].Method == EncyclopediaMethod.Grow &&
                  berry.Skip(1).All(r => InputId(r) == "Berry" && r.Method == EncyclopediaMethod.Harvest),
                "A grown bush exposes its growth source, guaranteed harvest and bonus draw on one button.");

            var tree = Open("Tree");
            Check(tree.Select(InputId).SequenceEqual(new[] { "Seedling", "Tree", "Tree" }) &&
                  tree[0].Method == EncyclopediaMethod.Grow && tree.Skip(1).All(r => r.Method == EncyclopediaMethod.Fell) &&
                  !Cells().Any(c => c.Item == items["Log"]),
                "The tree shows its growth source and immediate felling event, up to the first trunk and stump.");
            var fellingArrows = Cells().Where(c => c.Process && c.Relation.Method == EncyclopediaMethod.Fell).ToArray();
            var spawn = fellingArrows.Single(c => c.Yield == null).Relation;
            var drop = fellingArrows.Single(c => c.Yield != null);
            var spawns = Cells().Where(c => c.Relation == spawn && c.Yield != null).ToArray();
            Check(drop.Yield is { Chance: .75f, RollMin: 1, RollMax: 2 } &&
                  spawns.Select(c => c.Item).SequenceEqual(new[] { items["Trunk"], items["Stump"] }) &&
                  spawns.All(c => c.Min == 1 && c.Max == 1 && c.OutputChance == null),
                "One guaranteed trunk and stump have their own process arrow apart from the probabilistic drop table.");
            Check(!view.RefreshRelations(player, false), "An unchanged tree detail reuses its visible direct routes.");

            var wildTree = Open("WildTree");
            Check(wildTree.Length == 2 && wildTree.All(r => InputId(r) == "WildTree") &&
                  wildTree.Any(r => r.Method == EncyclopediaMethod.Fell && r.Output == items["Trunk"]) &&
                  wildTree.Any(r => r.Method == EncyclopediaMethod.Destroy),
                "A use-only wild tree combines its own felling and destruction events without pulling in child drops.");
            var trunk = Open("Trunk");
            Check(trunk.Select(InputId).SequenceEqual(new[] { "Tree", "WildTree", "Trunk" }) &&
                  trunk[2].Outputs.Single() is { Item.Id: "Log", Min: 2, Max: 2 },
                "Both parent trees appear before the trunk's immediate split into two logs.");
            var log = Open("Log");
            var logUses = log.Skip(1).ToArray();
            Check(log[0] == trunk[2] && logUses.Length == (conditional ? 2 : 1) &&
                  logUses.ToHashSet().SetEquals(items["Log"].Uses) &&
                  logUses.Any(r => r.Outputs[0] is { Chance: .75f, RollMin: 1, RollMax: 2 }) &&
                  (!conditional || logUses.Any(r => r.DropRule.Condition == "timeOfDay: night" && r.Outputs[0].Weight == 9)),
                "A log shows its parent split and per-log drops, including each conditional variant with its original odds.");
            var stump = Open("Stump");
            Check(stump.Length == 2 && stump[0] == spawn && stump[1] == items["Stump"].Uses.Single() &&
                  stump[1].Method == EncyclopediaMethod.Destroy,
                "The stump shows its originating tree followed by the stump's own drops.");

            var discovering = new Player();
            discovering.KnownMaterials.Add("$Metal");
            discovering.KnownRecipes.UnionWith(new[] { "$tree", "$log", "$stump", "$vein" });
            view._knownOnly = true;
            view._item = items["Tree"];
            view.RefreshRelations(discovering, true);
            Check(Events().ToHashSet().SetEquals(new[] { drop.Relation, spawn }) && Cells().Any(c => c.Item == items["Stump"]) &&
                  !Cells().Any(c => c.Item == items["Trunk"] || c.Item == items["Log"]),
                "Known-only hides an undiscovered growth source and trunk while preserving the visible stump.");
            discovering.KnownRecipes.Add("$trunk");
            Check(view.RefreshRelations(discovering, false) && Cells().Any(c => c.Item == items["Trunk"]) &&
                  !Cells().Any(c => c.Item == items["Log"]),
                "Discovering a trunk adds it to the open tree detail without including the trunk's downstream split.");
            view._item = items["Vein"];
            view.RefreshRelations(discovering, true);
            Check(view.HeaderButtonCount == 1 && view.SelectedUse == null && Events().Single().Method == EncyclopediaMethod.Mine,
                "An undiscovered parent leaves mining as the only visible event.");
            discovering.KnownRecipes.Add("$shell");
            Check(view.RefreshRelations(discovering, false) && view.HeaderButtonCount == 1 && view.SelectedUse == null &&
                  Events().Select(r => r.Method).SequenceEqual(new[] { EncyclopediaMethod.Destroy, EncyclopediaMethod.Mine }),
                "Discovering the parent adds the destruction event above mining on the same button.");
        }

        internal static void CheckRouteLayout()
        {
            static void Check(bool condition, string message)
            {
                if (!condition) throw new Exception(message);
            }
            static EncyclopediaItem Entry(string id, EncyclopediaKind kind = EncyclopediaKind.Item)
                => new(new GameObject(id), kind, "$" + id);

            var player = new Player();
            var source = Entry("Input");
            var station = Entry("Forge", EncyclopediaKind.Piece);
            var table = Entry("Table", EncyclopediaKind.Piece);
            var drops = Enumerable.Range(1, 17).Select(i => new EncyclopediaYield(Entry("Drop" + i), i, i + 1)).ToList();
            var grouped = new EncyclopediaRelation(EncyclopediaMethod.Drop, drops,
                new[] { (source, 1) }, station);
            var ingredients = Enumerable.Range(0, 7).Select(i => (Entry("Resource" + i), i + 1)).ToArray();
            var recipe = new EncyclopediaRelation(EncyclopediaMethod.Craft, new[] { drops[0] }, ingredients, table);
            drops[0].Item.Sources.AddRange(new[] { grouped, recipe });
            source.Uses.Add(grouped);
            bool descending = false;
            int comparisons = 0;
            var view = new EncyclopediaDetail((left, right) =>
            {
                comparisons++;
                return descending ? string.CompareOrdinal(right.Id, left.Id) : string.CompareOrdinal(left.Id, right.Id);
            }) { _item = drops[0].Item };
            Check(view.RefreshRelations(player, true) && view.HeaderButtonCount == 2 && view.HeaderGroup(0) == grouped &&
                view.HeaderGroup(1) == recipe && view.SelectedUse == grouped.UseKey && view._cells.Count == 24 &&
                view._cells[18]?.Yield == drops[16] && view._cells[23] == null,
                "The drop facility shows all 17 wrapped results, with another button for the crafting station.");
            view.SelectedUse = recipe.UseKey;
            view.RefreshRelations(player, true);
            Check(view._cells.Count == 16 && view._cells[0]?.Item == ingredients[0].Item1 && view._cells[6]?.Item == ingredients[6].Item1 &&
                view._cells[7] == null && view._cells[8]?.Item == table && view._cells[9]?.Yield == drops[0],
                "A long recipe keeps its station and result together on the next row.");
            Check(view.VisibleRouteDividers(0, SortDividerMode.On) == (0UL, 0UL), "A lone wrapped recipe has no internal or trailing divider.");
            int firstSort = comparisons;
            Check(!view.RefreshRelations(player, false) && comparisons == firstSort,
                "Unchanged routes must reuse the prepared cells and their existing order.");
            var fromStation = new EncyclopediaRelation(EncyclopediaMethod.Craft, new[] { drops[0] },
                Array.Empty<(EncyclopediaItem, int)>(), table);
            drops[0].Item.Sources.Add(fromStation);
            view.RefreshRelations(player, true);
            Check(view._cells[0]?.Relation == recipe, "Acquisitions sort by their input.");
            Check(view.VisibleRouteDividers(0, SortDividerMode.On) == (1UL << 2, 0UL), "Two recipes with the same output split after the wrapped one.");
            descending = true;
            view.RefreshRelations(player, true);
            Check(view._cells[0]?.Relation == fromStation, "Acquisition without another input must order by station.");
            Check(view.VisibleRouteDividers(0, SortDividerMode.On) == (0UL, 0UL), "Reordering the wrapped recipe to the end removes its divider.");
            descending = false;

            view._item = source;
            view._knownOnly = true;
            player.KnownMaterials.UnionWith(new[] { source.NameToken, drops[0].Item.NameToken });
            view.RefreshRelations(player, true);
            Check(view.SelectedUse == null && view._orderedGroups.Count == 0 && view._cells.Count == 0,
                "An undiscovered station must not expose its routes.");
            player.KnownRecipes.Add(station.NameToken);
            Check(view.RefreshRelations(player, false) && view.SelectedUse == grouped.UseKey &&
                view.HeaderButtonCount == 1 && view.HeaderGroup(0) == grouped,
                "With no acquisition rows the first discovered use opens directly.");
            view.SelectedUse = grouped.UseKey;
            Check(view.RefreshRelations(player, true) && view._cells.Count == 8 &&
                view._cells[2]?.Item == drops[0].Item && view._cells[3] == null,
                "Hidden sibling results must never be exposed when arriving through Uses.");
            var incoming = new EncyclopediaRelation(EncyclopediaMethod.Craft, new[] { new EncyclopediaYield(source, 1, 1) },
                Array.Empty<(EncyclopediaItem, int)>(), table);
            source.Sources.Add(incoming);
            player.KnownRecipes.Add(table.NameToken);
            Check(view.RefreshRelations(player, false) && view.HeaderGroup(0) == incoming && view.HeaderGroup(1) == grouped &&
                view.SelectedUse == grouped.UseKey, "Adding a visible acquisition station preserves the selected use.");
            view.SelectedUse = incoming.UseKey;
            view.RefreshRelations(player, true);
            Check(view._cells[0]?.Relation == incoming, "The station opens its accessible acquisition routes.");
            player.KnownRecipes.Remove(table.NameToken);
            Check(view.RefreshRelations(player, false) && view.HeaderButtonCount == 1 && view.HeaderGroup(0) == grouped &&
                view._cells[0]?.Relation == grouped, "Revoking the last acquisition returns to an accessible use.");
            view.SelectedUse = grouped.UseKey;
            view.RefreshRelations(player, true);
            player.KnownMaterials.Add(drops[6].Item.NameToken);
            Check(view.RefreshRelations(player, false) && view._cells[1]?.Item == station && view._cells[3]?.Yield == drops[6],
                "A newly discovered result or station must appear even if the visible relation count is unchanged.");
            player.KnownMaterials.Remove(drops[0].Item.NameToken);
            Check(view.RefreshRelations(player, false) && view._cells[2]?.Yield == drops[6] && view._cells[3] == null,
                "Revoked sibling discovery must remove the old icon.");
            for (int i = 0; i < 9; i++)
                source.Uses.Add(new EncyclopediaRelation(grouped.Method, grouped.Outputs, grouped.Inputs, station));
            view.RefreshRelations(player, true);
            Check(view._cells.Count == 80 && view.LastRow == 2,
                "Ten physical rows must leave exactly two more rows below an eight-row window.");
            Check(view.VisibleRouteDividers(0, SortDividerMode.On) == (0UL, 0UL), "Filtered drops that fit on a single row need no dividers.");
            view._knownOnly = false;
            view.RefreshRelations(player, true);
            Check(view.VisibleRouteDividers(0, SortDividerMode.On) == (0b01001000UL, 0UL) &&
                view.VisibleRouteDividers(2, SortDividerMode.On) == (0b10010010UL, 0UL),
                "Each three-row drop list has one divider before the next list, including when scrolling inside a list.");
            view._knownOnly = true;
            view.RefreshRelations(player, true);
            int anchor = view.EndpointAtRow(2);
            view.Columns = 4;
            view.BuildCells(player);
            Check(view.RowAtEndpoint(anchor) == 2 && view.VisibleCells == 16 && view.LastRow == 6,
                "Zoom must preserve the first endpoint across changed row padding and use a square viewport.");
            view.Columns = 8;
            view.BuildCells(player);
            var other = Entry("Drop4Only");
            player.KnownMaterials.Add(other.NameToken);
            var second = new EncyclopediaRelation(EncyclopediaMethod.Drop, new[] { new EncyclopediaYield(other, 1, 1) },
                new[] { (source, 1) });
            source.Uses.Add(second);
            view.RefreshRelations(player, true);
            Check(view._orderedGroups.Count == 2 && view._cells[0]?.Relation == grouped,
                "A route without a facility must not be mixed into a station-filtered use.");
            view.SelectedUse = second.UseKey;
            view.RefreshRelations(player, true);
            Check(view.SelectedUse == null && view.HeaderKey(0) == null && view._cells[0]?.Relation == second,
                "The no-facility button opens stationless uses even when there is no matching acquisition.");
            CheckBuildFilters();
            CheckBuildableStation();
            CheckMixedStation();
            Console.WriteLine("Encyclopedia detail row wrapping, station filtering, counterpart sorting and visibility checks passed.");
            CheckUpgradeFolds();
            CheckCraftingUsesAndOutputFilters();
            CheckAllCraftingPosition();
            CheckDetailSortDividers();
            CheckFilteredDropTable();
        }

        private static void CheckDetailSortDividers()
        {
            static EncyclopediaItem Item(string id) => new(new GameObject(id), EncyclopediaKind.Item, id);
            var iron = Item("Iron");
            var forge = Item("Forge");
            var sword = Item("Sword");
            var greatsword = Item("Greatsword");
            var axe = Item("Axe");
            var club = Item("Club");
            var keys = new Dictionary<EncyclopediaItem, SortKey>
            {
                [sword] = new(1, 1, 0, "", 0, sword.Id, 1),
                [greatsword] = new(1, 2, 0, "", 0, greatsword.Id, 1),
                [axe] = new(1, 3, 0, "", 0, axe.Id, 3),
                [club] = new(2, 4, 0, "", 0, club.Id, 4)
            };
            EncyclopediaRelation Craft(EncyclopediaItem input, EncyclopediaItem output) =>
                new(EncyclopediaMethod.Craft, new[] { new EncyclopediaYield(output, 1, 1) }, new[] { (input, 1) }, forge);
            iron.Sources.Add(Craft(axe, iron));
            iron.Sources.Add(Craft(club, iron));
            foreach (var output in new[] { sword, greatsword, axe, club }) iron.Uses.Add(Craft(iron, output));

            var sort = CraftingRecipeSortMode.GroupThenTier;
            var view = new EncyclopediaDetail((a, b) => keys[a].GroupRank.CompareTo(keys[b].GroupRank),
                differentSortSection: (a, b, mode) => SortBoundaryGeometry.Different(keys[a], keys[b], sort, mode))
                { _item = iron, SelectedUse = iron.Sources[0].UseKey };
            view.RefreshRelations(new Player(), true);
            if (view.VisibleRouteDividers(0, SortDividerMode.On) != (0b111010UL, 0UL) ||
                view.VisibleRouteDividers(0, SortDividerMode.Groups) != (0b110010UL, 0UL) ||
                view.VisibleRouteDividers(0, SortDividerMode.Off) != (0UL, 0UL))
                throw new Exception("Group dividers must track the input or output of each route, respect weapon families, and skip the acquisition/use split.");
            sort = CraftingRecipeSortMode.TierThenGroup;
            if (view.VisibleRouteDividers(0, SortDividerMode.Groups) != (0b100010UL, 0UL) ||
                view.VisibleRouteDividers(1, SortDividerMode.On) != (0b10000UL, 0UL))
                throw new Exception("Tier dividers must track the visible tier transitions after scrolling.");
        }

        private static void CheckCraftingUsesAndOutputFilters()
        {
            static EncyclopediaItem Item(string id) => new(new GameObject(id), EncyclopediaKind.Item, id);
            var iron = Item("Iron");
            var sword = Item("Sword");
            var armor = Item("Armor");
            var forge = Item("Forge");
            var bench = Item("Workbench");
            var inputs = new[] { (iron, 2) };
            var recipeA = new Recipe();
            var recipeB = new Recipe();
            EncyclopediaRelation Route(EncyclopediaItem output, EncyclopediaItem? station, Recipe recipe, int quality = 1) =>
                new(quality == 1 ? EncyclopediaMethod.Craft : EncyclopediaMethod.Upgrade,
                    new[] { new EncyclopediaYield(output, 1, 1) }, inputs, station, recipe: recipe, quality: quality);
            var craftA = Route(sword, forge, recipeA);
            var craftB = Route(sword, bench, recipeB);
            var upgradeA = Route(sword, bench, recipeA, 2);
            var upgradeB = Route(sword, bench, recipeB, 2);
            var armorUpgrade = Route(armor, forge, new Recipe(), 2);
            var stationOnly = new EncyclopediaRelation(EncyclopediaMethod.Craft, craftA.Outputs, new[] { (sword, 1) }, iron);
            var smelt = new EncyclopediaRelation(EncyclopediaMethod.Smelt, craftA.Outputs, inputs, forge);
            iron.Uses.AddRange(new[] { craftA, craftB, upgradeA, upgradeB, armorUpgrade, Route(sword, null, new Recipe()), stationOnly, smelt });
            var player = new Player();
            const int favorite = 1, melee = 2, equipment = 4;
            var view = new EncyclopediaDetail((a, b) => string.CompareOrdinal(a.Id, b.Id),
                item => item == sword ? melee : item == armor ? equipment | favorite : 0) { _item = iron };
            IEnumerable<EncyclopediaRelation> Rows() => view._cells.OfType<RouteCell>().Select(cell => cell.Relation).Distinct();
            void Check(bool ok, string message) { if (!ok) throw new Exception(message); }

            view.RefreshRelations(player, true);
            Check(view.SelectedUse == AllCrafting && view.HeaderKey(0) == AllCrafting && view.HeaderKey(1) == craftA.UseKey,
                "An ingredient with no acquisition opens its combined crafting uses first.");
            Check(Rows().ToHashSet().SetEquals(new[] { craftA, craftB, armorUpgrade }) &&
                view._cells.Count(cell => cell?.UpgradeToggle == true) == 3,
                "Aggregate includes two separate crafts and an upgrade-only result, and excludes facility-only, hand and smelt routes.");
            view.SelectRoute(player, AllCrafting, melee);
            Check(Rows().ToHashSet().SetEquals(new[] { craftA, craftB }) && view.AvailableGroups == (favorite | melee | equipment),
                "Filtering keeps all matching recipes and leaves other available output groups selectable.");
            view._expandedUpgrades.Add(view.UpgradeKey(craftA));
            view.BuildCells(player);
            Check(Rows().ToHashSet().SetEquals(new[] { craftA, craftB, upgradeA }),
                "A craft unfolds its own upgrade even when quality two uses a different station.");
            view.SelectRoute(player, craftA.UseKey, favorite);
            Check(view.OutputFilter == favorite && Rows().SequenceEqual(new[] { armorUpgrade }),
                "A station filter matches a favorite output even if it only participates in upgrades.");
            view.SelectRoute(player, craftB.UseKey, favorite);
            Check(view.OutputFilter == 0 && Rows().Contains(craftB), "An unavailable filter clears on changing station.");
            view.SelectRoute(player, AllCrafting, equipment);
            view.SelectRoute(player, AllCrafting, 0);
            Check(Rows().Contains(craftA) && Rows().Contains(armorUpgrade), "Clearing the filter restores the current route.");

            TestVeiledLoaded = true;
            TestCatalogMask.Masked.Add(recipeA);
            view.RefreshRelations(player, false);
            Check(!Rows().Contains(craftA) && !Rows().Contains(upgradeA) && Rows().Contains(craftB),
                "Combined ingredient uses hide a masked recipe and its upgrade while keeping the alternative for the same item.");
            view.SelectRoute(player, craftA.UseKey, 0);
            Check(!Rows().Contains(craftA) && !Rows().Contains(upgradeA) && Rows().Contains(smelt),
                "The forge detail hides the masked recipe and still shows its independent smelting route.");
            sword.Sources.AddRange(new[] { craftA, craftB, upgradeA, upgradeB });
            view._item = sword;
            view.SelectedUse = null;
            view.RefreshRelations(player, true);
            Check(view.HeaderButtonCount == 1 && view.SelectedUse == craftB.UseKey && Rows().Contains(craftB) &&
                !Rows().Contains(craftA) && !Rows().Contains(upgradeA),
                "The undiscovered sword's detail exposes only its unmasked station and recipe.");
            TestCatalogMask.Masked.Clear();
            TestVeiledLoaded = false;
        }

        private static void CheckAllCraftingPosition()
        {
            static EncyclopediaItem Item(string id) => new(new GameObject(id), EncyclopediaKind.Item, id);
            var player = new Player();
            var gold = Item("Gold");
            var forge = Item("Forge");
            var smelter = Item("Smelter");
            var tool = Item("Hammer");
            var output = new[] { new EncyclopediaYield(Item("Sword"), 1, 1) };
            var usesGold = new[] { (gold, 1) };
            var smelt = new EncyclopediaRelation(EncyclopediaMethod.Smelt,
                new[] { new EncyclopediaYield(gold, 1, 1) }, new[] { (Item("Ore"), 1) }, smelter);
            var build = new EncyclopediaRelation(EncyclopediaMethod.Build, output, usesGold, buildTool: tool);
            var craft = new EncyclopediaRelation(EncyclopediaMethod.Craft, output, usesGold, forge);
            var hand = new EncyclopediaRelation(EncyclopediaMethod.Craft, output, usesGold);
            gold.Sources.Add(smelt);
            gold.Uses.AddRange(new[] { build, hand, craft });
            var view = new EncyclopediaDetail((a, b) => 0) { _item = gold };
            string?[] Keys() => Enumerable.Range(0, view.HeaderButtonCount).Select(view.HeaderKey).ToArray();
            view.RefreshRelations(player, true);
            if (!Keys().SequenceEqual(new[] { smelt.UseKey, hand.UseKey, AllCrafting, craft.UseKey, build.UseKey }) ||
                view.SelectedUse != smelt.UseKey)
                throw new Exception("Processing and hand routes keep their positions before All crafting and the first crafting station.");

            gold.Uses.Add(new EncyclopediaRelation(EncyclopediaMethod.Upgrade, output, usesGold, smelter));
            if (!view.RefreshRelations(player, false) ||
                !Keys().SequenceEqual(new[] { AllCrafting, smelt.UseKey, hand.UseKey, craft.UseKey, build.UseKey }) ||
                view.SelectedUse != smelt.UseKey)
                throw new Exception("A shared facility gains crafting status without duplicating its icon or losing selection.");

            gold.Sources.Clear();
            gold.Uses.Clear();
            for (int i = 0; i < 17; i++)
                gold.Uses.Add(new EncyclopediaRelation(EncyclopediaMethod.Smelt, output, usesGold, Item("Kiln" + i)));
            gold.Uses.Add(craft);
            view.SelectedUse = null;
            view.RefreshRelations(player, true);
            if (view.SelectedUse != AllCrafting || view._firstHeaderRow != 1 ||
                view.HeaderKey(9) != AllCrafting || view.HeaderKey(10) != craft.UseKey)
                throw new Exception("A newly selected aggregate beyond the first 16 icons must scroll into view beside its station.");
        }

        private static void CheckFilteredDropTable()
        {
            static EncyclopediaItem Item(string id) => new(new GameObject(id), EncyclopediaKind.Item, id);
            var chest = Item("Chest");
            var coin = new EncyclopediaYield(Item("Coin"), 4, 8) { Weight = 3, TotalWeight = 4 };
            var weapon = new EncyclopediaYield(Item("Knife"), 1, 1) { Weight = 1, TotalWeight = 4 };
            var table = new EncyclopediaRelation(EncyclopediaMethod.Drop, new[] { coin, weapon }, new[] { (chest, 1) });
            var coinsOnly = new EncyclopediaRelation(EncyclopediaMethod.Drop, new[] { coin }, table.Inputs);
            chest.Uses.AddRange(new[] { table, coinsOnly });
            var player = new Player();
            player.KnownMaterials.UnionWith(new[] { chest.Id, coin.Item.Id });
            var view = new EncyclopediaDetail((a, b) => 0, item => item == weapon.Item ? 2 : 4)
                { _item = chest, _knownOnly = true };
            view.RefreshRelations(player, true);
            if (view.AvailableGroups != 4) throw new Exception("A hidden reward exposed its filter.");
            player.KnownMaterials.Add(weapon.Item.Id);
            view.RefreshRelations(player, false);
            view.SelectRoute(player, table.UseKey, 2);
            var cells = view._cells.OfType<RouteCell>().ToArray();
            if (cells.Any(c => c.Relation != table) || cells.Single(c => c.Item == coin.Item).OutputChance != .75f ||
                cells.Single(c => c.Item == weapon.Item).OutputChance != .25f)
                throw new Exception("Filtering by the second reward must preserve the entire draw with its original probabilities.");
            player.KnownMaterials.Remove(weapon.Item.Id);
            view.RefreshRelations(player, false);
            if (view.OutputFilter != 0 || view.AvailableGroups != 4 || view._cells.Any(c => c?.Item == weapon.Item))
                throw new Exception("Revoking discovery must clear the unavailable filter and mask its reward.");
        }

        private static void CheckMixedStation()
        {
            static EncyclopediaItem Item(string id) => new(new GameObject(id), EncyclopediaKind.Item, id);
            var bronze = Item("Bronze");
            var forge = Item("Forge");
            var copper = Item("Copper");
            var tin = Item("Tin");
            var axe = Item("Axe");
            var sword = Item("Sword");
            EncyclopediaRelation Craft(EncyclopediaItem output, params EncyclopediaItem[] inputs) =>
                new(EncyclopediaMethod.Craft, new[] { new EncyclopediaYield(output, 1, 1) },
                    inputs.Select(input => (input, 1)).ToArray(), forge);
            var fromOre = Craft(bronze, copper, tin);
            var recycled = Craft(bronze, bronze, tin);
            var makeSword = Craft(sword, bronze);
            var makeAxe = Craft(axe, bronze);
            bronze.Sources.AddRange(new[] { recycled, fromOre });
            bronze.Uses.AddRange(new[] { makeSword, recycled, makeAxe });
            bool reverse = false;
            var view = new EncyclopediaDetail((a, b) => reverse ? string.CompareOrdinal(b.Id, a.Id) : string.CompareOrdinal(a.Id, b.Id))
                { _item = bronze, _knownOnly = true };
            var player = new Player();
            player.KnownMaterials.UnionWith(new[] { bronze.NameToken, forge.NameToken, copper.NameToken, tin.NameToken });
            IEnumerable<EncyclopediaRelation> Steps() => view._cells.Where(c => c?.Process == true).Select(c => c!.Value.Relation);
            void Check(bool ok, string label) { if (!ok) throw new Exception(label); }

            view.RefreshRelations(player, true);
            Check(view.HeaderButtonCount == 2 && view.HeaderKey(0) == AllCrafting && view.HeaderGroup(1)?.ProcessItem == forge &&
                view.SelectedUse == fromOre.UseKey && Steps().SequenceEqual(new[] { fromOre, recycled }),
                "A self-consuming recipe appears once among the acquisitions.");
            player.KnownMaterials.UnionWith(new[] { sword.NameToken, axe.NameToken });
            Check(view.RefreshRelations(player, false) && view.HeaderButtonCount == 2 &&
                view._cells.Count == 4 * view.Columns && view._cells[2 * view.Columns]?.Relation == makeAxe &&
                Steps().SequenceEqual(new[] { fromOre, recycled, makeAxe, makeSword }),
                "Discovery puts the first use in the very next grid row after the two acquisitions.");
            reverse = true;
            view.RefreshRelations(player, true);
            Check(Steps().SequenceEqual(new[] { recycled, fromOre, makeSword, makeAxe }),
                "Changing sort direction only reorders rows inside each section.");
            player.KnownMaterials.Remove(tin.NameToken);
            Check(view.RefreshRelations(player, false) &&
                view.HeaderGroup(1)?.ProcessItem == forge && Steps().SequenceEqual(new[] { makeSword, makeAxe }),
                "Revoking the last acquisition keeps the station selected with its two uses.");

            var handCraft = new EncyclopediaRelation(EncyclopediaMethod.Craft, fromOre.Outputs, fromOre.Inputs);
            var handUpgrade = new EncyclopediaRelation(EncyclopediaMethod.Upgrade, makeAxe.Outputs, makeAxe.Inputs, quality: 2);
            bronze.Sources.Add(handCraft);
            bronze.Uses.Add(handUpgrade);
            view._knownOnly = false;
            view.SelectedUse = handCraft.UseKey;
            view.RefreshRelations(player, true);
            Check(handCraft.IsHandRecipe && handUpgrade.IsHandRecipe && handCraft.UseKey == handUpgrade.UseKey &&
                view._cells[view.Columns]?.UpgradeToggle == true && Steps().SequenceEqual(new[] { handCraft }) &&
                view._cells.Count(c => c?.UpgradeToggle == true && c.Value.Relation == handUpgrade) == 1,
                "Hand recipes and stationless upgrades share a filter, with the upgrade folded under Uses.");
        }

        private static void CheckBuildFilters()
        {
            static EncyclopediaItem Item(string id) => new(new GameObject(id), EncyclopediaKind.Item, id);
            static void Check(bool ok, string message) { if (!ok) throw new Exception(message); }
            var player = new Player();
            var iron = Item("Iron");
            var forge = Item("Forge");
            var hammer = Item("Hammer");
            var hoe = Item("Hoe");
            var output = new[] { new EncyclopediaYield(Item("Output"), 1, 1) };
            var inputs = new[] { (iron, 2) };
            var craft = new EncyclopediaRelation(EncyclopediaMethod.Craft, output, inputs, forge, level: 3);
            var withStation = new EncyclopediaRelation(EncyclopediaMethod.Build, output, inputs, forge, buildTool: hammer);
            var withoutStation = new EncyclopediaRelation(EncyclopediaMethod.Build, output, inputs, buildTool: hammer);
            var differentTool = new EncyclopediaRelation(EncyclopediaMethod.Build, output, inputs, forge, buildTool: hoe);
            iron.Uses.AddRange(new[] { withStation, withoutStation, differentTool, craft });
            var view = new EncyclopediaDetail((a, b) => string.CompareOrdinal(a.Id, b.Id)) { _item = iron, SelectedUse = craft.UseKey };
            view.RefreshRelations(player, true);
            Check(Enumerable.Range(0, view.HeaderButtonCount).Select(view.HeaderKey)
                .SequenceEqual(new[] { AllCrafting, craft.UseKey, withStation.UseKey, differentTool.UseKey }) &&
                view._cells.Single(c => c?.Process == true)?.Item == forge,
                "Craft stations precede placement tools and never contain their builds.");
            view.SelectedUse = withoutStation.UseKey;
            view.RefreshRelations(player, true);
            var steps = view._cells.Where(c => c?.Process == true).Select(c => c!.Value).ToArray();
            Check(steps.Length == 2 && steps.All(c => c.Item == hammer) && steps[0].Relation.StationItem == forge &&
                steps[1].Relation.StationItem == null && view._cells.Count(c => c.HasValue) == 6,
                "Both builds fit under Hammer, with a single tool cell and an optional station badge.");
            // Include exact row boundaries and a final row with a single route.
            for (int i = 0; i < 21; i++)
            {
                iron.Uses.Add(new EncyclopediaRelation(EncyclopediaMethod.Craft, output, inputs, Item("Station" + i)));
                view.RefreshRelations(player, true);
                int total = 5 + i;
                Check(view.LastHeaderRow == (total <= 16 ? 0 : total <= 24 ? 1 : 2) && view._firstHeaderRow == 0,
                    "A third or fourth logical row is scrollable only when it has a route.");
            }
            var firstWindow = Enumerable.Range(0, 16).Select(view.HeaderGroup).ToArray();
            view._firstHeaderRow = 1;
            Check(Enumerable.Range(0, 8).Select(view.HeaderGroup).SequenceEqual(firstWindow.Skip(8)) &&
                view.HeaderGroup(15)?.ProcessItem == hammer, "Scrolling one row preserves all eight overlapping icons.");
            view.RevealSelectedGroup();
            Check(view.SelectedUse == withStation.UseKey && view._firstHeaderRow == 1 &&
                view._cells.Count(c => c?.Relation == withoutStation) == 3,
                "A visible selection keeps its window and build recipes.");
            view.SelectedUse = differentTool.UseKey;
            view.RevealSelectedGroup();
            Check(view._firstHeaderRow == 2 && view.HeaderButtonCount == 9 && view.HeaderGroup(8)?.ProcessItem == hoe,
                "Restoring the last route brings its partial row into view.");
            iron.Sources.Add(new EncyclopediaRelation(EncyclopediaMethod.Harvest, new[] { new EncyclopediaYield(iron, 1, 1) },
                Array.Empty<(EncyclopediaItem, int)>()));
            view.RefreshRelations(player, true);
            Check(view.HeaderButtonCount == 10 && view.HeaderGroup(0) != null && view.HeaderGroup(8)?.ProcessItem == hammer &&
                view.HeaderGroup(9)?.ProcessItem == hoe, "The direct source occupies an ordinary slot in the first row only.");
            view.SelectedUse = null;
            view.RevealSelectedGroup();
            Check(view._firstHeaderRow == 0 && view.HeaderKey(0) == null && view.HeaderKey(1) == AllCrafting && view.HeaderGroup(2) == craft,
                "Returning to direct acquisition reveals the bottom row.");
            view._firstHeaderRow = 2;
            view._knownOnly = true;
            view.RefreshRelations(player, false);
            Check(view.SelectedUse == null && view._orderedGroups.Count == 0 && view._cells.Count == 0 &&
                view._firstHeaderRow == 0 && view.LastHeaderRow == 0 && view.HeaderButtonCount == 0,
                "Revoked groups reset the scrolled window without exposing their routes.");
        }

        private static void CheckBuildableStation()
        {
            static EncyclopediaItem Item(string id) => new(new GameObject(id), EncyclopediaKind.Item, id);
            static void Check(bool ok, string message) { if (!ok) throw new Exception(message); }
            var player = new Player();
            var forge = Item("Forge");
            var hammer = Item("Hammer");
            var builder = Item("ModdedTool");
            var bench = Item("Workbench");
            var metal = Item("Metal");
            var inputs = new[] { (metal, 1) };
            var buildsForge = new[] { new EncyclopediaYield(forge, 1, 1) };
            var other = new[] { new EncyclopediaYield(Item("Anvil"), 1, 1) };
            var plan = new EncyclopediaRelation(EncyclopediaMethod.Build, buildsForge, inputs, bench, buildTool: hammer);
            var alternative = new EncyclopediaRelation(EncyclopediaMethod.Build, buildsForge, inputs, buildTool: builder);
            var extension = new EncyclopediaRelation(EncyclopediaMethod.Build, other, inputs, forge, buildTool: hammer);
            var craft = new EncyclopediaRelation(EncyclopediaMethod.Craft, other, inputs, forge);
            forge.Sources.AddRange(new[] { plan, alternative });
            forge.Uses.AddRange(new[] { extension, craft });
            var view = new EncyclopediaDetail((a, b) => string.CompareOrdinal(a.Id, b.Id)) { _item = forge };
            IEnumerable<EncyclopediaRelation> Steps() => view._cells.Where(c => c?.Process == true).Select(c => c!.Value.Relation);
            view.RefreshRelations(player, true);
            Check(view.HeaderButtonCount == 3 && view.HeaderGroup(0)?.ProcessItem == forge &&
                view.HeaderGroup(1)?.ProcessItem == hammer && view.HeaderGroup(2)?.ProcessItem == builder,
                "A buildable forge has one facility button and one button per placement tool.");
            Check(view.SelectedUse == plan.UseKey && Steps().SequenceEqual(new[] { plan, extension }),
                "Opening Forge shows how to build it first, then other Hammer builds requiring Forge.");
            view.SelectedUse = craft.UseKey;
            view.RefreshRelations(player, true);
            Check(Steps().SequenceEqual(new[] { craft }), "The Forge button shows the recipes made there.");
            view.SelectedUse = alternative.UseKey;
            view.RefreshRelations(player, true);
            Check(Steps().SequenceEqual(new[] { alternative }), "Each registered tool opens its own placement recipe.");

            var selfRequirement = new EncyclopediaRelation(EncyclopediaMethod.Build, buildsForge, inputs, forge, buildTool: hammer);
            forge.Sources.Add(selfRequirement);
            forge.Uses.Add(selfRequirement);
            view.SelectedUse = plan.UseKey;
            view.RefreshRelations(player, true);
            Check(Steps().SequenceEqual(new[] { plan, selfRequirement, extension }),
                "A modded build indexed through both the output and required station appears once.");

            var merchant = Item("Trader");
            var sale = new EncyclopediaRelation(EncyclopediaMethod.Trade, buildsForge, inputs, merchant);
            var direct = new EncyclopediaRelation(EncyclopediaMethod.Loot, buildsForge, inputs);
            forge.Sources.AddRange(new[] { direct, sale });
            view.SelectedUse = null;
            view.RefreshRelations(player, true);
            Check(view.HeaderKey(0) == null && Steps().SequenceEqual(new[] { direct }),
                "Loot gets a no-facility page even when all uses require a facility or tool.");
            var selfDrop = new EncyclopediaRelation(EncyclopediaMethod.Destroy, buildsForge, new[] { (forge, 1) });
            forge.Sources.Add(selfDrop);
            forge.Uses.Add(selfDrop);
            Check(view.RefreshRelations(player, false) && Steps().Count() == 2 &&
                Steps().ToHashSet().SetEquals(new[] { direct, selfDrop }),
                "A self-replacement registered on both sides adds just one row to the no-facility page.");
            view.SelectRoute(player, sale.UseKey, 0);
            Check(view.SelectedUse == sale.UseKey && Steps().SequenceEqual(new[] { sale }),
                "A merchant with a registered sale gets its own button even when the same item has facility-free sources.");
        }

        private static void CheckUpgradeFolds()
        {
            var player = new Player();
            static EncyclopediaItem Item(string id) => new(new GameObject(id), EncyclopediaKind.Item, id);
            var material = Item("Orb");
            var sword = Item("Sword");
            var axe = Item("Axe");
            var forge = Item("Forge");
            var bench = Item("Bench");
            EncyclopediaRelation Route(EncyclopediaItem output, int quality, EncyclopediaItem station) =>
                new(quality == 1 ? EncyclopediaMethod.Craft : EncyclopediaMethod.Upgrade,
                    new[] { new EncyclopediaYield(output, 1, 1) }, new[] { (material, 1) }, station, quality: quality);
            var craft = Route(sword, 1, forge);
            var alternative = Route(sword, 1, forge);
            var q2 = Route(sword, 2, bench);
            var q3 = Route(sword, 3, bench);
            var axeUpgrade = Route(axe, 2, bench);
            material.Uses.AddRange(new[] { q3, craft, axeUpgrade, alternative, q2 });
            sword.Sources.AddRange(new[] { q3, craft, alternative, q2 });
            var view = new EncyclopediaDetail((a, b) => string.CompareOrdinal(a.Id, b.Id),
                differentSortSection: (a, b, _) => a != b) { _item = sword };
            EncyclopediaRelation[] Rows() => view._cells.Where(cell => cell.HasValue)
                .Select(cell => cell!.Value.Relation).Distinct().ToArray();
            int Toggles() => view._cells.Count(cell => cell?.UpgradeToggle == true);
            void Check(bool ok, string label) { if (!ok) throw new Exception(label); }

            view.RefreshRelations(player, true);
            Check(view.SelectedUse == craft.UseKey && Rows().SequenceEqual(new[] { craft, alternative }) && Toggles() == 0,
                "Opening Sword selects the crafting station and keeps its alternative recipes.");
            view.SelectedUse = q2.UseKey;
            view.RefreshRelations(player, true);
            Check(Toggles() == 1 && view._cells.All(c => c?.Process != true),
                "Upgrades performed at another station stay folded there.");
            view._expandedUpgrades.Add(view.UpgradeKey(q2));
            view.RefreshRelations(player, true);
            Check(view._cells.Where(c => c?.Process == true).Select(c => c!.Value.Relation).SequenceEqual(new[] { q2, q3 }),
                "Opening the upgrade-only station reveals qualities in order.");
            Check(view.VisibleRouteDividers(0, SortDividerMode.On) == (0UL, 0UL),
                "The final upgrade has no divider when there are empty rows below it.");
            int headerIndex = view._cells.FindIndex(cell => cell?.UpgradeToggle == true && cell.Value.Item == sword);
            int upgradeRow = view._cells.FindIndex(cell => cell?.Relation == q3 && cell.Value.IsUpgradeDetail) / view.Columns;
            Check(view.EndpointAtRow(upgradeRow, collapsed: true) == view._cells.Take(headerIndex).Count(cell => cell.HasValue),
                "History saved inside upgrade details must return to the collapsed result.");
            view.Columns = 4;
            view.BuildCells(player);
            Check(Rows().Contains(q3), "Grid resizing must preserve the expansion.");
            var reindexedSword = new EncyclopediaItem(sword.Prefab, EncyclopediaKind.Item, sword.NameToken);
            var updated = new EncyclopediaRelation(EncyclopediaMethod.Upgrade, new[] { new EncyclopediaYield(reindexedSword, 1, 1) },
                new[] { (material, 9) }, bench, quality: 3);
            reindexedSword.Sources.Add(updated);
            view._item = reindexedSword;
            view.RefreshRelations(player, true);
            Check(view._cells.Any(cell => cell?.Item == material && cell.Value.Min == 9 && cell.Value.Relation == updated),
                "Re-indexing the open result preserves its expanded upgrade row and shows the new material count.");
            view._item = material;
            view.SelectedUse = craft.UseKey;
            view.RefreshRelations(player, true);
            Check(Rows().SequenceEqual(new[] { craft, alternative }) && Toggles() == 0,
                "A station with no visible upgrades must have no disclosure.");
            view.SelectedUse = q2.UseKey;
            view.RefreshRelations(player, true);
            Check(Toggles() == 2 && view._cells.Count(cell => cell?.Relation == q2 && cell.Value.Process) == 1 &&
                !Rows().Contains(craft), "A station used only by upgrades must retain a working summary.");
            view.CollapseUpgrades();
            view._item = sword;
            view.SelectedUse = null;
            view.RefreshRelations(player, true);
            Check(Rows().Length == 2 && Toggles() == 0,
                "Re-entering opens the crafting station without a disclosure for upgrades elsewhere.");
            player.KnownMaterials.UnionWith(new[] { sword.NameToken, material.NameToken, forge.NameToken });
            view._knownOnly = true;
            view.RefreshRelations(player, true);
            Check(Toggles() == 0 && Rows().Length == 2, "A hidden upgrade station must not leak a disclosure.");
            var sameStationUpgrade = Route(sword, 2, forge);
            sword.Sources.Add(sameStationUpgrade);
            view.RefreshRelations(player, false);
            Check(Rows().SequenceEqual(new[] { craft, alternative }) && Toggles() == 1,
                "Alternatives at one station share a single disclosure for upgrades at that station.");
            view._expandedUpgrades.Add(view.UpgradeKey(sameStationUpgrade));
            view.RefreshRelations(player, true);
            Check(Rows().SequenceEqual(new[] { craft, alternative, sameStationUpgrade }),
                "The station's visible upgrade appears immediately after its craft anchor.");
            material.Uses.AddRange(new[] { sameStationUpgrade, Route(sword, 3, forge), Route(Item("Wand"), 1, forge) });
            view._item = material;
            view._knownOnly = false;
            view.RefreshRelations(player, true);
            Check(view.VisibleRouteDividers(0, SortDividerMode.On) == (0UL, 0UL) &&
                view.VisibleRouteDividers(1, SortDividerMode.Off) == (0UL, 1UL << 3),
                "Scrolling the next recipe into view reveals the blue divider, even when sort dividers are off.");
            view.Columns = 8;
            view.BuildCells(player);
            Check(view.VisibleRouteDividers(0, SortDividerMode.Groups) == (0UL, 1UL << 4),
                "At eight columns the same footer stays on the first page, with no green line at that boundary.");
            view.CollapseUpgrades();
            view.RefreshRelations(player, true);
            Check(view.VisibleRouteDividers(0, SortDividerMode.On) == (1UL << 2, 0UL),
                "Folding the upgrades removes their footer and restores the green sword/wand boundary.");
            Console.WriteLine("Encyclopedia per-result upgrade folds, alternatives, upgrade-only materials and filtered routes passed.");
        }
    }
}
