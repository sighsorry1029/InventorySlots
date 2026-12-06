using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ServerSync;
using UnityEngine;
using ItemType = ItemDrop.ItemData.ItemType;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    private static YamlRoot _yamlConfig = new();

    private static void InitializeYamlSync()
    {
        _syncedYaml = new CustomSyncedValue<string>(ConfigSync, "InventorySlotsYaml", "");
        _syncedResourceMapYaml = new CustomSyncedValue<string>(ConfigSync, "InventorySlotsResourceMapYaml", "");
        // AssignLocalValue raises ValueChanged synchronously on the authority.
        // Subscribe after the initial local apply so we only rebuild each catalog once.
        bool defaultYamlValid = EnsureBuiltInYamlValid(out YamlRoot defaults);
        string yaml = ReadYamlFileOrDefault();
        if (!ApplyYaml(yaml, fromSync: false, defaultYamlValid && yaml == DefaultYaml ? defaults : null))
        {
            yaml = defaultYamlValid && ApplyYaml(DefaultYaml, fromSync: false) ? DefaultYaml : "";
            if (yaml.Length == 0 && ConfigSync.IsSourceOfTruth) ApplyYaml("", fromSync: true);
        }

        _syncedYaml.AssignLocalValue(yaml);
        _syncedYaml.ValueChanged += () => ApplyYaml(_syncedYaml.Value, fromSync: true);

        bool defaultMapValid = EnsureBuiltInResourceMapYamlValid(out Dictionary<string, int> defaultMap);
        string map = ReadResourceMapFileOrDefault();
        if (!ApplyResourceMapYaml(map, fromSync: false, defaultMapValid && map == DefaultResourceMapYaml ? defaultMap : null))
        {
            map = defaultMapValid && ApplyResourceMapYaml(DefaultResourceMapYaml, fromSync: false) ? DefaultResourceMapYaml : "";
            if (map.Length == 0 && ConfigSync.IsSourceOfTruth) ApplyResourceMapYaml("", fromSync: true);
        }

        _syncedResourceMapYaml.AssignLocalValue(map);
        _syncedResourceMapYaml.ValueChanged += () => ApplyResourceMapYaml(_syncedResourceMapYaml.Value, fromSync: true);

        InitializeNativeTransmogYaml();
        if (!IsDedicatedServer)
        {
            EncyclopediaCatalog.SetBlacklist(CodexFiles.ReadBlacklist(DefaultCodexYaml));
            ReloadCodexBlacklist();
        }
        StartYamlWatcher();
    }

    private static bool EnsureBuiltInYamlValid(out YamlRoot defaults)
    {
        if (InventorySlotsConfigCore.TryParseYaml(DefaultYaml, out defaults, out Exception? error))
        {
            return true;
        }

        Log.LogError($"Built-in InventorySlots YAML failed to parse. Falling back to built-in equipment slots only: {error}");
        _yamlConfig = new YamlRoot();
        RebuildPredefinedGroups();
        _equipmentFamilySortRanks = null;
        RebuildInventoryLimits();
        RebuildSlotDefinitions();
        ClearCraftingRecipeCaches();
        return false;
    }

    private static bool EnsureBuiltInResourceMapYamlValid(out Dictionary<string, int> defaults)
    {
        if (InventorySlotsConfigCore.TryParseResourceMapYaml(DefaultResourceMapYaml, out defaults, out Exception? error))
        {
            return true;
        }

        Log.LogError($"Built-in ResourceMap YAML failed to parse. Falling back to no resource tiers: {error}");
        ResourceTierByToken.Clear();
        try
        {
            ClearCraftingRecipeCaches();
        }
        catch (Exception ex)
        {
            Log.LogWarning($"ResourceMap fallback succeeded, but crafting cache refresh failed: {ex}");
        }

        return false;
    }

    private static void StartYamlWatcher()
    {
        StopYamlWatcher();

        Directory.CreateDirectory(ConfigDirectoryPath);
        _yamlWatcher = new FileSystemWatcher(ConfigDirectoryPath, "*.yml")
        {
            IncludeSubdirectories = false,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.CreationTime
        };

        FileSystemEventHandler queueReload = (_, args) => QueueYamlReloadForFile(args.FullPath);
        RenamedEventHandler queueRenameReload = (_, args) =>
        {
            QueueYamlReloadForFile(args.OldFullPath);
            QueueYamlReloadForFile(args.FullPath);
        };
        ErrorEventHandler queueErrorReload = (_, _) => QueueYamlReload(reloadYaml: true, reloadResourceMap: true, reloadTransmog: true, reloadCodex: true);
        _yamlWatcher.Changed += queueReload;
        _yamlWatcher.Created += queueReload;
        _yamlWatcher.Deleted += queueReload;
        _yamlWatcher.Renamed += queueRenameReload;
        _yamlWatcher.Error += queueErrorReload;
        _yamlWatcher.EnableRaisingEvents = true;
    }

    private static void StopYamlWatcher()
    {
        if (_yamlWatcher == null)
        {
            return;
        }

        _yamlWatcher.EnableRaisingEvents = false;
        _yamlWatcher.Dispose();
        _yamlWatcher = null;
    }

    private static void QueueYamlReloadForFile(string? path)
    {
        string fileName = Path.GetFileName(path);
        if (string.Equals(fileName, YamlFileName, StringComparison.OrdinalIgnoreCase))
        {
            QueueYamlReload(reloadYaml: true, reloadResourceMap: false);
        }
        else if (string.Equals(fileName, ResourceMapFileName, StringComparison.OrdinalIgnoreCase))
        {
            QueueYamlReload(reloadYaml: false, reloadResourceMap: true);
        }
        else if (string.Equals(fileName, NativeTransmogFileName, StringComparison.OrdinalIgnoreCase))
        {
            QueueYamlReload(reloadYaml: false, reloadResourceMap: false, reloadTransmog: true);
        }
        else if (string.Equals(fileName, CodexFileName, StringComparison.OrdinalIgnoreCase))
        {
            QueueYamlReload(reloadYaml: false, reloadResourceMap: false, reloadCodex: true);
        }
    }

    private static void QueueYamlReload(bool reloadYaml, bool reloadResourceMap, bool reloadTransmog = false, bool reloadCodex = false)
    {
        if (!reloadYaml && !reloadResourceMap && !reloadTransmog && !reloadCodex)
        {
            return;
        }

        lock (YamlReloadLock)
        {
            _yamlReloadQueued |= reloadYaml;
            _resourceMapReloadQueued |= reloadResourceMap;
            _transmogYamlReloadQueued |= reloadTransmog;
            _codexYamlReloadQueued |= reloadCodex;
            _yamlReloadAfterUtc = DateTime.UtcNow.AddMilliseconds(250);
        }
    }

    private static void ProcessYamlHotReload()
    {
        bool reloadYaml;
        bool reloadResourceMap;
        bool reloadTransmog;
        bool reloadCodex;
        lock (YamlReloadLock)
        {
            if (!_yamlReloadQueued && !_resourceMapReloadQueued && !_transmogYamlReloadQueued && !_codexYamlReloadQueued)
            {
                return;
            }

            if (DateTime.UtcNow < _yamlReloadAfterUtc)
            {
                return;
            }

            reloadYaml = _yamlReloadQueued;
            reloadResourceMap = _resourceMapReloadQueued;
            reloadTransmog = _transmogYamlReloadQueued;
            reloadCodex = _codexYamlReloadQueued;
            _yamlReloadQueued = false;
            _resourceMapReloadQueued = false;
            _transmogYamlReloadQueued = false;
            _codexYamlReloadQueued = false;
        }

        if (reloadCodex && !IsDedicatedServer) ReloadCodexBlacklist();
        if (!CanApplyLocalYamlChanges())
        {
            return;
        }

        if (reloadYaml)
        {
            ProcessInventorySlotsYamlHotReload();
        }

        if (reloadResourceMap)
        {
            ProcessResourceMapYamlHotReload();
        }
        if (reloadTransmog) ReloadNativeTransmogYaml();
    }

    private static void ProcessInventorySlotsYamlHotReload()
    {
        try
        {
            string yaml = ReadYamlFileOrDefault();
            if (!ApplyYaml(yaml, fromSync: false))
            {
                return;
            }

            _syncedYaml.AssignLocalValue(yaml);
            Log.LogInfo("InventorySlots YAML hot-reloaded.");
        }
        catch (IOException ex)
        {
            Log.LogWarning($"InventorySlots YAML hot reload delayed because the file is still busy: {ex.Message}");
            QueueYamlReload(reloadYaml: true, reloadResourceMap: false);
        }
        catch (UnauthorizedAccessException ex)
        {
            Log.LogWarning($"InventorySlots YAML hot reload delayed because the file cannot be read yet: {ex.Message}");
            QueueYamlReload(reloadYaml: true, reloadResourceMap: false);
        }
    }

    private static void ProcessResourceMapYamlHotReload()
    {
        try
        {
            string yaml = ReadResourceMapFileOrDefault();
            if (!ApplyResourceMapYaml(yaml, fromSync: false))
            {
                return;
            }

            _syncedResourceMapYaml.AssignLocalValue(yaml);
            Log.LogInfo("InventorySlots ResourceMap YAML hot-reloaded.");
        }
        catch (IOException ex)
        {
            Log.LogWarning($"ResourceMap YAML hot reload delayed because the file is still busy: {ex.Message}");
            QueueYamlReload(reloadYaml: false, reloadResourceMap: true);
        }
        catch (UnauthorizedAccessException ex)
        {
            Log.LogWarning($"ResourceMap YAML hot reload delayed because the file cannot be read yet: {ex.Message}");
            QueueYamlReload(reloadYaml: false, reloadResourceMap: true);
        }
    }

    private static bool CanApplyLocalYamlChanges()
    {
        return ZNet.instance == null || ZNet.IsSinglePlayer || ConfigSync.IsSourceOfTruth;
    }

    private static string ReadYamlFileOrDefault()
    {
        return File.Exists(YamlFilePath) ? File.ReadAllText(YamlFilePath) : DefaultYaml;
    }

    private static string ReadResourceMapFileOrDefault()
    {
        return File.Exists(ResourceMapFilePath) ? File.ReadAllText(ResourceMapFilePath) : DefaultResourceMapYaml;
    }

    private static void EnsureDefaultYamlFiles()
    {
        Directory.CreateDirectory(ConfigDirectoryPath);
        if (!File.Exists(YamlFilePath))
        {
            File.WriteAllText(YamlFilePath, DefaultYaml);
        }

        if (!File.Exists(ResourceMapFilePath))
        {
            File.WriteAllText(ResourceMapFilePath, DefaultResourceMapYaml);
        }
        string transmogPath = Path.Combine(ConfigDirectoryPath, NativeTransmogFileName);
        if (!File.Exists(transmogPath)) File.WriteAllText(transmogPath, DefaultTransmogYaml);
        else RefreshStockTransmogInstructions(transmogPath);
    }

    private static void RefreshStockTransmogInstructions(string path)
    {
        const string original = "# Coin prices by appearance prefab. Uncomment and edit the example to override a tier price.\n# HelmetBronze: 25";
        const string familyOnly = "# Copy appearance rules from Transmog.reference.yml and edit them here. Prefab IDs are case-sensitive.\n" +
            "# DualAxeDemonic_TW: dualaxe, Iron:3, SurtlingCore:2, Bloodbag:2\n" +
            "# HelmetBronze: auto, coins=25\n# auto keeps the detected family. Omit materials for recipe pricing, or use free.";
        string previousHelmetDefaults = DefaultTransmogYaml.Replace(", HelmetDverger.\n", ".\n").TrimEnd('\n');
        string previousDefaults = previousHelmetDefaults.Replace(NativeTransmogPricing.DiscoveryExceptionNote + "\n", "");
        string previousCosts = previousDefaults.Replace(TransmogFixedCostInstructions, "");
        string previousFlags = previousCosts.Replace(TransmogDiscoveryInstructions,
                "# 2. requireDiscovery: true requires acquiring the item once or an admin grant. With false its look is available immediately at its usual price.")
            .Replace(TransmogDefaultInstructions,
                "# The default is true, true. FW_ and SP_ prefixes and these individual looks default to false, true:").TrimEnd('\n');
        try
        {
            // Replace only untouched comment templates, keeping user rules and notes intact.
            using var stream = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.Read);
            if (stream.Length > 2 * previousCosts.Length + 4) return;
            using var reader = new StreamReader(stream, System.Text.Encoding.UTF8, true, 1024, leaveOpen: true);
            string contents = reader.ReadToEnd().Replace("\r\n", "\n").TrimEnd('\n');
            if (contents != original && contents != familyOnly && contents != previousFlags && contents != previousCosts &&
                contents != previousDefaults && contents != previousHelmetDefaults) return;
            stream.Position = 0;
            using var writer = new StreamWriter(stream, new System.Text.UTF8Encoding(false), 1024, leaveOpen: true);
            writer.Write(DefaultTransmogYaml);
            writer.Flush();
            stream.SetLength(stream.Position);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Log.LogDebug($"Could not refresh the stock Transmog.yml instructions: {error.Message}");
        }
    }

    private static bool ApplyYaml(string yaml, bool fromSync, YamlRoot? parsed = null)
    {
        string source = fromSync ? "synced" : "local";
        YamlRoot nextConfig;
        try
        {
            nextConfig = parsed ?? InventorySlotsConfigCore.ParseYaml(yaml);
        }
        catch (Exception ex)
        {
            Log.LogWarning($"Failed to parse {source} InventorySlots YAML; keeping the last stable configuration: {ex}");
            return false;
        }

        YamlApplySnapshot snapshot = CreateYamlApplySnapshot();
        try
        {
            _yamlConfig = nextConfig;
            RebuildPredefinedGroups();
            RebuildInventoryLimits();
            RebuildSlotDefinitions();
        }
        catch (Exception ex)
        {
            RestoreYamlApplySnapshot(snapshot);
            Log.LogWarning($"Failed to apply {source} InventorySlots YAML; keeping the last stable configuration: {ex}");
            return false;
        }

        try
        {
            RebuildStationInputTokens(force: true);
        }
        catch (Exception ex)
        {
            Log.LogWarning($"Applied {source} InventorySlots YAML, but station token refresh failed: {ex}");
        }

        try
        {
            ClearCraftingRecipeCaches();
        }
        catch (Exception ex)
        {
            Log.LogWarning($"Applied {source} InventorySlots YAML, but crafting cache refresh failed: {ex}");
        }

        if (PredefinedGroupOrders.Count != snapshot.PredefinedGroupOrders.Count ||
            PredefinedGroupOrders.Any(entry => !snapshot.PredefinedGroupOrders.TryGetValue(entry.Key, out var previous) ||
                                               !entry.Value.SequenceEqual(previous)))
        {
            _equipmentFamilySortRanks = null;
            MarkNativeTransmogReferenceDirty();
        }
        InvalidateCraftingRecipeView();

        try
        {
            Player? player = Player.m_localPlayer;
            if (!IsUnityNull(player))
            {
                EnsureInventoryState(player!, InventoryStateEnsureReason.YamlReload);
            }
        }
        catch (Exception ex)
        {
            Log.LogWarning($"Applied {source} InventorySlots YAML, but player inventory reconciliation failed: {ex}");
        }

        return true;
    }

    private static bool ApplyResourceMapYaml(string yaml, bool fromSync, Dictionary<string, int>? parsed = null)
    {
        string source = fromSync ? "synced" : "local";
        Dictionary<string, int> nextResourceTiers;
        try
        {
            nextResourceTiers = parsed ?? InventorySlotsConfigCore.ParseResourceMapYaml(yaml);
        }
        catch (Exception ex)
        {
            Log.LogWarning($"Failed to parse {source} ResourceMap YAML; keeping the last stable resource tiers: {ex}");
            return false;
        }

        Dictionary<string, int> previousResourceTiers =
            new(ResourceTierByToken, StringComparer.OrdinalIgnoreCase);
        try
        {
            ResourceTierByToken.Clear();
            foreach (KeyValuePair<string, int> entry in nextResourceTiers)
            {
                ResourceTierByToken[entry.Key] = entry.Value;
            }
            InvalidateNativeTransmogCatalog();
        }
        catch (Exception ex)
        {
            ResourceTierByToken.Clear();
            foreach (KeyValuePair<string, int> entry in previousResourceTiers)
            {
                ResourceTierByToken[entry.Key] = entry.Value;
            }

            Log.LogWarning($"Failed to apply {source} ResourceMap YAML; keeping the last stable resource tiers: {ex}");
            return false;
        }

        try
        {
            ClearCraftingRecipeCaches();
        }
        catch (Exception ex)
        {
            Log.LogWarning($"Applied {source} ResourceMap YAML, but crafting cache refresh failed: {ex}");
        }

        InvalidateCraftingRecipeView();
        return true;
    }

    private static YamlApplySnapshot CreateYamlApplySnapshot() =>
        new(
            _yamlConfig,
            SlotDefinitions.ToList(),
            PredefinedGroupDefinitions.ToDictionary(
                entry => entry.Key,
                entry => entry.Value.ToList(),
                StringComparer.OrdinalIgnoreCase),
            PredefinedGroupOrder.ToList(),
            PredefinedGroupOrders.ToDictionary(
                entry => entry.Key,
                entry => entry.Value.ToList(),
                StringComparer.OrdinalIgnoreCase));

    private static void RestoreYamlApplySnapshot(YamlApplySnapshot snapshot)
    {
        _yamlConfig = snapshot.Config;

        SlotDefinitions.Clear();
        SlotDefinitions.AddRange(snapshot.SlotDefinitions);
        InvalidateSlotDefinitionCaches();

        PredefinedGroupDefinitions.Clear();
        foreach (KeyValuePair<string, List<string>> entry in snapshot.PredefinedGroupDefinitions)
        {
            PredefinedGroupDefinitions[entry.Key] = entry.Value.ToList();
        }

        PredefinedGroupOrder.Clear();
        PredefinedGroupOrder.AddRange(snapshot.PredefinedGroupOrder);

        PredefinedGroupOrders.Clear();
        foreach (KeyValuePair<string, List<string>> entry in snapshot.PredefinedGroupOrders)
        {
            PredefinedGroupOrders[entry.Key] = entry.Value.ToList();
        }
        RebuildSectionPrefabNames();

        RebuildInventoryLimits();
    }

    private sealed class YamlApplySnapshot
    {
        public YamlApplySnapshot(
            YamlRoot config,
            List<SlotDefinition> slotDefinitions,
            Dictionary<string, List<string>> predefinedGroupDefinitions,
            List<string> predefinedGroupOrder,
            Dictionary<string, List<string>> predefinedGroupOrders)
        {
            Config = config;
            SlotDefinitions = slotDefinitions;
            PredefinedGroupDefinitions = predefinedGroupDefinitions;
            PredefinedGroupOrder = predefinedGroupOrder;
            PredefinedGroupOrders = predefinedGroupOrders;
        }

        public YamlRoot Config { get; }
        public List<SlotDefinition> SlotDefinitions { get; }
        public Dictionary<string, List<string>> PredefinedGroupDefinitions { get; }
        public List<string> PredefinedGroupOrder { get; }
        public Dictionary<string, List<string>> PredefinedGroupOrders { get; }
    }

    private static void RebuildPredefinedGroups()
    {
        PredefinedGroupDefinitions.Clear();
        PredefinedGroupOrder.Clear();
        PredefinedGroupOrders.Clear();
        InventoryDefinitions.SectionPrefabNames.Clear();

        AddBuiltInPredefinedGroupOrders();
        ApplyYamlGroups(_yamlConfig.Groups);
    }

    private static void RebuildInventoryLimits()
    {
        InventoryLimits.Clear();
        foreach (KeyValuePair<string, int> entry in InventorySlotsConfigCore.BuildInventoryLimits(_yamlConfig))
        {
            InventoryLimits[entry.Key] = entry.Value;
        }

        unchecked
        {
            InventoryDefinitions.InventoryLimitVersion++;
        }

        InvalidateInventoryPlacementCaches();
    }

    private static void AddBuiltInPredefinedGroupOrders()
    {
        foreach (BuiltInItemGroupSection section in ItemGroupRegistry.Sections)
        {
            AddPredefinedGroupOrder(section.Id, section.Subgroups.ToArray());
        }

        AddPredefinedGroupOrder("global", ItemGroupRegistry.GlobalSubgroupOrder().ToArray());
    }

    private static void ApplyYamlGroups(Dictionary<string, List<string>>? rawGroups)
    {
        if (rawGroups == null || rawGroups.Count == 0)
        {
            return;
        }

        foreach (KeyValuePair<string, List<string>> entry in rawGroups)
        {
            string id = NormalizeGroupId(entry.Key);
            if (string.IsNullOrWhiteSpace(id) || TryNormalizeGroupSectionId(entry.Key, out _))
            {
                continue;
            }

            // The food aggregate is populated from its stat groups.
            if (id is "all" or "equipment" || ItemGroupRegistry.SectionsById.ContainsKey(id))
            {
                Log.LogWarning($"InventorySlots YAML group '{entry.Key}' cannot take a prefab list. Use a subgroup or a custom group name.");
                continue;
            }

            PredefinedGroupDefinitions[id] = (entry.Value ?? new List<string>())
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .Select(value => value.Trim())
                .ToList();
        }

        // Flatten only the fixed subgroup hierarchy. User list entries stay literal item names.
        foreach (var family in ItemGroupRegistry.MeleeFamilyOrder)
            IncludeSubgroupMembers(family.Key, family.Value);
        IncludeSubgroupMembers("food", ItemGroupRegistry.FoodStatGroups);

        foreach (KeyValuePair<string, List<string>> entry in rawGroups)
        {
            if (!TryNormalizeGroupSectionId(entry.Key, out string craftingGroupId))
            {
                continue;
            }

            List<string> order = (entry.Value ?? new List<string>())
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .Select(value =>
                {
                    string id = NormalizeGroupId(value);
                    return IsRegisteredItemGroup(id) ? id : value.Trim();
                })
                .ToList();
            if (craftingGroupId == "food")
            {
                if (!order.Contains("feast")) order.Add("feast");
                if (!order.Contains("foodprep")) order.Insert(order.IndexOf("feast"), "foodprep");
            }
            else if (craftingGroupId == "consumable" && order.Count > 0 && !order.Contains("meadbase"))
            {
                int mead = order.IndexOf("mead");
                order.Insert(mead >= 0 ? mead + 1 : order.Count, "meadbase");
            }
            else if (craftingGroupId == "misc" && order.Count > 0)
            {
                if (!order.Contains("fish")) order.Add("fish");
                if (!order.Contains("bait")) order.Add("bait");
                if (!order.Contains("ammo")) order.Add("ammo");
                if (!order.Contains("material")) order.Add("material");
            }

            if (order.Count > 0)
            {
                SetPredefinedGroupOrder(craftingGroupId, order);
            }
        }
        RebuildSectionPrefabNames();
    }

    private static bool IsRegisteredItemGroup(string id) =>
        PredefinedGroupDefinitions.ContainsKey(id) || ItemGroupRegistry.BuiltInGroupIds.Contains(id);

    private static void RebuildSectionPrefabNames()
    {
        // Orders already contain canonical group IDs or the original prefab spelling.
        var index = InventoryDefinitions.SectionPrefabNames;
        index.Clear();
        foreach (var section in PredefinedGroupOrders)
        {
            foreach (string entry in section.Value)
            {
                if (IsRegisteredItemGroup(entry)) continue;
                if (!index.TryGetValue(section.Key, out var names))
                    index[section.Key] = names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                names.Add(entry);
            }
        }
    }

    private static bool TryNormalizeGroupSectionId(string? rawId, out string craftingGroupId)
    {
        craftingGroupId = "";
        if (string.IsNullOrWhiteSpace(rawId))
        {
            return false;
        }

        return ItemGroupRegistry.TryNormalizeSectionId(rawId, out craftingGroupId);
    }

    private static void IncludeSubgroupMembers(string parent, string[] children)
    {
        foreach (string child in children)
        {
            if (!PredefinedGroupDefinitions.TryGetValue(child, out var members) || members.Count == 0) continue;
            PredefinedGroupDefinitions[parent] = PredefinedGroupDefinitions.TryGetValue(parent, out var combined)
                ? combined.Union(members, StringComparer.OrdinalIgnoreCase).ToList()
                : new List<string>(members);
        }
    }

    private static void SetPredefinedGroupOrder(string craftingGroupId, IEnumerable<string> groupIds)
    {
        string normalizedCraftingGroupId = NormalizeGroupId(craftingGroupId);
        if (string.IsNullOrWhiteSpace(normalizedCraftingGroupId))
        {
            return;
        }

        PredefinedGroupOrders[normalizedCraftingGroupId] = new List<string>();
        AddPredefinedGroupOrder(normalizedCraftingGroupId, groupIds.ToArray());
    }

    private static void AddPredefinedGroupOrder(string craftingGroupId, params string[] groupIds)
    {
        string normalizedCraftingGroupId = NormalizeGroupId(craftingGroupId);
        if (string.IsNullOrWhiteSpace(normalizedCraftingGroupId))
        {
            normalizedCraftingGroupId = "global";
        }

        if (!PredefinedGroupOrders.TryGetValue(normalizedCraftingGroupId, out List<string> order))
        {
            order = new List<string>();
            PredefinedGroupOrders[normalizedCraftingGroupId] = order;
        }

        foreach (string entry in groupIds)
        {
            if (order.Contains(entry, StringComparer.OrdinalIgnoreCase))
            {
                continue;
            }

            order.Add(entry);
            if (normalizedCraftingGroupId == "global" && !PredefinedGroupOrder.Contains(entry))
            {
                PredefinedGroupOrder.Add(entry);
            }
        }
    }

    private static void RebuildSlotDefinitions()
    {
        List<SlotDefinition>? previousPovLayout = CapturePathOfValheimanLayout();
        SlotDefinitions.Clear();

        List<YamlSlot> yamlSlots = _yamlConfig.Slots ?? new List<YamlSlot>();

        SlotDefinitions.Add(new SlotDefinition("helmet", GetSlotName(yamlSlots, "helmet", "Helmet"), SlotKind.BuiltIn, item => item?.m_shared?.m_itemType == ItemType.Helmet));
        SlotDefinitions.Add(new SlotDefinition("chest", GetSlotName(yamlSlots, "chest", "Chest"), SlotKind.BuiltIn, item => item?.m_shared?.m_itemType == ItemType.Chest));
        SlotDefinitions.Add(new SlotDefinition("legs", GetSlotName(yamlSlots, "legs", "Legs"), SlotKind.BuiltIn, item => item?.m_shared?.m_itemType == ItemType.Legs));
        SlotDefinitions.Add(new SlotDefinition("cape", GetSlotName(yamlSlots, "cape", "Cape"), SlotKind.BuiltIn, item => item?.m_shared?.m_itemType == ItemType.Shoulder));
        SlotDefinitions.Add(new SlotDefinition("utility", GetSlotName(yamlSlots, "utility", "Utility"), SlotKind.BuiltIn,
            item => item?.m_shared != null && !IsJewelcraftingDedicatedJewelryItem(item) && !IsJewelcraftingUtilityGemBlocked(item) &&
                    (IsMagicSupremacyBeltItem(item)
                        ? !TryGetSlotById(MagicSupremacyBeltSlotId, out _)
                        : item.m_shared.m_itemType == ItemType.Utility)));
        SlotDefinitions.Add(new SlotDefinition("trinket", GetSlotName(yamlSlots, "trinket", "Trinket"), SlotKind.BuiltIn, item => item?.m_shared?.m_itemType == ItemType.Trinket));

        foreach ((string id, YamlSlot slot) in InventorySlotsConfigCore.GetEnabledSlotEntries(yamlSlots,
                     HipLanternSlotId, JewelcraftingNecklaceSlotId, JewelcraftingRingSlotId,
                     SmoothbrainBackpackSlotId, AdventureBackpackSlotId, RustyBagSlotId, RustyQuiverSlotId,
                     MagicSupremacyBeltSlotId))
        {
            if (IsBuiltInEquipmentSlotId(id))
            {
                continue;
            }

            if (ShouldSuppressYamlSlotForJewelcraftingGem(id))
            {
                continue;
            }

            if (IsJewelcraftingReservedSlotId(id))
            {
                AddJewelcraftingSlot(slot, id);
                continue;
            }

            if (TryAddBackpackCompatSlot(slot, id))
            {
                continue;
            }

            if (TryAddMagicSupremacyCompatSlot(slot, id))
            {
                continue;
            }

            if (TryAddHipLanternCompatSlot(slot, id))
            {
                continue;
            }

            if (SlotDefinitions.Any(existing => existing.Id == id))
            {
                continue;
            }

            List<string> items = GetSlotItems(slot);
            if (items.Count == 0)
            {
                continue;
            }

            string name = string.IsNullOrWhiteSpace(slot.Name) ? id : slot.Name.Trim();
            SlotDefinitions.Add(new SlotDefinition(id, name, SlotKind.CustomEquipment, item => ItemMatchesSlotItems(item, items)));
        }

        for (int i = 0; i < GetQuickSlotCount(); i++)
        {
            int quickSlotIndex = i;
            int displayIndex = i + 1;
            // Slot definitions load before the platform; translate quick-slot labels in the HUD.
            string name = $"Quick {displayIndex}";
            SlotDefinitions.Add(new SlotDefinition($"quick{displayIndex}", name, SlotKind.Quick, QuickSlotAcceptsItem, quickSlotIndex));
        }

        AppendPathOfValheimanSlots();
        RestorePathOfValheimanLayoutAfterRebuild(previousPovLayout);

        foreach (SlotDefinition slot in SlotDefinitions)
        {
            slot.ApplyArmor = GetYamlSlot(slot.Id)?.ApplyArmor ?? false;
            slot.SmallSlot = GetYamlSlot(slot.Id)?.SmallSlot ?? false;
        }

        InvalidateSlotDefinitionCaches();
        Log.Log(IsDedicatedServer ? BepInEx.Logging.LogLevel.Debug : BepInEx.Logging.LogLevel.Info,
            $"InventorySlots slot definitions rebuilt: {SlotDefinitions.Count} special slots, {PredefinedGroupDefinitions.Count} YAML custom groups.");
    }

    private static string GetSlotName(IEnumerable<YamlSlot> slots, string id, string fallback)
    {
        YamlSlot? slot = slots.FirstOrDefault(entry => string.Equals(NormalizeSlotId(entry.Id), id, StringComparison.OrdinalIgnoreCase));
        return slot == null || string.IsNullOrWhiteSpace(slot.Name) ? fallback : slot.Name.Trim();
    }

    private static YamlSlot? GetYamlSlot(string id)
    {
        string normalizedId = NormalizeSlotId(id);
        return (_yamlConfig.Slots ?? new List<YamlSlot>())
            .FirstOrDefault(slot => string.Equals(NormalizeSlotId(slot.Id), normalizedId, StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsBuiltInEquipmentSlotId(string id) =>
        id is "helmet" or "chest" or "legs" or "cape" or "utility" or "trinket";

    private static bool IsJewelcraftingReservedSlotId(string id) =>
        id is JewelcraftingRingSlotId or JewelcraftingNecklaceSlotId;

    private static List<string> GetSlotItems(YamlSlot? slot) =>
        (slot?.Items ?? new List<string>())
        .Where(value => !string.IsNullOrWhiteSpace(value))
        .Select(value => value.Trim())
        .ToList();
}
