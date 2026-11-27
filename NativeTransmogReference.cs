using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using UnityEngine;
using ItemType = ItemDrop.ItemData.ItemType;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    private const string NativeTransmogReferenceFileName = "Transmog.reference.yml";
    private static ObjectDB? _nativeReferenceReadyDb;
    private static (ObjectDB? Db, ZNet? Network, bool Host, int Items, int Recipes, int Revision) _nativeReferenceSnapshot;
    private static int _nativeReferenceRevision;
    private static bool _nativeReferenceWritten;
    private static float _nextNativeReferenceCheck;
    private static (Recipe? Recipe, ItemDrop? EnabledOutput)[] _nativeReferenceRecipes = Array.Empty<(Recipe?, ItemDrop?)>();
    private static readonly List<(ItemDrop Drop, string Family)> NativeReferenceShields = new();

    private static void MarkNativeTransmogReferenceDirty() => Interlocked.Increment(ref _nativeReferenceRevision);

    // GetServerPeer has already accepted the connection when the optional capability reports vanilla.
    // A connecting client still owns its ServerSync defaults until the server's packet arrives.
    private static bool OwnsNativeTransmogWorldRules() => ZNet.instance != null &&
        (ZNet.instance.IsServer() || UsesVanillaContainerProtocol && ConfigSync.IsSourceOfTruth);

    private static bool NativeReferenceShieldsChanged()
    {
        foreach (var (drop, family) in NativeReferenceShields)
        {
            var shared = drop == null ? null : drop.m_itemData?.m_shared;
            if (shared?.m_itemType != ItemType.Shield || ClassifyNativeShieldFamily(shared.m_timedBlockBonus) != family)
                return true;
        }
        return false;
    }

    private static void UpdateNativeTransmogReference()
    {
        float now = Time.realtimeSinceStartup;
        if (now < _nextNativeReferenceCheck) return;
        _nextNativeReferenceCheck = now + 1f;
        var db = ObjectDB.instance;
        var rig = Game.instance == null ? null : Game.instance.m_playerPrefab;
        if (db == null || db.m_items == null || db.m_items.Count == 0 || db.m_recipes == null ||
            rig == null || ZNetScene.instance == null || !OwnsNativeTransmogWorldRules())
        {
            NativeReferenceShields.Clear();
            _nativeReferenceRecipes = Array.Empty<(Recipe?, ItemDrop?)>();
            _nativeReferenceReadyDb = null;
            _nativeReferenceSnapshot = default;
            _nativeReferenceWritten = false;
            return;
        }

        // Let mods finish registering items and recipes before validating or exporting this world.
        bool host = ZNet.instance!.IsServer();
        var snapshot = (db, ZNet.instance, host, db.m_items.Count, db.m_recipes.Count, Volatile.Read(ref _nativeReferenceRevision));
        if (snapshot != _nativeReferenceSnapshot)
        {
            NativeReferenceShields.Clear();
            _nativeReferenceRecipes = Array.Empty<(Recipe?, ItemDrop?)>();
            if (_nativeReferenceReadyDb != db || _nativeReferenceSnapshot.Network != ZNet.instance || _nativeReferenceSnapshot.Host != host)
                _nativeReferenceReadyDb = null;
            _nativeReferenceSnapshot = snapshot;
            _nativeReferenceWritten = false;
            return;
        }
        if (_nativeReferenceWritten && (!host || (AppearanceTierRecipesMatch(db.m_recipes, _nativeReferenceRecipes) &&
            !NativeReferenceShieldsChanged()))) return;
        _nativeReferenceWritten = false;
        try
        {
            if (_nativeReferenceReadyDb != db)
            {
                _nativeReferenceReadyDb = db;
                ReloadNativeTransmogYaml();
            }
            if (_appliedTransmogYaml is { } active && !ApplyNativeTransmogYaml(active, db))
            {
                // A world or its list of eligible resources can change across sessions.
                var fallback = _verifiedLocalTransmogYaml == active ? DefaultTransmogYaml : _verifiedLocalTransmogYaml;
                if (!ApplyNativeTransmogYaml(fallback, db))
                {
                    fallback = DefaultTransmogYaml;
                    ApplyNativeTransmogYaml(fallback, db);
                }
                _syncedTransmogYaml.AssignLocalValue(fallback);
            }

            _nativeReferenceSnapshot.Revision = Volatile.Read(ref _nativeReferenceRevision);
            if (!host)
            {
                _nativeReferenceWritten = true;
                return;
            }
            ResetNativeTransmogRecipeIndex();
            string contents = BuildNativeTransmogReference(db, rig);
            string path = Path.Combine(ConfigDirectoryPath, NativeTransmogReferenceFileName);
            if (!File.Exists(path) || File.ReadAllText(path) != contents)
                WriteNativeTransmogReference(path, contents);
            _nativeReferenceWritten = true;
        }
        catch (Exception exception)
        {
            Log.LogWarning($"Could not generate {NativeTransmogReferenceFileName}: {exception.Message}");
            _nextNativeReferenceCheck = now + 30f;
        }
    }

    private static string BuildNativeTransmogReference(ObjectDB db, GameObject rig)
    {
        NativeReferenceShields.Clear();
        var recipes = IndexAppearanceTierRecipes(db.m_recipes, out _nativeReferenceRecipes);

        var rows = new List<(string? Family, int Tier, string Id, string Line)>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var mode = CurrentTransmogCostMode;
        bool fixedCost = mode is NativeTransmogCostMode.Free or NativeTransmogCostMode.PoV;
        using var resourceTierPass = new CraftingResourceTierPass();
        foreach (var prefab in db.m_items)
        {
            if (prefab == null) continue;
            var drop = prefab.GetComponent<ItemDrop>();
            if (drop == null || drop.m_itemData?.m_shared is not { } shared) continue;
            if (!IsNativeWeaponType(shared.m_itemType) && shared.m_itemType is not
                    (ItemType.Helmet or ItemType.Chest or ItemType.Legs or ItemType.Shoulder or ItemType.Utility or
                    ItemType.Trinket or ItemType.Tool or ItemType.Torch)) continue;
            if (!HasNativeAppearanceIcon(drop.m_itemData)) continue;
            string id = prefab.name;
            if (!ReferenceEquals(db.GetItemPrefab(id), prefab) || !ids.Add(id)) continue;
            var item = GetNativeAppearancePrefabItem(prefab)!;
            string? family = NativeAppearanceFamily(item, prefab);
            string? issue = null;
            if (family == null) issue = GetNativeAppearanceFamilyOverride(id) != null ? "incompatible family override" : "unsupported equipment or hand layout";
            else if (IsNativeWeaponType(shared.m_itemType) && !HasVisibleNativeHeldModel(prefab)) issue = "no visible held model";
            else if (shared.m_itemType is ItemType.Utility or ItemType.Trinket && !HasNativeAccessoryModel(prefab, rig)) issue = "no visible player attachment";
            recipes.TryGetValue(drop, out var recipe);
            int tier = ResourceTierByToken.Count == 0 ? int.MinValue : GetInventoryItemResourceTier(item, recipe);
            bool lookEnabled = IsNativeLookEnabled(id);
            bool requireDiscovery = NativeLookRequiresDiscovery(id);
            if (issue != null)
            {
                string details = $"type={shared.m_itemType} skill={shared.m_skillType} pose={shared.m_animationState} mount={NativeBackMount(item)}";
                rows.Add((null, tier, id, $"# {NativeTransmogPricing.FormatRow(id, lookEnabled, requireDiscovery, "auto", null, null)}  # {issue}; {details}"));
                continue;
            }

            _transmogOverrides.TryGetValue(id, out var rule);
            if (shared.m_itemType == ItemType.Shield && rule?.Family == null)
                NativeReferenceShields.Add((drop, family!));
            if (fixedCost)
            {
                rows.Add((family, tier, id, NativeTransmogPricing.FormatRow(id, lookEnabled, requireDiscovery, family!, null, null)));
                continue;
            }

            int coins = NativeTransmogPricing.GetPrice(id, tier, _transmogOverrides, _transmogPrices, _nativeUnclassifiedPrice.Value);
            var materials = GetNativeMaterialOverride(id);
            string source = "materials override";
            if (materials == null)
            {
                if (TryGetNativeRecipeMaterials(item, out var inferred, out string sourceOrReason, coins))
                {
                    materials = inferred;
                    source = sourceOrReason;
                }
                else source = "coin fallback: " + sourceOrReason.Replace('\n', ' ').Replace('\r', ' ');
            }
            string line = NativeTransmogPricing.FormatRow(id, lookEnabled, requireDiscovery, family!, materials, rule?.Coins);
            rows.Add((family, tier, id, $"{line}  # {source}; coins={coins}"));
        }

        var output = new StringBuilder();
        output.AppendLine("# Generated by InventorySlots from this world's registered equipment. Edit Transmog.yml to override an appearance.");
        output.AppendLine("# Copy one row as-is. Equipment and material prefab IDs are case-sensitive. Special characters in material IDs use percent encoding.");
        output.AppendLine(fixedCost ? "# Prefab: lookEnabled, requireDiscovery, family"
            : "# Prefab: lookEnabled, requireDiscovery, family, Material:count, OtherMaterial:count");
        output.AppendLine("# The first flag allows this prefab to supply a look. The second requires the character to discover it before use.");
        output.AppendLine($"# Require Appearance Discovery is {(DefaultAppearanceRequiresDiscovery ? "On" : "Off")}. Transmog.yml entries take precedence.");
        output.AppendLine(NativeTransmogPricing.DiscoveryExceptionNote);
        output.AppendLine("# Each family remembers one equipped prefab and its look per character. Cross-family melee looks use the equipped weapon's family.");
        output.AppendLine($"# Cost Mode: {mode}");
        if (fixedCost)
        {
            output.AppendLine(mode == NativeTransmogCostMode.Free ? "# Applying another item's look is free."
                : $"# Applying another item's look costs 1 Rune of Guise ({NativePoVRunePrefab}).");
            if (mode == NativeTransmogCostMode.PoV && !IsNativeTransmogPaymentMaterial(db, NativePoVRunePrefab, out _))
                output.AppendLine($"# {NativePoVRunePrefab} is unavailable in this world. Applying a different look is blocked.");
            output.AppendLine("# Per-prefab costs are ignored in this mode. Original, Hidden and All Original are free.");
        }
        else
        {
            output.AppendLine("# Use auto for the detected family, omit materials for recipe pricing, or use free for an explicit zero material price.");
            output.AppendLine("# Explicit material prices can include trophies, molds and items on the Appearance Recipe Material Blacklist. Equipment cannot be used as payment.");
            output.AppendLine("# Add coins=N to override the coin price. The coins= value after # is informational.");
            output.AppendLine($"# Automatic costs use {NativeTransmogMaterialPercent}% of each eligible ingredient per crafted item, rounded to the nearest unit (halves round up).");
            output.AppendLine("# Each eligible ingredient type gets an equal share of the coin price. Shares for types that round to zero are added and rounded once.");
            output.AppendLine("# At 0%, a recipe with eligible materials is free.");
        }
        output.AppendLine("# ResourceMap tiers below are numbered from 1.");
        output.AppendLine("# A look's tier uses its own ResourceMap entry and the base ingredients of its first enabled recipe.");
        output.AppendLine("# Families follow the world's group order within melee, ranged, magic and equipment. Each family lists lower tiers first.");
        var familyRanks = GetEquipmentFamilySortRanks();
        (int Section, int Rank) GroupOrder(string? family)
        {
            if (family == null) return (int.MaxValue, int.MaxValue);
            if (!familyRanks.TryGetValue(family, out var order))
                order = (TryReadAdditionalFamily(family, out var weapon) ? GetAdditionalWeaponSection(weapon.skill) : "", int.MaxValue, int.MaxValue);
            return (order.Section switch { "melee" => 0, "ranged" => 1, "magic" => 2, "armor" => 3, _ => 4 }, order.Rank);
        }

        foreach (var group in rows.GroupBy(row => row.Family, StringComparer.Ordinal)
                     .OrderBy(group => GroupOrder(group.Key)).ThenBy(group => group.Key, StringComparer.Ordinal))
        {
            output.AppendLine().Append("# Group ").AppendLine(group.Key ?? "unsupported");
            foreach (var tierGroup in group.GroupBy(row => Math.Max(-1, row.Tier))
                         .OrderBy(tierGroup => tierGroup.Key < 0).ThenBy(tierGroup => tierGroup.Key))
            {
                int tier = tierGroup.Key;
                output.Append("# Tier ").AppendLine(tier < 0 ? "unclassified" : (tier + 1).ToString(System.Globalization.CultureInfo.InvariantCulture));
                foreach (var row in tierGroup.OrderBy(row => row.Id, StringComparer.Ordinal))
                    output.AppendLine(row.Line);
            }
        }
        return output.ToString();
    }

    private static void WriteNativeTransmogReference(string path, string contents)
    {
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, contents, new UTF8Encoding(false));
            if (File.Exists(path)) File.Replace(temp, path, null);
            else File.Move(temp, path);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
