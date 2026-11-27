using System;
using System.Collections.Generic;

namespace InventorySlots;

internal enum HistoryList { Worlds, Enemies, Deaths, Crafted, CraftCategories, Pickups, Harvests }

internal sealed class CharacterHistoryData
{
    // The tier of a fallen tree can also be recorded for the same death.
    // Use the primary causes from Player.OnDeath so that death counts stay comparable.
    private static readonly PlayerStatType[] DeathCauses =
    {
        PlayerStatType.DeathByUndefined, PlayerStatType.DeathByEnemyHit, PlayerStatType.DeathByPlayerHit,
        PlayerStatType.DeathByFall, PlayerStatType.DeathByDrowning, PlayerStatType.DeathByBurning,
        PlayerStatType.DeathByFreezing, PlayerStatType.DeathByPoisoned, PlayerStatType.DeathByWater,
        PlayerStatType.DeathBySmoke, PlayerStatType.DeathByEdgeOfWorld, PlayerStatType.DeathByImpact,
        PlayerStatType.DeathByCart, PlayerStatType.DeathByTree, PlayerStatType.DeathBySelf,
        PlayerStatType.DeathByStructural, PlayerStatType.DeathByTurret, PlayerStatType.DeathByBoat,
        PlayerStatType.DeathByStalagtite, PlayerStatType.DeathByCatapult, PlayerStatType.DeathByCinderFire,
        PlayerStatType.DeathByAshlandsOcean, PlayerStatType.DeathByIncinerator, PlayerStatType.DeathByDrawBridge,
        PlayerStatType.DeathByAshlandsLava
    };

    // These are the mutually exclusive item categories recorded with Crafts by InventoryGui.
    private static readonly PlayerStatType[] CraftTypes =
    {
        PlayerStatType.CraftFood, PlayerStatType.CraftBait, PlayerStatType.CraftWeapon,
        PlayerStatType.CraftArmor, PlayerStatType.CraftTrinket, PlayerStatType.CraftAmmo,
        PlayerStatType.CraftMaterial, PlayerStatType.CraftTool, PlayerStatType.CraftTorch, PlayerStatType.CraftOther
    };

    private readonly PlayerProfile.PlayerStats _raw;
    private readonly Dictionary<PlayerStatType, float> _stats;
    private readonly Func<string, string, string> _localize;
    private readonly Dictionary<HistoryList, List<(string Key, string Name, float Value)>> _rankings = new();

    internal double WorldSeconds { get; }

    internal CharacterHistoryData(PlayerProfile profile, Func<string, string, string> localize)
    {
        _raw = profile.m_playerStats[(int)DifficultyRequirement.RawStats];
        _localize = localize;
        _stats = new Dictionary<PlayerStatType, float>(_raw.m_stats);
        foreach (var world in _raw.m_knownWorlds)
            if (!string.IsNullOrWhiteSpace(world.Key) && IsPositiveCount(world.Value))
                WorldSeconds += world.Value;
    }

    private static bool IsPositiveCount(float value) => value > 0f && !float.IsInfinity(value);

    internal float Stat(PlayerStatType type) =>
        _stats.TryGetValue(type, out float value) && IsPositiveCount(value) ? value : 0f;

    // Only opened lists incur translation and sorting. The page replaces this snapshot
    // when the local profile or language changes and when it refreshes its history.
    internal IReadOnlyList<(string Key, string Name, float Value)> Ranked(HistoryList list)
    {
        if (_rankings.TryGetValue(list, out var rows)) return rows;
        rows = new List<(string Key, string Name, float Value)>();
        if (list is HistoryList.Deaths or HistoryList.CraftCategories)
        {
            foreach (var type in list == HistoryList.Deaths ? DeathCauses : CraftTypes)
            {
                float count = Stat(type);
                if (count == 0f) continue;
                string key = type.ToString();
                rows.Add((key, _localize("$inventoryslots_history_" + key.ToLowerInvariant(), key), count));
            }
        }
        else
        {
            var records = list switch
            {
                HistoryList.Worlds => _raw.m_knownWorlds,
                HistoryList.Enemies => _raw.m_enemyStats[(int)KillModifiers.MixedAndTotal],
                HistoryList.Crafted => _raw.m_itemCraftStats,
                HistoryList.Pickups => _raw.m_itemPickupStats,
                HistoryList.Harvests => _raw.m_pickableStats,
                _ => throw new ArgumentOutOfRangeException(nameof(list))
            };
            foreach (var entry in records)
            {
                if (!string.IsNullOrWhiteSpace(entry.Key) && IsPositiveCount(entry.Value))
                    rows.Add((entry.Key, DisplayName(list, entry.Key), entry.Value));
            }
        }
        rows.Sort((a, b) =>
        {
            int count = b.Value.CompareTo(a.Value);
            if (count != 0) return count;
            int name = StringComparer.CurrentCultureIgnoreCase.Compare(a.Name, b.Name);
            return name != 0 ? name : string.CompareOrdinal(a.Key, b.Key);
        });
        _rankings.Add(list, rows);
        return rows;
    }

    private string DisplayName(HistoryList list, string key)
    {
        if (list == HistoryList.Worlds) return key;
        if (key[0] == '$') return _localize(key, key);
        // Pickable stores the output prefab ID. Fishing and the other statistics
        // usually store a shared display name or localization token.
        if (list == HistoryList.Harvests && ObjectDB.instance != null &&
            ObjectDB.instance.TryGetItemPrefab(key, out var prefab) && prefab != null && prefab.name == key &&
            prefab.TryGetComponent<ItemDrop>(out var drop) && drop.m_itemData?.m_shared?.m_name is { Length: > 0 } name)
            return name[0] == '$' ? _localize(name, key) : name;
        return key;
    }
}
