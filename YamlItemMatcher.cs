using System;
using System.Collections.Generic;
using UnityEngine;
using ItemData = ItemDrop.ItemData;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    // Syntax only: no item, group membership or ObjectDB alias results are cached.
    // Ordinal keys preserve case-sensitive section names and the literal (Clone) suffix.
    private sealed class YamlMatchToken
    {
        public readonly string Clean;
        public readonly string Normalized;
        public readonly string OnceCleaned;
        public readonly string OnceNormalized;
        public readonly string GroupId;
        public readonly string? SectionId;

        public YamlMatchToken(string token)
        {
            // Explicit references historically clean twice; alias values once.
            // Keep both forms because removing a nested (Clone) is not idempotent.
            OnceCleaned = CleanPrefabName(token);
            OnceNormalized = NormalizeResourceToken(OnceCleaned);
            Clean = CleanPrefabName(OnceCleaned);
            Normalized = NormalizeResourceToken(Clean);
            GroupId = NormalizeGroupId(token);
            SectionId = TryNormalizeGroupSectionId(token, out string section) ? section : null;
        }
    }

    private static YamlMatchToken GetYamlMatchToken(string token)
    {
        if (!InventoryDefinitions.YamlMatchTokens.TryGetValue(token, out YamlMatchToken prepared))
        {
            prepared = new YamlMatchToken(token);
            InventoryDefinitions.YamlMatchTokens[token] = prepared;
        }
        return prepared;
    }

    // Item identities are read afresh for each query, then normalized at most once
    // while comparing that item with a whole slot/group list.
    private struct YamlItemIdentity
    {
        private readonly string _prefab;
        private readonly string _shared;
        private readonly string _stripped;
        private string? _normalizedPrefab;
        private string? _normalizedShared;
        private string? _normalizedStripped;

        public YamlItemIdentity(ItemData item)
        {
            _prefab = CleanPrefabName(GetItemPrefabName(item));
            string shared = GetSharedName(item);
            _shared = CleanPrefabName(shared);
            _stripped = CleanPrefabName(StripLocalizationToken(shared));
            _normalizedPrefab = _normalizedShared = _normalizedStripped = null;
        }

        public bool Matches(YamlMatchToken token)
        {
            if (MatchesIdentity(_prefab, ref _normalizedPrefab, token.Clean, token.Normalized) ||
                MatchesIdentity(_shared, ref _normalizedShared, token.Clean, token.Normalized) ||
                MatchesIdentity(_stripped, ref _normalizedStripped, token.Clean, token.Normalized))
            {
                return true;
            }

            // Keep aliases live: mods can register item names after YAML is loaded.
            if (!TryGetKnownItemSharedName(token, out string sharedName)) return false;
            YamlMatchToken alias = GetYamlMatchToken(sharedName);
            return MatchesIdentity(_shared, ref _normalizedShared, alias.OnceCleaned, alias.OnceNormalized);
        }

        private static bool MatchesIdentity(string clean, ref string? normalized, string tokenClean, string tokenNormalized)
        {
            if (string.IsNullOrWhiteSpace(clean) || string.IsNullOrWhiteSpace(tokenClean)) return false;
            if (string.Equals(clean, tokenClean, StringComparison.OrdinalIgnoreCase)) return true;
            if (tokenNormalized.Length == 0) return false;
            normalized ??= NormalizeResourceToken(clean);
            return normalized.Length > 0 && string.Equals(normalized, tokenNormalized, StringComparison.OrdinalIgnoreCase);
        }
    }

    private static void RefreshItemNameTokens()
    {
        ObjectDB objectDb = ObjectDB.instance;
        if (IsUnityNull(objectDb) || objectDb.m_items == null)
        {
            return;
        }

        if (InventoryDefinitions.CachedObjectDbItemCount == objectDb.m_items.Count && ItemNameTokens.Count > 0)
        {
            return;
        }

        ItemNameTokens.Clear();
        CraftingRecipes.ResetSortKeys();
        InventoryDefinitions.YamlMatchTokens.Clear();
        InventoryDefinitions.CachedObjectDbItemCount = objectDb.m_items.Count;

        foreach (GameObject itemPrefab in objectDb.m_items)
        {
            if (IsUnityNull(itemPrefab))
            {
                continue;
            }

            ItemDrop itemDrop = itemPrefab.GetComponent<ItemDrop>();
            string? sharedName = itemDrop?.m_itemData?.m_shared?.m_name;
            if (string.IsNullOrWhiteSpace(sharedName))
            {
                continue;
            }

            AddItemNameToken(itemPrefab.name, sharedName!);
            AddItemNameToken(sharedName!, sharedName!);
            AddItemNameToken(StripLocalizationToken(sharedName!), sharedName!);
            AddItemNameToken(NormalizeResourceToken(itemPrefab.name), sharedName!);
            AddItemNameToken(NormalizeResourceToken(sharedName!), sharedName!);
        }
    }

    private static void AddItemNameToken(string? token, string sharedName)
    {
        string clean = CleanPrefabName(token?.Trim() ?? "");
        if (string.IsNullOrWhiteSpace(clean) || ItemNameTokens.ContainsKey(clean))
        {
            return;
        }

        ItemNameTokens[clean] = sharedName;
    }

    private static bool ItemMatchesSlotItems(ItemData? item, IEnumerable<string> items)
    {
        if (item?.m_shared == null)
        {
            return false;
        }

        YamlItemIdentity identity = new(item);
        foreach (string token in items)
        {
            if (!string.IsNullOrWhiteSpace(token) && ItemMatchesPreparedYamlReference(item, ref identity, GetYamlMatchToken(token)))
            {
                return true;
            }
        }

        return false;
    }

    private static bool ItemMatchesYamlReferenceToken(ItemData item, string token)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return false;
        }

        YamlItemIdentity identity = new(item);
        return ItemMatchesPreparedYamlReference(item, ref identity, GetYamlMatchToken(token));
    }

    private static bool ItemMatchesPreparedYamlReference(ItemData item, ref YamlItemIdentity identity, YamlMatchToken token)
    {
        if (identity.Matches(token))
        {
            return true;
        }

        if (token.SectionId != null)
        {
            return ItemMatchesTopLevelGroup(item, token.SectionId);
        }

        return ItemMatchesPreparedGroup(item, ref identity, token.GroupId);
    }

    private static bool ItemMatchesTopLevelGroup(ItemData item, string groupId)
    {
        if (item?.m_shared == null) return false;
        if (groupId == "food")
            return GetItemClassification(item).FoodSection ??= MatchFoodSection(item);
        if (groupId == "meadbase")
            return ItemMatchesPredefinedGroup(item, groupId);
        return ItemMatchesBuiltInPredefinedGroup(item, groupId);
    }

    private static string? GetMatchingSectionPrefab(ItemData item, string sectionId)
    {
        if (!InventoryDefinitions.SectionPrefabNames.TryGetValue(sectionId, out var names)) return null;
        string prefab = GetItemPrefabName(item);
        return names.Contains(prefab) ? prefab : null;
    }

    private static bool ItemMatchesPredefinedGroup(ItemData? item, string groupId)
    {
        if (item?.m_shared == null)
        {
            return false;
        }

        string id = NormalizeGroupId(groupId);
        if (string.IsNullOrWhiteSpace(id)) return false;
        return MatchesListedGroupMembers(item, id) || ItemMatchesBuiltInPredefinedGroup(item, id);
    }

    private static bool ItemMatchesPreparedGroup(ItemData item, ref YamlItemIdentity identity, string id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return false;
        }

        return (PredefinedGroupDefinitions.TryGetValue(id, out var members) && MatchesListedMembers(ref identity, members)) ||
               ItemMatchesBuiltInPredefinedGroup(item, id);
    }

    private static bool MatchesListedGroupMembers(ItemData item, string groupId)
    {
        if (!PredefinedGroupDefinitions.TryGetValue(groupId, out var members) || members.Count == 0) return false;
        YamlItemIdentity identity = new(item);
        return MatchesListedMembers(ref identity, members);
    }

    private static bool MatchesListedMembers(ref YamlItemIdentity identity, List<string> members)
    {
        foreach (string token in members)
            if (identity.Matches(GetYamlMatchToken(token))) return true;
        return false;
    }

    private static bool ItemMatchesExactPrefabOrName(ItemData item, string token)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return false;
        }

        YamlItemIdentity identity = new(item);
        return identity.Matches(GetYamlMatchToken(token));
    }

    private static bool TryGetKnownItemSharedName(YamlMatchToken token, out string sharedName)
    {
        if (ItemNameTokens.TryGetValue(token.Clean, out sharedName))
        {
            return true;
        }

        string normalized = token.OnceNormalized;
        if (!string.IsNullOrWhiteSpace(normalized) &&
            ItemNameTokens.TryGetValue(normalized, out sharedName))
        {
            return true;
        }

        sharedName = "";
        return false;
    }

}
