using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using ItemData = ItemDrop.ItemData;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    private const string AcquiredAppearanceKey = "InventorySlots.Appearance.discovered.v1";
    private const string AdminAppearanceGrantsKey = "InventorySlots.Appearance.adminGrants.v1";
    private static readonly ConditionalWeakTable<Player, AppearanceAcquisitionRecord> AppearanceAcquisitionRecords = new();
    private static Player? _pendingAppearanceAcquisition;

    private sealed class AppearanceAcquisitionRecord
    {
        internal readonly StoredAppearanceKeys Acquired = new(AcquiredAppearanceKey);
        internal readonly StoredAppearanceKeys AdminGrants = new(AdminAppearanceGrantsKey);
    }

    private sealed class StoredAppearanceKeys
    {
        private readonly string _field;
        private string? _stored;
        private readonly HashSet<string> _keys = new(StringComparer.Ordinal);

        internal StoredAppearanceKeys(string field) => _field = field;

        internal HashSet<string> Read(Player player)
        {
            player.m_customData.TryGetValue(_field, out string? value);
            if (value == _stored) return _keys;
            _keys.Clear();
            foreach (string id in (value ?? "").Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries))
                _keys.Add(Uri.UnescapeDataString(id));
            _stored = value;
            return _keys;
        }

        internal void Save(Player player)
        {
            if (_keys.Count == 0)
            {
                player.m_customData.Remove(_field);
                _stored = null;
                return;
            }
            _stored = string.Join("\n", _keys.OrderBy(key => key, StringComparer.Ordinal).Select(Uri.EscapeDataString));
            player.m_customData[_field] = _stored;
        }
    }

    private readonly struct NativeAppearanceAcquisitions
    {
        private readonly HashSet<string> _exact;
        private readonly HashSet<string> _adminGrants;
        private readonly Dictionary<string, float>? _pickups;

        internal NativeAppearanceAcquisitions(HashSet<string> exact, HashSet<string> adminGrants, Dictionary<string, float>? pickups)
        {
            _exact = exact;
            _adminGrants = adminGrants;
            _pickups = pickups;
        }

        internal bool Has(string key, string? uniqueSharedName) =>
            _exact.Contains(key) || _adminGrants.Contains(key) || (uniqueSharedName != null && _pickups != null &&
                _pickups.TryGetValue(uniqueSharedName, out float count) && count > 0f);
    }

    private static NativeAppearanceAcquisitions GetNativeAppearanceAcquisitions(Player player)
    {
        var record = AppearanceAcquisitionRecords.GetOrCreateValue(player);
        Dictionary<string, float>? pickups = null;
        PlayerProfile? profile = ReferenceEquals(player, Player.m_localPlayer) ? Game.instance?.GetPlayerProfile() : null;
        if (profile != null && profile.GetPlayerID() != 0 && profile.GetPlayerID() == player.GetPlayerID() &&
            profile.m_playerStats.Length > 0)
        {
            // Bucket zero is the all-difficulties count. The catalog supplies a shared
            // name only if it identifies this exact prefab among every ObjectDB item.
            pickups = profile.m_playerStats[0]?.m_itemPickupStats;
        }
        return new NativeAppearanceAcquisitions(record.Acquired.Read(player), record.AdminGrants.Read(player), pickups);
    }

    private static bool HasNativeTransmogAcquisition(Player player, string key, string? uniqueSharedName) =>
        GetNativeAppearanceAcquisitions(player).Has(key, uniqueSharedName);

    private static bool TrySetNativeAppearanceAdminGrants(Player player, string target, bool learn, out int changed)
    {
        changed = 0;
        if (!CanChangeNativeAppearance(player) || string.IsNullOrWhiteSpace(target)) return false;

        bool all = string.Equals(target, "all", StringComparison.OrdinalIgnoreCase);
        var record = AppearanceAcquisitionRecords.GetOrCreateValue(player).AdminGrants;
        var grants = record.Read(player);
        // Grants for a removed mod prefab can still be revoked by ID or with "all".
        if (learn || (!all && !grants.Contains(target)))
        {
            if (!EnsureNativeTransmogCatalog(recheckCatalog: true) || (!all && !AppearancePickupNames.ContainsKey(target))) return false;
        }

        int before = grants.Count;
        if (all)
        {
            if (learn) grants.UnionWith(AppearancePickupNames.Keys);
            else grants.Clear();
        }
        else if (learn) grants.Add(target);
        else grants.Remove(target);
        changed = Math.Abs(before - grants.Count);
        if (changed > 0)
        {
            record.Save(player);
            RefreshNativeAppearanceAdminGrants(player);
        }
        return true;
    }

    private static void RecordCarriedNativeAppearances(Player player)
    {
        if (player != Player.m_localPlayer || !player.IsOwner()) return;
        if (FavoriteMemoryAccess.IsLoading(player) || NativeTransmogInventoryBusy(player))
        {
            _pendingAppearanceAcquisition = player;
            return;
        }
        _pendingAppearanceAcquisition = null;
        RecordNativeAppearanceInventory(player, player.GetInventory());
    }

    private static void RecordNativeAppearanceInventory(Player player, Inventory inventory)
    {
        var record = AppearanceAcquisitionRecords.GetOrCreateValue(player).Acquired;
        var acquired = record.Read(player);
        bool changed = false;
        foreach (ItemData item in inventory.GetAllItems())
        {
            if (!IsNativeTransmogTarget(item) || item.m_stack <= 0) continue;
            string key = NativeTransmogKey(item);
            if (key.Length > 0) changed |= acquired.Add(key);
        }
        if (changed) record.Save(player);
    }

    private static void RetryPendingAppearanceAcquisition(Player? player)
    {
        Player? pending = _pendingAppearanceAcquisition;
        if (ReferenceEquals(pending, null)) return;
        _pendingAppearanceAcquisition = null;
        if (player != null && ReferenceEquals(player, pending)) RecordCarriedNativeAppearances(player);
    }
}
