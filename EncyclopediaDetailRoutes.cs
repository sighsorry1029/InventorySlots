using System;
using System.Collections.Generic;
using System.Linq;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    private sealed partial class EncyclopediaDetail
    {
        private const int HeaderColumns = 8, HeaderRows = 2;
        internal const int HeaderSlots = HeaderColumns * HeaderRows;
        private const string AllCrafting = "aggregate/crafting";
        // Row zero sits next to the recipe grid. Later rows are above it.
        private int _firstHeaderRow;
        private int HeaderItemCount => _orderedGroups.Count;
        private int LastHeaderRow => CraftingViewCore.PageCount(HeaderItemCount, HeaderSlots, HeaderColumns) - 1;
        private int HeaderButtonCount => Math.Min(HeaderSlots, HeaderItemCount - _firstHeaderRow * HeaderColumns);
        private int Columns = 8;
        private int VisibleCells => Columns * Columns;
        // The null key groups direct routes with no facility or dedicated tool.
        private List<(string? Key, EncyclopediaRelation? Route)> _orderedGroups = new(), _scratchGroups = new();
        private readonly List<EncyclopediaRelation> _scratchTools = new();
        private readonly Dictionary<string, int> _groupIndices = new(StringComparer.Ordinal);
        private readonly Comparison<EncyclopediaItem> _compareItems;
        private readonly Func<EncyclopediaItem, EncyclopediaItem, SortDividerMode, bool> _differentSortSection;
        private readonly Func<EncyclopediaItem, int> _outputGroups;
        private readonly List<(EncyclopediaRelation Route, EncyclopediaItem? Counterpart, int Index, int Groups)> _relations = new();
        internal int AvailableGroups { get; private set; }
        internal int OutputFilter { get; private set; }
        private List<object> _visibility = new(), _scratchVisibility = new();
        private readonly HashSet<EncyclopediaRelation> _collectedRoutes = new();
        private int _sourceVisibilityCount, _sourceRouteCount;
        private readonly List<RouteCell?> _cells = new();
        private readonly List<(EncyclopediaItem? Counterpart, bool StartsRoute, bool EndsExpandedUpgrades)> _routeRows = new();
        private int _firstUseRow;
        private readonly HashSet<(string, Recipe?)> _expandedUpgrades = new();
        private EncyclopediaItem? _item;
        internal string? SelectedUse { get; private set; }
        private int LastRow => Math.Max(0, _cells.Count / Columns - Columns);
        private bool _knownOnly;

        // Padding between routes changes on zoom. Save the ordinal of the first actual endpoint.
        private int EndpointAtRow(int row, bool collapsed = false)
        {
            int count = 0, header = 0, end = Math.Min(row * Columns, _cells.Count);
            for (int i = 0; i < end; i++)
            {
                if (_cells[i] is not { } cell) continue;
                if (collapsed && cell.IsUpgradeDetail) continue;
                if (cell.UpgradeToggle) header = count;
                count++;
            }
            // History reopens folded. A visit left midway through upgrades returns to its control.
            if (collapsed && end < _cells.Count && _cells[end]?.IsUpgradeDetail == true) return header;
            return count;
        }

        private int RowAtEndpoint(int endpoint)
        {
            for (int i = 0; i < _cells.Count; i++)
                if (_cells[i].HasValue && endpoint-- <= 0) return Math.Min(i / Columns, LastRow);
            return LastRow;
        }

        private readonly struct RouteCell
        {
            internal readonly EncyclopediaRelation Relation;
            internal readonly EncyclopediaItem? Item;
            internal readonly int Min, Max, Quality;
            internal readonly bool Process, UpgradeToggle;
            internal bool IsUpgradeDetail => Relation.Method == EncyclopediaMethod.Upgrade && !UpgradeToggle;
            // On the arrow, a visible weighted result supplies the settings shared by that draw.
            internal readonly EncyclopediaYield? Yield;
            internal float? OutputChance => Process || Yield == null ? null :
                Yield.TotalWeight > 0f ? Yield.Weight / Yield.TotalWeight :
                Relation.Method == EncyclopediaMethod.Drop ? Yield.Chance : null;

            internal RouteCell(EncyclopediaRelation relation, EncyclopediaItem? item, int min = 1, int max = 1,
                int quality = 1, bool process = false, EncyclopediaYield? yield = null, bool upgradeToggle = false)
            {
                Relation = relation;
                Item = item;
                Min = min;
                Max = max;
                Quality = quality;
                Process = process;
                UpgradeToggle = upgradeToggle;
                Yield = yield;
            }
        }

        // A grouped drop can gain a visible sibling without the relation itself changing.
        // Keep the exact visible endpoints as well as routes so discovery updates an open page.
        private bool RefreshRelations(Player player, bool force)
        {
            var item = _item!;
            _scratchGroups.Clear();
            _scratchTools.Clear();
            _groupIndices.Clear();
            bool hasNoStation = false, hasCraftingUses = false;
            int firstCraftingStation = int.MaxValue;
            EncyclopediaRelation? firstAcquisition = null;
            foreach (var route in item.Sources)
            {
                if (AddVisibleGroup(route) && (firstAcquisition == null ||
                    firstAcquisition.Method == EncyclopediaMethod.Upgrade && route.Method != EncyclopediaMethod.Upgrade))
                    firstAcquisition = route;
            }
            foreach (var route in item.Uses)
                AddVisibleGroup(route, use: true);
            if (hasCraftingUses) _scratchGroups.Insert(firstCraftingStation, (AllCrafting, null));
            if (hasNoStation) _scratchGroups.Insert(0, (null, null));
            foreach (var tool in _scratchTools) _scratchGroups.Add((tool.UseKey, tool));
            bool groupsChanged = !_orderedGroups.SequenceEqual(_scratchGroups);
            if (groupsChanged)
                (_orderedGroups, _scratchGroups) = (_scratchGroups, _orderedGroups);
            bool lostSelection = SelectedUse == AllCrafting ? !hasCraftingUses : SelectedUse != null && !_groupIndices.ContainsKey(SelectedUse);
            if (lostSelection) SelectedUse = null;
            _firstHeaderRow = Math.Min(_firstHeaderRow, LastHeaderRow);
            bool selectDefault = SelectedUse == null && !hasNoStation && _orderedGroups.Count > 0;
            if (selectDefault)
                SelectedUse = firstAcquisition?.UseKey ?? (hasCraftingUses ? AllCrafting : _orderedGroups[0].Key);
            if (selectDefault || lostSelection) RevealSelectedGroup();

            _scratchVisibility.Clear();
            _collectedRoutes.Clear();
            foreach (var route in item.Sources)
                if (route.UseKey == SelectedUse) CollectRoute(player, route);
            int sourceEndpoints = _scratchVisibility.Count;
            int sourceRoutes = _collectedRoutes.Count;
            foreach (var route in item.Uses)
                if (SelectedUse == AllCrafting ? IsCraftingUse(route, item) : route.UseKey == SelectedUse)
                    CollectRoute(player, route);

            bool changed = force || groupsChanged || sourceEndpoints != _sourceVisibilityCount || _scratchVisibility.Count != _visibility.Count;
            for (int i = 0; !changed && i < _visibility.Count; i++)
                changed = !ReferenceEquals(_scratchVisibility[i], _visibility[i]);
            if (!changed) return false;
            (_visibility, _scratchVisibility) = (_scratchVisibility, _visibility);
            _scratchVisibility.Clear();
            _sourceVisibilityCount = sourceEndpoints;
            _sourceRouteCount = sourceRoutes;
            _relations.Clear();
            AvailableGroups = 0;
            for (int i = 0; i < _visibility.Count; i++)
            {
                var relation = (EncyclopediaRelation)_visibility[i];
                bool source = i < sourceEndpoints;
                int groups = relation.Outputs.Count == 1 ? _outputGroups(relation.Output) : 0;
                // CollectRoute stores only revealed siblings. A match keeps the original draw and its odds intact.
                while (i + 1 < _visibility.Count && _visibility[i + 1] is EncyclopediaYield output)
                {
                    groups |= _outputGroups(output.Item);
                    i++;
                }
                AvailableGroups |= groups;
                _relations.Add((relation, GetCounterpart(relation, player, source), _relations.Count, groups));
            }
            if ((AvailableGroups & OutputFilter) == 0) OutputFilter = 0;
            _relations.Sort((a, b) =>
            {
                bool sourceA = a.Index < _sourceRouteCount, sourceB = b.Index < _sourceRouteCount;
                if (sourceA != sourceB) return sourceA ? -1 : 1;
                int order = a.Counterpart == b.Counterpart ? 0 : a.Counterpart == null ? 1 :
                    b.Counterpart == null ? -1 : _compareItems(a.Counterpart, b.Counterpart);
                return order == 0 ? a.Index.CompareTo(b.Index) : order;
            });
            BuildCells(player);
            return true;

            bool AddVisibleGroup(EncyclopediaRelation route, bool use = false)
            {
                if (route.UseKey is not { } key)
                {
                    if (!hasNoStation)
                        hasNoStation = EncyclopediaCatalog.CanShowRelation(player, route, _knownOnly);
                    return false;
                }
                bool registered = _groupIndices.TryGetValue(key, out int index);
                bool stationRecipe = IsStationRecipe(route);
                bool eligibleUse = use && !hasCraftingUses && IsCraftingUse(route, item);
                // A single facility can have a processing route and a crafting recipe under the same key.
                if (registered && !eligibleUse && (!stationRecipe || index >= firstCraftingStation)) return false;
                if (!EncyclopediaCatalog.CanShowRelation(player, route, _knownOnly)) return false;
                if (!registered)
                {
                    index = _scratchGroups.Count;
                    _groupIndices.Add(key, index);
                    if (IsToolBuild(route)) _scratchTools.Add(route);
                    else _scratchGroups.Add((key, route));
                }
                if (stationRecipe) firstCraftingStation = Math.Min(firstCraftingStation, index);
                hasCraftingUses |= eligibleUse;
                return !registered;
            }
        }

        private static bool IsToolBuild(EncyclopediaRelation route) =>
            route.Method == EncyclopediaMethod.Build && route.BuildTool != null;

        private static bool IsStationRecipe(EncyclopediaRelation route) =>
            route.Method is (EncyclopediaMethod.Craft or EncyclopediaMethod.Upgrade) && !route.IsHandRecipe;

        private static bool IsCraftingUse(EncyclopediaRelation route, EncyclopediaItem item)
        {
            if (!IsStationRecipe(route)) return false;
            foreach (var input in route.Inputs)
                if (input.Item == item && input.Amount > 0) return true;
            return false;
        }

        private EncyclopediaRelation? HeaderGroup(int slot) => _orderedGroups[_firstHeaderRow * HeaderColumns + slot].Route;
        private string? HeaderKey(int slot) => _orderedGroups[_firstHeaderRow * HeaderColumns + slot].Key;

        private void SelectRoute(Player player, string? key, int outputFilter)
        {
            if (SelectedUse != key)
            {
                SelectedUse = key;
                OutputFilter = outputFilter;
                RefreshRelations(player, force: true);
            }
            else if (OutputFilter != (outputFilter & AvailableGroups))
            {
                OutputFilter = outputFilter & AvailableGroups;
                BuildCells(player);
            }
        }

        private void RevealSelectedGroup()
        {
            int index = Math.Max(0, _orderedGroups.FindIndex(group => group.Key == SelectedUse));
            _firstHeaderRow = CraftingViewCore.RevealSelection(_firstHeaderRow, index, HeaderItemCount, HeaderSlots, HeaderColumns);
        }

        private void CollectRoute(Player player, EncyclopediaRelation route)
        {
            if (_collectedRoutes.Contains(route) || !EncyclopediaCatalog.CanShowRelation(player, route, _knownOnly)) return;
            _collectedRoutes.Add(route);
            _scratchVisibility.Add(route);
            if (route.Outputs.Count > 1)
                foreach (var output in route.Outputs)
                    if (EncyclopediaCatalog.CanShowItem(player, output.Item, _knownOnly)) _scratchVisibility.Add(output);
        }

        private EncyclopediaItem? GetCounterpart(EncyclopediaRelation route, Player player, bool source)
        {
            if (!source)
            {
                foreach (var output in route.Outputs)
                    if (route.Outputs.Count == 1 || EncyclopediaCatalog.CanShowItem(player, output.Item, _knownOnly))
                        return output.Item;
                return null;
            }
            // CanShowRelation has already checked each input and the station.
            foreach (var input in route.Inputs)
                if (input.Item != _item) return input.Item;
            return route.ProcessItem;
        }

        private void BuildCells(Player player)
        {
            _cells.Clear();
            _routeRows.Clear();
            if (_sourceRouteCount > 0) AppendSection(player, 0, _sourceRouteCount);
            _firstUseRow = _routeRows.Count;
            if (_sourceRouteCount < _relations.Count)
                AppendSection(player, _sourceRouteCount, _relations.Count - _sourceRouteCount);
        }

        private void AppendSection(Player player, int start, int count)
        {
            var entries = _relations.Skip(start).Take(count).Where(entry => OutputFilter == 0 || (entry.Groups & OutputFilter) != 0).ToList();
            var routes = entries.Select(entry => entry.Route);
            var upgrades = routes.Where(route => route.Method == EncyclopediaMethod.Upgrade).ToLookup(UpgradeKey);
            // One control per result. A material or facility may only participate in upgrades.
            var anchors = upgrades.ToDictionary(group => group.Key, group => group.First());
            foreach (var route in routes)
                if (route.Method == EncyclopediaMethod.Craft && upgrades.Contains(UpgradeKey(route)))
                    anchors[UpgradeKey(route)] = route;

            foreach (var entry in entries)
            {
                var route = entry.Route;
                int firstRow = _routeRows.Count;
                var key = UpgradeKey(route);
                bool anchor = anchors.TryGetValue(key, out var header) && route == header;
                if (route.Method == EncyclopediaMethod.Upgrade)
                {
                    if (!anchor) continue;
                    _cells.Add(new RouteCell(route, route.Output, upgradeToggle: true));
                    FinishRow();
                }
                else AppendRoute(player, route, anchor);

                bool expanded = anchor && _expandedUpgrades.Contains(key);
                if (expanded)
                    foreach (var upgrade in upgrades[key].OrderBy(upgrade => upgrade.Quality))
                        AppendRoute(player, upgrade);

                int endRow = _cells.Count / Columns;
                for (int row = firstRow; row < endRow; row++)
                    _routeRows.Add((entry.Counterpart, row == firstRow, expanded && row == endRow - 1));
            }
        }

        private (string, Recipe?) UpgradeKey(EncyclopediaRelation route) =>
            (route.Output.Id, SelectedUse == AllCrafting ? route.Recipe : null);

        private (ulong Sort, ulong Upgrades) VisibleRouteDividers(int firstRow, SortDividerMode dividers)
        {
            ulong sort = 0, upgrades = 0;
            int visibleRows = Math.Min(Columns, _routeRows.Count - firstRow);
            for (int row = 0; row + 1 < visibleRows; row++)
            {
                int index = firstRow + row;
                var current = _routeRows[index];
                ulong below = 1UL << (row + 1);
                if (current.EndsExpandedUpgrades)
                {
                    upgrades |= below;
                    continue;
                }
                if (dividers == SortDividerMode.Off) continue;
                var next = _routeRows[index + 1];
                if (!next.StartsRoute) continue;
                if (!current.StartsRoute || (index + 1 != _firstUseRow && current.Counterpart is { } left &&
                    next.Counterpart is { } right && left != right && _differentSortSection(left, right, dividers)))
                    sort |= below;
            }
            return (sort, upgrades);
        }

        private void AppendRoute(Player player, EncyclopediaRelation relation, bool toggle = false)
        {
            if (relation.Method == EncyclopediaMethod.Upgrade)
                _cells.Add(new RouteCell(relation, relation.Output, quality: relation.Quality - 1));
            if (relation.RemainingItemCost > 0)
                _cells.Add(new RouteCell(relation, null, relation.RemainingItemCost, relation.RemainingItemCost));
            foreach (var input in relation.Inputs)
                _cells.Add(new RouteCell(relation, input.Item, input.Amount, input.Amount));
            // Keep the process arrow with the first result.
            if (_cells.Count % Columns == Columns - 1) _cells.Add(null);
            int processIndex = _cells.Count;
            _cells.Add(null);
            EncyclopediaYield? draw = null;
            foreach (var output in relation.Outputs)
            {
                if (relation.Outputs.Count > 1 && !EncyclopediaCatalog.CanShowItem(player, output.Item, _knownOnly)) continue;
                if (output.TotalWeight > 0f && relation.Method is not (EncyclopediaMethod.Spawn or EncyclopediaMethod.Grow)) draw ??= output;
                _cells.Add(new RouteCell(relation, output.Item, output.Min, output.Max, relation.Quality, yield: output,
                    upgradeToggle: toggle));
            }
            _cells[processIndex] = new RouteCell(relation, relation.ProcessItem, process: true, yield: draw);
            FinishRow();
        }

        private void FinishRow()
        {
            while (_cells.Count % Columns != 0) _cells.Add(null);
        }

        internal bool CollapseUpgrades()
        {
            if (_expandedUpgrades.Count == 0) return false;
            _expandedUpgrades.Clear();
            return true;
        }
    }
}
