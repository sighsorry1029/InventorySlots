using System;
using System.Collections.Generic;
using ItemData = ItemDrop.ItemData;
using AppearanceShape = System.ValueTuple<ItemDrop.ItemData.ItemType, Skills.SkillType, ItemDrop.ItemData.AnimationState, ItemDrop.ItemData.ItemType, string>;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    [Flags]
    private enum AppearanceBrowseFilter { All = 0, Favorites = 1, Melee = 2, Ranged = 4, Magic = 8, Gear = 16 }

    private sealed class AppearanceBrowseCatalog
    {
        private sealed class Entry
        {
            internal readonly ItemData Item;
            internal readonly string Key;
            internal readonly bool SuppliesLook;
            internal readonly string? PickupName;
            internal readonly SortKey GroupOrder, TierOrder;
            internal readonly AppearanceBrowseFilter Group;
            internal readonly List<ItemData> Targets = new();
            internal string? SearchText;
            internal bool Known, Favorite, Hidden;
            internal SortKey? AppliedOrder;
            internal bool Applied => Known && AppliedOrder != null;
            internal ItemData? Target;

            internal Entry(ItemData look, Dictionary<string, (string Section, int Rank, int DividerRank)> groupRanks, bool suppliesLook)
            {
                Item = look;
                Key = NativeTransmogKey(look);
                SuppliesLook = suppliesLook;
                AppearancePickupNames.TryGetValue(Key, out PickupName);
                Group = !IsNativeHandTransmogTarget(look) ? AppearanceBrowseFilter.Gear : GetAdditionalWeaponSection(look.m_shared.m_skillType) switch
                {
                    "ranged" => AppearanceBrowseFilter.Ranged,
                    "magic" => AppearanceBrowseFilter.Magic,
                    _ => AppearanceBrowseFilter.Melee
                };
                if (!groupRanks.TryGetValue(AppearanceBrowseSlotId(look), out var family))
                    family = ("", int.MaxValue, int.MaxValue);
                int tier = AppearanceTiers.TryGetValue(Key, out int value) ? value : int.MinValue;
                string name = GetLocalizedItemName(look);
                GroupOrder = new SortKey(tier, family.Rank, (int)Group, "", 0, name, family.DividerRank);
                string setKey = GetCraftingEquipmentSetKey(look);
                // Give identified sets one subgroup before loose gear in the same tier.
                // An ungrouped piece must not split a set based on its slot rank.
                TierOrder = setKey.Length == 0 ? GroupOrder :
                    new SortKey(tier, -1, (int)Group, setKey, GetCraftingEquipmentSlotOrder(look), name);
            }
        }

        private IReadOnlyList<ItemData> _catalog = Array.Empty<ItemData>();
        private readonly List<Entry> _entries = new();
        private Dictionary<string, (string Section, int Rank, int DividerRank)> _groupRanks = new(StringComparer.Ordinal);
        private readonly Dictionary<string, Entry> _byKey = new(StringComparer.Ordinal);
        private readonly List<ItemData> _worn = new(), _latestWorn = new();
        private readonly Dictionary<ItemData, (string Original, string Applied)> _equipment = new();
        private readonly List<AppearanceShape> _wornShapes = new();
        private bool _crossFamily;
        private readonly List<(Entry Entry, bool Hidden)> _visible = new();
        private string _query = "";
        private CraftingRecipeSortMode _sort;

        internal int Count => _visible.Count;
        internal AppearanceBrowseFilter Filter { get; private set; }
        internal AppearanceBrowseFilter EquippedGroups { get; private set; }

        internal IReadOnlyList<ItemData> TargetsFor(ItemData look) =>
            _byKey.TryGetValue(NativeTransmogKey(look), out var entry) && ReferenceEquals(entry.Item, look)
                ? entry.Targets : Array.Empty<ItemData>();

        internal IReadOnlyList<ItemData> TargetsAt(int index) => _visible[index].Entry.Targets;

        internal (string Key, ItemData Item, bool Known, bool Favorite, ItemData Target, bool Applied) this[int index]
        {
            get
            {
                var (entry, hidden) = _visible[index];
                return hidden ? (NativeLookHidden, entry.Target!, true, false, entry.Target!, true) :
                    (entry.Key, entry.Item, entry.Known, entry.Favorite, entry.Target!, entry.Applied);
            }
        }

        internal void Update(Player player, AppearanceBrowseFilter filter, string query, CraftingRecipeSortMode mode)
        {
            var catalog = GetAllNativeAppearanceLooks();
            var groupRanks = GetEquipmentFamilySortRanks();
            bool newCatalog = !ReferenceEquals(catalog, _catalog) || !ReferenceEquals(groupRanks, _groupRanks);
            query = query.Trim();
            bool changed = newCatalog || mode != _sort || query != _query;
            if (newCatalog)
            {
                _entries.Clear();
                _byKey.Clear();
                _groupRanks = groupRanks;
                for (int i = 0; i < catalog.Count; i++)
                {
                    var entry = new Entry(catalog[i], _groupRanks, suppliesLook: true);
                    _entries.Add(entry);
                    _byKey.Add(entry.Key, entry);
                }
                _catalog = catalog;
            }
            CollectEquippedAppearanceItems(player, _latestWorn);
            bool rebuildTargets = newCatalog || _crossFamily != AllowCrossFamilyWeaponLooks || _worn.Count != _latestWorn.Count;
            for (int i = 0; i < _latestWorn.Count && !rebuildTargets; i++)
                rebuildTargets = !ReferenceEquals(_worn[i], _latestWorn[i]) || _wornShapes[i] != NativeTransmogShape(_latestWorn[i]);
            if (rebuildTargets)
            {
                for (int i = _entries.Count - 1; i >= catalog.Count; i--)
                {
                    _byKey.Remove(_entries[i].Key);
                    _entries.RemoveAt(i);
                }
                _worn.Clear();
                _wornShapes.Clear();
                foreach (var item in _latestWorn)
                {
                    // The actual item can receive a look even if it doesn't supply a candidate mesh of its own.
                    AddEquippedOriginal(item);
                    _worn.Add(item);
                    _wornShapes.Add(NativeTransmogShape(item));
                }
                _crossFamily = AllowCrossFamilyWeaponLooks;
                changed = true;
            }
            _equipment.Clear();
            foreach (var item in _worn)
                _equipment.Add(item, (NativeTransmogKey(item), GetDisplayedLook(item, GetNativeTransmogLook(player, item))));
            EquippedGroups = AppearanceBrowseFilter.All;
            var acquired = GetNativeAppearanceAcquisitions(player);
            var favorites = GetAppearanceLookFavorites(player);
            foreach (var entry in _entries)
            {
                if (rebuildTargets)
                {
                    entry.Targets.Clear();
                    foreach (var target in _worn)
                        if (entry.Key == _equipment[target].Original || entry.SuppliesLook && IsNativeTransmogCompatible(target, entry.Item))
                            entry.Targets.Add(target);
                }
                entry.Target = entry.Targets.Count > 0 ? entry.Targets[0] : null;
                if (entry.Target == null)
                {
                    entry.AppliedOrder = null;
                    continue;
                }
                EquippedGroups |= entry.Group;
                bool known = !NativeLookRequiresDiscovery(entry.Key) || acquired.Has(entry.Key, entry.PickupName), hidden = false;
                SortKey? appliedOrder = null;
                foreach (var target in entry.Targets)
                {
                    var state = _equipment[target];
                    if (entry.Key == state.Original)
                    {
                        known = true;
                        entry.Target = target;
                        hidden = state.Applied == NativeLookHidden;
                    }
                    if (entry.Key == (state.Applied == NativeLookOriginal ? state.Original : state.Applied) &&
                        _byKey.TryGetValue(state.Original, out var equippedEntry))
                    {
                        if (appliedOrder == null || SortKeyComparerCore.Compare(equippedEntry.GroupOrder, appliedOrder,
                                CraftingRecipeSortMode.GroupThenTier) < 0)
                            appliedOrder = equippedEntry.GroupOrder;
                    }
                }
                bool favorite = entry.SuppliesLook && known && favorites.Contains(entry.Key);
                changed |= entry.Known != known || entry.Favorite != favorite ||
                    entry.Hidden != hidden || !ReferenceEquals(entry.AppliedOrder, appliedOrder);
                entry.Known = known;
                entry.Favorite = favorite;
                entry.AppliedOrder = appliedOrder;
                entry.Hidden = hidden;
            }
            if (filter != AppearanceBrowseFilter.Favorites && (EquippedGroups & filter) != filter)
                filter = AppearanceBrowseFilter.All;
            changed |= Filter != filter;
            if (!changed) return;
            Filter = filter;
            _sort = mode;
            _query = query;
            string[] words = query.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            _visible.Clear();
            foreach (var entry in _entries)
            {
                if (entry.Target == null || (filter != AppearanceBrowseFilter.All && filter != AppearanceBrowseFilter.Favorites &&
                    entry.Group != filter)) continue;
                if (entry.Hidden && filter != AppearanceBrowseFilter.Favorites &&
                    (words.Length == 0 || Matches(words, HiddenSearchText(entry.Target))))
                    _visible.Add((entry, true));
                if (filter == AppearanceBrowseFilter.Favorites && !entry.Favorite) continue;
                if (words.Length > 0 && (!entry.Known ||
                    !Matches(words, entry.SearchText ??= LookSearchText(entry.Item, entry.Key)))) continue;
                _visible.Add((entry, false));
            }
            _visible.Sort(CompareRows);
        }

        private void AddEquippedOriginal(ItemData? item)
        {
            if (item == null || !CanCommitNativeAppearance(item)) return;
            string key = NativeTransmogKey(item);
            if (key.Length == 0 || _byKey.ContainsKey(key)) return;
            var entry = new Entry(item, _groupRanks, suppliesLook: false);
            _entries.Add(entry);
            _byKey.Add(key, entry);
        }

        internal bool ChangesDisplayedLook(ItemData target, string previewLook) =>
            _equipment.TryGetValue(target, out var equipment) && equipment.Applied != previewLook;

        internal bool DisplaysEquippedLook(ItemData target, string key) =>
            _equipment.TryGetValue(target, out var equipment) &&
            key == (equipment.Applied == NativeLookOriginal ? equipment.Original : equipment.Applied);

        internal bool CanPreviewOriginal(Player player, ItemData? target, AppearancePreview? preview)
        {
            if (target == null || !_equipment.TryGetValue(target, out var equipment)) return false;
            string look = preview?.Key ?? equipment.Applied;
            if (look == NativeLookOriginal) return false;
            if (look != equipment.Original) return true;
            return SupportsNativeAppearanceStyles(target) &&
                (preview?.Variant ?? GetNativeTransmogVariant(player, target, target)) != target.m_variant;
        }

        private string GetDisplayedLook(ItemData target, string registeredLook)
        {
            if (registeredLook == NativeLookOriginal) return NativeLookOriginal;
            if (registeredLook == NativeLookHidden) return CanHideNativeTransmog(target) ? NativeLookHidden : NativeLookOriginal;
            // The renderer falls back to the actual item if a mod look disappears or changes shape.
            ItemData? look = _byKey.TryGetValue(registeredLook, out var entry) ? entry.Item : ResolveNativeLookPrefab(registeredLook);
            return IsNativeTransmogCompatible(target, look) ? registeredLook : NativeLookOriginal;
        }

        private static string LookSearchText(ItemData item, string key)
        {
            var parts = new List<string> { key };
            AddCraftingSearchLocalizedNameParts(parts, item.m_shared.m_name);
            return string.Join(" ", parts);
        }

        private static string HiddenSearchText(ItemData target)
        {
            var parts = new List<string> { "Hidden", NativeTransmogKey(target) };
            AddCraftingSearchLocalizedNameParts(parts, "$inventoryslots_pov_hidden");
            AddCraftingSearchLocalizedNameParts(parts, AppearanceBrowseSlotKey(target));
            AddCraftingSearchLocalizedNameParts(parts, target.m_shared.m_name);
            return string.Join(" ", parts);
        }

        private static bool Matches(string[] words, string text)
        {
            foreach (string word in words)
                if (text.IndexOf(word, StringComparison.OrdinalIgnoreCase) < 0) return false;
            return true;
        }

        private static int Bucket((Entry Entry, bool Hidden) row) =>
            row.Hidden || row.Entry.Applied ? 0 : row.Entry.Favorite ? 1 : row.Entry.Known ? 2 : 3;

        // The equipped item owns a registration even when it wears another family's look.
        private static SortKey GroupOrder((Entry Entry, bool Hidden) row) =>
            row.Hidden ? row.Entry.GroupOrder : row.Entry.AppliedOrder ?? row.Entry.GroupOrder;

        internal bool StartsSortSection(int index, SortDividerMode dividers)
        {
            var previous = _visible[index - 1];
            var current = _visible[index];
            int bucket = Bucket(current);
            if (bucket == 0 || bucket != Bucket(previous)) return false;
            if (_sort == CraftingRecipeSortMode.TierThenGroup)
                return SortBoundaryGeometry.Different(previous.Entry.TierOrder, current.Entry.TierOrder, _sort, dividers);
            return SortBoundaryGeometry.Different(GroupOrder(previous), GroupOrder(current), _sort, dividers);
        }

        private int CompareRows((Entry Entry, bool Hidden) a, (Entry Entry, bool Hidden) b)
        {
            int bucket = Bucket(a);
            int comparison = bucket.CompareTo(Bucket(b));
            if (comparison == 0)
            {
                if (bucket != 0 && _sort == CraftingRecipeSortMode.TierThenGroup)
                    comparison = SortKeyComparerCore.Compare(a.Entry.TierOrder, b.Entry.TierOrder, _sort);
                else
                    comparison = SortKeyComparerCore.Compare(GroupOrder(a), GroupOrder(b), CraftingRecipeSortMode.GroupThenTier);
            }
            return comparison == 0 ? string.CompareOrdinal(a.Entry.Key, b.Entry.Key) : comparison;
        }
    }

    private static bool IsEquippedAppearanceTarget(Player player, ItemData target)
    {
        if (!CanCommitNativeAppearance(target) || target.m_stack != 1 ||
            !ReferenceEquals(player.GetInventory().GetItemAt(target.m_gridPos.x, target.m_gridPos.y), target)) return false;
        var channels = IsNativeHandTransmogTarget(target) ? HandRuntime.Channels : AppearanceRuntime.Channels;
        foreach (var channel in channels)
            if (channel.Accepts(target.m_shared.m_itemType) && ReferenceEquals(channel.Equipped(player), target))
                return true;
        return false;
    }

    private static void CollectEquippedAppearanceItems(Player player, List<ItemData> result)
    {
        result.Clear();
        var inventory = player.GetInventory();
        void Add(AppearanceChannel[] channels)
        {
            foreach (var channel in channels)
            {
                var item = channel.Equipped(player);
                if (item == null || item.m_stack != 1 || !CanCommitNativeAppearance(item) ||
                    !channel.Accepts(item.m_shared.m_itemType) || result.Contains(item) ||
                    !ReferenceEquals(inventory.GetItemAt(item.m_gridPos.x, item.m_gridPos.y), item)) continue;
                result.Add(item);
            }
        }
        Add(AppearanceRuntime.Channels);
        if (_nativeHandAppearanceHarmony != null) Add(HandRuntime.Channels);
    }

    private static string AppearanceBrowseSlotKey(ItemData look) => "$inventoryslots_transmog_slot_" + AppearanceBrowseSlotId(look);

    private static string AppearanceBrowseSlotId(ItemData look)
    {
        string? family = NativeAppearanceFamily(look);
        return family == null || family.StartsWith("weapon.", StringComparison.Ordinal) ? "weapon" : family;
    }
}
