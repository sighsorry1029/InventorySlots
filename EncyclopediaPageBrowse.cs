using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using RowInputs = (InventorySlots.InventorySlotsPlugin.ItemClassifierInputs Classifier, string? Family, string Set, int RecipeTier, bool HasConsumeEffect);

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    private sealed partial class EncyclopediaPage
    {
        private sealed class Row
        {
            internal readonly EncyclopediaItem Item;
            internal readonly string Group;
            internal readonly SortKey Order, TierOrder;
            internal readonly RowInputs Inputs;
            internal string? Search;
            internal string? DisplayedOwner, ChoiceOwner, CachedOwner;
            internal bool InSourceChoices, CheckedCache;
            internal int SourceQueueIndex = -1;
            internal bool Known, Learned, Favorite;

            internal static RowInputs ReadInputs(EncyclopediaItem item)
            {
                var data = item.Data;
                if (data == null) return default;
                return (new ItemClassifierInputs(data), GetMeleeFamilyId(data), GetCraftingEquipmentSetKey(data),
                    item.Recipes.Count == 0 ? int.MinValue : GetCraftingRecipeResourceTier(item.Recipes[0]),
                    data.m_shared.m_consumeStatusEffect != null);
            }

            internal Row(EncyclopediaItem item, Dictionary<string, List<string>> groupOrders, RowInputs inputs)
            {
                Item = item;
                Inputs = inputs;
                var data = item.Data;
                if (data == null)
                {
                    Group = "";
                    int kindRank = CraftingRecipeGroupFilters.Count + (int)item.Kind;
                    Order = TierOrder = new SortKey(0, kindRank, kindRank, "", 0, DisplayName(item));
                    return;
                }
                Group = GetDisplayItemGroupId(data);
                int bigRank = GetItemBigGroupRank(Group);
                int rank = GetItemPredefinedGroupRank(data, Group, bigRank, groupOrders, craftingFamilies: true);
                int tier = Math.Max(GetInventoryItemResourceTier(data, null), inputs.RecipeTier);
                string label = GetLocalizedItemName(data);
                string set = inputs.Set;
                int slot = GetCraftingEquipmentSlotOrder(data);
                Order = new SortKey(tier, rank, bigRank, set, slot, label, ItemGroupRegistry.GetDividerGroupRank(Group, rank, groupOrders));
                TierOrder = set.Length == 0 ? Order : new SortKey(tier, -1, bigRank, set, slot, label);
            }

            internal bool Matches(string[] tokens)
            {
                if (tokens.Length == 0) return true;
                if (Search == null)
                {
                    var names = new List<string> { Item.Id };
                    AddCraftingSearchLocalizedNameParts(names, Item.NameToken);
                    Search = string.Join(" ", names);
                }
                foreach (string token in tokens)
                    if (Search.IndexOf(token, StringComparison.OrdinalIgnoreCase) < 0) return false;
                return true;
            }
        }

        private readonly Dictionary<EncyclopediaItem, Row> _rows = new();
        private readonly List<EncyclopediaItem> _itemsWithRowInputs = new();
        private readonly List<Row> _results = new();
        private bool _detailOrderDirty;
        private int _classificationVersion = -1, _rowLanguage = -1;
        private (int ClassifierEpoch, int RecipeList) _rowInputVersion;
        private bool _returningToRows;
        private ReturningRowCheck? _returnCheck;
        private bool _resultsDirty = true, _visibilityChecked, _knownOnly;
        private readonly List<Row> _pendingSources = new();
        private readonly List<Row> _railSources = new(), _pickerSources = new();
        private readonly Dictionary<string, int> _sourceCounts = new(StringComparer.Ordinal);
        private readonly Dictionary<int, int> _sourceGroupCounts = new();
        private readonly List<string> _sourceChoices = new();
        private readonly HashSet<string> _duplicateSourceNames = new(StringComparer.OrdinalIgnoreCase);
        private string? _selectedSource;
        private int _availableSourceGroups = -1;
        private int _sourceChoicesVersion, _nextSource, _gridSourceCount, _requiredSourceCount, _sourceWorkFrame;
        private (int First, int Capacity, int End) _sourceViewport;
        private bool _awaitingSourceHints, _showingSourcePreview, _sourcePreviewChanged;
        private bool WaitingForSources => _nextSource < _gridSourceCount && !_showingSourcePreview;
        private readonly BrowserSourceRequests _sourceRequests = new();
        private Dictionary<string, AssetBundle>? _sourceBundles;
        private CraftingRecipeSortMode ListGroupOrTier => _listSort == CodexListSort.Tier && !ListByMod
            ? CraftingRecipeSortMode.TierThenGroup : CraftingRecipeSortMode.GroupThenTier;
        private float _checkProviderAt;
        private SortDividerMode _gridDividerMode;
        private bool _gridDirty = true;

        // A detail link can lead back to the grid and launch a different search.
        // Store the browsing context with each visit so older searches still restore.
        private sealed class Visit
        {
            internal string? Id, Selected, Source;
            internal string Group = "", Query = "";
            internal string? SelectedUse;
            internal int OutputFilter;
            internal EncyclopediaKind? Kind;
            internal int GridFirst;
            internal int? DetailFirst;
            internal CodexListSort ListSort;
            internal CraftingRecipeSortMode DetailSort;
        }

        private readonly List<Visit> _history = new() { new Visit() };
        private int _historyIndex;

        private readonly List<string> _recentIds = new();
        private readonly List<EncyclopediaItem> _recentShortcuts = new();

        private void RememberRecent(string id)
        {
            if (_recentIds.Count > 0 && _recentIds[0] == id) return;
            _recentIds.Remove(id);
            if (_recentIds.Count == EncyclopediaDetail.HeaderSlots) _recentIds.RemoveAt(_recentIds.Count - 1);
            _recentIds.Insert(0, id);
        }

        private void RefreshRecentShortcuts()
        {
            _recentShortcuts.Clear();
            if (!IsDetail)
            {
                foreach (var id in _recentIds)
                    if (_catalog.Items.TryGetValue(id, out var item) && Visible(item, _knownOnly))
                        _recentShortcuts.Add(item);
            }
            _detail.DrawRecentShortcuts(_recentShortcuts);
        }

        private HashSet<string> Favorites => GetClientPlayerState(GetPlayerId(_view.Player), true)!.EncyclopediaFavorites;
        private bool Visible(EncyclopediaItem item, bool? knownOnly = null) =>
            EncyclopediaCatalog.CanShowItem(_view.Player, item, knownOnly ?? EncyclopediaKnownOnly);

        private sealed class ReturningRowCheck(List<EncyclopediaItem> items)
        {
            private int _next;
            internal (int, int) Version { get; private set; }
            internal readonly List<Row> Changes = new();
            internal int Frame = Time.frameCount;
            internal bool Complete => _next == items.Count;

            internal IEnumerable<EncyclopediaItem> NextBatch((int, int) version)
            {
                if (_next == 0) Version = version;
                Frame = Time.frameCount;
                int end = Math.Min(_next + 96, items.Count);
                while (_next < end) yield return items[_next++];
            }
        }

        private void ContinueSourceSearch()
        {
            if (IsDetail || _nextSource >= _pendingSources.Count || _sourceWorkFrame == Time.frameCount) return;
            // Group/tier sorting needs no owners. Only verify picker choices while the popup is open.
            if (_nextSource >= _requiredSourceCount && !_sourcePicker.IsOpen) return;
            if (_awaitingSourceHints && CodexSourceCache.IsReady)
            {
                _awaitingSourceHints = false;
                _sourceWorkFrame = Time.frameCount;
                _resultsDirty = true;
                _view.RefreshAt = 0f;
                return;
            }
            bool foreground = WaitingForSources;
            if (!foreground && (_returningToRows || _returnCheck != null || Time.unscaledTime >= _view.RefreshAt)) return;
            _sourceWorkFrame = Time.frameCount;
            if (!PrepareBrowserVanillaAssets()) return;

            // Keep background work below the budget for a list the player is actively waiting for.
            float start = Time.realtimeSinceStartup;
            float budget = foreground ? .0015f : .00035f;
            _pendingSources[_nextSource].Item.PrefabOwners?.PrepareBulk();
            if (Time.realtimeSinceStartup - start >= budget) return;
            int boundary = _nextSource < _gridSourceCount ? _gridSourceCount :
                _nextSource < _requiredSourceCount ? _requiredSourceCount : _pendingSources.Count;
            PrioritizeVisibleSources(boundary);
            int end = Math.Min(_nextSource + (foreground ? 24 : 4), boundary);
            bool choicesChanged = false;
            for (int index = _nextSource; index < end; index++)
            {
                if (Time.realtimeSinceStartup - start >= budget) break;
                var row = _pendingSources[index];
                // Start subsequent lookups while Unity is loading the front row. Publish in queue order
                // so cached group boundaries and picker counts change together at the same checkpoints.
                if (!_sourceRequests.TryResolve(row.Item, ref _sourceBundles) || index != _nextSource) continue;
                _nextSource++;
                string? owner = row.Item.SourceOwner;
                if (row.InSourceChoices && row.ChoiceOwner != owner)
                {
                    if (row.ChoiceOwner is { } old && --_sourceCounts[old] == 0)
                    {
                        _sourceCounts.Remove(old);
                        choicesChanged = true;
                    }
                    if (owner != null) choicesChanged |= CountSource(owner);
                    row.ChoiceOwner = owner;
                }
                if (_nextSource <= _gridSourceCount && row.DisplayedOwner != owner)
                    _sourcePreviewChanged = true;
                else if (_selectedSource != null && !row.InSourceChoices && row.DisplayedOwner != owner)
                {
                    // Sibling categories are verified on the idle budget without rebuilding the grid.
                    if (row.DisplayedOwner == _selectedSource) AdjustSourceGroups(row, -1);
                    if (owner == _selectedSource) AdjustSourceGroups(row, 1);
                }
            }
            if (choicesChanged) UpdateSourceChoices();
            if (_nextSource == _gridSourceCount && (foreground || _sourcePreviewChanged))
            {
                _resultsDirty = true;
                _view.RefreshAt = 0f;
            }
            if (_nextSource == _pendingSources.Count) _sourceBundles = null;
        }

        private void PrioritizeVisibleSources(int boundary)
        {
            int first = _topRow * Columns;
            var viewport = (first, Capacity, boundary);
            if (_sourceViewport == viewport) return;
            _sourceViewport = viewport;
            _sourceRequests.Reprioritize();
            int next = _nextSource;
            int end = Math.Min(first + Capacity, _results.Count);
            for (int i = first; i < end && next < boundary; i++)
            {
                var row = _results[i];
                int index = row.SourceQueueIndex;
                if (index < next || index >= boundary || _pendingSources[index] != row) continue;
                var displaced = _pendingSources[next];
                _pendingSources[index] = displaced;
                displaced.SourceQueueIndex = index;
                _pendingSources[next] = row;
                row.SourceQueueIndex = next++;
            }
        }

        internal void ContinueRowCheck()
        {
            if (_returnCheck == null || _returnCheck.Frame == Time.frameCount || Time.unscaledTime >= _view.RefreshAt) return;
            if (_rowLanguage != _uiLocalizationVersion || _classificationVersion != _itemGroupRulesVersion)
            {
                _view.RefreshAt = 0f;
                return;
            }
            RefreshRows(false);
            if (_resultsDirty) _view.RefreshAt = 0f;
        }

        private void RefreshRows(bool catalogChanged)
        {
            bool returning = _returningToRows;
            _returningToRows = false;
            bool rebuildAll = catalogChanged || _rowLanguage != _uiLocalizationVersion || _classificationVersion != _itemGroupRulesVersion;
            var inputVersion = (ItemClassifierRuntime.Epoch, _recipeListNotificationVersion);
            if (!rebuildAll)
            {
                if (_returnCheck == null && _rowInputVersion == inputVersion) return;
                if (returning)
                {
                    _returnCheck ??= new ReturningRowCheck(_itemsWithRowInputs);
                    _returnCheck.Frame = Time.frameCount;
                }
                if (_returnCheck?.Frame == Time.frameCount) return;
            }

            // A mod can edit shared item data or replace ingredients in place and then refresh crafting.
            EnsureItemClassifierCacheFresh();
            int rulesVersion = _itemGroupRulesVersion, languageVersion = _uiLocalizationVersion;
            inputVersion = (ItemClassifierRuntime.Epoch, _recipeListNotificationVersion);
            // Refreshing food registrations can itself invalidate the grouping rules.
            rebuildAll |= _classificationVersion != rulesVersion || _rowLanguage != languageVersion;
            if (rebuildAll) _returnCheck = null;
            var batch = _returnCheck;
            // If reading mod data interrupts this pass, retry the whole set on re-entry.
            _classificationVersion = -1;
            if (rebuildAll)
            {
                _rows.Clear();
                _itemsWithRowInputs.Clear();
            }
            bool changed = rebuildAll;
            Dictionary<string, List<string>>? orders = null;
            using var tiers = new CraftingResourceTierPass();
            using var classifications = new ItemClassificationPass();
            var items = rebuildAll ? _catalog.Items.Values : batch?.NextBatch(inputVersion) ?? _itemsWithRowInputs;
            foreach (var item in items)
            {
                if (rebuildAll && item.Data != null) _itemsWithRowInputs.Add(item);
                var inputs = Row.ReadInputs(item);
                if (!rebuildAll && _rows[item].Inputs == inputs) continue;
                orders ??= new Dictionary<string, List<string>>(StringComparer.Ordinal);
                var row = new Row(item, orders, inputs);
                if (batch == null) _rows[item] = row;
                else batch.Changes.Add(row);
                changed = true;
            }
            _classificationVersion = rulesVersion;
            _rowLanguage = languageVersion;
            if (batch != null)
            {
                if (!batch.Complete) return;
                // Publish together so filtering and sorting never see a partially updated set.
                changed = batch.Changes.Count != 0;
                foreach (var row in batch.Changes) _rows[row.Item] = row;
                _returnCheck = batch.Version == inputVersion ? null : new ReturningRowCheck(_itemsWithRowInputs);
            }
            _rowInputVersion = batch?.Version ?? inputVersion;
            if (changed)
            {
                _visibilityChecked = false;
                _resultsDirty = true;
                _detailOrderDirty = true;
            }
        }

        internal void Refresh()
        {
            bool restoring = _returningToRows;
            if (restoring) _sourceWorkFrame = Time.frameCount;
            if (GetClientInventoryState().CodexGridColumns != Columns) Layout();
            _catalog.Refresh();
            RefreshRows(!ReferenceEquals(_rowsFromCatalog, _catalog.Items));
            _rowsFromCatalog = _catalog.Items;
            bool knownOnly = EncyclopediaKnownOnly, veiled = HasPlugin(VeiledRecipesGuid);
            // The third-party masking API has no change event. Recheck visible entries
            // on the active page tick and rescan the off-screen entries at a lower rate.
            bool checkAll = !_visibilityChecked || _knownOnly != knownOnly ||
                veiled && !knownOnly && Time.unscaledTime >= _checkProviderAt;
            if (!checkAll && veiled && !knownOnly && _current == null)
            {
                int first = _topRow * Columns, end = Math.Min(first + Capacity, _results.Count);
                for (int i = first; i < end && !checkAll; i++)
                    checkAll = !Visible(_results[i].Item, knownOnly);
            }
            if (checkAll || knownOnly || veiled)
            {
                _knownOnly = knownOnly;
                if (checkAll) _checkProviderAt = Time.unscaledTime + 8f;
                foreach (var row in _rows.Values)
                {
                    // Public player knowledge lookups are inexpensive and also catch
                    // revocations/replacements at equal counts. Only consult the mod's
                    // recipe-level policy on invalidation or a changed item.
                    bool learned = (knownOnly || veiled) && Visible(row.Item, true);
                    if (!checkAll && learned == row.Learned) continue;
                    row.Learned = learned;
                    bool known = knownOnly ? learned : !veiled || learned || Visible(row.Item, false);
                    _resultsDirty |= row.Known != known;
                    row.Known = known;
                }
                _visibilityChecked = true;
            }
            if (_resultsDirty) BuildResults(keepScrollAnchor: _sourcePreviewChanged && _nextSource >= _gridSourceCount);
            if (_view.LookupTarget is { } id && id != _current && _catalog.Items.TryGetValue(id, out var hit) &&
                Visible(hit, knownOnly) && EncyclopediaCatalog.HasVisibleRoute(_view.Player, hit, knownOnly))
            {
                AppendVisit(Capture(id));
                _current = id;
                _gridDirty = true;
            }
            if (_current != null)
            {
                if (_catalog.Items.TryGetValue(_current, out var current) && Visible(current, knownOnly))
                {
                    _grid.gameObject.SetActive(false);
                    _scrollRect.gameObject.SetActive(false);
                    RefreshRecentShortcuts();
                    _detail.Show(current, knownOnly, _detailOrderDirty);
                    _detailOrderDirty = false;
                    if (_detail.HasCells) RememberRecent(_current);
                    else { _selected = _current; _current = null; }
                }
                else _current = null;
                if (_current == null)
                {
                    _history[_historyIndex].Id = null;
                    _gridDirty = true;
                }
            }
            if (_current == null)
            {
                _grid.gameObject.SetActive(true);
                _scrollRect.gameObject.SetActive(LastRow > 0);
                _detail.Hide();
                RefreshRecentShortcuts();
                if (_gridDirty || _gridDividerMode != _showCodexSortDividers.Value) DrawGrid();
                else if (restoring)
                {
                    // Native and mod-provided sprites can change without a catalog invalidation.
                    int first = _topRow * Columns;
                    for (int i = 0; i < Capacity && first + i < _results.Count; i++)
                    {
                        var item = _results[first + i].Item;
                        _thumbnails.Bind(_cells[i].Icon, item, GetEncyclopediaNativeIcon(item));
                    }
                }
            }
            RefreshControls(restoring);
            UpdateZoomHint();
        }

        private void BuildResults(bool keepScrollAnchor = false)
        {
            int first = _topRow * Columns;
            string? anchorId = keepScrollAnchor && first > 0 && first < _results.Count ? _results[first].Item.Id : null;
            var words = EncyclopediaSearch.Words(_query);
            _pendingSources.Clear();
            _railSources.Clear();
            _pickerSources.Clear();
            _sourceCounts.Clear();
            _sourceGroupCounts.Clear();
            _nextSource = 0;
            _sourceWorkFrame = Time.frameCount;
            _sourceViewport = default;
            _sourceBundles = null;
            bool byMod = ListByMod;
            bool needGridSources = byMod || _selectedSource != null;
            _availableSourceGroups = _selectedSource == null ? -1 : 0;
            _awaitingSourceHints = !CodexSourceCache.IsReady;
            _showingSourcePreview = _sourcePreviewChanged = false;
            var favorites = Favorites;
            _results.Clear();
            foreach (var row in _rows.Values)
            {
                row.Favorite = favorites.Contains(row.Item.Id);
                bool inKind = row.Known && (!_kind.HasValue || row.Item.Kind == _kind.Value);
                row.InSourceChoices = inKind &&
                    (_selectedGroup == "" || _selectedGroup == row.Group || (_selectedGroup == "favorite" && row.Favorite));
                if (!row.InSourceChoices && (_selectedSource == null || !inKind))
                    continue;

                bool matches = row.Matches(words);
                if (!row.InSourceChoices && !matches) continue;
                string? owner = row.Item.SourceOwner;
                if (owner == null)
                {
                    if (!_awaitingSourceHints && !row.CheckedCache)
                    {
                        row.CheckedCache = true;
                        if (CodexSourceCache.TryGetOwner(row.Item.Id, out string hint)) row.CachedOwner = hint;
                    }
                    owner = row.CachedOwner;
                    if (!row.InSourceChoices) _railSources.Add(row);
                    else if (matches && needGridSources) _pendingSources.Add(row);
                    else _pickerSources.Add(row);
                }
                // The picker describes the category before either the typed name or selected owner is applied.
                if (row.InSourceChoices)
                {
                    row.ChoiceOwner = owner;
                    if (owner != null) CountSource(owner);
                }
                if (!matches) continue;
                if (needGridSources)
                {
                    row.DisplayedOwner = owner;
                    if (_selectedSource != null)
                    {
                        if (_selectedSource != owner) continue;
                        AdjustSourceGroups(row, 1);
                        if (!row.InSourceChoices) continue;
                    }
                    _showingSourcePreview |= owner != null;
                }
                _results.Add(row);
            }
            if (_selectedSource != null && _selectedGroup.Length != 0 && _results.Count == 0 && _pendingSources.Count == 0)
            {
                // Clearing the last ineligible group also widens the picker to the whole kind.
                _selectedGroup = "";
                _topRow = 0;
                BuildResults();
                return;
            }
            _gridSourceCount = _pendingSources.Count;
            _pendingSources.AddRange(_railSources);
            _requiredSourceCount = _pendingSources.Count;
            _pendingSources.AddRange(_pickerSources);
            for (int i = 0; i < _pendingSources.Count; i++) _pendingSources[i].SourceQueueIndex = i;
            UpdateSourceChoices();
            // A cold view waits for one complete result. A warm view already has an
            // order; hold its labels and boundaries steady until verification completes.
            if (byMod && WaitingForSources) _results.Clear();
            var sort = ListGroupOrTier;
            _results.Sort((a, b) =>
            {
                if (byMod)
                {
                    int source = CompareSources(a.DisplayedOwner, b.DisplayedOwner);
                    if (source != 0) return source;
                }
                int result = b.Favorite.CompareTo(a.Favorite);
                return result == 0 ? CompareRows(a, b, sort) : result;
            });
            _resultsDirty = false;
            _gridDirty = true;
            if (anchorId != null)
            {
                int found = _results.FindIndex(row => row.Item.Id == anchorId);
                if (found >= 0) _topRow = found / Columns;
            }
            if (_results.Count > 0 || !WaitingForSources) _topRow = Mathf.Clamp(_topRow, 0, LastRow);
        }

        private static int CompareSources(string? a, string? b)
        {
            if (a == b) return 0;
            static int Rank(string? owner) => owner == "" ? 0 : owner == null || owner == CodexSourceCache.Unknown ? 2 : 1;
            int rank = Rank(a).CompareTo(Rank(b));
            if (rank != 0 || a == null || b == null) return rank;
            int byName = StringComparer.OrdinalIgnoreCase.Compare(CodexSourceCache.OwnerName(a), CodexSourceCache.OwnerName(b));
            return byName == 0 ? StringComparer.Ordinal.Compare(a, b) : byName;
        }

        private bool CountSource(string owner)
        {
            _sourceCounts.TryGetValue(owner, out int count);
            _sourceCounts[owner] = count + 1;
            return count == 0;
        }

        private void AdjustSourceGroups(Row row, int change)
        {
            if (GroupBits.TryGetValue(row.Group, out int bit)) Adjust(bit);
            if (row.Favorite) Adjust(GroupBits["favorite"]);

            void Adjust(int groupBit)
            {
                _sourceGroupCounts.TryGetValue(groupBit, out int count);
                count += change;
                _sourceGroupCounts[groupBit] = count;
                if (count > 0) _availableSourceGroups |= groupBit;
                else _availableSourceGroups &= ~groupBit;
            }
        }

        private void UpdateSourceChoices()
        {
            if (_sourceChoices.Count == _sourceCounts.Count && _sourceChoices.TrueForAll(_sourceCounts.ContainsKey)) return;
            _sourceChoices.Clear();
            _sourceChoices.AddRange(_sourceCounts.Keys);
            _sourceChoices.Sort(CompareSources);
            _duplicateSourceNames.Clear();
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string owner in _sourceChoices)
            {
                string label = CodexSourceCache.OwnerName(owner);
                if (!names.Add(label)) _duplicateSourceNames.Add(label);
            }
            _sourceChoicesVersion++;
        }

        private string GetSourceLabel(string? owner)
        {
            if (owner == null) return EncyclopediaText("all_sources");
            if (owner == CodexSourceCache.Unknown) return EncyclopediaText("unknown_mod");
            string name = CodexSourceCache.OwnerName(owner);
            return owner.Length != 0 && _duplicateSourceNames.Contains(name) ? name + " (" + owner + ")" : name;
        }

        private void SelectSource(string? owner)
        {
            if (!CanInteract || IsDetail || _selectedSource == owner) return;
            _selectedSource = owner;
            QueryChanged();
        }

        private static int CompareRows(Row a, Row b, CraftingRecipeSortMode sort)
        {
            int result = sort == CraftingRecipeSortMode.TierThenGroup
                ? SortKeyComparerCore.Compare(a.TierOrder, b.TierOrder, sort)
                : SortKeyComparerCore.Compare(a.Order, b.Order, sort);
            return result == 0 ? StringComparer.Ordinal.Compare(a.Item.Id, b.Item.Id) : result;
        }

        private int GetOutputGroups(EncyclopediaItem item)
        {
            var row = _rows[item];
            int groups = GroupBits.TryGetValue(row.Group, out int bit) ? bit : 0;
            return row.Favorite ? groups | GroupBits["favorite"] : groups;
        }

        private void QueryChanged()
        {
            _resultsDirty = true;
            _topRow = 0;
            _selected = null;
            if (_historyIndex + 1 < _history.Count) _history.RemoveRange(_historyIndex + 1, _history.Count - _historyIndex - 1);
            BuildResults();
            RefreshControls();
            DrawGrid();
        }

        private void SelectKind(EncyclopediaKind? kind)
        {
            if (!CanInteract) return;
            if (IsDetail || _kind != kind)
                OpenFilteredList(kind, _selectedGroup == "favorite" ? "favorite" : "");
        }

        private void SelectGroup(string group)
        {
            if (!CanInteract) return;
            if (IsDetail)
            {
                _detail.ToggleOutputFilter(GroupBits[group]);
                return;
            }
            OpenFilteredList(group == "favorite" ? _kind : EncyclopediaKind.Item, _selectedGroup == group ? "" : group);
        }

        private void OpenFilteredList(EncyclopediaKind? kind, string group)
        {
            if (IsDetail)
            {
                var list = Capture(null);
                list.Kind = kind;
                list.Group = group;
                list.GridFirst = 0;
                list.Selected = null;
                PushVisit(list);
            }
            else
            {
                _kind = kind;
                _selectedGroup = group;
                QueryChanged();
            }
        }

        private void SearchChanged(string text)
        {
            string query = text.Trim();
            if (query == _query || !CanInteract) return;
            if (IsDetail)
            {
                var search = Capture(null);
                search.Query = query;
                search.Source = null;
                search.Group = "";
                search.Kind = null;
                search.Selected = null;
                search.GridFirst = 0;
                PushVisit(search, keepSearchFocus: true);
                return;
            }
            _query = query;
            QueryChanged();
        }

        private void ToggleSort()
        {
            if (!CanInteract || (!IsDetail && !CanChooseListSort)) return;
            var state = GetClientPlayerState(GetPlayerId(_view.Player), true)!;
            var previousList = state.EncyclopediaListSort;
            var previousDetail = state.EncyclopediaSort;
            state.EncyclopediaListSort = IsDetail ? previousList ?? _listSort : _listSort switch
            {
                CodexListSort.Group => CodexListSort.Tier,
                CodexListSort.Tier => CodexListSort.Mod,
                _ => CodexListSort.Group
            };
            if (IsDetail)
                state.EncyclopediaSort = _detailSort == CraftingRecipeSortMode.GroupThenTier
                    ? CraftingRecipeSortMode.TierThenGroup : CraftingRecipeSortMode.GroupThenTier;
            if (!SaveClientState())
            {
                state.EncyclopediaListSort = previousList;
                state.EncyclopediaSort = previousDetail;
                return;
            }
            if (IsDetail)
            {
                _detailSort = state.EncyclopediaSort!.Value;
                _detailOrderDirty = true;
                Refresh();
            }
            else
            {
                _listSort = state.EncyclopediaListSort.Value;
                QueryChanged();
            }
        }

        private void ToggleFavorite(string id)
        {
            var favorites = Favorites;
            bool added = favorites.Add(id);
            if (!added) favorites.Remove(id);
            if (!SaveClientState())
            {
                if (added) favorites.Remove(id);
                else favorites.Add(id);
                return;
            }
            BuildResults();
            if (_selectedSource != null) RefreshControls();
            DrawGrid();
        }

        private void ClearFavorites()
        {
            if (IsDetail && (_detail.AvailableGroups & GroupBits["favorite"]) == 0) return;
            var favorites = Favorites;
            if (favorites.Count == 0) return;
            var old = favorites.ToArray();
            favorites.Clear();
            if (!SaveClientState()) { favorites.UnionWith(old); return; }
            _detailOrderDirty = _resultsDirty = true;
            Refresh();
        }

        private void OpenItem(string id)
        {
            if (!CanInteract || id == _current || !_catalog.Items.TryGetValue(id, out var item)) return;
            bool knownOnly = EncyclopediaKnownOnly;
            if (!Visible(item, knownOnly)) return;
            if (!IsDetail) _selected = id;
            if (EncyclopediaCatalog.HasVisibleRoute(_view.Player, item, knownOnly))
                PushVisit(Capture(id));
            else if (!IsDetail)
            {
                DrawGrid();
                _chrome.Refresh(false);
            }
        }

        private Visit Capture(string? id) => new()
        {
            Id = id, Selected = _selected, Kind = _kind, Group = _selectedGroup, Query = _query, Source = _selectedSource,
            ListSort = _listSort, DetailSort = _detailSort, GridFirst = _topRow * Columns
        };

        private void SaveLocation()
        {
            var visit = Capture(_current);
            if (IsDetail)
            {
                visit.DetailFirst = _detail.HistoryEndpoint;
                visit.SelectedUse = _detail.SelectedUse;
                visit.OutputFilter = _detail.OutputFilter;
            }
            _history[_historyIndex] = visit;
        }

        private void PushVisit(Visit visit, bool keepSearchFocus = false)
        {
            AppendVisit(visit);
            RestoreLocation(keepSearchFocus);
        }

        private void AppendVisit(Visit visit)
        {
            SaveLocation();
            if (_historyIndex + 1 < _history.Count) _history.RemoveRange(_historyIndex + 1, _history.Count - _historyIndex - 1);
            if (_history.Count == 128) _history.RemoveAt(0);
            _history.Add(visit);
            _historyIndex = _history.Count - 1;
        }

        private void MoveHistory(int direction)
        {
            if (!CanInteract) return;
            int next = _historyIndex + direction;
            if (next < 0 || next >= _history.Count) return;
            SaveLocation();
            _historyIndex = next;
            RestoreLocation();
        }

        private void RestoreLocation(bool keepSearchFocus = false)
        {
            var visit = _history[_historyIndex];
            _current = visit.Id;
            _topRow = visit.GridFirst / Columns;
            _resultsDirty |= _query != visit.Query || _selectedGroup != visit.Group || _kind != visit.Kind || _selectedSource != visit.Source;
            _kind = visit.Kind;
            if (IsDetail)
            {
                _detailOrderDirty |= _detailSort != visit.DetailSort;
                _detailSort = visit.DetailSort;
            }
            else if (CanChooseListSort)
            {
                _resultsDirty |= _listSort != visit.ListSort;
                _listSort = visit.ListSort;
            }
            _selectedGroup = visit.Group;
            _selectedSource = visit.Source;
            _query = visit.Query;
            _selected = visit.Selected;
            _gridDirty = true;
            if (!keepSearchFocus)
            {
                _search.SetTextWithoutNotify(_query);
                if (SearchFocused) _search.DeactivateInputField();
            }
            Refresh();
            if (_current != null && visit.DetailFirst.HasValue)
                _detail.RestoreView(visit.SelectedUse, visit.DetailFirst.Value, visit.OutputFilter);
            else if (_current == null && !keepSearchFocus && IsGamepadActiveSafe() && EventSystem.current != null)
            {
                int start = _topRow * Columns;
                int index = _results.FindIndex(row => row.Item.Id == _selected) - start;
                if (index < 0 || index >= Capacity) index = 0;
                EventSystem.current.SetSelectedGameObject(_results.Count == 0 ? SortFocusTarget : _cells[index].Button.gameObject);
            }
        }
    }
}
